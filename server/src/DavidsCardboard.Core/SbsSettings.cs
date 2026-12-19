namespace DavidsCardboard.Core;

/// <summary>
/// Impostazioni condivise del layout SBS del visore: scala degli schermi (50%–200%: sotto il
/// 100% riduce i due schermi centrati in ciascuna metà, sopra il 100% ingrandisce l'immagine e
/// la ritaglia al centro per riempire la metà di ciascun occhio) e distanza fra i due occhi
/// (−25%…+25%, frazione della larghezza di una metà; valori positivi allontanano gli schermi,
/// negativi li avvicinano). Valori agganciati alla griglia dell'1%, come le impostazioni locali
/// del visore Android.
/// </summary>
public sealed record SbsSettings(double Scale = SbsSettings.DefaultScale, double Distance = SbsSettings.DefaultDistance)
{
    public const double MinScale = 0.5;
    public const double MaxScale = 2.0;
    public const double DefaultScale = 1.0;
    public const double MinDistance = -0.25;
    public const double MaxDistance = 0.25;
    public const double DefaultDistance = 0.0;
    public const double Step = 0.05;

    public int ScalePercent => Percent(Scale);
    public int DistancePercent => Percent(Distance);

    /// <summary>Limita la scala all'intervallo 50%–200% e la aggancia all'1%; NaN/infinito → 100%.</summary>
    public static double ClampScale(double value)
    {
        if (!double.IsFinite(value))
        {
            return DefaultScale;
        }

        var clamped = Math.Clamp(value, MinScale, MaxScale);
        return SnapToPercent(clamped);
    }

    /// <summary>Limita la distanza a −25%…+25% e la aggancia all'1%; NaN/infinito → 0%.</summary>
    public static double ClampDistance(double value)
    {
        if (!double.IsFinite(value))
        {
            return DefaultDistance;
        }

        var clamped = Math.Clamp(value, MinDistance, MaxDistance);
        var snapped = SnapToPercent(clamped);
        return snapped == 0.0 ? 0.0 : snapped;
    }

    // Mezzi punti verso +∞: stessa regola di Math.round nella dashboard JS e di roundToInt
    // nell'app Android, così i tre lati mostrano sempre la stessa percentuale. Il confronto
    // esplicito con 0.5 evita l'errore di x + 0.5 sul double immediatamente sotto il mezzo punto.
    private static double SnapToPercent(double value) => NearestPercent(value) / 100.0;

    private static int Percent(double value) => (int)NearestPercent(value);

    private static double NearestPercent(double value)
    {
        var scaled = value * 100.0;
        var floor = Math.Floor(scaled);
        return scaled - floor >= 0.5 ? floor + 1.0 : floor;
    }

    public SbsSettings WithScale(double value) => this with { Scale = ClampScale(value) };

    public SbsSettings WithDistance(double value) => this with { Distance = ClampDistance(value) };

    /// <summary>Incrementa o decrementa la scala di <paramref name="steps"/> passi del 5%.</summary>
    public SbsSettings AdjustedScale(int steps) => WithScale(Scale + steps * Step);

    /// <summary>Incrementa o decrementa la distanza di <paramref name="steps"/> passi del 5%.</summary>
    public SbsSettings AdjustedDistance(int steps) => WithDistance(Distance + steps * Step);

    /// <summary>Toglie eventuali valori fuori griglia o non validi (es. caricati da disco).</summary>
    public SbsSettings Normalized() =>
        new(ClampScale(Scale), ClampDistance(Distance));
}
