namespace VibeCast.Core;

public static class RefreshRate
{
    /// <summary>Windows reports NTSC rates rounded down: 23 means 23.976, 59 means 59.94, 119 means 119.88.</summary>
    public static double Exact(int hz) => hz switch
    {
        23 or 29 or 47 or 59 or 71 or 89 or 119 or 143 or 239 => (hz + 1) / 1.001,
        _ => hz,
    };

    /// <summary>True when every film frame can be shown for the same number of screen refreshes.</summary>
    public static bool Fits(double fps, int hz) => Fits(fps, hz, 0.0005);

    /// <summary>
    /// True when a switch would gain nothing anyone can see. Film is 23.976 a second, so at 120 Hz one frame in about 200 stays for one
    /// refresh more, 8 ms. Switching to 119.88 Hz for that would turn the screen black for a second, before and after the film.
    /// </summary>
    private static bool GoodEnough(double fps, int hz) => Fits(fps, hz, hz >= 100 ? 0.0015 : 0.0005);

    private static bool Fits(double fps, int hz, double tolerance)
    {
        if (fps <= 0 || hz <= 0) return false;
        var ratio = Exact(hz) / fps;
        var whole = Math.Round(ratio);
        return whole >= 1 && Math.Abs(ratio - whole) / whole < tolerance;
    }

    /// <summary>The rate to switch to, or null when the current one is good enough or nothing fits.</summary>
    public static int? Pick(double fps, int currentHz, IEnumerable<int> available)
    {
        if (fps <= 0 || GoodEnough(fps, currentHz)) return null;
        var best = available.Where(hz => Fits(fps, hz)).DefaultIfEmpty(0).Max();
        return best == 0 ? null : best;
    }
}
