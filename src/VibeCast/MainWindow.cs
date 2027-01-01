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

public sealed partial class MainWindow : Window, IShell
{
    private readonly HttpClient _http = PlexAccount.CreateHttpClient();
    private readonly PlexAccount _account;
    private readonly Playback _playback;
    private readonly VideoHost _video = new() { Visibility = Visibility.Hidden };
    private readonly VideoHost _small = new() { Visibility = Visibility.Hidden, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Zoom _zoom = new();
    private readonly Grid _ui = new(), _pages = new(), _plex = new(), _under = new();
    private readonly System.Windows.Shapes.Rectangle _behind = new(); // Beside the pages on a wide screen.
    private readonly System.Windows.Shapes.Rectangle[] _sides = [Middle.Side(true), Middle.Side(false)];
    private Brush? _surrounded;
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly ChipRow _bar = new();
    private readonly FrameworkElement _barBox;
    private readonly Stack<Screen> _stack = [];
    private readonly Size? _devSize;
    private bool _barFocused, _closing, _wasMaximized;
    private Rect? _windowRect; // In screen pixels.
    private readonly Grid _root;
    private readonly PopupMenu _escape;
    private readonly WebHost _web;
    private readonly Launcher _home;
    private readonly WebShelf _shelf = new(System.IO.Path.Combine(Settings.Folder, "continue.json"));
    private readonly WatchHistory _history = new(System.IO.Path.Combine(Settings.Folder, "history.json"));
    private readonly Opening _opening;
    private bool _atHome = true;
    private readonly Controllers _pads;
    private readonly PadHints _padHints;
    private int _homeDepth; // The page that was opened from the home page sits on this many others, and Back from it leads home. 0 for none.
    private int _turn; // Counts changes of app, so that a slow one gives way to a newer one.
    private readonly OnScreenKeyboard _keyboard;
    private readonly Cec _cec;
    private readonly Remotes _remotes = new();
    private readonly VolumeView _volume;
    internal FilterTry Trying => _filtering.Trying;
    internal Filtering Filtering => _filtering;
    internal Upkeep Upkeep => _upkeep;
    internal LesserCopies Lesser { get; }
    void IShell.Ordered(string type, int id, string option) => Lesser.Ordered(type, id, option);
    internal InputLog Log => _keyLog;
    internal bool Welcoming => _welcome is { IsOpen: true };
    private readonly VolumeKeys _volumeKeys;
    private readonly Upkeep _upkeep;
    private readonly Filtering _filtering;
    private readonly PluginWelcome? _welcome; // Only at the first start.
    /// <summary>One of the cards or pages is open that lie over everything of VibeCast's own.</summary>
    internal bool Carded => _upkeep.IsOpen || _whoPage.IsOpen || _welcome is { IsOpen: true };
    private long _lastInput
    {
        get;
        set
        {
            field = value;
            if (!_closing) FirstMove.Press((_atHome || PagesVisible) && !_web.Active && !InGame && !_opening.Arriving && !Saver.On, () => $"on the screen: {Taker}{(ThemeView.Moving ? ", a theme moved" : "")}{(Preview.Playing ? ", a preview played" : "")}");
        }
    }
    private CancellationTokenSource _connecting = new();

    public Settings Settings { get; } = Settings.Load();
    public PluginManager Plugins { get; }
    public ServerLink Link { get; }
    public Together Together { get; }
    /// <summary>The video store of a party.</summary>
    internal StoreParty Shop { get; }
    internal bool Ends => _closing;
    internal bool HasPlex => _connected;
    public IDownloadSource? Downloads => Plugins.Downloads is { Ready: true } d ? d : null;
    public Catalog Catalog { get; } = new();
    public TitleTalk Talk { get; } = new(new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(6) }) { Timeout = TimeSpan.FromSeconds(20), DefaultRequestHeaders = { { "User-Agent", "VibeCast/1.0" } } });
    public PlexOnline Online { get; private set; } = null!;
    public Upcoming Upcoming { get; private set; } = null!;
    public WebShelf Shelf => _shelf;
    /// <summary>What was watched in the streaming apps. It stays on this PC, unless the person allows the assistant plugin to send it.</summary>
    internal WatchHistory Seen => _history;
    /// <summary>What is new and liked among anime, the same for everybody.</summary>
    internal AniList Anime { get; } = new(new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(8), AutomaticDecompression = System.Net.DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(25), DefaultRequestHeaders = { { "User-Agent", "VibeCast/1.0" } } }, System.IO.Path.Combine(Settings.Folder, "anime.json"));
    public PlexServer Server { get; private set; } = null!;
    public ImageLoader Images { get; private set; } = null!;
    public Titles Titles { get; private set; } = null!;
    public Preview Preview { get; }
    public void LookAhead(PlexItem full) => _playback.LookAhead(Server, full);
    public void LookAhead(IEnumerable<PlexItem> titles) => _playback.LookAhead(Server, titles, Titles.Get);
    internal Grid Root => _root;
    /// <summary>The Plex pages are what the person sees.</summary>
    /// <summary>One of VibeCast's own pages is on, and no film, app or game.</summary>
    internal bool Shows => !_playback.Active && _web.App is null && !InGame;
    /// <summary>The home page, with nothing over it.</summary>
    internal bool HomeShows => _atHome && Shows && !Carded && !_home.Sheeted;
    /// <summary>So much of its lower edge the party's characters take.</summary>
    internal double HomeFloor { set => _home.Floor = value; }
    internal bool PagesVisible => !_atHome && _ui.IsVisible && !_playback.Active && !_playback.Ending && WindowState != WindowState.Minimized;
    public double UiScale => _scale.ScaleX;
    internal Playback Playback => _playback;
    /// <summary>The channels of cable TV, which play in the same player.</summary>
    internal CableTv Tv { get; }
    /// <summary>The page in front couldn't do that.</summary>
    internal void SayWrong(string why) { if (!_closing) Open(new MessageScreen("Can't play this", why, ("OK", Back))); }
    internal void HidePointer() => _video.PointerVisible = false;
    internal PopupMenu Escape => _escape;
    /// <summary>A page of a plugin that lies over whatever is on.</summary>
    internal OverPage Over { get; }
    private readonly Grid _over = new();
    /// <summary>Something is on that has a window of its own, which lies over the pages.</summary>
    internal bool NeedsWindow => _playback.Active || _web.Active || Page is { Busy: true };
    internal Finder Guide { get; }
    internal WebHost Web => _web;
    internal Opening Opening => _opening;
    internal Launcher Home => _home;
    internal OnScreenKeyboard WebKeyboard => _keyboard;
    internal Cec Cec => _cec;
    public string CecStatus => _cec.Status;
    public Remotes Remotes => _remotes;
    public Receivers Receivers { get; }
    internal Casting Casting { get; }
    internal VolumeView VolumeView => _volume;
    internal Popups Popups { get; }
    internal VolumeKeys VolumeKeys => _volumeKeys;
    internal OwnVolume OwnVolume { get; }
    /// <summary>VibeCast turns its own volume, and shows it. Over the game of another program that would change nothing, so there it is left to Windows.</summary>
    internal bool TurnsOwn => (_devSize is not null || InFront) && OverGame.Game is null;
    /// <summary>What else can be at the top of the screen, in the middle.</summary>
    internal IEnumerable<Window> AtTop => [Together.Card.Window, _padHints.Window, Trying.Window];
    public RemoteActions RemoteActions { get; }
    public OtherRemotes OtherRemotes { get; }
    internal HelperOffer HelperOffer { get; }
    /// <summary>Buttons that Windows gives to nobody only count here while this window is in front.</summary>
    internal bool TakesButtons => !_closing && (_devSize is not null || InFront);
    public Controllers Controllers => _pads;
    public void AskPad(PadInfo pad) => AskPad(pad, false);
    public VoiceSearch Voice { get; }
    public Speech Speech { get; }
    public Updates Updates { get; }
    public bool Fullscreen { get; private set; }
    /// <summary>The area inside the window frame.</summary>
    public Size ViewSize => new(_root.ActualWidth, _root.ActualHeight);
    /// <summary>The part of it that pages and controls keep to: all of it, or 16:9 in the middle of a wider screen.</summary>
    public Rect Frame => Middle.Beside(ViewSize.Width / UiScale) * UiScale is > 0 and var side ? new(side, 0, ViewSize.Width - 2 * side, ViewSize.Height) : new(ViewSize);
    public DisplayInfo Display => Displays.Of(Handle);
    /// <summary>Every change of Windows HDR goes through here.</summary>
    internal HdrSwitch Hdr { get; }
    /// <summary>And every change of Windows' Atmos setting through here.</summary>
    internal HdrSwitch Atmos { get; }
    /// <summary>And every change between stereo and surround through here.</summary>
    internal SurroundSwitch SurroundOut { get; }
    internal nint Handle => new WindowInteropHelper(this).Handle;

    public MainWindow(Size? devSize = null)
    {
        _devSize = devSize;
        WayHome.WatchStalls(Dispatcher);
        PlexServer.Answered = (what, ms) =>
        {
            TabPace.Answered(ms);
            if (ms >= 1500) InputLog.Note(FormattableString.Invariant($"Plex took {ms:0} ms to answer {what}"));
        };
        Title = "VibeCast";
        Background = Ui.Background;
        (MinWidth, MinHeight) = (640, 360);
        FocusVisualStyle = null;
        UseLayoutRounding = true;
        _account = new PlexAccount(_http, Settings.ClientId);
        Online = new PlexOnline(_http, Settings.ClientId, () => Token);
        var catalog = Online;
#if DEBUG
        if (Environment.GetEnvironmentVariable("VIBECAST_SERVER") is { } dev) (_account, catalog) = (new PlexAccount(_http, Settings.ClientId, dev), new PlexOnline(_http, Settings.ClientId, () => Token, dev)); // The stand-in knows what is coming too.
#endif
        Upcoming = new Upcoming(catalog, System.IO.Path.Combine(Settings.Folder, "upcoming.json"));
        TitleRatings = new TitleRatings(Online, System.IO.Path.Combine(Settings.Folder, "ratings.json"));
        _web = new WebHost(_shelf) { PageScale = _scale, Watched = () => WindowState != WindowState.Minimized && !_closing && Saver is not { On: true }, Speakers = WebSurround, Listens = () => _ = LookForSurround(), Output = SurroundOutput.Tell, Sounds = () => Receivers?.NoteSignal("with a video on YouTube"), History = _history, Viewer = () => Settings.Now, Subtitles = Settings.Subtitles, TitleTheme = Settings.TitleTheme, Ratings = RatingsOn, RatingsOf = (t, ct) => TitleRatings.OfAsync(t, ct) };
        TellRatings();
        Pointer.Watch();
        Hdr = new HdrSwitch(Displays.GetHdr, Displays.SetHdr, () => Settings.HdrToRestore, d => { Settings.HdrToRestore = d; Settings.Save(); }) { Changed = (on, ms) => InputLog.Note($"The screen went {(on ? "into" : "out of")} HDR in {ms} ms") };
        Atmos = new HdrSwitch(SpatialSound.Read, (o, on) => SpatialSound.Write(o, on, Settings), () => Settings.AtmosToRestore, o => { Settings.AtmosToRestore = o; Settings.Save(); }) { SettleMs = 200, Changed = (on, ms) => InputLog.Note($"Atmos went {(on ? "on" : "off")} in {ms} ms") };
        SurroundOut = new SurroundSwitch(new HdrSwitch(SurroundOutput.Read, (o, on) => SurroundOutput.Write(o, on, Settings), () => SurroundOutput.Owed(Settings), o => { Settings.SurroundToRestore = o; Settings.Save(); }) { SettleMs = 300, GiveUpMs = 3500, Changed = (on, ms) => InputLog.Note($"Surround went {(on ? "on" : "off")} in {ms} ms") },
            SurroundOutput.Default, () => Settings.AutoSurround) { Before = MusicRests };
        MusicOut = new HdrSwitch(SurroundOutput.ReadMusic, (o, on) => SurroundOutput.WriteMusic(o, on, Settings), () => SurroundOutput.OwedMusic(Settings), o => { Settings.MusicToRestore = o; Settings.Save(); }) { SettleMs = 300, GiveUpMs = 3500, Changed = (on, ms) => InputLog.Note($"The sound output went {(on ? "to" : "back from")} the format of music in {ms} ms") };

        // Plex in its own colour, before the pages of the server.
        var mark = AppLook.All[0].Mark(40);
        foreach (var part in ((Canvas)mark.Child).Children.OfType<System.Windows.Shapes.Path>()) part.Fill = Ui.Accent;
        var plex = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 34, 0), IsHitTestVisible = false, Children = { mark, Ui.Label("Plex", 34, bold: true).Margin(4, 0, 0, 4) } };
        var tabs = new ScrollViewer
        {
            Content = _bar, Focusable = false,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        DockPanel.SetDock(plex, Dock.Left);
        _barBox = new Border { Padding = new Thickness(70, 34, 70, 12), Background = Brushes.Transparent, Visibility = Visibility.Collapsed, Child = new DockPanel { Children = { plex, tabs } } }; // The wheel works on all of it.
        _bar.Clicked += () => FocusBar(true);
        _barBox.PreviewMouseWheel += OnBarWheel;
        _tabTimer.Tick += (_, _) => SettleTab();
        _ui.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _ui.RowDefinitions.Add(new RowDefinition());
        _ui.Children.Add(_barBox);
        Grid.SetRow(_pages, 1);
        _ui.Children.Add(_pages);
        _ui.LayoutTransform = _scale;
        _ui.Visibility = Visibility.Collapsed;
        Link = new ServerLink(Settings, PlexAddressesAsync);
        _home = new Launcher(this, a => OpenApp(a, null), _shelf, p => Choose(Together.Of(p), () => SwitchTo(WebApp.All.First(a => a.Id == p.App), p), (long)(p.At * 1000)), p => OpenApp(null, p)) { LayoutTransform = _scale };
        OwnPresets.Start(Settings.FilterPresets, all => { Settings.FilterPresets = all; Settings.Save(); });
        Plugins = new PluginManager(this);
        _keyLog = new InputLog(() => Handle, () => $"on the screen: {Taker}{(_web.App is null ? "" : ", web=yes")}{(WindowState == WindowState.Minimized ? ", minimised" : "")}");
        _remotes.Helper.Waited += _keyLog.Waited;
        _upkeep = new Upkeep(this, _scale);
        Lesser = new LesserCopies(this);
        _whoPage = new WhoPage(this) { LayoutTransform = _scale };
        _opening = new Opening(this) { LayoutTransform = _scale, Visibility = Visibility.Collapsed };
        _behind.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(Visibility)) { Source = _ui });
        _plex.Children.Add(_behind);
        _plex.Children.Add(_ui);
        foreach (var side in _sides)
        {
            Grid.SetRowSpan(side, 2);
            Panel.SetZIndex(side, 2);
            _ui.Children.Add(side);
        }
        _pages.LayoutUpdated += (_, _) => Surround();
        _under.Children.Add(_plex);
        _over.LayoutTransform = _scale;
        Content = _root = new Grid { Children = { _video, _under, _home, _zoom, _small, _web, _over, _whoPage, _upkeep.Card, _upkeep.List, _opening } };
        Panel.SetZIndex(_barBox, 1); // Artwork of the page reaches up behind the bar.
        Preview = new Preview(this, _small);
        _small.Clicked += () =>
        {
            if (_escape!.IsOpen) _escape.Close();
            else if (PagesVisible && _stack.Count > 0) _stack.Peek().OnNav(Nav.Play);
        };

        _playback = new Playback(this, _video, Settings);
        _playback.Tv = Tv = new CableTv(this);
        _playback.Finished += OnFinished;
        _playback.PictureReady += ShowFilm;
        _playback.Leaving = LeaveFilm;
        _playback.Lends = film => !_closing && WindowState != WindowState.Minimized && _video is { IsVisible: true } && Together!.Lends(film);
        _playback.Shrinking = ShrinkFilm;
        _playback.Left += (film, at) => _leftAt = (film, at);
        Toys.Loud = () => !Settings.PartySounds || _playback.SendsSound ? null : _devSize is null ? 1 : 0; // A check is silent.
        Toys.WithPopups = () => _playback.SendsSound ? null : _devSize is null ? 1 : 0;
        ArcadeSound.May = () => _playback.SendsSound ? null : _devSize is null;
        ArcadeSound.Output = () => _playback.Active ? Settings.AudioDevice : null;
        Toys.InStore = () => !Settings.StoreSounds || _playback.SendsSound ? null : _devSize is null ? 1 : 0;
        Toys.Output = () => _playback.Active ? Settings.AudioDevice : null;
        Sounds.Allowed = () => Settings.Sounds && !_playback.Active && _devSize is null; // Never over a film, which may have the sound output to itself.
        Updates = new Updates(Settings, () => _playback.Active || _playback.Ending || _web.Active || Page is { Busy: true });
        _upkeep.Begin();
        Lesser.Begin();
        _escape = new PopupMenu(this);
        Theming.Over = () => _playback.Active || InGame || _web.App is not null || _escape.Abroad;
        _escape.Gone += () => _playback.MakeRoom(false);
        Updates.Changed += () => _escape.Refresh();
        _keyboard = new OnScreenKeyboard(this, _web);
        _keyboard.Closed += _web.FocusPage;
        Together = new Together(this, Link, _shelf);
        Connecting = new(this);
        Shop = new StoreParty(this);
        Together.Changed += () => { TellParty(); _home.BuildChips(); _escape.Refresh(); };
        Together.Aim.Closed += () => { if (_web.Active && !_home.Covering && !_escape.IsOpen && !Typing) _web.FocusPage(); };
        Together.Quick.Closed += () => { if (!Together.Aim.IsOn && _web.Active && !_home.Covering && !_escape.IsOpen) _web.FocusPage(); };
        Together.Talk.Closed += () => { if (_web.Active && !_home.Covering) _web.FocusPage(); };
        _playback.MayGoOn = () => !Together.HasNext;
        (_playback.Fixed, _playback.Refused, _playback.Asks) = (() => Together.Fixed, Together.Refused, Together.OfferNext);
        _web.Barred += Together.Refused;
        _web.PausedHeld += Together.PauseHeld;
        _playback.Stays = Together.Keeps;
        _web.Stays += () => Together.Keeps();
        _playback.Follows = () => Together.HasNext;
        _web.MayFocus = () => _web.Active && !_web.InTrouble && !_home.Covering && !_escape.IsOpen && !Typing && !Together.Quick.IsOpen && !Together.Aim.IsOn && Over is not { IsOpen: true } && Trying is not { IsOpen: true } && Saver is not { On: true };
        Speech = new Speech(_http);
        Casting = new Casting(this);
        Receivers = new Receivers(Settings) { Resting = () => Aside || Saver!.On };
        Receivers.Changed += () => { HoldVolumeKeys(); _escape.Refresh(); };
        _volume = new VolumeView(this, Receivers, OwnVolume = new OwnVolume(Dispatcher, Settings, () => _playback.Active ? Settings.AudioDevice : null));
        Receivers.SoundIsHere = () => OwnVolume.IsReceivers;
        Receivers.Changed += () => { OwnVolume.Refresh(); TellVolume(); };
        var there = false;
        OwnVolume.Moved += () =>
        {
            // The TV or the receiver was switched on. Sometimes the receiver then stays silent until it is restarted.
            if (OwnVolume.IsReceivers && !there) Receivers.NoteSignal("after its sound output came", 8000);
            there = OwnVolume.IsReceivers;
        };
        OwnVolume.Moved += () => { HoldVolumeKeys(); _escape.Refresh(); TellVolume(); };
        OwnVolume.Turned += (_, _) => { SaveSoon(); _escape.Refresh(); TellVolume(); };
        TellVolume();
        _filtering = new Filtering(this);
        Over = new OverPage(this, _over);
        Over.Closed += () => { _uncovered = Environment.TickCount64; if (_web.Active && !_home.Covering && !_escape.IsOpen && !Typing) _web.FocusPage(); };
        Guide = new Finder(this);
        Popups = new Popups(this);
        _volumeKeys = new VolumeKeys(Receivers, OwnVolume, () => _closing || RemoteActions!.Trying || Saver!.Wake());
        Application.Current.Activated += (_, _) => HoldVolumeKeys();
        Application.Current.Deactivated += (_, _) => { HoldVolumeKeys(false); _steam!.Left(); };
        SourceInitialized += (_, _) => _steam!.Window = Handle;
        MenuHold = new MenuHold(HoldMenu);
        RemoteActions = new RemoteActions(this, _remotes);
        OtherRemotes = new OtherRemotes(this, _remotes);
        HelperOffer = new HelperOffer(this);
        const string Reconnecting = "Remote reconnecting";
        _remotes.Broke += () =>
        {
            if (_closing || InHand.With != Hand.Remote || Saver!.On || Together.Note.IsOpen) return; // Nobody misses it, or something that can be answered is there.
            Together.Note.Show(null, Reconnecting, "Its Bluetooth connection was interrupted.", MenuIcons.Remote, stays: TimeSpan.FromSeconds(20));
        };
        _remotes.Back += () => { if (Together.Note.IsOpen && Together.Note.Title == Reconnecting) Together.Note.Close(); };
        Voice = new VoiceSearch(this, _remotes, RemoteActions, Speech);
        OverGame = new OverGame(this, () => MayCover);
        _pads = new Controllers(() => _padsOn, OnPad)
        {
            Listens = () => !_closing && KeepsLogo && OverGame.HasScreen,
            Between = () => !_closing && Settings.PadsMove && !OverGame.HasScreen && OverGame.Between,
            LogoDown = () =>
            {
                if (OverGame.HasScreen) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Send, () => { if (_closing || !OverGame.HasScreen) return; OverGame.Show(); if (MayHold) _steam!.Hold(); });
                else if (KeepsLogo && MayHold) _steam!.Hold();
            },
        };
        _steam = new SteamAway(() => { if (_steam!.OverGame) { OverGame.Again(); return; } Program.LightScreen(); Activate(); }, () => HoldVolumeKeys()) { GameInFront = () => OverGame.HasScreen };
        PadLooks.Set(Settings.PadLooks);
        PadLooks.Changed += () => { if (InHand.With == Hand.Controller && _lastPad is { } p) InHand.Take(Hand.Controller, p.Style); };
        if (Settings.RemoteLast || Program.FromRemote) InHand.Take(Hand.Remote, holds: Settings.RemoteHolds || Program.FromRemote);
        var hand = InHand.With;
        InHand.Changed += () => { if (InHand.With != hand) InputLog.Note($"In use now: {hand = InHand.With}"); }; // Tells the presses of a remote from those of a controller.
        InHand.Changed += () => { if (InHand.With is Hand.Remote or Hand.Keyboard) (Settings.RemoteLast, Settings.RemoteHolds) = (InHand.With == Hand.Remote, InHand.Holds); }; // Saved when VibeCast ends.
        _padHints = new PadHints(this);
        Saver = new Saver(this, _root);
        _cec = new Cec(key => { if (!_closing && !Aside) { InHand.Take(Hand.Remote); Dispatch(key); } }, MenuHold);
        _web.FocusTaken += TakeKeys;
        _web.OthersPlay = () => Together.Corner.Protected;
        _web.KeyboardWanted += (label, kind) => { if (_escape.IsOpen || _home.Covering) return; Keyboard.Focus(this); _keyboard.Open(label, kind, Settings.Unprotect(Settings.ProtectedEmail)); };
        _web.EmailUsed += email => { Settings.ProtectedEmail = Settings.Protect(email); Settings.Save(); };
        _web.BackAtStart += () =>
        {
            if (_backToPage) BackToPage(); else GoHome();
        };
        _web.HomeWanted += GoHome;
        _web.SubtitleSizeWanted += size => SetSubtitles(Settings.Subtitles with { Size = size });
        _web.TitleMenuWanted += OfferTitle;
        _web.Asked += AskAbout;
        _web.VolumeWanted += (at, way) =>
        {
            if (!_web.Active || _home.Covering || _escape.IsOpen || OwnVolume.IsReceivers) return;
            if (way != 0) { OwnVolume.Press(way); return; }
            Keyboard.Focus(this); // The key that is still held must not reach the page any more.
            OpenVolumeAt(new Point(at.X * Root.ActualWidth, at.Y * Root.ActualHeight));
        };
        _web.MenuWanted += () => { if (_web.Active && !_home.Covering && !_escape.IsOpen) OpenEscape(); };
        _web.Failed += why => { GoHome(); _home.ShowMessage("Can't open this app", why); };
        _video.Clicked += () => { if (_escape.IsOpen) _escape.Close(); else _playback.OnClick(); };
        _video.DoubleClicked += ToggleFullscreen;
        _video.RightClicked += OpenContext;
        _playback.RightClicked += OpenContext;
        Deactivated += (_, _) => { if (_escape.AtPointer) _escape.Close(); };

        var rights = new PluginRights(Link, () => Plugins.Running.Where(p => p.Permissions is not null).Select(p => (p.Manifest.Id, p.Permissions!)));
        Link.Changed += rights.Look;
        Plugins.Added += rights.Look;
        Plugins.Added += () => { _home.PluginsChanged(Plugins.Apps); _escape.Refresh(); };
        Plugins.FiltersChanged += () => { _playback?.UseFilter(); _filtering.UseWebFilter(); };
        _web.FilterFailed += _filtering.FilterFailed;
        // Not when only the settings could not be read, for then this is nobody new.
        if (!Settings.Existed && !Settings.AnyFile && Plugins.Installed.Count == 0) Settings.WelcomeDue = true;
        _home.Doors = DoorApps;
        _home.PluginsChanged(Plugins.Apps);
        Plugins.Start();
        _upkeep.NotePlugins();
        if (Settings.WelcomeDue && Welcomes)
        {
            _ = Plugins.Refresh(); // While the opening plays.
            _welcome = new PluginWelcome(Plugins, layer => _home.LogoOn(layer), (title, text) => Together.Note.Show(null, title, text, MenuIcons.Plugin),
                () => { Settings.WelcomeDue = false; Settings.Save(); _ = Plugins.BringIncluded(); }, () => { _home.Enter(); PrepareWeb(); }) { LayoutTransform = _scale };
            _root.Children.Insert(_root.Children.IndexOf(_opening), _welcome);
        }

        // Everything is laid out for a screen 1080 units high, then scaled. On wide screens it stays 16:9, in the middle.
        _root.SizeChanged += (_, e) =>
        {
            ForgetHome();
            Uncover();
            _scale.ScaleX = _scale.ScaleY = Math.Max(0.2, e.NewSize.Height / 1080);
            var beside = Middle.Beside(e.NewSize.Width / UiScale);
            _ui.MaxWidth = beside > 0 ? Middle.Width : double.PositiveInfinity;
            _ui.SetValue(Middle.BesideProperty, beside);
            foreach (var side in _sides) side.Visibility = beside > 0 ? Visibility.Visible : Visibility.Collapsed;
            Preview.Stop(); // Its place has moved.
            Reposition();
        };
        LocationChanged += (_, _) => Reposition();
        SourceInitialized += (_, _) =>
        {
            HwndSource.FromHwnd(Handle)!.AddHook(Hook);
            var dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, 4);
            var d = _devSize is null ? Displays.Choose(Settings.Display) : Displays.Choose(null);
            SetWindowPos(Handle, 0, d.X, d.Y, d.Width / 2, d.Height / 2, 0x14); // Onto the chosen display first.
            ApplyMode(Settings.Fullscreen);
            if (Curtain.JustUpdated || Rescue.TookOver) return; // The update screen leads into the page by itself, and after a crash nobody wants to wait.
            _opening.Visibility = Visibility.Visible;
            _opening.Prepare();
        };
        Activated += (_, _) => OverGame.InFront();
        Activated += (_, _) => { if (_web.Active && !_home.Covering && !_escape.IsOpen && !Typing) _web.FocusPage(); else { Keyboard.Focus(this); Dispatcher.BeginInvoke(TakeKeys); } }; // Windows only now gives the keyboard back to whatever had it last.
        Loaded += (_, _) =>
        {
            _ = Hdr.Off(); // Left on only if the last run was cut short.
            _ = Atmos.Off();
            _ = SurroundOut.End();
            _ = MusicOut.Off();
            _ = LookForSurround();
            Connect();
            Link.Start();
            if (_devSize is null) // A scripted check must not switch the TV over, or take somebody's remote.
            {
                _pads.Start();
                _cec.Refresh(Settings.CecInput);
                _remotes.Helper.Set(Settings.HomeStarts, Settings.RemoteWakes);
                _remotes.Start(Handle);
                var screen = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"); // Whether the display is on.
                RegisterPowerSettingNotification(Handle, ref screen, 0);
                if (Program.FromRemote) ComeForward(true);
                if (Settings.VoiceSearch) Speech.Fetch();
            }
            Receivers.Start();
            Casting.Start();
            CardMemory.Watch(InputLog.Note);
            KeepLean();
            Task.Run(ImageLoader.TrimDisk);
            if (Watching.Last is { } last) Task.Run(last.Tidy);
            WarmBar();
        };
        ContentRendered += async (_, _) => // Not before, or the first frames of the movement are lost.
        {
            // Not after a restart that nobody asked who it was for, such as for an update.
            var asks = Settings.AskWho && Settings.Viewers.Count > 1 && _opening.Arriving;
            void Enter() { if (!_atHome || _playback.Active || _closing) return; if (_welcome is not null) _welcome.Open(); else if (asks) _whoPage.Open(entered: () => { _home.Enter(); PrepareWeb(); }); else { _home.Enter(); PrepareWeb(); } }
            if (!_opening.Arriving) { Enter(); GoBack(); return; }
            _home.ShowsLogo = false; // Until the flying one lands on it.
            if (_welcome is not null) _welcome.ShowsLogo = false;
            await _opening.Arrive(() => _home.LogoOn(_opening), Enter);
            _home.ShowsLogo = true;
            if (_welcome is not null) _welcome.ShowsLogo = true;
        };
        ContentRendered += (_, _) => Dispatcher.BeginInvoke(Curtain.Leave, System.Windows.Threading.DispatcherPriority.Background);
        Closing += OnClosing;
        ComponentDispatcher.ThreadFilterMessage += OnMessage;
    }
}
