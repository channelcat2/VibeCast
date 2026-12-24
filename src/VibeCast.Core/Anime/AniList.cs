using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>One list of titles of AniList, by what it is.</summary>
public enum AnimeList { Airing, Trending, Season, Coming, Best, Popular }

/// <summary>Lists of AniList, and when they were fetched.</summary>
public sealed class AnimeLists
{
    public Dictionary<AnimeList, List<int>> Lists { get; } = [];
    public Dictionary<int, AnimeTitle> Titles { get; } = [];
    public DateTimeOffset At { get; set; }
    public IEnumerable<AnimeTitle> Of(AnimeList list) => Lists.TryGetValue(list, out var ids) ? ids.Select(i => Titles[i]) : [];
}

/// <summary>
/// AniList's public catalogue (docs.anilist.co), which is free for free apps and needs no account. Everybody's VibeCast asks for exactly the same lists, so
/// AniList never learns what somebody has watched: that is compared with them on this PC. The answers are kept for a few hours and then replaced, for its terms
/// forbid collecting. It allows 30 questions a minute at the moment, and this asks eight.
/// </summary>
public sealed partial class AniList(HttpClient http, string file, string address = "https://graphql.anilist.co", Func<DateTimeOffset>? clock = null)
{
    public static readonly TimeSpan Fresh = TimeSpan.FromHours(6), Kept = TimeSpan.FromDays(3);
    private const int MostBytes = 4 << 20;
    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly SemaphoreSlim _one = new(1);
    private AnimeLists? _known;
    private DateTimeOffset _until;

    private const string Media = """
        fragment M on Media{id title{english romaji}synonyms format status episodes duration seasonYear startDate{year month day}averageScore popularity trending genres isAdult
        tags{name rank isGeneralSpoiler isMediaSpoiler isAdult}coverImage{extraLarge color}bannerImage trailer{id site}studios(isMain:true){nodes{name}}nextAiringEpisode{episode airingAt}
        externalLinks{site url type isDisabled}relations{edges{relationType node{id type}}}recommendations(perPage:8,sort:RATING_DESC){nodes{rating mediaRecommendation{id}}}
        reviews(perPage:4,sort:RATING_DESC){nodes{summary score rating ratingAmount user{name}}}}
        """;

    /// <summary>The season of a day, as AniList counts: December belongs to autumn.</summary>
    public static (string Season, int Year) SeasonOf(DateTime day) => (day.Month switch { <= 3 => "WINTER", <= 6 => "SPRING", <= 9 => "SUMMER", _ => "FALL" }, day.Year);
    public static string NameOf(string season) => season switch { "WINTER" => "winter", "SPRING" => "spring", "SUMMER" => "summer", _ => "fall" };

    private static List<(string Question, AnimeList[] Lists)> Questions(DateTime day)
    {
        var (now, next) = (SeasonOf(day), SeasonOf(new DateTime(day.Year, (day.Month - 1) / 3 * 3 + 1, 1).AddMonths(3)));
        static string Page(char name, int most, string what, int page = 1) => $"{name}:Page(perPage:{most},page:{page}){{media(type:ANIME,isAdult:false,{what}){{...M}}}}";
        return
        [
            ($"{{{Page('a', 50, "status:RELEASING,sort:POPULARITY_DESC")}{Page('b', 30, "sort:TRENDING_DESC")}}}", [AnimeList.Airing, AnimeList.Trending]),
            ($"{{{Page('a', 40, $"season:{now.Season},seasonYear:{now.Year},sort:POPULARITY_DESC")}{Page('b', 40, $"season:{next.Season},seasonYear:{next.Year},sort:POPULARITY_DESC")}}}", [AnimeList.Season, AnimeList.Coming]),
            ($"{{{Page('a', 50, "popularity_greater:20000,sort:SCORE_DESC")}}}", [AnimeList.Best]),
            .. Enumerable.Range(1, 5).Select(p => ($"{{{Page('a', 50, "sort:POPULARITY_DESC", p)}}}", new[] { AnimeList.Popular })),
        ];
    }

    /// <summary>What is known already, however old, without asking anybody. Reads a file the first time, so not on the thread of a page.</summary>
    public AnimeLists? AtHand()
    {
        if (_known is not null) return _known;
        try
        {
            var lists = new AnimeLists { At = File.GetLastWriteTimeUtc(file) };
            if (_clock() - lists.At > Kept) { File.Delete(file); return null; } // Not collected, only kept for a while.
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
            foreach (var part in doc.RootElement.EnumerateArray()) Read(part.GetProperty("data"), [.. part.GetProperty("lists").EnumerateArray().Select(l => (AnimeList)l.GetInt32())], lists);
            return lists.Titles.Count > 0 ? _known = lists : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException) { return null; }
    }

    /// <summary>The lists of today. What was fetched some hours ago is good enough. Null when AniList does not answer and nothing is known.</summary>
    /// <param name="some">Called with what there is after each answer, so that the page need not wait for the last one.</param>
    public async Task<AnimeLists?> GetAsync(Action<AnimeLists>? some = null, CancellationToken ct = default)
    {
        await _one.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (AtHand() is { } known && _clock() - known.At < Fresh) return known;
            if (_clock() < _until) return _known;
            var (lists, parts) = (new AnimeLists { At = _clock() }, new List<string>());
            foreach (var (question, names) in Questions(_clock().LocalDateTime))
            {
                string data;
                try { data = await AskAsync(question + Media, ct).ConfigureAwait(false); }
                // Part of it is of use too, but isn't kept, so the rest is asked for next time.
                catch (Exception e) when (e is HttpRequestException or JsonException or IOException || e is OperationCanceledException && !ct.IsCancellationRequested) { return _known ?? (lists.Titles.Count > 0 ? lists : null); }
                using var doc = JsonDocument.Parse(data);
                Read(doc.RootElement, names, lists);
                parts.Add($"{{\"lists\":[{string.Join(',', names.Select(n => (int)n))}],\"data\":{data}}}");
                if (_known is null) some?.Invoke(Copy(lists));
            }
            _known = lists;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await File.WriteAllTextAsync(file + ".tmp", $"[{string.Join(',', parts)}]", ct).ConfigureAwait(false);
                File.Move(file + ".tmp", file, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Asked for again next time.
            return lists;
        }
        finally { _one.Release(); }
    }

    private static AnimeLists Copy(AnimeLists from)
    {
        var to = new AnimeLists { At = from.At };
        foreach (var (k, v) in from.Lists) to.Lists[k] = [.. v];
        foreach (var (k, v) in from.Titles) to.Titles[k] = v;
        return to;
    }

    private async Task<string> AskAsync(string question, CancellationToken ct)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Post, address) { Content = new StringContent(JsonSerializer.Serialize(new { query = question }), Encoding.UTF8, "application/json") };
        ask.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var answer = await http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!answer.IsSuccessStatusCode)
        {
            // It says how long to leave it alone. Asking again before would get this address blocked.
            _until = _clock() + (answer.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes((int)answer.StatusCode == 429 ? 1 : 5));
            throw new HttpRequestException("AniList refused.", null, answer.StatusCode);
        }
        await using var from = await answer.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var (all, part) = (new MemoryStream(), new byte[1 << 16]);
        for (int n; (n = await from.ReadAsync(part, ct).ConfigureAwait(false)) > 0; all.Write(part, 0, n)) if (all.Length > MostBytes) throw new IOException("Too much.");
        using var doc = JsonDocument.Parse(all.GetBuffer().AsMemory(0, (int)all.Length));
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) throw new JsonException("No data.");
        return data.GetRawText();
    }

    /// <summary>Takes in the pages of an answer, one for each of these lists.</summary>
    internal static void Read(JsonElement data, AnimeList[] names, AnimeLists into)
    {
        for (var i = 0; i < names.Length; i++)
        {
            if (Get(Get(data, ((char)('a' + i)).ToString()), "media") is not { ValueKind: JsonValueKind.Array } all) continue;
            if (!into.Lists.TryGetValue(names[i], out var ids)) into.Lists[names[i]] = ids = [];
            foreach (var m in all.EnumerateArray())
                if (Title(m) is { } t && !ids.Contains(t.Id)) { into.Titles.TryAdd(t.Id, t); ids.Add(t.Id); }
        }
    }

    internal static AnimeTitle? Title(JsonElement m)
    {
        if (Number(m, "id") is not { } id || Get(m, "title") is not { } names || Flag(m, "isAdult")) return null;
        var (english, romaji) = (Text(names, "english"), Text(names, "romaji"));
        if ((english ?? romaji) is not { } name) return null;
        var start = Get(m, "startDate");
        var (y, mo, d) = (Number(start, "year"), Number(start, "month"), Number(start, "day"));
        var format = Text(m, "format");
        var cover = Get(m, "coverImage");
        var trailer = Get(m, "trailer");
        return new()
        {
            Id = id, Name = name, Names = [.. new[] { english, romaji }.Concat(Many(m, "synonyms").Select(s => s.ValueKind == JsonValueKind.String ? s.GetString() : null)).OfType<string>().Where(s => s.Length > 0).Distinct()],
            Film = format == "MOVIE", Main = format is "TV" or "TV_SHORT" or "MOVIE" or "ONA" or null, Year = Number(m, "seasonYear") ?? y,
            Starts = y is >= 1900 and < 3000 && mo is >= 1 and <= 12 && d is >= 1 && d <= DateTime.DaysInMonth(y.Value, mo.Value) ? new DateOnly(y.Value, mo.Value, d.Value) : null,
            Status = Text(m, "status") ?? "", Episodes = Number(m, "episodes") ?? 0, Minutes = Number(m, "duration") ?? 0, Score = Number(m, "averageScore") ?? 0, Fans = Number(m, "popularity") ?? 0, Trending = Number(m, "trending") ?? 0,
            Next = Get(m, "nextAiringEpisode") is { } next && Number(next, "episode") is { } e && Number(next, "airingAt") is { } at ? (e, at) : null,
            Genres = [.. Many(m, "genres").Select(g => g.GetString()).OfType<string>()],
            Tags = [.. Many(m, "tags").Where(t => Number(t, "rank") >= 60 && !Flag(t, "isGeneralSpoiler") && !Flag(t, "isMediaSpoiler") && !Flag(t, "isAdult")).Select(t => Text(t, "name")).OfType<string>().Take(10)],
            Cover = Picture(Text(cover, "extraLarge")), Banner = Picture(Text(m, "bannerImage")),
            Colour = Text(cover, "color") is { Length: 7 } c && uint.TryParse(c.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb) ? rgb : null,
            Trailer = Text(trailer, "site") == "youtube" && Text(trailer, "id") is { } v && Video().IsMatch(v) ? v : null,
            Studio = Many(Get(m, "studios"), "nodes").Select(s => Text(s, "name")).FirstOrDefault(),
            Places = [.. Many(m, "externalLinks").Where(l => Text(l, "type") == "STREAMING" && !Flag(l, "isDisabled")).Select(l => (Site: Text(l, "site"), Url: Text(l, "url"))).Where(l => l.Site is not null && Leads(l.Url)).Select(l => new AnimePlace(l.Site!, l.Url!)).DistinctBy(l => l.Site)],
            Voices = [.. Many(Get(m, "reviews"), "nodes").Select(Voice).OfType<AnimeVoice>()],
            Likes = [.. Many(Get(m, "recommendations"), "nodes").Select(n => (Id: Number(Get(n, "mediaRecommendation"), "id") ?? 0, Votes: Number(n, "rating") ?? 0)).Where(l => l is { Id: > 0, Votes: > 0 })],
            After = [.. Many(Get(m, "relations"), "edges").Where(r => Text(r, "relationType") is "PREQUEL" or "PARENT" && Text(Get(r, "node"), "type") == "ANIME").Select(r => Number(Get(r, "node"), "id") ?? 0).Where(i => i > 0)],
        };
    }

    private static AnimeVoice? Voice(JsonElement r)
    {
        if (Text(r, "summary") is not { } said || Text(Get(r, "user"), "name") is not { Length: > 0 and < 60 } by) return null;
        var text = Marks().Replace(said, "").ReplaceLineEndings(" ").Trim().Trim('"', '“', '”').Trim();
        var (votes, liked) = (Number(r, "ratingAmount") ?? 0, Number(r, "rating") ?? 0);
        return AnimeTitle.Safe(text) ? new(text, by, Number(r, "score") ?? 0, votes, votes > 0 ? Math.Clamp(liked / (double)votes, 0, 1) : 0) : null;
    }

    /// <summary>A link to a title. One that only leads to the front page or to a channel is no place to watch it.</summary>
    internal static bool Leads(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "https" or "http" && u.IsDefaultPort && u.AbsolutePath.Trim('/').Length > 0
        && !(u.Host.EndsWith("youtube.com", StringComparison.OrdinalIgnoreCase) && !u.AbsolutePath.StartsWith("/watch", StringComparison.Ordinal) && !u.AbsolutePath.StartsWith("/playlist", StringComparison.Ordinal));

    /// <summary>Pictures come only from AniList's own store of them.</summary>
    private static string? Picture(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.IsDefaultPort && u.Host.EndsWith(".anilist.co", StringComparison.OrdinalIgnoreCase) ? url : null;

    private static JsonElement? Get(JsonElement? e, string name) => e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v : null;
    private static string? Text(JsonElement? e, string name) => Get(e, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;
    private static int? Number(JsonElement? e, string name) => Get(e, name) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt32(out var n) ? n : null;
    private static bool Flag(JsonElement? e, string name) => Get(e, name) is { ValueKind: JsonValueKind.True };
    private static IEnumerable<JsonElement> Many(JsonElement? e, string name) => Get(e, name) is { ValueKind: JsonValueKind.Array } v ? v.EnumerateArray() : [];

    [GeneratedRegex(@"\A[\w-]{11}\z")] private static partial Regex Video();
    [GeneratedRegex(@"[_*~`#]+|<[^>]{0,40}>")] private static partial Regex Marks();
}
