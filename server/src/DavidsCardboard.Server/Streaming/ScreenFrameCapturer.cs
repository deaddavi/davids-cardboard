using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using DavidsCardboard.Core;
using SharpGen.Runtime;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace DavidsCardboard.Server.Streaming;

/// <summary>
/// Cattura lo schermo primario, lo ridimensiona e lo codifica in JPEG.
/// Backend principale: DXGI Desktop Duplication + ridimensionamento su GPU (VideoProcessor),
/// come le app di streaming a bassa latenza (Parsec, Sunshine/Moonlight): il frame resta in
/// memoria video e sul bus CPU passa solo l'immagine già a 960x600 (~8 ms per frame).
/// Se la duplicazione DXGI non è disponibile (es. RDP/headless) ripiega su StretchBlt GDI e poi GDI+.
/// </summary>
public sealed class ScreenFrameCapturer : IDisposable
{
    private const int ColorOnColor = 3;
    private const uint SrcCopy = 0x00CC0020;
    private const int DxgiErrorWaitTimeout = unchecked((int)0x887A0027);

    private readonly Bitmap _outputBitmap;
    private readonly Graphics _outputGraphics;
    private readonly ImageCodecInfo _jpegCodec;
    private readonly EncoderParameters _encoderParameters;
    private readonly MemoryStream _stream = new(96 * 1024);
    private readonly int _screenWidth;
    private readonly int _screenHeight;
    private int _dxgiSourceWidth;
    private int _dxgiSourceHeight;
    private int _screenLeft;
    private int _screenTop;
    private bool _dxgiDisabled;

    // Fallback GDI/GDI+.
    private Bitmap? _screenBitmap;
    private Graphics? _screenGraphics;

    // Pipeline DXGI/D3D11.
    private ID3D11Device? _device;
    private ID3D11DeviceContext? _context;
    private IDXGIFactory1? _factory;
    private IDXGIAdapter1? _adapter;
    private IDXGIOutput1? _output;
    private IDXGIOutputDuplication? _duplication;
    private ID3D11VideoDevice? _videoDevice;
    private ID3D11VideoContext? _videoContext;
    private ID3D11VideoProcessorEnumerator? _enumerator;
    private ID3D11VideoProcessor? _processor;
    private ID3D11VideoProcessorOutputView? _outputView;
    private ID3D11Texture2D? _renderTarget;
    private ID3D11Texture2D? _staging;
    private bool _disposed;
    private byte[]? _lastFrame;
    private int _codec = (int)StreamCodec.Jpeg;
    private int _lastEncodedCodec = -1;

    public int OutputWidth { get; }
    public int OutputHeight { get; }
    public string Backend { get; private set; } = "GDI+";

    /// <summary>
    /// Codec usato per codificare i frame. Può essere cambiato in qualsiasi momento (anche da un
    /// altro thread): al tick successivo l'ultimo fotogramma viene ricodificato col nuovo codec.
    /// </summary>
    public StreamCodec Codec
    {
        get => (StreamCodec)Volatile.Read(ref _codec);
        set => Volatile.Write(ref _codec, (int)value);
    }

    public ScreenFrameCapturer(int targetWidth, int jpegQuality, StreamCodec codec = StreamCodec.Jpeg)
    {
        Volatile.Write(ref _codec, (int)codec);
        _screenLeft = 0;
        _screenTop = 0;
        _dxgiSourceWidth = Math.Max(GetSystemMetrics(0), 1);
        _dxgiSourceHeight = Math.Max(GetSystemMetrics(1), 1);

        _jpegCodec = Array.Find(ImageCodecInfo.GetImageEncoders(), e => e.FormatID == ImageFormat.Jpeg.Guid)
            ?? throw new InvalidOperationException("Codec JPEG non disponibile.");
        _encoderParameters = new EncoderParameters(1);
        _encoderParameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)Math.Clamp(jpegQuality, 10, 95));

        var dxgiReady = TryInitializeDxgi();
        if (dxgiReady)
        {
            Backend = "DXGI Desktop Duplication";
        }

        _dxgiDisabled = !dxgiReady;

        _screenWidth = _dxgiSourceWidth;
        _screenHeight = _dxgiSourceHeight;

        var width = Math.Clamp(targetWidth, 160, Math.Max(_screenWidth, 160));
        width = Math.Max(2, width / 2 * 2);
        var height = (int)Math.Round(width * (_screenHeight / (double)_screenWidth));
        height = Math.Max(2, height / 2 * 2);

        OutputWidth = width;
        OutputHeight = height;

        _outputBitmap = new Bitmap(OutputWidth, OutputHeight, dxgiReady ? PixelFormat.Format32bppRgb : PixelFormat.Format24bppRgb);
        _outputGraphics = Graphics.FromImage(_outputBitmap);
        _outputGraphics.SmoothingMode = SmoothingMode.AntiAlias;

        if (dxgiReady && !CreateDxgiOutputResources())
        {
            DisposeDxgi();
            Backend = "GDI StretchBlt";
        }
    }

    /// <summary>
    /// Restituisce un frame JPEG (l'ultimo disponibile se lo schermo non è cambiato).
    /// Con DXGI attende fino a <paramref name="waitTimeoutMs"/> un aggiornamento dello schermo,
    /// così la cattura parte subito quando il contenuto cambia.
    /// </summary>
    public byte[]? Capture(int waitTimeoutMs = 0)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Cambio codec a schermo fermo: ricodifica subito l'ultimo fotogramma acquisito, così il
        // visore riceve il nuovo formato senza attendere il prossimo aggiornamento dello schermo.
        if (_lastFrame is not null && _lastEncodedCodec != Volatile.Read(ref _codec))
        {
            _lastFrame = EncodeCurrent();
            return _lastFrame;
        }

        if (!_dxgiDisabled && _duplication is not null)
        {
            if (CaptureDxgi(waitTimeoutMs))
            {
                return _lastFrame;
            }

            if (!_dxgiDisabled)
            {
                // Errore DXGI (es. desktop bloccato): prova a ripristinare la duplicazione.
                if (TryReinitializeDxgi())
                {
                    if (CaptureDxgi(waitTimeoutMs))
                    {
                        return _lastFrame;
                    }
                }
            }
        }

        return CaptureGdi();
    }

    private bool CaptureDxgi(int waitTimeoutMs)
    {
        try
        {
            var result = _duplication!.AcquireNextFrame((uint)Math.Max(waitTimeoutMs, 0), out _, out var desktopResource);
            if (result.Failure)
            {
                if (result.Code == DxgiErrorWaitTimeout)
                {
                    // Nessun cambiamento: rimanda l'ultimo frame già codificato.
                    return true;
                }

                return false;
            }

            try
            {
                using var desktopTexture = desktopResource.QueryInterface<ID3D11Texture2D>();
                var desc = desktopTexture.Description;
                if (desc.Width != _dxgiSourceWidth || desc.Height != _dxgiSourceHeight)
                {
                    return false;
                }

                BlitToOutput(desktopTexture);
                CopyOutputToBitmap();
                OverlayCursor();
                _lastFrame = EncodeCurrent();
                return true;
            }
            finally
            {
                desktopResource.Dispose();
                try
                {
                    _duplication.ReleaseFrame();
                }
                catch (SharpGenException)
                {
                    // Frame già rilasciato dopo un errore.
                }
            }
        }
        catch (Exception ex) when (ex is SharpGenException or InvalidOperationException or COMException)
        {
            return false;
        }
    }

    private void BlitToOutput(ID3D11Texture2D desktopTexture)
    {
        var inputDesc = new VideoProcessorInputViewDescription
        {
            FourCC = 0,
            ViewDimension = VideoProcessorInputViewDimension.Texture2D,
            Texture2D = new Texture2DVideoProcessorInputView { MipSlice = 0, ArraySlice = 0 },
        };
        _videoDevice!.CreateVideoProcessorInputView(desktopTexture, _enumerator!, inputDesc, out var inputView).CheckError();
        try
        {
            var stream = new VideoProcessorStream
            {
                Enable = true,
                OutputIndex = 0,
                InputFrameOrField = 0,
                InputSurface = inputView,
            };
            _videoContext!.VideoProcessorBlt(_processor!, _outputView!, 0, 1, new[] { stream }).CheckError();
        }
        finally
        {
            inputView.Dispose();
        }
    }

    private void CopyOutputToBitmap()
    {
        _context!.CopyResource(_staging!, _renderTarget!);
        _context.Map(_staging!, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var mapped).CheckError();
        try
        {
            var bits = _outputBitmap.LockBits(new Rectangle(0, 0, OutputWidth, OutputHeight), ImageLockMode.WriteOnly, _outputBitmap.PixelFormat);
            try
            {
                var rowBytes = OutputWidth * 4;
                if (bits.Stride != rowBytes || mapped.RowPitch != rowBytes)
                {
                    for (var y = 0; y < OutputHeight; y++)
                    {
                        var src = mapped.DataPointer + (nint)(y * (long)mapped.RowPitch);
                        var dst = bits.Scan0 + (nint)(y * (long)bits.Stride);
                        unsafe
                        {
                            Buffer.MemoryCopy((void*)src, (void*)dst, rowBytes, rowBytes);
                        }
                    }
                }
                else
                {
                    unsafe
                    {
                        Buffer.MemoryCopy((void*)mapped.DataPointer, (void*)bits.Scan0, (long)rowBytes * OutputHeight, (long)rowBytes * OutputHeight);
                    }
                }
            }
            finally
            {
                _outputBitmap.UnlockBits(bits);
            }
        }
        finally
        {
            _context.Unmap(_staging!, 0);
        }
    }

    private byte[]? CaptureGdi()
    {
        try
        {
            if (!_dxgiDisabled)
            {
                DisableDxgiAndFallback();
            }

            if (Backend.StartsWith("GDI StretchBlt", StringComparison.Ordinal))
            {
                if (!CaptureWithStretchBlt())
                {
                    CaptureWithGdiPlus();
                }
            }
            else
            {
                CaptureWithGdiPlus();
            }

            OverlayCursor();
            return EncodeCurrent();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ExternalException or InvalidOperationException or SharpGenException)
        {
            return null;
        }
    }

    private bool CaptureWithStretchBlt()
    {
        var screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero)
        {
            return false;
        }

        var outputDc = _outputGraphics.GetHdc();
        try
        {
            SetStretchBltMode(outputDc, ColorOnColor);
            return StretchBlt(outputDc, 0, 0, OutputWidth, OutputHeight, screenDc, 0, 0, _screenWidth, _screenHeight, SrcCopy);
        }
        finally
        {
            _outputGraphics.ReleaseHdc(outputDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private void CaptureWithGdiPlus()
    {
        if (_screenBitmap is null || _screenGraphics is null)
        {
            _screenBitmap = new Bitmap(_screenWidth, _screenHeight, PixelFormat.Format24bppRgb);
            _screenGraphics = Graphics.FromImage(_screenBitmap);
        }

        _screenGraphics.CopyFromScreen(0, 0, 0, 0, new Size(_screenWidth, _screenHeight), CopyPixelOperation.SourceCopy);
        _outputGraphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        _outputGraphics.PixelOffsetMode = PixelOffsetMode.Half;
        _outputGraphics.CompositingMode = CompositingMode.SourceCopy;
        _outputGraphics.DrawImage(_screenBitmap, new Rectangle(0, 0, OutputWidth, OutputHeight));
    }

    private void OverlayCursor()
    {
        if (!GetCursorPos(out var cursor))
        {
            return;
        }

        var x = (cursor.X - _screenLeft) * (OutputWidth / (double)_screenWidth);
        var y = (cursor.Y - _screenTop) * (OutputHeight / (double)_screenHeight);
        if (x < 0 || y < 0 || x >= OutputWidth || y >= OutputHeight)
        {
            return;
        }

        // Freccia del puntatore disegnata sopra il frame (DXGI non include il cursore hardware).
        var s = Math.Max(OutputWidth / 960.0, 0.75);
        var points = new[]
        {
            new PointF((float)x, (float)y),
            new PointF((float)x, (float)(y + 17 * s)),
            new PointF((float)(x + 4.2 * s), (float)(y + 13.2 * s)),
            new PointF((float)(x + 7.4 * s), (float)(y + 19.8 * s)),
            new PointF((float)(x + 9.8 * s), (float)(y + 18.6 * s)),
            new PointF((float)(x + 6.7 * s), (float)(y + 12.4 * s)),
            new PointF((float)(x + 11.5 * s), (float)(y + 12.2 * s)),
        };
        using var path = new GraphicsPath();
        path.AddPolygon(points);
        _outputGraphics.FillPath(Brushes.White, path);
        using var pen = new Pen(Color.Black, (float)Math.Max(1.0, 1.3 * s));
        _outputGraphics.DrawPath(pen, path);
    }

    private byte[] EncodeCurrent()
    {
        var codec = (StreamCodec)Volatile.Read(ref _codec);
        _stream.SetLength(0);
        if (codec == StreamCodec.Bmp)
        {
            // BMP non compresso: GDI+ copia solo i pixel nel file, nessuna trasformazione DCT.
            _outputBitmap.Save(_stream, ImageFormat.Bmp);
        }
        else
        {
            _outputBitmap.Save(_stream, _jpegCodec, _encoderParameters);
        }

        _lastEncodedCodec = (int)codec;
        return _stream.ToArray();
    }

    private bool TryReinitializeDxgi()
    {
        DisposeDxgi();
        if (!TryInitializeDxgi())
        {
            DisableDxgiAndFallback();
            return false;
        }

        if (!CreateDxgiOutputResources())
        {
            DisposeDxgi();
            DisableDxgiAndFallback();
            return false;
        }

        return true;
    }

    private void DisableDxgiAndFallback()
    {
        if (_dxgiDisabled)
        {
            return;
        }

        _dxgiDisabled = true;
        DisposeDxgi();
        Backend = "GDI StretchBlt";
    }

    private bool TryInitializeDxgi()
    {
        try
        {
            var result = D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, Array.Empty<FeatureLevel>(), out ID3D11Device device, out ID3D11DeviceContext context);
            if (result.Failure)
            {
                return false;
            }

            _device = device;
            _context = context;
            _factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();

            IDXGIAdapter1? chosenAdapter = null;
            IDXGIOutput? chosenOutput = null;
            for (uint adapterIndex = 0; ; adapterIndex++)
            {
                if (_factory.EnumAdapters1(adapterIndex, out var adapter).Failure)
                {
                    break;
                }

                for (uint outputIndex = 0; ; outputIndex++)
                {
                    if (adapter.EnumOutputs(outputIndex, out var output).Failure)
                    {
                        break;
                    }

                    var rect = output.Description.DesktopCoordinates;
                    if (output.Description.AttachedToDesktop && rect.Left == 0 && rect.Top == 0)
                    {
                        chosenAdapter = adapter;
                        chosenOutput = output;
                        break;
                    }

                    output.Dispose();
                }

                if (chosenAdapter is not null)
                {
                    break;
                }

                adapter.Dispose();
            }

            if (chosenAdapter is null || chosenOutput is null)
            {
                DisposeDxgi();
                return false;
            }

            _adapter = chosenAdapter;
            _output = chosenOutput.QueryInterface<IDXGIOutput1>();
            chosenOutput.Dispose();
            _dxgiSourceWidth = Math.Max(_output.Description.DesktopCoordinates.Right - _output.Description.DesktopCoordinates.Left, 1);
            _dxgiSourceHeight = Math.Max(_output.Description.DesktopCoordinates.Bottom - _output.Description.DesktopCoordinates.Top, 1);
            _screenLeft = _output.Description.DesktopCoordinates.Left;
            _screenTop = _output.Description.DesktopCoordinates.Top;
            _duplication = _output.DuplicateOutput(_device);
            _videoDevice = _device.QueryInterface<ID3D11VideoDevice>();
            _videoContext = _context.QueryInterface<ID3D11VideoContext>();
            return true;
        }
        catch (Exception ex) when (ex is SharpGenException or COMException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            DisposeDxgi();
            return false;
        }
    }

    private bool CreateDxgiOutputResources()
    {
        try
        {
            var contentDesc = new VideoProcessorContentDescription
            {
                InputFrameFormat = VideoFrameFormat.Progressive,
                InputFrameRate = new Rational(60, 1),
                InputWidth = (uint)_dxgiSourceWidth,
                InputHeight = (uint)_dxgiSourceHeight,
                OutputFrameRate = new Rational(60, 1),
                OutputWidth = (uint)OutputWidth,
                OutputHeight = (uint)OutputHeight,
                Usage = VideoUsage.PlaybackNormal,
            };
            _videoDevice!.CreateVideoProcessorEnumerator(ref contentDesc, out var enumerator).CheckError();
            _enumerator = enumerator;
            _videoDevice.CreateVideoProcessor(enumerator, 0, out var processor).CheckError();
            _processor = processor;

            _videoContext!.VideoProcessorSetStreamFrameFormat(processor, 0, VideoFrameFormat.Progressive);
            _videoContext.VideoProcessorSetStreamAutoProcessingMode(processor, 0, false);
            _videoContext.VideoProcessorSetStreamSourceRect(processor, 0, true, new RawRect(0, 0, _dxgiSourceWidth, _dxgiSourceHeight));
            _videoContext.VideoProcessorSetStreamDestRect(processor, 0, true, new RawRect(0, 0, OutputWidth, OutputHeight));
            _videoContext.VideoProcessorSetOutputTargetRect(processor, false, null);
            _videoContext.VideoProcessorSetStreamFilter(processor, 0, VideoProcessorFilter.EdgeEnhancement, false, 0);

            _renderTarget = _device!.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)OutputWidth,
                Height = (uint)OutputHeight,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.RenderTarget,
                CPUAccessFlags = CpuAccessFlags.None,
                MiscFlags = ResourceOptionFlags.None,
            });
            _videoDevice.CreateVideoProcessorOutputView(_renderTarget, enumerator, new VideoProcessorOutputViewDescription
            {
                ViewDimension = VideoProcessorOutputViewDimension.Texture2D,
                Texture2D = new Texture2DVideoProcessorOutputView { MipSlice = 0 },
            }, out var outputView).CheckError();
            _outputView = outputView;

            _staging = _device.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)OutputWidth,
                Height = (uint)OutputHeight,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Staging,
                BindFlags = BindFlags.None,
                CPUAccessFlags = CpuAccessFlags.Read,
                MiscFlags = ResourceOptionFlags.None,
            });
            Backend = "DXGI Desktop Duplication";
            return true;
        }
        catch (Exception ex) when (ex is SharpGenException or COMException or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    private void DisposeDxgi()
    {
        _staging?.Dispose();
        _staging = null;
        _outputView?.Dispose();
        _outputView = null;
        _renderTarget?.Dispose();
        _renderTarget = null;
        _processor?.Dispose();
        _processor = null;
        _enumerator?.Dispose();
        _enumerator = null;
        _videoContext?.Dispose();
        _videoContext = null;
        _videoDevice?.Dispose();
        _videoDevice = null;
        _duplication?.Dispose();
        _duplication = null;
        _output?.Dispose();
        _output = null;
        _adapter?.Dispose();
        _adapter = null;
        _factory?.Dispose();
        _factory = null;
        _context?.Dispose();
        _context = null;
        _device?.Dispose();
        _device = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DisposeDxgi();
        _stream.Dispose();
        _outputGraphics.Dispose();
        _outputBitmap.Dispose();
        _screenGraphics?.Dispose();
        _screenBitmap?.Dispose();
        _encoderParameters.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool SetStretchBltMode(IntPtr hdc, int mode);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool StretchBlt(
        IntPtr hdcDest, int xDest, int yDest, int wDest, int hDest,
        IntPtr hdcSrc, int xSrc, int ySrc, int wSrc, int hSrc, uint rop);
}
