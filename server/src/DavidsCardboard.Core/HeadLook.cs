namespace DavidsCardboard.Core;

/// <summary>
/// Converte l'inclinazione della testa (imbardata e beccheggio in radianti, rispetto alla posizione
/// centrale) nello stick destro analogico del gamepad virtuale: deadzone al centro, rampa lineare
/// fino alla deflessione completa, sensibilità e inversione dell'asse Y del profilo.
/// </summary>
public static class HeadLookMapper
{
    public const double DefaultMaxAngleDegrees = 25.0;
    public const double DefaultDeadzoneDegrees = 2.0;
    public const double MinMaxAngleDegrees = 5.0;
    public const double MaxMaxAngleDegrees = 60.0;
    public const double MaxDeadzoneFraction = 0.8;
    private const double DegreesToRadians = Math.PI / 180.0;

    public static (double X, double Y) ToRightStick(
        double yawRadians,
        double pitchRadians,
        double maxAngleDegrees,
        double deadzoneDegrees,
        double lookSensitivity,
        bool invertY)
    {
        var maxDegrees = Math.Clamp(
            double.IsFinite(maxAngleDegrees) ? maxAngleDegrees : DefaultMaxAngleDegrees,
            MinMaxAngleDegrees,
            MaxMaxAngleDegrees);
        var deadzoneLimit = maxDegrees * MaxDeadzoneFraction;
        var deadDegrees = Math.Clamp(
            double.IsFinite(deadzoneDegrees) ? deadzoneDegrees : DefaultDeadzoneDegrees,
            0.0,
            deadzoneLimit);
        var sensitivity = Math.Clamp(
            double.IsFinite(lookSensitivity) ? lookSensitivity : 1.0,
            0.1,
            3.0);

        var maxRadians = maxDegrees * DegreesToRadians;
        var deadRadians = deadDegrees * DegreesToRadians;

        var x = ToAxis(yawRadians, deadRadians, maxRadians, sensitivity);
        var y = ToAxis(pitchRadians, deadRadians, maxRadians, sensitivity);
        if (invertY)
        {
            y = -y;
        }

        return (Round(x), Round(y));
    }

    private static double ToAxis(double angle, double deadRadians, double maxRadians, double sensitivity)
    {
        if (!double.IsFinite(angle))
        {
            return 0.0;
        }

        var magnitude = Math.Abs(angle);
        if (magnitude <= deadRadians)
        {
            return 0.0;
        }

        var span = maxRadians - deadRadians;
        if (span <= 0.0)
        {
            return 0.0;
        }

        var normalized = Math.Min((magnitude - deadRadians) / span, 1.0);
        var value = Math.Min(normalized * sensitivity, 1.0);
        return angle < 0.0 ? -value : value;
    }

    private static double Round(double value)
    {
        var rounded = Math.Round(value, 4, MidpointRounding.AwayFromZero);
        return rounded == 0.0 ? 0.0 : rounded;
    }
}
