using System.IO;
using System.Runtime.InteropServices;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The home page, and the way between it, the streaming apps and the pages of plugins.</summary>
public sealed partial class MainWindow
{
    /// <summary>Goes to a service, or to Plex with null. Whatever is playing stops or pauses first.</summary>
    /// <summary>The person here chose an app: this one, that of a plugin, or Plex without either. In a party that shares them it is asked who it is for.</summary>
    internal void OpenApp(WebApp? app, PluginApp? plugin)
    {
        if (!Together.OffersApp(plugin?.Id ?? app?.Id ?? PartyPlaces.Plex, plugin?.Look.Name ?? app?.Name ?? "Plex", Go)) Go();
        void Go() { if (plugin is not null) OpenPlugin(plugin); else SwitchTo(app); }
    }

    /// <summary>The app in front, by the id that a party knows it by. Null on the home page.</summary>
    internal string? AppInFront => _web.App?.Id ?? (_atHome && !_playback.Active ? Flight is null ? null : PlanesScreen.AppId : !_playback.Active && _plugin is { } p ? p.Id : _playback.Active || Page is BoardScreen ? PartyPlaces.Plex : null);

    /// <param name="title">Something to go on watching there, chosen in the rows of the home page.</param>
    /// <param name="url">A page of that service to open, such as a film chosen in the search.</param>
    /// <param name="known">What the party calls it, when it is its film.</param>
    internal async void SwitchTo(WebApp? app, WebPlace? title = null, string? url = null, PartyItem? known = null)
    {
        // It plays unseen until it is where it should be, but nobody waits for that forever.
        var ready = _ready is { } r ? Task.WhenAny(r, Task.Delay(20_000)) : null;
        _ready = null;
        if (!Together.Opening)
        {
            (_web.Through, _intoPlex) = (null, false);
            if (title is null && url is null && (app != _web.App || _plugin is not null || _atHome) && !_playback.Active && Together.Runs(app?.Id ?? PartyPlaces.Plex))
            {
                // The party's film runs in this app and is only small. The app opens with it, and Back leads to the app's own pages.
                _escape.Close();
                (_web.Through, _intoPlex) = (app?.Id, app is null);
                Together.Return();
                return;
            }
        }
        if (!Together.MayLeave()) return;
        var back = _returns && app is null;
        _backToPage = !back && app is not null && (_keep || title is not null && Wanted(title.App, title.Id) || known is not null && Wanted(known.App, known.Key)) && PageStays;
        (_keep, _returns) = (false, false);
        var stays = _backToPage;
        _escape.Close();
        _upkeep.Close();
        _welcome?.Close(true);
        _whoPage.Close(true);
        _keyboard.Close();
        if (!back && app == _web.App && url is null && title is null && _plugin is null && (!_atHome || _playback.Active))
        {
            if (_playback.Active) _playback.Resume();
            return;
        }
        var turn = ++_turn;
        if (Together.Opening) _partys = turn;
        if (app != _web.App || _playback.Active) await Together.Browse();
        if (_closing || turn != _turn) return;
        var way = InApp ? Hold() : null;
        var (crosses, fromHome) = (InApp, !InApp);
        await StopFor(crosses, turn);
        if (_closing || turn != _turn) { LetGo(way); return; }
        if (!crosses) EndHomeward();
        _ = KeepHome();
        _atHome = false;
        if (back) FromUnder(); else if (stays) KeepUnder(); else LeavePlugin();
        Sounds.Play(Cue.Open);
        if (app is null)
        {
            ShowPlex();
            if (fromHome)
            {
                _plex.UpdateLayout(); // Before the movement, which it would hold up.
                _ = _home.Cover((WebApp?)null);
                await FadeInPages();
            }
            if (turn == _turn) _home.Hide();
            _ = Unveil(way);
            return;
        }
        // From one video to another the old picture stays until that of the next one is there, and never the home page in between.
        var film = crosses && (title is not null || url is not null && PartyPlaces.Key(app.Id, url) is not null);
        var cover = film || fromHome && url is not null || !_web.HasDrawn(app); // Another page than the one that is there has to load first.
        var steps = new WebSteps(app.Name);
        var moved = Task.CompletedTask;
        if (fromHome || cover)
        {
            _web.Leave();
            if (film) _home.Next(app, title?.Title ?? known?.Title ?? app.Name, (title?.Image ?? known?.Picture) is { } still ? Art(ImageLoader.Web, still) : null);
            else moved = _home.Cover(app, title is not null);
            TakeKeys(); // Back must work while it loads.
        }
        if (cover) _ = Unveil(way);
        var looks = app.Id == "youtube" ? LookForSurround() : Task.CompletedTask;
        var rest = MusicRests();
        // The screen and the sound switch over while the card grows.
        if (!app.HasHdr) ScreenBack();
        else if (Settings.StreamingHdr) TurnHdrOn();
        var sound = Task.CompletedTask;
        if (!app.HasAtmos || !Settings.StreamingAtmos) SoundBack(app);
        else if (SpatialSound.Output() is { } output) sound = Task.WhenAny(AtmosAfter(rest, output), Task.Delay(2500));
        // Starting a browser keeps this thread busy, which would make the movement stutter. One that is there, or was started ahead, only has to wake up.
        if (cover && !_web.StartsQuickly(app)) await (film ? Drawn() : moved);
        if (_closing || turn != _turn) return;
        Preview.Stop();
        _ui.Visibility = Visibility.Collapsed;
        steps.Next("the card");
        // Before a film, so that it does not lose its sound halfway through its first second. A home page can load meanwhile.
        if (title is not null || url is not null) await Task.WhenAll(sound, Task.WhenAny(looks, Task.Delay(1000))); // YouTube asks at once what can be played.
        await rest;
        steps.Next("Atmos");
        if (_closing || turn != _turn) return;
        _web.Open(app, fromHome || cover, title?.Url ?? url);
        if (ready is not null) _ = Unheard(ready, turn);
        if (!cover && crosses) _ = Unveil(way, 80);
        if (film)
        {
            if (await _web.Playing(app, title is not null) && ready is not null) await Arrives(app, ready);
            if (_closing || turn != _turn) return;
            // The picture of the next one stays over its page while that comes in front, and then melts into it. That also works for protected films.
            var last = Hold();
            _web.Reveal();
            await Task.Delay(50);
            if (_closing || turn != _turn) { LetGo(last); return; }
            _ = Unveil(last, 40, 320);
        }
        else if (title is not null)
        {
            // The picture stays until the film moves. A picture of a protected film would be black, so only YouTube's fades in.
            var plays = await _web.Playing(app);
            if (plays && ready is not null) plays = await Arrives(app, ready);
            if (_closing || turn != _turn) return;
            if (plays && app.Id == "youtube" && await _web.Picture() is { } shows && !_closing && turn == _turn) await _home.FadeIn(new ImageBrush(shows) { Stretch = Stretch.Fill });
            if (_closing || turn != _turn) return;
            _web.Reveal();
            await Task.Delay(50);
            if (_closing || turn != _turn) return;
        }
        else if (fromHome || cover)
        {
            if (cover)
            {
                await Task.WhenAny(_web.Drawn(app), Task.Delay(8000));
                steps.Next("the page");
                if (!_closing && turn == _turn) await _web.Filled();
                steps.Next("its pictures");
            }
            // Nothing can be drawn over a browser, nor can it fade. So a picture of the page fades in, and the page then takes its place.
            // One that was open before has a picture ready, so it fades in while the card still grows and the page wakes up.
            if (!_closing && turn == _turn && ((cover ? null : await _web.LastPicture(app)) ?? await _web.Picture()) is { } picture && !_closing && turn == _turn)
                await _home.FadeIn(new ImageBrush(picture) { Stretch = Stretch.Fill });
            if (_closing || turn != _turn) return;
            _web.Reveal();
            steps.Next("fading in");
            steps.Say();
            await Task.Delay(50); // It is in front now. What is behind it can go.
            if (_closing || turn != _turn) return;
        }
        await _web.Entering; // The screen that says why it didn't load fades in over the card.
        if (_closing || turn != _turn) return;
        _home.Hide();
        if (!_escape.IsOpen) _web.FocusPage();
    }

    private async Task AtmosAfter(Task rest, string output) { await rest; await Atmos.On(output); }

    /// <summary>It is brought to another place behind its picture, and then has to play again.</summary>
    private async Task<bool> Arrives(WebApp app, Task ready)
    {
        if (await Task.WhenAny(ready, Task.Delay(300)) != ready) _home.Tells("Finding that part…");
        await ready;
        return await _web.Playing(app);
    }

    /// <summary>Not heard while it is brought there. What is opened after it is heard at once.</summary>
    private async Task Unheard(Task ready, int turn)
    {
        _web.Hush(ready);
        while (!ready.IsCompleted && turn == _turn && !_closing) await Task.WhenAny(ready, Task.Delay(100));
        _web.Hush(null, ready);
    }

    private bool _intoPlex; // The film was reached by opening Plex, so its pages come after it and not the home page.
    private void SettleInPlex()
    {
        if (!_intoPlex) return;
        _intoPlex = false;
        if (_stack.Count > 0) _atHome = false;
    }

    // The screen and the sound switch with a moment of black and silence, which a film that goes on in the corner is spared.
    private bool _screenWaits, _soundWaits;
    private void ScreenBack() { if (Together.Corner.Lent) _screenWaits = true; else _ = Hdr.Off(); }
    /// <param name="next">The app that opens now, if any.</param>
    private void SoundBack(WebApp? next = null) { if (Together.Corner.Lent) _soundWaits = true; else SoundGone(next); }
    private void SoundGone(WebApp? next = null)
    {
        _ = Atmos.Off();
        if (next?.Id != "youtube") _ = WebSurround(false); // From one video to the next it stays, or the sound would stop twice.
    }

    private const string WebSound = "web";
    private bool _webSurround;
    /// <summary>A website plays 5.1, or no longer.</summary>
    private Task WebSurround(bool on)
    {
        if (!on && !_webSurround) return Task.CompletedTask;
        _webSurround = on;
        return SurroundOut.Use(WebSound, on);
    }

    private int _looks;
    /// <summary>Finds out whether the sound output can play 5.1, which decides what YouTube is allowed to choose. A receiver may have been switched on since.</summary>
    private async Task LookForSurround()
    {
        var (allowed, turn) = (Settings.AutoSurround, ++_looks);
        var can = await Task.Run(() => SurroundOutput.Default() is { } output && SurroundOutput.Read(output) is var now && (now.On || now.Supported && allowed));
        if (turn == _looks) _web.Surround = can;
    }

    /// <summary>No film is in the corner any more.</summary>
    internal void CornerClosed()
    {
        var (screen, sound) = (_screenWaits, _soundWaits);
        (_screenWaits, _soundWaits) = (false, false);
        if (_closing || _starting || _playback.Active || _web.App is not null) return; // What is in front, or a film that starts now, has set them for itself.
        if (screen) _ = Hdr.Off();
        if (sound) SoundGone();
    }

    /// <summary>The film in the corner takes the whole window again, over whatever is here. False when it is gone.</summary>
    internal async Task<bool> GrowSmall()
    {
        if (!_web.HasSmall && _smallFilm is null) return false;
        var stays = _plugin is not null && PageStays;
        _backToPage = false;
        _escape.Close();
        _upkeep.Close();
        _welcome?.Close(true);
        _whoPage.Close(true);
        _keyboard.Close();
        if (_smallFilm is { } film) return await GrowFilm(film);
        await Together.TellBorder(); // As it looks now, with the mouse on it.
        if (_web.SmallInPage) { Together.Corner.Lift(); _web.Grow(); return true; }
        var turn = ++_turn;
        await _playback.Stop(!_atHome);
        if (_closing || turn != _turn || !_web.HasSmall) return false;
        EndHomeward();
        _atHome = false;
        if (stays) KeepUnder(); else LeavePlugin();
        _backToPage = stays;
        (_screenWaits, _soundWaits) = (false, false);
        Preview.Stop();
        Together.Corner.Lift();
        _web.Grow();
        await Task.Delay(50); // It is in front now. What is behind it can go.
        if (_closing || turn != _turn) return true;
        _ui.Visibility = Visibility.Collapsed;
        _home.Hide();
        if (!_escape.IsOpen) _web.FocusPage();
        return true;
    }

    /// <summary>The app is in front already and can go from one film to another by itself, which is much quicker than its whole page. False when it can't.</summary>
    internal async Task<bool> GoesOnTo(WebApp app, PartyItem item, string url)
    {
        if (_web.App != app || _atHome || _playback.Active || _playback.Ending || _plugin is not null || _home.Covering) return false;
        _escape.Close();
        _keyboard.Close();
        return await _web.GoOn(url, item.Title, item.Picture);
    }

    private PluginApp? _plugin; // The app of a plugin that is open. Its pages lie on the pages of Plex, as many as _homeDepth.

    /// <summary>
    /// Fades the pages in on the card that grows. Meanwhile they are drawn only there and not under the home page too, where nobody sees them. A BitmapCache
    /// would do that as well, but WPF never gives back the graphics memory of one that a VisualBrush has shown: a whole screen for each opening.
    /// </summary>
    private async Task FadeInPages()
    {
        _under.Opacity = 0; // The brush shows the pages all the same.
        try { await _home.FadeIn(new VisualBrush(_plex) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(ViewSize) }); }
        finally { _under.Opacity = 1; }
    }

    /// <summary>
    /// Airplanes, chosen by the person here. It is not a page of its own: the home page with its theme gives way to it. In a party that shares apps it is
    /// asked who it is for.
    /// </summary>
    internal void ChoosePlanes() { if (!Together.OffersApp(PlanesScreen.AppId, PlanesScreen.Title, OpenPlanes)) OpenPlanes(); }

    /// <summary>From anywhere: goes home first.</summary>
    internal async void OpenPlanes()
    {
        if (!Together.MayLeave()) return;
        _escape.Close();
        _upkeep.Close();
        _keyboard.Close();
        if (Flight is not null) return;
        if (!HomeInFront)
        {
            HomeButton();
            // Until the app has shrunk into its card. Whoever goes on to something else meanwhile stays there.
            for (var i = 0; i < 60 && !HomeInFront; i++) await Task.Delay(50);
            if (!HomeInFront) return;
        }
        Preview.Stop();
        _home.OpenPlanes();
    }

    /// <summary>Airplanes, while that is what the person sees.</summary>
    internal PlanesScreen? Flight => _atHome && !_playback.Active && !_web.Active && !_home.Covering ? _home.Sheet as PlanesScreen : null;

    /// <summary>The apps that find something to watch. They have large cards in a row of the home page, under Continue watching, and need nothing else than a line here.</summary>
    internal IReadOnlyList<PluginApp> DoorApps => _doorApps ??= [new(DiscoverScreen.AppId, DiscoverScreen.Card, () => new DiscoverScreen(this)), new(FairScreen.AppId, FairScreen.Card, () => new FairScreen(this)), new(StoreScreen.AppId, StoreScreen.Card, () => new StoreScreen(this)) { Follow = (page, sees) => page is StoreScreen store && store.Follow(sees) }, new(CableScreen.AppId, CableScreen.Card, () => new CableScreen(this))];
    private IReadOnlyList<PluginApp>? _doorApps;

    /// <summary>The arcade, which the theme of that name has a button for. It has no card of its own.</summary>
    internal PluginApp Arcade => _arcade ??= new(ArcadeScreen.AppId, ArcadeScreen.Card, () => new ArcadeScreen(this));
    private PluginApp? _arcade;
    /// <summary>All apps of plugins and those of VibeCast itself that are opened the same way.</summary>
    internal IEnumerable<PluginApp> PageApps => Plugins.Apps.Concat(DoorApps).Append(Arcade);
    internal void ChooseArcade() => OpenApp(null, Arcade);

    /// <summary>Goes to the app of a plugin. Its card grows until its first page takes over.</summary>
    internal async void OpenPlugin(PluginApp app)
    {
        if (!Together.MayLeave()) return;
        _escape.Close();
        _upkeep.Close();
        _welcome?.Close(true);
        _whoPage.Close(true);
        _keyboard.Close();
        if (_plugin == app && !_playback.Active) return;
        var over = _overPage;
        var turn = ++_turn;
        var (crosses, way) = (InApp, InApp ? Hold() : null);
        await StopFor(crosses, turn);
        if (_closing || turn != _turn) { LetGo(way); return; }
        if (!crosses) EndHomeward();
        _ = KeepHome();
        if (over && crosses && _plugin is not null && PageStays) KeepUnder(); else LeavePlugin();
        if (!MusicStaysIn(app)) _ = MusicRests();
        Screen page;
        try { page = app.Open(); }
        catch (Exception e) when (Plugins.Blame(e)) { GoHome(); _home.ShowMessage($"Can't open {app.Look.Name}", e.Message); return; }
        // The arcade behind the home page has these machines in it, so one only goes up to them.
        var walks = !crosses && _atHome && page is ArcadeScreen && _home.GiveWay();
        if (walks) ((ArcadeScreen)page).Out = _home.Backdrop();
        (_atHome, _homeDepth, _plugin) = (false, _stack.Count, app);
        Sounds.Play(Cue.Open);
        Preview.Stop();
        if (_stack.Count > 0) _stack.Peek().Visibility = Visibility.Collapsed;
        _barBox.Visibility = Visibility.Collapsed;
        _stack.Push(page);
        _pages.Children.Add(page);
        FocusBar(false);
        ShowPlex();
        if (crosses)
        {
            _home.Hide();
            if (way is null) Appear(page, 0.97); else _ = Unveil(way, 0, 320);
            return;
        }
        _plex.UpdateLayout();
        if (walks) await ((ArcadeScreen)page).Entered;
        else
        {
            _ = _home.Cover(app);
            await FadeInPages();
        }
        if (turn == _turn) _home.Hide();
    }

    /// <summary>The page in front, when it is one of this app and goes on to that item by itself.</summary>
    internal Screen? PluginTakes(PluginApp app, PartyItem item)
    {
        if (_plugin?.Id != app.Id || _playback.Active || app.Takes is not { } takes || Page is not { } page) return null;
        try { if (!takes(page, item)) return null; }
        catch (Exception e) when (Plugins.Blame(e)) { return null; }
        _escape.Close();
        return page;
    }

    internal PluginApp? AppOfPlugin => _playback.Active || _web.Active ? null : _plugin;
    internal bool AtHome => _atHome;

    /// <summary>Brings up the page of those who follow the host, whatever is here. False when that isn't possible.</summary>
    /// <param name="over">The app of the plugin stays open under it.</param>
    internal async Task<bool> OpenFollow(Screen page, bool over)
    {
        if (!over)
        {
            if (_playback.Active) await _playback.Stop(false);
            if (_web.Active || _plugin is not null) GoHome();
            for (var i = 0; i < 100 && (_web.Active || _plugin is not null || _home.Moving || _home.Covering || _playback.Ending || _playback.Active) && !_closing; i++) await Task.Delay(50);
            if (_web.Active || _playback.Active) return false;
        }
        if (_closing || _stack.Count == 0) return false;
        Open(page);
        return true;
    }

    /// <summary>
    /// Apps of plugins, and pages such as Play for it, whose pages stay as they are while something that was opened from them is in front, with how
    /// many pages lie under each. Back leads to the last one.
    /// </summary>
    private readonly Stack<(PluginApp App, int Depth)> _kept = [];
    /// <summary>Something can be opened over the page in front, which is there again afterwards. Not over a game that runs.</summary>
    private bool PageStays => !_atHome && _stack.Count > 0 && !_playback.Active && !_web.Active && !_stack.Any(p => p.Busy);
    private void KeepUnder()
    {
        if (_plugin is not { } app) return;
        _kept.Push((app, _homeDepth));
        (_plugin, _homeDepth) = (null, 0);
        _ = Hdr.Off();
    }
    private void FromUnder()
    {
        if (_plugin is null && _kept.TryPop(out var was)) // Otherwise it never went.
            (_plugin, _homeDepth) = (was.App, was.Depth);
    }
    /// <summary>From an app to the page it was opened from, such as from a trailer to the page of its title, or from a prize to Play for it.</summary>
    private void BackToPage()
    {
        (_backToPage, _returns) = (false, true);
        SwitchTo(null);
        if (_returns) (_returns, _backToPage) = (false, true); // Nobody may leave now.
    }
    private bool _keep, _returns; // For the next SwitchTo.
    private bool _overPage;
    /// <summary>What this opens stays over the page in front, also when it is a game of a plugin. Back leads here.</summary>
    internal async Task<string?> OverPage(Func<Task<string?>> open) { _overPage = true; try { return await open(); } finally { _overPage = false; } }

    /// <summary>Closes every page of the plugin's app, so that Plex is as it was.</summary>
    /// <param name="id">Only if it belongs to this plugin, which also stops being on the screen.</param>
    /// <param name="screen">Takes the screen out of HDR too.</param>
    internal void LeavePlugin(string? id = null, bool screen = true, bool later = false)
    {
        if ((_plugin ?? (_kept.TryPeek(out var last) ? last.App : null)) is not { } app) return;
        if (id is not null && Plugins.Running.All(r => r.Manifest.Id != id || !r.Apps.Contains(app) && _kept.All(k => !r.Apps.Contains(k.App)))) return;
        var shown = _plugin is not null;
        var depth = _kept.Count > 0 ? _kept.Last().Depth : _homeDepth; // The one that was opened first is the last of a stack.
        _plugin = null;
        _kept.Clear();
        if (!shown) _backToPage = false;
        while (_stack.Count > Math.Max(depth, 0))
        {
            var gone = _stack.Pop();
            if (PutAway(gone, later)) continue;
            try { gone.Close(); } catch (Exception e) { PluginManager.Log(app.Id, $"a page did not close well: {e}"); }
        }
        _homeDepth = 0;
        if (_stack.Count > 0) _stack.Peek().Visibility = Visibility.Visible;
        if (_stack.Count == 1 && _tabs.Count > 0 && _connected) _barBox.Visibility = Visibility.Visible;
        if (screen) _ = Hdr.Off();
        if (id is not null && shown) GoHome(); // What was opened from it goes on.
    }

    /// <summary>Something runs that must not be disturbed.</summary>
    internal bool Undisturbed => _playback.Active || _playback.Ending || _web.Active || Page is { Busy: true };
    /// <summary>For work in the background, see <see cref="IPluginHost.Quiet"/>. Asked on any thread, so it reads nothing that belongs to the interface thread.</summary>
    /// <param name="own">Their pages are fine too, as long as nothing runs there.</param>
    internal bool QuietFor(IReadOnlyCollection<PluginApp> own)
    {
        try
        {
            if (_closing || _playback.Active || _playback.Ending || _web.App is not null && !(Saver.On && _web.Asleep) || _web.HasSmall || _smallFilm is not null || InGame) return false;
            return Saver.On || (_atHome ? _home.Sheet is null : _plugin is { } p && own.Contains(p));
        }
        catch (InvalidOperationException) { return false; } // A page came or went at this moment.
    }
    internal TimeSpan Idle => TimeSpan.FromMilliseconds(Environment.TickCount64 - Math.Max(_lastInput, _made));
    private readonly long _made = Environment.TickCount64; // Starting counts like a press.
    /// <summary>The window is in front, so a game controller is meant for VibeCast. A scripted check never takes anybody's.</summary>
    internal bool TakesDevices => !_closing &&
#if DEBUG
        Dev.Pads && !OverGame.HasScreen ||
#endif
        InFront && !_closing && _devSize is null;

    /// <summary>A button that means the home page. On the home page itself it leaves the settings and goes to the apps.</summary>
    /// <summary>
    /// The Home button of whatever is in somebody's hand. In a party it leads back to that when it is held, and from the home page with a press already.
    /// </summary>
    /// <param name="key">The key of Windows, when it is one, or <paramref name="isDown"/> says whether it is down.</param>
    /// <param name="told">Whoever calls this says when it was let go, with <see cref="MenuHold.Up"/>.</param>
    /// <param name="there">VibeCast was in sight. Otherwise the press only brings it back.</param>
    internal void PressHome(int key = 0, Func<bool>? isDown = null, bool told = false, bool there = true)
    {
        if (key != 0 && MenuHold.Holds(key) || Saver.Wake()) return;
        // Not with the second of two quick presses, which some make to be sure.
        if (Together.Party is not null && there && HomeInFront && !Together.Aim.IsOn && Environment.TickCount64 - Math.Max(_homeSince, _homePressed) > 700 && BackToParty()) return;
        if (Together.Party is null || key == 0 && isDown is null && !told) { HomeButton(); return; }
        MenuHold.Down(HomeButton, key, isDown: isDown, held: BackToParty);
    }
    private long _homeSince, _homePressed;

    private bool BackToParty()
    {
        if (Together.Party is null) return false;
        if (_opening.Arriving || !Together.With && _partys == _turn && (_crossing == _turn || _starting || _home.Covering)) return true;
        if (_home.Covering)
        {
            if (Together.With || Together.Opening) return true; // It is what opens.
            HomeButton(); // The app that opens is left first.
            RejoinFromHome();
            return true;
        }
        if (!MakeWay()) return false;
        Together.Rejoin();
        return true;
    }

    private async void RejoinFromHome()
    {
        var pressed = _homePressed;
        for (var until = Environment.TickCount64 + 3000; !HomeInFront && Environment.TickCount64 < until;) await Task.Delay(30);
        if (HomeInFront && pressed == _homePressed) Together.Rejoin(); // Not when they went on somewhere else.
    }

    /// <summary>VibeCast is in front, and not another program.</summary>
    internal bool Leads => !Aside && (_devSize is not null || InFront);

    internal void HomeButton()
    {
        Together.Aim.Stop();
        _homePressed = Environment.TickCount64;
        _lastInput = Environment.TickCount64;
        if (_closing) return;
        Voice.Cancel();
        Trying.Close();
        Over.Close();
        _upkeep.Close();
        _welcome?.Close();
        _whoPage.Close();
        Together.Talk.Close();
        if (_atHome && !_playback.Active) _home.ToApps();
        GoHome();
    }

    /// <summary>
    /// Takes the keyboard back from a browser that has it although no page is in front. A page that was left while VibeCast was in the
    /// background keeps it, and Windows gives it back to that page later. WPF knows nothing of a browser's focus, so Windows is asked.
    /// </summary>
    private void TakeKeys()
    {
        if (_closing || !IsActive || _web.MayFocus() || GetFocus() == Handle) return;
        _keyLog.Say("The keyboard was elsewhere, and is taken back");
        SetFocus(Handle);
        Keyboard.Focus(this);
    }

    private void ShowPlex()
    {
        _keyboard.Close();
        _web.Leave();
        ScreenBack();
        SoundBack();
        _ui.Visibility = Visibility.Visible;
        Keyboard.Focus(this);
        if (_stack.Count > 0) _stack.Peek().OnShown();
    }

    /// <summary>What the switch in the menu shows. The screen itself takes a few seconds to follow.</summary>
    private bool HdrWanted => _hdrWish ?? Settings.HdrToRestore is not null;
    private bool? _hdrWish;
    private int _hdrAsked;

    private async void SwitchHdr()
    {
        var asked = ++_hdrAsked;
        _hdrWish = !HdrWanted;
        await (_hdrWish == true ? Hdr.On(Display.Device) : Hdr.Off());
        if (asked != _hdrAsked) return; // Pressed again meanwhile.
        _hdrWish = null;
        _escape.Refresh(); // Windows may have refused.
    }

    private void TurnHdrOn()
    {
        _ = Hdr.On(Display.Device);
    }
}
