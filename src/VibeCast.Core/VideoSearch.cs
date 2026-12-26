using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>In which order videos come.</summary>
public enum VideoOrder { Best, Newest, MostSeen }
/// <summary>How long they may be: under 4 minutes, up to 20, or more than that.</summary>
public enum VideoLength { Any, Short, Medium, Long }
/// <summary>How long ago they may have come out.</summary>
public enum VideoAge { Any, Day, Week, Month, Year }

/// <summary>Which videos of YouTube are wanted.</summary>
/// <param name="Words">As somebody would type them there.</param>
public sealed record VideoWish(string Words)
{
    public VideoOrder Order { get; init; }
    public VideoLength Length { get; init; }
    public VideoAge Since { get; init; }
    /// <summary>Only what is live now. Without this nothing live comes.</summary>
    public bool Live { get; init; }
    /// <summary>Only videos in 4K.</summary>
    public bool Sharp { get; init; }
    public int Most { get; init; } = 12;
}

/// <summary>
/// Looks for YouTube videos the way YouTube's own page does, without an account, so the search on the home page can show
/// them without starting a browser. Answers are kept for a while.
/// </summary>
public static partial class VideoSearch
{
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(20);
    private static readonly HttpClient Http = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2) })
    {
        Timeout = TimeSpan.FromSeconds(12),
    };
    private static readonly Dictionary<string, (DateTime At, Task<List<WebPlace>> Videos)> Known = [];

    public static Task<List<WebPlace>> SearchAsync(string words, CancellationToken ct = default) => SearchAsync(new VideoWish(words), ct);
    public static Task<List<WebPlace>> SearchAsync(VideoWish wish, CancellationToken ct = default)
    {
        var words = wish.Words.Trim().ToLowerInvariant();
        var key = $"{Filter(wish)} {words}";
        Task<List<WebPlace>> task;
        lock (Known)
        {
            if (!Known.TryGetValue(key, out var k) || k.Videos.IsFaulted || k.Videos.IsCanceled || DateTime.UtcNow - k.At > Keep)
            {
                if (Known.Count > 200) Known.Clear();
                k = (DateTime.UtcNow, Fetch(words, wish));
                Known[key] = k;
            }
            task = k.Videos;
        }
        return task.WaitAsync(ct);
    }

    /// <summary>
    /// The choice of YouTube's own filters, as its page writes it: a small message of numbers, each behind a byte that says which it is. Always videos only, no
    /// channels or playlists.
    /// </summary>
    public static string Filter(VideoWish wish)
    {
        List<byte> only = [];
        if (wish.Since != VideoAge.Any) only.AddRange([0x08, (byte)(wish.Since switch { VideoAge.Day => 2, VideoAge.Week => 3, VideoAge.Month => 4, _ => 5 })]);
        only.AddRange([0x10, 1]);
        if (wish.Length != VideoLength.Any && !wish.Live) only.AddRange([0x18, (byte)(wish.Length switch { VideoLength.Short => 1, VideoLength.Long => 2, _ => 3 })]);
        if (wish.Live) only.AddRange([0x40, 1]);
        if (wish.Sharp) only.AddRange([0x70, 1]);
        List<byte> all = wish.Order switch { VideoOrder.Newest => [0x08, 2], VideoOrder.MostSeen => [0x08, 3], _ => [] };
        return Convert.ToBase64String([.. all, 0x12, (byte)only.Count, .. only]);
    }

    /// <summary>"3 weeks ago" in days, wherever that is in the text. Null when it says nothing of the kind.</summary>
    public static double? Days(string text)
    {
        var m = Ago().Match(text);
        if (!m.Success) return null;
        return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * (m.Groups[2].Value switch { "second" => 1 / 86400.0, "minute" => 1 / 1440.0, "hour" => 1 / 24.0, "day" => 1, "week" => 7, "month" => 30.4, _ => 365.25 });
    }

    private static async Task<List<WebPlace>> Fetch(string words, VideoWish wish)
    {
        var body = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["context"] = new Dictionary<string, object> { ["client"] = new Dictionary<string, string> { ["clientName"] = "WEB", ["clientVersion"] = "2.20251201.00.00", ["hl"] = "en", ["gl"] = Country() } },
            ["query"] = words,
            ["params"] = Filter(wish),
        });
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var r = await Http.PostAsync(Address + "/youtubei/v1/search?prettyPrint=false", content).ConfigureAwait(false);
        r.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStreamAsync().ConfigureAwait(false));
        var found = Parse(doc.RootElement, wish.Live);
        // The newest first, also if YouTube should not go by that any more.
        return wish.Order == VideoOrder.Newest ? [.. found.OrderBy(p => Days(p.Detail) ?? double.MaxValue)] : found;
    }

#if DEBUG
    /// <summary>Another one than YouTube itself, for tests on this PC.</summary>
    private static string Address => Environment.GetEnvironmentVariable("VIBECAST_YOUTUBE") is { Length: > 0 } a ? a : "https://www.youtube.com";
#else
    private const string Address = "https://www.youtube.com";
#endif

    private static string Country()
    {
        try { return RegionInfo.CurrentRegion.TwoLetterISORegionName is { Length: 2 } r && r != "IV" ? r : "US"; } // A server knows no country, and calls that IV.
        catch (ArgumentException) { return "US"; }
    }

    /// <summary>The videos of an answer, in its order. Only what looks right is kept: the address of a video is built here from its id.</summary>
    /// <param name="live">Only what is live now, which has no length. Otherwise nothing of that.</param>
    public static List<WebPlace> Parse(JsonElement root, bool live = false)
    {
        var list = new List<WebPlace>();
        Walk(root, list, 0, live);
        return list.DistinctBy(p => p.Id).Take(30).ToList();
    }

    private static void Walk(JsonElement e, List<WebPlace> list, int depth, bool live)
    {
        if (depth > 40 || list.Count >= 40) return;
        if (e.ValueKind == JsonValueKind.Array) { foreach (var x in e.EnumerateArray()) Walk(x, list, depth + 1, live); return; }
        if (e.ValueKind != JsonValueKind.Object) return;
        if (e.TryGetProperty("videoRenderer", out var v)) { if (Read(v, live) is { } p) list.Add(p); return; }
        foreach (var p in e.EnumerateObject())
            if (p.Name is "contents" or "twoColumnSearchResultsRenderer" or "primaryContents" or "sectionListRenderer" or "itemSectionRenderer" or "richItemRenderer" or "content")
                Walk(p.Value, list, depth + 1, live);
    }

    private static WebPlace? Read(JsonElement v, bool live)
    {
        if (!v.TryGetProperty("videoId", out var idE) || idE.GetString() is not { } id || !VideoId().IsMatch(id)) return null;
        var title = Runs(v, "title");
        if (title.Length == 0) return null;
        var channel = Runs(v, "ownerText");
        var length = Simple(v, "lengthText");
        // Without a length it is live now, or a premiere still to come. Only the first has people who watch it.
        if (live ? length.Length > 0 || v.TryGetProperty("upcomingEventData", out _) : length.Length == 0) return null;
        var views = Simple(v, "shortViewCountText") is { Length: > 0 } s ? s : Simple(v, "viewCountText");
        var age = Simple(v, "publishedTimeText");
        var detail = string.Join(" · ", new[] { channel, views, age }.Where(x => x.Length > 0));
        return new WebPlace("youtube", id, title, detail, $"https://i.ytimg.com/vi/{id}/hq720.jpg", 0, Seconds(length), 0) { About = About(v) };
    }

    /// <summary>The part of its description that YouTube shows with it.</summary>
    private static string About(JsonElement v)
    {
        var text = v.TryGetProperty("detailedMetadataSnippets", out var all) && all.ValueKind == JsonValueKind.Array && all.GetArrayLength() > 0 && all[0].ValueKind == JsonValueKind.Object ? Runs(all[0], "snippetText") : "";
        if (text.Length == 0) text = Runs(v, "descriptionSnippet");
        return text.Length <= 400 ? text : text[..400];
    }

    private static string Runs(JsonElement e, string name) =>
        e.TryGetProperty(name, out var t) && t.TryGetProperty("runs", out var runs) && runs.ValueKind == JsonValueKind.Array
            ? string.Concat(runs.EnumerateArray().Select(r => r.TryGetProperty("text", out var x) ? x.GetString() : "")).Trim() : "";

    private static string Simple(JsonElement e, string name) =>
        e.TryGetProperty(name, out var t) ? t.TryGetProperty("simpleText", out var s) ? s.GetString() ?? "" : Runs(e, name) : "";

    /// <summary>"1:02:03" in seconds.</summary>
    public static double Seconds(string length)
    {
        double total = 0;
        foreach (var part in length.Split(':'))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return 0;
            total = total * 60 + n;
        }
        return total;
    }

    [GeneratedRegex(@"\b([0-9]{1,4}) (second|minute|hour|day|week|month|year)s? ago")] private static partial Regex Ago();
    [GeneratedRegex("^[A-Za-z0-9_-]{11}$")] private static partial Regex VideoId();
}
