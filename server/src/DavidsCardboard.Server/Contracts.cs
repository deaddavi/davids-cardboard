using DavidsCardboard.Core;

namespace DavidsCardboard.Server;

public sealed record ServerStatusDto(
    string Version,
    bool KeyboardHookActive,
    string? KeyboardHookError,
    bool MouseHookActive,
    string? MouseHookError,
    bool GamepadAvailable,
    string GamepadName,
    string? GamepadError,
    bool MouseLookEnabled,
    bool HeadLookEnabled,
    bool StreamingEnabled,
    int SessionCount,
    int StreamClientCount,
    bool ClientConnected,
    bool MonitorConnected,
    double StreamFps,
    int FrameWidth,
    int FrameHeight,
    string ProfileName,
    string ProfileStoragePath,
    bool Paused,
    string StreamCodec,
    int FrameBytes,
    double StreamBitrateMbps,
    string ProcessPriority);

/// <summary>Risposta di GET/POST /api/stream: codec attivo, qualità JPEG e codec disponibili.</summary>
public sealed record StreamSettingsDto(
    string Codec,
    int JpegQuality,
    string[] Available);

/// <summary>Messaggio di stato completo inviato dal server a dashboard e app Android.</summary>
public sealed record StateMessage(
    string Type,
    string Server,
    string Version,
    ServerStatusDto Status,
    InputSnapshot Snapshot,
    BindingProfile Profile);

/// <summary>Messaggio con il layout SBS condiviso (inviato a dashboard e visori).</summary>
public sealed record SbsMessage(
    string Type,
    double Scale,
    double Distance);

public sealed class StreamStats
{
    private double _fps;
    private int _frameWidth;
    private int _frameHeight;
    private int _frameBytes;

    public double Fps => Volatile.Read(ref _fps);
    public int FrameWidth => Volatile.Read(ref _frameWidth);
    public int FrameHeight => Volatile.Read(ref _frameHeight);

    /// <summary>Dimensione dell'ultimo frame inviato in byte.</summary>
    public int FrameBytes => Volatile.Read(ref _frameBytes);

    /// <summary>Banda stimata dello stream in megabit al secondo (fps × dimensione frame).</summary>
    public double BitrateMbps => Math.Round(Fps * FrameBytes * 8.0 / 1_000_000.0, 1);

    public void SetFps(double fps) => Volatile.Write(ref _fps, Math.Round(fps, 1));

    public void SetFrameBytes(int bytes) => Volatile.Write(ref _frameBytes, Math.Max(bytes, 0));

    public void SetFrameSize(int width, int height)
    {
        Volatile.Write(ref _frameWidth, width);
        Volatile.Write(ref _frameHeight, height);
    }
}
