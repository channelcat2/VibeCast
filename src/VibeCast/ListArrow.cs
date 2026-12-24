using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VibeCast;

/// <summary>A quiet arrow at the end of a line that goes on there. It never has the focus: it is only to be seen, and for a click.</summary>
public sealed class ListArrow : Border
{
    /// <param name="by">Which way it leads: -1 to the left, 1 to the right.</param>
    public ListArrow(int by, double size, Action go)
    {
        (HorizontalAlignment, VerticalAlignment) = (by < 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment.Top);
        (Height, Width, Cursor, Background, Opacity, IsHitTestVisible) = (size, size, Cursors.Hand, Brushes.Transparent, 0, false);
        var arrow = MenuIcons.Draw(by < 0 ? "M15 5L8 12 15 19" : "M9 5L16 12 9 19", 26, Ui.Text, 2.4);
        (arrow.HorizontalAlignment, arrow.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Child = arrow;
        MouseLeftButtonUp += (_, e) => { e.Handled = true; go(); };
        MouseEnter += (_, _) => Ui.Animate(this, OpacityProperty, Shows ? 1 : 0, 120);
        MouseLeave += (_, _) => Ui.Animate(this, OpacityProperty, Shows ? Quiet : 0, 120);
    }

    private const double Quiet = 0.55;
    public bool Shows { get; private set; }

    public void Show(bool on)
    {
        if (Shows == on) return;
        Shows = IsHitTestVisible = on;
        Ui.Animate(this, OpacityProperty, on ? Quiet : 0, 180);
    }
}
