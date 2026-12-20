using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Opens the page of a title of Discover.</summary>
public static class Discover
{
    public static void Open(IShell shell, PlexItem item, bool samePlex)
    {
        if (item.Found is not { } f) return;
        if (f.IsLink) shell.Open(new PairScreen(shell));
        else shell.Open(new FoundScreen(shell, f.Type, f.Id, f.PlexId, item, samePlex));
    }

    /// <summary>For a title of Plex: what can still be fetched for it, such as a better copy or missing episodes.</summary>
    public static void OpenFor(IShell shell, PlexItem plex)
    {
        if (plex.TmdbId is { } id) shell.Open(new FoundScreen(shell, plex.Type == "show" ? "tv" : "movie", id, null, plex, false));
    }

    /// <summary>The way to connect Reelhound, as one more title in the rows of Discover.</summary>
    public static PlexItem ConnectTile { get; } = new FoundTitle
    {
        Type = "link", Title = $"Connect {Downloads.Name}", Year = "For downloads",
        Overview = $"{Downloads.Name} is a Discord bot for Overseerr. Connected, Discover can download films and series into Plex, show their progress, "
                   + "and get better copies or missing episodes of what you have. VibeCast finds it on your network by itself. Choose this to connect.",
    }.ToItem();
}

/// <summary>
/// New, trending and recommended films and series. From Plex's catalog online, which needs nothing more than the Plex sign-in,
/// or from Reelhound once it is connected, which can also fetch them and shows what it is fetching now.
/// </summary>
public sealed class DiscoverScreen : BoardScreen
{
    private readonly TextBlock _head = Ui.Label("Discover", 32, Ui.Accent, true, 1400).Margin(70, 54, 0, 0);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private List<PlexItem> _downloading = [], _recommended = [];
    private List<(string Title, List<PlexItem> Items)> _rows = [], _shown = [];
    private string? _plexServer, _progressSeen, _problem;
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
        if (Shell.Downloads is not null) _timer.Start();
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
        if (Board.IsEmpty) Status.Text = "Loading…";
        if (Shell.Downloads is { } d && await LoadBot(d, turn)) return;
        await LoadPlex(turn);
    }

    /// <summary>The rows of Reelhound. False when it can't be reached, so Plex's own rows take their place.</summary>
    private async Task<bool> LoadBot(Downloads d, int turn)
    {
        var progress = LoadProgress();
        try
        {
            var home = await d.HomeAsync();
            if (turn != _turn || _closed) return true;
            (_plexServer, _problem) = (home.PlexServer, null);
            _rows = home.Rows.Where(r => r.Items.Count > 0).Select(r => (r.Title, r.Items.Select(i => i.ToItem()).ToList())).ToList();
            Show();
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            if (turn == _turn) _problem = Downloads.Why(e);
            return false;
        }
        await progress;
        try
        {
            var seeds = await Seeds();
            if (seeds.Count == 0 || turn != _turn || _closed) return true;
            var found = await d.RecommendAsync(seeds);
            if (turn != _turn || _closed) return true;
            _recommended = found.Select(i => i.ToItem()).ToList();
            Show();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { } // The other rows are still worth having.
        return true;
    }

    /// <summary>Plex's catalog online, and titles like the ones that were watched in Plex lately.</summary>
    private async Task LoadPlex(int turn)
    {
        try
        {
            var rows = await Shell.Online.RowsAsync();
            if (turn != _turn || _closed) return;
            _rows = rows.Select(r => (r.Title, r.Items.Select(i => i.ToItem()).ToList())).ToList();
            Show();
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            if (turn == _turn && Board.IsEmpty) Status.Text = _problem ?? "Can't reach Plex's catalog online. Check the internet connection.";
            return;
        }
        try
        {
            if (Shell.Server is not { } plex) return;
            var found = await Shell.Online.RecommendAsync(await plex.GetLatelyWatchedAsync(12));
            if (turn != _turn || _closed) return;
            _recommended = found.Select(i => i.ToItem()).ToList();
            Show();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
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
        if (Shell.Downloads is null && rows.Count > 0) rows.Add(("Downloads", [Discover.ConnectTile]));
        // The same title keeps the focus when a row comes or goes above it.
        // Until the person moves, rows that come in late, such as Recommended for you, come in on top with the focus.
        var (selected, before) = Board.Row == 0 && Board.Column == 0 ? (null, null) : (Board.Selected, _shown.ElementAtOrDefault(Board.Row).Title);
        var row = Math.Max(0, rows.FindIndex(r => r.Title == before));
        var column = rows.Count == 0 || selected is null ? Board.Column : rows[row].Items.FindIndex(i => i.RatingKey == selected.RatingKey) is >= 0 and var c ? c : Board.Column;
        _shown = rows;
        Board.SetRows(rows.Select(r => new BoardRow(r.Title, TileShape.Poster, r.Items.Count, i => r.Items[i])).ToList(), row, column);
        Status.Text = rows.Count == 0 ? "Nothing to show yet." : "";
        _head.Text = _problem is null ? "Discover" : $"Discover   ·   {_problem}";
    }
}

/// <summary>
/// One film or series of Discover: what it is and whether it is in Plex. From Plex's catalog online, Reelhound, or both:
/// with Reelhound connected, it also says what can be fetched, and how far that has come.
/// </summary>
public sealed class FoundScreen : Screen
{
    private const double Words = 1000;
    private readonly IShell _shell;
    private readonly string _type;
    private readonly string? _plexId;
    private readonly bool _samePlex;
    private readonly Showcase _back;
    private readonly TextBlock _title, _meta = Ui.Label("", 22, Ui.Dim, maxWidth: Words).Margin(0, 8, 0, 0), _tagline = Ui.Label("", 24, Ui.Accent, maxWidth: Words).Margin(0, 10, 0, 0);
    private readonly TextBlock _summary = Ui.Label("", 23, maxWidth: Words).Margin(0, 18, 0, 0), _state = Ui.Label("", 25, Ui.Accent, true, Words).Margin(0, 26, 0, 0);
    private readonly TextBlock _note = Ui.Label("", 21, Ui.Dim, maxWidth: Words).Margin(0, 14, 0, 0);
    private readonly Rectangle _done = new() { Fill = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left, RadiusX = 4, RadiusY = 4 };
    private readonly Grid _bar;
    private readonly ChipRow _chips = new() { Active = true, Margin = new Thickness(0, 30, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    /// <summary>Its TMDB number, which is how Reelhound knows it. 0 until Plex's catalog has told it.</summary>
    private int _id;
    /// <summary>What Plex's catalog online says, and where it is in the Plex server of VibeCast.</summary>
    private FoundTitle? _online;
    private string? _plexKey, _options = "";
    private bool? _watchlisted;
    private bool _asking, _closed, _art, _looked;
    private int _turn;

    public FoundScreen(IShell shell, string type, int id, string? plexId, PlexItem? from, bool samePlex)
    {
        (_shell, _type, _id, _plexId, _samePlex) = (shell, type, id, plexId, samePlex);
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
        if (from?.Found is { PlexId: not null } f) Paint(f); // What the row knew already, at once.
    }

    public override void OnShown() => Load();

    public override void Close()
    {
        _closed = true;
        _timer.Stop();
    }

    private async void Load()
    {
        var turn = ++_turn;
        if (_plexId is not null && !_looked)
        {
            _looked = true;
            await LookUp();
            if (turn != _turn || _closed) return;
        }
        FoundTitle? t = null;
        if (_shell.Downloads is { } d && _id > 0)
        {
            try { t = await d.TitleAsync(_type, _id); }
            catch (Exception e) when (Errors.IsNetwork(e)) { if (turn == _turn && !_closed) _note.Text = Downloads.Why(e); }
            if (turn != _turn || _closed) return;
        }
        // Plex's catalog says more about the title itself, and Reelhound what can be fetched.
        if (t is not null && _online is { } o)
        {
            (o.Options, o.Progress, o.PlexKey) = (t.Options, t.Progress, t.PlexKey);
            if (_plexKey is null || t.State == "partial") o.State = t.State;
            t = o;
        }
        if ((t ?? _online) is { } shown) Paint(shown);
        else if (_plexId is not null && _note.Text.Length == 0) _note.Text = "Can't reach Plex's catalog online. Check the internet connection.";
    }

    /// <summary>Asks Plex's catalog about it, whether this Plex server has it, and whether it is on the watchlist. All at once.</summary>
    private async Task LookUp()
    {
        var id = _plexId!;
        var title = Quietly(() => _shell.Online.TitleAsync(id));
        var owned = Quietly(async () => _shell.Server is { } s ? (await s.FindByGuidAsync($"plex://{(_type == "tv" ? "show" : "movie")}/{id}")).FirstOrDefault()?.RatingKey : null);
        var listed = Quietly<bool?>(async () => await _shell.Online.OnWatchlistAsync(id));
        _online = await title;
        _plexKey = await owned;
        _watchlisted = await listed;
        if (_online is { Id: > 0 } o && _id == 0) _id = o.Id;
        if (_online is not null && _plexKey is not null) _online.State = "available";
    }

    private static async Task<T?> Quietly<T>(Func<Task<T?>> ask)
    {
        try { return await ask(); }
        catch (Exception e) when (Errors.IsNetwork(e)) { return default; }
    }

    private void Paint(FoundTitle t)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _title.Text = t.Title;
        _title.FontSize = t.Title.Length > 28 ? 42 : 54;
        _meta.Text = string.Join("   ·   ", new[]
        {
            t.Year, t.Minutes > 0 ? Ui.Duration(t.Minutes * 60_000L) : t.Seasons > 0 ? $"{t.Seasons} season{(t.Seasons == 1 ? "" : "s")}" : "",
            string.Join(", ", t.Genres), t.ToItem().Ratings.FirstOrDefault() ?? "",
        }.Where(s => s.Length > 0));
        _tagline.Text = t.Tagline ?? "";
        _tagline.Visibility = string.IsNullOrEmpty(t.Tagline) ? Visibility.Collapsed : Visibility.Visible;
        if (t.Overview.Length > 0 || _summary.Text.Length == 0) _summary.Text = t.Overview.Length > 0 ? t.Overview : _online?.Overview ?? "";
        var plexKey = _plexKey ?? (_samePlex && t.State is "available" or "partial" ? t.PlexKey : null);
        _state.Text = t.Progress is { } p ? p.Describe(now) : t.State switch
        {
            "available" => "In your Plex", "partial" => "Partly in your Plex", "requested" => "Requested. Waiting for a copy to be found.",
            _ when plexKey is not null => "In your Plex",
            _ when (t.Coming ?? _online?.Coming) is { } day => $"Comes out {day}",
            _ => "Not in your Plex",
        };
        _bar.Visibility = t.Progress is { Percent: { } } ? Visibility.Visible : Visibility.Collapsed;
        if (t.Progress?.Percent is { } done) Launcher.Move(_done, WidthProperty, Math.Max(8, 560 * done), 600);
        if (!_art && t.ToItem() is { Art: not null } art) { _art = true; _back.Show(art, null); }

        var options = t.Options ?? [];
        // Built again only when the choice changed, so the focus stays where it was.
        var key = string.Join("|", options.Select(o => o.Id)) + plexKey + _watchlisted;
        if (key != _options)
        {
            _options = key;
            var index = _chips.Index;
            _chips.Clear();
            if (plexKey is not null) _chips.Add(t.Type == "tv" ? "Open in Plex" : "Watch in Plex", () => OpenInPlex(t, plexKey), 22);
            foreach (var o in options) _chips.Add(o.Label, () => Act(o), 22);
            if (_plexId is not null && _watchlisted is { } on) _chips.Add(on ? "Remove from watchlist" : "Add to watchlist", Watchlist, 22);
            _chips.Focus(index);
        }
        if (!_asking)
            _note.Text = options.Count > 0 ? "" : _shell.Downloads is null ? plexKey is null ? $"Connect {Downloads.Name} under Settings > Apps to download it." : ""
                : t.State == "available" ? "Nothing better to fetch right now." : _note.Text;
        // With Reelhound, follows a download closely, and anything else now and then. Plex's catalog is only asked once.
        if (_shell.Downloads is null || t.Options is null) return;
        _timer.Interval = TimeSpan.FromSeconds(t.Progress is not null || t.State == "requested" ? 5 : 30);
        _timer.Start();
    }

    private void OpenInPlex(FoundTitle t, string key)
    {
        if (t.Type == "tv") _shell.Open(new ShowScreen(_shell, key, t.Title, null));
        else Details.Open(_shell, new PlexItem { RatingKey = key, Key = $"/library/metadata/{key}", Type = "movie", Title = t.Title });
    }

    private async void Watchlist()
    {
        if (_asking || _plexId is null || _watchlisted is not { } on) return;
        _asking = true;
        try
        {
            await _shell.Online.SetWatchlistAsync(_plexId, !on);
            _watchlisted = !on;
            _note.Text = on ? "Taken off your Plex watchlist." : "On your Plex watchlist now.";
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { _note.Text = "Plex did not answer. Try again in a moment."; }
        _asking = false;
        if (!_closed) Load();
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

/// <summary>
/// Connects VibeCast to Reelhound with the code that /pair shows in Discord, and no address. While the code is typed, VibeCast looks for
/// every Reelhound it can reach: beside Plex at home and outside, where a paired one said it can be reached, on the home network,
/// and through a VPN. The last four digits of the code come from the certificate of the Reelhound it is for, so the code picks the
/// right one, and nothing in between ever sees the rest of it. An address can be typed only when none was found.
/// </summary>
public sealed class PairScreen : Screen
{
    private readonly IShell _shell;
    private readonly TextBlock _looking = Ui.Label($"Looking for {Downloads.Name}…", 22, Ui.Dim, maxWidth: 1400).Margin(0, 0, 0, 60);
    private readonly AddressPad _pad;
    private readonly ChipRow _end = new() { Active = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 34, 0, 0) };
    private readonly PinScreen _code;
    private readonly List<Downloads> _found = [];
    private readonly HashSet<string> _tried = [];
    private readonly CancellationTokenSource _stop = new();
    private Task _search = Task.CompletedTask;
    private string? _typed;
    private bool _closed, _wide;

    /// <summary>True while it waits for the code, and has found a Reelhound to give it to.</summary>
    internal bool AsksCode => !_closed && _search.IsCompleted && _found.Count > 0 && !_pad.IsVisible;
    /// <summary>The digits that end the code for the Reelhound that was found first.</summary>
    internal string? Check => _found.Select(d => Downloads.CheckDigits(d.Pin)).FirstOrDefault();

    public PairScreen(IShell shell, string? address = null)
    {
        _shell = shell;
        (_looking.HorizontalAlignment, _looking.VerticalAlignment, _looking.TextAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Bottom, TextAlignment.Center);
        _code = new PinScreen("Code from Discord", Pair, 12, "In Discord, type /pair and enter the 12 digits it shows. It takes an administrator of the server.");
        _pad = new AddressPad(TryAddress, shell.CloseScreen, $"Address of the computer that runs {Downloads.Name}")
        {
            Visibility = Visibility.Collapsed, Margin = new Thickness(70, 64, 70, 0), Active = true, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        Children.Add(_code);
        Children.Add(_looking);
        Children.Add(_pad);
        _search = address is null ? Search() : Try([Downloads.WithPort(address)]);
    }

    private async Task Search()
    {
        var plex = await _shell.PlexAddressesAsync();
        // Straight to where it most likely is: beside Plex, at home or outside, and where it was before.
        // The home network is looked over at the same time.
        await Task.WhenAll(Try(Downloads.Guess(_shell.Settings.ServerUri).Concat(plex.Select(Downloads.WithPort)).Concat(_shell.Settings.DownloadsOutside)),
            Scan(() => Downloads.NearNetworks(plex.Append(Downloads.HostOf(_shell.Settings.ServerUri) ?? ""))));
        Say();
    }

    /// <summary>Looks on the networks home routers usually hand out. Only through a VPN, and only once: a VPN that sends everything
    /// home leaves no route that says where home is.</summary>
    private async Task SearchWider()
    {
        if (_wide || !Downloads.OnVpn()) return;
        _wide = true;
        _looking.Text = $"Looking for {Downloads.Name} further, through the VPN…";
        await Scan(Downloads.CommonNetworks);
        Say();
    }

    private async Task Scan(Func<List<(uint Net, int Bits)>> nets)
    {
        try { await Try(await Task.Run(() => Downloads.ScanAsync(nets(), _stop.Token))); }
        catch (Exception e) when (e is System.Net.NetworkInformation.NetworkInformationException or System.Net.Sockets.SocketException or OperationCanceledException) { }
    }

    private void Say()
    {
        if (_closed) return;
        _looking.Text = _found.Count switch
        {
            0 => $"{Downloads.Name} isn't on this network yet. The code tells VibeCast where to look further.",
            1 => $"Found {Downloads.Name} at {_found[0].Address}.",
            var n => $"Found {n} of them. The code picks the right one.",
        };
    }

    /// <summary>Says hello at each address, all at once. Those that answer as Reelhound are kept, with the certificate each showed.</summary>
    private async Task Try(IEnumerable<string> addresses)
    {
        var fresh = addresses.Where(a => a.Length > 0 && _tried.Add(a)).ToList();
        var answered = await Task.WhenAll(fresh.Select(async a =>
        {
            var d = new Downloads(a, null);
            try { await d.HelloAsync(_stop.Token); return d; }
            catch (Exception e) when (Errors.IsNetwork(e)) { d.Dispose(); return null; }
        }));
        foreach (var d in answered.OfType<Downloads>())
            if (_closed || _found.Any(f => f.Pin == d.Pin)) d.Dispose(); // The same one, by another way.
            else _found.Add(d);
    }

    private async Task<string?> TryAddress(string host)
    {
        if (Downloads.ParseAddress(host) is not { } address) return "That is not an address.";
        _tried.Remove(address);
        await Try([address]);
        if (_found.Count == 0) return $"{Downloads.Name} did not answer at {address}. It needs API_PORT={Downloads.Port}, and that port published.";
        _pad.Visibility = Visibility.Collapsed;
        _code.Visibility = Visibility.Visible;
        return _typed is { } code ? await Pair(code) : null;
    }

    private async Task<string?> Pair(string code)
    {
        _typed = code;
        await _search;
        if (Pick(code) is null) await SearchWider();
        if (_closed) return null;
        if (Pick(code) is not { } bot)
        {
            _code.Visibility = Visibility.Collapsed;
            _pad.Visibility = Visibility.Visible;
            _pad.Open(null);
            return null;
        }
        try
        {
            if (await bot.PairAsync(code, $"VibeCast on {Environment.MachineName}") is not { } token) return "That code is wrong or too old. Type /pair again for a new one.";
            if (_closed) return null;
            _found.Remove(bot);
            _shell.UseDownloads(bot, token);
            Children.Clear();
            var done = Ui.Stack(Ui.Label("Connected", 46, bold: true), Ui.Label("Discover can download films and series now, and shows what is downloading.", 26, Ui.Dim).Margin(0, 12, 0, 0), _end);
            (done.HorizontalAlignment, done.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            _end.Add("Done", _shell.CloseScreen, 26);
            Children.Add(done);
            return null;
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return Downloads.Why(e); }
    }

    /// <summary>The Reelhound whose certificate the code ends with. A code of 8 digits, from a Reelhound before that, only fits when there is one.</summary>
    private Downloads? Pick(string code) => code.Length == 12
        ? _found.FirstOrDefault(d => Downloads.CheckDigits(d.Pin) == code[8..])
        : _found.Count == 1 ? _found[0] : null;

    public override bool OnText(string text) => _pad.IsVisible ? _pad.OnText(text) : _code.OnText(text);

    public override bool OnNav(Nav key)
    {
        if (_pad.IsVisible) return key != Nav.Back && (_pad.OnNav(key) || key is Nav.Up or Nav.Down);
        if (_code.IsVisible || Children.Contains(_code)) return _code.OnNav(key);
        return _end.OnNav(key);
    }

    public override void Close()
    {
        _closed = true;
        _stop.Cancel();
        foreach (var d in _found) d.Dispose();
    }
}
