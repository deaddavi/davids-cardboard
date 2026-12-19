using DavidsCardboard.Core;

namespace DavidsCardboard.Server.Output;

/// <summary>Destinazione dello stato del gamepad virtuale (ViGEm, simulatore, future implementazioni).</summary>
public interface IGamepadSink : IDisposable
{
    string Name { get; }
    bool IsAvailable { get; }
    string? Error { get; }

    /// <summary>Invia lo stato completo del pad. Chiamato sul thread del hook: deve essere veloce.</summary>
    void Apply(GamepadState state);
}
