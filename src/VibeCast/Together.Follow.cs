using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Following the host: what they look at before anything is on shows here too, on the page of the same app where that knows how, and otherwise as
/// its picture and name. Whoever wants to can do that, and the host can have it so for everybody. Then only what is in
/// focus is sent. In a locked party the others see the host's own screen: see <see cref="Mirror.ScreenShare"/>.
/// </summary>
public sealed partial class Together
{
    private const int SeeMs = 250, WebMs = 600, StrangeMs = 700;

    private readonly DispatcherTimer _see = new() { Interval = TimeSpan.FromMilliseconds(SeeMs) };
    private Browsing? _saw, _told2;
    private long _sawWeb, _strange;
    private bool _seeing, _moving, _was;
    private string? _tried;
    private FollowScreen? _view;
    private System.Windows.UIElement? _still;
    internal FollowBar Bar { get; private set; } = null!;

    private void StartFollow()
    {
        Bar = new(_window, this);
        _see.Tick += (_, _) => _ = See();
        _link.SaidChanged += () => _ = See();
        _link.BrowsingChanged += who => { if (who == Party?.Host && who != Me) Follows(); };
    }

    // ---- What there is to choose ----

    /// <summary>The server knows how. An older one doesn't say who follows.</summary>
    private bool Knows => Party?.Follows is not null;
    /// <summary>The host has a party in which others can be made to follow.</summary>
    internal bool CanLock => Host && Knows;
    internal bool Locked => Party?.Locked == true;
    /// <summary>What the button shows: at once what was chosen, and not only when the server has answered.</summary>
    internal bool LockOn => _lockAsked ?? Locked;
    private bool? _lockAsked;
    private int _asks;
    internal async void Lock(bool on)
    {
        if (!CanLock) return;
        var turn = ++_asks;
        _lockAsked = on;
        Changed?.Invoke();
        var done = await Try(new(PartyDo.Lock, On: on));
        // The word that it is so can come a moment after the answer.
        for (var i = 0; done && i < 40 && turn == _asks && Locked != on; i++) await Task.Delay(50);
        if (turn != _asks) return;
        _lockAsked = null;
        Changed?.Invoke();
    }
    /// <summary>Somebody else is the host, and leaves the choice.</summary>
    internal bool CanFollow => !Host && Knows && !Locked;
    internal bool Following => !Host && Party is { Follows: { } all } p && (p.Locked || all.Contains(Me));
    internal void Follow(bool on)
    {
        if (!CanFollow || on == Following) return;
        CloseMenu();
        Ask(new(PartyDo.Follow, On: on));
    }

    internal const string LockIcon = "M6 11H18V20H6ZM8.5 11V8A3.5 3.5 0 0 1 15.5 8V11";
    internal const string OpenLockIcon = "M6 11H18V20H6ZM8.5 11V7A3.5 3.5 0 0 1 15 5";
    internal static string FollowIcon => MenuIcons.People;

    /// <summary>How much everybody does together, for a menu.</summary>
    private IEnumerable<MenuItem> ModeLine()
    {
        if (Party is { Screens: true })
            yield return new("Party mode", () => { }) { Icon = ModeIcon, Value = () => ModeName(ModeOn), Sub = ModeItems, Help = "How much everyone does together: only the queue, the same apps, or everything the host does." };
        else if (CanLock) yield return new("Lock to host", () => Lock(!LockOn), Then.Stay) { Icon = LockIcon, On = () => LockOn, Help = "Everyone stays with what you select and play." };
    }

    /// <summary>For the others, to see what the host does.</summary>
    private IEnumerable<MenuItem> FollowLine()
    {
        if (CanFollow) yield return new("Follow host", () => Follow(!Following)) { Icon = FollowIcon, On = () => Following, Help = $"Shows what {Name(Party!.Host)} selects while they browse. Press Back to stop." };
    }

    // ---- What is seen here, for the others ----

    /// <summary>
    /// Says what is in focus here. What a plugin says is for everybody in the party, because its page may show where each of them is. The rest only
    /// goes out while somebody follows.
    /// </summary>
    private async Task See()
    {
        if (_seeing || _window.Ends) return;
        _seeing = true;
        try
        {
            Follows();
            ShareScreen();
            if (Party is not { Members.Count: > 1, Follows: { } follows } party) { _told2 = null; return; }
            var now = await Sees(Host && (party.Locked || follows.Count > 0));
            if (now is null ? _told2 is null : now.Same(_told2)) return;
            _told2 = now;
            _link.Say(new Live(Browsing.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(new Browsed(Me, now), ServerClient.Json) });
        }
        finally { _seeing = false; }
    }

    /// <summary>A moment by the clock of the server, in Unix milliseconds, so that everybody in the party means the same one, and back.</summary>
    internal long ClockOf(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeMilliseconds() + Ahead;
    internal long HereAt(long server) => server - Ahead;
    private long Ahead => _clock.Known ? _clock.At(Environment.TickCount64) - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() : 0;

    /// <summary>What is here is another now, and the others need to know it before anything else.</summary>
    internal void SeeNow() => _ = See();

    private async Task<Browsing?> Sees(bool all)
    {
        if (_window.Tv.Said is { } channel) return _saw = channel; // Everybody has to know that what is on comes from a channel.
        if (_window.Playback.Active || _window.Playback.Ending || _window.InGame) return _saw = null;
        if (_window.Web.App is { } web)
        {
            if (!all || _film?.Key is not null) return _saw = null;
            var time = Environment.TickCount64;
            if (time - _sawWeb < WebMs && _saw?.App == web.Id) return _saw;
            _sawWeb = time;
            var on = await _window.Web.FilmNow(true);
            return _saw = new(web.Id) { Name = web.Name, Title = on is { } f && f.Title != web.Name ? f.Title : null, Picture = on?.Picture, Item = on?.Key };
        }
        if (all && _window.Page is DiscoverScreen discover) return _saw = discover.Looks(); // It opens like the app of a plugin, but says more.
        if (_window.Page is FairScreen or FairCranes && FairScreen.Front is { } fair) return _saw = fair.Looks(); // Those who play for it together see the packs of the others.
        if (all && _window.Page is AnimeScreen anime) return _saw = anime.Looks();
        if (all && _window.Page is AnimeTitleScreen one) return _saw = one.Looks();
        if (all && _window.Page is CableScreen guide) return _saw = guide.Looks();
        if (_window.AppOfPlugin is { } app) return _saw = _link.Said is { } said && said.App == app.Id ? said with { Name = app.Look.Name } : all ? new(app.Id) { Name = app.Look.Name } : null;
        if (!all) return _saw = null;
        if (_window.AtHome) return _saw = _window.Home.Sheet is PlanesScreen ? new(PlanesScreen.AppId) { Name = PlanesScreen.Title } : _window.Home.Sheet is not null ? new(Browsing.Home) { Name = "VibeCast", Place = "settings", Title = "Settings" } : _window.Home.Looks(Of);
        // The page of the party, or of the settings, is nothing to follow to.
        return _window.Page is BoardScreen { } board ? _saw = Of(board.Choice, PartyPlaces.Plex) ?? new(PartyPlaces.Plex) { Name = "Plex" } : _saw;
    }

    /// <summary>A title in a row, as others can be shown it.</summary>
    private Browsing? Of(PlexItem? i, string app)
    {
        if (i is null) return null;
        var web = i.Web is { } w ? WebApp.All.FirstOrDefault(a => a.Id == w.App) : null;
        var plex = web is null && i.Found is null && i.Catalog is null;
        return new(web?.Id ?? (plex ? PartyPlaces.Plex : app))
        {
            Name = web?.Name ?? (plex ? "Plex" : "VibeCast"), Title = i.DisplayTitle, Detail = i.Web?.Detail ?? (i.Type == "episode" ? $"S{i.ParentIndex} E{i.Index}  ·  {i.Title}" : i.Year?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            Item = plex ? i.GuidUri is { } g && g.StartsWith("plex://", StringComparison.Ordinal) ? g : $"server/{_window.PlexId}/{i.RatingKey}" : null,
            Picture = i.Web?.Image ?? i.Found?.BackdropUrl ?? i.Found?.PosterUrl ?? i.Catalog?.Backdrop ?? i.Catalog?.Poster,
        };
    }

    /// <summary>The same title in the Plex library here, or null.</summary>
    internal async Task<PlexItem?> Find(Browsing b)
    {
        if (b.App != PartyPlaces.Plex || b.Item is not { } key || !_window.HasPlex) return null;
        if (key.Split('/') is ["server", var server, var id]) return server == _window.PlexId && id.All(char.IsAsciiDigit) ? await _window.Server.GetItemAsync(id) : null;
        return PartyPlaces.IsPlex(key) ? await _window.FindForParty(key) : (await _window.Server.FindByGuidAsync(key)).FirstOrDefault();
    }

    // ---- What is seen there, here ----

    /// <summary>What the host looks at.</summary>
    internal Browsing? HostSees => Party is { } p && !Host ? _link.BrowsingOf(p.Host) : null;

    /// <summary>What is here follows the host right now. While something is on for the party that is what everybody sees, and otherwise what the host selects.</summary>
    internal bool Along => Following && !_opens && !_window.Aside && Party is { } p && !_window.InGame && !Plays && (p.Now is null || p.Locked && !With && !Draws && !Begins && !MayStart);
    /// <summary>The party has a film on, and the host has locked it, so whoever is here stays with it. Not while it can't be opened here.</summary>
    private bool Locks => Following && Locked && Party?.Now is { Item: { App: not PartyItem.Game, Id: var id } } && _failed?.Item != id;
    /// <summary>The film is on here or on its way, and can't be left.</summary>
    internal bool Kept => Locks && !_watch.Aside;
    /// <summary>The same, and says so to whoever tried.</summary>
    internal bool Keeps() { if (_moving || _opens && With || !Kept) return false; SayLocked(); return true; }
    /// <summary>Whoever isn't the host has something of their own open, which nothing of the party closes or covers.</summary>
    private bool Occupied => !Host && !_wanted && _window.Occupied;
    /// <summary>The person here is somewhere else, and the film comes back to them. Out of a game nobody is pulled, for it may not be saved.</summary>
    private bool Draws => Locks && _watch.Aside && !_opens && !_window.InGame && !Occupied;
    /// <summary>The app of the party's film is in front. It may ask who is watching, want somebody to sign in or show an advert first, so nobody is taken out of it for being slow.</summary>
    private bool Begins => Locks && Party?.Now?.Item.App is { } app && (_window.Web.App?.Id == app || app == PartyPlaces.Plex && _window.Playback.Active) && (_film is not null || _window.Playback.Active || Environment.TickCount64 < _due + StartMs);
    private const int StartMs = 120_000;
    /// <summary>The party's film or game is on its way here.</summary>
    private bool _opens;
    /// <summary>The same, and somebody else chose it. It comes when it is ready, so it takes no menu away that was opened here meanwhile.</summary>
    internal bool Brings => _opens && !Host;
    private long _due;
    private string? _dueItem;
    /// <summary>What keeps the party's film or game from opening here, or null.</summary>
    internal string? WhyNot(PartyItem on) => on.App == PartyItem.Game && _window.Plugins.Apps.All(a => a.Join is null) ? "This requires the Retro games plugin. You don't need the game itself." : _failed is { } f && f.Item == on.Id ? f.Why : null;
    private bool MayStart
    {
        get
        {
            // It opens within a moment by itself. After that whoever has left it, or can't open it, waits on the page of the host.
            if (Party?.Now?.Item.Id is var id && id != _dueItem) (_dueItem, _due) = (id, Environment.TickCount64 + 6000);
            if (_failed is { } f && f.Item == id) return false;
            return Environment.TickCount64 < _due;
        }
    }

    /// <summary>
    /// The person here wants to go somewhere else. False while the host has locked the party, which is said to them. Who follows by choice stops with it.
    /// </summary>
    internal bool MayLeave()
    {
        if (_moving || _opens || !Following || !Locked && !Along) return true;
        if (Locked && _window.InGame && !Plays) return true; // Out of a game of one's own there is always a way.
        if (!Locked) { Follow(false); Rest(); return true; }
        if (Party!.Now is null && !Along) return true;
        SayLocked();
        return false;
    }

    /// <summary>Goes somewhere without the person here having chosen it, so it ends no following.</summary>
    internal void Anyway(Action go)
    {
        var was = _moving;
        _moving = true;
        try { go(); } finally { _moving = was; }
    }

    private void SayLocked() => Tell(Party!.Host, $"Locked to {Name(Party.Host)}", Party.Now is null ? "You see what the host sees. The menu, your settings and leaving the party still work." : "You stay with what the host plays. The menu, your settings and leaving the party still work.");

    /// <summary>A press while following. The page here shows what the host does, so it isn't for that.</summary>
    internal bool TakesNav(Nav key)
    {
        if (!Along || _window.Occupied || _view is not null && _window.Page == _view && key != Nav.Back) return false;
        if (key == Nav.Back) { if (Locked) SayLocked(); else Follow(false); }
        else if (key is Nav.Select or Nav.Menu) OpenPanel();
        return true;
    }

    /// <summary>Brings what is here to where the host is.</summary>
    private void Follows()
    {
        if (With && !_opens) (_dueItem, _due) = (Party?.Now?.Item.Id, 0); // It has begun, so whoever leaves it isn't waiting for it.
        var along = Along;
        SayMode();
        if (Occupied) { Still(null); Bar.Close(); return; }
        if (_waitsApp is { } place) { _waitsApp = null; if (place.Id == Party?.App?.Id) { GoTo(place); return; } }
        if (_waits is { } game)
        {
            _waits = null;
            if (game.Id == _game?.Id && !Plays) { Join(game); return; }
        }
        if (!along) { Rest(); return; }
        if (_moving || _window.Home.Covering || _window.Home.Moving || _window.Playback.Ending) return;
        var sees = Party!.Now is null ? HostSees : null;
        if (!Mirrors && sees is not null && _window.PageApps.FirstOrDefault(a => a.Id == sees.App) is { Follow: { } follow } app)
        {
            if (_window.AppOfPlugin?.Id != app.Id && _tried == app.Id && Environment.TickCount64 < _strange) return;
            if (_window.AppOfPlugin?.Id != app.Id && _tried != app.Id)
            {
                _tried = app.Id;
                Rest();
                _moving = true;
                try { _window.OpenPlugin(app); } finally { _moving = false; }
                _strange = Environment.TickCount64 + 2500; // It may first have to read what there is.
                return;
            }
            if (_window.AppOfPlugin?.Id == app.Id) _tried = null;
            var page = _tried is not null ? null : _view is not null && _window.Has(_view) ? _view.Under : _window.Page;
            var shown = false;
            try { shown = page is not null && follow(page, sees); }
            catch (Exception e) when (_window.Plugins.Blame(e)) { }
            if (shown) { _strange = Environment.TickCount64 + StrangeMs; DropView(); Still(page); Bar.Open(); return; }
            if (page is not null && Environment.TickCount64 < _strange && _view is null) { Still(page); Bar.Open(); return; }
        }
        else _tried = null;
        if (_view is null || !_window.Has(_view)) _ = Bring(!Mirrors && sees is not null && _window.AppOfPlugin?.Id == sees.App);
        else { Bar.Close(); _view.Show(sees, Party.Now?.Item); }
    }

    // ---- The host's screen ----

    /// <summary>
    /// Whether the host's screen is sent as a picture. Off until the capture of Windows has been tried on a real screen: until then the others see what the
    /// host selects in the old way. VIBECAST_MIRROR=1 turns it on in a Debug build.
    /// </summary>
#if DEBUG
    internal static bool Pictured { get; } = Environment.GetEnvironmentVariable("VIBECAST_MIRROR") == "1";
#else
    internal static bool Pictured => false;
#endif

    private Mirror.ScreenShare? _screen;
    private string? _screenOf;
    private long _dark;
    private bool _noPicture;

    /// <summary>As the host of a locked party, shows the others what is on the screen here while nothing is on for everybody.</summary>
    private void ShareScreen()
    {
        var of = Pictured && There && !_window.Ends && Host && Party is { Locked: true, Screens: true, Now: null, Members.Count: > 1 } p && Mirror.WindowEye.Can ? p.Id : null;
        if (of == _screenOf) return;
        _screenOf = of;
        _screen?.Dispose();
        _screen = of is null ? null : new(_link, of, _window.Dispatcher, _window.Sight, _window.PartyLog);
    }

    /// <summary>What the host's screen shows is seen here. When no picture of it comes, what the host selects is shown in the old way.</summary>
    internal bool Mirrors
    {
        get
        {
            if (!(Pictured && Following && Party is { Locked: true, Screens: true, Now: null })) { (_dark, _noPicture) = (0, false); return false; }
            var time = Environment.TickCount64;
            if (_view is { Heard: true }) (_dark, _noPicture) = (time, false);
            else if (_dark == 0) _dark = time;
            else if (time - _dark > DarkMs) _noPicture = true;
            return !_noPicture;
        }
    }
    private const int DarkMs = 8000;
    internal Mirror.ScreenView Watch(string party) => new(_link, party, _window.PartyLog);

    /// <summary>What the party has on opens here now, however long that takes.</summary>
    private async Task Opens(Func<Task> how)
    {
        var turn = ++_openings;
        (_opens, _dueItem, _due) = (true, Party?.Now?.Item.Id, Environment.TickCount64 + 20_000);
        Rest();
        try { await how(); }
        finally { if (turn == _openings) _opens = false; }
    }
    private int _openings;

    /// <summary>The page that shows what the host looks at by its name and picture, over whatever was here.</summary>
    private async Task Bring(bool over)
    {
        _moving = true;
        try
        {
            Still(null);
            Bar.Close();
            var view = new FollowScreen(_window, this) { Under = over ? _window.Page : null };
            view.Show(Party?.Now is null ? HostSees : null, Party?.Now?.Item);
            if (await _window.OpenFollow(view, over)) _view = view;
        }
        finally { _moving = false; }
        if (!Along) Rest();
    }

    private void DropView()
    {
        if (_view is not { } view || _window.Has(view) && Occupied) return; // It goes when what lies over it is closed.
        _view = null;
        if (!_window.Has(view) || _window.Page != view) return;
        _moving = true;
        try { _window.CloseScreen(); } finally { _moving = false; }
    }

    /// <summary>The page of a plugin takes no mouse while it follows.</summary>
    private void Still(System.Windows.UIElement? page)
    {
        if (_still == page) return;
        if (_still is { } old) old.IsHitTestVisible = true;
        if (page is not null) page.IsHitTestVisible = false;
        _still = page;
    }

    /// <summary>A game of the party that opens as soon as the person here has closed what is theirs.</summary>
    private PartyItem? _waits;

    /// <summary>Everything here is as it was before following.</summary>
    private void Rest()
    {
        Still(null);
        Bar.Close();
        if (!_moving) DropView();
    }

    /// <summary>The page of a plugin in front shows what the host selects, so no button is meant for it. May be asked from any thread.</summary>
    internal bool Steers => _still is not null;

#if DEBUG
    private string FollowState => $"screen={_screen?.Guests.ToString() ?? "none"} ({_screen?.Said}) sight={(_window.Sight() is { } s ? string.Join(",", s.Panes.Count) : "hidden")} locked={Locked} following={Following} along={Along} host sees={HostSees?.App}/{HostSees?.Place}/{HostSees?.Title} says={_told2?.App}/{_told2?.Title} view={(_view is { } v && _window.Has(v) ? v.Said : "none")} bar={Bar.IsOpen}";
#endif
}
