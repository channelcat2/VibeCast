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
public sealed class SearchScreen : BoardScreen
{
    private static readonly string[] Letters = ["abcdefghijklm", "nopqrstuvwxyz", "1234567890'&-"];
    private const double KeyboardTop = 40;

    private readonly TextBlock _typed = Ui.Label("", 44, bold: true, maxWidth: 1700);
    private readonly StackPanel _keyboard;
    private readonly List<ChipRow> _keys = [];
    private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(320) };
    private readonly Dictionary<string, CatalogTitle> _matched = [];
    private List<PlexItem> _plex = [], _videos = [];
    private List<CatalogTitle> _catalog = [];
    private List<(string Title, List<PlexItem> Items)> _shown = [];
    private CancellationTokenSource? _cts;
    private string _words = "", _searched = "";
    private int _row, _turn;
    private bool _typing, _real, _closed;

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

    private void Paint()
    {
        _typed.Inlines.Clear();
        _typed.Inlines.Add(new Run(_words.Length > 0 ? _words : "Search films, series and videos") { Foreground = _words.Length > 0 ? Ui.Text : Ui.Dim });
        _typed.Inlines.Add(new Run("▏") { Foreground = Ui.Accent });
    }

    public override void OnLetter(char c)
    {
        _real = true;
        if (!_typing) SetTyping(true);
        Type(char.ToLowerInvariant(c).ToString());
    }

    public override bool OnText(string text)
    {
        if (text.Length != 1 || !(char.IsLetterOrDigit(text[0]) || text[0] is ' ' or '\'' or '&' or '-' or ':' or '.' or ',' or '!' or '?')) return false;
        _real = true;
        if (!_typing) SetTyping(true);
        Type(text);
        return true;
    }

    public override bool OnNav(Nav key)
    {
        if (_typing) return TypingNav(key);
        if (key == Nav.Back) { SetTyping(true); return true; }
        if (key == Nav.Up && !Board.OnNav(key)) { Sounds.Play(Cue.Move); SetTyping(true); return true; }
        if (key == Nav.Menu && Board.Selected is { Web: not null } video) { Shell.Watch(video.Web); return true; }
        return base.OnNav(key);
    }

    private bool TypingNav(Nav key)
    {
        // From a real keyboard Backspace erases and Enter goes to what was found.
        if (_real && key == Nav.Back) { if (_words.Length == 0) return false; Erase(); return true; }
        if (_real && key == Nav.Select) { _real = false; if (!Board.IsEmpty) SetTyping(false); return true; }
        _real = false;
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
        // The last row has fewer, wider keys. The focus keeps about the same place across.
        var from = _keys[_row];
        var column = from.Index * _keys[to].Children.Count / Math.Max(1, from.Children.Count);
        _row = to;
        for (var i = 0; i < _keys.Count; i++) _keys[i].Active = i == _row;
        _keys[to].Focus(column);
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
            if (turn == _turn && !_closed) Show();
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
        else if (item.Catalog is { } c) Shell.Open(new WhereScreen(Shell, c, null));
        else if (item.Type == "episode") Shell.Play(item);
        else if (_matched.TryGetValue(item.RatingKey, out var known)) Shell.Open(new WhereScreen(Shell, known, item));
        else Details.Open(Shell, item);
    }

    public override void OnShown() => Follow();

    public override void SetActive(bool active)
    {
        if (!_typing) base.SetActive(active);
    }

    public override void Close()
    {
        _closed = true;
        _wait.Stop();
        _cts?.Cancel();
    }
}

/// <summary>A film or series: what it is, and the services it can be watched on, with what each one costs. Plex comes first when it is there.</summary>
public sealed class WhereScreen : Screen
{
    private const double Words = 1050;
    private readonly IShell _shell;
    private readonly ChipRow _chips = new(true) { Active = true, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _note = Ui.Label("", 21, Ui.Dim, maxWidth: Words).Margin(0, 8, 0, 14);

    public WhereScreen(IShell shell, CatalogTitle t, PlexItem? plex)
    {
        _shell = shell;
        var back = new Showcase(shell, 0, false);
        Children.Add(back);
        var title = Ui.Label(t.Title, t.Title.Length > 28 ? 44 : 56, bold: true, maxWidth: Words);
        title.MaxHeight = 140;
        var meta = Ui.Label(string.Join("   ·   ", new[]
        {
            t.Year?.ToString() ?? "", t.Seasons > 0 ? $"{t.Seasons} season{(t.Seasons == 1 ? "" : "s")}" : t.Minutes > 0 && t.Type == "movie" ? Ui.Duration(t.Minutes * 60_000L) : "",
            string.Join(", ", t.Genres), t.Imdb is { } r ? $"IMDb {r:0.0}" : "",
        }.Where(s => s.Length > 0)), 22, Ui.Dim, maxWidth: Words).Margin(0, 8, 0, 0);
        var about = Ui.Label(t.Description.Length > 0 ? t.Description : plex?.Summary ?? "", 23, maxWidth: Words).Margin(0, 18, 0, 0);
        about.MaxHeight = 190;
        about.TextTrimming = TextTrimming.WordEllipsis;
        var heading = Ui.Label("Where to watch", 28, Ui.Accent, true).Margin(0, 30, 0, 0);
        var list = new ScrollViewer
        {
            Content = _chips, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, MaxHeight = 470,
        };
        var words = Ui.Stack(title, meta, about, heading, _note, list).Margin(70, 62, 0, 0);
        (words.HorizontalAlignment, words.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        Children.Add(words);
        Loaded += (_, _) => back.Show(t.ToItem(), null);

        if (plex is not null) Add("Plex", "In your library", () => Details.Open(shell, plex));
        var platforms = t.Platforms;
        foreach (var p in platforms) Add(p.Service == "Plex" && p.Costs ? "Plex Store" : p.Service, p.Detail, () => Open(p.Url, t.Title));
        var country = new System.Globalization.RegionInfo(shell.Catalog.Country).EnglishName;
        _note.Text = plex is null && platforms.Count == 0 ? $"It isn't on any service in {country} right now."
            : platforms.Any(p => p.Costs) ? $"Prices are for {country}, from JustWatch. VibeCast can't see what you have bought already, so something you own may still show a price."
            : "";
        _note.Visibility = _note.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Add(string service, string detail, Action act)
    {
        var chip = _chips.Add(service, act, 24);
        chip.HorizontalAlignment = HorizontalAlignment.Left;
        chip.MinWidth = 620;
        var text = (TextBlock)chip.Child;
        text.Inlines.Clear();
        text.Inlines.Add(new Run(service));
        text.Inlines.Add(new Run("     " + detail) { FontWeight = FontWeights.Normal, FontSize = 22 });
    }

    private void Open(string url, string title)
    {
        if (_shell.OpenOffer(url, title) is { } said) { _note.Text = said; _note.Visibility = Visibility.Visible; }
    }

    public override bool OnNav(Nav key) => _chips.OnNav(key) || key is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
}
