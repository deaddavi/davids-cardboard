using DavidsCardboard.Core;
using Xunit;

namespace DavidsCardboard.Core.Tests;

public class ProfileValidatorTests
{
    [Fact]
    public void Normalization_fills_missing_actions_with_empty_lists()
    {
        var input = new BindingProfile
        {
            Name = "  Solo W  ",
            Bindings = new Dictionary<string, List<string>> { ["MoveForward"] = new() { "KeyW" } },
        };

        var ok = ProfileValidator.TryNormalize(input, out var normalized, out var errors);

        Assert.True(ok);
        Assert.Empty(errors);
        Assert.Equal("Solo W", normalized.Name);
        Assert.Equal(Enum.GetValues<GameAction>().Length, normalized.Bindings.Count);
        Assert.Empty(normalized.KeysFor(GameAction.Jump));
    }

    [Fact]
    public void Empty_name_becomes_default_name()
    {
        var input = new BindingProfile { Name = "   " };
        Assert.True(ProfileValidator.TryNormalize(input, out var normalized, out _));
        Assert.Equal("Profilo personalizzato", normalized.Name);
    }

    [Fact]
    public void Unknown_action_is_rejected()
    {
        var input = new BindingProfile
        {
            Bindings = new Dictionary<string, List<string>> { ["Fly"] = new() { "KeyW" } },
        };

        Assert.False(ProfileValidator.TryNormalize(input, out _, out var errors));
        Assert.Contains(errors, e => e.Contains("Fly"));
    }

    [Fact]
    public void Wrong_case_action_is_rejected()
    {
        var input = new BindingProfile
        {
            Bindings = new Dictionary<string, List<string>> { ["moveforward"] = new() { "KeyW" } },
        };

        Assert.False(ProfileValidator.TryNormalize(input, out _, out var errors));
        Assert.Contains(errors, e => e.Contains("moveforward"));
    }

    [Fact]
    public void Unknown_token_is_rejected()
    {
        var input = new BindingProfile
        {
            Bindings = new Dictionary<string, List<string>> { ["Jump"] = new() { "KeyW", "BananaKey" } },
        };

        Assert.False(ProfileValidator.TryNormalize(input, out _, out var errors));
        Assert.Contains(errors, e => e.Contains("BananaKey"));
    }

    [Fact]
    public void Token_bound_to_two_actions_is_rejected()
    {
        var input = new BindingProfile
        {
            Bindings = new Dictionary<string, List<string>>
            {
                ["MoveForward"] = new() { "KeyW" },
                ["Jump"] = new() { "KeyW" },
            },
        };

        Assert.False(ProfileValidator.TryNormalize(input, out _, out var errors));
        Assert.Contains(errors, e => e.Contains("W") && e.Contains("Avanti") && e.Contains("Salto"));
    }

    [Fact]
    public void Duplicate_token_in_same_action_is_rejected()
    {
        var input = new BindingProfile
        {
            Bindings = new Dictionary<string, List<string>> { ["Jump"] = new() { "Space", "Space" } },
        };

        Assert.False(ProfileValidator.TryNormalize(input, out _, out var errors));
        Assert.Contains(errors, e => e.Contains("Spazio"));
    }

    [Fact]
    public void Too_many_keys_for_one_action_are_rejected()
    {
        var input = new BindingProfile
        {
            Bindings = new Dictionary<string, List<string>> { ["Jump"] = new() { "Space", "KeyJ", "KeyK", "KeyL", "KeyM" } },
        };

        Assert.False(ProfileValidator.TryNormalize(input, out _, out var errors));
        Assert.Contains(errors, e => e.Contains("troppi tasti"));
    }

    [Theory]
    [InlineData(-0.1, 1.0)]
    [InlineData(0.6, 1.0)]
    [InlineData(0.1, 0.05)]
    [InlineData(0.1, 3.5)]
    [InlineData(double.NaN, 1.0)]
    public void Out_of_range_settings_are_rejected(double deadzone, double sensitivity)
    {
        var input = new BindingProfile
        {
            Settings = new ProfileSettings { Deadzone = deadzone, LookSensitivity = sensitivity },
        };

        Assert.False(ProfileValidator.TryNormalize(input, out _, out var errors));
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Null_profile_is_rejected()
    {
        Assert.False(ProfileValidator.TryNormalize(null, out _, out var errors));
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Schema_version_must_be_one()
    {
        var input = new BindingProfile { SchemaVersion = 2 };
        Assert.False(ProfileValidator.TryNormalize(input, out _, out var errors));
        Assert.Contains(errors, e => e.Contains("schema"));
    }

    [Theory]
    [InlineData("MouseLeft", "Mouse sx")]
    [InlineData("MouseRight", "Mouse dx")]
    [InlineData("MouseMiddle", "Mouse centrale")]
    [InlineData("MouseBack", "Mouse X1")]
    [InlineData("MouseForward", "Mouse X2")]
    [InlineData("WheelUp", "Rotellina ↑")]
    [InlineData("WheelDown", "Rotellina ↓")]
    [InlineData("WheelLeft", "Rotellina ←")]
    [InlineData("WheelRight", "Rotellina →")]
    public void Mouse_tokens_are_known_with_italian_labels(string token, string label)
    {
        Assert.True(KeyCatalog.IsKnown(token));
        Assert.True(KeyCatalog.IsMouseToken(token));
        Assert.Equal(label, KeyCatalog.Label(token));
        Assert.False(KeyCatalog.IsMouseToken("KeyW"));
    }

    [Fact]
    public void All_mouse_tokens_are_in_the_catalog()
    {
        Assert.Equal(9, KeyCatalog.MouseTokenList.Count);
        Assert.All(KeyCatalog.MouseTokenList, token => Assert.True(KeyCatalog.IsKnown(token)));
    }

    [Fact]
    public void Profile_with_mouse_and_wheel_bindings_is_valid()
    {
        var input = new BindingProfile
        {
            Name = "Mouse",
            Bindings = new Dictionary<string, List<string>>
            {
                ["Jump"] = new() { "Space", "MouseLeft" },
                ["Fire"] = new() { "KeyF", "MouseRight" },
                ["Reload"] = new() { "KeyR", "WheelUp" },
                ["Aim"] = new() { "KeyQ", "MouseMiddle" },
                ["Sprint"] = new() { "ShiftLeft", "MouseBack", "MouseForward" },
                ["LookLeft"] = new() { "WheelLeft" },
                ["LookRight"] = new() { "WheelRight" },
                ["Crouch"] = new() { "ControlLeft", "WheelDown" },
            },
        };

        var ok = ProfileValidator.TryNormalize(input, out var normalized, out var errors);

        Assert.True(ok);
        Assert.Empty(errors);
        Assert.Equal(new[] { "Space", "MouseLeft" }, normalized.KeysFor(GameAction.Jump));
        Assert.Equal(new[] { "KeyF", "MouseRight" }, normalized.KeysFor(GameAction.Fire));
        Assert.Equal(new[] { "KeyR", "WheelUp" }, normalized.KeysFor(GameAction.Reload));
        Assert.Equal(new[] { "ControlLeft", "WheelDown" }, normalized.KeysFor(GameAction.Crouch));
    }

    [Fact]
    public void Unknown_mouse_token_is_rejected()
    {
        var input = new BindingProfile
        {
            Bindings = new Dictionary<string, List<string>> { ["Fire"] = new() { "KeyF", "MouseSide" } },
        };

        Assert.False(ProfileValidator.TryNormalize(input, out _, out var errors));
        Assert.Contains(errors, e => e.Contains("MouseSide"));
    }

    [Fact]
    public void Mouse_token_bound_to_two_actions_is_rejected()
    {
        var input = new BindingProfile
        {
            Bindings = new Dictionary<string, List<string>>
            {
                ["Jump"] = new() { "MouseLeft" },
                ["Fire"] = new() { "MouseLeft" },
            },
        };

        Assert.False(ProfileValidator.TryNormalize(input, out _, out var errors));
        Assert.Contains(errors, e => e.Contains("Mouse sx") && e.Contains("Salto") && e.Contains("Spara"));
    }
}

public class BindingEditorTests
{
    [Fact]
    public void Adding_a_key_already_bound_elsewhere_moves_it_and_reports_source()
    {
        var original = DefaultProfile.Create();

        var edited = BindingEditor.AddBinding(original, GameAction.Jump, "KeyW", out var movedFrom);

        Assert.Equal(GameAction.MoveForward, movedFrom);
        Assert.Equal(new[] { "Space", "KeyW" }, edited.KeysFor(GameAction.Jump));
        Assert.Equal(new[] { "ArrowUp" }, edited.KeysFor(GameAction.MoveForward));
        // L'originale non viene mutato.
        Assert.Equal(new[] { "KeyW", "ArrowUp" }, original.KeysFor(GameAction.MoveForward));
        Assert.True(ProfileValidator.TryNormalize(edited, out _, out var errors));
        Assert.Empty(errors);
    }

    [Fact]
    public void Adding_an_existing_key_to_the_same_action_is_a_no_op()
    {
        var edited = BindingEditor.AddBinding(DefaultProfile.Create(), GameAction.MoveForward, "KeyW", out var movedFrom);

        Assert.Null(movedFrom);
        Assert.Equal(new[] { "KeyW", "ArrowUp" }, edited.KeysFor(GameAction.MoveForward));
    }

    [Fact]
    public void Adding_beyond_the_limit_throws()
    {
        var profile = DefaultProfile.Create();
        profile = BindingEditor.AddBinding(profile, GameAction.Jump, "KeyJ", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.Jump, "KeyK", out _);
        profile = BindingEditor.AddBinding(profile, GameAction.Jump, "KeyL", out _);

        Assert.Throws<InvalidOperationException>(() =>
            BindingEditor.AddBinding(profile, GameAction.Jump, "KeyM", out _));
    }

    [Fact]
    public void Adding_an_unknown_token_throws()
    {
        Assert.Throws<ArgumentException>(() =>
            BindingEditor.AddBinding(DefaultProfile.Create(), GameAction.Jump, "NotAKey", out _));
    }

    [Fact]
    public void Removing_a_binding_keeps_the_other_keys()
    {
        var edited = BindingEditor.RemoveBinding(DefaultProfile.Create(), GameAction.MoveForward, "KeyW");
        Assert.Equal(new[] { "ArrowUp" }, edited.KeysFor(GameAction.MoveForward));
        Assert.True(ProfileValidator.TryNormalize(edited, out _, out var errors));
        Assert.Empty(errors);
    }

    [Fact]
    public void Removing_an_unbound_key_is_a_no_op()
    {
        var edited = BindingEditor.RemoveBinding(DefaultProfile.Create(), GameAction.Jump, "KeyZ");
        Assert.Equal(new[] { "Space" }, edited.KeysFor(GameAction.Jump));
    }

    [Fact]
    public void Adding_a_mouse_button_already_bound_elsewhere_moves_it()
    {
        var withMouse = BindingEditor.AddBinding(DefaultProfile.Create(), GameAction.Fire, "MouseRight", out var firstMoved);
        Assert.Null(firstMoved);
        Assert.Equal(new[] { "KeyF", "MouseRight" }, withMouse.KeysFor(GameAction.Fire));

        var edited = BindingEditor.AddBinding(withMouse, GameAction.Jump, "MouseRight", out var movedFrom);

        Assert.Equal(GameAction.Fire, movedFrom);
        Assert.Equal(new[] { "Space", "MouseRight" }, edited.KeysFor(GameAction.Jump));
        Assert.Equal(new[] { "KeyF" }, edited.KeysFor(GameAction.Fire));
        Assert.True(ProfileValidator.TryNormalize(edited, out _, out var errors));
        Assert.Empty(errors);
    }

    [Fact]
    public void Replace_action_bindings_removes_conflicts_and_old_keys()
    {
        var edited = BindingEditor.ReplaceActionBindings(DefaultProfile.Create(), GameAction.Jump, "KeyD");

        Assert.Equal(new[] { "KeyD" }, edited.KeysFor(GameAction.Jump));
        Assert.Equal(new[] { "KeyA", "ArrowLeft" }, edited.KeysFor(GameAction.MoveLeft));
        Assert.Equal(new[] { "KeyW", "ArrowUp" }, edited.KeysFor(GameAction.MoveForward));
        Assert.True(ProfileValidator.TryNormalize(edited, out _, out var errors));
        Assert.Empty(errors);
    }
}
