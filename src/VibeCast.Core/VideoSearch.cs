using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VibeCast.Core;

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

    public static Task<List<WebPlace>> SearchAsync(string words, CancellationToken ct = default)
    {
        var key = words.Trim().ToLowerInvariant();
        Task<List<WebPlace>> task;
        lock (Known)
        {
            if (!Known.TryGetValue(key, out var k) || k.Videos.IsFaulted || k.Videos.IsCanceled || DateTime.UtcNow - k.At > Keep)
            {
                if (Known.Count > 200) Known.Clear();
                k = (DateTime.UtcNow, Fetch(key));
                Known[key] = k;
            }
            task = k.Videos;
        }
        return task.WaitAsync(ct);
    }

    private static async Task<List<WebPlace>> Fetch(string words)
    {
        var body = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["context"] = new Dictionary<string, object> { ["client"] = new Dictionary<string, string> { ["clientName"] = "WEB", ["clientVersion"] = "2.20251201.00.00", ["hl"] = "en", ["gl"] = Country() } },
            ["query"] = words,
            ["params"] = "EgIQAQ==", // Videos only, no channels or playlists.
        });
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var r = await Http.PostAsync("https://www.youtube.com/youtubei/v1/search?prettyPrint=false", content).ConfigureAwait(false);
        r.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStreamAsync().ConfigureAwait(false));
        return Parse(doc.RootElement);
    }

    private static string Country()
    {
        try { return RegionInfo.CurrentRegion.TwoLetterISORegionName is { Length: 2 } r && r != "IV" ? r : "US"; } // A server knows no country, and calls that IV.
        catch (ArgumentException) { return "US"; }
    }

    /// <summary>The videos of an answer, in its order. Only what looks right is kept: the address of a video is built here from its id.</summary>
    public static List<WebPlace> Parse(JsonElement root)
    {
        var list = new List<WebPlace>();
        Walk(root, list, 0);
        return list.DistinctBy(p => p.Id).Take(30).ToList();
    }

    private static void Walk(JsonElement e, List<WebPlace> list, int depth)
    {
        if (depth > 40 || list.Count >= 40) return;
        if (e.ValueKind == JsonValueKind.Array) { foreach (var x in e.EnumerateArray()) Walk(x, list, depth + 1); return; }
        if (e.ValueKind != JsonValueKind.Object) return;
        if (e.TryGetProperty("videoRenderer", out var v)) { if (Read(v) is { } p) list.Add(p); return; }
        foreach (var p in e.EnumerateObject())
            if (p.Name is "contents" or "twoColumnSearchResultsRenderer" or "primaryContents" or "sectionListRenderer" or "itemSectionRenderer" or "richItemRenderer" or "content")
                Walk(p.Value, list, depth + 1);
    }

    private static WebPlace? Read(JsonElement v)
    {
        if (!v.TryGetProperty("videoId", out var idE) || idE.GetString() is not { } id || !VideoId().IsMatch(id)) return null;
        var title = Runs(v, "title");
        if (title.Length == 0) return null;
        var channel = Runs(v, "ownerText");
        var length = Simple(v, "lengthText");
        if (length.Length == 0) return null; // Live now, or a premiere still to come.
        var views = Simple(v, "shortViewCountText") is { Length: > 0 } s ? s : Simple(v, "viewCountText");
        var age = Simple(v, "publishedTimeText");
        var detail = string.Join(" · ", new[] { channel, views, age }.Where(x => x.Length > 0));
        return new WebPlace("youtube", id, title, detail, $"https://i.ytimg.com/vi/{id}/hq720.jpg", 0, Seconds(length), 0);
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

    [GeneratedRegex("^[A-Za-z0-9_-]{11}$")] private static partial Regex VideoId();
}
