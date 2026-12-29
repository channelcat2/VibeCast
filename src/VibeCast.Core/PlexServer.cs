using System.Globalization;
using System.Net.Http.Json;

namespace VibeCast.Core;

/// <summary>How a library is put in order, and which of it is shown.</summary>
/// <param name="Sort">One of <see cref="Sorts"/>, by its key.</param>
/// <param name="Genre">The server's number for a genre, or null for all.</param>
public sealed record LibraryView(string Sort = "titleSort", bool Unwatched = false, string? Genre = null)
{
    public static readonly (string Key, string Name)[] Sorts =
    [
        ("titleSort", "A to Z"), ("addedAt:desc", "Recently added"), ("originallyAvailableAt:desc", "Release date"), ("audienceRating:desc", "Highest rated"), ("lastViewedAt:desc", "Recently watched"),
    ];
    public string SortName => Sorts.FirstOrDefault(s => s.Key == Sort).Name ?? Sorts[0].Name;

    /// <summary>What it adds to the address of a library. Letters are counted with the same choice, but have no order.</summary>
    internal string Filter(bool shows) => (Unwatched ? shows ? "&unwatchedLeaves=1" : "&unwatched=1" : "") + (Genre is null ? "" : "&genre=" + Uri.EscapeDataString(Genre));
}

/// <summary>One Plex Media Server.</summary>
public sealed partial class PlexServer(HttpClient http, string clientId, string baseUri, string token)
{
    private readonly string _session = Guid.NewGuid().ToString("N");
    public string BaseUri { get; } = baseUri.TrimEnd('/');
    /// <summary>It is in the same home, so loading a little more than what is watched costs nothing.</summary>
    public bool IsNear { get; } = Nearby(baseUri);

    /// <summary>Whether an address leads to a computer in the same home. Plex writes the number into names such as 192-168-1-5.(...).plex.direct. When in doubt, it does not.</summary>
    public static bool Nearby(string uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u)) return false;
        var host = u.DnsSafeHost;
        if (host.EndsWith(".plex.direct", StringComparison.OrdinalIgnoreCase)) { host = host.Split('.')[0]; host = host.Count(c => c == '-') == 3 && !host.Contains("--") ? host.Replace('-', '.') : host.Replace('-', ':'); }
        if (!System.Net.IPAddress.TryParse(host, out var a)) return host.Equals("localhost", StringComparison.OrdinalIgnoreCase);
        return HomeNetwork.IsHome(a) && a.MapToIPv4().GetAddressBytes()[0] != 100; // Tailscale's addresses may be anywhere.
    }

    private static string E(string s) => Uri.EscapeDataString(s);

    /// <summary>Told after each answer: what was asked, without anything personal in it, and how many milliseconds it took until all of it was read. From any thread.</summary>
    public static Action<string, double>? Answered { get; set; }

    private async Task<PlexContainer> Get(string path, CancellationToken ct)
    {
        var began = System.Diagnostics.Stopwatch.GetTimestamp();
        using var req = PlexAccount.Request(HttpMethod.Get, BaseUri + path, clientId, token);
        using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        var body = await res.Content.ReadFromJsonAsync(PlexJson.Default.PlexResponse, ct).ConfigureAwait(false);
        Answered?.Invoke(path.Split('?')[0], System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds);
        return body?.MediaContainer ?? new PlexContainer();
    }

    /// <summary>For test runs against a real library: places, watched marks and chosen tracks stay as they are on the server.</summary>
    public static bool ReadOnly { get; set; }

    private async Task Send(HttpMethod method, string path, CancellationToken ct)
    {
        if (ReadOnly) return;
        using var req = PlexAccount.Request(method, BaseUri + path, clientId, token);
        req.Headers.Add("X-Plex-Session-Identifier", _session);
        using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
    }

    public async Task<List<PlexDirectory>> GetLibrariesAsync(CancellationToken ct = default) =>
        (await Get("/library/sections", ct).ConfigureAwait(false)).Directory?
            .Where(d => d.Type is "movie" or "show").ToList() ?? [];

    public async Task<List<PlexHub>> GetHomeAsync(CancellationToken ct = default)
    {
        var hubs = (await Get("/hubs?count=24&excludeFields=summary", ct).ConfigureAwait(false)).Hub ?? [];
        foreach (var h in hubs)
            h.Metadata = h.Metadata?.Where(m => m.Type is "movie" or "show" or "season" or "episode").ToList();
        return hubs.Where(h => h.Metadata is { Count: > 0 }).ToList();
    }

    /// <summary>Films, series and episodes that fit these words, in groups, the best group first.</summary>
    public async Task<List<PlexHub>> SearchAsync(string words, CancellationToken ct = default)
    {
        var hubs = (await Get($"/hubs/search?query={E(words)}&limit=30&excludeFields=summary&includeGuids=1", ct).ConfigureAwait(false)).Hub ?? [];
        foreach (var h in hubs) h.Metadata = h.Metadata?.Where(m => m.Type is "movie" or "show" or "episode").ToList();
        return hubs.Where(h => h.Metadata is { Count: > 0 }).ToList();
    }

    public async Task<(List<PlexItem> Items, int Total)> GetLibraryPageAsync(
        PlexDirectory library, int start, int size, LibraryView? view = null, CancellationToken ct = default)
    {
        view ??= new();
        var c = await Get($"/library/sections/{E(library.Key)}/all?type={(library.Type == "show" ? 2 : 1)}&sort={E(view.Sort)}{view.Filter(library.Type == "show")}"
            + $"&excludeFields=summary&X-Plex-Container-Start={start}&X-Plex-Container-Size={size}", ct).ConfigureAwait(false);
        var items = c.Metadata ?? [];
        return (items, c.TotalSize ?? start + items.Count);
    }

    /// <summary>Films and series nobody here has started, the best rated and most fitting first. The choice changes daily.</summary>
    public async Task<List<PlexItem>> GetRecommendedAsync(int count, int day, CancellationToken ct = default)
    {
        var libraries = await GetLibrariesAsync(ct).ConfigureAwait(false);
        var found = await Task.WhenAll(libraries.SelectMany(l => new[] { Top(l, true), Top(l, false) })).ConfigureAwait(false);
        return Recommender.Pick(found.Where((_, i) => i % 2 == 0).SelectMany(x => x), found.Where((_, i) => i % 2 == 1).SelectMany(x => x), count, day);

        async Task<List<PlexItem>> Top(PlexDirectory l, bool unseen)
        {
            var show = l.Type == "show";
            var query = unseen ? (show ? "" : "&unwatched=1") + "&sort=audienceRating:desc" : "&sort=lastViewedAt:desc&excludeFields=summary";
            try
            {
                return (await Get($"/library/sections/{E(l.Key)}/all?type={(show ? 2 : 1)}{query}&X-Plex-Container-Start=0&X-Plex-Container-Size={(unseen ? 150 : 40)}", ct)
                    .ConfigureAwait(false)).Metadata ?? [];
            }
            catch (HttpRequestException e) when (e.StatusCode is not null) { return []; } // One library that says no does not spoil the others.
        }
    }

    /// <summary>What was watched last, newest first, with the numbers of TMDB and the like. Without home movies.</summary>
    public async Task<List<PlexItem>> GetLatelyWatchedAsync(int count, CancellationToken ct = default)
    {
        var libraries = (await GetLibrariesAsync(ct).ConfigureAwait(false)).Where(KnownTitles.Has).ToList();
        var found = await Task.WhenAll(libraries.Select(async l =>
        {
            try
            {
                return (await Get($"/library/sections/{E(l.Key)}/all?type={(l.Type == "show" ? 2 : 1)}&sort=lastViewedAt:desc&includeGuids=1&excludeFields=summary"
                    + $"&X-Plex-Container-Start=0&X-Plex-Container-Size={count}", ct).ConfigureAwait(false)).Metadata ?? [];
            }
            catch (HttpRequestException e) when (e.StatusCode is not null) { return []; }
        })).ConfigureAwait(false);
        return found.SelectMany(x => x).Where(i => i.LastViewedAt > 0 && KnownTitles.Is(i)).OrderByDescending(i => i.LastViewedAt).Take(count).ToList();
    }

    /// <summary>How many titles start with each letter, in library order. Used to jump by letter.</summary>
    public async Task<List<PlexDirectory>> GetFirstCharactersAsync(PlexDirectory library, LibraryView? view = null, CancellationToken ct = default) =>
        (await Get($"/library/sections/{E(library.Key)}/firstCharacter?type={(library.Type == "show" ? 2 : 1)}{(view ?? new()).Filter(library.Type == "show")}", ct)
            .ConfigureAwait(false)).Directory ?? [];

    public async Task<List<PlexDirectory>> GetGenresAsync(PlexDirectory library, CancellationToken ct = default) =>
        (await Get($"/library/sections/{E(library.Key)}/genre?type={(library.Type == "show" ? 2 : 1)}", ct).ConfigureAwait(false)).Directory?
            .Where(g => g.Key.Length > 0 && g.Title.Length > 0).ToList() ?? [];

    /// <summary>The films and series of this server that somebody plays in, or directed, the newest first.</summary>
    /// <param name="part">"actor" or "director".</param>
    public async Task<List<PlexItem>> GetByPersonAsync(string id, string part, CancellationToken ct = default)
    {
        var libraries = await GetLibrariesAsync(ct).ConfigureAwait(false);
        var found = await Task.WhenAll(libraries.Select(async l =>
        {
            try { return (await Get($"/library/sections/{E(l.Key)}/all?type={(l.Type == "show" ? 2 : 1)}&{E(part)}={E(id)}&excludeFields=summary", ct).ConfigureAwait(false)).Metadata ?? []; }
            catch (HttpRequestException e) when (e.StatusCode is not null) { return []; } // One library that says no does not spoil the others.
        })).ConfigureAwait(false);
        return found.SelectMany(x => x).DistinctBy(i => i.RatingKey).OrderByDescending(i => i.Year ?? 0).ToList();
    }

    /// <summary>
    /// The films or series of this server with what is known of their files and their TMDB numbers. With a name, only those that somebody of exactly this
    /// name plays in or directed. The same title of two libraries comes twice.
    /// </summary>
    public async Task<List<PlexItem>> GetOwnedAsync(string type, string? person, CancellationToken ct = default)
    {
        var libraries = (await GetLibrariesAsync(ct).ConfigureAwait(false)).Where(l => l.Type == type && KnownTitles.Has(l)).ToList();
        List<(PlexDirectory Library, string Filter)> places;
        if (person is null) places = [.. libraries.Select(l => (l, ""))];
        else
        {
            var hubs = (await Get($"/hubs/search?query={E(person)}&limit=20", ct).ConfigureAwait(false)).Hub ?? [];
            places = [.. (from d in hubs.SelectMany(h => h.Directory ?? [])
                where string.Equals(d.Tag?.Trim(), person.Trim(), StringComparison.OrdinalIgnoreCase) && d.Filter?.Split('=') is ["actor" or "director", { Length: > 0 } id] && id.All(char.IsAsciiDigit)
                from l in libraries where l.Key == d.LibrarySectionID select (l, "&" + d.Filter)).Distinct()];
        }
        var found = await Task.WhenAll(places.Select(async p =>
        {
            const int page = 500;
            var items = new List<PlexItem>();
            try
            {
                while (true)
                {
                    var c = await Get($"/library/sections/{E(p.Library.Key)}/all?type={(type == "show" ? 2 : 1)}{p.Filter}&sort=titleSort&includeGuids=1&excludeFields=summary&excludeElements=Role,Director,Writer,Country,Collection,Producer"
                        + $"&X-Plex-Container-Start={items.Count}&X-Plex-Container-Size={page}", ct).ConfigureAwait(false);
                    items.AddRange(c.Metadata ?? []);
                    if (c.Metadata is not { Count: > 0 } || items.Count >= (c.TotalSize ?? 0)) return items;
                }
            }
            catch (HttpRequestException e) when (e.StatusCode is not null) { return items; } // One library that says no does not spoil the others.
        })).ConfigureAwait(false);
        return [.. found.SelectMany(x => x).Where(KnownTitles.Is).DistinctBy(i => i.RatingKey)];
    }

    /// <summary>Takes a title out of Continue Watching. Its place is kept, and it comes back when it is played again.</summary>
    public Task ForgetProgressAsync(PlexItem item, CancellationToken ct = default) =>
        Send(HttpMethod.Put, $"/actions/removeFromContinueWatching?ratingKey={E(item.RatingKey)}", ct);

    /// <summary>The address of the small picture of a file at that time. See <see cref="PlexPart.HasPictures"/>.</summary>
    public static string PicturePath(PlexPart part, long ms) => string.Create(CultureInfo.InvariantCulture, $"/library/parts/{E(part.Id)}/indexes/sd/{ms}");

    public async Task<PlexItem?> GetItemAsync(string ratingKey, CancellationToken ct = default) =>
        await InTheirLanguage((await Get($"/library/metadata/{E(ratingKey)}?includeMarkers=1&includeGuids=1&includeChapters=1&includeExtras=1", ct).ConfigureAwait(false)).Metadata?.FirstOrDefault(), ct).ConfigureAwait(false);

    /// <summary>The titles of this server that are the one Plex knows by this name, such as "plex://movie/5d77…".</summary>
    public async Task<List<PlexItem>> FindByGuidAsync(string guid, CancellationToken ct = default) =>
        (await Get($"/library/all?guid={E(guid)}", ct).ConfigureAwait(false)).Metadata?.Where(i => i.Type is "movie" or "show").ToList() ?? [];

    /// <summary>The film or episode that a party calls by this name, or null when this server doesn't have it.</summary>
    public async Task<PlexItem?> FindForPartyAsync(string guid, CancellationToken ct = default)
    {
        var type = guid.StartsWith("plex://episode/", StringComparison.Ordinal) ? 4 : PartyPlaces.IsSeries(guid) ? 2 : 1;
        var found = (await Get($"/library/all?type={type}&guid={E(guid)}", ct).ConfigureAwait(false)).Metadata?.FirstOrDefault(i => (i.IsPlayable || type == 2) && i.GuidUri == guid);
        return found is null ? null : await GetItemAsync(found.RatingKey, ct).ConfigureAwait(false) ?? found;
    }

    /// <summary>Films and series like this one, as the server sees it.</summary>
    public async Task<List<PlexItem>> GetRelatedAsync(string ratingKey, CancellationToken ct = default) =>
        (await Get($"/library/metadata/{E(ratingKey)}/related?count=20&excludeFields=summary", ct).ConfigureAwait(false)).Hub?
            .SelectMany(h => h.Metadata ?? []).Where(i => i.Type is "movie" or "show" && i.RatingKey != ratingKey).DistinctBy(i => i.RatingKey).Take(30).ToList() ?? [];

    public async Task<List<PlexItem>> GetEpisodesAsync(string showKey, CancellationToken ct = default) =>
        (await Get($"/library/metadata/{E(showKey)}/allLeaves", ct).ConfigureAwait(false)).Metadata ?? [];

    /// <summary>Every film and series of the libraries, with only what cable TV needs of them. Home movies are not among them, see <see cref="KnownTitles"/>. A library that can't be read is left out.</summary>
    /// <param name="unmatched">Also what Plex could not match in them. Only for finding what somebody asks for by its name, and never for showing something unasked.</param>
    public async Task<(List<PlexItem> Films, List<PlexItem> Shows)> GetWholeLibraryAsync(CancellationToken ct = default, bool unmatched = false)
    {
        var libraries = (await GetLibrariesAsync(ct).ConfigureAwait(false)).Where(KnownTitles.Has).ToList();
        var all = await Task.WhenAll(libraries.Select(Whole)).ConfigureAwait(false);
        List<PlexItem> Of(string type) => [.. all.Where((_, i) => libraries[i].Type == type).SelectMany(x => x).Where(i => KnownTitles.Is(i) || unmatched && i.Unmatched).DistinctBy(i => i.GuidUri)];
        return (Of("movie"), Of("show"));

        async Task<List<PlexItem>> Whole(PlexDirectory l)
        {
            const int page = 1000;
            var items = new List<PlexItem>();
            try
            {
                while (true)
                {
                    var c = await Get($"/library/sections/{E(l.Key)}/all?type={(l.Type == "show" ? 2 : 1)}&sort=titleSort&excludeFields=summary&{Slim}&X-Plex-Container-Start={items.Count}&X-Plex-Container-Size={page}", ct).ConfigureAwait(false);
                    items.AddRange(c.Metadata ?? []);
                    if (c.Metadata is not { Count: > 0 } || items.Count >= (c.TotalSize ?? 0)) return items;
                }
            }
            catch (HttpRequestException e) when (e.StatusCode is not null) { return items; }
        }
    }

    private const string Slim = "excludeElements=Media,Role,Director,Writer,Country,Collection,Producer";

    /// <summary>The episodes of a series in their order, with only what cable TV needs of them.</summary>
    public async Task<IReadOnlyList<PlexItem>> GetEpisodesForCableAsync(string showKey, CancellationToken ct = default) =>
        (await Get($"/library/metadata/{E(showKey)}/allLeaves?excludeFields=summary&{Slim}", ct).ConfigureAwait(false)).Metadata?.Where(KnownTitles.Is).ToList() ?? [];

    /// <summary>Cache key for artwork: contains no token.</summary>
    public static string ImagePath(string thumb, int width, int height) =>
        $"/photo/:/transcode?width={width}&height={height}&minSize=1&upscale=0&url={E(thumb)}";

    /// <summary>The lettering of a title, with nothing behind it.</summary>
    public static string LogoPath(string logo) => $"/photo/:/transcode?width=900&height=260&upscale=0&format=png&url={E(logo)}";

    public async Task<byte[]> GetImageAsync(string imagePath, CancellationToken ct)
    {
        using var req = PlexAccount.Request(HttpMethod.Get, BaseUri + imagePath, clientId, token);
        req.Headers.Remove("Accept");
        using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
    }

    /// <summary>A piece of a film, to look something up in it. Shorter at the end of the file.</summary>
    public async Task<byte[]> GetPieceAsync(string key, long from, int count, CancellationToken ct)
    {
        using var req = PlexAccount.Request(HttpMethod.Get, BaseUri + key, clientId, token);
        req.Headers.Remove("Accept");
        req.Headers.Range = new(from, from + count - 1);
        using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (res.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable) return [];
        res.EnsureSuccessStatusCode();
        if (res.StatusCode != System.Net.HttpStatusCode.PartialContent) throw new HttpRequestException("The server doesn't give pieces."); // It would send all of the film.
        return await res.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Direct address of the original file or an external subtitle. VLC cannot send headers, so the token is in the query.</summary>
    public string FileUrl(string key) => $"{BaseUri}{key}{(key.Contains('?') ? '&' : '?')}X-Plex-Token={E(token)}";

    public Task ReportTimelineAsync(PlexItem item, string state, long timeMs, long durationMs, CancellationToken ct = default) =>
        Send(HttpMethod.Get, string.Create(CultureInfo.InvariantCulture,
            $"/:/timeline?ratingKey={E(item.RatingKey)}&key={E(item.Key)}&state={state}&time={timeMs}&duration={durationMs}"), ct);

    public Task SetWatchedAsync(PlexItem item, bool watched, CancellationToken ct = default) =>
        Send(HttpMethod.Get, $"/:/{(watched ? "scrobble" : "unscrobble")}?key={E(item.RatingKey)}&identifier=com.plexapp.plugins.library", ct);

    /// <summary>Remembers a track choice on the server, so every Plex client agrees. A subtitle id of "0" means off.</summary>
    public Task SelectStreamAsync(PlexPart part, string? audioId, string? subtitleId, CancellationToken ct = default)
    {
        var q = new List<string>();
        if (audioId is not null) q.Add("audioStreamID=" + E(audioId));
        if (subtitleId is not null) q.Add("subtitleStreamID=" + E(subtitleId));
        return Send(HttpMethod.Put, $"/library/parts/{E(part.Id)}?{string.Join('&', q)}", ct);
    }
}
