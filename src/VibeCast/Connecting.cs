using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What somebody said to what the owner of their server shares, and how far it got. Each person who uses this VibeCast has their own.</summary>
public sealed class ConnectChoice
{
    /// <summary>The server and the person there whom this is about.</summary>
    public string Who { get; set; } = "";
    /// <summary>What was offered already, so that nobody is asked twice, and what they wanted of it.</summary>
    public List<string> Seen { get; set; } = [];
    public List<string> Yes { get; set; } = [];
    /// <summary>The plugins that may be installed from the server, because that was said before they chose Connect.</summary>
    public List<string> Installs { get; set; } = [];
    /// <summary>Those of them where it was said too that the copy from VibeCast's public list is replaced.</summary>
    public List<string> Replaces { get; set; } = [];
    /// <summary>The Plex account it was asked for.</summary>
    public string? Account { get; set; }
    /// <summary>The Plex server of the owner, once it was there, and the one that was in use before they chose it.</summary>
    public string? Used { get; set; }
    public string? Back { get; set; }
}

/// <summary>
/// Connects whoever uses this VibeCast to what their server's owner shares, their Plex server and what their plugins offer, after one press and then by itself. On the VibeCast of the
/// owner it gives these and takes them back, as the server says. The sign-ins of the owner never leave it: a member gets a share of their own, or a credential that the plugin made for them.
/// </summary>
internal sealed class Connecting
{
    private readonly MainWindow _window;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool _busy, _giving;
    private DateTime _plexNext, _giveNext, _listNext;
    private int _plexTries;
    /// <summary>When a plugin's is tried again, by kind, and how often it was in vain.</summary>
    private readonly Dictionary<string, (DateTime Next, int Tries)> _wait = [];
    /// <summary>What opens the credential that was asked for. Only here, so after a restart another one is asked for.</summary>
    private readonly Dictionary<string, System.Security.Cryptography.ECDiffieHellman> _keys = [];
    private (string Token, List<PlexResource> Own, DateTime Until)? _owned;
    /// <summary>What holds it up here, by kind.</summary>
    private readonly Dictionary<string, string> _says = [];

    /// <summary>It got further, or something holds it up.</summary>
    public event Action? Changed;

    public Connecting(MainWindow window)
    {
        _window = window;
        _tick.Tick += (_, _) => Look();
        Link.Changed += Look;
        _tick.Start();
    }
    public void Stop() => _tick.Stop();

    private ServerLink Link => _window.Link;
    private Settings Settings => _window.Settings;
    /// <summary>Null from an older server, without one, and while whoever is here can't use it.</summary>
    private ConnectState? State => Link is { Online: true, Me: not null, State: { Closed: null, Connect: { } c } } ? Connects.Shown(c) : null;
    public ConnectLine? Line(string kind) => State?.Of(kind);
    /// <summary>Whoever is here owns the server, and can share through it.</summary>
    public bool Shares => State is not null && Link.Me!.Owner;
    public IEnumerable<string> Mine => State?.Mine.Select(l => l.Kind) ?? [];
    public bool Any => State is { Mine.Count: > 0 };

    private ConnectChoice Choice
    {
        get
        {
            var who = $"{Link.Id}/{Link.Me!.Id}";
            return Settings.Connect is { } c && c.Who == who ? c : Settings.Connect = new() { Who = who };
        }
    }

    /// <summary>What the plugin calls it.</summary>
    public string NameOf(string kind) => kind == Connects.Plex ? "Plex" : Line(kind)?.Name ?? Access(kind)?.Offer.Name ?? _window.Plugins.NameOf(Connects.PluginOf(kind));
    public IServerAccess? Access(string kind) => _window.Plugins.Accesses.FirstOrDefault(a => a.Kind == kind).Access;
    /// <summary>What plugins here can share, as far as that is shown.</summary>
    public IEnumerable<string> Offers => Connects.Plugins ? _window.Plugins.Accesses.Select(a => a.Kind) : [];
    public string PluginName(string kind) => _window.Plugins.NameOf(Connects.PluginOf(kind));
    public string Owner => Link.People.FirstOrDefault(p => p.Owner)?.Name ?? "The server owner";

    // ---- For whoever gets it ----

    /// <summary>It is in use here, however it got here.</summary>
    private bool Has(ConnectLine l) => l.Kind == Connects.Plex ? _window.HasPlex && _window.PlexId == l.Key
        : Access(l.Kind) is { } a && (a.Own || a.From == Link.Id);
    /// <summary>The plugin for it is here, from this server. One from anywhere else isn't used for what the server gives.</summary>
    private bool Here(string kind) => kind == Connects.Plex || _window.Plugins.Installed.Any(p => p.Id == Connects.PluginOf(kind)) && _window.Plugins.CameFrom(Connects.PluginOf(kind), Link.Id);
    /// <summary>What Connect would install, for the screen, or null. It has to be read before anything of a server is installed.</summary>
    public string? Installs(string kind) => Here(kind) ? null : (_window.Plugins.Installed.Any(p => p.Id == Connects.PluginOf(kind))
        ? $"This replaces your {PluginName(kind)} plugin with the one from {Link.Title}." : $"This installs the {PluginName(kind)} plugin from {Link.Title}.")
        + " Plugins have full access to this PC, so only connect if you trust its owner.";
    private bool Obtainable(string kind) => Here(kind) || Served(Connects.PluginOf(kind));
    /// <summary>This server has it. Nothing is installed from anywhere else because somebody's server offers it.</summary>
    private bool Served(string plugin) => _window.Plugins.Offers(plugin, Link.Id);
    /// <summary>Installs it from this server. Gives why it didn't work, or null.</summary>
    private async Task<string?> Fetch(string plugin) => Link.Id is { } server
        ? await _window.Plugins.AddServed(plugin, server, Choice.Replaces.Contains(plugin) || _window.Plugins.Installed.All(p => p.Id != plugin))
        : "VibeCast isn't connected to this server any more.";

    /// <summary>What they haven't been asked about yet.</summary>
    public List<ConnectLine> News => State?.Mine.Where(l => !Choice.Seen.Contains(l.Kind) && !Has(l) && Obtainable(l.Kind)).ToList() ?? [];
    public bool Wants(string kind) => State is not null && Choice.Yes.Contains(kind);

    /// <summary>What they answered. Nothing is asked of the server before this.</summary>
    public void Answer(IEnumerable<string> kinds, bool yes)
    {
        if (State is null) return;
        var c = Choice;
        foreach (var k in kinds)
        {
            if (!c.Seen.Contains(k)) c.Seen.Add(k);
            c.Yes.Remove(k);
            if (yes) c.Yes.Add(k);
            if (k == Connects.Plex) continue;
            var plugin = Connects.PluginOf(k);
            c.Installs.Remove(plugin);
            c.Replaces.Remove(plugin);
            if (yes && !Here(k)) c.Installs.Add(plugin);
            if (yes && !Here(k) && _window.Plugins.Installed.Any(p => p.Id == plugin)) c.Replaces.Add(plugin); // As Installs says.
            _says.Remove(k);
        }
        Settings.Save();
        (_plexNext, _plexTries) = (default, 0);
        _wait.Clear();
        Changed?.Invoke();
        if (yes && c.Yes.Contains(Connects.Plex) && !_window.PlexSignedIn) _window.SignInToShared(Look); else Look();
    }

    /// <summary>They don't want it any more, so the owner's VibeCast takes it back.</summary>
    public async void GiveUp(string kind)
    {
        if (State is null) return;
        if (kind == Connects.Plex) Back();
        Answer([kind], false);
        (Choice.Account, Choice.Used) = kind == Connects.Plex ? (null, null) : (Choice.Account, Choice.Used);
        Settings.Save();
        if (await Link.Ask(c => c.GiveUp(kind)) is { } wrong) Tell($"Couldn't disconnect {NameOf(kind)}", wrong);
    }

    /// <summary>They said that they don't want it. It can still be there until the owner's VibeCast takes it back.</summary>
    private bool Refused(string kind) => Choice.Seen.Contains(kind) && !Wants(kind);

    /// <summary>How it stands, for the settings.</summary>
    public string Short(string kind) => Line(kind) is not { } l ? "Not available" : Has(l) && !Refused(kind) ? "Connected" : !Wants(kind) ? "Not connected" : _says.ContainsKey(kind) || l.Is == Connects.Failed ? "Not connected yet"
        : kind == Connects.Plex && Choice.Used == l.Key ? "Ready" : "Connecting";
    public string Detail(string kind)
    {
        if (Line(kind) is not { } l) return "";
        var what = kind == Connects.Plex ? $"{l.Name}, the Plex server of {Owner}." : l.Ask ?? $"{Owner} shares this with you.";
        return !Wants(kind) || Has(l) ? what : _says.GetValueOrDefault(kind) is { } held ? $"{what}\n\n{held}"
            : l.Is switch { Connects.Failed => $"{what}\n\n{l.Why}", Connects.Waits => $"{what}\n\nThis connects by itself when VibeCast is open at {Owner}'s. You don't need to do anything.", _ => what };
    }

    private void Say(string kind, string? what)
    {
        if (_says.GetValueOrDefault(kind) == what) return;
        if (what is null) _says.Remove(kind); else _says[kind] = what;
        Changed?.Invoke();
    }
    private void Tell(string title, string text, NoteAct? act = null) => _window.Together.Note.Show(null, title, text, MenuIcons.Plugin, act);

    /// <summary>Learns which plugins there are, when something is offered that needs one.</summary>
    public async Task Prepare()
    {
        if (DateTime.UtcNow < _listNext || State?.Mine.Exists(l => !Obtainable(l.Kind)) != true) return;
        _listNext = DateTime.UtcNow.AddMinutes(10);
        await _window.Plugins.Refresh();
    }

    public async void Look()
    {
        _ = Give();
        if (_busy || _window.Closing_) return;
        _busy = true;
        try
        {
            Drop();
            if (State is null) return;
            await Plex();
            foreach (var line in State?.Mine.Where(l => l.Kind != Connects.Plex).ToList() ?? []) await Use(line);
            await Prepare();
            // Somebody who was on the server already. Only on the home page, where it covers nothing they are at.
            if (News.Count > 0 && _window.AtRest) _window.Open(new ConnectScreen(_window));
        }
        catch (Exception e) when (Errors.IsNetwork(e) || ServerLink.IsNetwork(e)) { Pause(TimeSpan.FromSeconds(30)); }
        catch (Exception e) when (e is InvalidOperationException) { Pause(TimeSpan.FromMinutes(10)); InputLog.Note($"Connecting: {e.Message}"); }
        finally { _busy = false; }
    }

    private void Pause(TimeSpan time)
    {
        _plexNext = DateTime.UtcNow + time;
        foreach (var l in State?.Mine ?? []) _wait[l.Kind] = (_plexNext, _wait.GetValueOrDefault(l.Kind).Tries);
    }

    /// <summary>10 seconds, then twice as long each time, up to ten minutes.</summary>
    private static DateTime Later(ref int tries) => DateTime.UtcNow.AddSeconds(Math.Min(600, 10 << Math.Min(6, tries++)));

    private async Task Plex()
    {
        if (Line(Connects.Plex) is not { Key: { } key } line || !Wants(Connects.Plex) || DateTime.UtcNow < _plexNext) return;
        var (choice, was) = (Choice, line.Is);
        if (!_window.PlexSignedIn) { Say(Connects.Plex, "Sign in to Plex to use it. A free account is enough."); return; }
        if (await _window.PlexNameAsync(default) is not { Length: > 0 } account)
        {
            Say(Connects.Plex, "This Plex profile has no username, because someone else manages it. Sign in to Plex with an account of your own.");
            _plexNext = Later(ref _plexTries);
            return;
        }
        if (choice != Settings.Connect) return; // Somebody else is here by now.
        if (was == Connects.Offered || !string.Equals(choice.Account, account, StringComparison.OrdinalIgnoreCase))
        {
            if (await Link.Ask(c => c.AskPlex(account)) is { } wrong) { Say(Connects.Plex, wrong); _plexNext = Later(ref _plexTries); return; }
            (choice.Account, choice.Used, _plexTries) = (account, null, 0);
            Settings.Save();
            Say(Connects.Plex, null);
            return; // The server says how it goes on.
        }
        if (was != Connects.Given || choice.Used == key) { if (was != Connects.Given) _plexTries = 0; return; }
        if (!await _window.SeesPlex(key))
        {
            if (_window.Sharing() is not { } sharing) return;
            // Only the one from the owner of this server. Anybody could send one from a Plex server with the same name.
            if (PlexSharing.From(await sharing.InvitationsAsync(), line.Name ?? "", line.From) is { } call) { await sharing.AcceptAsync(call); _plexNext = DateTime.UtcNow.AddSeconds(2); }
            else
            {
                _plexNext = Later(ref _plexTries);
                if (_plexTries > 6) Say(Connects.Plex, $"The invitation to {line.Name} hasn't arrived at Plex. Ask {Owner} to remove your access and allow it again.");
            }
            return;
        }
        Say(Connects.Plex, null);
        if (_window.HasPlex && _window.PlexId != key)
        {
            // They have another Plex server in use, which only they change.
            (choice.Used, _plexTries) = (key, 0);
            Settings.Save();
            Tell($"{line.Name} is ready", "You can now watch this Plex server too.", new($"Use {line.Name}", () => UsePlex(true), () => Line(Connects.Plex)?.Key == key && _window.PlexId != key));
            Changed?.Invoke();
            return;
        }
        if (!_window.HasPlex)
        {
            if (!_window.MayChangePlex) return; // It closes the pages, so not while somebody is at one.
            if (!await _window.UseShared(key)) { Say(Connects.Plex, $"{line.Name} isn't responding. Its owner may have turned it off."); _plexNext = Later(ref _plexTries); return; }
            Tell($"Connected to {line.Name}", "Open Plex on the home page to watch.");
        }
        choice.Used = key;
        Settings.Save();
        Changed?.Invoke();
    }

    /// <summary>Changes between the owner's Plex server and the one that was in use before.</summary>
    public async void UsePlex(bool on)
    {
        if (!on) { Back(); return; }
        if (Line(Connects.Plex) is not { Key: { } key, Name: var name } || _window.PlexId == key) return;
        Choice.Back = _window.PlexId;
        Settings.Save();
        if (!await _window.UseShared(key)) Tell($"Can't reach {name}", "Check that it is turned on, then try again.");
        Changed?.Invoke();
    }
    public bool CanGoBack => State is not null && Choice.Back is not null;
    private void Back()
    {
        if (Choice.Back is not { } own || Line(Connects.Plex)?.Key != _window.PlexId) return;
        Choice.Back = null;
        Settings.Save();
        _ = _window.UseShared(own);
    }

    /// <summary>Gets what a plugin of the owner offers.</summary>
    private async Task Use(ConnectLine line)
    {
        var kind = line.Kind;
        var (next, tries) = _wait.GetValueOrDefault(kind);
        if (!Wants(kind) || DateTime.UtcNow < next || Has(line)) return;
        void Again(DateTime? at = null) => _wait[kind] = (at ?? Later(ref tries), tries);
        // The copy that runs until the restart can be the one from elsewhere. It isn't given anything.
        if (Here(kind) && _window.Plugins.RunsStill(Connects.PluginOf(kind)) is not null) { Again(); Say(kind, $"Restart VibeCast to finish updating {PluginName(kind)}."); return; }
        if ((Here(kind) ? Access(kind) : null) is not { } access)
        {
            // Its plugin isn't here, turned off, or from before it could be shared.
            Again();
            var (plugins, id) = (_window.Plugins, Connects.PluginOf(kind));
            if (plugins.Installed.Any(p => p.Id == id) && !plugins.IsOn(id)) plugins.Turn(id, true);
            if (!Here(kind) || Access(kind) is null)
            {
                // Nobody was told that it would be installed, such as when they removed it since.
                if (!Here(kind) && !Choice.Installs.Contains(id)) { Say(kind, $"The {PluginName(kind)} plugin isn't installed from this server. Disconnect, then connect again to install it."); return; }
                var problem = await Fetch(id);
                if (!Here(kind) || Access(kind) is null) { Say(kind, problem is null ? $"Restart VibeCast to finish updating {PluginName(kind)}." : $"Couldn't install {PluginName(kind)}. {problem}"); return; }
            }
            Choice.Installs.Remove(id);
            Choice.Replaces.Remove(id);
            Settings.Save();
            _wait.Remove(kind);
            Say(kind, null);
            return;
        }
        if (line.Is == Connects.Pass && _keys.TryGetValue(kind, out var key))
        {
            if (Link is not { Client: { } client, Id: { } id }) return;
            var (pass, title, choice) = (await client.TakePass(kind), Link.Title, Choice);
            Again();
            _keys.Remove(kind); // Each is for one credential.
            string? wrong;
            using (key)
                try { wrong = Seals.Open(key, pass, kind) is { } said ? await access.UseAsync(said, id, title) : "The server's answer can't be read. VibeCast tries again."; }
                catch (Exception e) { InputLog.Note($"Connecting: {kind} failed: {e.GetType().Name}"); wrong = $"{PluginName(kind)} isn't responding."; } // The plugin's own, which can be any.
            if (choice != Settings.Connect) return;
            Say(kind, wrong);
            if (wrong is not null) return;
            _wait.Remove(kind);
            Tell($"{NameOf(kind)} connected", $"You can now use what {Owner} shares.");
            Changed?.Invoke();
        }
        // Given, and yet it isn't here, or what it is closed with is gone: another one is needed.
        else if (line.Is is Connects.Offered or Connects.Given || !_keys.ContainsKey(kind))
        {
            var (mine, open) = Seals.New();
            if (await Link.Ask(c => c.AskAccess(kind, open)) is { } wrong) { mine.Dispose(); Say(kind, wrong); Again(); return; }
            if (_keys.Remove(kind, out var old)) old.Dispose();
            _keys[kind] = mine;
            Again(DateTime.UtcNow.AddSeconds(5));
            if (tries == 0) Say(kind, null);
        }
    }

    /// <summary>Forgets what the server no longer gives.</summary>
    private void Drop()
    {
        foreach (var (kind, access) in _window.Plugins.Accesses.ToList())
            if (access.From is { } from && (!Link.Joined || from != Link.Id || State is not null && (Line(kind) is null || !Wants(kind)))) access.Drop();
    }

    // ---- For the owner ----

    /// <summary>Does what waits at the server, one after the other.</summary>
    private async Task Give()
    {
        if (_giving || _window.Closing_ || State is not { Work: > 0 } || Link is not { Me.Owner: true, Client: { } client, Id: { } id } || DateTime.UtcNow < _giveNext) return;
        _giving = true;
        _giveNext = DateTime.UtcNow.AddSeconds(20);
        try
        {
            var own = await Owned();
            var access = new Dictionary<string, IServerAccess>();
            foreach (var (kind, a) in _window.Plugins.Accesses.ToList())
                try { if (await a.WhyNotAsync() is null) access[kind] = a; }
                catch (Exception e) { InputLog.Note($"Connecting: {kind} can't be given: {e.GetType().Name}"); } // The others can.
            var jobs = await client.Work(new([.. own.Select(s => s.ClientIdentifier)], [.. access.Keys]));
            foreach (var job in jobs)
            {
                if (Link.Client != client || _window.Closing_) return; // Another one takes them over in a moment.
                if (job.Kind == Connects.Plex) await GivePlex(client, job, own.Find(s => s.ClientIdentifier == job.Key)!);
                else if (access.TryGetValue(job.Kind, out var a)) await GiveAccess(client, job, a, id);
            }
            if (jobs.Count > 0) { _giveNext = DateTime.UtcNow.AddSeconds(1); Changed?.Invoke(); }
        }
        catch (Exception e) when (Errors.IsNetwork(e) || ServerLink.IsNetwork(e)) { }
        finally { _giving = false; }
    }

    /// <summary>The Plex servers that belong to whoever is signed in. They change rarely.</summary>
    private async Task<List<PlexResource>> Owned()
    {
        if (_window.Sharing() is null || _window.PlexToken is not { } token) return [];
        if (_owned is { } o && o.Token == token && DateTime.UtcNow < o.Until) return o.Own;
        try
        {
            var own = (await _window.PlexServers()).Where(s => s.Owned).ToList();
            _owned = (token, own, DateTime.UtcNow.AddMinutes(10));
            return own;
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return []; } // What plugins offer can still be given.
    }

    private async Task GivePlex(ServerClient client, ConnectJob job, PlexResource server)
    {
        try
        {
            if (_window.Sharing() is not { } sharing || job is not { Account.Length: > 0 }) { await client.Worked(job.Id, new(ConnectDone.Failed) { Nothing = true }); return; }
            switch (await PlexGiving.Do(sharing, job, server.Name, async () => (await client.Worked(job.Id, new(ConnectDone.Making))).On))
            {
                case { } how:
                    await client.Worked(job.Id, how);
                    if (how.Is == ConnectDone.Done && job is { Give: true, Ours: false }) Note(job, $"{job.Name} can now watch your Plex");
                    break;
            }
        }
        catch (InvalidOperationException) { await client.Worked(job.Id, new(ConnectDone.Failed) { Why = "Test copies never share a real server.", Nothing = true }); }
    }

    private async Task GiveAccess(ServerClient client, ConnectJob job, IServerAccess access, string server)
    {
        var person = $"{server}/{job.Person}";
        if (job.Give && !(await client.Worked(job.Id, new(ConnectDone.Making))).On) return;
        ConnectDone how;
        try
        {
            if (!job.Give) { await access.TakeBackAsync(person, job.Device); how = new(ConnectDone.Done); }
            else how = new(ConnectDone.Done) { Pass = Seals.Close(job.Seal!, await access.LetAsync(person, job.Device!, $"{job.Name} (VibeCast server)"), job.Kind) };
        }
        catch (Exception e) { InputLog.Note($"Connecting: {job.Kind} failed: {e.GetType().Name}"); how = new(ConnectDone.Failed) { Why = $"{PluginName(job.Kind)} isn't responding." }; } // The plugin's own, which can be any.
        await client.Worked(job.Id, how);
        if (how.Is == ConnectDone.Done && job is { Give: true, Ours: false }) Note(job, $"{job.Name} can now use {access.Offer.Name}");
    }

    private void Note(ConnectJob job, string what)
    {
        if (job.Person != Link.Me?.Id) _window.Together.Note.Show(Link.People.FirstOrDefault(p => p.Id == job.Person), what, "To change this, open Settings > VibeCast > Server > Sharing.");
    }

    internal string Describe() => $"connect {(State is not { } s ? "none" : string.Join(' ', s.Mine.Select(l => $"{l.Kind}:{l.Is}:{Short(l.Kind).Replace(' ', '-')}")) + $" work={s.Work} news={string.Join(',', News.Select(n => n.Kind))}")} plex={_window.PlexId ?? "none"} up={_window.HasPlex} "
        + $"access={string.Join(' ', _window.Plugins.Accesses.Select(a => $"{a.Kind}:own={a.Access.Own}:from={a.Access.From is not null}"))} says={string.Join(" | ", _says.Values)}";
}

/// <summary>Asks once whether to use what the owner of the server shares. As a page of its own for somebody who was on the server before that.</summary>
internal sealed class ConnectScreen : StepsScreen
{
    private readonly DateTime _since = DateTime.UtcNow;

    public ConnectScreen(MainWindow window) => Show(Ask(window, window.CloseScreen) ?? new ChoicesScreen("Nothing to connect", null).Add("Back", MenuIcons.Previous, window.CloseScreen));

    /// <summary>It can come up just as somebody presses a button for the page that was there, which must not answer it.</summary>
    public override bool OnNav(Nav key) => DateTime.UtcNow - _since < TimeSpan.FromMilliseconds(900) || base.OnNav(key);

    /// <summary>The question itself, or null when there is nothing to ask.</summary>
    public static ChoicesScreen? Ask(MainWindow window, Action done)
    {
        var all = window.Connecting.News;
        if (all.Count == 0) return null;
        var (plex, offers) = (all.Find(l => l.Kind == Connects.Plex), all.Where(l => l.Kind != Connects.Plex).ToList());
        var owner = window.Link.People.FirstOrDefault(p => p.Owner)?.Name ?? "The owner";
        List<string> says = [];
        if (plex is not null) says.Add($"Plex: watch the films and series on {plex.Name}. You need a Plex account, a free one is enough. {owner} sees your Plex username.");
        foreach (var l in offers)
        {
            var id = Connects.PluginOf(l.Kind);
            says.Add($"{l.Name}: {l.Ask ?? $"{owner} shares this from {window.Plugins.NameOf(id)}."}{(window.Connecting.Installs(l.Kind) is { } installs ? " " + installs : "")}");
        }
        says.Add("You can change this later in Settings > VibeCast > Server > Sharing.");
        var kinds = all.Select(l => l.Kind).ToList();
        var words = all.Select(l => window.Connecting.NameOf(l.Kind)).ToList();
        var names = words.Count == 1 ? words[0] : $"{string.Join(", ", words[..^1])} and {words[^1]}";
        return new ChoicesScreen(window.Link.Me?.Owner == true ? $"Connect {names} on this VibeCast?" : $"{owner} shares {names} with you", string.Join("\n\n", says))
            .Add("Connect", MenuIcons.Check, () => { done(); window.Connecting.Answer(kinds, true); })
            .Add("Not now", MenuIcons.Previous, () => { window.Connecting.Answer(kinds, false); done(); });
    }
}
