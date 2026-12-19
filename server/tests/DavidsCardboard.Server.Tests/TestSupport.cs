using DavidsCardboard.Core;
using DavidsCardboard.Server.Output;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace DavidsCardboard.Server.Tests;

/// <summary>Cartella temporanea usa e getta per i test che toccano il disco.</summary>
internal sealed class TempDirectory : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(), "davids-cardboard-tests-" + Guid.NewGuid().ToString("N"));

    public TempDirectory()
    {
        Directory.CreateDirectory(Path);
    }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

internal sealed class TestHostEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = Environments.Development;
    public string ApplicationName { get; set; } = "DavidsCardboard.Server.Tests";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}

internal sealed class TestHostLifetime : IHostApplicationLifetime, IDisposable
{
    private readonly CancellationTokenSource _stopping = new();

    public CancellationToken ApplicationStarted => CancellationToken.None;
    public CancellationToken ApplicationStopping => _stopping.Token;
    public CancellationToken ApplicationStopped => CancellationToken.None;

    public void StopApplication() => _stopping.Cancel();

    /// <summary>Simula l'inizio dell'arresto del server (ApplicationStopping).</summary>
    public void TriggerStopping() => _stopping.Cancel();

    public void Dispose() => _stopping.Dispose();
}

/// <summary>Gamepad finto che registra ogni stato applicato dal runtime.</summary>
internal sealed class RecordingGamepadSink : IGamepadSink
{
    private readonly List<GamepadState> _applied = new();

    public bool IsAvailable => true;
    public string Name => "Test Gamepad";
    public string? Error => null;

    public IReadOnlyList<GamepadState> Applied
    {
        get
        {
            lock (_applied)
            {
                return _applied.ToArray();
            }
        }
    }

    public GamepadState? Last
    {
        get
        {
            lock (_applied)
            {
                return _applied.Count == 0 ? null : Clone(_applied[^1]);
            }
        }
    }

    public void Apply(GamepadState state)
    {
        lock (_applied)
        {
            _applied.Add(Clone(state));
        }
    }

    public void Dispose()
    {
    }

    private static GamepadState Clone(GamepadState s) => new()
    {
        LeftStickX = s.LeftStickX,
        LeftStickY = s.LeftStickY,
        RightStickX = s.RightStickX,
        RightStickY = s.RightStickY,
        LeftTrigger = s.LeftTrigger,
        RightTrigger = s.RightTrigger,
        A = s.A,
        B = s.B,
        X = s.X,
        Y = s.Y,
        LeftShoulder = s.LeftShoulder,
        RightShoulder = s.RightShoulder,
        Back = s.Back,
        Start = s.Start,
        LeftThumb = s.LeftThumb,
        RightThumb = s.RightThumb,
        DPadUp = s.DPadUp,
        DPadDown = s.DPadDown,
        DPadLeft = s.DPadLeft,
        DPadRight = s.DPadRight,
    };
}
