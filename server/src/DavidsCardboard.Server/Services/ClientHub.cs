using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using DavidsCardboard.Core;
using DavidsCardboard.Server.Input;
using DavidsCardboard.Server.Output;
using Microsoft.Extensions.Options;

namespace DavidsCardboard.Server.Services;

/// <summary>
/// Gestisce le connessioni WebSocket (client visore Android + dashboard di monitoraggio)
/// e fa da ponte fra stato del binding, gamepad virtuale e stream video.
/// </summary>
public sealed class ClientHub : IDisposable
{
    private const string ServerName = "David's Cardboard";
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(2);
    private static readonly string Version =
        typeof(ClientHub).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";

    private sealed class Session
    {
        public required Guid Id { get; init; }
        public required WebSocket Socket { get; init; }
        public required string Role { get; init; }
        public required string Remote { get; init; }
        public SemaphoreSlim SendLock { get; } = new(1, 1);
        public CancellationTokenSource Cancellation { get; } = new();

        // Un solo frame in attesa per sessione: se il client è indietro il frame vecchio viene
        // sostituito dall'ultimo, così lo streaming non accumula ritardo.
        public Channel<byte[]> Frames { get; } = Channel.CreateBounded<byte[]>(
            new BoundedChannelOptions(1)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest,
            });

        public Task SenderTask { get; set; } = Task.CompletedTask;
    }

    private readonly ConcurrentDictionary<Guid, Session> _sessions = new();
    private readonly ProfileStore _profiles;
    private readonly GamepadRuntime _runtime;
    private readonly IGamepadSink _sink;
    private readonly KeyboardHook _hook;
    private readonly MouseHook _mouseHook;
    private readonly StreamStats _stats;
    private readonly MouseMover _mouse;
    private readonly SbsSettingsStore _sbs;
    private readonly StreamSettingsStore _streamSettings;
    private readonly string _processPriority;
    private readonly ServerOptions _options;
    private readonly ILogger<ClientHub> _logger;
    private readonly IDisposable _stoppingRegistration;
    private bool _disposed;

    public ClientHub(
        ProfileStore profiles,
        GamepadRuntime runtime,
        IGamepadSink sink,
        KeyboardHook hook,
        MouseHook mouseHook,
        StreamStats stats,
        MouseMover mouse,
        SbsSettingsStore sbs,
        StreamSettingsStore streamSettings,
        IHostApplicationLifetime lifetime,
        IOptions<ServerOptions> options,
        ILogger<ClientHub> logger)
    {
        _profiles = profiles;
        _runtime = runtime;
        _sink = sink;
        _hook = hook;
        _mouseHook = mouseHook;
        _stats = stats;
        _mouse = mouse;
        _sbs = sbs;
        _streamSettings = streamSettings;
        _processPriority = ReadProcessPriority();
        _options = options.Value;
        _logger = logger;

        _runtime.SnapshotChanged += OnSnapshotChanged;
        _profiles.Changed += OnProfileChanged;
        _sbs.Changed += OnSbsChanged;
        _streamSettings.Changed += OnStreamSettingsChanged;

        // Kestrel, durante l'arresto, aspetta la chiusura delle connessioni attive (WebSocket
        // comprese) fino allo ShutdownTimeout. Le chiudiamo subito all'inizio dello stop, così
        // il server (e la voce Esci della system tray) termina in pochi istanti.
        _stoppingRegistration = lifetime.ApplicationStopping.Register(CloseAllSessions);
    }

    private static string ReadProcessPriority()
    {
        try
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            return process.PriorityClass.ToString();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return "Unknown";
        }
    }

    public int StreamClientCount =>
        _sessions.Values.Count(s => s.Role == "client" && s.Socket.State == WebSocketState.Open);

    public ServerStatusDto BuildStatus()
    {
        var sessions = _sessions.Values.ToArray();
        var streamClients = sessions.Count(s => s.Role == "client");
        return new ServerStatusDto(
            Version: Version,
            KeyboardHookActive: _hook.IsActive,
            KeyboardHookError: _hook.LastError,
            MouseHookActive: _mouseHook.IsActive,
            MouseHookError: _mouseHook.LastError,
            GamepadAvailable: _sink.IsAvailable,
            GamepadName: _sink.Name,
            GamepadError: _sink.Error,
            MouseLookEnabled: _mouse.Enabled,
            HeadLookEnabled: _runtime.HeadLookEnabled,
            StreamingEnabled: _options.EnableScreenStream,
            SessionCount: sessions.Length,
            StreamClientCount: streamClients,
            ClientConnected: streamClients > 0,
            MonitorConnected: sessions.Any(s => s.Role == "monitor"),
            StreamFps: _stats.Fps,
            FrameWidth: _stats.FrameWidth,
            FrameHeight: _stats.FrameHeight,
            ProfileName: _profiles.Current.Name,
            ProfileStoragePath: _profiles.StoragePath,
            Paused: _runtime.IsPaused,
            StreamCodec: _streamSettings.Current.ToToken(),
            FrameBytes: _stats.FrameBytes,
            StreamBitrateMbps: _stats.BitrateMbps,
            ProcessPriority: _processPriority);
    }

    public async Task HandleSocketAsync(WebSocket socket, string? role, string remote, CancellationToken requestAborted)
    {
        var normalizedRole = string.Equals(role, "client", StringComparison.OrdinalIgnoreCase) ? "client" : "monitor";
        var session = new Session
        {
            Id = Guid.NewGuid(),
            Socket = socket,
            Role = normalizedRole,
            Remote = remote,
        };

        _sessions[session.Id] = session;
        _logger.LogInformation("Connessione {Role} da {Remote} (sessioni attive: {Count}).", normalizedRole, remote, _sessions.Count);

        if (normalizedRole == "client")
        {
            session.SenderTask = Task.Run(() => RunFrameSenderAsync(session), CancellationToken.None);
        }

        // Il nuovo arrivato (e tutti gli altri) ricevono subito lo stato completo e il layout SBS.
        BroadcastState();
        _ = SendTextFireAndForgetAsync(session, SerializeSbs());

        var buffer = new byte[4096];
        var messageBuffer = new MemoryStream(4096);

        try
        {
            while (socket.State == WebSocketState.Open && !requestAborted.IsCancellationRequested)
            {
                var result = await socket.ReceiveAsync(buffer, requestAborted);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }

                if (result.MessageType != WebSocketMessageType.Text)
                {
                    continue;
                }

                messageBuffer.SetLength(0);
                messageBuffer.Write(buffer, 0, result.Count);
                while (!result.EndOfMessage && messageBuffer.Length < 64 * 1024)
                {
                    result = await socket.ReceiveAsync(buffer, requestAborted);
                    if (result.MessageType != WebSocketMessageType.Text)
                    {
                        break;
                    }

                    messageBuffer.Write(buffer, 0, result.Count);
                }

                if (result.EndOfMessage && messageBuffer.Length > 0 && messageBuffer.Length < 64 * 1024)
                {
                    var text = Encoding.UTF8.GetString(messageBuffer.GetBuffer(), 0, (int)messageBuffer.Length);
                    await HandleTextMessageAsync(session, text, requestAborted);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Chiusura normale della richiesta HTTP.
        }
        catch (WebSocketException ex)
        {
            _logger.LogDebug("WebSocket {Id} interrotta: {Message}", session.Id, ex.Message);
        }
        catch (ObjectDisposedException)
        {
            // Sessione già terminata da un invio fallito.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Errore imprevisto sulla WebSocket {Id}.", session.Id);
        }
        finally
        {
            await UnregisterAsync(session);
        }
    }

    /// <summary>
    /// Accoda l'ultimo frame JPEG a ogni client visore senza bloccare la cattura.
    /// Restituisce quanti client hanno ricevuto il frame in coda.
    /// </summary>
    public int BroadcastFrame(byte[] frame)
    {
        var delivered = 0;
        foreach (var session in _sessions.Values)
        {
            if (session.Role == "client" &&
                session.Socket.State == WebSocketState.Open &&
                session.Frames.Writer.TryWrite(frame))
            {
                delivered++;
            }
        }

        return delivered;
    }

    /// <summary>
    /// Invia in sequenza i frame accodati per questa sessione, fuori dal loop di cattura.
    /// Un lock di invio occupato fa solo saltare il frame corrente; un errore della socket chiude la sessione.
    /// </summary>
    private async Task RunFrameSenderAsync(Session session)
    {
        try
        {
            await foreach (var frame in session.Frames.Reader.ReadAllAsync(session.Cancellation.Token))
            {
                if (session.Socket.State != WebSocketState.Open)
                {
                    break;
                }

                if (!await session.SendLock.WaitAsync(SendTimeout, session.Cancellation.Token))
                {
                    continue;
                }

                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(session.Cancellation.Token);
                    timeout.CancelAfter(SendTimeout);
                    await session.Socket.SendAsync(frame, WebSocketMessageType.Binary, endOfMessage: true, timeout.Token);
                }
                catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException)
                {
                    if (!session.Cancellation.IsCancellationRequested)
                    {
                        _logger.LogDebug("Invio frame fallito verso {Remote}: {Message}", session.Remote, ex.Message);
                    }

                    AbortSession(session);
                    break;
                }
                finally
                {
                    session.SendLock.Release();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Sessione terminata.
        }
        catch (ChannelClosedException)
        {
            // Canale chiuso alla disconnessione.
        }
        catch (Exception ex)
        {
            _logger.LogDebug("Sender frame terminato per {Remote}: {Message}", session.Remote, ex.Message);
            AbortSession(session);
        }
    }

    private async Task HandleTextMessageAsync(Session session, string text, CancellationToken cancellationToken)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("type", out var typeElement) ||
                typeElement.ValueKind != JsonValueKind.String)
            {
                return;
            }

            switch (typeElement.GetString())
            {
                case "look":
                    // In pausa il test dei binding è sospeso: anche l'head tracking resta fermo.
                    if (_runtime.IsPaused || (!_options.HeadLook && !_options.MouseLook))
                    {
                        return;
                    }

                    if (TryGetFiniteNumber(root, "dx", out var dx) && TryGetFiniteNumber(root, "dy", out var dy))
                    {
                        // Limitiamo i salti anomali (riconnessione sensore, frame perso).
                        var clampedDx = Math.Clamp(dx, -0.5, 0.5);
                        var clampedDy = Math.Clamp(dy, -0.5, 0.5);
                        if (_options.HeadLook)
                        {
                            _runtime.ApplyHeadLook(clampedDx, clampedDy);
                        }

                        if (_options.MouseLook)
                        {
                            _mouse.ApplyLookRadians(clampedDx, clampedDy);
                        }
                    }

                    break;

                case "lookRecenter":
                    // Ricalibra il centro dello stick destro sulla posa attuale della testa
                    // (pulsante Ricentra nell'HUD, riconnessione o ripresa dalla pausa).
                    _runtime.RecenterHeadLook();
                    break;

                case "ping":
                    var t = root.TryGetProperty("t", out var tElement) ? tElement.GetRawText() : "0";
                    await SendTextAsync(session, $"{{\"type\":\"pong\",\"t\":{t}}}", cancellationToken);
                    break;

                case "requestState":
                    var state = SerializeState();
                    if (state is not null)
                    {
                        await SendTextAsync(session, state, cancellationToken);
                    }

                    await SendTextAsync(session, SerializeSbs(), cancellationToken);
                    break;

                case "sbs":
                    // Il visore propone il proprio layout (regolazioni da HUD/app): il server valida,
                    // salva e lo ridistribuisce a dashboard e visori con lo stesso messaggio "sbs".
                    var scale = TryGetFiniteNumber(root, "scale", out var requestedScale) ? requestedScale : (double?)null;
                    var distance = TryGetFiniteNumber(root, "distance", out var requestedDistance) ? requestedDistance : (double?)null;
                    if (scale.HasValue || distance.HasValue)
                    {
                        _sbs.Update(scale, distance);
                    }

                    break;
            }
        }
        catch (JsonException)
        {
            _logger.LogDebug("Messaggio WebSocket non JSON da {Remote}.", session.Remote);
        }
    }

    private static bool TryGetFiniteNumber(JsonElement root, string name, out double value)
    {
        value = 0;
        return root.TryGetProperty(name, out var element) &&
               element.ValueKind == JsonValueKind.Number &&
               element.TryGetDouble(out value) &&
               double.IsFinite(value);
    }

    private void OnSnapshotChanged(InputSnapshot snapshot) => BroadcastState();

    private void OnProfileChanged(BindingProfile profile)
    {
        // Di norma il runtime ha già applicato il profilo; questa chiamata rende l'ordine irrilevante.
        _runtime.SyncProfile(profile);
        BroadcastState();
    }

    private void OnStreamSettingsChanged(StreamCodec codec) => BroadcastState();

    private void OnSbsChanged(SbsSettings settings)
    {
        if (_disposed)
        {
            return;
        }

        var message = SerializeSbs();
        foreach (var session in _sessions.Values)
        {
            _ = SendTextFireAndForgetAsync(session, message);
        }
    }

    private string SerializeSbs()
    {
        var current = _sbs.Current;
        return JsonSerializer.Serialize(new SbsMessage("sbs", current.Scale, current.Distance), CardboardJson.Options);
    }

    private void BroadcastState()
    {
        if (_disposed)
        {
            return;
        }

        var state = SerializeState();
        if (state is null)
        {
            return;
        }

        foreach (var session in _sessions.Values)
        {
            _ = SendTextFireAndForgetAsync(session, state);
        }
    }

    private string? SerializeState()
    {
        try
        {
            var message = new StateMessage(
                Type: "state",
                Server: ServerName,
                Version: Version,
                Status: BuildStatus(),
                Snapshot: _runtime.Snapshot,
                Profile: _profiles.Current);
            return JsonSerializer.Serialize(message, CardboardJson.Options);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Impossibile serializzare lo stato del server.");
            return null;
        }
    }

    private async Task SendTextFireAndForgetAsync(Session session, string text)
    {
        try
        {
            await SendTextAsync(session, text, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogDebug("Broadcast di stato fallito verso {Remote}: {Message}", session.Remote, ex.Message);
        }
    }

    private async Task SendTextAsync(Session session, string text, CancellationToken cancellationToken)
    {
        if (session.Socket.State != WebSocketState.Open)
        {
            return;
        }

        if (!await session.SendLock.WaitAsync(SendTimeout, cancellationToken))
        {
            return;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, session.Cancellation.Token);
            timeout.CancelAfter(SendTimeout);
            var bytes = Encoding.UTF8.GetBytes(text);
            await session.Socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, timeout.Token);
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            AbortSession(session);
            throw;
        }
        finally
        {
            session.SendLock.Release();
        }
    }

    private void AbortSession(Session session)
    {
        _sessions.TryRemove(session.Id, out _);
        try
        {
            session.Cancellation.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            session.Socket.Abort();
        }
        catch (Exception)
        {
            // La socket potrebbe essere già chiusa.
        }
    }

    private async Task UnregisterAsync(Session session)
    {
        var removed = _sessions.TryRemove(session.Id, out _);

        try
        {
            if (session.Socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
                await session.Socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", timeout.Token);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
        }
        finally
        {
            session.Frames.Writer.TryComplete();
            session.Cancellation.Cancel();
        }

        try
        {
            await session.SenderTask;
        }
        catch (Exception)
        {
            // Il sender registra già l'eventuale errore.
        }

        if (removed)
        {
            _logger.LogInformation("Connessione {Role} da {Remote} chiusa (sessioni attive: {Count}).", session.Role, session.Remote, _sessions.Count);
            BroadcastState();
        }
    }

    private void CloseAllSessions()
    {
        var count = _sessions.Count;
        if (count > 0)
        {
            _logger.LogInformation(
                count == 1
                    ? "Arresto del server: chiusura di 1 sessione WebSocket attiva."
                    : $"Arresto del server: chiusura di {count} sessioni WebSocket attive.");
        }

        foreach (var session in _sessions.Values)
        {
            AbortSession(session);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stoppingRegistration.Dispose();
        _runtime.SnapshotChanged -= OnSnapshotChanged;
        _profiles.Changed -= OnProfileChanged;
        _sbs.Changed -= OnSbsChanged;
        _streamSettings.Changed -= OnStreamSettingsChanged;

        CloseAllSessions();
    }
}
