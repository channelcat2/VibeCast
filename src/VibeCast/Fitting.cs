using System.Windows;
using System.Windows.Controls;

namespace VibeCast;

/// <summary>
/// Lines one under the other that never grow higher than <paramref name="room"/>, because something else has its place beneath them.
/// What <paramref name="gives"/> is cut to the whole lines that are left by the others. When even they are too much, <paramref name="spare"/> goes too.
/// </summary>
internal sealed class Lines(double room, TextBlock gives, UIElement spare) : Panel
{
    private readonly HashSet<UIElement> _out = [];

    protected override Size MeasureOverride(Size size)
    {
        _out.Clear();
        double wide = 0, high = 0;
        foreach (UIElement e in InternalChildren)
        {
            if (e == gives) continue;
            e.Measure(new(size.Width, double.PositiveInfinity));
            (wide, high) = (Math.Max(wide, e.DesiredSize.Width), high + e.DesiredSize.Height);
        }
        if (high > room && InternalChildren.Contains(spare))
        {
            high -= spare.DesiredSize.Height;
            _out.Add(spare);
        }
        var line = double.IsNaN(gives.LineHeight) ? gives.FontSize * gives.FontFamily.LineSpacing : gives.LineHeight;
        var beside = gives.Margin.Top + gives.Margin.Bottom;
        var lines = Math.Floor((Math.Min(gives.MaxHeight, room - high - beside) + 0.01) / line);
        if (lines < 1) _out.Add(gives);
        gives.Measure(new(size.Width, Math.Max(1, lines) * line + beside + 0.5));
        if (lines >= 1) (wide, high) = (Math.Max(wide, gives.DesiredSize.Width), high + gives.DesiredSize.Height);
        return new(wide, Math.Min(high, room));
    }

    protected override Size ArrangeOverride(Size size)
    {
        double y = 0;
        foreach (UIElement e in InternalChildren)
        {
            if (_out.Contains(e)) { e.Arrange(new(0, -10_000, size.Width, e.DesiredSize.Height)); continue; } // Out of sight, and still measured the next time.
            e.Arrange(new(0, y, size.Width, e.DesiredSize.Height));
            y += e.DesiredSize.Height;
        }
        return size;
    }
}

/// <summary>Words in one line: as many of them, from the first on, as there is room for. None is ever cut.</summary>
internal sealed class Whole : Panel
{
    private int _fit;

    protected override Size MeasureOverride(Size size)
    {
        double wide = 0, high = 0;
        _fit = 0;
        var full = false;
        foreach (UIElement e in InternalChildren)
        {
            e.Measure(new(double.PositiveInfinity, size.Height));
            if (full |= wide + e.DesiredSize.Width > size.Width) continue;
            (wide, high, _fit) = (wide + e.DesiredSize.Width, Math.Max(high, e.DesiredSize.Height), _fit + 1);
        }
        return new(wide, high);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double x = 0;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var e = InternalChildren[i];
            e.Arrange(new(i < _fit ? x : -10_000, 0, e.DesiredSize.Width, size.Height));
            x += e.DesiredSize.Width;
        }
        return size;
    }
}
