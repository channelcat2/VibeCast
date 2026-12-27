using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace VibeCast.Core;

/// <summary>One way to watch a title on a service. Kind is "subscription", "free", "ads", "rent" or "buy". Price is as the store writes it, such as "$3.99".</summary>
public sealed record CatalogOffer(string Service, string ServiceId, string Kind, string Quality, string? Price, double? PriceValue, string Url);

/// <summary>A service a title is on, with what it costs there, the way the title page lists it.</summary>
/// <param name="Detail">Such as "Included with subscription" or "Rent $3.99 · Buy $14.99".</param>
/// <param name="Costs">Only to rent or buy there.</param>
public sealed record Platform(string Service, string ServiceId, string Detail, string Url, bool Costs)
{
    /// <summary>The ways to watch it there, the cheapest price of each: Kind is "subscription", "free", "ads", "rent" or "buy".</summary>
    public IReadOnlyList<(string Kind, string? Price)> Ways { get; init; } = [];
    /// <summary>"4K", "HD" or nothing.</summary>
    public string Quality { get; init; } = "";
}

/// <summary>A film or series as JustWatch knows it: what it is, and where it can be watched. Type is "movie" or "show".</summary>
public sealed class CatalogTitle
{
    public string Id { get; init; } = "";
    public string Type { get; init; } = "movie";
    public string Title { get; init; } = "";
    public int? Year { get; init; }
    public string Description { get; init; } = "";
    public int Minutes { get; init; }
    public int Seasons { get; init; }
    public string? Poster { get; init; }
    public string? Backdrop { get; init; }
    public double? Imdb { get; init; }
    public int? TmdbId { get; init; }
    public List<string> Genres { get; init; } = [];
    public List<CatalogOffer> Offers { get; init; } = [];
    /// <summary>Its trailer on YouTube, when JustWatch knows one.</summary>
    public (string Id, string Name)? Trailer { get; init; }

    /// <summary>The services it is on, those it comes with or is free on first, then the stores.</summary>
    public List<Platform> Platforms => Catalog.Summarize(Offers);

    /// <summary>The line under its name in a row: its year and where it is.</summary>
    public string Note
    {
        get
        {
            var p = Platforms;
            var where = p.FirstOrDefault(x => !x.Costs) is { } free ? free.Service
                : p.Where(x => x.Costs).Select(x => Catalog.Cheapest(Offers.Where(o => o.ServiceId == x.ServiceId))).OfType<CatalogOffer>().MinBy(o => o.PriceValue) is { } c ? $"From {c.Price}" : "";
            return string.Join(" · ", new[] { Year?.ToString(CultureInfo.InvariantCulture) ?? "", where }.Where(s => s.Length > 0));
        }
    }

    /// <summary>Looks like a title of Plex, so the rows and pages can show it.</summary>
    public PlexItem ToItem() => new()
    {
        RatingKey = "jw:" + Id, Type = Type, Title = Title, Year = Year, Summary = Description, Thumb = Poster, Art = Backdrop ?? Poster,
        AudienceRating = Imdb, AudienceRatingImage = Imdb is null ? null : "imdb://image.rating", Duration = Minutes * 60_000L,
        Genre = Genres.Select(g => new PlexTag { Tag = g }).ToList(), Catalog = this,
    };
}

/// <summary>
/// Films and series from JustWatch's public catalogue, with the services each is on and what they cost there. It needs no
/// account or key. Answers are kept for a while, so the same words cost nothing the second time.
/// </summary>
public sealed class Catalog
{
    private const string Api = "https://apis.justwatch.com/graphql", Pictures = "https://images.justwatch.com";
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(20);
    private static readonly HttpClient Http = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2) })
    {
        Timeout = TimeSpan.FromSeconds(12),
    };

    private readonly Dictionary<string, (DateTime At, Task<List<CatalogTitle>> Titles)> _known = [];

    /// <summary>Two letters, such as US. Prices are in its money.</summary>
    public string Country { get; }
    public string Language { get; }

    public Catalog(string? country = null, string? language = null)
    {
        Country = country ?? Region();
        Language = language ?? "en";
    }

    /// <summary>Where Windows says this PC is, which is where the services sell.</summary>
    private static string Region()
    {
        try { return RegionInfo.CurrentRegion.TwoLetterISORegionName is { Length: 2 } r && r.All(char.IsAsciiLetter) ? r.ToUpperInvariant() : "US"; }
        catch (ArgumentException) { return "US"; }
    }

    /// <summary>Films and series that fit the words, the most watched first.</summary>
    public Task<List<CatalogTitle>> SearchAsync(string words, CancellationToken ct = default)
    {
        var key = words.Trim().ToLowerInvariant();
        Task<List<CatalogTitle>> task;
        lock (_known)
        {
            if (!_known.TryGetValue(key, out var k) || k.Titles.IsFaulted || k.Titles.IsCanceled || DateTime.UtcNow - k.At > Keep)
            {
                if (_known.Count > 200) _known.Clear();
                k = (DateTime.UtcNow, Fetch(key));
                _known[key] = k;
            }
            task = k.Titles;
        }
        // Somebody who types on does not stop the question, which the next letters may want too.
        return task.WaitAsync(ct);
    }

    private Task<List<CatalogTitle>> Fetch(string words) => Fetch(words, words, null);
    private async Task<List<CatalogTitle>> Fetch(string? words, string? relevant, object? on)
    {
        var body = JsonSerializer.Serialize(on ?? new Dictionary<string, object>
        {
            ["operationName"] = "Search",
            ["variables"] = new Dictionary<string, object> { ["q"] = words!, ["country"] = Country, ["language"] = Language, ["first"] = 16 },
            ["query"] = Query,
        });
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var r = await Http.PostAsync(Api, content).ConfigureAwait(false);
        r.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStreamAsync().ConfigureAwait(false));
        return relevant is null ? Parse(doc.RootElement) : Relevant(relevant, Parse(doc.RootElement));
    }

    /// <summary>The most watched films and series that come with a subscription to a service here.</summary>
    /// <param name="service">Its short name in the catalogue, such as "nfx", see <see cref="PrizeSources.Services"/>.</param>
    /// <param name="kind">"MOVIE", "SHOW" or null for both.</param>
    public async Task<List<CatalogTitle>> OnAsync(string service, IReadOnlyList<string> genres, int? from, int? to, string? kind, int page, CancellationToken ct = default)
    {
        // A name that the catalogue doesn't have in this country would bring everything there is.
        if (!(await Packages(ct).ConfigureAwait(false)).Contains(service)) return [];
        const int many = 40; // As one page of its website shows, for one selection of prizes. Its lists are never collected.
        var key = $"on|{service}|{string.Join(',', genres)}|{from}|{to}|{kind}|{page}";
        Task<List<CatalogTitle>> task;
        lock (_known)
        {
            if (!_known.TryGetValue(key, out var k) || k.Titles.IsFaulted || k.Titles.IsCanceled || DateTime.UtcNow - k.At > Keep)
            {
                if (_known.Count > 200) _known.Clear();
                var filter = new Dictionary<string, object> { ["packages"] = new[] { service }, ["monetizationTypes"] = new[] { "FLATRATE", "FREE", "ADS" }, ["objectTypes"] = kind is null ? new[] { "MOVIE", "SHOW" } : [kind] };
                if (genres.Count > 0) filter["genres"] = genres;
                if (from is not null || to is not null) filter["releaseYear"] = new Dictionary<string, int?> { ["min"] = from, ["max"] = to };
                k = (DateTime.UtcNow, Fetch(null, null, new Dictionary<string, object>
                {
                    ["operationName"] = "On",
                    ["variables"] = new Dictionary<string, object> { ["country"] = Country, ["language"] = Language, ["first"] = many, ["offset"] = page * many, ["filter"] = filter },
                    ["query"] = OnQuery,
                }));
                _known[key] = k;
            }
            task = k.Titles;
        }
        return await task.WaitAsync(ct).ConfigureAwait(false);
    }

    private Task<HashSet<string>>? _packages;
    /// <summary>The short names of the services there are in this country.</summary>
    private Task<HashSet<string>> Packages(CancellationToken ct)
    {
        lock (_known)
        {
            if (_packages is null || _packages.IsFaulted || _packages.IsCanceled) _packages = Read();
            return _packages.WaitAsync(ct);
        }
        async Task<HashSet<string>> Read()
        {
            using var content = new StringContent(JsonSerializer.Serialize(new { query = "query Packages($country: Country!) { packages(country: $country, platform: WEB) { shortName } }", variables = new { country = Country } }), Encoding.UTF8, "application/json");
            using var r = await Http.PostAsync(Api, content).ConfigureAwait(false);
            r.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStreamAsync().ConfigureAwait(false));
            return doc.RootElement.TryGetProperty("data", out var data) && data.TryGetProperty("packages", out var all) && all.ValueKind == JsonValueKind.Array ? [.. all.EnumerateArray().Select(p => Str(p, "shortName")).OfType<string>()] : [];
        }
    }

    private const string OnQuery = """
        query On($country: Country!, $language: Language!, $first: Int!, $offset: Int, $filter: TitleFilter) {
          popularTitles(country: $country, first: $first, offset: $offset, filter: $filter) {
            edges { node {
              id objectType
              content(country: $country, language: $language) { title originalReleaseYear externalIds { tmdbId } }
            } }
          }
        }
        """;

    /// <summary>The best few, and after them only titles that have one of the words in their name. JustWatch fills up with whatever is popular.</summary>
    public static List<CatalogTitle> Relevant(string words, List<CatalogTitle> titles)
    {
        var parts = words.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Plain).Where(w => w.Length >= 3).ToList();
        if (parts.Count == 0) return titles;
        return titles.Where((t, i) => i < 4 || parts.Any(Plain(t.Title).Contains)).ToList();
    }

    private const string Query = """
        query Search($q: String!, $country: Country!, $language: Language!, $first: Int!) {
          popularTitles(country: $country, first: $first, filter: { searchQuery: $q, objectTypes: [MOVIE, SHOW] }) {
            edges { node {
              id objectType
              content(country: $country, language: $language) {
                title originalReleaseYear shortDescription runtime posterUrl
                backdrops { backdropUrl }
                scoring { imdbScore }
                externalIds { tmdbId }
                genres { translation(language: $language) }
                clips { externalId provider name }
              }
              ... on Show { totalSeasonCount }
              offers(country: $country, platform: WEB) {
                monetizationType presentationType retailPrice(language: $language) retailPriceValue standardWebURL
                package { clearName technicalName }
              }
            } }
          }
        }
        """;

    /// <summary>Reads JustWatch's answer. Anything odd in it is left out rather than shown.</summary>
    public static List<CatalogTitle> Parse(JsonElement root)
    {
        var list = new List<CatalogTitle>();
        if (!root.TryGetProperty("data", out var data) || !data.TryGetProperty("popularTitles", out var titles) || !titles.TryGetProperty("edges", out var edges) || edges.ValueKind != JsonValueKind.Array) return list;
        foreach (var edge in edges.EnumerateArray())
        {
            if (!edge.TryGetProperty("node", out var n) || !n.TryGetProperty("content", out var c) || c.ValueKind != JsonValueKind.Object) continue;
            var type = Str(n, "objectType") switch { "MOVIE" => "movie", "SHOW" => "show", _ => null };
            var id = Str(n, "id");
            var title = Str(c, "title");
            if (type is null || id is null || title is null || !id.All(char.IsAsciiLetterOrDigit)) continue;
            var offers = new List<CatalogOffer>();
            if (n.TryGetProperty("offers", out var os) && os.ValueKind == JsonValueKind.Array)
                foreach (var o in os.EnumerateArray())
                {
                    var kind = Str(o, "monetizationType") switch { "FLATRATE" => "subscription", "FREE" => "free", "ADS" => "ads", "RENT" => "rent", "BUY" => "buy", _ => null };
                    var url = Str(o, "standardWebURL");
                    if (kind is null || !o.TryGetProperty("package", out var p) || Str(p, "clearName") is not { } service || Str(p, "technicalName") is not { } serviceId) continue;
                    if (service.Contains("DVD", StringComparison.OrdinalIgnoreCase) || service.Contains("Blu-ray", StringComparison.OrdinalIgnoreCase)) continue; // Discs in the post, not something to watch here.
                    if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("https" or "http")) continue;
                    var quality = Str(o, "presentationType") switch { "_4K" => "4K", "HD" => "HD", "SD" => "SD", _ => "" };
                    var price = kind is "rent" or "buy" ? Str(o, "retailPrice") : null;
                    var value = kind is "rent" or "buy" && o.TryGetProperty("retailPriceValue", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : (double?)null;
                    offers.Add(new(service, serviceId, kind, quality, price, value, u.Scheme == "http" ? "https" + url![4..] : url!));
                }
            var imdb = c.TryGetProperty("scoring", out var s) && s.ValueKind == JsonValueKind.Object && s.TryGetProperty("imdbScore", out var i) && i.ValueKind == JsonValueKind.Number ? i.GetDouble() : (double?)null;
            list.Add(new CatalogTitle
            {
                Id = id, Type = type, Title = title, Description = Str(c, "shortDescription") ?? "",
                Year = c.TryGetProperty("originalReleaseYear", out var y) && y.ValueKind == JsonValueKind.Number ? y.GetInt32() : null,
                Minutes = c.TryGetProperty("runtime", out var m) && m.ValueKind == JsonValueKind.Number ? m.GetInt32() : 0,
                Seasons = n.TryGetProperty("totalSeasonCount", out var se) && se.ValueKind == JsonValueKind.Number ? se.GetInt32() : 0,
                Poster = Picture(Str(c, "posterUrl"), "s592"),
                Backdrop = c.TryGetProperty("backdrops", out var b) && b.ValueKind == JsonValueKind.Array ? b.EnumerateArray().Select(x => Picture(Str(x, "backdropUrl"), "s1920")).FirstOrDefault(x => x is not null) : null,
                Imdb = imdb is > 0 ? imdb : null,
                TmdbId = c.TryGetProperty("externalIds", out var e) && e.ValueKind == JsonValueKind.Object && int.TryParse(Str(e, "tmdbId"), out var t) ? t : null,
                Genres = c.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array ? g.EnumerateArray().Select(x => Str(x, "translation")).OfType<string>().Take(3).ToList() : [],
                Offers = offers,
                Trailer = Trailer(c),
            });
        }
        return list;
    }

    /// <summary>The YouTube video of its trailer: the official one in English when there are several, as JustWatch lists dubbed and subtitled ones too.</summary>
    public static (string Id, string Name)? Trailer(JsonElement content)
    {
        if (!content.TryGetProperty("clips", out var clips) || clips.ValueKind != JsonValueKind.Array) return null;
        var all = clips.EnumerateArray().Where(c => Str(c, "provider") == "YOUTUBE")
            .Select(c => (Id: Str(c, "externalId") ?? "", Name: Str(c, "name") ?? ""))
            .Where(c => c.Id.Length == 11 && c.Id.All(x => char.IsAsciiLetterOrDigit(x) || x is '-' or '_')).ToList();
        if (all.Count == 0) return null;
        static bool Foreign(string n) => n.Contains("Tráiler", StringComparison.OrdinalIgnoreCase) || n.Contains("Oficial", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Subtitulad", StringComparison.OrdinalIgnoreCase) || n.Contains("Doblad", StringComparison.OrdinalIgnoreCase) || n.Contains("Bande-annonce", StringComparison.OrdinalIgnoreCase);
        return all.OrderBy(c => Foreign(c.Name)).ThenByDescending(c => c.Name.Contains("Trailer", StringComparison.OrdinalIgnoreCase)).First();
    }

    /// <summary>A picture of JustWatch, such as "/poster/249473713/{profile}/dune-2021.{format}". Only its own pictures, as JPEG, which Windows can read.</summary>
    public static string? Picture(string? path, string profile) =>
        path is { Length: > 1 and < 200 } && path[0] == '/' && path.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.' or '{' or '}')
            ? Pictures + path.Replace("{profile}", profile).Replace("{format}", "jpg") : null;

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null,
        } : null;

    /// <summary>One line for each service: those it comes with or is free on first, then the stores, cheapest first.</summary>
    public static List<Platform> Summarize(IEnumerable<CatalogOffer> offers)
    {
        var list = new List<(Platform P, int Rank, double Price)>();
        foreach (var g in offers.GroupBy(o => o.ServiceId))
        {
            var parts = new List<string>();
            var all = g.ToList();
            if (all.Any(o => o.Kind == "subscription")) parts.Add("Included with subscription");
            if (all.Any(o => o.Kind == "free")) parts.Add("Free");
            else if (all.Any(o => o.Kind == "ads")) parts.Add("Free with ads");
            var rent = Cheapest(all.Where(o => o.Kind == "rent"));
            var buy = Cheapest(all.Where(o => o.Kind == "buy"));
            if (rent is not null) parts.Add("Rent " + rent.Price);
            if (buy is not null) parts.Add("Buy " + buy.Price);
            if (parts.Count == 0) continue;
            var ways = new List<(string, string?)>();
            if (all.Any(o => o.Kind == "subscription")) ways.Add(("subscription", null));
            if (all.Any(o => o.Kind == "free")) ways.Add(("free", null));
            else if (all.Any(o => o.Kind == "ads")) ways.Add(("ads", null));
            if (rent is not null) ways.Add(("rent", rent.Price));
            if (buy is not null) ways.Add(("buy", buy.Price));
            var best = all.Any(o => o.Quality == "4K") ? "4K" : all.Any(o => o.Quality == "HD") ? "HD" : "";
            if (best.Length > 0) parts.Add(best);
            var costs = !all.Any(o => o.Kind is "subscription" or "free" or "ads");
            var first = all.FirstOrDefault(o => o.Kind is "subscription" or "free" or "ads") ?? rent ?? buy ?? all[0];
            // The big services come first, then free ones and the stores. Cable channels and channels inside other services go last.
            var rank = all.Any(o => o.Kind == "subscription") && Majors.Contains(Plain(first.Service)) ? 0 : !costs && all.Any(o => o.Kind is "free" or "ads") ? 1 : costs ? 2 : 3;
            list.Add((new Platform(first.Service, g.Key, string.Join(" · ", parts), first.Url, costs) { Ways = ways, Quality = best }, rank, Math.Min(rent?.PriceValue ?? double.MaxValue, buy?.PriceValue ?? double.MaxValue)));
        }
        return list.OrderBy(x => x.Rank).ThenBy(x => x.Price).Select(x => x.P).ToList();
    }

    private static readonly HashSet<string> Majors =
        ["netflix", "disneyplus", "hbomax", "max", "hulu", "amazonprimevideo", "primevideo", "appletvplus", "peacock", "peacockpremium", "peacockpremiumplus", "paramountplus", "crunchyroll", "youtubepremium"];

    /// <summary>The title of JustWatch that is this one: by its TMDB number, or by name and year.</summary>
    public static CatalogTitle? Same(IEnumerable<CatalogTitle> found, string type, string title, int? year, int? tmdb)
    {
        var kind = type == "tv" ? "show" : type;
        var same = found.Where(t => t.Type == kind).ToList();
        if (tmdb is > 0 && same.FirstOrDefault(t => t.TmdbId == tmdb) is { } byId) return byId;
        var name = Plain(title);
        return same.FirstOrDefault(t => Plain(t.Title) == name && (year is null || t.Year is null || Math.Abs(t.Year.Value - year.Value) <= 1));
    }

    /// <summary>The cheapest of these that says what it costs.</summary>
    public static CatalogOffer? Cheapest(IEnumerable<CatalogOffer> offers) =>
        offers.Where(o => o.Price is { Length: > 0 } && o.PriceValue is > 0).MinBy(o => o.PriceValue);

    /// <summary>The title of Plex that is this one: by its TMDB number, or by name and year.</summary>
    public static PlexItem? InPlex(CatalogTitle t, IEnumerable<PlexItem> plex)
    {
        var same = plex.Where(p => p.Type == t.Type).ToList();
        if (t.TmdbId is { } id && same.FirstOrDefault(p => p.TmdbId == id) is { } byId) return byId;
        var name = Plain(t.Title);
        return same.FirstOrDefault(p => p.TmdbId is null || t.TmdbId is null ? Plain(p.Title) == name && (p.Year is null || t.Year is null || Math.Abs(p.Year.Value - t.Year.Value) <= 1) : false);
    }

    /// <summary>
    /// A copy with this name that Plex could not match, whose file has a wrong year. When something else of that name did come out in the year of the
    /// file, the copy is that.
    /// </summary>
    /// <param name="exists">Whether something of this type is called so and came out in that year.</param>
    public static PlexItem? Misdated(CatalogTitle t, IEnumerable<PlexItem> plex, Func<string, string, int, bool> exists)
    {
        var name = Plain(t.Title);
        return plex.FirstOrDefault(p => p.Unmatched && p.Type == t.Type && p.Year is { } year && Plain(p.Title) == name && !exists(p.Type, p.Title, year));
    }

    /// <summary>A name without case, accents or punctuation, so "Spider-Man: No Way Home" is "spidermannowayhome".</summary>
    public static string Plain(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.Normalize(NormalizationForm.FormD))
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }
}
