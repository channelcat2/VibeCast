using System.Windows;
using System.Windows.Controls;

namespace PlexTV;

/// <summary>The menu Esc opens, over the pages or over a film.</summary>
public sealed class EscapeMenu
{
    private readonly MainWindow _window;
    private readonly OverlayWindow _overlay;
    private readonly ChipRow _items = new(true);
    private readonly Border _panel;
    private Action? _closed;

    public bool IsOpen { get; private set; }
    internal Window Window => _overlay;

    public EscapeMenu(MainWindow window)
    {
        _window = window;
        _panel = new Border
        {
            Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(18),
            Padding = new Thickness(34, 30, 34, 24), Width = 500,
            Child = Ui.Stack(Ui.Label("PlexTV", 30, bold: true).Margin(4, 0, 0, 20), _items),
        };
        _overlay = new OverlayWindow(window, _panel);
    }

    /// <summary><paramref name="closed"/> runs when the menu closes by any route other than an item marked as leaving.</summary>
    public void Open(Action closed, params (string Label, bool Leaves, Action Do)[] items)
    {
        _closed = closed;
        _items.Clear();
        foreach (var (label, leaves, act) in items)
            _items.Add(label, () =>
            {
                if (leaves) _closed = null;
                Close();
                act();
            });
        _items.Active = true;
        IsOpen = true;
        Reposition();
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        _panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (s, size, view) = (_window.UiScale, _panel.DesiredSize, _window.ViewSize);
        var (w, h) = (size.Width * s, size.Height * s);
        _overlay.ShowAt(_window.PointAt((view.Width - w) / 2, (view.Height - h) / 2), w, h, s);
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
