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
        Overview = $"{Downloads.Name} is a Discord bot for Overseerr. Connected, the home page can download films and series into Plex, show their progress, "
                   + "and get better copies or missing episodes of what you have. VibeCast finds it on your network by itself. Choose this to connect.",
    }.ToItem();
}

/// <summary>
/// New, trending and recommended films and series, as rows for the home page. From Plex's catalog online, which needs nothing more
/// than the Plex sign-in, or from Reelhound once it is connected, which can also fetch them and shows what it is fetching now.
/// </summary>
public sealed class DiscoverFeed
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);
    private readonly IShell _shell;
    private readonly Func<bool> _shown;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private List<PlexItem> _downloading = [], _finished = [], _recommended = [];
    private List<(string Title, List<PlexItem> Items)> _rows = [];
    private string? _plexServer, _progressSeen;
    private Downloads? _from;
    private DateTime _loaded;
    private int _turn;

    /// <summary>Something new to show.</summary>
    public event Action? Changed;

    /// <summary>shown: whether the rows can be seen now. Downloads are followed only then.</summary>
    public DiscoverFeed(IShell shell, Func<bool> shown)
    {
        (_shell, _shown) = (shell, shown);
        _timer.Tick += async (_, _) =>
        {
            if (_shell.Downloads is null) _timer.Stop();
            else if (_shown()) await LoadProgress();
        };
    }

    /// <summary>Why Reelhound's rows are missing, when it is connected but did not answer.</summary>
    public string? Problem { get; private set; }

    /// <summary>The bot's Overseerr uses the Plex server that VibeCast shows, so a title it has can be opened there.</summary>
    public bool SamePlex => _plexServer is not null && _plexServer == _shell.Settings.ServerId && _shell.Server is not null;

    public List<(string Title, List<PlexItem> Items)> Rows
    {
        get
        {
            var rows = new List<(string Title, List<PlexItem> Items)>();
            if (_downloading.Count > 0) rows.Add(("Downloading", _downloading));
            if (_finished.Count > 0) rows.Add(("Recently downloaded", _finished));
            if (_recommended.Count > 0) rows.Add(("More like what you watch", _recommended));
            rows.AddRange(_rows);
            if (_shell.Downloads is null && rows.Count > 0) rows.Add(("Downloads", [Discover.ConnectTile]));
            return rows;
        }
    }

    /// <summary>Loads the rows, unless they are fresh. Reelhound's progress follows while they are shown.</summary>
    public async void Start()
    {
        if (_shell.Downloads is not null && !_timer.IsEnabled) _timer.Start();
        if (_shell.Downloads == _from && DateTime.UtcNow - _loaded < Fresh)
        {
            await LoadProgress();
            return;
        }
        if (_shell.Downloads != _from) (_downloading, _finished, _recommended, _rows, _progressSeen) = ([], [], [], [], null);
        (_from, _loaded) = (_shell.Downloads, DateTime.UtcNow);
        var turn = ++_turn;
        if (_shell.Downloads is { } d && await LoadBot(d, turn)) return;
        await LoadPlex(turn);
    }

    private void Say()
    {
        Changed?.Invoke();
    }

    /// <summary>The rows of Reelhound. False when it can't be reached, so Plex's own rows take their place.</summary>
    private async Task<bool> LoadBot(Downloads d, int turn)
    {
        var progress = LoadProgress();
        try
        {
            var home = await d.HomeAsync();
            if (turn != _turn) return true;
            (_plexServer, Problem) = (home.PlexServer, null);
            _rows = home.Rows.Where(r => r.Items.Count > 0).Select(r => (r.Title, r.Items.Select(i => i.ToItem()).ToList())).ToList();
            Say();
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            if (turn == _turn) Problem = Downloads.Why(e);
            _loaded = default; // Try again next time.
            return false;
        }
        await progress;
        try
        {
            var seeds = await Seeds();
            if (seeds.Count == 0 || turn != _turn) return true;
            var found = await d.RecommendAsync(seeds);
            if (turn != _turn) return true;
            _recommended = found.Select(i => i.ToItem()).ToList();
            Say();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { } // The other rows are still worth having.
        return true;
    }

    /// <summary>Plex's catalog online, and titles like the ones that were watched in Plex lately.</summary>
    private async Task LoadPlex(int turn)
    {
        try
        {
            var rows = await _shell.Online.RowsAsync();
            if (turn != _turn) return;
            _rows = rows.Select(r => (r.Title, r.Items.Select(i => i.ToItem()).ToList())).ToList();
            Say();
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            _loaded = default;
            return;
        }
        try
        {
            if (_shell.Server is not { } plex) return;
            var found = await _shell.Online.RecommendAsync(await plex.GetLatelyWatchedAsync(12));
            if (turn != _turn) return;
            _recommended = found.Select(i => i.ToItem()).ToList();
            Say();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
    }

    /// <summary>What was watched lately: in Plex by its TMDB number, and on Netflix by its name.</summary>
    private async Task<List<Seed>> Seeds()
    {
        var seeds = new List<Seed>();
        if (_shell.Server is { } plex)
        {
            try { seeds.AddRange((await plex.GetLatelyWatchedAsync(12)).Where(i => i.TmdbId is not null).Select(i => new Seed(i.Type == "show" ? "tv" : "movie", i.TmdbId, null))); }
            catch (Exception e) when (Errors.IsNetwork(e)) { }
        }
        seeds.AddRange(_shell.Shelf.Places.Where(p => p.App == "netflix").Take(6).Select(p => new Seed(null, null, p.Title)));
        return seeds;
    }

    private async Task LoadProgress()
    {
        if (_shell.Downloads is not { } d) return;
        try
        {
            var list = await d.ProgressAsync();
            if (_shell.Downloads != d) return;
            var (items, recent) = (list.Items, list.Recent ?? []);
            // Drawn again only when something shows a difference.
            var seen = string.Join(";", items.Concat(recent).Select(i => $"{i.Type}{i.Id}:{i.Stage}:{i.Queue}:{(int)((i.Percent ?? 0) * 100)}"));
            if (seen == _progressSeen) return;
            _progressSeen = seen;
            _downloading = items.Select(i => i.ToItem()).ToList();
            _finished = recent.Select(i => i.ToItem()).ToList();
            Say();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
    }
}

/// <summary>
/// One film or series, from Discover or from Search: what it is, what critics and people online make of it, whether it is in Plex,
/// where else it can be watched or bought, and with Reelhound connected, what can be fetched and how far that has come.
/// Plex's catalog online, JustWatch, Reelhound and Reddit's archive are asked at once, and each part shows as soon as it is known.
/// </summary>
public sealed class FoundScreen : Screen
{
    private const double Words = 1000;
    private readonly IShell _shell;
    private readonly string _type;
    private string? _plexId;
    private readonly bool _samePlex;
    private readonly Showcase _back;
    private readonly ScrollViewer _page;
    private readonly TextBlock _title, _meta = Ui.Label("", 22, Ui.Dim, maxWidth: Words).Margin(0, 8, 0, 0), _tagline = Ui.Label("", 24, Ui.Accent, maxWidth: Words).Margin(0, 10, 0, 0);
    private readonly TextBlock _scores = Ui.Label("", 24, Ui.Accent, true, Words).Margin(0, 14, 0, 0), _people = Ui.Label("", 21, Ui.Dim, maxWidth: Words).Margin(0, 14, 0, 0);
    private readonly TextBlock _summary = Ui.Label("", 23, maxWidth: Words).Margin(0, 16, 0, 0), _state = Ui.Label("", 25, Ui.Accent, true, Words).Margin(0, 26, 0, 0);
    private readonly TextBlock _note = Ui.Label("", 21, Ui.Dim, maxWidth: Words).Margin(0, 14, 0, 0), _whereNote = Ui.Label("", 21, Ui.Dim, maxWidth: Words).Margin(0, 6, 0, 12);
    private readonly TextBlock _whereHead = Heading("Where to watch"), _criticsHead = Heading("What critics say"), _talkHead = Heading("Talked about on Reddit");
    private readonly StackPanel _critics = new(), _talk = new();
    private readonly Rectangle _done = new() { Fill = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left, RadiusX = 4, RadiusY = 4 };
    private readonly Grid _bar;
    private readonly ChipRow _chips = new() { Active = true, Margin = new Thickness(0, 30, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ChipRow _where = new(true) { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    /// <summary>Its TMDB number, which is how Reelhound knows it. 0 until Plex's catalog or JustWatch has told it.</summary>
    private int _id;
    /// <summary>What Plex's catalog online says, and where it is in the Plex server of VibeCast.</summary>
    private FoundTitle? _online;
    private CatalogTitle? _catalog;
    private readonly PlexItem? _owned, _from;
    private string? _plexKey, _options = "";
    private bool? _watchlisted;
    private bool _asking, _closed, _art, _looked;
    private int _turn;

    /// <param name="catalog">The title as JustWatch knows it, from Search.</param>
    /// <param name="owned">The title in the Plex server of VibeCast, when Search found it there.</param>
    public FoundScreen(IShell shell, string type, int id, string? plexId, PlexItem? from, bool samePlex, CatalogTitle? catalog = null, PlexItem? owned = null)
    {
        (_shell, _type, _id, _plexId, _samePlex, _catalog, _owned, _from) = (shell, type, id, plexId, samePlex, catalog, owned, from);
        _plexKey = owned?.RatingKey;
        Children.Add(_back = new Showcase(shell, 0, false));
        _title = Ui.Label(from?.DisplayTitle ?? catalog?.Title ?? "", 54, bold: true, maxWidth: Words);
        _title.MaxHeight = 140;
        _summary.MaxHeight = 200;
        _summary.TextTrimming = TextTrimming.WordEllipsis;
        _bar = new Grid { Width = 560, Height = 8, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed,
            Children = { new Rectangle { Fill = Ui.PanelHigh, RadiusX = 4, RadiusY = 4 }, _done } };
        var words = Ui.Stack(_title, _tagline, _meta, _scores, _summary, _people, _state, _bar, _note, _chips, _whereHead, _whereNote, _where, _criticsHead, _critics, _talkHead, _talk)
            .Margin(70, 62, 0, 120);
        (words.HorizontalAlignment, words.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        _page = new ScrollViewer { Content = words, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        Children.Add(_page);
        foreach (var e in new UIElement[] { _tagline, _scores, _people, _whereHead, _whereNote, _criticsHead, _talkHead }) e.Visibility = Visibility.Collapsed;
        _timer.Tick += (_, _) => { if (IsVisible && !_asking) Load(); };
        if (from is not null) Loaded += (_, _) => { if (!_art) { _art = from.Art is not null; _back.Show(from, null); } };
        if (from?.Found is { PlexId: not null } f) Paint(f); // What the row knew already, at once.
        else if (catalog is not null) Paint(FromCatalog(catalog));
        if (catalog is not null) ShowWhere();
    }

    private static TextBlock Heading(string text) => Ui.Label(text, 28, Ui.Accent, true).Margin(0, 36, 0, 0);

    private static FoundTitle FromCatalog(CatalogTitle c) => new()
    {
        Type = c.Type == "show" ? "tv" : "movie", Id = c.TmdbId ?? 0, Title = c.Title, Year = c.Year?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
        Overview = c.Description, PosterUrl = c.Poster, BackdropUrl = c.Backdrop, Rating = c.Imdb ?? 0, RatingImage = c.Imdb is null ? null : "imdb://image.rating",
        Genres = c.Genres.Take(3).ToList(), Minutes = c.Type == "movie" ? c.Minutes : 0, Seasons = c.Seasons,
    };

    private string TitleName => _online?.Title ?? _catalog?.Title ?? _from?.Title ?? _title.Text;
    private int? Year => int.TryParse(_online?.Year ?? _from?.Year?.ToString(), out var y) ? y : _catalog?.Year;

    public override void OnShown() => Load();

    public override void Close()
    {
        _closed = true;
        _timer.Stop();
    }

    private async void Load()
    {
        var turn = ++_turn;
        if (!_looked)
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
        if ((t ?? _online ?? (_catalog is { } c ? FromCatalog(c) : null)) is { } shown) Paint(shown, t?.Options);
        else if (_note.Text.Length == 0) _note.Text = "Can't reach Plex's catalog online. Check the internet connection.";
    }

    /// <summary>Asks everyone at once: Plex's catalog about the title, this Plex server whether it has it, the watchlist, JustWatch where it is,
    /// and Reddit what people say. The page fills in as the answers come.</summary>
    private async Task LookUp()
    {
        var series = _type == "tv";
        if (_plexId is null) _plexId = await Quietly(() => _shell.Online.FindAsync(TitleName, Year, series));
        var title = _plexId is { } known ? Quietly(() => _shell.Online.TitleAsync(known)) : Task.FromResult<FoundTitle?>(null);
        if (TitleName.Length == 0) _online = await title; // Opened by its number alone: JustWatch and Reddit need its name.
        var where = _catalog is null ? FindWhere() : Task.CompletedTask;
        var talk = Talk();
        if (_plexId is not { } id)
        {
            await where;
            return;
        }
        var owned = _plexKey is not null ? Task.FromResult<string?>(_plexKey) : Quietly(async () => _shell.Server is { } s ? (await s.FindByGuidAsync($"plex://{(series ? "show" : "movie")}/{id}")).FirstOrDefault()?.RatingKey : null);
        var listed = Quietly<bool?>(async () => await _shell.Online.OnWatchlistAsync(id));
        var details = Details(id);
        _online = await title;
        _plexKey = await owned;
        _watchlisted = await listed;
        if (_online is { Id: > 0 } o && _id == 0) _id = o.Id;
        if (_online is not null && _plexKey is not null) _online.State = "available";
        await details;
    }

    private async Task Details(string id)
    {
        if (await Quietly(() => _shell.Online.DetailsAsync(id)) is not { } d || _closed) return;
        if (_id == 0 && d.Tmdb is { } tmdb) _id = tmdb;
        _scores.Text = string.Join("     ", d.Scores.Select(s => $"{s.Source} {s.Value}"));
        _scores.Visibility = _scores.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _people.Text = string.Join("\n", new[]
        {
            d.Directors.Count > 0 ? $"Directed by {string.Join(" and ", d.Directors)}" : "",
            d.Cast.Count > 0 ? $"With {string.Join(", ", d.Cast)}" : "",
            d.ForParents is { } p ? $"For parents: {p}{(d.AgeFrom is { } a ? $" Age {a}+." : "")}" : "",
        }.Where(s => s.Length > 0));
        _people.Visibility = _people.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _critics.Children.Clear();
        foreach (var r in d.Reviews.Take(4))
        {
            var line = Ui.Label("", 22, maxWidth: Words).Margin(0, 14, 0, 0);
            if (r.Fresh is { } fresh) line.Inlines.Add(new System.Windows.Documents.Run(fresh ? "Fresh   " : "Rotten   ") { Foreground = fresh ? Ui.Accent : Ui.Dim, FontWeight = FontWeights.SemiBold });
            line.Inlines.Add(new System.Windows.Documents.Run($"“{r.Text}”"));
            line.Inlines.Add(new System.Windows.Documents.Run($"   {string.Join(", ", new[] { r.Author, r.Source }.Where(s => s.Length > 0))}") { Foreground = Ui.Dim, FontSize = 20 });
            _critics.Children.Add(line);
        }
        _criticsHead.Visibility = _critics.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>JustWatch knows where it is on, and what it costs to buy or rent.</summary>
    private async Task FindWhere()
    {
        var found = await Quietly(() => _shell.Catalog.SearchAsync(TitleName));
        if (_closed || found is null) return;
        _catalog = Catalog.Same(found, _type, TitleName, Year, _id > 0 ? _id : null);
        if (_id == 0 && _catalog?.TmdbId is { } tmdb) _id = tmdb;
        ShowWhere();
        if (_painted is { } shown) Paint(shown.Title, shown.Fetchable); // Now with its trailer.
    }

    private void ShowWhere()
    {
        var index = _where.Index;
        _where.Clear();
        var platforms = _catalog?.Platforms ?? [];
        foreach (var p in platforms) Offer(p.Service == "Plex" && p.Costs ? "Plex Store" : p.Service, p.Detail, () => Open(p.Url));
        _where.Focus(index);
        var country = new System.Globalization.RegionInfo(_shell.Catalog.Country).EnglishName;
        _whereNote.Text = _catalog is null ? "" : platforms.Count == 0 ? $"It isn't on any service in {country} right now."
            : platforms.Any(p => p.Costs) ? $"Prices are for {country}, from JustWatch. Something you bought already may still show a price." : "";
        _whereHead.Visibility = _catalog is null ? Visibility.Collapsed : Visibility.Visible;
        _whereNote.Visibility = _whereNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Offer(string service, string detail, Action act)
    {
        var chip = _where.Add(service, act, 24);
        chip.HorizontalAlignment = HorizontalAlignment.Left;
        chip.MinWidth = 620;
        var text = (TextBlock)chip.Child;
        text.Inlines.Clear();
        text.Inlines.Add(new System.Windows.Documents.Run(service));
        text.Inlines.Add(new System.Windows.Documents.Run("     " + detail) { FontWeight = FontWeights.Normal, FontSize = 22 });
    }

    private void Open(string url)
    {
        if (_shell.OpenOffer(url, TitleName) is { } said) { _whereNote.Text = said; _whereNote.Visibility = Visibility.Visible; }
    }

    /// <summary>Reddit's threads about it. Slow at times, so it comes last and never holds up the rest.</summary>
    private async Task Talk()
    {
        var threads = await Quietly(() => _shell.Talk.ThreadsAsync(TitleName, Year?.ToString(System.Globalization.CultureInfo.InvariantCulture), _type == "tv"));
        if (_closed || threads is null) return;
        _talk.Children.Clear();
        foreach (var t in threads)
        {
            var line = Ui.Label("", 22, maxWidth: Words).Margin(0, 14, 0, 0);
            line.Inlines.Add(new System.Windows.Documents.Run(t.Title));
            line.Inlines.Add(new System.Windows.Documents.Run($"   {t.Place} · {Count(t.Points)} points · {Count(t.Comments)} comments · {t.When:MMM yyyy}") { Foreground = Ui.Dim, FontSize = 20 });
            _talk.Children.Add(line);
        }
        _talkHead.Visibility = _talk.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string Count(int n) => n >= 1000 ? $"{n / 1000.0:0.#}k" : n.ToString(System.Globalization.CultureInfo.CurrentCulture);

    private static async Task<T?> Quietly<T>(Func<Task<T>> ask)
    {
        try { return await ask(); }
        catch (Exception e) when (Errors.IsNetwork(e) || e is System.Text.Json.JsonException) { return default; }
    }

    private (FoundTitle Title, List<DownloadOption>? Fetchable)? _painted;

    private void Paint(FoundTitle t, List<DownloadOption>? fetchable = null)
    {
        _painted = (t, fetchable);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _title.Text = t.Title;
        _title.FontSize = t.Title.Length > 28 ? 42 : 54;
        _meta.Text = string.Join("   ·   ", new[]
        {
            t.Year, t.Minutes > 0 ? Ui.Duration(t.Minutes * 60_000L) : t.Seasons > 0 ? $"{t.Seasons} season{(t.Seasons == 1 ? "" : "s")}" : "",
            string.Join(", ", t.Genres), _scores.Text.Length > 0 ? "" : t.ToItem().Ratings.FirstOrDefault() ?? "",
        }.Where(s => s.Length > 0));
        _tagline.Text = t.Tagline ?? "";
        _tagline.Visibility = string.IsNullOrEmpty(t.Tagline) ? Visibility.Collapsed : Visibility.Visible;
        if (t.Overview.Length > 0 || _summary.Text.Length == 0) _summary.Text = t.Overview.Length > 0 ? t.Overview : _online?.Overview ?? _catalog?.Description ?? "";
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

        var options = t.Options ?? fetchable ?? [];
        // Built again only when the choice changed, so the focus stays where it was.
        var trailer = _catalog?.Trailer;
        var key = string.Join("|", options.Select(o => o.Id)) + plexKey + _watchlisted + trailer?.Id;
        if (key != _options)
        {
            _options = key;
            var index = _chips.Index;
            _chips.Clear();
            if (plexKey is not null) _chips.Add(t.Type == "tv" ? "Open in Plex" : "Watch in Plex", () => OpenInPlex(t, plexKey), 22);
            if (trailer is { } clip) _chips.Add("Trailer", () => _shell.Watch(new WebPlace("youtube", clip.Id, $"{t.Title}: {clip.Name}", "", null, 0, 0, 0)), 22);
            foreach (var o in options) _chips.Add(o.Label, () => Act(o), 22);
            if (_plexId is not null && _watchlisted is { } on) _chips.Add(on ? "Remove from watchlist" : "Add to watchlist", Watchlist, 22);
            _chips.Focus(index);
            _chips.Visibility = _chips.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_chips.Children.Count == 0 && _group == 0 && _where.Children.Count > 0) Into(1);
        }
        if (!_asking)
            _note.Text = options.Count > 0 ? "" : _shell.Downloads is null ? plexKey is null ? $"Connect {Downloads.Name} under Settings > Apps to download it." : ""
                : _id == 0 ? "" : t.State == "available" ? "Nothing better to fetch right now." : _note.Text;
        // With Reelhound, follows a download closely, and anything else now and then. Plex's catalog is only asked once.
        if (_shell.Downloads is null || t.Options is null) return;
        _timer.Interval = TimeSpan.FromSeconds(t.Progress is not null || t.State == "requested" ? 5 : 30);
        _timer.Start();
    }

    private void OpenInPlex(FoundTitle t, string key)
    {
        if (_owned is not null) VibeCast.Details.Open(_shell, _owned);
        else if (t.Type == "tv") _shell.Open(new ShowScreen(_shell, key, t.Title, null));
        else VibeCast.Details.Open(_shell, new PlexItem { RatingKey = key, Key = $"/library/metadata/{key}", Type = "movie", Title = t.Title });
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

    // ---- Remote: the buttons, then the places to watch it, then the page scrolls on through what critics and people say ----

    private int _group;

    private void Into(int group)
    {
        _group = group;
        _chips.Active = group == 0;
        _where.Active = group == 1;
        if (group == 0) _page.ScrollToTop();
    }

    public override (Rect Area, ImageSource? Image)? Picture => null;

    public override bool OnNav(Nav key)
    {
        var row = _group == 0 ? _chips : _where;
        if (_page.VerticalOffset > Reach() + 1 && key == Nav.Up) { _page.ScrollToVerticalOffset(Math.Max(Reach(), _page.VerticalOffset - 320)); return true; }
        if (row.OnNav(key)) return true;
        switch (key)
        {
            case Nav.Down when _group == 0 && _where.Children.Count > 0: Into(1); Sounds.Play(Cue.Move); return true;
            case Nav.Up when _group == 1 && _chips.Children.Count > 0: Into(0); Sounds.Play(Cue.Move); return true;
            case Nav.Up when _group == 1: _page.ScrollToTop(); return true;
            case Nav.Down: _page.ScrollToVerticalOffset(_page.VerticalOffset + 320); return true;
            default: return key is Nav.Up or Nav.Left or Nav.Right;
        }
    }

    /// <summary>How far down the page the focused button is in view: scrolling further only reads on.</summary>
    private double Reach()
    {
        var row = _group == 0 ? _chips : _where;
        if (row.Children.Count == 0 || row.Index >= row.Children.Count || _page.Content is not UIElement content) return 0;
        var chip = (FrameworkElement)row.Children[row.Index];
        var bottom = chip.TransformToAncestor(content).Transform(new Point(0, chip.ActualHeight)).Y;
        return Math.Max(0, bottom + 40 - _page.ViewportHeight);
    }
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
    private readonly ChipRow _end = new() { Active = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 34, 0, 0) };
    private readonly PinScreen _code;
    private readonly List<Downloads> _found = [];
    private readonly HashSet<string> _tried = [];
    private readonly CancellationTokenSource _stop = new();
    private Task _search = Task.CompletedTask;
    private bool _closed, _wide;

    /// <summary>True while it waits for the code, and has found a Reelhound to give it to.</summary>
    internal bool AsksCode => !_closed && _search.IsCompleted && _found.Count > 0;
    /// <summary>The digits that end the code for the Reelhound that was found first.</summary>
    internal string? Check => _found.Select(d => Downloads.CheckDigits(d.Pin)).FirstOrDefault();

    public PairScreen(IShell shell, string? address = null)
    {
        _shell = shell;
        (_looking.HorizontalAlignment, _looking.VerticalAlignment, _looking.TextAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Bottom, TextAlignment.Center);
        _code = new PinScreen("Code from Discord", Pair, 12, "In Discord, type /pair and enter the 12 digits it shows. It takes an administrator of the server.");
        Children.Add(_code);
        Children.Add(_looking);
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

    private async Task<string?> Pair(string code)
    {
        await _search;
        if (Pick(code) is null) await SearchWider();
        if (_closed) return null;
        if (Pick(code) is not { } bot)
        {
            // Look everywhere again for the next try: it may have just started, or been let in from outside.
            _wide = false;
            _tried.Clear();
            _search = Search();
            return _found.Count > 0
                ? $"None of the {Downloads.Name}s found here gave that code. Check the digits, or type /pair again."
                : $"{Downloads.Name} didn't answer from here. Away from home, its owner needs to let it answer outside the home (API_ACCESS=anywhere).";
        }
        try
        {
            if (await bot.PairAsync(code, $"VibeCast on {Environment.MachineName}") is not { } token) return "That code is wrong or too old. Type /pair again for a new one.";
            if (_closed) return null;
            _found.Remove(bot);
            _shell.UseDownloads(bot, token);
            Children.Clear();
            var done = Ui.Stack(Ui.Label("Connected", 46, bold: true), Ui.Label("The home page can download films and series now, and shows what is downloading.", 26, Ui.Dim).Margin(0, 12, 0, 0), _end);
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

    public override bool OnText(string text) => _code.OnText(text);

    public override bool OnNav(Nav key)
    {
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
