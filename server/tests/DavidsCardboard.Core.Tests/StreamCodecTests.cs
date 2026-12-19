using DavidsCardboard.Core;
using Xunit;

namespace DavidsCardboard.Core.Tests;

public class StreamCodecTests
{
    [Fact]
    public void AvailableCodecsUseLowercaseTokens()
    {
        Assert.Equal(new[] { "jpeg", "bmp" }, StreamCodecInfo.Available);
        Assert.Equal("jpeg", StreamCodec.Jpeg.ToToken());
        Assert.Equal("bmp", StreamCodec.Bmp.ToToken());
    }

    [Fact]
    public void TryParseAcceptsKnownTokensCaseInsensitivelyAndTrimsSpaces()
    {
        Assert.True(StreamCodecInfo.TryParse("jpeg", out var jpeg));
        Assert.Equal(StreamCodec.Jpeg, jpeg);
        Assert.True(StreamCodecInfo.TryParse("  JPEG ", out var jpegUpper));
        Assert.Equal(StreamCodec.Jpeg, jpegUpper);
        Assert.True(StreamCodecInfo.TryParse("Bmp", out var bmp));
        Assert.Equal(StreamCodec.Bmp, bmp);
    }

    [Fact]
    public void UnknownOrMissingTokensFallBackToJpeg()
    {
        Assert.False(StreamCodecInfo.TryParse(null, out var fromNull));
        Assert.Equal(StreamCodec.Jpeg, fromNull);
        Assert.False(StreamCodecInfo.TryParse("png", out var fromPng));
        Assert.Equal(StreamCodec.Jpeg, fromPng);
        Assert.False(StreamCodecInfo.TryParse("", out var fromEmpty));
        Assert.Equal(StreamCodec.Jpeg, fromEmpty);
        Assert.Equal(StreamCodec.Jpeg, StreamCodecInfo.ParseOrDefault("sconosciuto"));
        Assert.Equal(StreamCodec.Bmp, StreamCodecInfo.ParseOrDefault("bmp"));
    }
}
