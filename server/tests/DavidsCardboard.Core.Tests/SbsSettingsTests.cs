using DavidsCardboard.Core;
using Xunit;

namespace DavidsCardboard.Core.Tests;

public class SbsSettingsTests
{
    [Fact]
    public void DefaultsAreFullSizeAndCentered()
    {
        var settings = new SbsSettings();
        Assert.Equal(1.0, settings.Scale);
        Assert.Equal(0.0, settings.Distance);
        Assert.Equal(100, settings.ScalePercent);
        Assert.Equal(0, settings.DistancePercent);
    }

    [Fact]
    public void ClampScaleLimitsRangeAndSnapsToWholePercent()
    {
        Assert.Equal(0.5, SbsSettings.ClampScale(0.1));
        Assert.Equal(0.5, SbsSettings.ClampScale(-2.0));
        Assert.Equal(1.4, SbsSettings.ClampScale(1.4));
        Assert.Equal(2.0, SbsSettings.ClampScale(2.6));
        Assert.Equal(2.0, SbsSettings.ClampScale(200));
        Assert.Equal(1.0, SbsSettings.ClampScale(double.NaN));
        Assert.Equal(1.0, SbsSettings.ClampScale(double.PositiveInfinity));
        Assert.Equal(0.73, SbsSettings.ClampScale(0.734));
        Assert.Equal(0.75, SbsSettings.ClampScale(0.745));
        Assert.Equal(0.63, SbsSettings.ClampScale(0.625));
        Assert.Equal(0.75, new SbsSettings().WithScale(0.749).Scale);
        Assert.Equal(75, new SbsSettings().WithScale(0.749).ScalePercent);
    }

    [Fact]
    public void ClampDistanceLimitsRangeSnapsAndFallsBackToCenter()
    {
        Assert.Equal(-0.25, SbsSettings.ClampDistance(-2.0));
        Assert.Equal(0.25, SbsSettings.ClampDistance(0.9));
        Assert.Equal(0.0, SbsSettings.ClampDistance(double.NaN));
        Assert.Equal(0.0, SbsSettings.ClampDistance(double.NegativeInfinity));
        Assert.Equal(0.13, SbsSettings.ClampDistance(0.127));
        Assert.Equal(0.0, SbsSettings.ClampDistance(-0.004));
        Assert.Equal(0.0, SbsSettings.ClampDistance(-0.0));

        var shifted = new SbsSettings().WithDistance(0.126);
        Assert.Equal(0.13, shifted.Distance);
        Assert.Equal(13, shifted.DistancePercent);
        // La distanza non altera la scala e viceversa.
        Assert.Equal(1.0, shifted.Scale);
        Assert.Equal(0.13, shifted.WithScale(0.75).Distance);
    }

    [Fact]
    public void AdjustedStepsUseFivePercentAndStayInRange()
    {
        var full = new SbsSettings();
        Assert.Equal(95, full.AdjustedScale(-1).ScalePercent);
        Assert.Equal(105, full.AdjustedScale(1).ScalePercent);
        Assert.Equal(125, full.AdjustedScale(5).ScalePercent);
        Assert.Equal(200, full.AdjustedScale(20).ScalePercent);
        Assert.Equal(200, full.AdjustedScale(200).ScalePercent);
        Assert.Equal(195, full.AdjustedScale(20).AdjustedScale(-1).ScalePercent);

        var middle = new SbsSettings().WithScale(0.75);
        Assert.Equal(80, middle.AdjustedScale(1).ScalePercent);
        Assert.Equal(70, middle.AdjustedScale(-1).ScalePercent);

        Assert.Equal(5, full.AdjustedDistance(1).DistancePercent);
        Assert.Equal(-25, full.AdjustedDistance(-9).DistancePercent);
        Assert.Equal(25, full.AdjustedDistance(9).DistancePercent);
    }

    [Fact]
    public void NegativeHalfPercentTiesRoundTowardsPositiveInfinityLikeTheAppAndDashboard()
    {
        // Il layout SBS è condiviso fra server C#, app Kotlin e dashboard JS: sui mezzi punti
        // percentuali negativi tutti devono arrotondare verso +∞, come Math.round e roundToInt.
        Assert.Equal(-0.12, SbsSettings.ClampDistance(-0.125));
        Assert.Equal(-12, new SbsSettings().WithDistance(-0.125).DistancePercent);
        Assert.Equal(0.0, SbsSettings.ClampDistance(-0.005));
        Assert.Equal(0.13, SbsSettings.ClampDistance(0.125));
        Assert.Equal(0.63, SbsSettings.ClampScale(0.625));
        // Il double immediatamente sotto lo 0,5% non deve scattare all'1% per via di x + 0,5.
        Assert.Equal(0.0, SbsSettings.ClampDistance(0.0049999999999999994));
        Assert.Equal(0, new SbsSettings().WithDistance(0.0049999999999999994).DistancePercent);
    }

    [Fact]
    public void NormalizedFixesOutOfRangeAndInvalidValues()
    {
        var normalized = new SbsSettings(double.NaN, 0.9).Normalized();
        Assert.Equal(1.0, normalized.Scale);
        Assert.Equal(0.25, normalized.Distance);

        var snapped = new SbsSettings(0.734, -0.1274).Normalized();
        Assert.Equal(0.73, snapped.Scale);
        Assert.Equal(-0.13, snapped.Distance);
    }
}
