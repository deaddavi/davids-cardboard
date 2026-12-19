using System.Text.Json;
using DavidsCardboard.Core;
using DavidsCardboard.Server.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DavidsCardboard.Server.Tests;

public sealed class ProfileStoreTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private ProfileStore CreateStore(string? path = null, string? contentRoot = null)
    {
        var options = Options.Create(new ServerOptions { ProfilePath = path ?? _temp.File("profile.json") });
        var environment = new TestHostEnvironment { ContentRootPath = contentRoot ?? _temp.Path };
        return new ProfileStore(options, environment, NullLogger<ProfileStore>.Instance);
    }

    [Fact]
    public void Missing_file_creates_and_persists_the_default_profile()
    {
        var path = _temp.File("nested/profile.json");

        var store = CreateStore(path);

        Assert.Equal("WASD Classico", store.Current.Name);
        Assert.Equal(path, store.StoragePath);
        Assert.True(File.Exists(path));
        var saved = JsonSerializer.Deserialize<BindingProfile>(File.ReadAllText(path), CardboardJson.Options);
        Assert.NotNull(saved);
        Assert.Equal("WASD Classico", saved!.Name);
        Assert.Equal(new[] { "KeyW", "ArrowUp" }, saved.KeysFor(GameAction.MoveForward));
    }

    [Fact]
    public void Relative_profile_path_is_resolved_against_the_content_root()
    {
        var store = CreateStore(path: "data/profile.json", contentRoot: _temp.Path);

        Assert.Equal(Path.GetFullPath(Path.Combine(_temp.Path, "data", "profile.json")), store.StoragePath);
        Assert.True(File.Exists(store.StoragePath));
    }

    [Fact]
    public void Valid_saved_profile_is_loaded_on_startup()
    {
        var path = _temp.File("profile.json");
        var saved = new BindingProfile
        {
            Name = "Salvato",
            Bindings = new Dictionary<string, List<string>> { ["MoveForward"] = new() { "KeyI" } },
        };
        File.WriteAllText(path, JsonSerializer.Serialize(saved, CardboardJson.Indented));

        var store = CreateStore(path);

        Assert.Equal("Salvato", store.Current.Name);
        Assert.Equal(new[] { "KeyI" }, store.Current.KeysFor(GameAction.MoveForward));
        Assert.Empty(store.Current.KeysFor(GameAction.MoveBack));
    }

    [Theory]
    [InlineData("""{"schemaVersion":1,"name":"Rotto","bindings":{"Jump":["Banana"]}}""")]
    [InlineData("non json {{")]
    [InlineData("null")]
    public void Invalid_or_corrupt_saved_profile_falls_back_to_default_and_is_repaired(string contents)
    {
        var path = _temp.File("profile.json");
        File.WriteAllText(path, contents);

        var store = CreateStore(path);

        Assert.Equal("WASD Classico", store.Current.Name);
        var repaired = JsonSerializer.Deserialize<BindingProfile>(File.ReadAllText(path), CardboardJson.Options);
        Assert.NotNull(repaired);
        Assert.Equal("WASD Classico", repaired!.Name);
        Assert.True(ProfileValidator.TryNormalize(repaired, out _, out var errors));
        Assert.Empty(errors);
    }

    [Fact]
    public void TryUpdate_rejects_invalid_candidates_without_changing_or_notifying()
    {
        var store = CreateStore();
        var events = new List<BindingProfile>();
        store.Changed += events.Add;
        var before = store.Current;

        var invalid = new BindingProfile
        {
            Bindings = new Dictionary<string, List<string>>
            {
                ["Jump"] = new() { "Space" },
                ["Fire"] = new() { "Space" },
            },
        };

        Assert.False(store.TryUpdate(invalid, out var applied, out var errors));

        Assert.NotEmpty(errors);
        Assert.Same(before, applied);
        Assert.Same(before, store.Current);
        Assert.Empty(events);
    }

    [Fact]
    public void TryUpdate_normalizes_persists_and_notifies()
    {
        var store = CreateStore();
        var events = new List<BindingProfile>();
        store.Changed += events.Add;

        var candidate = new BindingProfile
        {
            Name = "  Nuovo  ",
            Bindings = new Dictionary<string, List<string>> { ["Jump"] = new() { "Space", "KeyJ" } },
        };

        Assert.True(store.TryUpdate(candidate, out var applied, out var errors));

        Assert.Empty(errors);
        Assert.Equal("Nuovo", applied.Name);
        Assert.Same(applied, store.Current);
        Assert.Equal(new[] { "Space", "KeyJ" }, store.Current.KeysFor(GameAction.Jump));
        Assert.Equal(Enum.GetValues<GameAction>().Length, store.Current.Bindings.Count);
        Assert.Single(events);
        Assert.Same(applied, events[0]);

        var reloaded = CreateStore();
        Assert.Equal("Nuovo", reloaded.Current.Name);
        Assert.Equal(new[] { "Space", "KeyJ" }, reloaded.Current.KeysFor(GameAction.Jump));
    }

    [Fact]
    public void Reset_restores_the_default_profile_persists_and_notifies()
    {
        var store = CreateStore();
        Assert.True(store.TryUpdate(
            new BindingProfile { Name = "Nuovo", Bindings = new Dictionary<string, List<string>> { ["Jump"] = new() { "KeyJ" } } },
            out _,
            out _));
        var events = new List<BindingProfile>();
        store.Changed += events.Add;

        var reset = store.Reset();

        Assert.Equal("WASD Classico", reset.Name);
        Assert.Same(reset, store.Current);
        Assert.Single(events);
        Assert.Same(reset, events[0]);

        var reloaded = CreateStore();
        Assert.Equal("WASD Classico", reloaded.Current.Name);
        Assert.Equal(new[] { "Space" }, reloaded.Current.KeysFor(GameAction.Jump));
    }
}

public sealed class SbsSettingsStoreTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private SbsSettingsStore CreateStore(string? path = null) =>
        new(NullLogger<SbsSettingsStore>.Instance, path ?? _temp.File("sbs.json"));

    [Fact]
    public void Missing_file_uses_defaults_and_does_not_write_until_an_update()
    {
        var path = _temp.File("sbs.json");

        var store = CreateStore(path);

        Assert.Equal(new SbsSettings(), store.Current);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Saved_values_are_loaded_and_normalized()
    {
        var path = _temp.File("sbs.json");
        File.WriteAllText(path, """{"scale":0.734,"distance":-0.1274}""");

        var store = CreateStore(path);

        Assert.Equal(0.73, store.Current.Scale);
        Assert.Equal(-0.13, store.Current.Distance);
    }

    [Fact]
    public void Out_of_range_saved_values_are_clamped()
    {
        var path = _temp.File("sbs.json");
        File.WriteAllText(path, """{"scale":9,"distance":-9}""");

        var store = CreateStore(path);

        Assert.Equal(2.0, store.Current.Scale);
        Assert.Equal(-0.25, store.Current.Distance);
    }

    [Fact]
    public void Corrupt_saved_file_falls_back_to_defaults()
    {
        var path = _temp.File("sbs.json");
        File.WriteAllText(path, "not json {{");

        var store = CreateStore(path);

        Assert.Equal(new SbsSettings(), store.Current);
    }

    [Fact]
    public void Update_clamps_persists_notifies_and_can_be_reloaded()
    {
        var store = CreateStore();
        var events = new List<SbsSettings>();
        store.Changed += events.Add;

        var updated = store.Update(0.8, -0.1);

        Assert.Equal(0.8, updated.Scale);
        Assert.Equal(-0.1, updated.Distance);
        Assert.Equal(updated, store.Current);
        Assert.Single(events);
        Assert.Equal(updated, events[0]);

        var reloaded = CreateStore();
        Assert.Equal(updated, reloaded.Current);

        var clamped = store.Update(9, -9);
        Assert.Equal(2.0, clamped.Scale);
        Assert.Equal(-0.25, clamped.Distance);
        Assert.Equal(200, clamped.ScalePercent);
        Assert.Equal(-25, clamped.DistancePercent);
        Assert.Equal(2, events.Count);
    }

    [Fact]
    public void Update_supports_partial_changes()
    {
        var store = CreateStore();
        store.Update(0.8, 0.1);
        var events = new List<SbsSettings>();
        store.Changed += events.Add;

        var distanceOnly = store.Update(null, 0.2);
        Assert.Equal(0.8, distanceOnly.Scale);
        Assert.Equal(0.2, distanceOnly.Distance);

        var scaleOnly = store.Update(0.75, null);
        Assert.Equal(0.75, scaleOnly.Scale);
        Assert.Equal(0.2, scaleOnly.Distance);
        Assert.Equal(2, events.Count);
    }

    [Fact]
    public void Update_with_no_changes_does_not_notify()
    {
        var store = CreateStore();
        store.Update(0.8, 0.1);
        var events = new List<SbsSettings>();
        store.Changed += events.Add;

        var same = store.Update(0.8, 0.1);
        var nothing = store.Update(null, null);

        Assert.Equal(0.8, same.Scale);
        Assert.Equal(same, nothing);
        Assert.Empty(events);
    }

    [Fact]
    public void Negative_half_percent_ties_round_like_the_android_app_and_dashboard()
    {
        var store = CreateStore();

        var updated = store.Update(null, -0.125);

        // JS Math.round(-12.5) = -12 e Kotlin roundToInt(-12.5) = -12.
        Assert.Equal(-0.12, updated.Distance);
        Assert.Equal(-12, updated.DistancePercent);
    }
}

public sealed class StreamSettingsStoreTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private StreamSettingsStore CreateStore(ServerOptions? options = null, string? contentRoot = null)
    {
        options ??= new ServerOptions
        {
            StreamCodec = "bmp",
            StreamPath = _temp.File("stream.json"),
        };
        return new StreamSettingsStore(
            Options.Create(options),
            new TestHostEnvironment { ContentRootPath = contentRoot ?? _temp.Path },
            NullLogger<StreamSettingsStore>.Instance);
    }

    [Fact]
    public void Missing_file_uses_the_configured_default_without_writing()
    {
        var path = _temp.File("stream.json");
        var store = CreateStore(new ServerOptions { StreamCodec = "bmp", StreamPath = path });

        Assert.Equal(StreamCodec.Bmp, store.Current);
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData("""{"codec":"bmp"}""", StreamCodec.Bmp)]
    [InlineData("""{"codec":"  JPEG "}""", StreamCodec.Jpeg)]
    public void Saved_codec_is_loaded_case_insensitively(string contents, StreamCodec expected)
    {
        var path = _temp.File("stream.json");
        File.WriteAllText(path, contents);

        var store = CreateStore(new ServerOptions { StreamCodec = "jpeg", StreamPath = path });

        Assert.Equal(expected, store.Current);
    }

    [Theory]
    [InlineData("""{"codec":"png"}""")]
    [InlineData("""{"codec":null}""")]
    [InlineData("""{}""")]
    [InlineData("non json {{")]
    public void Invalid_saved_codec_falls_back_to_the_configured_default(string contents)
    {
        var path = _temp.File("stream.json");
        File.WriteAllText(path, contents);

        var store = CreateStore(new ServerOptions { StreamCodec = "bmp", StreamPath = path });

        Assert.Equal(StreamCodec.Bmp, store.Current);
    }

    [Fact]
    public void Relative_stream_path_is_resolved_against_the_content_root()
    {
        var options = new ServerOptions { StreamCodec = "jpeg", StreamPath = "data/stream.json" };

        var store = CreateStore(options, contentRoot: _temp.Path);
        store.Update(StreamCodec.Bmp);

        Assert.True(File.Exists(Path.Combine(_temp.Path, "data", "stream.json")));
        var reloaded = CreateStore(options, contentRoot: _temp.Path);
        Assert.Equal(StreamCodec.Bmp, reloaded.Current);
    }

    [Fact]
    public void Update_persists_notifies_and_ignores_the_same_codec()
    {
        var store = CreateStore(new ServerOptions { StreamCodec = "jpeg", StreamPath = _temp.File("stream.json") });
        var events = new List<StreamCodec>();
        store.Changed += events.Add;

        var updated = store.Update(StreamCodec.Bmp);

        Assert.Equal(StreamCodec.Bmp, updated);
        Assert.Equal(StreamCodec.Bmp, store.Current);
        Assert.Single(events);
        Assert.Equal(StreamCodec.Bmp, events[0]);

        using var document = JsonDocument.Parse(File.ReadAllText(_temp.File("stream.json")));
        Assert.Equal("bmp", document.RootElement.GetProperty("codec").GetString());

        store.Update(StreamCodec.Bmp);
        Assert.Single(events);
    }
}
