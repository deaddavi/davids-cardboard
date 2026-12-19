using DavidsCardboard.Core;
using DavidsCardboard.Server.Output;
using DavidsCardboard.Server.Services;
using Microsoft.Extensions.Options;

namespace DavidsCardboard.Server.Input;

/// <summary>
/// Mantiene l'insieme dei tasti fisici premuti e la posa della testa (head tracking), ricalcola
/// azioni e gamepad a ogni evento e applica il risultato al gamepad virtuale. È l'unico punto in
/// cui il profilo incontra l'input.
/// </summary>
public sealed class GamepadRuntime : IDisposable
{
    // L'imbardata è circolare come una bussola: un giro completo (360 gradi) torna a 0.
    private const double FullTurnRadians = Math.PI * 2.0;
    // Il beccheggio fisico della testa arriva a ±90 gradi: non va troncato prima, altrimenti
    // tornando indietro la posa resta sfasata.
    private const double MaxHeadPitchRadians = Math.PI / 2.0;
    // Dopo questo tempo senza movimenti veri della testa lo stick destro torna al centro da solo.
    private const int HeadLookAutoRecenterMilliseconds = 150;
    // Il sensore invia micro-delta anche a testa ferma: la velocità angolare viene filtrata e solo
    // sopra questa soglia (°/s) conta come movimento vero. Tremolii, piccoli spostamenti e deriva
    // lenta restano "immobilità" e la posa viene azzerata a 0,0 comunque.
    private const double HeadLookMovingSpeedDegreesPerSecond = 12.0;
    private const int HeadLookSpeedSmoothingMilliseconds = 80;

    private readonly object _gate = new();
    private readonly HashSet<string> _activeInputs = new(StringComparer.Ordinal);
    private readonly ProfileStore _profiles;
    private readonly IGamepadSink _sink;
    private readonly ILogger<GamepadRuntime> _logger;
    private readonly bool _headLookEnabled;
    private readonly double _headLookMaxAngleDegrees;
    private readonly double _headLookDeadzoneDegrees;
    private readonly System.Threading.Timer _headLookIdleTimer;

    private BindingProfile _profile;
    private volatile InputSnapshot _snapshot = InputSnapshot.Neutral();
    private long _captureModeUntilTicks;
    private volatile bool _paused;
    private bool _disposed;
    private double _headYaw;
    private double _headPitch;
    private long _headLookLastRealMoveTicks;
    private long _headLookLastSampleTicks;
    private double _headLookVelocityYaw;
    private double _headLookVelocityPitch;
    private bool _headLookTimerArmed;

    /// <summary>Scattato quando lo stato delle azioni o del gamepad cambia (thread del hook o HTTP).</summary>
    public event Action<InputSnapshot>? SnapshotChanged;

    public InputSnapshot Snapshot => _snapshot;

    /// <summary>Vero se l'head tracking pilota lo stick destro analogico (opzione Server:HeadLook).</summary>
    public bool HeadLookEnabled => _headLookEnabled;

    public GamepadRuntime(
        ProfileStore profiles,
        IGamepadSink sink,
        IOptions<ServerOptions> options,
        ILogger<GamepadRuntime> logger)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _profiles = profiles;
        _sink = sink;
        _logger = logger;

        var settings = options.Value;
        _headLookEnabled = settings.HeadLook;
        _headLookMaxAngleDegrees = settings.HeadLookMaxAngleDegrees;
        _headLookDeadzoneDegrees = settings.HeadLookDeadzoneDegrees;
        _headLookIdleTimer = new System.Threading.Timer(_ => AutoRecenterHeadLook(), null, Timeout.Infinite, Timeout.Infinite);

        _profile = profiles.Current;
        _profiles.Changed += SyncProfile;
        _sink.Apply(GamepadState.Neutral());
    }

    /// <summary>Ricalcola lo stato quando cambia il profilo (anche con tasti ancora premuti).</summary>
    public void SyncProfile(BindingProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        InputSnapshot snapshot;
        lock (_gate)
        {
            if (ReferenceEquals(_profile, profile))
            {
                return;
            }

            _profile = profile;
            snapshot = EvaluateLocked();
            _snapshot = snapshot;
        }

        _sink.Apply(snapshot.Gamepad);
        SnapshotChanged?.Invoke(snapshot);
    }

    /// <summary>Registra pressione/rilascio di un tasto fisico. Gli auto-repeat sono idempotenti.</summary>
    public void SetInput(string token, bool isDown)
    {
        InputSnapshot snapshot;
        lock (_gate)
        {
            // In pausa il test dei binding è sospeso: i tasti non vengono registrati.
            if (_paused)
            {
                return;
            }

            var changed = isDown ? _activeInputs.Add(token) : _activeInputs.Remove(token);
            if (!changed)
            {
                return;
            }

            snapshot = EvaluateLocked();
            _snapshot = snapshot;
        }

        _sink.Apply(snapshot.Gamepad);
        SnapshotChanged?.Invoke(snapshot);
    }

    /// <summary>
    /// Accompagna un delta di orientamento della testa (radianti: dx imbardata positiva a destra,
    /// dy beccheggio positivo in alto) e aggiorna lo stick destro analogico. L'imbardata è circolare
    /// come una bussola (±180°): un giro completo riporta la posa a zero. Solo un movimento reale
    /// (velocità filtrata ≥ <see cref="HeadLookMovingSpeedDegreesPerSecond"/> °/s) rimanda il
    /// ritorno al centro: micro-spostamenti e rumore del sensore non tengono lo stick inclinato.
    /// Dopo <see cref="HeadLookAutoRecenterMilliseconds"/> ms senza movimenti veri la posa viene
    /// azzerata e lo stick torna da solo a 0, 0. Se lo stick non cambia (dentro la deadzone o già a
    /// fondo scala) non invia report né notifiche.
    /// </summary>
    public void ApplyHeadLook(double yawDeltaRadians, double pitchDeltaRadians)
    {
        if (!double.IsFinite(yawDeltaRadians) || !double.IsFinite(pitchDeltaRadians))
        {
            return;
        }

        InputSnapshot snapshot;
        lock (_gate)
        {
            if (_disposed || _paused || !_headLookEnabled)
            {
                return;
            }

            var now = Environment.TickCount64;
            var sampleMs = _headLookLastSampleTicks == 0
                ? HeadLookAutoRecenterMilliseconds
                : Math.Clamp(now - _headLookLastSampleTicks, 1, 1000);
            _headLookLastSampleTicks = now;
            var dtSeconds = sampleMs / 1000.0;
            var smoothing = 1.0 - Math.Exp(-(double)sampleMs / HeadLookSpeedSmoothingMilliseconds);
            _headLookVelocityYaw += smoothing * ((yawDeltaRadians / dtSeconds) - _headLookVelocityYaw);
            _headLookVelocityPitch += smoothing * ((pitchDeltaRadians / dtSeconds) - _headLookVelocityPitch);
            var speedDegrees = Math.Sqrt(
                (_headLookVelocityYaw * _headLookVelocityYaw) +
                (_headLookVelocityPitch * _headLookVelocityPitch)) * (180.0 / Math.PI);
            if (speedDegrees >= HeadLookMovingSpeedDegreesPerSecond)
            {
                _headLookLastRealMoveTicks = now;
            }

            _headYaw = WrapYaw(_headYaw + yawDeltaRadians);
            _headPitch = Math.Clamp(_headPitch + pitchDeltaRadians, -MaxHeadPitchRadians, MaxHeadPitchRadians);

            // Il timer controlla la posa: azzera se non ci sono stati movimenti veri negli ultimi
            // 150 ms. Non viene riarmato a ogni messaggio: altrimenti un flusso continuo di
            // micro-delta lo rimanderebbe all'infinito e la posa non si azzererebbe mai.
            if (!_headLookTimerArmed)
            {
                _headLookTimerArmed = true;
                _headLookIdleTimer.Change(HeadLookAutoRecenterMilliseconds, Timeout.Infinite);
            }

            var next = EvaluateLocked();
            if (SameRightStick(_snapshot, next))
            {
                return;
            }

            _snapshot = next;
            snapshot = next;
        }

        _sink.Apply(snapshot.Gamepad);
        SnapshotChanged?.Invoke(snapshot);
    }

    // Callback del timer: ricontrolla che la testa sia ferma da almeno 150 ms e, in tal caso,
    // azzera la posa. Se nel frattempo è arrivato un nuovo movimento, riarma il timer.
    private void AutoRecenterHeadLook()
    {
        InputSnapshot? snapshot = null;
        lock (_gate)
        {
            if (_disposed || _paused)
            {
                _headLookTimerArmed = false;
                return;
            }

            var elapsed = Environment.TickCount64 - _headLookLastRealMoveTicks;
            if (elapsed < HeadLookAutoRecenterMilliseconds)
            {
                _headLookIdleTimer.Change((int)(HeadLookAutoRecenterMilliseconds - elapsed), Timeout.Infinite);
                return;
            }

            _headLookTimerArmed = false;
            ResetHeadLookMotionLocked();
            if (_headYaw == 0.0 && _headPitch == 0.0)
            {
                return;
            }

            _headYaw = 0.0;
            _headPitch = 0.0;
            var next = EvaluateLocked();
            if (SameRightStick(_snapshot, next))
            {
                _snapshot = next;
                return;
            }

            _snapshot = next;
            snapshot = next;
        }

        _sink.Apply(snapshot.Gamepad);
        SnapshotChanged?.Invoke(snapshot);
    }

    /// <summary>Ricalibra il centro dello stick destro sulla posa attuale della testa.</summary>
    public void RecenterHeadLook()
    {
        InputSnapshot snapshot;
        lock (_gate)
        {
            if (!_disposed)
            {
                _headLookIdleTimer.Change(Timeout.Infinite, Timeout.Infinite);
            }

            _headLookTimerArmed = false;
            ResetHeadLookMotionLocked();
            if (_headYaw == 0.0 && _headPitch == 0.0)
            {
                return;
            }

            _headYaw = 0.0;
            _headPitch = 0.0;
            var next = EvaluateLocked();
            if (SameRightStick(_snapshot, next))
            {
                _snapshot = next;
                return;
            }

            _snapshot = next;
            snapshot = next;
        }

        _sink.Apply(snapshot.Gamepad);
        SnapshotChanged?.Invoke(snapshot);
    }

    /// <summary>Rilascia tutti i tasti (chiusura server, cambio profilo da sorgenti esterne).</summary>
    public void ResetInputs()
    {
        InputSnapshot snapshot;
        lock (_gate)
        {
            if (_activeInputs.Count == 0)
            {
                return;
            }

            _activeInputs.Clear();
            snapshot = EvaluateLocked();
            _snapshot = snapshot;
        }

        _sink.Apply(snapshot.Gamepad);
        SnapshotChanged?.Invoke(snapshot);
    }

    /// <summary>Vero se il tasto è assegnato a un'azione nel profilo corrente.</summary>
    public bool IsTokenBound(string token)
    {
        var profile = Volatile.Read(ref _profile);
        foreach (var keys in profile.Bindings.Values)
        {
            if (keys.Contains(token, StringComparer.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Vero mentre il test dei binding è in pausa: i tasti arrivano direttamente al PC,
    /// il gamepad virtuale resta neutro e l'head tracking (stick destro e mouse look) è sospeso.
    /// </summary>
    public bool IsPaused => _paused;

    /// <summary>
    /// Mette in pausa (o riprende) il test dei binding diagnostico. Alla pausa rilascia tutti i
    /// tasti registrati, azzera il gamepad e la posa della testa e annulla l'eventuale modalità ascolto.
    /// </summary>
    public bool SetPaused(bool paused)
    {
        InputSnapshot snapshot;
        lock (_gate)
        {
            var changed = _paused != paused;
            _paused = paused;
            if (paused)
            {
                Volatile.Write(ref _captureModeUntilTicks, 0L);
            }

            var hadInputs = _activeInputs.Count > 0;
            var hadHeadLook = _headYaw != 0.0 || _headPitch != 0.0;
            _activeInputs.Clear();
            _headYaw = 0.0;
            _headPitch = 0.0;
            ResetHeadLookMotionLocked();
            if (!_disposed)
            {
                _headLookIdleTimer.Change(Timeout.Infinite, Timeout.Infinite);
            }

            _headLookTimerArmed = false;
            if (!changed && !hadInputs && !hadHeadLook)
            {
                return _paused;
            }

            snapshot = EvaluateLocked();
            _snapshot = snapshot;
        }

        _sink.Apply(snapshot.Gamepad);
        SnapshotChanged?.Invoke(snapshot);
        return _paused;
    }

    /// <summary>Inverte lo stato di pausa e restituisce il nuovo valore.</summary>
    public bool TogglePaused() => SetPaused(!_paused);

    /// <summary>
    /// Sospende temporaneamente la soppressione dei tasti (max 15 secondi) mentre l'editor
    /// della dashboard è in ascolto: così il browser riceve il tasto che l'utente vuole bindare.
    /// </summary>
    public void SetCaptureMode(bool active)
    {
        var until = active && !_paused ? DateTime.UtcNow.AddSeconds(15).Ticks : 0L;
        Volatile.Write(ref _captureModeUntilTicks, until);
    }

    public bool IsCaptureModeActive
    {
        get
        {
            var until = Volatile.Read(ref _captureModeUntilTicks);
            return until != 0 && DateTime.UtcNow.Ticks < until;
        }
    }

    /// <summary>Vero se il tasto va inghiottito per non arrivare anche al gioco come tasto grezzo.</summary>
    public bool ShouldSuppress(string token)
    {
        if (_paused || IsCaptureModeActive)
        {
            return false;
        }

        var profile = Volatile.Read(ref _profile);
        return profile.Settings.SuppressBoundKeys && IsTokenBound(token);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _headLookIdleTimer.Dispose();
        }

        _profiles.Changed -= SyncProfile;
        try
        {
            _sink.Apply(GamepadState.Neutral());
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Impossibile azzerare il gamepad in chiusura.");
        }
    }

    // Azzera il filtro di velocità: il prossimo campione riparte da zero, come se fosse il primo.
    private void ResetHeadLookMotionLocked()
    {
        _headLookLastSampleTicks = 0;
        _headLookVelocityYaw = 0.0;
        _headLookVelocityPitch = 0.0;
    }

    // Valuta il profilo con i tasti premuti e somma l'eventuale stick destro dell'head tracking.
    private InputSnapshot EvaluateLocked()
    {
        var snapshot = BindingEngine.Evaluate(_profile, _activeInputs);
        if (_headYaw == 0.0 && _headPitch == 0.0)
        {
            return snapshot;
        }

        var settings = _profile.Settings ?? new ProfileSettings();
        var (headX, headY) = HeadLookMapper.ToRightStick(
            _headYaw,
            _headPitch,
            _headLookMaxAngleDegrees,
            _headLookDeadzoneDegrees,
            settings.LookSensitivity,
            settings.InvertY);

        var pad = snapshot.Gamepad;
        pad.RightStickX = MergeAxis(pad.RightStickX, headX);
        pad.RightStickY = MergeAxis(pad.RightStickY, headY);
        return new InputSnapshot { ActiveActions = snapshot.ActiveActions, Gamepad = pad };
    }

    // Avvolge l'imbardata in (-180, +180] gradi: la posa è una direzione di bussola, non una
    // somma illimitata. Così un giro completo torna a zero e non lascia uno sfasamento.
    private static double WrapYaw(double radians)
    {
        var wrapped = radians % FullTurnRadians;
        if (wrapped > Math.PI)
        {
            wrapped -= FullTurnRadians;
        }
        else if (wrapped <= -Math.PI)
        {
            wrapped += FullTurnRadians;
        }

        return wrapped;
    }

    private static double MergeAxis(double keyboard, double head)
    {
        var merged = Math.Clamp(keyboard + head, -1.0, 1.0);
        var rounded = Math.Round(merged, 4, MidpointRounding.AwayFromZero);
        return rounded == 0.0 ? 0.0 : rounded;
    }

    private static bool SameRightStick(InputSnapshot first, InputSnapshot second) =>
        first.Gamepad.RightStickX == second.Gamepad.RightStickX &&
        first.Gamepad.RightStickY == second.Gamepad.RightStickY;
}
