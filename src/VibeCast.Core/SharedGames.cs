namespace VibeCast.Core;

/// <summary>A game inside a file: the file itself, with no name, or one of those in a .zip.</summary>
/// <param name="Crc">Of the game as the lists of known games have it: without what a copier put before it, and in the order the console has.</param>
/// <param name="Bare">Also without the first 16 bytes, which tell about the cartridge of a NES game. 0 for all others.</param>
/// <param name="Sega">It says that it is for a console of Sega, which many files with the same ending are not.</param>
public sealed record SharedRom(string? Name, long Length, uint Crc, uint Bare = 0, bool Sega = false);

/// <summary>A file in the folder with the games of the server. The path has forward slashes.</summary>
/// <param name="Text">What is in it, for the small files that list others.</param>
/// <param name="Time">When it was changed last, in ticks of UTC.</param>
public sealed record SharedFile(string Path, long Size, long Time, List<SharedRom>? Roms = null, string? Text = null);

/// <summary>All of them. Rev is another one whenever something changed.</summary>
public sealed record SharedIndex(string Rev, List<SharedFile> Files);

/// <summary>How much room the server has for games, and what whoever asks may do with them.</summary>
/// <param name="Free">What can still be added. The server keeps some for itself.</param>
/// <param name="Removed">Of what was removed and can still be brought back.</param>
public sealed record SharedRoom(long Free, long Used, long Removed, bool Add, bool Manage);

/// <summary>How much of a file has arrived.</summary>
/// <param name="There">The size of the file that has this name already, if one does.</param>
public sealed record SharedPart(long Have, long? There = null);

public sealed record FileMove(string From, string To);
public sealed record MoveAsk(List<FileMove> Files);
public sealed record RemoveAsk(List<string> Files);

/// <summary>Files that were removed at once. They stay a week.</summary>
public sealed record RemovedFiles(string Id, List<string> Files, long Size)
{
    public const int Days = 7;
}

/// <summary>The pictures of games that the server keeps, by their keys, which are the first 16 bytes of the SHA-256 of the address each is from.</summary>
/// <param name="Rev">Another one whenever something changed. Without a change, the keys are left out.</param>
/// <param name="Add">Whoever asks may add some.</param>
/// <param name="Manuals">It keeps manuals as well, which are PDF files. Older ones don't.</param>
public sealed record SharedArt(string Rev, List<string> Keys, bool Add, bool Manuals = false);
