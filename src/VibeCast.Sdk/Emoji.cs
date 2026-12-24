using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace VibeCast;

/// <summary>
/// Emojis in colour. WPF only draws them in one, but the font of Windows holds each as a pile of plain shapes with a colour for every one, which
/// are read from it here.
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

    /// <summary>The picture in a square of 1 by 1, or null when the font has none in colour.</summary>
    private static Drawing? Of(int rune)
    {
        if (rune < 0x2190) return null; // Digits and the like are in there too, as parts of others.
        if (!Drawn.TryGetValue(rune, out var d)) Drawn[rune] = d = rune == 0x1F52B ? Toy() : Pile(rune);
        return d;
    }

    private static SolidColorBrush Solid(byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromRgb(r, g, b)); s.Freeze(); return s; }

    /// <summary>The toy gun, as the characters hold it. Windows has a green water pistol for it, which is hard to make out when it is small.</summary>
    private static DrawingGroup Toy()
    {
        var all = new DrawingGroup();
        var dark = Solid(0x2A, 0x20, 0x33);
        var edge = new Pen(dark, 0.045) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        void Add(Brush fill, string path, bool line = true) => all.Children.Add(new GeometryDrawing(fill, line ? edge : null, Geometry.Parse(path)));
        // The shot, at the upper left.
        Add(Solid(0xFF, 0x8A, 0x1E), "M0.27,0.34 L0.19,0.43 0.17,0.53 0.11,0.44 0.02,0.45 0.08,0.36 0.03,0.27 0.12,0.28 0.15,0.17 0.21,0.26 0.29,0.21 Z");
        Add(Solid(0xFF, 0xE0, 0x4A), "M0.22,0.345 L0.17,0.39 0.155,0.43 0.13,0.385 0.085,0.385 0.115,0.345 0.09,0.305 0.135,0.31 0.155,0.265 0.18,0.305 0.215,0.30 Z", false);
        // The grip, the guard with the trigger, and the hammer.
        Add(Solid(0xFF, 0x7A, 0x2F), "M0.68,0.50 L0.90,0.47 C0.90,0.58 0.95,0.72 0.97,0.82 C0.97,0.89 0.80,0.91 0.77,0.85 C0.75,0.74 0.72,0.64 0.66,0.58 Z");
        all.Children.Add(new GeometryDrawing(null, new Pen(dark, 0.05), Geometry.Parse("M0.50,0.55 C0.50,0.74 0.66,0.74 0.70,0.62")));
        all.Children.Add(new GeometryDrawing(null, new Pen(dark, 0.045) { EndLineCap = PenLineCap.Round }, Geometry.Parse("M0.61,0.55 C0.61,0.60 0.59,0.62 0.57,0.63")));
        Add(Solid(0x8E, 0x99, 0xAD), "M0.82,0.33 L0.90,0.20 0.97,0.24 0.93,0.40 Z");
        // The barrel with its orange tip, the frame and the drum.
        Add(Solid(0xC3, 0xCC, 0xDB), "M0.36,0.28 L0.90,0.28 C0.95,0.36 0.94,0.47 0.90,0.52 L0.64,0.55 0.50,0.55 0.48,0.45 0.36,0.45 Z");
        Add(Solid(0xFF, 0x7A, 0x2F), "M0.29,0.24 L0.38,0.24 0.38,0.49 0.29,0.49 Z");
        Add(Solid(0x9A, 0xA6, 0xBC), "M0.52,0.25 L0.73,0.25 C0.77,0.33 0.77,0.48 0.73,0.57 L0.52,0.57 C0.48,0.48 0.48,0.33 0.52,0.25 Z");
        all.Children.Add(new GeometryDrawing(null, new Pen(dark, 0.028), Geometry.Parse("M0.54,0.36 L0.71,0.36 M0.54,0.46 L0.71,0.46")));
        all.Freeze();
        return all;
    }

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

    /// <summary>Its shapes in a square of 1 by 1, for a picture of one's own. Null without a font that has it in colour.</summary>
    internal static Drawing? Picture(string emoji) => emoji.Length > 0 && Rune.TryGetRuneAt(emoji, 0, out var r) ? Of(r.Value) : null;

    /// <summary>One emoji. Without a font that has it in colour it is drawn as text.</summary>
    public static FrameworkElement Draw(string emoji, double size)
    {
        if (emoji.Length > 0 && Rune.TryGetRuneAt(emoji, 0, out var r) && Of(r.Value) is { } d)
        {
            // A picture of a fixed size, so that all the shapes are only drawn once while it flies about.
            var all = new DrawingGroup { Children = { new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 1, 1))), d } };
            all.Freeze();
            var image = new DrawingImage(all);
            image.Freeze();
            return new Image { Width = size, Height = size, Source = image, CacheMode = new BitmapCache(2) };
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
            if (!Rune.TryGetRuneAt(one, 0, out var r) || Of(r.Value) is null) { plain.Append(one); continue; }
            Flush();
            label.Inlines.Add(new InlineUIContainer(Draw(one, size * 1.2).Margin(1, 0, 1, 0)) { BaselineAlignment = BaselineAlignment.Center });
        }
        Flush();
        return label;
    }
}
