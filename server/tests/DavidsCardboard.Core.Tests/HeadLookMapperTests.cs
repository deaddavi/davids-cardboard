using DavidsCardboard.Core;
using Xunit;

namespace DavidsCardboard.Core.Tests;

public class HeadLookMapperTests
{
    private static double Rad(double degrees) => degrees * Math.PI / 180.0;

    private static (double X, double Y) Map(
        double yaw,
        double pitch,
        double maxAngleDegrees = HeadLookMapper.DefaultMaxAngleDegrees,
        double deadzoneDegrees = HeadLookMapper.DefaultDeadzoneDegrees,
        double lookSensitivity = 1.0,
        bool invertY = false) =>
        HeadLookMapper.ToRightStick(yaw, pitch, maxAngleDegrees, deadzoneDegrees, lookSensitivity, invertY);

    [Fact]
    public void Deadzone_holds_stick_at_zero()
    {
        Assert.Equal((0.0, 0.0), Map(0, 0));
        Assert.Equal((0.0, 0.0), Map(Rad(1), Rad(-1)));
        Assert.Equal((0.0, 0.0), Map(-Rad(2), Rad(2)));
    }

    [Fact]
    public void Linear_ramp_from_deadzone_to_full_deflection()
    {
        var half = Map(Rad(13.5), 0);
        Assert.Equal(0.5, half.X);
        Assert.Equal(0.0, half.Y);

        Assert.Equal(1.0, Map(Rad(25), 0).X);
        Assert.Equal(-1.0, Map(-Rad(40), 0).X);

        var pitch = Map(0, Rad(13.5));
        Assert.Equal(0.0, pitch.X);
        Assert.Equal(0.5, pitch.Y);
    }

    [Fact]
    public void Invert_y_flips_only_pitch()
    {
        var mapped = Map(Rad(13.5), Rad(13.5), invertY: true);

        Assert.Equal(0.5, mapped.X);
        Assert.Equal(-0.5, mapped.Y);
    }

    [Fact]
    public void Sensitivity_scales_and_clamps()
    {
        Assert.Equal(0.25, Map(Rad(13.5), 0, lookSensitivity: 0.5).X);
        Assert.Equal(1.0, Map(Rad(13.5), 0, lookSensitivity: 2.0).X);

        Assert.Equal(Map(Rad(2.1), 0, lookSensitivity: 0.1).X, Map(Rad(2.1), 0, lookSensitivity: 0.01).X);
        Assert.Equal(Map(Rad(2.1), 0, lookSensitivity: 3.0).X, Map(Rad(2.1), 0, lookSensitivity: 99.0).X);
        Assert.Equal(0.013, Map(Rad(2.1), 0, lookSensitivity: 3.0).X);
    }

    [Fact]
    public void Values_are_rounded_to_four_decimals()
    {
        Assert.Equal(0.4348, Map(Rad(12), 0).X);
    }

    [Fact]
    public void Config_bounds_and_non_finite_inputs()
    {
        // Angolo massimo: clampato a 5°..60°, NaN -> default 25°.
        Assert.Equal(0.3333, Map(Rad(3), 0, maxAngleDegrees: 1).X);
        Assert.Equal(Map(Rad(3), 0, maxAngleDegrees: 5).X, Map(Rad(3), 0, maxAngleDegrees: 1).X);
        Assert.Equal(0.5, Map(Rad(31), 0, maxAngleDegrees: 999).X);
        Assert.Equal(Map(Rad(31), 0, maxAngleDegrees: 60).X, Map(Rad(31), 0, maxAngleDegrees: 999).X);
        Assert.Equal(0.5, Map(Rad(13.5), 0, maxAngleDegrees: double.NaN).X);

        // Deadzone: clampata all'80% dell'angolo massimo, NaN -> default 2°.
        Assert.Equal(0.4, Map(Rad(22), 0, maxAngleDegrees: 25, deadzoneDegrees: 24).X);
        Assert.Equal(Map(Rad(22), 0, maxAngleDegrees: 25, deadzoneDegrees: 20).X, Map(Rad(22), 0, maxAngleDegrees: 25, deadzoneDegrees: 24).X);
        Assert.Equal(0.5, Map(Rad(13.5), 0, deadzoneDegrees: double.NaN).X);

        // Sensibilità non valida -> 1.0.
        Assert.Equal(0.5, Map(Rad(13.5), 0, lookSensitivity: double.NaN).X);

        // Angoli non finiti -> zero su quell'asse, l'altro asse resta valido.
        var mixed = Map(double.NaN, Rad(13.5));
        Assert.Equal(0.0, mixed.X);
        Assert.Equal(0.5, mixed.Y);
        Assert.Equal(0.0, Map(double.PositiveInfinity, double.NegativeInfinity).Y);

        // Lo zero negativo non deve mai uscire dal mapper.
        var zero = Map(-0.0, -Rad(1));
        Assert.Equal(0.0, zero.X);
        Assert.Equal(0.0, zero.Y);
        Assert.False(double.IsNegative(zero.X));
        Assert.False(double.IsNegative(zero.Y));
    }
}
