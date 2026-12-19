using DavidsCardboard.Core;
using DavidsCardboard.Server.Output;
using DavidsCardboard.Server.Services;

namespace DavidsCardboard.Server.Input;

/// <summary>
/// Mantiene l'insieme dei tasti fisici premuti, ricalcola azioni e gamepad a ogni evento
/// e applica il risultato al gamepad virtuale. È l'unico punto in cui il profilo incontra l'input.
/// </summary>
public sealed class GamepadRuntime : IDisposable
{
    private readonly object _gate = new();
    private readonly HashSet<string> _activeInputs = new(StringComparer.Ordinal);
    private readonly ProfileStore _profiles;
    private readonly IGamepadSink _sink;
    private readonly ILogger<GamepadRuntime> _logger;

    private BindingProfile _profile;
    private volatile InputSnapshot _snapshot = InputSnapshot.Neutral();
    private long _captureModeUntilTicks;
    private volatile bool _paused;
    private bool _disposed;

    /// <summary>Scattato quando lo stato delle azioni o del gamepad cambia (thread del hook o HTTP).</summary>
    public event Action<InputSnapshot>? SnapshotChanged;

    public InputSnapshot Snapshot => _snapshot;

    public GamepadRuntime(ProfileStore profiles, IGamepadSink sink, ILogger<GamepadRuntime> logger)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(logger);

        _profiles = profiles;
        _sink = sink;
        _logger = logger;
        _profile = profiles.Current;
        _profiles.Changed += SyncProfile;
        _sink.Apply(GamepadState.Neutral());
    }

    /// <summary>Ricalcola lo stato quando cambia il profilo (anche con tasti ancora premuti).</summary>
    public void SyncProfile(BindingProfile profile)
    {
        InputSnapshot snapshot;
        lock (_gate)
        {
            if (ReferenceEquals(_profile, profile))
            {
                return;
            }

            _profile = profile;
            snapshot = BindingEngine.Evaluate(_profile, _activeInputs);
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

            snapshot = BindingEngine.Evaluate(_profile, _activeInputs);
            _snapshot = snapshot;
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
            snapshot = BindingEngine.Evaluate(_profile, _activeInputs);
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
    /// il gamepad virtuale resta neutro e il mouse look è sospeso.
    /// </summary>
    public bool IsPaused => _paused;

    /// <summary>
    /// Mette in pausa (o riprende) il test dei binding diagnostico. Alla pausa rilascia tutti i
    /// tasti registrati, azzera il gamepad e annulla l'eventuale modalità ascolto.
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
            _activeInputs.Clear();
            if (!changed && !hadInputs)
            {
                return _paused;
            }

            snapshot = BindingEngine.Evaluate(_profile, _activeInputs);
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
        if (_disposed)
        {
            return;
        }

        _disposed = true;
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
}
