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
    internal PartyFaces Faces { get; }
    internal ReactionWheel Wheel { get; }
    internal PartyCorner Corner { get; }

    internal Together(MainWindow window, ServerLink link, WebShelf shelf)
    {
        (_window, _link) = (window, link);
        _note = new(window);
        Talk = new(window, this, link);
        (Faces, _across) = (new(window), new(window, true));
        Corner = new(window, shelf);
        Wheel = new(window, what => _link.Say(new Live(Reaction.Kind) { Text = what }));
        link.Changed += OnChanged;
        link.Heard += OnHeard;
        _tick.Tick += async (_, _) => await Look();
    }

    internal NoteView Note => _note;
    /// <summary>What the party has is another now.</summary>
    internal event Action? Changed;
    /// <summary>The page of the party, once it was opened.</summary>
    internal PartyScreen? Page { get; set; }
    private bool PageShown => Page is { } p && _window.PagesVisible && _window.Page == p;
    /// <summary>The server is there and knows parties.</summary>
    public bool There => _link.Online && _link.State is { Clock: > 0, Me: not null };
    public Party? Party => There ? _link.State?.Party : null;
    internal List<PartyCall> Calls => There ? _link.State?.Calls ?? [] : [];
    private string Me => _link.State?.Me ?? "";
    private bool Host => Party is { } p && p.Host == Me;
    /// <summary>The party's film is on here, so nothing may pause it without meaning to.</summary>
    public bool With => Party?.Now is not null && _watch.With;
    /// <summary>The next one comes from the queue, not from the app.</summary>
    public bool HasNext => With && Party!.Next() is not null;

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
        if (now is null) { _tick.Stop(); Talk.Refresh(); Wheel.Close(); Corner.Close(); Changed?.Invoke(); return; } // What was known stays, so that nothing is told twice when it comes back.
        _before = now;
        if (now.Party is null) _unread.Remove("");
        foreach (var call in now.Calls ?? [])
            if (old?.Calls?.Contains(call) != true)
                Tell(call.From, $"{Name(call.From)} invites you to watch together", InHand.With == Core.Hand.Controller ? "Open the VibeCast menu to join." : "Open the menu to join.");
        if (old?.Party is { } ended && now.Party is null && !_leaves) Tell(ended.Host, "The party is over", $"{Name(ended.Host)} has ended it, or taken you out.");
        _leaves = false;
        if (old?.Party is { } a && now.Party is { } b && a.Id == b.Id)
        {
            foreach (var m in b.Members.Except(a.Members)) Tell(m, $"{Name(m)} is in", b.Now is { } on ? $"Watching {on.Item.Title} with you." : "Ready to watch together.");
            foreach (var m in a.Members.Except(b.Members)) if (m != Me) Tell(m, $"{Name(m)} has left the party", "");
            if (b.Host != a.Host) Tell(b.Host, b.Host == Me ? "You are the host now" : $"{Name(b.Host)} is the host now", b.Host == Me ? "You choose what is on." : "They choose what is on.");
            foreach (var i in b.Queue.Where(i => i.By != Me && a.Queue.All(o => o.Id != i.Id)))
            {
                if (i.App != PartyItem.Game) Tell(i.By, $"{Name(i.By)} added to the queue", i.Title);
                else Tell(i.By, $"{Name(i.By)} would like to play {i.Title}", b.Host == Me ? "Open the menu, then Party, Queue, to start it." : "");
            }
            if (b.Now is { } next && a.Now?.Item.Id != next.Item.Id && _watch.Aside) Tell(b.Host, $"{next.Item.Title} is on", "Open the menu, then Party, to watch along.");
            if (b.Now is { } n && a.Now is { } o2 && n.Item.Id == o2.Item.Id && n.Paused != o2.Paused && With && !_told) Tell(null, n.Paused ? "Paused for everybody" : "It goes on", "");
        }
        _told = false;
        if (!CanReact) { Wheel.Close(); Gone(); }
        else if (!Talk.IsOpen && old?.Party is var was && (was?.Id != now.Party!.Id || !was.Members.SequenceEqual(now.Party.Members) || was.Now?.Item.Id != now.Party.Now?.Item.Id)) ShowFaces();
        var game = now.Party?.Now?.Item is { App: PartyItem.Game } g ? g : null;
        if (game?.Id != _game?.Id) Game(game);
        var busy = now.Party is not null && game is null; // Also before anything is on, for what the host opens is for everybody.
        if (busy && !_tick.IsEnabled) (_pinged, _pings) = (0, 0);
        _tick.IsEnabled = busy;
        if (!busy) { _watch.Step(null, Me, default, 0); Corner.Close(); }
        else _ = Look();
        Talk.Refresh();
        Corner.Refresh();
        Changed?.Invoke();
    }

    /// <summary>The last change came from here, so it needs no words.</summary>
    private bool _told;

    private void OnHeard(Live live)
    {
        if (live.Kind == "pong" && live.Text?.Split('/') is [var sent, var far] && long.TryParse(sent, out var s) && long.TryParse(far, out var f)) _clock.Take(s, f, Environment.TickCount64);
        if (live.Kind == Reaction.Kind) { React(live); return; }
        if (live.Kind != "message" || live.Data is not { } data) return;
        Message? m;
        try { m = System.Text.Json.JsonSerializer.Deserialize<Message>(data, ServerClient.Json); }
        catch (System.Text.Json.JsonException) { return; }
        if (m is null) return;
        var with = m.To is null ? null : m.From == Me ? m.To : m.From;
        if (m.To is null) Page?.Take(m);
        if (Talk.Take(m, with) || m.To is null && PageShown) return;
        // What the party writes shows beside who wrote it, also what is written here, so that everybody sees the same.
        if (m.To is null && CanReact)
        {
            ShowFaces(m.From);
            if (Faces.Say(m.From, Name(m.From), m.Text) || _across.Say(m.From, Name(m.From), m.Text)) { if (m.From != Me) _unread[""] = _unread.GetValueOrDefault("") + 1; return; }
        }
        if (m.From == Me) return;
        _unread[with ?? ""] = _unread.GetValueOrDefault(with ?? "") + 1;
        Tell(m.From, m.To is null ? $"{Name(m.From)} to the party" : Name(m.From), m.Text);
    }

    // ---- Reactions ----

    /// <summary>Somebody else is in the party to see it.</summary>
    internal bool CanReact => Party is { Members.Count: > 1 };

    /// <summary>Everybody in the party, this one first, and next whoever has to be seen now even if there are too many for all.</summary>
    internal List<Person> Crowd(string? seen = null) =>
        [.. (Party?.Members ?? []).OrderBy(m => m == Me ? 0 : 1).ThenBy(m => m == seen && Party!.Members.Count > PartyFaces.Most ? 0 : 1).Select(Who).OfType<Person>()];

    /// <summary>Brings up the emojis to choose from, or closes them.</summary>
    internal bool OpenWheel()
    {
        if (!CanReact || Talk.IsOpen) return false;
        _note.Close();
        ShowFaces();
        Wheel.Open();
        return true;
    }

    // ---- The faces at the edges ----

    private readonly PartyFaces _across;
    internal PartyFaces Across => _across;
    private IReadOnlyDictionary<string, System.Windows.Point>? _places;
    /// <summary>Where the page of a plugin shows people of the party itself, so that they don't come twice.</summary>
    internal IReadOnlyDictionary<string, System.Windows.Point>? Places { set { _places = value; if (Faces.IsOpen || _across.IsOpen) ShowFaces(); } }

    /// <summary>Everybody comes for a moment, but not over the page that shows them anyway.</summary>
    private void ShowFaces(string? seen = null)
    {
        if (PageShown) { Gone(); return; }
        var (people, places) = (Crowd(seen), _window.InGame ? _places : null);
        Faces.Come(people, places);
        _across.Come(people, places);
        _window.Escape.Raise(); // They stay behind a menu.
    }

    internal void Gone() { Faces.Close(); _across.Close(); }

    private void React(Live live)
    {
        Reaction? r;
        try { r = live.Data is { } d ? System.Text.Json.JsonSerializer.Deserialize<Reaction>(d, ServerClient.Json) : null; }
        catch (System.Text.Json.JsonException) { return; }
        if (r is null || !CanReact || !Reaction.All.Contains(r.What) || !Party!.Members.Contains(r.From)) return;
        if (PageShown) { Page!.Fly(r.From, r.What); return; }
        ShowFaces(r.From);
        Faces.Fly(r.From, r.What);
        _across.Fly(r.From, r.What);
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
            if (_window.Settings.PartyFacesStay && CanReact && !_window.Shows && !Faces.IsOpen && !_across.IsOpen) ShowFaces();
            if (Party is not { Now: null or { Item.App: not PartyItem.Game } } party) return;
            _here = here;
            var clock = _clock.At(Environment.TickCount64);
            var step = _watch.Step(party, Me, here, clock);
            if (step.Do == PartyMove.Put)
            {
                if (Item() is { } mine && await Try(new(PartyDo.Play, Item: mine, At: here.Player.At)) && party.Members.Count > 1) Tell(null, "On for everybody", mine.Title);
                return;
            }
            if (Host && party.Members.Count > 1 && here is { App: not null, Key: null, Player.Paused: false } && !_noName)
            {
                _noName = true;
                Tell(null, "Only you see this", "The others can't open it with their own VibeCast, so it is not on for the party.");
            }
            else if (here.App is null) _noName = false;
            if (party.Now is not { } now) { Corner.Close(); return; }
            await Small(party, now, here, clock);
            Corner.Refresh();
            switch (step.Do)
            {
                case PartyMove.Open:
                    // A game is not pulled away from anybody. It may not be saved.
                    if (_window.InGame && !_wanted) { _watch.Skip(); Tell(party.Host, $"The party watches {now.Item.Title}", "Open the menu, then Party, to watch along."); break; }
                    _wanted = false;
                    await Open(now.Item, step.At);
                    break;
                case PartyMove.Pause or PartyMove.Play:
                    if (!Host && !party.Open && here.Player.Paused != now.Paused && now == _steady && Environment.TickCount64 - _toldHost > 30_000)
                    {
                        _toldHost = Environment.TickCount64;
                        Tell(party.Host, now.Paused ? $"{Name(party.Host)} has paused" : $"Only {Name(party.Host)} can pause", "The host of the party chooses what is on, and pauses and skips for everybody.");
                    }
                    Put(step.Do == PartyMove.Pause, step.At);
                    break;
                case PartyMove.Tell: _told = true; await Try(new(PartyDo.Sync, now.Item.Id, At: step.At, On: step.Paused)); break;
                case PartyMove.Next: await Try(new(PartyDo.Next, now.Item.Id, On: true)); break;
            }
            _steady = now;
        }
        finally { _looking = false; }
    }

    /// <summary>The last look saw this on already, so a player that is paused now was paused here.</summary>
    private PartyPlay? _steady;
    private long _toldHost = -30_000;
    private bool _noName;

    // ---- The small picture ----

    private PartyWatch _small = new();
    private bool _noCorner;

    /// <summary>The person here goes to another page or app. The party's film goes on small.</summary>
    internal void Browse() { if (With) { _watch.Leave(); _ = Look(); } }

    private async Task Small(Party party, PartyPlay now, Seen here, long clock)
    {
        if (_watch.With) _noCorner = false;
        if (!_watch.Browsing || _noCorner || _window.InGame) { Corner.Close(); return; }
        Corner.Silent = here.App is not null && !here.Player.Paused; // Two films at once can't be listened to.
        if (Corner.Item?.Id != now.Item.Id)
        {
            _small = new();
            if (now.Item.App != PartyPlaces.Plex) await _window.Web.Forget(now.Item.App); // Some services let nobody watch in two places.
            _ = Corner.Open(now.Item, now.Where(clock));
            return;
        }
        // It follows like a guest's and never decides anything, whoever looks at it.
        var seen = await Corner.Now();
        _length = seen.Length;
        var step = _small.Step(party with { Host = "", Open = false }, Me, seen, clock);
        if (step.Do is PartyMove.Pause or PartyMove.Play) Corner.Put(step.Do == PartyMove.Pause, step.At);
        else if (step.Do == PartyMove.Next) await Try(new(PartyDo.Next, now.Item.Id, On: true));
    }

    /// <summary>One press leads to what the others watch or play.</summary>
    internal bool MayGo => Party?.Now?.Item is { } on && (on.App == PartyItem.Game ? on.By != Me && !Plays : !With);
    /// <summary>How much of what is on is over, from 0 to 1. Null while nobody here knows how long it is.</summary>
    internal double? Part => Party?.Now is { } now && _clock.Known && (With ? _here.Length : _length) is > 0 and var all ? Math.Clamp(now.Where(_clock.At(Environment.TickCount64)) / (double)all, 0, 1) : null;
    private long _length;
    internal Task<PlexItem?> Find(PartyItem item) => _window.HasPlex && PartyPlaces.IsPlex(item.Key) ? _window.FindForParty(item.Key) : Task.FromResult<PlexItem?>(null);

    /// <summary>The button of the party: to what it has on, and otherwise to its page.</summary>
    internal void Go()
    {
        if (!There) return;
        if (!MayGo) _window.OpenParty();
        else if (Party!.Now!.Item is { App: PartyItem.Game } game) Join(game);
        else Return();
    }

    private void Return() { (_wanted, _noCorner) = (true, false); _watch.Return(); _ = Look(); }

    /// <summary>The page of a party's film in its app, at this place where the app knows how.</summary>
    internal static string? Address(PartyItem item, long at) => PartyPlaces.Address(item.App, item.Key) is not { } url ? null
        : item.App is "youtube" or "netflix" ? new WebPlace(item.App, item.Key, item.Title, "", null, at > 10_000 ? at / 1000.0 : 0, 0, 0).Url : url;

    // ---- Games ----

    private PartyItem? _game;
    private Screen? _page;
    /// <summary>The page with somebody else's game is open.</summary>
    private bool Plays => _page is { } p && _window.Has(p) && _window.Plugins.Apps.FirstOrDefault(a => a.Id == PartyItem.Game)?.With?.Invoke() != false;

    /// <summary>Somebody in the party runs a game now, or none any more. The page itself sees when it is over.</summary>
    private void Game(PartyItem? game)
    {
        var with = With || Plays;
        (_game, _page) = (game, game is null ? _page : null);
        if (game is null || game.By == Me) { _wanted &= game is null; return; }
        // As with films, what the host opens is on for everybody. Only a game of somebody's own stays, for it may not be saved.
        if (!_wanted && !with && _window.InGame)
            Tell(game.By, $"{Name(game.By)} plays {game.Title}", "Open the menu, then Party, to look on and play along.");
        else Join(game);
    }

    /// <summary>To the next of the queue. A game opens here, where it runs, and is on for the others from there.</summary>
    private void Start(PartyItem next) { if (next.App == PartyItem.Game) Join(next); else Come(new(PartyDo.Play, next.Id)); }

    private void Join(PartyItem game)
    {
        _wanted = false;
        if (_window.Plugins.Apps.FirstOrDefault(a => a.Id == game.App) is not { Join: { } join } app)
        {
            Tell(null, $"Can't join {game.Title}", _window.Plugins.Installed.Any(m => m.Id == game.App) ? "The app Retro games is too old for it, or turned off. See Settings, Plugins." : "It needs the app Retro games. Add it under Settings, Plugins. The game itself is not needed.");
            return;
        }
        if (_window.PluginTakes(app, game) is { } front) _page = front;
        else _window.OpenPlugin(app with { Open = () => _page = join(game) });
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
        if (_window.Playback is { Active: true, Item: { } item } play) return new(PartyPlaces.Plex, Key(item), play.Now with { Busy = play.Now.Busy || _window.Voice.IsOpen }, play.Time.Length);
        if (_window.Playback.Ending || _window.Web.App is null) return default;
        _film = await _window.Web.FilmNow();
        if (_film is not { } f) return default;
        return new(f.App, f.Key, f.Player with { Ready = !f.Fixed, Busy = f.Player.Busy || _window.Voice.IsOpen }, f.Length, f.Ended);
    }

    /// <summary>What is on here, as the party would call it. Null when it can't be watched together.</summary>
    private PartyItem? Item() => _window.Playback is { Active: true, Item: { } i } ? Of(i) : Of(_film);
    private static PartyItem? Of(WebHost.Film? f) => f is { Key: { } key } ? new("", f.App, key, f.Title, f.Picture, "") : null;
    private string? Key(PlexItem i) => PartyPlaces.PlexKey(i, _window.PlexId);
    /// <summary>Its picture stays out, for its address leads to somebody's own server.</summary>
    internal PartyItem? Of(PlexItem i) => Key(i) is not { } key ? null
        : new("", PartyPlaces.Plex, key, i.Type == "episode" ? $"{i.DisplayTitle} S{i.ParentIndex} E{i.Index}" : i.Title, null, "");

    private async Task Open(PartyItem item, long at)
    {
        if (item.App == PartyPlaces.Plex)
        {
            PlexItem? found = null;
            var why = "It is not in the Plex library this VibeCast uses.";
            if (!PartyPlaces.IsPlex(item.Key)) why = "It has no name that Plex knows.";
            else if (!_window.HasPlex) why = "This VibeCast is not connected to Plex.";
            else
                try { found = await _window.FindForParty(item.Key); }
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

    /// <summary>What leads to the party at the top of a page: the faces of those in it, only one's own without others, or who asks to come along.</summary>
    internal Chip Chip(ChipRow row)
    {
        var (party, call) = (Party, Calls.FirstOrDefault());
        var asked = party is null && call is not null;
        var chip = row.Add(!There ? _link.Online && _link.Me is null ? "Say who you are" : _link.State is null ? "Party" : "Party (offline)" : asked ? $"{Name(call!.From)} invites you" : party is { Members.Count: > 1 } ? $"Party of {party.Members.Count}" : "Party", _window.OpenParty, 22);
        chip.Tag = "party";
        if (asked && Who(call!.From) is { } who) { chip.Show(PartyLook.Circle([who], 34)); chip.Current = true; }
        else if (party is not null) chip.Show(PartyLook.Circle(Crowd(), 34, 4));
        else if (_link.Me is { } me) chip.Show(PartyLook.Circle([me], 34));
        else chip.Icon(MenuIcons.People);
        chip.CornerRadius = new System.Windows.CornerRadius(14);
        return chip;
    }

    /// <summary>The lines for VibeCast's own menu. None without a server.</summary>
    internal IEnumerable<MenuItem> Items()
    {
        if (!There) yield break;
        foreach (var call in Calls)
            yield return new($"Join {Name(call.From)}'s party", () => Join(call), Then.Leave) { Icon = MenuIcons.Check, Help = "Watch or play the same thing at the same time, each in their own home." };
        if (Corner.IsOpen && Party?.Now is { } small) yield return new("Back to the party", Return, Then.Leave) { Icon = MenuIcons.Screen, Value = () => TitleMenus.Short(small.Item.Title), Help = "Opens the small picture in full, where the others are." };
        // While nothing is on, it has the whole screen.
        var page = _window.Shows;
        yield return new("Party", () => { if (page) _window.OpenParty(); }, page ? Then.Leave : Then.Close)
        {
            Icon = MenuIcons.People, Help = "Watch together with others on your server, line up what comes next, and write to each other.",
            Value = () => _unread.Values.Sum() is > 0 and var n ? $"{n} new" : Party is { } p ? p.Members.Count == 1 ? "Only you" : $"{p.Members.Count} people" : "",
            Sub = page ? null : Menu,
        };
        if (page && Party is { } mine) yield return Leave(mine);
    }

    /// <summary>How to react without the menu, with what is in somebody's hand.</summary>
    private static string Quick => InHand.With switch
    {
        Core.Hand.Remote => "hold Back", Core.Hand.Controller => "press the left stick in, or both in a game", _ => "F2",
    };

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
        else if (on is not null && !With) yield return new("Watch with the party", Return, Then.Leave) { Icon = MenuIcons.Play, Value = () => TitleMenus.Short(on.Title), Help = "Opens it here, where the others are." };
        if (on is { App: not PartyItem.Game } && !With)
        {
            if (Host) yield return new(party!.Now!.Paused ? "Go on for everybody" : "Pause for everybody", () => { if (Party?.Now is { } p) Ask(new(PartyDo.Sync, p.Item.Id, At: p.Where(_clock.At(Environment.TickCount64)), On: !p.Paused)); }) { Icon = party.Now.Paused ? MenuIcons.Play : MenuIcons.Pause, Help = "What the party watches." };
            yield return new("Small picture", () => { if (_noCorner) (_noCorner, _wanted) = (false, false); else _noCorner = true; if (!_noCorner && !_watch.Browsing) _watch.Browse(); _ = Look(); }, Then.Stay)
            {
                Icon = MenuIcons.Screen, On = () => !_noCorner && _watch.Browsing, Help = "What the party watches, in the corner while you look around. It comes back by itself the next time you leave the film.",
            };
        }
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
                if (Host) yield return new(on is null ? "Start the queue" : "Skip to the next", () => { if (Party is { Queue: [var first, ..] }) Start(first); }) { Icon = MenuIcons.Next, Value = () => TitleMenus.Short(Party?.Queue.FirstOrDefault()?.Title) };
            }
            if (CanReact)
                yield return new("React", () => OpenWheel()) { Icon = MenuIcons.Person, Help = $"Sends an emoji that flies out of your icon on everybody's screen. Quicker: {Quick}." };
            yield return WriteLine("Messages", null, "What everybody in the party writes.");
        }
        yield return MenuItem.Heading(party is null ? "People" : "In the party");
        if (party is not null) foreach (var m in party.Members.Where(m => m != Me)) yield return Of(m, party);
        if (party is { Members.Count: 1 }) yield return new("Only you so far", () => { }, Then.Stay) { Icon = MenuIcons.Person, Help = "Invite somebody from the list below." };
        var others = _link.People.Where(p => p.Id != Me && party?.Members.Contains(p.Id) != true).OrderByDescending(p => p.Online).ThenBy(p => p.Name).ToList();
        if (party is not null && others.Count > 0) yield return MenuItem.Heading("Others");
        foreach (var p in others) yield return Of(p.Id, party);
        if (others.Count == 0 && party is null) yield return new("Nobody else yet", () => { }, Then.Stay) { Icon = MenuIcons.Person, Help = "Let others in to your server first: Settings, VibeCast, Server, Invite somebody." };
        if (party is null) yield break;
        yield return MenuItem.Heading("The party");
        foreach (var rule in Rules()) yield return rule;
        yield return Leave(party);
    }

    /// <summary>How the party goes.</summary>
    internal IEnumerable<MenuItem> Rules()
    {
        if (Party is not { } party) yield break;
        var set = _window.Settings;
        void Set(bool come, bool stay) { (set.PartyFaces, set.PartyFacesStay) = (come, stay); set.Save(); if (come) ShowFaces(); else Gone(); }
        yield return new("People on the screen", () => { })
        {
            Icon = MenuIcons.People, Value = () => !set.PartyFaces ? "Never" : set.PartyFacesStay ? "Always" : "Now and then", Help = "Everybody's icon over films, with reactions and messages. Only changes your own screen.",
            Sub = () =>
            [
                new("Now and then", () => Set(true, false)) { Radio = true, On = () => set.PartyFaces && !set.PartyFacesStay, Help = "They come when somebody reacts, writes, joins or leaves, and go again." },
                new("Always", () => Set(true, true)) { Radio = true, On = () => set.PartyFaces && set.PartyFacesStay, Help = "They stay at the left edge for as long as something is on." },
                new("Never", () => Set(false, false)) { Radio = true, On = () => !set.PartyFaces, Help = "Messages still show at the top right." },
            ],
        };
        if (Host)
        {
            yield return new("Everybody may pause", () => Ask(new(PartyDo.Open, On: !party.Open)), Then.Stay) { Icon = MenuIcons.Pause, On = () => Party?.Open == true, Help = "Off, only you pause and move through the film." };
            foreach (var item in _window.Plugins.Apps.SelectMany(a => a.Party?.Invoke() ?? [])) yield return item;
            if (party.Now is not null) yield return new("Stop for everybody", () => Ask(new(PartyDo.Stop))) { Icon = MenuIcons.Stop, Help = "The party stays. What is on goes on for each alone." };
        }
    }

    /// <summary>Leaving is one press. A host with others there has the choice what becomes of them.</summary>
    private MenuItem Leave(Party party) => Host && party.Members.Count > 1
        ? new("Leave or end the party", () => { }) { Icon = MenuIcons.Leave, Sub = Ways, Help = "Go alone and let the others continue, or end it for everybody." }
        : new(Host ? "End the party" : "Leave the party", () => Go(PartyDo.Leave)) { Icon = MenuIcons.Leave, Help = "What is on here goes on for you alone." };

    private IEnumerable<MenuItem> Ways() =>
    [
        new("Leave the party", () => Go(PartyDo.Leave)) { Icon = MenuIcons.Leave, Help = "The others go on, and one of them becomes the host." },
        new("End it for everybody", () => Go(PartyDo.End)) { Icon = MenuIcons.Stop, Help = "Nobody is in it any more, and what was written in it is gone. What is on goes on for each alone." },
        new("Stay", () => { }) { Icon = MenuIcons.Previous },
    ];

    private async void Go(string how) { _leaves = true; if (!await Try(new(how))) _leaves = false; }
    /// <summary>It was this one who left, so nobody needs to say so.</summary>
    private bool _leaves;

    /// <summary>What there is to do on the page of the party, as buttons. The last says whether it is what most would want now.</summary>
    internal IEnumerable<(string Label, string Icon, Action Do, bool First)> Actions()
    {
        if (!There)
        {
            if (_link.Online && _link.Me is null) yield return ("Say who you are", MenuIcons.Person, () => _window.Open(new JoinScreen(_window)), true);
            yield return ("The server", SettingsScreen.ServerIcon, () => _window.ShowSettings("Server"), false);
            yield break;
        }
        foreach (var call in Calls)
        {
            yield return ($"Join {Name(call.From)}'s party", MenuIcons.Check, () => Join(call), true);
            yield return ("No thanks", MenuIcons.Minus, () => Ask(new(PartyDo.Decline, call.Party)), false);
        }
        if (Party is not { } party)
        {
            if (_link.May.Host || MayBringIn) yield return ("Invite", MenuIcons.Plus, () => _window.ShowMenu(null, Asked, "Invite"), Calls.Count == 0);
            yield return ("Profiles", MenuIcons.Person, () => _window.ShowMenu(null, Mine, "Profiles"), false);
            yield return ("The server", SettingsScreen.ServerIcon, () => _window.ShowSettings("Server"), false);
            yield break;
        }
        var on = party.Now;
        if (MayGo) yield return (on!.Item.App == PartyItem.Game ? "Join the game" : "Watch", MenuIcons.Play, Go, true);
        if (Host && on is { Item.App: not PartyItem.Game })
            yield return (on.Paused ? "Go on" : "Pause", on.Paused ? MenuIcons.Play : MenuIcons.Pause, () => Ask(new(PartyDo.Sync, on.Item.Id, At: on.Where(_clock.At(Environment.TickCount64)), On: !on.Paused)), false);
        if (Host && party.Queue is [var first, ..]) yield return (on is null ? "Start the queue" : "Next", MenuIcons.Next, () => Start(first), on is null);
        if (CanReact) yield return ("React", MenuIcons.Person, () => _window.React(), false);
        yield return ("Write", MenuIcons.Mail, () => Write(null), false);
        yield return ("Invite", MenuIcons.Plus, () => _window.ShowMenu(null, Asked, "Invite"), party.Members.Count == 1);
        yield return ("More", MenuIcons.Settings, () => _window.ShowMenu(null, () => Rules().Concat(Mine()), "The party"), false);
        if (Host && party.Members.Count > 1) yield return ("Leave or end", MenuIcons.Leave, () => _window.ShowMenu(null, Ways, "The party"), false);
        else yield return (Host ? "End the party" : "Leave the party", MenuIcons.Leave, () => Go(PartyDo.Leave), false);
    }

    /// <summary>Somebody new can be let in to the server from here.</summary>
    private bool MayBringIn => _link.State?.May is null || _link.May.Invite;

    /// <summary>Whom one can ask to come along.</summary>
    private IEnumerable<MenuItem> Asked()
    {
        if (Party is not null || _link.May.Host)
            foreach (var p in _link.People.Where(p => p.Id != Me && Party?.Members.Contains(p.Id) != true).OrderByDescending(p => p.Online).ThenBy(p => p.Name))
                yield return new(p.Name, () => Invite(p.Id), Then.Stay)
                {
                    Icon = MenuIcons.Person, Value = () => Party?.Invited.Contains(p.Id) == true ? "Invited" : p.Online ? "Here now" : "Away", Help = $"{p.Name} is asked whether to join{(Party is null ? " a party with you" : "")}.",
                };
        if (MayBringIn) yield return new("Somebody new", () => _window.ShowSettings("Server"), Then.Leave) { Icon = MenuIcons.Plus, Help = "Whoever is not on the server yet needs a code first. Choose Invite somebody there." };
    }

    /// <summary>Who one is, here and on Plex, and everything about that.</summary>
    internal IEnumerable<MenuItem> Mine()
    {
        if (!There) yield break;
        var mine = _link.People.Where(p => _link.State?.Mine is { } all ? all.Contains(p.Id) : p.Id == Me).ToList();
        yield return MenuItem.Heading("Who is this?");
        foreach (var p in mine)
            yield return new(p.Name, async () => { if (p.Id != Me && await _link.Ask(c => c.Use(p.Id)) is { } wrong) Tell(null, "That did not work", wrong); }, Current: p.Id == Me)
            {
                Icon = MenuIcons.Person, Help = p.Id == Me ? "This is you now." : $"Changes to {p.Name}, with their name, icon and saves.",
            };
        yield return new("Edit your profile", () => ServerScreen.Edit(_window), Then.Leave) { Icon = MenuIcons.Settings, Help = "Change your name, icon and colour. Everybody on the server sees it at once." };
        if (_link.May.AddPerson) yield return new("Add a profile", () => _window.Open(new JoinScreen(_window)), Then.Leave) { Icon = MenuIcons.Plus, Help = "For somebody else who uses this VibeCast. Choose Somebody new." };
        foreach (var p in _window.PlexPeople("Who's watching on Plex?")) yield return p;
        yield return MenuItem.Heading("More");
        yield return new("The server and its people", () => _window.ShowSettings("Server"), Then.Leave) { Icon = SettingsScreen.ServerIcon, Help = "Who is on it, invitations for new people, and your other VibeCasts." };
        yield return new("Accounts", () => _window.ShowSettings("Accounts"), Then.Leave) { Icon = MenuIcons.About, Help = "The services VibeCast is signed in to, and signing out of each." };
    }

    /// <summary>Brings up what was written, with keys to write on.</summary>
    internal void Write(string? with) { _unread.Remove(with ?? ""); _note.Close(); Talk.Open(with); }

    private MenuItem Queue(PartyItem item) => new("Add to the queue", () => Add(item)) { Icon = MenuIcons.Plus, Value = () => TitleMenus.Short(item.Title), Help = $"{item.Title} comes after what is lined up already." };

    private MenuItem WriteLine(string label, string? with, string help) => new(label, () => Write(with))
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
        if (Calls.Find(c => c.From == id) is { } call)
        {
            yield return new($"Join {Name(id)}'s party", () => Join(call), Then.Leave) { Icon = MenuIcons.Check };
            yield return new("No thanks", () => Ask(new(PartyDo.Decline, call.Party))) { Icon = MenuIcons.Minus, Help = "The invitation goes away." };
        }
        if (!inside && (party is not null || _link.May.Host)) yield return new(party?.Invited.Contains(id) == true ? "Invite again" : "Invite to watch together", () => Invite(id)) { Icon = MenuIcons.Plus, Help = $"{Name(id)} is asked whether to join{(party is null ? " a party with you" : "")}." };
        yield return WriteLine("Write a message", id, $"Only you and {Name(id)} can read it.");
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
        Icon = i.App == PartyItem.Game ? MenuIcons.Pad : MenuIcons.Film, Value = () => Name(i.By), Help = $"{(i.App == PartyItem.Game ? "Retro games" : WebApp.All.FirstOrDefault(a => a.Id == i.App)?.Name ?? "Plex")}, added by {(i.By == Me ? "you" : Name(i.By))}.",
        Sub = () => QueueItem(i),
    }) ?? [];

    internal IEnumerable<MenuItem> QueueItem(PartyItem i)
    {
        if (Host)
        {
            yield return new("Play now", () => Start(i)) { Icon = MenuIcons.Play, Help = "Opens it for everybody in the party." };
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
        if (await Try(new(PartyDo.Play, Item: item, At: at)) && first) Tell(null, "Your party has begun", "Open the menu, then Party, to invite somebody.");
    }

    private async void Add(PartyItem item) { if (await Try(new(PartyDo.Add, Item: item))) Tell(null, "Added to the queue", item.Title); }

    /// <summary>The lines for a title in Plex, before it plays.</summary>
    internal IEnumerable<MenuItem> For(PlexItem title)
    {
        if (!There || !title.IsPlayable || Of(title) is not { } item) yield break;
        if (Party is null ? _link.May.Host : Host) yield return new(Party is null ? "Watch together" : "Put on for everybody", () => PlayThis(item, 0), Then.Leave) { Icon = MenuIcons.People, Help = "For others on your server who have it in the Plex library they use." };
        if (Party is not null) yield return Queue(item);
    }

    internal void Reposition() { _note.Reposition(); Talk.Reposition(); Faces.Reposition(); _across.Reposition(); Wheel.Reposition(); Corner.Reposition(); }
    internal void Close() { _tick.Stop(); _note.Close(); Talk.Close(); Gone(); Wheel.Close(); Corner.Close(); }

#if DEBUG
    internal string Describe() => $"together there={There} party={(Party is { } p ? $"{p.Members.Count} host={Name(p.Host)} queue={p.Queue.Count} now={p.Now?.Item.Title} paused={p.Now?.Paused}" : "none")} calls={Calls.Count} with={With} aside={_watch.Aside} "
        + $"here={_here.App}:{_here.Key} at={_here.Player.At} goal={(_clock.Known ? Party?.Now?.Where(_clock.At(Environment.TickCount64)) : null)} talk={Talk.IsOpen} note={_note.Said} wheel={Wheel.IsOpen} {Faces.Describe()} {_across.Describe()} {Page?.Describe()} {Corner.Describe()} browsing={_watch.Browsing}";
#endif
}
