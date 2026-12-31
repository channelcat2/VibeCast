using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

// What the quick menu has: the way home with the apps, the party, what is on, the search and the settings. It is the same everywhere.
public sealed partial class MainWindow
{
    private const string OnNow = "now";
    private const int InLine = 8;

    /// <summary>The quick menu, at this part of it. In a game it is that of the game, which brings what belongs there.</summary>
    internal void OpenQuickMenu(string? section = null)
    {
        if (_closing) return;
        if (_escape.Quick) { if (section is not null) _escape.To(section); return; }
        if (_escape.IsOpen) _escape.Close();
        if (_keyboard.IsOpen) _keyboard.Close();
        if (_web.Active || _playback.Active || Page?.OnEscape() != true) OpenEscape(section);
        else if (section is not null) _escape.To(section);
    }

    /// <summary>The menu makes room for what opens. What the party brings opens under the quick menu instead: finding it can take seconds, in which somebody may have opened that.</summary>
    private void MenuGives() { if (!_escape.Quick || !Together.Brings) _escape.Close(); }

    /// <summary>The first quick menu took much longer than all others, so it is made once before anybody asks for it, while the home page rests.</summary>
    private async void WarmBar()
    {
        Compiled.Ahead([typeof(QuickBar), typeof(BarMoves), typeof(Plate), typeof(Gleam), typeof(Theming), typeof(LookShape), typeof(LookBorder), typeof(LookPaint), typeof(MenuLook), typeof(MenuLooks), typeof(SliderLine), typeof(NowHero), typeof(BarCard), typeof(BarSpot), typeof(BarSection), typeof(BarPace),
            typeof(PopupMenu), typeof(Outside), typeof(MenuList), typeof(MenuItem), typeof(MenuIcons), typeof(OverlayWindow), typeof(Together)],
            (typeof(MainWindow), [nameof(OpenEscape), nameof(OpenBar), nameof(Sections), nameof(Begin), nameof(Find), nameof(SearchCard), nameof(AppsCard), nameof(Logo), nameof(MenuApps), nameof(SettingsItems), nameof(UpdateItems),
                nameof(ViewerItems), nameof(EndItems), nameof(Now), nameof(FilmSection), nameof(FilmItems), nameof(FilmCard), nameof(WebSection), nameof(WebItems), nameof(PageSection), nameof(PageItems), nameof(Going), nameof(PlayItem),
                nameof(LookUnder), nameof(PlayPause), nameof(Under), nameof(Sample)]));
        await Task.Delay(1200);
        do await Task.Delay(300);
        while (!_closing && (_opening.Arriving || _playback.Active || _web.Active || InGame || _home.Covering || _home.Moving || _escape.IsOpen || Carded || Environment.TickCount64 - _lastInput < 700));
        if (!_closing) await Dispatcher.BeginInvoke(() => _escape.Warm(() => Sections(PageSection()), Sample), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        await Task.Delay(1500);
        while (!_closing && (_playback.Active || _web.Active || InGame || _home.Covering || _home.Moving || _escape.IsOpen || Carded || Environment.TickCount64 - _lastInput < 700)) await Task.Delay(300);
        if (!_closing) await Dispatcher.BeginInvoke(_playback.WarmBar, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    /// <summary>A bar as over a film, with nothing real on it, to draw one while none is needed.</summary>
    private static IReadOnlyList<BarSection> Sample() =>
    [
        new(OnNow, "Film", MenuIcons.Film, () => new("Film", "", BarCard.Tiles(() =>
        [
            new("Pause", () => { }) { Icon = MenuIcons.Pause }, new("Subtitles", () => { }) { Icon = MenuIcons.Subtitles, Value = () => "Off" },
            new("Audio", () => { }) { Icon = MenuIcons.Sound, Value = () => "English" }, new("Stop", () => { }) { Icon = MenuIcons.Exit },
        ]))
        {
            Untitled = true, Body = () => new NowHero(() => new("Film", "0:01 of 1:00", Progress: 0.1), Theming.PanelHigh, null), BodyKey = "film",
        }),
        new("other", "Other", MenuIcons.Home, () => new("Other", "", [new BarSpot(new("Other", () => { }) { Icon = MenuIcons.Home }, SpotKind.Button)])),
    ];

    /// <summary>Where the bar begins: at the music that plays, with whom one watches, unless somebody is alone with a film or plays.</summary>
    private string Begin(string? section) => section ?? (MusicFirst ? MusicName : Together.Invited is not null || !InGame && (Together.Party is not null || Shows && !InPlex) || Together.Waiting().Any() ? PopupMenu.PartySection : OnNow);

    private void OpenBar(Action closed, Func<BarSection?> now, string? section) => OpenBar(closed, () => Sections(now()), section, false);

    internal void OpenBar(Action closed, Func<IReadOnlyList<BarSection>> sections, string? section, bool over)
    {
        Together.MenuOpens();
        _escape.Open(null, closed, () => [], over: over, bar: sections, section: Begin(section));
    }

    /// <param name="now">What is on. Null where nothing is.</param>
    /// <param name="wrap">Over the game of another program, what opens something of VibeCast has to get past the game first.</param>
    internal IReadOnlyList<BarSection> Sections(BarSection? now, Func<MenuItem, MenuItem>? wrap = null)
    {
        wrap ??= i => i;
        var there = _atHome && !_playback.Active;
        var all = new List<BarSection?>
        {
            new("home", "Home", MenuIcons.Home, () => AppsCard(wrap), there ? null : wrap(new("VibeCast home", HomeButton, Then.Leave) { Icon = MenuIcons.Home, Help = "The home page, with all apps." })) { Tint = Blue },
            Together.Section(wrap) is { } party ? party with { Tint = Violet } : null,
            now,
            MusicSection(wrap),
            now is not null && (_playback.Active || _web.App is not null) && !InGame ? Popups.Section() is { } pops ? pops with { Tint = Rose } : null : null,
            Together.Kept ? null : new("search", "Search", Launcher.Magnifier, () => SearchCard(wrap), wrap(Find)) { Tint = Teal },
            new("settings", "Settings", MenuIcons.Settings, () => new("Settings", "", Wrapped(BarCard.Tiles(SettingsItems, "All settings", "Theme", "Switch profile", "Add profile", "Edit home page", "Restart to update plugins", "Update VibeCast", "Restart to update", "Exit VibeCast"), wrap), Wrapped(VolumeItem.Select(i => new BarSpot(i, SpotKind.Slider)), wrap)))
            {
                Tint = Slate, News = Updates.Ready || Updates.Possible && Updates.Newest is not null ? MenuIcons.Update : null,
            },
        };
        return [.. all.OfType<BarSection>()];
    }

    private static readonly Color Blue = Color.FromRgb(0x3E, 0x9B, 0xFF), Violet = Color.FromRgb(0xC9, 0x5C, 0xF5), Teal = Color.FromRgb(0x1F, 0xCB, 0xB4), Slate = Color.FromRgb(0x7F, 0x9A, 0xC8), Green = Color.FromRgb(0x55, 0xCF, 0x6B), Rose = Color.FromRgb(0xFF, 0x6F, 0x91);

    private static IReadOnlyList<BarSpot> Wrapped(IEnumerable<BarSpot> all, Func<MenuItem, MenuItem> wrap) => [.. all.Select(s => s with { Item = wrap(s.Item) })];

    private MenuItem Find => new("Type a title", () => OpenAtHome(() => new SearchScreen(this, true)), Then.Leave) { Icon = Launcher.Magnifier, Help = "Searches Plex and all your apps." };

    private BarCard SearchCard(Func<MenuItem, MenuItem> wrap) => new("Search", InHand.With == Hand.Remote && InHand.Holds ? "You can also press the microphone button and say a title." : "Plex, YouTube and your other apps at once.",
        [new BarSpot(wrap(Find), SpotKind.Button)]);

    private BarCard AppsCard(Func<MenuItem, MenuItem> wrap)
    {
        var apps = MenuApps().Skip(1).Select(a => new BarSpot(wrap(new(a.Name, a.Do, Then.Leave, Current: a.Current)), SpotKind.Face) { Key = a.Name, Note = a.Current ? "Open" : null, Draw = () => Logo(a) }).ToList();
        // The app that is open is what lies under this menu, and choosing it only closes that.
        for (var i = 0; i < apps.Count; i++) if (apps[i].Item.Current && _web.App is not null) apps[i] = apps[i] with { Item = wrap(new(apps[i].Item.Label, () => { })) };
        var lines = apps.Count <= InLine ? [apps] : apps.Chunk(Math.Min(InLine, (apps.Count + 1) / 2)).Take(2).Select(l => l.ToList()).ToList();
        if (apps.Count > 2 * InLine)
            lines[1][^1] = new(new("More apps", () => { }) { Icon = BarCard.Dots, Sub = () => apps.Skip(2 * InLine - 1).Select(a => a.Item) }, SpotKind.Face) { Draw = () => MenuIcons.Draw(BarCard.Dots, 60, Theming.Dim) };
        return new("Apps", Together.With && Shows is false && !InGame && !Together.Kept ? "What the party watches goes on in the corner." : "", [.. lines]);
    }

    private static Border Logo(MenuApp a)
    {
        var mark = a.Mark(40);
        (mark.HorizontalAlignment, mark.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        return new Border { Width = 124, Height = 76, CornerRadius = new CornerRadius(16), Background = a.Fill, Child = mark };
    }

    /// <summary>VibeCast itself: how it is set, who uses it, and the way out.</summary>
    private IEnumerable<MenuItem> SettingsItems()
    {
        yield return new("All settings", ShowSettings, Then.Leave) { Icon = MenuIcons.Settings, Help = "Picture, sound, playback and the remote." };
        var home = _atHome && !_playback.Active && _web.App is null;
        if (home) yield return new("Theme", ChooseTheme, Then.Leave) { Icon = HomeTheme.Icon, Value = () => HomeTheme.Of(Settings.Theme).Name, Help = "Choose the background of the home page." };
        foreach (var item in ViewerItems()) yield return item;
        if (home && Flight is null) yield return new("Edit home page", ArrangeHome, Then.Open) { Icon = MenuIcons.Rows, Help = "Move, show or hide apps and rows." };
        foreach (var item in UpdateItems) yield return item;
        foreach (var item in EndItems) yield return item;
    }

    /// <summary>What plays, or the page that is open.</summary>
    private BarSection Now(string name, string icon, Func<BarCard> card) => new(OnNow, name, icon, card);

    private BarSection FilmSection() => Now(_playback.OnAir ? "Channel" : "Film", _playback.OnAir ? MenuIcons.Screen : MenuIcons.Film, () =>
    {
        var title = FilmCard()?.Title ?? "Film";
        return new(title, "", BarCard.Tiles(() => PlayItem.Concat(FilmItems(false)), "Play", "Pause", "Return to live", "Guide", "Subtitles", "Audio", "Filter", "Sound mode", "Next episode", "Details", "Stop"))
        {
            Untitled = true, Body = () => new NowHero(FilmCard, Theming.PanelHigh, null), BodyKey = $"{_playback.Item?.RatingKey}",
        };
    });

    private BarSection WebSection(WebApp app)
    {
        var look = Look(app);
        return Now(app.Name, MenuIcons.Screen, () =>
        {
            var title = _web.PageTitle is { Length: > 0 } page && !page.StartsWith(app.Name) ? page.EndsWith($" - {app.Name}") ? page[..^(app.Name.Length + 3)] : page : app.Name; // The first page names the service and then praises it.
            return new(title, title == app.Name ? look.Tagline : app.Name, BarCard.Tiles(() => PlayItem.Concat(WebItems(app)), "Play", "Pause", "Filter", "Subtitle appearance", "HDR", "Accounts"));
        }) with
        {
            Tint = look.Bright,
            Face = size => InCircle(look.Fill(), look.Mark, size), FaceKey = app.Id,
        };
    }

    private static Border InCircle(Brush fill, Func<double, FrameworkElement> mark, double size)
    {
        var m = mark(size * 0.42);
        (m.HorizontalAlignment, m.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = fill, Child = new Viewbox { Child = m, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxWidth = size * 0.7, MaxHeight = size * 0.5 } };
    }

    /// <summary>On the home page what one can go on with, and on another page what belongs to that.</summary>
    private BarSection? PageSection()
    {
        if (_atHome && Flight is null)
        {
            var going = _home.Goes(6);
            var lines = PageItems().ToList();
            if (going.Count == 0 && lines.Count == 0) return null;
            return Now("Continue", MenuIcons.Play, () => new("Continue watching", "", [.. _home.Goes(6).Select(Going)], [.. PageItems().Select(i => new BarSpot(i, SpotKind.Button))]));
        }
        if (!PageItems().Any()) return null;
        var name = Page switch { DiscoverScreen => "Discover", AnimeScreen => "Anime", FairScreen => "Play for it", StoreScreen => "Store", CableScreen => "Channels", CranePage => "Arcade", _ => Flight is not null ? "Airplanes" : _plugin?.Look.Name ?? "Plex" };
        return Now(name, MenuIcons.Rows, () => new(name, "", BarCard.Tiles(PageItems, "Plex home", "Server", "Now playing", "People", "Playlists", "Switch Plex user", "Plex settings")));
    }

    private BarSpot Going(PlexItem item)
    {
        var title = item.GrandparentTitle ?? item.Title;
        return new(new(title, () => _home.Resume(item), Then.Leave) { Help = item.DisplayTitle }, SpotKind.Picture)
        {
            Key = $"{item.RatingKey} {item.Progress:0.00}", Note = item.Web is { } web ? WebApp.All.FirstOrDefault(a => a.Id == web.App)?.Name : item.Type == "episode" ? $"S{item.ParentIndex} E{item.Index}" : "Plex", Draw = () => FrameOf(item, 204, 114),
        };
    }

    /// <summary>The picture of a title, with how much of it is over.</summary>
    private Grid FrameOf(PlexItem item, double wide, double high)
    {
        var clip = new RectangleGeometry(new Rect(0, 0, wide, high), 14, 14);
        clip.Freeze();
        var picture = new Image { Stretch = Stretch.UniformToFill, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var all = new Grid { Width = wide, Height = high, Clip = clip, Background = Theming.PanelHigh, Children = { picture } };
        if (item.Progress > 0)
        {
            all.Children.Add(new Border { Height = 6, Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), VerticalAlignment = VerticalAlignment.Bottom });
            all.Children.Add(new Border { Height = 6, Width = wide * Math.Clamp(item.Progress, 0, 1), Background = Theming.Accent, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom });
        }
        Load();
        return all;

        async void Load()
        {
            try
            {
                var from = item.Web is { } web ? web.Image is { } url ? ImageLoader.Web.LoadAsync(url, 408, CancellationToken.None) : null
                    : (item.Type == "episode" ? item.Thumb ?? item.Art : item.Art ?? item.Thumb) is { } art ? Images.LoadAsync(PlexServer.ImagePath(art, 408, 228), 408, CancellationToken.None) : null;
                if (from is null || await from is not { } image) return;
                picture.Source = image;
                Ui.Animate(picture, OpacityProperty, 1, 200);
            }
            catch (Exception e) when (Errors.IsNetwork(e) || e is OperationCanceledException) { }
        }
    }

    /// <summary>The menu of a running game, whose lines come from the plugin that runs it. The ways through VibeCast stand beside them.</summary>
    internal void OpenGameMenu(Func<IEnumerable<MenuItem>> items, string title, MenuCard? card, Action closed) => OpenBar(closed, () => Now("Game", MenuIcons.Pad, () =>
    {
        // When everything fits, it stands as the plugin has it.
        var tiles = BarCard.Tiles(items, items().Count(i => !i.IsHeading) <= BarCard.Fits ? ["Resume"] : ["Resume", "Exit game", "Leave game", "Take back", "Give back", "Take over", "Save", "Load", "Controllers", "Game settings", "Players"]);
        return new(card?.Title ?? title, card?.Detail ?? "", [.. tiles.Select(t => t.Item.Label == "Resume" ? t with { First = true } : t)]);
    }) with { Tint = Green }, null);

    /// <summary>A page that belongs to VibeCast itself. What is on makes way for it first.</summary>
    internal async void OpenAtHome(Func<Screen> page)
    {
        if (!Shows)
        {
            Together.Anyway(GoHome);
            var turn = _turn;
            for (var until = Environment.TickCount64 + 6000; !HomeInFront && Environment.TickCount64 < until && !_closing;) await Task.Delay(30);
            if (!HomeInFront) return;
        }
        Open(page());
    }
}
