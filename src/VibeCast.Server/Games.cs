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
    private const long Most = 64L << 30, Spare = 5L << 30;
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
        Clear();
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

    /// <summary>Where a file with this name would be, or null when it can't have that name.</summary>
    private string? Place(string path)
    {
        var parts = path.Split('/');
        if (path.Length > 400 || parts.Length > 6 || parts.Any(p => p.Length == 0 || p.Trim(' ', '.') != p || p.StartsWith('@') || p.Any(c => c < ' ' || "\\:*?\"<>|".Contains(c))) || Ours.Contains(Path.GetExtension(path).ToLowerInvariant())) return null;
        var to = Path.GetFullPath(Path.Combine(_folder, path));
        return to.StartsWith(_folder + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? to : null;
    }

    private const string Unusable = "That file name can't be used.", Taken = "The server has a file with this name already.";

    /// <summary>Takes a new file. Says what is wrong, or null when it is there. Nothing is ever replaced.</summary>
    public async Task<(int Status, string Why)?> Take(string path, long time, long size, Stream from, CancellationToken ct)
    {
        if (Place(path) is not { } to) return (400, Unusable);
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

    // ---- Files that come in pieces ----

    private readonly HashSet<string> _coming = [];
    private string Part(string path, long time, long size) => Path.Combine(_folder, $".{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{path}|{time}|{size}")), 0, 12)}.part");

    /// <summary>How much of a file has come before.</summary>
    public SharedPart? Arrived(string path, long time, long size) => Place(path) is not { } to ? null
        : new(new FileInfo(Part(path, time, size)) is { Exists: true } p ? p.Length : 0, new FileInfo(to) is { Exists: true } f ? f.Length : null);

    /// <summary>Takes a file, or goes on with one that broke off. What has come stays for the next try.</summary>
    /// <param name="at">Where this piece begins.</param>
    /// <param name="replace">A file with this name is removed first, once the new one is whole.</param>
    public async Task<(int Status, string Why)?> Take(string path, long time, long size, long at, bool replace, Stream from, CancellationToken ct)
    {
        if (Place(path) is not { } to) return (400, Unusable);
        if (File.Exists(to) && !replace) return (409, Taken);
        if (size is <= 0 or > Most) return (413, "The file is too large.");
        if (Free < size - at) return (507, "The server has no room left.");
        var part = Part(path, time, size);
        lock (_coming) if (!_coming.Add(part)) return (423, "This file is being copied already.");
        try
        {
            await using (var f = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read, 1 << 17))
            {
                if (at < 0 || at > f.Length) return (416, "The server has less of this file.");
                f.SetLength(at);
                f.Position = at;
                var buffer = new byte[1 << 17];
                for (int n; (n = await from.ReadAsync(buffer, ct)) > 0;)
                {
                    if (f.Position + n > size) { f.SetLength(at); return (400, "The file is longer than it was said to be."); }
                    await f.WriteAsync(buffer.AsMemory(0, n), CancellationToken.None);
                }
                if (f.Length < size) return null; // The rest comes later.
            }
            if (time > DateTime.UnixEpoch.Ticks && time < DateTime.UtcNow.Ticks) File.SetLastWriteTimeUtc(part, new DateTime(time, DateTimeKind.Utc));
            await _looking.WaitAsync(CancellationToken.None);
            try
            {
                if (File.Exists(to)) { if (replace) Away([path]); else { File.Delete(part); return (409, Taken); } }
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Move(part, to);
                _fresh.Add(path);
            }
            finally { _looking.Release(); }
            return null;
        }
        finally { lock (_coming) _coming.Remove(part); }
    }

    // ---- Looking after them ----

    /// <summary>What was removed lies here, in a folder for each time.</summary>
    private string Bin => Path.Combine(_folder, ".removed");

    public long Free => Math.Max(0, new DriveInfo(_folder).AvailableFreeSpace - Spare);

    /// <summary>Puts files aside. Only with the turn to look.</summary>
    private void Away(List<string> paths)
    {
        var id = DateTime.UtcNow.Ticks;
        while (Directory.Exists(Path.Combine(Bin, id.ToString()))) id++;
        foreach (var path in paths)
        {
            var to = Path.Combine(Bin, id.ToString(), path);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Move(Path.Combine(_folder, path), to);
            Bare(path);
        }
    }

    /// <summary>Takes away the folders that a file was the last one in.</summary>
    private void Bare(string path)
    {
        for (var f = Path.GetDirectoryName(Path.Combine(_folder, path)); f is not null && f.Length > _folder.Length && !Directory.EnumerateFileSystemEntries(f).Any(); f = Path.GetDirectoryName(f)) Directory.Delete(f);
    }

    /// <summary>Does something with the files while nobody looks through them, and looks through them then.</summary>
    private async Task<(int Status, string Why)?> Change(Func<(int, string)?> what)
    {
        await _looking.WaitAsync();
        try { return await Task.Run(() => { try { return what(); } finally { Search(); } }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.WriteLine($"The games can't be changed: {e.Message}"); return (409, "The server can't change these files. It may not have the right to write in the folder with the games."); }
        finally { _looking.Release(); }
    }

    public Task<(int Status, string Why)?> Remove(List<string> paths) => Change(() =>
    {
        var there = paths.Distinct().Where(p => Find(p) is not null).ToList();
        if (there.Count == 0) return (404, "The server does not have this game any more.");
        Away(there);
        return null;
    });

    /// <summary>Gives files other names, all of them or none.</summary>
    public Task<(int Status, string Why)?> Move(List<FileMove> files) => Change(() =>
    {
        if (files.Count == 0 || files.Any(f => Find(f.From) is null)) return (404, "The server does not have this game any more.");
        if (files.Any(f => Place(f.To) is null)) return (400, Unusable);
        if (files.Any(f => File.Exists(Place(f.To))) || files.DistinctBy(f => f.To, StringComparer.OrdinalIgnoreCase).Count() < files.Count) return (409, Taken);
        var done = new List<FileMove>();
        try
        {
            foreach (var f in files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Place(f.To)!)!);
                File.Move(Path.Combine(_folder, f.From), Place(f.To)!);
                done.Add(f);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            foreach (var f in done) File.Move(Place(f.To)!, Path.Combine(_folder, f.From));
            throw;
        }
        foreach (var f in files) { Bare(f.From); _fresh.Add(f.To); }
        return null;
    });

    public List<RemovedFiles> Removed() => !Directory.Exists(Bin) ? [] : [.. new DirectoryInfo(Bin).EnumerateDirectories().OrderByDescending(d => d.Name).Select(d =>
    {
        var all = d.EnumerateFiles("*", SearchOption.AllDirectories).ToList();
        return new RemovedFiles(d.Name, [.. all.Select(f => Path.GetRelativePath(d.FullName, f.FullName).Replace('\\', '/')).Order(StringComparer.OrdinalIgnoreCase)], all.Sum(f => f.Length));
    }).Where(r => r.Files.Count > 0)];

    public Task<(int Status, string Why)?> BringBack(string id) => Change(() =>
    {
        if (Removed().Find(r => r.Id == id) is not { } r) return (404, "That is gone for good.");
        if (r.Files.Any(f => File.Exists(Path.Combine(_folder, f)))) return (409, "The server has another file with this name now. Rename or remove that one first.");
        foreach (var f in r.Files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(_folder, f))!);
            File.Move(Path.Combine(Bin, id, f), Path.Combine(_folder, f));
            _fresh.Add(f);
        }
        Directory.Delete(Path.Combine(Bin, id), true);
        return null;
    });

    public Task<(int Status, string Why)?> Empty() => Change(() => { if (Directory.Exists(Bin)) Directory.Delete(Bin, true); return null; });

    /// <summary>What was removed a week ago goes for good, and so does what never arrived whole.</summary>
    private void Clear()
    {
        try
        {
            if (Directory.Exists(Bin))
                foreach (var d in Directory.GetDirectories(Bin))
                    if (!long.TryParse(Path.GetFileName(d), out var at) || at < DateTime.UtcNow.AddDays(-RemovedFiles.Days).Ticks) Directory.Delete(d, true);
            foreach (var f in Directory.GetFiles(_folder, ".*.part"))
                if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-RemovedFiles.Days)) lock (_coming) if (!_coming.Contains(f)) File.Delete(f);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.WriteLine($"What was removed can't be cleared away: {e.Message}"); }
    }
}
