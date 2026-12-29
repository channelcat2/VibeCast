using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The screensaver. When nobody has touched anything for a while and nothing plays, the screen goes black but for a dim clock that is somewhere else each
/// minute. The pages under it are hidden, so they draw nothing, and memory is given back. From then on nothing of VibeCast keeps Windows from turning the
/// screen off or going to sleep. Any button brings back what was there, and does nothing else.
/// </summary>
internal sealed class Saver
{
    private const int LookMs = 10_000, WatchMs = 1000, FadeMs = 1200;

    private readonly MainWindow _window;
    private readonly FrameworkElement _pages;
    private readonly IdleTime _idle = new(Environment.TickCount64);
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Normal); // A theme that moves would keep a lower one waiting for long.
    private readonly Random _random = new();
    private Window? _cover;
    private TextBlock _clock = null!;
    private Canvas _room = null!;
    private (bool, bool, object?, object?, bool) _scene;
    private (int X, int Y) _mouse;
    private bool _looking, _hides, _rests;
    private int _turn;
    private long _began, _woke = -1000;
    private string _shown = "";

    /// <summary>It is on, or on its way.</summary>
    public bool On { get; private set; }

    /// <param name="pages">All of the window's own pages.</param>
    public Saver(MainWindow window, FrameworkElement pages)
    {
        (_window, _pages) = (window, pages);
        _timer.Tick += (_, _) => Look();
        _timer.Interval = TimeSpan.FromMilliseconds(Every);
        _timer.Start();
        window.Activated += (_, _) => { if (_window.IsLoaded && Environment.TickCount64 - _began > 1000) Leave(); }; // Somebody came back to it from another program.
    }

    private long After => Pretend ?? _window.Settings.SaverMinutes * 60_000L;
#if DEBUG
    /// <summary>For checks: starts after so many milliseconds. By itself it never does in one.</summary>
    internal static long? Pretend { get; set; } = Dev.Size is null ? null : 0;
#else
    private static long? Pretend => null;
#endif
    private static int Every => Pretend is null ? LookMs : 300;

    private async void Look()
    {
        if (_looking) return; // A page takes its time to answer.
        _looking = true;
        try
        {
            if (On)
            {
                if (_scene != _window.Scene || !_window.Web.Asleep && await _window.InUse()) Leave();
                else Tell();
                return;
            }
            _timer.Interval = TimeSpan.FromMilliseconds(Every);
            var used = await _window.InUse();
            _window.AwakeForMusic();
            var now = Environment.TickCount64;
            if (_idle.Look(now, Math.Max(_window.LastInput, Pressed(now)), used, After) && _window.MayRest) Start();
        }
        finally { _looking = false; }
    }

    /// <summary>When a keyboard or mouse was used last, in any program.</summary>
    private static long Pressed(long now)
    {
#if DEBUG
        if (Dev.Size is not null) return 0; // That is whoever uses the PC.
#endif
        var info = new LastInput { Size = 8 };
        return GetLastInputInfo(ref info) ? now - ((uint)now - info.Time) : 0;
    }

    private async void Start()
    {
        On = true;
        _began = Environment.TickCount64;
        var turn = ++_turn;
        _scene = _window.Scene;
        _timer.Interval = TimeSpan.FromMilliseconds(WatchMs);
        InputLog.Note("The screensaver starts, and Windows may sleep");
        Displays.KeepAwake(false);
        _window.Preview.Stop();
        if (_window.WindowState == WindowState.Minimized) return; // Nobody sees any of it, and nothing of it draws.
        _window.TakesKeysForSaver();
        // A film, a game or a page with a film stands still by itself, and is there again at once when it stays as it is.
        _hides = !_window.PictureUnder && !_window.Together.Corner.IsOpen && !await _window.Web.AtFilm();
        if (turn != _turn) return;
        if (_hides && !_window.Web.Active)
        {
            Ui.Animate(_pages, UIElement.OpacityProperty, 0, FadeMs);
            await Task.Delay(FadeMs + 50);
            if (turn != _turn) return;
        }
        Cover();
        if (!_hides) return;
        _pages.Visibility = Visibility.Hidden; // Not collapsed: everything keeps its size.
        _window.Web.Sleep();
        await Task.Delay(1500); // What rests now has let go of its pictures by then.
        if (turn != _turn) return;
        _rests = true;
        Lean.Rest();
    }

    /// <summary>For a button of any kind. True when the screensaver was on, and the press is used up by ending it.</summary>
    public bool Wake()
    {
        if (!On) return Environment.TickCount64 - _woke < 350; // A button that is held is told of again and again.
        var seen = _window.Leads; // Behind another program nobody knows that it is on, and the press does what it always does.
        Leave();
        if (seen) _woke = Environment.TickCount64;
        return seen;
    }

    /// <summary>The PC woke up. Only with <paramref name="somebody"/> it was a person who did that.</summary>
    public void Resumed(bool somebody)
    {
        _idle.Restart(Environment.TickCount64);
        if (somebody) Leave();
    }

    public async void Leave()
    {
        if (!On) return;
        On = false;
        var turn = ++_turn;
        _idle.Restart(Environment.TickCount64);
        _timer.Interval = TimeSpan.FromMilliseconds(Every);
        if (_window.Playback.Active) Displays.KeepAwake(true);
        _pages.BeginAnimation(UIElement.OpacityProperty, null);
        _pages.Opacity = 1;
        _pages.Visibility = Visibility.Visible;
        _window.Web.Wakes();
        _window.GivesKeysBack();
        _window.Together.FacesStay();
        InputLog.Note("The screensaver ends");
        // The page is drawn before it can be seen.
        await _window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        await Task.Delay(50);
        if (turn != _turn) return;
        _cover?.Hide();
        if (!_rests) return;
        _rests = false;
        Lean.Wake(); // After the page is there, so that nothing is in its way.
    }

    public void Close() { _timer.Stop(); _turn++; _cover?.Close(); }

    // ---- What there is to see ----

    private void Cover()
    {
        if (_cover is null)
        {
            _clock = Ui.Label("", 96, new SolidColorBrush(Color.FromRgb(0x58, 0x5C, 0x64)));
            _clock.TextWrapping = TextWrapping.NoWrap;
            _room = new Canvas { Children = { _clock } };
            _cover = new Window
            {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Background = Brushes.Black, ShowInTaskbar = false, ShowActivated = false, Focusable = false,
                Cursor = Cursors.None, Title = "VibeCast screensaver", Owner = _window, Content = _room,
            };
            // The keyboard stays with the main window, where all keys arrive.
            _cover.SourceInitialized += (_, _) => { var h = new WindowInteropHelper(_cover).Handle; SetWindowLongPtrW(h, -20, GetWindowLongPtrW(h, -20) | 0x08000000 | 0x80); };
            _cover.PreviewMouseMove += (_, _) => { var at = Pointer.Place; if (Math.Abs(at.X - _mouse.X) + Math.Abs(at.Y - _mouse.Y) > 8) Leave(); };
            _cover.PreviewMouseDown += (_, e) => { e.Handled = true; Leave(); };
            _cover.PreviewMouseWheel += (_, e) => { e.Handled = true; Leave(); };
        }
        _mouse = Pointer.Place;
        _shown = "";
        Reposition(true);
        _cover.Show();
        Reposition(true);
        Tell();
    }

    /// <summary>Over the whole window, in front of whatever else lies over it.</summary>
    public void Reposition(bool shows = false)
    {
        if (!On || _cover is null || !shows && !_cover.IsVisible) return;
        var (at, size) = (_window.PointAt(0, 0), _window.ViewSize);
        (_cover.Left, _cover.Top, _cover.Width, _cover.Height) = (at.X, at.Y, size.Width, size.Height);
        if (new WindowInteropHelper(_cover).Handle is var h and not 0) SetWindowPos(h, 0, 0, 0, 0, 0, 0x13);
    }

    /// <summary>The time, somewhere else each minute. In between nothing is drawn at all.</summary>
    private async void Tell()
    {
        var now = DateTime.Now.ToString("t");
        if (_cover is not { IsVisible: true } || now == _shown || _window.ScreenOff) return;
        var (first, turn) = (_shown == "", _turn);
        _shown = now;
        if (!first)
        {
            Ui.Move(_clock, UIElement.OpacityProperty, 0, FadeMs, rate: 20);
            await Task.Delay(FadeMs + 50);
            if (turn != _turn) return;
            Reposition(); // Something may have come up over it.
        }
        _clock.Text = now;
        _clock.FontSize = Math.Max(24, 96 * _window.UiScale);
        _clock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (view, own) = (_window.ViewSize, _clock.DesiredSize);
        Canvas.SetLeft(_clock, view.Width * 0.05 + _random.NextDouble() * Math.Max(0, view.Width * 0.9 - own.Width));
        Canvas.SetTop(_clock, view.Height * 0.05 + _random.NextDouble() * Math.Max(0, view.Height * 0.9 - own.Height));
        Ui.Move(_clock, UIElement.OpacityProperty, 1, FadeMs, from: 0, rate: 20);
    }

#if DEBUG
    internal Window? Window => _cover is { IsVisible: true } c ? c : null;
    internal string Describe() => $"saver on={On} covers={Window is not null} hides={_hides && On} pages={_pages.Visibility} opacity={_pages.Opacity:0.##} clock={_shown} web asleep={_window.Web.Asleep} awake={Awake()} may={_window.MayRest} looking={_looking} after={After}";

    /// <summary>What this thread asks of Windows: 1 to stay awake, 2 to keep the screen on.</summary>
    private static string Awake()
    {
        var before = SetThreadExecutionState(0x80000000);
        SetThreadExecutionState(before);
        return (before & 3) switch { 0 => "no", 3 => "yes", var n => $"{n}" };
    }
    [DllImport("kernel32")] private static extern uint SetThreadExecutionState(uint flags);
#endif

    private struct LastInput { public uint Size, Time; }
    [DllImport("user32")] private static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("user32")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int cx, int cy, uint how);
    [DllImport("user32")] private static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32")] private static extern nint SetWindowLongPtrW(nint window, int index, nint value);
}
