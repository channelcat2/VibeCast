using System.Windows;
using System.Windows.Controls;

namespace VibeCast;

public enum Then
{
    /// <summary>Close the menu, then act.</summary>
    Close,
    /// <summary>The same, but the film or page under the menu is going away, so do not return to it first.</summary>
    Leave,
    /// <summary>The action shows another list in place of this one.</summary>
    Open,
}

public sealed record MenuItem(string Label, Action Do, Then Then = Then.Close, bool Current = false);

/// <summary>The menus Esc and a right-click open. Works with a mouse and with a remote, over the pages or over a film.</summary>
public sealed class PopupMenu
{
    private readonly MainWindow _window;
    private readonly OverlayWindow _overlay;
    private readonly TextBlock _title = Ui.Label("", 30, bold: true, maxWidth: 420).Margin(4, 0, 0, 20);
    private readonly ChipRow _items = new(true) { HoverFocus = true };
    private readonly ScrollViewer _scroll;
    private readonly Border _panel;
    private Action? _closed;
    private Point? _at;

    public bool IsOpen { get; private set; }
    /// <summary>Opened at the pointer, rather than in the middle.</summary>
    public bool AtPointer => IsOpen && _at is not null;
    internal Window Window => _overlay;

    public PopupMenu(MainWindow window)
    {
        _window = window;
        _scroll = new ScrollViewer { Content = _items, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
        _panel = new Border
        {
            Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = Ui.Stack(_title, _scroll),
        };
        _overlay = new OverlayWindow(window, _panel);
    }

    /// <summary>
    /// Opens in the middle, or small at a point in the window. <paramref name="closed"/> runs when the menu closes,
    /// unless the person picked an item that leaves.
    /// </summary>
    public void Open(Point? at, Action closed, IEnumerable<MenuItem> items, string title = "VibeCast")
    {
        (_at, _closed) = (at, closed);
        var small = at is not null;
        _title.Text = title;
        _title.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        _panel.Width = small ? 400 : 500;
        _panel.Padding = small ? new Thickness(12, 12, 12, 8) : new Thickness(34, 30, 34, 24);
        _panel.CornerRadius = new CornerRadius(small ? 14 : 18);
        _items.Clear();
        foreach (var item in items)
        {
            var chip = _items.Add(item.Label, () => Choose(item), small ? 20 : 24);
            chip.Current = item.Current;
            if (item.Current) _items.Focus(_items.Children.Count - 1);
            if (!small) continue;
            chip.Padding = new Thickness(16, 7, 16, 9);
            chip.Margin = new Thickness(0, 0, 0, 4);
        }
        _items.Active = true;
        IsOpen = true;
        Reposition();
    }

    private void Choose(MenuItem item)
    {
        if (item.Then == Then.Leave) _closed = null;
        if (item.Then != Then.Open) Close();
        item.Do();
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.ViewSize);
        // A long subtitle list scrolls instead of running off the screen.
        _scroll.MaxHeight = Math.Max(100, view.Height / s - 160);
        _panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (w, h) = (_panel.DesiredSize.Width * s, _panel.DesiredSize.Height * s);
        var at = _at ?? new Point((view.Width - w) / 2, (view.Height - h) / 2);
        _overlay.ShowAt(_window.PointAt(Math.Clamp(at.X, 0, Math.Max(0, view.Width - w)), Math.Clamp(at.Y, 0, Math.Max(0, view.Height - h))), w, h, s);
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _overlay.Hide();
        var closed = _closed;
        _closed = null;
        closed?.Invoke();
    }

    public void OnNav(Nav key)
    {
        if (key is Nav.Back or Nav.Menu or Nav.Play or Nav.PlayPause) Close();
        else _items.OnNav(key);
    }
}
