using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Writes a line of text on one of VibeCast's own pages: with the arrows, a controller or a real keyboard.</summary>
public sealed class WordPad : StackPanel
{
    private static readonly string[] Letters = ["1234567890", "qwertyuiop", "asdfghjkl'", "zxcvbnm,.?"], Symbols = ["1234567890", "!?#$%&*()=", "+-_:;/\\\"'@", "áäçéñöüß€~"];

    private readonly int _most;
    private readonly bool _names;
    private readonly string _empty, _enter;
    private readonly TextBlock _typed = Ui.Label("", 44, bold: true, maxWidth: 1400);
    private readonly StackPanel _keys = new();
    private readonly List<ChipRow> _rows = [];
    private readonly Action<string> _done;
    /// <summary>After each letter, for a page that shows what fits so far.</summary>
    internal event Action? Changed;
    private int _row = 1, _column;
    private bool _shift, _symbols, _active = true, _offered;

    public string Text { get; private set; } = "";
    /// <summary>The last key came from a real keyboard, so Space, Enter and Backspace mean what they say there.</summary>
    public bool Real { get; private set; }
    /// <summary>Focus goes to the keys.</summary>
    public bool Active { get => _active; set { _active = value; Paint(); } }

    /// <param name="names">Begins words with a capital letter.</param>
    public WordPad(string empty, string enter, int most, bool names, Action<string> done)
    {
        (_empty, _enter, _most, _names, _done) = (empty, enter, most, names, done);
        (_typed.TextWrapping, _typed.HorizontalAlignment) = (TextWrapping.NoWrap, HorizontalAlignment.Left);
        Children.Add(new Border { Background = Ui.Panel, CornerRadius = new CornerRadius(14), Padding = new Thickness(24, 12, 24, 16), Margin = new Thickness(0, 0, 8, 18), Child = _typed });
        Children.Add(_keys);
        Set("");
    }

    /// <summary>What it is for, when that is not words, so that spoken text is written the way it is meant.</summary>
    internal SpokenField Field { get; init; }
    internal SpokenBox Box => new(Field, text =>
    {
        (Real, _symbols, _row) = (false, false, _rows.Count - 1);
        Set(text.Length > _most ? text[.._most].TrimEnd() : text);
        ToEnter();
    });

    public void Set(string text)
    {
        (Text, _shift, _offered) = (text, _names && text.Length == 0, false);
        Build();
    }

    /// <summary>Offers a text, marked as a whole: OK takes it at once, and the first key that writes or deletes replaces it.</summary>
    public void Offer(string text)
    {
        (Text, _shift, _symbols, _offered, _row) = (text, _names, false, text.Length > 0, _rows.Count - 1);
        Build();
        ToEnter();
    }

    private void ToEnter()
    {
        _column = _rows[_row].Children.Count - 1;
        Paint();
    }

    private void Build()
    {
        _keys.Children.Clear();
        _rows.Clear();
        foreach (var line in _symbols ? Symbols : Letters)
        {
            var row = Row();
            foreach (var c in line) { var s = (_shift ? char.ToUpperInvariant(c) : c).ToString(); Key(row, s, () => Type(s), 78); }
        }
        var last = Row();
        Key(last, "Shift", () => { _shift = !_shift; Build(); }, 122).Current = _shift;
        Key(last, _symbols ? "abc" : "#+=", () => { _symbols = !_symbols; _shift = false; Build(); }, 104);
        Key(last, "Space", () => Type(" "), 190);
        Key(last, "Delete", Erase, 140);
        Key(last, _enter, Enter, 256).Current = true;
        Paint();

        ChipRow Row()
        {
            var row = new ChipRow { HoverFocus = true };
            row.Clicked += () => { _row = _rows.IndexOf(row); Real = false; Paint(); };
            _rows.Add(row);
            _keys.Children.Add(row);
            return row;
        }
    }

    private static Chip Key(ChipRow row, string label, Action act, double width)
    {
        var chip = row.Add(label, act, 25);
        (chip.Width, chip.Padding, chip.Margin) = (width, new Thickness(0, 11, 0, 13), new Thickness(0, 0, 8, 8));
        ((TextBlock)chip.Child).HorizontalAlignment = HorizontalAlignment.Center;
        return chip;
    }

    private string _told = "";
    private void Paint()
    {
        if (_told != Text) { _told = Text; Changed?.Invoke(); }
        for (var i = 0; i < _rows.Count; i++)
        {
            _rows[i].Active = _active && i == _row;
            if (i == _row) _rows[i].Focus(_column);
        }
        Write(_typed, Text, _empty);
        if (_offered && _typed.Inlines.FirstInline is Run all) (all.Background, all.Foreground) = (Ui.Accent, Ui.OnAccent);
    }

    /// <summary>What was typed, with the caret after it. An empty box has the caret at its start, before the words that say what goes there.</summary>
    internal static void Write(TextBlock box, string typed, string empty)
    {
        var caret = new Run("▏") { Foreground = Ui.Accent };
        box.Inlines.Clear();
        if (typed.Length > 0) box.Inlines.AddRange(new[] { new Run(typed) { Foreground = Ui.Text }, caret });
        else box.Inlines.AddRange(new[] { caret, new Run(empty) { Foreground = Ui.Dim } });
    }

    private void Type(string text)
    {
        if (_offered && text != " ") (Text, _offered) = ("", false);
        else if (_offered) { _offered = false; Paint(); return; } // A space goes on with it.
        if (Text.Length + text.Length > _most || text == " " && (Text.Length == 0 || Text.EndsWith(' '))) return;
        Text += text;
        if (Real) { Paint(); return; }
        var shift = _names && text == " ";
        if (shift != _shift) { _shift = shift; Build(); } else Paint();
    }

    private void Erase()
    {
        if (Text.Length == 0) return;
        if (_offered) (Text, _offered) = ("", false);
        else Text = Text[..^(Text.Length > 1 && char.IsLowSurrogate(Text[^1]) ? 2 : 1)];
        if (_names && Text.Length == 0 && !_shift) { _shift = true; Build(); } else Paint();
    }

    private void Enter() { if (Text.Trim() is { Length: > 0 } t) _done(t); }

    public bool OnText(string text)
    {
        if (text.Length == 0 || char.IsControl(text[0])) return false;
        Real = true;
        Type(text);
        return true;
    }

    /// <summary>Takes the text that was copied elsewhere, such as an invitation from a chat.</summary>
    public void Paste()
    {
        string text;
        try { text = Clipboard.GetText().Trim(); }
        catch (System.Runtime.InteropServices.COMException) { return; } // Another program has it open.
        if (text.Length == 0 || text.Length > _most || text.Any(char.IsControl)) return;
        Real = true;
        Set(text);
    }

    /// <summary>Esc never deletes, as Backspace does.</summary>
    public void OnEscape() => Real = false;

    /// <summary>Buttons of a controller that write without going to a key. True when it was one.</summary>
    public bool OnPad(PadButton b)
    {
        Real = false;
        if (b == PadButton.West) Erase();
        else if (b == PadButton.North) Type(" ");
        else if (b == PadButton.Menu) Enter();
        else return false;
        return true;
    }

    /// <summary>False when it leads away: Back, or up and down past the keys.</summary>
    public bool OnNav(Nav key)
    {
        if (Real && key == Nav.Back) { if (Text.Length == 0) return false; Erase(); return true; }
        if (Real && key == Nav.Select) { Enter(); return true; }
        Real = false;
        var row = _rows[_row];
        switch (key)
        {
            case Nav.Up or Nav.Down:
                var to = _row + (key == Nav.Up ? -1 : 1);
                if (to < 0 || to >= _rows.Count) return false;
                _column = row.Index * _rows[to].Children.Count / row.Children.Count; // The last line has fewer, wider keys.
                _row = to;
                Sounds.Play(Cue.Move);
                Paint();
                return true;
            case Nav.Left or Nav.Right or Nav.Select:
                _column = row.Index;
                if (key != Nav.Select) { row.OnNav(key); _column = row.Index; return true; }
                row.OnNav(key);
                return true;
            default: return false;
        }
    }
}
