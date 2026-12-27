namespace VibeCast.Core;

/// <summary>
/// The light of films without HDR on a screen that is in HDR. Left to Windows, their white is as bright as its slider for ordinary windows says, which is
/// often two to four times what they were made for, and their shadows are lifted, because Windows reads them with another curve. So VLC turns them into
/// HDR10 itself: white is 100 nits, as in the studio, and the curve is that of a television. A film's HDR version has nearly the same light, apart from its lamps.
/// </summary>
public static class FilmLight
{
    /// <summary>What VLC makes of white, and what studios master ordinary films at, in nits.</summary>
    public const int WhiteNits = 100;

    private const double M1 = 2610 / 16384.0, M2 = 2523 / 32.0, C1 = 3424 / 4096.0, C2 = 2413 / 128.0, C3 = 2392 / 128.0;

    /// <summary>
    /// Whether VLC can turn a film with this curve into HDR10. It takes an unknown one for the usual one. It reads bt470bg as much darker than anybody else does,
    /// and has no way at all for the others.
    /// </summary>
    /// <param name="curve">As Plex calls it, null when the file does not say.</param>
    public static bool Knows(string? curve) => curve?.ToLowerInvariant() is null or "" or "unknown" or "unspecified" or "bt709" or "smpte170m" or "bt2020-10" or "bt2020-12" or "iec61966-2-1" or "bt470m";

    /// <summary>From the PQ curve to nits. Both ends are 0 to 1 and 0 to 10000.</summary>
    public static double Nits(double pq)
    {
        var p = Math.Pow(Math.Clamp(pq, 0, 1), 1 / M2);
        return 10000 * Math.Pow(Math.Max(p - C1, 0) / (C2 - C3 * p), 1 / M1);
    }

    /// <summary>A grey of the 10-bit picture that VLC makes, back as it is in the film, up to 255.</summary>
    public static byte Plain(int code) => (byte)Math.Round(255 * Math.Pow(Math.Min(1, Nits(code / 1023.0) / WhiteNits), 0.45));
}
