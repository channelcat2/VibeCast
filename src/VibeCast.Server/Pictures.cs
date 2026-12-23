using System.Security.Cryptography;
using System.Text;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// The boxes, labels and other pictures of games, kept for everybody, so that each comes over the internet only once. A picture is known by a key that
/// every VibeCast works out of the address it is from. What it belongs to is not known here, and none is ever replaced.
/// </summary>
internal sealed class Pictures
{
    public const long Largest = 40 << 20;
    private const long Most = 20L << 30, Spare = 5L << 30;
    private readonly string _folder;
    private readonly Lock _lock = new();
    private readonly SortedDictionary<string, long> _all = new(StringComparer.Ordinal);
    private long _used;
    private SharedArt? _index;

    public Pictures(string data)
    {
        _folder = Directory.CreateDirectory(Path.Combine(data, "art")).FullName;
        foreach (var f in new DirectoryInfo(_folder).EnumerateFiles("*", SearchOption.AllDirectories))
            if (IsKey(f.Name)) { _all[f.Name] = f.Length; _used += f.Length; }
            else if (f.Extension == ".part") f.Delete();
    }

    public static bool IsKey(string key) => key.Length == 32 && key.All(char.IsAsciiHexDigitLower);
    private string Place(string key) => Path.Combine(_folder, key[..2], key);

    /// <summary>The keys of all that are here. The caller says what whoever asks may do.</summary>
    public SharedArt Index
    {
        get { lock (_lock) return _index ??= new(Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Concat(_all.Keys))), 0, 8), [.. _all.Keys], false); }
    }

    public string? Find(string key)
    {
        if (!IsKey(key)) return null;
        lock (_lock) if (!_all.ContainsKey(key)) return null;
        if (File.Exists(Place(key))) return Place(key);
        // Somebody cleared it away by hand.
        lock (_lock) if (_all.Remove(key, out var size)) (_used, _index) = (_used - size, null);
        return null;
    }

    /// <summary>Says what is wrong, or null when it is here, also when it was before.</summary>
    public async Task<(int Status, string Why)?> Keep(string key, long size, Stream from, CancellationToken ct)
    {
        if (!IsKey(key)) return (400, "That can't be kept.");
        if (Find(key) is not null) return null;
        if (size is <= 0 or > Largest) return (413, "The picture is too large.");
        lock (_lock) if (_used + size > Most) return (507, "The server has no room left for pictures.");
        if (new DriveInfo(_folder).AvailableFreeSpace < size + Spare) return (507, "The server has no room left.");
        var (to, part) = (Place(key), Path.Combine(_folder, $"{Guid.NewGuid():N}.part"));
        try
        {
            await using (var f = File.Create(part))
            {
                await from.CopyToAsync(f, ct);
                if (f.Length != size) return (400, "The picture did not arrive whole.");
                var start = new byte[12];
                f.Position = 0;
                await f.ReadAtLeastAsync(start, start.Length, false, ct);
                if (!IsPicture(start)) return (400, "That is not a picture.");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            lock (_lock)
            {
                if (_all.ContainsKey(key)) return null;
                File.Move(part, to, true);
                (_all[key], _used, _index) = (size, _used + size, null);
            }
            return null;
        }
        finally { File.Delete(part); }
    }

    private static bool IsPicture(ReadOnlySpan<byte> s) =>
        s.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G']) || s.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) || s.StartsWith("GIF8"u8) || s.StartsWith("RIFF"u8) && s[8..].StartsWith("WEBP"u8);
}
