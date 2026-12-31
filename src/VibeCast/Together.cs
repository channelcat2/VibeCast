using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Watching together with others on the VibeCast server: the party somebody is in, what it has on, its queue, and messages. While a party
/// has something on, this opens it here, with the sign-in of whoever sits here, and keeps it in step with the others.
/// </summary>
public sealed partial class Together
{
    private const int LookMs = 600, PingMs = 10_000;

    private readonly MainWindow _window;
    private readonly ServerLink _link;
    private readonly PartyWatch _watch = new();
    private readonly FarClock _clock = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(LookMs) };
    private readonly Dictionary<string, int> _unread = []; // By person, and "" for the party.
    private readonly DispatcherTimer _gameTick = new() { Interval = TimeSpan.FromMilliseconds(1000) };
    private readonly NoteView _note;
    private ServerState? _before;
    private bool _looking, _wanted;
    private long _pinged;
    private int _pings;
    private Seen _here;
    private WebHost.Film? _film, _chosen;

    internal TalkView Talk { get; }
    internal PartyFaces Faces { get; }
    internal QuickSay Quick { get; }
    internal PartyCorner Corner { get; }
    internal PartyCard Card { get; }
    internal PartyTab Tab { get; }
    internal PartyTouch Touch { get; }

    internal Together(MainWindow window, ServerLink link, WebShelf shelf)
    {
        (_window, _link) = (window, link);
        _note = new(window);
        Talk = new(window, this, link);
        (Faces, _across) = (new(window), new(window, true));
        Corner = new(window, shelf);
        (Quick, Touch) = (new(window, this), new(window, this));
        Aim = new(window, this);
        (Card, Tab) = (new(window, this), new(window, this));
        Polls = new(window, this);
        _gameTick.Tick += (_, _) => ReportGame();
        window.Web.Shrunk += OnShrunk;
        window.Web.SmallGone += () => { Corner.Release(); _ = Look(); };
        window.Web.SmallChosen += Return;
        window.Web.Chosen += film => Picked(Of(film), film.Player.At);
        window.Web.Refused += OnRefused;
        window.Web.Fronts += () => Faces.Fronts();
        link.Changed += OnChanged;
        link.Heard += OnHeard;
        _tick.Tick += async (_, _) => await Look();
        _afterShots.Tick += (_, _) => { Shots.Rest(); if (!Shots.IsOpen) _afterShots.Stop(); }; // A film is quicker without a window over it.
        if (Faces.Stage is { } stage) stage.Happens = (who, cue, thing, mouth) => _window.Dispatcher.BeginInvoke(() => Happens(who, cue, OnPage(thing), OnPage(mouth)));
        StartCard();
        StartFollow();
        StartNeeds();
        StartSocial();
        StartBack();
    }

    internal NoteView Note => _note;
    /// <summary>What the party has is another now.</summary>
    internal event Action? Changed;
    /// <summary>The server is there and knows parties.</summary>
    public bool There => _link.Online && _link.State is { Clock: > 0, Me: not null, Closed: null };
    public Party? Party => There ? _link.State?.Party : null;
    internal List<PartyCall> Calls => There ? _link.State?.Calls ?? [] : [];
    internal string Me => _link.State?.Me ?? "";
    internal bool Host => Party is { } p && p.Host == Me;
    /// <summary>The party's film is on here, so nothing may pause it without meaning to.</summary>
    public bool With => Party?.Now is not null && _watch.With;
    /// <summary>The next one comes from the queue, not from the app.</summary>
    public bool HasNext => With && Party!.Next() is not null;

    public string Name(string id) => id == Me ? "You" : Who(id)?.Name ?? "Someone";
    internal Person? Who(string id) => _link.People.FirstOrDefault(p => p.Id == id) ?? Guests(Party).FirstOrDefault(p => p.Id == id);
    /// <summary>Those who take part with nothing but their phone.</summary>
    private static IEnumerable<Person> Guests(Party? party) => party?.Phones?.Where(p => p.Of is null).Select(p => new Person(p.Id, p.Name, "", p.Colour) { Avatar = p.Avatar, Online = p.Online }) ?? [];
    internal bool IsGuest(string id) => Party?.Phones?.Any(p => p.Of is null && p.Id == id) == true;

    /// <param name="act">What a press on it does, or the button of the party while it is up. Without one a click opens the panel.</param>
    private void Tell(string? who, string title, string text, NoteAct? act = null) => _note.Show(who is null ? null : Who(who), title, text, act: act);

    private async void Ask(PartyAsk ask) => await Try(ask);

    private async Task<bool> Try(PartyAsk ask)
    {
        if (await _link.Ask(c => c.Party(ask)) is not { } wrong) return true;
        Tell(null, "Something went wrong", wrong);
        return false;
    }

    // ---- What changes at the server ----

    private ServerState? _lastSocial;
    private void OnChanged()
    {
        var (old, now) = (_before, There ? _link.State : null);
        SocialChanged(_lastSocial, now);
        _lastSocial = now;
        if (now is null) { _check.Stop(); _tick.Stop(); _gameTick.Stop(); _sent = null; Talk.Refresh(); Quick.Close(); Corner.Close(); Card.Close(); Polls.Close(); _see.Stop(); Follows(); _window.Web.InParty = false; (_window.Web.Fixed, _window.Web.Kept) = (false, false); Changed?.Invoke(); return; } // What was known stays, so that nothing is told twice when it comes back.
        _before = now;
        if (old is null && now.Party?.Now is not null) _watch.Back();
        // First of all, so that they change their clothes where they are instead of being there anew in others.
        foreach (var one in now.People) if ((one.Id != Me || !_dressing) && Avatar.Dress(one.Id, one.Avatar)) Faces.Wear(one.Id, one.Avatar);
        var others = now.Party is { } with && old is not null && now.People.Any(n => with.Members.Contains(n.Id) && old.People.Find(o => o.Id == n.Id) is { } o && (o.Avatar, o.Face, o.Colour) != (n.Avatar, n.Face, n.Colour));
        TakeHeres(now.Party);
        _latest.Enter(now.Party?.Id);
        CountUnread();
        var back = Missing(old, now);
        foreach (var call in now.Calls ?? [])
            if (old?.Calls?.Contains(call) != true && !Quiet)
                Tell(call.From, $"{Name(call.From)} invites you to watch together", "", new("Join", () => Join(call), () => Calls.Contains(call)));
        if (old?.Party is { } ended && now.Party is null && !_leaves) Tell(ended.Host, "Party ended", $"{Name(ended.Host)} ended the party or removed you.");
        else if (old?.Party is not null && now.Party is null) _note.Close(); // What it said was about the party that was left.
        _leaves = false;
        if (now.Party is null) { _new = false; Card.Close(); }
        else if (old is not null && old.Party?.Id != now.Party.Id) { _new = true; if (!_window.Settings.PartyKnown) { _window.Settings.PartyKnown = true; _window.Settings.Save(); } }
        if (old?.Party is { } a && now.Party is { } b && a.Id == b.Id)
        {
            foreach (var m in b.Members.Except(a.Members)) Tell(m, $"{Name(m)} joined the party", b.Now is { } on ? $"Watching {on.Item.Title} with you." : "Ready to watch together.");
            foreach (var m in a.Members.Except(b.Members)) if (m != Me) Tell(m, $"{Name(m)} left the party", "");
            foreach (var phone in b.Phones?.Where(q => a.Phones?.Any(o => o.Id == q.Id) != true) ?? [])
                if (phone.Of is null) Tell(phone.Id, $"{phone.Name} joined with a phone", b.Host == Me ? "To disconnect it, choose Phones in the party menu." : "");
                else if (phone.Of == Me && !Phones.On) Tell(Me, "Phone connected", "It acts as you in the party.");
            if (b.Host != a.Host) Tell(b.Host, b.Host == Me ? "You're now the host" : $"{Name(b.Host)} is now the host", b.Host == Me ? "You control what plays." : "They control what plays.");
            else if (b.Host != Me) SayRules(a, b);
            SayMuted(a, b);
            foreach (var i in b.Queue.Where(i => i.By != Me && a.Queue.All(o => o.Id != i.Id)))
            {
                if (i.App != PartyItem.Game) Tell(i.By, $"{Name(i.By)} added to the queue", i.Title, b is { Now: null } && MayPut(i) ? PlayIt(i.Id) : SeeQueue);
                else Tell(i.By, $"{Name(i.By)} wants to play {i.Title}", "", b.Host == Me ? new("Start game", () => Start(i), () => Party?.Queue.Any(q => q.Id == i.Id) == true) : null);
            }
            var alone = b.Members.Count < 2;
            if (b.Now?.Item.Id != a.Now?.Item.Id) _newAt = Environment.TickCount64;
            if (b.Now is { } next && a.Now?.Item.Id != next.Item.Id && !alone && !b.Apart)
                Card.Changed((next.By ?? b.Host) == Me ? "Now playing for everyone" : a.Queue.Any(i => i.Id == next.Item.Id) ? "Next in the queue" : $"{Name(next.By ?? b.Host)} changed what's playing", next.Item);
            if (b.Now is null && a.Now?.Item is { App: PartyItem.Game } mine && mine.By == Me) AfterGame();
            if (b.Now is null && a.Now is { Item.App: not PartyItem.Game } && !alone) Tell(b.Host, "Shared playback ended", "You can keep watching on your own.");
            if (b.Now is { } n2 && a.Now is { } o3 && n2.Item.Id == o3.Item.Id && n2.Paused == o3.Paused && With && !_told && Environment.TickCount64 - _newAt > 20_000 && Math.Abs(n2.At - o3.Where(n2.Since)) > 8000)
                {
                var by = n2.By ?? (b.Open ? null : b.Host); // An older server doesn't say who it was.
                Tell(by, by is null ? $"Skipped to {Ui.Time(n2.At)}" : $"{Name(by)} skipped to {Ui.Time(n2.At)}", "For everyone in the party.");
            }
            if (b.Now is { } n && a.Now is { } o2 && n.Item.Id == o2.Item.Id && n.Paused != o2.Paused && n.For is null && o2.For is null && !alone && (With || Corner.IsOpen) && (n.By is not null || !_told))
            {
                // Everybody sees who it was, also whoever did it, and so that it reached the others.
                var by = n.By ?? (b.Open ? null : b.Host);
                Tell(by, by is null ? n.Paused ? "Paused for everyone" : "Resumed" : $"{Name(by)} {(n.Paused ? "paused" : "resumed")}", by is null ? "" : "For everyone in the party.");
            }
        }
        else if (now.Party is { Members.Count: > 1, Now: { } on } came && old is not null && came.Host != Me) Card.Changed($"You joined {Name(came.Host)}'s party", on.Item);
        OnPolls(old?.Party, now.Party);
        Welcome();
        _told = false;
        // Their pictures are there before somebody opens the menu, and only during a party.
        if (CanReact != _pictures) { _pictures = CanReact; if (_pictures) _ = Task.Run(() => Emoji.Warm([.. Reaction.All, Reaction.Gun, QuickSay.Target, "laser", .. Pokes.All.Select(k => k.Id)])); else Emoji.Forget(); }
        var (came2, went) = old?.Party is { } o && now.Party is { } p && o.Id == p.Id ? (p.Members.Except(o.Members).Concat(Guests(p).Select(g => g.Id).Except(Guests(o).Select(g => g.Id))).ToList(), o.Members.Except(p.Members).Any(m => m != Me)) : ([], false);
        if (went)
        {
            // Those who were not up yet come up first, so that they can wave.
            if (!Faces.IsOpen && old!.Party!.Members.Count > 1) ShowFaces(crowd: Crowd(null, old.Party));
            ShowFaces(bye: true);
            if (!CanReact) Quick.Close();
        }
        else if (!CanReact) { Quick.Close(); Gone(); }
        else if (back || others && !Talk.IsOpen) ShowFaces(); // Whoever has other clothes or another colour wants to be seen.
        else if (!Talk.IsOpen && old?.Party is var was && (was?.Id != now.Party!.Id || !was.Members.SequenceEqual(now.Party.Members) || !Guests(was).Select(g => g.Id).SequenceEqual(Guests(now.Party).Select(g => g.Id)) || was.Now?.Item.Id != now.Party.Now?.Item.Id || !(was.Muted ?? []).SequenceEqual(now.Party.Muted ?? []))) ShowFaces();
        foreach (var m in came2) Faces.Greet(m);
        var game = now.Party?.Now?.Item is { App: PartyItem.Game } g ? g : null;
        if (game?.Id != _game?.Id) Game(game);
        var busy = now.Party is not null && game is null; // Also before anything is on, for what the host opens is for everybody.
        if (busy && !_tick.IsEnabled) (_pinged, _pings) = (0, 0);
        _tick.IsEnabled = busy;
        _gameTick.IsEnabled = game is not null;
        if (game is not null) ReportGame();
        if (!busy) { _watch.Step(null, Me, default, 0); Corner.Close(); }
        else _ = Look();
        _see.IsEnabled = now.Party is { Members.Count: > 1 };
        _ = See();
        Talk.Refresh();
        Corner.Refresh();
        _window.Web.InParty = now.Party is not null;
        (_window.Web.Fixed, _window.Web.Kept) = (Fixed, Kept);
        NeedsChanged(old, now.Party);
        ModeChanged(old, now.Party);
        Changed?.Invoke(); // An open menu shows it too, such as the place of something in the queue.
    }

    /// <summary>What the host lets the others do is another now.</summary>
    private void SayRules(Party was, Party now)
    {
        var host = Name(now.Host);
        if (was.Open != now.Open) Tell(now.Host, now.Open ? "Everyone can pause now" : $"Only {host} can pause now", "This includes resuming and skipping.");
        if (was.Adds != now.Adds && was.Adds is not null) Tell(now.Host, now.Adds != false ? "Everyone can add to the queue now" : $"Only {host} can add to the queue now", "");
        if (was.Switches != now.Switches && was.Switches is not null) Tell(now.Host, now.Switches == true ? "Everyone can change what's playing now" : $"Only {host} can change what's playing now", "");
    }

    /// <summary>What the person here may do in the party.</summary>
    internal bool MayAdd => Party?.MayAdd(Me) == true;
    internal bool MaySwitch => Party?.MaySwitch(Me) == true;
    internal bool MayPut(PartyItem item) => Party?.MayPut(Me, item) == true;
    /// <summary>The party's film is on here, and the person here may neither pause nor move it.</summary>
    internal bool Fixed => With && Party is { Now.Item.App: not PartyItem.Game } p && !p.MayPause(Me);
    private long _refusedAt = -10_000;
    /// <summary>They tried it. A held button says it once.</summary>
    internal void Refused()
    {
        var time = Environment.TickCount64;
        if (Party is not { } p || time - _refusedAt < 2500) return;
        _refusedAt = time;
        Tell(p.Host, $"Only {Name(p.Host)} can pause and skip", "The host can allow it for everyone.");
    }

    /// <summary>They tried to change the channel of the host.</summary>
    internal void RefusedChannel()
    {
        var time = Environment.TickCount64;
        if (Party is not { } p || time - _refusedAt < 2500) return;
        _refusedAt = time;
        Tell(p.Host, $"Only {Name(p.Host)} can change the channel", "The party watches the host's channels.");
    }

    /// <summary>The last change came from here, so it needs no words.</summary>
    private bool _told;
    /// <summary>When the party's film became another.</summary>
    private long _newAt;

    // ---- How it goes for everybody ----

    private readonly Dictionary<string, PartyHere> _heres = [];
    private readonly PartyMirror _mirror = new();
    private PartyHere? _sent;
    private long _sentAt;
    private (string Item, string Why)? _failed;
    /// <summary>Somebody loads, is in step again or the like.</summary>
    internal event Action? Heres;

    private void TakeHeres(Party? party)
    {
        _heres.Clear();
        foreach (var h in party?.Here ?? []) _heres[h.Who] = h;
        // It doesn't know yet, forgot while it was away, or never got the last one. An older answer may also have come after a newer word.
        if (_sent is { } said && (!_heres.TryGetValue(Me, out var known) || (known.Is, known.Item) != (said.Is, said.Item))) _sent = null;
        LogHeres();
    }

    private string _logged = "";
    /// <summary>Writes down who is ready, so that a party which hangs can be explained afterwards. By number, and never by name.</summary>
    private void LogHeres()
    {
        var now = Party is not { } p ? "no party" : string.Join(", ", p.Members.Select((m, i) => $"{(m == Me ? "this one" : $"member {i + 1}")}{(m == p.Host ? " (host)" : "")} {(StateOf(m) is { Length: > 0 } how ? how : "idle")}"));
        if (now == _logged) return;
        _logged = now;
        _window.PartyLog(now);
    }

    internal Seen Seen => _here;
    internal string? SeenTitle => _film?.Title;
    /// <summary>This one took over from one that could not go on.</summary>
    internal void Restarted() => Tell(null, "VibeCast restarted", "Windows stopped drawing it, so it started again where you were.");

    internal bool IsHost => Host;
    /// <summary>There is somebody else in the party.</summary>
    internal bool InOne => Party is { Members.Count: > 1 };
    internal bool HasQueue => Party?.Next() is not null;
    /// <summary>What the party has on of Plex. Null for anything else, or nothing.</summary>
    internal string? NowKey => Party?.Now?.Item is { } i ? i.App == PartyPlaces.Plex ? i.Key : "" : null;

    /// <summary>Whose connection was lost, and when. Most are back in a moment, so nobody is told before that is over.</summary>
    private readonly Dictionary<string, long> _lost = [];
    internal const int LostMs = 4000;
    private bool Here(string person) => Who(person)?.Online == true || _lost.TryGetValue(person, out var at) && Environment.TickCount64 - at < LostMs;

    /// <summary>Sees who lost the connection. True when somebody is back who was gone for the others.</summary>
    private bool Missing(ServerState? old, ServerState now)
    {
        var back = false;
        foreach (var gone in _lost.Keys.Where(m => now.Party?.Members.Contains(m) != true).ToList()) _lost.Remove(gone);
        if (old?.Party?.Id != now.Party?.Id) return false;
        foreach (var m in now.Party?.Members ?? [])
        {
            var (was, on) = (old!.People.Any(p => p.Id == m && p.Online), now.People.Any(p => p.Id == m && p.Online));
            if (was && !on && _lost.TryAdd(m, Environment.TickCount64)) Doze(m, _lost[m]);
            else if (on && _lost.Remove(m, out var at)) back |= Environment.TickCount64 - at >= LostMs;
        }
        return back;
    }

    private async void Doze(string who, long since)
    {
        await Task.Delay(LostMs + 50);
        if (_lost.GetValueOrDefault(who) != since || !There || Party is null) return;
        if (CanReact) ShowFaces();
        Faces.Acts();
        Heres?.Invoke();
    }

    /// <summary>How the party's film or game goes for somebody in it: one of <see cref="PartyIs"/>.</summary>
    internal string StateOf(string person) => Party is { } p && !IsGuest(person) ? PartyIs.Of(p, person, _heres.GetValueOrDefault(person), Here(person)) : PartyIs.Nothing;
    /// <summary>The same in words, or what they do while nothing is on.</summary>
    internal string SayOf(string person)
    {
        if (HostMuted(person)) return "Muted by host";
        if (Silenced(person)) return "Muted";
        if (IsGuest(person)) return Who(person)!.Online ? "On phone" : "Phone is asleep";
        var how = StateOf(person);
        return how != PartyIs.Nothing ? PartyIs.Say(how, _heres.GetValueOrDefault(person), Party?.Now) : !Here(person) ? "Offline" : LackingOf(person).Count > 0 ? Standing(person) : Who(person)?.Doing ?? "Online";
    }

    /// <summary>All of them in one line, with those first for whom it doesn't go well.</summary>
    internal string Summary()
    {
        if (Party is not { Members.Count: > 1 } party) return "";
        string? These(string say, params string[] hows) => party.Members.Where(m => hows.Contains(StateOf(m))).Select(Name).ToList() is { Count: > 0 } who ? $"{say}: {string.Join(", ", who)}" : null;
        var all = new[]
        {
            These("Can't open it", PartyIs.Failed), These("Out of sync", PartyIs.Off), These("Loading", PartyIs.Loading, PartyIs.Buffering), These("Watching an ad", PartyIs.Ad), These("Not watching", PartyIs.Away), These("Offline", PartyIs.Offline),
        }.OfType<string>().ToList();
        if (all.Count > 0) return string.Join("  ·  ", all);
        if (party.Now is not { } now || party.Members.Any(m => StateOf(m) == PartyIs.Nothing)) return "";
        return now.Item.App == PartyItem.Game ? "Everyone is in the game" : now.Paused ? "Everyone is ready" : "Everyone is in sync";
    }

    /// <summary>The host is about to put something else on.</summary>
    /// <summary>What somebody's character does right now.</summary>
    internal AvatarAct ActOf(string person) => StateOf(person) is var how && how == PartyIs.Nothing && !_window.Shows ? AvatarAct.Watch : PartyLook.Act(how, Party?.Now?.Item.App == PartyItem.Game);
    /// <summary>The party's film is on here and runs.</summary>
    internal bool RunsHere => StateOf(Me) is PartyIs.Sync or PartyIs.Off;
    internal bool HostOpens => Party is { } p && StateOf(p.Host) == PartyIs.Opening;

    /// <summary>One that got lost on the way, or that the server had no time for, is said again after this long.</summary>
    private const int AgainMs = 15_000;

    /// <summary>Tells the others how it goes here, when that is another.</summary>
    private void Report(PartyHere h)
    {
        var time = Environment.TickCount64;
        if (_link.State?.Party?.Here is null || h == _sent && time - _sentAt < AgainMs || h.Is == _sent?.Is && h.Item == _sent.Item && h.Behind is null == _sent.Behind is null && time - _sentAt < 900) return; // How far off somebody is may change with each look.
        (_sent, _sentAt) = (h, time);
        _link.Say(new Live(PartyHere.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(h, ServerClient.Json) });
    }

    private void ReportGame()
    {
        if (Party?.Now?.Item is not { App: PartyItem.Game } game) return;
        Report(new(Me, game.By == Me || Plays ? _window.InGame ? PartyIs.Sync : PartyIs.Loading : PartyIs.Away) { Item = game.Id });
    }

    private void OnHere(PartyHere h)
    {
        if (Party is not { } party || !party.Members.Contains(h.Who)) return;
        var before = StateOf(h.Who);
        _heres[h.Who] = h;
        var how = StateOf(h.Who);
        LogHeres();
        if (h.Who == party.Host && h.Who != Me && how == PartyIs.Opening && h.Title is { } title && Who(h.Who) is { } host) Card.Opening(host, $"{host.Name} is changing what's playing", title);
        if (Host && h.Who != Me && how == PartyIs.Failed && before != how) { Tell(h.Who, $"{Name(h.Who)} can't open this", h.Note ?? ""); AskForPlex(); }
        Faces.Acts();
        Heres?.Invoke();
    }

    private void OnHeard(Live live)
    {
        if (live.Kind == "pong" && live.Text?.Split('/') is [var sent, var far] && long.TryParse(sent, out var s) && long.TryParse(far, out var f)) _clock.Take(s, f, Environment.TickCount64);
        if (live.Kind == Reaction.Kind) { React(live); return; }
        if (live.Kind == Shot.Kind) { Hears(live); return; }
        if (live.Kind == Core.Poke.Kind) { Poked(live); return; }
        if (live.Kind == Shot.Aiming) { Watches(live); return; }
        if (live.Kind == Laser.Kind) { Lights(live); return; }
        if (live.Kind == PartyPopup.Kind) { Pops(live); return; }
        if (live.Kind == JoinWish.Kind) { Wished(live); return; }
        if (live.Kind == Recommendation.Kind) { Tipped(live); return; }
        if (live.Kind == PartyHere.Kind) { if (live.Data is { } how && PartyHere.Read(how) is { } h) OnHere(h); return; }
        if (live.Kind != "message" || live.Data is not { } data) return;
        Message? m;
        try { m = System.Text.Json.JsonSerializer.Deserialize<Message>(data, ServerClient.Json); }
        catch (System.Text.Json.JsonException) { return; }
        if (m is not null) Heard(m);
    }

    private string? _heard;
    private void Heard(Message m)
    {
        if (m.Id == _heard) return; // One's own comes twice: as the answer, and as what everybody hears.
        _heard = m.Id;
        if (Silenced(m.From)) return;
        _window.PartyLog($"a message arrived{(m.From == Me ? ", one's own" : "")}");
        if (m.To is null) Keep(m);
        var with = m.To is null ? null : m.From == Me ? m.To : m.From;
        if (m.To is null) { AvatarView.TellAll(m.From, a => a.Talk(700 + Math.Min(4500, m.Text.Length * 55))); }
        if (Talk.Take(m, with)) return;
        // What the party writes shows beside who wrote it, also what is written here, so that everybody sees the same.
        if (m.To is null && CanReact)
        {
            ShowFaces(m.From);
            if (Faces.Say(m.From, Name(m.From), m.Text) || _across.Say(m.From, Name(m.From), m.Text)) { if (m.From != Me && !Quick.IsOpen) { Missed(m, null); Changed?.Invoke(); } return; }
        }
        if (m.From == Me) return;
        Missed(m, with);
        Changed?.Invoke();
        if (m.To is not null && Quiet) return;
        Tell(m.From, m.To is null ? $"{Name(m.From)} to the party" : Name(m.From), m.Text, new("Reply", () => Write(with)));
    }

    // ---- Reactions ----

    /// <summary>Somebody else is in the party to see it, or a phone that sends some.</summary>
    internal bool CanReact => Party is { Members.Count: > 1 } or { Phones.Count: > 0 };

    /// <summary>
    /// Everybody in the party, in the order of the players, which is the same for all of them. With too many for all to be seen, this one and
    /// whoever has to be seen now are among the first. An older server knows no order, and then this one is first.
    /// </summary>
    internal List<Person> Crowd(string? seen = null) => Crowd(seen, Party);
    private List<Person> Crowd(string? seen, Party? party) =>
        [.. WithGuests((party?.Shown(Me, seen, PartyFaces.Most) ?? []).Select(Who).OfType<Person>().ToList(), seen, party)];

    /// <summary>Guests come after those with a VibeCast. One who has to be seen now is among the first too.</summary>
    private static List<Person> WithGuests(List<Person> crowd, string? seen, Party? party)
    {
        crowd.AddRange(Guests(party));
        if (crowd.FindIndex(p => p.Id == seen) is >= PartyFaces.Most and var at) { var who = crowd[at]; crowd.RemoveAt(at); crowd.Insert(PartyFaces.Most - 1, who); }
        return crowd;
    }

    /// <summary>The name with the number of the player, such as "P2 Bo", once there is more than one.</summary>
    internal string Numbered(string id) => PlaceOf(id) is { } n ? $"P{n + 1} {Name(id)}" : Name(id);
    /// <summary>Which player somebody is in the party's games, from 0. Null for somebody who only watches, and while nobody else is there.</summary>
    internal int? PlaceOf(string id) => Party is { Members.Count: > 1 } p && p.PlayerOf(id) is >= 0 and var n ? n : null;

    private bool _dressing;
    private string? _wants;
    /// <summary>What one's own character wears, or is about to.</summary>
    internal string? Clothed => _wants ?? Who(Me)?.Avatar;

    /// <summary>One's own character changes its clothes at once, and the server tells the others. Only the last of several quick choices is sent.</summary>
    internal async void Wear(string look)
    {
        if (Who(Me) is not { } me) return;
        _wants = Avatar.LookOf(look, me.Face);
        Avatar.Dress(me.Id, _wants);
        Faces.Wear(me.Id, _wants);
        if (_dressing) return;
        _dressing = true;
        string? wrong = null;
        for (string? sent = null; wrong is null && _wants != sent && Who(Me) is { } now;)
        {
            sent = _wants;
            wrong = await _link.Ask(c => c.Change(now.Id, new(now.Name, now.Face, now.Colour) { Avatar = sent }));
        }
        (_dressing, _wants) = (false, null);
        if (wrong is null) return;
        if (Who(Me) is { } still) { Avatar.Dress(still.Id, still.Avatar); Faces.Wear(still.Id, still.Avatar); }
        Tell(null, "Something went wrong", wrong);
    }

    /// <summary>Hats and outfits for one's own character: beside it while it can be seen, and otherwise on the page of the profile.</summary>
    internal void OpenWardrobe()
    {
        if (!CanReact) { ServerScreen.Edit(_window, WearOn.Head); return; }
        if (Quick.IsOpen) Quick.Wardrobe(); else OpenQuick(wardrobe: true);
    }

    /// <summary>
    /// What was sent last, for the place that both the card and the panel have for it above all the emojis, which always stay where they are. It keeps its
    /// order while one of the two is open, also on the way from one to the other.
    /// </summary>
    internal IReadOnlyList<string> LastSent { get; private set; } = [];
    private void Sort() { if (!Quick.IsOpen && !Shown) LastSent = Reaction.Last(_window.Settings.RecentEmojis, Shows); }
    /// <summary>
    /// What else than an emoji can be in that list, such as something that is done to one person. It is a word of its own, which is kept in the settings
    /// and also names that person. These three are all that the card and the panel ask about it: whether it can be used now, how it looks, and to do it.
    /// </summary>
    private void Keep(string entry)
    {
        var recent = Reaction.Remember(_window.Settings.RecentEmojis, entry, e => Done(e) is not null); // Also for somebody who left and may come back.
        if (!recent.SequenceEqual(_window.Settings.RecentEmojis)) { _window.Settings.RecentEmojis = recent; _window.Settings.Save(); }
    }

    private bool _pictures;

    /// <summary>Brings up the emojis and short messages to choose from, or closes them.</summary>
    /// <param name="to">For this person, and not for everybody.</param>
    internal void OpenQuick(bool beside = false, bool wardrobe = false, string? to = null)
    {
        if (!CanReact) return;
        if (Quick.IsOpen) { Quick.Close(); return; }
        Sort();
        ShowFaces(); // It comes up at one's own character.
        Quick.Open(beside, wardrobe, to); // Before the others go, whose end would give the keyboard back to the page of a service.
        CloseMenu();
        Talk.Close();
        _note.Close();
        ShowFaces();
        var unread = Unread;
        _latest.Read(Recent); // What is too old for it stays unread, to be found under Messages.
        CountUnread();
        System.Windows.Input.Keyboard.Focus(_window);
        Remember();
        if (Unread != unread) Changed?.Invoke();
    }

    /// <summary>The middle of one's own face, on a page of 1920 by 1080, wherever that is shown.</summary>
    internal System.Windows.Point? OwnHead => _window.InGame && _places?.TryGetValue(Me, out var at) == true ? at : Faces.HeadOf(Me);

    /// <summary>Why somebody can't react, with a way to change that.</summary>
    internal void Alone()
    {
        _window.PartyLog("no reactions, nobody else is there");
        if (Party is null) Tell(null, "You're not in a party", "Start one to react and send messages.", new("Party", OpenPanel));
        else Tell(null, "No one else is in the party", "Invite someone to react and send messages.", new("Invite", InviteMenu));
    }

    private readonly Patience _patience = new(6, 350);
    private readonly Queue<long> _mine = [];

    /// <summary>One's own character does it at once, and not only when the server says so.</summary>
    /// <param name="to">Whom it is for. Null for everybody.</param>
    internal async void Send(string emoji, string? to = null)
    {
        if (emoji == Reaction.Gun || to is not null && !MayPoke(to)) to = null;
        if (to is not null && Pokes.With(emoji) is { } thrown) { Poke(thrown, to); return; }
        if (Hushed() || !CanReact || !(emoji == Reaction.Gun ? _shots : _patience).Take(Environment.TickCount64)) return;
        _mine.Enqueue(Environment.TickCount64);
        Keep(to is null ? emoji : $"{Emojis}/{emoji}/{to}");
        var sent = new Reaction(Me, emoji, to);
        Show(sent);
        if (await _link.Send(new Live(Reaction.Kind) { Text = emoji, Data = to is null ? null : System.Text.Json.JsonSerializer.SerializeToElement(sent, ServerClient.Json) })) { _window.PartyLog("a reaction was sent"); return; }
        _window.PartyLog("a reaction couldn't be sent");
        Tell(null, "Reaction not sent", "The server isn't responding.");
    }

    /// <summary>Something for everybody in the party.</summary>
    internal async void Say(string text)
    {
        var wrong = "The server isn't responding.";
        if (_link.Client is { } c)
            try { Heard(await c.Say(new(null, text))); _window.PartyLog("a message was sent"); return; }
            catch (ServerRefused e) { wrong = e.Message; }
            catch (Exception e) when (ServerLink.IsNetwork(e)) { }
        _window.PartyLog("a message couldn't be sent");
        Tell(null, "Message not sent", wrong, new("Try again", () => Say(text), () => CanReact));
    }

    // ---- What was written last ----

    private readonly LatestMessages _latest = new();
    private string? _askedOf;
    internal IReadOnlyList<Message> Recent => [.. _latest.Shown(Environment.TickCount64).Where(m => !Silenced(m.From))];

    private void CountUnread() { if (_latest.Unread > 0) _unread[""] = _latest.Unread; else _unread.Remove(""); }
    private void Missed(Message m, string? with)
    {
        if (with is not null) { _unread[with] = _unread.GetValueOrDefault(with) + 1; return; }
        _latest.Missed(m);
        CountUnread();
    }

    private void Keep(Message m)
    {
        _latest.Enter(Party?.Id);
        _latest.Take(m, Environment.TickCount64);
        Quick.Last();
    }

    /// <summary>What was written before this VibeCast was there to hear it.</summary>
    private async void Remember()
    {
        if (_askedOf == Party?.Id || _link.Client is not { } c) return;
        var id = _askedOf = Party?.Id;
        try
        {
            var all = await c.Messages(null);
            if (id != Party?.Id) return;
            var now = Environment.TickCount64;
            _latest.Load(all.Where(m => !Silenced(m.From)), _clock.Known ? _clock.At(now) : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), now);
            Quick.Last();
        }
        catch (Exception e) when (ServerLink.IsNetwork(e) || e is ServerRefused) { _askedOf = null; }
    }

    // ---- The mouse ----

    /// <summary>With the mouse in use, everybody who is seen can be clicked.</summary>
    internal void Touchable(bool mouse)
    {
        if (!mouse || !_window.MayTouch) { Touch.Hide(); return; }
        var spots = Faces.Spots;
        if (_window.InGame && _places is { } places) spots = spots.Concat(places.Where(p => Who(p.Key) is not null).Select(p => (p.Key, new System.Windows.Rect(p.Value.X - 62, p.Value.Y - 70, 124, 150))));
        Touch.Show([.. spots], Faces.Stage is { IsOpen: true, Behind: true } stage ? stage.Front : []);
    }

    /// <summary>What there is to do with somebody, in the quick menu. For one's own character the emojis, which lead there too.</summary>
    /// <param name="beside">It was clicked at the right edge.</param>
    internal void OpenPerson(string id, bool beside = false)
    {
        if (id == Me && CanReact) { if (!Quick.IsOpen) OpenQuick(beside); return; }
        OpenPanel();
        if (Shown && Who(id) is { } who) Person(who);
    }

    // ---- The faces at the edges ----

    private readonly PartyFaces _across;
    internal PartyFaces Across => _across;
    private IReadOnlyDictionary<string, System.Windows.Point>? _places;
    /// <summary>Where the page of a plugin shows people of the party itself, so that they don't come twice.</summary>
    internal IReadOnlyDictionary<string, System.Windows.Point>? Places { set { _places = value; if (Faces.IsOpen || _across.IsOpen) ShowFaces(); } }

    /// <summary>Everybody comes for a moment, but not over the page that shows them anyway.</summary>
    private void ShowFaces(string? seen = null, List<Person>? crowd = null, bool bye = false)
    {
        var (people, places) = (crowd ?? Crowd(seen), _window.InGame ? _places : null);
        var ms = people.Count < 2 ? 3200 : PartyFaces.StayMs;
        Faces.Come(people, places, ms, bye);
        _across.Come(people, places, ms, bye);
        _window.Escape.Raise(); // They stay behind a menu.
    }

    /// <summary>Whoever stays on the pages comes back after something had them away.</summary>
    internal void FacesStay() { if (_window.Settings.PartyStays && CanReact && (!_window.Shows || _window.HomeShows) && !Faces.IsOpen && !_across.IsOpen) ShowFaces(); }

    internal void Gone() { Faces.Close(); _across.Close(); }

    private void React(Live live)
    {
        Reaction? r;
        try { r = live.Data is { } d ? System.Text.Json.JsonSerializer.Deserialize<Reaction>(d, ServerClient.Json) : null; }
        catch (System.Text.Json.JsonException) { return; }
        if (r is null || !CanReact || Silenced(r.From) || !Reaction.Is(r.What) || !Party!.Members.Contains(r.From) && !IsGuest(r.From)) return;
        while (_mine.TryPeek(out var at) && Environment.TickCount64 - at > 5000) _mine.Dequeue();
        if (r.From == Me && _mine.TryDequeue(out _)) return; // It was shown when it was chosen.
        Show(r);
    }

    private void Show(Reaction r)
    {
        if (r.What == Reaction.Gun) { if (r.From == Me || _window.Settings.PartyFaces) Wild(r.From); return; }
        var act = ActsOut(r);
        if (r.To is { } to && to != r.From && (Party!.Members.Contains(to) || IsGuest(to))) Give(r, act, to); else ToAll(r, act);
    }

    private void ToAll(Reaction r, EmojiAct? act)
    {
        _toLeft.Remove(r.From);
        TellEach(r.From, (a, right) => { a.Leftward = right; a.Feel(r.What); });
        Faces.Stage?.Tell(r.From, a => a.Leftward = false); // It sits at the left.
        ShowFaces(r.From);
        if (act is not null && Faces.Plays(r.From, r.What)) return; // With the real thing, so none flies.
        if (act is not null) Cues(r.From, act);
        Faces.Fly(r.From, r.What);
        _across.Fly(r.From, r.What);
    }

    // ---- In step ----

    /// <summary>Something changed during a look.</summary>
    private bool _again;
    private (PartyItem Item, long At, long When)? _pick;
    private bool _picking;

    /// <summary>
    /// Somebody chose a film here. When it is the host, the others open it at the same time, and not only once it runs here. Of several
    /// chosen quickly after each other only the last one goes out while the one before is still on its way.
    /// </summary>
    /// <param name="aside">It does not open here: the host looks around, and sees it small.</param>
    internal async void Picked(PartyItem? item, long at, bool aside = false)
    {
        if (item is null || !Host || Party?.Apart == true || !_clock.Known || _window.InGame || Party is not { Members.Count: > 1 } party) return;
        if (party.Now?.Item is { } on && on.App == item.App && on.Key == item.Key && _pick is null) return;
        var time = Environment.TickCount64;
#if DEBUG
        Dev.Mark($"picked {item.Key}");
#endif
        if (!aside) _watch.Chose(item.App, item.Key, _clock.At(time));
        _pick = (item, at, time);
        if (_picking) return;
        _picking = true;
        try
        {
            while (_pick is { } next)
            {
                _pick = null;
                await Try(new(PartyDo.Play, Item: next.Item, At: next.At + Environment.TickCount64 - next.When));
            }
        }
        finally { _picking = false; }
    }

    private bool _mayGo;
    private async Task Look()
    {
        if (_looking) { _again = true; return; }
        _looking = true;
        try
        {
            var time = Environment.TickCount64;
            if (time - _pinged > (_pings < 4 ? 500 : PingMs)) { (_pinged, _pings) = (time, _pings + 1); _link.Say(new Live("ping") { Text = $"{time}" }); }
            if (!_clock.Known || _window.Ends) return;
            var left = _left;
            var here = await Here();
            if (left != _left) { _again = true; return; } // It was still on when this look began.
            FacesStay();
            if (Party is not { Now: null or { Item.App: not PartyItem.Game } } party) return;
            _here = here;
            if (party.Now?.Item is { } on) _ = Regain(on);
            if (AsksLate(here)) return;
            var clock = _clock.At(Environment.TickCount64);
            if (Draws)
            {
                _window.PartyLog("locked to the host, so the film comes back");
                _noCorner = false;
                _watch.Return();
            }
            if (party.Now is { Item: var waits } && !With && !here.Is(waits) && Occupied) { _due = Environment.TickCount64 + 6000; return; } // It opens as soon as that is closed.
            var stays = _watch.With; // Whoever saw the last one goes on to the next.
            var step = _watch.Step(party, Me, here, clock);
            if (step.Do == PartyMove.Put)
            {
                if (Item() is { } mine) await Try(new(PartyDo.Play, Item: mine, At: here.Player.At));
                return;
            }
            // What the host is opening is known to the others before it is theirs.
            var opening = _watch.Coming && Host && party.Members.Count > 1 ? Item()?.Title : null;
            void Mirror() { if (Party is { Id: var id } still && id == party.Id && still.Now?.Item.Id == party.Now?.Item.Id) Report(_mirror.Look(still, Me, here, _watch, clock, opening, Corner.IsOpen, _failed is { } f && f.Item == still.Now?.Item.Id ? f.Why : null)); }
            if (party.Now is null) Mirror();
            if (Host && party.Members.Count > 1 && here is { App: not null, Key: null, Player.Paused: false } && !_noName)
            {
                _noName = true;
                Tell(null, "Only playing for you", "Others can't open this on their VibeCast, so it isn't shared with the party.");
            }
            else if (here.App is null) _noName = false;
            if (party.Now is not { } now) { Corner.Close(); return; }
            await Small(party, now, here, clock, step.Do == PartyMove.Open);
            Corner.Refresh();
            _ = TellBorder();
            switch (step.Do)
            {
                case PartyMove.Open:
                    // A game is not pulled away from anybody. It may not be saved.
                    if (_window.InGame && !_wanted) { _watch.Skip(); Tell(party.Host, $"The party is watching {now.Item.Title}", "", new("Watch", Go, () => MayGo)); break; }
                    if (party.Apart && !_wanted && !stays && now.By != Me)
                    {
                        _watch.Skip();
                        Tell(now.By ?? now.Item.By, now.By is null ? $"Next in the queue: {now.Item.Title}" : $"{Name(now.By)} started {now.Item.Title}", "Join whenever you like.", new("Join", Go, () => MayGo));
                        break;
                    }
                    _wanted = false;
                    _failed = null;
                    _stood = false;
                    Mirror(); // Opening it can take a while.
                    _ = Opens(() => Open(now.Item, step.At)); // The host may choose another one meanwhile.
                    break;
                case PartyMove.Reopen:
                    _window.PartyLog($"{now.Item.App} still plays {here.Key} and not {now.Item.Key}, so its page is loaded again");
                    _ = Opens(() => Open(now.Item, step.At, true));
                    break;
                case PartyMove.Pause or PartyMove.Play:
                    if (!Host && !party.Open && here.Player.Paused != now.Paused && here.Player.Paused != _stood && now == _steady && Environment.TickCount64 - _toldHost > 30_000)
                    {
                        _toldHost = Environment.TickCount64;
                        Refused(); // Its page let it through all the same.
                    }
                    _rate = 0;
                    _window.PartyLog($"{(step.Do == PartyMove.Pause ? "stands still" : "runs")} {(step.Stay ? "from where it is" : $"from {Ui.Time(step.At)}")}, which was {(now.Where(clock) - here.Player.At) / 1000.0:0.0} s behind{(now.For is null ? "" : ", while the party waits")}");
                    if (Host && step.Do == PartyMove.Play && _window.Playback is { Active: true, Air: not null, Paused: true } && _window.Tv.Resting)
                    {
                        // The commercials of a channel began just as the party had waited for somebody. The program goes on after them, for everybody.
                        _told = true;
                        await Try(new(PartyDo.Sync, now.Item.Id, At: here.Player.At, On: true));
                        break;
                    }
                    Put(step.Do == PartyMove.Pause, step.At, step.Stay, !now.Paused || now.For is not null);
                    break;
                case PartyMove.Pace:
                    if (step.Rate != _rate) _window.PartyLog(step.Rate == 0 ? "in step again, as fast as ever" : $"runs {Math.Abs(step.Rate) / 10.0:0.0} % {(step.Rate > 0 ? "faster" : "slower")}, which is {(now.Where(clock) - here.Player.At) / 1000.0:0.0} s behind");
                    _rate = step.Rate;
                    _window.Web.Pace(step.Rate);
                    break;
                case PartyMove.Tell: _told = true; await Try(new(PartyDo.Sync, now.Item.Id, At: step.At, On: step.Paused)); break;
                case PartyMove.Next: await Next(now); break;
            }
            _steady = now;
            SayWaits(now);
            Mirror();
        }
        finally
        {
            _looking = false;
            if (_mayGo != MayGo) { _mayGo = MayGo; if (Shown) _window.Escape.Refresh(); } // The way back to the party goes from the open menu once its film is here.
            if (_again) { _again = false; _ = Look(); }
        }
    }

    /// <summary>A film that stands still by itself looks broken, so after a moment it says for whom.</summary>
    private void SayWaits(PartyPlay now)
    {
        var time = Environment.TickCount64;
        if (now.For is not { } who || !With) { _waitsSince = 0; return; }
        if (_waitsSince == 0) _waitsSince = time;
        if (time - _waitsSince < SayWaitsMs || time - _newAt < 8000 || _waitsSaid == _waitsSince) return; // The card says it at the beginning.
        _waitsSaid = _waitsSince;
        if (!_window.Playback.Active) _window.Web.Brief(0); // From here on a press means that it goes on.
        var all = who.Split(' ').Where(p => Party?.Members.Contains(p) == true).ToList();
        if (all.Count > 0) Tell(all[0], all is [var one] && one == Me ? "The party is waiting for you" : $"Waiting for {string.Join(", ", all.Where(p => p != Me).Select(Name))}", all.Exists(p => StateOf(p) == PartyIs.Ad) ? "It continues after the ad." : "It continues when the video has loaded.");
    }
    /// <summary>By how much the film here runs faster, in thousandths, to be with the others again.</summary>
    private int _rate;
    private const int SayWaitsMs = 1800;
    private long _waitsSince, _waitsSaid;

    /// <summary>The last look saw this on already, so a player that is paused now was paused here.</summary>
    private PartyPlay? _steady;
    private long _toldHost = -30_000;
    private bool _noName;

    // ---- The small picture ----

    private PartyWatch _small = new();
    private bool _noCorner;

    /// <summary>The person here goes to another page or app. The party's film goes on small.</summary>
    internal Task Browse() => Leaves ? _browse! : _browse = LeaveFilm();
    private Task? _browse;
    private int _left;
    private void LeaveIt() { _left++; _watch.Leave(); }
    private bool Leaves => _browse is { IsCompleted: false };

    /// <summary>
    /// While the film is still on its way into the corner, nobody can go back to it yet. Whoever wants to does as soon as it is there.
    /// </summary>
    private bool Later(Action then)
    {
        if (!Leaves) return false;
        Wait();
        return true;
        async void Wait()
        {
            await _browse!;
            await _window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background); // The page that it was left for comes first.
            then();
        }
    }

    private async Task LeaveFilm()
    {
        if (!With) return;
        if (MayShrink && _window.Web.Active && await _window.Web.Shrink()) return;
        LeaveIt();
        _ = Look();
    }

    /// <summary>The film here is the party's, and goes on in the corner when it is left.</summary>
    private bool MayShrink => _watch.With && !_noCorner && !_window.InGame && Party?.Now is not null;

    /// <summary>Whether this film of Plex goes into the corner instead of ending: it is what the party watches.</summary>
    internal bool Lends(PlexItem film) => MayShrink && Party?.Now?.Item is { App: PartyPlaces.Plex, Key: var key } && key == Key(film);

    /// <summary>The page of a film that can go into the corner, or is there, gets a picture of the border, to move both as one.</summary>
    internal async Task TellBorder()
    {
        if (Party?.Now?.Item is not { } on || !(MayShrink || Corner.Lent && !Corner.LentFilm)) return;
        await _window.Web.TellBorder(() => Corner.Print(on.Title));
    }

    /// <summary>The film of Plex that is on here goes into the corner by itself when it is left, with its player.</summary>
    internal bool KeepsFilm => _window.Playback is { Active: true, Pictured: true, Item: { } film } && Lends(film);

    /// <summary>It is on its way there, with its player.</summary>
    internal void TakeFilm(LibVLCSharp.Shared.MediaPlayer player, long length, int ms)
    {
        if (Party?.Now is not { } now) return;
        LeaveIt();
        _small = new();
        Corner.Adopt(now.Item, player, length, ms);
        _ = Look();
    }

    /// <summary>This film is the one in the corner, which then comes back instead of starting anew.</summary>
    internal bool Returns(PlexItem film)
    {
        if (!Corner.Lent || Corner.Item is not { App: PartyPlaces.Plex, Key: var key } || key != Key(film)) return false;
        Return();
        return true;
    }

    /// <summary>A service won't play the party's film here. The others see why, instead of "Loading". Once it plays after all, this one is with them again.</summary>
    private void OnRefused(string app, string key, string why)
    {
        if (Host || Party?.Now?.Item is not { } on || on.App != app || on.Key != key) return;
        _failed = (on.Id, PartyHere.Refused(why));
        _watch.Skip();
        _ = Look();
    }

    /// <summary>A film went into the corner by itself, and plays on there.</summary>
    private void OnShrunk()
    {
        if (Party?.Now is not { } now || now.Item.App != _window.Web.SmallApp?.Id || !_watch.With && !_watch.Browsing) { _window.Web.EndSmall(); return; }
        LeaveIt();
        _small = new();
        Corner.Adopt(now.Item);
        _ = Look();
    }

    private async Task Small(Party party, PartyPlay now, Seen here, long clock, bool opens)
    {
        if (_watch.With) _noCorner = false;
        if (!_watch.Browsing || _noCorner || _window.InGame)
        {
            var returns = opens && Corner.Lent && Corner.Item?.Id == now.Item.Id;
            var follows = (opens || _opens) && (Corner.LentFilm ? now.Item.App == PartyPlaces.Plex : Corner.LentPage == now.Item.App); // The next one takes its player or its page, see Open.
            if (!returns && !follows) Corner.Close();
            return;
        }
        Corner.Silent = here.App is not null && !here.Player.Paused; // Two films at once can't be listened to.
        if (Corner.Item?.Id != now.Item.Id)
        {
            _small = new();
            if (await Corner.GoOn(now.Item, now.Where(clock))) return;
            if (now.Item.App != PartyPlaces.Plex) await _window.Web.Forget(now.Item.App); // Some services let nobody watch in two places.
            _ = Corner.Open(now.Item, now.Where(clock));
            return;
        }
        // It follows like a guest's and never decides anything, whoever looks at it.
        var seen = await Corner.Now();
        if (Corner.Lost && Corner.Item?.Id == now.Item.Id)
        {
            _small = new();
            _ = Corner.Open(now.Item, now.Where(clock));
            return;
        }
        _length = seen.Length;
        var step = _small.Step(party with { Host = "", Open = false }, Me, seen, clock, true);
        if (step.Do == PartyMove.Pace) Corner.Pace(step.Rate);
        else if (step.Do is PartyMove.Pause or PartyMove.Play) Corner.Put(step.Do == PartyMove.Pause, step.At, step.Stay);
        else if (step.Do == PartyMove.Next && !_window.Tv.GoesOnBeside) await Next(now);
        else if (step.Do == PartyMove.Reopen)
        {
            _window.PartyLog($"{now.Item.App} still plays {seen.Key} in the corner and not {now.Item.Key}, so its page is loaded again");
            await _window.Web.Forget(now.Item.App);
            _ = Corner.Open(now.Item, now.Where(clock));
        }
    }

    /// <summary>One press leads to what the others watch or play.</summary>
    internal bool MayGo => Party?.Now?.Item is { } on && (on.App == PartyItem.Game ? on.By != Me && !Plays : (!With || Leaves));
    /// <summary>How much of what is on is over, from 0 to 1. Null while nobody here knows how long it is.</summary>
    internal double? Part => Party?.Now is { } now && _clock.Known && (With ? _here.Length : _length) is > 0 and var all ? Math.Clamp(now.Where(_clock.At(Environment.TickCount64)) / (double)all, 0, 1) : null;
    private long _length;
    internal Task<PlexItem?> Find(PartyItem item) => _window.HasPlex && PartyPlaces.IsPlex(item.Key) ? _window.FindForParty(item.Key) : Task.FromResult<PlexItem?>(null);

    /// <summary>A button that somebody has set to the party: its part of the quick menu. Once more it leads back to the party, or closes that.</summary>
    internal void Press()
    {
        if (!Shown && _note.IsOpen && _note.Use()) return;
        if (!Shown) OpenPanel();
        else if (MayGo) Go();
        else CloseMenu();
    }

    /// <summary>The party, in the quick menu.</summary>
    internal void OpenPanel()
    {
        if (Shown) return;
        Quick.Close();
        Talk.Close();
        _wanted2 = true;
        try { _window.OpenQuickMenu(PopupMenu.PartySection); } finally { _wanted2 = _window.Escape.Quick; }
    }
    /// <summary>Somebody asked for it, also in a game that is played alone.</summary>
    private bool _wanted2;

    /// <summary>The quick menu comes up.</summary>
    internal void MenuOpens()
    {
        Sort();
        _new = false; // Whoever opens it knows how.
        Card.Close();
        Tab.Hide();
        Prepare();
    }

    /// <summary>The party, at what is next in the queue.</summary>
    internal void OpenQueue()
    {
        OpenPanel();
        if (Shown && Party?.Queue is [var first, ..]) _window.Escape.Point(first.Title);
    }
    /// <summary>For a note about the queue. Not where one sees it already, or over the game of another program.</summary>
    private NoteAct? SeeQueue => Shown || _window.OverGame.HasScreen ? null : new("Queue", OpenQueue, () => Party?.Queue.Count > 0);

    internal void Rejoin()
    {
        if (Later(Rejoin)) return;
        if (!MayGo) { OpenPanel(); return; }
        Quick.Close();
        Talk.Close();
        Go();
    }

    /// <summary>To what the party has on, and otherwise to its page.</summary>
    internal void Go()
    {
        if (!There || Later(Go)) return;
        if (!MayGo) OpenPanel();
        else if (Party!.Now!.Item is { App: PartyItem.Game } game) Join(game);
        else Return();
    }

    /// <summary>What the party has on runs here, small, and in this app.</summary>
    internal bool Runs(string app) => Corner.IsOpen && Corner.Item?.App == app && Corner.Item?.Id == Party?.Now?.Item.Id;
    /// <summary>The party itself opens something now.</summary>
    internal bool Opening => _opens;

    internal void Return() { if (Later(Return)) return; CloseMenu(); _failed = null; (_wanted, _noCorner) = (true, false); _watch.Return(); _ = Look(); }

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
            Tell(game.By, $"{Name(game.By)} is playing {game.Title}", "Open the menu, then Party, to watch or join.");
        else if (Party?.Apart == true && !_wanted && !with) Tell(game.By, $"{Name(game.By)} is playing {game.Title}", "Join whenever you like.", new("Join", Go, () => MayGo));
        else if (Occupied) _waits = game;
        else Join(game);
    }

    /// <summary>To the next of the queue. A game opens here, where it runs, and is on for the others from there.</summary>
    private void Start(PartyItem next) { CloseMenu(); if (next.App == PartyItem.Game) Join(next); else Come(new(PartyDo.Play, next.Id)); }

    private void Join(PartyItem game)
    {
        _wanted = false;
        CloseMenu();
        if (_window.Plugins.Apps.FirstOrDefault(a => a.Id == game.App) is not { Join: { } join } app)
        {
            _noGame = game.Id;
            Tell(null, $"Can't join {game.Title}", _window.Plugins.Installed.Any(m => m.Id == game.App) ? "The Retro games plugin is outdated or turned off." : "This requires the Retro games plugin. You don't need the game itself.", Locked && !Host ? null : new("Open Plugins", () => _window.ShowSettings("Plugins")));
            return;
        }
        _ = Opens(() =>
        {
            if (_window.PluginTakes(app, game) is { } front) _page = front;
            else _window.OpenPlugin(app with { Open = () => _page = join(game) });
            return Task.CompletedTask;
        });
    }

    /// <param name="stay">It is at the right place already.</param>
    /// <param name="quietly">Nobody asked for it, so the controls stay away.</param>
    private void Put(bool paused, long at, bool stay = false, bool quietly = false)
    {
        _stood = paused;
        if (_window.Playback.Active) _window.Playback.Put(paused, stay ? null : at, quietly);
        else _window.Web.Put(paused, stay ? null : at, paused && quietly && Environment.TickCount64 - _newAt >= 8000 ? SayWaitsMs + 400 : 0); // The next look may be a little late to say it.
    }

    /// <summary>Whether the party made the player here stand still. When it does something else, that was the person.</summary>
    private bool _stood;

    /// <summary>What is on here now.</summary>
    private async Task<Seen> Here()
    {
        _film = null;
        // Between two programmes of a channel the party stays with the last one, unless it has something of its own to go on with.
        if (_window.Playback is { Active: true, OnAir: true, Started: false } rest && !(rest.Over && HasNext) && (rest.Air is not null || rest.Over))
            return rest.Air is null && rest.Item is { } was ? new(PartyPlaces.Plex, Key(was), default) : Party?.Now?.Item is { App: PartyPlaces.Plex, Key: var last } ? new(PartyPlaces.Plex, last, default) : default;
        if (_window.Playback is { Active: true, Item: { } item } play) return new(PartyPlaces.Plex, Key(item), play.Now with { Busy = play.Now.Busy || _window.Voice.Holds }, play.Time.Length, play.Over);
        if (_window.Playback.Ending || _window.Web.App is null) return default;
        (_window.Web.Fixed, _window.Web.Kept) = (Fixed, Kept);
        _film = await _window.Web.FilmNow(false, MayShrink ? Corner.Spot : System.Windows.Rect.Empty, With && !Host, HasNext);
        if (_film is not { } f) return default;
        return new(f.App, f.Key, f.Player with { Ready = !f.Fixed, Busy = f.Player.Busy || _window.Voice.Holds }, f.Length, f.Ended);
    }

    /// <summary>What is on here, as the party would call it. Null when it can't be watched together.</summary>
    private PartyItem? Item() => _window.Playback is { Active: true, Item: { } i } ? Of(i) : Of(_film);
    internal static PartyItem? Of(WebHost.Film? f) => f is { Key: { } key } ? new("", f.App, key, f.Title, f.Picture, "") : null;
    private string? Key(PlexItem i) => PartyPlaces.PlexKey(i, _window.PlexId);
    /// <summary>Its picture stays out, for its address leads to somebody's own server.</summary>
    internal PartyItem? Of(PlexItem i) => Key(i) is not { } key ? null
        : new("", PartyPlaces.Plex, key, i.Type == "episode" ? $"{i.DisplayTitle} S{i.ParentIndex} E{i.Index}" : i.Title, null, "");

    /// <param name="afresh">With a new page, also where the app could go on to it by itself.</param>
    private async Task Open(PartyItem item, long at, bool afresh = false)
    {
#if DEBUG
        Dev.Mark($"opens {item.Key}");
        if (OpensLate > 0) await Task.Delay(OpensLate);
#endif
        if (Corner.Lent && Corner.Item?.Id == item.Id) { if (await _window.GrowSmall()) Corner.Release(); return; }
        if (Corner.LentPage == item.App)
        {
            // The app is still there, only small. It goes on to this one and comes back, instead of being closed and loaded again.
            if (!afresh && await Corner.GoOn(item, at) && Party?.Now?.Item.Id == item.Id && await _window.GrowSmall()) { Corner.Release(); return; }
            Corner.Close();
            if (Party?.Now?.Item.Id != item.Id) return;
        }
        if (item.App == PartyPlaces.Plex)
        {
            PlexItem? found = null;
            var (why, short_) = ("It is not in the Plex library this VibeCast uses.", "It isn't in their Plex library.");
            if (!PartyPlaces.IsPlex(item.Key)) (why, short_) = ("Plex can't identify this title.", "Plex can't identify it there.");
            else if (!_window.HasPlex) (why, short_) = ("This VibeCast is not connected to Plex.", "Their VibeCast isn't connected to Plex.");
            else
                try { found = await _window.FindForParty(item.Key); }
                catch (Exception e) when (Errors.IsNetwork(e)) { (why, short_) = ("Plex isn't responding.", "Their Plex server isn't responding."); }
            if (Party?.Now?.Item.Id != item.Id) return; // Something else is on by now.
            if (found is null) { (_failed, _notFound) = ((item.Id, short_), (item.Id, _window.HasPlex ? _window.PlexId : null)); _watch.Skip(); Tell(null, $"Can't open {item.Title}", why); return; }
            await _window.PlayFor(found, at < 60_000, () => Party?.Now?.Item.Id == item.Id, item.Key, Party.Now.Where(_clock.At(Environment.TickCount64))); // Where Plex has it is another place, and to go on from there would load it twice.
            return;
        }
        if (WebApp.All.FirstOrDefault(a => a.Id == item.App) is not { } app || PartyPlaces.Address(item.App, item.Key) is not { } url)
        {
            _failed = (item.Id, "Their VibeCast may need an update.");
            _watch.Skip();
            Tell(null, $"Can't open {item.Title}", "This VibeCast may need an update for it.");
            return;
        }
        if (!afresh && await _window.GoesOnTo(app, item, Address(item, at) ?? url)) return;
        if (Party?.Now?.Item.Id != item.Id) return;
        if (item.App is "youtube" or "netflix") _window.SwitchTo(app, new WebPlace(item.App, item.Key, item.Title, "", item.Picture, at > 10_000 ? at / 1000.0 : 0, 0, 0));
        else _window.SwitchTo(app, null, url, item);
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
        _window.Escape.Refresh();
    }

    /// <summary>Somebody waits for an answer, or wrote something that was not read yet.</summary>
    internal bool HasNews => There && (_unread.Values.Sum() > 0 || Invited is not null);
    /// <summary>The same as a sign: an invitation, or else messages. Null when nothing waits.</summary>
    internal string? NewsIcon => !There ? null : Invited is not null ? MenuIcons.Bell : _unread.Values.Sum() > 0 ? MenuIcons.Mail : null;
    /// <summary>The invitation to answer. None while this one is in a party already.</summary>
    internal PartyCall? Invited => Party is null ? Calls.FirstOrDefault() : null;
    internal string JoinLabel(PartyCall call) => $"Join {Name(call.From)}'s party";

    /// <summary>An invitation, for the end of a row of tabs.</summary>
    internal Chip Invitation(ChipRow row, PartyCall call)
    {
        var chip = row.Add($"{Name(call.From)} invites you", () => _window.OpenInvitation(call), 22);
        if (Who(call.From) is { } who) chip.Show(PartyLook.Circle([who], 34));
        (chip.Current, chip.CornerRadius) = (true, new System.Windows.CornerRadius(14));
        return chip;
    }

    /// <summary>What waits for an answer: what was just said on the screen, for a remote without a button for the party, and invitations.</summary>
    internal IEnumerable<MenuItem> Waiting()
    {
        if (!There) yield break;
        if (_note.Waits is { } act && act.Label is not ("Join" or "Party" or "Queue")) yield return new(act.Label, () => _note.Use(), Then.Leave) { Icon = MenuIcons.Bell, Value = () => TitleMenus.Short(_note.Title), Help = _note.Title };
        foreach (var poll in PollWaits()) yield return poll;
        foreach (var call in Calls)
            yield return new(JoinLabel(call), () => Join(call), Then.Leave) { Icon = MenuIcons.Check, Help = "Watch or play together, each from your own home." };
    }

    /// <summary>The lines for the menu at the pointer. None without a server.</summary>
    internal IEnumerable<MenuItem> Items()
    {
        if (!There) yield break;
        foreach (var item in Waiting()) yield return item;
        if (Corner.IsOpen && Party?.Now is { } small) yield return new("Return to party", Return, Then.Leave) { Icon = MenuIcons.Screen, Value = () => TitleMenus.Short(small.Item.Title), Help = "Returns to full screen at the party's position." };
        yield return new("Party", OpenPanel)
        {
            Icon = MenuIcons.People, Help = "Watch together with others on your server, share a queue and send messages.",
            Value = () => _unread.Values.Sum() is > 0 and var n ? $"{n} new" : Party is { } p ? p.Members.Count == 1 ? "Only you" : $"{p.Members.Count} people" : "",
        };
        foreach (var tips in Tips()) yield return tips;
        if (Party?.Queue.Count > 0) yield return new("Queue", OpenQueue) { Icon = MenuIcons.Rows, Value = () => $"{Party?.Queue.Count ?? 0}", Help = "What the party plays next." };
    }

    /// <summary>How to react without the menu, with what is in somebody's hand.</summary>
    private string Shortcut => InHand.With switch
    {
        Core.Hand.Controller when _window.InGame => "open Party in the quick menu", Core.Hand.Controller => $"hold {InHand.Name(Nav.Escape)}", Core.Hand.Remote => InHand.Holds ? "hold Input" : "hold Menu", _ => "hold Esc",
    };

    private bool _new;
    /// <summary>Says once, when a party begins, how to get to it from now on. Not while the quick menu is open, for then somebody knows.</summary>
    internal void Welcome()
    {
        if (!_new || _window.Escape.Quick || Card.IsOpen || Party is not { } party) return;
        _new = false;
        Tell(party.Host, party.Host == Me ? "Party started" : $"You're in {Name(party.Host)}'s party",
            InHand.With == Core.Hand.Mouse ? "Click your character to react. The round button at the right opens the menu." : InHand.With == Core.Hand.Keyboard ? "Hold Esc for the party and to react." : $"To react, {Shortcut}. {QuickKey} for everything else.");
    }

    private void Join(PartyCall call) => Come(new(PartyDo.Join, call.Party));

    private async void Come(PartyAsk ask) { _wanted = true; _watch.Return(); await Try(ask); }

    /// <summary>How the party goes, all in one list.</summary>
    private IEnumerable<MenuItem> Rules() => Party is null ? [] : [.. ModeLine(), .. FollowLine(), .. OnScreen(), .. ByHost(), .. StopLine()];

    /// <summary>What one sees and hears of the others, on this device alone.</summary>
    private IEnumerable<MenuItem> OnScreen()
    {
        var set = _window.Settings;
        void Set(bool come, bool stay) { (set.PartyFaces, set.PartyStays) = (come, stay); set.Save(); if (come) ShowFaces(); else Gone(); }
        yield return new("Show people on screen", () => { })
        {
            Icon = MenuIcons.People, Value = () => !set.PartyFaces ? "Never" : set.PartyStays ? "Always" : "On activity", Help = "Shows everyone's character during films, with reactions and messages. Only affects your screen.",
            Sub = () =>
            [
                new("On activity", () => Set(true, false)) { Radio = true, On = () => set.PartyFaces && !set.PartyStays, Help = "Characters appear briefly when someone reacts, sends a message, joins or leaves." },
                new("Always", () => Set(true, true)) { Radio = true, On = () => set.PartyFaces && set.PartyStays, Help = "Characters are at the bottom left during playback and on the home page." },
                new("Never", () => Set(false, false)) { Radio = true, On = () => !set.PartyFaces, Help = "Messages still appear at the top right." },
            ],
        };
        yield return new("Name tags", () => { set.PartyNames = !set.PartyNames; set.Save(); }, Then.Stay) { Icon = MenuIcons.Person, On = () => set.PartyNames, Help = "Shows everyone's name under their character during films and on the home page. Only affects your screen." };
        yield return new("Reaction sounds", () => { set.PartySounds = !set.PartySounds; set.Save(); if (!set.PartySounds) Toys.Stop(); }, Then.Stay) { Icon = MenuIcons.Bell, On = () => set.PartySounds, Help = "Plays the sounds of the toy gun and of emojis such as beer and drums. Only affects your device." };
    }

    /// <summary>What the host lets the others do.</summary>
    private IEnumerable<MenuItem> ByHost()
    {
        if (Host && Party is { } party)
        {
            yield return new("Everyone can pause", () => Ask(new(PartyDo.Open, On: Party?.Open != true)), Then.Stay) { Icon = MenuIcons.Pause, On = () => Party?.Open == true, Help = "Pause, resume and skip, for the whole party. When off, only you can." };
            if (party.Adds is not null) yield return new("Everyone can add to queue", () => Ask(new(PartyDo.Adds, On: Party?.Adds == false)), Then.Stay) { Icon = MenuIcons.Plus, On = () => Party?.Adds != false, Help = "When off, only you can add films, videos and games." };
            if (party.Switches is not null) yield return new("Everyone can switch videos", () => Ask(new(PartyDo.Switches, On: Party?.Switches != true)), Then.Stay) { Icon = MenuIcons.Next, On = () => Party?.Switches == true, Help = "Play another film or video, or skip to the next in the queue. When off, only you can. Games are always started by you." };
            if (!Shares) foreach (var item in OfApps()) yield return item; // Else they are under Game.
        }
    }

    private IEnumerable<MenuItem> StopLine()
    {
        if (Host && Party?.Now is not null) yield return new("Stop for everyone", () => Ask(new(PartyDo.Stop))) { Icon = MenuIcons.Stop, Help = "Ends shared playback but keeps the party. Everyone can continue watching on their own." };
    }

    /// <summary>What the apps have for the host: for a game that runs here, who plays with which controller and how it gets to the others.</summary>
    private IEnumerable<MenuItem> OfApps() => _window.Plugins.Apps.SelectMany(a => a.Party?.Invoke() ?? []);
    /// <summary>The party plays a game that runs here.</summary>
    private bool Shares => Host && _window.InGame && Party?.Now?.Item.App == PartyItem.Game;

    /// <summary>Leaving is one press. A host with others there has the choice what becomes of them.</summary>
    private MenuItem Leave(Party party) => Host && party.Members.Count > 1
        ? new("Leave or end party", () => { }) { Icon = MenuIcons.Leave, Sub = Ways, Help = "Leave while the others continue, or end the party for everyone." }
        : new(Host ? "End party" : "Leave party", () => Go(PartyDo.Leave)) { Icon = MenuIcons.Leave, Help = "You can continue watching on your own." };

    private IEnumerable<MenuItem> Ways() =>
    [
        new("Leave party", () => Go(PartyDo.Leave)) { Icon = MenuIcons.Leave, Help = "The others continue, and one of them becomes the host." },
        new("End for everyone", () => Go(PartyDo.End)) { Icon = MenuIcons.Stop, Help = "Ends the party and deletes its messages. Everyone can continue watching on their own." },
        new("Cancel", () => { }) { Icon = MenuIcons.Previous },
    ];

    private async void Go(string how) { CloseMenu(); _leaves = true; if (!await Try(new(how))) _leaves = false; }
    /// <summary>It was this one who left, so nobody needs to say so.</summary>
    private bool _leaves;

    /// <param name="First">What most would want now.</param>
    /// <param name="Count">New messages and the like, shown on it.</param>
    /// <param name="On">It is a switch, and on.</param>
    /// <param name="Now">It belongs to this moment, so it is on the card itself. The rest is behind More.</param>
    /// <param name="Opens">It leads to something else, so behind More it comes after what acts at once.</param>
    private sealed record QuickOne(string Label, string Icon, Action Do, bool First = false, int Count = 0, string? Detail = null, bool Now = false, Func<bool>? On = null, Then Then = Then.Close, Func<IEnumerable<MenuItem>>? Sub = null, bool Opens = false);

    /// <summary>A list about something: in the quick menu while that is open, and otherwise at the side.</summary>
    internal void Over(Func<IEnumerable<MenuItem>> items, string title) { if (Shown) _window.Escape.Push(title, items); else { _window.ShowMenu(null, items, title); _window.Escape.Private = true; } }
    internal void InviteMenu() => Over(Asked, "Invite");

    /// <summary>How the party goes, in one line.</summary>
    internal string Mood()
    {
        if (Party is not { } party) return Calls.FirstOrDefault() is { } call ? $"{Name(call.From)} invites you." : _link.May.Host ? "Choose someone to invite." : "Invitations appear here.";
        if (Summary() is { Length: > 0 } how) return how;
        if (!CanReact) return party.Invited.Count > 0 ? "Waiting for them to join." : "Choose someone to invite.";
        return Host ? "What you play opens for everyone." : $"{Name(party.Host)} picks what plays.";
    }

    /// <summary>What most would want to do with the party in between.</summary>
    private IEnumerable<QuickOne> Tiles()
    {
        if (Party is not { } party) yield break;
        var on = party.Now;
        if (MayGo) yield return new(on!.Item.App == PartyItem.Game ? "Join game" : "Return to party", on.Item.App == PartyItem.Game ? MenuIcons.Pad : MenuIcons.Play, Go, true, Now: true, Then: Then.Leave);
        // It is on the card while somebody has something to do there.
        var setup = party.Needs is { Count: > 0 } || Host && party.Needs is not null ? new QuickOne("Party setup", MenuIcons.Check, OpenSetup, Count: ToDo, Now: ToDo > 0, Opens: true) : null;
        if (setup is { Now: true }) yield return setup;
        if (Shares) yield return new("Game", MenuIcons.Pad, () => { }, Now: true, Sub: OfApps);
        var others = party.Members.Where(m => m != Me).ToList();
        if (Host && With && others.Any(m => StateOf(m) == PartyIs.Off)) yield return new("Sync all", MenuIcons.Reload, SyncAll, Now: true, Then: Then.Stay);
        else if (!Host && StateOf(Me) == PartyIs.Off) yield return new("Sync", MenuIcons.Reload, SyncMe, Now: true, Then: Then.Stay);
        if (Item() is { } here && !(on is not null && on.Item.App == here.App && on.Item.Key == here.Key))
        {
            if (MayPut(here)) yield return new("Play for everyone", MenuIcons.Play, () => PlayThis(here, _here.Player.At), on is null && party.Queue.Count == 0, Detail: here.Title, Now: true);
            if (MayAdd && party.Queue.All(i => i.Key != here.Key)) yield return new("Add to queue", MenuIcons.Plus, () => Add(here), Detail: here.Title, Now: true, Then: Then.Stay);
        }
        else if (_window.Shows && _window.Page is BoardScreen { Choice: { IsPlayable: true, Found: null, Catalog: null } title } && Of(title) is { } own && party.Queue.All(i => i.Key != own.Key))
        {
            if (MayPut(own)) yield return new("Play for everyone", MenuIcons.Play, async () => { if (Of(await Whole(title)) is { } it) PlayThis(it, 0); }, Detail: own.Title, Now: true);
            if (MayAdd) yield return new("Add to queue", MenuIcons.Plus, async () => { if (Of(await Whole(title)) is { } it) Add(it); }, Detail: own.Title, Now: true, Then: Then.Stay);
        }
        else if (MayAdd && Of(_chosen) is { } chosen && party.Queue.All(i => i.Key != chosen.Key)) yield return new("Add to queue", MenuIcons.Plus, () => Add(chosen), Detail: chosen.Title, Now: true, Then: Then.Stay);
        if (party.Queue is [var first, ..] && MayPut(first)) yield return new(on is null ? "Start queue" : "Skip to next", MenuIcons.Next, () => Start(first), on is null, Detail: first.Title, Now: on is null);
        if (MayPause && on is not null && !With) yield return new(on.Paused ? "Resume for everyone" : "Pause for everyone", on.Paused ? MenuIcons.Play : MenuIcons.Pause, TogglePause, Then: Then.Stay);
        if (MayPoll) yield return new("Polls", PartyLook.Poll, () => { }, Count: party.Polls!.Count(p => !p.Ended && p.VoteOf(Me) is null), Sub: PollItems, Opens: true);
        yield return new("Phones", PartyPhones.Icon, OpenPhones, Then: Then.Stay, Opens: true);
        if (setup is { Now: false }) yield return setup;
    }

    /// <summary>With the name that every Plex server knows it by, which lists can leave out.</summary>
    private async Task<PlexItem> Whole(PlexItem i)
    {
        try { return i.GuidUri is null ? await ((IShell)_window).Titles.Get(i.RatingKey) ?? i : i; }
        catch (Exception e) when (Errors.IsNetwork(e)) { return i; }
    }

    internal int Unread => _unread.GetValueOrDefault("");
    internal bool MayPause => Party is { Now.Item.App: not PartyItem.Game } p && p.MayPause(Me);
    /// <summary>The player here stands still only so that everybody stays together, and nothing has said that the party waits.</summary>
    internal bool HoldsBriefly => With && Party?.Now is { } on && (on.For is null ? !on.Paused : _waitsSince == 0 || _waitsSaid != _waitsSince && Environment.TickCount64 - _newAt >= 8000);
    /// <summary>Somebody here pressed pause during that, so now everybody stands still until somebody goes on.</summary>
    internal void PauseHeld() { if (With && MayPause) PauseHeld(_here.Player.At); }
    internal void PauseHeld(long at) { if (Party?.Now is { } on) { _told = true; Ask(new(PartyDo.Sync, on.Item.Id, At: at, On: true)); } }
    internal void TogglePause() { if (MayPause && Party?.Now is { } on) Ask(new(PartyDo.Sync, on.Item.Id, At: on.Where(_clock.At(Environment.TickCount64)), On: !on.Paused)); }
    /// <summary>Said once more, everybody goes to the party's place.</summary>
    private void SyncAll() { if (Party?.Now is { } on) { _told = true; Ask(new(PartyDo.Sync, on.Item.Id, At: on.Where(_clock.At(Environment.TickCount64)), On: on.Paused)); } }
    private void SyncMe() { if (With && Party?.Now is { } on) Put(on.Paused, on.Where(_clock.At(Environment.TickCount64))); }
    /// <summary>Where the party's film is.</summary>
    internal string Place => Party?.Now is { } on && _clock.Known ? Ui.Time(on.Where(_clock.At(Environment.TickCount64))) + ((With ? _here.Length : _length) is > 0 and var all ? $" of {Ui.Time(all)}" : "") : "";
    /// <summary>What there is to do with somebody in the party.</summary>
    internal void Person(Person p)
    {
        if (p.Id == Me) Over(() => [.. Mine(), .. Rules(), .. Party is { } party ? [Leave(party)] : Array.Empty<MenuItem>()], "Profiles");
        else Over(() => ForPerson(p.Id), p.Name);
    }

    /// <summary>Somebody new can be let in to the server from here.</summary>
    private bool MayBringIn => _link.State?.May is null || _link.May.Invite;

    /// <summary>Whom one can ask to come along.</summary>
    private IEnumerable<MenuItem> Asked()
    {
        if (Party is not null || _link.May.Host)
            foreach (var p in Invitable.Where(p => Party?.Members.Contains(p.Id) != true))
                yield return new(p.Name, () => Invite(p.Id), Then.Stay)
                {
                    Icon = MenuIcons.Person, Face = size => VibeCast.Faces.Of(p, size), FaceKey = $"{p}", Value = () => Party?.Invited.Contains(p.Id) == true ? "Invited" : TitleMenus.Short(StatusOf(p)), Help = $"Invites {p.Name} to join{(Party is null ? " a party with you" : "")}.",
                };
        if (MayBringIn) yield return new("Invite someone new", () => _window.ShowSettings("Server"), Then.Leave) { Icon = MenuIcons.Plus, Help = "People who aren't on the server need a code first. Choose Invite people there." };
    }

    /// <summary>Who one is, here and on Plex, and everything about that.</summary>
    internal IEnumerable<MenuItem> Mine()
    {
        if (!There) yield break;
        var mine = _link.People.Where(p => _link.State?.Mine is { } all ? all.Contains(p.Id) : p.Id == Me).ToList();
        var viewers = _window.Settings.Viewers;
        yield return MenuItem.Heading("Switch profile");
        foreach (var v in viewers.Count > 1 ? viewers : [])
            yield return new(v.Name, () => { if (v != _window.Settings.Now) _window.AskWho(v); }, Then.Leave, v == _window.Settings.Now)
                { Icon = MenuIcons.Person, Help = v == _window.Settings.Now ? "Current profile." : $"Switch to {v.Name}, with their home page, sign-ins and saves." };
        foreach (var p in viewers.Count > 1 ? [] : mine)
            yield return new(p.Name, async () => { if (p.Id != Me && await _link.Ask(c => c.Use(p.Id)) is { } wrong) Tell(null, "Something went wrong", wrong); }, Current: p.Id == Me)
            {
                Icon = MenuIcons.Person, Help = p.Id == Me ? "Current profile." : $"Switch to {p.Name}, with their name, icon and saves.",
            };
        if (Social is not null)
        {
            yield return StatusItem();
            yield return new("Friends and privacy", () => { }) { Icon = MenuIcons.People, Sub = Privacy, Help = "Choose who can see what you're watching, message you and invite you." };
        }
        yield return new("Edit profile", () => ServerScreen.Edit(_window), Then.Leave) { Icon = MenuIcons.Settings, Help = "Change your name, character, clothes and colour. Everyone on the server sees the change." };
        yield return new("Hats and outfits", OpenWardrobe, CanReact ? Then.Close : Then.Leave) { Icon = MenuIcons.Hat, Help = "Dress up your character. Everyone in the party sees it change." };
        if (viewers.Count < ViewerLooks.Most) yield return new("Add profile", _window.AddViewer, Then.Leave) { Icon = MenuIcons.Plus, Help = "For someone else who uses this VibeCast." };
        foreach (var p in _window.PlexPeople("Who's watching on Plex?")) yield return p;
        yield return MenuItem.Heading("More");
        yield return new("Server and people", () => _window.ShowSettings("Server"), Then.Leave) { Icon = SettingsScreen.ServerIcon, Help = "Manage people, invitations and your other devices." };
        yield return new("Accounts", () => _window.ShowSettings("Accounts"), Then.Leave) { Icon = MenuIcons.About, Help = "Manage sign-ins for all services." };
    }

    /// <summary>Brings up what was written, with keys to write on.</summary>
    internal void Write(string? with) { CloseMenu(); if (with is null) _latest.ReadAll(); _unread.Remove(with ?? ""); Changed?.Invoke(); _note.Close(); Talk.Open(with); }

    /// <summary>The line for a title in the menu of a streaming app, in a party and unless it is in the queue.</summary>
    internal IEnumerable<MenuItem> ToQueue(WebHost.Film? film) => ToQueue(Of(film));
    internal IEnumerable<MenuItem> ToQueue(PartyItem? item) => MayAdd && item is not null && Queued(item) is null ? [Queue(item)] : [];

    private MenuItem Queue(PartyItem item) => new("Add to queue", () => Add(item)) { Icon = MenuIcons.Plus, Value = () => TitleMenus.Short(item.Title), Help = $"Adds {item.Title} to the end of the queue." };

    private MenuItem WriteLine(string label, string? with, string help) => new(label, () => Write(with))
    {
        Icon = MenuIcons.Mail, Help = help, Value = () => _unread.GetValueOrDefault(with ?? "") is > 0 and var n ? $"{n} new" : "",
    };

    private MenuItem Of(string id, Party? party) => new(Name(id), () => { })
    {
        Icon = MenuIcons.Person, Sub = () => ForPerson(id),
        Value = () => _unread.GetValueOrDefault(id) is > 0 and var n ? $"{n} new" : Muted(id) && party?.Members.Contains(id) == true ? SayOf(id) : party?.Host == id ? "Host" : party?.Invited.Contains(id) == true ? "Invited" : Who(id) is { Online: true } ? "Online" : "Offline",
    };

    /// <summary>What there is to do with somebody.</summary>
    internal IEnumerable<MenuItem> ForPerson(string id)
    {
        if (!There) yield break;
        var party = Party;
        foreach (var line in WithPerson(id)) yield return line;
        if (IsGuest(id))
        {
            yield return new(Host ? "Disconnect phone" : "Only the host can disconnect this phone", () => { if (Host) HangUp(id); }) { Icon = PartyPhones.Icon, Help = Host ? $"Removes {Name(id)} from the party. With the guest code, they can join again." : "" };
            yield break;
        }
        var inside = party?.Members.Contains(id) == true;
        if (Who(id) is not { } them) yield break;
        foreach (var line in IntoPartyOf(them)) yield return line;
        if (Calls.Find(c => c.From == id) is { } call)
        {
            yield return new($"Join {Name(id)}'s party", () => Join(call), Then.Leave) { Icon = MenuIcons.Check };
            yield return new("Decline", () => Ask(new(PartyDo.Decline, call.Party))) { Icon = MenuIcons.Minus, Help = "Dismisses the invitation." };
        }
        if (!inside && !them.NoInvites && them.Bond != Bond.Blocked && (party is not null || _link.May.Host)) yield return new(party?.Invited.Contains(id) == true ? "Invite again" : "Invite to watch together", () => Invite(id)) { Icon = MenuIcons.Plus, Help = $"Invites {Name(id)} to join{(party is null ? " a party with you" : "")}." };
        if (MayAddToPlex(id)) yield return new("Add to Plex", () => AddToPlex(id), Then.Leave) { Icon = MenuIcons.Plus, Help = $"Shares your Plex server with {Name(id)}. You choose the libraries first." };
        if (!them.NoMessages && them.Bond != Bond.Blocked || _unread.GetValueOrDefault(id) > 0) yield return WriteLine("Send message", id, $"Only you and {Name(id)} can see it.");
        foreach (var line in BondWith(them)) yield return line;
        if (!inside || !Host) yield break;
        if (With && StateOf(id) == PartyIs.Off) yield return new("Sync all", SyncAll) { Icon = MenuIcons.Reload, Help = "Brings everyone to the party's position." };
        yield return new("Make host", () => Ask(new(PartyDo.Host, id))) { Icon = MenuIcons.Screen, Help = $"{Name(id)} will control what plays." };
        yield return new("Remove from party", () => Ask(new(PartyDo.Remove, id))) { Icon = MenuIcons.Minus };
    }

    internal void HangUp(string phone) => Ask(new(PartyDo.HangUp, phone));
    /// <summary>All guests' phones are out, and there is another code for new ones.</summary>
    internal async void NewGuestCode() { if (await Try(new(PartyDo.NoGuests)) && Phones.On) Phones.Show(true); }

    internal async void Invite(string id)
    {
        if (await Try(new(PartyDo.Invite, id)) && !Shown) Tell(id, $"Invitation sent to {Name(id)}", Who(id) is { Online: true } ? "You'll be notified when they join." : "They'll see it when they open VibeCast.");
    }

    private IEnumerable<MenuItem> QueueItems() => Party?.Queue.Select(i => new MenuItem(i.Title, () => { })
    {
        Icon = i.App == PartyItem.Game ? MenuIcons.Pad : MenuIcons.Film, Value = () => Name(i.By), Help = $"{(i.App == PartyItem.Game ? "Retro games" : WebApp.All.FirstOrDefault(a => a.Id == i.App)?.Name ?? "Plex")}, added by {(i.By == Me ? "you" : Name(i.By))}.",
        Sub = () => QueueItem(i),
    }) ?? [];

    /// <param name="stays">What changes the queue leads back to it, where the menu shows it as it is then.</param>
    internal IEnumerable<MenuItem> QueueItem(PartyItem i, bool stays = false)
    {
        var then = stays ? Then.Stay : Then.Close;
        Func<int>? backs = stays ? () => 1 : null;
        if (MayPut(i)) yield return new("Play now", () => Start(i)) { Icon = MenuIcons.Play, Help = "Opens it for everyone in the party." };
        foreach (var thumb in Thumbs(i)) yield return thumb;
        if (Host)
        {
            yield return new("Play next", () => Ask(new(PartyDo.First, i.Id)), then) { Icon = MenuIcons.Next, Help = "Moves it to the top of the queue.", Backs = backs };
            if (Party is { Sorts: true, Queue.Count: > 1 }) { yield return Shift(i, -1); yield return Shift(i, 1); }
        }
        if (Host || i.By == Me) yield return new("Remove from queue", () => Ask(new(PartyDo.Drop, i.Id)), then) { Icon = MenuIcons.Minus, Backs = backs };
        else if (!MayPut(i) && !MayVote) yield return new("Only the host can change this", () => { }) { Icon = MenuIcons.About };
    }

    internal async void PlayThis(PartyItem item, long at)
    {
        (_wanted, _told) = (true, true);
        CloseMenu();
        _watch.Return();
        await Try(new(PartyDo.Play, Item: item, At: at));
    }

    private async void Add(PartyItem item)
    {
        if (!await Try(new(PartyDo.Add, Item: item))) return;
        Tell(null, "Added to queue", item.Title, MayPut(item) && Party is { Now: null } && Queued(item) is { } mine ? PlayIt(mine.Id) : SeeQueue);
    }

    /// <summary>While nothing is on, what was just added can start with one press.</summary>
    private NoteAct PlayIt(string id) => new("Play now", () => { if (Party?.Queue.Find(i => i.Id == id) is { } it) Start(it); }, () => Party is { Now: null } p && p.Queue.Find(i => i.Id == id) is { } it && MayPut(it));

    /// <summary>The lines for a title in Plex, before it plays.</summary>
    internal IEnumerable<MenuItem> For(PlexItem title)
    {
        if (!There || !title.IsPlayable || Of(title) is not { } item) yield break;
        if (Party is null ? _link.May.Host : MayPut(item)) yield return new(Party is null ? "Watch together" : "Play for everyone", () => PlayThis(item, 0), Then.Leave) { Icon = MenuIcons.People, Help = "For others on your server who have this title in their Plex library." };
        if (MayAdd) yield return Queue(item);
    }

    internal void Reposition() { _note.Reposition(); Talk.Reposition(); Faces.Reposition(); _across.Reposition(); Quick.Reposition(); Touch.Hide(); if (Aim.IsOn) { Aim.Place(); Show(Shots, 0, true); } else Shots.Close(); Corner.Reposition(); Tab.Reposition(); Card.Reposition(); Polls.Reposition(); Bar.Reposition(); }
    internal void Close() { _tick.Stop(); Aim.Stop(); Shots.Close(); Toys.Stop(); _note.Close(); Talk.Close(); Gone(); Quick.Close(); Touch.Close(); Corner.Close(); _gameTick.Stop(); Tab.Close(); Card.Close(); Polls.Close(); _see.Stop(); Bar.Close(); }

#if DEBUG
    internal void StartNext() { if (Party is { Queue: [var first, ..] }) Start(first); }
    internal string Trace() => $"web={(_here.App is null or "plex" ? "none" : $"{_here.Player.At} {(_here.Player.Paused ? "paused" : "runs")}")} goal={(_clock.Known ? Party?.Now?.Where(_clock.At(Environment.TickCount64)) : null)} stops={Party?.Now?.Paused} note={_note.Said}";

    /// <summary>So many milliseconds pass before what the party has on opens here, as with a Plex server that answers slowly.</summary>
    internal int OpensLate { get; set; }
    internal string Describe() => $"together there={There} opens={_opens} party={(Party is { } p ? $"{p.Members.Count} host={Name(p.Host)} queue={p.Queue.Count} now={p.Now?.Item.Title} paused={p.Now?.Paused}" : "none")} calls={Calls.Count} with={With} aside={_watch.Aside} "
        + $"here={_here.App}:{_here.Key} at={_here.Player.At} goal={(_clock.Known ? Party?.Now?.Where(_clock.At(Environment.TickCount64)) : null)} {Aim.Describe()} {Shots.Describe()} {Toys.Describe()} talk={Talk.IsOpen} note={_note.Said} {Quick.Describe()} touch={Touch.IsOpen} over={Touch.Over} {Faces.Describe()} {_across.Describe()} {Corner.Describe()} browsing={_watch.Browsing} states={string.Join(",", Party?.Members.Select(m => $"{Name(m)}={StateOf(m)}/{SayOf(m)}") ?? [])} party={Shown} {Card.Describe()} {Polls.Describe()} {Tab.Describe()} {FollowState}";
#endif
}
