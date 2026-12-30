using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;

namespace VibeCast.Core;

/// <summary>
/// Plex's own catalog online (discover.provider.plex.tv): what is trending, new and coming, and titles like the ones that were watched.
/// It needs only the Plex sign-in, so Discover works for everyone, with or without Reelhound.
/// </summary>
public sealed class PlexOnline(HttpClient http, string clientId, Func<string?> token, string discover = "https://discover.provider.plex.tv")
{
    /// <summary>Recently released titles are listed by kind, so a few broad ones together make the lists of new films and series.</summary>
    private static readonly string[] Kinds = ["drama", "comedy", "action", "thriller", "crime", "documentary", "animation", "horror"];
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(20);
    private (DateTime At, List<FoundRow> Rows)? _rows;

    private static string E(string s) => Uri.EscapeDataString(s);

    private async Task<List<PlexItem>> Get(string path, CancellationToken ct) => (await Whole(path, ct).ConfigureAwait(false))?.Metadata ?? [];

    private async Task<PlexContainer?> Whole(string path, CancellationToken ct)
    {
        using var req = PlexAccount.Request(HttpMethod.Get, discover + path, clientId, token());
        using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        var body = await res.Content.ReadFromJsonAsync(PlexJson.Default.PlexResponse, ct).ConfigureAwait(false);
        return body?.MediaContainer;
    }

    /// <summary>For looking into the catalog while working on VibeCast.</summary>
    public async Task<string> RawAsync(string path, CancellationToken ct = default)
    {
        using var req = PlexAccount.Request(HttpMethod.Get, discover + path, clientId, token());
        using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
        return $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false)}";
    }

    /// <summary>Films and series only: no trailers, nor the empty places that some lists keep for later.</summary>
    internal static List<FoundTitle> Titles(IEnumerable<PlexItem> items) =>
        items.Where(i => i.Type is "movie" or "show" && i.RatingKey.Length > 0 && i.Title.Length > 0).DistinctBy(i => i.RatingKey).Select(From).ToList();

    /// <summary>The rows of Discover. Kept for a while, so going back to Discover is instant.</summary>
    public async Task<List<FoundRow>> RowsAsync(CancellationToken ct = default)
    {
        if (_rows is { } kept && DateTime.UtcNow - kept.At < Fresh) return kept.Rows;
        async Task<List<PlexItem>> Quietly(string path)
        {
            try { return await Get(path, ct).ConfigureAwait(false); }
            catch (HttpRequestException e) when (e.StatusCode is not null) { return []; } // One list that went away leaves the others.
        }
        var trending = Quietly("/hubs/sections/home/trending-plex");
        var coming = Quietly("/hubs/sections/home/coming-soon");
        var watchlisted = Quietly("/hubs/sections/home/top_watchlisted");
        var recent = Task.WhenAll(Kinds.Select(k => Quietly($"/library/categories/{k}/recently-released")));
        await Task.WhenAll(trending, coming, watchlisted, recent).ConfigureAwait(false);

        var today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        // Out already, newest first, and the same title only once although it is of several kinds.
        var released = Titles((await recent.ConfigureAwait(false)).SelectMany(x => x))
            .Where(t => t.Released is { } r && string.CompareOrdinal(r, today) <= 0).OrderByDescending(t => t.Released, StringComparer.Ordinal).ToList();
        var rows = new List<FoundRow>
        {
            new("trending", "Trending", Titles(await trending.ConfigureAwait(false))),
            new("new-movies", "New films", released.Where(t => t.Type == "movie").Take(40).ToList()),
            new("new-shows", "New series", released.Where(t => t.Type == "tv").Take(40).ToList()),
            new("coming", "Coming soon", Titles(await coming.ConfigureAwait(false)).OrderBy(t => t.Released ?? "9", StringComparer.Ordinal).ToList()),
            new("watchlisted", "Most watchlisted this week", Titles(await watchlisted.ConfigureAwait(false))),
        };
        rows.RemoveAll(r => r.Items.Count == 0);
        if (rows.Count > 0) _rows = (DateTime.UtcNow, rows);
        return rows;
    }

    /// <summary>Films and series like the ones that were watched, taking turns between them so no single one fills the row.</summary>
    public async Task<List<FoundTitle>> RecommendAsync(IEnumerable<PlexItem> watched, CancellationToken ct = default)
    {
        var seeds = watched.Select(i => IdOf(i.GuidUri)).OfType<string>().Distinct().Take(5).ToList();
        if (seeds.Count == 0) return [];
        var lists = await Task.WhenAll(seeds.Select(async id =>
        {
            try { return Titles(await Get($"/library/metadata/{E(id)}/similarTitles", ct).ConfigureAwait(false)); }
            catch (HttpRequestException e) when (e.StatusCode is not null) { return []; }
        })).ConfigureAwait(false);
        var seen = new HashSet<string>(seeds);
        var mixed = new List<FoundTitle>();
        for (var i = 0; mixed.Count < 40 && lists.Any(l => l.Count > i); i++)
            foreach (var l in lists)
                if (i < l.Count && seen.Add(l[i].PlexId!)) mixed.Add(l[i]);
        return mixed;
    }

    /// <summary>Everything about one title, with its TMDB number, which is how Reelhound knows it.</summary>
    public async Task<FoundTitle?> TitleAsync(string plexId, CancellationToken ct = default) =>
        (await Get($"/library/metadata/{E(plexId)}?includeGuids=1", ct).ConfigureAwait(false)).Where(i => i.Type is "movie" or "show").Select(From).FirstOrDefault();

    private bool _single;

    /// <summary>Where the posters of these titles are, null for one that has none. Several at once in one request. Titles that were not answered are left out.</summary>
    public async Task<Dictionary<string, string?>> PostersAsync(IReadOnlyList<string> plexIds, CancellationToken ct = default)
    {
        var found = new Dictionary<string, string?>();
        void Take(IEnumerable<PlexItem> items) { foreach (var i in items) found[IdOf(i.GuidUri) ?? i.RatingKey] = i.Thumb; }
        if (!_single && plexIds.Count > 1)
        {
            try { Take(await Get($"/library/metadata/{string.Join(',', plexIds.Select(E))}", ct).ConfigureAwait(false)); }
            catch (HttpRequestException e) when (e.StatusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.NotFound) { }
            // Not one of several: then it only takes them one by one.
            if (found.Count <= 1) _single = true;
        }
        if (_single || plexIds.Count == 1)
        {
            using var few = new SemaphoreSlim(6);
            var down = false; // Then the rest isn't asked for either.
            foreach (var list in await Task.WhenAll(plexIds.Where(i => !found.ContainsKey(i)).Select(async id =>
            {
                await few.WaitAsync(ct).ConfigureAwait(false);
                try { return down ? [] : await Get($"/library/metadata/{E(id)}", ct).ConfigureAwait(false); }
                catch (HttpRequestException e) when (e.StatusCode is System.Net.HttpStatusCode.NotFound) { return [new PlexItem { RatingKey = id }]; }
                catch (HttpRequestException) { down = true; return []; }
                finally { few.Release(); }
            })).ConfigureAwait(false)) Take(list);
        }
        return found;
    }

    /// <summary>The episodes of a series that come out on this day or later. They are in the last seasons, so only two of them are looked at, one after the other. Specials are left out.</summary>
    public async Task<List<UpcomingEpisode>> UpcomingAsync(string showId, DateOnly first, CancellationToken ct = default)
    {
        var found = new List<UpcomingEpisode>();
        foreach (var s in (await Last(showId, ct).ConfigureAwait(false)).Where(s => s is { Type: "season", Index: > 0, RatingKey.Length: > 0, LeafCount: not 0 }).OrderByDescending(s => s.Index).Take(2))
            found.AddRange(from e in await Last(IdOf(s.GuidUri) ?? s.RatingKey, ct).ConfigureAwait(false)
                where e is { Type: "episode", Index: not null } && Upcoming.DayOf(e.OriginallyAvailableAt) >= first && (IdOf(e.GuidUri) ?? e.RatingKey).Length > 0
                select new UpcomingEpisode(IdOf(e.GuidUri) ?? e.RatingKey, s.Index!.Value, s.Title is { Length: > 0 } t ? t : $"Season {s.Index}", e.Index!.Value, e.Title, e.OriginallyAvailableAt!, e.Summary, e.Thumb));
        return found;
    }

    /// <summary>The last hundred parts of a series or season.</summary>
    private async Task<List<PlexItem>> Last(string id, CancellationToken ct)
    {
        const int many = 100;
        Task<PlexContainer?> From(int start) => Whole($"/library/metadata/{E(id)}/children?X-Plex-Container-Start={start}&X-Plex-Container-Size={many}", ct);
        var first = await From(0).ConfigureAwait(false);
        var all = first?.Metadata ?? [];
        return first?.TotalSize is { } total && total > all.Count && all.Count > 0 ? (await From(Math.Max(0, total - many)).ConfigureAwait(false))?.Metadata ?? all : all;
    }

    private readonly Dictionary<string, TitleDetails> _details = [];

    /// <summary>Scores, critics, director and cast of a title. Kept, as they hardly change.</summary>
    public async Task<TitleDetails?> DetailsAsync(string plexId, CancellationToken ct = default)
    {
        lock (_details) if (_details.TryGetValue(plexId, out var kept)) return kept;
        using var req = PlexAccount.Request(HttpMethod.Get, $"{discover}/library/metadata/{E(plexId)}?includeGuids=1&includeReviews=1", clientId, token());
        using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
        if (!doc.RootElement.TryGetProperty("MediaContainer", out var mc) || !mc.TryGetProperty("Metadata", out var list) || list.ValueKind != JsonValueKind.Array
            || list.GetArrayLength() == 0) return null;
        var details = TitleDetails.Parse(list[0]);
        lock (_details) _details[plexId] = details;
        return details;
    }

    /// <summary>The number in Plex's catalog of a film or series known by its name and year, such as one found on JustWatch.</summary>
    public async Task<string?> FindAsync(string title, int? year, bool series, CancellationToken ct = default)
    {
        using var req = PlexAccount.Request(HttpMethod.Get,
            $"{discover}/library/search?query={E(title)}&searchTypes={(series ? "tv" : "movies")}&searchProviders=discover&limit=10", clientId, token());
        using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
        return Match(doc.RootElement, title, year, series);
    }

    /// <summary>The same name, and the same year give or take one, as years differ between countries.</summary>
    public static string? Match(JsonElement root, string title, int? year, bool series)
    {
        if (!root.TryGetProperty("MediaContainer", out var mc) || !mc.TryGetProperty("SearchResults", out var groups) || groups.ValueKind != JsonValueKind.Array) return null;
        var name = Catalog.Plain(title);
        foreach (var g in groups.EnumerateArray())
        {
            if (!g.TryGetProperty("SearchResult", out var results) || results.ValueKind != JsonValueKind.Array) continue;
            foreach (var r in results.EnumerateArray())
            {
                if (!r.TryGetProperty("Metadata", out var m) || m.ValueKind != JsonValueKind.Object) continue;
                var type = m.TryGetProperty("type", out var t) ? t.GetString() : null;
                var their = m.TryGetProperty("title", out var n) ? n.GetString() ?? "" : "";
                int? y = m.TryGetProperty("year", out var yy) && yy.ValueKind == JsonValueKind.Number ? yy.GetInt32() : null;
                if (type != (series ? "show" : "movie") || Catalog.Plain(their) != name || (year is { } a && y is { } b && Math.Abs(a - b) > 1)) continue;
                if (IdOf(m.TryGetProperty("guid", out var guid) ? guid.GetString() : null) is { } id) return id;
            }
        }
        return null;
    }

    /// <summary>What the catalog finds for the name of a film or series, to choose from. See <see cref="TitleRatings"/>.</summary>
    public async Task<List<TitleFound>> SearchAsync(string title, bool series, CancellationToken ct = default)
    {
        using var req = PlexAccount.Request(HttpMethod.Get,
            $"{discover}/library/search?query={E(title)}&searchTypes={(series ? "tv" : "movies")}&searchProviders=discover&limit=20", clientId, token());
        using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
        return Found(doc.RootElement);
    }

    /// <summary>Reads the answer to a search.</summary>
    public static List<TitleFound> Found(JsonElement root)
    {
        var list = new List<TitleFound>();
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("MediaContainer", out var mc) || !mc.TryGetProperty("SearchResults", out var groups) || groups.ValueKind != JsonValueKind.Array) return list;
        foreach (var g in groups.EnumerateArray())
        {
            if (!g.TryGetProperty("SearchResult", out var results) || results.ValueKind != JsonValueKind.Array) continue;
            foreach (var r in results.EnumerateArray())
            {
                if (!r.TryGetProperty("Metadata", out var m) || m.ValueKind != JsonValueKind.Object) continue;
                string? Text(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                double Number(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
                if (Text("type") is not ("movie" or "show") || IdOf(Text("guid")) is not { } id || Text("title") is not { Length: > 0 } title) continue;
                list.Add(new(id, title, Text("type") == "show", (int)Number("year"), (int)Math.Round(Number("duration") / 60_000), (int)Number("childCount"), (int)Number("leafCount")));
            }
        }
        return list;
    }

    /// <summary>Whether the title is on the Plex watchlist of whoever is signed in.</summary>
    public async Task<bool> OnWatchlistAsync(string plexId, CancellationToken ct = default)
    {
        using var req = PlexAccount.Request(HttpMethod.Get, $"{discover}/library/metadata/{E(plexId)}/userState", clientId, token());
        using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
        if (!doc.RootElement.TryGetProperty("MediaContainer", out var mc) || !mc.TryGetProperty("UserState", out var us)) return false;
        var state = us.ValueKind == JsonValueKind.Array ? us.EnumerateArray().FirstOrDefault() : us;
        return state.ValueKind == JsonValueKind.Object && state.TryGetProperty("watchlistedAt", out var at) && at.ValueKind == JsonValueKind.Number;
    }

    public async Task SetWatchlistAsync(string plexId, bool on, CancellationToken ct = default)
    {
        using var req = PlexAccount.Request(HttpMethod.Put, $"{discover}/actions/{(on ? "addToWatchlist" : "removeFromWatchlist")}?ratingKey={E(plexId)}", clientId, token());
        using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
    }

    /// <summary>The number in "plex://movie/5d77…", or null for a name that is not Plex's own.</summary>
    public static string? IdOf(string? guid) =>
        guid is not null && guid.StartsWith("plex://", StringComparison.Ordinal) && guid[7..].Split('/') is [{ Length: > 0 } kind, { Length: > 0 and < 64 } id] && kind.All(char.IsAsciiLetter)
        && id.All(char.IsAsciiLetterOrDigit) ? id : null;

    /// <summary>A smaller copy of a picture of Plex's catalog, made by Plex, so a row loads quickly. Only for pictures on the web.</summary>
    public static string? Picture(string? url, int width, int height) =>
        url is not null && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? $"https://images.plex.tv/photo?width={width}&height={height}&minSize=1&upscale=1&url={E(url)}" : null;

    internal static FoundTitle From(PlexItem i) => new()
    {
        Type = i.Type == "show" ? "tv" : "movie", Id = i.TmdbId ?? 0, PlexId = IdOf(i.GuidUri) ?? i.RatingKey, Title = i.Title,
        Year = i.Year?.ToString(CultureInfo.InvariantCulture) ?? "", Overview = i.Summary ?? "", Tagline = string.IsNullOrWhiteSpace(i.Tagline) ? null : i.Tagline,
        PosterUrl = Picture(i.Thumb, 300, 450), BackdropUrl = Picture(i.Art, 1280, 720), LogoUrl = i.Logo is { } logo && logo.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? logo : null,
        Rating = i.AudienceRating ?? i.Rating ?? 0, RatingImage = i.AudienceRating is > 0 ? i.AudienceRatingImage : i.RatingImage,
        Genres = i.Genres.Take(3).ToList(), Released = i.OriginallyAvailableAt, Minutes = i.Type == "movie" ? (int)(i.Duration / 60_000) : 0,
    };
}
