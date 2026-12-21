using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace VibeCast;

/// <summary>How an app looks on the home page and in the menu: its name, its colours and its mark, which is drawn on a 24 by 24 square.</summary>
public record Look(string Name, string Tagline, Color Deep, Color Bright, Color Second, (string Path, double Opacity)[] Marks)
{
    /// <summary>A colour from a number such as 0xE5A00D.</summary>
    public static Color Rgb(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    public Brush Fill()
    {
        var b = new LinearGradientBrush(Bright, Deep, new Point(0, 0), new Point(1, 1));
        b.Freeze();
        return b;
    }

    public Viewbox Mark(double height)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        foreach (var (path, opacity) in Marks)
            canvas.Children.Add(new Path { Data = Geometry.Parse(path), Fill = Brushes.White, Opacity = opacity });
        return new Viewbox { Height = height, Width = height, Child = canvas };
    }
}
