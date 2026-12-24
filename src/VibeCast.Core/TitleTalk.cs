using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;

namespace VibeCast.Core;

/// <summary>A score, such as ("Rotten Tomatoes", "37%") or ("IMDb", "6.2").</summary>
public sealed record Score(string Source, string Value)
{
    /// <summary>Such as "Critics 93%".</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string Words => $"{RatingIcon.NameOf(this)} {Value}".Trim();
}

/// <summary>A critic's line about a title. Fresh is Rotten Tomatoes' verdict, when it gave one.</summary>
public sealed record Review(string Text, string Author, string Source, bool? Fresh);

/// <summary>A thread about a title on Reddit.</summary>
public sealed record TalkThread(string Title, string Place, int Points, int Comments, DateTimeOffset When);

/// <summary>What helps to pick a title, beyond its description: scores, critics, who made it and who is in it.</summary>
public sealed class TitleDetails
{
    public List<Score> Scores { get; init; } = [];
    public List<Review> Reviews { get; init; } = [];
    public List<string> Directors { get; init; } = [];
    public List<string> Cast { get; init; } = [];
    /// <summary>A line for parents, from Common Sense Media, such as "Sci-fi war epic has cult appeal; expect gore, stereotypes."</summary>
    public string? ForParents { get; init; }
    public int? AgeFrom { get; init; }
    public string? Imdb { get; init; }
    public int? Tmdb { get; init; }

    /// <summary>Reads the details from one title of Plex's catalog online.</summary>
    public static TitleDetails Parse(JsonElement m)
    {
        var scores = new List<Score>();
        foreach (var r in Items(m, "Rating"))
        {
            if (!r.TryGetProperty("value", out var v) || v.ValueKind != JsonValueKind.Number || v.GetDouble() <= 0) continue;
            var value = v.GetDouble();
            var image = Text(r, "image") ?? "";
            var kind = Text(r, "type");
            Score? s = image.Split(':')[0] switch
            {
                "imdb" => new("IMDb", value.ToString("0.0", CultureInfo.CurrentCulture)),
                "rottentomatoes" => new(kind == "critic" ? "Rotten Tomatoes" : "Audience", $"{value * 10:0}%"),
                "themoviedb" => new("TMDB", value.ToString("0.0", CultureInfo.CurrentCulture)),
                _ => null,
            };
            if (s is not null && scores.All(x => x.Source != s.Source)) scores.Add(s);
        }
        var reviews = Items(m, "Review").Select(r => (Text: Text(r, "text") ?? "", Author: Text(r, "tag") ?? "", Source: Text(r, "source") ?? "", Image: Text(r, "image") ?? ""))
            .Where(r => r.Text.Length is > 20 and < 600)
            .Select(r => new Review(r.Text.Trim(), r.Author, r.Source, r.Image.EndsWith(".fresh", StringComparison.Ordinal) ? true : r.Image.EndsWith(".rotten", StringComparison.Ordinal) ? false : null))
            .Take(6).ToList();
        var guids = Items(m, "Guid").Select(g => Text(g, "id") ?? "").ToList();
        var csm = Items(m, "CommonSenseMedia").FirstOrDefault();
        int? age = null;
        if (csm.ValueKind == JsonValueKind.Object && Items(csm, "AgeRating").FirstOrDefault() is { ValueKind: JsonValueKind.Object } a && a.TryGetProperty("age", out var n) && n.ValueKind == JsonValueKind.Number)
            age = n.GetInt32();
        return new TitleDetails
        {
            Scores = scores, Reviews = reviews,
            Directors = Items(m, "Director").Select(d => Text(d, "tag")).OfType<string>().Take(2).ToList(),
            Cast = Items(m, "Role").Select(d => Text(d, "tag")).OfType<string>().Take(5).ToList(),
            ForParents = csm.ValueKind == JsonValueKind.Object ? Text(csm, "oneLiner") : null, AgeFrom = age,
            Imdb = guids.FirstOrDefault(g => g.StartsWith("imdb://", StringComparison.Ordinal))?[7..],
            Tmdb = guids.FirstOrDefault(g => g.StartsWith("tmdb://", StringComparison.Ordinal)) is { } t && int.TryParse(t[7..], out var id) ? id : null,
        };
    }

    private static IEnumerable<JsonElement> Items(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray() : [];

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
}

/// <summary>
/// What people say about a title on Reddit. Reddit no longer answers apps without an account, so this reads its public archive
/// (Arctic Shift), which is slower and sometimes busy: anything it can't say in time is left out. Answers are kept for a day.
/// </summary>
public sealed class TitleTalk(HttpClient http, string archive = "https://arctic-shift.photon-reddit.com")
{
    private readonly Dictionary<string, (DateTime At, List<TalkThread> Threads)> _kept = [];

    public async Task<List<TalkThread>> ThreadsAsync(string title, string? year, bool series, CancellationToken ct = default)
    {
        var key = $"{series}|{title}|{year}";
        lock (_kept)
            if (_kept.TryGetValue(key, out var k) && DateTime.UtcNow - k.At < TimeSpan.FromDays(1)) return k.Threads;
        var place = series ? "television" : "movies";
        var url = $"{archive}/api/posts/search?subreddit={place}&title={Uri.EscapeDataString(title)}&limit=25&fields=title,num_comments,score,created_utc";
        var res = await http.GetAsync(url, ct).ConfigureAwait(false);
        if ((int)res.StatusCode is 422 or 429 or >= 500) // Busy: once more, a little later.
        {
            res.Dispose();
            await Task.Delay(2500, ct).ConfigureAwait(false);
            res = await http.GetAsync(url, ct).ConfigureAwait(false);
        }
        using var _ = res;
        res.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
        var threads = Pick(doc.RootElement, title, year, place);
        lock (_kept) _kept[key] = (DateTime.UtcNow, threads);
        return threads;
    }

    /// <summary>The threads that name the title, most talked about first. A film's threads from long before it came out are about something else.</summary>
    public static List<TalkThread> Pick(JsonElement root, string title, string? year, string place)
    {
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return [];
        var name = Catalog.Plain(title);
        var since = int.TryParse(year, out var y) ? new DateTimeOffset(y - 1, 1, 1, 0, 0, 0, TimeSpan.Zero) : DateTimeOffset.MinValue;
        return data.EnumerateArray().Select(p => new TalkThread(
                p.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "", "r/" + place,
                p.TryGetProperty("score", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0,
                p.TryGetProperty("num_comments", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : 0,
                p.TryGetProperty("created_utc", out var w) && w.ValueKind == JsonValueKind.Number ? DateTimeOffset.FromUnixTimeSeconds(w.GetInt64()) : DateTimeOffset.MinValue))
            .Where(x => x.Title.Length > 0 && Catalog.Plain(x.Title).Contains(name, StringComparison.Ordinal) && x.When >= since && x.Points >= 20)
            .OrderByDescending(x => x.Points + 3 * x.Comments).Take(4).ToList();
    }
}
