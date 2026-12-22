using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VibeCast;

/// <summary>
/// Pages are laid out for 16:9. On a wider screen, such as 21:9 or 32:9, they keep that shape in the middle of it, and only what lies
/// behind them reaches the sides. Films are not part of this: they always get the whole screen.
/// </summary>
internal static class Middle
{
    /// <summary>The width of a page, in units of a screen 1080 high.</summary>
    public const double Width = 1920;
    private const double Edge = 56;

    /// <summary>The space at each side of the pages, in the same units. A screen that is wider by a hair has none.</summary>
    public static double Beside(double width) => width > Width * 1.0125 ? (width - Width) / 2 : 0;

    /// <summary>The same, for everything inside of the pages.</summary>
    public static readonly DependencyProperty BesideProperty = DependencyProperty.RegisterAttached("Beside", typeof(double), typeof(Middle),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>Lets rows end softly at both sides of the page, where the picture behind them goes on. Only for wide screens, because it costs a second pass.</summary>
    public static readonly Brush Fade = MakeFade();

    private static Brush MakeFade()
    {
        var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(Width, 0) };
        foreach (var (at, alpha) in new[] { (0, (byte)0), (Edge, (byte)255), (Width - Edge, (byte)255), (Width, (byte)0) })
            b.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, 0, 0, 0), at / Width));
        b.Freeze();
        return b;
    }

    /// <summary>The same look over pages with a plain colour around them, at no such cost.</summary>
    public static System.Windows.Shapes.Rectangle Side(bool left) => new()
    {
        Width = Edge, HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right, IsHitTestVisible = false, Visibility = Visibility.Collapsed,
    };

    public static Brush SideFill(Color page, bool left)
    {
        var b = new LinearGradientBrush(page, Color.FromArgb(0, page.R, page.G, page.B), left ? 0 : 180);
        if (!left) (b.StartPoint, b.EndPoint) = (new Point(1, 0), new Point(0, 0));
        b.Freeze();
        return b;
    }
}
