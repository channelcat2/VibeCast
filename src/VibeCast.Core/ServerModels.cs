using System.Security.Cryptography;
using System.Text;

namespace VibeCast.Core;

/// <summary>What a VibeCast server says to anybody who asks. "Claimed" is false until the first VibeCast has connected, which needs no code.</summary>
public sealed record ServerHello(string Name, int Api, string Id, string Title, bool Claimed)
{
    /// <summary>It is reached from anywhere, and lets people in with a <see cref="ServerInvite"/>.</summary>
    public bool Open { get; init; }
}

/// <summary>Asks to be let in. The code itself is never sent, see <see cref="ServerCode"/>.</summary>
public sealed record JoinAsk(string Device, string? Nonce, string? Proof);
public sealed record JoinAnswer(string Token, string? Proof);
public sealed record Invite(string Code, int Seconds);
public sealed record Refusal(string Error);

/// <summary>Somebody on the server. The face is one of a fixed set that every VibeCast draws itself, and the colour a number of the same kind.</summary>
public sealed record Person(string Id, string Name, string Face, int Colour)
{
    public bool Owner { get; init; }
    public bool Online { get; init; }
    /// <summary>Such as "Watching YouTube". Null when they keep it to themselves, or do nothing.</summary>
    public string? Doing { get; init; }
}

/// <summary>What somebody wants to be called and look like.</summary>
public sealed record Profile(string Name, string Face, int Colour);

/// <summary>A VibeCast that is connected: which person uses it, and everybody there is.</summary>
public sealed record ServerState(string Title, string Device, string? Me, List<Person> People)
{
    /// <summary>Where the server is reached from other houses, or null when it isn't.</summary>
    public string? Outside { get; init; }
    /// <summary>The party of this person, and those they are invited to.</summary>
    public Party? Party { get; init; }
    public List<PartyCall>? Calls { get; init; }
    /// <summary>The server's clock when it said this, in milliseconds. 0 from one that knows no parties.</summary>
    public long Clock { get; init; }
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
