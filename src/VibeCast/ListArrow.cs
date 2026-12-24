using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VibeCast;

/// <summary>An arrow at the end of a list that goes on there, with how many more there are. It never has the focus: it is only to be seen, and for a click.</summary>
public sealed class ListArrow : Border
{
    private static readonly Brush Back = Make(0xD9, 0x0B, 0x0D, 0x10), Edge = Make(0x2E, 255, 255, 255);
    private readonly TextBlock _words = Ui.Label("", 18, bold: true);
    private bool _on;

    /// <param name="by">Which way it leads: -1 to the left, 1 to the right.</param>
    /// <param name="size">With words it is as high as that and at least as wide. Without, it is a small square.</param>
    public ListArrow(int by, bool words, double size, Action go)
    {
        (HorizontalAlignment, VerticalAlignment) = (by < 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment.Top);
        (Height, MinWidth, CornerRadius, Cursor) = (size, size, new CornerRadius(words ? 18 : 14), Cursors.Hand);
        (Background, BorderBrush, BorderThickness, Opacity, IsHitTestVisible) = (Back, Edge, new Thickness(1), 0, false);
        var arrow = MenuIcons.Draw(by < 0 ? "M15 5L8 12 15 19" : "M9 5L16 12 9 19", words ? 38 : 28, Ui.Text, 2.8);
        arrow.HorizontalAlignment = _words.HorizontalAlignment = HorizontalAlignment.Center;
        var all = words ? Ui.Stack(arrow, _words) : Ui.Stack(arrow);
        all.VerticalAlignment = VerticalAlignment.Center;
        _words.TextAlignment = TextAlignment.Center;
        if (words) all.Margin(12, 0, 12, 4);
        Child = all;
        MouseLeftButtonUp += (_, e) => { e.Handled = true; go(); };
        MouseEnter += (_, _) => Background = Ui.PanelHigh;
        MouseLeave += (_, _) => Background = Back;
    }

    /// <summary>Shows it with these words, or puts it away with null.</summary>
    public void Say(string? words)
    {
        if (words is not null && _words.Text != words) _words.Text = words;
        if (_on == words is not null) return;
        _on = IsHitTestVisible = !_on;
        Ui.Animate(this, OpacityProperty, _on ? 1 : 0, 180);
    }

    /// <summary>For checks.</summary>
    internal string Said => _on ? _words.Text.Replace('\n', ' ') : "-";

    private static Brush Make(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
