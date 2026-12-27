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
    internal FilterTry Trying { get; }
    private readonly VolumeKeys _volumeKeys;
    private readonly UpdateNotice _notice;
    private readonly ChangesPage _changes;
    private readonly PluginWelcome? _welcome; // Only at the first start.
    /// <summary>One of the cards or pages is open that lie over everything of VibeCast's own.</summary>
    private bool Carded => _changes.IsOpen || _notice.IsOpen || _whoPage.IsOpen || _welcome is { IsOpen: true };
    private List<News> _brought = []; // What the update that was just put in brought, until it has been shown.
    private readonly System.Windows.Threading.DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _noticed;
    private long _lastInput
    {
        get;
        set
        {
            field = value;
            if (!_closing) FirstMove.Press((_atHome || PagesVisible) && !_web.Active && !InGame && !_opening.Arriving && !Saver.On, () => $"on the screen: {Taker}{(ThemeView.Moving ? ", a theme moved" : "")}{(Preview.Playing ? ", a preview played" : "")}");
        }
    }
    private bool _restart;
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
    internal VolumeView VolumeView => _volume;
    internal VolumeKeys VolumeKeys => _volumeKeys;
    internal OwnVolume OwnVolume { get; }
    /// <summary>VibeCast turns its own volume, and shows it. Over the game of another program that would change nothing, so there it is left to Windows.</summary>
    internal bool TurnsOwn => (_devSize is not null || InFront) && OverGame.Game is null;
    /// <summary>What else can be at the top of the screen, in the middle.</summary>
    internal IEnumerable<Window> AtTop => [Together.Card.Window, _padHints.Window, Trying.Window];
    public RemoteActions RemoteActions { get; }
    public OtherRemotes OtherRemotes { get; }
    /// <summary>Buttons that Windows gives to nobody only count here while this window is in front.</summary>
    internal bool TakesButtons => !_closing && (_devSize is not null || InFront);
    public Controllers Controllers => _pads;
    public void AskPad(PadInfo pad) => AskPad(pad, false);
    public VoiceSearch Voice { get; }
    public Speech Speech { get; }
    public Updates Updates { get; }
    internal UpdateNotice Notice => _notice;
    internal ChangesPage ChangesOpen => _changes;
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
#if DEBUG
        if (Environment.GetEnvironmentVariable("VIBECAST_SERVER") is { } dev) _account = new PlexAccount(_http, Settings.ClientId, dev);
#endif
        TitleRatings = new TitleRatings(Online, System.IO.Path.Combine(Settings.Folder, "ratings.json"));
        _web = new WebHost(_shelf) { PageScale = _scale, Watched = () => WindowState != WindowState.Minimized && !_closing && Saver is not { On: true }, Speakers = WebSurround, Listens = () => _ = LookForSurround(), Output = SurroundOutput.Tell, History = _history, Viewer = () => Settings.Now, Subtitles = Settings.Subtitles, TitleTheme = Settings.TitleTheme, Ratings = RatingsOn, RatingsOf = (t, ct) => TitleRatings.OfAsync(t, ct) };
        TellRatings();
        Pointer.Watch();
        Hdr = new HdrSwitch(Displays.GetHdr, Displays.SetHdr, () => Settings.HdrToRestore, d => { Settings.HdrToRestore = d; Settings.Save(); }) { Changed = (on, ms) => InputLog.Note($"The screen went {(on ? "into" : "out of")} HDR in {ms} ms") };
        Atmos = new HdrSwitch(SpatialSound.Read, (o, on) => SpatialSound.Write(o, on, Settings), () => Settings.AtmosToRestore, o => { Settings.AtmosToRestore = o; Settings.Save(); }) { SettleMs = 200, Changed = (on, ms) => InputLog.Note($"Atmos went {(on ? "on" : "off")} in {ms} ms") };
        SurroundOut = new SurroundSwitch(new HdrSwitch(SurroundOutput.Read, (o, on) => SurroundOutput.Write(o, on, Settings), () => SurroundOutput.Owed(Settings), o => { Settings.SurroundToRestore = o; Settings.Save(); }) { SettleMs = 300, GiveUpMs = 3500, Changed = (on, ms) => InputLog.Note($"Surround went {(on ? "on" : "off")} in {ms} ms") },
            SurroundOutput.Default, () => Settings.AutoSurround);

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
        _notice = new UpdateNotice(RestartNow, ShowNews) { LayoutTransform = _scale };
        _changes = new ChangesPage { LayoutTransform = _scale };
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
        Content = _root = new Grid { Children = { _video, _under, _home, _zoom, _small, _web, _over, _whoPage, _notice, _changes, _opening } };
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
        ArcadeSound.May = () => _playback.SendsSound ? null : _devSize is null;
        ArcadeSound.Output = () => _playback.Active ? Settings.AudioDevice : null;
        Toys.InStore = () => !Settings.StoreSounds || _playback.SendsSound ? null : _devSize is null ? 1 : 0;
        Toys.Output = () => _playback.Active ? Settings.AudioDevice : null;
        Sounds.Allowed = () => Settings.Sounds && !_playback.Active && _devSize is null; // Never over a film, which may have the sound output to itself.
        Updates = new Updates(Settings, () => _playback.Active || _playback.Ending || _web.Active || Page is { Busy: true });
        _brought = Brought();
        Updates.Changed += () => { if (Updates.Ready) _noticeTimer.Start(); };
        Updates.Changed += TellChanges;
        Updates.Started += ShowArriving;
        _noticeTimer.IsEnabled = Updates.Ready || _brought.Count > 0;
        _noticeTimer.Tick += (_, _) => OfferUpdate();
        _escape = new PopupMenu(this);
        Theming.Over = () => _playback.Active || InGame || _web.App is not null || _escape.Abroad;
        _escape.Gone += () => { _updating = false; _playback.MakeRoom(false); }; // It goes on arriving, and the card offers it.
        Updates.Changed += () => _escape.Refresh();
        _keyboard = new OnScreenKeyboard(this, _web);
        _keyboard.Closed += _web.FocusPage;
        Together = new Together(this, Link, _shelf);
        Shop = new StoreParty(this);
        Together.Changed += () => { TellParty(); _home.BuildChips(); _escape.Refresh(); };
        Together.Aim.Closed += () => { if (_web.Active && !_home.Covering && !_escape.IsOpen && !Typing) _web.FocusPage(); };
        Together.Quick.Closed += () => { if (!Together.Aim.IsOn && _web.Active && !_home.Covering && !_escape.IsOpen) _web.FocusPage(); };
        Together.Talk.Closed += () => { if (_web.Active && !_home.Covering) _web.FocusPage(); };
        _playback.MayGoOn = () => !Together.HasNext;
        (_playback.Fixed, _playback.Refused, _playback.Asks) = (() => Together.Fixed, Together.Refused, Together.OfferNext);
        _web.Barred += Together.Refused;
        _playback.Stays = Together.Keeps;
        _web.Stays += () => Together.Keeps();
        _playback.Follows = () => Together.HasNext;
        _web.MayFocus = () => _web.Active && !_web.InTrouble && !_home.Covering && !_escape.IsOpen && !Typing && !Together.Quick.IsOpen && !Together.Aim.IsOn && Over is not { IsOpen: true } && Trying is not { IsOpen: true } && Saver is not { On: true };
        Speech = new Speech(_http);
        Receivers = new Receivers(Settings) { Resting = () => Aside || Saver!.On };
        Receivers.Changed += () => { HoldVolumeKeys(); _escape.Refresh(); };
        _volume = new VolumeView(this, Receivers, OwnVolume = new OwnVolume(Dispatcher, Settings, () => _playback.Active ? Settings.AudioDevice : null));
        Receivers.SoundIsHere = () => OwnVolume.IsReceivers;
        Receivers.Changed += () => { OwnVolume.Refresh(); TellVolume(); };
        OwnVolume.Moved += () => { HoldVolumeKeys(); _escape.Refresh(); TellVolume(); };
        OwnVolume.Turned += (_, _) => { SaveSoon(); _escape.Refresh(); TellVolume(); };
        TellVolume();
        Trying = new FilterTry(this);
        Over = new OverPage(this, _over);
        Over.Closed += () => { _uncovered = Environment.TickCount64; if (_web.Active && !_home.Covering && !_escape.IsOpen && !Typing) _web.FocusPage(); };
        Guide = new Finder(this);
        _volumeKeys = new VolumeKeys(Receivers, OwnVolume, () => _closing || RemoteActions!.Trying || Saver!.Wake());
        Application.Current.Activated += (_, _) => HoldVolumeKeys();
        Application.Current.Deactivated += (_, _) => { HoldVolumeKeys(false); _steam!.Left(); };
        SourceInitialized += (_, _) => _steam!.Window = Handle;
        MenuHold = new MenuHold(HoldMenu);
        RemoteActions = new RemoteActions(this, _remotes);
        OtherRemotes = new OtherRemotes(this, _remotes);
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

        Plugins.Added += () => { _home.PluginsChanged(Plugins.Apps); _escape.Refresh(); };
        Plugins.Changed += () => { if (PluginsToTell is not null) _noticeTimer.Start(); };
        Plugins.FiltersChanged += () => { _playback?.UseFilter(); UseWebFilter(); };
        _web.FilterFailed += FilterFailed;
        // Not when only the settings could not be read, for then this is nobody new.
        if (!Settings.Existed && !Settings.AnyFile && Plugins.Installed.Count == 0) Settings.WelcomeDue = true;
        _home.Doors = DoorApps;
        _home.PluginsChanged(Plugins.Apps);
        Plugins.Start();
        NotePlugins();
        if (Settings.WelcomeDue && Welcomes)
        {
            _ = Plugins.Refresh(); // While the opening plays.
            _welcome = new PluginWelcome(Plugins, layer => _home.LogoOn(layer), (title, text) => Together.Note.Show(null, title, text, MenuIcons.Plugin),
                () => { Settings.WelcomeDue = false; Settings.Save(); }, () => { _home.Enter(); PrepareWeb(); }) { LayoutTransform = _scale };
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
        Activated += (_, _) => { if (_web.Active && !_home.Covering && !_escape.IsOpen && !Typing) _web.FocusPage(); else { Keyboard.Focus(this); Dispatcher.BeginInvoke(TakeKeys); } }; // Windows only now gives the keyboard back to whatever had it last.
        Loaded += (_, _) =>
        {
            _ = Hdr.Off(); // Left on only if the last run was cut short.
            _ = Atmos.Off();
            _ = SurroundOut.End();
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
            CardMemory.Watch(InputLog.Note);
            KeepLean();
            Task.Run(ImageLoader.TrimDisk);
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
        Closing += async (_, e) =>
        {
            if (_closing) return;
            RememberWindow();
            Settings.Save();
            e.Cancel = true;
            _closing = true;
            _steam.Stop();
            Saver.Leave();
            Saver.Close();
            Voice.Cancel();
            HoldVolumeKeys(false);
            _volume.Close();
            Receivers.Stop();
            Link.Stop();
            Together.Close();
            _remotes.Shutdown();
            _pads.Dispose();
            _keyboard.Close();
            foreach (var page in _stack) page.OnLeaving();
            string[]? updated = null;
            if (_restart && Updates.ReadyVersion is { } version)
            {
                GetWindowRect(Handle, out var r);
                updated = await Curtain.Show(new Rect(r.L, r.T, r.R - r.L, r.B - r.T), Fullscreen && _devSize is null, version);
            }
            if (!_restart && WindowState != WindowState.Minimized) await FadeOut();
            foreach (var page in _stack) page.Close(); // A game saves where it is.
            Plugins.Stop();
            if (!_restart || updated is not null) Hide(); // Without the update screen, this one stays up for as long as it can.
            await Together.Corner.Shutdown();
            _web.SilenceAll();
            await OwnVolume.Stop();
            await _web.Shutdown();
            KeptProfiles.ReleaseAll();
            await Task.WhenAll(_playback.Shutdown(), _cec.Shutdown());
            await Task.WhenAll(Hdr.Off(), Atmos.Off(), SurroundOut.End()); // Last, so nothing is still drawing in HDR.
            Updates.ApplyAfterExit(_restart, updated);
            Close();
        };
    }

    /// <summary>The closing animation. Websites, films and menus are windows of their own, which would lie over it.</summary>
    private async Task FadeOut()
    {
        var covered = _web.Active || _playback.Active;
        Trying.Close();
        Over.Close();
        _escape.Vanish();
        Preview.Stop();
        Uncover();
        _web.Leave();
        _playback.Leave();
        _video.Visibility = Visibility.Hidden;
        await _opening.Leave(covered);
    }

    // ---- Full screen and window ----

    /// <summary>The area full screen fills. Scripted checks use a smaller one, so they never cover the desktop.</summary>
    private Rect FullArea()
    {
        var d = Display;
        if (_devSize is not { } size) return new Rect(d.X, d.Y, d.Width, d.Height);
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var (w, h) = (size.Width * dpi, size.Height * dpi);
        return new Rect(d.X + (d.Width - w) / 2, d.Y + (d.Height - h) / 2, w, h);
    }

    /// <summary>Where the window is going to be, in screen pixels, before there is one.</summary>
    internal static Rect StartArea(Settings s, Size? devSize)
    {
        var d = devSize is null ? Displays.Choose(s.Display) : Displays.Choose(null);
        var all = new Rect(d.X, d.Y, d.Width, d.Height);
        if (devSize is null && s.Fullscreen) return all;
        var h = devSize?.Height ?? (s.WindowHeight > 0 ? s.WindowHeight : all.Height * 2 / 3);
        var w = devSize?.Width ?? (s.WindowWidth > 0 ? s.WindowWidth : h * 16 / 9);
        return new Rect(all.X + (all.Width - w) / 2, all.Y + (all.Height - h) / 2, w, h);
    }

    public void ToggleFullscreen()
    {
        if (Fullscreen) ApplyMode(false);
        else
        {
            RememberWindow();
            ApplyMode(true);
        }
        Settings.Fullscreen = Fullscreen;
        Settings.Save();
    }

    private void RememberWindow()
    {
        if (Fullscreen) return;
        _wasMaximized = WindowState == WindowState.Maximized;
        if (WindowState != WindowState.Normal || !GetWindowRect(Handle, out var r)) return;
        _windowRect = new Rect(r.L, r.T, r.R - r.L, r.B - r.T);
        (Settings.WindowWidth, Settings.WindowHeight) = (r.R - r.L, r.B - r.T);
    }

    private void ApplyMode(bool full)
    {
        var area = FullArea();
        Fullscreen = full;
        WindowState = WindowState.Normal;
        WindowStyle = full ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        ResizeMode = full ? ResizeMode.NoResize : ResizeMode.CanResize;
        var to = area;
        if (!full)
        {
            // Two thirds of the screen's height, 16:9, until the person picks a size.
            var h = Settings.WindowHeight > 0 ? Settings.WindowHeight : area.Height * 2 / 3;
            var w = Settings.WindowWidth > 0 ? Settings.WindowWidth : h * 16 / 9;
            (w, h) = (Math.Min(w, area.Width * 0.95), Math.Min(h, area.Height * 0.9));
            to = _windowRect is { } last && last.IntersectsWith(area) ? last
                : new Rect(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
        }
        // Twice, because the first move can change the scaling and with it the size.
        for (var i = 0; i < 2; i++)
            SetWindowPos(Handle, 0, (int)to.X, (int)to.Y, (int)to.Width, (int)to.Height, 0x34);
        if (!full && _wasMaximized) WindowState = WindowState.Maximized;
        Reposition();
    }

    private void Reposition()
    {
        if (!IsLoaded || WindowState == WindowState.Minimized) return;
        _playback.Reposition();
        _escape.Reposition();
        _keyboard.Reposition();
        Together.Reposition();
        Voice.Reposition();
        Trying.Reposition();
        Over.Reposition();
        _volume.Reposition();
        _padHints.Reposition();
        Saver.Reposition();
    }

    // ---- The screensaver ----

    internal Saver Saver { get; }

    /// <summary>Something runs that somebody may be watching or playing without pressing anything.</summary>
    internal async Task<bool> InUse()
    {
        if (_playback.Active) return _playback.Over || !_playback.Paused;
        if (OverGame.HasScreen || Page is { Behind: true } && !InFront) return true; // The game of another program, whose buttons nobody tells of.
        if (InGame) return !_escape.IsOpen; // Its menu pauses it.
        if (Together.Corner.IsOpen && await Together.Corner.Now() is { Ended: false, Player.Paused: false }) return true;
        return await _web.Plays();
    }

    /// <summary>Nothing is on its way that the screensaver would come in between of.</summary>
    internal bool MayRest => !_closing && !_opening.Arriving && !_playback.Ending && !_starting && !_home.Covering && !_home.Moving && !Voice.IsOpen && !OverGame.Open && !OverGame.Moving && !_webLeaves;

    /// <summary>All keys arrive in this window, and none in a page of a browser.</summary>
    internal void TakesKeysForSaver()
    {
        if (!IsActive) return; // Another program has them.
        Keyboard.Focus(this);
        TakeKeys();
    }

    internal void GivesKeysBack()
    {
        _lastInput = Environment.TickCount64;
        if (_web.MayFocus()) _web.FocusPage(); else Keyboard.Focus(this);
    }

    // ---- The volume ----

    /// <summary>Takes the volume keys while VibeCast is in front, and keeps the Game Bar away from the logo button. Never in a scripted check, which would take them from whoever uses the PC.</summary>
    private void HoldVolumeKeys(bool? front = null)
    {
        if (_devSize is not null) return;
        var now = !_closing && (front ?? InFront);
        _volumeKeys.Hold(Handle, now && (Receivers.TakesVolume || OverGame.Game is null));
        GameBar.Keep(Settings, KeepsLogo && !_closing && (now || _steam.Watching || OverGame.Game is not null)); // Not given back to the Game Bar while a press may still reach it, or a game from here runs.
    }

    /// <summary>The logo button is for VibeCast alone while it is in front.</summary>
    private bool KeepsLogo => Settings.LogoAlone && Settings.PadsMove;
    private readonly SteamAway _steam;
#if DEBUG
    private bool MayHold => _devSize is null || FirstDesktop.Unseen || Environment.GetEnvironmentVariable("VIBECAST_DESKTOP") == "current"; // A check must not hold the front of the PC it runs on.
#else
    private static bool MayHold => true;
#endif

    internal bool MayCover => MayHold;
    internal SteamAway Steam => _steam;

    /// <summary>The menu over the game of another program.</summary>
    internal OverGame OverGame { get; }
    internal void UnderGame(GameUnder? game) { OverGame.Set(game); HoldVolumeKeys(); }
    /// <summary>What the menu over such a game has besides what is about the game.</summary>
    internal IEnumerable<MenuItem> ItemsOverGame() => PluginLines;
    internal void OnVeilKey(KeyEventArgs e) { TakeKey(e); e.Handled = true; }

    private static bool InFront => GetWindowThreadProcessId(GetForegroundWindow(), out var id) != 0 && id == Environment.ProcessId;
    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out int process);

    /// <summary>For remotes without volume buttons, and to see where it is.</summary>
    private IEnumerable<MenuItem> VolumeItem => !Receivers.TakesVolume ? OwnVolumeItem :
        [new("Volume", Receivers.ToggleMute, Then.Stay) { Icon = MenuIcons.Sound, Value = () => Receivers.Status, Level = () => Receivers.Volume.Muted ? 0 : Receivers.Share, Adjust = Receivers.Turn, Help = "Left and Right change the volume of the receiver. OK mutes it." }];
    /// <summary>None while the volume is the receiver's.</summary>
    internal IEnumerable<MenuItem> OwnVolumeItem => OwnVolume.IsReceivers ? [] :
        [new("Volume", () => OwnVolume.Press(0), Then.Stay) { Icon = MenuIcons.Sound, Value = () => OwnVolume.Status, Level = () => OwnVolume.Level, Slide = OwnVolume.SetLevel, Adjust = OwnVolume.Slide, Help = "Left and Right change the volume of VibeCast only. Other apps stay as they are. OK mutes it." }];

    /// <summary>The slider, just above the volume among the buttons over a film.</summary>
    /// <param name="onScreen">The top of that button.</param>
    internal void OpenVolume(Point? onScreen) => OpenVolumeAt(onScreen is { } p ? Root.PointFromScreen(p) : null);
    private void OpenVolumeAt(Point? at) => ShowMenu(at is { } p ? new(p.X, Math.Max(0, p.Y - 84 * UiScale)) : null, () => OwnVolumeItem, "Volume");

    private string? _volumeTold = "";
    /// <summary>The buttons over films show the volume, unless it is the receiver's.</summary>
    private void TellVolume()
    {
        var now = OwnVolume.IsReceivers ? null : OwnVolume.Status;
        if (now == _volumeTold) return;
        _web.Volume = _volumeTold = now;
        _playback.VolumeChanged();
    }

    /// <summary>A point in the window as a place for another window.</summary>
    public Point PointAt(double x, double y)
    {
        var p = _root.PointToScreen(new Point(x, y));
        var dpi = VisualTreeHelper.GetDpi(this);
        return new(p.X / dpi.DpiScaleX, p.Y / dpi.DpiScaleY);
    }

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
            _webWatched = null;
            LookUnder();
            OpenBar(() => { if (!Typing) _web.FocusPage(); }, () => _web.App is { } a ? WebSection(a) : null, section);
            return;
        }
        (_updating, _updateAsked) = (false, false);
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
        _ = LookFilter();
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
            yield return FilterItem(filters, "Adds a visual effect to videos in YouTube, Twitch and Instagram. HDR videos play in SDR while a filter is on. When off, the picture is unchanged.");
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
                yield return new("Update VibeCast", UpdateFromMenu, Then.Stay) { Icon = MenuIcons.Update, Value = () => Updates.Brief(_updateAsked) is { Length: > 0 } brief ? brief : Updates.Version, Progress = () => Updates.Share, Help = UpdateHelp + (Together.Party is null ? "" : " You come back to the party.") };
            else if (Updates.Ready) yield return new("Restart to update", RestartToUpdate, Then.Open) { Icon = MenuIcons.Update, Value = () => Updates.ReadyVersion ?? "", Help = "Takes about ten seconds. VibeCast reopens automatically." };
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
            yield return FilterItem(filters, "Adds a visual effect, such as a picture tube or film grain. When off, the picture and HDR are unchanged.");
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
        if (!InCommercials) yield return new("Live preview", () => { _playback.Resume(); _playback.OpenMenu(true); }) { Icon = MenuIcons.Play, Help = "Try sound modes during playback. Left and Right change the mode. It takes a second or two to apply." };
        foreach (var item in SoundMenu.Build(() => Settings.FilmSound, c => { _playback.SetSound(c); SaveSoon(); }, "Plays the original sound. Dolby and DTS are sent unchanged.")) yield return item;
        if (Settings.Passthrough) yield return _playback.ModesForDolby;
    }
    internal const string DolbyHelp = "When on, this PC decodes Dolby and DTS so sound modes can be applied, and Atmos is lost. When off, they are sent unchanged and sound modes don't apply.";

    // ---- Filters. What is chosen is for the video that is being watched, unless it is set for its series or the app. ----

    /// <summary>What the page of an app plays, asked when the menu opens and as long as it is there. Null until it has said that.</summary>
    private Watched? _webWatched;
    private Watched? FilterFor => _playback.Active ? _playback.Watched : _webWatched is { } w && w.App == _web.App?.Id ? w : null;
    private FilterChoice FilterChosen => FilterFor is { } w ? Settings.VideoFilters.Find(w).Choice : new();

    internal async Task LookFilter()
    {
        if (_playback.Active || _web.App is not { } app || !WebHost.CanFilter(app) || Plugins.Filters.Count == 0) return;
        if (await _web.WatchedNow() is not { } now || now == _webWatched || _web.App != app) return;
        _webWatched = now;
        if (_escape.IsOpen) _escape.Refresh();
    }

    /// <summary>The program of the channel stands still behind commercials, which have neither its filter nor its sound mode. So there is nothing to preview.</summary>
    private bool InCommercials => _playback.Active && Tv.Resting;

    internal string FilterNow() => FilterFor is { } w && Settings.VideoFilters.Find(w) is var (reach, choice) ? $"{reach} {FilterMenu.Describe(Plugins.Filters, choice)} {w}" : "unknown";

    private MenuItem FilterItem(IReadOnlyList<VideoFilter> filters, string help) => new("Filter", () => { })
    {
        Icon = FilterMenu.Icon, Value = () => FilterChosen.Filter is null ? "Off" : FilterProblem ?? FilterMenu.Describe(filters, FilterChosen), Help = help,
        Sub = () => FilterMenu.Build(filters, () => FilterChosen, SetFilter)
            .Prepend(new("Live preview", TryFilters) { Icon = MenuIcons.Play, Help = "Try filters during playback. Up and Down change the filter, Left and Right the preset." })
            .Skip(InCommercials ? 1 : 0)
            .Concat(ReachItems(filters)),
    };

    private IEnumerable<MenuItem> ReachItems(IReadOnlyList<VideoFilter> filters)
    {
        FilterReach Now() => FilterFor is { } w ? Settings.VideoFilters.Find(w).Reach : FilterReach.None;
        yield return new("Applies to", () => { }, Then.Stay)
        {
            Icon = MenuIcons.Film, Value = () => Now() is > FilterReach.None and var r ? ReachName(r) : "–",
            Help = "A new filter applies only to the video you're watching. OK shows how to use it for more.",
            Sub = () => Now() == FilterReach.None ? [MenuItem.Heading("Select a filter first")] : new[] { FilterReach.Video, FilterReach.Series, FilterReach.App }
                .Where(r => r == FilterReach.App || (r == FilterReach.Video ? FilterFor?.Video : FilterFor?.Series) is not null)
                .Select(r => new MenuItem(ReachName(r), () => ReachFilter(r), Then.Stay, r == Now())
                {
                    Radio = true,
                    // The others say what they have, so that it is clear what choosing them replaces.
                    Value = () => r != Now() && FilterFor is { } w && Settings.VideoFilters.At(w, r) is { } its ? FilterMenu.Describe(filters, its) : "",
                    Help = r == FilterReach.App ? "Used for every video without a filter of its own." : r == Now() ? "" : r < Now() ? "Used for each of its videos without a filter of its own." : "Only this. The others stop using it.",
                }),
        };
        yield return new("Reset filter", ResetFilter, Then.Stay)
        {
            Icon = MenuIcons.Restart, Help = "Removes this choice. The filter set for the series, channel or app is used instead, if there is one.",
            Value = () => Now() == FilterReach.None || FilterFor is not { } w ? "–" : Settings.VideoFilters.Wider(w) is var (reach, choice) && choice.Filter is null ? "To Off" : $"To {FilterMenu.Describe(filters, choice)}",
        };
    }

    private string ReachName(FilterReach r) => r switch
    {
        FilterReach.Video => _playback.Active ? _playback.IsEpisode ? "This episode" : "This video" : "This video",
        FilterReach.Series => _playback.Active ? "This series" : "This channel",
        _ => $"All {(_playback.Active ? "Plex" : _web.App?.Name)} videos",
    };

    internal void SetFilter(FilterChoice c) { if (FilterFor is { } w) ChangeFilters(f => f.Choose(w, c)); }
    internal void ReachFilter(FilterReach r) { if (FilterFor is { } w) ChangeFilters(f => f.Reach(w, r)); }
    internal void ResetFilter() { if (FilterFor is { } w) ChangeFilters(f => f.Reset(w)); }
    /// <summary>For checks: the filter of all videos in the apps that can have one.</summary>
    internal void SetWebFilters(FilterChoice c) => ChangeFilters(f => { foreach (var app in VideoFilters.Online) f.Choose(new(app, null, null), c); });

    private void ChangeFilters(Action<VideoFilters> change)
    {
        change(Settings.VideoFilters);
        _filterFailed = null;
        _playback.UseFilter();
        UseWebFilter();
        SaveSoon();
    }

    /// <summary>Why the video in front has no filter although one is chosen, or null.</summary>
    private string? FilterProblem => FilterChosen.Filter is { } chosen && chosen == _filterFailed ? "Not supported on this PC" : _playback.Active ? null : _web.FilterProblem switch
    {
        null => null,
        "protected" => "Not available for this video",
        "films only" => "Only for films and games",
        _ => "Not supported on this PC",
    };

    /// <summary>The pages of apps ask again which filter their video has.</summary>
    private void UseWebFilter()
    {
        _web.HasFilters ??= app => WebHost.CanFilter(app) && Plugins.Filters.Count > 0 && Settings.VideoFilters.Any(app.Id);
        _web.FilterOf ??= w => Settings.VideoFilters.Find(w).Choice is { Filter: { } id } c && id != _filterFailed && Plugins.Filters.FirstOrDefault(f => f.Id == id) is { } filter ? (filter, filter.Values(c)) : null;
        _web.UseFilters();
    }

    /// <summary>Goes through the filters while the film or video plays. It ends with the video, as what is chosen is only for that one.</summary>
    internal void TryFilters()
    {
        if (FilterFor is not { } w || InCommercials) return;
        var film = _playback.Active;
        if (film)
        {
            _playback.Resume();
            _playback.Bare = true;
        }
        else Keyboard.Focus(this);
        Trying.Open(new(Plugins.Filters, () => Settings.VideoFilters.Find(w).Choice, c => ChangeFilters(f => f.Choose(w, c))), Still,
            () => { if (film) _playback.Bare = false; else if (_web.MayFocus()) _web.FocusPage(); }, f => f is not null && FilterProblem is { } why ? why + "." : null);

        bool Still()
        {
            if (film) return _playback.Active && _playback.Watched == w && !InCommercials;
            _ = LookFilter();
            return FilterFor == w && !_home.Covering;
        }
    }

    /// <summary>The same for the page in front, such as a game.</summary>
    internal void TryFilters(FilterSteps steps, Action? closed)
    {
        var page = Page;
        Trying.Open(steps, () => PagesVisible && Page == page, closed);
    }

    private System.Windows.Threading.DispatcherTimer? _saveSoon;
    /// <summary>Saves when nothing was changed for a moment, for things that are turned step by step.</summary>
    internal void SaveSoon()
    {
        _saveSoon ??= new(TimeSpan.FromSeconds(1), System.Windows.Threading.DispatcherPriority.Background, (_, _) => { _saveSoon!.Stop(); Settings.Save(); }, Dispatcher);
        _saveSoon.Stop();
        _saveSoon.Start();
    }

    private volatile string? _filterFailed;

    /// <summary>A filter that can't draw is off until the next film. Comes from VLC's thread too.</summary>
    internal void FilterFailed(VideoFilter filter, Exception e)
    {
        PluginManager.Log(filter.Id, $"could not draw: {e}");
        _filterFailed = filter.Id;
    }

    /// <summary>Shows the notice once for each version, when nothing plays and nobody has pressed anything for a moment.</summary>
    private void OfferUpdate()
    {
        var version = Updates.ReadyVersion == _noticed ? null : Updates.ReadyVersion;
        var plugins = Updates.Ready ? null : PluginsToTell; // An update of VibeCast brings them in as well.
        if (version is null && _brought.Count == 0 && _updated.Count == 0 && plugins is null) { _noticeTimer.Stop(); return; }
        if (version is not null && _listedFor != version) { _listedFor = version; _listing = Plugins.Refresh(); } // So that the card can say whether the plugins have an update too.
        if (!_listing.IsCompleted) return;
        if (_updated.Count > 0) BringPlugins();
        if (version is null && _brought.Count == 0 && plugins is null) return;
        if (DrawsItself(false)) return; // Neither over a game room, nor while it is still being built.
        if (Saver.On || Carded || _closing || _opening.Arriving || _playback.Active || _playback.Ending || _web.Active || _home.Covering || _escape.IsOpen || Typing || Page is { Busy: true }
            || WindowState == WindowState.Minimized || Environment.TickCount64 - _lastInput < 3000) return;
        Preview.Stop(); // A video window would lie over the card.
        Sounds.Play(Cue.Home);
        _untold = (_noticed, _noticedPlugins, _brought);
        if (_brought.Count > 0)
        {
            _notice.Tell(_brought);
            _brought = [];
            if (!_noNotes) Settings.LastPlugins = Plugins.Versions.ToDictionary(p => p.Key, p => Plugins.RunsStill(p.Key) ?? p.Value);
            Settings.Save();
            return;
        }
        if (version is null)
        {
            _noticedPlugins = plugins;
            _notice.OfferPlugins(Plugins.Waiting.Select(m => Plugins.NewsOf(m, m.Version)).ToList(), Restart);
            return;
        }
        _noticed = version;
        _home.OfferUpdate(RestartToUpdate);
        var more = NewPlugins;
        var along = Plugins.Waiting.Select(m => $"{m.Name} {m.Version}").ToList();
        _notice.Offer(version!, [OwnNews(Updates.ReadyChanges, version), .. Plugins.NewsOfAll(true)], more.Count > 0 ? more.Count == 1 ? "A plugin has an update too." : $"{more.Count} plugins have updates too." : along.Count > 0 ? $"{Listed(along)} will also be installed." : "",
            more.Count > 0 ? () => FetchPlugins(() => { }) : null);
    }

    private (string? Version, string? Plugins, List<News> Brought) _untold; // As it was before the card that is open now.

#if DEBUG
    internal void PretendUpdated() { _brought = [OwnNews([.. ChangesPage.Own.Take(1)], Updates.Version)]; _noticeTimer.Start(); }
#endif

    /// <summary>The page has a window of its own to draw in, as a game has. That lies over everything of WPF, whatever its order.</summary>
    /// <param name="seen">Only one that can be seen now, and not one that is still being filled.</param>
    private bool DrawsItself(bool seen)
    {
        return Page is { } page && Any(page);

        bool Any(DependencyObject at)
        {
            if (at is HwndHost h) return !seen || h.IsVisible;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++) if (Any(VisualTreeHelper.GetChild(at, i))) return true;
            return false;
        }
    }

    /// <summary>
    /// A card that such a window has come to lie over can't be seen, and would go on taking every key. So it goes, and comes again when
    /// there is room for it.
    /// </summary>
    private void Uncard()
    {
        if (!_notice.IsOpen && !_changes.IsOpen || !DrawsItself(true)) return;
        _keyLog.Say("A card was open behind the page, and is closed");
        PutAside();
    }

    /// <summary>Takes away the card about updates. It comes again when there is room for it.</summary>
    private void PutAside()
    {
        _changes.Close();
        if (!_notice.IsOpen) return;
        _notice.Close();
        (_noticed, _noticedPlugins, _brought) = _untold;
        _noticeTimer.Start();
    }

    private readonly InputLog _keyLog;

    /// <summary>What a key goes to now, for the log. In the order of <see cref="Dispatch"/>.</summary>
    private string Taker => _opening.Arriving ? "the opening" : Voice.IsOpen ? "the voice search" : _escape.IsOpen ? "the menu" : Trying.IsOpen ? "the filters" : Over.IsOpen ? "the page over it" : _changes.IsOpen ? "the list of changes" : _whoPage.IsOpen ? "the profiles"
        : _notice.IsOpen ? "the card about updates" : _welcome is { IsOpen: true } ? "the welcome" : _keyboard.IsOpen ? "the on-screen keyboard" : Together.Aim.IsOn ? "the crosshair" : Together.Quick.IsOpen ? "the reactions" : Together.Talk.IsOpen ? "the messages"  : _home.Covering ? "an app that is opening" : _web.App is { } web ? web.Name
        : _playback.Active ? "the film" : _atHome ? _home.Sheet?.GetType().Name ?? "home" : _barFocused ? "the bar" : Page?.GetType().Name ?? "no page";

    private string? _noticedPlugins;
    /// <summary>The plugins that wait for a restart, unless that has been told already.</summary>
    private string? PluginsToTell => Plugins.Waiting is { Count: > 0 } w && string.Join(", ", w.Select(m => $"{m.Name} {m.Version}")) is var names && names != _noticedPlugins ? names : null;

    /// <summary>What is new since the version that ran last. Empty when that was this one, and at the very first start.</summary>
    private List<News> Brought()
    {
        var last = Settings.LastVersion;
        if (last == Updates.Version) return [];
        Settings.LastVersion = Updates.Version;
        if (!Settings.Existed) return []; // Saved with the first real setting, or on exit.
        Settings.Save();
        var now = Version.Parse(Updates.Version);
        // Versions before 0.1.13 did not write down their number.
        var all = Version.TryParse(last, out var before) ? Changes.Between(ChangesPage.Own, before, now) : ChangesPage.Own.Where(v => v.Number == now).ToList();
        return all.Count == 0 ? [] : [new(News.Own, MenuIcons.Logo, last ?? Updates.Version, Updates.Version, all)];
    }

    private List<(PluginManifest Plugin, string From)> _updated = []; // Plugins that were updated since the last start, until their notes are here.
    private bool _noNotes; // They could not be read this time.

    /// <summary>Finds the plugins that run in a newer version than at the last start.</summary>
    private void NotePlugins()
    {
        var had = Settings.LastPlugins;
        if (had is not null)
            _updated = Plugins.Installed.Where(m => Plugins.Runs(m.Id) && Plugins.Versions.ContainsKey(m.Id) && had.TryGetValue(m.Id, out var before) && Core.Plugins.Parse(before) < Core.Plugins.Parse(m.Version)).Select(m => (m, had[m.Id])).ToList();
        if (_updated.Count > 0)
        {
            _listing = Plugins.Refresh(); // The notes come with the list.
            _noticeTimer.Start();
            return;
        }
        if (had is not null && had.Count == Plugins.Versions.Count && !had.Except(Plugins.Versions).Any()) return;
        Settings.LastPlugins = Plugins.Versions; // Saved with the next setting, or on exit.
    }

    /// <summary>Adds what the updated plugins bring to what is told. Without the internet that waits for the next start.</summary>
    private void BringPlugins()
    {
        if (Plugins.Registry is not null)
        {
            var news = _updated.Select(u => Plugins.NewsOf(u.Plugin, u.From, u.Plugin.Version)).Where(n => n.Versions.Count > 0).ToList();
            _brought = [.. _brought, .. news];
            if (news.Count == 0) Settings.LastPlugins = Plugins.Versions;
        }
        else _noNotes = true;
        _updated = [];
    }

    /// <summary>Every version of VibeCast and its plugins, with what newer ones bring on top. Those are looked up while it is open already.</summary>
    public async void ShowChanges(string? at = null)
    {
        Preview.Stop();
        _changes.Open(History, ChangesPage.Kind.History, at);
        TellChanges();
        Updates.LookUp();
        if (Plugins.Looked is { } looked && DateTime.Now - looked < TimeSpan.FromMinutes(5)) return;
        await Plugins.Refresh();
        TellChanges();
    }
    private List<News> History => [OwnNews([.. Updates.NewerChanges, .. ChangesPage.Own], null), .. Plugins.Installed.Select(Plugins.HistoryOf).Where(n => n.Versions.Count > 0)];
    private static News OwnNews(IReadOnlyList<VersionChanges> versions, string? gets) => new(News.Own, MenuIcons.Logo, Updates.Version, gets, versions);

    public void ShowPluginNews() => ShowNews(Plugins.NewsOfAll(false));

    /// <summary>Only these, and all of them.</summary>
    private void ShowNews(IReadOnlyList<News> news)
    {
        if (news.Count == 0) return;
        Preview.Stop();
        _changes.Open(news, ChangesPage.Kind.Given);
    }

    /// <summary>What the update brings that was just asked for, while it arrives. Not over a film, or anything else opened since.</summary>
    private void ShowArriving()
    {
        if (_closing || _playback.Active || _playback.Ending || _web.Active || _escape.IsOpen || Typing || _notice.IsOpen || _welcome is { IsOpen: true } || Page is { Busy: true } || DrawsItself(false)) return;
        Preview.Stop();
        _changes.Open(ArrivingNews, ChangesPage.Kind.Arriving);
        TellChanges();
    }
    private List<News> ArrivingNews => [OwnNews(Updates.NewerChanges, Updates.Newest?.ToString()), .. Plugins.NewsOfAll(true)];

    private void TellChanges()
    {
        if (!_changes.IsOpen || _changes.For == ChangesPage.Kind.Given) return;
        var arriving = _changes.For == ChangesPage.Kind.Arriving;
        _changes.Fill(arriving ? ArrivingNews : History);
        var ready = arriving && Updates.Ready && !Updates.Busy;
        _changes.Say(Updates.News, Updates.Share, ready ? RestartToUpdate : null);
        if (!ready || _noticed == Updates.ReadyVersion) return;
        _noticed = Updates.ReadyVersion; // This page has said it, so the card need not.
        _home.OfferUpdate(RestartToUpdate);
    }

    // ---- Plugins that are updated along with VibeCast ----

    private string? _listedFor;
    private Task _listing = Task.CompletedTask;

    private IReadOnlyList<(PluginManifest Plugin, PluginRelease Release)> NewPlugins => Plugins.Updatable(Updates.Ready);
    private static string PluginNames(IEnumerable<(PluginManifest Plugin, PluginRelease Release)> of) => Listed(of.Select(u => $"{u.Plugin.Name} {u.Release.Version}").ToList());
    private static string Listed(IReadOnlyList<string> of) => of.Count < 2 ? string.Concat(of) : $"{string.Join(", ", of.SkipLast(1))} and {of[^1]}";

    /// <summary>Whether the plugins are to be updated too, with what is new in them.</summary>
    private IEnumerable<MenuItem> PluginQuestion()
    {
        var more = NewPlugins;
        if (Updates.Ready)
        {
            if (more.Count > 0) yield return new("Update all", () => FetchPlugins(_escape.Closed), Then.Open) { Icon = MenuIcons.Update, Help = $"Downloads {PluginNames(more)}, then restarts once to install everything." };
            yield return new("Update VibeCast only", RestartNow, Then.Leave) { Icon = MenuIcons.Logo, About = News.Own, Value = () => Updates.ReadyVersion ?? "", Help = "Restarts now. You can update the plugins later." };
        }
        else if (more.Count > 0) yield return new(more.Count == 1 ? "Update" : "Update all", () => FetchPlugins(_escape.Closed), Then.Open) { Icon = MenuIcons.Update, Help = "Downloads the updates, then restarts VibeCast. It reopens automatically." };
        else yield return new("Restart now", Restart, Then.Leave) { Icon = MenuIcons.Reload, Help = "The updates are downloaded and will be installed. VibeCast reopens automatically." };
        yield return new("Not now", () => { }) { Icon = MenuIcons.Check, Help = "You can update later." };
        yield return MenuItem.Heading("What's new in your plugins");
        foreach (var n in Plugins.NewsOfAll(Updates.Ready))
            yield return new(n.Name, () => { }, Then.Stay) { Icon = n.Icon, About = n.Name, Value = () => n.Range, Help = $"{n.Count} since your version." };
    }

    /// <summary>The release notes beside the question: the plugins, and VibeCast when it is updated too.</summary>
    private List<News> QuestionNews => [.. Plugins.NewsOfAll(Updates.Ready), .. Updates.Ready ? new[] { OwnNews(Updates.ReadyChanges, Updates.ReadyVersion) } : []];

    /// <summary>Fetches what is new in the plugins, in sight, and restarts. Closing the list before that calls the restart off.</summary>
    /// <param name="closed">What to do then, such as playing on.</param>
    private async void FetchPlugins(Action closed)
    {
        var all = NewPlugins;
        var (off, open, done) = (false, true, new HashSet<string>());
        var app = Updates.Ready;
        var news = QuestionNews; // Something to read meanwhile.
        _escape.Open(null, () => { open = false; if (!off) closed(); }, () => all.Select(u => new MenuItem(u.Plugin.Name, () => { }, Then.Stay)
        {
            Icon = u.Plugin.Icon ?? MenuIcons.Plugin, About = u.Plugin.Name, Progress = () => Plugins.Fetching is { } f && f.Id == u.Plugin.Id ? f.Share : null, Help = "VibeCast restarts automatically when the downloads finish. Press Back to cancel.",
            Value = () => Plugins.Fetching is { } f && f.Id == u.Plugin.Id ? $"{f.Share:0%}" : done.Contains(u.Plugin.Id) ? "Ready" : u.Release.Version,
        }), "Updating plugins", news: news);
        Plugins.Changed += Paint;
        Dictionary<string, string> problems;
        try { problems = await Plugins.UpdateAll(app); }
        finally { Plugins.Changed -= Paint; }
        if (!open || _closing) return;
        off = true;
        if (problems.Count == 0)
        {
            _escape.Close();
            if (app) RestartNow(); else Restart();
            return;
        }
        _escape.Open(null, closed, () =>
        [
            new("Try again", () => FetchPlugins(closed), Then.Open) { Icon = MenuIcons.Reload, Help = string.Join(" ", problems.Select(p => $"{Plugins.NameOf(p.Key)}: {p.Value}")) },
            .. app ? new MenuItem[] { new("Update VibeCast only", RestartNow, Then.Leave) { Icon = MenuIcons.Logo, Help = "You can update the plugins later." } } : [],
            new("Not now", () => { }) { Icon = MenuIcons.Check, Help = "You can update later." },
        ], "Some plugins couldn't be updated");

        void Paint()
        {
            var left = Plugins.Updatable(app);
            foreach (var u in all) if (left.All(l => l.Plugin.Id != u.Plugin.Id)) done.Add(u.Plugin.Id);
            if (open) _escape.Refresh();
        }
    }

    public async void LookForUpdate()
    {
        if (Updates.Ready) { RestartToUpdate(); return; }
        if (Updates.Busy) { _ = Updates.Check(true); return; } // Shows how far it is.
        await Task.WhenAll(Updates.Check(true), Plugins.Refresh());
        // An update of VibeCast shows itself, and asks about the plugins when it goes in.
        if (Updates.Ready || Updates.Busy || NewPlugins.Count + Plugins.Waiting.Count == 0) return;
        if (_closing || Undisturbed || _escape.IsOpen || Typing || Carded) return;
        _noticedPlugins = PluginsToTell ?? _noticedPlugins; // The card need not say it again.
        _escape.Open(null, () => { }, PluginQuestion, "Update your plugins?", news: QuestionNews);
    }

    // ---- The line of the home page's menu ----

    private const string UpdateHelp = "Downloads the newest version, then restarts VibeCast automatically.";
    /// <summary>It was pressed, and VibeCast restarts as soon as the update is here. Closing the menu before that calls the restart off.</summary>
    private bool _updating;
    /// <summary>It was pressed since the menu came up.</summary>
    private bool _updateAsked;
    private int _updateTurn;

    private async void UpdateFromMenu()
    {
        if (_updating || _asking) return;
        _updating = _updateAsked = true;
        var turn = ++_updateTurn;
        var plugins = Plugins.Refresh();
        var looked = Updates.CheckToEnd();
        // One that waits already may no longer be the newest. When GitHub doesn't answer, it goes in as it is.
        if (Updates.Ready) await Task.WhenAny(looked, Task.Delay(5000));
        if (!Updates.Ready || Updates.Share is not null) await looked;
        await Task.WhenAny(plugins, Task.Delay(3000));
        if (turn != _updateTurn || !_updating || _closing || !_escape.IsOpen) return;
        _updating = false;
        if (Updates.Ready) RestartToUpdate();
        else if (NewPlugins.Count + Plugins.Waiting.Count > 0) // As in the settings.
        {
            _noticedPlugins = PluginsToTell ?? _noticedPlugins;
            _escape.Open(null, () => { }, PluginQuestion, "Update your plugins?", news: QuestionNews);
        }
    }

#if DEBUG
    /// <summary>For checks: gets what a restart would have been for, and nothing restarts.</summary>
    internal Action<string>? InsteadOfRestart;
#endif

    private bool _asking;

    public async void RestartToUpdate()
    {
        if (_closing || _asking) return;
        var menu = _escape.IsOpen;
        if (Plugins.Looked is not { } at || DateTime.Now - at > TimeSpan.FromHours(1))
        {
            // Without the internet, the update must not have to wait for the list of plugins.
            _asking = true;
            await Task.WhenAny(Plugins.Refresh(), Task.Delay(3000));
            _asking = false;
            if (_closing || menu != _escape.IsOpen) return; // Somebody went on to something else.
        }
        if (NewPlugins.Count > 0) _escape.Open(null, _escape.Closed, PluginQuestion, "Update plugins too?", news: QuestionNews);
        else
        {
            _escape.Drop();
            RestartNow();
        }
    }

    private void RestartNow()
    {
        if (_closing) return;
#if DEBUG
        if (InsteadOfRestart is { } instead) { instead($"VibeCast {Updates.ReadyVersion}"); return; }
#endif
        _restart = true;
        Close();
    }

    /// <summary>For a plugin whose new version is waiting. An update of VibeCast goes in along the way.</summary>
    public void Restart()
    {
        if (_closing) return;
        if (Updates.Ready) { RestartToUpdate(); return; }
#if DEBUG
        if (InsteadOfRestart is { } instead) { instead("plugins"); return; }
#endif
        Program.StartAgain = true;
        Close();
    }

    private MenuItem ModeItem => new("Full screen", ToggleFullscreen, Then.Stay) { Icon = MenuIcons.Full, On = () => Fullscreen, Help = "Keyboard shortcut: F11." };

    private void ResumeWeb()
    {
        _web.SetPaused(false);
        _web.FocusPage();
    }

    // ---- The home page, and switching apps ----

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
        _notice.Close();
        _changes.Close();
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
        // The screen and the sound switch over while the card grows.
        if (!app.HasHdr) ScreenBack();
        else if (Settings.StreamingHdr) TurnHdrOn();
        var sound = Task.CompletedTask;
        if (!app.HasAtmos || !Settings.StreamingAtmos) SoundBack(app);
        else if (SpatialSound.Output() is { } output) sound = Task.WhenAny(Atmos.On(output), Task.Delay(2500));
        // Starting a browser keeps this thread busy, which would make the movement stutter. One that is there, or was started ahead, only has to wake up.
        if (cover && !_web.StartsQuickly(app)) await (film ? Drawn() : moved);
        if (_closing || turn != _turn) return;
        Preview.Stop();
        _ui.Visibility = Visibility.Collapsed;
        steps.Next("the card");
        // Before a film, so that it does not lose its sound halfway through its first second. A home page can load meanwhile.
        if (title is not null || url is not null) await Task.WhenAll(sound, Task.WhenAny(looks, Task.Delay(1000))); // YouTube asks at once what can be played.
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
        _notice.Close();
        _changes.Close();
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
        _notice.Close();
        _changes.Close();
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
        _notice.Close();
        _changes.Close();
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
        if (_changes.IsOpen) _changes.Close();
        if (_notice.IsOpen) _notice.Close();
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

    // ---- Signing in and connecting ----

    private async void Connect()
    {
        _connected = false;
        TellRatings(); // Somebody has signed in or out.
        _connecting.Cancel();
        var ct = (_connecting = new CancellationTokenSource()).Token;
#if DEBUG
        if (Environment.GetEnvironmentVariable("VIBECAST_SERVER") is { } dev && !SignsIn)
        {
            Use(dev, "dev", "dev");
            return;
        }
#endif
        if (Settings.Unprotect(Settings.ProtectedToken) is not { } token)
        {
            _home.PlexUnavailable("Open Plex to sign in");
            ShowRoot(new SignInScreen(_account, t =>
            {
                Settings.ProtectedToken = Settings.Protect(t);
                Settings.Save();
                Connect();
            }));
            return;
        }
        _home.PlexUnavailable("Connecting…");
        ShowRoot(new MessageScreen("Connecting…"));
        try
        {
            // Last time's address first: on the home network this answers in a few milliseconds.
            if (Settings is { ServerId: { } id, ServerUri: { } uri } && Settings.Unprotect(Settings.ProtectedServerToken) is { } st)
            {
                using var quick = CancellationTokenSource.CreateLinkedTokenSource(ct);
                quick.CancelAfter(1500);
                if (await _account.ProbeAsync(uri, id, quick.Token)) { Use(uri, st, id); return; }
            }
            var servers = await _account.GetServersAsync(token, ct);
            if (servers.Count == 0) { Problem("No Plex servers found", "This Plex account doesn't have a server it can use."); return; }
            // Without a remembered server, take the first that answers: your own come before shared ones.
            foreach (var s in servers.OrderByDescending(s => s.ClientIdentifier == Settings.ServerId))
            {
                if (await _account.FindConnectionAsync(s, TimeSpan.FromSeconds(6), ct) is not { } found) continue;
                (Settings.ServerId, Settings.ServerUri, Settings.ProtectedServerToken) = (s.ClientIdentifier, found, Settings.Protect(s.AccessToken!));
                Settings.Save();
                Use(found, s.AccessToken!, s.ClientIdentifier);
                return;
            }
            Problem("Can't reach your Plex server", $"{servers[0].Name} isn't responding. Check that it is turned on.");
        }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.Unauthorized) { SignOut(); }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            if (!ct.IsCancellationRequested) Problem("Can't reach Plex", "Check the internet connection.");
        }
    }

    private void Problem(string title, string detail)
    {
        _home.PlexUnavailable(title);
        ShowRoot(new MessageScreen(title, detail, ("Try again", Connect), ("Other apps", GoHome), ("Exit", Close)));
    }

    public void SignOut()
    {
        Settings.ProtectedToken = Settings.ProtectedHomeToken = Settings.ProtectedServerToken = Settings.ServerId = Settings.ServerUri = null;
        Settings.Save();
        Connect();
    }

    public string? PlexAccountName => Token is null ? null : _who?.Name ?? "";
#if DEBUG
    /// <summary>As if somebody were signed in to these, for tests without any account.</summary>
    internal HashSet<string>? Pretends;
    public async Task<Dictionary<string, SignInStatus>?> WebSignIns() => Pretends is { } on ? SignInSites.All.ToDictionary(s => s.App, s => new SignInStatus(on.Contains(s.App) ? SignInState.SignedIn : SignInState.SignedOut)) : await _web.SignIns();
#else
    public Task<Dictionary<string, SignInStatus>?> WebSignIns() => _web.SignIns();
#endif

    public async Task<bool> SignOut(WebApp app)
    {
        var done = await _web.SignOut(app);
        if (done) { _shelf.Forget(app.Id); _history.Forget(app.Id); }
        return done;
    }

    private async void Use(string uri, string token, string id)
    {
        Server = new PlexServer(_http, Settings.ClientId, uri, token);
        Images = new ImageLoader(Server, id);
        Titles = new Titles(Server);
        List<PlexDirectory> libraries;
        var ct = _connecting.Token;
        try { libraries = await Server.GetLibrariesAsync(); }
        catch (Exception e) when (ct.IsCancellationRequested && Errors.IsNetwork(e)) { return; }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.Unauthorized) { SignOut(); return; }
        catch (Exception e) when (Errors.IsNetwork(e)) { Problem("Can't reach your Plex server", "It stopped responding."); return; }
        if (ct.IsCancellationRequested) return; // Somebody else is there by now.

        _tabTimer.Stop();
        foreach (var old in _tabs) old.Page?.Close();
        _tabs.Clear();
        (_tab, _invite, _invited) = (null, null, null);
        _bar.Clear();
        _menuChip = _bar.Add("Menu", OpenEscape, 24).Only("M4 6.5H20M4 12H20M4 17.5H20");
        _bar.Add("Search", () => { FocusBar(false); Open(new SearchScreen(this, true)); }, 24).Only(Launcher.Magnifier);
        AddTab("Home", () => new HomeScreen(this));
        foreach (var l in libraries) AddTab(l.Title, () => new LibraryScreen(this, l));
        foreach (Chip c in _bar.Children) (c.Rest, c.CornerRadius) = (Brushes.Transparent, new CornerRadius(14));
        WhoIsIt(_connecting.Token);
        TellParty();
        _connected = true;
        _home.PlexConnected();
        ShowTab(_tabs[0], false);
        _ = _playback.Engine(); // Warm up VLC while the person is choosing.
    }

    private Chip? _menuChip, _invite;
    private string? _invited;
    /// <summary>The party is in the menu. Only an invitation shows beside the tabs, until it is answered, and a dot on the menu button says that something is new.</summary>
    private void TellParty()
    {
        if (_tabs.Count == 0) return;
        _menuChip!.Dot = Together.HasNews;
        var call = Together.Invited;
        if (call?.Party == _invited) return;
        _invited = call?.Party;
        if (_invite is not null)
        {
            var at = _bar.Index;
            _bar.Children.Remove(_invite);
            _invite = null;
            _bar.Focus(Math.Min(at, _bar.Children.Count - 1));
        }
        if (call is null) return;
        _invite = Together.Invitation(_bar, call);
    }

    /// <summary>The menu, with the answer to that invitation in focus.</summary>
    internal void OpenInvitation(PartyCall call) => OpenQuickMenu(PopupMenu.PartySection);

    // ---- Tabs ----

    /// <summary>Home and the libraries. Their pages are kept, so that going from one to the next shows at once what was there.</summary>
    private sealed class Tab(Chip chip, Func<Screen> make)
    {
        public Chip Chip => chip;
        public Screen? Page { get; private set; }
        public Screen Open() => Page ??= make();
    }
    private readonly List<Tab> _tabs = [];
    private Tab? _tab; // The one whose page is open.
    // A short rest on a tab opens its page. Whoever runs along the tabs passes the others without loading them.
    private readonly System.Windows.Threading.DispatcherTimer _tabTimer = new(System.Windows.Threading.DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(170) };
    private int _wheel;
    private long _tabPressed;
    private bool TabsShown => !_atHome && _plugin is null && _stack.Count == 1 && _tabs.Count > 0 && _barBox.IsVisible;

    private void AddTab(string name, Func<Screen> make)
    {
        Tab tab = null!;
        tab = new(_bar.Add(name, () => ShowTab(tab, false), 24), make);
        _tabs.Add(tab);
    }

    private Tab? TabInFocus => _tabs.Find(t => _bar.Index < _bar.Children.Count && t.Chip == _bar.Children[_bar.Index]);

    /// <summary>Another button of the bar has the focus. If it is a tab, its page follows.</summary>
    private void FollowTab()
    {
        _tabTimer.Stop();
        if (TabInFocus is { } t && t != _tab) { _tabTimer.Start(); _tabPressed = Environment.TickCount64; }
    }

    private void SettleTab()
    {
        _tabTimer.Stop();
        if (_barFocused && TabsShown && TabInFocus is { } t && t != _tab) ShowTab(t, true);
    }

    /// <summary>To the tab before or after, from anywhere on the page.</summary>
    private void StepTab(int by)
    {
        if (!TabsShown) return;
        var from = _tabs.IndexOf((_barFocused ? TabInFocus : null) ?? _tab!);
        var to = Math.Clamp(from + by, 0, _tabs.Count - 1);
        if (!_barFocused) FocusBar(true);
        _bar.Focus(_bar.Children.IndexOf(_tabs[to].Chip));
        if (to != from) Sounds.Play(Cue.Move);
        FollowTab();
    }

    private void OnBarWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (Math.Sign(_wheel) == -Math.Sign(e.Delta)) _wheel = 0;
        _wheel += e.Delta; // Fine wheels and touchpads send many small steps.
        if (Math.Abs(_wheel) < 120) return;
        StepTab(_wheel > 0 ? -1 : 1);
        _wheel = 0;
    }

    /// <param name="stay">The bar keeps the focus.</param>
    private void ShowTab(Tab tab, bool stay)
    {
        _tabTimer.Stop();
        if (tab == _tab && _stack.Count == 1 && _stack.Peek() == tab.Page) { FocusBar(stay); return; }
        var way = Math.Sign(_tabs.IndexOf(tab) - (_tab is null ? 0 : _tabs.IndexOf(_tab)));
        var old = _stack.Count == 1 ? _stack.Peek() as BoardScreen : null;
        if (old is not null && _tab is not null && _plugin is null)
            TabPace.Begin($"Plex, tab {_tabs.IndexOf(_tab) + 1} to {_tabs.IndexOf(tab) + 1}{(tab.Page is null ? ", first time" : "")}{(stay ? $", {Environment.TickCount64 - _tabPressed} ms after the press" : "")}{(Preview.Playing ? ", a preview was playing" : "")}");
        var page = tab.Open();
        if (old is not null && old != page && _plugin is null) (page as BoardScreen)?.Follows(old);
        _tab = tab;
        ShowRoot(page, true, stay);
        foreach (var t in _tabs) t.Chip.Current = t == tab;
        if (way != 0 && _plugin is null) (page as BoardScreen)?.Enter(way);
        WarmTabs();
    }

    /// <summary>Asks the server for what is on the tabs beside this one, once there is time. No pictures yet.</summary>
    private void WarmTabs()
    {
        if (_tab is not { } at) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () =>
        {
            if (_closing || at != _tab || !TabsShown) return;
            var i = _tabs.IndexOf(at);
            foreach (var n in new[] { i + 1, i - 1 }) if (n >= 0 && n < _tabs.Count) _tabs[n].Open();
        });
    }

    /// <summary>A page is gone for good, unless it belongs to a tab.</summary>
    private void LetGo(Screen page) { if (_tabs.All(t => t.Page != page)) page.Close(); }

    // ---- Who is watching Plex ----

    private PlexUser? _who;
    private List<PlexUser> _people = [];
    /// <summary>The server in use belongs to whoever is signed in, so they can manage it.</summary>
    internal bool OwnsPlex { get; private set; }
    private string? Token => Settings.Unprotect(Settings.ProtectedToken)
#if DEBUG
        ?? (Environment.GetEnvironmentVariable("VIBECAST_SERVER") is null || SignsIn ? null : "dev")
#endif
        ;

    /// <summary>Ratings come out of Plex's catalog, which only answers those who are signed in.</summary>
    private string? RatingsOn => Settings.Ratings && Token is not null ? RatingSource.Of(Settings.RatingSource) : null;
    internal TitleRatings TitleRatings { get; }
    private void TellRatings()
    {
        _web.Ratings = RatingsOn;
        RatingMarks.Choose(Settings.Ratings ? RatingSource.Of(Settings.RatingSource) : null, ShowsRatings ? TitleRatings : null);
    }
#if DEBUG
    internal bool ShowsRatings => RatingsOn is not null || Settings.Ratings && MadeUp.On;
#else
    internal bool ShowsRatings => RatingsOn is not null;
#endif

    private async void WhoIsIt(CancellationToken ct)
    {
        (_who, _people, OwnsPlex) = (null, [], false);
        if (Token is not { } token) return;
        try
        {
            var who = await _account.GetUserAsync(token, ct);
            if (ct.IsCancellationRequested) return;
            _who = who;
            var people = await _account.GetHomeUsersAsync(Settings.Unprotect(Settings.ProtectedHomeToken) ?? token, ct);
            if (!ct.IsCancellationRequested) _people = people;
            var own = await OwnPlexAsync(ct);
            if (!ct.IsCancellationRequested) OwnsPlex = own is not null;
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { } // The menu still has the rest.
    }

    /// <summary>Those of the Plex home, when there are several.</summary>
    /// <param name="title">The line over them, or null for a list of its own.</param>
    internal IEnumerable<MenuItem> PlexPeople(string? title)
    {
        if (_people.Count < 2) yield break;
        if (title is not null) yield return MenuItem.Heading(title);
        foreach (var p in _people)
            yield return new(p.Name, () => ChangeTo(p), Current: p.Uuid == _who?.Uuid)
            {
                Icon = MenuIcons.Person, Help = p.Uuid == _who?.Uuid ? "Watching now." : p.Protected ? "PIN required." : "Switch to this profile.",
            };
    }

    private async void ChangeTo(PlexUser user)
    {
        if (user.Uuid == _who?.Uuid) return;
        FocusBar(false); // The buttons are for the page that opens now.
        if (user.Protected) Open(new PinScreen($"PIN for {user.Name}", pin => Change(user, pin)));
        else if (await Change(user, null) is { } wrong) Open(new MessageScreen($"Can't switch to {user.Name}", wrong, ("Back", Back)));
    }

    /// <summary>Says what was wrong, or nothing when the other person's pages are opening.</summary>
    private async Task<string?> Change(PlexUser user, string? pin)
    {
        var main = Settings.Unprotect(Settings.ProtectedHomeToken) ?? Token;
        if (main is null) return "Sign in to Plex again.";
        try
        {
            if (await _account.SwitchUserAsync(main, user, pin) is not { } token) return pin is null ? "Plex denied access." : "Incorrect PIN.";
            (Settings.ProtectedHomeToken, Settings.ProtectedToken, Settings.ProtectedServerToken) = (Settings.Protect(main), Settings.Protect(token), null);
            Settings.Save();
            Connect();
            return null;
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return "Plex isn't responding. Check the internet connection."; }
    }

    // ---- Pages ----

    /// <summary>What lies beside the page on a wide screen has the page's own colour, such as black for a game.</summary>
    private void Surround()
    {
        var colour = (_stack.Count > 0 ? _stack.Peek().Background : null) ?? Ui.Background;
        var whole = _stack.Count > 0 && _stack.Peek() is DiscoverScreen or FairScreen or StoreScreen or CranePage or FoundScreen or AnimeScreen or AnimeTitleScreen or CableScreen { Choosing: true }; // Its picture goes on beside the page.
        if (colour == _surrounded && whole == _whole) return;
        _whole = whole;
        _behind.Fill = _surrounded = colour;
        var c = (colour as SolidColorBrush ?? (SolidColorBrush)Ui.Background).Color;
        (_sides[0].Fill, _sides[1].Fill) = whole ? (null, null) : (Middle.SideFill(c, true), Middle.SideFill(c, false));
    }
    private bool _whole;

    /// <param name="stay">The bar keeps the focus.</param>
    private void ShowRoot(Screen s, bool withBar = false, bool stay = false)
    {
        if (_plugin is not null || _kept.Count > 0)
        {
            // Plex became ready behind the app of a plugin, which stays where it is.
            var kept = new Stack<Screen>();
            var under = _kept.Count > 0 ? _kept.Last().Depth : _homeDepth;
            while (_stack.Count > under) kept.Push(_stack.Pop());
            while (_stack.Count > 0) { var gone = _stack.Pop(); _pages.Children.Remove(gone); LetGo(gone); }
            s.Visibility = Visibility.Collapsed;
            _stack.Push(s);
            _pages.Children.Insert(0, s);
            while (kept.Count > 0) _stack.Push(kept.Pop());
            var more = 1 - under;
            var all = _kept.Reverse().ToList();
            _kept.Clear();
            foreach (var (app, depth) in all) _kept.Push((app, depth + more));
            if (_plugin is not null) _homeDepth += more;
            return;
        }
        Preview.Stop();
        while (_stack.Count > 0) LetGo(_stack.Pop());
        _homeDepth = 0;
        _pages.Children.Clear();
        _barBox.Visibility = withBar ? Visibility.Visible : Visibility.Collapsed;
        _stack.Push(s);
        _pages.Children.Add(s);
        s.Visibility = Visibility.Visible;
        FocusBar(stay);
        s.OnShown();
        if (withBar && s is not BoardScreen) Appear(s, 0.985);
    }

    public void Open(Screen s)
    {
        if (_plugin is null && s is not FollowScreen && !IsOwn(s) && !Together.MayLeave()) return;
        if (_atHome)
        {
            _turn++;
            EndHomeward();
            _atHome = false;
            _homeDepth = _stack.Count;
            _ui.Visibility = Visibility.Visible;
            _ = _home.Dismiss();
        }
        Preview.Stop();
        if (s is PlexManageScreen) HideUnder(_stack.Peek(), _barBox.IsVisible ? _barBox.ActualHeight : 0); else _stack.Peek().Visibility = Visibility.Collapsed;
        _barBox.Visibility = Visibility.Collapsed;
        _stack.Push(s);
        _pages.Children.Add(s);
        s.SetActive(true);
        s.OnShown();
        if (s is BoardScreen board) board.Arrive(false);
        else if (s is not FoundScreen) Appear(s, 0.97); // Its parts come in one by one.
    }

    /// <summary>
    /// Leaves the film for the page about it: of the film, or of the series with this episode in focus. That page lies ready before the film
    /// goes, so that it comes back into it. Back leads on to where the film was started.
    /// </summary>
    internal async Task LeaveToPage(PlexItem item)
    {
        if (Together.Keeps()) return;
        if (!_playback.Active || _closing) return;
        var page = Page;
        if (page is not TitleScreen { } open || !open.IsAbout(item))
        {
            if (_stack.Count == 0) return;
            if (_atHome)
            {
                _turn++;
                _atHome = false;
                _homeDepth = _stack.Count;
                _home.Hide();
            }
            _stack.Peek().Visibility = Visibility.Collapsed;
            _barBox.Visibility = Visibility.Collapsed;
            page = open = item.Type == "episode" ? new ShowScreen(this, item.GrandparentRatingKey!, item.GrandparentTitle ?? "", item.ParentIndex) : new MovieScreen(this, item);
            _stack.Push(page);
            _pages.Children.Add(page);
            page.SetActive(true);
        }
        await Task.WhenAny(open.Seek(item), Task.Delay(800)); // The film goes on until then.
        if (_playback.Active && !_closing) await _playback.Stop();
    }

    /// <summary>A page comes forward when it opens, and settles back when the one over it closes.</summary>
    private static void Appear(Screen s, double from)
    {
        var scale = new ScaleTransform();
        (s.RenderTransform, s.RenderTransformOrigin) = (scale, new Point(0.5, 0.5));
        Ui.Animate(s, OpacityProperty, 1, 220, 0);
        Ui.Animate(scale, ScaleTransform.ScaleXProperty, 1, 260, from);
        Ui.Animate(scale, ScaleTransform.ScaleYProperty, 1, 260, from);
    }

    void IShell.ShowMenu(Func<IEnumerable<MenuItem>> items, string title, IReadOnlyList<News> news) => _escape.Open(null, () => { }, items, title, news: news);
    public void ShowMenu(Point? at, Func<IEnumerable<MenuItem>> items, string title, MenuCard? card = null) => _escape.Open(at, () => { }, items, title, card);
    public event Action? MenuClosed { add => _escape.Gone += value; remove => _escape.Gone -= value; }
    public void OpenMenu() => OpenEscape();
    public void ArrangeHome() => _home.Arrange();
    public void ChooseTheme() { EndHomeward(); _home.ChooseTheme(); }

    /// <summary>Leaves a page in sight until the one over it has faded in, so that they dissolve into each other.</summary>
    /// <param name="bar">The height of the tabs over it, which go at once. The page stays where it was.</param>
    private async void HideUnder(Screen page, double bar)
    {
        var margin = page.Margin;
        page.Margin = new Thickness(margin.Left, margin.Top + bar, margin.Right, margin.Bottom);
        await Task.Delay(280);
        page.Margin = margin;
        if (_stack.Count > 0 && _stack.Peek() != page) page.Visibility = Visibility.Collapsed;
    }

    /// <summary>The picture of a page that was closed fades away over the one it was opened from.</summary>
    private async void FadeAway(Screen gone)
    {
        gone.IsHitTestVisible = false;
        if (_barBox.Visibility == Visibility.Visible)
        {
            gone.Margin = new Thickness(0, -_barBox.ActualHeight, 0, 0); // The tabs are back and move the pages down.
            Ui.Animate(_barBox, OpacityProperty, 1, 240, 0);
        }
        _pages.Children.Add(gone);
        Ui.Animate(gone, OpacityProperty, 0, 240, 1);
        await Task.Delay(280);
        _pages.Children.Remove(gone);
    }

    private void Back()
    {
        if (_stack.Count > 1)
        {
            // The last page of an app takes its windows along when it closes, so its picture is taken while they are there.
            if (_stack.Count == _homeDepth + 1 && !_atHome && _kept.Count == 0) _early = LeaveBehind();
            Preview.Stop();
            var gone = _stack.Pop();
            if (!PutAway(gone, _early is not null)) gone.Close();
            _stack.Peek().Visibility = Visibility.Visible;
            if (_stack.Count == 1 && _kept.Count == 0) _barBox.Visibility = Visibility.Visible;
            if (_stack.Count == _homeDepth && _kept.Count > 0)
            {
                _plugin = null;
                FromUnder(); // It was opened from the page of another one.
                _ = Hdr.Off();
                _stack.Peek().OnShown();
                Appear(_stack.Peek(), 1.03);
            }
            else if (_stack.Count == _homeDepth)
            {
                Together.Anyway(GoHome); // The page may have closed by itself.
                DropEarly(); // Not at once, then without it.
            }
            else
            {
                _stack.Peek().OnShown();
                if (gone is PlexManageScreen && !_pages.Children.Contains(gone)) FadeAway(gone);
                if (_stack.Peek() is BoardScreen board) board.Arrive(true);
                else Appear(_stack.Peek(), 1.03);
            }
            Together.SeeNow(); // What was closed may have held up what the party has.
        }
        else if (_barBox.IsVisible) FocusBar(true);
        else GoHome();
    }

    private void FocusBar(bool on)
    {
        _barFocused = on && _barBox.Visibility == Visibility.Visible;
        if (_barFocused && !_bar.Active)
            { if (_tab is not null) _bar.Focus(_bar.Children.IndexOf(_tab.Chip)); WarmTabs(); } // Starts at the page that is open.
        _bar.Active = _barFocused;
        if (_stack.Count > 0) _stack.Peek().SetActive(!_barFocused);
    }

    public void FocusContent() => FocusBar(false);
    private List<string> _plexAddresses = [];

    public async Task<List<string>> PlexAddressesAsync()
    {
        if (_plexAddresses.Count > 0 || Token is not { } token) return _plexAddresses;
        try
        {
            var servers = await _account.GetServersAsync(token);
            // What a plugin looks for usually runs beside Plex: this server's addresses first, at home then outside, then the other servers'.
            _plexAddresses = servers.OrderByDescending(s => s.ClientIdentifier == Settings.ServerId).ThenByDescending(s => s.Owned)
                .SelectMany(s => s.Connections.Where(c => !c.Relay).OrderByDescending(c => c.Local).Select(c => c.Address).Append(s.PublicAddress ?? ""))
                .Where(a => System.Net.IPAddress.TryParse(a, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                .Distinct().Take(24).ToList();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
        return _plexAddresses;
    }

    public void CloseScreen() => Back();
    /// <summary>The page in front, when no app or film is.</summary>
    /// <summary>The page is open, though others may lie over it.</summary>
    internal bool Has(Screen page) => !_atHome && _stack.Contains(page);
    internal Screen? Page => _atHome || _stack.Count == 0 ? null : _stack.Peek();

    public void Watch(WebPlace place) => Watch(place, null);
    /// <param name="ready">Nothing of it is seen or heard before this, for somebody brings it to another place first.</param>
    internal void Watch(WebPlace place, Task? ready) => Choose(Together.Of(place), () => { _ready = ready; OpenFilm(place); _ready = null; }, (long)(place.At * 1000));
    private Task? _ready;

    /// <summary>Opens something of a streaming app that was chosen here, or first asks a party about it.</summary>
    public void PlayNow(WebPlace place) => OpenFilm(place);
    public void OpenPage(WebPlace place)
    {
        _keep = PageStays;
        SwitchTo(WebApp.All.First(a => a.Id == place.App), null, place.Page);
        _keep = false;
    }
    private void Choose(PartyItem? item, Action open, long from = 0)
    {
        _wanted = item is not null && Page is { } page && PageStays ? (item.App, item.Key, page) : null;
        if (!Together.Offer(item, Chosen, open, from: from)) open();
    }
    private (string App, string Key, Screen Page)? _wanted;
    /// <summary>Somebody chose this on the page that is still in front. A party opens it a moment later, and by itself.</summary>
    private bool Wanted(string app, string key) => _wanted is { } w && w.App == app && w.Key == key && Page == w.Page;

    /// <summary>Where a small menu about what has the focus comes up: on the button, or on the picture of the card. Null without either.</summary>
    private Point? Chosen
    {
        get
        {
            if (!_atHome && Page?.Pressed is { IsVisible: true } button && TitleMenus.InWindow(button, new Rect(button.RenderSize)) is { } b) return new(b.X + b.Width * 0.3, b.Bottom + 8 * UiScale);
            return PictureInFocus is { Area: { IsEmpty: false } a } && a.Width < Root.ActualWidth * 0.6 ? new(a.X + a.Width * 0.12, a.Y + a.Height * 0.62) : null;
        }
    }

    private void OpenFilm(WebPlace place)
    {
        _keep = PageStays;
        SwitchTo(WebApp.All.First(a => a.Id == place.App), place);
        _keep = false;
    }

    /// <summary>The app was opened from a page, which Back at its start goes back to instead of home.</summary>
    private bool _backToPage;

    public string? OpenOffer(string url, string title, string? service = null)
    {
        var to = OfferLink.Of(url, service, title);
        if (to.Film is { } film)
        {
            Watch(new WebPlace(to.App!, film, title, "", null, 0, 0, 0)); // Netflix and YouTube go straight to the film, which then plays.
            return null;
        }
        if (WebApp.All.FirstOrDefault(a => a.Id == to.App) is { } app)
        {
            if (to.Url is { } page) Choose(Together.Of(app.Id, page, title), () => { _keep = PageStays; SwitchTo(app, null, page); _keep = false; });
            else
            {
                _keep = PageStays;
                _ = Search(title, app.Id); // The link says nothing of use, so the app looks for the title itself.
                _keep = false;
            }
            return null;
        }
        if (to.Url is null) return "Can't open that address.";
        // A service VibeCast has no app for.
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(to.Url) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { return "Couldn't open a web browser."; }
        return "Opened in your web browser.";
    }

    public void SetSubtitles(SubtitleStyle style)
    {
        Settings.Subtitles = style;
        _playback.UseSubtitles();
        _web.Subtitles = style;
        SaveSoon();
    }

    public void SettingsChanged() { _web.TitleTheme = Settings.TitleTheme; TellRatings(); OwnVolume.Refresh(); TellVolume(); HoldVolumeKeys(); _remotes.Helper.Set(Settings.HomeStarts, Settings.RemoteWakes); if (_devSize is null) _cec.Refresh(Settings.CecInput, 2000); } // After the last step through the list.

    public List<(string Id, string Name)> AudioDevices()
    {
        try
        {
            return _playback.Engine().GetAwaiter().GetResult().Lib.AudioOutputDevices("mmdevice")
                .Where(d => !string.IsNullOrEmpty(d.DeviceIdentifier)).Select(d => (d.DeviceIdentifier, d.Description)).ToList();
        }
        catch (LibVLCSharp.Shared.VLCException) { return []; }
    }

    // ---- Playback ----

    public void Play(PlexItem item, bool fromStart = false) => Play(item, fromStart, null);

    /// <param name="start">Where it begins, in milliseconds, instead of where Plex has it.</param>
    internal async void Play(PlexItem item, bool fromStart, long? start)
    {
        if (_playback.Active || _starting || _naming) return;
        if (!Together.Asks) { PlayNow(item, null, fromStart, start); return; }
        var at = Chosen;
        (_naming, _choosing) = (true, item);
        PartyItem? named;
        try { named = await Together.Named(item); }
        finally { _naming = false; }
        if (_closing || _playback.Active || _starting) return;
        _wanted = named is not null && Page is { } page && PageStays ? (named.App, named.Key, page) : null;
        if (!Together.Offer(named, at, () => PlayNow(item, null, fromStart, start), from: start ?? (fromStart ? 0 : item.ViewOffset))) PlayNow(item, null, fromStart, start);
    }
    private bool _naming;

    public void PlayNow(PlexItem item, bool fromStart = false) => PlayNow(item, null, fromStart);

    /// <param name="air">It is on a channel, and begins where that is.</param>
    internal async void PlayNow(PlexItem item, Airing? air, bool fromStart = false, long? start = null)
    {
        if (!Together.MayLeave()) return;
        if (_playback.Active || _starting) return;
        if (_smallFilm is not null && !fromStart && start is null && Together.Returns(item)) return;
        if (air is null && Stages(item, Together.ForAll, () => PlayNow(item, null, fromStart, start))) return;
        var stage = _stack.Count > 0 && Page is StoreScreen { Opened: true } shop ? shop : null;
        _starting = true;
        if (_smallFilm is not null) Together.Corner.Close(); // There is one player for whole films.
        if (air is null) Together.Picked(Together.Of(item), start ?? (fromStart ? 0 : item.ViewOffset)); // A channel says so itself, for it may have a break.
        _cut?.TrySetResult();
        EndHomeward();
        while (_playback.Ending) await Task.Delay(15);
        if (_playback.Active || _closing) { _starting = false; return; }
        _ = KeepHome();
        if (stage is not null)
        {
            // The television of the viewing room fills the window, and stays until the film has a picture.
            _starting = false;
            (_stage, _playback.Behind, _leftAt) = (stage, true, null);
            await _playback.Play(Server, item, fromStart, null, start);
            return;
        }
        if (!_atHome && Page is StoreScreen shelf) { await shelf.Dim(); if (_playback.Active || _closing) { _starting = false; return; } }
        Sounds.Stop();
        Toys.Stop();
        ArcadeSound.Stop();
        var picture = PictureInFocus;
        _root.UpdateLayout();
        Uncover();
        var lifted = Preview.Lift(Handle, ViewSize, Dpi, Zoom.GrowMs);
        if (!lifted)
        {
            Preview.Stop();
            if (picture is { Image: { } image, Area: { IsEmpty: false } area }) _cover = ArtCover.Over(Handle, ViewSize, Dpi, image, area, 10 * UiScale);
            if (_cover is not null) await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded); // It is drawn before it moves.
        }
        _starting = false;
        if (_closing) return;
        _zoom.Corner = 10 * UiScale;
        var grown = _zoom.Grow(picture?.Area, lifted ? null : picture?.Image, ViewSize);
        _cover?.Grow(Zoom.GrowMs);
        Recede(false, Zoom.GrowMs);
        _grown = Drift(grown, _cover);
        if (!lifted) SharpenZoom(item);
        _leftAt = null;
        var playing = _playback.Play(Server, item, fromStart, air, start);
        await grown;
        if (_playback.Active)
        {
            _ui.Visibility = Visibility.Collapsed; // Nothing but video is drawn while a film plays.
            _home.Hide();
            SettleInPlex();
        }
        await playing;
    }

    // ---- From the video store ----

    private StoreScreen? _stage;
    private PlexItem? _choosing;

    /// <summary>When it is the box in the hand in the video store, or an episode of it, it first goes into its player there. False when it can begin at once.</summary>
    /// <param name="item">Null for what was chosen last.</param>
    /// <param name="all">Everybody in the store watches along.</param>
    internal bool Stages(PlexItem? item, bool all, Action go)
    {
        if (_atHome || _playback.Active || _stack.OfType<StoreScreen>().FirstOrDefault() is not { } shop || !_stack.TakeWhile(p => p != shop).All(p => p is BoardScreen or MessageScreen)) return false;
        item ??= _choosing;
        if (shop.Showing || Page == shop) return shop.Stages(item, all, go);
        if (!shop.Has(item)) return false;
        while (Page != shop) _stack.Pop().Close();
        shop.Visibility = Visibility.Visible;
        Preview.Stop();
        shop.OnShown();
        return shop.Stages(item, all, go);
    }

    /// <summary>The film has a picture, so the room gets dark, and the film comes out of that.</summary>
    private async void LeaveStage(StoreScreen stage)
    {
        const int settle = 140; // VLC's window is empty for a few frames after it is shown.
        var look = WholeLook;
        if (stage.Airs && Glide.Take(Handle, _video.Handle, look with { Opacity = 0 }) is { } glide)
        {
            _onTelevision = glide;
            _video.Visibility = Visibility.Visible;
            await Task.Delay(settle);
            if (_onTelevision == glide) await stage.Play(new(glide, _playback.Shape, look.Window.Size));
            if (_onTelevision != glide) return; // It was left, see LeaveFilm.
            _onTelevision = null;
            if (_playback.Active) glide.Move(look, look, 0); else HideVideo();
            glide.Dispose();
        }
        else
        {
            await stage.Darken();
            if (!_playback.Active) return;
            _video.Visibility = Visibility.Visible;
            await Task.Delay(settle);
        }
        if (!_playback.Active || _stage != stage) return;
        _ui.Visibility = Visibility.Collapsed;
        _home.Hide();
        SettleInPlex();
        (_stage, _playback.Behind) = (null, false);
        stage.Leaves();
    }
    private Glide? _onTelevision; // The film, while it is seen in the viewing room.
    private void EndStage() { var was = _stage; _stage = null; was?.Return(); }

    /// <summary>Plays what the party has on, whatever is here now.</summary>
    /// <summary>The id of the Plex server in use, the same for everybody who uses it.</summary>
    internal string? PlexId => Settings.ServerId ?? (Environment.GetEnvironmentVariable("VIBECAST_SERVER") is null || SignsIn ? null : Environment.GetEnvironmentVariable("VIBECAST_SERVER_ID") ?? "dev"); // Two test copies in a party can have different ones.
    /// <summary>What a party has on, in this Plex library. Null when it is not there.</summary>
    internal async Task<PlexItem?> FindForParty(string key) => key.StartsWith("server/", StringComparison.Ordinal)
        ? PartyPlaces.OnServer(key, PlexId) is { } id ? await Server.GetItemAsync(id) : null : await Server.FindForPartyAsync(key);

    /// <param name="still">Whether that is still so, for the host may have chosen another one by now.</param>
    /// <param name="key">What the party calls it.</param>
    internal async Task PlayFor(PlexItem item, bool fromStart, Func<bool> still, string? key = null, long? start = null)
    {
        if (_notice.IsOpen || _changes.IsOpen) PutAside(); // It would lie over the film, and take the first press.
        if (_playback.Active)
        {
            // Plex is open with a film already, so it goes straight on to this one.
            if (!still()) return;
            _escape.Close();
            await _playback.GoOnWith(item, fromStart, at: start);
            return;
        }
        if (Page is StoreScreen { Showing: true } && !_atHome && _crossing == 0) { _escape.Close(); PlayNow(item, null, fromStart, start); return; } // They have just seen it go into its player.
        // Over the page it was chosen on, the film opens as it does without a party.
        var here = PageStays && _crossing == 0 && !_home.Covering && key is not null && Wanted(PartyPlaces.Plex, key);
        if (!here && (_web.Active || _plugin is not null || _crossing != 0 || _home.Covering)) { await CrossTo(item, fromStart, still, start); return; }
        for (var i = 0; i < 100 && (_home.Moving || _home.Covering || _playback.Ending || _playback.Active) && !_closing; i++) await Task.Delay(50);
        if (!still()) return;
        _escape.Close();
        PlayNow(item, null, fromStart, start);
    }

    /// <summary>What is on now, for the one that starts after this one can't go on. It asks nothing that may take a while.</summary>
    internal Rescue.Place? WasOn()
    {
        _keyLog.Say("NOTHING CAN BE DRAWN ANY MORE, so VibeCast starts again");
        if (_playback is { Active: true, Item: { } film }) return new(film.RatingKey, null, null, film.Title, 0); // Plex knows the place.
        if (_web.App is not { } app) return null;
        var seen = Together.Seen;
        return seen.App == app.Id ? new(null, app.Id, seen.Key, Together.SeenTitle, seen.Player.At / 1000.0) : new(null, app.Id, null, null, 0);
    }

    /// <summary>A game saves where it is. The rest keeps its place by itself.</summary>
    internal void SaveAll() { foreach (var page in _stack) page.Close(); }

    /// <summary>After a crash: to what the party has on, which it opens by itself, or to what was on here.</summary>
    private async void GoBack()
    {
        if (!Rescue.TookOver) return;
        _keyLog.Say("This one took over");
        for (var i = 0; i < 80 && Link.Joined && !Together.There && !_closing; i++) await Task.Delay(100);
        if (_closing || !_atHome || _playback.Active) return;
        Together.Restarted();
        if (Together.Party?.Now?.Item is { } on && on.App != PartyItem.Game || Rescue.Was is not { } was) return;
        try
        {
            if (was.Plex is { } id)
            {
                for (var i = 0; i < 50 && !HasPlex && !_closing; i++) await Task.Delay(100);
                if (HasPlex && await Server.GetItemAsync(id) is { } film) await PlayFor(film, false, () => _atHome && !_closing);
            }
            else if (WebApp.All.FirstOrDefault(a => a.Id == was.Web) is { } app)
            {
                if (was.Key is not { } key) SwitchTo(app);
                else if (app.Id is "youtube" or "netflix") SwitchTo(app, new WebPlace(app.Id, key, was.Title ?? "", "", null, was.At, 0, 0));
                else SwitchTo(app, null, PartyPlaces.Address(app.Id, key));
            }
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { } // It stays at home.
    }

    private bool _starting;
    private TaskCompletionSource? _cut;
    private bool _left;
    internal double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;
    private (Rect Area, ImageSource? Image)? PictureInFocus => _atHome ? _home.Picture : _stack.Count == 0 ? null : _stack.Peek().Picture;

    private ArtCover? _cover;
    private async Task Drift(Task grown, ArtCover? cover)
    {
        await grown;
        if (cover is not null && _cover == cover && !_video.IsVisible) cover.Drift();
    }
    private void Uncover() { _cover?.Dispose(); _cover = null; }

    /// <summary>The film has a picture. A preview that filled the window while it loaded fades into it, and artwork dissolves from the middle out. The film itself is left alone.</summary>
    private async void ShowFilm()
    {
        const int fade = 380, part = 950, settle = 140; // VLC's window is empty for a few frames after it is shown.
        if (_stage is { } stage) { LeaveStage(stage); return; }
        if (_home.Covering) // It comes after the video of another app, see CrossTo.
        {
            var last = Hold();
            _video.Visibility = Visibility.Visible;
            await Task.Delay(settle);
            if (_playback.Active) _home.Hide();
            _ = Unveil(last, 0, fade);
            return;
        }
        _video.Visibility = Visibility.Visible;
        _zoom.Hide();
        if (Preview.Lifted)
        {
            await Task.Delay(settle);
            await Preview.Yield(fade);
            return;
        }
        if (_cover is not { } cover) return;
        await Task.WhenAll(Task.Delay(settle), _grown, cover.Prepare());
        if (_cover != cover) return;
        await cover.Part(part);
        if (_cover == cover) Uncover();
    }
    private Task _grown = Task.CompletedTask;

    private const int FlyMs = 400, RestMs = 0, PartMs = 320, MeltMs = 90;

    /// <summary>The page goes a little further away while a film opens over it, and comes back while one closes.</summary>
    private void Recede(bool back, int ms)
    {
        var page = _atHome ? (FrameworkElement)_home : _ui;
        var size = new ScaleTransform();
        (page.RenderTransform, page.RenderTransformOrigin) = (size, new Point(0.5, 0.5));
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Animate(size, p, back ? 1 : 0.94, ms, back ? 0.94 : 1);
    }
    private void StandStill() => _home.RenderTransform = _ui.RenderTransform = null;

    private (PlexItem Film, long At)? _leftAt; // For the page that comes back.
    private void TellLeft()
    {
        if (_leftAt is not var (film, at)) return;
        _leftAt = null;
        if (_atHome) _home.Left(film, at);
        else if (_stack.Count > 0 && _stack.Peek() is BoardScreen page) page.Left(film, at);
        _root.UpdateLayout();
    }

    /// <summary>The film flies back, standing still, to where it came from. The screen leaves HDR only after that. True when the home page is there.</summary>
    private async Task<bool> LeaveFilm()
    {
        _left = false;
        if (_onTelevision is { } small)
        {
            // Left before it had the window: the room gets dark, and one is at the shelf again.
            if (_stage is { } room) await room.Darken();
            _onTelevision = null;
            HideVideo();
            small.Dispose();
            EndStage();
            _left = true;
            return false;
        }
        if (_closing || WindowState == WindowState.Minimized || !_video.IsVisible) return false;
        _escape.Close();
        Preview.Stop();
        Uncover();
        var all = new Rect(0, 0, ViewSize.Width * Dpi, ViewSize.Height * Dpi);
        var full = new Glide.Look(all, all, 0, 1);
        using var glide = Glide.Take(Handle, _video.Handle, full);
        if (glide is null) return false;
        _left = true;
        _zoom.Clear();
        if (Page is StoreScreen shop && shop.Homes(_playback.Item)) await Settle(shop, new(glide, _playback.Shape, all.Size)); else await FlyBack(glide, full, _playback.Shape);
        HideVideo(); // Before it is given back, or it would flash.
        return _atHome;
    }

    /// <summary>Back to the video store, through its viewing room. Any button ends it at once.</summary>
    private async Task Settle(StoreScreen shop, StoreFilm? film)
    {
        StandStill();
        shop.Expect();
        _ui.Visibility = Visibility.Visible;
        _root.UpdateLayout();
        TellLeft();
        var cut = _cut = new TaskCompletionSource();
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        var home = shop.Home(film);
        await Task.WhenAny(home, cut.Task);
        shop.SkipHome();
        await home;
        if (_cut == cut) _cut = null;
    }

    // A film the party watches goes into the corner with its player. Windows draws its window smaller there, and the film itself knows nothing of it.
    private Glide? _smallFilm;
    private Rect _filmSpot;
    private Size _filmView;
    private const int SmallMs = 450;
    private Glide.Look WholeLook { get { var all = new Rect(0, 0, ViewSize.Width * Dpi, ViewSize.Height * Dpi); return new(all, all, 0, 1); } }
    /// <summary>The picture of the film in the whole window, without what stays black beside it.</summary>
    private Size FilmIn(Rect all) => all.Width / all.Height > _playback.Shape ? new(all.Height * _playback.Shape, all.Height) : new(all.Width, all.Width / _playback.Shape);
    /// <summary>The whole window, but in a very wide one without its black sides, which would go along otherwise.</summary>
    private Glide.Look MovingLook
    {
        get
        {
            var all = WholeLook.Window;
            var w = Math.Min(all.Width, Math.Max(FilmIn(all).Width, all.Height * 16 / 9));
            return new(all, new((all.Width - w) / 2, 0, w, all.Height), 0, 1);
        }
    }
    private Glide.Look SpotLook(Rect part)
    {
        var all = WholeLook.Window;
        var at = new Rect(Math.Round(part.X * all.Width), Math.Round(part.Y * all.Height), Math.Round(part.Width * all.Width), Math.Round(part.Height * all.Height));
        var film = FilmIn(all);
        var k = Math.Min(at.Width / film.Width, at.Height / film.Height); // As large as it fits, whatever the window looks like.
        var (w, h) = (all.Width * k, all.Height * k);
        return new(new Rect(at.X + (at.Width - w) / 2, at.Y + (at.Height - h) / 2, w, h), at, 0, 1);
    }

    /// <summary>Where the border of the corner is, there or around the whole film. Its line is then just outside of what is seen.</summary>
    private Rect Border(Rect part, bool whole)
    {
        var (all, at) = (WholeLook.Window, SpotLook(part).Seen);
        if (whole)
        {
            var film = FilmIn(all);
            var k = Math.Min(at.Width / film.Width, at.Height / film.Height);
            var (w, h) = (at.Width / k, at.Height / k);
            at = new((all.Width - w) / 2, (all.Height - h) / 2, w, h);
            var line = w * PartyCorner.Line / (1 - 2 * PartyCorner.Line);
            at = new(at.X - line, at.Y - line, w + 2 * line, h * (w + 2 * line) / w);
        }
        return new(at.X, at.Y, at.Width, at.Height * PartyCorner.Taller);
    }

    private async Task<bool> ShrinkFilm(bool plain)
    {
        _escape.Close();
        Preview.Stop();
        Uncover();
        if (_playback.Lent is not { } player || (_onTelevision ?? Glide.Take(Handle, _video.Handle, WholeLook)) is not { } glide) return false;
        var from = _onTelevision is null ? null : _stage?.Give();
        (_onTelevision, _stage) = (null, null);
        EnableWindow(_video.Handle, false); // The mouse is for what is under it.
        (_smallFilm, _filmSpot, _filmView, _left) = (glide, Together.Corner.Spot, ViewSize, true);
        _screenWaits |= Settings.HdrToRestore is not null;
        _zoom.Clear();
        Together.TakeFilm(player, _playback.Time.Length, SmallMs + 30);
        if (!plain)
        {
            StandStill();
            if (_atHome) _home.Return(); else _ui.Visibility = Visibility.Visible;
            if (Page is StoreScreen shop) shop.Return(); // It goes on in the corner, so nothing goes back into its box.
            _root.UpdateLayout();
            TellLeft();
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle); // The page is drawn before it comes into view.
        }
        if (_smallFilm != glide) return true;
        var (whole, there) = (Border(_filmSpot, true), Border(_filmSpot, false));
        if (Together.Corner.Item is { } on && Still.Of(Together.Corner.Print(on.Title).Picture) is { } border) glide.Surround(border, whole);
        glide.Around(whole, there, 0, 1, SmallMs, SmallMs / 3);
        glide.Move(from ?? MovingLook, SpotLook(_filmSpot), SmallMs);
        if (!plain) Recede(true, SmallMs);
        Settle(glide, plain);
        return true;
    }

    private async void Settle(Glide glide, bool plain)
    {
        await Task.Delay(SmallMs + 30);
        if (_smallFilm == glide && !_growing && !plain) StandStill();
        await Task.Delay(500); // The border itself has faded in over its picture.
        if (_smallFilm == glide && !_growing) glide.Surround(null, default);
    }

    /// <summary>The window or its corner has another size.</summary>
    internal void PlaceFilm(Rect spot)
    {
        if (_smallFilm is not { } glide || _growing || spot == _filmSpot && ViewSize == _filmView) return;
        (_filmSpot, _filmView) = (spot, ViewSize);
        _video.UpdateLayout();
        glide.Refit();
        var at = SpotLook(spot);
        glide.Move(at, at, 0);
    }

    private bool _growing;
    private async Task<bool> GrowFilm(Glide glide)
    {
        if (_growing) return true;
        _growing = true;
        try
        {
            Preview.Stop();
            glide.Refit();
            // A picture of the border takes its place and grows with the film.
            var (whole, there) = (Border(_filmSpot, true), Border(_filmSpot, false));
            if (Together.Corner.Item is { } on && Still.Of(Together.Corner.Print(on.Title).Picture) is { } border)
            {
                glide.Surround(border, there);
                await Task.Delay(20);
                if (_smallFilm != glide || _closing) return false;
            }
            Together.Corner.Lift();
            glide.Around(there, whole, 1, 0, SmallMs, SmallMs);
            glide.Move(SpotLook(_filmSpot), MovingLook, SmallMs);
            var flying = Task.Delay(SmallMs + 30);
            Recede(false, SmallMs);
            _turn++; // An app that is just opening stays away.
            if (_web.Active || _plugin is not null || _home.Covering) { _atHome = false; GoHome(); } // Under the film, where nobody sees it.
            await flying;
            for (var i = 0; i < 100 && (_web.Active || _plugin is not null || _home.Moving || _home.Covering) && !_closing && _smallFilm == glide; i++) await Task.Delay(30);
            if (_smallFilm != glide || _closing) return false;
            if (!_playback.TakeBack()) { Together.Corner.Close(); return false; }
            _smallFilm = null;
            EnableWindow(_video.Handle, true);
            glide.Dispose();
            _ui.Visibility = Visibility.Collapsed; // Nothing but video is drawn while a film plays.
            _home.Hide();
            SettleInPlex();
            if (_screenWaits && !_playback.IsHdr) _ = Hdr.Off();
            if (_soundWaits) SoundGone();
            (_screenWaits, _soundWaits) = (false, false);
            return true;
        }
        finally { _growing = false; StandStill(); }
    }

    /// <summary>The film in the corner ends.</summary>
    internal void EndFilm()
    {
        if (_smallFilm is not { } glide) return;
        _smallFilm = null;
        HideVideo(); // Before it is given back, or it would flash.
        glide.Dispose();
        EnableWindow(_video.Handle, true);
        _playback.EndSmall();
    }
    [DllImport("user32")] private static extern bool EnableWindow(nint hwnd, bool on);

    private void HideVideo()
    {
        ShowWindow(_video.Handle, 0);
        _video.Visibility = Visibility.Hidden;
    }

    /// <summary>
    /// Shows the page, and brings the still picture of the film to the place it came from. There the page's own picture comes in over it
    /// from the edges to the middle and takes its place. Any button ends it at once.
    /// </summary>
    private async Task FlyBack(Glide glide, Glide.Look full, double shape)
    {
        StandStill();
        var note = _atHome ? new WayHome("a film of the home page") : null;
        if (_atHome && _homePicture is not null) _home.Hold();
        if (_atHome) _home.Return(); else _ui.Visibility = Visibility.Visible;
        if (Page is StoreScreen shop) shop.Reappear();
        _root.UpdateLayout();
        TellLeft(); // Once it has its size again.
        note?.Step("the place");
        var cut = _cut = new TaskCompletionSource();
        // A picture of the home page lies under the film until the page itself is there. Any other page is drawn before it comes into view.
        var covered = _atHome && _homePicture is { } kept && _black is { } black && _home.Sheet is null && glide.Under(kept, full.Window.Size, 1.05, black, 0.45, FlyMs);
        if (covered) UncoverHome(glide, cut); else { await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded); await Drawn(); }
        if (_atHome && !covered) _ = _home.Landed();
        note?.Moving();
        var landing = _atHome ? _home.Landing : _stack.Peek() is BoardScreen board ? board.Landing
            : _stack.Peek().Picture is { } p ? (p.Area, (_, _) => null) : null;
        // Without a place of its own on the home page it goes where its app is.
        HomePlace? goal = landing is { } own && InSight(own.Area) ? new(own.Area, 10, own.Print) : _atHome && _home.PlexCard is { } card && InSight(card.Area) ? card : null;
        Dissolve? lid = null;
        if (goal is { } place)
        {
            var to = Dots(place.Area);
            var there = Glide.In(to, full.Window.Size, shape, place.Corner * UiScale * Dpi);
            VlcEngine.Log(FormattableString.Invariant($"home: into {to} as {there}"));
            glide.Move(full, there, FlyMs);
            var flying = Task.Delay(FlyMs + RestMs);
            if (!covered) Recede(true, FlyMs);
            // Windows moves the film, so there is time to draw this meanwhile.
            await Task.Delay(120);
            if (!cut.Task.IsCompleted && place.Picture((int)to.Width, (int)to.Height) is { } print) lid = await Dissolve.Ready(print, (int)to.Width, (int)to.Height, to.Size, false, new(1, 1));
            await Task.WhenAny(flying, cut.Task);
            note?.Shrunk();
            if (!cut.Task.IsCompleted)
            {
                if (lid is not null && glide.Lay(lid, to.TopLeft, false)) await Task.WhenAny(lid.Run(false, PartMs, _ => new(1, 1)), cut.Task);
                if (!cut.Task.IsCompleted)
                {
                    var melt = lid is null ? 220 : MeltMs;
                    glide.Fade(1, 0, melt);
                    await Task.WhenAny(Task.Delay(melt + 20), cut.Task);
                }
            }
        }
        else
        {
            var small = full.Window;
            small.Inflate(-small.Width * 0.06, -small.Height * 0.06);
            glide.Move(full, new(small, small, 10 * UiScale * Dpi, 0), 360);
            if (!covered) Recede(true, 360);
            await Task.WhenAny(Task.Delay(380), cut.Task);
        }
        if (_cut == cut) _cut = null;
        note?.Over();
        StandStill();
        if (lid is not null) { glide.Unlay(); lid.Dispose(); }
    }

    /// <summary>Most of it is on the screen. The page may have changed since the film was opened.</summary>
    private bool InSight(Rect area)
    {
        if (area.IsEmpty || area.Width < 1 || area.Height < 1) return false;
        var seen = Rect.Intersect(area, new Rect(ViewSize));
        return !seen.IsEmpty && seen.Width * seen.Height > 0.6 * area.Width * area.Height;
    }

    [DllImport("user32")] private static extern bool ShowWindow(nint hwnd, int how);

    /// <summary>The picture in the rows is small. Swaps in a larger one while the film loads.</summary>
    private async void SharpenZoom(PlexItem item)
    {
        if ((item.Type == "episode" ? item.Thumb ?? item.Art : item.Art) is not { } art) return;
        if (await Images.LoadAsync(PlexServer.ImagePath(art, 1920, 1080), 1920, CancellationToken.None) is { } image && _playback.Active) { _zoom.Sharpen(image); _cover?.Sharpen(image); }
    }

    private void OnFinished(string? error)
    {
        if (_closing) return;
        EndStage();
        if (_filmLeft)
        {
            // The home page is there already, and took the film's place.
            (_filmLeft, _left) = (false, false);
            HideVideo();
            return;
        }
        if (_crossing != 0 && _crossing == _turn)
        {
            // Another app comes, and a still picture lies over everything until then. So no page comes back.
            _left = false;
            Preview.Stop();
            Uncover();
            StandStill();
            _zoom.Clear();
            HideVideo();
            return;
        }
        var left = _left;
        _left = false;
        if (left)
        {
            if (_atHome) _home.Reload(); else if (_ui.IsVisible) _stack.Peek().OnShown();
            return;
        }
        _escape.Close();
        Preview.Stop();
        Uncover();
        StandStill();
        _video.Visibility = Visibility.Hidden;
        if (_atHome)
        {
            _zoom.Clear();
            _home.Enter();
            if (error is not null) _home.ShowMessage("Can't play this", error);
            return;
        }
        if (error is null && Page is StoreScreen shop)
        {
            // Its window is black, and so is the store at first.
            _zoom.Clear();
            if (shop.Homes(_playback.Item)) _ = Settle(shop, null); else { _ui.Visibility = Visibility.Visible; shop.Return(); shop.OnShown(); }
            return;
        }
        _ui.Visibility = Visibility.Visible;
        if (error is not null)
        {
            _zoom.Clear();
            Open(new MessageScreen("Can't play this", error, ("OK", Back)));
            return;
        }
        _root.UpdateLayout(); // The page has to be in place to say where the picture goes.
        _ = _zoom.Shrink(_stack.Peek().Picture?.Area, ViewSize, _stack.Peek().PictureBehind, 0.55);
        _stack.Peek().OnShown();
    }

    // ---- What a Bluetooth remote asks for ----

    /// <summary>Another program has the screen: the window is minimized, or a page that belongs behind a game is behind it.</summary>
    internal bool Aside => WindowState == WindowState.Minimized || Page is { Behind: true } && !_playback.Active && !InFront;

    /// <summary>Brings the window to the front for a button press. False when another program has the screen and keeps it.</summary>
    public bool ComeForward(bool restore)
    {
        if (_closing || (Aside && !restore)) return false;
        if (restore) OverGame.Leave();
        if (_devSize is not null) return true;
        if (WindowState == WindowState.Minimized) WindowState = Fullscreen || !_wasMaximized ? WindowState.Normal : WindowState.Maximized;
        if (!IsActive) Activate();
        return true;
    }

    /// <summary>Pauses whatever plays.</summary>
    public void PauseAll()
    {
        if (_playback.Active) _playback.SetPaused(true);
        else if (_web.Active) _web.OnNav(Nav.Pause);
    }

    /// <summary>Pauses whatever plays, and gives back what makes it go on.</summary>
    public Action? HoldAll()
    {
        if (_escape is { IsOpen: true, Quick: false }) return null; // It has paused everything already. The quick menu has not.
        if (_playback.Active)
        {
            if (_playback.Paused) return null;
            _playback.SetPaused(true);
            return () => { if (_playback.Active) _playback.SetPaused(false); };
        }
        if (_web.App is not { } app) return null;
        _web.SetPaused(true);
        return () => { if (_web.App == app) _web.SetPaused(false); };
    }

    /// <summary>The kind of field the on-screen keyboard is open for, or null.</summary>
    public string? TypingInto => _keyboard.IsOpen ? _keyboard.Kind : null;
    /// <summary>The box somebody can type in now, which takes what is spoken. Null when there is none, and what is spoken is a search or a command.</summary>
    internal SpokenBox? TypingBox => _escape.IsOpen ? _escape.Box : _keyboard.IsOpen ? _keyboard.Box : _playback.Active ? null : SpokenBox.On(KeyPage ?? (_atHome ? _home.Sheet : null));

    /// <summary>Searches an app, or the one in use. From the home page that is Plex, or YouTube for somebody without Plex. Says what is wrong if it cannot.</summary>
    public async Task<string?> Search(string words, string? id)
    {
        id ??= _web.App?.Id ?? (_connected ? "plex" : "youtube");
        if (id != "plex")
        {
            var app = WebApp.All.First(a => a.Id == id);
            SwitchTo(app);
            for (var i = 0; i < 100 && _web.App != app; i++) await Task.Delay(50); // A film fades out first.
            await _web.Search(app, words);
            return null;
        }
        if (!_connected) return "VibeCast is not connected to Plex";
        if (await ToPages() is { } wrong) return wrong == Overtaken ? null : wrong; // Whoever opened something else needs no message.
        if (!_connected) return null;
        if (_atHome || _stack.Peek() is not SearchScreen) Open(new SearchScreen(this, false));
        ((SearchScreen)_stack.Peek()).Search(words);
        return null;
    }

    private const string Overtaken = "Something else was opened meanwhile";

    /// <summary>Leaves a film or an app for VibeCast's own pages, so that one of them can open. Says why that isn't possible, or null.</summary>
    internal async Task<string?> ToPages()
    {
        if (!Together.MayLeave()) return "The party is locked to the host";
        _escape.Close();
        _notice.Close();
        _changes.Close();
        _welcome?.Close(true);
        _whoPage.Close(true);
        _keyboard.Close();
        var turn = ++_turn;
        if (_playback.Active) await _playback.Stop(!_atHome);
        if (_closing || turn != _turn || _stack.Count == 0) return Overtaken;
        if (_web.App is not null)
        {
            _atHome = false;
            _backToPage = false;
            FromUnder();
            ShowPlex();
        }
        return null;
    }

    /// <summary>The plugin whose app is open.</summary>
    private RunningPlugin? PluginHere() => _plugin is { } app ? Plugins.Running.FirstOrDefault(r => r.Apps.Contains(app)) : null;

    /// <summary>One page of the settings over the app that is open, for that app alone.</summary>
    private void OpenOver(string name)
    {
        if (name == "Profiles") Open(new AppSettingsScreen(name, new ProfilesScreen(this)));
        else if (name == "Accounts") Open(new AppSettingsScreen(name, OptionsPage.Accounts(this)));
        else if (PluginHere() is { } r && r.Manifest.Name == name) Open(new AppSettingsScreen($"{name} settings", SettingsScreen.OfPlugin(this, r)));
    }

    public void ShowSettings(string section)
    {
        // An app that asks for its own settings gets only those, so Back leads straight to it.
        if (!_atHome && PluginHere() is { } r && r.Manifest.Name == section && SettingsScreen.HasSection(r)) { OpenOver(section); return; }
        if (_atHome) _home.OpenSettings(section);
        else Open(new SettingsScreen(this).At(section));
    }

    public void ShowSettings() => OwnSettings();

    /// <summary>The settings, which everybody may open at any time, also while the party is locked to its host. What they follow goes on under them.</summary>
    private void OwnSettings(string? section = null)
    {
        if (Page is FollowScreen && !_web.Active && !_playback.Active) { Open(section is null ? new SettingsScreen(this) : new SettingsScreen(this).At(section)); return; }
        Together.Anyway(GoHome);
        if (section is null) _home.OpenSettings(); else _home.OpenSettings(section);
    }

    /// <summary>A page that is about whoever is here, and not about what there is to watch or play.</summary>
    private static bool IsOwn(Screen? s) => s is SettingsScreen or AppSettingsScreen or StepsScreen or WriteScreen or ChoicesScreen or ProfileScreen or ProfilesScreen or PartyStartScreen or PartySetupScreen
        or SignInScreen or PinScreen or MessageScreen or PluginsScreen or ControllersScreen or ReceiversScreen or RemotesScreen or ServerScreen or ThemePicker;

    /// <summary>The person here has something of their own open, such as the settings, or a menu. What comes from the party waits until it is closed.</summary>
    internal bool Occupied => _escape.IsOpen || Typing || Voice.IsOpen || !_playback.Active && !_web.Active && (_atHome ? _home.Sheet is not (null or PlanesScreen) : IsOwn(Page));

    /// <summary>The microphone button was pressed for the first time.</summary>
    public void OfferVoiceSearch()
    {
        if (_escape.IsOpen) _escape.Close();
        var resume = HoldAll();
        _escape.Open(null, () => resume?.Invoke(), () =>
        [
            new("Turn on voice search", () => { Settings.VoiceSearch = true; Settings.Save(); Speech.Fetch(); })
                { Icon = MenuIcons.Microphone, Help = "Downloads 190 MB once. Speech is processed on this PC and never sent anywhere. English only." },
            new("Not now", () => { }) { Icon = MenuIcons.Previous },
        ], "Voice search");
    }

    // ---- Game controllers ----

    /// <summary>Asked on the thread that reads controllers.</summary>
    private bool _padsOn => TakesDevices && (Settings.PadsMove || _pads.Shown);
    private bool _fromPad;
    private object? _padBy; // Who gave the last press, and when it was done.
    private long _padAt;
    private PadInfo? _lastPad;
    internal PadHints PadHints => _padHints;
    internal Controllers Pads => _pads;

    /// <summary>The plugin that reads controllers itself, while the page in front is its own. It steers there, for only it knows what a game or its pages need.</summary>
    private RunningPlugin? PadPlugin => Together.Steers || _playback.Active || _web.Active || _home.Covering || Page is not { } page ? null : Plugins.Running.FirstOrDefault(r => r.ReadsPads && r.Made(page));

    /// <summary>What the buttons would be for now, for the line that says so.</summary>
    internal PadHints.Place PadPlace => _closing || _escape.IsOpen || Trying.IsOpen || Over.IsOpen || Carded || Typing || _home.Covering || _home.Moving || _home.Telling || _opening.Arriving || _playback.Ending || Voice.IsOpen ? PadHints.Place.None
        : _playback.Active ? _playback.TracksOpen ? PadHints.Place.None : PadHints.Place.Film : _web.Active ? PadHints.Place.Web
        : PadPlugin is not null || Page is { Busy: true } or PinScreen or WriteScreen or SearchScreen or DiscoverScreen or StoreScreen or CranePage || Flight is not null ? PadHints.Place.None : PadHints.Place.Page;

    /// <summary>
    /// Runs a press, unless it is not this one's turn. The plugin and VibeCast see the same press at nearly the same time. When it opens or closes a
    /// page of the plugin, the turn changes in between, and the other one would press again on the new page.
    /// </summary>
    private void Pad(object by, Action press)
    {
        if (PadPlugin is { } p ? by != p : by is RunningPlugin) return;
        if (_padBy is not null && _padBy != by && Environment.TickCount64 - _padAt < 150) return;
        _fromPad = true;
        try { press(); }
        finally { (_fromPad, _padBy, _padAt) = (false, by, Environment.TickCount64); }
    }

    internal void OnPluginPad(RunningPlugin plugin, Nav key)
    {
        if (InHand.With != Hand.Controller) InHand.Take(Hand.Controller, (_lastPad ?? _pads.All.FirstOrDefault())?.Style ?? PadStyle.Other);
        if (key == Nav.Escape && _escape.IsOpen && _escape.OpenedAgo < 300) return; // The press that has just opened it, heard a second time.
        // Until this very moment VibeCast did not know that the plugin reads them, but it has read them itself all along.
        if (Settings.PadsMove || PadPlugin == plugin) Pad(plugin, () => Dispatch(key));
        else { _fromPad = true; try { Dispatch(key); } finally { _fromPad = false; } }
    }

    internal void OnPad(PadInfo pad, PadButton b)
    {
        if (_closing || _pads.Trying || Saver.On && RemoteActions.Wake()) return;
        if (!Settings.PadsMove) return; // Only shown in the settings.
        if (b == PadButton.South && !InGame) _steam.Chosen();
        if (b == PadButton.Guide && !(pad.Unsure && PadPlace == PadHints.Place.Page))
        {
            _lastPad = pad;
            InHand.Take(Hand.Controller, pad.Style);
            OnLogo();
            return;
        }
        _lastPad = pad;
        InHand.Take(Hand.Controller, pad.Style);
        if (Reacts(b)) return;
        if (b == PadButton.View && PadPlugin is not null && !InGame && !_escape.IsOpen) { View(); return; } // The pages of a plugin have no use for it.
        if (PadPlugin is null && Page is { Busy: true } && KeyPage is not null) return; // It is in the middle of something and has not said what controllers are to it.
        Pad(this, () =>
        {
            if (RemoteActions.Wake()) return;
            if (pad.Unsure && PadPlace == PadHints.Place.Page) { AskPad(pad, true); return; }
            Do(b);
            _padHints.Look();
        });
    }

    /// <summary>
    /// The button with the logo: the menu of a game while one is played, and the home page from everywhere else. A plugin may hear the same press, and
    /// a game usually opens its menu by itself, but not every controller tells it. So this only does what has not happened by then.
    /// </summary>
    private async void OnLogo()
    {
        if (RemoteActions.Wake() || _opening.Arriving) { _opening.Skip(); return; }
        if (RemoteActions.Trying) { Dispatch(Nav.Back); return; }
        var aimed = Together.Aim.IsOn; // Then the button only puts that away.
        Together.Aim.Stop();
        if (OverGame.Press()) return;
        if (!InGame) { (_padBy, _padAt) = (this, Environment.TickCount64); PressHome(isDown: () => _pads.LogoHeld, there: !aimed); return; }
        await GameMenu();
        // It is there already, and goes again when the button is held.
        if (Together.Party is not null && InGame) MenuHold.Down(() => { }, ms: 400, isDown: () => _pads.LogoHeld, held: BackToParty);
    }

    private async Task GameMenu()
    {
        if (_escape.OpenedAgo < 300 || _padBy is RunningPlugin && Environment.TickCount64 - _padAt < 150) return;
        if (!_escape.IsOpen)
        {
            var page = Page;
            await Task.Delay(200);
            if (_escape.IsOpen || _closing || page != Page || !InGame) return;
        }
        (_fromPad, _padBy, _padAt) = (true, this, Environment.TickCount64);
        // Over the game lies a page of its own, such as the one of its saves. Behind that is the menu.
        try { Dispatch(Page is { Busy: true } || _escape.IsOpen ? Nav.Escape : Nav.Back); }
        finally { _fromPad = false; }
    }

    /// <summary>A film or a game is what lies under the menu.</summary>
    internal bool PictureUnder => _playback.Active || InGame;
    /// <summary>The same for the video of an app that can have a filter.</summary>
    internal bool VideoUnder => PictureUnder || _web.App is { } app && WebHost.CanFilter(app);
    /// <summary>A game is played, and nothing but a page or menu of its own lies over it.</summary>
    internal bool InGame => !_atHome && !_playback.Active && !_web.Active && _stack.Any(p => p.Busy);

    /// <summary>
    /// Asks which controller it really is. The adapter can't report which controller is paired, so somebody has to, once. Closing the question the first time
    /// leaves it at what it says, and it is not asked again.
    /// </summary>
    internal void AskPad(PadInfo pad, bool first)
    {
        PadStyle[] all = [PadStyle.PlayStation5, PadStyle.PlayStation4, PadStyle.PlayStation3, PadStyle.Xbox, PadStyle.Xbox360, PadStyle.Switch, PadStyle.Other];
        void Say(PadStyle? s)
        {
            if (s is { } style) Settings.PadLooks[pad.Kind] = style;
            else Settings.PadLooks.Remove(pad.Kind);
            Settings.Save();
            PadLooks.Set(Settings.PadLooks);
        }
        if (first) Say(pad.Own);
        _escape.Open(null, () => { }, () =>
        [
            .. all.Select(s => new MenuItem(s == PadStyle.Other ? "Other controller" : PadPicture.NameOf(s), () => Say(s), Current: PadLooks.Chosen(pad.Kind) && !first && pad.Style == s) { Radio = true }),
            new("Detect automatically", () => Say(null), Current: !PadLooks.Chosen(pad.Kind)) { Radio = true, Value = () => PadPicture.NameOf(pad.Own) },
        ], "Select controller type", new MenuCard("Select controller type", first ? "The adapter can't report which controller is paired" : pad.Name,
            Mark: size => MenuIcons.Draw(MenuIcons.Pad, size, System.Windows.Media.Brushes.White), Fill: Ui.PanelHigh));
    }

    /// <summary>Somebody else is in the party, and nothing lies over what is on.</summary>
    internal bool MayReact => Together.CanReact && !Typing && Free;
    /// <summary>The same buttons lead to the party in a game while nobody else is there.</summary>
    internal bool MayGather => InGame && Together.There && !Together.CanReact && !Typing && Free;
    private bool Free => !_closing && !_escape.IsOpen && !Trying.IsOpen && !Over.IsOpen && !Carded && !_home.Covering && !_opening.Arriving && !_playback.Ending && !Voice.IsOpen;
    /// <summary>The characters can be clicked: nothing lies over them.</summary>
    /// <summary>What is on. When that changes, nobody aims at it any more.</summary>
    internal (bool, bool, object?, object?, bool) Scene => (_atHome, _playback.Active, _web.App, _plugin, InGame);
    internal bool MayAim => Together.CanReact && Free && !Typing && WindowState != WindowState.Minimized;
    internal bool MayTouch => !Together.Aim.IsOn && Together.CanReact && Free && !Together.Quick.IsOpen && !Together.Talk.IsOpen && WindowState != WindowState.Minimized;

    /// <summary>What became of a reaction or a message, never what it was, for when it is said that they don't work.</summary>
    internal void PartyLog(string what) => _keyLog.Say("Party: " + what);

    private System.Windows.Threading.DispatcherTimer? _reacts;
    /// <summary>
    /// Brings up the emojis for the party, or closes them. Whoever asks for them gets them or is told why not: what is just opening is waited for, and
    /// a menu makes way.
    /// </summary>
    internal void React()
    {
        if (!Together.There || _closing) return;
        _lastInput = Environment.TickCount64;
        _reacts?.Stop();
        if (Together.Aim.IsOn) { Together.Aim.Stop(); return; }
        if (Together.Quick.IsOpen) { Together.Quick.Close(); return; }
        if (!Together.CanReact)
        {
            if (InGame && _escape is { IsOpen: true, Asks: false }) _escape.Close();
            if (MayGather) Together.Press(); else Together.Alone();
            return;
        }
        if (_escape is { IsOpen: true, Asks: false }) _escape.Close();
        if (Together.Talk.IsOpen) Together.Talk.Close();
        if (MayReact) { if (!Together.Answer()) Together.OpenQuick(); return; }
        PartyLog($"reactions have to wait for {Taker}");
        var until = Environment.TickCount64 + 5000;
        _reacts = new(TimeSpan.FromMilliseconds(100), System.Windows.Threading.DispatcherPriority.Background, (_, _) =>
        {
            if (!MayReact && Environment.TickCount64 < until) return;
            _reacts!.Stop();
            if (MayReact) Together.OpenQuick(); else PartyLog($"reactions didn't open because of {Taker}");
        }, Dispatcher);
    }

    /// <summary>What a press of the Menu button and holding it have in common.</summary>
    internal MenuHold MenuHold { get; }

    /// <summary>
    /// The Menu button is held: the emojis come up over whatever is on, and a menu makes way for them. False without anybody to see them, and then it is
    /// the same as a press.
    /// </summary>
    private bool HoldMenu()
    {
        if (!Together.CanReact || !MakeWay()) return false;
        React();
        return true;
    }

    /// <summary>Whatever lies over the page or the film goes, for the party. False while something does that has to stay.</summary>
    private bool MakeWay()
    {
        if (_closing || Aside || RemoteActions.Trying || OverGame.Open || OverGame.HasScreen || OverGame.Moving || _escape is { IsOpen: true, Asks: true } || _keyboard.IsOpen
            || Trying.IsOpen || Over.IsOpen || Carded || _home.Covering || _opening.Arriving || _playback.Ending || Voice.IsOpen) return false;
        _lastInput = Environment.TickCount64;
        Pointer.Hide();
        Preview.Stop();
        _home.PutDown();
        Together.Aim.Stop();
        if (_escape.IsOpen) _escape.Close();
        return true;
    }

    private long _stickAt;
    private PadButton _stick;
    /// <summary>
    /// A stick that is pressed in brings up the emojis, and in a game, which may use each of them, both together. From then on the buttons choose one,
    /// also over a game, which leaves them alone until that is over.
    /// </summary>
    private bool Reacts(PadButton b)
    {
        if (Together.Aim.IsOn) { _lastInput = Environment.TickCount64; Together.Aim.OnPad(b); return true; }
        if (b is (PadButton.LeftStick or PadButton.RightStick) && (Together.Quick.IsOpen || MayReact || MayGather || Together.Party is not null && Free && !Typing))
        {
            var (now, both) = (Environment.TickCount64, _stick != b && Environment.TickCount64 - _stickAt < 250);
            (_stick, _stickAt) = (b, both ? 0 : now);
            if (!InGame && b == PadButton.LeftStick || InGame && both || Together.Quick.IsOpen && !both) React(); // Both at once are one press, not one to open it and one to close it.
            return !InGame && b == PadButton.LeftStick;
        }
        if (Together.Quick.IsOpen && b == PadButton.View) { Together.OpenPanel(); return true; }
        // The plugin that reads controllers leaves them alone while the messages lie over its game, so they are taken here, also for a menu over them.
        if (InGame && Together.Talk.IsOpen && !_escape.IsOpen && !Voice.IsOpen && Together.Talk.OnPad(b)) { _lastInput = Environment.TickCount64; return true; }
        if (InGame && Together.Talk.IsOpen)
        {
            if (b switch
                {
                    PadButton.Up => Nav.Up, PadButton.Down => Nav.Down, PadButton.Left => Nav.Left, PadButton.Right => Nav.Right, PadButton.South => Nav.Select, PadButton.East => Nav.Back, PadButton.West => Nav.PlayPause, PadButton.Menu => Nav.Escape,
                    _ => (Nav?)null,
                } is { } way) Dispatch(way);
            return true;
        }
        if (!Together.Quick.IsOpen) return false;
        _lastInput = Environment.TickCount64;
        if (b switch
            {
                PadButton.Up => Nav.Up, PadButton.Down => Nav.Down, PadButton.Left => Nav.Left, PadButton.Right => Nav.Right, PadButton.South => Nav.Select,
                PadButton.East or PadButton.Menu or PadButton.View => Nav.Back, _ => (Nav?)null,
            } is { } nav) Together.Quick.OnNav(nav);
        return true;
    }

    /// <summary>What a note offers, and else the same as the Menu button beside it.</summary>
    private void View()
    {
        _lastInput = Environment.TickCount64;
        if (!_escape.IsOpen && Together.Note is { IsOpen: true } note && note.Use()) return;
        Dispatch(Nav.Escape);
    }

    /// <summary>Held, the Menu button of a controller brings up the emojis, as on a remote.</summary>
    private void HoldStart() => MenuHold.Down(() => { _fromPad = true; try { Dispatch(Nav.Escape); } finally { _fromPad = false; } }, isDown: () => Pads.Holding);

    private void Do(PadButton b)
    {
        // A menu, a notice or the like lies over everything and only knows the plain moves.
        var over = _escape.IsOpen || Trying.IsOpen || Over.IsOpen || Carded || _home.Covering || _opening.Arriving || _playback.Ending || Voice.IsOpen;
        if (_escape.OnPad(b)) { _lastInput = Environment.TickCount64; return; }
        if (!over && Together.Talk.IsOpen && Together.Talk.OnPad(b)) { _lastInput = Environment.TickCount64; return; }
        if (!over && _keyboard.IsOpen && _keyboard.OnPad(b)) { _lastInput = Environment.TickCount64; return; }
        if (!over && (KeyPage switch { SearchScreen s => s.OnPad(b), StepsScreen j => j.OnPad(b), ProfileScreen p => p.OnPad(b), WriteScreen t => t.OnPad(b), DiscoverScreen d => d.OnPad(b), _ => !Typing && Flight?.OnPad(b) == true })) { _lastInput = Environment.TickCount64; return; }
        var film = !over && _playback.Active && !_playback.TracksOpen && !Typing;
        if (!over && _web.Active && !Typing && b is PadButton.LeftShoulder or PadButton.RightShoulder)
        {
            _lastInput = Environment.TickCount64;
            _web.OnShoulder(b == PadButton.RightShoulder);
            return;
        }
        if (!InGame && b == PadButton.View && (_escape.IsOpen || !over && !Typing)) { View(); return; }
        if (!InGame && b == PadButton.Menu && !over && !Typing && Together.CanReact) { HoldStart(); return; }
        if (!over && b is PadButton.LeftTrigger or PadButton.RightTrigger && TabsShown) { _lastInput = Environment.TickCount64; StepTab(b == PadButton.LeftTrigger ? -1 : 1); return; }
        Nav? nav = b switch
        {
            PadButton.Up => Nav.Up, PadButton.Down => Nav.Down, PadButton.Left => Nav.Left, PadButton.Right => Nav.Right,
            PadButton.South => Nav.Select, PadButton.East => Nav.Back, PadButton.North => Nav.Menu, PadButton.West => Nav.PlayPause, PadButton.Menu => Nav.Escape,
            PadButton.LeftShoulder => film ? Nav.Rewind : Nav.PageUp, PadButton.RightShoulder => film ? Nav.Forward : Nav.PageDown,
            // In a film these go five minutes.
            PadButton.LeftTrigger when film => Nav.PageDown, PadButton.RightTrigger when film => Nav.PageUp,
            _ => null,
        };
        if (nav is { } n) Dispatch(n);
    }

    // ---- Remote, keyboard and mouse ----

    internal void Dispatch(Nav key)
    {
        if (Saver.Wake()) return;
        if (!_fromPad && InHand.With == Hand.Controller) InHand.Take(Settings.RemoteLast ? Hand.Remote : Hand.Keyboard, holds: Settings.RemoteHolds); // From somewhere that doesn't say what it is.
        _lastInput = Environment.TickCount64;
        MenuHold.Up(); // Pressed just before this one.
        if (_closing || OverGame.Moving) return;
        Uncard();
        _keyLog.Took(Taker);
        Pointer.Hide();
        if (_opening.Arriving) { _opening.Skip(); return; }
        if (Voice.OnNav(key)) return;
        if (Together.Aim.IsOn && Together.Aim.OnNav(key)) return;
        if (key is Nav.Back or Nav.Escape) Together.Note.Close(); // Besides what it does otherwise.
        if (Together.Quick.IsOpen)
        {
            if (key == Nav.Menu) Together.OpenPanel(); // For a remote, which has no button for the party.
            else Together.Quick.OnNav(key);
            return;
        }
        if (key == Nav.Escape && RemoteActions.Trying) key = Nav.Back; // Ends the trying, and opens no menu.
        _hurry?.TrySetResult();
        (Page as CranePage)?.Rush();
        if (_webLeaves) EndHomeward(); // Keys must not go to a website that is on its way out.
        if (_playback.Ending)
        {
            _cut?.TrySetResult();
            if (!_left && !_filmLeft) return; // Nothing is on the screen that a key could be meant for.
        }
        else _cut?.TrySetResult();
        var inMenu = _escape.IsOpen || Typing || (!_web.Active && !_home.Covering);
        if (inMenu && key == Nav.Select) Sounds.Play(Cue.Select);
        else if (key == Nav.Escape || (inMenu && key == Nav.Back)) Sounds.Play(Cue.Back);
        if (key == Nav.Escape && !_escape.IsOpen && (Trying.OnNav(key) || Over.OnNav(key))) return;
        if (key == Nav.Escape)
        {
            Preview.Stop();
            _home.PutDown();
            if (_escape.IsOpen) _escape.Close();
            else if (_changes.IsOpen) _changes.Close();
            else if (_notice.IsOpen) _notice.Close();
            else if (_welcome is { IsOpen: true }) _welcome.OnNav(key);
            else if (_whoPage.IsOpen) _whoPage.OnNav(key);
            else if (Together.Talk.IsOpen) Together.Talk.Close();
            else if (_keyboard.IsOpen) _keyboard.Close();
            else if (_playback.TracksOpen) _playback.OnNav(Nav.Back);
            else if (_web.Active || _playback.Active || Page?.OnEscape() != true) OpenEscape();
            return;
        }
        if (_escape.IsOpen) { _escape.OnNav(key); return; }
        if (Trying.OnNav(key) || Over.OnNav(key)) return;
        if (_changes.IsOpen) { _changes.OnNav(key); return; }
        if (_notice.IsOpen) { _notice.OnNav(key); return; }
        if (_welcome is { IsOpen: true }) { _welcome.OnNav(key); return; }
        if (_whoPage.IsOpen) { _whoPage.OnNav(key); return; }
        if (Together.Talk.IsOpen) { Together.Talk.OnNav(key); return; }
        if (_keyboard.IsOpen) { _keyboard.OnNav(key); return; }
        if (_home.Covering)
        {
            if (key != Nav.Back) return;
            if (_backToPage) BackToPage(); else GoHome(); // Changed their mind while it was loading.
            return;
        }
        if (_web.Active)
        {
            if (key == Nav.Menu) OfferTitleOrMenu();
            else _web.OnNav(key, _fromPad ? () => Pads.Holding : null);
            return;
        }
        // While it is on the television in the video store, there is nothing to do but to go on or back.
        if (_playback.Active && _stage is { } room && key != Nav.Back) { room.OnNav(key); return; }
        if (_playback.Active) { _playback.OnNav(key); return; }
        if (Together.TakesNav(key)) return;
        if (_atHome)
        {
            if (_home.OnNav(key)) return;
            if (key == Nav.Back && Together.Corner.IsOpen) Together.Go(); // One step back is the film that was left.
            else if (key is Nav.Back or Nav.Menu) OpenEscape();
            return;
        }
        if (_barFocused)
        {
            if (key is Nav.PageUp or Nav.PageDown) { StepTab(key == Nav.PageUp ? -1 : 1); return; }
            var was = _bar.Index;
            if (_bar.OnNav(key)) { if (_bar.Index != was && _barFocused) FollowTab(); return; }
            if (key == Nav.Down) { SettleTab(); FocusBar(false); }
            else if (key == Nav.Back) GoHome();
            else if (key == Nav.Menu) OpenEscape();
            return;
        }
        if (_stack.Count == 0 || _stack.Peek().OnNav(key)) return;
        if (key == Nav.Back) Back();
        else if (key == Nav.Menu) OpenEscape();
        else if (key == Nav.Up) FocusBar(true);
    }

    /// <summary>Tells the page in front that a button of a remote went down, if it wants to know how long that is held and nothing lies over it.</summary>
    /// <returns>What to do once it is let go. Null when the button goes its usual way.</returns>
    internal Action? GiveHeld(Nav key)
    {
        if (Together.Aim.Hold(key) is { } shines) { _lastInput = Environment.TickCount64; return shines; }
        if (RemoteActions.Trying || KeyPage is not { } page || Taker != page.GetType().Name || _playback.Ending || OverGame.Moving) return null;
        var plugin = page is StoreScreen store ? store.OnHeld : page is CranePage cranes ? cranes.OnHeld : Plugins.Running.FirstOrDefault(r => r.Held is not null && r.Made(page))?.Held;
        if (plugin is not { } takes || !takes(key, true)) return null;
        _lastInput = Environment.TickCount64;
        MenuHold.Up();
        Uncard();
        _keyLog.Took(Taker);
        Together.Note.Close();
        return () => { _lastInput = Environment.TickCount64; takes(key, false); };
    }

    /// <summary>Back, as Windows tells of it. When it comes from a remote that says itself how long it is held, a page may have it from there, now or in a moment.</summary>
    private async void BackByWindows()
    {
        if (Plugins.Running.Any(r => r.Held is not null))
        {
            await Task.Delay(40);
            if (_closing || RemoteActions.GaveBack) return;
        }
        Dispatch(Nav.Back);
    }

    /// <summary>
    /// Esc on a keyboard goes back one step, as Back does. Only on the home page, where nothing is left to go back from, does it bring up the menu.
    /// Unlike Backspace it never deletes what was typed.
    /// </summary>
    internal void OnEscapeKey()
    {
        if (_closing) return;
        Together.Note.Close();
        if (_opening.Arriving || _playback.Ending || Voice.IsOpen || RemoteActions.Trying) { Dispatch(Nav.Back); return; }
        if (Typing && !_escape.IsOpen && !Trying.IsOpen && !Over.IsOpen && !Carded) { Dispatch(Nav.Escape); return; } // Closes it.
        _escape.OnEscape();
        if (KeyPage?.OnEscape() == true)
        {
            // A game shows a menu of its own.
            _lastInput = Environment.TickCount64;
            Pointer.Hide();
            Sounds.Play(Cue.Back);
            return;
        }
        if (!_web.Active || _home.Covering || _escape.IsOpen) { Dispatch(Nav.Back); return; }
        Keyboard.Focus(this); // Until the key is up. The browser would take its release as leaving full screen.
        _lastInput = Environment.TickCount64;
        Pointer.Hide();
        _web.OnEscape();
        _web.FocusPage();
    }

    /// <summary>Starts a search with what was typed on a page that has no other use for letters.</summary>
    internal void TypeToSearch(string text)
    {
        if (Page is SearchScreen open) { open.OnText(text); return; }
        var search = new SearchScreen(this, true);
        Open(search);
        search.OnText(text);
    }

#if DEBUG
    /// <summary>For checks: where the focus is.</summary>
    internal string Keys => $"bar={_barFocused} pages={_stack.Count} writing={Writing} " + (_atHome ? _home.Where : KeyPage is BoardScreen b ? b.Where : "");
#endif

    /// <summary>A key for a menu, which means something else when it is held.</summary>
    private void HoldKey(Key key, Nav press)
    {
        if (_web.Active) Keyboard.Focus(this); // The browser would open a menu of its own when the key is let go.
        MenuHold.Down(() => Dispatch(press), KeyInterop.VirtualKeyFromKey(key));
    }

    /// <summary>Whether somebody is writing on a real keyboard, so that Space is a space and not OK.</summary>
    private bool Writing => _escape.IsOpen ? _escape.Writing : (Together.Talk.IsOpen ? Together.Talk.Writing : _keyboard.IsOpen ? _keyboard.Real : (KeyPage ?? (_atHome ? _home.Sheet : null)) is { Writing: true });

    /// <summary>The home page itself, with nothing over it.</summary>
    internal bool HomeInFront => _atHome && !_home.Moving && _home.Sheet is null && !_playback.Active && !_playback.Ending && !_web.Active && !_home.Covering && !_opening.Arriving && !_closing
        && !_escape.IsOpen && !Trying.IsOpen && !Over.IsOpen && !Carded && !Typing && !Voice.IsOpen;

    /// <summary>Keys that only a keyboard has. True when it was one that means something here.</summary>
    private bool Shortcut(Key key, bool repeat)
    {
        var mods = Keyboard.Modifiers;
        if (key == Key.F10 && mods == ModifierKeys.None) { if (!repeat) HoldKey(key, Nav.Escape); return true; }
        if (mods == ModifierKeys.Alt && key == Key.Left) { if (!repeat) Dispatch(Nav.Back); return true; }
        if (mods == ModifierKeys.Alt && key == Key.Home) { if (!repeat) PressHome(KeyInterop.VirtualKeyFromKey(key)); return true; }
        if (_web.Active && !_home.Covering && !_escape.IsOpen && !Typing)
        {
            if (key != Key.F5 || mods != ModifierKeys.None) return false; // The rest is the page's own.
            if (!repeat) _web.Reload();
            return true;
        }
        if (mods == ModifierKeys.Control && key == Key.F && (HomeInFront || (KeyPage is not null && _connected && _plugin is null)))
        {
            if (!repeat) { Pointer.Hide(); TypeToSearch(""); }
            return true;
        }
        if (key == Key.Tab && (mods is ModifierKeys.None or ModifierKeys.Shift))
        {
            // Along the line, and in a film down to its buttons. Windows would move a focus that nobody sees.
            var (on, back) = _playback.Active && !_escape.IsOpen ? (Nav.Down, Nav.Up) : (Nav.Right, Nav.Left);
            Dispatch(mods == ModifierKeys.Shift ? back : on);
            return true;
        }
        if (mods == ModifierKeys.None && key is Key.Home or Key.End)
        {
            if (HomeInFront) _home.ToEnd(key == Key.End);
            else if (KeyPage is BoardScreen page && !_barFocused) page.ToEnd(key == Key.End);
            else return false;
            _lastInput = Environment.TickCount64;
            Pointer.Hide();
            return true;
        }
        return false;
    }

    /// <summary>Keys to write on lie over the page.</summary>
    private bool Typing => _keyboard.IsOpen || Together.Talk.IsOpen;
    internal long LastInput => _lastInput;
    /// <summary>Somebody does something with a page that comes as no press, such as walking with a stick.</summary>
    internal void Used() => _lastInput = Environment.TickCount64;
    /// <summary>Whether a point of the screen is in this window, while that is in front.</summary>
    internal bool HasPointer((int X, int Y) at)
    {
#if DEBUG
        if (Pointer.Pretend is null && !InFront) return false;
#else
        if (!InFront) return false;
#endif
        return GetWindowRect(new WindowInteropHelper(this).Handle, out var r) && at.X >= r.L && at.X < r.R && at.Y >= r.T && at.Y < r.B;
    }
    /// <summary>Something is on that has no button for the menu.</summary>
    internal bool WantsTab => !_closing && WindowState != WindowState.Minimized && !Typing && !Together.Aim.IsOn && !Together.Quick.IsOpen && !_escape.IsOpen && !Trying.IsOpen && !Over.IsOpen && !Carded && !Together.Card.IsOpen && !_home.Covering && !_opening.Arriving && !_playback.Ending && !Voice.IsOpen
        && (_playback.Active || _web.Active || !_atHome && _barBox.Visibility != Visibility.Visible);

    /// <summary>A page that reads the keyboard itself, such as a game, while nothing lies over it.</summary>
    internal Screen? KeyPage => Over is { IsOpen: true, Page: var over } && !_closing && !_escape.IsOpen && !Carded && !Typing ? over : Together.Steers || _playback.Active || _web.Active || _closing || _home.Covering || _escape.IsOpen || Trying.IsOpen || Over.IsOpen || Carded || Typing ? null : Page;

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (Together.Aim.IsOn && Together.Aim.OnKey(e.Key, false, false)) { e.Handled = true; return; }
        if (Page?.OnKey(e.Key == Key.System ? e.SystemKey : e.Key, false, false) == true) e.Handled = true;
    }

    /// <summary>Media keys are on keyboards and on remotes, and say nothing.</summary>
    private static bool Everywhere(Key k) => k is Key.None or Key.Sleep or (>= Key.BrowserBack and <= Key.LaunchApplication2);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var (by, before) = (Taker, _keyLog.Count);
        TakeKey(e);
        if (e.Handled && _keyLog.Count == before) _keyLog.Took(by);
    }

    private void TakeKey(KeyEventArgs e)
    {
        if (Saver.Wake() || OtherRemotes.Learn(e)) { e.Handled = true; return; }
        if (!Everywhere(e.Key == Key.System ? e.SystemKey : e.Key)) InHand.Take(Hand.Keyboard);
        Uncard();
        if (e.Key == Key.F2 && Keyboard.Modifiers == ModifierKeys.None && Together.There)
        {
            e.Handled = true;
            if (!e.IsRepeat) React();
            return;
        }
        if (e.Key == Key.F3 && Keyboard.Modifiers == ModifierKeys.None && Together.There && !Typing && (!_escape.IsOpen || Together.Shown) && !_home.Covering && !_opening.Arriving && !_playback.Ending && !Carded)
        {
            e.Handled = true;
            if (!e.IsRepeat) Together.Press();
            return;
        }
        if (Together.Aim.IsOn && Together.Aim.OnKey(e.Key == Key.System ? e.SystemKey : e.Key, true, e.IsRepeat)) { e.Handled = true; _lastInput = Environment.TickCount64; Pointer.Hide(); return; }
        if (Together.Quick.IsOpen && (Together.Quick.Writing && e.Key == Key.Space || e.Key is (>= Key.D0 and <= Key.Z) or (>= Key.NumPad0 and <= Key.Divide) or (>= Key.Oem1 and <= Key.OemBackslash))) return; // They arrive as text.
        if (Together.Quick.IsOpen && e.Key is (Key.Up or Key.Down or Key.Left or Key.Right or Key.Enter or Key.Space or Key.Back or Key.Escape))
        {
            e.Handled = true;
            if (!e.IsRepeat || e.Key is not (Key.Enter or Key.Space or Key.Escape)) Dispatch(e.Key switch { Key.Escape => Nav.Escape, Key.Up => Nav.Up, Key.Down => Nav.Down, Key.Left => Nav.Left, Key.Right => Nav.Right, Key.Enter or Key.Space => Nav.Select, _ => Nav.Back });
            return;
        }
        if (KeyPage?.OnKey(e.Key == Key.System ? e.SystemKey : e.Key, true, e.IsRepeat) == true) { e.Handled = true; return; }
        if (OtherRemotes.OnKey(e, Typing || Writing || _escape.Asks || Together.Quick.IsOpen || _web is { Active: true, InTrouble: false }, (_playback.Active || _web.Active) && !Typing)) { e.Handled = true; return; }
        if (_escape.Asks || Together.Talk.IsOpen && !_escape.IsOpen)
        {
            if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; if (_escape.Asks) _escape.Paste(); else Together.Talk.Paste(); return; }
            if (e.Key is (>= Key.D0 and <= Key.Z) or (>= Key.NumPad0 and <= Key.Divide) or (>= Key.Oem1 and <= Key.OemBackslash)) return; // They arrive as text.
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is >= Key.D0 and <= Key.D9 && (e.Key - Key.D2) < WebApp.All.Length)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (e.Key == Key.D0) PressHome(KeyInterop.VirtualKeyFromKey(e.Key));
            else OpenApp(e.Key == Key.D1 ? null : WebApp.All[e.Key - Key.D2], null);
            return;
        }
        if (Shortcut(e.Key == Key.System ? e.SystemKey : e.Key, e.IsRepeat)) { e.Handled = true; return; }
        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (_escape.IsOpen || Typing || Carded || Trying.IsOpen || Over.IsOpen || Voice.IsOpen || _opening.Arriving) { OnEscapeKey(); return; }
            if (_web.Active) Keyboard.Focus(this); // Until the key is up. The browser would take its release as leaving full screen.
            MenuHold.Down(OnEscapeKey, KeyInterop.VirtualKeyFromKey(Key.Escape), held: () => { OpenQuickMenu(); return true; });
            return;
        }
        if (e.Key == Key.Space && Writing) return; // It arrives as text.
        // Arrows take the same path from a keyboard as from a remote, and never move the focus out of the page.
        if (_web.Active && !_escape.IsOpen && !Typing && Keyboard.Modifiers == ModifierKeys.None
            && e.Key is Key.Up or Key.Down or Key.Left or Key.Right or Key.PageUp or Key.PageDown)
        {
            e.Handled = true;
            Dispatch(e.Key switch
            {
                Key.Up => Nav.Up, Key.Down => Nav.Down, Key.Left => Nav.Left, Key.Right => Nav.Right, Key.PageUp => Nav.PageUp, _ => Nav.PageDown,
            });
            return;
        }
        // The page handles its other keys. Its script turns arrows, OK and Back into moves.
        if (_web is { Active: true, InTrouble: false } && !_home.Covering && !_escape.IsOpen && !Typing && e.Key is not (Key.Apps or Key.F1 or Key.F11)
            && !(e.Key == Key.System && e.SystemKey == Key.Enter)) return;
        Nav? nav = e.Key switch
        {
            Key.Up => Nav.Up, Key.Down => Nav.Down, Key.Left => Nav.Left, Key.Right => Nav.Right,
            Key.Enter or Key.Space => Nav.Select,
            Key.Back => Nav.Back,
            Key.PageUp => Nav.PageUp, Key.PageDown => Nav.PageDown,
            Key.Apps or Key.F1 => Nav.Menu,
            _ => null,
        };
        if (nav is { } n)
        {
            e.Handled = true;
            if (n == Nav.Menu) { if (!e.IsRepeat) Dispatch(n); }
            else if (e.Key == Key.Enter && !_escape.IsOpen && !Typing && !Writing) { if (!e.IsRepeat) MenuHold.Down(() => Dispatch(n), KeyInterop.VirtualKeyFromKey(e.Key), held: () => { Dispatch(Nav.Menu); return true; }); } // Held, it has the options, as OK on a remote.
            else if (!e.IsRepeat || n is not (Nav.Select or Nav.Back)) Dispatch(n);
        }
        else if (e.Key == Key.F11 || (e.Key == Key.System && e.SystemKey == Key.Enter) || (e.Key == Key.F && _playback.Active))
        {
            e.Handled = true;
            if (!e.IsRepeat) ToggleFullscreen();
        }
        else if (_playback.Active && !_escape.IsOpen && e.Key is Key.S or Key.C or Key.I)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (e.Key == Key.I) _playback.OpenAbout();
            else _playback.ToggleSubtitles();
        }
        else if (e.Key is >= Key.A and <= Key.Z && Keyboard.Modifiers == ModifierKeys.None && !_playback.Active && !_web.Active && !_atHome && !_escape.IsOpen && !Carded && _stack.Count > 0)
        {
            e.Handled = true;
            Pointer.Hide();
            if (_barFocused && _stack.Peek() is BoardScreen) FocusBar(false);
            _stack.Peek().OnLetter((char)('A' + (e.Key - Key.A)));
        }
    }

    /// <summary>Typing on a real keyboard while the on-screen one is open goes to the page too.</summary>
    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        var by = Taker;
        TakeText(e);
        if (e.Handled) _keyLog.Took(by);
    }

    private void TakeText(TextCompositionEventArgs e)
    {
        if (e.Text.Length == 0 || char.IsControl(e.Text[0])) return;
        if (_escape.Asks) { e.Handled = true; _escape.OnText(e.Text); return; }
        if (_escape.Quick) { e.Handled = true; if (char.IsAsciiDigit(e.Text[0])) _escape.OnDigit(e.Text[0] - '0'); return; }
        if (Together.Quick.IsOpen && !_escape.IsOpen) { e.Handled = true; Together.Quick.OnText(e.Text); return; }
        if (_playback.Active && !_escape.IsOpen && !Together.Talk.IsOpen && !Typing && Tv.OnText(e.Text)) { e.Handled = true; return; }
        if (!_escape.IsOpen && !Together.Talk.IsOpen && !_playback.Active && (_atHome ? _home.Sheet : PagesVisible && _stack.Count > 0 ? _stack.Peek() : null)?.OnText(e.Text) == true) { e.Handled = true; return; }
        if (HomeInFront && char.IsLetterOrDigit(e.Text[0])) { e.Handled = true; Pointer.Hide(); TypeToSearch(e.Text); return; }
        if (Together.Talk.IsOpen && !_escape.IsOpen) { e.Handled = true; Together.Talk.OnText(e.Text); return; }
        if (!_keyboard.IsOpen) return;
        e.Handled = true;
        _keyboard.OnText(e.Text);
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_escape.IsOpen) return;
        _escape.Close(); // A click beside the menu closes it and does nothing else.
        e.Handled = true;
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if ((p - _mouse).Length <= 4) return;
        _lastInput = Environment.TickCount64;
        _mouse = p;
    }
    private Point _mouse;

    private nint Hook(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (_opening.KeepStyle(msg, w, l)) { handled = true; return 0; }
#if DEBUG
        if (msg == 0x24 && FirstDesktop.Unseen) { Marshal.WriteInt32(l, 32, 8000); Marshal.WriteInt32(l, 36, 8000); handled = true; return 0; } // A check may use a larger window than this screen, such as 3840x2160.
#endif
        if (msg == 0x20E && HomeInFront) { Pointer.Show(); _home.Wheel((short)(w >> 16), true); handled = true; return 0; } // A wheel that is tilted, which WPF doesn't tell.
        if (msg == 0x7E) Dispatcher.BeginInvoke(() => { if (Fullscreen) ApplyMode(true); }); // The display changed size, for example after a refresh rate switch.
        // A device came or went, or the PC woke up: the CEC adapter may have too.
        if (msg == 0xFF) { _remotes.OnInput(l); return 0; }
        if (msg == 0x219) _remotes.DevicesChanged();
        if (msg == 0x219 || (msg == 0x218 && w == 0x12)) { if (_devSize is null && !_closing) _cec.Refresh(Settings.CecInput, 2000); }
        if (msg == 0x218 && w is 7 or 0x12) Saver.Resumed(w == 7);
        if (msg == 0x218 && w == 0x8013 && Marshal.ReadInt32(l, 16) == 4) ScreenOff = Marshal.ReadInt32(l, 20) == 0;
        if (msg == 0x312 && OtherRemotes.Learning && w is 0x5601 or 0x5602 or 0x5603) { OtherRemotes.Refuse(); handled = true; return 1; }
        if (msg == 0x319 && !RemoteActions.Trying && OtherRemotes.OnApp((int)(l >> 16) & 0xFFF)) { handled = true; return 1; }
        if (_volumeKeys.OnMessage(msg, w, l)) { handled = true; return 1; }
        if (msg != 0x319) return 0;
        // Media and TV remote buttons, whatever device they come from.
        if (RemoteActions.Trying) { handled = true; return 1; }
        if (((int)(l >> 16) & 0xFFF) == 5 && _remotes.All.Count > 0) { handled = true; return 1; } // The microphone button. Windows would open a search of its own.
        if (((int)(l >> 16) & 0xFFF) == 7) { handled = true; PressHome(0xAC); return 1; } // The key of a remote or keyboard behind it, which says how long.
        Nav? nav = ((int)(l >> 16) & 0xFFF) switch
        {
            1 => Nav.Back, 11 => Nav.Next, 12 => Nav.Previous, 13 => Nav.Stop, 14 => Nav.PlayPause,
            46 => Nav.Play, 47 => Nav.Pause, 49 => Nav.Forward, 50 => Nav.Rewind, 51 => Nav.PageUp, 52 => Nav.PageDown,
            _ => null,
        };
        if (nav is not { } n) return 0;
        handled = true;
        if (InHand.With != Hand.Remote && n is (Nav.Play or Nav.Pause or Nav.Forward or Nav.Rewind or Nav.PageUp or Nav.PageDown)) InHand.Take(Hand.Remote); // Keyboards don't have these.
        if (n == Nav.Back) BackByWindows(); else Dispatch(n);
        return 1;
    }

    /// <summary>Windows has turned the display off, or it never came on after the PC woke.</summary>
    public bool ScreenOff { get; private set; }
    [DllImport("user32")] private static extern nint RegisterPowerSettingNotification(nint window, ref Guid setting, uint flags);

    [DllImport("user32")] private static extern nint GetFocus();
    [DllImport("user32")] private static extern nint SetFocus(nint window);

    private struct Box { public int L, T, R, B; }
    [DllImport("user32")] private static extern bool GetWindowRect(nint hwnd, out Box r);
    [DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
}
