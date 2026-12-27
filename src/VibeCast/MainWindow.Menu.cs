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

/// <summary>What the menus hold, for whatever is in front.</summary>
public sealed partial class MainWindow
{
    // ---- Escape menu ----

    private void OpenEscape() => OpenEscape(null);
    private void OpenEscape(string? section)
    {
        Trying.Close();
        Over.Close();
        if (_playback.Active)
        {
            _video.PointerVisible = true;
            _playback.MakeRoom(true);
            OpenBar(() => { }, () => _playback.Active ? FilmSection() : null, section); // The film goes on. The bar has a button to pause it.
            return;
        }
        if (_web.App is { } app)
        {
            _keyboard.Close();
            Keyboard.Focus(this);
            _webPaused = null;
            _filtering.Forget();
            LookUnder();
            OpenBar(() => { if (!Typing) _web.FocusPage(); }, () => _web.App is { } a ? WebSection(a) : null, section);
            return;
        }
        _upkeep.MenuOpens();
        if (_atHome && Settings.AutoUpdate && Updates.Possible) Updates.LookUp(); // So that the line about updates knows the newest version.
        OpenBar(() => { }, PageSection, section);
    }

    // ---- What plays under the quick menu ----

    /// <summary>What the menu opens over, for the log. Never which title.</summary>
    internal string Under => _playback.Active ? _playback.OnAir ? "a channel" : "a film" : _web.App is { } app ? app.Name : InGame ? "a game" : _atHome ? "the home page" : "a page";

    /// <summary>Whether the video of the website in front is paused. Null while there is none.</summary>
    private bool? _webPaused;

    /// <summary>Asks the website, which takes a moment to answer.</summary>
    internal async void LookUnder()
    {
        if (_playback.Active || _web.App is not { } app) return;
        _ = _filtering.LookFilter();
        bool? paused = await _web.FilmHere() is { Ended: false } film ? film.Player.Paused : null;
        if (paused == _webPaused || _web.App != app || !_escape.Quick) return;
        _webPaused = paused;
        _escape.Refresh();
    }

    /// <summary>Plays or pauses what is under the menu, which stays. False when there is nothing like that, such as in a game.</summary>
    internal bool PlayPause(Nav key)
    {
        var paused = _playback.Active ? _playback.Paused : _webPaused;
        if (paused is not { } still || _playback is { Active: true, Started: false }) return false;
        if (key == Nav.Play && !still || key == Nav.Pause && still) return true;
        if (_playback.Active) _playback.TogglePause();
        else { _web.OnNav(Nav.PlayPause); _webPaused = !still; Later(); }
        _escape.Refresh();
        return true;

        async void Later() { await Task.Delay(400); LookUnder(); } // The page may have refused, as in a party.
    }

    private IEnumerable<MenuItem> PlayItem => (_playback.Active ? _playback.Started ? _playback.Paused : (bool?)null : _webPaused) is { } paused
        ? [new(paused ? "Play" : "Pause", () => PlayPause(Nav.PlayPause), Then.Stay) { Icon = paused ? MenuIcons.Play : MenuIcons.Pause }] : [];

    private static AppLook Look(WebApp? app) => AppLook.All.First(l => l.App == app);

    private IEnumerable<MenuItem> WebItems(WebApp app)
    {
        foreach (var item in WebSettings(app)) yield return item;
        if (WebHost.CanFilter(app) && Plugins.Filters is { Count: > 0 } filters)
            yield return _filtering.FilterItem(filters, "Adds a visual effect to videos in YouTube, Twitch and Instagram. HDR videos play in SDR while a filter is on. When off, the picture is unchanged.");
        if (Settings.HdrToRestore is not null || Displays.GetHdr(Display.Device) is { Supported: true, On: false })
            yield return new("HDR", SwitchHdr, Then.Stay)
            {
                Icon = MenuIcons.Sun, On = () => HdrWanted, Help = "Websites only offer HDR while the whole screen is in HDR.",
            };
        foreach (var item in PluginLines) yield return item;
    }

    /// <summary>What there is to set for a streaming app. In the menu, because its page lies over all pages of VibeCast.</summary>
    private IEnumerable<MenuItem> WebSettings(WebApp app)
    {
        yield return new("Subtitle appearance", () => { })
        {
            Icon = MenuIcons.Subtitles, Value = () => Settings.Subtitles.Apps ? Settings.Subtitles.Name : $"{app.Name} default", Help = "Size, font and colour for all apps.",
            Sub = () => SubtitleLooks.Menu(() => Settings.Subtitles, SetSubtitles, "").Append(new("Use in streaming apps", () => SetSubtitles(Settings.Subtitles with { Apps = !Settings.Subtitles.Apps }), Then.Stay) { On = () => Settings.Subtitles.Apps, Help = "Turn off to use each app's own subtitle style." }),
        };
        foreach (var o in OptionsPage.Build(this).Where(o => o.Of.Contains(app.Id))) yield return OptionsPage.InMenu(o);
        yield return new("Accounts", () => OwnSettings("Accounts"), Then.Leave) { Icon = MenuIcons.Person, Help = $"Sign out of {app.Name} and other services. Opens on the home page." };
    }

    /// <summary>One of the Plex pages is on.</summary>
    private bool InPlex => Shows && !_atHome && Page is not FollowScreen && _plugin is null && _tabs.Count > 0 && _connected;

    /// <summary>On the home page and the Plex pages.</summary>
    private IEnumerable<MenuItem> PageItems()
    {
        if (Flight is { } planes) foreach (var item in planes.Items()) yield return item;
        if (Page is DiscoverScreen discover) foreach (var item in discover.Items()) yield return item;
        if (Page is FairScreen fair) foreach (var item in fair.Items()) yield return item;
        if (Page is AnimeScreen anime) foreach (var item in anime.Items()) yield return item;
        if (Page is StoreScreen store) foreach (var item in store.Items()) yield return item;
        if (Page is CranePage cranes) foreach (var item in cranes.Items()) yield return item;
        if (Page is CableScreen cable) foreach (var item in cable.Items()) yield return item;
        foreach (var item in OverGame.Lines) yield return item;
        foreach (var item in PluginLines) yield return item;
        var plex = InPlex;
        if (plex && _people.Count > 1) yield return new(Settings.Viewers.Count > 1 ? "Switch Plex user" : "Switch profile", () => { }) { Icon = MenuIcons.Person, Value = () => _who?.Name ?? "", Help = "Choose who is watching on Plex.", Sub = () => PlexPeople(null) };
        if (plex) yield return new("Plex home", _tabs[0].Chip.Activate) { Icon = MenuIcons.Home, Help = "Continue watching and new titles." };
        if (plex && Page is not PlexManageScreen)
        {
            yield return new("Server", () => Open(new PlexManageScreen(this)), Then.Leave) { Icon = SettingsScreen.ServerIcon, Help = "Version, updates and activity of your Plex server." };
            if (OwnsPlex)
            {
                yield return new("Now playing", () => Open(new PlexManageScreen(this, PlexManageScreen.Playing)), Then.Leave) { Icon = MenuIcons.Play, Help = "Who is watching on your server, and in what quality." };
                yield return new("People", () => Open(new PlexManageScreen(this, PlexManageScreen.People)), Then.Leave) { Icon = MenuIcons.People, Help = "Invite people to your server and choose what they can see." };
            }
        }
        if (plex && Page is not PlexListsScreen) yield return new("Playlists", () => Open(new PlexListsScreen(this)), Then.Leave) { Icon = MenuIcons.Episodes, Help = "Your playlists and the collections of your libraries." };
        if (Page is not AppSettingsScreen)
        {
            if (plex) yield return new("Plex settings", () => Open(new AppSettingsScreen("Plex settings", new OptionsPage(this, OptionsPage.OfPlex(this), OpenOver)))) { Icon = MenuIcons.Settings, Help = "Playback, subtitles, picture and sound for Plex." };
            if (PluginHere() is { } running && SettingsScreen.HasSection(running))
                yield return new($"{running.Manifest.Name} settings", () => OpenOver(running.Manifest.Name)) { Icon = MenuIcons.Settings, Help = $"Settings for {running.Manifest.Name}." };
        }
    }

    /// <summary>The newest version, wherever one is. In a game only once it is there, as fetching it would end the game.</summary>
    private IEnumerable<MenuItem> UpdateItems
    {
        get
        {
            if (Updates.Possible && !InGame && !OverGame.Open)
                yield return new("Update VibeCast", _upkeep.UpdateFromMenu, Then.Stay) { Icon = MenuIcons.Update, Value = () => Updates.Brief(_upkeep.Asked) is { Length: > 0 } brief ? brief : Updates.Version, Progress = () => Updates.Share, Help = Upkeep.UpdateHelp + (Together.Party is null ? "" : " You come back to the party.") };
            else if (Updates.Ready) yield return new("Restart to update", _upkeep.RestartToUpdate, Then.Open) { Icon = MenuIcons.Update, Value = () => Updates.ReadyVersion ?? "", Help = "Takes about ten seconds. VibeCast reopens automatically." };
        }
    }

    /// <summary>What plugins do in the background.</summary>
    private IEnumerable<MenuItem> PluginLines => Plugins.Running.SelectMany(p => p.Lines?.Invoke() ?? []);

    private IEnumerable<MenuItem> EndItems
    {
        get
        {
            if (!Updates.Ready && Plugins.Waiting.Count > 0) yield return new("Restart to update plugins", Restart, Then.Leave) { Icon = MenuIcons.Update, Help = $"{string.Join(", ", Plugins.Waiting.Select(m => $"{m.Name} {m.Version}"))} will be installed. VibeCast reopens automatically." };
            yield return new("Exit VibeCast", Close, Then.Leave) { Icon = MenuIcons.Exit };
        }
    }

    /// <summary>The home page and the apps, for the line at the top of the menu.</summary>
    private List<MenuApp> MenuApps()
    {
        var film = _playback.Active;
        var all = new List<MenuApp> { new("VibeCast home", Ui.PanelHigh, Ui.Logo, GoHome, _atHome && !film) };
        // As on the home page. The one in use is there even when it is hidden.
        foreach (var (look, plugin, hidden) in _home.Apps)
        {
            var app = (look as AppLook)?.App;
            var here = plugin is not null ? !film && _plugin == plugin : film ? app is null : !_atHome && _plugin is null && app == _web.App;
            if (here || !hidden) all.Add(new(look.Name, look.Fill(), look.Mark, () => OpenApp(app, plugin), here));
        }
        return all;
    }

    private MenuCard? FilmCard()
    {
        if (_playback.Item is not { } item) return null;
        var (at, length) = _playback.Time;
        var time = length > 0 ? $"{Ui.Time(at)} of {Ui.Time(length)}, ends {DateTime.Now.AddMilliseconds(length - at):t}" : "";
        return Card(item, item.Type == "episode" ? $"S{item.ParentIndex} E{item.Index}  ·  {time}" : time, length > 0 ? (double)at / length : 0);
    }

    /// <summary>A title with its picture, for the top of a menu.</summary>
    public MenuCard Card(PlexItem item, string detail, double progress) => new(item.DisplayTitle, detail,
        (item.Type == "episode" ? item.Thumb ?? item.Art : item.Art ?? item.Thumb) is { } art ? Images.LoadAsync(PlexServer.ImagePath(art, 1280, 720), 1280, CancellationToken.None) : null, progress);

    /// <summary>What there is to do with the film that plays, for both its menus.</summary>
    private IEnumerable<MenuItem> FilmItems(bool playing)
    {
        if (playing) yield return new(_playback.Paused ? "Play" : "Pause", _playback.TogglePause) { Icon = _playback.Paused ? MenuIcons.Play : MenuIcons.Pause };
        var channel = _playback.Air is not null;
        if (channel)
        {
            yield return new("Watch from the beginning", Tv.FromStart) { Icon = MenuIcons.Restart, Help = "Leaves the channel and plays this title from its start. Plex saves your position again." };
            if (Tv.Behind.TotalSeconds > 15) yield return new("Return to live", Tv.ToLive) { Icon = MenuIcons.Next, Value = () => $"{Ui.Duration((long)Tv.Behind.TotalMilliseconds)} behind" };
            if (Tv.HasLast) yield return new("Previous channel", Tv.Last) { Icon = MenuIcons.Previous };
            yield return new("Guide", _playback.GoOut, Then.Leave) { Icon = MenuIcons.Rows, Help = "Every channel, and what is on now and later." };
        }
        if (playing) foreach (var item in Together.Items()) yield return item;
        foreach (var item in PluginLines) yield return item;
        if (playing) foreach (var item in VolumeItem) yield return item;
        if (_playback.Started)
        {
            if (_playback.SubtitleChoices().Count > 0) yield return Tracks("Subtitles", MenuIcons.Subtitles, _playback.SubtitleChoices, "Keyboard shortcut: S.");
            if (_playback.SubtitleChoices().Count > 0)
                yield return new("Subtitle appearance", () => { }) { Icon = MenuIcons.Subtitles, Value = () => Settings.Subtitles.Name, Help = Playback.NextLine, Sub = () => SubtitleLooks.Menu(() => Settings.Subtitles, SetSubtitles, "") };
            if (_playback.AudioChoices().Count > 0) yield return Tracks("Audio", MenuIcons.Sound, _playback.AudioChoices, "Audio tracks in this file.");
            yield return new("Sound mode", () => { })
            {
                Icon = SoundMenu.Icon, Value = () => TitleMenus.Short(Settings.FilmSound.Name), Help = _playback.SoundNow(), Sub = SoundItems,
            };
            yield return new("Audio and subtitle sync", _playback.OpenMenu) { Icon = MenuIcons.Clock, Help = "Adjust the audio or subtitle delay." };
            yield return new("Details", _playback.OpenDetails) { Icon = MenuIcons.Screen, Help = "Resolution, HDR format, audio, bit rate and dropped frames." };
            yield return new("Description", _playback.OpenAbout) { Icon = MenuIcons.About, Help = "Plot summary and cast." };
            if (!_playback.OnAir && _playback.Item?.Chapter is { Count: > 1 }) yield return new("Chapters", _playback.OpenChapters) { Icon = MenuIcons.Episodes };
            if (!_playback.OnAir) yield return new("Start over", _playback.StartAgain) { Icon = MenuIcons.Restart };
        }
        if (Plugins.Filters is { Count: > 0 } filters)
            yield return _filtering.FilterItem(filters, "Adds a visual effect, such as a picture tube or film grain. When off, the picture and HDR are unchanged.");
        if (_playback.IsEpisode && !_playback.OnAir)
        {
            yield return new("Next episode", () => _playback.Jump(1)) { Icon = MenuIcons.Next };
            yield return new("Previous episode", () => _playback.Jump(-1)) { Icon = MenuIcons.Previous };
        }
        yield return new("Plex settings", () => { }) { Icon = MenuIcons.Settings, Help = "Autoplay, skip length and more. Playback stays open.", Sub = () => OptionsPage.Build(this).Where(o => o.Group == OptionsPage.PlayingBack).Select(OptionsPage.InMenu) };
        if (playing) yield return ModeItem;
        if (!Together.Kept && !channel) yield return new("Stop", _playback.GoOut, Then.Leave) { Icon = MenuIcons.Stop, Help = _playback.OnAir ? "" : "Plex saves your position." };

        static MenuItem Tracks(string name, string icon, Func<List<Playback.TrackChoice>> all, string help) => new(name, () => { })
        {
            Icon = icon, Help = help, Value = () => TitleMenus.Short(all().FirstOrDefault(t => t.Current)?.Label ?? "Off"),
            Sub = () => all().Select(t => new MenuItem(t.Label, t.Pick, Current: t.Current) { Radio = true }),
        };
    }

    private IEnumerable<MenuItem> SoundItems()
    {
        if (!_filtering.InCommercials) yield return new("Live preview", () => { _playback.Resume(); _playback.OpenMenu(true); }) { Icon = MenuIcons.Play, Help = "Try sound modes during playback. Left and Right change the mode. It takes a second or two to apply." };
        foreach (var item in SoundMenu.Build(() => Settings.FilmSound, c => { _playback.SetSound(c); SaveSoon(); }, "Plays the original sound. Dolby and DTS are sent unchanged.")) yield return item;
        if (Settings.Passthrough) yield return _playback.ModesForDolby;
    }
    internal const string DolbyHelp = "When on, this PC decodes Dolby and DTS so sound modes can be applied, and Atmos is lost. When off, they are sent unchanged and sound modes don't apply.";

    /// <summary>The page has a window of its own to draw in, as a game has. That lies over everything of WPF, whatever its order.</summary>
    /// <param name="seen">Only one that can be seen now, and not one that is still being filled.</param>
    internal bool DrawsItself(bool seen)
    {
        return Page is { } page && Any(page);

        bool Any(DependencyObject at)
        {
            if (at is HwndHost h) return !seen || h.IsVisible;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++) if (Any(VisualTreeHelper.GetChild(at, i))) return true;
            return false;
        }
    }

    private readonly InputLog _keyLog;

    /// <summary>What a key goes to now, for the log. In the order of <see cref="Dispatch"/>.</summary>
    private string Taker => _opening.Arriving ? "the opening" : Voice.IsOpen ? "the voice search" : _escape.IsOpen ? "the menu" : Trying.IsOpen ? "the filters" : Over.IsOpen ? "the page over it" : _upkeep.List.IsOpen ? "the list of changes" : _whoPage.IsOpen ? "the profiles"
        : _upkeep.Card.IsOpen ? "the card about updates" : _welcome is { IsOpen: true } ? "the welcome" : _keyboard.IsOpen ? "the on-screen keyboard" : Together.Aim.IsOn ? "the crosshair" : Together.Quick.IsOpen ? "the reactions" : Together.Talk.IsOpen ? "the messages"  : _home.Covering ? "an app that is opening" : _web.App is { } web ? web.Name
        : _playback.Active ? "the film" : _atHome ? _home.Sheet?.GetType().Name ?? "home" : _barFocused ? "the bar" : Page?.GetType().Name ?? "no page";

    // What pages and plugins ask for.
    public void ShowChanges(string? at = null) => _upkeep.ShowChanges(at);
    public void ShowPluginNews() => _upkeep.ShowPluginNews();
    public void LookForUpdate() => _upkeep.LookForUpdate();
    public void RestartToUpdate() => _upkeep.RestartToUpdate();
    /// <summary>For a plugin whose new version is waiting. An update of VibeCast goes in along the way.</summary>
    public void Restart() => _upkeep.Restart();

    private System.Windows.Threading.DispatcherTimer? _saveSoon;
    /// <summary>Saves when nothing was changed for a moment, for things that are turned step by step.</summary>
    internal void SaveSoon()
    {
        _saveSoon ??= new(TimeSpan.FromSeconds(1), System.Windows.Threading.DispatcherPriority.Background, (_, _) => { _saveSoon!.Stop(); Settings.Save(); }, Dispatcher);
        _saveSoon.Stop();
        _saveSoon.Start();
    }

    private MenuItem ModeItem => new("Full screen", ToggleFullscreen, Then.Stay) { Icon = MenuIcons.Full, On = () => Fullscreen, Help = "Keyboard shortcut: F11." };

    private void ResumeWeb()
    {
        _web.SetPaused(false);
        _web.FocusPage();
    }

    // ---- Right-click menu ----

    /// <summary>The film keeps playing under this one.</summary>
    /// <summary>The Menu button in a streaming app: what the highlighted title offers, or else VibeCast's own menu.</summary>
    private async void OfferTitleOrMenu()
    {
        var app = _web.App;
        if (await _web.TitleMenu()) return;
        if (_web.Active && _web.App == app && !_home.Covering && !_escape.IsOpen) OpenEscape();
    }

    /// <summary>The menu of a title in a streaming app.</summary>
    private void OfferTitle(WebHost.TitleAsked t)
    {
        if (!_web.Active || _home.Covering || _escape.IsOpen || _keyboard.IsOpen) return;
        Keyboard.Focus(this); // The key that is still held must not reach the page any more.
        ShowMenu(new Point(t.At.X * Root.ActualWidth, t.At.Y * Root.ActualHeight), () =>
        [
            new(t.Begun ? "Resume" : "Play", () => _web.Choose(false), Then.Leave) { Icon = MenuIcons.Play },
            .. Together.ToQueue(t.What),
            new(t.Film ? "Go to film" : "Go to series", () => _web.Choose(true), Then.Leave) { Icon = t.Film ? MenuIcons.About : MenuIcons.Episodes },
            new("VibeCast menu", OpenMenu, Then.Open) { Icon = MenuIcons.Logo, Help = "Other apps, settings and exit." },
        ], t.Title);
    }

    /// <summary>Somebody in a party chose something in a streaming app. Its page waits for the answer.</summary>
    private void AskAbout(WebHost.Film film, Point at, int turn)
    {
        var free = _web.Active && !_home.Covering && !_escape.IsOpen && !_keyboard.IsOpen;
        if (!free || !Together.Offer(Together.Of(film), new(at.X * Root.ActualWidth, at.Y * Root.ActualHeight), () => { _web.Answer(turn, true); _web.FocusPage(); }, () => _web.Answer(turn, false))) _web.Answer(turn, free);
    }

    private void OpenContext(Point at)
    {
        if (!_playback.Active) return;
        if (_escape is { IsOpen: true, AtPointer: false }) { _escape.Close(); return; }
        _playback.CloseTracks();
        _escape.Open(at, () => { }, () => FilmItems(true));
    }

    private bool _connected;

#if DEBUG
    private static readonly bool Welcomes = Environment.GetEnvironmentVariable("VIBECAST_WELCOME") == "1"; // Checks start with an empty folder, and are not about this.
    internal string Welcome => _welcome?.Describe() ?? "no welcome";
#else
    private const bool Welcomes = true;
#endif
}
