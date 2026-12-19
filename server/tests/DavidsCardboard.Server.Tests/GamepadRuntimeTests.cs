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
    private readonly RecordingGamepadSink _sink = new();
    private readonly GamepadRuntime _runtime;

    public GamepadRuntimeTests()
    {
        var options = Options.Create(new ServerOptions { ProfilePath = _temp.File("profile.json") });
        _store = new ProfileStore(options, new TestHostEnvironment(), NullLogger<ProfileStore>.Instance);
        _runtime = new GamepadRuntime(_store, _sink, NullLogger<GamepadRuntime>.Instance);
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
    public void Constructor_rejects_null_dependencies()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new GamepadRuntime(null!, _sink, NullLogger<GamepadRuntime>.Instance));
        Assert.Throws<ArgumentNullException>(() =>
            new GamepadRuntime(_store, null!, NullLogger<GamepadRuntime>.Instance));
        Assert.Throws<ArgumentNullException>(() =>
            new GamepadRuntime(_store, _sink, null!));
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
