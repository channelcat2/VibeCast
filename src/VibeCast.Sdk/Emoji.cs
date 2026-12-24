using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>
/// Emojis in colour. Those of the reactions come with VibeCast as pictures. For all others, which WPF only draws in one colour, the font of Windows
/// holds each as a pile of plain shapes with a colour for every one, which are read from it here.
/// </summary>
public static class Emoji
{
    private sealed record Sheet(GlyphTypeface Face, byte[] Colr, byte[] Cpal);
    private static readonly Lazy<Sheet?> Font = new(Read);
    private static readonly Dictionary<int, Drawing?> Drawn = [];

    private static Sheet? Read()
    {
        try
        {
            if (!new Typeface("Segoe UI Emoji").TryGetGlyphTypeface(out var face)) return null;
            using var s = face.GetFontStream();
            byte[] Take(long at, int count) { var b = new byte[count]; s.Position = at; s.ReadExactly(b); return b; }
            var tables = BinaryPrimitives.ReadUInt16BigEndian(Take(4, 2));
            var list = Take(12, tables * 16);
            byte[]? Table(string name)
            {
                for (var i = 0; i < tables; i++)
                    if (Encoding.ASCII.GetString(list, i * 16, 4) == name) return Take(U32(list, i * 16 + 8), (int)U32(list, i * 16 + 12));
                return null;
            }
            return Table("COLR") is { } colr && Table("CPAL") is { } cpal ? new(face, colr, cpal) : null;
        }
        catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException) { return null; }
    }

    private static int U16(byte[] b, int at) => BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at));
    private static uint U32(byte[] b, int at) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));

    /// <summary>What the font has for it in a square of 1 by 1, or null when that has none in colour.</summary>
    private static Drawing? Of(int rune)
    {
        if (rune < 0x2190) return null; // Digits and the like are in there too, as parts of others.
        if (!Drawn.TryGetValue(rune, out var d)) Drawn[rune] = d = Pile(rune);
        return d;
    }

    // ---- The pictures that come with VibeCast ----

    /// <summary>One of the pictures in the folder emoji, which tools/emoji makes, and the colour that stands out in it.</summary>
    private sealed record Art(BitmapSource Image, Color Tone);
    private static readonly ConcurrentDictionary<string, Art?> Pictures = new();

    /// <summary>What an emoji or something that is done to somebody is called there.</summary>
    private static string Name(string emoji) =>
        Core.Pokes.Of(emoji) is { } kind ? Assembly.GetManifestResourceInfo($"emoji/{kind.Id}.png") is null ? Name(kind.Emoji) : kind.Id
        : emoji.Length > 0 && Rune.TryGetRuneAt(emoji, 0, out var r) && r.Value >= 0x2190 ? r.Value.ToString("x") : emoji;
    private static readonly System.Reflection.Assembly Assembly = typeof(Emoji).Assembly;

    private static Art? Of(string emoji) => Pictures.GetOrAdd(Name(emoji), static name =>
    {
        using var s = Assembly.GetManifestResourceStream($"emoji/{name}.png");
        if (s is null) return null;
        var image = BitmapFrame.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var all = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        var (w, h) = (all.PixelWidth, all.PixelHeight);
        var dots = new byte[w * h * 4];
        all.CopyPixels(dots, w * 4, 0);
        // Its strong colours count, and not black, white and grey.
        double r = 0, g = 0, b = 0, sum = 0;
        for (var i = 0; i < dots.Length; i += 64)
        {
            double weight = Math.Max(dots[i], Math.Max(dots[i + 1], dots[i + 2])) - Math.Min(dots[i], Math.Min(dots[i + 1], dots[i + 2])) + 1;
            weight *= weight;
            (b, g, r, sum) = (b + dots[i] * weight, g + dots[i + 1] * weight, r + dots[i + 2] * weight, sum + weight);
        }
        var bright = 255 / Math.Max(1, Math.Max(r, Math.Max(g, b)) / sum);
        var plain = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, dots, w * 4); // So that nothing of the file is kept.
        plain.Freeze();
        return new(plain, Color.FromRgb((byte)Math.Min(255, r / sum * bright), (byte)Math.Min(255, g / sum * bright), (byte)Math.Min(255, b / sum * bright)));
    });

    /// <summary>Has these ready before they are needed. From any thread.</summary>
    internal static void Warm(IEnumerable<string> all) { foreach (var e in all) _ = Of(e); }
    /// <summary>Gives back the memory of all of them. They come back by themselves.</summary>
    internal static void Forget() => Pictures.Clear();
    /// <summary>The colour that stands out in it.</summary>
    internal static Color Tone(string emoji) => Of(emoji)?.Tone ?? Colors.White;
    /// <summary>It is one of the pictures that come with VibeCast.</summary>
    internal static bool Has(string emoji) => Of(emoji) is not null;

    private static DrawingGroup? Pile(int rune)
    {
        if (Font.Value is not { } f || !f.Face.CharacterToGlyphMap.TryGetValue(rune, out var glyph)) return null;
        try
        {
            var (c, p) = (f.Colr, f.Cpal);
            var (glyphs, layers) = ((int)U32(c, 4), (int)U32(c, 8));
            var (low, high) = (0, U16(c, 2) - 1);
            while (low <= high)
            {
                var mid = (low + high) / 2;
                var at = glyphs + mid * 6;
                var g = U16(c, at);
                if (g < glyph) { low = mid + 1; continue; }
                if (g > glyph) { high = mid - 1; continue; }
                var all = new DrawingGroup();
                for (var i = 0; i < U16(c, at + 4); i++)
                {
                    var layer = layers + (U16(c, at + 2) + i) * 4;
                    var colour = U16(c, layer + 2);
                    Brush fill = Brushes.White; // The colour of the text.
                    if (colour != 0xFFFF)
                    {
                        var k = (int)U32(p, 8) + (U16(p, 12) + colour) * 4;
                        fill = new SolidColorBrush(Color.FromArgb(p[k + 3], p[k + 2], p[k + 1], p[k]));
                    }
                    all.Children.Add(new GeometryDrawing(fill, null, f.Face.GetGlyphOutline((ushort)U16(c, layer), 1, 1)));
                }
                if (all.Bounds is not { IsEmpty: false, Width: > 0, Height: > 0 } b) return null;
                var by = 1 / Math.Max(b.Width, b.Height);
                all.Transform = new MatrixTransform(by, 0, 0, by, (1 - b.Width * by) / 2 - b.X * by, (1 - b.Height * by) / 2 - b.Y * by);
                all.Freeze();
                return all;
            }
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException) { }
        return null;
    }

    /// <summary>It in a square of 1 by 1, for a picture of one's own. Null without one in colour.</summary>
    internal static Drawing? Picture(string emoji)
    {
        if (Of(emoji) is { } art)
        {
            var all = new DrawingGroup { Children = { new ImageDrawing(art.Image, new Rect(0, 0, 1, 1)) } };
            RenderOptions.SetBitmapScalingMode(all, BitmapScalingMode.HighQuality);
            all.Freeze();
            return all;
        }
        return emoji.Length > 0 && Rune.TryGetRuneAt(emoji, 0, out var r) ? Of(r.Value) : null;
    }

    /// <summary>One emoji, or the sign of something that is done to somebody. One that is only in a font without colours is drawn as text.</summary>
    /// <param name="sharp">So many times larger it can get without becoming soft.</param>
    public static FrameworkElement Draw(string emoji, double size, double sharp = 2)
    {
        if (Of(emoji) is { } art)
        {
            var picture = new Image { Width = size, Height = size, Source = art.Image, CacheMode = new BitmapCache(sharp) };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            return picture;
        }
        if (emoji.Length > 0 && Rune.TryGetRuneAt(emoji, 0, out var r) && Of(r.Value) is { } d)
        {
            // A picture of a fixed size, so that all the shapes are only drawn once while it flies about.
            var all = new DrawingGroup { Children = { new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 1, 1))), d } };
            all.Freeze();
            var image = new DrawingImage(all);
            image.Freeze();
            return new Image { Width = size, Height = size, Source = image, CacheMode = new BitmapCache(sharp) };
        }
        return new Viewbox { Width = size, Height = size, Child = new TextBlock { Text = emoji, FontFamily = new("Segoe UI Emoji"), Foreground = Brushes.White } };
    }

    /// <summary>Words as <see cref="Ui.Label"/> writes them, with the emojis among them in colour.</summary>
    public static TextBlock Words(string text, double size, Brush? colour = null, double maxWidth = double.PositiveInfinity)
    {
        var label = Ui.Label("", size, colour, maxWidth: maxWidth);
        var plain = new StringBuilder();
        void Flush() { if (plain.Length > 0) label.Inlines.Add(new Run(plain.ToString())); plain.Clear(); }
        for (var all = StringInfo.GetTextElementEnumerator(text); all.MoveNext();)
        {
            var one = all.GetTextElement();
            if (!Rune.TryGetRuneAt(one, 0, out var r) || r.Value < 0x2190 || Of(one) is null && Of(r.Value) is null) { plain.Append(one); continue; }
            Flush();
            label.Inlines.Add(new InlineUIContainer(Draw(one, size * 1.2).Margin(1, 0, 1, 0)) { BaselineAlignment = BaselineAlignment.Center });
        }
        Flush();
        return label;
    }
}
