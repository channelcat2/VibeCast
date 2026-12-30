namespace VibeCast.Core;

/// <summary>
/// The light of films without HDR on a screen that is in HDR. Left to Windows, their white is as bright as its slider for ordinary windows says, which is
/// often two to four times what they were made for, and their shadows are lifted, because Windows reads them with another curve. So VLC turns them into
/// HDR10 itself: white is 100 nits, as in the studio, and the curve is that of a television. In a room that is not dark that is dim, so VibeCast can
/// give every point of the picture the same times more light. Shadows keep their distance to the rest that way.
/// </summary>
public static class FilmLight
{
    /// <summary>What VLC makes of white, and what studios master ordinary films at, in nits.</summary>
    public const int WhiteNits = 100;

    /// <summary>White of films without HDR for whoever has not chosen, in nits. One of <see cref="Whites"/>.</summary>
    public const int UsualNits = 200;

    /// <summary>What can be chosen for white, in nits. <see cref="Windows"/> is apart from these.</summary>
    public static readonly int[] Whites = [100, 200, 280];

    /// <summary>Instead of nits: Windows shows the film, as bright as its slider says.</summary>
    public const int Windows = 0;

    /// <summary>How bright white is to be, in nits, or <see cref="Windows"/>.</summary>
    /// <param name="chosen">Null when nobody chose.</param>
    /// <param name="original">The switch there was before the choice. Whoever turned it off keeps what Windows makes of films.</param>
    public static int White(int? chosen, bool original) => chosen is { } nits ? nits == Windows || Whites.Contains(nits) ? nits : UsualNits : original ? UsualNits : Windows;

    private const double M1 = 2610 / 16384.0, M2 = 2523 / 32.0, C1 = 3424 / 4096.0, C2 = 2413 / 128.0, C3 = 2392 / 128.0;

    /// <summary>
    /// Whether VLC can turn a film with this curve into HDR10. It takes an unknown one for the usual one. It reads bt470bg as much darker than anybody else does,
    /// and has no way at all for the others.
    /// </summary>
    /// <param name="curve">As Plex calls it, null when the file does not say.</param>
    public static bool Knows(string? curve) => curve?.ToLowerInvariant() is null or "" or "unknown" or "unspecified" or "bt709" or "smpte170m" or "bt2020-10" or "bt2020-12" or "iec61966-2-1" or "bt470m";

    /// <summary>
    /// Whether a film is surely one without HDR. A file with more than 8 bits that does not name its curve may be HDR that Plex did not recognise. VLC sees for itself what
    /// it is and leaves HDR alone, but making that brighter would burn out its lamps.
    /// </summary>
    /// <param name="curve">As Plex calls it, null when the file does not say.</param>
    /// <param name="bits">Of each colour, null when Plex does not say.</param>
    public static bool Sure(string? curve, int? bits) => curve?.ToLowerInvariant() is not (null or "" or "unknown" or "unspecified") || bits == 8;

    /// <summary>From the PQ curve to nits. Both ends are 0 to 1 and 0 to 10000.</summary>
    public static double Nits(double pq)
    {
        var p = Math.Pow(Math.Clamp(pq, 0, 1), 1 / M2);
        return 10000 * Math.Pow(Math.Max(p - C1, 0) / (C2 - C3 * p), 1 / M1);
    }

    /// <summary>A grey of the 10-bit picture that VLC makes, back as it is in the film, up to 255.</summary>
    public static byte Plain(int code) => (byte)Math.Round(255 * Math.Pow(Math.Min(1, Nits(code / 1023.0) / WhiteNits), 0.45));
}
