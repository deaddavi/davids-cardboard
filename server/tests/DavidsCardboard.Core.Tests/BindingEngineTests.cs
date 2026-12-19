using System.Text.Json;
using DavidsCardboard.Core;
using Xunit;

namespace DavidsCardboard.Core.Tests;

public class BindingEngineTests
{
    private static InputSnapshot Press(BindingProfile profile, params string[] keys)
    {
        var active = new HashSet<string>(keys, StringComparer.Ordinal);
        return BindingEngine.Evaluate(profile, active);
    }

    [Fact]
    public void Default_profile_is_loaded_from_shared_json()
    {
        var profile = DefaultProfile.Create();

        Assert.Equal("WASD Classico", profile.Name);
        Assert.Equal(1, profile.SchemaVersion);
        Assert.Equal(new[] { "KeyW", "ArrowUp" }, profile.KeysFor(GameAction.MoveForward));
        Assert.Equal(new[] { "KeyA", "ArrowLeft" }, profile.KeysFor(GameAction.MoveLeft));
        Assert.Equal(new[] { "KeyS", "ArrowDown" }, profile.KeysFor(GameAction.MoveBack));
        Assert.Equal(new[] { "KeyD", "ArrowRight" }, profile.KeysFor(GameAction.MoveRight));
        Assert.Equal(16, profile.Bindings.Count);
        Assert.True(ProfileValidator.TryNormalize(profile, out _, out var errors));
        Assert.Empty(errors);
    }

    [Fact]
    public void Default_profile_is_a_fresh_copy_each_time()
    {
        var first = DefaultProfile.Create();
        first.Bindings["MoveForward"].Clear();

        var second = DefaultProfile.Create();
        Assert.Equal(new[] { "KeyW", "ArrowUp" }, second.KeysFor(GameAction.MoveForward));
    }

    [Theory]
    [InlineData(new[] { "KeyW" }, 0.0, 1.0)]
    [InlineData(new[] { "KeyS" }, 0.0, -1.0)]
    [InlineData(new[] { "KeyA" }, -1.0, 0.0)]
    [InlineData(new[] { "KeyD" }, 1.0, 0.0)]
    [InlineData(new[] { "ArrowUp" }, 0.0, 1.0)]
    [InlineData(new[] { "ArrowLeft" }, -1.0, 0.0)]
    [InlineData(new[] { "KeyW", "KeyS" }, 0.0, 0.0)]
    [InlineData(new[] { "KeyA", "KeyD" }, 0.0, 0.0)]
    public void Wasd_drive_left_stick(string[] keys, double expectedX, double expectedY)
    {
        var snapshot = Press(DefaultProfile.Create(), keys);

        Assert.Equal(expectedX, snapshot.Gamepad.LeftStickX, 4);
        Assert.Equal(expectedY, snapshot.Gamepad.LeftStickY, 4);
    }

    [Fact]
    public void Diagonal_movement_is_normalized_so_it_is_not_faster()
    {
        var snapshot = Press(DefaultProfile.Create(), "KeyW", "KeyD");

        Assert.Equal(0.7071, snapshot.Gamepad.LeftStickX, 4);
        Assert.Equal(0.7071, snapshot.Gamepad.LeftStickY, 4);
        var magnitude = Math.Sqrt(
            snapshot.Gamepad.LeftStickX * snapshot.Gamepad.LeftStickX +
            snapshot.Gamepad.LeftStickY * snapshot.Gamepad.LeftStickY);
        Assert.InRange(magnitude, 0.999, 1.001);
    }

    [Fact]
    public void Opposite_directions_cancel_on_their_axis_while_the_third_key_stays()
    {
        // W + A + S: avanti e indietro si annullano, resta solo sinistra a fondo scala.
        var snapshot = Press(DefaultProfile.Create(), "KeyW", "KeyA", "KeyS");

        Assert.Equal(-1.0, snapshot.Gamepad.LeftStickX, 4);
        Assert.Equal(0.0, snapshot.Gamepad.LeftStickY, 4);
    }

    [Fact]
    public void Active_actions_are_reported_in_catalog_order()
    {
        var snapshot = Press(DefaultProfile.Create(), "Space", "KeyD", "KeyW");

        Assert.Equal(
            new[] { "MoveForward", "MoveRight", "Jump" },
            snapshot.ActiveActions);
    }

    [Fact]
    public void Unbound_keys_produce_a_neutral_snapshot()
    {
        var snapshot = Press(DefaultProfile.Create(), "KeyZ", "F8", "Digit5");

        Assert.Empty(snapshot.ActiveActions);
        Assert.Equal(0.0, snapshot.Gamepad.LeftStickX);
        Assert.Equal(0.0, snapshot.Gamepad.LeftStickY);
        Assert.False(snapshot.Gamepad.A);
        Assert.False(snapshot.Gamepad.RightTrigger > 0);
    }

    [Theory]
    [InlineData("Space", "A")]
    [InlineData("ControlLeft", "B")]
    [InlineData("KeyE", "X")]
    [InlineData("KeyR", "Y")]
    [InlineData("ShiftLeft", "LeftShoulder")]
    [InlineData("Escape", "Start")]
    public void Action_keys_map_to_gamepad_buttons(string key, string expectedButton)
    {
        var snapshot = Press(DefaultProfile.Create(), key);
        var pad = snapshot.Gamepad;

        var actual = expectedButton switch
        {
            "A" => pad.A,
            "B" => pad.B,
            "X" => pad.X,
            "Y" => pad.Y,
            "LeftShoulder" => pad.LeftShoulder,
            "Start" => pad.Start,
            _ => throw new ArgumentOutOfRangeException(nameof(expectedButton)),
        };

        Assert.True(actual, $"Il tasto {key} dovrebbe premere {expectedButton}");
    }

    [Fact]
    public void Fire_and_aim_map_to_triggers()
    {
        var snapshot = Press(DefaultProfile.Create(), "KeyF", "KeyQ");

        Assert.Equal(1.0, snapshot.Gamepad.RightTrigger);
        Assert.Equal(1.0, snapshot.Gamepad.LeftTrigger);
        Assert.Contains("Fire", snapshot.ActiveActions);
        Assert.Contains("Aim", snapshot.ActiveActions);
    }

    [Fact]
    public void Only_one_of_each_opposite_button_is_active_when_pressed_alone()
    {
        var space = Press(DefaultProfile.Create(), "Space").Gamepad;
        Assert.True(space.A);
        Assert.False(space.B);
        Assert.False(space.X);
        Assert.False(space.Y);
        Assert.False(space.Start);
        Assert.False(space.LeftShoulder);
        Assert.Equal(0.0, space.LeftTrigger);
        Assert.Equal(0.0, space.RightTrigger);
    }

    [Fact]
    public void Look_axes_use_right_stick_and_respect_sensitivity_and_inversion()
    {
        var profile = DefaultProfile.Create();
        profile = BindingEditor.AddBinding(profile, GameAction.LookUp, "KeyI", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.LookRight, "KeyL", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.LookDown, "KeyK", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.LookLeft, "KeyJ", out _);

        var up = Press(profile, "KeyI").Gamepad;
        Assert.Equal(0.0, up.RightStickX);
        Assert.Equal(1.0, up.RightStickY);

        profile.Settings.InvertY = true;
        var inverted = Press(profile, "KeyI").Gamepad;
        Assert.Equal(-1.0, inverted.RightStickY);

        profile.Settings.InvertY = false;
        profile.Settings.LookSensitivity = 2.0;
        var sensitive = Press(profile, "KeyI").Gamepad;
        Assert.Equal(1.0, sensitive.RightStickY); // clampato a 1.0

        profile.Settings.LookSensitivity = 0.5;
        var diagonal = Press(profile, "KeyI", "KeyL").Gamepad;
        Assert.Equal(0.3536, diagonal.RightStickX, 4);
        Assert.Equal(0.3536, diagonal.RightStickY, 4);
    }

    [Fact]
    public void Remapped_movement_keys_use_the_new_binding()
    {
        var profile = BindingEditor.AddBinding(DefaultProfile.Create(), GameAction.MoveForward, "KeyI", out var movedFrom);

        Assert.Null(movedFrom);
        Assert.True(Press(profile, "KeyW").Gamepad.LeftStickY > 0);
        Assert.True(Press(profile, "KeyI").Gamepad.LeftStickY > 0);

        profile = BindingEditor.RemoveBinding(profile, GameAction.MoveForward, "KeyW");
        Assert.Equal(0.0, Press(profile, "KeyW").Gamepad.LeftStickY);
        Assert.Equal(1.0, Press(profile, "KeyI").Gamepad.LeftStickY);
    }

    [Fact]
    public void Empty_profile_is_neutral_for_any_input()
    {
        var profile = new BindingProfile();
        var snapshot = Press(profile, "KeyW", "Space", "Escape");

        Assert.Empty(snapshot.ActiveActions);
        Assert.Equal(0.0, snapshot.Gamepad.LeftStickX);
        Assert.False(snapshot.Gamepad.A);
    }

    [Fact]
    public void Mouse_buttons_and_wheel_drive_bound_actions()
    {
        var profile = DefaultProfile.Create();
        profile = BindingEditor.AddBinding(profile, GameAction.Jump, "MouseLeft", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.Fire, "MouseRight", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.Interact, "MouseMiddle", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.Sprint, "MouseBack", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.Pause, "MouseForward", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.Reload, "WheelUp", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.Aim, "WheelDown", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.LookLeft, "WheelLeft", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.LookRight, "WheelRight", out _);

        var jump = Press(profile, "MouseLeft");
        Assert.True(jump.Gamepad.A);
        Assert.Contains("Jump", jump.ActiveActions);

        Assert.Equal(1.0, Press(profile, "MouseRight").Gamepad.RightTrigger);
        Assert.True(Press(profile, "MouseMiddle").Gamepad.X);
        Assert.True(Press(profile, "MouseBack").Gamepad.LeftShoulder);
        Assert.True(Press(profile, "MouseForward").Gamepad.Start);
        Assert.True(Press(profile, "WheelUp").Gamepad.Y);
        Assert.Equal(1.0, Press(profile, "WheelDown").Gamepad.LeftTrigger);
        Assert.Equal(-1.0, Press(profile, "WheelLeft").Gamepad.RightStickX);
        Assert.Equal(1.0, Press(profile, "WheelRight").Gamepad.RightStickX);
    }

    [Fact]
    public void Snapshot_serializes_with_camel_case_and_action_dictionary_keys_intact()
    {
        var profile = DefaultProfile.Create();
        var json = JsonSerializer.Serialize(profile, CardboardJson.Options);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("KeyW", root.GetProperty("bindings").GetProperty("MoveForward")[0].GetString());
        Assert.True(root.GetProperty("settings").GetProperty("suppressBoundKeys").GetBoolean());

        var snapshot = Press(profile, "KeyW", "KeyD", "Space");
        var snapshotJson = JsonSerializer.Serialize(snapshot, CardboardJson.Options);
        using var snapshotDoc = JsonDocument.Parse(snapshotJson);
        Assert.Equal(0.7071, snapshotDoc.RootElement.GetProperty("gamepad").GetProperty("leftStickX").GetDouble(), 4);
        Assert.True(snapshotDoc.RootElement.GetProperty("gamepad").GetProperty("a").GetBoolean());
    }
}
