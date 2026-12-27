using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Draws the buttons of the remote that is used, as they look on it, for the lines that say what the buttons do.</summary>
internal static class RemoteGlyph
{
    private static readonly Brush Face = Solid(0x2B, 0x2C, 0x35), Edge = Solid(0x5C, 0x5E, 0x6C), Off = Solid(0x4A, 0x4C, 0x58);
    private static Brush Solid(byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromRgb(r, g, b)); s.Freeze(); return s; }

    /// <summary>Google's remote has no Play/Pause. Pages that use it for something of their own take OK held for it there.</summary>
    public static bool HoldsForPlay => InHand.With == Hand.Remote && InHand.Holds;
    /// <summary>The same key, or Play/Pause when it is that button's stand-in.</summary>
    public static Nav Meant(Nav key) => key == Nav.Menu && HoldsForPlay ? Nav.PlayPause : key;

    /// <summary>Buttons beside each other, each with what it does. Several directions together make one ring. Play/Pause is drawn as what stands for it, and Escape as the button that opens the menu.</summary>
    public static StackPanel Row(double size, IEnumerable<(Nav[] Keys, string Does)> all)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (keys, does) in all)
        {
            var gap = row.Children.Count > 0 ? size * 0.9 : 0;
            if (keys[0] == Nav.Menu || keys[0] == Nav.PlayPause && HoldsForPlay) { row.Children.Add(Word("Hold", size * 0.6, Ui.Dim).Margin(gap, 0, 0, size * 0.06)); gap = size * 0.2; }
            row.Children.Add(Draw(size, keys).Margin(gap, 0, 0, 0));
            row.Children.Add(Word(does, size * 0.68, Ui.Text).Margin(size * 0.3, 0, 0, size * 0.08));
        }
        return row;
    }

    private static TextBlock Word(string word, double size, Brush ink)
    {
        var t = Ui.Label(word, size, ink);
        (t.TextWrapping, t.VerticalAlignment, t.HorizontalAlignment) = (TextWrapping.NoWrap, VerticalAlignment.Center, HorizontalAlignment.Center);
        return t;
    }

    private static FrameworkElement Draw(double size, Nav[] keys) => keys[0] switch
    {
        Nav.Up or Nav.Down or Nav.Left or Nav.Right => Ring(size, keys),
        Nav.Back => Round(size, MenuIcons.Draw("M13 6L7 12 13 18M7.5 12H18", 13, Brushes.White, 1.6)),
        Nav.Escape when InHand.Holds => Round(size, MenuIcons.Draw("M3 5H21V19H3ZM8 12H16M13 9L16 12 13 15", 14, Brushes.White, 1.3)),
        Nav.Escape => Round(size, MenuIcons.Draw("M5 7H19M5 12H19M5 17H19", 13, Brushes.White, 1.5)),
        Nav.PlayPause when !InHand.Holds => Round(size, new Path { Data = Geometry.Parse("M0 0L6 4.5 0 9ZM7.5 0H9.3V9H7.5ZM11 0H12.8V9H11Z"), Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }),
        _ => Round(size, Word("OK", 9.5, Brushes.White), true),
    };

    private static Viewbox Round(double size, FrameworkElement sign, bool ok = false)
    {
        if (ok && sign is TextBlock t) t.FontWeight = FontWeights.Bold;
        (sign.HorizontalAlignment, sign.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        return Box(size, new Ellipse { Width = 23, Height = 23, Fill = Face, Stroke = Edge, StrokeThickness = 1.1 }, sign);
    }

    private static Viewbox Box(double size, params UIElement[] parts)
    {
        var g = new Grid { Width = 24, Height = 24 };
        foreach (var p in parts) g.Children.Add(p);
        return new Viewbox { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, Child = g };
    }

    /// <summary>The ring around OK, with the directions that are meant lit.</summary>
    private static Viewbox Ring(double size, Nav[] lit)
    {
        Path Arc(Nav key, double from)
        {
            Point At(double angle, double r) => new(12 + r * Math.Cos(angle * Math.PI / 180), 12 + r * Math.Sin(angle * Math.PI / 180));
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(At(from + 4, 11.6), true, true);
                c.ArcTo(At(from + 86, 11.6), new Size(11.6, 11.6), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(At(from + 82, 6.2), true, false);
                c.ArcTo(At(from + 8, 6.2), new Size(6.2, 6.2), 0, false, SweepDirection.Counterclockwise, true, false);
            }
            g.Freeze();
            return new Path { Data = g, Fill = lit.Contains(key) ? Brushes.White : Off };
        }
        return Box(size, Arc(Nav.Up, 225), Arc(Nav.Right, 315), Arc(Nav.Down, 45), Arc(Nav.Left, 135));
    }
}
