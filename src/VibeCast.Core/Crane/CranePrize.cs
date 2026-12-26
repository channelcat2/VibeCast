namespace VibeCast.Core;

/// <summary>The crane machines there are. The first three are claw machines as they stand everywhere, the others are those of Japanese arcades, where one pushes, hooks and tips.</summary>
public enum CraneKind { Classic, Capsules, Jumbo, Bridge, Rings, Tower, Takoyaki, Sweets }

/// <summary>How special a prize is. It decides the light around it, and how hard it is to get where a machine can make a difference.</summary>
public enum CraneRarity { Common, Uncommon, Rare, Epic, Legendary }

/// <summary>What a prize is in the machine. <see cref="Auto"/> takes what suits the machine and what is known: a box with the picture on it when there is one.</summary>
public enum CraneForm { Auto, Box, Plush, Capsule }

public enum CraneSize { Small, Medium, Large }

/// <summary>What one gets for a prize. It decides what kind of box it lies in: a film in a cassette or a disc of its time, for one.</summary>
public enum CraneKindOf { None, Film, Series, Video, Game }

/// <summary>Something that can be won.</summary>
/// <param name="Id">Whoever puts it in knows it by this. It comes back when it is won.</param>
/// <param name="Title">Stands on the box, and on the screen when it is won.</param>
public sealed record CranePrize(string Id, string Title)
{
    /// <summary>A few words under the title when it is won, such as the year and the service.</summary>
    public string? About { get; init; }
    public CraneRarity Rarity { get; init; }
    public CraneForm Form { get; init; }
    public CraneSize Size { get; init; } = CraneSize.Medium;

    // What is printed on its box. All of it can be left out.

    public CraneKindOf Kind { get; init; }
    /// <summary>When it came out. A film of 1990 is a cassette, one of 2000 a DVD, and later ones are Blu-rays.</summary>
    public int? Year { get; init; }
    /// <summary>What it is about, for the back.</summary>
    public string? Story { get; init; }
    /// <summary>A short line for the back, such as "Crime · 2 h 5 min", or the console of a game.</summary>
    public string? Detail { get; init; }
    /// <summary>How wide, high and deep its box really is, in any unit, for games whose boxes are known. Otherwise a usual one is taken.</summary>
    public System.Numerics.Vector3? Case { get; init; }
}
