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
        if (!Drawn.TryGetValue(rune, out var d)) Drawn[rune] = d = rune switch { 0x1F52B => Toy(), 0x1F96B => Can(), _ => Pile(rune) };
        return d;
    }

    private static SolidColorBrush Solid(byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromRgb(r, g, b)); s.Freeze(); return s; }

    /// <summary>The toy gun, as the characters hold it. Windows has a green water pistol for it, which is hard to make out when it is small.</summary>
    private static DrawingGroup Toy()
    {
        // Few large pieces, to be told apart at the size of a letter.
        var all = new DrawingGroup();
        var dark = Solid(0x3A, 0x2C, 0x45);
        void Add(Brush? fill, string path, double line = 0) => all.Children.Add(new GeometryDrawing(fill, line > 0 ? new Pen(dark, line) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round } : null, Geometry.Parse(path)));
        // The shot.
        Add(Solid(0xFF, 0x9A, 0x1E), "M0.25,0.33 L0.16,0.41 0.15,0.56 0.09,0.43 -0.02,0.42 0.05,0.32 -0.02,0.20 0.10,0.22 0.16,0.09 0.18,0.23 Z");
        Add(Solid(0xFF, 0xE8, 0x5A), "M0.20,0.325 L0.13,0.41 0.06,0.325 0.13,0.24 Z");
        // The grip, the guard with the trigger, and the hammer.
        Add(null, "M0.49,0.52 C0.48,0.76 0.66,0.76 0.70,0.60 M0.60,0.52 L0.58,0.63", 0.05);
        Add(Solid(0xFF, 0x7A, 0x2F), "M0.64,0.48 L0.90,0.42 C0.90,0.58 0.98,0.74 1.00,0.86 C0.99,0.95 0.80,0.97 0.76,0.90 C0.74,0.76 0.70,0.62 0.64,0.56 Z");
        Add(Solid(0x8E, 0x9B, 0xB4), "M0.80,0.24 L0.90,0.10 0.99,0.15 0.94,0.34 Z");
        // The barrel with its orange tip, the frame and the drum.
        Add(Solid(0xDC, 0xE4, 0xF0), "M0.34,0.21 L0.88,0.21 C0.96,0.30 0.95,0.44 0.90,0.50 L0.66,0.54 0.46,0.54 0.46,0.44 0.34,0.44 Z");
        Add(Solid(0xFF, 0x7A, 0x2F), "M0.25,0.17 L0.37,0.17 0.37,0.48 0.25,0.48 Z");
        Add(Solid(0x93, 0xA2, 0xBE), "M0.53,0.17 L0.74,0.17 C0.79,0.27 0.79,0.48 0.74,0.58 L0.53,0.58 C0.48,0.48 0.48,0.27 0.53,0.17 Z");
        Add(null, "M0.55,0.31 L0.71,0.31 M0.55,0.44 L0.71,0.44", 0.035);
        all.Freeze();
        return all;
    }

    /// <summary>A can of beer. Windows has only one with food in it.</summary>
    private static DrawingGroup Can()
    {
        var all = new DrawingGroup();
        void Add(Brush fill, string path) => all.Children.Add(new GeometryDrawing(fill, null, Geometry.Parse(path)));
        Add(Solid(0xA9, 0xB3, 0xC2), "M0.24,0.20 L0.32,0.12 0.68,0.12 0.76,0.20 0.76,0.90 0.69,0.98 0.31,0.98 0.24,0.90 Z");
        Add(Solid(0xE0, 0x36, 0x3B), "M0.22,0.23 L0.78,0.23 0.78,0.88 0.22,0.88 Z");
        Add(Solid(0xB9, 0x23, 0x2A), "M0.66,0.23 L0.78,0.23 0.78,0.88 0.66,0.88 Z");
        Add(Solid(0xFF, 0xF4, 0xDC), "M0.22,0.46 L0.78,0.36 0.78,0.64 0.22,0.74 Z");
        Add(Solid(0xF5, 0xB0, 0x2E), "M0.50,0.42 L0.545,0.51 0.64,0.52 0.57,0.585 0.59,0.68 0.50,0.63 0.41,0.68 0.43,0.585 0.36,0.52 0.455,0.51 Z");
        // Open, with foam.
        Add(Solid(0xE6, 0xEB, 0xF2), "M0.30,0.12 C0.30,0.07 0.70,0.07 0.70,0.12 C0.70,0.17 0.30,0.17 0.30,0.12 Z");
        Add(Solid(0xFF, 0xFB, 0xEE), "M0.50,0.13 C0.42,0.12 0.44,0.03 0.52,0.05 C0.53,-0.02 0.64,-0.01 0.64,0.05 C0.72,0.05 0.72,0.14 0.64,0.14 Z");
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
