namespace VibeCast.Core;

/// <summary>
/// One thing that was saved in a game: a place, its picture or the memory of the cartridge. What is in it only matters to whoever wrote it.
/// </summary>
/// <param name="Rev">Tells what is in it, so the same content has the same one everywhere. Made by whoever wrote it.</param>
/// <param name="By">The name of the person who saved it.</param>
/// <param name="Time">When it was saved, in ticks of UTC.</param>
/// <param name="Note">For whoever wrote it.</param>
public sealed record SharedSave(string Name, string Rev, long Size, long Time, string By, string? Note = null);

/// <summary>The saves of a game that belong together: those of everybody, or one's own.</summary>
public static class SaveSets
{
    public const string All = "all", Mine = "mine";
    /// <summary>The kind of <see cref="Live"/> that says something was saved. Its text is the set and the game, such as all/1a2b3c4d.</summary>
    public const string Told = "saves";
}
