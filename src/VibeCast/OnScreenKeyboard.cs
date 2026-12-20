using System.Windows;
using System.Windows.Controls;

namespace VibeCast;

/// <summary>Types into a web page with a remote. What is typed appears in the page's own field, never here.</summary>
public sealed class OnScreenKeyboard
{
    private static readonly string[] Letters = ["1234567890", "qwertyuiop", "asdfghjkl-", "zxcvbnm_.@"];
    private static readonly string[] Symbols = ["1234567890", "!#$%^&*()=", "+[]{}<>\\|/", "~`'\":;,?.@"];

    private readonly MainWindow _window;
    private readonly WebHost _web;
    private readonly OverlayWindow _overlay;
    private readonly StackPanel _rows = new();
    private readonly TextBlock _title = Ui.Label("", 22, Ui.Dim).Margin(6, 0, 0, 14);
    private readonly Border _panel;
    private int _row, _column;
    private bool _shift, _symbols;

    public bool IsOpen { get; private set; }
    internal Window Window => _overlay;
    public event Action? Closed;

    public OnScreenKeyboard(MainWindow window, WebHost web)
    {
        (_window, _web) = (window, web);
        _panel = new Border
        {
            Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(18),
            Padding = new Thickness(26, 20, 18, 12), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Child = Ui.Stack(_title, _rows),
        };
        _overlay = new OverlayWindow(window, _panel);
    }

    public void Open(string label)
    {
        _title.Text = label.Length > 0 ? label : "Type with the arrows and OK";
        (_row, _column, _shift, _symbols) = (1, 0, false, false);
        Build();
        IsOpen = true;
        Reposition();
    }

    private void Build()
    {
        _rows.Children.Clear();
        foreach (var line in _symbols ? Symbols : Letters)
        {
            var row = NewRow();
            foreach (var c in line)
            {
                var text = (_shift ? char.ToUpperInvariant(c) : c).ToString();
                Key(row, text, () =>
                {
                    _web.Type(text);
                    if (!_shift) return;
                    _shift = false;
                    Build();
                }, 72);
            }
        }
        var last = NewRow();
        Key(last, "Shift", () => { _shift = !_shift; Build(); }, 118).Current = _shift;
        Key(last, _symbols ? "abc" : "#+=", () => { _symbols = !_symbols; _shift = false; Build(); }, 100);
        Key(last, "Space", () => _web.Type(" "), 180);
        Key(last, "Delete", _web.Erase, 130);
        Key(last, "Enter", () => { Close(); _web.Submit(); }, 130);
        Key(last, "Close", Close, 112);
        Paint();

        ChipRow NewRow()
        {
            var row = new ChipRow { HoverFocus = true };
            row.Clicked += () => { _row = _rows.Children.IndexOf(row); Paint(); };
            _rows.Children.Add(row);
            return row;
        }
    }

    private static Chip Key(ChipRow row, string label, Action act, double width)
    {
        var chip = row.Add(label, act, 24);
        (chip.Width, chip.Padding, chip.Margin) = (width, new Thickness(0, 10, 0, 12), new Thickness(0, 0, 8, 8));
        ((TextBlock)chip.Child).HorizontalAlignment = HorizontalAlignment.Center;
        return chip;
    }

    private void Paint()
    {
        for (var i = 0; i < _rows.Children.Count; i++)
        {
            var row = (ChipRow)_rows.Children[i];
            row.Active = i == _row;
            if (i == _row) row.Focus(_column);
        }
    }

    public void OnNav(Nav key)
    {
        var row = (ChipRow)_rows.Children[_row];
        switch (key)
        {
            case Nav.Back or Nav.Menu or Nav.Escape: Close(); break;
            case Nav.Up or Nav.Down:
                var to = Math.Clamp(_row + (key == Nav.Up ? -1 : 1), 0, _rows.Children.Count - 1);
                if (to == _row) break;
                // The last row has fewer, wider keys. Keep roughly the same place across.
                var (from, next) = (row.Children.Count, ((ChipRow)_rows.Children[to]).Children.Count);
                _column = row.Index * next / from;
                _row = to;
                Paint();
                break;
            case Nav.Select:
                _column = row.Index;
                row.OnNav(key);
                break;
            default: row.OnNav(key); _column = row.Index; break;
        }
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.ViewSize);
        _panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (w, h) = (_panel.DesiredSize.Width * s, _panel.DesiredSize.Height * s);
        _overlay.ShowAt(_window.PointAt((view.Width - w) / 2, Math.Max(0, view.Height - h - 24 * s)), w, h, s);
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _overlay.Hide();
        Closed?.Invoke();
    }
}
