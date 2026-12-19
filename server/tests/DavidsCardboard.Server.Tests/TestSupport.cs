using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;
using DavidsCardboard.Core;
using DavidsCardboard.Server.Output;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit.Sdk;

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

/// <summary>WebSocket in memoria: permette di testare ClientHub senza porte né rete.</summary>
internal sealed class InMemoryWebSocket : WebSocket
{
    private readonly Channel<(string Text, bool Close)> _incoming = Channel.CreateUnbounded<(string, bool)>();
    private readonly List<string> _sentText = new();
    private readonly List<byte[]> _sentBinary = new();
    private readonly object _gate = new();
    private WebSocketState _state = WebSocketState.Open;

    public override WebSocketCloseStatus? CloseStatus => null;
    public override string? CloseStatusDescription => null;
    public override string? SubProtocol => null;

    public override WebSocketState State
    {
        get
        {
            lock (_gate)
            {
                return _state;
            }
        }
    }

    public string[] SentText
    {
        get
        {
            lock (_gate)
            {
                return _sentText.ToArray();
            }
        }
    }

    public byte[][] SentBinary
    {
        get
        {
            lock (_gate)
            {
                return _sentBinary.ToArray();
            }
        }
    }

    public void EnqueueText(string text) => _incoming.Writer.TryWrite((text, false));

    public void EnqueueClose() => _incoming.Writer.TryWrite((string.Empty, true));

    public override void Abort()
    {
        lock (_gate)
        {
            _state = WebSocketState.Aborted;
        }
    }

    public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _state = WebSocketState.Closed;
        }

        return Task.CompletedTask;
    }

    public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _state = WebSocketState.Closed;
        }

        return Task.CompletedTask;
    }

    public override void Dispose()
    {
        lock (_gate)
        {
            _state = WebSocketState.Closed;
        }

        _incoming.Writer.TryComplete();
    }

    public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
    {
        var (text, close) = await _incoming.Reader.ReadAsync(cancellationToken);
        if (close)
        {
            lock (_gate)
            {
                _state = WebSocketState.CloseReceived;
            }

            return new WebSocketReceiveResult(0, WebSocketMessageType.Close, endOfMessage: true);
        }

        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length > buffer.Count)
        {
            throw new InvalidOperationException("Messaggio di test più grande del buffer di ricezione.");
        }

        Array.Copy(bytes, 0, buffer.Array!, buffer.Offset, bytes.Length);
        return new WebSocketReceiveResult(bytes.Length, WebSocketMessageType.Text, endOfMessage: true);
    }

    public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
    {
        var copy = buffer.ToArray();
        lock (_gate)
        {
            if (messageType == WebSocketMessageType.Text)
            {
                _sentText.Add(Encoding.UTF8.GetString(copy));
            }
            else
            {
                _sentBinary.Add(copy);
            }
        }

        return Task.CompletedTask;
    }
}

internal static class TestWait
{
    public static async Task WaitUntilAsync(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw new XunitException("Condizione non soddisfatta entro il timeout.");
            }

            await Task.Delay(5);
        }
    }
}
