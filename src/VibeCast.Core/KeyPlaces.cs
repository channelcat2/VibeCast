namespace VibeCast.Core;

/// <summary>Where the keys of an on-screen keyboard lie, so that up and down lead to the key above and below, also between narrow and wide ones.</summary>
public static class KeyPlaces
{
    /// <summary>How far across the middle of a key is.</summary>
    /// <param name="widths">Of the keys of its row, each with the gap after it.</param>
    public static double Middle(IReadOnlyList<double> widths, int index) => widths.Take(index).Sum() + (index < widths.Count ? widths[index] / 2 : 0);

    /// <summary>The key of another row that lies there, or the last one when that row ends before.</summary>
    public static int At(IReadOnlyList<double> widths, double across)
    {
        for (var i = 0; i < widths.Count; i++) if ((across -= widths[i]) < 0) return i;
        return Math.Max(0, widths.Count - 1);
    }
}
