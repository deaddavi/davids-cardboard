using DavidsCardboard.Core;

namespace DavidsCardboard.Server.Output;

/// <summary>Usato quando il gamepad virtuale è disattivato o il driver non è disponibile.</summary>
public sealed class NullGamepadSink : IGamepadSink
{
    public NullGamepadSink(string reason)
    {
        Error = reason;
    }

    public string Name => "Gamepad virtuale non attivo";
    public bool IsAvailable => false;
    public string? Error { get; }

    public void Apply(GamepadState state)
    {
        // Intenzionalmente vuoto: il binding resta osservabile via API/dashboard.
    }

    public void Dispose()
    {
    }
}
