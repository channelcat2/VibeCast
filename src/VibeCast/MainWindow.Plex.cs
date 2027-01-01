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

/// <summary>Signing in to Plex, and who is watching.</summary>
public sealed partial class MainWindow
{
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
            if (servers.Count == 0 && Connecting.Wants(Connects.Plex) && Connecting.Line(Connects.Plex) is { Name: { } shared }) { Problem($"Waiting for {shared}", "It connects by itself once its owner's VibeCast is open. You don't need to do anything."); return; }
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

    private string? _refused; // The server that said so last.
    private async void Use(string uri, string token, string id)
    {
        Server = new PlexServer(_http, Settings.ClientId, uri, token)
        {
            ChosenLanguage = title => Settings.Spoken.GetValueOrDefault($"{id}/{title}"),
            LanguageChosen = (title, language) => { Settings.Spoken = new(Settings.Spoken) { [$"{id}/{title}"] = language }; SaveSoon(); }, // Another one, for it is read from other threads.
        };
        Images = new ImageLoader(Server, id);
        Titles = new Titles(Server);
        List<PlexDirectory> libraries;
        var ct = _connecting.Token;
        try { libraries = await Server.GetLibrariesAsync(); }
        catch (Exception e) when (ct.IsCancellationRequested && Errors.IsNetwork(e)) { return; }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            // Its owner may no longer share it. That is no reason to sign out of Plex: plex.tv says which servers there still are.
            if (_refused == id) { SignOut(); return; }
            _refused = id;
            (Settings.ServerId, Settings.ServerUri, Settings.ProtectedServerToken) = (null, null, null);
            Settings.Save();
            Connect();
            return;
        }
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
        (_connected, _refused) = (true, null);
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
}
