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
/// Plays the commercials of a channel over the film, in YouTube's own embedded player. It lies right under the veil, which stays until something plays.
/// The browser stays for the next break, and goes when the channel does.
/// </summary>
internal sealed class CableBreakWindow(MainWindow main, Func<Window> under)
{
    private const string Site = "https://vibecast-breaks.example/";
    /// <summary>A piece that does not play after this time never will.</summary>
    private const int PatienceMs = 12_000;

    private Window? _box;
    private WebView2? _view;
    private Task<bool>? _ready;
    private CableSpot? _spot, _loaded;
    private int _turn;

    /// <summary>The one that plays now, with the moment when it really began.</summary>
    public event Action<CableSpot>? Playing;
    public event Action<CableSpot, bool>? Failed; // And whether the player said so.
    public CableSpot? Now { get; private set; }
    public Window? Window => _box;

    /// <summary>Loads one ahead, unseen and silent, so that the break begins without waiting for it.</summary>
    public async void Prepare(CableSpot spot)
    {
        if (_spot is not null) return;
        var turn = ++_turn;
        _loaded = spot;
        Show(true);
        if (!await (_ready ??= Begin())) { _ready = null; return; }
        if (turn == _turn) Post(spot, true, true);
    }

    private void Post(CableSpot spot, bool free, bool wait) =>
        _view?.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new { video = spot.Video, from = spot.From, start = spot.Start, end = spot.End, free, wait }));

    /// <param name="free">It may begin when it is there. Without that it goes to where it is for the others.</param>
    public async void Play(CableSpot spot, bool free)
    {
        var turn = ++_turn;
        (_spot, Now, _loaded) = (spot, null, null);
        Show();
        if (!await (_ready ??= Begin())) { _ready = null; if (turn == _turn) Fail(spot); return; }
        if (turn != _turn || _view?.CoreWebView2 is null) return;
        Post(spot, free, false);
        await Task.Delay(PatienceMs);
        if (turn == _turn && Now is null) Fail(spot);
    }

    private void Fail(CableSpot spot, bool said = false) { InputLog.Note($"Commercials {spot.Video} do not play"); Failed?.Invoke(spot, said); }

    /// <summary>Silent and gone. The browser waits for the next break.</summary>
    public void Stop()
    {
        if (_spot is null && _loaded is null) return;
        _turn++;
        (_spot, Now, _loaded) = (null, null, null);
        try { _view?.CoreWebView2?.PostWebMessageAsJson("{}"); } catch (Exception e) when (e is InvalidOperationException or COMException or ObjectDisposedException) { }
        _box?.Hide();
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

    public void Reposition() { if (_box is { IsVisible: true }) Show(_spot is null); }

    /// <param name="away">Beside every screen, for one that is only being loaded.</param>
    private void Show(bool away = false)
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
        if (Now is null || _view?.CoreWebView2 is not { } core) return false;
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
        if (_spot is not { } spot)
        {
            if (_loaded is { } next && m.TryGetProperty("failed", out var none) && none.GetString() == next.Video) { _loaded = null; Fail(next, true); }
            return;
        }
        if (m.TryGetProperty("failed", out var bad) && bad.GetString() == spot.Video) { _turn++; Fail(spot, true); }
        else if (m.TryGetProperty("playing", out var on) && on.GetString() == spot.Video && m.TryGetProperty("start", out var start)) Playing?.Invoke(Now = spot with { Start = start.GetInt64() });
    }

    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] private static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32")] private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("user32")] private static extern bool EnableWindow(nint hwnd, bool on);
}
