namespace VibeCast.Core;

/// <summary>What a film came on in its time.</summary>
public enum StoreMedium { Vhs, Clamshell, Dvd, BluRay, UltraHd }

/// <summary>A box as such films were sold in: how wide, high and deep it is, and how round its edges are. In metres, and a quarter larger than real ones, so that they can be read from a couch.</summary>
public sealed record StoreFormat(StoreMedium Medium, float Wide, float High, float Deep, float Round)
{
    private static readonly StoreFormat[] All =
    [
        new(StoreMedium.Vhs, 0.146f, 0.240f, 0.034f, 0.0014f), new(StoreMedium.Clamshell, 0.158f, 0.240f, 0.036f, 0.0050f), new(StoreMedium.Dvd, 0.163f, 0.234f, 0.019f, 0.0030f),
        new(StoreMedium.BluRay, 0.150f, 0.222f, 0.016f, 0.0036f), new(StoreMedium.UltraHd, 0.150f, 0.222f, 0.016f, 0.0036f),
    ];
    /// <summary>The last year of cassettes, of DVD and of Blu-ray.</summary>
    public const int Tapes = 1996, Dvds = 2006, BluRays = 2015;

    public bool Tape => Medium is StoreMedium.Vhs or StoreMedium.Clamshell;

    /// <param name="young">It stands among the films for children, which came in soft white boxes.</param>
    public static StoreFormat Of(StoreTitle t, bool young)
    {
        var f = All[(int)(t.Year switch { null or <= 0 => StoreMedium.Dvd, <= Tapes => young ? StoreMedium.Clamshell : StoreMedium.Vhs, <= Dvds => StoreMedium.Dvd, <= BluRays => StoreMedium.BluRay, _ => StoreMedium.UltraHd })];
        // A series is a box with several of them.
        return t.Series ? f with { Deep = f.Tape ? f.Deep * 1.7f : f.Deep * 2.4f } : f;
    }

    /// <summary>The sections with boxes of that kind.</summary>
    public static bool Young(string section) => section is "Family" or "Animation" or "TV family" or "TV animation";
}
