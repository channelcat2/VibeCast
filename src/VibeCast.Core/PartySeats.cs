namespace VibeCast.Core;

/// <summary>Something that lies in front of the characters, such as a round button, on a page of 1920 by 1080.</summary>
/// <param name="Round">The radius of its corners.</param>
public readonly record struct InFront(double X, double Y, double Wide, double High, double Round);

/// <summary>What the characters of a party let through where they sit in front of an app: they stay at the bottom, and the buttons are seen before them.</summary>
public static class PartySeats
{
    /// <summary>Whether something of the app lies there. It comes with any button, and is gone a while after the last one.</summary>
    /// <param name="since">When the app, or the film in it, came on. What opened it brings up nothing.</param>
    /// <param name="film">A film is on. Without one the mouse brings up nothing at the bottom.</param>
    public static bool Covered(long now, long input, long since, bool film, bool mouse) => input > since && now - input < 4000 && (film || !mouse);

    /// <summary>How wide the names under the characters may be. A long one takes the room that short ones beside it leave.</summary>
    /// <param name="wants">How wide each would like to be, from left to right.</param>
    /// <param name="step">From the middle of one to the middle of the next.</param>
    /// <param name="first">From the edge of the screen to the middle of the first.</param>
    public static double[] Names(IReadOnlyList<double> wants, double step, double first)
    {
        const double gap = 3, edge = 2;
        var all = wants.Select(w => Math.Min(w, step - gap)).ToArray();
        for (var i = 0; i < all.Length; i++)
        {
            if (wants[i] <= all[i]) continue;
            var left = i == 0 ? first - edge : step - gap - all[i - 1] / 2;
            var right = i == all.Length - 1 ? double.MaxValue : step - gap - all[i + 1] / 2;
            all[i] = Math.Min(wants[i], Math.Max(all[i], 2 * Math.Min(left, right)));
        }
        return all;
    }

    public const int Most = 32;

    /// <summary>What a page says about its buttons, which are parts of its window: x, y, width, height and the radius for each. Any page could say anything, so what makes no sense is left out.</summary>
    /// <param name="left">Where the characters' page begins in the window, and all other sizes, in the same units.</param>
    public static List<InFront> Read(IReadOnlyList<double> numbers, double width, double height, double left, double scale)
    {
        var all = new List<InFront>();
        for (var i = 0; i + 4 < numbers.Count && all.Count < Most; i += 5)
        {
            var (x, y, w, h, r) = (numbers[i], numbers[i + 1], numbers[i + 2], numbers[i + 3], numbers[i + 4]);
            if (!(x is > -1 and < 2 && y is > -1 and < 2 && w is > 0 and <= 1.5 && h is > 0 and <= 1.5 && r is >= 0 and <= 1)) continue;
            all.Add(new((x * width - left) / scale, 1080 - (1 - y) * height / scale, w * width / scale, h * height / scale, r * height / scale));
        }
        return all;
    }
}
