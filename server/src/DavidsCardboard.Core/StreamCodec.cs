namespace DavidsCardboard.Core;

/// <summary>Algoritmi di compressione dei frame dello schermo selezionabili dalla dashboard.</summary>
public enum StreamCodec
{
    /// <summary>JPEG qualità configurabile (GDI+): frame piccoli, codec equilibrato.</summary>
    Jpeg,

    /// <summary>BMP non compresso: nessuna compressione, frame molto più grandi ma codifica quasi nulla.</summary>
    Bmp,
}

/// <summary>Token e conversione testuale dei codec di streaming (condivisi fra API, store e dashboard).</summary>
public static class StreamCodecInfo
{
    public const string JpegToken = "jpeg";
    public const string BmpToken = "bmp";

    public static string[] Available { get; } = { JpegToken, BmpToken };

    public static string ToToken(this StreamCodec codec) => codec == StreamCodec.Bmp ? BmpToken : JpegToken;

    public static bool TryParse(string? token, out StreamCodec codec)
    {
        switch (token?.Trim().ToLowerInvariant())
        {
            case JpegToken:
                codec = StreamCodec.Jpeg;
                return true;
            case BmpToken:
                codec = StreamCodec.Bmp;
                return true;
            default:
                codec = StreamCodec.Jpeg;
                return false;
        }
    }

    public static StreamCodec ParseOrDefault(string? token) =>
        TryParse(token, out var codec) ? codec : StreamCodec.Jpeg;
}
