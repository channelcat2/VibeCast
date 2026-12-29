namespace VibeCast.Core;

/// <summary>Something to watch together. Each VibeCast opens it in its own app, with the sign-in of whoever is there.</summary>
/// <param name="App">Such as "youtube" or "plex".</param>
/// <param name="Key">What that app finds it by: the address of a page, or the id that Plex has for a film everywhere.</param>
/// <param name="By">The id of the person who added it.</param>
public sealed record PartyItem(string Id, string App, string Key, string Title, string? Picture, string By)
{
    /// <summary>
    /// The app of a game that By runs, for the others to look on and play along. Its key is any that was not used before. In the queue it is a game
    /// that By would like the host to open, by the key that the app has for it.
    /// </summary>
    public const string Game = "retro";
    /// <summary>The app of an app itself, which everybody is brought into. Its key is the app's own id.</summary>
    public const string Place = "app";
}

/// <summary>What is on now. At the time Since of the server's clock it was At milliseconds in, and it has run on from there unless it is paused.</summary>
public sealed record PartyPlay(PartyItem Item, bool Paused, long At, long Since)
{
    /// <summary>Where it is at a time of the server's clock.</summary>
    public long Where(long now) => Paused ? At : At + Math.Max(0, now - Since);
    /// <summary>Who put it on, or last paused it, went on or moved in it. Null when it came on by itself, and from an older server.</summary>
    public string? By { get; init; }
    /// <summary>Those whose film loads and for whom it stands still, with spaces between them. Null when it runs, or when somebody paused it.</summary>
    public string? For { get; init; }
}

/// <summary>People who watch together. The host decides what is on, and what the others may do: at first they only add to the queue.</summary>
/// <param name="Open">Everybody may pause and move in the film, not only the host.</param>
public sealed record Party(string Id, string Host, List<string> Members, List<string> Invited, List<PartyItem> Queue, PartyPlay? Now, bool Open)
{
    /// <summary>Another one each time the host shows other games, which everybody in the party can read then. Null while there are none.</summary>
    public string? Shelf { get; init; }
    /// <summary>How it goes for those in it, as far as they have said. Null from a server that doesn't pass that on.</summary>
    public List<PartyHere>? Here { get; init; }
    /// <summary>Everybody else sees what the host browses, and can't browse on their own.</summary>
    public bool Locked { get; init; }
    /// <summary>Everybody does what they want, and only the queue is shared. What it plays is offered to each of them.</summary>
    public bool Apart { get; init; }
    /// <summary>One of <see cref="PartyMode"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string Mode => Locked ? PartyMode.Lock : Apart ? PartyMode.Apart : PartyMode.Shared;
    /// <summary>The app that was opened for everybody, until something is on.</summary>
    public PartyItem? App { get; init; }
    /// <summary>The server knows the modes. While it is locked, it passes the host's screen on to the others. An older one can't.</summary>
    public bool Screens { get; init; }
    /// <summary>The server lets the party wait for those whose film loads, see <see cref="PartyHold"/>. An older one can't.</summary>
    public bool Holds { get; init; }
    /// <summary>For whom it doesn't wait any more.</summary>
    public List<string>? Late { get; init; }
    /// <summary>Those who chose to see what the host browses. Null from a server that can't do that.</summary>
    public List<string>? Follows { get; init; }
    /// <summary>What those in it look at, as far as they have said.</summary>
    public List<Browsing>? Looks { get; init; }
    /// <summary>Who is which player, in every game of the party. The first player comes first, and those who only watch are last. Null from a server that doesn't keep that.</summary>
    public List<PartySeat>? Players { get; init; }
    /// <summary>Which player somebody is, from 0. Below 0 when they only watch, and null when that is not known.</summary>
    public int? PlayerOf(string person, int index = 0) => Players?.Find(s => s.Person == person && s.Index == index)?.Player;

    /// <summary>
    /// The people in the order of the players, and those who only watch last. Where only so many can be shown, this one and whoever has to be
    /// seen now are among those. Without a known order, this one is first.
    /// </summary>
    public List<string> Shown(string? me, string? seen, int most)
    {
        var first = Members.OrderBy(m => m == me ? 0 : 1).ThenBy(m => m == seen && Members.Count > most ? 0 : 1).ToList();
        if (Players is null) return first;
        var all = Members.OrderBy(m => PlayerOf(m) is >= 0 and var n ? n : int.MaxValue).ToList();
        if (all.Count <= most) return all;
        var must = first.Where(m => m == me || m == seen).ToList();
        var shown = must.Concat(all.Except(must)).Take(most).ToHashSet();
        return [.. all.OrderBy(m => shown.Contains(m) ? 0 : 1)];
    }
    /// <summary>What comes on by itself when something is over. A game runs at the host, whose VibeCast starts it.</summary>
    public PartyItem? Next() => Queue.FirstOrDefault();
    /// <summary>Everybody may add to the queue. Null from an older server, where they always may.</summary>
    public bool? Adds { get; init; }
    /// <summary>Everybody may put on another film. Null from an older server, where only the host does.</summary>
    public bool? Switches { get; init; }
    public bool MayPause(string person) => person == Host || Open;
    public bool MayAdd(string person) => person == Host || Adds != false;
    /// <summary>A game is never ended by anybody but the host, for it may not be saved.</summary>
    public bool MaySwitch(string person) => person == Host || Switches == true && Now?.Item.App != PartyItem.Game;
    /// <summary>The same for this one. Games run at the host, so nobody else starts one.</summary>
    public bool MayPut(string person, PartyItem item) => person == Host || MaySwitch(person) && item.App != PartyItem.Game;
    /// <summary>The server can move something to any place of the queue. An older one can't.</summary>
    public bool Sorts { get; init; }
    /// <summary>The server passes on the video store of the host. An older one can't.</summary>
    public bool Shops { get; init; }
    /// <summary>The phones that are connected to it. Null from a server that knows none.</summary>
    public List<PartyPhone>? Phones { get; init; }
    /// <summary>Those whom the host has muted for everyone: nothing they write, feel or fire gets to the others. Null from a server that can't do that.</summary>
    public List<string>? Muted { get; init; }
    /// <summary>What everybody should have, as the host chose it. Null from a server that doesn't keep that.</summary>
    public List<PartyNeed>? Needs { get; init; }
    /// <summary>What they have of it, as far as they have said.</summary>
    public List<PartyKit>? Kits { get; init; }
    /// <summary>Whom the host has just invited to their Plex server. Their VibeCast looks for the invitation then.</summary>
    public List<string>? Shared { get; init; }
    /// <summary>What was asked in it, the oldest first. Null from a server without polls.</summary>
    public List<Poll>? Polls { get; init; }
    /// <summary>The thumbs up and down for the queue. Null from a server without them.</summary>
    public List<QueueVote>? Votes { get; init; }
    public IEnumerable<string> Thumbs(string item, bool up) => Votes?.Where(v => v.Item == item && v.Up == up).Select(v => v.Person) ?? [];
    public bool? ThumbOf(string item, string person) => Votes?.Find(v => v.Item == item && v.Person == person)?.Up;
}

/// <summary>Which player somebody in a party is.</summary>
/// <param name="Index">Above 0 for another controller at the same PC.</param>
/// <param name="Player">From 0, or -1 for somebody who only watches.</param>
public sealed record PartySeat(string Person, int Index, int Player)
{
    /// <summary>What <see cref="PartyDo.Seat"/> calls it.</summary>
    public static string Id(string person, int index) => index == 0 ? person : $"{person}/{index}";
}

/// <summary>An invitation to a party, and who sent it.</summary>
public sealed record PartyCall(string Party, string From);

/// <summary>What somebody wants to do with their party. What is filled in depends on the first.</summary>
/// <param name="Do">One of <see cref="PartyDo"/>.</param>
/// <param name="Id">A person, a party or an item of the queue.</param>
public sealed record PartyAsk(string Do, string? Id = null, PartyItem? Item = null, long At = 0, bool On = false)
{
    /// <summary>For <see cref="PartyDo.Needs"/>.</summary>
    public List<PartyNeed>? Needs { get; init; }
    /// <summary>For <see cref="PartyDo.Has"/>.</summary>
    public List<PartyHas>? Has { get; init; }
    /// <summary>The question of a poll, and its answers.</summary>
    public string? Text { get; init; }
    public List<string>? Options { get; init; }
}

/// <summary>How much of what the host does is for everybody.</summary>
public static class PartyMode
{
    public const string Apart = "apart", Shared = "shared", Lock = "lock";
}

public static class PartyDo
{
    public const string Invite = "invite", Join = "join",
        /// <summary>Into the party of the person that Id names, where its host lets them. With Wish the host is only asked.</summary>
        Enter = "enter", Wish = "wish",
        Decline = "decline", Leave = "leave", End = "end", Remove = "remove", Host = "host", Open = "open",
        /// <summary>The host lets everybody add to the queue, or not.</summary>
        Adds = "adds",
        /// <summary>The host lets everybody change what is on, or not.</summary>
        Switches = "switches",
        Add = "add", Drop = "drop", First = "first",
        /// <summary>The host moves something in the queue to the place At, from 0.</summary>
        Move = "move",
        Play = "play", Sync = "sync", Next = "next", Stop = "stop",
        Lock = "lock", Follow = "follow",
        /// <summary>The host chooses the <see cref="PartyMode"/> that Id names.</summary>
        Mode = "mode",
        /// <summary>The host gives somebody another place in the order of the players, or lets them only watch with At -1.</summary>
        Seat = "seat",
        /// <summary>The host tells of a controller at somebody's PC, other than their first: with On it is there and gets a place, else it is off.</summary>
        Pad = "pad",
        /// <summary>A phone goes, by its id: one's own, or any that the host chooses.</summary>
        HangUp = "hangup",
        /// <summary>The host takes back the code for guests' phones. Those who came with it go too.</summary>
        NoGuests = "noguests",
        /// <summary>The host mutes somebody for everyone, or no longer.</summary>
        Mute = "mute",
        /// <summary>The host says what everybody should have.</summary>
        Needs = "needs",
        /// <summary>Somebody's VibeCast says what is there of it.</summary>
        Has = "has",
        /// <summary>The host has invited somebody to their Plex server.</summary>
        Shared = "shared",
        /// <summary>A thumb up for something in the queue with At 1, down with -1, and none with 0.</summary>
        Vote = "vote",
        /// <summary>Asks everybody something.</summary>
        Poll = "poll",
        /// <summary>Answers a poll with the option At, or takes one's answer back with -1.</summary>
        PollVote = "pollvote",
        /// <summary>Whoever asked, or the host, ends a poll.</summary>
        PollEnd = "pollend",
        /// <summary>The same two say that the option At was right, which ends it too. With -1 it is open again which one was.</summary>
        PollRight = "pollright",
        /// <summary>The same two take a poll away.</summary>
        PollDrop = "polldrop";
}

/// <summary>A phone in a party, which has the page of the server open. It belongs to a member and does what they may do, or it is a guest with a name of their own.</summary>
/// <param name="Id">For a guest also what they are called wherever somebody of the party is meant.</param>
/// <param name="Of">The member whose phone it is, or null for a guest.</param>
public sealed record PartyPhone(string Id, string? Of, string Name, string Avatar, int Colour, bool Online);

/// <summary>Asks for the code that a phone scans.</summary>
/// <param name="Guest">For anybody, who then chooses a name. Otherwise it is for the phone of whoever asks, and only the first one gets in.</param>
public sealed record PhoneAsk(bool Guest);
/// <param name="Address">Where phones reach the server without a warning of their browser, such as https://name.example:30053. Null when it has no certificate for that.</param>
public sealed record PhonePass(string Code, string? Address)
{
    public const string Path = "/phone";
    /// <summary>What the picture of the code holds. The code comes after the #, which browsers send to nobody.</summary>
    /// <param name="server">Where this VibeCast reaches the server, for one that has no address of its own.</param>
    public string Link(string server) => $"{Address ?? "https://" + server}{Path}#{Code}";
}

/// <summary>Something somebody wrote. To is a person, or null for the party of who wrote it.</summary>
public sealed record Message(string Id, string From, string? To, string Text, long Time);
public sealed record MessageAsk(string? To, string Text);
