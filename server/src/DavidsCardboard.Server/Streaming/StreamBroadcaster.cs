using System.Diagnostics;
using System.Runtime.InteropServices;
using DavidsCardboard.Core;
using DavidsCardboard.Server.Services;
using Microsoft.Extensions.Options;

namespace DavidsCardboard.Server.Streaming;

/// <summary>
/// Acquisisce lo schermo a frequenza controllata e trasmette i frame ai client visore
/// (JPEG o BMP non compresso, selezionabile a runtime dalla dashboard).
/// Il loop gira su un thread dedicato ad alta priorità: quando il gioco satura la CPU il
/// thread di cattura/codifica non viene messo in coda dietro ai thread normali.
/// Quando non ci sono client collegati non consuma CPU.
/// </summary>
public sealed class StreamBroadcaster : BackgroundService
{
    private readonly ClientHub _hub;
    private readonly StreamStats _stats;
    private readonly StreamSettingsStore _settings;
    private readonly ServerOptions _options;
    private readonly ILogger<StreamBroadcaster> _logger;
    private volatile ScreenFrameCapturer? _capturer;

    public StreamBroadcaster(
        ClientHub hub,
        StreamStats stats,
        StreamSettingsStore settings,
        IOptions<ServerOptions> options,
        ILogger<StreamBroadcaster> logger)
    {
        _hub = hub;
        _stats = stats;
        _settings = settings;
        _options = options.Value;
        _logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.EnableScreenStream)
        {
            _logger.LogInformation("Streaming schermo disattivato dalla configurazione.");
            return Task.CompletedTask;
        }

        if (!OperatingSystem.IsWindows())
        {
            _logger.LogWarning("Lo streaming dello schermo è supportato solo su Windows.");
            return Task.CompletedTask;
        }

        ScreenFrameCapturer capturer;
        try
        {
            capturer = new ScreenFrameCapturer(
                Math.Clamp(_options.StreamWidth, 320, 1920),
                _options.JpegQuality,
                _settings.Current);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Impossibile inizializzare la cattura schermo; lo streaming è disattivato.");
            return Task.CompletedTask;
        }

        // Thread dedicato (non il pool ASP.NET): priorità Highest così il tick di cattura/codifica
        // resta puntuale anche mentre il gioco usa tutti i core.
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => RunLoop(capturer, stoppingToken, completed))
        {
            IsBackground = true,
            Name = "DavidsCardboard Stream",
            Priority = ThreadPriority.Highest,
        };
        thread.Start();
        return completed.Task;
    }

    private void OnSettingsChanged(StreamCodec codec)
    {
        var capturer = _capturer;
        if (capturer is not null)
        {
            capturer.Codec = codec;
        }

        _logger.LogInformation("Streaming: codec cambiato al volo in {Codec}.", codec.ToToken());
    }

    private void RunLoop(ScreenFrameCapturer capturer, CancellationToken stoppingToken, TaskCompletionSource completed)
    {
        // Timer a 1 ms: senza questo le attese del loop vengono arrotondate a ~15 ms.
        var highResolutionTimer = timeBeginPeriod(1) == 0;
        try
        {
            using (capturer)
            {
                _capturer = capturer;
                _settings.Changed += OnSettingsChanged;
                try
                {
                    _stats.SetFrameSize(capturer.OutputWidth, capturer.OutputHeight);
                    _logger.LogInformation(
                        "Streaming schermo pronto: {Width}x{Height} a {Fps} fps (codec {Codec}, JPEG qualità {Quality}, cattura {Backend}, thread {ThreadPriority}).",
                        capturer.OutputWidth, capturer.OutputHeight, _options.StreamFps,
                        capturer.Codec.ToToken(), _options.JpegQuality, capturer.Backend, Thread.CurrentThread.Priority);

                    RunCaptureLoop(capturer, stoppingToken);
                }
                finally
                {
                    _settings.Changed -= OnSettingsChanged;
                    _capturer = null;
                    _stats.SetFps(0);
                    _stats.SetFrameBytes(0);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Streaming schermo interrotto da un errore imprevisto.");
        }
        finally
        {
            if (highResolutionTimer)
            {
                timeEndPeriod(1);
            }

            completed.TrySetResult();
        }
    }

    private void RunCaptureLoop(ScreenFrameCapturer capturer, CancellationToken stoppingToken)
    {
        var frameInterval = TimeSpan.FromSeconds(1.0 / Math.Clamp(_options.StreamFps, 1, 60));
        var fpsWindow = Stopwatch.StartNew();
        var framesInWindow = 0;
        var consecutiveErrors = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            if (_hub.StreamClientCount == 0)
            {
                if (_stats.Fps > 0)
                {
                    _stats.SetFps(0);
                }

                framesInWindow = 0;
                fpsWindow.Restart();
                stoppingToken.WaitHandle.WaitOne(150);
                continue;
            }

            var loopStart = Stopwatch.GetTimestamp();
            // Acquisizione non bloccante: a ogni tick prende l'ultimo frame disponibile
            // (DXGI lo mette in coda appena lo schermo cambia) e ridisegna solo se è nuovo.
            var frame = capturer.Capture();

            if (frame is null)
            {
                consecutiveErrors++;
                if (consecutiveErrors == 1 || consecutiveErrors % 100 == 0)
                {
                    _logger.LogWarning("Cattura schermo fallita (tentativo {Attempt}); riprovo.", consecutiveErrors);
                }
            }
            else
            {
                if (consecutiveErrors > 0)
                {
                    _logger.LogInformation("Cattura schermo ripristinata dopo {Errors} errori.", consecutiveErrors);
                    consecutiveErrors = 0;
                }

                // Non bloccante: il frame finisce nel canale "ultimo frame" di ogni client.
                _hub.BroadcastFrame(frame);
                _stats.SetFrameBytes(frame.Length);
                framesInWindow++;

                var elapsed = fpsWindow.Elapsed.TotalSeconds;
                if (elapsed >= 1.0)
                {
                    _stats.SetFps(framesInWindow / elapsed);
                    framesInWindow = 0;
                    fpsWindow.Restart();
                }
            }

            var remaining = frameInterval - Stopwatch.GetElapsedTime(loopStart);
            if (remaining > TimeSpan.Zero)
            {
                var waitMs = (int)Math.Round(remaining.TotalMilliseconds);
                if (waitMs > 0)
                {
                    // WaitHandle interrompibile subito all'arresto, con precisione ~1 ms grazie a timeBeginPeriod.
                    stoppingToken.WaitHandle.WaitOne(waitMs);
                }
            }
        }
    }

    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static extern uint timeEndPeriod(uint uPeriod);
}
