using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// One film or series, from Discover or from Search: what it is, what critics and people online make of it, whether it is in Plex,
/// where else it can be watched or bought, and with a plugin that downloads, what can be fetched and how far that has come.
/// Plex's catalog online, JustWatch, the plugin and Reddit's archive are asked at once, and each part glides into its place as soon as it is
/// known. The page has the colours of the title's own artwork, see <see cref="TitleBackdrop"/>.
/// </summary>
public sealed class FoundScreen : Screen
{
    private const double Words = 1000, Side = 70, PosterWide = 392;
    private static readonly TimeSpan IdleAfter = TimeSpan.FromMinutes(1);
    private readonly IShell _shell;
    private readonly string _type;
    private string? _plexId;
    private readonly bool _samePlex;

    private readonly TitleColours _colours = new();
    private readonly TitleBackdrop _back;
    private readonly GlideColumn _page = new(50, 90);
    private readonly Lettering _title = new(Words, 128, 62);
    private readonly TextBlock _tagline, _meta, _summary, _people, _state, _copies, _note, _whereNote;
    private readonly StackPanel _scores = new() { Orientation = Orientation.Horizontal };
    private readonly Grid _stateLine = new();
    private readonly FrameworkElement _whereHead, _criticsHead, _talkHead;
    private readonly Middlemost _critics = new(), _talk = new();
    private readonly Rectangle _done = new() { HorizontalAlignment = HorizontalAlignment.Left, RadiusX = 4, RadiusY = 4 };
    private readonly Grid _bar, _buttonBox, _whereBox;
    private readonly GlideRow _buttons = new(16, 0), _where = new(24, 5);
    private readonly Border _poster;
    private readonly bool _postered;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) }, _idle = new() { Interval = IdleAfter };

    /// <summary>Its TMDB number, which is how the plugin that downloads knows it. 0 until Plex's catalog or JustWatch has told it.</summary>
    private int _id;
    /// <summary>What Plex's catalog online says, and where it is in the Plex server of VibeCast.</summary>
    private FoundTitle? _online;
    private CatalogTitle? _catalog;
    private TitleDetails? _details;
    private readonly PlexItem? _owned, _from;
    private string? _plexKey, _artShown, _posterShown, _scored;
    private bool? _watchlisted;
    private bool _asking, _closed, _looked;
    private int _turn;
    private TitlePalette _palette = TitlePalette.Plain;
    private TitleMood _mood;

    /// <param name="catalog">The title as JustWatch knows it, from Search.</param>
    /// <param name="owned">The title in the Plex server of VibeCast, when Search found it there.</param>
    public FoundScreen(IShell shell, string type, int id, string? plexId, PlexItem? from, bool samePlex, CatalogTitle? catalog = null, PlexItem? owned = null)
    {
        (_shell, _type, _id, _plexId, _samePlex, _catalog, _owned, _from) = (shell, type, id, plexId, samePlex, catalog, owned, from);
        _plexKey = owned?.RatingKey ?? (from is { Found: null, Type: "movie" or "show", RatingKey: { Length: > 0 } key } && key.All(char.IsAsciiDigit) ? key : null); // From a page of this Plex server.
        var theme = TitleTheme.Of(shell.Settings.TitleTheme).Id;
        _postered = theme == "poster";
        Children.Add(_back = new TitleBackdrop(_colours, theme));

        TextBlock Line(double size, Brush colour, bool bold = false, double wide = Words)
        {
            var t = Ui.Label("", size, colour, bold, wide);
            TextOptions.SetTextHintingMode(t, TextHintingMode.Animated); // Else each line snaps from one row of pixels to the next while the page glides.
            return t;
        }
        FrameworkElement Heading(string icon, string text)
        {
            var words = Line(27, Ui.Text, true);
            (words.Text, words.VerticalAlignment) = (text, VerticalAlignment.Center);
            return new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed, Children = { MenuIcons.Draw(icon, 29, _colours.Accent, 2.2).Margin(0, 3, 13, 0), words } };
        }

        (_tagline, _meta, _summary, _people) = (Line(25, _colours.Accent), Line(22, Showcase.Soft), Line(23, Ui.Text), Line(20, Showcase.Soft));
        (_state, _copies, _note, _whereNote) = (Line(23, Ui.Text, true), Line(21, Ui.Text), Line(20, Showcase.Soft), Line(18, Ui.Dim));
        _tagline.FontStyle = FontStyles.Italic;
        (_summary.MaxHeight, _summary.TextTrimming, _summary.LineHeight) = (128, TextTrimming.WordEllipsis, 32);
        _state.VerticalAlignment = VerticalAlignment.Center;
        _done.Fill = _colours.Accent;
        _bar = new Grid { Width = 560, Height = 8, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed, Children = { new Rectangle { Fill = Showcase.Glassy, RadiusX = 4, RadiusY = 4 }, _done } };
        _buttonBox = new Grid { Children = { _buttons }, Visibility = Visibility.Collapsed };
        _whereBox = new Grid { Children = { _where }, Visibility = Visibility.Collapsed };
        (_whereHead, _criticsHead, _talkHead) = (Heading(MenuIcons.Screen, "Where to watch"), Heading(Quote, "Critic reviews"), Heading(Talking, "Reddit discussions"));
        (_buttons.Light, _where.Light) = (_colours.Light, _colours.Light);

        foreach (var (what, gap) in new (FrameworkElement, double)[]
        {
            (_title, 0), (_tagline, 14), (_meta, 12), (_scores, 18), (_summary, 18), (_people, 14), (_stateLine, 22), (_copies, 10), (_bar, 14), (_buttonBox, 22), (_note, 12),
            (_whereHead, 34), (_whereBox, 18), (_whereNote, 16), (_criticsHead, 44), (_critics, 18), (_talkHead, 40), (_talk, 18),
        })
        {
            what.Margin = new Thickness(Side, 0, Side, 0);
            _page.Add(what, gap);
        }
        foreach (var e in new UIElement[] { _tagline, _meta, _scores, _summary, _people, _copies, _note, _whereNote, _stateLine, _critics, _talk }) e.Visibility = Visibility.Collapsed;

        _poster = new Border
        {
            Width = PosterWide, Height = PosterWide * 1.5, CornerRadius = new CornerRadius(20), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 56, 130, 0), Opacity = 0, IsHitTestVisible = false, RenderTransform = _posterMove,
        };
        Children.Add(_poster);
        // Without limits to its height, or WPF would cut off what is further down.
        Children.Add(new Endless { Background = Brushes.Transparent, Children = { _page } });

        _page.Scrolled += y => { _back.Scrolled(y); _posterMove.Y = -y; };
        SizeChanged += (_, _) => { _page.View = ActualHeight; Fit(); };
        foreach (var row in new[] { _buttons, _where }) row.Pointed += () => Into(row == _buttons ? 0 : 1, false);
        PreviewMouseWheel += (_, e) => { e.Handled = true; Awake(); _page.ScrollTo(_page.ScrollGoal - e.Delta * 1.5); };
        PreviewMouseMove += (_, _) => { if (!Pointer.Hidden) Awake(); };
        _timer.Tick += (_, _) => { if (IsVisible && !_asking) Load(); };
        _idle.Tick += (_, _) => { _idle.Stop(); _back.Rest(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) Awake(); else { _idle.Stop(); _back.Stop(); } };
        Loaded += (_, _) => Fit();

        _title.Show(shell, from?.DisplayTitle ?? catalog?.Title ?? "", null);
        if (from is not null) _ = Artwork(from);
        if (from?.Found is { PlexId: not null } f) Paint(f); // What the row knew already, at once.
        else if (catalog is not null) Paint(FromCatalog(catalog));
        ShowWhere();
        Into(0, false);
    }

    private const string Quote = "M4 5H20V16H12L7 20.5V16H4ZM8.500 9.500H15.500M8.500 12.500H13", Talking = "M3 4.500H16V13H9L5.500 16V13H3ZM9 16.500H15L18.500 19.500V16.500H21V8.500H19";
    private readonly TranslateTransform _posterMove = new();

    /// <summary>Gives what is in it all the height it wants.</summary>
    private sealed class Endless : Panel
    {
        protected override Size MeasureOverride(Size room)
        {
            foreach (UIElement c in InternalChildren) c.Measure(new(room.Width, double.PositiveInfinity));
            return new();
        }
        protected override Size ArrangeOverride(Size size)
        {
            foreach (UIElement c in InternalChildren) c.Arrange(new(0, 0, size.Width, Math.Max(size.Height, c.DesiredSize.Height)));
            return size;
        }
    }

    /// <summary>Cards in two columns.</summary>
    private sealed class Middlemost : System.Windows.Controls.Primitives.UniformGrid
    {
        public Middlemost() => (Columns, Margin) = (2, default);
    }

    /// <summary>A narrow screen has less room for words.</summary>
    private void Fit()
    {
        if (ActualWidth <= 0) return;
        var wide = Math.Min(Words, ActualWidth - 2 * Side - (_poster.Child is null && !_postered ? 0 : PosterWide + 130));
        foreach (var t in new[] { _tagline, _meta, _summary, _people, _copies, _note, _whereNote }) t.MaxWidth = Math.Max(500, wide);
    }

    /// <summary>What this Plex server knows, for when nothing else can be reached: its copies can still be described.</summary>
    private static FoundTitle FromPlex(PlexItem i) => new()
    {
        Type = i.Type == "show" ? "tv" : "movie", Id = i.TmdbId ?? 0, Title = i.Title, Year = i.Year?.ToString() ?? "", Overview = i.Summary ?? "", Genres = [.. i.Genres.Take(3)], PlexKey = i.RatingKey,
        State = "available", Minutes = i.Type == "movie" ? (int)(i.Duration / 60_000) : 0,
    };

    private static FoundTitle FromCatalog(CatalogTitle c) => new()
    {
        Type = c.Type == "show" ? "tv" : "movie", Id = c.TmdbId ?? 0, Title = c.Title, Year = c.Year?.ToString(CultureInfo.InvariantCulture) ?? "",
        Overview = c.Description, PosterUrl = c.Poster, BackdropUrl = c.Backdrop, Rating = c.Imdb ?? 0, RatingImage = c.Imdb is null ? null : "imdb://image.rating",
        Genres = c.Genres.Take(3).ToList(), Minutes = c.Type == "movie" ? c.Minutes : 0, Seasons = c.Seasons,
    };

    /// <summary>What the page is about, for those who are asked about it.</summary>
    internal (string Name, string? Text) Shown => (TitleName, _online?.Overview is { Length: > 0 } o ? o : _catalog?.Description ?? _from?.Summary);
    private string TitleName => _online?.Title ?? _catalog?.Title ?? _from?.Title ?? _painted?.Title.Title ?? "";
    private int? Year => int.TryParse(_online?.Year ?? _from?.Year?.ToString(), out var y) ? y : _catalog?.Year;

    public override void OnShown()
    {
        (_said, _copiesAt) = (null, default);
        _scored = null; // Which ratings show may have been changed since.
        Load();
    }

    public override void Close()
    {
        _closed = true;
        _timer.Stop();
        _idle.Stop();
        _back.Stop();
    }

    /// <summary>Somebody is there, so the artwork moves.</summary>
    private void Awake()
    {
        if (!IsVisible) return;
        _idle.Stop();
        _idle.Start();
        _back.Move(_mood, _palette);
    }

    // ---- Artwork and colours ----

    /// <summary>The artwork of a title, and the colours of the page from it. Its poster stands beside the words when it has no wide picture.</summary>
    private async Task Artwork(PlexItem item)
    {
        var art = item.Art is { Length: > 0 } a && a != item.Thumb ? a : null;
        if (art is not null && _artShown != art)
        {
            var before = _artShown;
            _artShown = art;
            // Plex makes a sharper one of the same picture for the whole screen. What the row had loaded shows until then.
            var large = art.Replace("width=1280&height=720", "width=1920&height=1080", StringComparison.Ordinal);
            var (from, key) = ImageLoader.For(item, large, 1920, 1080, _shell.Images);
            if (from.TryGet(key) is { } there) Take(there);
            else
            {
                if (large != art && from.TryGet(art) is { } small) Take(small);
                var loaded = await from.LoadAsync(key, 1920, CancellationToken.None);
                if (_closed || _artShown != art) return;
                if (loaded is not null) Take(loaded);
                else if (before is null) (_artShown, art) = (null, null);
            }
        }
        if (item.Thumb is not { Length: > 0 } poster || _posterShown == poster || _artShown is not null && !_postered) { if (_artShown is not null && !_postered) HidePoster(); return; }
        _posterShown = poster;
        var (web, which) = ImageLoader.For(item, poster, 600, 900, _shell.Images);
        var picture = web.TryGet(which) ?? await web.LoadAsync(which, 600, CancellationToken.None);
        if (_closed || _posterShown != poster || picture is null || _artShown is not null && !_postered) return;
        _poster.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
        Ui.Animate(_poster, OpacityProperty, 1, 420);
        if (_artShown is null) await Colour(poster, picture);

        async void Take(BitmapSource picture)
        {
            _back.Show(picture);
            await Colour(art!, picture);
        }
    }

    private void HidePoster()
    {
        if (_posterShown is null) return;
        _posterShown = null;
        Ui.Animate(_poster, OpacityProperty, 0, 300);
    }

    private async Task Colour(string key, BitmapSource picture)
    {
        if (!_back.Themed) return;
        var known = await TitleColours.Of(key, picture);
        if (_closed) return;
        _palette = known;
        _colours.Take(known, IsLoaded ? 600 : 0);
        Awake();
    }

    // ---- What is known about it ----

    private async void Load()
    {
        var turn = ++_turn;
        if (_details is not null) ShowScores();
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
            catch (Exception e) when (Errors.IsNetwork(e)) { if (turn == _turn && !_closed) Say(_note, d.Why(e)); }
            if (turn != _turn || _closed) return;
        }
        // Plex's catalog says more about the title itself, and the plugin what can be fetched.
        if (t is not null && _online is { } o)
        {
            (o.Options, o.Progress, o.PlexKey) = (t.Options, t.Progress, t.PlexKey);
            if (_plexKey is null || t.State == "partial") o.State = t.State;
            t = o;
        }
        if ((t ?? _online ?? (_catalog is { } c ? FromCatalog(c) : _plexKey is not null && (_owned ?? _from) is { } own ? FromPlex(own) : null)) is { } shown) Paint(shown, t?.Options);
        else if (_note.Text.Length == 0) Say(_note, "Can't reach Plex's catalog online. Check the internet connection.");
    }

    /// <summary>Asks everyone at once: Plex's catalog about the title, this Plex server whether it has it, the watchlist, JustWatch where it is,
    /// and Reddit what people say. The page fills in as the answers come.</summary>
    private async Task LookUp()
    {
#if DEBUG
        if (MadeUp.On && _shell.Settings.ProtectedToken is null) { MadeUpDetails(); await FindWhere(); return; }
#endif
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

#if DEBUG
    /// <summary>For looking at the page without anybody's sign-in.</summary>
    private void MadeUpDetails()
    {
        _watchlisted = false;
        _plexId = "made-up";
        Show(new TitleDetails
        {
            Scores = [new("IMDb", "8.1"), new("Rotten Tomatoes", "92%"), new("Audience", "88%"), new("TMDB", "7.8")], Directors = ["Ada Example"], Cast = ["Robin Sample", "Kim Placeholder", "Alex Stand-in", "Sam Nobody"],
            ForParents = "Made-up line for parents about what to expect.", AgeFrom = 12,
            Reviews = [new("A made-up review that is as long as real ones usually are, so that it shows how two or three lines of text look on this card.", "Pat Critic", "The Example Times", true),
                new("Another made-up review, a shorter one.", "Lee Writer", "Sample Weekly", false), new("This one fills the row below, also with invented words and nothing else.", "Jo Reader", "Placeholder Post", true),
                new("The last invented review of the four.", "Max Viewer", "Daily Stand-in", true)],
        });
        ShowTalk([new("Official Discussion - An invented thread", "r/movies", 12400, 5300, DateTimeOffset.UtcNow.AddMonths(-4)), new("What an invented ending", "r/movies", 3100, 840, DateTimeOffset.UtcNow.AddMonths(-3))]);
    }
#endif

    private static void Say(TextBlock line, string words)
    {
        if (line.Text != words) line.Text = words;
        line.Visibility = words.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task Details(string id)
    {
        if (await Quietly(() => _shell.Online.DetailsAsync(id)) is { } d && !_closed) Show(d);
    }

    private void Show(TitleDetails d)
    {
        _details = d;
        if (_id == 0 && d.Tmdb is { } tmdb) _id = tmdb;
        ShowScores();
        Say(_people, string.Join("\n", new[]
        {
            d.Directors.Count > 0 ? $"Directed by {string.Join(" and ", d.Directors)}" : "",
            d.Cast.Count > 0 ? $"With {string.Join(", ", d.Cast)}" : "",
            d.ForParents is { } p ? $"For parents: {p}{(d.AgeFrom is { } a ? $" Age {a}+." : "")}" : "",
        }.Where(s => s.Length > 0)));
        _critics.Children.Clear();
        foreach (var r in d.Reviews.Take(4))
        {
            var fresh = r.Fresh is { } f ? (f ? (MenuIcons.Check, "Fresh", Good) : (Cross, "Rotten", Bad)) : (Quote, "", Showcase.Soft);
            _critics.Children.Add(Card(fresh.Item1, fresh.Item3, $"“{r.Text}”", string.Join("   ·   ", new[] { fresh.Item2, r.Author, r.Source }.Where(s => s.Length > 0))));
        }
        _criticsHead.Visibility = _critics.Visibility = _critics.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private const string Cross = "M6 6L18 18M18 6L6 18";
    private static readonly Brush Good = Fill(0xFF7BD88F), Bad = Fill(0xFFFF8A80), Panel = Fill(0x1EFFFFFF);
    private static Brush Fill(uint argb)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return b;
    }

    /// <summary>What somebody said, on a card.</summary>
    private static Border Card(string icon, Brush colour, string words, string under)
    {
        TextBlock Text(string text, double size, Brush ink)
        {
            var t = Ui.Label(text, size, ink);
            TextOptions.SetTextHintingMode(t, TextHintingMode.Animated);
            return t;
        }
        var all = new DockPanel { Margin = new Thickness(24, 18, 26, 20) };
        var sign = MenuIcons.Draw(icon, 26, colour, 2.6);
        (sign.VerticalAlignment, sign.Margin) = (VerticalAlignment.Top, new Thickness(0, 4, 18, 0));
        all.Children.Add(sign);
        all.Children.Add(Ui.Stack(Text(words, 21, Ui.Text), Text(under, 18, Ui.Dim).Margin(0, 9, 0, 0)));
        return new Border { Background = Panel, CornerRadius = new CornerRadius(18), Margin = new Thickness(0, 0, 20, 20), Child = all };
    }

    /// <summary>The ratings that somebody chose to see, each from whom and how good.</summary>
    private void ShowScores()
    {
        // Until Plex's catalog has answered, the one that came with the title.
        var scores = _shell.Settings.Shown(_details?.Scores ?? (_catalog?.Imdb is { } imdb ? [new Score("IMDb", imdb.ToString("0.0", CultureInfo.CurrentCulture))] : []));
        var key = string.Join("|", scores.Select(s => s.Source + s.Value));
        if (key == _scored) return;
        _scored = key;
        _scores.Children.Clear();
        foreach (var s in scores) _scores.Children.Add(RatingMarks.Plate(s, 25, named: true).Margin(0, 0, 12, 0));
        _scores.Visibility = scores.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>JustWatch knows where it is on, and what it costs to buy or rent.</summary>
    private async Task FindWhere()
    {
        if (_catalog is not null) return;
        var found = await Quietly(() => _shell.Catalog.SearchAsync(TitleName));
        if (_closed || found is null) return;
        _catalog = Catalog.Same(found, _type, TitleName, Year, _id > 0 ? _id : null);
        if (_id == 0 && _catalog?.TmdbId is { } tmdb) _id = tmdb;
        ShowWhere();
        if (_details is null) ShowScores();
        if (_painted is { } shown) Paint(shown.Title, shown.Fetchable); // Now with its trailer.
    }

    /// <summary>The places to watch it: the person's own Plex first, then every service.</summary>
    private void ShowWhere()
    {
        var platforms = _catalog?.Platforms ?? [];
        var cards = new List<GlideItem>();
        if (_ownKey is { } own) cards.Add(new ServiceCard("own", "plex", "Your Plex", null, [(MenuIcons.Check, "In your library")], "", () => { if (_painted is { } p) OpenInPlex(p.Title, own); }));
        foreach (var p in platforms)
        {
            var service = ServiceName.Of(p.Service);
            var name = p.Service == "Plex" && p.Costs ? "Plex Store" : service.Name;
            var ways = p.Ways.Select(w => w.Kind switch
            {
                "subscription" => (MenuIcons.Check, "Included"), "free" => (Gift, "Free"), "ads" => (Gift, "Free with ads"), "rent" => (MenuIcons.Clock, $"Rent {w.Price}"), _ => (Bag, p.Ways.Count > 2 ? w.Price! : $"Buy {w.Price}"),
            }).ToList();
            cards.Add(new ServiceCard($"{p.ServiceId}|{p.Detail}", service.Id, name, service.Within, ways, p.Quality, () => Open(p.Url, p.Service)));
        }
        _where.Set(cards);
        var country = new RegionInfo(_shell.Catalog.Country).EnglishName;
        Say(_whereNote, _catalog is null ? "" : platforms.Count == 0 ? $"Not available on any service in {country} right now."
            : platforms.Any(p => p.Costs) ? $"Prices are for {country}, from JustWatch. Titles you already own may still show a price." : "");
        _whereBox.Visibility = cards.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _whereHead.Visibility = _catalog is null && cards.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private const string Gift = "M4 11H20V20H4ZM3 7H21V11H3ZM12 7V20M12 7C9 7 7 6 7.500 4.300C8.200 2.500 11 3.500 12 7C13 3.500 15.800 2.500 16.500 4.300C17 6 15 7 12 7", Bag = "M5 8H19L20 20.500H4ZM8.500 10.500V7A3.500 3.500 0 0 1 15.500 7V10.500";
    private string? _ownKey;

    private void Open(string url, string service)
    {
        if (_shell.OpenOffer(url, TitleName, service) is { } said) Say(_whereNote, said);
    }

    /// <summary>Reddit's threads about it. Slow at times, so it comes last and never holds up the rest.</summary>
    private async Task Talk()
    {
        var threads = await Quietly(() => _shell.Talk.ThreadsAsync(TitleName, Year?.ToString(CultureInfo.InvariantCulture), _type == "tv"));
        if (!_closed && threads is not null) ShowTalk(threads);
    }

    private void ShowTalk(List<TalkThread> threads)
    {
        _talk.Children.Clear();
        foreach (var t in threads) _talk.Children.Add(Card(Talking, Showcase.Soft, t.Title, $"{t.Place}   ·   {Count(t.Points)} points   ·   {Count(t.Comments)} comments   ·   {t.When:MMM yyyy}"));
        _talkHead.Visibility = _talk.Visibility = _talk.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string Count(int n) => n >= 1000 ? $"{n / 1000.0:0.#}k" : n.ToString(CultureInfo.CurrentCulture);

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
        _title.Show(_shell, t.Title, t.LogoUrl ?? _online?.LogoUrl ?? _owned?.Logo);
        Say(_meta, string.Join("   ·   ", new[]
        {
            t.Year, t.Minutes > 0 ? Ui.Duration(t.Minutes * 60_000L) : t.Seasons > 0 ? $"{t.Seasons} season{(t.Seasons == 1 ? "" : "s")}" : "", string.Join(", ", t.Genres),
        }.Where(s => s.Length > 0)));
        if (t.Genres.Count > 0 && TitleMoods.Of(t.Genres) is var mood && mood != _mood) { _mood = mood; Awake(); }
        if (_details is null) ShowScores();
        Say(_tagline, t.Tagline ?? "");
        if (t.Overview.Length > 0 || _summary.Text.Length == 0) Say(_summary, t.Overview.Length > 0 ? t.Overview : _online?.Overview ?? _catalog?.Description ?? "");
        var plexKey = _plexKey ?? (_samePlex && t.State is "available" or "partial" ? t.PlexKey : null);
        if (plexKey != _ownKey) { _ownKey = plexKey; ShowWhere(); }
        var (sign, colour, state) = t.Progress is { } p ? (MenuIcons.Update, (Brush)_colours.Accent, p.Describe(now)) : t.State switch
        {
            "available" => (MenuIcons.Check, Good, "In your Plex"), "partial" => (MenuIcons.Check, Good, "Partly in your Plex"), "requested" => (MenuIcons.Clock, _colours.Accent, "Requested. Searching for a copy."),
            _ when plexKey is not null => (MenuIcons.Check, Good, "In your Plex"),
            _ when (t.Coming ?? _online?.Coming) is { } day => (MenuIcons.Clock, _colours.Accent, $"Releases {day}"),
            _ => ("", _colours.Accent, ""), // The row below says where it is instead.
        };
        if (_state.Text != state || _sign != sign)
        {
            (_state.Text, _sign) = (state, sign);
            _stateLine.Children.Clear();
            (_state.Parent as Panel)?.Children.Remove(_state);
            if (state.Length > 0) _stateLine.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { MenuIcons.Draw(sign, 27, colour, 2.8).Margin(0, 3, 12, 0), _state } });
            _stateLine.Visibility = state.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        _bar.Visibility = t.Progress is { Percent: { } } ? Visibility.Visible : Visibility.Collapsed;
        if (t.Progress?.Percent is { } done) Launcher.Move(_done, WidthProperty, Math.Max(8, 560 * done), 600);
        if (plexKey is not null) _ = Copies(plexKey, t.Type == "tv", t.Progress is not null);
        var item = t.ToItem();
        if (item.Art is null && _catalog?.Backdrop is not null) item = _catalog.ToItem();
        if (_owned is null || _artShown is null) _ = Artwork(item);

        var options = t.Options ?? fetchable ?? [];
        var buttons = new List<GlideItem>();
        GlideButton Button(string key, string label, string icon, Action act) => new(key, label, ink => MenuIcons.Draw(icon, 29, ink, 2.3), _colours.Ink, act);
        if (plexKey is not null) buttons.Add(new GlideButton("plex", t.Type == "tv" ? "Open in Plex" : "Watch in Plex", ink => ServiceMark.Of("plex")!.Draw(28, 28, ink), _colours.Ink, () => OpenInPlex(t, plexKey)));
        if (_catalog?.Trailer is { } clip) buttons.Add(new GlideButton("trailer" + clip.Id, "Trailer", ink => ServiceMark.Of("youtube")!.Draw(32, 28, ink), _colours.Ink, () => _shell.Watch(new WebPlace("youtube", clip.Id, $"{t.Title}: {clip.Name}", "", null, 0, 0, 0))));
        // The quality is known without it, and what is better takes a plugin that is connected.
        var source = _shell.Downloads is null && plexKey is not null && _own is not { All4K: true } ? _shell.Plugins.Downloads : null;
        if (source is not null) buttons.Add(Button("connect", $"Connect {source.Name}", MenuIcons.Update, () => _shell.Open(source.Connect())));
        foreach (var o in options) buttons.Add(Button("option" + o.Id + o.Label, o.Label, o.Id == "keep" ? MenuIcons.Clock : MenuIcons.Update, () => Act(o)));
        if (_plexId is not null && _watchlisted is { } on) buttons.Add(Button("list" + on, on ? "Remove from watchlist" : "Add to watchlist", on ? MenuIcons.Check : MenuIcons.Plus, Watchlist));
        _buttons.Set(buttons);
        if (ToUpgrade && !_chosen && (OwnCopies.Instead(options) ?? OwnCopies.Upgrade(options)) is { } better) { ToUpgrade = false; Dispatcher.InvokeAsync(() => { if (!_chosen && _buttons.Items.ToList().FindIndex(b => b.Key == "option" + better.Id + better.Label) is >= 0 and var at) _buttons.Focus(at); }, DispatcherPriority.Loaded); } // Once the row knows how wide it is.
        _buttonBox.Visibility = buttons.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (buttons.Count == 0 && _group == 0 && _where.Items.Count > 0) Into(1, false);
        else if (!_chosen && _group == 1 && buttons.Count > 0) Into(0, false); // The first buttons came after the services.

        if (t.Progress is { Stage: not ("searching" or "pending") }) _said = null; // What came of it is there to see.
        if (!_asking)
            Say(_note, _said is not null ? _said : _shell.Downloads is { } from && (t.State is "available" or "partial" || plexKey is not null && t.Options is not null) ? OwnCopies.Hint(_own, options, t.Progress, from.Name)
                : options.Count > 0 ? "" : source is not null ? $"Connect {source.Name} to look for better copies, such as in 4K." : _shell.Downloads is null ? plexKey is null ? _shell.Plugins.Downloads is { } plugin ? $"Connect {plugin.Name} under Settings > Plugins > {plugin.Name} to download it." : "To download it, add a plugin for that under Settings > Plugins." : ""
                : _id == 0 ? "" : _note.Text);
        // With such a plugin, follows a download closely, and anything else now and then. Plex's catalog is only asked once.
        if (_shell.Downloads is null || t.Options is null) return;
        _timer.Interval = TimeSpan.FromSeconds(t.Progress is not null || t.State == "requested" ? 5 : 30);
        _timer.Start();
    }
    private string? _sign;
    /// <summary>The focus goes to the upgrade to 4K as soon as that is known.</summary>
    internal bool ToUpgrade { private get; set; }

    // ---- The copies that are in Plex ----

    private OwnCopies? _own;
    private DateTime _copiesAt;
    private bool _fetching;
    /// <summary>What an option answered. It stays until the next one, or until the page is opened again.</summary>
    private string? _said;

    /// <summary>Says how good the copies are. Asked again now and then, and as soon as a download is through.</summary>
    private async Task Copies(string key, bool series, bool fetching)
    {
        var done = _fetching && !fetching;
        _fetching = fetching;
        if (_shell.Server is not { } server || !done && DateTime.UtcNow - _copiesAt < TimeSpan.FromMinutes(2)) return;
        _copiesAt = DateTime.UtcNow;
        var own = await Quietly(async () =>
        {
            if (!series) return await server.GetItemAsync(key) is { } film ? OwnCopies.OfFilm(film) : null;
            var episodes = await server.GetEpisodesAsync(key);
            var asked = await Task.WhenAll(OwnCopies.ToAsk(episodes).Select(e => Quietly(() => server.GetItemAsync(e.RatingKey))));
            return OwnCopies.OfSeries(episodes, [.. asked.OfType<PlexItem>()]);
        });
        if (_closed || own is null || own == _own) return;
        _own = own;
        Say(_copies, own.Words);
        if (_painted is { } p) Paint(p.Title, p.Fetchable);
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
            Say(_note, on ? "Removed from your Plex watchlist." : "Added to your Plex watchlist.");
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { Say(_note, "Plex isn't responding. Try again in a moment."); }
        _asking = false;
        if (!_closed) Load();
    }

    private async void Act(DownloadOption o)
    {
        if (_asking || _shell.Downloads is not { } d) return;
        _asking = true;
        Say(_note, "Requesting…");
        try
        {
            var wrong = await d.ActAsync(_type, _id, o.Id);
            if (wrong is null) _shell.Ordered(_type, _id, o.Id);
            Say(_note, _said = wrong ?? (o.Id == "keep" ? $"{d.Name} keeps looking and downloads it as soon as there is a copy." : o.Label.StartsWith("Upgrade") || o.Label.StartsWith("Look for") ? "Looking for a better version. It replaces the current one when the download finishes."
                : "Requested. Progress is shown here, under Downloading, and in Discord."));
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { Say(_note, _said = d.Why(e)); }
        _asking = false;
        if (!_closed) Load();
    }

    // ---- Remote: the buttons, then the places to watch it, then the page glides on through what critics and people say ----

    private const double ReadStep = 340;
    private int _group;
    /// <summary>The person moved the focus, so it stays where they put it.</summary>
    private bool _chosen;
    private bool _here = true;

    private void Into(int group, bool scroll = true)
    {
        _group = group;
        _buttons.Active = _here && group == 0;
        _where.Active = _here && group == 1;
        if (scroll) _page.ScrollTo(group == 0 ? 0 : Reach());
    }

    public override void SetActive(bool active)
    {
        _here = active;
        Into(_group, false);
    }

    public override (Rect Area, ImageSource? Image)? Picture => null;
    internal override FrameworkElement? Pressed => (_group == 0 ? _buttons : _where).Current;

    public override bool OnNav(Nav key)
    {
        Awake();
        var row = _group == 0 ? _buttons : _where;
        var (at, reach) = (_page.ScrollGoal, Reach());
        if (key == Nav.Up && at > reach + 1) { _page.ScrollTo(Math.Max(reach, at - ReadStep)); return true; }
        if (key is Nav.Left or Nav.Right or Nav.Select)
        {
            _chosen = true;
            if (at > reach + 1 && at > _page.Of(Box).Bottom - 80) { _page.ScrollTo(reach); return true; } // It cannot be seen: first back to it.
            return row.OnNav(key) || key != Nav.Select;
        }
        switch (key)
        {
            case Nav.Down when _group == 0 && _where.Items.Count > 0: _chosen = true; Into(1); Sounds.Play(Cue.Move); return true;
            case Nav.Up when _group == 1 && _buttons.Items.Count > 0: _chosen = true; Into(0); Sounds.Play(Cue.Move); return true;
            case Nav.Up when _group == 1: _page.ScrollTo(0); return true;
            case Nav.Down or Nav.PageDown: _page.ScrollTo(at + (key == Nav.Down ? ReadStep : ActualHeight * 0.8)); return true;
            case Nav.PageUp: _page.ScrollTo(at - ActualHeight * 0.8); return true;
            default: return key is Nav.Up;
        }
    }

    private Grid Box => _group == 0 ? _buttonBox : _whereBox;

    /// <summary>How far down the page must be for the focused row to be in view: scrolling further only reads on.</summary>
    private double Reach() => (_group == 0 ? _buttons : _where).Items.Count == 0 ? 0 : Math.Clamp(_page.Of(Box).Bottom + 70 - ActualHeight, 0, _page.Furthest);

    /// <summary>For checks.</summary>
    internal string Describe() => $"title page {TitleName}: group {_group}, buttons {_buttons.Index}/{_buttons.Items.Count}, where {_where.Index}/{_where.Items.Count}, scroll {_page.ScrollValue:0.0} to {_page.ScrollGoal:0} of {_page.Furthest:0}, says \"{_state.Text}\" \"{_copies.Text}\" \"{_note.Text}\", moves {_back.Moves}, colours {_palette}";
}
