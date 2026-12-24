namespace VibeCast.Core;

/// <summary>A colour, each part from 0 to 255.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Of(uint rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>Hue in degrees, the others from 0 to 1.</summary>
    public (double Hue, double Saturation, double Lightness) Hsl()
    {
        var (r, g, b) = (R / 255.0, G / 255.0, B / 255.0);
        var (max, min) = (Math.Max(r, Math.Max(g, b)), Math.Min(r, Math.Min(g, b)));
        var (l, d) = ((max + min) / 2, max - min);
        if (d < 1e-6) return (0, 0, l);
        var h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h * 60, d / (1 - Math.Abs(2 * l - 1)), l);
    }

    public static Rgb From(double hue, double saturation, double lightness)
    {
        var c = (1 - Math.Abs(2 * lightness - 1)) * saturation;
        double Part(double n)
        {
            var k = (n + hue / 30) % 12;
            return lightness - c / 2 * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1));
        }
        return new(Byte(Part(0)), Byte(Part(8)), Byte(Part(4)));
        static byte Byte(double v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);
    }

    /// <summary>How light it looks, as the rules for readable text count it.</summary>
    public double Luminance => 0.2126 * Line(R) + 0.7152 * Line(G) + 0.0722 * Line(B);
    private static double Line(byte v) => v / 255.0 is var c && c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

    /// <summary>From 1 to 21. Text needs 4.5.</summary>
    public static double Contrast(Rgb a, Rgb b) => (Math.Max(a.Luminance, b.Luminance) + 0.05) / (Math.Min(a.Luminance, b.Luminance) + 0.05);
}

/// <summary>The colours of a page about one title, from its own pictures.</summary>
/// <param name="Deep">Behind everything. Always dark, so white words can be read.</param>
/// <param name="Accent">For what is chosen and for headings. Always readable on <paramref name="Deep"/>.</param>
/// <param name="Second">Another colour of the picture, for the light behind the page.</param>
/// <param name="Ink">Words on <paramref name="Accent"/>.</param>
public sealed record TitlePalette(Rgb Deep, Rgb Accent, Rgb Second, Rgb Ink)
{
    /// <summary>VibeCast's own colours, for a title without a picture or one without any colour.</summary>
    public static TitlePalette Plain { get; } = new(Rgb.Of(0x0E1013), Rgb.Of(0xE5A00D), Rgb.Of(0x3A2A10), Rgb.Of(0x14110A));

    private const int Hues = 36;

    /// <param name="bgra">Four bytes for each point: blue, green, red and one more.</param>
    public static TitlePalette From(ReadOnlySpan<byte> bgra)
    {
        Span<double> weight = stackalloc double[Hues], colourful = stackalloc double[Hues];
        double coloured = 0;
        var points = bgra.Length / 4;
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            var (h, s, l) = new Rgb(bgra[i + 2], bgra[i + 1], bgra[i]).Hsl();
            var chroma = (1 - Math.Abs(2 * l - 1)) * s;
            if (chroma < 0.12) continue;
            // Colours that catch the eye count for more than large dull areas.
            var w = chroma * chroma;
            var bin = (int)(h / 360 * Hues) % Hues;
            weight[bin] += w;
            colourful[bin] += w * s;
            coloured += w;
        }
        if (points == 0 || coloured / points < 0.0035) return Plain;

        // Neighbours belong together: a sunset is one colour and not three.
        Span<double> sum = stackalloc double[Hues];
        for (var i = 0; i < Hues; i++) sum[i] = weight[i] + 0.6 * (weight[(i + 1) % Hues] + weight[(i + Hues - 1) % Hues]);
        var one = Largest(sum, -1);
        var two = Largest(sum, one);
        var hue = Middle(weight, one);
        var strong = Math.Clamp(colourful[one] / Math.Max(1e-9, weight[one]), 0.5, 0.88);
        var other = two >= 0 && sum[two] > 0.12 * sum[one] ? Middle(weight, two) : (hue + 32) % 360;

        var deep = Rgb.From(hue, 0.42, 0.062);
        var light = 0.58;
        var accent = Rgb.From(hue, strong, light);
        while (Rgb.Contrast(accent, deep) < 7.5 && light < 0.86) accent = Rgb.From(hue, strong, light += 0.02);
        return new(deep, accent, Rgb.From(other, 0.6, 0.3), Rgb.From(hue, 0.5, 0.07));
    }

    /// <summary>The bin with the most in it, at least 50 degrees from another one.</summary>
    private static int Largest(ReadOnlySpan<double> sum, int apart)
    {
        var best = -1;
        for (var i = 0; i < Hues; i++)
        {
            var away = apart < 0 ? Hues : Math.Min((i - apart + Hues) % Hues, (apart - i + Hues) % Hues);
            if (away >= 5 && sum[i] > 0 && (best < 0 || sum[i] > sum[best])) best = i;
        }
        return best;
    }

    private static double Middle(ReadOnlySpan<double> weight, int bin)
    {
        double all = 0, at = 0;
        for (var k = -1; k <= 1; k++)
        {
            var w = weight[(bin + k + Hues) % Hues];
            all += w;
            at += w * (bin + k + 0.5);
        }
        return (at / Math.Max(1e-9, all) * 360 / Hues + 360) % 360;
    }
}

/// <summary>What moves behind the page of a title.</summary>
public enum TitleMood { Snow, Embers, Stars, Petals, Confetti, Dust, Rain, Bubbles }

public static class TitleMoods
{
    // The most telling genre first. The names are those of Plex and JustWatch.
    private static readonly (string Genre, TitleMood Mood)[] Known =
    [
        ("documentary", TitleMood.Dust), ("western", TitleMood.Dust), ("history", TitleMood.Dust), ("sciencefiction", TitleMood.Stars), ("scifi", TitleMood.Stars),
        ("horror", TitleMood.Embers), ("war", TitleMood.Embers), ("kids", TitleMood.Bubbles), ("family", TitleMood.Bubbles), ("children", TitleMood.Bubbles),
        ("fantasy", TitleMood.Snow), ("romance", TitleMood.Petals), ("crime", TitleMood.Rain), ("mystery", TitleMood.Rain), ("thriller", TitleMood.Rain),
        ("music", TitleMood.Confetti), ("comedy", TitleMood.Confetti), ("action", TitleMood.Embers), ("adventure", TitleMood.Dust), ("animation", TitleMood.Bubbles),
    ];

    public static TitleMood Of(IEnumerable<string> genres)
    {
        var all = genres.Select(Catalog.Plain).ToList();
        foreach (var (genre, mood) in Known)
            if (all.Any(g => g.Contains(genre, StringComparison.Ordinal))) return mood;
        return TitleMood.Snow;
    }
}
