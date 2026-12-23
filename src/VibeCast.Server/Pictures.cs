using System.Security.Cryptography;
using System.Text;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// The boxes, labels, other pictures and manuals of games, kept for everybody, so that each comes over the internet only once. Each is known by a key that
/// every VibeCast works out of the address it is from. What it belongs to is not known here, and none is ever replaced. Manuals are PDF files, which are
/// larger, so they have a folder and room of their own and never push out a picture.
/// </summary>
internal sealed class Pictures
{
    public const long Largest = 300 << 20;
    private const long Picture = 40 << 20, Spare = 10L << 30;
    private sealed class Room(string folder, long most) { public readonly string Folder = folder; public readonly long Most = most; public long Used; }
    private readonly Room _pictures, _manuals;
    private readonly Lock _lock = new();
    private readonly SortedDictionary<string, (long Size, Room In)> _all = new(StringComparer.Ordinal);
    private SharedArt? _index;

    public Pictures(string data)
    {
        _pictures = new(Directory.CreateDirectory(Path.Combine(data, "art")).FullName, 40L << 30);
        _manuals = new(Directory.CreateDirectory(Path.Combine(data, "manuals")).FullName, 40L << 30);
        foreach (var room in new[] { _pictures, _manuals })
            foreach (var f in new DirectoryInfo(room.Folder).EnumerateFiles("*", SearchOption.AllDirectories))
                if (IsKey(f.Name)) { if (_all.TryAdd(f.Name, (f.Length, room))) room.Used += f.Length; }
                else if (f.Extension == ".part") f.Delete();
    }

    public static bool IsKey(string key) => key.Length == 32 && key.All(char.IsAsciiHexDigitLower);
    private static string Place(Room room, string key) => Path.Combine(room.Folder, key[..2], key);

    /// <summary>The keys of all that are here. The caller says what whoever asks may do.</summary>
    public SharedArt Index
    {
        get { lock (_lock) return _index ??= new(Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Concat(_all.Keys))), 0, 8), [.. _all.Keys], false, true); }
    }

    public string? Find(string key)
    {
        if (!IsKey(key)) return null;
        (long Size, Room In) one;
        lock (_lock) if (!_all.TryGetValue(key, out one)) return null;
        if (File.Exists(Place(one.In, key))) return Place(one.In, key);
        // Somebody cleared it away by hand.
        lock (_lock) if (_all.Remove(key, out one)) (one.In.Used, _index) = (one.In.Used - one.Size, null);
        return null;
    }

    /// <summary>Says what is wrong, or null when it is here, also when it was before.</summary>
    public async Task<(int Status, string Why)?> Keep(string key, long size, Stream from, CancellationToken ct)
    {
        if (!IsKey(key)) return (400, "That can't be kept.");
        if (Find(key) is not null) return null;
        if (size is <= 0 or > Largest) return (413, "The picture is too large.");
        // Its first bytes say what it is.
        var start = new byte[(int)Math.Min(1024, size)];
        if (await from.ReadAtLeastAsync(start, start.Length, false, ct) < start.Length) return (400, "The picture did not arrive whole.");
        var room = IsPicture(start) ? _pictures : start.AsSpan().IndexOf("%PDF-"u8) >= 0 ? _manuals : null;
        if (room is null) return (400, "That is not a picture.");
        if (room == _pictures && size > Picture) return (413, "The picture is too large.");
        lock (_lock) if (room.Used + size > room.Most) return (507, $"The server has no room left for {(room == _pictures ? "pictures" : "manuals")}.");
        if (new DriveInfo(room.Folder).AvailableFreeSpace < size + Spare) return (507, "The server has no room left.");
        var (to, part) = (Place(room, key), Path.Combine(room.Folder, $"{Guid.NewGuid():N}.part"));
        try
        {
            await using (var f = File.Create(part))
            {
                await f.WriteAsync(start, ct);
                await from.CopyToAsync(f, ct);
                if (f.Length != size) return (400, "The picture did not arrive whole.");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            lock (_lock)
            {
                if (_all.ContainsKey(key)) return null;
                File.Move(part, to, true);
                (_all[key], room.Used, _index) = ((size, room), room.Used + size, null);
            }
            return null;
        }
        finally { File.Delete(part); }
    }

    private static bool IsPicture(ReadOnlySpan<byte> s) =>
        s.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G']) || s.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) || s.StartsWith("GIF8"u8) || s.StartsWith("RIFF"u8) && s.Length > 12 && s[8..].StartsWith("WEBP"u8);
}
