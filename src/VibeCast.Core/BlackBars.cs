namespace VibeCast.Core;

/// <summary>
/// The picture of a film without the black bars that are part of the video, such as those of a 2.39:1 film that is stored as 16:9.
/// Both are shares of the video's height. (0, 0) is a video without bars, or one that must be shown whole.
/// </summary>
public readonly record struct FilmPicture(double Top, double Bottom)
{
    public bool Whole => Top <= 0 && Bottom <= 0;
    public double Height => 1 - Top - Bottom;
}

/// <summary>
/// Finds black bars above and below a film's picture from pictures all over the film. A dark scene looks as if it had larger bars, and in some films
/// a few scenes are taller than the rest. So the bars are only what is black in every picture, and only when several pictures end exactly there.
/// </summary>
public static class BlackBars
{
    /// <summary>Video has black at 16 of 255. Compression leaves a little noise in it.</summary>
    private const int Dark = 24;
    /// <summary>So many pictures have to end exactly where the bars begin.</summary>
    private const int Agreeing = 3;

    /// <summary>The black rows at the top and at the bottom of one picture. Null when it could not be decoded: what is missing then is an even grey.</summary>
    /// <param name="light">The brightness of each pixel, row after row.</param>
    public static (int Top, int Bottom)? Of(ReadOnlySpan<byte> light, int width, int height)
    {
        var grey = 0;
        foreach (var p in light[..(width * height)]) if (p is >= 126 and <= 130) grey++;
        if (grey > width * height * 0.4) return null;
        int top = 0, bottom = 0;
        while (top < height && IsBlack(light.Slice(top * width, width))) top++;
        while (bottom < height - top && IsBlack(light.Slice((height - 1 - bottom) * width, width))) bottom++;
        return (top, bottom);
    }

    private static bool IsBlack(ReadOnlySpan<byte> row)
    {
        var lit = 0;
        foreach (var p in row) if (p > Dark && ++lit > 1) return false;
        return true;
    }

    /// <summary>What these pictures say about the film. Null when they are not enough to tell.</summary>
    /// <param name="seen">The black rows of each picture.</param>
    /// <param name="shape">Width over height of the whole video.</param>
    public static FilmPicture? Judge(IEnumerable<(int Top, int Bottom)> seen, int height, double shape)
    {
        var all = seen.Where(s => s.Top < height * 0.45).ToList(); // Otherwise next to nothing can be seen in it.
        if (all.Count == 0) return null;
        var (top, bottom) = (all.Min(s => s.Top), all.Min(s => s.Bottom));
        if (top < height * 0.015 || bottom < height * 0.015) return new FilmPicture(); // Something is there, in at least one of them.
        var near = Math.Max(1, height / 540);
        if (all.Count(s => s.Top <= top + near) < Agreeing || all.Count(s => s.Bottom <= bottom + near) < Agreeing) return null;
        if (Math.Abs(top - bottom) > height * 0.03) return null; // Bars are the same size. This is more likely a dark floor or sky.
        // A few rows of them stay, which shows when a picture reaches into them after all. See FilmFilter.Watch.
        var rest = Math.Max(2, height / 540);
        var picture = new FilmPicture((double)(top - rest) / height, (double)(bottom - rest) / height);
        return shape / picture.Height is > 1.8 and < 3 ? picture : new FilmPicture();
    }

    /// <summary>
    /// Whether the picture reaches into the bars, by one row of them on the screen. Subtitles light up only a part of a row, and a picture that was not
    /// decoded, or a white flash, is even all along it.
    /// </summary>
    /// <param name="light">The brightest colour of each pixel, up to 255.</param>
    public static bool Reaches(ReadOnlySpan<byte> light)
    {
        if (light.IsEmpty) return false;
        int lit = 0, low = 255, high = 0;
        foreach (var p in light)
        {
            if (p > 16) lit++;
            (low, high) = (Math.Min(low, p), Math.Max(high, p));
        }
        return lit > light.Length * 0.3 && high - low > 12;
    }

    /// <summary>
    /// Places all over a film, from here to its end first and then from its start, so that a scene of another shape is known before it plays.
    /// </summary>
    public static IEnumerable<long> Places(long from, long length, long step)
    {
        for (var at = from; at < length - 2000; at += step) yield return at;
        for (var at = step / 2; at < from; at += step) yield return at;
    }

    /// <summary>Whether leaving the bars out makes the picture larger in a window of this shape. Never on a 16:9 screen, nor in a 16:9 window whose title bar takes a little of its height.</summary>
    public static bool Helps(double window, double video) => window > 2 && window > video * 1.01;
}
