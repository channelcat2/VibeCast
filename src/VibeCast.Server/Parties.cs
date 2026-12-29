using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>The parties there are right now, and what people write to each other. A party ends when nobody is left in it, and its messages with it.</summary>
internal sealed partial class Parties
{
    public const int MostItems = 100, MostText = 500, MostKept = 200, MostShelf = 1 << 20;
    /// <summary>How long somebody may be away before the party goes on without them.</summary>
    private static readonly TimeSpan Away = TimeSpan.FromMinutes(2);

    private sealed class Room(string host)
    {
        public string Id { get; init; } = Store.NewId();
        public string Host { get; set { field = value; Shelf = null; Shop = new(); } } = host;
        /// <summary>The games of the host, as their VibeCast says it. What is in it is between the VibeCasts.</summary>
        public (string Id, byte[] Games)? Shelf { get; set; }
        /// <summary>The video store of the host.</summary>
        public Shop Shop { get; private set; } = new();
        public List<string> Members { get; init; } = [host];
        public Seats Seats { get; init; } = new() { Line = { new(host, 0) } };
        public Dictionary<string, string> Invited { get; init; } = []; // Who, and by whom.
        public List<PartyItem> Queue { get; init; } = [];
        public PartyPlay? Now { get; set; }
        public bool Open { get; set; }
        public bool Adds { get; set; } = true;
        public bool Switches { get; set; }
        public List<Message> Said { get; } = [];
        public Dictionary<string, DateTime> Gone { get; } = [];
        /// <summary>How it goes for each, as their VibeCast says it.</summary>
        public Dictionary<string, PartyHere> Here { get; init; } = [];
        /// <summary>Lets it wait for those whose film loads.</summary>
        public PartyHold Hold { get; } = new();
        public bool Locked { get; set; }
        public bool Apart { get; set; }
        /// <summary>The app that was opened for everybody, until something is on.</summary>
        public PartyItem? App { get; set; }
        public HashSet<string> Follows { get; init; } = [];
        /// <summary>What each looks at.</summary>
        public Dictionary<string, Browsing> Looks { get; } = [];
        public List<Phone> Phones { get; init; } = [];
        /// <summary>Whom the host removed. They come back only with an invitation.</summary>
        public HashSet<string> Barred { get; init; } = [];
        /// <summary>Who asked to come in, and when.</summary>
        public Dictionary<string, long> Wished { get; } = [];
        /// <summary>Whom the host muted. They stay so when they leave and come back, so nobody gets out of it like that.</summary>
        public HashSet<string> Mutes { get; init; } = [];
        /// <summary>With it, phones come in as guests. Null while nobody asked for it.</summary>
        public string? GuestCode { get; set; }
        /// <summary>What everybody should have, and what each says is there.</summary>
        public List<PartyNeed> Needs { get; set; } = [];
        public Dictionary<string, List<PartyHas>> Kits { get; init; } = [];
        public HashSet<string> Shared { get; init; } = [];
        /// <summary>So many guests can come at once, and then one after a while.</summary>
        public Patience Comers { get; } = new(12, 5000);
        public List<Poll> Polls { get; init; } = [];
        public List<QueueVote> Votes { get; init; } = [];
        /// <summary>What the host put at its place in the queue by hand. Votes move nothing past it.</summary>
        public HashSet<string> Placed { get; init; } = [];
        /// <param name="to">Who gets it. What somebody is called at Plex is only for the host and themselves.</param>
        public Party Show(string? to = null) => new(Id, Host, [.. Members], [.. Invited.Keys], [.. Queue], Now, Open) { Shelf = Shelf?.Id, Here = [.. Here.Values], Locked = Locked, Screens = true, Holds = true, Late = [.. Hold.Late], Apart = Apart, App = App, Follows = [.. Follows], Looks = [.. Looks.Values], Players = Seats.Show(Members), Sorts = true, Shops = true, Adds = Adds, Switches = Switches, Phones = [.. Phones.Select(p => new PartyPhone(p.Id, p.Of, p.Name, p.Avatar, p.Colour, p.Line is not null))],
            Muted = [.. Mutes.Where(Within)], Polls = [.. Polls], Votes = [.. Votes], Needs = [.. Needs], Shared = [.. Shared], Kits = [.. Kits.Select(k => new PartyKit(k.Key, to is not null && (to == Host || to == k.Key) ? k.Value : [.. k.Value.Select(h => h with { Account = null })]))] };
        /// <summary>A member, or a guest with a phone.</summary>
        public bool Within(string who) => Members.Contains(who) || Phones.Exists(p => p.Of is null && p.Id == who);
    }

    private readonly Lock _gate = new();
    private readonly List<Room> _rooms = [];
    private readonly List<Message> _letters;
    private readonly string _file, _kept;

    public Parties(string data)
    {
        (_file, _kept) = (Path.Combine(data, "messages.json"), Path.Combine(data, "parties.json"));
        try { _letters = File.Exists(_file) ? JsonSerializer.Deserialize<List<Message>>(File.ReadAllBytes(_file)) ?? [] : []; }
        catch (JsonException) { File.Move(_file, _file + ".bad", true); _letters = []; }
        Restore();
    }

    // ---- When the server starts again ----

    /// <summary>What is kept of a party, so that it goes on after the server was away for a moment. Not what people wrote in it.</summary>
    private sealed record Kept(string Id, string Host, List<string> Members, Dictionary<string, string> Invited, List<PartyItem> Queue, PartyPlay? Now, bool Open, bool Locked, List<string> Follows, Dictionary<string, PartyHere> Here, Seats Seats, bool? Adds = null, bool? Switches = null, List<Phone>? Phones = null, string? GuestCode = null, List<PartyNeed>? Needs = null, Dictionary<string, List<PartyHas>>? Kits = null, List<string>? Mutes = null,
        List<Poll>? Polls = null, List<QueueVote>? Votes = null, HashSet<string>? Placed = null, bool Apart = false, PartyItem? App = null, HashSet<string>? Barred = null);
    /// <summary>After a longer time, nobody expects to be in it any more.</summary>
    internal static readonly TimeSpan Keeps = TimeSpan.FromMinutes(15);
    private byte[] _saved = [];

    private void Restore()
    {
        try
        {
            if (!File.Exists(_kept)) return;
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(_kept) < Keeps)
                foreach (var k in JsonSerializer.Deserialize<List<Kept>>(File.ReadAllBytes(_kept)) ?? [])
                    if (k is { Members.Count: > 0, Seats: not null })
                        _rooms.Add(new(k.Host) { Id = k.Id, Members = k.Members, Invited = k.Invited, Queue = k.Queue, Now = k.Now, Open = k.Open, Locked = k.Locked, Apart = k.Apart, App = k.App, Follows = [.. k.Follows], Here = k.Here, Seats = k.Seats, Adds = k.Adds ?? true, Switches = k.Switches ?? false, Phones = k.Phones ?? [], GuestCode = k.GuestCode, Needs = k.Needs ?? [], Kits = k.Kits ?? [], Mutes = [.. k.Mutes ?? []], Polls = k.Polls ?? [], Votes = k.Votes ?? [], Placed = k.Placed ?? [], Barred = k.Barred ?? [] });
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { _rooms.Clear(); }
        Save();
    }

    /// <summary>Writes down the parties there are, when something is new. To be called now and then.</summary>
    public void Save()
    {
        lock (_gate)
            try
            {
                if (_rooms.Count == 0) { _saved = []; File.Delete(_kept); return; }
                var now = JsonSerializer.SerializeToUtf8Bytes(_rooms.Select(r => new Kept(r.Id, r.Host, r.Members, r.Invited, r.Queue, r.Now, r.Open, r.Locked, [.. r.Follows], r.Here, r.Seats, r.Adds, r.Switches, r.Phones, r.GuestCode, r.Needs, r.Kits, [.. r.Mutes], r.Polls, r.Votes, r.Placed, r.Apart, r.App, r.Barred)));
                if (!now.AsSpan().SequenceEqual(_saved)) { Store.WriteWhole(_kept, now); _saved = now; }
                else if (DateTime.UtcNow - File.GetLastWriteTimeUtc(_kept) > Keeps / 5) File.SetLastWriteTimeUtc(_kept, DateTime.UtcNow); // It is still going on.
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.WriteLine($"Could not keep the parties: {e.Message}"); }
    }

    /// <summary>The games that the parties have on.</summary>
    public List<string> Games { get { lock (_gate) return [.. _rooms.Select(r => r.Now?.Item).OfType<PartyItem>().Where(i => i.App == PartyItem.Game).Select(i => i.Key)]; } }

    public static long Clock => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public bool Any { get { lock (_gate) return _rooms.Count > 0; } }

    private Room? Of(string person) => _rooms.Find(r => r.Within(person));
    public (Party? Mine, List<PartyCall> Calls) For(string? person)
    {
        if (person is null) return (null, []);
        lock (_gate) return (Of(person)?.Show(person), [.. _rooms.Where(r => r.Invited.ContainsKey(person)).Select(r => new PartyCall(r.Id, r.Invited[person]))]);
    }

    /// <summary>Everybody in a party, with its host.</summary>
    public Dictionary<string, string> Hosts { get { lock (_gate) return _rooms.SelectMany(r => r.Members.Select(m => (m, r.Host))).ToDictionary(m => m.m, m => m.Host); } }

    private const string NoEntry = "This party can't be joined right now.";
    /// <summary>Somebody would like to come into the party that a person is in. Gives its host, who has to be told, or what is wrong.</summary>
    /// <param name="way">How they get in there, by its host.</param>
    public (string? Host, (int Status, string Why)? Wrong) Wish(string me, string? person, Func<string, Entry> way)
    {
        lock (_gate)
        {
            if (person is null || _rooms.Find(r => r.Members.Contains(person)) is not { } room || room.Members.Contains(me) || room.Barred.Contains(me) || way(room.Host) == Entry.None) return (null, (403, NoEntry));
            if (room.Wished.TryGetValue(me, out var last) && Clock - last < 60_000) return (null, (429, "You asked a moment ago. Wait for an answer."));
            room.Wished[me] = Clock;
            return (room.Host, null);
        }
    }
    /// <summary>One wants nothing more from the other, so what they were asked by them is over.</summary>
    public void Part(string one, string other)
    {
        lock (_gate)
            foreach (var r in _rooms)
                foreach (var (a, b) in new[] { (one, other), (other, one) })
                {
                    if (r.Invited.GetValueOrDefault(a) == b) r.Invited.Remove(a);
                    if (r.Host == a) r.Wished.Remove(b);
                }
    }

    /// <summary>Says what is wrong, or null when it is done.</summary>
    /// <param name="takes">Whether somebody takes an invitation from this person. Without it, everybody does.</param>
    /// <param name="way">How this person gets into the party that somebody is in, by its host.</param>
    public (int Status, string Why)? Do(string me, PartyAsk ask, Func<string, bool> known, bool mayHost, Func<string, bool>? takes = null, Func<string, string, Entry>? way = null)
    {
        lock (_gate)
        {
            var room = Of(me);
            if (ask.Do == PartyDo.Join)
            {
                if (_rooms.Find(r => r.Id == ask.Id) is not { } to || !to.Invited.Remove(me)) return (404, "This party has ended, or the invitation was cancelled.");
                if (room is not null) Out(room, me);
                to.Members.Add(me);
                to.Seats.Add(new(me, 0));
                return null;
            }
            if (ask.Do == PartyDo.Enter)
            {
                if (ask.Id is not { } at || _rooms.Find(r => r.Members.Contains(at)) is not { } into) return (404, "This party has ended.");
                if (into == room) return null;
                if (into.Barred.Contains(me) || way?.Invoke(at, into.Host) != Entry.Open) return (403, NoEntry);
                if (room is not null) Out(room, me);
                into.Invited.Remove(me);
                into.Members.Add(me);
                into.Seats.Add(new(me, 0));
                return null;
            }
            if (ask.Do == PartyDo.Decline) { _rooms.Find(r => r.Id == ask.Id)?.Invited.Remove(me); return null; }
            // Whoever invites somebody puts something on or says what everybody should have, has a party from then on.
            if (room is null && ask.Do is PartyDo.Invite or PartyDo.Add or PartyDo.Play or PartyDo.Needs)
            {
                if (ask.Do != PartyDo.Needs && (ask.Do == PartyDo.Invite ? ask.Id is not { } who || who == me || !known(who) : Good(ask.Item, me) is null)) return (400, "That isn't possible.");
                if (!mayHost) return (403, "You don't have permission to start a party on this server.");
                if (ask.Do == PartyDo.Invite && takes?.Invoke(ask.Id!) == false) return (403, NoInvite);
                _rooms.Add(room = new(me));
            }
            if (room is null) return (409, "You aren't in a party.");
            var host = room.Host == me;
            const string only = "Only the host of the party can do that.";
            switch (ask.Do)
            {
                case PartyDo.Invite:
                    if (ask.Id is not { } guest || !known(guest)) return (404, "That person is no longer on the server.");
                    if (room.Members.Contains(guest)) return null;
                    // Whoever asked to come in wants to hear the answer.
                    if (takes?.Invoke(guest) == false && !(host && room.Wished.ContainsKey(guest))) return (403, NoInvite);
                    if (host) room.Barred.Remove(guest);
                    else if (room.Barred.Contains(guest)) return (403, "The host removed them from the party.");
                    room.Invited[guest] = me;
                    return null;
                case PartyDo.Leave: Out(room, me); return null;
                case PartyDo.Needs:
                    if (!host) return (403, only);
                    if (ask.Needs is not { Count: <= PartyNeed.Most } needs) return (400, "That isn't possible.");
                    room.Needs = [.. needs.Select(n => n?.Clean()).OfType<PartyNeed>().DistinctBy(n => n.App)];
                    return null;
                case PartyDo.Has:
                    if (!room.Members.Contains(me) || ask.Has is not { Count: <= PartyNeed.Most } has) return (400, "That isn't possible.");
                    room.Kits[me] = [.. has.Select(h => h?.Clean()).OfType<PartyHas>().DistinctBy(h => h.App)];
                    if (room.Kits[me].Exists(h => h.App == PartyPlaces.Plex && h.Is != HasIs.Access)) room.Shared.Remove(me); // They found it.
                    return null;
                case PartyDo.Shared:
                    if (!host) return (403, only);
                    if (ask.Id is not { } added || !room.Members.Contains(added)) return (404, "They are no longer in the party.");
                    room.Shared.Add(added);
                    return null;
                case PartyDo.End:
                    if (!host) return (403, only);
                    _rooms.Remove(room);
                    foreach (var p in room.Phones) p.Go(Ended);
                    return null;
                case PartyDo.HangUp:
                    if (room.Phones.Find(p => p.Id == ask.Id) is not { } phone) return null;
                    if (!host && phone.Of != me) return (403, only);
                    HangUp(room, p => p == phone, "This phone was disconnected from the party.");
                    return null;
                case PartyDo.NoGuests:
                    if (!host) return (403, only);
                    room.GuestCode = null;
                    HangUp(room, p => p.Of is null, "The host disconnected the guests' phones.");
                    return null;
                case PartyDo.Remove:
                    if (!host) return (403, only);
                    if (ask.Id is { } gone && gone != me) { room.Invited.Remove(gone); if (room.Members.Contains(gone)) { Out(room, gone); room.Barred.Add(gone); } }
                    return null;
                case PartyDo.Host:
                    if (!host) return (403, only);
                    if (ask.Id is not { } next || !room.Members.Contains(next)) return (404, "They are no longer in the party.");
                    room.Host = next;
                    room.Follows.Remove(next);
                    room.Mutes.Remove(next);
                    room.Locked = false; // Whoever is the host now has not asked for it.
                    return null;
                case PartyDo.Open:
                    if (!host) return (403, only);
                    room.Open = ask.On;
                    return null;
                case PartyDo.Adds:
                    if (!host) return (403, only);
                    room.Adds = ask.On;
                    return null;
                case PartyDo.Switches:
                    if (!host) return (403, only);
                    room.Switches = ask.On;
                    return null;
                case PartyDo.Mute:
                    if (!host) return (403, only);
                    if (ask.Id is not { } loud || loud == me || !room.Within(loud)) return (404, "They are no longer in the party.");
                    if (ask.On) room.Mutes.Add(loud); else room.Mutes.Remove(loud);
                    return null;
                case PartyDo.Lock:
                    if (!host) return (403, only);
                    room.Locked = ask.On;
                    if (ask.On) room.Apart = false;
                    return null;
                case PartyDo.Mode:
                    if (!host) return (403, only);
                    if (ask.Id is not (PartyMode.Apart or PartyMode.Shared or PartyMode.Lock)) return (400, "The server doesn't support this mode.");
                    (room.Locked, room.Apart) = (ask.Id == PartyMode.Lock, ask.Id == PartyMode.Apart);
                    if (room.Apart) room.App = null;
                    return null;
                // Whoever put the game on has it on their PC and sees the controllers, also when somebody else became the party's host.
                case PartyDo.Seat:
                    if (!host && !Has(room, me)) return (403, only);
                    if (Seats.Read(ask.Id) is not { } seat || !room.Members.Contains(seat.Person)) return (404, "They are no longer in the party.");
                    room.Seats.Move(seat, (int)Math.Clamp(ask.At, -1, Seats.Most));
                    return null;
                case PartyDo.Pad:
                    if (!host && !Has(room, me)) return (403, only);
                    if (Seats.Read(ask.Id) is not { } pad || !room.Members.Contains(pad.Person)) return (404, "They are no longer in the party.");
                    if (ask.On) room.Seats.Add(pad); else room.Seats.Rest(pad);
                    return null;
                case PartyDo.Follow:
                    if (ask.On && !host) room.Follows.Add(me); else room.Follows.Remove(me);
                    return null;
                case PartyDo.Add:
                    if (!host && !room.Adds) return (403, "Only the host can add to the queue in this party.");
                    if (Good(ask.Item, me) is not { } item || item.App == PartyItem.Game && room.Shelf is null) return (400, "That can't be watched together.");
                    if (room.Queue.Exists(i => i.App == item.App && i.Key == item.Key)) return null; // Two may choose the same at once.
                    if (room.Queue.Count >= MostItems) return (409, "The queue is full.");
                    room.Queue.Add(item);
                    Rise(room, item.Id);
                    return null;
                case PartyDo.Drop:
                    if (room.Queue.Find(i => i.Id == ask.Id) is not { } old) return null;
                    if (!host && old.By != me) return (403, "Only the host or the person who added it can remove it.");
                    room.Queue.Remove(old);
                    return null;
                case PartyDo.First:
                    if (!host) return (403, only);
                    if (room.Queue.Find(i => i.Id == ask.Id) is { } up) { room.Queue.Remove(up); room.Queue.Insert(0, up); room.Placed.Add(up.Id); }
                    return null;
                case PartyDo.Move:
                    if (!host) return (403, only);
                    if (room.Queue.Find(i => i.Id == ask.Id) is not { } moved) return null;
                    room.Queue.Remove(moved);
                    room.Queue.Insert((int)Math.Clamp(ask.At, 0, room.Queue.Count), moved);
                    room.Placed.Add(moved.Id);
                    return null;
                case PartyDo.Play:
                    if (!host && !room.Switches) return (403, "Only the host can change what's playing in this party.");
                    if (!host && room.Now?.Item.App == PartyItem.Game) return (403, "Only the host can end the game.");
                    var from = room.Queue.Find(i => i.Id == ask.Id);
                    if ((from ?? Good(ask.Item, me)) is not { } play) return (404, "It's no longer in the queue.");
                    if (from?.App == PartyItem.Game) return (409, "Open this game in Retro games to play it for everyone.");
                    if (!host && play.App == PartyItem.Game) return (403, "Only the host can start a game.");
                    // The one who started it may not see its end, so what others watch is not taken from them.
                    if (room.Apart && play.App == PartyItem.Game && room.Now is not null) return (409, "The party is watching something else, so this game is only on your PC.");
                    if (from is not null) room.Queue.Remove(from);
                    else if (play.App == PartyItem.Place && ask.On) room.Queue.Clear();
                    Put(room, play, ask.At, me);
                    return null;
                case PartyDo.Sync:
                    // About something that is no longer on, so it is late.
                    if (room.Now is not { } now || now.Item.Id != ask.Id) return null;
                    if (!host && !room.Open) return (403, "Only the host can pause and skip in this party.");
                    // Who only makes it go on doesn't want to wait any longer. Who went to another place does, for everybody has to load that.
                    if (now.For is { } waited && !ask.On && Math.Abs(ask.At - now.At) <= PartyHold.Near) room.Hold.GoOn(waited);
                    room.Now = now with { Paused = ask.On, At = Math.Max(0, ask.At), Since = Clock, By = me, For = null };
                    return null;
                case PartyDo.Next:
                    // Everybody's film ends at about the same time. The first who says so moves on, and the others name one that is over.
                    if (room.Now is not { } over || over.Item.Id != ask.Id) return null;
                    if (!host && !room.Switches && !ask.On) return (403, only);
                    if (room.Queue.Find(i => i.App != PartyItem.Game) is not { } first) { room.Now = null; return null; }
                    room.Queue.Remove(first);
                    Put(room, first, 0, ask.On ? null : me);
                    return null;
                case PartyDo.Stop:
                    if (!host) return (403, only);
                    room.Now = null;
                    return null;
                case PartyDo.Vote or PartyDo.Poll or PartyDo.PollVote or PartyDo.PollEnd or PartyDo.PollRight or PartyDo.PollDrop: return DoPoll(room, me, ask);
                default: return (400, "The server doesn't support this action.");
            }
        }
    }

    private const string NoInvite = "They aren't taking invitations from you right now.";

    /// <summary>The game that is on came from this person.</summary>
    private static bool Has(Room room, string person) => room.Now?.Item is { App: PartyItem.Game } i && i.By == person;

    private static void Put(Room room, PartyItem item, long at, string? by)
    {
        room.App = item.App == PartyItem.Place ? item : null;
        if (room.App is not null) { room.Now = null; return; }
        room.Now = new(item, false, Math.Max(0, at), Clock) { By = by };
        if (item.App == PartyItem.Game) room.Seats.Begin(room.Members);
        Weigh(room); // Everybody loads it now, and begins together.
    }

    internal static PartyItem? Good(PartyItem? item, string me) =>
        item is not { Key.Length: > 0 and <= 1000 } || item.App is not { Length: > 0 and <= 30 } || !item.App.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-') || ServerText.Clean(item.Title, 200) is not { } title ? null
        : item with { Id = Store.NewId(), Title = title, By = me, Picture = item.Picture is { Length: <= 1000 } p && p.StartsWith("https://", StringComparison.Ordinal) ? p : null };

    private void Out(Room room, string who)
    {
        room.Members.Remove(who);
        room.Gone.Remove(who);
        room.Here.Remove(who);
        room.Hold.Forget(who);
        room.Follows.Remove(who);
        room.Looks.Remove(who);
        room.Kits.Remove(who);
        room.Shared.Remove(who);
        room.Votes.RemoveAll(v => v.Person == who);
        _own.Remove(who);
        HangUp(room, p => p.Of == who, "You left the party.");
        if (room.Members.Count == 0) { _rooms.Remove(room); HangUp(room, _ => true, Ended); return; }
        // Whoever is in it the longest and is there takes over.
        if (room.Host != who) return;
        room.Host = room.Members.Find(m => !room.Gone.ContainsKey(m)) ?? room.Members[0];
        room.Follows.Remove(room.Host);
        room.Mutes.Remove(room.Host);
        room.Locked = false;
    }

    /// <summary>Lets those go who have been away for long, or are no longer on the server. True when something changed.</summary>
    public bool Look(Func<string, bool> online, Func<string, bool> known, DateTime now)
    {
        lock (_gate)
        {
            var changed = false;
            foreach (var room in _rooms.ToList())
            {
                foreach (var m in room.Members.ToList())
                {
                    if (online(m)) { room.Gone.Remove(m); continue; }
                    room.Gone.TryAdd(m, now);
                    if (known(m) && now - room.Gone[m] < Away) continue;
                    Out(room, m);
                    changed = true;
                }
                foreach (var i in room.Invited.Keys.Where(i => !known(i)).ToList()) changed |= room.Invited.Remove(i);
            }
            return changed;
        }
    }

    /// <summary>Whoever may not be here any more leaves their party at once.</summary>
    /// <param name="may">Who may be in one.</param>
    /// <param name="guests">Who may bring guests with a phone. They stay while somebody in the party may.</param>
    public void Check(Func<string, bool> may, Func<string, bool> guests)
    {
        lock (_gate)
            foreach (var room in _rooms.ToList())
            {
                foreach (var m in room.Members.Where(m => !may(m)).ToList()) Out(room, m);
                foreach (var i in room.Invited.Keys.Where(i => !may(i)).ToList()) room.Invited.Remove(i);
                if (room.Members.Exists(m => guests(m)) || room.GuestCode is null && !room.Phones.Exists(p => p.Of is null)) continue;
                room.GuestCode = null;
                HangUp(room, p => p.Of is null, "This server doesn't allow guests in this party.");
            }
    }

    /// <summary>How it goes for somebody in their party. Gives what the others should hear, or null when they are in none.</summary>
    /// <param name="moved">The party waits or goes on because of it, which everybody has to know.</param>
    public PartyHere? Here(string me, PartyHere here, out bool moved)
    {
        moved = false;
        lock (_gate)
        {
            if (Of(me) is not { } room) return null;
            room.Here[me] = here.Clean(me);
            room.Hold.Hear(me, room.Here[me], Clock);
            moved = Weigh(room);
            return room.Here[me];
        }
    }

    private static bool Weigh(Room room)
    {
        var late = room.Hold.Late.Count;
        var next = room.Hold.Weigh(room.Now, room.Members.Where(m => !room.Gone.ContainsKey(m)), room.Apart, Clock, room.Host);
        if (next is not null) room.Now = next;
        return next is not null || late != room.Hold.Late.Count;
    }

    /// <summary>To be asked every second or so, for it waits for nobody for ever. True when a party goes on.</summary>
    public bool Weigh() { lock (_gate) { var moved = false; foreach (var room in _rooms) moved |= Weigh(room); return moved; } }

    /// <summary>What somebody looks at now, or null when they no longer browse. Gives what the others should hear, or null when they are in no party.</summary>
    public Browsed? Browses(string me, Browsing? what)
    {
        lock (_gate)
        {
            if (Of(me) is not { } room) return null;
            if (what?.Clean(me, Clock) is not { } at) { room.Looks.Remove(me); return new(me, null); }
            return new(me, room.Looks[me] = at);
        }
    }

    // ---- Games ----

    /// <summary>The games that the host of a party has, for the others to look through. False when this person hosts none.</summary>
    public bool Put(string me, byte[] games)
    {
        lock (_gate)
        {
            if (Of(me) is not { } room || room.Host != me) return false;
            room.Shelf = (Store.NewId(), games);
            return true;
        }
    }
    public byte[]? Shelf(string person) { lock (_gate) return Of(person)?.Shelf?.Games; }

    /// <summary>The video store of the party somebody is in, and who has to stock it. Null without a party.</summary>
    public (Shop Shop, string Host)? ShopOf(string person) { lock (_gate) return Of(person) is { } room ? (room.Shop, room.Host) : null; }


    /// <summary>The party of this person has that game on.</summary>
    public bool Plays(string person, string game) { lock (_gate) return Of(person)?.Now?.Item is { App: PartyItem.Game } i && i.Key == game; }
    /// <summary>This person is in that party, and its host has locked it, so everybody in it sees the host's screen.</summary>
    public bool Sees(string person, string party) { lock (_gate) return Of(person) is { Locked: true } r && r.Id == party; }
    public bool Shows(string person, string party) { lock (_gate) return Of(person) is { Locked: true } r && r.Id == party && r.Host == person; }
    /// <summary>It is this person who put it on, so it runs there.</summary>
    public bool Runs(string person, string game) { lock (_gate) return Of(person)?.Now?.Item is { App: PartyItem.Game } i && i.Key == game && i.By == person; }
    /// <summary>The game has ended. True when a party had it on.</summary>
    public bool Over(string game)
    {
        lock (_gate)
        {
            if (_rooms.Find(r => r.Now?.Item is { App: PartyItem.Game } i && i.Key == game) is not { } room) return false;
            room.Now = null;
            return true;
        }
    }

    // ---- Messages ----

    public const string MutedYou = "The host muted you in this party.";
    /// <summary>The host of their party muted this person, so nothing of theirs goes to the others.</summary>
    public bool Muted(string person) { lock (_gate) return Of(person)?.Mutes.Contains(person) == true; }
    /// <summary>One may do something to the other: both are in the same party, and the first is not muted.</summary>
    public bool Reaches(string from, string to) { lock (_gate) return from != to && Of(from) is { } room && !room.Mutes.Contains(from) && room.Within(to); }

    /// <summary>Keeps it, and gives it with everybody who should see it. Null when it can't be sent.</summary>
    public (Message Message, List<string> For)? Say(string me, MessageAsk ask, Func<string, bool> known)
    {
        if (ServerText.Clean(ask.Text, MostText) is not { } text) return null;
        var m = new Message(Store.NewId(), me, ask.To, text, Clock);
        lock (_gate)
        {
            if (ask.To is null)
            {
                if (Of(me) is not { } room || room.Mutes.Contains(me)) return null;
                room.Said.Add(m);
                if (room.Said.Count > MostKept) room.Said.RemoveAt(0);
                return (m, [.. room.Members]);
            }
            if (ask.To == me || !known(ask.To)) return null;
            _letters.Add(m);
            if (_letters.Count(l => Between(l, me, ask.To)) > MostKept) _letters.Remove(_letters.First(l => Between(l, me, ask.To)));
            Store.WriteWhole(_file, JsonSerializer.SerializeToUtf8Bytes(_letters));
            return (m, [me, ask.To]);
        }
    }

    private static bool Between(Message m, string a, string b) => m.From == a && m.To == b || m.From == b && m.To == a;

    /// <summary>What was written with somebody, or in the party with null.</summary>
    public List<Message> Read(string me, string? with) { lock (_gate) return with is null ? [.. Of(me)?.Said ?? []] : [.. _letters.Where(l => Between(l, me, with))]; }

    /// <summary>Nothing stays of somebody who was removed.</summary>
    public void Forget(string person)
    {
        lock (_gate)
            if (_letters.RemoveAll(l => l.From == person || l.To == person) > 0) Store.WriteWhole(_file, JsonSerializer.SerializeToUtf8Bytes(_letters));
    }
}
