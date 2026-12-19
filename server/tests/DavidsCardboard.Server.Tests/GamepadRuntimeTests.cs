using DavidsCardboard.Core;
using DavidsCardboard.Server.Input;
using DavidsCardboard.Server.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DavidsCardboard.Server.Tests;

public sealed class GamepadRuntimeTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly ProfileStore _store;
    private readonly IOptions<ServerOptions> _options;
    private readonly RecordingGamepadSink _sink = new();
    private readonly GamepadRuntime _runtime;

    public GamepadRuntimeTests()
    {
        _options = Options.Create(new ServerOptions { ProfilePath = _temp.File("profile.json") });
        _store = new ProfileStore(_options, new TestHostEnvironment(), NullLogger<ProfileStore>.Instance);
        _runtime = new GamepadRuntime(_store, _sink, _options, NullLogger<GamepadRuntime>.Instance);
    }

    private static double Rad(double degrees) => degrees * Math.PI / 180.0;

    private static GamepadRuntime CreateRuntime(ProfileStore store, RecordingGamepadSink sink, Action<ServerOptions>? configure = null)
    {
        var options = new ServerOptions { ProfilePath = "unused.json" };
        configure?.Invoke(options);
        return new GamepadRuntime(store, sink, Options.Create(options), NullLogger<GamepadRuntime>.Instance);
    }

    public void Dispose()
    {
        _runtime.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public void Constructor_applies_neutral_state_and_starts_unpaused()
    {
        Assert.Single(_sink.Applied);
        AssertNeutral(_sink.Last);
        Assert.False(_runtime.IsPaused);
        Assert.Empty(_runtime.Snapshot.ActiveActions);
        Assert.True(_runtime.IsTokenBound("KeyW"));
        Assert.False(_runtime.IsTokenBound("KeyZ"));
    }

    [Fact]
    public void Pressing_and_releasing_a_bound_key_applies_gamepad_and_notifies()
    {
        var snapshots = new List<InputSnapshot>();
        _runtime.SnapshotChanged += snapshots.Add;

        _runtime.SetInput("KeyW", isDown: true);

        var pressed = _sink.Last;
        Assert.NotNull(pressed);
        Assert.Equal(1.0, pressed!.LeftStickY);
        Assert.Equal(new[] { "MoveForward" }, _runtime.Snapshot.ActiveActions);
        Assert.Single(snapshots);
        Assert.Same(_runtime.Snapshot, snapshots[0]);
        Assert.Equal(2, _sink.Applied.Count);

        _runtime.SetInput("KeyW", isDown: false);

        AssertNeutral(_sink.Last);
        Assert.Empty(_runtime.Snapshot.ActiveActions);
        Assert.Equal(2, snapshots.Count);
        Assert.Equal(3, _sink.Applied.Count);
    }

    [Fact]
    public void Key_auto_repeat_is_idempotent()
    {
        var events = 0;
        _runtime.SnapshotChanged += _ => events++;

        _runtime.SetInput("KeyW", isDown: true);
        _runtime.SetInput("KeyW", isDown: true);

        Assert.Equal(1, events);
        Assert.Equal(2, _sink.Applied.Count);
    }

    [Fact]
    public void Releasing_a_key_that_was_not_pressed_is_ignored()
    {
        var events = 0;
        _runtime.SnapshotChanged += _ => events++;

        _runtime.SetInput("KeyS", isDown: false);

        Assert.Equal(0, events);
        Assert.Single(_sink.Applied);
    }

    [Fact]
    public void Unbound_keys_keep_the_snapshot_neutral()
    {
        _runtime.SetInput("KeyZ", isDown: true);

        Assert.Empty(_runtime.Snapshot.ActiveActions);
        AssertNeutral(_runtime.Snapshot.Gamepad);
    }

    [Fact]
    public void Combined_actions_evaluate_movement_and_buttons_together()
    {
        _runtime.SetInput("KeyW", isDown: true);
        _runtime.SetInput("KeyD", isDown: true);
        _runtime.SetInput("Space", isDown: true);

        var pad = _runtime.Snapshot.Gamepad;
        Assert.Equal(0.7071, pad.LeftStickX, 4);
        Assert.Equal(0.7071, pad.LeftStickY, 4);
        Assert.True(pad.A);
        Assert.Equal(new[] { "MoveForward", "MoveRight", "Jump" }, _runtime.Snapshot.ActiveActions);
    }

    [Fact]
    public void ResetInputs_releases_everything_once()
    {
        var events = 0;
        _runtime.SnapshotChanged += _ => events++;
        _runtime.SetInput("KeyW", isDown: true);
        _runtime.SetInput("Space", isDown: true);
        events = 0;
        var appliedBefore = _sink.Applied.Count;

        _runtime.ResetInputs();

        AssertNeutral(_sink.Last);
        Assert.Empty(_runtime.Snapshot.ActiveActions);
        Assert.Equal(1, events);
        Assert.Equal(appliedBefore + 1, _sink.Applied.Count);

        _runtime.ResetInputs();
        Assert.Equal(1, events);
    }

    [Fact]
    public void Pause_releases_held_inputs_and_ignores_new_input_until_resumed()
    {
        var events = 0;
        _runtime.SnapshotChanged += _ => events++;
        _runtime.SetInput("KeyW", isDown: true);
        events = 0;

        Assert.True(_runtime.SetPaused(true));

        Assert.True(_runtime.IsPaused);
        AssertNeutral(_sink.Last);
        Assert.Empty(_runtime.Snapshot.ActiveActions);
        Assert.Equal(1, events);

        // In pausa nessun tasto viene registrato e il gamepad resta neutro.
        _runtime.SetInput("Space", isDown: true);
        _runtime.SetInput("KeyD", isDown: true);
        Assert.Equal(1, events);
        AssertNeutral(_sink.Last);
        Assert.Empty(_runtime.Snapshot.ActiveActions);

        Assert.False(_runtime.TogglePaused());
        Assert.False(_runtime.IsPaused);
        // La ripresa notifica subito lo stato neutro (il gamepad è stato rilasciato durante la pausa).
        Assert.Equal(2, events);
        AssertNeutral(_sink.Last);

        _runtime.SetInput("KeyD", isDown: true);
        Assert.Equal(1.0, _sink.Last!.LeftStickX);
        Assert.Equal(3, events);
    }

    [Fact]
    public void SetPaused_to_the_current_state_without_inputs_does_not_notify()
    {
        var events = 0;
        _runtime.SnapshotChanged += _ => events++;

        Assert.False(_runtime.SetPaused(false));
        Assert.Equal(0, events);
        Assert.Single(_sink.Applied);

        Assert.True(_runtime.SetPaused(true));
        Assert.Equal(1, events);
        Assert.True(_runtime.SetPaused(true));
        Assert.Equal(1, events);
    }

    [Fact]
    public void Suppression_respects_pause_capture_mode_and_profile_setting()
    {
        Assert.True(_runtime.ShouldSuppress("KeyW"));
        Assert.False(_runtime.ShouldSuppress("KeyZ"));

        _runtime.SetCaptureMode(true);
        Assert.True(_runtime.IsCaptureModeActive);
        Assert.False(_runtime.ShouldSuppress("KeyW"));

        _runtime.SetCaptureMode(false);
        Assert.False(_runtime.IsCaptureModeActive);
        Assert.True(_runtime.ShouldSuppress("KeyW"));

        _runtime.SetPaused(true);
        Assert.False(_runtime.ShouldSuppress("KeyW"));
        _runtime.SetPaused(false);
        Assert.True(_runtime.ShouldSuppress("KeyW"));

        var profile = DefaultProfile.Create();
        profile.Settings.SuppressBoundKeys = false;
        Assert.True(_store.TryUpdate(profile, out _, out var errors));
        Assert.Empty(errors);
        Assert.False(_runtime.ShouldSuppress("KeyW"));
        Assert.True(_runtime.IsTokenBound("KeyW"));
    }

    [Fact]
    public void Pausing_cancels_capture_mode_and_capture_cannot_be_enabled_while_paused()
    {
        _runtime.SetCaptureMode(true);
        Assert.True(_runtime.IsCaptureModeActive);

        _runtime.SetPaused(true);
        Assert.False(_runtime.IsCaptureModeActive);

        _runtime.SetCaptureMode(true);
        Assert.False(_runtime.IsCaptureModeActive);

        _runtime.SetPaused(false);
        _runtime.SetCaptureMode(true);
        Assert.True(_runtime.IsCaptureModeActive);
    }

    [Fact]
    public void Profile_change_reevaluates_keys_that_are_still_held()
    {
        var events = 0;
        _runtime.SnapshotChanged += _ => events++;
        _runtime.SetInput("KeyW", isDown: true);
        events = 0;

        var updated = DefaultProfile.Create();
        updated.Bindings["MoveForward"] = new List<string> { "KeyI" };
        Assert.True(_store.TryUpdate(updated, out _, out var errors));
        Assert.Empty(errors);

        // W non è più bindato: il runtime si è riallineato al nuovo profilo.
        AssertNeutral(_sink.Last);
        Assert.Empty(_runtime.Snapshot.ActiveActions);
        Assert.Equal(1, events);
        Assert.True(_runtime.IsTokenBound("KeyI"));
        Assert.False(_runtime.IsTokenBound("KeyW"));

        _runtime.SetInput("KeyI", isDown: true);
        Assert.Equal(1.0, _sink.Last!.LeftStickY);
    }

    [Fact]
    public void SyncProfile_with_the_same_instance_is_ignored()
    {
        var events = 0;
        _runtime.SnapshotChanged += _ => events++;
        _runtime.SetInput("KeyW", isDown: true);
        events = 0;
        var appliesBefore = _sink.Applied.Count;

        _runtime.SyncProfile(_store.Current);

        Assert.Equal(0, events);
        Assert.Equal(appliesBefore, _sink.Applied.Count);
    }

    [Fact]
    public void Dispose_unsubscribes_from_profile_changes_and_releases_the_gamepad()
    {
        var events = 0;
        _runtime.SnapshotChanged += _ => events++;
        _runtime.SetInput("KeyW", isDown: true);

        _runtime.Dispose();

        AssertNeutral(_sink.Last);
        var appliedAfterDispose = _sink.Applied.Count;
        var eventsAfterDispose = events;

        _store.Reset();
        Assert.Equal(appliedAfterDispose, _sink.Applied.Count);
        Assert.Equal(eventsAfterDispose, events);

        _runtime.Dispose(); // idempotente
        Assert.Equal(appliedAfterDispose, _sink.Applied.Count);
    }

    [Fact]
    public void Head_look_deflects_right_stick_then_auto_recenters_when_head_stops()
    {
        var events = 0;
        _runtime.SnapshotChanged += _ => events++;

        _runtime.ApplyHeadLook(Rad(13.5), 0);

        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickY);
        Assert.Equal(0.5, _sink.Last!.RightStickX);
        Assert.Equal(1, events);
        Assert.Equal(2, _sink.Applied.Count);

        // Quando la testa si ferma (nessun nuovo look per ~150 ms) lo stick torna da solo al centro.
        Assert.True(WaitFor(() => _runtime.Snapshot.Gamepad.RightStickX == 0.0));
        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickY);
        Assert.Equal(0.0, _sink.Last!.RightStickX);
        Assert.Equal(2, events);
        Assert.Equal(3, _sink.Applied.Count);
    }

    [Fact]
    public void Head_look_keeps_stick_deflected_while_head_keeps_moving()
    {
        for (var step = 0; step < 6; step++)
        {
            _runtime.ApplyHeadLook(Rad(5), 0);
            Thread.Sleep(40);
            Assert.True(_runtime.Snapshot.Gamepad.RightStickX > 0.0);
        }

        Assert.True(WaitFor(() => _runtime.Snapshot.Gamepad.RightStickX == 0.0));
    }

    [Fact]
    public void Head_look_auto_recenters_both_axes_when_head_stops()
    {
        _runtime.ApplyHeadLook(Rad(13.5), Rad(13.5));
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickY);

        Assert.True(WaitFor(() =>
            _runtime.Snapshot.Gamepad.RightStickX == 0.0 &&
            _runtime.Snapshot.Gamepad.RightStickY == 0.0));
    }

    [Fact]
    public void Head_look_tiny_sensor_jitter_does_not_block_auto_recenter()
    {
        _runtime.ApplyHeadLook(Rad(13.5), Rad(13.5));
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickY);

        // A testa ferma il sensore continua a inviare micro-delta: non devono tenere lo stick inclinato.
        var deadline = Environment.TickCount64 + 600;
        while (Environment.TickCount64 < deadline)
        {
            _runtime.ApplyHeadLook(Rad(0.01), Rad(-0.01));
            Thread.Sleep(25);
        }

        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickY);
    }

    [Fact]
    public void Head_look_slow_sensor_drift_does_not_keep_the_stick_deflected()
    {
        _runtime.ApplyHeadLook(Rad(13.5), Rad(13.5));
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickY);

        // Deriva lenta (~2.5°/s, sotto la soglia di movimento reale): lo stick deve tornare a 0,0.
        var deadline = Environment.TickCount64 + 600;
        while (Environment.TickCount64 < deadline)
        {
            _runtime.ApplyHeadLook(Rad(0.1), Rad(0.1));
            Thread.Sleep(40);
        }

        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickY);
    }

    [Fact]
    public void Head_look_after_auto_recenter_starts_from_center()
    {
        _runtime.ApplyHeadLook(Rad(13.5), 0);
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.True(WaitFor(() => _runtime.Snapshot.Gamepad.RightStickX == 0.0));

        _runtime.ApplyHeadLook(Rad(13.5), 0);

        // La posa è stata azzerata: la stessa inclinazione ridà +0.5, non +1.0.
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickX);
    }

    [Fact]
    public void Head_look_accumulates_deltas_and_clamps()
    {
        _runtime.ApplyHeadLook(Rad(10), 0);
        _runtime.ApplyHeadLook(Rad(10), 0);
        Assert.Equal(0.7826, _runtime.Snapshot.Gamepad.RightStickX);

        _runtime.ApplyHeadLook(Rad(20), 0);
        Assert.Equal(1.0, _runtime.Snapshot.Gamepad.RightStickX);

        // 40° - 80° = -40°: oltre il fondo scala negativo, clampato a -1.
        _runtime.ApplyHeadLook(-Rad(80), 0);
        Assert.Equal(-1.0, _runtime.Snapshot.Gamepad.RightStickX);
    }

    [Fact]
    public void Head_look_full_turn_returns_stick_to_center()
    {
        // 36 passi da 10 gradi: un giro completo riporta la testa alla direzione di partenza.
        for (var step = 0; step < 36; step++)
        {
            _runtime.ApplyHeadLook(Rad(10), 0);
        }

        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(0.0, _sink.Last!.RightStickX);
    }

    [Fact]
    public void Head_look_yaw_wraps_after_half_turn_like_a_compass()
    {
        _runtime.ApplyHeadLook(Rad(200), 0);

        // 200 gradi = -160 gradi sulla bussola: fondo scala a sinistra, non a destra.
        Assert.Equal(-1.0, _runtime.Snapshot.Gamepad.RightStickX);

        // Tornando indietro dello stesso angolo si torna al centro.
        _runtime.ApplyHeadLook(Rad(-200), 0);
        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickX);
    }

    [Fact]
    public void Head_look_pitch_up_and_back_returns_stick_to_center()
    {
        _runtime.ApplyHeadLook(0, Rad(85));
        Assert.Equal(1.0, _runtime.Snapshot.Gamepad.RightStickY);

        _runtime.ApplyHeadLook(0, Rad(-85));
        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickY);
    }

    [Fact]
    public void Head_look_respects_deadzone_and_non_finite_deltas()
    {
        var events = 0;
        _runtime.SnapshotChanged += _ => events++;
        var applied = _sink.Applied.Count;

        _runtime.ApplyHeadLook(Rad(1), Rad(-1));
        _runtime.ApplyHeadLook(double.NaN, 0);
        _runtime.ApplyHeadLook(0, double.PositiveInfinity);

        Assert.Equal(0, events);
        Assert.Equal(applied, _sink.Applied.Count);
        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickY);
    }

    [Fact]
    public void Head_look_respects_profile_invert_and_sensitivity_and_hot_reload()
    {
        _runtime.ApplyHeadLook(Rad(13.5), Rad(13.5));
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickY);

        var invertAndSlow = DefaultProfile.Create();
        invertAndSlow.Settings.InvertY = true;
        invertAndSlow.Settings.LookSensitivity = 0.5;
        Assert.True(_store.TryUpdate(invertAndSlow, out _, out var errors));
        Assert.Empty(errors);

        Assert.Equal(0.25, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(-0.25, _runtime.Snapshot.Gamepad.RightStickY);

        var fast = DefaultProfile.Create();
        fast.Settings.InvertY = false;
        fast.Settings.LookSensitivity = 2.0;
        Assert.True(_store.TryUpdate(fast, out _, out errors));
        Assert.Empty(errors);

        Assert.Equal(1.0, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(1.0, _runtime.Snapshot.Gamepad.RightStickY);
    }

    [Fact]
    public void Head_look_merges_with_keyboard_look_actions_and_clamps()
    {
        var profile = DefaultProfile.Create();
        profile.Bindings["LookRight"] = new List<string> { "KeyL" };
        profile.Bindings["LookUp"] = new List<string> { "KeyI" };
        profile.Settings.LookSensitivity = 0.5;
        Assert.True(_store.TryUpdate(profile, out _, out var errors));
        Assert.Empty(errors);

        _runtime.SetInput("KeyL", isDown: true);
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickX);

        _runtime.ApplyHeadLook(Rad(13.5), 0);
        Assert.Equal(0.75, _runtime.Snapshot.Gamepad.RightStickX);

        _runtime.SetInput("KeyL", isDown: false);
        Assert.Equal(0.25, _runtime.Snapshot.Gamepad.RightStickX);

        // Con sensibilità 1.0 tastiera (1.0) + testa (0.5) si sommano e vengono clampate a 1.0.
        var normal = DefaultProfile.Create();
        normal.Bindings["LookRight"] = new List<string> { "KeyL" };
        normal.Settings.LookSensitivity = 1.0;
        Assert.True(_store.TryUpdate(normal, out _, out errors));
        Assert.Empty(errors);
        _runtime.SetInput("KeyL", isDown: true);
        Assert.Equal(1.0, _runtime.Snapshot.Gamepad.RightStickX);
        _runtime.SetInput("KeyL", isDown: false);
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickX);
    }

    [Fact]
    public void Pause_clears_head_look_and_ignores_deltas()
    {
        var events = 0;
        _runtime.SnapshotChanged += _ => events++;
        _runtime.ApplyHeadLook(Rad(13.5), 0);
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickX);
        events = 0;

        Assert.True(_runtime.SetPaused(true));

        AssertNeutral(_sink.Last);
        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(1, events);

        _runtime.ApplyHeadLook(Rad(13.5), 0);
        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(1, events);

        Assert.False(_runtime.TogglePaused());
        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickX);

        _runtime.ApplyHeadLook(Rad(13.5), 0);
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickX);
    }

    [Fact]
    public void Recenter_resets_head_look_only_when_changed()
    {
        var events = 0;
        _runtime.SnapshotChanged += _ => events++;
        _runtime.ApplyHeadLook(Rad(13.5), 0);
        Assert.Equal(0.5, _runtime.Snapshot.Gamepad.RightStickX);
        events = 0;

        _runtime.RecenterHeadLook();

        Assert.Equal(0.0, _runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(0.0, _sink.Last!.RightStickX);
        Assert.Equal(1, events);

        _runtime.RecenterHeadLook();
        Assert.Equal(1, events);
    }

    [Fact]
    public void Head_look_disabled_by_option_is_ignored()
    {
        var sink = new RecordingGamepadSink();
        using var runtime = CreateRuntime(_store, sink, options => options.HeadLook = false);
        var events = 0;
        runtime.SnapshotChanged += _ => events++;

        Assert.False(runtime.HeadLookEnabled);

        runtime.ApplyHeadLook(Rad(13.5), 0);

        Assert.Equal(0.0, runtime.Snapshot.Gamepad.RightStickX);
        Assert.Equal(0, events);
        Assert.Single(sink.Applied);
    }

    [Fact]
    public void Constructor_rejects_null_dependencies()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new GamepadRuntime(null!, _sink, _options, NullLogger<GamepadRuntime>.Instance));
        Assert.Throws<ArgumentNullException>(() =>
            new GamepadRuntime(_store, null!, _options, NullLogger<GamepadRuntime>.Instance));
        Assert.Throws<ArgumentNullException>(() =>
            new GamepadRuntime(_store, _sink, null!, NullLogger<GamepadRuntime>.Instance));
        Assert.Throws<ArgumentNullException>(() =>
            new GamepadRuntime(_store, _sink, _options, null!));
    }

    private static bool WaitFor(Func<bool> condition, int timeoutMilliseconds = 2000)
    {
        var deadline = Environment.TickCount64 + timeoutMilliseconds;
        while (Environment.TickCount64 < deadline)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(10);
        }

        return condition();
    }

    private static void AssertNeutral(GamepadState? pad)
    {
        Assert.NotNull(pad);
        Assert.Equal(0.0, pad!.LeftStickX);
        Assert.Equal(0.0, pad.LeftStickY);
        Assert.Equal(0.0, pad.RightStickX);
        Assert.Equal(0.0, pad.RightStickY);
        Assert.Equal(0.0, pad.LeftTrigger);
        Assert.Equal(0.0, pad.RightTrigger);
        Assert.False(pad.A);
        Assert.False(pad.B);
        Assert.False(pad.X);
        Assert.False(pad.Y);
        Assert.False(pad.LeftShoulder);
        Assert.False(pad.RightShoulder);
        Assert.False(pad.Back);
        Assert.False(pad.Start);
    }
}
