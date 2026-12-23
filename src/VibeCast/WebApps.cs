using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A streaming service, shown as its own website.</summary>
public sealed record WebApp(string Id, string Name, string Home, string Search, bool HasHdr = false, bool HasSimple = true, bool HasAtmos = false)
{
    public static readonly WebApp[] All =
    [
        new("youtube", "YouTube", "https://www.youtube.com/", "https://www.youtube.com/results?search_query=", true),
        new("netflix", "Netflix", "https://www.netflix.com/browse", "https://www.netflix.com/search?q=", true, HasAtmos: true),
        new("crunchyroll", "Crunchyroll", "https://www.crunchyroll.com/", "https://www.crunchyroll.com/search?q="),
        new("twitch", "Twitch", "https://www.twitch.tv/", "https://www.twitch.tv/search?term="),
        new("disney", "Disney+", "https://www.disneyplus.com/home", "https://www.disneyplus.com/search?q=", true),
        new("hulu", "Hulu", "https://www.hulu.com/hub/home", "https://www.hulu.com/search?q=", true),
        new("max", "HBO Max", "https://play.hbomax.com/", "https://play.hbomax.com/search?q=", true),
        new("prime", "Prime Video", "https://www.primevideo.com/storefront", "https://www.primevideo.com/search?phrase=", true),
        new("appletv", "Apple TV", "https://tv.apple.com/us/channel/apple-tv/tvs.sbd.4000", "https://tv.apple.com/us/search?term=", true),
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
    private static readonly string Script = Read("remote.js"), Preview = Read("preview.html"), SubtitleScript = Read("subtitles.js");
    /// <summary>Where the page around the preview player lives. It is served from memory, under a name that nobody can register.</summary>
    private const string PreviewSite = "https://vibecast-preview.example/";

    private readonly Dictionary<string, WebView2> _views = [];
    private readonly Dictionary<string, TaskCompletionSource> _drawn = [];
    private Task<CoreWebView2Environment>? _environment;
    private int _nudge = 8;

    public WebApp? App { get; private set; }
    public bool Active => App is not null;
    /// <summary>The page wants text. Carries what the field is for, and its kind on a sign-in page: email, password or code.</summary>
    public event Action<string, string>? KeyboardWanted;
    /// <summary>The person signed in somewhere with this address.</summary>
    public event Action<string>? EmailUsed;
    /// <summary>Back was pressed with nowhere left to go.</summary>
    public event Action? BackAtStart;
    public event Action<string>? Failed;
    /// <summary>The person asked for the service's own pages instead of the simple screen.</summary>
    public event Action? FullSiteWanted;
    /// <summary>VibeCast's menu was chosen on a simple screen.</summary>
    public event Action? MenuWanted;
    /// <summary>Another size of subtitles was chosen beside a video. Carries the name of it.</summary>
    public event Action<string>? SubtitleSizeWanted;
    /// <summary>The person chose a film, which is only about to open.</summary>
    internal event Action<Film>? Chosen;
    private readonly HashSet<string> _fullSites = [];
    /// <summary>The living-room screen of each open service, as the browser knows it.</summary>
    private readonly Dictionary<string, string> _screens = [];

    private readonly WebShelf _shelf;
    /// <summary>A title chosen on the home page is open, so Back from it leads there and not into the service.</summary>
    private bool _direct;
    /// <summary>Services that were left that way. Opened from their card, they start at their own first page.</summary>
    private readonly HashSet<string> _elsewhere = [];

    public WebHost(WebShelf shelf)
    {
        _shelf = shelf;
        Visibility = Visibility.Collapsed;
        Background = Ui.Background;
        Pointer.Changed += TellPointer;
        SizeChanged += (_, _) => { if (Margin != default) Margin = Beside; foreach (var v in _views.Values) Zoom(v); };
    }

    internal WebView2? View => App is { } a && _views.TryGetValue(a.Id, out var v) ? v : null;
    private CoreWebView2? Core => View?.CoreWebView2;
    /// <summary>What the page calls itself.</summary>
    public string? PageTitle => Core?.DocumentTitle;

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

    // ---- Sign-ins ----

    /// <summary>A browser of the shared profile, to read and remove cookies with: one that is there already, or the one started ahead.</summary>
    private async Task<CoreWebView2?> AnyBrowser()
    {
        if (_views.Values.Select(v => v.CoreWebView2).FirstOrDefault(c => c is not null) is { } open) return open;
        if (_spare?.CoreWebView2 is { } spare) return spare;
        await Prepare();
        return _spare?.CoreWebView2 ?? _views.Values.Select(v => v.CoreWebView2).FirstOrDefault(c => c is not null);
    }

    /// <summary>Whether each service is signed in, or null when the browser could not start.</summary>
    public async Task<Dictionary<string, SignInStatus>?> SignIns()
    {
        try
        {
            if (await AnyBrowser() is not { } core) return null;
            var cookies = (await core.CookieManager.GetCookiesAsync(null)).Select(c => (c.Domain, c.Name, c.Value)).ToList();
            return SignInSites.All.ToDictionary(s => s.App, s => s.Read(cookies));
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException or ArgumentException)
        {
            Debug.WriteLine(e);
            return null;
        }
    }

    /// <summary>Signs out of one service: removes the cookies and stored data of its sites, and closes its page so it starts afresh.</summary>
    public async Task<bool> SignOut(WebApp app)
    {
        if (SignInSites.Of(app.Id) is not { } sites) return false;
        if (App == app) Leave();
        Remove(app.Id);
        _elsewhere.Remove(app.Id);
        try
        {
            if (await AnyBrowser() is not { } core) return false;
            var cookies = core.CookieManager;
            foreach (var c in await cookies.GetCookiesAsync(null)) if (sites.Owns(c.Domain)) cookies.DeleteCookie(c);
            foreach (var origin in sites.Origins(app.Home))
                await core.CallDevToolsProtocolMethodAsync("Storage.clearDataForOrigin", JsonSerializer.Serialize(new { origin, storageTypes = "all" }));
            return true;
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException or ArgumentException)
        {
            Debug.WriteLine(e);
            return false;
        }
    }

    /// <summary>Done once the service has a page to show, or has failed.</summary>
    public Task Drawn(WebApp app) => _drawn.TryGetValue(app.Id, out var d) ? d.Task : Task.CompletedTask;
    public bool HasDrawn(WebApp app) => _views.ContainsKey(app.Id) && Drawn(app).IsCompleted && !_elsewhere.Contains(app.Id);
    /// <summary>Its browser is there already, so opening it costs little.</summary>
    public bool IsRunning(WebApp app) => _views.TryGetValue(app.Id, out var v) && v.CoreWebView2 is not null;
    /// <summary>Opening it starts no browser now: its own is there, or the one started ahead is.</summary>
    public bool StartsQuickly(WebApp app) => IsRunning(app) || (!_views.ContainsKey(app.Id) && _spare?.CoreWebView2 is not null);

    /// <summary>
    /// A browser started ahead with an empty page, for the next service that is opened for the first time. Starting one takes a moment and
    /// holds up this thread, so the card would have to finish growing first. With this one the service starts loading at once.
    /// </summary>
    private WebView2? _spare;

    private WebView2 NewView()
    {
        var view = new WebView2 { DefaultBackgroundColor = Blank };
        view.GotFocus += (_, _) => Dispatcher.BeginInvoke(() => { if (!MayFocus()) FocusTaken?.Invoke(); });
        return view;
    }

    /// <summary>A browser took the keyboard although no page may have it now. Its keys would go nowhere.</summary>
    public event Action? FocusTaken;

    /// <summary>Starts a browser ahead, while nothing else is going on, unless every service has its own already.</summary>
    public async Task Prepare()
    {
        if (_spare is not null || App is not null || WebApp.All.All(a => _views.ContainsKey(a.Id)) || Parent is not FrameworkElement { ActualWidth: > 0 }) return;
        var view = _spare = NewView();
        Children.Add(view);
        if (Visibility != Visibility.Visible)
        {
            Margin = Beside; // It needs a place on the screen to start, and its empty page is the colour of the screen behind it.
            Visibility = Visibility.Visible;
        }
        try
        {
            await view.EnsureCoreWebView2Async(await Environment());
            if (_spare != view) return; // Already taken by a service.
            view.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            view.CoreWebView2.ProcessFailed += (_, e) => { if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) Dispatcher.BeginInvoke(DropSpare); };
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException)
        {
            if (_spare != view) return;
            DropSpare();
        }
        view.Visibility = Visibility.Collapsed;
        if (App is null && !_views.Values.Any(v => v.Visibility == Visibility.Visible)) Visibility = Visibility.Collapsed;
    }

    /// <summary>Closes the browser started ahead, unless a service has taken it.</summary>
    private void DropSpare()
    {
        if (_spare is not { } view) return;
        _spare = null;
        Children.Remove(view);
        view.Dispose();
    }

    private static readonly System.Drawing.Color Blank = System.Drawing.Color.FromArgb(14, 16, 19);

    /// <summary>
    /// Waits until a title opened aside plays and fills its page, or the page clearly wants something else first, such as a sign-in or a profile.
    /// True when it plays.
    /// </summary>
    public async Task<bool> Playing(WebApp app)
    {
        const string state = """
            (() => {
              window.__vibecastDirect = true;
              if (document.querySelector('[data-uia^="profile-gate"], .profiles-gate-container, .list-profiles, input[type=password], input[type=email], ytd-consent-bump-v2-lightbox')) return 'asks';
              const v = [...document.querySelectorAll('video')].filter(v => v.currentSrc || v.srcObject).sort((a, b) => b.clientWidth * b.clientHeight - a.clientWidth * a.clientHeight)[0];
              if (!v || v.paused || v.readyState < 3 || !(v.currentTime > 0)) return 'waits';
              window.__vibecast?.lay();
              if (window.__vibecastTv?.covering) return 'waits'; // Its picture is still over the film.
              return 'plays';
            })()
            """;
        await Task.WhenAny(Drawn(app), Task.Delay(8000));
        for (var since = Stopwatch.StartNew(); since.ElapsedMilliseconds < 8000 && App == app; await Task.Delay(80))
        {
            try
            {
                if (Core is not { } core) return false;
                var now = await core.ExecuteScriptAsync(state);
                if (now == "\"plays\"") { await Task.Delay(150); return true; }
                if (now == "\"asks\"") return false;
            }
            catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return false; }
        }
        return false;
    }

    /// <summary>The service is at work beside the window, where it draws but nobody sees it.</summary>
    private bool _aside;

    /// <summary>
    /// Out of sight, except for one column of pixels at the right edge. A browser that is wholly off the screen finds no screen to ask about protected 4K.
    /// It answers no and keeps to that until it is started again, and Netflix then plays in 1080p.
    /// </summary>
    private Thickness Beside
    {
        get
        {
            var away = Math.Max(0, ((FrameworkElement)Parent).ActualWidth - 1 / VisualTreeHelper.GetDpi(this).DpiScaleX);
            return new(away, 0, -away, 0);
        }
    }

    /// <summary>Shows a service that was opened aside.</summary>
    public void Reveal()
    {
        _aside = false;
        Margin = default;
    }

    /// <summary>
    /// Waits, though not for long, until a page that has just loaded has its pictures. Otherwise empty frames fade in and fill up with a jolt.
    /// </summary>
    public async Task Filled()
    {
        const string waiting = """
            (() => {
              const seen = e => { const r = e.getBoundingClientRect(); return r.width > 0 && r.bottom > 0 && r.top < innerHeight && r.right > 0 && r.left < innerWidth; };
              const screen = [...document.documentElement.children, ...(document.body?.children ?? [])].map(e => e.shadowRoot).find(s => s?.querySelector('.card'));
              if (!screen) return false;
              return [...screen.querySelectorAll('.card')].some(c => seen(c) && (c.matches('.blank') || [...c.querySelectorAll('img')].some(i => i.src && !i.complete)));
            })()
            """;
        try
        {
            for (var since = Stopwatch.StartNew(); since.ElapsedMilliseconds < 2000; await Task.Delay(60))
                if (Core is not { } core || await core.ExecuteScriptAsync(waiting) != "true") break;
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { }
        await Task.Delay(250); // Time to draw them.
    }

    /// <summary>What the page of a service opened aside looks like now, or null if it has nothing to show in time.</summary>
    public async Task<ImageSource?> Picture() => View is { } v && await Capture(v) is { } p ? await Decode(p) : null;

    /// <summary>What a service looked like when it was last left, or null if that no longer fits. A suspended page has not changed since.</summary>
    public async Task<ImageSource?> LastPicture(WebApp app) =>
        _pictures.TryGetValue(app.Id, out var p) && p.Size == RenderSize ? await Decode(p.Packed) : null;

    /// <summary>Kept packed, because an open picture of a 4K screen takes 33 MB.</summary>
    private readonly Dictionary<string, (byte[] Packed, Size Size)> _pictures = [];

    private static async Task<byte[]?> Capture(WebView2 view)
    {
        try
        {
            if (view.CoreWebView2 is not { } core) return null;
            var data = new MemoryStream();
            // JPEG, which the browser packs and this unpacks many times faster than PNG. The picture is on screen for a fraction of a second.
            var capture = core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, data);
            if (await Task.WhenAny(capture, Task.Delay(1500)) != capture)
            {
                _ = capture.ContinueWith(t => t.Exception, TaskScheduler.Default);
                return null;
            }
            await capture;
            return data.ToArray();
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return null; }
    }

    private static Task<ImageSource?> Decode(byte[] packed) => Task.Run<ImageSource?>(() =>
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(packed);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is NotSupportedException or IOException) { return null; }
    });

    /// <summary>Opens a service. Aside, it stays out of sight until <see cref="Reveal"/>, because nothing can be drawn over a browser.</summary>
    /// <param name="url">A title to open in it, in place of the page it was left at.</param>
    public async void Open(WebApp app, bool aside = false, string? url = null)
    {
        if (App == app && url is null) { FocusPage(); return; }
        Suspend();
        if (_elsewhere.Remove(app.Id)) url ??= app.Home;
        _direct = url is not null && url != app.Home;
        App = app;
        _aside = aside;
        Margin = aside ? Beside : default;
        Visibility = Visibility.Visible;
        foreach (var (id, other) in _views) if (id != app.Id) other.Visibility = Visibility.Collapsed; // One may still be posing for its picture.
        if (_views.TryGetValue(app.Id, out var known))
        {
            known.Visibility = Visibility.Visible;
            if (known.CoreWebView2 is { } core)
            {
                core.Resume();
                Run("dispatchEvent(new CustomEvent('vibecast', { cancelable: true, detail: 'wake' }))");
                TellPointer();
                core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
                if (url is not null)
                {
                    _pictures.Remove(app.Id);
                    _drawn[app.Id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    core.Navigate(url);
                }
            }
            FocusPage();
            return;
        }
        var clock = Stopwatch.StartNew();
        var view = _spare ?? NewView();
        if (view == _spare)
        {
            _spare = null;
            view.Visibility = Visibility.Visible;
        }
        else Children.Add(view);
        _views[app.Id] = view;
        _drawn[app.Id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (view.CoreWebView2 is { } ready) ready.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal; // Started ahead.
            else await view.EnsureCoreWebView2Async(await Environment());
            if (App != app) { Discard(view); return; } // Left before it started.
            await SetUp(view, app);
            view.CoreWebView2.DOMContentLoaded += (_, _) => { if (_drawn.TryGetValue(app.Id, out var d)) d.TrySetResult(); };
            view.CoreWebView2.Navigate(url ?? app.Home);
            _ = Time(view, app, clock, url is null || url == app.Home);
            if (App == app) FocusPage();
            else Suspend(view);
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException)
        {
            if (!Discard(view)) return;
            if (App == app) Failed?.Invoke(e is WebView2RuntimeNotFoundException
                ? "This needs the Microsoft Edge WebView2 Runtime, which is free from Microsoft and normally part of Windows."
                : $"The built-in browser couldn't start. {e.Message}");
        }
    }

    /// <summary>Notes how long a service took to open, and why its TV layout did not come up.</summary>
    private async Task Time(WebView2 view, WebApp app, Stopwatch clock, bool home)
    {
        string Now() => (clock.ElapsedMilliseconds / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s";
        var look = $$"""
            (() => {
              const t = window.__vibecastTv;
              if (location.hostname !== '{{new Uri(app.Home).Host}}') return 'elsewhere';
              if (!t) return document.readyState === 'loading' ? 'waits' : 'missing';
              if (!t.enabled) return 'off';
              return t.open && JSON.parse(t.describe()).rows.some(r => !r.endsWith(':0')) ? 'ready' : t.open ? 'empty' : 'closed';
            })()
            """;
        try
        {
            if (_drawn.TryGetValue(app.Id, out var drawn)) await Task.WhenAny(drawn.Task, Task.Delay(20000));
            if (App != app || _views.GetValueOrDefault(app.Id) != view) { WebLog.Say(app.Name, $"left after {Now()}"); return; }
            var page = drawn?.Task.IsCompleted == true ? $"page after {Now()}" : $"NO PAGE after {Now()}";
            if (!app.HasSimple) { WebLog.Say(app.Name, page); return; }
            for (var state = ""; ; await Task.Delay(250))
            {
                if (App != app || _views.GetValueOrDefault(app.Id) != view) { WebLog.Say(app.Name, $"{page}, left after {Now()} ({state})"); return; }
                state = (await view.CoreWebView2.ExecuteScriptAsync(look)).Trim('"');
                if (state == "missing")
                {
                    // Run once more, only to hear why it stopped.
                    var again = await view.CoreWebView2.ExecuteScriptWithResultAsync(TvLayout.Script(app.Id, Read));
                    WebLog.Say(app.Name, $"{page}, NO TV LAYOUT: {(again.Succeeded ? "it came only the second time" : $"{again.Exception.Message}, line {again.Exception.LineNumber + 1}")}");
                    return;
                }
                if (state == "ready") { WebLog.Say(app.Name, $"{page}, TV layout with titles after {Now()}"); return; }
                if (state is "off" or "elsewhere" || (state == "closed" && !home)) { WebLog.Say(app.Name, $"{page}, {state switch { "off" => "TV layout is turned off", "closed" => "opened at a title", _ => "at another site, such as a sign-in" }}"); return; }
                if (clock.ElapsedMilliseconds > 30000) { WebLog.Say(app.Name, $"{page}, TV layout {(state == "empty" ? "WITHOUT TITLES" : "NOT OPEN, perhaps a question of the site")} after {Now()}"); return; }
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException or NotImplementedException or InvalidCastException) { WebLog.Say(app.Name, $"closed after {Now()}: {e.GetType().Name}"); }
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
        await AddSubtitles(core, app.Id);
        if (app.HasSimple) await AddScreen(core, app.Id);
        if (app.Id == "youtube")
        {
            core.AddWebResourceRequestedFilter(PreviewSite + "*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) => e.Response = core.Environment.CreateWebResourceResponse(
                new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Preview)), 200, "OK", "Content-Type: text/html; charset=utf-8");
        }
        await core.AddScriptToExecuteOnDocumentCreatedAsync(Script);
        core.WebMessageReceived += (_, e) => OnMessage(view, e.WebMessageAsJson, app.Id, e.Source);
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

    /// <summary>The script with the look of subtitles in each open service, as the browser knows it.</summary>
    private readonly Dictionary<string, string> _subtitled = [];
    private SubtitleStyle _subtitles = new();
    /// <summary>How subtitles look, now and on later pages.</summary>
    public SubtitleStyle Subtitles { get => _subtitles; set { if (_subtitles != value) { _subtitles = value; Restyle(); } } }

    private string Look(string id) => $"window.__vibecastSubtitles?.({JsonSerializer.Serialize(_subtitles.Css(id))}, {JsonSerializer.Serialize(_subtitles.Apps ? _subtitles.Size : null)});";

    private async Task AddSubtitles(CoreWebView2 core, string id) => _subtitled[id] = await core.AddScriptToExecuteOnDocumentCreatedAsync($"{SubtitleScript}\n{Look(id)}");

    private async void Restyle()
    {
        var style = _subtitles;
        foreach (var (id, view) in _views.ToList())
            try
            {
                if (view.CoreWebView2 is not { } core || !_subtitled.Remove(id, out var old)) continue;
                core.RemoveScriptToExecuteOnDocumentCreated(old);
                await AddSubtitles(core, id);
                await core.ExecuteScriptAsync(Look(id));
            }
            catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
        if (_subtitles != style) Restyle(); // Changed again meanwhile.
    }

    private async Task AddScreen(CoreWebView2 core, string id)
    {
        var script = TvLayout.Script(id, Read);
        _screens[id] = await core.AddScriptToExecuteOnDocumentCreatedAsync($"window.__vibecastSimple = {(_fullSites.Contains(id) ? "false" : "true")};\n{script}");
    }

    /// <summary>Chooses between the simple screen and a service's own pages, now and for later pages.</summary>
    public async void SetSimple(string id, bool on)
    {
        if (on ? !_fullSites.Remove(id) : !_fullSites.Add(id)) return;
        _pictures.Remove(id);
        if (!_views.TryGetValue(id, out var v) || v.CoreWebView2 is not { } core || !_screens.TryGetValue(id, out var script)) return;
        try
        {
            core.RemoveScriptToExecuteOnDocumentCreated(script);
            await AddScreen(core, id);
            await core.ExecuteScriptAsync($"window.__vibecastTv?.enable({(on ? "true" : "false")})");
            // The layout lies over the home page. From any other page of the website, except a playing film, it goes there, so that the switch is seen to work.
            if (on && WebApp.All.First(a => a.Id == id) is var app && !_elsewhere.Contains(id)
                && await core.ExecuteScriptAsync("(t => !!t && !t.open && !t.covering && !window.__vibecast?.watching())(window.__vibecastTv)") == "true") core.Navigate(app.Home);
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

    /// <summary>Removes one browser, unless the same service has a newer one.</summary>
    private bool Discard(WebView2 view)
    {
        if (_views.FirstOrDefault(p => p.Value == view).Key is not { } id) return false;
        Remove(id);
        return true;
    }

    private void Remove(string id)
    {
        if (_drawn.Remove(id, out var d)) d.TrySetResult();
        _screens.Remove(id);
        _subtitled.Remove(id);
        _pictures.Remove(id);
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
        var (view, app) = (View, App);
        if (view is not null && !_aside && HasDrawn(app!))
        {
            EndDirect();
            App = null;
            Margin = Beside;
            Rest(view, app!.Id);
            return;
        }
        Suspend();
        if (app is null) return; // Already left. The last one may still be posing for its picture.
        App = null;
        _aside = false;
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Takes the picture that fades in when the service is opened again, out of sight, and then puts the page to sleep.</summary>
    private async void Rest(WebView2 view, string id)
    {
        _pictures.Remove(id);
        try { if (view.CoreWebView2 is { } core) await core.ExecuteScriptAsync("window.__vibecast?.pause()"); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return; }
        var size = RenderSize;
        if (App is null && await Capture(view) is { } packed && App is null && size == RenderSize) _pictures[id] = (packed, size);
        if (App is null) Visibility = Visibility.Collapsed;
        if (App?.Id != id) Retire(view, id);
    }

    /// <summary>
    /// Puts a page to sleep. If it played a protected 4K film, its player lives on while the page sleeps and keeps every
    /// later film, in any service, from starting, so then the page is closed and the player ended. It reopens at its home.
    /// </summary>
    private async void Retire(WebView2 view, string id)
    {
        try
        {
            var since = DateTime.Now;
            Suspend(view);
            var players = await Task.Run(() => ProtectedPlayers.Before(since));
            if (players.Count == 0 || App?.Id == id || _views.GetValueOrDefault(id) != view) return;
            Remove(id);
            if (OthersPlay()) return; // One of them may be theirs. Closing the page has to do.
            await Task.Delay(2000); // Closing the page usually ends its player.
            await Task.Run(() => ProtectedPlayers.End(players));
        }
        catch (Exception e) { Debug.WriteLine(e); }
    }

    /// <summary>A protected film plays in another browser of VibeCast, whose player must live.</summary>
    internal Func<bool> OthersPlay { get; set; } = () => false;

    /// <summary>Closes the page of a service that is not in front, so that its film counts as over there and can play elsewhere.</summary>
    internal async Task Forget(string id)
    {
        if (App?.Id == id || !_views.TryGetValue(id, out var v)) return;
        if (id == "crunchyroll") await EndStream(v);
        if (App?.Id != id && _views.GetValueOrDefault(id) == v) Remove(id);
    }

    internal void Silence(bool on)
    {
#if DEBUG
        on |= Dev.Size is not null; // Scripted checks stay silent.
#endif
        try { if (Core is { } c) c.IsMuted = on; }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
    }

    private void EndDirect()
    {
        if (_direct && App is { } app) _elsewhere.Add(app.Id);
        _direct = false;
    }

    private void Suspend()
    {
        if (View is not { } v) return;
        EndDirect();
        // A page that has not drawn yet cannot be put to sleep, so one left while loading is closed.
        if (_aside && !HasDrawn(App!) && v.CoreWebView2 is not null) Discard(v);
        else Retire(v, App!.Id);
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

    /// <summary>Whether the page may have the keyboard now, as opposed to a menu over it.</summary>
    public Func<bool> MayFocus { get; set; } = () => true;
    private bool _waiting;

    /// <summary>Asked of the key itself. While a page has the keyboard, this window does not hear of its keys in time.</summary>
    private static bool EscapeDown => GetAsyncKeyState(0x1B) < 0;
    [System.Runtime.InteropServices.DllImport("user32")] private static extern short GetAsyncKeyState(int key);

    public async void FocusPage()
    {
        if (_waiting || _aside) return;
        if (EscapeDown)
        {
            // The Esc that closed a menu is still down. The browser would take its release as leaving full screen.
            _waiting = true;
            while (EscapeDown) await Task.Delay(15);
            _waiting = false;
        }
        if (!MayFocus()) return; // A menu may have opened over it while it was loading.
        if (View is { CoreWebView2: not null } v && Window.GetWindow(this) is { IsActive: true }) v.Focus();
    }

    public void GoHome()
    {
        if (App is { } a) Core?.Navigate(a.Home);
    }

    public void Reload() => Core?.Reload();

    /// <summary>A few words over the page, for a while. Nothing of VibeCast's own can be drawn over a browser.</summary>
    public void Hint(string words) => Run($"window.__vibecast?.hint?.({JsonSerializer.Serialize(words)})");

    public void SetPaused(bool paused) => Run(paused ? "window.__vibecast?.hold()" : "window.__vibecast?.release()");

    /// <param name="source">The address of the page itself. Null for a frame in it.</param>
    private void OnMessage(WebView2 view, string json, string? app = null, string? source = null)
    {
        using var doc = JsonDocument.Parse(json);
        // Any page could send a message, so accept only these words.
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("vibecast", out var kind) || kind.ValueKind != JsonValueKind.String) return;
        if (kind.GetString() is "place" or "places")
        {
            // Also from a page that was just left: pausing its film is what makes it say where that was.
            if (app is not null && source?.StartsWith($"https://www.{app}.com/", StringComparison.Ordinal) == true) _shelf.Take(app, doc.RootElement, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            return;
        }
        if (kind.GetString() == "trouble")
        {
            if (WebApp.All.FirstOrDefault(a => a.Id == app) is { } from && source?.StartsWith(new Uri(from.Home).GetLeftPart(UriPartial.Authority) + "/", StringComparison.Ordinal) == true
                && doc.RootElement.TryGetProperty("what", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() is { Length: > 0 and <= 300 } trouble)
                WebLog.Say(from.Name, "trouble: " + string.Concat(trouble.Select(c => char.IsControl(c) ? ' ' : c)));
            return;
        }
        if (kind.GetString() == "quality")
        {
            // What Netflix sends to this PC, without which film it was. Only the last one is kept.
            if (app == "netflix" && source?.StartsWith("https://www.netflix.com/", StringComparison.Ordinal) == true && doc.RootElement.TryGetProperty("label", out var q) && q.ValueKind == JsonValueKind.String && q.GetString() is { Length: < 3000 } said)
                try { File.WriteAllText(Path.Combine(Settings.Folder, "netflix-quality.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{said}\n"); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Debug.WriteLine(e); }
            return;
        }
        if (kind.GetString() == "layout")
        {
            if (app is not null && source is not null && _drawn.TryGetValue(app, out var drawn)) drawn.TrySetResult();
            return;
        }
        if (View != view) return;
        if (kind.GetString() == "chosen")
        {
            if (app is not null && source is not null && Read(app, doc.RootElement) is { Key: not null } chosen) Chosen?.Invoke(chosen);
            return;
        }
        switch (kind.GetString())
        {
            case "keyboard":
                var label = doc.RootElement.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString()! : "";
                var what = doc.RootElement.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString()! : "";
                KeyboardWanted?.Invoke(label.Length > 60 ? label[..60] : label, what);
                break;
            case "email":
                if (doc.RootElement.TryGetProperty("label", out var m) && m.ValueKind == JsonValueKind.String && m.GetString() is { Length: > 4 and < 200 } email) EmailUsed?.Invoke(email);
                break;
            case "back": GoBack(); break;
            case "stay": EndDirect(); break; // From a title that was opened directly to a page of the simple screen, which finds its own way back.
            case "start": EndDirect(); BackAtStart?.Invoke(); break; // A simple screen has nothing left to go back to.
            case "menu": MenuWanted?.Invoke(); break;
            case "subtitles":
                if (doc.RootElement.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.String && SubtitleStyle.Sizes.Any(c => c.Id == size.GetString())) SubtitleSizeWanted?.Invoke(size.GetString()!);
                break;
            case "site": FullSiteWanted?.Invoke(); break;
            case "fullscreen": FillScreen(); break;
            case "pointer":
                // A page says what it noticed: a key, a click, or that the mouse seems to have moved. A new page asks.
                var noticed = doc.RootElement.TryGetProperty("what", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : "";
                if (noticed == "key") Pointer.Hide();
                else if (noticed == "click") Pointer.Show();
                else if (noticed == "move") Pointer.Moved();
                else TellPointer();
                break;
            case "wake":
                var zoom = view.ZoomFactor;
                _ = Call("Input.dispatchMouseEvent", new { type = "mouseMoved", x = ActualWidth / zoom / 2 + (_nudge = -_nudge), y = ActualHeight / zoom / 2 });
                break;
        }
    }

    private void GoBack()
    {
        if (_direct)
        {
            EndDirect();
            BackAtStart?.Invoke();
        }
        else if (Core is { CanGoBack: true } core) core.GoBack();
        else BackAtStart?.Invoke();
    }

    /// <summary>Presses the player's own full screen button. Browsers only allow that for something a person did, as opening a video is.</summary>
    private void FillScreen() => _ = Call("Runtime.evaluate", new { expression = "window.__vibecast?.fullscreen()", userGesture = true });

    /// <summary>The browser sets the pointer over its pages itself, so they have to hide it.</summary>
    private void TellPointer() => Run($"window.__vibecast?.still({(Pointer.Hidden ? "true" : "false")})");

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
            case Nav.Previous: Run("window.__vibecast?.restart()"); break;
        }
    }

    /// <summary>A film of a service, as its page tells it. What it says is only a claim, because any script on that page could have said it.</summary>
    /// <param name="Fixed">It can't be moved from here, such as something live.</param>
    internal sealed record Film(string App, string? Key, string Title, string? Picture, PlayerNow Player, long Length, bool Ended, bool Fixed);

    /// <summary>The film that is on, or with <paramref name="chosen"/> the one that is highlighted. Null without one.</summary>
    internal async Task<Film?> FilmNow(bool chosen = false)
    {
        if (App is not { } app || Core is not { } core) return null;
        try
        {
            var said = await core.ExecuteScriptAsync($"window.__vibecastTv?.{(chosen ? "chosen" : "now")}?.() ?? null");
            if (App != app || JsonSerializer.Deserialize<JsonElement>(said) is not { ValueKind: JsonValueKind.Object } o) return null;
            return Read(app.Id, o);
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or System.Runtime.InteropServices.COMException) { return null; }
    }

    private static Film Read(string app, JsonElement o)
    {
        return new(app, PartyPlaces.Key(app, Text("url")), Text("title") is { Length: > 0 } t ? t[..Math.Min(t.Length, 200)] : WebApp.All.First(a => a.Id == app).Name, Text("image") is { } i && i.StartsWith("https://", StringComparison.Ordinal) ? i : null,
            new(true, Flag("paused"), Number("at"), Flag("busy"), Flag("goes")), Number("length"), Flag("ended"), !Flag("seek"));

        string? Text(string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        bool Flag(string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        long Number(string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? Math.Max(0, n) : 0;
    }

    /// <summary>Goes on to another film within the page that is there, with its picture until it runs. False when the page can't.</summary>
    internal async Task<bool> GoOn(string url, string title, string? image)
    {
        try { return Core is { } c && await c.ExecuteScriptAsync($"window.__vibecastTv?.goOn?.({JsonSerializer.Serialize(new { url, title, image })}) === true") == "true"; }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return false; }
    }

    /// <summary>Brings the film to this place, running or paused.</summary>
    internal void Put(bool paused, long at) => Run(FormattableString.Invariant($"window.__vibecastTv?.put?.({(paused ? "true" : "false")}, {at})"));

    /// <summary>Esc: out of the field somebody types in, or else back.</summary>
    public void OnEscape() => Run("window.__vibecast ? window.__vibecast.escape() : history.back()");

    /// <summary>The shoulders of a controller: through the pages of a list, or back and forth in a film.</summary>
    public async void OnShoulder(bool right)
    {
        var app = App;
        var film = false;
        try { film = Core is { } c && await c.ExecuteScriptAsync("window.__vibecast?.watching?.()") == "true"; }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { return; }
        if (App != app || app is null) return;
        OnNav(!film ? right ? Nav.PageDown : Nav.PageUp : app.Id == "youtube" ? right ? Nav.PageUp : Nav.PageDown : right ? Nav.Forward : Nav.Rewind);
    }

    public async void Press(string key, int code, string? text = null)
    {
        await Call("Input.dispatchKeyEvent", text is null
            ? new { type = "rawKeyDown", key, code = key, windowsVirtualKeyCode = code }
            : new { type = "keyDown", key, code = key, windowsVirtualKeyCode = code, text });
        await Call("Input.dispatchKeyEvent", new { type = "keyUp", key, code = key, windowsVirtualKeyCode = code });
    }

    /// <summary>Puts text in the field in place of what is there, and sends it.</summary>
    public async void Fill(string text)
    {
        try { if (Core is { } c) await c.ExecuteScriptAsync("window.__vibecast?.replace()"); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { return; }
        await Call("Input.insertText", new { text });
        await Task.Delay(150); // The page enables its button once it has seen the text.
        Submit();
    }

    public void Type(string text) => _ = Call("Input.insertText", new { text });
    /// <summary>Enter, after typing on the on-screen keyboard.</summary>
    public async void Submit()
    {
        try { if (Core is { } c && await c.ExecuteScriptAsync("window.__vibecast?.typed()") == "true") return; }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { return; }
        OnNav(Nav.Select);
    }

    /// <summary>Shows what a service has for these words, in its simple screen or on its own page.</summary>
    public async Task Search(WebApp app, string words)
    {
        await Task.WhenAny(Drawn(app), Task.Delay(15000));
        if (App != app || Core is not { } core) return;
        try
        {
            var how = await core.ExecuteScriptAsync($"window.__vibecastTv?.search?.({JsonSerializer.Serialize(words)}) ?? ''");
            if (App != app || how == "\"done\"") return;
            core.Navigate(how == "\"home\"" ? app.Home : app.Search + Uri.EscapeDataString(words));
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException) { Debug.WriteLine(e); }
    }

    /// <summary>
    /// Leaves a film on Crunchyroll before the browser ends, because crunchyroll.js ends its stream as the page goes away. Otherwise the stream
    /// counts as in use for minutes, and a later film can be refused with "Stream Limit Reached".
    /// </summary>
    private static async Task EndStream(WebView2 view)
    {
        try
        {
            if (view.CoreWebView2 is not { } core || !core.Source.Contains("/watch/", StringComparison.Ordinal)) return;
            var left = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            core.NavigationCompleted += (_, _) => left.TrySetResult();
            if (core.IsSuspended) core.Resume();
            core.Navigate("about:blank");
            if (await Task.WhenAny(left.Task, Task.Delay(1500)) == left.Task) await Task.Delay(300); // The message itself is still on its way.
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
    }

    /// <summary>Ends the browser cleanly, so sign-ins are written to disk.</summary>
    public async Task Shutdown()
    {
        App = null;
        if (_views.GetValueOrDefault("crunchyroll") is { } v) await EndStream(v);
        DropSpare();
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
    internal string Describe() => $"web app={App?.Id ?? "none"} open={string.Join(',', _views.Select(v => v.Key + (v.Value.CoreWebView2 is null ? " (starting)" : HasDrawn(WebApp.All.First(a => a.Id == v.Key)) ? "" : " (loading)")))} suspended={string.Join(',', _views.Where(v => v.Value.CoreWebView2?.IsSuspended == true).Select(v => v.Key))} "
        + $"zoom={View?.ZoomFactor.ToString("0.00", CultureInfo.InvariantCulture)} url={Core?.Source}";
#endif
}
