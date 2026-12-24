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
        if (!Drawn.TryGetValue(rune, out var d)) Drawn[rune] = d = Pile(rune);
        return d;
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
