using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// When a page doesn't load, or breaks later, VibeCast's own screen takes its place, and the browser's error page is never seen. The page waits beside the
/// window meanwhile, as one does that is opened aside. It is asked for again when somebody wants that, and now and then by itself while the screen is seen.
/// </summary>
public sealed partial class WebHost
{
    /// <summary>A page that shows nothing for so long gets the screen that says so. One that was in use has its old page in sight, so it gets longer.</summary>
    private const int SlowAfter = 7000, SlowInUse = 10_000;
    /// <summary>Nothing comes any more after this. The browser itself would wait for minutes when a service takes the call and then says nothing.</summary>
    private const int GivesUpAfter = 40_000;

    /// <summary>One loading of a page, from its start to its end.</summary>
    private sealed class Trip(ulong id, string to)
    {
        public ulong Id => id;
        public string To = to;
        public readonly Stopwatch Since = Stopwatch.StartNew();
        /// <summary>Its first bytes are there, and the old page is gone.</summary>
        public bool Came;
        /// <summary>What came is the browser's own error page.</summary>
        public bool Error;
        public bool Done, Told;
    }
    private readonly Dictionary<string, Trip> _trips = [];
    /// <summary>Apps whose page has shown something since it was opened.</summary>
    private readonly HashSet<string> _worked = [];
    private readonly Dictionary<string, List<long>> _ended = [];

    private sealed class Broken(WebApp app)
    {
        public WebApp App => app;
        public PageTrouble What;
        public string? Url;
        public string Error = "";
        public int Tries;
        public long Due, Asked = System.Environment.TickCount64;
        public readonly Stopwatch Since = Stopwatch.StartNew();
        /// <summary>It is being loaded now.</summary>
        public bool Trying;
        /// <summary>The screen is there. Before that, whoever opened the app still has its own picture in front.</summary>
        public bool Seen;
        /// <summary>The page loads, but what belongs on it didn't.</summary>
        public bool Empty;
        public bool WentBack, Arrives;
    }
    private Broken? _broken;
    private bool _reopens;
    private int _breaks;
    private TroubleScreen? _trouble;
    private DispatcherTimer? _watch;

    /// <summary>VibeCast's own screen is there in place of the page, and has the keys.</summary>
    internal bool InTrouble => _broken is not null;
    /// <summary>Done once that screen covers all that was there before.</summary>
    internal Task Entering { get; private set; } = Task.CompletedTask;
    /// <summary>Home was chosen on that screen.</summary>
    internal event Action? HomeWanted;
    /// <summary>The page of <see cref="OnlyFilm"/> didn't load.</summary>
    internal event Action? NotLoaded;
    /// <summary>The size of VibeCast's own pages in this window.</summary>
    internal Transform? PageScale { get; init; }
    /// <summary>Whether somebody can see the screen now. Nothing is asked again behind their back.</summary>
    internal Func<bool> Watched { get; init; } = () => true;

    private static long Now => System.Environment.TickCount64;

    private TroubleScreen Screen()
    {
        if (_trouble is { } known) return known;
        var made = _trouble = new TroubleScreen { LayoutTransform = PageScale };
        made.TryAgain += () => Try(true);
        made.Home += () => HomeWanted?.Invoke();
        Children.Insert(0, made);
        return made;
    }

    // ---- Following a page on its way ----

    private void Follow(WebView2 view, WebApp app, CoreWebView2 core)
    {
        Trip? Of(ulong id) => _trips.GetValueOrDefault(app.Id) is { } t && t.Id == id && _views.GetValueOrDefault(app.Id) == view ? t : null;
        core.NavigationStarting += (_, e) =>
        {
            if (Of(e.NavigationId) is { } same) { same.To = e.Uri; return; } // It was sent on to another address.
            if (e.Uri == "about:blank") { _trips.Remove(app.Id); return; } // Emptied while the screen is there, see Break.
            _trips[app.Id] = new(e.NavigationId, e.Uri);
            Watch();
        };
        core.ContentLoading += (_, e) =>
        {
            if (Of(e.NavigationId) is not { } trip) return;
            (trip.Came, trip.Error) = (true, e.IsErrorPage);
            if (e.IsErrorPage && View == view && !OnlyFilm && !_aside) _cloaked = _aside = Away = true; // Out of sight before it is drawn.
        };
        core.DOMContentLoaded += async (_, e) =>
        {
            if (Of(e.NavigationId) is not { Error: false } trip) return;
            var (what, status) = await Judge(core);
            if (Of(trip.Id) != trip) return;
            if (what is null) { Came(view, app, false); return; }
            trip.Done = true;
            Fails(view, app, $"HTTP {status}", trip.To, _ => what.Value);
        };
        core.NavigationCompleted += (_, e) =>
        {
            if (Of(e.NavigationId) is not { } trip) return;
            var failed = !e.IsSuccess && trip.Error && !trip.Done;
            trip.Done = true;
            if (!failed) return; // Also one that was given up for the next, for which the browser has no error page.
            var (error, status) = (e.WebErrorStatus.ToString(), e.HttpStatusCode);
            var signIn = PageTroubles.IsSignIn(trip.To);
            Fails(view, app, status > 0 ? $"HTTP {status}" : error, trip.To, internet => PageTroubles.Of(error, status, internet, signIn));
        };
    }

    /// <summary>Whether a page that came is only an error of the service.</summary>
    private static async Task<(PageTrouble? What, int Status)> Judge(CoreWebView2 core)
    {
        try
        {
            var said = core.ExecuteScriptAsync(PageTroubles.Look);
            if (await Task.WhenAny(said, Task.Delay(1500)) != said) return default; // Too busy with itself to be an error page.
            using var doc = JsonDocument.Parse(await said);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return default;
            bool Is(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
            var status = doc.RootElement.TryGetProperty("status", out var s) && s.TryGetInt32(out var n) ? n : 0;
            return (PageTroubles.OfPage(status, Is("asks"), Is("usable")), status);
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException or JsonException) { return default; }
    }

    /// <summary>The page is there.</summary>
    /// <param name="filled">With titles on it.</param>
    private async void Came(WebView2 view, WebApp app, bool filled)
    {
        _worked.Add(app.Id);
        if (_drawn.TryGetValue(app.Id, out var d)) d.TrySetResult();
        if (_broken is not { Arrives: false } b || b.App != app || View != view) return;
        if (b.Empty && !filled)
        {
            // It loaded the last time too, and only its titles were missing. So those are waited for, though not for long.
            var trip = _trips.GetValueOrDefault(app.Id);
            await Task.Delay(8000);
            if (_broken != b || b.Arrives || !b.Trying || _trips.GetValueOrDefault(app.Id) != trip) return;
        }
        Arrive(b);
    }

    private void Watch()
    {
        if (OnlyFilm) return;
        if (_watch is null)
        {
            _watch = new() { Interval = TimeSpan.FromMilliseconds(500) };
            _watch.Tick += (_, _) => Look();
        }
        _watch.Start();
    }

    /// <summary>Looks after the page in front while it loads, and after the screen while that is there.</summary>
    private void Look()
    {
        var trip = App is { } a ? _trips.GetValueOrDefault(a.Id) : null;
        var waits = trip is { Done: false } && (!trip.Came || InTrouble);
        if (App is not { } app || _broken is null && !waits) { _watch!.Stop(); return; }
        if (waits && _broken is null && !trip!.Told && !_worked.Contains(app.Id) is var first && trip.Since.ElapsedMilliseconds > (first ? SlowAfter : SlowInUse) && View is { } slow)
        {
            trip.Told = true;
            Fails(slow, app, "no answer yet", trip.To, internet => internet switch { InternetNow.Gone => PageTrouble.NoInternet, InternetNow.WantsSignIn => PageTrouble.NetworkSignIn, _ => PageTrouble.Slow }, trip);
            return;
        }
        if (waits && _broken is not null && trip!.Since.ElapsedMilliseconds > GivesUpAfter && View is { } late)
        {
            trip.Done = true;
            try { late.CoreWebView2?.Stop(); } catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
            var signIn = PageTroubles.IsSignIn(trip.To);
            Fails(late, app, "Timeout", trip.To, internet => PageTroubles.Of("Timeout", 0, internet, signIn));
            return;
        }
        if (_broken is not { Arrives: false } b) return;
        if (!b.Trying && Now >= b.Due && b.Seen && !Asleep && Watched()) Try(false);
        Tell(b);
    }

    // ---- The screen in its place ----

    /// <summary>A page of an app didn't load. Asks what the internet is like, and then shows what is wrong.</summary>
    /// <param name="error">For the log and the details. Never an address.</param>
    /// <param name="on">It only counts while this is still on its way.</param>
    private async void Fails(WebView2? view, WebApp app, string error, string? url, Func<InternetNow, PageTrouble> what, Trip? on = null, bool empty = false)
    {
        WebLog.Say(app.Name, $"{(on is null ? "NOT LOADED" : "SLOW")}{(url is not null && SignInSites.Of(app.Id) is { } sites && Uri.TryCreate(url, UriKind.Absolute, out var at) && !sites.Owns(at.Host) ? " (another site, such as a sign-in)" : "")}: {error}");
        if (OnlyFilm) { NotLoaded?.Invoke(); return; }
        if (view is not null && _small?.View == view) return;
        if (App != app || View != view)
        {
            // Nobody looks at it, so it is opened anew the next time.
            if (view is not null) _ = Dispatcher.BeginInvoke(() => { if (App != app && _small?.View != view) Discard(view); });
            return;
        }
        var turn = ++_breaks;
        bool Counts() => turn == _breaks && App == app && View == view && on is not { Came: true };
        var internet = Internet.Look();
        await Task.WhenAny(internet, Task.Delay(1200)); // Usually known by then. Otherwise the words change once it is.
        if (!Counts()) return;
        var now = what(internet.IsCompletedSuccessfully ? internet.Result : InternetNow.Works);
        var before = now == PageTrouble.Slow && !_aside && _broken is null && view is not null && await Capture(view) is { } packed ? await Decode(packed) : null;
        if (!Counts()) return;
        var b = Break(app, now, error, url, empty, before);
        if (what(await internet) is var sure && sure != now && Counts() && _broken == b) Put(b, sure);
    }

    private Broken Break(WebApp app, PageTrouble what, string error, string? url, bool empty, ImageSource? before)
    {
        var b = _broken;
        if (b is null || b.App != app)
        {
            if (SmallInPage) { SmallInPage = false; SmallGone?.Invoke(); }
            var opening = _aside && !_cloaked;
            _cloaked = false;
            b = _broken = new(app);
            _aside = Away = true;
            NetworkChange.NetworkAddressChanged += Reconnected;
            Put(b, what, error, url, empty);
            if (!opening) Present(b, before, false);
        }
        else
        {
            b.Tries++;
            Put(b, what, error, url, empty);
            if (b.Arrives) { b.Arrives = false; Entering = Screen().Enter(app, null, false); Put(b, what); }
        }
        // A page that came with an error goes on running out of sight, and would keep asking the service. So it is emptied until the next try.
        if (_trips.GetValueOrDefault(app.Id) is { Came: true, Error: false } && View?.CoreWebView2 is { } core && what is not (PageTrouble.Stuck or PageTrouble.Slow))
            try { core.Navigate("about:blank"); } catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) { Debug.WriteLine(e); }
        if (_drawn.TryGetValue(app.Id, out var d)) d.TrySetResult(); // Whoever waits for the page need not any more.
        Watch();
        return b;
    }
    /// <summary>The page was in sight, and went out of it only because the browser's error page came.</summary>
    private bool _cloaked;

    private void Present(Broken b, ImageSource? before, bool over)
    {
        b.Seen = true;
        Entering = Screen().Enter(b.App, before, over);
        Put(b, b.What);
        FocusTaken?.Invoke(); // The keys are this window's now.
    }

    private void Put(Broken b, PageTrouble what, string error, string? url, bool empty)
    {
        (b.Error, b.Url, b.Empty) = (error, url ?? b.Url, empty);
        b.Asked = Now;
        b.Trying = what == PageTrouble.Slow;
        b.Due = Now + (long)PageTroubles.Pause(what, b.Tries).TotalMilliseconds;
        Put(b, what);
    }

    private void Put(Broken b, PageTrouble what)
    {
        b.What = what;
        if (what == PageTrouble.Slow) b.Trying = true;
        if (!b.Seen) return;
        var (title, text) = PageTroubles.Words(what, b.App.Name);
        var host = Uri.TryCreate(b.Url, UriKind.Absolute, out var u) ? u.Host : "";
        Screen().Say(title, text, string.Join("\n", new[]
        {
            $"Error: {b.Error}", host.Length > 0 ? $"Site: {host}" : "", $"Since: {DateTime.Now - b.Since.Elapsed:t}, tried {b.Tries + 1} {(b.Tries == 0 ? "time" : "times")}",
        }.Where(l => l.Length > 0)));
        Tell(b);
    }

    private void Tell(Broken b)
    {
        if (!b.Seen || b.Arrives) return;
        Screen().Next = b.Trying ? b.What == PageTrouble.Slow ? "Still loading…" : "Loading…"
            : b.What == PageTrouble.NoInternet ? $"{b.App.Name} opens as soon as the connection is back"
            : $"Trying again in {PageTroubles.Left(TimeSpan.FromMilliseconds(b.Due - Now))}";
    }

    /// <summary>Asks for the page again.</summary>
    /// <param name="asked">Somebody pressed the button.</param>
    private async void Try(bool asked)
    {
        if (_broken is not { Arrives: false } b || b.Trying && !(asked && b.What == PageTrouble.Slow)) return;
        b.Trying = true;
        Tell(b);
        // Without a connection only that is looked at. The service hears nothing of it. The browser is asked now and then all the same, for the look can be wrong.
        if (b.What == PageTrouble.NoInternet && !asked && b.Tries % 3 != 2 && await Internet.Look() == InternetNow.Gone)
        {
            if (_broken != b) return;
            b.Tries++;
            (b.Trying, b.Due) = (false, Now + (long)PageTroubles.Pause(b.What, b.Tries).TotalMilliseconds);
            return;
        }
        if (asked) await Task.Delay(500); // Long enough to see that something happens, and a held button can't ask any faster.
        if (_broken != b || App != b.App || b.Arrives) return;
        b.Asked = Now;
        try
        {
            if (b.What == PageTrouble.Stuck && View is { } stuck) await EndStuck(stuck);
            if (_broken != b || App != b.App) return;
            if (View?.CoreWebView2 is not { } core) { Reopen(b); return; }
            if (_trips.GetValueOrDefault(b.App.Id) is { Came: true }) core.Reload(); else core.Navigate(_trips.GetValueOrDefault(b.App.Id)?.To ?? b.Url ?? b.App.Home);
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException)
        {
            if (_broken == b) Fails(View, b.App, e.GetType().Name, b.Url, _ => PageTrouble.Crashed);
        }
    }

    /// <summary>Opens the app in a new browser behind the screen, because the old one is gone.</summary>
    private void Reopen(Broken b)
    {
        var direct = _direct;
        App = null;
        _reopens = true;
        Open(b.App, true, b.Url ?? b.App.Home);
        (_direct, _reopens) = (direct, false);
    }

    /// <summary>The page is there again. It gets ready beside the window, then its picture fades in over the screen, and the page takes the place of the picture.</summary>
    private async void Arrive(Broken b)
    {
        b.Arrives = true;
        WebLog.Say(b.App.Name, $"loads again after {(b.Since.ElapsedMilliseconds / 1000.0).ToString("0", CultureInfo.InvariantCulture)} s, {b.Tries} of the tries before that failed");
        if (!b.Seen) { Forget(b); return; } // Whoever opened the app shows it.
        bool Goes() => _broken == b && b.Arrives;
        await Filled();
        var picture = Goes() && View is { } view && await Capture(view) is { } packed ? await Decode(packed) : null;
        if (!Goes()) return;
        await Screen().Give(picture);
        if (!Goes()) return;
        Forget(b);
        _aside = false;
        Away = false;
        await Task.Delay(60); // It is in front now.
        if (_broken is null) _trouble?.Leave();
        FocusPage();
    }

    private void Forget(Broken b)
    {
        if (_broken != b) return;
        _broken = null;
        _breaks++;
        NetworkChange.NetworkAddressChanged -= Reconnected;
    }

    /// <summary>The app is left while its page is broken, so that page goes too, and the app starts afresh the next time.</summary>
    private bool LeaveTrouble()
    {
        // Also when what is wrong was only just being looked at.
        if (_reopens || (_broken?.App ?? (App is { } a && _trips.GetValueOrDefault(a.Id) is { Error: true } && _small?.App != a ? a : null)) is not { } app) return false;
        if (_broken is { } b) Forget(b);
        _trouble?.Leave();
        Remove(app.Id);
        _elsewhere.Remove(app.Id);
        _direct = _cloaked = false;
        return true;
    }

    /// <summary>Back from the screen: to the page before this one, once, and otherwise out of the app.</summary>
    private void BackFromTrouble()
    {
        if (_broken is not { Arrives: false } b) return;
        if (!_direct && !b.WentBack && _worked.Contains(b.App.Id) && _trips.GetValueOrDefault(b.App.Id) is { } trip && View?.CoreWebView2 is { } core && (!trip.Came || trip.Error && core.CanGoBack))
        {
            (b.WentBack, b.Trying) = (true, true);
            Tell(b);
            if (trip.Came) core.GoBack();
            else { core.Stop(); core.Reload(); } // The next page never came, so this one is still the one before it.
            return;
        }
        _direct = false;
        BackAtStart?.Invoke();
    }

    /// <summary>The network of this PC changed. When it was gone it may be back, so that is looked at soon. A service is still not asked twice within 30 seconds.</summary>
    private void Reconnected(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (_broken is { What: PageTrouble.NoInternet, Trying: false } b) b.Due = Math.Min(b.Due, Math.Max(Now + 2000, b.Asked + 30_000));
    });

    // ---- Pages that break while they are used ----

    /// <summary>The page's process ended. It is loaded again at once, but not over and over.</summary>
    private bool EndsTooOften(string id)
    {
        if (!_ended.TryGetValue(id, out var all)) all = _ended[id] = [];
        all.RemoveAll(t => Now - t > 60_000);
        all.Add(Now);
        return all.Count > 2;
    }

    private bool _asksStuck;
    /// <summary>The browser says that the page takes no keys. One that is only busy answers after all.</summary>
    private async void Unresponsive(WebView2 view, WebApp app)
    {
        if (_asksStuck || View != view || _aside || InTrouble || OnlyFilm) return;
        _asksStuck = true;
        try
        {
            if (await Answers(view) || await Answers(view) || View != view || _aside || InTrouble) return;
            Fails(view, app, "the page doesn't answer", _trips.GetValueOrDefault(app.Id)?.To, _ => PageTrouble.Stuck);
        }
        finally { _asksStuck = false; }
    }

    /// <summary>The page is there, but its service can't be reached any more, so nothing of what belongs on it is.</summary>
    private void Empty(WebView2 view, WebApp app)
    {
        if (_broken is { Arrives: false, Trying: false }) return;
        Fails(view, app, "the page came without its titles", _trips.GetValueOrDefault(app.Id)?.To, internet => PageTroubles.Of("Unknown", 0, internet, false), empty: true);
    }

#if DEBUG
    internal string DescribeTrouble() => _broken is { } b ? $"trouble {b.What} ({b.Error}) tries={b.Tries} trying={b.Trying} due={(b.Due - Now) / 1000} s seen={b.Seen}: {_trouble?.Describe()}" : "no trouble";
#endif
}
