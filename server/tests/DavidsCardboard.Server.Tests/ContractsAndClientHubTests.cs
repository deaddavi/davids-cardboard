using System.Text.Json;
using DavidsCardboard.Core;
using DavidsCardboard.Server.Input;
using DavidsCardboard.Server.Output;
using DavidsCardboard.Server.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DavidsCardboard.Server.Tests;

public sealed class StreamStatsTests
{
    [Fact]
    public void Defaults_are_empty()
    {
        var stats = new StreamStats();

        Assert.Equal(0.0, stats.Fps);
        Assert.Equal(0, stats.FrameWidth);
        Assert.Equal(0, stats.FrameHeight);
        Assert.Equal(0, stats.FrameBytes);
        Assert.Equal(0.0, stats.BitrateMbps);
    }

    [Fact]
    public void Values_are_stored_and_fps_is_rounded_to_one_decimal()
    {
        var stats = new StreamStats();

        stats.SetFps(19.96);
        stats.SetFrameSize(960, 600);
        stats.SetFrameBytes(41111);

        Assert.Equal(20.0, stats.Fps);
        Assert.Equal(960, stats.FrameWidth);
        Assert.Equal(600, stats.FrameHeight);
        Assert.Equal(41111, stats.FrameBytes);
        // 20 fps × 41 111 byte × 8 / 1 000 000 = 6.57776 → 6.6
        Assert.Equal(6.6, stats.BitrateMbps);
    }

    [Fact]
    public void Bitrate_uses_fps_times_frame_size_in_megabits_per_second()
    {
        var stats = new StreamStats();
        stats.SetFps(30);
        stats.SetFrameBytes(40000);

        Assert.Equal(9.6, stats.BitrateMbps);
    }

    [Fact]
    public void Negative_frame_sizes_are_clamped_to_zero()
    {
        var stats = new StreamStats();
        stats.SetFrameBytes(-123);

        Assert.Equal(0, stats.FrameBytes);
        Assert.Equal(0.0, stats.BitrateMbps);
    }
}

public sealed class ContractSerializationTests
{
    [Fact]
    public void Sbs_message_matches_the_android_parser_shape()
    {
        var json = JsonSerializer.Serialize(new SbsMessage("sbs", 0.8, -0.1), CardboardJson.Options);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("sbs", root.GetProperty("type").GetString());
        Assert.Equal(0.8, root.GetProperty("scale").GetDouble());
        Assert.Equal(-0.1, root.GetProperty("distance").GetDouble());
        Assert.Equal(3, root.EnumerateObject().Count());
    }

    [Fact]
    public void Stream_settings_dto_uses_camel_case_and_lists_the_available_codecs()
    {
        var json = JsonSerializer.Serialize(
            new StreamSettingsDto("bmp", 70, StreamCodecInfo.Available),
            CardboardJson.Options);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("bmp", root.GetProperty("codec").GetString());
        Assert.Equal(70, root.GetProperty("jpegQuality").GetInt32());
        Assert.Equal(new[] { "jpeg", "bmp" }, root.GetProperty("available").EnumerateArray().Select(e => e.GetString()).ToArray());
    }
}

public sealed class ClientHubTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly IOptions<ServerOptions> _options;
    private readonly ProfileStore _profiles;
    private readonly SbsSettingsStore _sbs;
    private readonly StreamSettingsStore _streamSettings;
    private readonly RecordingGamepadSink _sink = new();
    private readonly GamepadRuntime _runtime;
    private readonly KeyboardHook _keyboardHook;
    private readonly MouseHook _mouseHook;
    private readonly StreamStats _stats = new();
    private readonly MouseMover _mouse;
    private readonly TestHostLifetime _lifetime = new();
    private readonly ClientHub _hub;

    public ClientHubTests()
    {
        _options = Options.Create(new ServerOptions
        {
            ProfilePath = _temp.File("profile.json"),
            StreamPath = _temp.File("stream.json"),
            EnableScreenStream = true,
            MouseLook = true,
        });
        var environment = new TestHostEnvironment { ContentRootPath = _temp.Path };
        _profiles = new ProfileStore(_options, environment, NullLogger<ProfileStore>.Instance);
        _sbs = new SbsSettingsStore(NullLogger<SbsSettingsStore>.Instance, _temp.File("sbs.json"));
        _streamSettings = new StreamSettingsStore(_options, environment, NullLogger<StreamSettingsStore>.Instance);
        _runtime = new GamepadRuntime(_profiles, _sink, _options, NullLogger<GamepadRuntime>.Instance);
        _keyboardHook = new KeyboardHook(_runtime, NullLogger<KeyboardHook>.Instance);
        _mouseHook = new MouseHook(_runtime, NullLogger<MouseHook>.Instance);
        _mouse = new MouseMover(_options);
        _hub = new ClientHub(
            _profiles,
            _runtime,
            _sink,
            _keyboardHook,
            _mouseHook,
            _stats,
            _mouse,
            _sbs,
            _streamSettings,
            _lifetime,
            _options,
            NullLogger<ClientHub>.Instance);
    }

    public void Dispose()
    {
        _hub.Dispose();
        _keyboardHook.Dispose();
        _mouseHook.Dispose();
        _runtime.Dispose();
        _sink.Dispose();
        _lifetime.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public void BuildStatus_reports_the_real_components_and_defaults()
    {
        var status = _hub.BuildStatus();

        Assert.Equal("0.1.0", status.Version);
        Assert.False(status.KeyboardHookActive);
        Assert.Null(status.KeyboardHookError);
        Assert.False(status.MouseHookActive);
        Assert.Null(status.MouseHookError);
        Assert.True(status.GamepadAvailable);
        Assert.Equal("Test Gamepad", status.GamepadName);
        Assert.Null(status.GamepadError);
        Assert.Equal(OperatingSystem.IsWindows(), status.MouseLookEnabled);
        Assert.True(status.StreamingEnabled);
        Assert.Equal(0, status.SessionCount);
        Assert.Equal(0, status.StreamClientCount);
        Assert.False(status.ClientConnected);
        Assert.False(status.MonitorConnected);
        Assert.Equal(0.0, status.StreamFps);
        Assert.Equal(0, status.FrameWidth);
        Assert.Equal(0, status.FrameHeight);
        Assert.Equal("WASD Classico", status.ProfileName);
        Assert.Equal(_temp.File("profile.json"), status.ProfileStoragePath);
        Assert.False(status.Paused);
        Assert.Equal("jpeg", status.StreamCodec);
        Assert.Equal(0, status.FrameBytes);
        Assert.Equal(0.0, status.StreamBitrateMbps);
        Assert.False(string.IsNullOrWhiteSpace(status.ProcessPriority));
    }

    [Fact]
    public void BuildStatus_tracks_stats_codec_pause_and_profile_changes()
    {
        _stats.SetFps(30);
        _stats.SetFrameBytes(41111);
        _stats.SetFrameSize(960, 600);
        _streamSettings.Update(StreamCodec.Bmp);
        _runtime.SetPaused(true);

        Assert.True(_profiles.TryUpdate(
            new BindingProfile { Name = "Altro" },
            out _,
            out var errors));
        Assert.Empty(errors);

        var status = _hub.BuildStatus();

        Assert.Equal(30.0, status.StreamFps);
        Assert.Equal(960, status.FrameWidth);
        Assert.Equal(600, status.FrameHeight);
        Assert.Equal(41111, status.FrameBytes);
        Assert.Equal(9.9, status.StreamBitrateMbps);
        Assert.Equal("bmp", status.StreamCodec);
        Assert.True(status.Paused);
        Assert.Equal("Altro", status.ProfileName);
    }

    [Fact]
    public void BroadcastFrame_without_clients_is_a_no_op()
    {
        Assert.Equal(0, _hub.BroadcastFrame(new byte[] { 1, 2, 3 }));
        Assert.Equal(0, _hub.BroadcastFrame(Array.Empty<byte>()));
    }

    [Fact]
    public void State_message_matches_the_mobile_protocol_shape()
    {
        var message = new StateMessage(
            "state",
            "David's Cardboard",
            "0.1.0",
            _hub.BuildStatus(),
            InputSnapshot.Neutral(),
            DefaultProfile.Create());

        var json = JsonSerializer.Serialize(message, CardboardJson.Options);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal("state", root.GetProperty("type").GetString());
        Assert.Equal("David's Cardboard", root.GetProperty("server").GetString());
        Assert.Equal("0.1.0", root.GetProperty("version").GetString());

        var status = root.GetProperty("status");
        Assert.Equal("0.1.0", status.GetProperty("version").GetString());
        Assert.True(status.TryGetProperty("keyboardHookActive", out _));
        Assert.True(status.TryGetProperty("streamFps", out _));
        Assert.True(status.TryGetProperty("streamCodec", out _));
        Assert.True(status.TryGetProperty("paused", out _));

        var gamepad = root.GetProperty("snapshot").GetProperty("gamepad");
        Assert.Equal(0.0, gamepad.GetProperty("leftStickX").GetDouble());
        Assert.False(gamepad.GetProperty("a").GetBoolean());

        var bindings = root.GetProperty("profile").GetProperty("bindings");
        Assert.Equal("KeyW", bindings.GetProperty("MoveForward")[0].GetString());
        Assert.True(root.GetProperty("profile").GetProperty("settings").GetProperty("suppressBoundKeys").GetBoolean());
    }

    [Fact]
    public void Stopping_and_disposing_are_idempotent()
    {
        _lifetime.TriggerStopping();
        _lifetime.TriggerStopping();

        _hub.Dispose();
        _hub.Dispose();

        Assert.Equal(0, _hub.BuildStatus().SessionCount);
    }
}
