using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The ratings of a title in VibeCast's own pages: a small picture of who gave each, and the number. The scripts draw the same in the streaming apps,
/// see vibecastRatedLooks in common.js.
/// </summary>
internal static class RatingMarks
{
    private static readonly Dictionary<string, ImageSource> Drawn = [];
    private static readonly Brush Back = Frozen(Color.FromArgb(0xE0, 0x0B, 0x0D, 0x10)), Edge = Frozen(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));

    /// <summary>The picture and the number, about as high as <paramref name="size"/>, the size of its letters.</summary>
    /// <param name="named">Says in words who rates, for a page that has room.</param>
    public static FrameworkElement One(Score s, double size, bool named = false)
    {
        var number = s.Value.TrimEnd('%');
        var value = Ui.Label(number, size, bold: true);
        if (number != s.Value) value.Inlines.Add(new Run("%") { FontSize = size * 0.72, FontWeight = FontWeights.SemiBold, Foreground = Ui.Dim });
        value.VerticalAlignment = VerticalAlignment.Center;
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { new Image { Source = Picture(RatingIcon.Of(s)), Width = size * 1.3, Height = size * 1.3, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, size * 0.36, 0) }, value },
        };
        if (named)
        {
            var who = Ui.Label(RatingIcon.NameOf(s), size * 0.74, Ui.Dim);
            who.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(who.Margin(size * 0.4, size * 0.08, 0, 0));
        }
        foreach (var t in row.Children.OfType<TextBlock>()) TextOptions.SetTextHintingMode(t, TextHintingMode.Animated);
        AutomationProperties.SetName(row, $"{RatingIcon.NameOf(s)} {s.Value}");
        return row;
    }

    /// <summary>The same on a dark plate, so that it can be read on any picture.</summary>
    public static FrameworkElement Plate(Score s, double size, bool named = false) => new Border
    {
        Background = Back, BorderBrush = Edge, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(size * 0.9), Height = size * 1.8,
        Padding = new Thickness(size * 0.42, 0, size * 0.62, 0), Child = One(s, size, named),
    };

    /// <summary>Those that somebody wants to see. The window says so, from the settings of who is here.</summary>
    internal static Func<IEnumerable<Score>, IReadOnlyList<Score>> Shown { get; set; } = all => [.. all];

    private const string Gap = "   ·   ";

    /// <summary>Writes a line about a title, with those of its ratings at the end that are <see cref="Shown"/>.</summary>
    /// <param name="last">What comes between the words and the ratings.</param>
    /// <param name="most">How wide the line may be. When it is longer, its last words go, because Windows would draw a picture behind the "…".</param>
    public static void Say(TextBlock line, string words, IReadOnlyList<Score> scores, string last = Gap, double most = double.PositiveInfinity)
    {
        scores = Shown(scores);
        line.Inlines.Clear();
        if (words.Length > 0) line.Inlines.Add(new Run(scores.Count > 0 ? words + last : words));
        var size = line.FontSize;
        for (var i = 0; i < scores.Count; i++)
        {
            var s = scores[i];
            if (i > 0) line.Inlines.Add(new Run("     "));
            if (!RatingIcon.Knows(s)) { line.Inlines.Add(new Run(s.Words)); continue; }
            line.Inlines.Add(new InlineUIContainer(new Image { Source = Picture(RatingIcon.Of(s)), Width = size * 1.15, Height = size * 1.15, Margin = new Thickness(0, -size * 0.2, size * 0.3, -size * 0.2) }) { BaselineAlignment = BaselineAlignment.Center });
            line.Inlines.Add(new Run(s.Value) { FontWeight = FontWeights.SemiBold, Foreground = Ui.Text });
        }
        if (scores.Count > 0 && most < double.PositiveInfinity && words.LastIndexOf(Gap, StringComparison.Ordinal) is > 0 and var end)
        {
            line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (line.DesiredSize.Width > most) { Say(line, words[..end], scores, last, most); return; }
        }
        AutomationProperties.SetName(line, string.Join(", ", new[] { words }.Concat(scores.Select(s => s.Words)).Where(w => w.Length > 0)));
    }

    /// <summary>Draws them beside each other, for what is not made of elements. Returns how high they are.</summary>
    /// <param name="text">Sets words in this size.</param>
    public static double Draw(DrawingContext dc, IReadOnlyList<Score> scores, Point at, double size, double width, Func<string, FormattedText> text)
    {
        var (x, high) = (at.X, 0.0);
        foreach (var s in scores)
        {
            var known = RatingIcon.Knows(s);
            var t = text(known ? s.Value : s.Words);
            var picture = known ? size * 1.2 : 0;
            if (x > at.X && x + picture + t.Width > at.X + width) break; // Half of one would mislead.
            if (known) dc.DrawImage(Picture(RatingIcon.Of(s)), new Rect(x, at.Y + (t.Height - picture) / 2, picture, picture));
            if (known) x += picture + size * 0.3;
            dc.DrawText(t, new Point(x, at.Y));
            x += t.Width + size * 0.9;
            high = Math.Max(high, t.Height);
        }
        return high;
    }

    /// <summary>Always the whole square of 24, so that all of them are equally large.</summary>
    private static ImageSource Picture(RatingIcon icon)
    {
        if (Drawn.TryGetValue(icon.Id, out var known)) return known;
        var all = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(0, 0, 24, 24)) };
        all.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
        foreach (var l in icon.Layers)
            all.Children.Add(new GeometryDrawing(Ink(l.Fill), Ink(l.Line) is { } line ? new Pen(line, l.Width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round } : null, Geometry.Parse(l.Path)));
        var image = new DrawingImage(all);
        image.Freeze();
        return Drawn[icon.Id] = image;
    }

    private static Brush? Ink(string? rgb) => rgb is null ? null : Frozen((Color)ColorConverter.ConvertFromString("#" + rgb));
    private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
}
