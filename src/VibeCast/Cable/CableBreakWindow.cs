using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Plays the commercials of a channel over the film, in YouTube's own embedded player. A piece is loaded ahead and plays beside every screen, without a sound,
/// until it runs evenly and nothing of the player's own is on it. Only then it can be shown, so nobody ever sees it load. The browser stays for the next break.
/// </summary>
internal sealed class CableBreakWindow(MainWindow main, Func<Window> under)
{
    private const string Site = "https://vibecast-breaks.example/";
    /// <summary>A piece that does not play after this time never will.</summary>
    private const int PatienceMs = 20_000;

    private Window? _box;
    private WebView2? _view;
    private Task<bool>? _ready;
    private CableSpot? _spot;
    private int _turn, _level = 70;
    private long _asked;

    /// <summary>It could be shown now. Its start says when it really began, and may come once more when that has changed.</summary>
    public event Action<CableSpot>? Rolls;
    public event Action<CableSpot, bool>? Failed; // And whether the player said so.
    /// <summary>The one on the screen has nothing to show for the moment (true), or goes on.</summary>
    public event Action<bool>? Halts;
    /// <summary>The piece that is ready or on the screen.</summary>
    public CableSpot? Now { get; private set; }
    /// <summary>It is on the screen.</summary>
    public bool Seen { get; private set; }
    public Window? Window => _box;
    internal int? Process => _view?.CoreWebView2 is { } core ? (int)core.BrowserProcessId : null;

    /// <summary>Starts the browser with a page of VibeCast's own, so that the first commercials don't have to wait for that. Nobody else is asked for anything.</summary>
    public async void Warm()
    {
        if (_ready is not null) return;
        Place(true);
        if (!await (_ready = Begin())) _ready = null;
    }

    /// <summary>Loads one, unseen and silent.</summary>
    /// <param name="free">It may begin when it is there. Without that it goes to where it is for the others.</param>
    public async void Load(CableSpot spot, bool free)
    {
        var turn = ++_turn;
        (_spot, Now, Seen, _asked) = (spot, null, false, Environment.TickCount64);
        InputLog.Note(FormattableString.Invariant($"Commercials {spot.Video} from {spot.From} s: asked for"));
        Place(true);
        if (!await (_ready ??= Begin())) { _ready = null; if (turn == _turn) Fail(spot); return; }
        if (turn != _turn || _view?.CoreWebView2 is not { } core) return;
        core.IsMuted = true; // Whatever the player begins with.
        core.PostWebMessageAsJson(JsonSerializer.Serialize(new { video = spot.Video, from = spot.From, start = spot.Start, end = spot.End, free }));
        await Task.Delay(PatienceMs);
        if (turn == _turn && Now is null) Fail(spot);
    }

    /// <summary>Onto the screen with it. Only when it rolls.</summary>
    /// <param name="end">When it is over, in Unix milliseconds. Its sound is gone by then.</param>
    /// <param name="level">How loud, up to 100.</param>
    /// <param name="start">When it began for the others, if that is known better by now.</param>
    public CableSpot? Show(long end, int level, long? start = null)
    {
        if (Now is not { } spot || _view?.CoreWebView2 is not { } core) return null;
        (_spot, Now, Seen, _level) = (spot = spot with { Start = start ?? spot.Start, End = end }, spot, true, level);
        Place(false);
#if DEBUG
        core.IsMuted = Dev.Size is not null && !OwnVolume.WithWeb; // Scripted checks stay silent.
#else
        core.IsMuted = false;
#endif
        core.PostWebMessageAsJson(JsonSerializer.Serialize(new { show = end, level, start = spot.Start }));
        return spot;
    }

    /// <summary>Louder or softer, while it plays.</summary>
    public void Turn(int level)
    {
        if (!Seen || level == _level) return;
        _level = level;
        Post(JsonSerializer.Serialize(new { level }));
    }

    private void Fail(CableSpot spot, bool said = false) { InputLog.Note($"Commercials {spot.Video} do not play"); Failed?.Invoke(spot, said); }
    private void Post(string json) { try { _view?.CoreWebView2?.PostWebMessageAsJson(json); } catch (Exception e) when (e is InvalidOperationException or COMException or ObjectDisposedException) { } }

    /// <summary>Silent and gone. The browser waits for the next break.</summary>
    /// <param name="ms">So long its place stays black.</param>
    public async void Stop(int ms = 0)
    {
        if (_spot is null) return;
        var (turn, seen) = (++_turn, Seen);
        (_spot, Now, Seen) = (null, null, false);
        Post("{}");
        if (ms > 0 && seen) await Task.Delay(ms);
        if (turn == _turn) _box?.Hide();
    }

    public void Close()
    {
        Stop();
        _turn++;
        _ready = null;
        _view?.Dispose();
        _box?.Close();
        (_view, _box) = (null, null);
    }

    public void Reposition() { if (_box is { IsVisible: true }) Place(!Seen); }

    /// <param name="away">Beside every screen, for one that is only being loaded.</param>
    private void Place(bool away)
    {
        if (_box is null)
        {
            _view = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.Black, Focusable = false };
            _box = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Focusable = false, Background = System.Windows.Media.Brushes.Black, Content = _view };
            _box.SourceInitialized += (o, _) =>
            {
                var h = new WindowInteropHelper((Window)o!).Handle;
                SetWindowLongPtrW(h, -20, GetWindowLongPtrW(h, -20) | 0x08000000 | 0x80); // Never takes the keyboard.
                EnableWindow(h, false); // Nor the mouse.
                HwndSource.FromHwnd(h)!.AddHook(Point);
            };
        }
        var (at, size) = (main.PointAt(0, 0), main.ViewSize);
        (_box.Left, _box.Top, _box.Width, _box.Height) = (away ? -30_000 : at.X, away ? -30_000 : at.Y, size.Width, size.Height);
        _box.Owner ??= main;
        if (!_box.IsVisible) _box.Show();
        // Under the veil, so that nothing else that lies over the film is covered.
        SetWindowPos(new WindowInteropHelper(_box).Handle, new WindowInteropHelper(under()).Handle, 0, 0, 0, 0, 0x13);
    }

    /// <summary>For checks.</summary>
    internal async Task<bool> Shoot(string file)
    {
        if (!Seen || _view?.CoreWebView2 is not { } core) return false;
        using var f = File.Create(file);
        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, f);
        return true;
    }

    private async Task<bool> Begin()
    {
        try
        {
            var all = await WebHost.Environment();
            if (_view is not { } view) return false;
            var options = all.CreateCoreWebView2ControllerOptions();
            (options.ProfileName, options.IsInPrivateModeEnabled) = ("cable", true); // Nobody is signed in here, and nothing is kept.
            await view.EnsureCoreWebView2Async(all, options);
            var core = view.CoreWebView2;
#if DEBUG
            core.IsMuted = Dev.Size is not null && !OwnVolume.WithWeb; // Scripted checks stay silent.
#endif
            (core.Settings.AreDefaultContextMenusEnabled, core.Settings.AreDevToolsEnabled, core.Settings.IsStatusBarEnabled, core.Settings.IsZoomControlEnabled) = (false, false, false, false);
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith(Site, StringComparison.Ordinal);
            core.ProcessFailed += (_, _) => _ready = null;
            core.AddWebResourceRequestedFilter(Site + "*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) => e.Response = core.Environment.CreateWebResourceResponse(
                new MemoryStream(Encoding.UTF8.GetBytes(WebHost.Read("breaks.html"))), 200, "OK", "Content-Type: text/html; charset=utf-8");
            var there = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            core.WebMessageReceived += (_, e) => { if (e.Source.StartsWith(Site, StringComparison.Ordinal)) Hear(e.WebMessageAsJson, there); };
            core.Navigate(Site + "breaks.html");
            return await Task.WhenAny(there.Task, Task.Delay(PatienceMs)) == there.Task;
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or ObjectDisposedException or NullReferenceException or WebView2RuntimeNotFoundException)
        {
            InputLog.Note("No browser for commercials: " + e.Message);
            return false;
        }
    }

    private void Hear(string json, TaskCompletionSource<bool> there)
    {
        using var doc = JsonDocument.Parse(json);
        var m = doc.RootElement;
        if (m.TryGetProperty("ready", out _)) { there.TrySetResult(true); return; }
        if (_spot is not { } spot) return;
        bool Of(string what) => m.TryGetProperty(what, out var v) && v.GetString() == spot.Video;
        if (Of("failed")) { _turn++; Fail(spot, true); }
        else if (Of("halts")) Halts?.Invoke(true);
        else if (Of("goes")) Halts?.Invoke(false);
        else if (Of("rolls") && !Seen && m.TryGetProperty("start", out var start))
        {
            if (Now is null) InputLog.Note($"Commercials {spot.Video}: ready after {Environment.TickCount64 - _asked} ms");
            Rolls?.Invoke(Now = spot with { Start = start.GetInt64() });
        }
    }

    /// <summary>A window that takes no clicks gets the arrow of Windows whatever its page wants, also when it only appeared under a pointer that lies still.</summary>
    private static nint Point(nint window, int message, nint w, nint l, ref bool handled)
    {
        if (message != 0x20) return 0;
        Pointer.Moved();
        SetCursor(Pointer.Hidden ? 0 : LoadCursorW(0, 32512));
        handled = true;
        return 1;
    }

    [DllImport("user32")] private static extern nint SetCursor(nint cursor);
    [DllImport("user32")] private static extern nint LoadCursorW(nint module, nint name);
    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] private static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32")] private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("user32")] private static extern bool EnableWindow(nint hwnd, bool on);
}
