using System.Text.Json;

namespace VibeCast.Core;

/// <summary>Somebody does something to somebody else in the party, which their characters act out. It is kept nowhere.</summary>
/// <param name="From">Filled in by the server.</param>
/// <param name="What">One of <see cref="Pokes.All"/>. A newer VibeCast may say others.</param>
public sealed record Poke(string From, string To, string What)
{
    /// <summary>The kind of the message that carries it, in both directions. Whoever doesn't know it leaves it alone.</summary>
    public const string Kind = "poke";
    /// <summary>So many go out at once, and then one after so many milliseconds.</summary>
    public const int Most = 4, EveryMs = 1500;
    /// <summary>The same for what is thrown, so that there can be a popcorn fight.</summary>
    public const int MostThrown = 8, ThrownMs = 350;

    public static Poke? Read(JsonElement data)
    {
        try { return data.Deserialize<Poke>(ServerClient.Json) is { To.Length: > 0 and <= 60, What.Length: > 0 and <= 20 } p ? p with { From = p.From ?? "" } : null; }
        catch (JsonException) { return null; }
    }
}

/// <summary>One thing to do to somebody.</summary>
/// <param name="Name">As it stands in the menu.</param>
/// <param name="Emoji">Flies where there are no characters, and on phones.</param>
/// <param name="Did">What is said about it: "Ann slapped Ben."</param>
/// <param name="Seconds">How long it takes, with the way there and back.</param>
/// <param name="Hits">When it gets to the other one.</param>
/// <param name="How">How it gets there.</param>
public sealed record PokeKind(string Id, string Name, string Emoji, string Did, double Seconds, double Hits, PokeWay How)
{
    public bool Thrown => How == PokeWay.Thrown;
    /// <summary>What is heard when it arrives, one of <see cref="ToySounds.Acts"/>.</summary>
    public string Sound => Id is Pokes.Tomato or Pokes.Pie ? "splat" : Id;
}

public enum PokeWay
{
    /// <summary>Whoever does it goes over to them.</summary>
    Near,
    /// <summary>It flies there from where they are, but isn't one of the things to throw.</summary>
    Sent,
    /// <summary>One of the things to throw. It can be done again right away.</summary>
    Thrown,
}

public static class Pokes
{
    public const string Slap = "slap", Bonk = "bonk", Tickle = "tickle", HighFive = "highfive", Hug = "hug", Kiss = "kiss",
        Popcorn = "popcorn", Tomato = "tomato", Pie = "pie", Snowball = "snowball", Balloon = "balloon", Pillow = "pillow", Duck = "duck", Rose = "rose";

    /// <summary>In the order of the menus.</summary>
    public static IReadOnlyList<PokeKind> All { get; } =
    [
        new(Slap, "Slap", "\U0001F44B", "slapped", 2.4, 1.0, PokeWay.Near),
        new(Bonk, "Bonk with a toy hammer", "\U0001F528", "bonked", 2.6, 1.1, PokeWay.Near),
        new(Tickle, "Tickle", "\U0001F602", "tickled", 3.2, 0.8, PokeWay.Near),
        new(HighFive, "High five", "\U0001F64C", "high-fived", 2.2, 0.9, PokeWay.Near),
        new(Hug, "Hug", "\U0001F917", "hugged", 3.2, 0.9, PokeWay.Near),
        new(Kiss, "Blow a kiss", "\U0001F618", "blew a kiss to", 2.4, 1.2, PokeWay.Sent),
        Throw(Popcorn, "Popcorn", "\U0001F37F", "threw popcorn at"),
        Throw(Tomato, "Tomato", "\U0001F345", "threw a tomato at"),
        Throw(Pie, "Pie", "\U0001F967", "threw a pie at"),
        Throw(Snowball, "Snowball", "\u2744\uFE0F", "threw a snowball at"),
        Throw(Balloon, "Water balloon", "\U0001F4A6", "threw a water balloon at"),
        Throw(Pillow, "Pillow", "\U0001F6CF\uFE0F", "threw a pillow at"),
        Throw(Duck, "Rubber duck", "\U0001F986", "threw a rubber duck at"),
        Throw(Rose, "Rose", "\U0001F339", "threw a rose to"),
    ];

    private static PokeKind Throw(string id, string name, string emoji, string did) => new(id, name, emoji, did, 1.6, 0.75, PokeWay.Thrown);
    /// <summary>What it is to send this emoji to one person: those that can be thrown are.</summary>
    public static PokeKind? With(string emoji) => All.FirstOrDefault(p => p.Thrown && p.Emoji == emoji);
    public static PokeKind? Of(string id) => All.FirstOrDefault(p => p.Id == id);
}
