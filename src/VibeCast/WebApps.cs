using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace VibeCast;

/// <summary>A streaming service, shown as its own website.</summary>
public sealed record WebApp(string Id, string Name, string Home, string Color, bool HasHdr = false)
{
    public static readonly WebApp[] All =
    [
        new("youtube", "YouTube", "https://www.youtube.com/", "#FF0033", true),
        new("netflix", "Netflix", "https://www.netflix.com/browse", "#E50914", true),
        new("crunchyroll", "Crunchyroll", "https://www.crunchyroll.com/", "#F47521"),
        new("twitch", "Twitch", "https://www.twitch.tv/", "#9146FF"),
    ];
}

/// <summary>
/// Shows the services in Edge's engine (WebView2), which has the copy protection support they need, so their own players run.
/// VLC cannot play protected streams. Each service keeps its page while another one is on screen, but is paused and suspended.
/// </summary>
public sealed class WebHost : Grid
{
    /// <summary>Pages are laid out for a screen this high, so text is readable from a sofa.</summary>
    private const double PageHeight = 900;
    private static readonly string Script = Read("remote.js"), YouTube = Read("youtube.js"), Preview = Read("preview.html");
    /// <summary>Where the page around the preview player lives. It is served from memory, under a name that nobody can register.</summary>
    private const string PreviewSite = "https://vibecast-preview.example/";

    private readonly Dictionary<string, WebView2> _views = [];
    private Task<CoreWebView2Environment>? _environment;
    private int _nudge = 8;

    public WebApp? App { get; private set; }
    public bool Active => App is not null;
    /// <summary>The page wants text. Carries what the field is for.</summary>
    public event Action<string>? KeyboardWanted;
    /// <summary>Back was pressed with nowhere left to go.</summary>
    public event Action? BackAtStart;
    public event Action<string>? Failed;
    /// <summary>The person asked for YouTube's own pages instead of the simple screen.</summary>
    public event Action? FullSiteWanted;
    private bool _simpleYouTube = true;
    private string? _youTubeScript;

    public WebHost()
    {
        Visibility = Visibility.Collapsed;
        Background = Ui.Background;
        SizeChanged += (_, _) => { foreach (var v in _views.Values) Zoom(v); };
    }

    internal WebView2? View => App is { } a && _views.TryGetValue(a.Id, out var v) ? v : null;
    private CoreWebView2? Core => View?.CoreWebView2;

    private static string Read(string name)
    {
        using var s = typeof(WebHost).Assembly.GetManifestResourceStream(name)!;
        return new StreamReader(s).ReadToEnd();
    }

    private Task<CoreWebView2Environment> Environment()
    {
        if (_environment is { IsFaulted: false } e) return e;
        return _environment = CoreWebView2Environment.CreateAsync(null, Path.Combine(Settings.Folder, "Web"), new CoreWebView2EnvironmentOptions
        {
            // Opening a video with a remote is not a "click" to the browser, so let it start with sound.
            AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required",
        });
    }

    public async void Open(WebApp app)
    {
        if (App == app) { FocusPage(); return; }
        Suspend();
        App = app;
        Visibility = Visibility.Visible;
        if (_views.TryGetValue(app.Id, out var known))
        {
            known.Visibility = Visibility.Visible;
            if (known.CoreWebView2 is { } core)
            {
                core.Resume();
                Run("dispatchEvent(new CustomEvent('vibecast', { cancelable: true, detail: 'wake' }))");
                core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            }
            FocusPage();
            return;
        }
        var view = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(14, 16, 19) };
        _views[app.Id] = view;
        Children.Add(view);
        try
        {
            await view.EnsureCoreWebView2Async(await Environment());
            await SetUp(view, app);
            view.CoreWebView2.Navigate(app.Home);
            if (App == app) FocusPage();
            else Suspend(view);
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException)
        {
            Remove(app.Id);
            if (App == app) Failed?.Invoke(e is WebView2RuntimeNotFoundException
                ? "This needs the Microsoft Edge WebView2 Runtime, which is free from Microsoft and normally part of Windows."
                : $"The built-in browser did not start. {e.Message}");
        }
    }

    private async Task SetUp(WebView2 view, WebApp app)
    {
        var core = view.CoreWebView2;
        var s = core.Settings;
        s.AreBrowserAcceleratorKeysEnabled = false; // No F5, Ctrl+P and the like.
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsSwipeNavigationEnabled = false;
#if !DEBUG
        s.AreDevToolsEnabled = false;
#endif
#if DEBUG
        core.IsMuted = Dev.Size is not null; // Scripted checks stay silent.
#endif
        Zoom(view);
        // Text from the on-screen keyboard must arrive while that keyboard, not the page, has the focus.
        await core.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled", """{"enabled":true}""");
        if (app.Id == "youtube")
        {
            await AddYouTube(core);
            core.AddWebResourceRequestedFilter(PreviewSite + "*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) => e.Response = core.Environment.CreateWebResourceResponse(
                new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Preview)), 200, "OK", "Content-Type: text/html; charset=utf-8");
        }
        await core.AddScriptToExecuteOnDocumentCreatedAsync(Script);
        core.WebMessageReceived += (_, e) => OnMessage(view, e.WebMessageAsJson);
        core.FrameCreated += (_, e) => Listen(view, e.Frame);
        core.NewWindowRequested += (_, e) =>
        {
            // Sign-in pop-ups must stay pop-ups, because they report back to the page that opened them.
            if (e.WindowFeatures.HasSize) return;
            e.Handled = true;
            if (e.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) core.Navigate(e.Uri);
        };
        // Links such as "open in our app" would put a Windows prompt over the page.
        core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
        core.DownloadStarting += (_, e) => e.Cancel = true;
        core.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) Dispatcher.BeginInvoke(() => Crashed(view));
            else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) Dispatcher.BeginInvoke(core.Reload);
        };
    }

    private async Task AddYouTube(CoreWebView2 core) =>
        _youTubeScript = await core.AddScriptToExecuteOnDocumentCreatedAsync($"window.__vibecastSimple = {(_simpleYouTube ? "true" : "false")};\n{YouTube}");

    /// <summary>Chooses between the simple screen and YouTube's own pages, now and for later pages.</summary>
    public async void SetSimpleYouTube(bool on)
    {
        if (_simpleYouTube == on) return;
        _simpleYouTube = on;
        if (!_views.TryGetValue("youtube", out var v) || v.CoreWebView2 is not { } core || _youTubeScript is null) return;
        try
        {
            core.RemoveScriptToExecuteOnDocumentCreated(_youTubeScript);
            await AddYouTube(core);
            await core.ExecuteScriptAsync($"window.__vibecastTv?.enable({(on ? "true" : "false")})");
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
    }

    private void Listen(WebView2 view, CoreWebView2Frame frame)
    {
        frame.WebMessageReceived += (_, e) => OnMessage(view, e.WebMessageAsJson);
        frame.FrameCreated += (_, e) => Listen(view, e.Frame);
    }

    private void Crashed(WebView2 view)
    {
        if (_views.FirstOrDefault(p => p.Value == view).Key is not { } id) return;
        var shown = View == view;
        Remove(id);
        if (shown) Failed?.Invoke("The page stopped working.");
    }

    private void Remove(string id)
    {
        if (!_views.Remove(id, out var v)) return;
        Children.Remove(v);
        v.Dispose();
    }

    private void Zoom(WebView2 view)
    {
        if (view.CoreWebView2 is not null && ActualHeight > 1) view.ZoomFactor = Math.Clamp(ActualHeight / PageHeight, 0.5, 4);
    }

    /// <summary>Hides the service on screen. It stops using the processor and keeps its place.</summary>
    public void Leave()
    {
        Suspend();
        App = null;
        Visibility = Visibility.Collapsed;
    }

    private void Suspend()
    {
        if (View is { } v) Suspend(v);
    }

    private static async void Suspend(WebView2 view)
    {
        try
        {
            if (view.CoreWebView2 is not { } core) { view.Visibility = Visibility.Collapsed; return; }
            var paused = core.ExecuteScriptAsync("window.__vibecast?.pause()");
            view.Visibility = Visibility.Collapsed;
            await paused;
            if (view.Visibility == Visibility.Visible) return; // Already back.
            core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            await core.TrySuspendAsync();
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException)
        {
            // The browser went away, or the page was shown again first.
        }
    }

    public void FocusPage()
    {
        if (View is { CoreWebView2: not null } v && Window.GetWindow(this) is { IsActive: true }) v.Focus();
    }

    public void GoHome()
    {
        if (App is { } a) Core?.Navigate(a.Home);
    }

    public void Reload() => Core?.Reload();

    public void SetPaused(bool paused) => Run(paused ? "window.__vibecast?.hold()" : "window.__vibecast?.release()");

    private void OnMessage(WebView2 view, string json)
    {
        if (View != view) return;
        using var doc = JsonDocument.Parse(json);
        // Any page could send a message, so accept only these words.
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("vibecast", out var kind) || kind.ValueKind != JsonValueKind.String) return;
        switch (kind.GetString())
        {
            case "keyboard":
                var label = doc.RootElement.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString()! : "";
                KeyboardWanted?.Invoke(label.Length > 60 ? label[..60] : label);
                break;
            case "back": GoBack(); break;
            case "site": FullSiteWanted?.Invoke(); break;
            case "fullscreen": FillScreen(); break;
            case "wake":
                var zoom = view.ZoomFactor;
                _ = Call("Input.dispatchMouseEvent", new { type = "mouseMoved", x = ActualWidth / zoom / 2 + (_nudge = -_nudge), y = ActualHeight / zoom / 2 });
                break;
        }
    }

    private void GoBack()
    {
        if (Core is { CanGoBack: true } core) core.GoBack();
        else BackAtStart?.Invoke();
    }

    /// <summary>Presses the player's own full screen button. Browsers only allow that for something a person did, as opening a video is.</summary>
    private void FillScreen() => _ = Call("Runtime.evaluate", new { expression = "window.__vibecast?.fullscreen()", userGesture = true });

    private async void Run(string script)
    {
        try { if (Core is { } c) await c.ExecuteScriptAsync(script); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { Debug.WriteLine(e); }
    }

    internal async Task Call(string method, object args)
    {
        try { if (Core is { } c) await c.CallDevToolsProtocolMethodAsync(method, JsonSerializer.Serialize(args)); }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException) { Debug.WriteLine(e); }
    }

    /// <summary>A button that did not reach the page by itself, such as one from a media remote.</summary>
    public void OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Up: Press("ArrowUp", 0x26); break;
            case Nav.Down: Press("ArrowDown", 0x28); break;
            case Nav.Left: Press("ArrowLeft", 0x25); break;
            case Nav.Right: Press("ArrowRight", 0x27); break;
            case Nav.Select: Press("Enter", 0x0D, "\r"); break;
            case Nav.PageUp: Press("PageUp", 0x21); break;
            case Nav.PageDown: Press("PageDown", 0x22); break;
            case Nav.Back: Run("window.__vibecast ? window.__vibecast.back() : history.back()"); break;
            case Nav.PlayPause: Run("window.__vibecast?.toggle()"); break;
            case Nav.Play: Run("window.__vibecast?.toggle(true)"); break;
            case Nav.Pause or Nav.Stop: Run("window.__vibecast?.toggle(false)"); break;
            case Nav.Forward: Press("ArrowRight", 0x27); break;
            case Nav.Rewind: Press("ArrowLeft", 0x25); break;
        }
    }

    public async void Press(string key, int code, string? text = null)
    {
        await Call("Input.dispatchKeyEvent", text is null
            ? new { type = "rawKeyDown", key, code = key, windowsVirtualKeyCode = code }
            : new { type = "keyDown", key, code = key, windowsVirtualKeyCode = code, text });
        await Call("Input.dispatchKeyEvent", new { type = "keyUp", key, code = key, windowsVirtualKeyCode = code });
    }

    public void Type(string text) => _ = Call("Input.insertText", new { text });
    /// <summary>Enter, after typing on the on-screen keyboard.</summary>
    public async void Submit()
    {
        try { if (Core is { } c) await c.ExecuteScriptAsync("window.__vibecast?.typed()"); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { return; }
        OnNav(Nav.Select);
    }

    /// <summary>Ends the browser cleanly, so sign-ins are written to disk.</summary>
    public void Shutdown()
    {
        App = null;
        foreach (var id in _views.Keys.ToList()) Remove(id);
    }

    public void Erase() => Press("Backspace", 0x08);

#if DEBUG
    internal async Task<string> Evaluate(string script) => Core is { } c ? await c.ExecuteScriptAsync(script) : "no page";
    internal async Task Shot(string file)
    {
        if (Core is not { } c) return;
        await using var f = File.Create(file);
        await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, f);
    }
    internal string Describe() => $"web app={App?.Id ?? "none"} open={string.Join(',', _views.Keys)} suspended={string.Join(',', _views.Where(v => v.Value.CoreWebView2?.IsSuspended == true).Select(v => v.Key))} "
        + $"zoom={View?.ZoomFactor.ToString("0.00", CultureInfo.InvariantCulture)} url={Core?.Source}";
#endif
}

/// <summary>The page with one large tile for each service.</summary>
public sealed class AppsScreen : Screen
{
    private readonly List<Border> _tiles = [];
    private readonly Action<WebApp> _open;
    private int _index;
    private bool _active;

    public AppsScreen(IShell shell, Action<WebApp> open)
    {
        _open = open;
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i < WebApp.All.Length; i++)
        {
            var (index, app) = (i, WebApp.All[i]);
            var name = Ui.Label(app.Name, 38, bold: true);
            (name.HorizontalAlignment, name.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            var bar = new Border
            {
                Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(app.Color)!,
                Height = 10, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(0, 0, 10, 10),
            };
            var tile = new Border
            {
                Width = 390, Height = 220, Margin = new Thickness(14), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(5),
                Cursor = Cursors.Hand, Child = new Grid { Children = { name, bar } },
            };
            tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; shell.FocusContent(); _index = index; Paint(); open(app); };
            _tiles.Add(tile);
            row.Children.Add(tile);
        }
        var help = Ui.Label("Esc or the Menu button switches apps at any time. On a keyboard, Ctrl+1 is Plex and Ctrl+2 to Ctrl+5 are these.", 22, Ui.Dim);
        help.HorizontalAlignment = HorizontalAlignment.Center;
        var s = Ui.Stack(row, help.Margin(0, 34, 0, 0));
        s.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(s);
        Paint();
    }

    private void Paint()
    {
        for (var i = 0; i < _tiles.Count; i++)
        {
            var on = _active && i == _index;
            _tiles[i].Background = on ? Ui.PanelHigh : Ui.Panel;
            _tiles[i].BorderBrush = on ? Ui.Accent : Ui.Panel;
        }
    }

    public override void SetActive(bool active) { _active = active; Paint(); }

    public override bool OnNav(Nav key)
    {
        if (key == Nav.Left && _index > 0) _index--;
        else if (key == Nav.Right && _index < _tiles.Count - 1) _index++;
        else if (key == Nav.Select) _open(WebApp.All[_index]);
        else return key is Nav.Left or Nav.Right;
        Paint();
        return true;
    }
}
