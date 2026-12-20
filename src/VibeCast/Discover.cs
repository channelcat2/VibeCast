using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Opens the page of a title of the request bot.</summary>
public static class Discover
{
    public static void Open(IShell shell, PlexItem item, bool samePlex)
    {
        if (item.Found is { } f) shell.Open(new FoundScreen(shell, f.Type, f.Id, item, samePlex));
    }

    /// <summary>For a title of Plex: what can still be fetched for it, such as a better copy or missing episodes.</summary>
    public static void OpenFor(IShell shell, PlexItem plex)
    {
        if (plex.TmdbId is { } id) shell.Open(new FoundScreen(shell, plex.Type == "show" ? "tv" : "movie", id, plex, false));
    }
}

/// <summary>New, trending and recommended films and series from the request bot, and what it is fetching now.</summary>
public sealed class DiscoverScreen : BoardScreen
{
    private readonly TextBlock _head = Ui.Label("Discover", 32, Ui.Accent, true, 1400).Margin(70, 54, 0, 0);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private List<PlexItem> _downloading = [], _recommended = [];
    private List<(string Title, List<PlexItem> Items)> _rows = [], _shown = [];
    private string? _plexServer, _progressSeen;
    private int _turn;
    private bool _closed;

    public DiscoverScreen(IShell shell) : base(shell, false, 108, 436, false)
    {
        _head.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(_head);
        Status.Margin = new Thickness(70, 460, 0, 0);
        Board.Active = true;
        Board.Activated += item => Discover.Open(shell, item, SamePlex);
        _timer.Tick += async (_, _) => { if (IsVisible) await LoadProgress(); };
    }

    /// <summary>The bot's Overseerr uses the Plex server that VibeCast shows, so a title it has can be opened there.</summary>
    private bool SamePlex => _plexServer is not null && _plexServer == Shell.Settings.ServerId && Shell.Server is not null;

    public override void OnShown()
    {
        Follow();
        _timer.Start();
        Load();
    }

    public override void Close()
    {
        _closed = true;
        _timer.Stop();
    }

    private async void Load()
    {
        var turn = ++_turn;
        if (Shell.Downloads is not { } d) { Status.Text = "Not connected to your NAS."; return; }
        if (Board.IsEmpty) Status.Text = "Loading…";
        var progress = LoadProgress();
        try
        {
            var home = await d.HomeAsync();
            if (turn != _turn || _closed) return;
            _plexServer = home.PlexServer;
            _rows = home.Rows.Where(r => r.Items.Count > 0).Select(r => (r.Title, r.Items.Select(i => i.ToItem()).ToList())).ToList();
            Show();
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            if (turn == _turn && Board.IsEmpty) Status.Text = Downloads.Why(e);
            return;
        }
        await progress;
        try
        {
            var seeds = await Seeds();
            if (seeds.Count == 0 || turn != _turn || _closed) return;
            var found = await d.RecommendAsync(seeds);
            if (turn != _turn || _closed) return;
            _recommended = found.Select(i => i.ToItem()).ToList();
            Show();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { } // The other rows are still worth having.
    }

    /// <summary>What was watched lately: in Plex by its TMDB number, and on Netflix by its name.</summary>
    private async Task<List<Seed>> Seeds()
    {
        var seeds = new List<Seed>();
        if (Shell.Server is { } plex)
        {
            try { seeds.AddRange((await plex.GetLatelyWatchedAsync(12)).Where(i => i.TmdbId is not null).Select(i => new Seed(i.Type == "show" ? "tv" : "movie", i.TmdbId, null))); }
            catch (Exception e) when (Errors.IsNetwork(e)) { }
        }
        seeds.AddRange(Shell.Shelf.Places.Where(p => p.App == "netflix").Take(6).Select(p => new Seed(null, null, p.Title)));
        return seeds;
    }

    private async Task LoadProgress()
    {
        if (Shell.Downloads is not { } d) return;
        try
        {
            var items = await d.ProgressAsync();
            if (_closed) return;
            // Drawn again only when something shows a difference.
            var seen = string.Join(";", items.Select(i => $"{i.Type}{i.Id}:{i.Stage}:{i.Queue}:{(int)((i.Percent ?? 0) * 100)}"));
            if (seen == _progressSeen) return;
            _progressSeen = seen;
            _downloading = items.Select(i => i.ToItem()).ToList();
            if (_rows.Count > 0 || _downloading.Count > 0) Show();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
    }

    private void Show()
    {
        var rows = new List<(string Title, List<PlexItem> Items)>();
        if (_downloading.Count > 0) rows.Add(("Downloading", _downloading));
        if (_recommended.Count > 0) rows.Add(("Recommended for you", _recommended));
        rows.AddRange(_rows);
        // The same title keeps the focus when a row comes or goes above it.
        // Until the person moves, rows that come in late, such as Recommended for you, come in on top with the focus.
        var (selected, before) = Board.Row == 0 && Board.Column == 0 ? (null, null) : (Board.Selected, _shown.ElementAtOrDefault(Board.Row).Title);
        var row = Math.Max(0, rows.FindIndex(r => r.Title == before));
        var column = rows.Count == 0 || selected is null ? Board.Column : rows[row].Items.FindIndex(i => i.RatingKey == selected.RatingKey) is >= 0 and var c ? c : Board.Column;
        _shown = rows;
        Board.SetRows(rows.Select(r => new BoardRow(r.Title, TileShape.Poster, r.Items.Count, i => r.Items[i])).ToList(), row, column);
        Status.Text = rows.Count == 0 ? "Nothing to show yet." : "";
    }
}

/// <summary>One film or series of the request bot: what it is, whether it is in Plex, and what can be fetched.</summary>
public sealed class FoundScreen : Screen
{
    private const double Words = 1000;
    private readonly IShell _shell;
    private readonly string _type;
    private readonly int _id;
    private readonly bool _samePlex;
    private readonly Showcase _back;
    private readonly TextBlock _title, _meta = Ui.Label("", 22, Ui.Dim, maxWidth: Words).Margin(0, 8, 0, 0), _tagline = Ui.Label("", 24, Ui.Accent, maxWidth: Words).Margin(0, 10, 0, 0);
    private readonly TextBlock _summary = Ui.Label("", 23, maxWidth: Words).Margin(0, 18, 0, 0), _state = Ui.Label("", 25, Ui.Accent, true, Words).Margin(0, 26, 0, 0);
    private readonly TextBlock _note = Ui.Label("", 21, Ui.Dim, maxWidth: Words).Margin(0, 14, 0, 0);
    private readonly Rectangle _done = new() { Fill = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left, RadiusX = 4, RadiusY = 4 };
    private readonly Grid _bar;
    private readonly ChipRow _chips = new() { Active = true, Margin = new Thickness(0, 30, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private FoundTitle? _found;
    private string _options = "";
    private bool _asking, _closed, _art;
    private int _turn;

    public FoundScreen(IShell shell, string type, int id, PlexItem? from, bool samePlex)
    {
        (_shell, _type, _id, _samePlex) = (shell, type, id, samePlex);
        Children.Add(_back = new Showcase(shell, 0, false));
        _title = Ui.Label(from?.DisplayTitle ?? "", 54, bold: true, maxWidth: Words);
        _title.MaxHeight = 140;
        _summary.MaxHeight = 170;
        _bar = new Grid { Width = 560, Height = 8, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed,
            Children = { new Rectangle { Fill = Ui.PanelHigh, RadiusX = 4, RadiusY = 4 }, _done } };
        var words = Ui.Stack(_title, _tagline, _meta, _summary, _state, _bar, _note, _chips).Margin(70, 62, 0, 0);
        (words.HorizontalAlignment, words.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        Children.Add(words);
        _tagline.Visibility = Visibility.Collapsed;
        _timer.Tick += (_, _) => { if (IsVisible && !_asking) Load(); };
        if (from is not null) Loaded += (_, _) => { if (!_art) { _art = from.Art is not null; _back.Show(from, null); } };
    }

    public override void OnShown() => Load();

    public override void Close()
    {
        _closed = true;
        _timer.Stop();
    }

    private async void Load()
    {
        if (_shell.Downloads is not { } d) return;
        var turn = ++_turn;
        try
        {
            var t = await d.TitleAsync(_type, _id);
            if (turn != _turn || _closed) return;
            _found = t;
            Paint(t);
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { if (turn == _turn && !_closed) _note.Text = Downloads.Why(e); }
    }

    private void Paint(FoundTitle t)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _title.Text = t.Title;
        _title.FontSize = t.Title.Length > 28 ? 42 : 54;
        _meta.Text = string.Join("   ·   ", new[]
        {
            t.Year, t.Minutes > 0 ? Ui.Duration(t.Minutes * 60_000L) : t.Seasons > 0 ? $"{t.Seasons} season{(t.Seasons == 1 ? "" : "s")}" : "",
            string.Join(", ", t.Genres), t.Rating > 0 ? $"TMDB {t.Rating:0.0}" : "",
        }.Where(s => s.Length > 0));
        _tagline.Text = t.Tagline ?? "";
        _tagline.Visibility = string.IsNullOrEmpty(t.Tagline) ? Visibility.Collapsed : Visibility.Visible;
        _summary.Text = t.Overview;
        _state.Text = t.Progress is { } p ? p.Describe(now) : t.State switch
        {
            "available" => "In your Plex", "partial" => "Partly in your Plex", "requested" => "Requested. Waiting for a copy to be found.", _ => "Not in your Plex yet",
        };
        _bar.Visibility = t.Progress is { Percent: { } } ? Visibility.Visible : Visibility.Collapsed;
        if (t.Progress?.Percent is { } done) Launcher.Move(_done, WidthProperty, Math.Max(8, 560 * done), 600);
        if (!_art && t.ToItem() is { Art: not null } art) { _art = true; _back.Show(art, null); }

        var options = t.Options ?? [];
        var plex = _samePlex && t.PlexKey is not null && t.State is "available" or "partial";
        // Built again only when the choice changed, so the focus stays where it was.
        var key = string.Join("|", options.Select(o => o.Id)) + plex;
        if (key != _options)
        {
            _options = key;
            var index = _chips.Index;
            _chips.Clear();
            if (plex) _chips.Add(t.Type == "tv" ? "Open in Plex" : "Watch in Plex", () => OpenInPlex(t), 22);
            foreach (var o in options) _chips.Add(o.Label, () => Act(o), 22);
            _chips.Focus(index);
        }
        if (!_asking) _note.Text = options.Count > 0 || plex ? "" : t.State == "available" ? "Nothing better to fetch right now." : "";
        // Follows a download closely, and anything else now and then.
        _timer.Interval = TimeSpan.FromSeconds(t.Progress is not null || t.State == "requested" ? 5 : 30);
        _timer.Start();
    }

    private void OpenInPlex(FoundTitle t)
    {
        if (t.Type == "tv") _shell.Open(new ShowScreen(_shell, t.PlexKey!, t.Title, null));
        else Details.Open(_shell, new PlexItem { RatingKey = t.PlexKey!, Key = $"/library/metadata/{t.PlexKey}", Type = "movie", Title = t.Title });
    }

    private async void Act(DownloadOption o)
    {
        if (_asking || _shell.Downloads is not { } d) return;
        _asking = true;
        _note.Text = "Asking…";
        try
        {
            _note.Text = await d.ActAsync(_type, _id, o.Id) ?? (o.Label.StartsWith("Upgrade") ? "Upgrading. The better copy takes the place of the old one when it arrives."
                : "Asked for. Its progress shows here, under Downloading, and in Discord.");
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { _note.Text = Downloads.Why(e); }
        _asking = false;
        if (!_closed) Load();
    }

    public override (Rect Area, ImageSource? Image)? Picture => null;
    public override bool OnNav(Nav key) => _chips.OnNav(key);
}

/// <summary>Connects VibeCast to the request bot: finds it next to Plex, or at an address, then takes the code that /pair shows in Discord.</summary>
public sealed class PairScreen : Screen
{
    private readonly IShell _shell;
    private readonly TextBlock _status = Ui.Label("Looking for the bot on your NAS…", 30, Ui.Dim, maxWidth: 1200);
    private readonly AddressPad _pad;
    private readonly ChipRow _end = new() { Active = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 34, 0, 0) };
    private PinScreen? _code;
    private Downloads? _found;
    private bool _closed;

    /// <summary>True while it waits for the code.</summary>
    internal bool AsksCode => _code is not null && _found is not null;

    public PairScreen(IShell shell, string? address = null)
    {
        _shell = shell;
        (_status.HorizontalAlignment, _status.VerticalAlignment, _status.TextAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center, TextAlignment.Center);
        _pad = new AddressPad(TryAddress, shell.CloseScreen, "Address of your NAS")
        {
            Visibility = Visibility.Collapsed, Margin = new Thickness(70, 64, 70, 0), Active = true, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        Children.Add(_status);
        Children.Add(_pad);
        Find(address);
    }

    private async void Find(string? address)
    {
        foreach (var a in address is null ? Downloads.Guess(_shell.Settings.ServerUri) : [Downloads.WithPort(address)])
            if (await Try(a) is null) return;
        if (_closed) return;
        _status.Visibility = Visibility.Collapsed;
        _pad.Visibility = Visibility.Visible;
        _pad.Open(Downloads.HostOf(_shell.Settings.ServerUri));
    }

    private Task<string?> TryAddress(string host) => Try(Downloads.WithPort(host));

    /// <summary>Null when the bot answered there, or what went wrong.</summary>
    private async Task<string?> Try(string address)
    {
        var d = new Downloads(address, null);
        try { await d.HelloAsync(); }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            d.Dispose();
            return $"The bot did not answer at {address}. It needs API_PORT={Downloads.Port} and that port published.";
        }
        if (_closed) { d.Dispose(); return null; }
        _found = d;
        _pad.Visibility = _status.Visibility = Visibility.Collapsed;
        _code = new PinScreen("Code from Discord", Pair, 8, "In Discord, type /pair and enter the code it shows. It takes an administrator of the server.");
        Children.Add(_code);
        return null;
    }

    private async Task<string?> Pair(string code)
    {
        try
        {
            if (await _found!.PairAsync(code, $"VibeCast on {Environment.MachineName}") is not { } token) return "That code is wrong or too old. Type /pair again for a new one.";
            if (_closed) return null;
            _shell.UseDownloads(_found, token);
            _found = null;
            Children.Clear();
            var done = Ui.Stack(Ui.Label("Connected", 46, bold: true), Ui.Label("Discover is on the home page now, beside Settings.", 26, Ui.Dim).Margin(0, 12, 0, 0), _end);
            (done.HorizontalAlignment, done.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            _end.Add("Done", _shell.CloseScreen, 26);
            Children.Add(done);
            return null;
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return Downloads.Why(e); }
    }

    public override bool OnText(string text) => _code is not null && _found is not null ? _code.OnText(text) : _pad.IsVisible && _pad.OnText(text);

    public override bool OnNav(Nav key)
    {
        if (_found is not null && _code is not null) return _code.OnNav(key);
        if (_pad.IsVisible) return key != Nav.Back && (_pad.OnNav(key) || key is Nav.Up or Nav.Down);
        return _end.OnNav(key);
    }

    public override void Close()
    {
        _closed = true;
        _found?.Dispose();
    }
}
