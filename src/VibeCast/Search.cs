using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The search of the home page: films, series and videos together. Films and series come from Plex and from the catalogue of
/// every service, videos from YouTube. Each source fills its rows as soon as it answers, so a slow one holds up nothing.
/// Typing is with an on-screen keyboard that the arrows reach, or a real keyboard.
/// </summary>
public sealed class SearchScreen : BoardScreen, ITakesSpeech
{
    private static readonly string[] Letters = ["abcdefghijklm", "nopqrstuvwxyz", "1234567890'&-"];
    private const double KeyboardTop = 40;

    private readonly TextBlock _typed = Ui.Label("", 44, bold: true, maxWidth: 1700);
    private readonly StackPanel _keyboard;
    private readonly Border _hint = new() { Margin = new Thickness(6, 8, 0, 0) };
    private readonly List<ChipRow> _keys = [];
    private readonly KeyRows _places = new();
    private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(320) };
    private readonly Dictionary<string, CatalogTitle> _matched = [];
    private List<PlexItem> _plex = [], _videos = [];
    private List<CatalogTitle> _catalog = [];
    private List<(string Title, List<PlexItem> Items)> _shown = [];
    private CancellationTokenSource? _cts;
    private string _words = "", _searched = "";
    private int _row, _turn;
    private bool _typing, _real, _closed;
    private bool _wrote; // The words came from a real keyboard, which goes on with them after a look at the results.
    /// <summary>Somebody is typing on a real keyboard.</summary>
    public override bool Writing => _typing && _real;

    public SearchScreen(IShell shell, bool typing) : base(shell, false, 108, 436, false)
    {
        Status.Margin = new Thickness(70, 470, 0, 0);
        _keyboard = Ui.Stack(_typed);
        (_keyboard.HorizontalAlignment, _keyboard.VerticalAlignment, _keyboard.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(70, KeyboardTop, 0, 0));
        _typed.Margin = new Thickness(4, 0, 0, 18);
        foreach (var line in Letters)
        {
            var row = Row();
            foreach (var c in line) Key(row, c.ToString(), () => Type(c.ToString()), 70);
        }
        var last = Row();
        Key(last, "Space", () => Type(" "), 190);
        Key(last, "Delete", Erase, 150);
        Key(last, "Clear", () => { _words = ""; Typed(); }, 130);
        Key(last, "Search", () => { if (!Board.IsEmpty) SetTyping(false); else { _wait.Stop(); Run(_words); } }, 150);
        ((Chip)last.Children[^1]).Current = true;
        _keyboard.Children.Add(_hint);
        Hint();
        PadInHand.Changed += Hint;
        Children.Add(_keyboard);
        _wait.Tick += (_, _) => { _wait.Stop(); Run(_words); };
        Board.Activated += Open;
        SetTyping(typing);
        Paint();
    }

    private ChipRow Row()
    {
        var row = new ChipRow { HoverFocus = true };
        row.Clicked += () => { _row = _keys.IndexOf(row); SetTyping(true); };
        _keys.Add(row);
        _keyboard.Children.Add(row);
        return row;
    }

    private static void Key(ChipRow row, string label, Action act, double width)
    {
        var chip = row.Add(label, act, 24);
        (chip.Width, chip.Padding, chip.Margin) = (width, new Thickness(0, 9, 0, 11), new Thickness(0, 0, 8, 8));
        ((TextBlock)chip.Child).HorizontalAlignment = HorizontalAlignment.Center;
    }

    /// <summary>Words that were spoken: they are searched at once, and the focus goes to what is found.</summary>
    public void Search(string words)
    {
        _words = words.Trim();
        Paint();
        SetTyping(false);
        _wait.Stop();
        Run(_words);
    }

    // ---- Typing ----

    private void SetTyping(bool typing)
    {
        _typing = typing;
        for (var i = 0; i < _keys.Count; i++) _keys[i].Active = typing && i == _row;
        _keyboard.Visibility = typing ? Visibility.Visible : Visibility.Collapsed;
        Showcase.Visibility = typing ? Visibility.Hidden : Visibility.Visible;
        Board.Active = !typing;
        Follow();
    }

    private void Type(string text)
    {
        if (_words.Length + text.Length > 60 || (text == " " && (_words.Length == 0 || _words.EndsWith(' ')))) return;
        _words += text;
        Typed();
    }

    /// <summary>While the keys are there, what is spoken is typed. On the results it is a new search.</summary>
    SpokenBox? ITakesSpeech.Box => !_typing ? null : new(SpokenField.Words, text =>
    {
        _real = _wrote = false;
        _words = text.Length > 60 ? text[..60].TrimEnd() : text;
        Typed();
    }) { Searches = true };

    private void Erase()
    {
        if (_words.Length == 0) return;
        _words = _words[..^1];
        Typed();
    }

    private void Typed()
    {
        Paint();
        _wait.Stop();
        _wait.Start();
    }

    private void Paint() => WordPad.Write(_typed, _words, "Search films, series and videos");

    private const int Fixed = 4; // The keys of the last line that are always there.
    private List<string> _offers = [];
    /// <summary>Titles that were found and go on with what was typed, after the keys of the last line. One of them searches for it.</summary>
    private void Suggest()
    {
        var all = KeyLayout.Suggest(_words, _plex.Where(i => i.Type is "movie" or "show").Select(i => i.Title).Concat(_catalog.Select(t => t.Title)), 3);
        if (all.SequenceEqual(_offers)) return;
        _offers = all;
        var last = _keys[^1];
        if (last.Index >= Fixed) last.Focus(Fixed - 1); // It would be another title from one moment to the next.
        last.Children.RemoveRange(Fixed, last.Children.Count - Fixed);
        foreach (var title in all)
        {
            var chip = last.Add(title, () => Search(title), 24);
            (chip.MaxWidth, chip.Padding, chip.Margin) = (380, new Thickness(22, 9, 22, 11), new Thickness(0, 0, 8, 8));
            var name = (TextBlock)chip.Child;
            (name.TextWrapping, name.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
            Ui.Animate(chip, OpacityProperty, 1, 180, 0);
        }
    }

    public override void OnLetter(char c)
    {
        _real = _wrote = true;
        if (!_typing) SetTyping(true);
        Type(char.ToLowerInvariant(c).ToString());
    }

    public override bool OnText(string text)
    {
        if (text.Length == 0) { SetTyping(true); return true; }
        if (text.Length != 1 || !(char.IsLetterOrDigit(text[0]) || text[0] is ' ' or '\'' or '&' or '-' or ':' or '.' or ',' or '!' or '?')) return false;
        _real = _wrote = true;
        if (!_typing) SetTyping(true);
        Type(text);
        return true;
    }

    public override bool OnNav(Nav key)
    {
        if (_typing) return TypingNav(key);
        if (key == Nav.Back) { SetTyping(true); _real = _wrote; return true; }
        if (key == Nav.Up && !Board.OnNav(key)) { Sounds.Play(Cue.Move); SetTyping(true); return true; }
        if (key == Nav.Menu && Board.Selected is { Web: not null } video) { Shell.Watch(video.Web); return true; }
        return base.OnNav(key);
    }

    /// <summary>While typing, the wheel first goes from the keys to what was found. Up at the first row leads back to them.</summary>
    private protected override void Wheel(Nav way)
    {
        if (!_typing) base.Wheel(way);
        else if (way == Nav.Down && !Board.IsEmpty) { _real = false; SetTyping(false); Sounds.Play(Cue.Move); }
    }
    private protected override void WheelOut() => OnNav(Nav.Up);

    /// <summary>Esc leaves the page and never deletes, as Backspace does.</summary>
    public override bool OnEscape()
    {
        if (_typing) _real = false;
        return false;
    }

    /// <summary>Buttons of a controller that type without going to a key. True when it was one.</summary>
    internal bool OnPad(PadButton b)
    {
        if (!_typing) return false;
        _real = _wrote = false;
        if (b == PadButton.West) Erase();
        else if (b == PadButton.North) Type(" ");
        else return false;
        return true;
    }

    /// <summary>What a controller's buttons do here, under the keys.</summary>
    private void Hint()
    {
        _hint.Child = PadInHand.Style is { } pad ? PadHints.Typing(pad, false) : null;
    }

    private bool TypingNav(Nav key)
    {
        // From a real keyboard Backspace erases and Enter goes to what was found.
        if (_real && key == Nav.Back) { if (_words.Length == 0) return false; Erase(); return true; }
        if (_real && key == Nav.Select) { _real = false; if (!Board.IsEmpty) SetTyping(false); return true; }
        _real = false;
        if (key == Nav.Select) _wrote = false;
        var row = _keys[_row];
        switch (key)
        {
            case Nav.Left or Nav.Right: row.OnNav(key); return true;
            case Nav.Select: row.OnNav(key); return true;
            case Nav.Up:
                if (_row == 0) return true;
                Move(_row - 1);
                return true;
            case Nav.Down:
                if (_row < _keys.Count - 1) { Move(_row + 1); return true; }
                if (Board.IsEmpty) return true;
                Sounds.Play(Cue.Move);
                SetTyping(false);
                return true;
            case Nav.PageDown when !Board.IsEmpty: SetTyping(false); return true;
            default: return false;
        }
    }

    private void Move(int to)
    {
        var column = _places.Lead(_keys[_row], _keys[to]);
        _row = to;
        KeyRows.Light(_keys, _row, column);
        Sounds.Play(Cue.Move);
    }

    // ---- Searching ----

    private async void Run(string words)
    {
        words = words.Trim();
        if (words == _searched && !Board.IsEmpty) return;
        _searched = words;
        var turn = ++_turn;
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        if (words.Length < 2)
        {
            (_plex, _catalog, _videos) = ([], [], []);
            Show();
            Suggest();
            Status.Text = "";
            return;
        }
        if (Board.IsEmpty) Status.Text = "Searching…";
        var failed = 0;
        await Task.WhenAll(Part(async () => _plex = await Plex(words, ct)), Part(async () => _catalog = await Shell.Catalog.SearchAsync(words, ct)),
            Part(async () => _videos = (await VideoSearch.SearchAsync(words, ct)).Select(Item).ToList()));
        if (turn != _turn || _closed) return;
        Status.Text = !Board.IsEmpty ? "" : failed == 3 ? "Can't search right now. Check the internet connection." : $"Nothing found for “{words}”.";

        async Task Part(Func<Task> fetch)
        {
            try { await fetch(); }
            catch (Exception e) when (Errors.IsNetwork(e) || e is InvalidOperationException) { if (turn == _turn) failed++; return; }
            if (turn == _turn && !_closed) { Show(); Suggest(); }
        }
    }

    private async Task<List<PlexItem>> Plex(string words, CancellationToken ct)
    {
        if (Shell.Server is not { } server) return [];
        var hubs = await server.SearchAsync(words, ct);
        return hubs.SelectMany(h => h.Metadata!).DistinctBy(i => i.RatingKey).ToList();
    }

    private static PlexItem Item(WebPlace p) => new()
    {
        RatingKey = p.Key, Type = "web", Title = p.Title, Tagline = $"{p.Detail.Split(" · ")[0]} · {Ui.Duration((long)(p.Length * 1000))}", Summary = p.Detail, Thumb = p.Image, Art = p.Image, Web = p, Duration = (long)(p.Length * 1000),
    };

    /// <summary>Films and series that are in Plex come first, with what the catalogue knows of them kept beside them.</summary>
    private void Show()
    {
        _matched.Clear();
        var plex = _plex.Where(i => i.Type is "movie" or "show").ToList();
        var others = new List<PlexItem>();
        foreach (var t in _catalog)
        {
            if (Catalog.InPlex(t, plex) is { } mine) _matched.TryAdd(mine.RatingKey, t);
            else others.Add(t.ToItem());
        }
        var rows = new List<(string Title, List<PlexItem> Items)>
        {
            ("Films", [.. plex.Where(i => i.Type == "movie"), .. others.Where(i => i.Type == "movie")]),
            ("Series", [.. plex.Where(i => i.Type == "show"), .. others.Where(i => i.Type == "show")]),
            ("Episodes in your Plex", _plex.Where(i => i.Type == "episode").ToList()),
            ("Videos", _videos),
        };
        rows.RemoveAll(r => r.Items.Count == 0);
        // The same title keeps the focus when the rows change around it.
        var (selected, before) = _typing ? (null, null) : (Board.Selected, _shown.ElementAtOrDefault(Board.Row).Title);
        var row = Math.Max(0, rows.FindIndex(r => r.Title == before));
        var column = rows.Count == 0 || selected is null ? 0 : Math.Max(0, rows[row].Items.FindIndex(i => i.RatingKey == selected.RatingKey));
        _shown = rows;
        Board.SetRows(rows.Select(r => new BoardRow(r.Title, r.Title == "Videos" ? TileShape.Landscape : TileShape.Poster, r.Items.Count, i => r.Items[i])).ToList(), row, column);
        if (rows.Count > 0) Status.Text = "";
        if (!_typing) Follow();
    }

    private void Open(PlexItem item)
    {
        if (item.Web is { } video) Shell.Watch(video);
        else if (item.Catalog is { } c) Shell.Open(Page(c, null));
        else if (item.Type == "episode") Shell.Play(item);
        else if (_matched.TryGetValue(item.RatingKey, out var known)) Shell.Open(Page(known, item));
        else Details.Open(Shell, item);
    }

    /// <summary>The same page as a title of Discover: where to watch or buy it, what critics say, and Download when a plugin offers it.</summary>
    private FoundScreen Page(CatalogTitle c, PlexItem? owned) =>
        new(Shell, c.Type == "show" ? "tv" : "movie", c.TmdbId ?? 0, null, owned ?? c.ToItem(), false, c, owned);

    public override void OnShown() => Follow();

    public override void SetActive(bool active)
    {
        if (!_typing) base.SetActive(active);
    }

    public override void Close()
    {
        PadInHand.Changed -= Hint;
        _closed = true;
        _wait.Stop();
        _cts?.Cancel();
    }
}
