using System.IO.Compression;
using System.IO.Hashing;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// The games that everybody can play: what lies in one folder, which people fill as they like. It is looked through every minute, and only
/// files that are new or have changed are read. What a file is for is worked out by whoever plays it, so new consoles need nothing here.
/// </summary>
internal sealed class Games
{
    private const long Whole = 128 << 20; // Larger files are discs, which nobody needs the checksum of.
    private const long Most = 10L << 30, Spare = 5L << 30;
    private static readonly string[] Ours = [".part", ".tmp"];
    private readonly string _folder, _known;
    private readonly Action _changed;
    private readonly SemaphoreSlim _looking = new(1);
    private Dictionary<string, SharedFile> _files = [];

    public SharedIndex Index { get; private set; } = new("", []);

    public Games(string folder, string data, Action changed)
    {
        (_folder, _known, _changed) = (Path.GetFullPath(folder), Path.Combine(data, "games.json"), changed);
        Directory.CreateDirectory(_folder);
        try { if (File.Exists(_known) && JsonSerializer.Deserialize<SharedIndex>(File.ReadAllText(_known)) is { } was) (Index, _files) = (was, was.Files.ToDictionary(f => f.Path)); }
        catch (Exception e) when (e is IOException or JsonException or ArgumentException) { }
    }

    public async Task Run(CancellationToken stop)
    {
        try
        {
            while (true)
            {
                try { await Look(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.WriteLine($"The games can't be read: {e.Message}"); }
                await Task.Delay(TimeSpan.FromMinutes(1), stop);
            }
        }
        catch (OperationCanceledException) { }
    }

    public async Task Look()
    {
        await _looking.WaitAsync();
        try { await Task.Run(Search); }
        finally { _looking.Release(); }
    }

    private void Search()
    {
        var now = new Dictionary<string, SharedFile>();
        foreach (var file in new DirectoryInfo(_folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true }).OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase))
        {
            var path = Path.GetRelativePath(_folder, file.FullName).Replace('\\', '/');
            if (path.Split('/').Any(p => p.StartsWith('.') || p.StartsWith('@')) || Ours.Contains(file.Extension.ToLowerInvariant())) continue;
            var time = file.LastWriteTimeUtc.Ticks;
            if (_files.TryGetValue(path, out var known) && known.Size == file.Length && known.Time == time) { now[path] = known; continue; }
            // Somebody may still be copying it here. A minute later it is whole.
            if (DateTime.UtcNow - file.LastWriteTimeUtc is { TotalSeconds: >= 0 and < 5 } && !_fresh.Contains(path)) continue;
            try { now[path] = Read(file, path); }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException) { now[path] = new(path, file.Length, time); }
        }
        _fresh.Clear();
        if (Index.Rev.Length > 0 && now.Count == _files.Count && now.All(f => _files.TryGetValue(f.Key, out var was) && ReferenceEquals(was, f.Value))) return;
        _files = now;
        var rev = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', now.Values.Select(f => $"{f.Path}|{f.Size}|{f.Time}")))), 0, 8);
        Index = new(rev, [.. now.Values]);
        Store.WriteWhole(_known, JsonSerializer.SerializeToUtf8Bytes(Index));
        _changed();
    }

    private static SharedFile Read(FileInfo file, string path)
    {
        var (all, ending) = (new SharedFile(path, file.Length, file.LastWriteTimeUtc.Ticks), file.Extension.ToLowerInvariant());
        if (ending is ".cue" or ".m3u") return file.Length < 1 << 16 ? all with { Text = File.ReadAllText(file.FullName) } : all;
        if (ending is ".jpg" or ".jpeg" or ".png" or ".srm" or ".rtc" or ".txt" or ".nfo" || file.Length > Whole) return all;
        if (ending != ".zip") return all with { Roms = [Sum(File.ReadAllBytes(file.FullName), ending, null)] };
        using var zip = ZipFile.OpenRead(file.FullName);
        var roms = new List<SharedRom>();
        foreach (var entry in zip.Entries.Where(e => e.Length is > 0 and <= Whole).Take(16))
        {
            // Never more than it says, whatever is really in there.
            var bytes = new byte[entry.Length];
            using var from = entry.Open();
            from.ReadExactly(bytes);
            roms.Add(Sum(bytes, Path.GetExtension(entry.Name).ToLowerInvariant(), entry.FullName));
        }
        return all with { Roms = roms };
    }

    /// <summary>The checksum by which a game is known, whatever kind of copy it is.</summary>
    internal static SharedRom Sum(byte[] all, string ending, string? name)
    {
        var rom = all.AsSpan();
        // Some copiers for the Super Nintendo put 512 bytes before it.
        if (ending is ".sfc" or ".smc" or ".fig" or ".swc" && (rom.Length & 0x7FFF) == 512) rom = rom[512..];
        // The games of the Nintendo 64 are written down in three orders.
        if (ending is ".z64" or ".n64" or ".v64" && rom.Length > 4)
        {
            if (rom[0] == 0x37) for (var i = 0; i + 1 < rom.Length; i += 2) rom.Slice(i, 2).Reverse();
            else if (rom[0] == 0x40) for (var i = 0; i + 3 < rom.Length; i += 4) rom.Slice(i, 4).Reverse();
        }
        var bare = ending == ".nes" && rom.Length > 0x4000 && rom.StartsWith("NES\x1A"u8) ? Crc32.HashToUInt32(rom[16..]) : 0;
        var sega = rom.Length >= 0x200 && (rom.Slice(0x100, 16).StartsWith("SEGA"u8) || rom.Slice(0x100, 16).StartsWith(" SEGA"u8));
        return new(name, rom.Length, Crc32.HashToUInt32(rom), bare, sega);
    }

    // ---- Files ----

    /// <summary>Where a file is, if it is one of the games. Anything else on the server can't be asked for.</summary>
    public string? Find(string path) => _files.ContainsKey(path) && Path.Combine(_folder, path) is var f && File.Exists(f) ? f : null;

    private readonly HashSet<string> _fresh = [];

    /// <summary>Takes a new file. Says what is wrong, or null when it is there. Nothing is ever replaced.</summary>
    public async Task<(int Status, string Why)?> Take(string path, long time, long size, Stream from, CancellationToken ct)
    {
        var parts = path.Split('/');
        if (path.Length > 400 || parts.Length > 6 || parts.Any(p => p.Length == 0 || p.Trim(' ', '.') != p || p.StartsWith('@') || p.Any(c => c < ' ' || "\\:*?\"<>|".Contains(c))) || Ours.Contains(Path.GetExtension(path).ToLowerInvariant())) return (400, "That file name can't be used.");
        var to = Path.GetFullPath(Path.Combine(_folder, path));
        if (!to.StartsWith(_folder + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return (400, "That file name can't be used.");
        if (File.Exists(to)) return (409, "The server has a file with this name already.");
        if (size is <= 0 or > Most) return (413, "The file is too large.");
        if (new DriveInfo(_folder).AvailableFreeSpace < size + Spare) return (507, "The server has no room left.");
        var part = Path.Combine(_folder, $".{Guid.NewGuid():N}.part");
        try
        {
            await using (var f = File.Create(part))
            {
                await from.CopyToAsync(f, ct);
                if (f.Length != size) return (400, "The file did not arrive whole.");
            }
            if (time > DateTime.UnixEpoch.Ticks && time < DateTime.UtcNow.Ticks) File.SetLastWriteTimeUtc(part, new DateTime(time, DateTimeKind.Utc));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            try { File.Move(part, to); } catch (IOException) when (File.Exists(to)) { return (409, "The server has a file with this name already."); }
            await _looking.WaitAsync(ct);
            _fresh.Add(path);
            _looking.Release();
            return null;
        }
        finally { File.Delete(part); }
    }
}
