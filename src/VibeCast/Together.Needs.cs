using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// What everybody in the party should have: the host chooses it, each VibeCast looks what is there of it and says so, and leads its own person
/// through what is missing. Only that is told, never a sign-in, and everybody uses their own.
/// </summary>
public sealed partial class Together
{
    private const int CheckMs = 5000, PlexMs = 20_000;
    private readonly DispatcherTimer _check = new() { Interval = TimeSpan.FromMilliseconds(CheckMs) };
    private readonly HashSet<string> _vouched = []; // Services that don't tell, and somebody said they are signed in.
    private List<PartyHas>? _has, _saidHas; // What is here, and what the server was told.
    private PlexInvitation? _call;
    private string _looked = "";
    private bool _checking, _checkAgain, _greeted, _plexNow;
    private long _plexAt = -PlexMs;
    private (string App, string Says)? _busy;

    private void StartNeeds()
    {
        _check.Tick += (_, _) => Check();
        _window.Plugins.Changed += () => { if (Party?.Needs is { Count: > 0 }) { Check(); Changed?.Invoke(); } };
    }

    // ---- What the host can ask for ----

    /// <summary>The server keeps it. An older one can't.</summary>
    internal bool Prepares => There && _link.State!.Prepares;
    internal bool MayBegin => Prepares && Party is null && _link.May.Host;

    /// <summary>Something that everybody could have, and whether it is here.</summary>
    internal sealed record Wanted(PartyNeed Need, string Is);

    internal static string NameOf(string app) => app == PartyItem.Game ? "Retro games" : AppLook.All.FirstOrDefault(l => (l.App?.Id ?? PartyPlaces.Plex) == app)?.Name ?? app;

    /// <summary>All that can be asked for, first what is here.</summary>
    internal async Task<List<Wanted>> Offers()
    {
        var web = await _window.WebSignIns();
        var own = await _window.OwnPlexAsync();
        var all = PartyNeed.Apps.Select(app => app switch
        {
            PartyPlaces.Plex => new Wanted(new(app, own?.Name is { Length: > 0 } name ? name : "Plex") { Key = _window.HasPlex ? _window.PlexId : null }, _window.HasPlex ? HasIs.Ready : HasIs.SignIn),
            PartyItem.Game => new(new(app, NameOf(app)), Games()),
            _ => new(new(app, NameOf(app)), Web(app, web)),
        }).ToList();
        _ownsPlex = own is not null;
        return [.. all.OrderBy(o => o.Is switch { HasIs.Ready => 0, HasIs.Unsure or HasIs.Unknown => 1, _ => 2 })];
    }
    private bool? _ownsPlex;

    /// <summary>What is chosen before anybody has chosen: what costs nobody anything. A paid service is for the host to ask for.</summary>
    internal bool Suggested(Wanted o) => _window.Settings.PartyNeeds is { } last ? last.Contains(o.Need.App) : o.Is == HasIs.Ready && (o.Need.App == PartyItem.Game || o.Need.App == PartyPlaces.Plex && _ownsPlex == true);

    /// <summary>The host says what everybody should have. Without a party this starts one.</summary>
    internal async Task<bool> SetNeeds(List<PartyNeed> needs)
    {
        _window.Settings.PartyNeeds = [.. needs.Select(n => n.App)];
        _window.Settings.Save();
        return await Try(new(PartyDo.Needs) { Needs = needs });
    }

    /// <summary>A party that began in another way, such as from within a film, takes what was chosen the last time.</summary>
    private async void AsLastTime(string party)
    {
        if (_window.Settings.PartyNeeds is not { Count: > 0 } last) return;
        var needs = (await Offers()).Select(o => o.Need).Where(n => last.Contains(n.App)).ToList();
        if (Host && Party is { Needs.Count: 0 } p && p.Id == party) await Try(new(PartyDo.Needs) { Needs = needs });
    }

    /// <summary>
    /// Somebody can't open a film of the host's own Plex server, and nobody had asked for Plex. From now on the party does, so that they see what to do
    /// and the host can add them. Only once in a party, for the host may take it out again. It shares nothing: that is for the host to press.
    /// </summary>
    private async void AskForPlex()
    {
        if (Party is not { Needs: { } needs, Now.Item.App: PartyPlaces.Plex } party || _plexAsked == party.Id || needs.Exists(n => n.App == PartyPlaces.Plex)) return;
        _plexAsked = party.Id;
        var plex = (await Offers()).Find(o => o.Need.App == PartyPlaces.Plex && o.Is == HasIs.Ready)?.Need;
        if (plex is null || _ownsPlex != true || !Host || Party is not { Needs: { } now } still || still.Id != party.Id || now.Exists(n => n.App == PartyPlaces.Plex)) return;
        await Try(new(PartyDo.Needs) { Needs = [.. now, plex] });
    }
    private string? _plexAsked;

    // ---- What is here ----

    private string Games() => _window.Plugins.Installed.All(m => m.Id != PartyItem.Game) ? HasIs.Missing
        : !_window.Plugins.IsOn(PartyItem.Game) ? HasIs.Off
        : _window.Plugins.Apps.Any(a => a.Id == PartyItem.Game && a.Join is not null) ? HasIs.Ready : HasIs.Update;

    private string Web(string app, Dictionary<string, SignInStatus>? all) => all?.GetValueOrDefault(app)?.State switch
    {
        SignInState.SignedIn => HasIs.Ready, SignInState.SignedOut => HasIs.SignIn, SignInState.Unknown => _vouched.Contains(app) ? HasIs.Ready : HasIs.Unsure, _ => HasIs.Unknown,
    };

    /// <summary>What this VibeCast does with one of them right now, such as installing it.</summary>
    internal string? BusyWith(string app) => _busy is { } b && b.App == app ? _window.Plugins.Fetching is { } f && app == PartyItem.Game ? $"Installing {f.Share:P0}" : b.Says : null;

    /// <summary>How it stands with this here.</summary>
    internal string MineIs(string app) => _has?.Find(h => h.App == app)?.Is ?? HasIs.Unknown;
    internal string IsOf(string who, string app) => who == Me ? MineIs(app) : Party is { } p ? HasIs.Of(p, who, app) : HasIs.Unknown;
    internal List<PartyNeed> LackingOf(string who) => Party is not { } p ? [] : who == Me ? p.Needs?.Where(n => HasIs.Lacks(MineIs(n.App))).ToList() ?? [] : HasIs.Lacking(p, who);
    /// <summary>What the person here still has to do, and as the host what others wait for them to do.</summary>
    internal int ToDo => LackingOf(Me).Count + (Host ? Party!.Members.Count(MayAddToPlex) : 0);
    internal string NeedsSummary => Party is { } p ? HasIs.Summary(p, Me, Name) : "";

    /// <summary>Looks again at once, also at plex.tv.</summary>
    internal void CheckNow() { _plexNow = true; Check(); }

    private async void Check()
    {
        if (_checking) { _checkAgain = true; return; }
        _checking = true;
        try
        {
            do
            {
                _checkAgain = false;
                if (Party is not { Needs: { } needs } party) return;
                var time = Environment.TickCount64;
                var web = needs.Exists(n => SignInSites.Of(n.App) is not null) ? await _window.WebSignIns() : null;
                var plex = _has?.Find(h => h.App == PartyPlaces.Plex);
                if (needs.Find(n => n.App == PartyPlaces.Plex) is { } server && (_plexNow || plex is null || time - _plexAt >= PlexMs || plex.Is == HasIs.Ready != (_window.HasPlex && _window.PlexId == server.Key)))
                {
                    (_plexNow, _plexAt) = (false, time);
                    try
                    {
                        var how = await _window.PlexForParty(server, default);
                        (plex, _call) = (new(PartyPlaces.Plex, how.Is) { Account = how.Is is HasIs.Access or HasIs.Accept ? how.Account : null }, how.Invitation);
                    }
                    catch (Exception e) when (Errors.IsNetwork(e)) { plex ??= new(PartyPlaces.Plex, HasIs.Unknown); }
                }
                if (Party?.Id != party.Id) { _checkAgain = true; continue; }
                Take([.. needs.Select(n => n.App switch { PartyPlaces.Plex => plex!, PartyItem.Game => new(n.App, Games()), _ => new PartyHas(n.App, Web(n.App, web)) })]);
            }
            while (_checkAgain);
        }
        finally { _checking = false; }
    }

    private void Take(List<PartyHas> now)
    {
        var before = _has;
        if (before is null || !before.SequenceEqual(now))
        {
            _has = now;
            foreach (var h in now)
                if (!SetupShown && h.Is == HasIs.Ready && before?.Find(b => b.App == h.App) is { } b && HasIs.Lacks(b.Is))
                    Tell(null, $"{NameOf(h.App)} is ready", LackingOf(Me) is { Count: > 0 } more ? $"Next: {HasIs.List([.. more.Select(HasIs.Short)])}." : "You have everything for this party.", LackingOf(Me).Count > 0 ? SetUp : null);
            Changed?.Invoke();
        }
        Signed(now);
        if (_saidHas is null || !_saidHas.SequenceEqual(now)) { _saidHas = now; Say(now); }
        if (_greeted) return;
        _greeted = true;
        if (LackingOf(Me) is { Count: > 0 } lacking) Offered(lacking);
    }

    private async void Say(List<PartyHas> now)
    {
        if (await _link.Ask(c => c.Party(new(PartyDo.Has) { Has = now })) is not null && ReferenceEquals(_saidHas, now)) _saidHas = null; // The next look says it again.
    }

    /// <summary>Somebody who has just joined sees what is missing: on its page when nothing is in the way, and otherwise in a note.</summary>
    private void Offered(List<PartyNeed> lacking)
    {
        if (!Host && Party?.Now is null && _window.Shows && !SetupShown && !_window.Escape.Quick) { OpenSetup(); return; }
        if (SetupShown) return;
        Tell(Party!.Host, lacking.Count == 1 ? $"This party uses {HasIs.Short(lacking[0])}" : $"{lacking.Count} things to set up", lacking.Count == 1 ? HasIs.Say(MineIs(lacking[0].App)) : HasIs.List([.. lacking.Select(HasIs.Short)]), SetUp);
    }

    /// <summary>Its page is open, which says all of it already.</summary>
    private bool SetupShown => _window.PagesVisible && _window.Page is PartySetupScreen;
    private NoteAct SetUp => new("Set up", OpenSetup, () => LackingOf(Me).Count > 0);

    /// <summary>The page, or over a film the same as a menu.</summary>
    internal void OpenSetup()
    {
        if (Party is not { Needs: not null }) return;
        if (!_window.Shows) { Over(SetupItems, "Party setup"); CheckNow(); return; }
        CloseMenu();
        if (_window.Page is not PartySetupScreen) _window.Open(new PartySetupScreen(_window));
    }

    // ---- What changes at the server ----

    private string? _needsOf;
    /// <summary>After each word of the server.</summary>
    private void NeedsChanged(ServerState? old, Party? now)
    {
        var was = old?.Party;
        if (now?.Id != _needsOf) (_needsOf, _has, _saidHas, _call, _greeted, _looked) = (now?.Id, null, null, null, false, "");
        if (now is null) { _check.Stop(); _busy = null; _window.OwnPlexAgain(); return; }
        if (now.Needs is null) { _check.Stop(); return; }
        if (old is not null && was is null && now.Host == Me && now.Needs.Count == 0 && now.Members.Count == 1 && !_starting) AsLastTime(now.Id);
        _check.IsEnabled = now.Needs.Count > 0;
        var wanted = string.Join('|', now.Needs);
        if (now.Needs.Count > 0 && wanted != _looked)
        {
            if (_looked.Length > 0) (_greeted, _has) = (now.Host == Me, null); // The host asks for something else now.
            _looked = wanted;
            CheckNow();
        }
        // The server forgot it, as after somebody came back.
        else if (_saidHas is not null && now.Kits?.Exists(k => k.Who == Me) == false) { _saidHas = null; Check(); }
        if (was?.Id != now.Id || was is null) return;
        if (now.Shared?.Contains(Me) == true && was.Shared?.Contains(Me) != true)
        {
            if (!SetupShown) Tell(now.Host, $"{Name(now.Host)} shared a Plex server with you", "Accept the invitation to watch from it.", new("Set up", OpenSetup));
            CheckNow();
        }
        if (now.Host != Me || SetupShown) return;
        foreach (var m in now.Members.Where(m => m != Me))
        {
            if (MayAddToPlex(m) && HasIs.Of(was, m, PartyPlaces.Plex) != HasIs.Access) Tell(m, $"{Name(m)} needs your Plex server", "Choose which libraries to share.", new($"Add {Name(m)}", () => AddToPlex(m), () => MayAddToPlex(m)));
            else if (now.Needs.Count > 0 && HasIs.Complete(now, m) && !HasIs.Complete(was, m) && was.Kits?.Exists(k => k.Who == m) == true) Tell(m, $"{Name(m)} has everything", "");
        }
    }

    /// <summary>The page that starts a party is about to say what is needed, so the choice of the last time doesn't count.</summary>
    internal bool Starting { set => _starting = value; }
    private bool _starting;

    // ---- The steps ----

    /// <summary>What a press does about something that is missing here. Null when there is nothing to do.</summary>
    internal (string Label, string Help, Action Do)? Step(PartyNeed need)
    {
        var host = Party is { } p ? Name(p.Host) : "";
        return (need.App, MineIs(need.App)) switch
        {
            (_, HasIs.Ready) => null,
            (PartyPlaces.Plex, HasIs.SignIn) => ("Sign in", "Sign in with your own Plex account. A free one is enough.", () => { CloseMenu(); _window.SignInForParty(() => { CheckNow(); OpenSetup(); }); }),
            (PartyPlaces.Plex, HasIs.Access) when Host => null,
            (PartyPlaces.Plex, HasIs.Access) => ("Check again", _has?.Find(h => h.App == need.App)?.Account is { } name ? $"{host} has to share it with you. {host} sees your Plex username, {name}, for that." : $"{host} has to share it with you at app.plex.tv, because your Plex profile has no username.", CheckNow),
            (PartyPlaces.Plex, HasIs.Accept) => ("Accept invitation", $"{_call?.From} shares {need.Name} with you on Plex. VibeCast uses it during this party.", Accept),
            (PartyPlaces.Plex, HasIs.Switch) => ("Use this server", $"You can use {need.Name}. VibeCast switches back to your own server after the party.", () => UsePlex(need)),
            (PartyItem.Game, HasIs.Missing) => ("Install", "Installs the free Retro games plugin. You don't need the games themselves.", () => Fetch(need.App)),
            (PartyItem.Game, HasIs.Update) => ("Update", "Joining games needs a newer version of the plugin.", () => Fetch(need.App)),
            (PartyItem.Game, HasIs.Off) => ("Turn on", "The plugin is installed but turned off.", () => { _window.Plugins.Turn(need.App, true); Check(); }),
            (PartyItem.Game or PartyPlaces.Plex, _) => ("Check again", "Couldn't check this. Check the internet connection.", CheckNow),
            (_, HasIs.Unsure) => ("Open", $"{need.Name} doesn't show whether you're signed in. Open it to check.", () => Over(() => Unsure(need), need.Name)),
            (_, HasIs.SignIn) => ("Sign in", $"Sign in with your own {need.Name} account, then return to the party.", () => { _signing = need.App; OpenApp(need.App); }),
            _ => ("Check again", "Couldn't check this.", CheckNow),
        };
    }

    private void OpenApp(string app)
    {
        CloseMenu();
        if (WebApp.All.FirstOrDefault(a => a.Id == app) is { } web) _window.SwitchTo(web);
    }

    private IEnumerable<MenuItem> Unsure(PartyNeed need) =>
    [
        new($"Open {need.Name}", () => OpenApp(need.App), Then.Leave) { Icon = MenuIcons.Screen, Help = "Check that you're signed in, then return to the party." },
        new("I'm signed in", () => { _vouched.Add(need.App); Check(); }) { Icon = MenuIcons.Check, Help = $"Shows the party that you have {need.Name}." },
    ];

    private async void Fetch(string app)
    {
        if (_busy is not null) return;
        _busy = (app, "Installing…");
        Changed?.Invoke();
        await _window.Plugins.Refresh();
        var wrong = await _window.Plugins.Add(app);
        _busy = null;
        if (wrong is not null) Tell(null, "Couldn't install Retro games", wrong);
        else if (Games() == HasIs.Update) Tell(null, "Restart VibeCast to finish", "The new version of Retro games starts with it.", new("Restart", _window.Restart));
        Check();
        Changed?.Invoke();
    }

    /// <summary>Accepts the host's invitation, as whoever sits here has just asked for, and uses that server.</summary>
    private async void Accept()
    {
        if (_busy is not null || _call is not { } call || _window.Sharing() is not { } sharing || Party?.Needs?.Find(n => n.App == PartyPlaces.Plex) is not { } need) return;
        _busy = (PartyPlaces.Plex, "Accepting…");
        Changed?.Invoke();
        try { await sharing.AcceptAsync(call); }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            _busy = null;
            Tell(null, "Couldn't accept the invitation", PlexSharing.Why((e as System.Net.Http.HttpRequestException)?.StatusCode));
            CheckNow();
            Changed?.Invoke();
            return;
        }
        _busy = null;
        UsePlex(need);
    }

    private async void UsePlex(PartyNeed need)
    {
        if (_busy is not null || need.Key is not { } server) return;
        _busy = (PartyPlaces.Plex, "Connecting…");
        Changed?.Invoke();
        var page = _window.Page is PartySetupScreen;
        var works = false;
        try { works = await _window.UsePlexForParty(server); }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
        _busy = null;
        if (!works) Tell(null, $"Can't reach {need.Name}", "Check that the server is turned on, then try again.");
        CheckNow();
        Changed?.Invoke();
        if (page && _window.Shows && Party?.Now is null) OpenSetup(); // Another server closes all pages.
    }

    // ---- The host adds somebody to Plex ----

    /// <summary>They wait for the host to share the server, and the host is its owner.</summary>
    internal bool MayAddToPlex(string who) => Host && who != Me && Party is { } p && p.Shared?.Contains(who) != true && HasIs.Of(p, who, PartyPlaces.Plex) == HasIs.Access && AccountOf(who) is not null && _ownsPlex != false
        && p.Needs?.Find(n => n.App == PartyPlaces.Plex)?.Key is { } server && server == _window.PlexId;
    private string? AccountOf(string who) => Party?.Kits?.Find(k => k.Who == who)?.Has.Find(h => h.App == PartyPlaces.Plex)?.Account;

    /// <summary>Shows what they would get. Nothing is shared before the owner presses Send invitation there.</summary>
    internal async void AddToPlex(string who)
    {
        if (_adding || AccountOf(who) is not { } account) return;
        _adding = true;
        try
        {
            if (await _window.OwnPlexAsync() is not { } server)
            {
                _ownsPlex = false;
                Tell(null, "Can't share this Plex server", "Only its owner can, while signed in here.");
                Changed?.Invoke();
                return;
            }
            _ownsPlex = true;
            if (_window.Sharing() is not { } sharing) { Tell(null, "Can't share this Plex server", "Test copies never share a real one."); return; }
            var (guests, shelves) = (await sharing.GuestsAsync(server.ClientIdentifier), (await sharing.LibrariesAsync(server.ClientIdentifier)).Where(l => l.IsVideo).ToList());
            if (guests.Find(g => string.Equals(g.Username, account, StringComparison.OrdinalIgnoreCase)) is { } already)
            {
                await Try(new(PartyDo.Shared, who));
                Tell(who, already.Accepted ? $"{Name(who)} already has access" : $"{Name(who)} is already invited", already.Accepted ? "Their VibeCast checks again now." : "They can accept the invitation in Party setup.");
                return;
            }
            if (shelves.Count == 0) { Tell(null, "No libraries to share", "This server has no films or series."); return; }
            // Personal videos are only shared when the owner turns them on.
            var known = (await _window.Server.GetLibrariesAsync()).Where(KnownTitles.Has).Select(l => l.Title).ToHashSet();
            var chosen = shelves.Where(l => known.Contains(l.Title)).Select(l => l.Id).ToHashSet();
            Over(() => ShareItems(who, account, server, shelves, chosen, sharing), $"Add {Name(who)} to Plex");
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { Tell(null, "Couldn't open Plex sharing", PlexSharing.Why((e as System.Net.Http.HttpRequestException)?.StatusCode)); }
        finally { _adding = false; }
    }
    private bool _adding;

    private IEnumerable<MenuItem> ShareItems(string who, string account, PlexResource server, List<PlexShelf> shelves, HashSet<long> chosen, PlexSharing sharing)
    {
        yield return new("Plex account", () => { }, Then.Stay) { Icon = MenuIcons.Person, Value = () => account, Help = $"{Name(who)} is signed in to Plex with this username." };
        yield return MenuItem.Heading($"Libraries on {server.Name}");
        foreach (var l in shelves)
            yield return new(l.Title, () => { if (!chosen.Remove(l.Id)) chosen.Add(l.Id); }, Then.Stay) { Icon = MenuIcons.Film, On = () => chosen.Contains(l.Id), Help = $"When on, {Name(who)} can watch everything in this library." };
        yield return MenuItem.Heading("Invitation");
        yield return new("Send invitation", () => Share(who, account, server, [.. shelves.Where(l => chosen.Contains(l.Id))], sharing))
        {
            Icon = MenuIcons.Mail, Value = () => chosen.Count == 1 ? "1 library" : $"{chosen.Count} libraries",
            Help = $"{account} keeps access after the party, without downloads. To remove it, open Manage Library Access at app.plex.tv.",
        };
        yield return new("Cancel", () => { }) { Icon = MenuIcons.Previous };
    }

    private async void Share(string who, string account, PlexResource server, List<PlexShelf> libraries, PlexSharing sharing)
    {
        if (_adding) return;
        if (libraries.Count == 0) { Tell(null, "No library chosen", "Turn on at least one library to share."); return; }
        if (Party?.Members.Contains(who) != true || AccountOf(who) != account) { Tell(null, "Invitation not sent", "They are no longer in the party."); return; }
        _adding = true;
        try
        {
            await sharing.ShareAsync(server.ClientIdentifier, account, [.. libraries.Select(l => l.Id)]);
            Tell(who, $"Plex invitation sent to {Name(who)}", HasIs.List([.. libraries.Select(l => l.Title)]));
            await Try(new(PartyDo.Shared, who));
        }
        catch (Exception e) when (Errors.IsNetwork(e) || e is InvalidOperationException) { Tell(null, "Couldn't send the invitation", e is InvalidOperationException ? "Test copies never share a real server." : PlexSharing.Why((e as System.Net.Http.HttpRequestException)?.StatusCode)); }
        finally { _adding = false; }
        Changed?.Invoke();
    }

    // ---- As a menu, over a film ----

    private IEnumerable<MenuItem> SetupItems()
    {
        if (Party is not { Needs: { } needs } party) yield break;
        if (needs.Count > 0) yield return MenuItem.Heading("You");
        foreach (var n in needs.OrderByDescending(n => HasIs.Lacks(MineIs(n.App))))
        {
            var step = Step(n);
            yield return new(HasIs.Short(n), () => Step(n)?.Do(), Then.Stay)
            {
                Icon = HasIs.Lacks(MineIs(n.App)) ? MenuIcons.Plus : MineIs(n.App) == HasIs.Ready ? MenuIcons.Check : MenuIcons.About,
                Value = () => BusyWith(n.App) ?? (Step(n) is { } s && MineIs(n.App) != HasIs.Access ? s.Label : HasIs.Say(MineIs(n.App))), Help = step?.Help ?? "You're all set.",
            };
        }
        var others = party.Members.Where(m => m != Me).ToList();
        if (others.Count > 0 && needs.Count > 0) yield return MenuItem.Heading("Others");
        if (needs.Count > 0)
            foreach (var m in others)
                yield return new(Name(m), () => { if (MayAddToPlex(m)) AddToPlex(m); }, Then.Stay) { Icon = MenuIcons.Person, Value = () => MayAddToPlex(m) ? "Add to Plex" : Standing(m), Help = Detail(m) };
        if (!Host) yield break;
        yield return MenuItem.Heading("What everyone should have");
        foreach (var line in Wants()) yield return line;
    }

    /// <summary>The switches of the host for what is needed.</summary>
    internal IEnumerable<MenuItem> Wants()
    {
        foreach (var app in PartyNeed.Apps)
            yield return new(NameOf(app), () => Toggle(app), Then.Stay) { Icon = app == PartyItem.Game ? MenuIcons.Pad : MenuIcons.Screen, On = () => Party?.Needs?.Exists(n => n.App == app) == true, Help = "When on, VibeCast helps everyone set this up." };
    }

    /// <summary>Invites somebody, without a note of its own.</summary>
    internal Task<bool> Bring(string who) => Try(new(PartyDo.Invite, who));

    private async void Toggle(string app)
    {
        if (Party?.Needs is not { } needs) return;
        if (needs.Exists(n => n.App == app)) await SetNeeds([.. needs.Where(n => n.App != app)]);
        else if ((await Offers()).Find(o => o.Need.App == app) is { } offer) await SetNeeds([.. needs, offer.Need]);
    }

    /// <summary>In a few words, whether somebody has everything.</summary>
    internal string Standing(string who) => Party is not { Needs.Count: > 0 } p ? ""
        : LackingOf(who) is { Count: > 0 } lacks ? $"Needs {HasIs.List([.. lacks.Select(HasIs.Short)])}"
        : p.Needs!.TrueForAll(n => IsOf(who, n.App) == HasIs.Ready) ? "Ready" : p.Kits?.Exists(k => k.Who == who) == true ? "Can't tell" : "Checking…";

    private string Detail(string who) => string.Join("  ·  ", Party?.Needs?.Select(n => $"{HasIs.Short(n)}: {HasIs.Say(HasIs.Of(Party, who, n.App))}") ?? []);
}
