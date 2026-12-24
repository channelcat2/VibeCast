namespace VibeCast.Core;

/// <summary>One time that somebody went on with a shared save, and how it was after that. The first one is when it was shared.</summary>
/// <param name="Rev">Tells what is in it.</param>
/// <param name="Time">When it was saved, in ticks of UTC.</param>
/// <param name="Seconds">For how long they played.</param>
/// <param name="People">The ids of whoever played. The first one sent it.</param>
/// <param name="Names">What they were called then, for those who are no longer on the server.</param>
public sealed record NamedPlay(string Rev, long Time, long Seconds, List<string> People, List<string> Names, long Size)
{
    /// <summary>It has a saved place of the emulator, and not only what the game itself saves.</summary>
    public bool State { get; init; }
    public int Disc { get; init; }
    /// <summary>Tells which emulator made that place, and which version of it. Null when that is not known.</summary>
    public string? Core { get; init; }
    /// <summary>What was saved then is still there, so that one can go back to it.</summary>
    public bool Kept { get; init; } = true;
}

/// <summary>A save that somebody shared, with its name and everybody who has played it. The last play is how it is now.</summary>
public sealed record NamedSave(string Id, string Name, string? By, string ByName, long Made, List<NamedPlay> Plays)
{
    /// <summary>The ids of whoever plays it right now.</summary>
    public List<string> Now { get; init; } = [];
    /// <summary>Whoever asks may rename and delete it.</summary>
    public bool May { get; init; }
}

public sealed record NameAsk(string Name);
public sealed record PlayingAsk(bool On);
public sealed record RevAsk(string Rev);

public static class NamedSaves
{
    /// <summary>The kind of <see cref="Live"/> that says a shared save changed. Its text is the game.</summary>
    public const string Told = "shared-saves";
    public const int MostName = 40, MostOfGame = 50;
    /// <summary>The largest that can be shared, packed.</summary>
    public const long Most = 256 << 20;
    /// <summary>What may be in the package of one: a place of the emulator, the picture of it, and what the game itself saves.</summary>
    public const string State = "state", Picture = "picture.png", Memory = "memory.zip";
}
