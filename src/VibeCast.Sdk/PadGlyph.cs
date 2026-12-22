using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The game controller that was used last, as long as nothing else was used after it. Since version 4.</summary>
public static class PadInHand
{
    /// <summary>Null while a remote, a keyboard or a mouse is used.</summary>
    public static PadStyle? Style { get; private set; }
    public static event Action? Changed;

    /// <summary><see cref="InHand"/> has something else.</summary>
    internal static void Follow()
    {
        PadStyle? style = InHand.With == Hand.Controller ? InHand.Pad : null;
        if (Style == style) return;
        Style = style;
        Changed?.Invoke();
    }

    /// <summary>The same as <see cref="InHand.Say"/>, from before there was that.</summary>
    public static string Say(string text) => InHand.Say(text);
}

/// <summary>Draws the buttons of controllers as they look on them. Since version 4.</summary>
public static class PadGlyph
{
    private static readonly Brush Face = Solid(0x2B, 0x2C, 0x35), Edge = Solid(0x5C, 0x5E, 0x6C), Off = Solid(0x5C, 0x5E, 0x6C);
    private static Brush Solid(byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromRgb(r, g, b)); s.Freeze(); return s; }

    private static readonly Dictionary<PadButton, Brush> Shapes = new() { [PadButton.South] = Solid(0x8F, 0xB4, 0xF2), [PadButton.East] = Solid(0xF2, 0x7D, 0x7D), [PadButton.West] = Solid(0xE5, 0x9A, 0xD6), [PadButton.North] = Solid(0x6F, 0xD6, 0xB8) };
    private static readonly Dictionary<PadButton, Brush> Letters = new() { [PadButton.South] = Solid(0x7F, 0xCF, 0x5A), [PadButton.East] = Solid(0xF0, 0x6A, 0x5C), [PadButton.West] = Solid(0x5F, 0xAE, 0xF5), [PadButton.North] = Solid(0xF2, 0xC2, 0x3E) };

    /// <summary>One button. Several directions together make one cross.</summary>
    public static FrameworkElement Draw(PadStyle style, double size, params PadButton[] buttons)
    {
        var b = buttons[0];
        if (b is >= PadButton.Up and <= PadButton.Right) return Cross(size, buttons);
        var name = PadNames.Of(style, b);
        if (b <= PadButton.North || b is PadButton.Menu or PadButton.View && style is PadStyle.Xbox or PadStyle.Switch)
            return Box(size, new Ellipse { Width = 23, Height = 23, Fill = Face, Stroke = Edge, StrokeThickness = 1.1, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, Mark(style, b, null));
        var t = Ui.Label(name, size * 0.5, Brushes.White, true);
        (t.TextWrapping, t.VerticalAlignment, t.HorizontalAlignment) = (TextWrapping.NoWrap, VerticalAlignment.Center, HorizontalAlignment.Center);
        return new Border
        {
            Height = size * 0.86, MinWidth = size * 1.3, CornerRadius = new CornerRadius(size * 0.26), Background = Face, BorderBrush = Edge, BorderThickness = new Thickness(1.5),
            Padding = new Thickness(size * 0.28, 0, size * 0.28, size * 0.04), VerticalAlignment = VerticalAlignment.Center, Child = t,
        };
    }

    /// <summary>Only what is printed on it, for a button that is drawn already. Without a colour, in its own.</summary>
    internal static Viewbox Sign(PadStyle style, PadButton b, double size, Brush? ink) => Box(size, Mark(style, b, ink));

    private static UIElement Mark(PadStyle style, PadButton b, Brush? ink)
    {
        if (b is PadButton.Menu or PadButton.View)
            return style == PadStyle.Xbox ? Line(b == PadButton.Menu ? "M7.5 8.5H16.5M7.5 12H16.5M7.5 15.5H16.5" : "M7 7H13.5V13H7ZM10.5 13V17H17V11H13.5", ink ?? Brushes.White, 1.5)
                : Line(b == PadButton.Menu ? "M7.5 12H16.5M12 7.5V16.5" : "M7.5 12H16.5", ink ?? Brushes.White, 2);
        if (style is PadStyle.PlayStation5 or PadStyle.PlayStation4 or PadStyle.PlayStation3)
            return Line(b switch { PadButton.South => "M7.5 7.5L16.5 16.5M16.5 7.5L7.5 16.5", PadButton.East => "M12 6.8A5.2 5.2 0 1 0 12 17.2A5.2 5.2 0 1 0 12 6.8Z", PadButton.West => "M7.4 7.4H16.6V16.6H7.4Z", _ => "M12 6.4L17.6 16H6.4Z" }, ink ?? Shapes[b], 1.9);
        return Word(PadNames.Of(style, b), 14, ink ?? (style == PadStyle.Switch ? Brushes.White : Letters[b]));
    }

    private static Viewbox Box(double size, params UIElement[] parts)
    {
        var g = new Grid { Width = 24, Height = 24 };
        foreach (var p in parts) g.Children.Add(p);
        return new Viewbox { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, Child = g };
    }

    private static Path Line(string shape, Brush ink, double width) => new()
    {
        Data = Geometry.Parse(shape), Stroke = ink, StrokeThickness = width, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
    };

    private static TextBlock Word(string word, double size, Brush ink)
    {
        var t = Ui.Label(word, size, ink, true);
        (t.HorizontalAlignment, t.VerticalAlignment, t.Margin) = (HorizontalAlignment.Center, VerticalAlignment.Center, new Thickness(0, 0, 0, 1.2));
        return t;
    }

    private static Viewbox Cross(double size, PadButton[] lit)
    {
        Path Arm(PadButton b, string shape) => new() { Data = Geometry.Parse(shape), Fill = lit.Contains(b) ? Brushes.White : Off };
        return Box(size, new Path { Data = Geometry.Parse("M9 9H15V15H9Z"), Fill = Off }, Arm(PadButton.Up, "M9 9.2V3.5A1.5 1.5 0 0 1 10.5 2H13.5A1.5 1.5 0 0 1 15 3.5V9.2Z"), Arm(PadButton.Down, "M9 14.8V20.5A1.5 1.5 0 0 0 10.5 22H13.5A1.5 1.5 0 0 0 15 20.5V14.8Z"),
            Arm(PadButton.Left, "M9.2 9H3.5A1.5 1.5 0 0 0 2 10.5V13.5A1.5 1.5 0 0 0 3.5 15H9.2Z"), Arm(PadButton.Right, "M14.8 9H20.5A1.5 1.5 0 0 1 22 10.5V13.5A1.5 1.5 0 0 1 20.5 15H14.8Z"));
    }

    /// <summary>Several buttons beside each other, each with what it does.</summary>
    public static StackPanel Row(PadStyle style, double size, params (PadButton[] Buttons, string Does)[] all)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (buttons, does) in all)
        {
            var gap = row.Children.Count > 0 ? size * 0.9 : 0;
            if (buttons[0] is >= PadButton.Up and <= PadButton.Right) row.Children.Add(Draw(style, size, buttons).Margin(gap, 0, 0, 0));
            else foreach (var b in buttons) { row.Children.Add(Draw(style, size, b).Margin(gap, 0, 0, 0)); gap = size * 0.16; }
            var t = Ui.Label(does, size * 0.68, Ui.Text);
            (t.TextWrapping, t.VerticalAlignment) = (TextWrapping.NoWrap, VerticalAlignment.Center);
            row.Children.Add(t.Margin(size * 0.3, 0, 0, size * 0.08));
        }
        return row;
    }
}
