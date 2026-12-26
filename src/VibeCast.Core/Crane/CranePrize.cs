namespace VibeCast.Core;

/// <summary>The crane machines there are. The first three are claw machines as they stand everywhere, the others are those of Japanese arcades, where one pushes, hooks and tips.</summary>
public enum CraneKind { Classic, Capsules, Jumbo, Bridge, Rings, Tower, Takoyaki, Sweets }

/// <summary>How special a prize is. It decides the light around it, and how hard it is to get where a machine can make a difference.</summary>
public enum CraneRarity { Common, Uncommon, Rare, Epic, Legendary }

/// <summary>What a prize is in the machine. <see cref="Auto"/> takes what suits the machine and what is known: a box with the picture on it when there is one.</summary>
public enum CraneForm { Auto, Box, Plush, Capsule }

public enum CraneSize { Small, Medium, Large }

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
}
