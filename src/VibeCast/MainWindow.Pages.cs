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

/// <summary>The stack of pages and its tabs.</summary>
public sealed partial class MainWindow
{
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

    private readonly PageWheel _pageWheel = new();
    /// <summary>The page that the wheel is for. None while something lies over it.</summary>
    private Screen? Wheels => PagesVisible && _stack.Count > 0 && !_web.Active && !(_opening.Arriving || Voice.IsOpen || _escape.IsOpen || Trying.IsOpen || Over.IsOpen || _upkeep.List.IsOpen || _whoPage.IsOpen || _keyboard.IsOpen)
        && _welcome is not { IsOpen: true } ? _stack.Peek() : null;

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (Wheels is not { } page || (e.OriginalSource is DependencyObject over && (over == _barBox || _barBox.IsAncestorOf(over)))) return;
        _lastInput = Environment.TickCount64;
        _pageWheel.Turn(page, e);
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
}
