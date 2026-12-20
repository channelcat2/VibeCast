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
    public static bool Fits(double fps, int hz)
    {
        if (fps <= 0 || hz <= 0) return false;
        var ratio = Exact(hz) / fps;
        var whole = Math.Round(ratio);
        return whole >= 1 && Math.Abs(ratio - whole) / whole < 0.0005;
    }

    /// <summary>The rate to switch to, or null when the current one already fits or nothing does.</summary>
    public static int? Pick(double fps, int currentHz, IEnumerable<int> available)
    {
        if (fps <= 0 || Fits(fps, currentHz)) return null;
        var best = available.Where(hz => Fits(fps, hz)).DefaultIfEmpty(0).Max();
        return best == 0 ? null : best;
    }
}
