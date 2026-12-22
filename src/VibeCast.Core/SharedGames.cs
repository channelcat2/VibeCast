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
