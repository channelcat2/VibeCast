using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A page that goes from row to row with the wheel of a mouse, wherever on it the pointer is.</summary>
internal interface IWheeled
{
    /// <summary>One whole step: Up or Down, and Left or Right with Shift or a wheel that is tilted.</summary>
    void Wheel(Nav way);
}

/// <summary>What the wheel does on the pages of the window. A touchpad sends many small parts of a step, which are put together here for all of them.</summary>
internal sealed class PageWheel
{
    private readonly WheelSteps _down = new(), _across = new();
    private long _downAt;
    private bool _passing;

    /// <summary>For an event on its way down to what is under the pointer.</summary>
    public void Turn(Screen page, MouseWheelEventArgs e)
    {
        if (_passing || e.Handled) return;
        Pointer.Turned();
        var over = e.OriginalSource as DependencyObject;
        if (page is IWheeled wheeled)
        {
            e.Handled = true;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) Across(wheeled, -e.Delta, true); // Down is to the right then, as everywhere in Windows.
            else Down(e.Delta, way => wheeled.Wheel(way > 0 ? Nav.Up : Nav.Down));
            return;
        }
        if (Around<MenuList>(over)) return;
        if (page.GetType().Assembly != typeof(PageWheel).Assembly && over is UIElement on)
        {
            // Pages of plugins take each event for a step.
            e.Handled = true;
            Down(e.Delta, way => { if (!Pass(on, way * WheelSteps.Notch, e.Timestamp) && Long(page) is { } list) Pass(list, way * WheelSteps.Notch, e.Timestamp); });
            return;
        }
        if (Around<ScrollViewer>(over) || Long(page) is not { } beside) return;
        e.Handled = true;
        Pass(beside, e.Delta, e.Timestamp); // Beside a list, such as over its explanation.
    }

    /// <param name="delta">More than 0 is to the right.</param>
    /// <param name="meant">With Shift. A finger that scrolls down on a touchpad also goes a little to the side, which is not.</param>
    public void Across(IWheeled page, int delta, bool meant)
    {
        var now = Environment.TickCount64;
        if (!meant && now - _downAt < 300) return;
        Pointer.Turned();
        for (var steps = _across.Turn(delta, now); steps != 0; steps -= Math.Sign(steps)) page.Wheel(steps > 0 ? Nav.Right : Nav.Left);
    }

    private void Down(int delta, Action<int> step)
    {
        _downAt = Environment.TickCount64;
        for (var steps = _down.Turn(delta, _downAt); steps != 0; steps -= Math.Sign(steps)) step(Math.Sign(steps));
    }

    private bool Pass(UIElement to, int delta, int when)
    {
        _passing = true;
        try
        {
            foreach (var kind in new[] { UIElement.PreviewMouseWheelEvent, UIElement.MouseWheelEvent })
            {
                var e = new MouseWheelEventArgs(Mouse.PrimaryDevice, when, delta) { RoutedEvent = kind };
                to.RaiseEvent(e);
                if (e.Handled) return true;
            }
            return false;
        }
        finally { _passing = false; }
    }

    private static bool Around<T>(DependencyObject? e) where T : DependencyObject
    {
        for (; e is not null; e = e is Visual ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e)) if (e is T) return true;
        return false;
    }

    /// <summary>The list of a page that has more than fits. The last one, as those that lead to others come first.</summary>
    internal static MenuList? Long(DependencyObject of)
    {
        for (var i = VisualTreeHelper.GetChildrenCount(of) - 1; i >= 0; i--)
        {
            var child = VisualTreeHelper.GetChild(of, i);
            if (child is UIElement { IsVisible: false }) continue;
            if (child is MenuList { Scrolls: true } list) return list;
            if (Long(child) is { } deeper) return deeper;
        }
        return null;
    }
}

/// <summary>Lets the wheel glide through a text. By itself WPF jumps.</summary>
internal static class SmoothText
{
    private static readonly DependencyProperty AtProperty = DependencyProperty.RegisterAttached("At", typeof(double), typeof(SmoothText),
        new PropertyMetadata(0.0, (d, e) => ((ScrollViewer)d).ScrollToVerticalOffset((double)e.NewValue)));

    public static ScrollViewer Smooth(this ScrollViewer text)
    {
        var (goal, at) = (0.0, -10_000L);
        text.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            var now = Environment.TickCount64;
            if (now - at > 260) goal = text.VerticalOffset; // The keys may have moved it since.
            at = now;
            goal = Math.Clamp(goal - e.Delta, 0, text.ScrollableHeight);
            Ui.Animate(text, AtProperty, goal, 260, text.VerticalOffset);
        };
        return text;
    }
}
