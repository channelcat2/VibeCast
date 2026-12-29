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

/// <summary>A streaming service. Its own website plays, under a screen of VibeCast's that a remote can use.</summary>
public sealed record WebApp(string Id, string Name, string Home, string Search, bool HasHdr = false, bool HasAtmos = false)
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
        new("instagram", "Instagram", "https://www.instagram.com/reels/", "https://www.instagram.com/explore/search/keyword/?q="),
    ];
}

/// <summary>
/// Shows the services in Edge's engine (WebView2), which has the copy protection support they need, so their own players run.
/// VLC cannot play protected streams. Each service keeps its page while another one is on screen, but is paused and suspended.
/// </summary>
public sealed partial class WebHost : Grid
{
    /// <summary>Pages are laid out for a screen this high, so text is readable from a sofa.</summary>
    private const double PageHeight = 900;
    private static readonly string Script = Read("remote.js"), Preview = Read("preview.html"), SubtitleScript = Read("subtitles.js");
    /// <summary>Where the page around the preview player lives. It is served from memory, under a name that nobody can register.</summary>
    private const string PreviewSite = "https://vibecast-preview.example/";

    private readonly Dictionary<string, WebView2> _views = [];
    private readonly Dictionary<string, TaskCompletionSource> _drawn = [];
    /// <summary>One for all, with the small one of a party too, for they share the sign-ins.</summary>
    private static Task<CoreWebView2Environment>? _environment;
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
    /// <summary>VibeCast's menu was chosen in a service's side menu.</summary>
    public event Action? MenuWanted;
    /// <summary>The menu of the highlighted title: its name, whether it was begun, what "Go to" leads to, and where the menu belongs, in parts of the window.</summary>
    internal event Action<TitleAsked>? TitleMenuWanted;
    internal sealed record TitleAsked(string Title, bool Begun, bool Film, Point At) { public Film? What { get; init; } }
    /// <summary>Somebody in a party chose a film, and its page waits for <see cref="Answer"/>. Carries where it is, in parts of the window, and the number of the question.</summary>
    internal event Action<Film, Point, int>? Asked;
    /// <summary>Another size of subtitles was chosen beside a video. Carries the name of it.</summary>
    public event Action<string>? SubtitleSizeWanted;
    /// <summary>The person chose a film, which is only about to open.</summary>
    internal event Action<Film>? Chosen;
    /// <summary>A service refuses to play the film that is on: the service, the film, and the kind of reason.</summary>
    internal event Action<string, string, string>? Refused;
    /// <summary>Somebody tried to pause or move the film while <see cref="Fixed"/>.</summary>
    internal event Action? Barred;
    /// <summary>Somebody pressed pause while the film stood still for a moment, only to stay with the others of a party.</summary>
    internal event Action? PausedHeld;
    /// <summary>The buttons over a film came, went or moved.</summary>
    internal event Action? Fronts;
    private (string App, bool On, bool All, double[] Shapes)? _front;
    /// <summary>Whether the buttons over the film are there, whether those are all of them, and where they are as parts of the window. Null for an app that said nothing yet.</summary>
    internal (bool On, bool All, double[] Shapes)? Front => _front is { } f && f.App == App?.Id ? (f.On, f.All, f.Shapes) : null;
    /// <summary>Somebody tried to leave the film while it is <see cref="Kept"/>.</summary>
    internal event Action? Stays;

    private readonly WebShelf _shelf;
    /// <summary>A title chosen on the home page is open, so Back from it leads there and not into the service.</summary>
    private bool _direct;
    /// <summary>Services that were left that way. Opened from their card, they start at their own first page.</summary>
    private readonly HashSet<string> _elsewhere = [];
    /// <summary>The app that was opened itself while the party's film was running in it. Back from that film leads into the app then, and not to where the film was started.</summary>
    internal string? Through { get; set; }

    /// <summary>Stops what plays on a page that was left, and says whether that was a film. The app then opens again where the person was before it, not at an old film.</summary>
    private const string Stop = "(() => { const film = window.__vibecastTv?.atFilm === true; window.__vibecast?.pause(); return film; })()";

    /// <summary>Takes in what the services' pages say was watched there.</summary>
    internal WatchHistory? History { get; init; }

    public WebHost(WebShelf shelf)
    {
        _shelf = shelf;
        Visibility = Visibility.Collapsed;
        Pointer.Changed += TellPointer;
        Theming.Changed += Relook;
        SizeChanged += (_, _) => { if (_away) Away = true; foreach (var v in _views.Values) Zoom(v); if (_small is { } s) { Zoom(s.View); Cut(s.View, _spot); } };
    }

    internal WebView2? View => App is { } a && _views.TryGetValue(a.Id, out var v) ? v : null;
    private CoreWebView2? Core => View?.CoreWebView2;
    /// <summary>What the page calls itself.</summary>
    public string? PageTitle => InTrouble ? null : Core?.DocumentTitle;

    internal static string Read(string name)
    {
        using var s = typeof(WebHost).Assembly.GetManifestResourceStream(name)!;
        return new StreamReader(s).ReadToEnd();
    }

    internal static Task<CoreWebView2Environment> Environment()
    {
        if (_environment is { IsFaulted: false } e) return e;
        return _environment = CoreWebView2Environment.CreateAsync(null, Path.Combine(Settings.Folder, "Web"), new CoreWebView2EnvironmentOptions
        {
            // Opening a video with a remote is not a "click" to the browser, so let it start with sound.
            AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required"
                // It would load a page that failed again by itself after 1, 5 and 30 seconds. How often a service is asked is decided in WebApps.Trouble.cs.
                + " --disable-auto-reload"
#if DEBUG
                + " " + System.Environment.GetEnvironmentVariable("VIBECAST_BROWSER") // For checks, such as one that leads every site to a stand-in.
#endif
            ,
        });
    }

    /// <summary>Starts the browser of a page, with the sign-ins that are kept under this name. Null is where they were before there were profiles.</summary>
    private async Task Begin(WebView2 view, string? login)
    {
        var all = await Environment();
        try
        {
            var options = login is null ? null : all.CreateCoreWebView2ControllerOptions();
            if (options is not null) options.ProfileName = login;
            await view.EnsureCoreWebView2Async(all, options);
            _ = KeptProfiles.Hold(all, login);
        }
        catch (NullReferenceException e) { throw new ObjectDisposedException("It was closed while it started, which WebView2 does not expect.", e); }
    }

    // ---- Who watches ----

    /// <summary>Whoever watches now. Null while nobody but one person uses this VibeCast.</summary>
    internal Func<Viewer?> Viewer { get; init; } = () => null;
    private string? Login(string app) => Viewer()?.Browser(app);
    /// <summary>The sign-ins the next app most likely needs.</summary>
    private string? LikelyLogin => WebApp.All.Where(a => !_views.ContainsKey(a.Id)).GroupBy(a => Login(a.Id)).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;

    /// <summary>Somebody else watches from now on, so every page of whoever did goes.</summary>
    public void Afresh()
    {
        Leave();
        if (SmallInPage || _small is not null) EndSmall();
        App = null;
        foreach (var id in _views.Keys.ToList()) Remove(id);
        DropSpare();
        _elsewhere.Clear();
        _at.Clear();
        (_aside, _direct, Away, Shown) = (false, false, false, false);
    }

    /// <summary>One app gets other sign-ins, so its page goes.</summary>
    public void Afresh(string app)
    {
        if (App?.Id == app) { Leave(); App = null; }
        if (_small?.App.Id == app) EndSmall();
        Remove(app);
        DropSpare();
    }

    /// <summary>Removes everything that is kept under this name, for a profile that is deleted. False when it could not be done now.</summary>
    public async Task<bool> Erase(string login)
    {
        try
        {
            if (await AnyBrowser(login) is not { } core) return false;
            await core.Profile.ClearBrowsingDataAsync(); // The browser removes the folder itself only when it ends.
            core.Profile.Delete();
            KeptProfiles.Release(login);
            return true;
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException or ArgumentException) { Debug.WriteLine(e); return false; }
        finally { DropSpare(); }
    }

    // ---- Sign-ins ----

    /// <summary>A browser with these sign-ins, to read and remove cookies with: one that is there already, or the one started ahead.</summary>
    private async Task<CoreWebView2?> AnyBrowser(string? login)
    {
        CoreWebView2? Open() => _views.Where(v => Login(v.Key) == login).Select(v => v.Value.CoreWebView2).FirstOrDefault(c => c is not null);
        if (Open() is { } open) return open;
        await _preparing;
        if (_spare is not null && _spareLogin != login) DropSpare();
        if (_spare is null) await (_preparing = Prepare(login, true));
        return _spare?.CoreWebView2 ?? Open();
    }

    /// <summary>Whether each service is signed in, or null when the browser could not start.</summary>
    public async Task<Dictionary<string, SignInStatus>?> SignIns()
    {
        try
        {
            var all = new Dictionary<string, SignInStatus>();
            foreach (var same in SignInSites.All.GroupBy(s => Login(s.App)))
            {
                if (await AnyBrowser(same.Key) is not { } core) return null;
                var cookies = (await core.CookieManager.GetCookiesAsync(null)).Select(c => (c.Domain, c.Name, c.Value)).ToList();
                foreach (var s in same) all[s.App] = s.Read(cookies);
            }
            return all;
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
            if (await AnyBrowser(Login(app.Id)) is not { } core) return false;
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
    public bool StartsQuickly(WebApp app) => IsRunning(app) || (!_views.ContainsKey(app.Id) && _spare?.CoreWebView2 is not null && _spareLogin == Login(app.Id));

    /// <summary>
    /// A browser started ahead with an empty page, for the next service that is opened for the first time. Starting one takes a moment and
    /// holds up this thread, so the card would have to finish growing first. With this one the service starts loading at once.
    /// </summary>
    private WebView2? _spare;
    private string? _spareLogin;
    private Task _preparing = Task.CompletedTask;

    private WebView2 NewView()
    {
        var view = new WebView2 { DefaultBackgroundColor = Blank };
        view.GotFocus += (_, _) => Dispatcher.BeginInvoke(() => { if (!MayFocus()) FocusTaken?.Invoke(); });
        return view;
    }

    /// <summary>A browser took the keyboard although no page may have it now. Its keys would go nowhere.</summary>
    public event Action? FocusTaken;

    /// <summary>Starts a browser ahead, while nothing else is going on, unless every service has its own already.</summary>
    public Task Prepare() => _spare is not null ? Task.CompletedTask : _preparing = Prepare(LikelyLogin, false);

    /// <param name="asked">It is needed for something else than the next service.</param>
    private async Task Prepare(string? login, bool asked)
    {
        if (_spare is not null || App is not null || !asked && WebApp.All.All(a => _views.ContainsKey(a.Id)) || Parent is not FrameworkElement { ActualWidth: > 0 }) return;
        var view = _spare = NewView();
        _spareLogin = login;
        Children.Add(view);
        view.Margin = Margin_;
        if (!Shown)
        {
            Away = true; // It needs a place on the screen to start, and its empty page is the colour of the screen behind it.
            Shown = true;
        }
        try
        {
            await Begin(view, login);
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
        if (App is null && !_views.Values.Any(v => v.Visibility == Visibility.Visible)) Shown = false;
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
    /// True when it plays. A page that covers itself meanwhile says when it gives up, so it gets longer.
    /// </summary>
    /// <param name="direct">Back leads out of the app and not to its list.</param>
    public async Task<bool> Playing(WebApp app, bool direct = true)
    {
        var state = (direct ? "window.__vibecastDirect = true;" : "") + """
            (() => {
              if (window.__vibecastTv?.stuck) return 'asks';
              if (document.querySelector('[data-uia^="profile-gate"], .profiles-gate-container, .list-profiles, input[type=password], input[type=email], ytd-consent-bump-v2-lightbox')) return 'asks';
              const f = window.__vibecastTv?.now?.(); // Finds a player also where the page hides it from others.
              if (f && !f.paused && !f.busy && f.at > 0 && !window.__vibecastTv.covering) { window.__vibecast?.lay(); return 'plays'; }
              const v = [...document.querySelectorAll('video')].filter(v => v.currentSrc || v.srcObject).sort((a, b) => b.clientWidth * b.clientHeight - a.clientWidth * a.clientHeight)[0];
              const waits = window.__vibecastTv?.loads ? 'loads' : 'waits';
              if (!v || v.paused || v.readyState < 3 || !(v.currentTime > 0)) return waits;
              window.__vibecast?.lay();
              if (window.__vibecastTv?.covering) return waits; // Its picture is still over the film.
              return 'plays';
            })()
            """;
        await Task.WhenAny(Drawn(app), Task.Delay(8000));
        var loads = false;
        for (var since = Stopwatch.StartNew(); since.ElapsedMilliseconds < (loads ? 60_000 : 8000) && App == app && !InTrouble; await Task.Delay(80))
        {
            try
            {
                if (Core is not { } core) return false;
                var now = await core.ExecuteScriptAsync(state);
                if (now == "\"plays\"") { await Task.Delay(150); return true; }
                if (now == "\"asks\"") return false;
                loads = now == "\"loads\"";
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

    private bool _away, _shown;
    private Thickness Margin_ => _away ? Beside : default;
    /// <summary>The pages are beside the window. The small one stays where it is.</summary>
    private bool Away
    {
        get => _away;
        set
        {
            _away = value;
            foreach (FrameworkElement v in Children) if (v != _small?.View && v != _trouble) v.Margin = Margin_;
            Back();
        }
    }
    /// <summary>A page is in front, or gets ready beside the window.</summary>
    private bool Shown { get => _shown; set { _shown = value; Back(); } }
    private void Back()
    {
        Visibility = _shown || _small is not null ? Visibility.Visible : Visibility.Collapsed;
        Background = _shown && !_away ? Ui.Background : null;
    }

    // ---- The party's film, small ----

    /// <summary>The page whose film is in the corner while something else is in front. It keeps its full size, and only the corner of it is cut out and seen.</summary>
    private (WebApp App, WebView2 View, bool Direct)? _small;
    /// <summary>Its place, in parts of the window.</summary>
    private Rect _spot;
    private TaskCompletionSource<bool>? _shrinks;

    /// <summary>The page in front has its film in the corner itself, with its own screen around it.</summary>
    internal bool SmallInPage { get; private set; }
    /// <summary>A film that was on here plays on in the corner.</summary>
    internal bool HasSmall => _small is not null || SmallInPage;
    private WebView2? Small => _small?.View ?? (SmallInPage ? View : null);
    internal WebApp? SmallApp => _small?.App ?? (SmallInPage ? App : null);
    /// <summary>A film arrived in the corner.</summary>
    internal event Action? Shrunk;
    /// <summary>The film in the corner made way for another one.</summary>
    internal event Action? SmallGone;
    /// <summary>The film in the corner was chosen in the list.</summary>
    internal event Action? SmallChosen;

    private static string Spot(Rect? at) => at is null ? "undefined" : at is { IsEmpty: false } r ? FormattableString.Invariant($"{{x:{r.X:0.#####},y:{r.Y:0.#####},w:{r.Width:0.#####},h:{r.Height:0.#####}}}") : "null";

    /// <summary>Only this part of the page is seen, or all of it.</summary>
    private void Cut(WebView2 view, Rect? part)
    {
        if (view.Handle == 0) return;
        nint region = 0;
        if (part is { } r)
        {
            var (w, h) = (ActualWidth * VisualTreeHelper.GetDpi(this).DpiScaleX, ActualHeight * VisualTreeHelper.GetDpi(this).DpiScaleY);
            region = CreateRectRgn((int)Math.Round(r.X * w), (int)Math.Round(r.Y * h), (int)Math.Round(r.Right * w), (int)Math.Round(r.Bottom * h));
            if (_bordered)
            {
                var round = (int)Math.Round(r.Width * w * 2 * PartyFrame.Round / PartyCorner.Wide);
                var around = CreateRoundRectRgn((int)Math.Round(r.X * w), (int)Math.Round(r.Y * h), (int)Math.Round(r.Right * w) + 1, (int)Math.Round((r.Y + r.Height * PartyCorner.Taller) * h) + 1, round, round);
                CombineRgn(region, region, around, 2);
                DeleteObject(around);
            }
        }
        SetWindowRgn(view.Handle, region, true);
        if (part is not null) RaiseSmall();
    }
    /// <summary>Keeps it over what else has a window of its own in here.</summary>
    internal void RaiseSmall() { if (_small is { View.Handle: not 0 and var h }) SetWindowPos(h, 0, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200); }

    /// <summary>
    /// The film in front goes into the corner now, because something else comes in front. True once it is there. Without one, or when the
    /// page can't do that, false at once.
    /// </summary>
    internal async Task<bool> Shrink()
    {
        if (SmallInPage) return true;
        if (App is not { } app || Core is not { } core || _aside) return false;
        var done = _shrinks = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (await core.ExecuteScriptAsync("window.__vibecastTv?.toCorner?.(true) === true") != "true") return false;
            return await Task.WhenAny(done.Task, Task.Delay(1500)) == done.Task && App == app;
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return false; }
        finally { if (_shrinks == done) _shrinks = null; }
    }

    /// <summary>The page in front makes way, and only the corner with its film stays.</summary>
    private void Detach()
    {
        if (App is not { } app || View is not { } view) return;
        SmallInPage = false;
        _small = (app, view, _direct);
        _direct = false;
        App = null;
        _views.Remove(app.Id);
        _drawn.Remove(app.Id);
        _pictures.Remove(app.Id);
        _subtitled.Remove(app.Id);
        _bordered = true;
        Cut(view, _spot);
        Trim(view);
        On(view, "window.__vibecastTv?.alone()");
        if (view.CoreWebView2 is { } core) Bares(core);
        Shown = false;
    }

    // The website of the page in the corner must not come into sight when that page loads anew, which it can do by itself.
    private Task<string>? _hides;
    private async void Bares(CoreWebView2 core)
    {
        try { await (_hides = core.AddScriptToExecuteOnDocumentCreatedAsync(AppScripts.OnlyFilm)); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { }
    }
    private async void Unbares(WebView2 view)
    {
        if (_hides is not { } hides) return;
        _hides = null;
        try { var id = await hides; view.CoreWebView2?.RemoveScriptToExecuteOnDocumentCreated(id); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { }
    }

    /// <summary>This one is only there for a film, and the rest of its pages is never drawn.</summary>
    internal bool OnlyFilm { get; init; }
    /// <summary>Whether that film can be seen now.</summary>
    internal async Task<bool> HasFilm()
    {
        try { return Core is { } c && await c.ExecuteScriptAsync("window.__vibecast?.only?.() === true") == "true"; }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return false; }
    }
    /// <summary>Out of sight again, though it goes on.</summary>
    internal void Conceal() => _aside = Away = true;
    internal bool Concealed => _away;

    private bool _bordered; // The border that the page has drawn is seen too.
    /// <summary>Only the film is left of it once VibeCast's own border has faded in.</summary>
    private async void Trim(WebView2 view)
    {
        await Task.Delay(500);
        _bordered = false;
        if (_small?.View == view) Cut(view, _spot);
    }

    private bool _tells;
    /// <summary>Gives the page the picture of the border around the film in the corner, unless it has it.</summary>
    internal async Task TellBorder(Func<(string Key, BitmapSource Picture)> print)
    {
        if (_tells || (Small ?? View)?.CoreWebView2 is not { } core) return;
        _tells = true;
        try
        {
            var (key, picture) = print();
            var name = JsonSerializer.Serialize(key);
            if (await core.ExecuteScriptAsync($"window.__vibecastTv?.framed?.({name})") != "false") return;
            var packed = await Task.Run(() =>
            {
                var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
                using var all = new MemoryStream();
                png.Save(all);
                return Convert.ToBase64String(all.GetBuffer(), 0, (int)all.Length);
            });
            await core.ExecuteScriptAsync(FormattableString.Invariant($"window.__vibecastTv?.framed?.({name}, '{packed}', {PartyCorner.Taller}, {PartyCorner.Line})"));
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { }
        finally { _tells = false; }
    }

    /// <summary>The film in the corner takes the whole window again. What is in front of it has to be gone, except for another service.</summary>
    internal void Grow()
    {
        if (SmallInPage) SmallInPage = false;
        else if (_small is { } s)
        {
            var other = View;
            _small = null;
            Unbares(s.View);
            Cut(s.View, null);
            SetWindowPos(s.View.Handle, 0, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
            if (App == s.App || App is null) { App = null; Remove(s.App.Id); }
            else { Suspend(); Remove(s.App.Id); }
            if (other is not null && other.Visibility == Visibility.Visible) other.Visibility = Visibility.Collapsed;
            _views[s.App.Id] = s.View;
            (_drawn[s.App.Id] = new()).SetResult();
            (App, _direct, _aside) = (s.App, s.Direct, false);
            _elsewhere.Remove(s.App.Id);
            Away = false;
            Shown = true;
            Mute(s.View, false);
            TellPointer();
            TellVolume();
        }
        else return;
        if (View is { } v) On(v, "window.__vibecastTv?.grow()");
        FocusPage();
    }

    /// <summary>The film in the corner ends.</summary>
    internal async void EndSmall()
    {
        if (SmallInPage) { SmallInPage = false; if (View is { } v) On(v, "window.__vibecastTv?.dropSmall()"); return; }
        if (_small is not { } s) return;
        _small = null;
        s.View.Visibility = Visibility.Collapsed;
        Back();
        if (s.App.Id == "crunchyroll") await EndStream(s.View);
        Children.Remove(s.View);
        s.View.Dispose();
    }

    /// <summary>Where the corner is now.</summary>
    internal void PlaceSmall(Rect at)
    {
        if (at == _spot) return;
        _spot = at;
        if (Small is { } v) On(v, $"window.__vibecastTv?.now(true, {Spot(at)})");
        if (_small is { } s) Cut(s.View, at);
    }
    internal void SilenceSmall(bool on) { if (_small is { } s) Mute(s.View, on); }
    internal void PutSmall(bool paused, long? at) { if (Small is { } v) On(v, PutScript(paused, at)); }
    internal void PaceSmall(int rate) { if (Small is { } v) On(v, PaceScript(rate)); }
    private static string PutScript(bool paused, long? at) => $"window.__vibecastTv?.put?.({(paused ? "true" : "false")}, {at?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"})";
    private static string PaceScript(int rate) => $"window.__vibecastTv?.pace?.({rate.ToString(System.Globalization.CultureInfo.InvariantCulture)})";
    internal async Task<Film?> SmallNow(bool guest, bool more) => Small is { } v && SmallApp is { } app ? await Ask(v, app, $"now?.(true, undefined, {(guest ? "true" : "false")}, {(more ? "true" : "false")})") : null;
    /// <summary>Goes on to another film in the corner. False when the page can't.</summary>
    internal async Task<bool> SmallGoOn(string url)
    {
        try { return Small?.CoreWebView2 is { } c && await c.ExecuteScriptAsync($"window.__vibecastTv?.goOn?.({JsonSerializer.Serialize(new { url })}) === true") == "true"; }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return false; }
    }

#if DEBUG
    internal void InSmall(string script) { if (Small is { } v) On(v, script); }
#endif

    private static async void On(WebView2 view, string script)
    {
        try { if (view.CoreWebView2 is { } c) await c.ExecuteScriptAsync(script); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
    }

    private void OnSmall(JsonElement said)
    {
        bool Is(string what) => said.TryGetProperty(what, out var v) && v.ValueKind == JsonValueKind.True;
        if (Is("gone")) { if (SmallInPage) { SmallInPage = false; SmallGone?.Invoke(); } return; }
        if (Is("back")) { if (SmallInPage) SmallChosen?.Invoke(); return; }
        if (App is not { } app) return;
        if (_shrinks is { } waits) { Detach(); Shrunk?.Invoke(); waits.TrySetResult(true); return; }
        if (!Is("alone")) { SmallInPage = true; Shrunk?.Invoke(); return; }
        // Back was pressed, so what is behind the film comes: the page it was started from, or the list of the service.
        var direct = _direct;
        Detach();
        Shrunk?.Invoke();
        if (direct && Through != app.Id) BackAtStart?.Invoke(); else Open(app);
    }

    /// <summary>Shows a service that was opened aside.</summary>
    public void Reveal()
    {
        if (_broken is { Arrives: false } broken) { if (!broken.Seen) Present(broken, null, true); return; }
        if (App is { } app && _trips.GetValueOrDefault(app.Id) is { Error: true } && !OnlyFilm) { _cloaked = true; return; } // What is wrong is just being looked at.
        _aside = false;
        Away = false;
    }

    /// <summary>
    /// Waits, though not for long, until a page that has just loaded has its pictures. Otherwise empty frames fade in and fill up with a jolt.
    /// </summary>
    public async Task Filled()
    {
        if (_broken is { Arrives: false }) return;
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
    public async Task<ImageSource?> Picture() => !InTrouble && View is { } v && await Capture(v) is { } p ? await Decode(p) : null;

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
        _at.Remove(app.Id, out var was);
        _direct = url is not null && url != app.Home;
        App = app;
        _aside = aside;
        Away = aside;
        Shown = true;
        foreach (var (id, other) in _views) if (id != app.Id) other.Visibility = Visibility.Collapsed; // One may still be posing for its picture.
        if (_views.TryGetValue(app.Id, out var known))
        {
            known.Visibility = Visibility.Visible;
            if (known.CoreWebView2 is { } core)
            {
                core.Resume();
                Run("dispatchEvent(new CustomEvent('vibecast', { cancelable: true, detail: 'wake' }))");
                TellPointer();
                TellVolume();
                core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
                if (url is not null)
                {
                    _pictures.Remove(app.Id);
                    _drawn[app.Id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    core.Navigate(url);
                }
            }
            FocusPage();
            if (!await Answers(known)) Anew(known, app);
            return;
        }
        var clock = Stopwatch.StartNew();
        var login = Login(app.Id);
        if (_spareLogin != login) DropSpare();
        var view = _spare ?? NewView();
        if (view == _spare)
        {
            _spare = null;
            view.Visibility = Visibility.Visible;
        }
        else Children.Add(view);
        view.Margin = Margin_;
        _views[app.Id] = view;
        _drawn[app.Id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (view.CoreWebView2 is { } ready) ready.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal; // Started ahead.
            else await Begin(view, login);
            if (App != app) { Discard(view); return; } // Left before it started.
            await SetUp(view, app);
            Follow(view, app, view.CoreWebView2);
            view.CoreWebView2.Navigate(url ?? was ?? app.Home);
            if (!InTrouble) _ = Time(view, app, clock, url is null || url == app.Home);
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

    /// <summary>Notes how long a service took to open, and why its titles did not come up.</summary>
    private async Task Time(WebView2 view, WebApp app, Stopwatch clock, bool home)
    {
        string Now() => (clock.ElapsedMilliseconds / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s";
        var look = $$"""
            (() => {
              const t = window.__vibecastTv;
              if (location.protocol === 'chrome-error:' || location.hostname === 'chromewebdata') return 'error';
              if (location.hostname !== '{{new Uri(app.Home).Host}}') return 'elsewhere';
              if (!t) return document.readyState === 'loading' ? 'waits' : 'missing';
              return t.open && JSON.parse(t.describe()).rows.some(r => !r.endsWith(':0')) ? 'ready' : t.open ? 'empty' : 'closed';
            })()
            """;
        try
        {
            if (_drawn.TryGetValue(app.Id, out var drawn)) await Task.WhenAny(drawn.Task, Task.Delay(20000));
            if (App == app && InTrouble) { WebLog.Say(app.Name, $"NO PAGE after {Now()}, so VibeCast's own screen says why"); return; }
            if (App != app || _views.GetValueOrDefault(app.Id) != view) { WebLog.Say(app.Name, $"left after {Now()}"); return; }
            var page = drawn?.Task.IsCompleted == true ? $"page after {Now()}" : $"NO PAGE after {Now()}";
            for (var state = ""; ; await Task.Delay(250))
            {
                if (App != app || _views.GetValueOrDefault(app.Id) != view) { WebLog.Say(app.Name, $"{page}, left after {Now()} ({state})"); return; }
                if (InTrouble) { WebLog.Say(app.Name, $"{page}, broken after {Now()}"); return; }
                state = (await view.CoreWebView2.ExecuteScriptAsync(look)).Trim('"');
                if (state == "error") { WebLog.Say(app.Name, $"NO PAGE after {Now()}, but the browser's error page"); return; }
                if (state == "missing")
                {
                    // Run once more, only to hear why it stopped.
                    var again = await view.CoreWebView2.ExecuteScriptWithResultAsync(AppScripts.Of(app.Id, Read));
                    WebLog.Say(app.Name, $"{page}, OUR SCREEN IS MISSING: {(again.Succeeded ? "it came only the second time" : $"{again.Exception.Message}, line {again.Exception.LineNumber + 1}")}");
                    return;
                }
                if (state == "ready") { WebLog.Say(app.Name, $"{page}, titles after {Now()}"); return; }
                if (state == "elsewhere" || (state == "closed" && !home)) { WebLog.Say(app.Name, $"{page}, {(state == "closed" ? "opened at a title" : "at another site, such as a sign-in")}"); return; }
                if (clock.ElapsedMilliseconds > 30000) { WebLog.Say(app.Name, $"{page}, {(state == "empty" ? "NO TITLES" : "THE SITE'S OWN PAGE, perhaps with a question")} after {Now()}"); return; }
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException or NotImplementedException or InvalidCastException) { WebLog.Say(app.Name, $"closed after {Now()}: {e.GetType().Name}"); }
    }

    private async Task SetUp(WebView2 view, WebApp app)
    {
        var core = view.CoreWebView2;
        var s = core.Settings;
        s.AreBrowserAcceleratorKeysEnabled = false; // No Ctrl+P and the like. F5 is the window's.
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsSwipeNavigationEnabled = false;
#if !DEBUG
        s.AreDevToolsEnabled = false;
#endif
#if DEBUG
        core.IsMuted = Dev.Size is not null && !OwnVolume.WithWeb; // Scripted checks stay silent.
#endif
        if (_hushed is not null) Mute(view, true);
        Zoom(view);
        // Text from the on-screen keyboard must arrive while that keyboard, not the page, has the focus.
        await core.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled", """{"enabled":true}""");
#if DEBUG
        // For checks: a script of one's own before all others, such as one that answers for the service.
        if (System.Environment.GetEnvironmentVariable("VIBECAST_EARLY") is { Length: > 0 } early) await core.AddScriptToExecuteOnDocumentCreatedAsync(File.ReadAllText(early));
#endif
        if (OnlyFilm) await core.AddScriptToExecuteOnDocumentCreatedAsync(AppScripts.OnlyFilm);
        await AddSubtitles(core, app.Id);
        ReadPassing(core, app);
        if (HasFilters?.Invoke(app) == true) await AddFilter(view, core);
        _themed[app.Id] = await core.AddScriptToExecuteOnDocumentCreatedAsync(ThemeScript);
        // With one sign-in for several people, the service is told apart who of its own profiles each of them is. See vibecastWatcher in common.js.
        if (Viewer() is { } who && who.Browser(app.Id) is null)
            await core.AddScriptToExecuteOnDocumentCreatedAsync($"window.__vibecastWatcher = {JsonSerializer.Serialize(new { id = who.Id, name = who.Name })};");
        await core.AddScriptToExecuteOnDocumentCreatedAsync(AppScripts.Of(app.Id, Read));
        if (app.Id == "youtube")
        {
            core.AddWebResourceRequestedFilter(PreviewSite + "*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) => e.Response = core.Environment.CreateWebResourceResponse(
                new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Preview)), 200, "OK", "Content-Type: text/html; charset=utf-8");
        }
        await core.AddScriptToExecuteOnDocumentCreatedAsync(Script);
        core.WebMessageReceived += (_, e) => OnMessage(view, e.WebMessageAsJson, app.Id, e.Source);
        core.NavigationStarting += (_, _) => _own.Remove(app.Id);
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
            else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive) Dispatcher.BeginInvoke(() => Unresponsive(view, app));
            else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
            {
                var often = EndsTooOften(app.Id);
                WebLog.Say(app.Name, $"the page's process ended ({e.Reason}), {(often ? "again and again" : "so it is loaded again")}");
                Dispatcher.BeginInvoke(() => { if (often && View == view) Fails(view, app, $"page process ended ({e.Reason})", _trips.GetValueOrDefault(app.Id)?.To, _ => PageTrouble.Crashed); else core.Reload(); });
            }
        };
    }

    /// <summary>The script with the look of subtitles in each open service, as the browser knows it.</summary>
    private readonly Dictionary<string, string> _subtitled = [];
    private SubtitleStyle _subtitles = new();
    /// <summary>How subtitles look, now and on later pages.</summary>
    public SubtitleStyle Subtitles { get => _subtitles; set { if (_subtitles != value) { _subtitles = value; Restyle(); } } }

    private string Look(string id) => $"window.__vibecastSubtitles?.({JsonSerializer.Serialize(_subtitles.Css(id))}, {JsonSerializer.Serialize(_subtitles.Apps ? _subtitles.Size : null)}, {JsonSerializer.Serialize(SubtitleStyle.Words(id))});";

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

    // ---- A filter over the video, see filter.js ----

    private static readonly string WhichScript = Read("which.js"), FilterScript = WhichScript + "\n" + Read("filter.js");
    /// <summary>The script in each page that has one, as its browser knows it. While none of the app's videos has a filter there is none, and nothing of this runs.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<WebView2, string> _filtered = [];
    private int _filterTurn;
    private bool _filtering;
    /// <summary>Whether any video of an app may have a filter, and which one a video has. Null for none.</summary>
    internal Func<WebApp, bool>? HasFilters;
    internal Func<Watched, (VideoFilter Filter, IReadOnlyDictionary<string, double> Values)?>? FilterOf;

    /// <summary>Whether the app's videos can have one. The others protect theirs, so that no program may read their pictures.</summary>
    internal static bool CanFilter(WebApp app) => VideoFilters.Online.Contains(app.Id);
    /// <summary>Why the video in front has no filter although one is chosen: "protected", or that the browser can't. Null when nothing is wrong.</summary>
    internal string? FilterProblem => App is { } a && _filterProblem.TryGetValue(a.Id, out var why) ? why : null;
    private readonly Dictionary<string, string> _filterProblem = [];
    /// <summary>The filter could not say what to draw. The video is seen without it already.</summary>
    internal event Action<VideoFilter, Exception>? FilterFailed;

    /// <summary>Which video the page in front plays, as far as it says. Asks only the page, never the service. Null when it doesn't answer.</summary>
    internal async Task<Watched?> WatchedNow()
    {
        if (App is not { } app || Core is not { } core) return null;
        try
        {
            var said = JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync($"{WhichScript}\nwindow.__vibecastWhich()"));
            return App == app && said.ValueKind == JsonValueKind.Object ? WatchedOf(app, said) : null;
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return null; }
    }

    private static Watched WatchedOf(WebApp app, JsonElement o)
    {
        return VibeCast.Watched.FromPage(app.Id, Text("video"), Text("series"));
        string? Text(string name) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }

    /// <summary>The filters were changed. Each page asks again for the one of its video. At once, also while a video is paused.</summary>
    internal async void UseFilters()
    {
        _filterTurn++;
        _filterProblem.Clear();
        if (_filtering) return; // Goes on with this one.
        _filtering = true;
        try
        {
            while (true)
            {
                var now = _filterTurn;
                foreach (var (app, view) in WebApp.All.Where(a => CanFilter(a) && _views.ContainsKey(a.Id)).Select(a => (a, _views[a.Id])).Concat(_small is { } s && CanFilter(s.App) ? [(s.App, s.View)] : []).DistinctBy(v => v.Item2).ToList())
                    try
                    {
                        if (view.CoreWebView2 is not { } core) continue;
                        if (HasFilters?.Invoke(app) == true)
                        {
                            if (!_filtered.TryGetValue(view, out _)) await AddFilter(view, core);
                            await core.ExecuteScriptAsync($"{FilterScript}\nwindow.__vibecastFilter?.again();");
                        }
                        else if (_filtered.TryGetValue(view, out var script))
                        {
                            _filtered.Remove(view);
                            core.RemoveScriptToExecuteOnDocumentCreated(script);
                            await core.ExecuteScriptAsync("window.__vibecastFilter?.off();");
                        }
                    }
                    catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
                if (_filterTurn == now) break; // Else it was changed again meanwhile.
            }
        }
        finally { _filtering = false; }
    }

    private async Task AddFilter(WebView2 view, CoreWebView2 core) => _filtered.AddOrUpdate(view, await core.AddScriptToExecuteOnDocumentCreatedAsync(FilterScript));

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>A page says how large its video is, and gets the steps for that. Or it says that it can't be done.</summary>
    private async void OnFilter(WebView2 view, WebApp app, JsonElement said)
    {
        if (said.TryGetProperty("failed", out var failed) && failed.ValueKind == JsonValueKind.String)
        {
            var why = failed.GetString()!;
            _filterProblem[app.Id] = why;
            WebLog.Say(app.Name, $"no filter: {string.Concat(why.Take(200).Select(c => char.IsControl(c) ? ' ' : c))}");
            return;
        }
        if (said.TryGetProperty("works", out _)) { _filterProblem.Remove(app.Id); return; }
        if (Numbers("size", 2) is not [var w, var h] || Numbers("video", 2) is not [var vw, var vh] || Numbers("from", 4) is not { } from || Numbers("to", 4) is not { } to
            || w < 1 || h < 1 || vw < 1 || vh < 1 || from[2] < 1 || from[3] < 1 || to[2] < 1 || to[3] < 1 || !said.TryGetProperty("turn", out var t) || !t.TryGetInt32(out var turn)) return;
        if (FilterOf?.Invoke(said.TryGetProperty("of", out var of) ? WatchedOf(app, of) : new(app.Id, null, null)) is not { } now) { _filterProblem.Remove(app.Id); await Rest(); return; }
        string script;
        try
        {
            // The browser gives every video in ordinary colours, and takes them back like that.
            var frame = new FilterFrame
            {
                SourceWidth = (int)vw, SourceHeight = (int)vh, SourceX = from[0], SourceY = from[1], SourceW = from[2], SourceH = from[3], TargetWidth = (int)w, TargetHeight = (int)h, X = to[0], Y = to[1], W = to[2], H = to[3],
                From = FrameColour.Sdr, To = FrameColour.Sdr, WhiteNits = 203, PeakNits = 203,
                TooSlow = said.TryGetProperty("slow", out var s) && s.TryGetInt32(out var often) ? Math.Clamp(often, 0, 10) : 0,
            };
            if (now.Filter.ForWeb(frame, now.Values) is not { } web) { _filterProblem[app.Id] = "films only"; await Rest(); return; }
            script = $"window.__vibecastFilter?.use({JsonSerializer.Serialize(new { turn, size = new[] { (int)w, (int)h }, shaders = web.Shaders, layers = web.Layers, turns = web.Turns, timeAt = web.TimeAt, numberAt = web.NumberAt }, Web)});";
        }
        catch (Exception e) when (e is not (InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException))
        {
            FilterFailed?.Invoke(now.Filter, e);
            await Rest();
            return;
        }
        await Tell(script);

        Task Rest() => Tell("window.__vibecastFilter?.rest();");
        async Task Tell(string what)
        {
            try { if (view.CoreWebView2 is { } core) await core.ExecuteScriptAsync(what); }
            catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
        }

        float[]? Numbers(string name, int count) => said.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array && a.GetArrayLength() == count
            && a.EnumerateArray().All(n => n.ValueKind == JsonValueKind.Number && n.GetDouble() is >= 0 and <= 16384) ? [.. a.EnumerateArray().Select(n => (float)n.GetDouble())] : null;
    }

    private readonly Dictionary<string, string> _themed = [];
    private string _titleTheme = VibeCast.Core.TitleTheme.Default;
    /// <summary>How the page of a series or film looks, now and on later pages. See looks.js.</summary>
    public string TitleTheme { get => _titleTheme; set { if (_titleTheme != value) { _titleTheme = value; Retheme(); } } }

    private string? _ratings;
    /// <summary>The apps that can show ratings do, by the id of a <see cref="RatingSource"/>. Null for none, also when nobody is signed in to Plex.</summary>
    internal string? Ratings { get => _ratings; set { if (_ratings != value) { _ratings = value; Retheme(); } } }
    /// <summary>Finds the ratings of a title. Null when that is not possible at the moment.</summary>
    internal Func<RatedTitle, CancellationToken, Task<IReadOnlyList<Score>?>>? RatingsOf { get; init; }

    private CancellationTokenSource _rating = new();
    /// <summary>A page asks for the ratings of what is in sight, and gets each as soon as it is known. What it asked for before and has not begun yet no longer matters.</summary>
    private void Rate(WebView2 view, JsonElement asked)
    {
        _rating.Cancel();
        var ct = (_rating = new()).Token;
        if (_ratings is null || RatingsOf is not { } of || !asked.TryGetProperty("list", out var list) || list.ValueKind != JsonValueKind.Array) return;
        foreach (var t in list.EnumerateArray().Take(24))
        {
            if (t.ValueKind != JsonValueKind.Object || Text("id") is not { Length: > 0 and < 40 } id || Text("title") is not { Length: > 0 and < 200 } title) continue;
            One(id, new RatedTitle(title, t.TryGetProperty("series", out var s) && s.ValueKind == JsonValueKind.True, Number("year"), Number("minutes"), Number("seasons"), Number("episodes")));
            string? Text(string name) => t.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            int Number(string name) => t.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && n is > 0 and < 10000 ? n : 0;
        }

        async void One(string id, RatedTitle title)
        {
            try
            {
                if (await of(title, ct) is { } scores && view.CoreWebView2 is { } core)
                    await core.ExecuteScriptAsync($"window.__vibecastTv?.rated?.({JsonSerializer.Serialize(id)}, {JsonSerializer.Serialize(scores.Select(s => new[] { RatingIcon.NameOf(s), s.Value, RatingIcon.Of(s).Id, RatingSource.IdOf(s) }))})");
            }
            catch (Exception e) when (e is OperationCanceledException or InvalidOperationException or System.Runtime.InteropServices.COMException) { }
        }
    }

    private readonly HashSet<string> _own = [];
    /// <summary>VibeCast's own page lies over the website in front, so nothing of a sign-in or an account shows.</summary>
    internal bool ShowsOwn => App is { } a && _own.Contains(a.Id);

    private bool _inParty;
    /// <summary>The person here is in a party, so the pages ask before they open a film.</summary>
    internal bool InParty { get => _inParty; set { if (_inParty != value) { _inParty = value; Retheme(); } } }

    /// <summary>What was chosen for the film that a page asked about. It opens as after a press on the page, for only then may it fill the screen.</summary>
    internal void Answer(int turn, bool play) => _ = Call("Runtime.evaluate", new { expression = $"window.__vibecastAnswer?.({turn}, {(play ? "true" : "false")})", userGesture = true });

    private bool _surround;
    /// <summary>The sound output can play 5.1, so YouTube may choose it. A page that is open already goes by it from its next video on.</summary>
    internal bool Surround { get => _surround; set { if (_surround != value) { _surround = value; Retheme(); } } }
    /// <summary>Sets Windows to surround for the sound of a page, or back. Done when the sound can start.</summary>
    internal Func<bool, Task>? Speakers { get; init; }
    /// <summary>A film is about to open, and the sound output may be another one by now.</summary>
    internal Action? Listens { get; init; }
    /// <summary>What Windows sends to the sound output, for the log.</summary>
    internal Func<string>? Output { get; init; }

    /// <summary>A video is heard now, or should be.</summary>
    internal Action? Sounds { get; init; }

    /// <summary>One line in web.log for each YouTube video: which sound it has, and why it is not 5.1.</summary>
    private void Heard(JsonElement said)
    {
        string Word(string name) => said.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 and < 60 } s && s.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-') ? s : "";
        string Or(string name, string none) => Word(name) is { Length: > 0 } word ? word : none;
        var six = said.TryGetProperty("six", out var x) && x.ValueKind == JsonValueKind.True;
        var line = $"sound {Or("heard", "unknown")} ({Or("itag", "?")}), {(six ? "5.1" : "stereo")}{(six ? "" : ", because " + VibeCast.Core.SurroundReason.Tell(Word("why")))}; "
            + $"the video has 5.1 in: {Or("has", "nothing")}; this browser decodes: {Or("can", "no Dolby")}; YouTube's Dolby: {Or("offered", "unknown")}; 5.1 allowed: {(_surround ? "yes" : "no")}";
        Sounds?.Invoke();
        var output = Output;
        _ = Task.Run(() => WebLog.Say("YouTube", $"{line}; Windows sends {output?.Invoke() ?? "?"}"));
    }

    /// <summary>A page wants to play 5.1, and holds the sound back until it hears that it can. Or it doesn't need it any more.</summary>
    private async void Speak(WebView2 view, bool on, int turn)
    {
        var clock = Stopwatch.StartNew();
        if ((View == view || _small?.View == view) && Speakers is { } speakers) await speakers(on);
        if (!on || turn == 0) return;
        WebLog.Say("YouTube", $"sound in 5.1, speakers after {clock.ElapsedMilliseconds} ms");
        try { if (view.CoreWebView2 is { } core) await core.ExecuteScriptAsync($"window.__vibecastSpeakers?.({turn})"); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
    }

    /// <summary>The menus have another look, and what the pages show of their own goes along with it.</summary>
    private void Relook()
    {
        Retheme();
        foreach (var view in _views.Values.ToList()) RunIn(view, $"window.__vibecastLook = {LookFor(Theming.Now)}; window.dispatchEvent(new Event('vibecastlook'))");
    }

    /// <summary>The look of the menus for a page: its colours, and how round the corners are.</summary>
    internal static string LookFor(MenuLook l)
    {
        static string C(System.Windows.Media.Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";
        return JsonSerializer.Serialize(new
        {
            accent = C(l.Accent), lit = C(l.LitHigh), low = C(l.LitLow), on = C(l.OnAccent), halo = C(l.Halo),
            round = l.Edge switch { LookEdge.Pixel => 0, LookEdge.Cut => 0.15, _ => l.Soft },
        });
    }

    private string ThemeScript => $"window.__vibecastLook = {LookFor(Theming.Now)}; window.__vibecastVolume = {JsonSerializer.Serialize(_volume)}; window.__vibecastInParty = {(_inParty ? "true" : "false")}; window.__vibecastSurround = {(_surround ? "true" : "false")}; window.__vibecastTitleTheme = {JsonSerializer.Serialize(VibeCast.Core.TitleTheme.Of(_titleTheme).Id)}; window.__vibecastRatings = {JsonSerializer.Serialize(_ratings)}; window.__vibecastTv?.rethemed?.(); window.__vibecastTv?.ratings?.();";

    private async void Retheme()
    {
        var (theme, party, ratings, surround, look) = (_titleTheme, _inParty, _ratings, _surround, Theming.Now);
        foreach (var (id, view) in _views.ToList())
            try
            {
                if (view.CoreWebView2 is not { } core || !_themed.Remove(id, out var old)) continue;
                core.RemoveScriptToExecuteOnDocumentCreated(old);
                _themed[id] = await core.AddScriptToExecuteOnDocumentCreatedAsync(ThemeScript);
                await core.ExecuteScriptAsync(ThemeScript);
            }
            catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
        if (_titleTheme != theme || _inParty != party || _ratings != ratings || _surround != surround || look != Theming.Now) Retheme(); // Changed again meanwhile.
    }

    private void Listen(WebView2 view, CoreWebView2Frame frame)
    {
        frame.WebMessageReceived += (_, e) => OnMessage(view, e.WebMessageAsJson);
        frame.FrameCreated += (_, e) => Listen(view, e.Frame);
    }

    private void Crashed(WebView2 view)
    {
        if (_small?.View == view) { EndSmall(); return; }
        if (_views.FirstOrDefault(p => p.Value == view).Key is not { } id) return;
        var (app, url) = (View == view ? App : null, _trips.GetValueOrDefault(id)?.To);
        Remove(id);
        if (app is not null) Fails(null, app, "browser ended", url, _ => PageTrouble.Crashed);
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
        _subtitled.Remove(id);
        _themed.Remove(id);
        _pictures.Remove(id);
        _trips.Remove(id);
        _worked.Remove(id);
        if (!_views.Remove(id, out var v)) return;
        Children.Remove(v);
        v.Dispose();
    }

    // ---- Apps nobody has looked at for long ----

    /// <summary>When each was left, and where those were that were closed since. They open there again.</summary>
    private readonly Dictionary<string, long> _left = [];
    private readonly Dictionary<string, string> _at = [];

    /// <summary>Closes the pages of apps that were left long ago. Each is some hundred megabytes, also while it sleeps. How long that is depends on the memory of the PC.</summary>
    public void Tidy() => Close(Lean.Now.Old(Resting().Select(id => (id, TimeSpan.FromMilliseconds(System.Environment.TickCount64 - _left[id])))));

    /// <summary>Closes all but the app that is on the screen or in the corner, and the browser that was started ahead.</summary>
    public void Rest()
    {
        Close([.. Resting()]);
        DropSpare();
    }

    private IEnumerable<string> Resting() => _views.Where(v => v.Key != App?.Id && v.Value != _small?.View && v.Value.CoreWebView2 is not null && v.Value.Visibility != Visibility.Visible && _left.ContainsKey(v.Key)).Select(v => v.Key);

    private async void Close(List<string> old)
    {
        foreach (var id in old)
            try
            {
                if (_views.GetValueOrDefault(id)?.CoreWebView2 is not { } core) continue;
                var at = core.Source;
                await Forget(id);
                if (App?.Id == id || _views.ContainsKey(id)) continue; // Opened again meanwhile.
                if (!_elsewhere.Contains(id) && at.StartsWith("https:", StringComparison.Ordinal)) _at[id] = at;
                WebLog.Say(WebApp.All.First(a => a.Id == id).Name, "closed, because it was not used for a while");
            }
            catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
    }

    private void Zoom(WebView2 view)
    {
        if (view.CoreWebView2 is not null && ActualHeight > 1) view.ZoomFactor = Math.Clamp(ActualHeight / PageHeight, 0.5, 4);
    }

    [System.Runtime.InteropServices.DllImport("user32")] private static extern int SetWindowRgn(nint window, nint region, bool redraw);
    [System.Runtime.InteropServices.DllImport("gdi32")] private static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int w, int h);
    [System.Runtime.InteropServices.DllImport("gdi32")] private static extern int CombineRgn(nint into, nint a, nint b, int how);
    [System.Runtime.InteropServices.DllImport("gdi32")] private static extern bool DeleteObject(nint o);
    [System.Runtime.InteropServices.DllImport("gdi32")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [System.Runtime.InteropServices.DllImport("user32")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int cx, int cy, uint how);

    /// <summary>The window of the service on screen, 0 when there is none.</summary>
    internal nint PageWindow => View is { IsVisible: true } v && !_aside ? v.Handle : 0;

    /// <summary>It is about to be left, and stands still and silent until then.</summary>
    internal async void Still()
    {
        try { if (Core is { } core) await core.ExecuteScriptAsync("document.querySelectorAll('video,audio').forEach(v => v.pause())"); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { }
    }

    /// <summary>Hides the service on screen. It stops using the processor and keeps its place.</summary>
    public void Leave()
    {
        if (SmallInPage) { Detach(); return; }
        var (view, app) = (View, App);
        if (view is not null && !_aside && HasDrawn(app!))
        {
            EndDirect();
            App = null;
            Away = true;
            Rest(view, app!.Id);
            return;
        }
        Suspend();
        if (app is null) return; // Already left. The last one may still be posing for its picture.
        App = null;
        _aside = false;
        Shown = false;
    }

    /// <summary>Takes the picture that fades in when the service is opened again, out of sight, and then puts the page to sleep.</summary>
    private async void Rest(WebView2 view, string id)
    {
        _pictures.Remove(id);
        var stuck = false;
        try
        {
            if (view.CoreWebView2 is { } core)
            {
                var said = core.ExecuteScriptAsync(Stop);
                stuck = !await InTime(said);
                if (!stuck && said.Result == "true" && App?.Id != id) _elsewhere.Add(id);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return; }
        var size = RenderSize;
        if (App is null && !stuck && await Capture(view) is { } packed && App is null && size == RenderSize) _pictures[id] = (packed, size);
        if (App is null) Shown = false;
        if (App?.Id != id) Retire(view, id, stuck);
    }

    /// <summary>A page that is stuck answers nothing. One that works does so in a moment, also while it is busy.</summary>
    private static async Task<bool> InTime(Task answer)
    {
        if (await Task.WhenAny(answer, Task.Delay(5000)) != answer) return false;
        await answer;
        return true;
    }

    private static async Task<bool> Answers(WebView2 view)
    {
        try { return view.CoreWebView2 is not { } core || await InTime(core.ExecuteScriptAsync("1")); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return true; } // It was closed, which has its own way.
    }

    /// <summary>Opens the service on screen in a new page, because its page is stuck.</summary>
    private async void Anew(WebView2 view, WebApp app)
    {
        if (App != app || View != view) return; // Left again, or closed.
        WebLog.Say(app.Name, "the page was stuck, so it is opened anew");
        await EndStuck(view);
        if (App != app || _views.ContainsKey(app.Id)) return; // Left meanwhile, or opened again already.
        App = null;
        Open(app);
    }

    /// <summary>Closes a page that is stuck, and ends its process. Otherwise the next page of the same service would be put into it, and be stuck too.</summary>
    private async Task EndStuck(WebView2 view)
    {
        var ids = new List<int>();
        try
        {
            if (view.CoreWebView2 is { } core)
            {
                var frame = core.FrameId;
                var all = core.Environment.GetProcessExtendedInfosAsync();
                if (await Task.WhenAny(all, Task.Delay(2000)) == all)
                    ids.AddRange((await all).Where(p => p.ProcessInfo.Kind == CoreWebView2ProcessKind.Renderer && p.AssociatedFrameInfos.Any(f => f.FrameId == frame)).Select(p => p.ProcessInfo.ProcessId));
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException or NotImplementedException) { Debug.WriteLine(e); }
        Discard(view);
        await Task.Run(() =>
        {
            foreach (var id in ids)
                try { using var p = Process.GetProcessById(id); p.Kill(); p.WaitForExit(2000); }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // It ended by itself.
        });
    }

    /// <summary>Loads the page again.</summary>
    public async void Reload()
    {
        if (InTrouble) { Try(true); return; }
        if (App is not { } app || View is not { CoreWebView2: not null } view) return;
        if (!await Answers(view)) Anew(view, app);
        else if (App == app && View == view) { Run("window.__vibecastTv?.forget?.()"); Core?.Reload(); }
    }

    /// <summary>
    /// Puts a page to sleep. If it played a protected 4K film, its player lives on while the page sleeps and keeps every
    /// later film, in any service, from starting, so then the page is closed and the player ended. It reopens at its home.
    /// </summary>
    /// <param name="stuck">It answers nothing, so it is closed in any case.</param>
    private async void Retire(WebView2 view, string id, bool stuck = false)
    {
        _left[id] = System.Environment.TickCount64;
        try
        {
            var since = DateTime.Now;
            if (stuck) view.Visibility = Visibility.Collapsed;
            else Suspend(view);
            var players = await Task.Run(() => ProtectedPlayers.Before(since));
            if ((players.Count == 0 && !stuck) || App?.Id == id || _views.GetValueOrDefault(id) != view) return;
            if (stuck) await EndStuck(view);
            else Remove(id);
            if (players.Count == 0) return;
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
        if (View is { } v) Mute(v, on);
    }
    /// <summary>For the end, before the browser gets the volume back that it had before VibeCast. See <see cref="OwnVolume.Stop"/>.</summary>
    internal void SilenceAll()
    {
        foreach (var v in _views.Values) Mute(v, true);
        if (_small is { } s) Mute(s.View, true);
    }
    private object? _hushed;
    /// <summary>What is in front is not heard until the same one ends that, with null for <paramref name="by"/>.</summary>
    internal void Hush(object? by, object? was = null)
    {
        if (by is null && _hushed != was) return; // Somebody else needs it quiet by now.
        _hushed = by;
        foreach (var v in by is null ? _views.Values : View is { } here ? [here] : Enumerable.Empty<WebView2>()) Mute(v, by is not null);
    }
    private static void Mute(WebView2 view, bool on)
    {
#if DEBUG
        on |= Dev.Size is not null;
#endif
        try { if (view.CoreWebView2 is { } c) c.IsMuted = on; }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
    }

    private void EndDirect()
    {
        if (_direct && App is { } app) _elsewhere.Add(app.Id);
        _direct = false;
    }

    private void Suspend()
    {
        if (LeaveTrouble()) return;
        if (SmallInPage) { Detach(); return; }
        if (View is not { } v) return;
        EndDirect();
        // A page that has not drawn yet cannot be put to sleep, so one left while loading is closed.
        if (_aside && !HasDrawn(App!) && v.CoreWebView2 is not null) Discard(v);
        else Retire(v, App!.Id);
    }

    private async void Suspend(WebView2 view)
    {
        try
        {
            if (view.CoreWebView2 is not { } core) { view.Visibility = Visibility.Collapsed; return; }
            var paused = core.ExecuteScriptAsync(Stop);
            view.Visibility = Visibility.Collapsed;
            var stuck = !await InTime(paused);
            if (view.Visibility == Visibility.Visible) return; // Already back.
            if (stuck) { await EndStuck(view); return; } // It opens anew the next time.
            if (paused.Result == "true" && _views.FirstOrDefault(v => v.Value == view).Key is { } id && App?.Id != id) _elsewhere.Add(id);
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
        if (_waiting || _aside || InTrouble) return;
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

    private bool _fixed;
    /// <summary>Somebody else decides when the film here pauses and where it goes, so its page lets nobody do that. To be said again and again: a page forgets it after a while.</summary>
    internal bool Fixed { set { if (value || _fixed) Run($"window.__vibecast?.fixed({(value ? "true" : "false")})"); _fixed = value; } }

    private bool _kept;
    /// <summary>The film here can't be left with Back, because the host has locked the party. To be said again and again too.</summary>
    internal bool Kept { set { if (value || _kept) Run($"window.__vibecast?.kept?.({(value ? "true" : "false")})"); _kept = value; } }

    public void SetPaused(bool paused) => Run(paused ? "window.__vibecast?.hold()" : "window.__vibecast?.release()");

    /// <param name="source">The address of the page itself. Null for a frame in it.</param>
    private void OnMessage(WebView2 view, string json, string? app = null, string? source = null)
    {
        using var doc = JsonDocument.Parse(json);
        // Any page could send a message, so accept only these words.
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("vibecast", out var kind) || kind.ValueKind != JsonValueKind.String) return;
        // What was watched there, for suggestions. Only from the service's own page, for its own history.
        if (kind.GetString() is "place" or "places" or "seen" && WebApp.All.FirstOrDefault(a => a.Id == app) is { } service && source?.StartsWith(new Uri(service.Home).GetLeftPart(UriPartial.Authority) + "/", StringComparison.Ordinal) == true)
            History?.Take(service.Id, doc.RootElement, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        if (kind.GetString() is "seen") return;
        if (kind.GetString() is "seenat" or "seenkeep")
        {
            if (WebApp.All.FirstOrDefault(a => a.Id == app) is { } read && source?.StartsWith(new Uri(read.Home).GetLeftPart(UriPartial.Authority) + "/", StringComparison.Ordinal) == true
                && History?.Place(read.Id, doc.RootElement, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) is { } place)
                RunIn(view, $"window.__vibecastSeenAt?.({JsonSerializer.Serialize(place, JsonSerializerOptions.Web)})");
            return;
        }
        if (kind.GetString() is "place" or "places")
        {
            // Also from a page that was just left: pausing its film is what makes it say where that was.
            if (app is not null && source?.StartsWith($"https://www.{app}.com/", StringComparison.Ordinal) == true) _shelf.Take(app, doc.RootElement, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            return;
        }
        if (kind.GetString() is "trouble" or "note")
        {
            if (WebApp.All.FirstOrDefault(a => a.Id == app) is { } from && source?.StartsWith(new Uri(from.Home).GetLeftPart(UriPartial.Authority) + "/", StringComparison.Ordinal) == true
                && doc.RootElement.TryGetProperty("what", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() is { Length: > 0 and <= 300 } trouble)
                WebLog.Say(from.Name, (kind.GetString() == "trouble" ? "trouble: " : "") + string.Concat(trouble.Select(c => char.IsControl(c) ? ' ' : c)));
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
            if (source is not null && WebApp.All.FirstOrDefault(a => a.Id == app) is { } laid) Came(view, laid, true);
            return;
        }
        if (kind.GetString() == "surround")
        {
            if (app != "youtube" || source?.StartsWith("https://www.youtube.com/", StringComparison.Ordinal) != true) return;
            if (doc.RootElement.TryGetProperty("look", out _)) Listens?.Invoke();
            else if (doc.RootElement.TryGetProperty("heard", out _)) Heard(doc.RootElement);
            else if (doc.RootElement.TryGetProperty("on", out var wants))
                Speak(view, wants.ValueKind == JsonValueKind.True, doc.RootElement.TryGetProperty("turn", out var asks) && asks.TryGetInt32(out var number) ? number : 0);
            return;
        }
        if (kind.GetString() == "filter")
        {
            if (WebApp.All.FirstOrDefault(a => a.Id == app) is { } shows && source?.StartsWith(new Uri(shows.Home).GetLeftPart(UriPartial.Authority) + "/", StringComparison.Ordinal) == true) OnFilter(view, shows, doc.RootElement);
            return;
        }
        if (View != view) return;
        if (kind.GetString() == "cast")
        {
            if (app == "youtube" && source?.StartsWith("https://www.youtube.com/", StringComparison.Ordinal) == true) CastMoved?.Invoke();
            return;
        }
        if (kind.GetString() == "small") { OnSmall(doc.RootElement); return; }
        if (kind.GetString() == "front")
        {
            if (app is null || source is null || !doc.RootElement.TryGetProperty("shapes", out var shapes) || shapes.ValueKind != JsonValueKind.Array) return;
            bool Is(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
            _front = (app, Is("on"), Is("all"), [.. shapes.EnumerateArray().Take(5 * PartySeats.Most).Select(n => n.ValueKind == JsonValueKind.Number ? n.GetDouble() : double.NaN)]);
            Fronts?.Invoke();
            return;
        }
        if (kind.GetString() == "own")
        {
            if (app is null || source is null) return;
            if (doc.RootElement.TryGetProperty("on", out var o) && o.ValueKind == JsonValueKind.True) _own.Add(app); else _own.Remove(app);
            return;
        }
        if (kind.GetString() == "refused")
        {
            if (app is not null && source is not null && Read(app, doc.RootElement).Key is { } film)
                Refused?.Invoke(app, film, doc.RootElement.TryGetProperty("why", out var y) && y.ValueKind == JsonValueKind.String ? y.GetString()! : "");
            return;
        }
        if (kind.GetString() == "chosen")
        {
            if (app is not null && source is not null && Read(app, doc.RootElement) is { Key: not null } chosen) Chosen?.Invoke(chosen);
            return;
        }
        switch (kind.GetString())
        {
            case "rate":
                if (app == "netflix" && source?.StartsWith("https://www.netflix.com/", StringComparison.Ordinal) == true) Rate(view, doc.RootElement);
                break;
            case "empty":
                if (WebApp.All.FirstOrDefault(a => a.Id == app) is { } lost && source?.StartsWith(new Uri(lost.Home).GetLeftPart(UriPartial.Authority) + "/", StringComparison.Ordinal) == true) Empty(view, lost);
                break;
            case "keyboard":
                if (InTrouble) break; // It is still out of sight.
                var label = doc.RootElement.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString()! : "";
                var what = doc.RootElement.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString()! : "";
                KeyboardWanted?.Invoke(label.Length > 60 ? label[..60] : label, what);
                break;
            case "email":
                if (doc.RootElement.TryGetProperty("label", out var m) && m.ValueKind == JsonValueKind.String && m.GetString() is { Length: > 4 and < 200 } email) EmailUsed?.Invoke(email);
                break;
            case "back": GoBack(); break;
            case "barred": Barred?.Invoke(); break;
            case "pauses": PausedHeld?.Invoke(); break;
            case "kept": Stays?.Invoke(); break;
            case "stay": EndDirect(); break; // From a title that was opened directly to a page of VibeCast's screen, which finds its own way back.
            case "start": EndDirect(); BackAtStart?.Invoke(); break; // The screen has nothing left to go back to.
            case "menu": MenuWanted?.Invoke(); break;
            case "title":
                var m2 = doc.RootElement;
                if (m2.TryGetProperty("title", out var called) && called.ValueKind == JsonValueKind.String && Part("x") is { } tx && Part("y") is { } ty)
                    TitleMenuWanted?.Invoke(new(TitleMenus.Called(called.GetString()!), m2.TryGetProperty("begun", out var b) && b.ValueKind == JsonValueKind.True,
                        m2.TryGetProperty("page", out var pg) && pg.ValueKind == JsonValueKind.String && pg.GetString() == "film", new(tx, ty)) { What = app is null ? null : Read(app, m2) });
                double? Part(string name) => m2.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? Math.Clamp(d, 0, 1) : null;
                break;
            case "ask":
                if (app is not null && doc.RootElement is var q2 && q2.TryGetProperty("turn", out var tn) && tn.ValueKind == JsonValueKind.Number && tn.TryGetInt32(out var turn))
                    Asked?.Invoke(Read(app, q2), new(In("x"), In("y")), turn);
                double In(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? Math.Clamp(d, 0, 1) : 0.4;
                break;
            case "subtitles":
                if (doc.RootElement.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.String && SubtitleStyle.Sizes.Any(c => c.Id == size.GetString())) SubtitleSizeWanted?.Invoke(size.GetString()!);
                break;
            case "fullscreen": FillScreen(); break;
            case "volume":
                var turned = doc.RootElement.TryGetProperty("way", out var wy) && wy.ValueKind == JsonValueKind.Number && wy.TryGetInt32(out var by) ? Math.Sign(by) : 0;
                VolumeWanted?.Invoke(new(Side("x"), Side("y")), turned);
                double Side(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? Math.Clamp(d, 0, 1) : 0.4;
                break;
            case "pointer":
                // A page says what it noticed: a key, a click, or that the mouse seems to have moved. A new page asks.
                var noticed = doc.RootElement.TryGetProperty("what", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : "";
                if (noticed == "key") Pointer.Hide();
                else if (noticed == "click") Pointer.Show();
                else if (noticed == "move") Pointer.Moved();
                else { TellPointer(); TellVolume(); }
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
            if (App is { } app && Through == app.Id && Core is { } page) { _elsewhere.Remove(app.Id); page.Navigate(app.Home); return; }
            BackAtStart?.Invoke();
        }
        else if (Core is { CanGoBack: true } core) core.GoBack();
        else BackAtStart?.Invoke();
    }

    /// <summary>Presses the player's own full screen button. Browsers only allow that for something a person did, as opening a video is.</summary>
    private void FillScreen() => _ = Call("Runtime.evaluate", new { expression = "window.__vibecast?.fullscreen()", userGesture = true });

    /// <summary>VibeCast's bar over a video is not seen meanwhile, and nothing of it can be clicked. What it does goes on.</summary>
    internal void Quiet(bool on) => Run(on
        ? "for (const [k, v] of [['--vibecast-bar', '0'], ['--vibecast-bar-seen', 'hidden']]) document.documentElement.style.setProperty(k, v)"
        : "for (const k of ['--vibecast-bar', '--vibecast-bar-seen']) document.documentElement.style.removeProperty(k)");

    /// <summary>The browser sets the pointer over its pages itself, so they have to hide it.</summary>
    private void TellPointer() => Run($"window.__vibecast?.still({(Pointer.Hidden ? "true" : "false")})");

    private string? _volume = "100%";
    /// <summary>What the volume among the buttons over a video says. Null for no such button, as the receiver has the volume.</summary>
    internal string? Volume { get => _volume; set { _volume = value; TellVolume(); } }
    /// <summary>Somebody chose it, at that place in the page, or turned the wheel of the mouse over it (1 or -1).</summary>
    internal event Action<Point, int>? VolumeWanted;
    private void TellVolume() => Run($"window.__vibecastVolume = {JsonSerializer.Serialize(_volume)}; window.dispatchEvent(new Event('vibecastvolume'))");

    private static async void RunIn(WebView2 view, string script)
    {
        try { if (view.CoreWebView2 is { } c) await c.ExecuteScriptAsync(script); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
    }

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
    /// <param name="held">Whether the button is still down, when that is known. A title can have a menu for a button that is held.</param>
    public void OnNav(Nav key, Func<bool>? held = null)
    {
        if (InTrouble) { if (key == Nav.Back) BackFromTrouble(); else _trouble?.OnNav(key); return; }
        switch (key)
        {
            case Nav.Up: Press("ArrowUp", 0x26); break;
            case Nav.Down: Press("ArrowDown", 0x28); break;
            case Nav.Left: Press("ArrowLeft", 0x25); break;
            case Nav.Right: Press("ArrowRight", 0x27); break;
            case Nav.Select: Press("Enter", 0x0D, "\r", held); break;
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
    internal sealed record Film(string App, string? Key, string Title, string? Picture, PlayerNow Player, long Length, bool Ended, bool Fixed)
    {
        /// <summary>What the page says beside the title, such as the episode or the channel.</summary>
        public string Detail { get; init; } = "";
    }

    /// <summary>
    /// What was said in the film in front until now, from its subtitles. Whole is true when it is all of it from the beginning, which only services
    /// whose subtitle files VibeCast draws itself can tell. Others know what was on the screen. It is as much a claim of the page as its title.
    /// </summary>
    internal async Task<(bool Whole, List<SubtitleLine> Lines)> Said()
    {
        try
        {
            if (Core is not { } core) return (false, []);
            var said = LinesOf(JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync("window.__vibecastSubtitles?.said?.() ?? null")));
            // The file has what was said before subtitles were on, too.
            if (said.Whole) return said;
            if (Passed(said.Lines) is { } all && said.Lines.Count > 0) return (false, SubtitleLines.Until(all, said.Lines[^1].At + TimeSpan.FromSeconds(1)));
            // Nobody waits long for that. The next question has it.
            var quiet = Unshown();
            return await Task.WhenAny(quiet, Task.Delay(2500)) == quiet && await quiet is { Count: > 0 } whole && await FilmNow() is { } film ? (true, SubtitleLines.Until(Moved(whole, said.Lines), TimeSpan.FromMilliseconds(film.Player.At))) : said;
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return (false, []); }
    }

    private static (bool Whole, List<SubtitleLine> Lines) LinesOf(JsonElement o)
    {
            if (o.ValueKind != JsonValueKind.Object || !o.TryGetProperty("lines", out var all) || all.ValueKind != JsonValueKind.Array) return (false, []);
            var lines = new List<SubtitleLine>();
            foreach (var l in all.EnumerateArray().Take(6000))
                if (l.ValueKind == JsonValueKind.Array && l.GetArrayLength() == 2 && l[0].ValueKind == JsonValueKind.Number && l[1].ValueKind == JsonValueKind.String
                    && l[0].GetDouble() is >= 0 and < 360000 and var at && SubtitleLines.Plain(l[1].GetString()!) is { Length: > 0 } text)
                    lines.Add(new(TimeSpan.FromSeconds(at), text[..Math.Min(text.Length, 400)]));
            return (o.TryGetProperty("whole", out var w) && w.ValueKind == JsonValueKind.True, lines);
    }

    /// <summary>What an answer of the page is once it has it, for questions that take it a moment. Null without one.</summary>
    private async Task<JsonElement?> AskLater(string script, int seconds)
    {
        try
        {
            if (Core is not { } core) return null;
            var said = await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(new { expression = script, awaitPromise = true, returnByValue = true })).WaitAsync(TimeSpan.FromSeconds(seconds));
            return JsonSerializer.Deserialize<JsonElement>(said).TryGetProperty("result", out var r) && r.TryGetProperty("value", out var v) ? v : null;
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or TimeoutException or ArgumentException or System.Runtime.InteropServices.COMException) { return null; }
    }

    /// <summary>What can be chosen about the film in front, its chapters and what the page of details says: { choices, chapters, facts }.</summary>
    internal Task<JsonElement?> Controls() => AskLater("window.__vibecastTv?.controls?.() ?? null", 8);
    internal async Task<bool> Choose(string name, string option) => await AskLater($"window.__vibecastTv?.choose?.({JsonSerializer.Serialize(name)}, {JsonSerializer.Serialize(option)}) ?? false", 8) is { ValueKind: JsonValueKind.True };

    /// <summary>What is said in all of the film in front, also later. Services that don't tell only know what was on the screen.</summary>
    internal async Task<(bool Whole, List<SubtitleLine> Lines)> AllSaid() =>
        await AskLater("(async () => ({ whole: true, lines: await window.__vibecastTv?.script?.() ?? await window.__vibecastScript?.() }))()", 10) is { } o && LinesOf(o) is { Whole: true, Lines.Count: > 0 } all ? all : await Seen() is var seen && seen.Whole ? seen
            : await Unshown() is { Count: > 0 } quiet ? (true, Moved(quiet, seen.Lines)) : seen;

    private async Task<(bool Whole, List<SubtitleLine> Lines)> Seen()
    {
        try
        {
            if (Core is not { } core) return (false, []);
            var seen = LinesOf(JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync("window.__vibecastSubtitles?.said?.() ?? null"))).Lines;
            if (Passed(seen) is not { } all) return (false, seen);
            // All of it when it goes on until the end, from close to the beginning. Some services load it piece by piece.
            var length = (await FilmNow())?.Length ?? 0;
            return (length > 0 && all[0].At < TimeSpan.FromMinutes(6) && all[^1].At.TotalMilliseconds > length * 0.85, all);
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return (false, []); }
    }

    // ---- Subtitle files that come by ----

    /// <summary>What the players of services load for themselves while subtitles are on. YouTube and Crunchyroll tell theirs anyway.</summary>
    private readonly Dictionary<string, PassingSubtitles> _passing = [];
    private static readonly HashSet<string> Passes = ["netflix", "disney", "hulu", "max", "prime", "appletv"];

    private List<SubtitleLine>? Passed(List<SubtitleLine> seen) => App is { } app && _passing.GetValueOrDefault(app.Id)?.Fit(seen) is { Count: > 0 } all ? all : null;

    private void ReadPassing(CoreWebView2 core, WebApp app)
    {
        if (!Passes.Contains(app.Id)) return;
        var all = _passing[app.Id] = new();
        var lists = _listed[app.Id] = [];
        core.WebResourceResponseReceived += async (_, e) =>
        {
            try
            {
                if (e.Response is not { StatusCode: 200 or 206, Headers: var headers }) return;
                string? Header(string name) => headers.Contains(name) ? headers.GetHeader(name) : null;
                var url = e.Request.Uri;
                var (list, came) = (SubtitleLists.Perhaps(app.Id, url), DateTime.UtcNow);
                if (!list && (e.Request.Method != "GET" || !PassingSubtitles.Perhaps(url, Header("Content-Type"), long.TryParse(Header("Content-Length"), out var size) ? size : -1))) return;
                using var body = await e.Response.GetContentAsync(); // What the browser has already. It loads nothing.
                if (body is null) return;
                using var into = new MemoryStream();
                await body.CopyToAsync(into);
                var bytes = into.ToArray();
                if (list)
                {
                    if (bytes.Length < 8_000_000 && await Task.Run(() => SubtitleLists.Read(app.Id, url, bytes)) is { Count: > 0 } has)
                    {
                        lists.Add((came, has));
                        if (lists.Count > 8) lists.RemoveAt(0);
                    }
                    return;
                }
                if (await Task.Run(() => all.Add(url, bytes)) is > 0 and var lines) WebLog.Say(app.Name, $"subtitles came by, {lines} lines");
            }
            catch (Exception x) when (x is InvalidOperationException or IOException or ArgumentException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { }
        };
    }

    // ---- Subtitles that aren't on ----

    /// <summary>What the players were told about their films, which names the subtitles too, and when that was.</summary>
    private readonly Dictionary<string, List<(DateTime Came, IReadOnlyList<SubtitleSource> All)>> _listed = [];
    private (string Film, Task<List<SubtitleLine>?> Lines)? _unshown;
    private readonly Queue<DateTime> _unshownAsked = [];
    /// <summary>The newest list that was there when they were last asked for.</summary>
    private DateTime _unshownFrom;

    /// <summary>
    /// All that is said in the film in front, from the subtitles that its service has for it, without showing them. They are asked for once for each
    /// film, and only when somebody wants something that needs them. Empty when they can't be had.
    /// </summary>
    private async Task<List<SubtitleLine>> Unshown()
    {
        // During an ad the length is that of nothing.
        if (App is not { } app || !Passes.Contains(app.Id) || await FilmNow() is not { Ended: false, Length: > 0, Player.Busy: false } film) return _unshown is { Lines.IsCompletedSuccessfully: true, Lines.Result: { } had } last && App is { } on && last.Film.StartsWith(on.Id + ":", StringComparison.Ordinal) && await FilmNow() is { } same && last.Film == Name(same) ? had : [];
        var name = Name(film);
        if (_unshown?.Film != name)
        {
            // Never many, whatever goes wrong.
            while (_unshownAsked.TryPeek(out var first) && DateTime.UtcNow - first > TimeSpan.FromMinutes(15)) _unshownAsked.Dequeue();
            if (_unshownAsked.Count >= 6) return [];
            _unshown = (name, Ask(app, film));
        }
        var lines = await _unshown.Value.Lines;
        // Null when there was nothing to ask for yet.
        if (lines is null && _unshown?.Film == name) _unshown = null;
        // There was only the list of a trailer, and that of the film has come since.
        if (lines is { Count: 0 } && _unshown?.Film == name && App == app && _listed.GetValueOrDefault(app.Id) is [.., var newest] && newest.Came > _unshownFrom)
        {
            _unshown = null;
            return await Unshown();
        }
        return lines ?? [];

        static string Name(Film f) => $"{f.App}:{f.Key}/{f.Title}/{f.Detail}";

        async Task<List<SubtitleLine>?> Ask(WebApp app, Film film)
        {
            var length = TimeSpan.FromMilliseconds(film.Length);
            string[] languages = [CultureInfo.CurrentUICulture.Name, "en"];
            if (app.Id == "netflix")
            {
                // Its player names the file of a language only once that is chosen, so that it is for a moment, out of sight.
                if (_passing.GetValueOrDefault(app.Id) is not { } passing) return null;
                var turn = passing.Turn;
                if (await AskLater("window.__vibecastQuiet?.() ?? null", 15) is not { ValueKind: JsonValueKind.Object } o) return null;
                _unshownAsked.Enqueue(DateTime.UtcNow);
                var named = o.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
                return Done(named is not null && await Get([named]) is { } file ? SubtitleLists.Join(file) : passing.Since(turn), "");
            }
            var since = await AskLater("window.__vibecastSubtitles?.since?.() ?? null", 5) is { ValueKind: JsonValueKind.Number } n ? DateTime.UnixEpoch.AddMilliseconds(n.GetDouble()) : DateTime.UtcNow;
            // The player hears of the next episode while this one plays. The newest from before this one began is its own.
            var lists = _listed.GetValueOrDefault(app.Id)?.ToList() ?? [];
            _unshownFrom = lists.Count > 0 ? lists[^1].Came : default;
            var likely = lists.Where(l => l.Came <= since.AddSeconds(10)).Reverse().Concat(lists.Where(l => l.Came > since.AddSeconds(10))).Take(2).ToList();
            if (likely.Count == 0) return null;
            _unshownAsked.Enqueue(DateTime.UtcNow);
            foreach (var (_, all) in likely)
            {
                if (SubtitleLists.Choose(all, languages) is not { } track) continue;
                var files = track.Files;
                if (track.Listed)
                {
                    if (await Get(files) is not [var list]) continue;
                    (files, var lasts) = SubtitleLists.Pieces(track.Files[0], System.Text.Encoding.UTF8.GetString(list));
                    if (lasts < length * 0.8 || lasts > length * 1.2 + TimeSpan.FromMinutes(1)) continue; // A trailer, or another film.
                }
                if (files.Count is 0 or > SubtitleLists.MostFiles) { WebLog.Say(app.Name, $"subtitles are off, and come in {files.Count} files"); continue; }
                if (await Get(files) is { } bodies && Done(await Task.Run(() => SubtitleLists.Join(bodies)), track.Language) is { Count: > 0 } lines) return lines;
            }
            return Done([], "");

            List<SubtitleLine> Done(List<SubtitleLine> lines, string language)
            {
                var fits = SubtitleLists.Fits(lines, length);
                WebLog.Say(app.Name, $"subtitles were read without showing them: {lines.Count} lines{(language.Length > 0 ? $", {language}" : "")}{(fits || lines.Count == 0 ? "" : ", not of this film")}");
                return fits ? lines : [];
            }
        }

        // As its player would, from the page itself, one after the other.
        async Task<IReadOnlyList<byte[]>?> Get(IReadOnlyList<string> files)
        {
            var got = await AskLater($$"""
                (async () => {
                  const all = [];
                  for (const url of {{JsonSerializer.Serialize(files)}}) {
                    const r = await fetch(url, { credentials: 'omit' });
                    if (!r.ok) return null;
                    const b = new Uint8Array(await r.arrayBuffer());
                    if (b.length > 4e6) return null;
                    let s = '';
                    for (let i = 0; i < b.length; i += 0x8000) s += String.fromCharCode(...b.subarray(i, i + 0x8000));
                    all.push(btoa(s));
                  }
                  return all;
                })()
                """, 40);
            try { return got is { ValueKind: JsonValueKind.Array } all ? [.. all.EnumerateArray().Select(f => f.GetBytesFromBase64())] : null; }
            catch (Exception e) when (e is FormatException or InvalidOperationException) { return null; }
        }
    }

    /// <summary>The file may count from elsewhere. Lines that were on the screen tell from where.</summary>
    private static List<SubtitleLine> Moved(List<SubtitleLine> all, List<SubtitleLine> seen)
    {
        if (seen.Count == 0) return all;
        var one = new PassingSubtitles();
        one.Add("https://own/", all);
        return one.Fit(seen) ?? all;
    }

    /// <param name="corner">Where the film may go when it is left, in parts of the window.</param>
    /// <param name="guest">It is the film of a party with somebody else as the host, who alone goes on to another one.</param>
    /// <param name="more">The queue of the party goes on with another one after it.</param>
    /// <summary>The film that is on, or with <paramref name="chosen"/> the one that is highlighted. Null without one.</summary>
    internal async Task<Film?> FilmNow(bool chosen = false, Rect? corner = null, bool guest = false, bool more = false)
    {
        if (App is not { } app || View is not { } view) return null;
        return await Ask(view, app, chosen ? "chosen?.()" : $"now?.(false, {Spot(corner)}, {(guest ? "true" : "false")}, {(more ? "true" : "false")})") is { } film && App == app ? film : null;
    }

    private static async Task<Film?> Ask(WebView2 view, WebApp app, string what)
    {
        try
        {
            if (view.CoreWebView2 is not { } core) return null;
            var said = await core.ExecuteScriptAsync($"window.__vibecastTv?.{what} ?? null");
            if (JsonSerializer.Deserialize<JsonElement>(said) is not { ValueKind: JsonValueKind.Object } o) return null;
            return Read(app.Id, o);
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or System.Runtime.InteropServices.COMException) { return null; }
    }

    private static Film Read(string app, JsonElement o)
    {
        return new(app, PartyPlaces.Key(app, Text("url")), Text("title") is { Length: > 0 } t ? t[..Math.Min(t.Length, 200)] : WebApp.All.First(a => a.Id == app).Name, Text("image") is { } i && i.StartsWith("https://", StringComparison.Ordinal) ? i : null,
            new(true, Flag("paused"), Number("at"), Flag("busy"), Flag("goes"), Flag("ad"), Flag("paces")), Number("length"), Flag("ended"), !Flag("seek")) { Detail = Text("by") is { } by ? by[..Math.Min(by.Length, 200)] : "" };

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

    // ---- The screensaver ----

    /// <summary>The page in front sleeps under the screensaver.</summary>
    internal bool Asleep { get; private set; }

    /// <summary>The film on the page in front, also when it is paused. Unlike <see cref="FilmNow"/> it tells the page nothing.</summary>
    internal async Task<Film?> FilmHere() => App is { } app && View is { } view ? await Ask(view, app, "now?.()") : null;
    /// <summary>The same for phones that cast here, which hear at once when it changes, see <see cref="CastMoved"/>.</summary>
    /// <param name="more">Another one follows it, from the queue of a phone.</param>
    internal async Task<Film?> FilmForCast(bool more) => App is { Id: "youtube" } app && View is { } view ? await Ask(view, app, $"cast?.({(more ? "true" : "false")})") : null;
    /// <summary>From the film of YouTube back to its list.</summary>
    internal void LeaveFilm() => Run("window.__vibecastTv?.leave?.()");
    /// <summary>The film of YouTube began, stopped or went elsewhere while phones cast here.</summary>
    internal event Action? CastMoved;
    internal async Task<bool> AtFilm() => await FilmHere() is not null;

    /// <summary>A film runs here, or something else that can be heard. The silent previews of a list are not that.</summary>
    internal async Task<bool> Plays()
    {
        if (Asleep || Core is not { } core) return false;
        if (await FilmHere() is { } film) return !film.Player.Paused && !film.Ended;
        try { return await core.ExecuteScriptAsync("[...document.querySelectorAll('video,audio')].some(v => !v.paused && !v.ended && !v.muted && v.volume > 0 && v.readyState > 2)") == "true"; }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return false; }
    }

    /// <summary>The page in front stands still where it is, once it is out of sight. It is not left: nothing of it closes or goes back.</summary>
    internal async void Sleep()
    {
        if (Asleep || _aside || Core is not { } core) return;
        Asleep = true;
        try
        {
            core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            await core.TrySuspendAsync();
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); } // It was shown again first.
    }

    /// <summary>It goes on from there. A page that does not answer any more is opened anew.</summary>
    internal async void Wakes()
    {
        if (!Asleep) return;
        Asleep = false;
        if (App is not { } app || View is not { CoreWebView2: { } core } view) return;
        try
        {
            core.Resume();
            core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
        if (!await Answers(view)) Anew(view, app);
    }

    /// <summary>Brings the film to this place, running or paused.</summary>
    /// <param name="at">Null when it stays where it is.</param>
    /// <param name="brief">For so many milliseconds it stands still only to stay with the others, and somebody who presses pause means that.</param>
    internal void Put(bool paused, long? at, int brief = 0) { Brief(brief); Run(PutScript(paused, at)); }
    internal void Brief(int ms) => Run($"window.__vibecast?.brief({ms})");
    /// <summary>The film runs a little faster or slower, by so many thousandths. The page goes back by itself when nobody says so any more.</summary>
    internal void Pace(int rate) => Run(PaceScript(rate));

    /// <summary>Esc: out of the field somebody types in, or else back.</summary>
    public void OnEscape() { if (InTrouble) BackFromTrouble(); else Run("window.__vibecast ? window.__vibecast.escape() : history.back()"); }

    /// <summary>Shows the menu of the highlighted title. False when it has none, or nothing is highlighted.</summary>
    internal async Task<bool> TitleMenu()
    {
        try { return Core is { } c && await c.ExecuteScriptAsync("window.__vibecastTv?.menu?.() === true").WaitAsync(TimeSpan.FromMilliseconds(400)) == "true"; }
        catch (TimeoutException) { return false; } // The page is busy. Whoever pressed the button gets VibeCast's menu then.
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { return false; }
    }

    /// <summary>What was chosen in that menu.</summary>
    internal void Choose(bool page) => Run($"window.__vibecastTv?.chose?.('{(page ? "page" : "play")}')");

    /// <summary>The shoulders of a controller: through the pages of a list, or back and forth in a film.</summary>
    public async void OnShoulder(bool right)
    {
        if (InTrouble) return;
        var app = App;
        var film = false;
        try { film = Core is { } c && await c.ExecuteScriptAsync("window.__vibecast?.watching?.()") == "true"; }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { return; }
        if (App != app || app is null) return;
        OnNav(!film ? right ? Nav.PageDown : Nav.PageUp : app.Id == "youtube" ? right ? Nav.PageUp : Nav.PageDown : right ? Nav.Forward : Nav.Rewind);
    }

    public async void Press(string key, int code, string? text = null, Func<bool>? held = null)
    {
        await Call("Input.dispatchKeyEvent", text is null
            ? new { type = "rawKeyDown", key, code = key, windowsVirtualKeyCode = code }
            : new { type = "keyDown", key, code = key, windowsVirtualKeyCode = code, text });
        for (var i = 0; i < 50 && held?.Invoke() == true; i++) await Task.Delay(15);
        await Call("Input.dispatchKeyEvent", new { type = "keyUp", key, code = key, windowsVirtualKeyCode = code });
    }

    /// <summary>Puts text in the field in place of what is there. False when the page is gone.</summary>
    public async Task<bool> Replace(string text)
    {
        try { if (Core is { } c) await c.ExecuteScriptAsync("window.__vibecast?.replace()"); }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { return false; }
        await Call("Input.insertText", new { text });
        return true;
    }

    /// <summary>Puts text in the field in place of what is there, and sends it.</summary>
    public async void Fill(string text)
    {
        if (!await Replace(text)) return;
        await Task.Delay(150); // The page enables its button once it has seen the text.
        Submit();
    }

    /// <summary>Ends the email address in the field with this, such as @gmail.com. What is there after an @ already makes way for it.</summary>
    public async void Complete(string ending)
    {
        var all = ending;
        try { if (Core is { } c && JsonSerializer.Deserialize<string?>(await c.ExecuteScriptAsync($"window.__vibecast?.ending({JsonSerializer.Serialize(ending)}) ?? null")) is { } made) all = made; }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or JsonException) { }
        Type(all);
    }

    public void Type(string text) => _ = Call("Input.insertText", new { text });
    /// <summary>Enter, after typing on the on-screen keyboard.</summary>
    public async void Submit()
    {
        try { if (Core is { } c && await c.ExecuteScriptAsync("window.__vibecast?.typed()") == "true") return; }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { return; }
        OnNav(Nav.Select);
    }

    /// <summary>Shows what a service has for these words, in VibeCast's screen or on its own page.</summary>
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
        SmallInPage = false;
        if (_small is { } s)
        {
            _small = null;
            if (s.App.Id == "crunchyroll") await EndStream(s.View);
            Children.Remove(s.View);
            s.View.Dispose();
        }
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
