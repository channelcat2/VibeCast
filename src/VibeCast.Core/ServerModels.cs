using System.Security.Cryptography;
using System.Text;

namespace VibeCast.Core;

/// <summary>What a VibeCast server says to anybody who asks. "Claimed" is only false from servers up to 0.1.188 that nobody has connected to, which let in the first without a code.</summary>
public sealed record ServerHello(string Name, int Api, string Id, string Title, bool Claimed)
{
    /// <summary>It is reached from anywhere, and lets people in with a <see cref="ServerInvite"/>.</summary>
    public bool Open { get; init; }
    /// <summary>Nobody owns it yet. Whoever enters its setup code does.</summary>
    public bool Setup { get; init; }
    /// <summary>The server's clock, in milliseconds. It tells how long the way there alone takes, as against the way back. 0 from older servers.</summary>
    public long Now { get; init; }
}

/// <summary>Asks to be let in. The code itself is never sent, see <see cref="ServerCode"/>.</summary>
public sealed record JoinAsk(string Device, string? Nonce, string? Proof);
public sealed record JoinAnswer(string Token, string? Proof);
/// <summary>Asks for an invitation: for somebody new with a level, or for another VibeCast of whoever asks.</summary>
public sealed record InviteAsk(Level Level, bool Mine = false)
{
    /// <summary>The groups that whoever comes with it is in from the start. Only admins may choose them.</summary>
    public List<string>? Groups { get; init; }
}
public sealed record Invite(string Code, int Seconds)
{
    public string? Id { get; init; }
    public Level Level { get; init; }
    /// <summary>Who made it. Null when it was made on the server itself.</summary>
    public string? By { get; init; }
    /// <summary>Whoever comes with it is this person.</summary>
    public string? For { get; init; }
    public List<string>? Groups { get; init; }
}
public sealed record Refusal(string Error);

/// <summary>What somebody may do on the server. Each may do all that the ones before it do.</summary>
public enum Level { None, Guest, Member, Admin, Owner }

public static class Levels
{
    /// <summary>Those that can be given to somebody. There is one owner, and that stays so.</summary>
    public static readonly Level[] Given = [Level.Guest, Level.Member, Level.Admin];

    public static string About(Level l) => l switch
    {
        Level.Guest => "Can play the server's games with their own saves, send messages, and join parties when invited.",
        Level.Member => "Can also start parties and use shared saves.",
        Level.Admin => "Can also invite people, manage members and guests, and change the server's settings.",
        Level.Owner => "Has full control, and is the only one who can appoint admins.",
        _ => "",
    };

    /// <summary>The highest one that somebody may give to others. Never more than they have.</summary>
    public static Level Most(Level mine) => mine switch { Level.Owner => Level.Admin, Level.Admin or Level.Member => Level.Member, _ => Level.None };
    /// <summary>Admins manage those below them, so not each other.</summary>
    public static bool Over(Level mine, Level theirs) => mine >= Level.Admin && mine > theirs;
}

/// <summary>What the server lets somebody do, by their level and its settings.</summary>
public sealed record Rights(bool Invite, bool AddGames, bool ShareSaves, bool Host, bool Manage, bool AddPerson)
{
    /// <summary>Every permission they have, see <see cref="Permissions"/>. Null from an older server, which knows none of them.</summary>
    public List<string>? All { get; init; }
    /// <summary>The permissions of plugins that the server knows, so that one it has never heard of is not taken for one that somebody lacks.</summary>
    public List<string>? Known { get; init; }
    public bool Has(string permission) => All?.Contains(permission) ?? true;
}

/// <summary>What admins choose for the server.</summary>
public sealed record ServerOptions(string Title, bool MembersInvite, bool MembersAddGames);
/// <summary>A VibeCast that was let in, and the people who use it.</summary>
public sealed record ServerDevice(string Id, string Name, List<string> People, bool Online);
/// <summary>What only admins see.</summary>
public sealed record ServerAdmin(ServerOptions Options, List<ServerDevice> Devices, string Version, int Games, long GamesSize)
{
    /// <summary>The server is open to the internet and can get a name for phones. Older ones can't.</summary>
    public bool MayWebName { get; init; }
    public WebNameState? WebName { get; init; }
    /// <summary>Whether it answers other houses. Null from an older server, which only says so when it is started.</summary>
    public bool? Remote { get; init; }
    /// <summary>Null from a server that knows no groups yet.</summary>
    public List<ServerGroup>? Groups { get; init; }
    public List<ServerPermission>? Permissions { get; init; }
    /// <summary>Whether parties may have guests with a phone at all.</summary>
    public bool PartyGuests { get; init; }
    public bool LoginRequired { get; init; }
    /// <summary>The services that can be offered, and those of them that an admin turned off.</summary>
    public List<string>? Logins { get; init; }
    public List<string>? LoginsOff { get; init; }
}
public sealed record RemoteAsk(bool On);
/// <summary>Whether other houses reach the server, as far as it can tell.</summary>
/// <param name="Address">Where they would find it, or null when it doesn't know its address on the internet.</param>
/// <param name="Home">Its address at home, where the router has to send them. Null when that isn't known.</param>
public sealed record ServerReach(string Is, string? Address, string? Home, int Port)
{
    public const string Yes = "yes", No = "no", Offline = "offline", Unknown = "unknown";
    /// <summary>What to tell people.</summary>
    public string Text => Is switch
    {
        Yes => $"The server can be reached from the internet at {Address}. Invite people to connect from other houses.",
        No => $"The server can't be reached from the internet yet. In your router's settings, forward TCP port {Port} to {Home ?? "the computer the server runs on"}, then check again.\n\nIf it still can't be reached, a firewall may block the port, or your internet provider shares one address between several homes. Ask them for a public IPv4 address.",
        Offline => "The server couldn't find its address on the internet. Check its internet connection, then try again.",
        _ => $"Couldn't check the connection right now. Other houses can connect if your router forwards TCP port {Port} to {Home ?? "the computer the server runs on"}.",
    };
}
/// <summary>How it goes with the name by which phones reach the server without a warning.</summary>
public sealed record WebNameState(string Name, string Is, string? Why)
{
    public const string Working = "working", Ready = "ready", Failed = "failed";
}
/// <summary>The name and the token from duckdns.org. The token is a secret, so nothing may write it down or show it.</summary>
public sealed record WebNameAsk(string Name, string Token)
{
    public override string ToString() => $"WebNameAsk {Name}";
}
public sealed record LevelAsk(Level Level);

/// <summary>Somebody on the server. The face is one of a fixed set that every VibeCast draws itself, and the colour a number of the same kind.</summary>
public sealed record Person(string Id, string Name, string Face, int Colour)
{
    /// <summary>The character they chose, such as "fox" or "fox:hat". Null when they never did, or from an older server.</summary>
    public string? Avatar { get; init; }
    public bool Owner { get; init; }
    /// <summary>None from a server that knows no levels yet.</summary>
    public Level Level { get; init; }
    public bool Online { get; init; }
    /// <summary>The groups they are in beside the one of their role, and the services they signed in with. Only for admins.</summary>
    public List<string>? Groups { get; init; }
    public List<string>? Logins { get; init; }
    /// <summary>Such as "Watching YouTube". Null when they keep it to themselves, or do nothing.</summary>
    public string? Doing { get; init; }
    // All of this is as whoever asked may see it.
    public bool Busy { get; init; }
    public Bond Bond { get; init; }
    /// <summary>They take no messages and recommendations, or no invitations, from whoever asked.</summary>
    public bool NoMessages { get; init; }
    public bool NoInvites { get; init; }
    public Entry Entry { get; init; }
}

/// <summary>What somebody wants to be called and look like.</summary>
public sealed record Profile(string Name, string Face, int Colour)
{
    /// <summary>See <see cref="Person.Avatar"/>. Null leaves it as it is, for older versions don't know it.</summary>
    public string? Avatar { get; init; }
    public const int MostAvatar = 40;
    public static bool Fits(string? avatar) => avatar is null || avatar.Length is > 0 and <= MostAvatar && avatar.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '.' or ':');
}

/// <summary>A VibeCast that is connected: which person uses it, and everybody there is.</summary>
public sealed record ServerState(string Title, string Device, string? Me, List<Person> People)
{
    /// <summary>Where the server is reached from other houses, or null when it isn't.</summary>
    public string? Outside { get; init; }
    /// <summary>What this person may do. Null from a server that knows no levels yet, where everybody may do everything but remove people.</summary>
    public Rights? May { get; init; }
    /// <summary>The people who use this VibeCast, the only ones it can change to. Null from an older server.</summary>
    public List<string>? Mine { get; init; }
    /// <summary>Why this person can't do anything here right now. Null when they can.</summary>
    public string? Closed { get; init; }
    /// <summary>Null from an older server.</summary>
    public ServerLogin? Login { get; init; }
    /// <summary>The party of this person, and those they are invited to.</summary>
    public Party? Party { get; init; }
    public List<PartyCall>? Calls { get; init; }
    /// <summary>What this person decided about others. Null from an older server, which knows no friends.</summary>
    public SocialPrefs? Social { get; init; }
    /// <summary>How many recommendations wait for this person.</summary>
    public int Recommended { get; init; }
    /// <summary>The server keeps what everybody in a party needs. An older one can't.</summary>
    public bool Prepares { get; init; }
    /// <summary>What the owner shares with this person. Null from an older server, which says nothing about it.</summary>
    public ConnectState? Connect { get; init; }
    /// <summary>The server's clock when it said this, in milliseconds. 0 from one that knows no parties.</summary>
    public long Clock { get; init; }
    /// <summary>
    /// An answer and what the server pushes come on two ways, so an old one can arrive after a newer one. It would bring back the film that was on before.
    /// </summary>
    public static bool IsOld(long clock, long known) => clock > 0 && clock < known && known - clock < 10_000; // More is a clock that was set back.
}
public sealed record UseAsk(string? Person);

/// <summary>One message of the open connection, in either direction. What is filled in depends on the kind.</summary>
public sealed record Live(string Kind)
{
    public ServerState? State { get; init; }
    public string? Text { get; init; }
    /// <summary>For kinds that only a part of VibeCast or a plugin knows.</summary>
    public System.Text.Json.JsonElement? Data { get; init; }
}

/// <summary>
/// The six digits that let another VibeCast in. They are turned into a proof that only counts for one certificate, so that somebody in between
/// who shows a certificate of their own can't pass it on, and trying out all codes takes far longer than one is good for.
/// </summary>
public static class ServerCode
{
    public const int Length = 6, Seconds = 300;

    public static byte[] Key(string code, string pin, string nonce) =>
        Rfc2898DeriveBytes.Pbkdf2(code, SHA256.HashData(Encoding.UTF8.GetBytes($"{pin}|{nonce}")), 200_000, HashAlgorithmName.SHA256, 32);

    public static string Proof(byte[] key, bool server) => Convert.ToHexString(HMACSHA256.HashData(key, server ? "server"u8 : "client"u8));

    public static bool Same(string? a, string? b) => a is not null && b is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}

/// <summary>What names may look like, the same on both sides.</summary>
public static class ServerText
{
    public const int NameLength = 20;

    /// <summary>One line without anything that can't be seen, or null when nothing is left.</summary>
    public static string? Clean(string? text, int length)
    {
        if (text is null) return null;
        var b = new StringBuilder();
        foreach (var r in text.EnumerateRunes())
        {
            var hidden = Rune.IsControl(r) || Rune.GetUnicodeCategory(r) is System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator;
            if (hidden || Rune.IsWhiteSpace(r)) { if (b.Length > 0 && b[^1] != ' ') b.Append(' '); }
            else b.Append(r.ToString());
            if (b.Length >= length) break;
        }
        var s = b.ToString().Trim();
        return s.Length == 0 ? null : s;
    }
}
