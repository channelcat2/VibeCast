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
