using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace VibeCast.Core;

/// <summary>
/// The video store of a host, for everybody in their party: its sections as they are, so that the same boxes stand at the same places. What the host is in
/// the middle of watching stays out of it.
/// </summary>
/// <param name="Server">The Plex server it is stocked from. Whoever uses the same one gets the posters from there.</param>
public sealed record StoreShare(string Server, List<StoreSection> Sections)
{
    /// <summary>The kind of the message with which the server asks the VibeCast of a host for the store, or for a poster of it.</summary>
    public const string Kind = "store";
    /// <summary>In such a message: all that is on the shelves. Everything else is a poster, see <see cref="Poster"/>.</summary>
    public const string Stock = "stock";
    public const string Path = "v1/party/store";
    /// <summary>How large it may be on its way, and unpacked.</summary>
    public const int Most = 6 << 20, MostWhole = 48 << 20, MostPoster = 1 << 20;
    /// <summary>The sizes in which there are posters: for the shelf, and for the hand and the walls.</summary>
    public const int SmallWide = 256, SmallHigh = 384, LargeWide = 800, LargeHigh = 1200;

    /// <summary>A poster by the number of its title, such as "1234-s".</summary>
    public static string Poster(string title, bool large) => title + (large ? "-l" : "-s");
    /// <summary>The title of such a name, or null when it is none.</summary>
    public static (string Title, bool Large)? Read(string? poster) =>
        poster is { Length: >= 3 and <= 14 } p && p[^2] == '-' && p[^1] is 's' or 'l' && p[..^2].All(char.IsAsciiDigit) ? (p[..^2], p[^1] == 'l') : null;

    public static StoreShare Of(string server, IEnumerable<StoreSection> sections) => new(server, Clean(sections.Where(s => s.Kind != StoreKind.Going)));

    /// <summary>Only published titles go to others, and only those are taken from them: an older VibeCast still sent home movies.</summary>
    private static List<StoreSection> Clean(IEnumerable<StoreSection> sections) => [.. sections.Select(s => s with { Titles = [.. s.Titles.Where(t => t.Known)] }).Where(s => s.Titles.Count > 0)];

    public byte[] Pack()
    {
        var to = new MemoryStream();
        using (var b = new BrotliStream(to, CompressionLevel.Fastest, true)) JsonSerializer.Serialize(b, this, ServerClient.Json);
        return to.ToArray();
    }

    /// <summary>What another VibeCast packed. Null when it is something else, or too much.</summary>
    public static StoreShare? Unpack(byte[] packed)
    {
        try
        {
            using var from = new BrotliStream(new MemoryStream(packed), CompressionMode.Decompress);
            var (all, part) = (new MemoryStream(), new byte[1 << 16]);
            for (int n; (n = from.Read(part)) > 0; all.Write(part, 0, n)) if (all.Length > MostWhole) return null;
            all.Position = 0;
            return JsonSerializer.Deserialize<StoreShare>(all, ServerClient.Json) is { Server: not null, Sections: { } s } share
                && s.All(o => o is { Name: not null, Titles: not null } && o.Kind != StoreKind.Going && o.Titles.All(t => t is { Id: not null, Name: not null })) ? share with { Sections = Clean(s) } : null;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or InvalidOperationException) { return null; }
    }

    /// <summary>The same for everybody who has the same sections, so that nobody is shown at a shelf that stands somewhere else.</summary>
    public string Mark
    {
        get
        {
            using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            h.AppendData(System.Text.Encoding.UTF8.GetBytes(string.Join('\n', Sections.SelectMany(s => s.Titles.Select(t => t.Id).Prepend($"{s.Kind} {s.Name}")).Prepend(Server))));
            return Convert.ToHexStringLower(h.GetHashAndReset(), 0, 6);
        }
    }
}
