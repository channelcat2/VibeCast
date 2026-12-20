using System.Runtime.InteropServices;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using PlexTV.Core;

namespace PlexTV;

public sealed class MainWindow : Window, IShell
{
    private readonly HttpClient _http = PlexAccount.CreateHttpClient();
    private readonly PlexAccount _account;
    private readonly Playback _playback;
    private readonly VideoHost _video = new() { Visibility = Visibility.Hidden };
    private readonly Grid _ui = new(), _pages = new();
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly ChipRow _bar = new();
    private readonly ScrollViewer _barBox;
    private readonly Stack<Screen> _stack = [];
    private readonly Size? _devSize;
    private bool _barFocused, _closing;
    private CancellationTokenSource _connecting = new();

    public Settings Settings { get; } = Settings.Load();
    public PlexServer Server { get; private set; } = null!;
    public ImageLoader Images { get; private set; } = null!;
    public double UiScale => _scale.ScaleX;
    internal Playback Playback => _playback;

    public MainWindow(Size? devSize = null)
    {
        _devSize = devSize;
        Title = "PlexTV";
        Background = Ui.Background;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        FocusVisualStyle = null;
        UseLayoutRounding = true;
        _account = new PlexAccount(_http, Settings.ClientId);

        _barBox = new ScrollViewer
        {
            Content = _bar, Margin = new Thickness(70, 34, 70, 12), Focusable = false, Visibility = Visibility.Collapsed,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        _bar.Clicked += () => FocusBar(true);
        _ui.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _ui.RowDefinitions.Add(new RowDefinition());
        _ui.Children.Add(_barBox);
        Grid.SetRow(_pages, 1);
        _ui.Children.Add(_pages);
        _ui.LayoutTransform = _scale;
        Content = new Grid { Children = { _video, _ui } };

        _playback = new Playback(this, _video, Settings);
        _playback.Finished += OnFinished;

        // Everything is laid out for a screen 1080 units high, then scaled. Wide screens get more columns, not bigger ones.
        SizeChanged += (_, e) => _scale.ScaleX = _scale.ScaleY = Math.Max(0.2, e.NewSize.Height / 1080);
        SourceInitialized += (_, _) =>
        {
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!.AddHook(Hook);
            Place();
        };
        Activated += (_, _) => Keyboard.Focus(this);
        Loaded += (_, _) =>
        {
            Playback.RestoreHdr(Settings); // Left on only if the last run was cut short.
            Connect();
            Task.Run(ImageLoader.TrimDisk);
        };
        Closing += async (_, e) =>
        {
            if (_closing) return;
            e.Cancel = true;
            _closing = true;
            Hide();
            await _playback.Shutdown();
            Close();
        };
    }

    private void Place()
    {
        if (_devSize is { } d) { (Width, Height) = (d.Width, d.Height); return; }
        var s = Displays.Choose(Settings.Display);
        SetWindowPos(new WindowInteropHelper(this).Handle, 0, s.X, s.Y, s.Width, s.Height, 0x14);
    }

    public Point PointAt(double x, double y) => new(Left + x, Top + y);

    // ---- Signing in and connecting ----

    private async void Connect()
    {
        _connecting.Cancel();
        var ct = (_connecting = new CancellationTokenSource()).Token;
#if DEBUG
        if (Environment.GetEnvironmentVariable("PLEXTV_SERVER") is { } dev)
        {
            Use(dev, "dev", "dev");
            return;
        }
#endif
        if (Settings.Unprotect(Settings.ProtectedToken) is not { } token)
        {
            ShowRoot(new SignInScreen(_account, t =>
            {
                Settings.ProtectedToken = Settings.Protect(t);
                Settings.Save();
                Connect();
            }));
            return;
        }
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
            Problem("Can't reach your Plex server", $"{servers[0].Name} isn't answering. Check that it is turned on.");
        }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.Unauthorized) { SignOut(); }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            if (!ct.IsCancellationRequested) Problem("Can't reach Plex", "Check the internet connection.");
        }
    }

    private void Problem(string title, string detail) => ShowRoot(new MessageScreen(title, detail,
        ("Try again", Connect), ("Sign out", SignOut), ("Exit", Close)));

    public void SignOut()
    {
        Settings.ProtectedToken = Settings.ProtectedServerToken = Settings.ServerId = Settings.ServerUri = null;
        Settings.Save();
        Connect();
    }

    private async void Use(string uri, string token, string id)
    {
        Server = new PlexServer(_http, Settings.ClientId, uri, token);
        Images = new ImageLoader(Server, id);
        List<PlexDirectory> libraries;
        try { libraries = await Server.GetLibrariesAsync(); }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.Unauthorized) { SignOut(); return; }
        catch (Exception e) when (Errors.IsNetwork(e)) { Problem("Can't reach your Plex server", "It stopped answering."); return; }

        _bar.Clear();
        AddTab("Home", () => new HomeScreen(this));
        foreach (var l in libraries) AddTab(l.Title, () => new LibraryScreen(this, l));
        AddTab("Settings", () => new SettingsScreen(this));
        _bar.Add("Exit", Close, 22);
        ((Chip)_bar.Children[0]).Activate();
        _ = _playback.Engine(); // Warm up VLC while the person is choosing.
    }

    private void AddTab(string name, Func<Screen> make)
    {
        Chip chip = null!;
        chip = _bar.Add(name, () =>
        {
            ShowRoot(make(), true);
            foreach (Chip c in _bar.Children) c.Current = c == chip;
        }, 22);
    }

    // ---- Pages ----

    private void ShowRoot(Screen s, bool withBar = false)
    {
        while (_stack.Count > 0) _stack.Pop().Close();
        _pages.Children.Clear();
        _barBox.Visibility = withBar ? Visibility.Visible : Visibility.Collapsed;
        _stack.Push(s);
        _pages.Children.Add(s);
        FocusBar(false);
        s.OnShown();
    }

    public void Open(Screen s)
    {
        _stack.Peek().Visibility = Visibility.Collapsed;
        _barBox.Visibility = Visibility.Collapsed;
        _stack.Push(s);
        _pages.Children.Add(s);
        s.SetActive(true);
        s.OnShown();
    }

    private void Back()
    {
        if (_stack.Count > 1)
        {
            var gone = _stack.Pop();
            _pages.Children.Remove(gone);
            gone.Close();
            _stack.Peek().Visibility = Visibility.Visible;
            if (_stack.Count == 1) _barBox.Visibility = Visibility.Visible;
            _stack.Peek().OnShown();
        }
        else if (_barBox.IsVisible) FocusBar(true);
    }

    private void FocusBar(bool on)
    {
        _barFocused = on && _barBox.Visibility == Visibility.Visible;
        _bar.Active = _barFocused;
        if (_stack.Count > 0) _stack.Peek().SetActive(!_barFocused);
    }

    public void FocusContent() => FocusBar(false);
    public void SettingsChanged() { }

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

    public async void Play(PlexItem item, bool fromStart = false)
    {
        if (_playback.Active) return;
        _video.Visibility = Visibility.Visible;
        _ui.Visibility = Visibility.Collapsed; // Nothing but video is drawn while a film plays.
        await _playback.Play(Server, item, fromStart);
    }

    private void OnFinished(string? error)
    {
        if (_closing) return;
        _video.Visibility = Visibility.Hidden;
        _ui.Visibility = Visibility.Visible;
        Cursor = null;
        Activate();
        if (error is not null) Open(new MessageScreen("Can't play this", error, ("OK", Back)));
        else _stack.Peek().OnShown();
    }

    // ---- Remote, keyboard and mouse ----

    internal void Dispatch(Nav key)
    {
        if (_playback.Active) { _playback.OnNav(key); return; }
        Cursor = Cursors.None;
        if (_barFocused)
        {
            if (!_bar.OnNav(key) && key is Nav.Down or Nav.Back) FocusBar(false);
            return;
        }
        if (_stack.Count == 0 || _stack.Peek().OnNav(key)) return;
        if (key == Nav.Back) Back();
        else if (key == Nav.Up) FocusBar(true);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        Nav? nav = e.Key switch
        {
            Key.Up => Nav.Up, Key.Down => Nav.Down, Key.Left => Nav.Left, Key.Right => Nav.Right,
            Key.Enter or Key.Space => Nav.Select,
            Key.Escape or Key.Back => Nav.Back,
            Key.PageUp => Nav.PageUp, Key.PageDown => Nav.PageDown,
            Key.Apps or Key.F1 => Nav.Menu,
            _ => null,
        };
        if (nav is { } n)
        {
            e.Handled = true;
            if (!e.IsRepeat || n is not (Nav.Select or Nav.Back or Nav.Menu)) Dispatch(n);
        }
        else if (e.Key is >= Key.A and <= Key.Z && Keyboard.Modifiers == ModifierKeys.None && !_playback.Active && _stack.Count > 0)
        {
            e.Handled = true;
            _stack.Peek().OnLetter((char)('A' + (e.Key - Key.A)));
        }
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        if (Cursor is null) return;
        var p = e.GetPosition(this);
        if ((p - _mouse).Length > 4) Cursor = null;
        _mouse = p;
    }
    private Point _mouse;

    private nint Hook(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x7E) Dispatcher.BeginInvoke(Place); // The display changed size, for example after a refresh rate switch.
        if (msg != 0x319) return 0;
        // Media and TV remote buttons, whatever device they come from.
        Nav? nav = ((int)(l >> 16) & 0xFFF) switch
        {
            1 => Nav.Back, 11 => Nav.Next, 12 => Nav.Previous, 13 => Nav.Stop, 14 => Nav.PlayPause,
            46 => Nav.Play, 47 => Nav.Pause, 49 => Nav.Forward, 50 => Nav.Rewind, 51 => Nav.PageUp, 52 => Nav.PageDown,
            _ => null,
        };
        if (nav is not { } n) return 0;
        handled = true;
        Dispatch(n);
        return 1;
    }

    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
}
