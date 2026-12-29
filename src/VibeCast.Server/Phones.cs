using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>A phone that scanned the code of a party. Only the hash of its token is kept, and it goes with the party.</summary>
internal sealed record Phone(string Id, string Token, string? Of, string Name, string Avatar, int Colour)
{
    /// <summary>When a guest joined. What was written before that is not for them. 0 for the phone of a member, who sees everything.</summary>
    public long Since { get; init; }
    /// <summary>What waits to be sent to it, while its page is open.</summary>
    [JsonIgnore] public Channel<object>? Line { get; set; }
    /// <summary>What it may send, find and do.</summary>
    [JsonIgnore] public Patience Reactions { get; } = new(6, 350);
    [JsonIgnore] public Patience Pokes { get; } = new(Poke.Most, Poke.EveryMs);
    [JsonIgnore] public Patience Throws { get; } = new(Poke.MostThrown, Poke.ThrownMs);
    [JsonIgnore] public Patience Lasers { get; } = new(12, Laser.MoveMs - 10);
    /// <summary>Its laser pointer shines for the others, so they have to hear when it goes out.</summary>
    [JsonIgnore] public bool Shines { get; set; }
    [JsonIgnore] public Patience Finds { get; } = new(6, 1500);
    [JsonIgnore] public Patience Does { get; } = new(20, 300);
    [JsonIgnore] public Patience Says { get; } = new(5, 1500);

    /// <summary>One that takes nothing for long is cut off, and its page connects again.</summary>
    public void Say(object what) { if (Line is { } l && !l.Writer.TryWrite(what)) l.Writer.TryComplete(); }
    public void Go(string why) { Say(new { kind = "bye", why }); Line?.Writer.TryComplete(); }
}

/// <summary>The phones of a party: the codes they come with, and what they may do.</summary>
internal sealed partial class Parties
{
    private const int MostPhones = 30, MostOwn = 4;
    private const long MostAt = 24 * 3600_000;
    /// <summary>The toy gun is one of them here, right after those that are used most.</summary>
    private static readonly object[] Reactions = [.. EmojiGroup.All.SelectMany(g => g.Emojis).Prepend(Reaction.Gun).Select(e => new { Text = e, Name = EmojiGroup.NameOf(e), Art = Art(e) })];
    /// <summary>For a page that was opened before the server was updated.</summary>
    private static readonly string[] Plain = [.. EmojiGroup.All.SelectMany(g => g.Emojis).Prepend(Reaction.Gun)];
    /// <summary>What can be done to somebody.</summary>
    private static readonly object[] Touches = [.. Pokes.All.Select(k => new { Text = k.Id, k.Name, Art = PhonePage.Has($"emoji/{k.Id}.webp") ? k.Id : Art(k.Emoji) })];
    /// <summary>The name of its picture.</summary>
    private static string Art(string emoji) => char.ConvertToUtf32(emoji, 0).ToString("x");
    private const string Ended = "The party has ended.";
    /// <summary>The code for somebody's own phone does all that they may do, so it is good once and not for long.</summary>
    private static readonly TimeSpan OwnLasts = TimeSpan.FromMinutes(10);
    private readonly Dictionary<string, (string Code, string Room, DateTime Until)> _own = [];

    /// <summary>What a phone may ask for. All else, such as inviting people or giving the party away, needs a VibeCast.</summary>
    private static readonly HashSet<string> OnPhones = [PartyDo.Add, PartyDo.Drop, PartyDo.First, PartyDo.Move, PartyDo.Play, PartyDo.Next, PartyDo.Sync, PartyDo.Open, PartyDo.Adds, PartyDo.Switches,
        PartyDo.Vote, PartyDo.Poll, PartyDo.PollVote, PartyDo.PollEnd, PartyDo.PollRight, PartyDo.PollDrop];

    private static string NewCode() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>The code to show, and whether a party began with it. Null when they may not.</summary>
    public (string Code, bool New)? Code(string me, bool guest, bool mayHost, bool mayGuests)
    {
        lock (_gate)
        {
            var room = Of(me);
            if (guest ? !mayGuests || !mayHost && room is null : !mayHost && room is null) return null;
            var begins = room is null;
            if (room is null) _rooms.Add(room = new(me));
            if (guest) return (room.GuestCode ??= NewCode(), begins);
            // The picture is up for longer than a code is good for, so it is asked for again before that.
            if (!_own.TryGetValue(me, out var old) || old.Room != room.Id || old.Until - DateTime.UtcNow < OwnLasts / 2) _own[me] = old = (NewCode(), room.Id, DateTime.UtcNow + OwnLasts);
            return (old.Code, begins);
        }
    }

    /// <summary>Where a code leads: whose phone it makes, or null for a guest's, and who the host is. Null when it leads nowhere.</summary>
    public (string? Of, string Host)? Lead(string code)
    {
        lock (_gate) return Find(code) is var (room, of) ? (of, room.Host) : null;
    }

    /// <summary>This phone is what it would become with that code.</summary>
    public bool Already(Phone phone, string code) { lock (_gate) return Find(code) is var (room, of) && of == phone.Of && room.Phones.Contains(phone); }

    private (Room Room, string? Of)? Find(string code)
    {
        foreach (var (who, o) in _own)
            if (ServerCode.Same(o.Code, code)) return o.Until > DateTime.UtcNow && _rooms.Find(r => r.Id == o.Room && r.Members.Contains(who)) is { } room ? (room, who) : null;
        return _rooms.Find(r => ServerCode.Same(r.GuestCode, code)) is { } party ? (party, null) : null;
    }

    /// <summary>Lets a phone in, and gives its token.</summary>
    /// <param name="who">What a guest wants to be called.</param>
    public (string? Token, string? Why) Enter(string code, Profile? who, Func<string, Store.PersonRow?> known)
    {
        lock (_gate)
        {
            if (Find(code) is not var (room, of)) return (null, "This code is no longer valid. Scan the one on the screen.");
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            if (of is not null)
            {
                if (known(of) is not { } me) return (null, Ended);
                _own.Remove(of);
                if (room.Phones.Where(p => p.Of == of).ToList() is { Count: >= MostOwn } all) HangUp(room, p => p == all[0], "Too many phones were connected.");
                room.Phones.Add(new(Store.NewId(), Hash(token), of, me.Name, "", me.Colour));
                return (token, null);
            }
            if (who is null) return (null, "Enter your name.");
            // Somebody who comes again and again would get past the limits of a phone, and push out those who are asleep.
            if (!room.Comers.Take(Environment.TickCount64)) return (null, "Too many phones are joining right now. Try again in a minute.");
            // Those who are away make room, for nobody says goodbye with a phone.
            if (room.Phones.Count(p => p.Of is null) >= MostPhones && room.Phones.Find(p => p.Of is null && p.Line is null) is { } away) room.Phones.Remove(away);
            if (room.Phones.Count(p => p.Of is null) >= MostPhones) return (null, "Too many phones are connected.");
            // Two with one name could pass for each other.
            var names = room.Members.Select(m => known(m)?.Name).Concat(room.Phones.Where(p => p.Of is null).Select(p => p.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var name = who.Name;
            for (var n = 2; names.Contains(name); n++) name = $"{who.Name[..Math.Min(who.Name.Length, ServerText.NameLength - 3)].TrimEnd()} {n}";
            room.Phones.Add(new(Store.NewId(), Hash(token), null, name, who.Avatar ?? who.Face, who.Colour) { Since = Clock });
            return (token, null);
        }
    }

    public Phone? PhoneOf(string token)
    {
        var h = Hash(token);
        lock (_gate) return _rooms.SelectMany(r => r.Phones).FirstOrDefault(p => ServerCode.Same(p.Token, h));
    }

    private static void HangUp(Room room, Predicate<Phone> which, string why)
    {
        foreach (var p in room.Phones.Where(p => which(p)).ToList()) { room.Phones.Remove(p); if (p.Of is null) room.Votes.RemoveAll(v => v.Person == p.Id); p.Go(why); }
    }

    /// <summary>Whoever has the phone is done.</summary>
    public void Leave(Phone phone) { lock (_gate) if (_rooms.Find(r => r.Phones.Contains(phone)) is { } room) HangUp(room, p => p == phone, "You left the party."); }

    /// <summary>The page of a phone is open from now on.</summary>
    public Channel<object> Listen(Phone phone)
    {
        var line = Channel.CreateBounded<object>(128);
        lock (_gate) { phone.Line?.Writer.TryComplete(); phone.Line = line; }
        return line;
    }
    /// <summary>False when it has another connection by now.</summary>
    public bool Unlisten(Phone phone, Channel<object> line) { lock (_gate) { if (phone.Line != line) return false; phone.Line = null; return true; } }

    /// <summary>Who does something when this phone does it.</summary>
    public static string Self(Phone phone) => phone.Of ?? phone.Id;

    /// <summary>The same as <see cref="Do"/>, with less that may be asked for.</summary>
    public (int Status, string Why)? DoOn(Phone phone, PartyAsk ask)
    {
        if (!OnPhones.Contains(ask.Do)) return (400, "That can't be done from a phone.");
        if (ask.Item is { } item)
        {
            // Only videos of YouTube. The others load the picture, so it is never one of somebody's choice.
            if (item.App != "youtube" || item.Key is null || PartyPlaces.Address(item.App, item.Key) is null) return (400, "Only YouTube videos can be added from a phone.");
            ask = ask with { Item = item with { Picture = PhoneFind.Picture(item.Key) } };
        }
        // A VibeCast says with this that its film is over, and nobody has to be allowed that. A phone plays nothing, so for it this is always a skip.
        if (ask.Do == PartyDo.Next) ask = ask with { On = false };
        ask = ask with { At = Math.Clamp(ask.At, ask.Do is PartyDo.Vote or PartyDo.PollVote or PartyDo.PollRight ? -1 : 0, MostAt) };
        return Do(Self(phone), ask, _ => false, false);
    }

    /// <summary>Whether somebody wants nothing from another one, as <see cref="Store.Blocks"/> says it.</summary>
    public Func<string, string, bool> Blocks { private get; set; } = (_, _) => false;
    /// <summary>Something for all phones in the party of this person, except those of people who want nothing from them.</summary>
    public void ToPhones(string person, object what) { lock (_gate) foreach (var p in Of(person)?.Phones ?? []) if (p.Of is not { } of || !Blocks(of, person)) p.Say(what); }

    public void TellPhones(List<Store.PersonRow> people, Func<string, bool> online)
    {
        lock (_gate) foreach (var r in _rooms) if (r.Phones.Count > 0) foreach (var p in r.Phones) if (p.Line is not null) p.Say(View(r, p, people, online));
    }
    public object? View(Phone phone, List<Store.PersonRow> people, Func<string, bool> online) { lock (_gate) return _rooms.Find(r => r.Phones.Contains(phone)) is { } r ? View(r, phone, people, online) : null; }

    /// <summary>All that the page of a phone shows. Nothing in it is about anybody or anything outside the party.</summary>
    private static object View(Room room, Phone phone, List<Store.PersonRow> people, Func<string, bool> online)
    {
        var (party, me) = (room.Show(), Self(phone));
        var all = party.Members.Select(m => (Id: m, Row: people.Find(p => p.Id == m))).Where(m => m.Row is not null)
            .Select(m => new { m.Id, m.Row!.Name, Avatar = Drawn(m.Row.Avatar, m.Row.Face), m.Row.Colour, Online = online(m.Id), Phone = false })
            .Concat(room.Phones.Where(p => p.Of is null && (p.Line is not null || p == phone)).Select(p => new { p.Id, p.Name, Avatar = Drawn(p.Avatar, ""), p.Colour, Online = true, Phone = true })).ToList();
        // Somebody who has gone is still named under what they added.
        var names = all.ToDictionary(p => p.Id, p => p.Name);
        foreach (var p in room.Phones) if (p.Of is null) names.TryAdd(p.Id, p.Name);
        string? Named(string? id) => id is null ? null : id == me ? "You" : names.GetValueOrDefault(id) ?? people.Find(p => p.Id == id)?.Name ?? "Someone";
        object Item(PartyItem i) => new { i.Id, i.App, i.Key, i.Title, i.Picture, By = Named(i.By), Mine = i.By == me, Up = party.Thumbs(i.Id, true).Select(Named), Down = party.Thumbs(i.Id, false).Select(Named), Thumb = party.ThumbOf(i.Id, me) };
        return new
        {
            kind = "state", clock = Clock, me, guest = phone.Of is null, muted = party.Muted!, party.Host, people = all, reactions = Plain, emojis = Reactions, touches = Touches,
            may = new { pause = party.MayPause(me) && party.Now?.Item.App is not (null or PartyItem.Game), add = party.MayAdd(me), put = party.MaySwitch(me), sort = party.Host == me, rules = party.Host == me },
            rules = new { party.Open, Adds = party.Adds == true, Switches = party.Switches == true },
            now = party.Now is { } n ? new { item = Item(n.Item), n.Paused, n.At, n.Since, by = Named(n.By) } : null,
            queue = party.Queue.Select(Item),
            polls = room.Polls.Select(p => new { p.Id, By = Named(p.By), p.Question, p.Options, Votes = p.Votes.Select(v => new { Name = Named(v.Person), v.Option }), Mine = p.VoteOf(me), p.Ended, p.Right, May = p.By == me || party.Host == me }),
        };
    }

    /// <summary>The character without what it wears, for the page has one picture of each.</summary>
    private static string Drawn(string? avatar, string face) => (avatar is { Length: > 0 } ? avatar : face).Split(':')[0];
}
