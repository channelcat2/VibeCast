using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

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
    private string _kind = "";
    private string? _email;
    /// <summary>The last key came from a real keyboard, so Enter and Backspace mean what they say there.</summary>
    private bool _real;

    public bool IsOpen { get; private set; }
    internal Window Window => _overlay;
    /// <summary>What the field is for: email, password, code or nothing in particular.</summary>
    public string Kind => _kind;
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
        PadInHand.Changed += () => { if (IsOpen) { Build(); Reposition(); } };
        InHand.Changed += Title;
    }

    /// <summary>Kind is email, password, code or nothing. The address is one used before, offered as a single key.</summary>
    public void Open(string label, string kind = "", string? email = null)
    {
        (_kind, _email, _real) = (kind, email, false);
        _label = label;
        Title();
        (_row, _column, _shift, _symbols) = (kind == "code" || (kind == "email" && email is not null) ? 0 : kind == "email" ? 2 : 1, 0, false, false);
        Build();
        IsOpen = true;
        Reposition();
    }

    private string _label = "";
    private void Title() => _title.Text = _label.Length > 0 ? _label : InHand.Say("Use the arrows and OK to type", clicks: false);

    private void Build()
    {
        _rows.Children.Clear();
        if (_kind == "email")
        {
            var quick = NewRow();
            if (_email is { } known) Fit(Key(quick, "Use " + known, () => { Close(); _web.Fill(known); }, 72));
            foreach (var end in (string[])["@gmail.com", "@outlook.com", ".com"]) Fit(Key(quick, end, () => _web.Type(end), 72));
        }
        foreach (var line in _kind == "code" ? Letters[..1] : _symbols ? Symbols : Letters)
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
        if (_kind != "code")
        {
            Key(last, "Shift", () => { _shift = !_shift; Build(); }, 118).Current = _shift;
            Key(last, _symbols ? "abc" : "#+=", () => { _symbols = !_symbols; _shift = false; Build(); }, 100);
            Key(last, "Space", () => _web.Type(" "), 180);
        }
        Key(last, "Delete", _web.Erase, 130);
        Key(last, "Enter", () => { Close(); _web.Submit(); }, 130);
        Key(last, "Close", Close, 112);
        if (PadInHand.Style is { } pad) _rows.Children.Add(PadHints.Typing(pad, true).Margin(6, 10, 0, 8));
        Paint();

        ChipRow NewRow()
        {
            var row = new ChipRow { HoverFocus = true };
            row.Clicked += () => { _row = _rows.Children.IndexOf(row); Paint(); };
            _rows.Children.Add(row);
            return row;
        }
    }

    private static void Fit(Chip chip) => (chip.Width, chip.Padding) = (double.NaN, new Thickness(18, 10, 18, 12));

    /// <summary>The field of the page. What was spoken waits there, with the focus on Enter.</summary>
    internal SpokenBox Box => new(_kind switch { "password" => SpokenField.Secret, "email" => SpokenField.Address, "code" => SpokenField.Code, _ => SpokenField.Words }, text =>
    {
        _ = _web.Replace(text);
        _real = false;
        _row = Rows - 1;
        _column = ((ChipRow)_rows.Children[_row]).Children.Count - 2;
        Paint();
    }) { Searches = _kind == "" && _label.StartsWith("Search", StringComparison.OrdinalIgnoreCase) };

    /// <summary>What was typed last came from a real keyboard.</summary>
    public bool Real => _real;

    /// <summary>Text from a real keyboard, or the number buttons of a remote.</summary>
    public void OnText(string text)
    {
        _real = true;
        _web.Type(text);
    }

    private static Chip Key(ChipRow row, string label, Action act, double width)
    {
        var chip = row.Add(label, act, 24);
        (chip.Width, chip.Padding, chip.Margin) = (width, new Thickness(0, 10, 0, 12), new Thickness(0, 0, 8, 8));
        ((TextBlock)chip.Child).HorizontalAlignment = HorizontalAlignment.Center;
        return chip;
    }

    /// <summary>The rows of keys. Below them is a line about the controller in hand, if there is one.</summary>
    private int Rows => _rows.Children.OfType<ChipRow>().Count();

    /// <summary>Buttons of a controller that type without going to a key. True when it was one.</summary>
    public bool OnPad(PadButton b)
    {
        _real = false;
        switch (b)
        {
            case PadButton.West: _web.Erase(); return true;
            case PadButton.North: if (_kind is not ("code" or "email")) _web.Type(" "); return true;
            case PadButton.Menu: Close(); _web.Submit(); return true;
            case PadButton.LeftStick: if (_kind != "code") { _shift = !_shift; Build(); } return true;
            default: return false;
        }
    }

    private void Paint()
    {
        for (var i = 0; i < Rows; i++)
        {
            var row = (ChipRow)_rows.Children[i];
            row.Active = i == _row;
            if (i == _row) row.Focus(_column);
        }
    }

    public void OnNav(Nav key)
    {
        if (_real && key == Nav.Select) { Close(); _web.Submit(); return; }
        if (_real && key == Nav.Back) { _web.Erase(); return; }
        _real = false;
        var row = (ChipRow)_rows.Children[_row];
        switch (key)
        {
            case Nav.Back or Nav.Menu or Nav.Escape: Close(); break;
            case Nav.Up or Nav.Down:
                var to = Math.Clamp(_row + (key == Nav.Up ? -1 : 1), 0, Rows - 1);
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
