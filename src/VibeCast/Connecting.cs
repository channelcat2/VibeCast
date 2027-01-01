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
    /// <summary>The Plex account it was asked for.</summary>
    public string? Account { get; set; }
    /// <summary>The Plex server of the owner, once it was there, and the one that was in use before they chose it.</summary>
    public string? Used { get; set; }
    public string? Back { get; set; }
}

/// <summary>
/// Connects whoever uses this VibeCast to the Plex server and the downloader of their server's owner, after one press and then by itself. On the VibeCast of the
/// owner it gives these and takes them back, as the server says. The sign-ins of the owner never leave it: a member gets a share of their own, or a pass.
/// </summary>
internal sealed class Connecting
{
    private const string Reelhound = "reelhound";
    private readonly MainWindow _window;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool _busy, _giving;
    private DateTime _plexNext, _downNext, _giveNext;
    private int _plexTries, _downTries;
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
    private ConnectState? State => Link is { Online: true, Me: not null, State: { Closed: null, Connect: { } c } } ? c : null;
    public ConnectLine? Line(string kind) => State?.Of(kind);
    public bool Any => State is { Mine.Count: > 0 };

    private ConnectChoice Choice
    {
        get
        {
            var who = $"{Link.Id}/{Link.Me!.Id}";
            return Settings.Connect is { } c && c.Who == who ? c : Settings.Connect = new() { Who = who };
        }
    }

    public static string NameOf(string kind) => kind == Connects.Plex ? "Plex" : "Downloads";
    private string Owner => Link.People.FirstOrDefault(p => p.Owner)?.Name ?? "The server owner";

    // ---- For whoever gets it ----

    /// <summary>It is in use here, however it got here.</summary>
    private bool Has(ConnectLine l) => l.Kind == Connects.Plex ? _window.HasPlex && _window.PlexId == l.Key
        : _window.Plugins.Downloads is { } d && (d is ISharedDownloads s ? s.Own || s.From == Link.Id : d.Ready);

    /// <summary>What they haven't been asked about yet.</summary>
    public List<ConnectLine> News => State?.Mine.Where(l => !Choice.Seen.Contains(l.Kind) && !Has(l)).ToList() ?? [];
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
            _says.Remove(k);
        }
        Settings.Save();
        (_plexNext, _downNext, _plexTries, _downTries) = (default, default, 0, 0);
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

    /// <summary>How it stands, for the settings.</summary>
    public string Short(string kind) => Line(kind) is not { } l ? "Not available" : Has(l) ? "Connected" : !Wants(kind) ? "Not connected" : _says.ContainsKey(kind) || l.Is == Connects.Failed ? "Not connected yet"
        : kind == Connects.Plex && Choice.Used == l.Key ? "Ready" : "Connecting";
    public string Detail(string kind)
    {
        if (Line(kind) is not { } l) return "";
        var what = kind == Connects.Plex ? $"{l.Name}, the Plex server of {Owner}." : $"Download films and series into {Owner}'s Plex with Reelhound.";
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
            await Downloads();
            // Somebody who was on the server already. Only on the home page, where it covers nothing they are at.
            if (News.Count > 0 && _window.AtRest) _window.Open(new ConnectScreen(_window));
        }
        catch (Exception e) when (Errors.IsNetwork(e) || ServerLink.IsNetwork(e)) { _plexNext = _downNext = DateTime.UtcNow.AddSeconds(30); }
        catch (Exception e) when (e is InvalidOperationException) { _plexNext = _downNext = DateTime.UtcNow.AddMinutes(10); InputLog.Note($"Connecting: {e.Message}"); }
        finally { _busy = false; }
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

    private async Task Downloads()
    {
        if (Line(Connects.Downloads) is not { } line || !Wants(Connects.Downloads) || DateTime.UtcNow < _downNext || Has(line)) return;
        var plugins = _window.Plugins;
        if (plugins.Downloads is not ISharedDownloads shared)
        {
            // It isn't here, turned off, or from before servers could share it.
            _downNext = Later(ref _downTries);
            if (plugins.Installed.Any(p => p.Id == Reelhound) && !plugins.IsOn(Reelhound)) plugins.Turn(Reelhound, true);
            if (plugins.Downloads is ISharedDownloads) { _downNext = default; return; }
            await plugins.Refresh();
            var wrong = await plugins.Add(Reelhound);
            if (plugins.Downloads is ISharedDownloads) { (_downNext, _downTries) = (default, 0); Say(Connects.Downloads, null); return; }
            Say(Connects.Downloads, wrong is null ? "Restart VibeCast to finish updating Reelhound." : $"Couldn't install Reelhound. {wrong}");
            return;
        }
        if (line.Is == Connects.Pass)
        {
            if (Link is not { Client: { } client, Id: { } id }) return;
            var (pass, title, choice) = (await client.TakePass(), Link.Title, Choice);
            _downNext = Later(ref _downTries);
            var wrong = await shared.UseAsync(pass, id, title);
            if (choice != Settings.Connect) return;
            Say(Connects.Downloads, wrong);
            if (wrong is not null) return;
            _downTries = 0;
            Tell("Downloads connected", $"You can now download films and series to {Owner}'s Plex.");
            Changed?.Invoke();
        }
        else if (line.Is is Connects.Offered or Connects.Given)
        {
            // Given, and yet it isn't here: another one is needed.
            _downNext = DateTime.UtcNow.AddSeconds(5);
            if (await Link.Ask(c => c.AskDownloads()) is { } wrong) { Say(Connects.Downloads, wrong); _downNext = Later(ref _downTries); }
            else if (_downTries == 0) Say(Connects.Downloads, null);
        }
    }

    /// <summary>Forgets a connection to the downloader that the server no longer gives.</summary>
    private void Drop()
    {
        if (_window.Plugins.Downloads is not ISharedDownloads { From: { } from } shared) return;
        if (!Link.Joined || from != Link.Id || State is not null && (Line(Connects.Downloads) is null || !Wants(Connects.Downloads))) shared.Drop();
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
            var (own, shared) = (await Owned(), _window.Plugins.Downloads as ISharedDownloads);
            if (shared is not null && await shared.WhyNotAsync() is not null) shared = null;
            var jobs = await client.Work(new([.. own.Select(s => s.ClientIdentifier)], shared is not null));
            foreach (var job in jobs)
            {
                if (Link.Client != client || _window.Closing_) return; // Another one takes them over in a moment.
                if (job.Kind == Connects.Plex) await GivePlex(client, job, own.Find(s => s.ClientIdentifier == job.Key)!);
                else if (shared is not null) await GiveDownloads(client, job, shared, id);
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
        catch (Exception e) when (Errors.IsNetwork(e)) { return []; } // The downloader can still be given.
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

    private async Task GiveDownloads(ServerClient client, ConnectJob job, ISharedDownloads shared, string server)
    {
        var person = $"{server}/{job.Person}";
        ConnectDone how;
        try
        {
            if (!job.Give) { await shared.TakeBackAsync(person, job.Device); how = new(ConnectDone.Done); }
            else if (!(await client.Worked(job.Id, new(ConnectDone.Making))).On) return;
            else how = new(ConnectDone.Done) { Pass = await shared.LetAsync(person, job.Device!, $"{job.Name} (VibeCast server)") };
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { how = new(ConnectDone.Failed) { Why = "Reelhound isn't responding." }; }
        await client.Worked(job.Id, how);
        if (how.Is == ConnectDone.Done && job is { Give: true, Ours: false }) Note(job, $"{job.Name} can now download to your Plex");
    }

    private void Note(ConnectJob job, string what)
    {
        if (job.Person != Link.Me?.Id) _window.Together.Note.Show(Link.People.FirstOrDefault(p => p.Id == job.Person), what, "To change this, open Settings > VibeCast > Server.");
    }

    internal string Describe() => $"connect {(State is not { } s ? "none" : string.Join(' ', s.Mine.Select(l => $"{l.Kind}:{l.Is}:{Short(l.Kind).Replace(' ', '-')}")) + $" work={s.Work} news={string.Join(',', News.Select(n => n.Kind))}")} plex={_window.PlexId ?? "none"} up={_window.HasPlex} "
        + $"downloads={(_window.Plugins.Downloads is not { } d ? "none" : d is ISharedDownloads g ? $"ready={d.Ready} own={g.Own} from={g.From is not null}" : "old")} says={string.Join(" | ", _says.Values)}";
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
        var (plex, downloads) = (all.Find(l => l.Kind == Connects.Plex), all.Find(l => l.Kind == Connects.Downloads));
        var owner = window.Link.People.FirstOrDefault(p => p.Owner)?.Name ?? "The owner";
        List<string> says = [];
        if (plex is not null) says.Add($"Plex: watch the films and series on {plex.Name}. You need a Plex account, a free one is enough. {owner} sees your Plex username.");
        if (downloads is not null) says.Add($"Downloads: add new films and series to {(window.Link.Me?.Owner == true ? "your" : $"{owner}'s")} Plex{(window.Plugins.Installed.Any(p => p.Id == "reelhound") ? "" : ". This installs the free Reelhound plugin")}.");
        says.Add("You can change this later in Settings > VibeCast > Server.");
        var kinds = all.Select(l => l.Kind).ToList();
        return new ChoicesScreen(window.Link.Me?.Owner == true ? "Connect downloads?" : $"{owner} shares {(plex is null ? "downloads" : downloads is null ? "Plex" : "Plex and downloads")} with you", string.Join("\n\n", says))
            .Add("Connect", MenuIcons.Check, () => { done(); window.Connecting.Answer(kinds, true); })
            .Add("Not now", MenuIcons.Previous, () => { window.Connecting.Answer(kinds, false); done(); });
    }
}
