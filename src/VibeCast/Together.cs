using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Watching together with others on the VibeCast server: the party somebody is in, what it has on, its queue, and messages. While a party
/// has something on, this opens it here, with the sign-in of whoever sits here, and keeps it in step with the others.
/// </summary>
public sealed class Together
{
    private const int LookMs = 600, PingMs = 10_000;

    private readonly MainWindow _window;
    private readonly ServerLink _link;
    private readonly PartyWatch _watch = new();
    private readonly FarClock _clock = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(LookMs) };
    private readonly Dictionary<string, int> _unread = []; // By person, and "" for the party.
    private readonly NoteView _note;
    private ServerState? _before;
    private bool _looking, _wanted;
    private long _pinged;
    private int _pings;
    private Seen _here;
    private WebHost.Film? _film, _chosen;

    internal TalkView Talk { get; }

    internal Together(MainWindow window, ServerLink link)
    {
        (_window, _link) = (window, link);
        _note = new(window);
        Talk = new(window, this, link);
        link.Changed += OnChanged;
        link.Heard += OnHeard;
        _tick.Tick += async (_, _) => await Look();
    }

    internal NoteView Note => _note;
    /// <summary>The server is there and knows parties.</summary>
    public bool There => _link.Online && _link.State is { Clock: > 0, Me: not null };
    public Party? Party => There ? _link.State?.Party : null;
    private List<PartyCall> Calls => There ? _link.State?.Calls ?? [] : [];
    private string Me => _link.State?.Me ?? "";
    private bool Host => Party is { } p && p.Host == Me;
    /// <summary>The party's film is on here, so nothing may pause it without meaning to.</summary>
    public bool With => Party?.Now is not null && _watch.With;
    /// <summary>The next one comes from the queue, not from the app.</summary>
    public bool HasNext => With && Party!.Queue.Count > 0;

    public string Name(string id) => id == Me ? "You" : _link.People.FirstOrDefault(p => p.Id == id)?.Name ?? "Somebody";
    internal Person? Who(string id) => _link.People.FirstOrDefault(p => p.Id == id);

    private void Tell(string? who, string title, string text) => _note.Show(who is null ? null : Who(who), title, text);

    private async void Ask(PartyAsk ask) => await Try(ask);

    private async Task<bool> Try(PartyAsk ask)
    {
        if (await _link.Ask(c => c.Party(ask)) is not { } wrong) return true;
        Tell(null, "That did not work", wrong);
        return false;
    }

    // ---- What changes at the server ----

    private void OnChanged()
    {
        var (old, now) = (_before, There ? _link.State : null);
        if (now is null) { _tick.Stop(); Talk.Refresh(); return; } // What was known stays, so that nothing is told twice when it comes back.
        _before = now;
        if (now.Party is null) _unread.Remove("");
        foreach (var call in now.Calls ?? [])
            if (old?.Calls?.Contains(call) != true)
                Tell(call.From, $"{Name(call.From)} invites you to watch together", InHand.With == Core.Hand.Controller ? "Open the VibeCast menu to join." : "Open the menu to join.");
        if (old?.Party is { } a && now.Party is { } b && a.Id == b.Id)
        {
            foreach (var m in b.Members.Except(a.Members)) Tell(m, $"{Name(m)} is in", b.Now is { } on ? $"Watching {on.Item.Title} with you." : "Ready to watch together.");
            foreach (var m in a.Members.Except(b.Members)) if (m != Me) Tell(m, $"{Name(m)} has left the party", "");
            if (b.Host != a.Host) Tell(b.Host, b.Host == Me ? "You are the host now" : $"{Name(b.Host)} is the host now", b.Host == Me ? "You choose what is on." : "They choose what is on.");
            foreach (var i in b.Queue.Where(i => i.By != Me && a.Queue.All(o => o.Id != i.Id))) Tell(i.By, $"{Name(i.By)} added to the queue", i.Title);
            if (b.Now is { } next && a.Now?.Item.Id != next.Item.Id && _watch.Aside) Tell(b.Host, $"{next.Item.Title} is on", "Open the menu, then Together, to watch along.");
            if (b.Now is { } n && a.Now is { } o2 && n.Item.Id == o2.Item.Id && n.Paused != o2.Paused && With && !_told) Tell(null, n.Paused ? "Paused for everybody" : "It goes on", "");
        }
        _told = false;
        var game = now.Party?.Now?.Item is { App: PartyItem.Game } g ? g : null;
        if (game?.Id != _game?.Id) Game(game);
        var busy = now.Party?.Now is not null && game is null;
        if (busy && !_tick.IsEnabled) (_pinged, _pings) = (0, 0);
        _tick.IsEnabled = busy;
        if (!busy) _watch.Step(null, Me, default, 0);
        else _ = Look();
        Talk.Refresh();
    }

    /// <summary>The last change came from here, so it needs no words.</summary>
    private bool _told;

    private void OnHeard(Live live)
    {
        if (live.Kind == "pong" && live.Text?.Split('/') is [var sent, var far] && long.TryParse(sent, out var s) && long.TryParse(far, out var f)) _clock.Take(s, f, Environment.TickCount64);
        if (live.Kind != "message" || live.Data is not { } data) return;
        Message? m;
        try { m = System.Text.Json.JsonSerializer.Deserialize<Message>(data, ServerClient.Json); }
        catch (System.Text.Json.JsonException) { return; }
        if (m is null) return;
        var with = m.To is null ? null : m.From == Me ? m.To : m.From;
        if (Talk.Take(m, with) || m.From == Me) return;
        _unread[with ?? ""] = _unread.GetValueOrDefault(with ?? "") + 1;
        Tell(m.From, m.To is null ? $"{Name(m.From)} to the party" : Name(m.From), m.Text);
    }

    // ---- In step ----

    private async Task Look()
    {
        if (_looking) return;
        _looking = true;
        try
        {
            var time = Environment.TickCount64;
            if (time - _pinged > (_pings < 4 ? 500 : PingMs)) { (_pinged, _pings) = (time, _pings + 1); _link.Say(new Live("ping") { Text = $"{time}" }); }
            if (!_clock.Known || _window.Ends) return;
            var here = await Here();
            if (Party is not { Now: { Item.App: not PartyItem.Game } now } party) return;
            _here = here;
            var alone = here.App is not null && !_watch.With || _window.InGame && !Plays;
            var step = _watch.Step(party, Me, here, _clock.At(Environment.TickCount64));
            switch (step.Do)
            {
                case PartyMove.Open:
                    if (alone && !_wanted) { _watch.Skip(); Tell(party.Host, $"The party watches {now.Item.Title}", "Open the menu, then Together, to watch along."); break; }
                    _wanted = false;
                    await Open(now.Item, step.At);
                    break;
                case PartyMove.Pause or PartyMove.Play: Put(step.Do == PartyMove.Pause, step.At); break;
                case PartyMove.Tell: _told = true; await Try(new(PartyDo.Sync, now.Item.Id, At: step.At, On: step.Paused)); break;
                case PartyMove.Next: await Try(new(PartyDo.Next, now.Item.Id, On: true)); break;
                case PartyMove.Put: if (Item() is { } next) await Try(new(PartyDo.Play, Item: next, At: here.Player.At)); break;
            }
        }
        finally { _looking = false; }
    }

    // ---- Games ----

    private PartyItem? _game;
    private Screen? _page;
    /// <summary>The page with somebody else's game is open.</summary>
    private bool Plays => _page is { } p && _window.Has(p);

    /// <summary>Somebody in the party runs a game now, or none any more. The page itself sees when it is over.</summary>
    private void Game(PartyItem? game)
    {
        var with = With || Plays;
        (_game, _page) = (game, game is null ? _page : null);
        if (game is null || game.By == Me) { _wanted &= game is null; return; }
        if (!_wanted && !with && (_window.Playback.Active || _window.Web.App is not null || _window.InGame))
            Tell(game.By, $"{Name(game.By)} plays {game.Title}", "Open the menu, then Together, to look on and play along.");
        else Join(game);
    }

    private void Join(PartyItem game)
    {
        _wanted = false;
        if (_window.Plugins.Apps.FirstOrDefault(a => a.Id == game.App) is not { Join: { } join } app)
        {
            Tell(null, $"Can't show {game.Title}", "It needs the newest version of the app Retro games, which is in the settings under Plugins.");
            return;
        }
        _window.OpenPlugin(app with { Open = () => _page = join(game) });
    }

    private void Put(bool paused, long at)
    {
        if (_window.Playback.Active) _window.Playback.Put(paused, at);
        else _window.Web.Put(paused, at);
    }

    /// <summary>What is on here now.</summary>
    private async Task<Seen> Here()
    {
        _film = null;
        if (_window.Playback is { Active: true, Item: { } item } play) return new(PartyPlaces.Plex, PartyPlaces.IsPlex(item.GuidUri) ? item.GuidUri : null, play.Now with { Busy = play.Now.Busy || _window.Voice.IsOpen }, play.Time.Length);
        if (_window.Playback.Ending || _window.Web.App is null) return default;
        _film = await _window.Web.FilmNow();
        if (_film is not { } f) return default;
        return new(f.App, f.Key, f.Player with { Ready = !f.Fixed, Busy = f.Player.Busy || _window.Voice.IsOpen }, f.Length, f.Ended);
    }

    /// <summary>What is on here, as the party would call it. Null when it can't be watched together.</summary>
    private PartyItem? Item() => _window.Playback is { Active: true, Item: { } i } ? Of(i) : Of(_film);
    private static PartyItem? Of(WebHost.Film? f) => f is { Key: { } key } ? new("", f.App, key, f.Title, f.Picture, "") : null;
    /// <summary>Its picture stays out, for its address leads to somebody's own server.</summary>
    internal static PartyItem? Of(PlexItem i) => !PartyPlaces.IsPlex(i.GuidUri) ? null
        : new("", PartyPlaces.Plex, i.GuidUri!, i.Type == "episode" ? $"{i.DisplayTitle} S{i.ParentIndex} E{i.Index}" : i.Title, null, "");

    private async Task Open(PartyItem item, long at)
    {
        if (item.App == PartyPlaces.Plex)
        {
            PlexItem? found = null;
            var why = "It is not in the Plex library this VibeCast uses.";
            if (!PartyPlaces.IsPlex(item.Key)) why = "It has no name that Plex knows.";
            else if (!_window.HasPlex) why = "This VibeCast is not connected to Plex.";
            else
                try { found = await _window.Server.FindForPartyAsync(item.Key); }
                catch (Exception e) when (Errors.IsNetwork(e)) { why = "Plex does not answer."; }
            if (Party?.Now?.Item.Id != item.Id) return; // Something else is on by now.
            if (found is null) { _watch.Skip(); Tell(null, $"Can't open {item.Title}", why); return; }
            await _window.PlayFor(found, at < 60_000);
            return;
        }
        if (WebApp.All.FirstOrDefault(a => a.Id == item.App) is not { } app || PartyPlaces.Address(item.App, item.Key) is not { } url)
        {
            _watch.Skip();
            Tell(null, $"Can't open {item.Title}", "This VibeCast may need an update for it.");
            return;
        }
        if (item.App is "youtube" or "netflix") _window.SwitchTo(app, new WebPlace(item.App, item.Key, item.Title, "", item.Picture, at > 10_000 ? at / 1000.0 : 0, 0, 0));
        else _window.SwitchTo(app, null, url);
    }

    // ---- Lists ----

    /// <summary>Asks the page what is on it, so that the list knows once somebody opens it.</summary>
    internal async void Prepare()
    {
        (_film, _chosen) = (null, null);
        if (!There || _window.Web.App is null || _window.Playback.Active) return;
        var chosen = await _window.Web.FilmNow(true);
        _film = await _window.Web.FilmNow();
        _chosen = chosen;
    }

    /// <summary>The lines for VibeCast's own menu. None without a server.</summary>
    internal IEnumerable<MenuItem> Items()
    {
        if (!There) yield break;
        foreach (var call in Calls)
            yield return new($"Join {Name(call.From)}'s party", () => Join(call), Then.Leave) { Icon = MenuIcons.Check, Help = "Watch or play the same thing at the same time, each in their own home." };
        yield return new("Together", () => { })
        {
            Icon = MenuIcons.People, Help = "Watch together with others on your server, line up what comes next, and write to each other.",
            Value = () => _unread.Values.Sum() is > 0 and var n ? $"{n} new" : Party is { } p ? p.Members.Count == 1 ? "Only you" : $"{p.Members.Count} people" : "",
            Sub = Menu,
        };
    }

    private void Join(PartyCall call) => Come(new(PartyDo.Join, call.Party));

    private async void Come(PartyAsk ask) { _wanted = true; _watch.Return(); await Try(ask); }

    private IEnumerable<MenuItem> Menu()
    {
        var party = Party;
        var here = Item();
        var on = party?.Now?.Item;
        if (on is { App: PartyItem.Game })
        {
            if (on.By != Me && !Plays) yield return new($"Join {Name(on.By)}'s game", () => Join(on), Then.Leave) { Icon = MenuIcons.Pad, Value = () => TitleMenus.Short(on.Title), Help = "You see and hear it here. Who plays with which controller is up to the host." };
        }
        else if (on is not null && !With) yield return new("Watch with the party", () => { _wanted = true; _watch.Return(); _ = Look(); }, Then.Leave) { Icon = MenuIcons.Play, Value = () => TitleMenus.Short(on.Title), Help = "Opens it here, where the others are." };
        if (here is not null && !(on is not null && on.App == here.App && on.Key == here.Key))
        {
            if (party is null ? _link.May.Host : Host)
                yield return new(party is null ? "Watch this together" : "Put this on for everybody", () => PlayThis(here, _here.Player.At)) { Icon = MenuIcons.Screen, Help = party is null ? $"Starts a party with {here.Title}. Then you invite who should watch." : $"{here.Title} opens for everybody in the party." };
            if (party is not null) yield return Queue(here);
        }
        if (party is not null && Of(_chosen) is { } chosen && chosen.Key != here?.Key) yield return Queue(chosen);
        if (party is not null)
        {
            if (party.Queue.Count > 0)
            {
                yield return new("Queue", () => { }) { Icon = MenuIcons.Rows, Value = () => $"{Party?.Queue.Count ?? 0}", Sub = QueueItems, Help = "What comes next. Everybody in the party can add to it." };
                if (Host) yield return new(on is null ? "Start the queue" : "Skip to the next", () => { if (Party is { Queue: [var first, ..] }) Come(new(PartyDo.Play, first.Id)); }) { Icon = MenuIcons.Next, Value = () => TitleMenus.Short(Party?.Queue.FirstOrDefault()?.Title) };
            }
            yield return Write("Messages", null, "What everybody in the party writes.");
        }
        yield return MenuItem.Heading(party is null ? "People" : "In the party");
        if (party is not null) foreach (var m in party.Members.Where(m => m != Me)) yield return Of(m, party);
        if (party is { Members.Count: 1 }) yield return new("Only you so far", () => { }, Then.Stay) { Icon = MenuIcons.Person, Help = "Invite somebody from the list below." };
        var others = _link.People.Where(p => p.Id != Me && party?.Members.Contains(p.Id) != true).OrderByDescending(p => p.Online).ThenBy(p => p.Name).ToList();
        if (party is not null && others.Count > 0) yield return MenuItem.Heading("Others");
        foreach (var p in others) yield return Of(p.Id, party);
        if (others.Count == 0 && party is null) yield return new("Nobody else yet", () => { }, Then.Stay) { Icon = MenuIcons.Person, Help = "Let others in to your server first: Settings, Server, Invite somebody." };
        if (party is null) yield break;
        yield return MenuItem.Heading("The party");
        if (Host)
        {
            yield return new("Everybody may pause", () => Ask(new(PartyDo.Open, On: !party.Open)), Then.Stay) { Icon = MenuIcons.Pause, On = () => Party?.Open == true, Help = "Off, only you pause and move through the film." };
            if (on is not null) yield return new("Stop for everybody", () => Ask(new(PartyDo.Stop))) { Icon = MenuIcons.Stop, Help = "The party stays. What is on goes on for each alone." };
        }
        yield return new("Leave the party", () => Ask(new(PartyDo.Leave))) { Icon = MenuIcons.Leave, Help = Host && party.Members.Count > 1 ? "The others go on, and one of them becomes the host." : "What is on here goes on for you alone." };
    }

    private MenuItem Queue(PartyItem item) => new("Add to the queue", () => Add(item)) { Icon = MenuIcons.Plus, Value = () => TitleMenus.Short(item.Title), Help = $"{item.Title} comes after what is lined up already." };

    private MenuItem Write(string label, string? with, string help) => new(label, () => { _unread.Remove(with ?? ""); _note.Close(); Talk.Open(with); })
    {
        Icon = MenuIcons.Mail, Help = help, Value = () => _unread.GetValueOrDefault(with ?? "") is > 0 and var n ? $"{n} new" : "",
    };

    private MenuItem Of(string id, Party? party) => new(Name(id), () => { })
    {
        Icon = MenuIcons.Person, Sub = () => ForPerson(id),
        Value = () => _unread.GetValueOrDefault(id) is > 0 and var n ? $"{n} new" : party?.Host == id ? "Host" : party?.Invited.Contains(id) == true ? "Invited" : Who(id) is { Online: true } ? "Here now" : "Away",
    };

    /// <summary>What there is to do with somebody.</summary>
    internal IEnumerable<MenuItem> ForPerson(string id)
    {
        if (!There) yield break;
        var party = Party;
        var inside = party?.Members.Contains(id) == true;
        if (Calls.Find(c => c.From == id) is { } call) yield return new($"Join {Name(id)}'s party", () => Join(call), Then.Leave) { Icon = MenuIcons.Check };
        if (!inside && (party is not null || _link.May.Host)) yield return new(party?.Invited.Contains(id) == true ? "Invite again" : "Invite to watch together", () => Invite(id)) { Icon = MenuIcons.Plus, Help = $"{Name(id)} is asked whether to join{(party is null ? " a party with you" : "")}." };
        yield return Write("Write a message", id, $"Only you and {Name(id)} can read it.");
        if (!inside || !Host) yield break;
        yield return new("Make them the host", () => Ask(new(PartyDo.Host, id))) { Icon = MenuIcons.Screen, Help = $"{Name(id)} chooses what is on then." };
        yield return new("Take out of the party", () => Ask(new(PartyDo.Remove, id))) { Icon = MenuIcons.Minus };
    }

    private async void Invite(string id)
    {
        if (await Try(new(PartyDo.Invite, id))) Tell(id, $"{Name(id)} is invited", Who(id) is { Online: true } ? "You hear when they join." : "They see it when they open VibeCast.");
    }

    private IEnumerable<MenuItem> QueueItems() => Party?.Queue.Select(i => new MenuItem(i.Title, () => { })
    {
        Icon = MenuIcons.Film, Value = () => Name(i.By), Help = $"{(WebApp.All.FirstOrDefault(a => a.Id == i.App)?.Name ?? "Plex")}, added by {(i.By == Me ? "you" : Name(i.By))}.",
        Sub = () => QueueItem(i),
    }) ?? [];

    private IEnumerable<MenuItem> QueueItem(PartyItem i)
    {
        if (Host)
        {
            yield return new("Play now", () => Come(new(PartyDo.Play, i.Id))) { Icon = MenuIcons.Play, Help = "Opens it for everybody in the party." };
            yield return new("Play next", () => Ask(new(PartyDo.First, i.Id))) { Icon = MenuIcons.Next, Help = "Moves it to the top of the queue." };
        }
        if (Host || i.By == Me) yield return new("Take out", () => Ask(new(PartyDo.Drop, i.Id))) { Icon = MenuIcons.Minus };
        else yield return new("Only the host changes this", () => { }) { Icon = MenuIcons.About };
    }

    private async void PlayThis(PartyItem item, long at)
    {
        var first = Party is null;
        (_wanted, _told) = (true, true);
        _watch.Return();
        if (await Try(new(PartyDo.Play, Item: item, At: at)) && first) Tell(null, "Your party has begun", "Open the menu, then Together, to invite somebody.");
    }

    private async void Add(PartyItem item) { if (await Try(new(PartyDo.Add, Item: item))) Tell(null, "Added to the queue", item.Title); }

    /// <summary>The lines for a title in Plex, before it plays.</summary>
    internal IEnumerable<MenuItem> For(PlexItem title)
    {
        if (!There || !title.IsPlayable || Of(title) is not { } item) yield break;
        if (Party is null ? _link.May.Host : Host) yield return new(Party is null ? "Watch together" : "Put on for everybody", () => PlayThis(item, 0), Then.Leave) { Icon = MenuIcons.People, Help = "For others on your server who have it in the Plex library they use." };
        if (Party is not null) yield return Queue(item);
    }

    internal void Reposition() { _note.Reposition(); Talk.Reposition(); }
    internal void Close() { _tick.Stop(); _note.Close(); Talk.Close(); }

#if DEBUG
    internal string Describe() => $"together there={There} party={(Party is { } p ? $"{p.Members.Count} host={Name(p.Host)} queue={p.Queue.Count} now={p.Now?.Item.Title} paused={p.Now?.Paused}" : "none")} calls={Calls.Count} with={With} aside={_watch.Aside} "
        + $"here={_here.App}:{_here.Key} at={_here.Player.At} goal={(_clock.Known ? Party?.Now?.Where(_clock.At(Environment.TickCount64)) : null)} talk={Talk.IsOpen} note={_note.Said}";
#endif
}
