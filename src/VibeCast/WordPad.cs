using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Writes a line of text on one of VibeCast's own pages: with the arrows, a controller or a real keyboard.</summary>
public sealed class WordPad : StackPanel
{
    private const double Wide = 852; // Of a line of keys, without the gap after it.
    private readonly int _most;
    private readonly bool _names;
    private readonly string _empty, _enter;
    private readonly TextBlock _typed = Ui.Label("", 44, bold: true, maxWidth: 1400);
    private readonly StackPanel _keys = new();
    private readonly List<ChipRow> _rows = [];
    private readonly KeyRows _places = new();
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
        Children.Add(new LookBorder { Background = Theming.Panel, CornerRadius = new CornerRadius(14), Padding = new Thickness(24, 12, 24, 16), Margin = new Thickness(0, 0, 8, 18), Child = _typed });
        Children.Add(_keys);
        Set("");
    }

    /// <summary>What it is for, when that is not words, so that spoken text is written the way it is meant.</summary>
    internal SpokenField Field => Keys switch { KeyField.Email or KeyField.Web or KeyField.Host => SpokenField.Address, KeyField.Code => SpokenField.Code, KeyField.Token or KeyField.Password => SpokenField.Secret, _ => SpokenField.Words };
    /// <summary>The keys that are there.</summary>
    internal KeyField Keys
    {
        get;
        init
        {
            field = value;
            _layout = KeyLayout.Of(value);
            Lay();
        }
    }
    /// <summary>Whole pieces of text on keys of their own, in place of those of this kind of box.</summary>
    internal string[] Quick { init { _layout = _layout with { Quick = value }; Lay(); } }
    private KeyLayout _layout = KeyLayout.Of(KeyField.Words);
    private void Lay()
    {
        _row = _layout.Start + (_layout.Quick.Length > 0 ? 1 : 0);
        Build();
    }
    /// <summary>What the upper button of a controller writes, or null.</summary>
    internal string? North => _layout.Space ? " " : Keys == KeyField.Email ? "@" : null;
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
        _quick = null;
        if (_layout.Quick is { Length: > 0 } quick)
        {
            _quick = Row();
            var each = Math.Min(264, (Wide + 8) / quick.Length - 8);
            foreach (var q in quick) Key(_quick, KeyLayout.Label(Text, q), () => Put(q), each, 20);
        }
        foreach (var line in _symbols ? _layout.Symbols : _layout.Lines)
        {
            var row = Row();
            foreach (var c in line) { var s = (_shift ? char.ToUpperInvariant(c) : c).ToString(); Key(row, s, () => Type(s), 78); }
        }
        var last = Row();
        var room = Wide;
        if (_layout.Shift) Plain("Shift", () => { _shift = !_shift; Build(); }, 122).Current = _shift;
        if (_layout.Symbols.Length > 0) Plain(_symbols ? "abc" : "#+=", () => { _symbols = !_symbols; _shift = false; Build(); }, 104);
        if (_layout.Space) Plain("Space", () => Type(" "), 190);
        if (Keys == KeyField.Email) Plain(".com", () => Type(".com"), 122);
        Plain("Delete", Erase, _layout.Space ? 140 : 190);
        Plain(_enter, Enter, room).Current = true;
        Paint();

        Chip Plain(string label, Action act, double width) { room -= width + 8; return Key(last, label, act, width); }

        ChipRow Row()
        {
            var row = new ChipRow { HoverFocus = true };
            row.Clicked += () => { (_row, _column, Real) = (_rows.IndexOf(row), row.Index, false); Paint(); };
            _rows.Add(row);
            _keys.Children.Add(row);
            return row;
        }
    }

    private ChipRow? _quick;
    /// <summary>A quick key. An ending completes the address that is there.</summary>
    private void Put(string quick)
    {
        var from = _offered ? "" : Text;
        if (KeyLayout.Add(from, quick) is var made && made.Length > _most) return;
        (Text, _offered) = (made, false);
        Paint();
    }

    private static Chip Key(ChipRow row, string label, Action act, double width, double size = 25)
    {
        var chip = row.Add(label, act, size);
        if (size < 25) ((TextBlock)chip.Child).VerticalAlignment = VerticalAlignment.Center;
        chip.Height = 58; // The same with small letters.
        (chip.Width, chip.Padding, chip.Margin) = (width, new Thickness(0, 11, 0, 13), new Thickness(0, 0, 8, 8));
        ((TextBlock)chip.Child).HorizontalAlignment = HorizontalAlignment.Center;
        return chip;
    }

    /// <summary>For checks: the line and place of the key in focus, and the text.</summary>
    internal string Describe() => $"line {_row} key {_rows[_row].Index} \u201c{Text}\u201d";

    private string _told = "";
    private void Paint()
    {
        if (_told != Text) { _told = Text; Changed?.Invoke(); }
        if (_quick is not null) for (var i = 0; i < _layout.Quick.Length; i++) ((TextBlock)((Chip)_quick.Children[i]).Child).Text = KeyLayout.Label(Text, _layout.Quick[i]);
        KeyRows.Light(_rows, _row, _column, _active);
        Write(_typed, Tail(Text), _empty);
        if (_offered && _typed.Inlines.FirstInline is Run all) (all.Background, all.Foreground) = (Theming.Accent, Theming.OnAccent);
    }

    /// <summary>The end of a text that is too long for the box, for that is where one writes.</summary>
    private string Tail(string text)
    {
        var room = (_typed.Parent as FrameworkElement)?.ActualWidth - 48 - 24 ?? 0; // Without the margins and the caret.
        if (room <= 0 || Wide(text) <= room) return text;
        var from = 1;
        while (from < text.Length && Wide("…" + text[from..]) > room) from++;
        return "…" + text[from..];

        double Wide(string s) => new System.Windows.Media.FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new System.Windows.Media.Typeface(_typed.FontFamily, _typed.FontStyle, _typed.FontWeight, _typed.FontStretch), _typed.FontSize, Ui.Text, 1).WidthIncludingTrailingWhitespace;
    }

    /// <summary>What was typed, with the caret after it. An empty box has the caret at its start, before the words that say what goes there.</summary>
    internal static void Write(TextBlock box, string typed, string empty)
    {
        var caret = new Run("▏") { Foreground = Theming.Accent };
        box.Inlines.Clear();
        if (typed.Length > 0) box.Inlines.AddRange(new[] { new Run(typed) { Foreground = Ui.Text }, caret });
        else box.Inlines.AddRange(new[] { caret, new Run(empty) { Foreground = Theming.Dim } });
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
        else if (b == PadButton.North) { if (North is { } sign) Type(sign); }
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
                _column = _places.Lead(row, _rows[to]);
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
