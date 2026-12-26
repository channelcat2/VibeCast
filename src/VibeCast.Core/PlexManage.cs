using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace VibeCast.Core;

// What the server says about itself. It has types of its own, so that the many titles of a library do not carry fields that only these answers have.

public sealed class ManageResponse
{
    [JsonPropertyName("MediaContainer")] public ManageContainer? MediaContainer { get; set; }
    [JsonPropertyName("MyPlex")] public PlexReach? MyPlex { get; set; }
}

public sealed class ManageContainer
{
    public int Size { get; set; }
    public int? TotalSize { get; set; }
    public string? FriendlyName { get; set; }
    public string? Version { get; set; }
    public string? Platform { get; set; }
    public string? PlatformVersion { get; set; }
    /// <summary>Its owner has Plex Pass.</summary>
    public bool MyPlexSubscription { get; set; }
    /// <summary>When it last looked for an update, in Unix seconds.</summary>
    public long CheckedAt { get; set; }
    [JsonPropertyName("Release")] public List<PlexRelease>? Release { get; set; }
    [JsonPropertyName("Activity")] public List<PlexActivity>? Activity { get; set; }
    [JsonPropertyName("Account")] public List<PlexViewer>? Account { get; set; }
    [JsonPropertyName("Directory")] public List<PlexDirectory>? Directory { get; set; }
    [JsonPropertyName("Metadata")] public List<PlexSeen>? Metadata { get; set; }
}

public sealed class PlexRelease
{
    public string Version { get; set; } = "";
    /// <summary>Such as "available", "downloading", "skipped" or "done".</summary>
    public string? State { get; set; }
}

/// <summary>Something the server is doing, such as a scan.</summary>
public sealed class PlexActivity
{
    public string Uuid { get; set; } = "";
    public string? Title { get; set; }
    public string? Subtitle { get; set; }
    /// <summary>In percent, or -1 when it is not known.</summary>
    public double Progress { get; set; }
}

/// <summary>Somebody who watches on this server, by the server's own number.</summary>
public sealed class PlexViewer
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public string? Title { get; set; }
}

/// <summary>Whether the server can be reached from outside the home.</summary>
public sealed class PlexReach
{
    public string? MappingState { get; set; }
    public string? MappingError { get; set; }
    public bool ReachabilityPending { get; set; }

    /// <summary>As Plex says: only known to work when it is mapped, without an error, and nothing is pending.</summary>
    [JsonIgnore] public string Words => ReachabilityPending ? "Checking" : MappingState != "mapped" ? "Off or not available" : string.IsNullOrEmpty(MappingError) ? "Available" : "Not reachable";
}

/// <summary>A title that plays now or was played, with who did it. Also a playlist or collection, which have a picture of their own.</summary>
public sealed class PlexSeen
{
    public string RatingKey { get; set; } = "";
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public string? ParentTitle { get; set; }
    public string? GrandparentTitle { get; set; }
    public string? GrandparentRatingKey { get; set; }
    /// <summary>In the watch history a series only comes as an address.</summary>
    public string? GrandparentKey { get; set; }
    public int? Index { get; set; }
    public int? ParentIndex { get; set; }
    public int? Year { get; set; }
    public string? Thumb { get; set; }
    public string? GrandparentThumb { get; set; }
    public string? Art { get; set; }
    public string? Composite { get; set; }
    public int? ChildCount { get; set; }
    public int? LeafCount { get; set; }
    public long Duration { get; set; }
    public long ViewOffset { get; set; }
    /// <summary>In Unix seconds.</summary>
    public long ViewedAt { get; set; }
    [JsonPropertyName("accountID")] public string? AccountId { get; set; }
    [JsonPropertyName("User")] public PlexViewer? User { get; set; }
    [JsonPropertyName("Player")] public PlexPlayer? Player { get; set; }
    [JsonPropertyName("Session")] public PlexSession? Session { get; set; }
    [JsonPropertyName("TranscodeSession")] public PlexTranscode? Transcode { get; set; }
    [JsonPropertyName("Media")] public List<PlexMedia>? Media { get; set; }

    [JsonIgnore] public string Name => GrandparentTitle is { Length: > 0 } show ? show : Title;
    /// <summary>The episode, or the year of a film.</summary>
    [JsonIgnore] public string Detail => Type == "episode" ? ParentIndex is { } s && Index is { } e ? $"S{s} E{e}  ·  {Title}" : Title : Type == "track" ? Title : Year?.ToString(CultureInfo.InvariantCulture) ?? "";
    [JsonIgnore] public double Progress => Duration > 0 ? Math.Clamp((double)ViewOffset / Duration, 0, 1) : 0;

    /// <summary>As Plex calls it: Direct Play, Direct Stream or Transcode.</summary>
    [JsonIgnore] public string How => Transcode is not { } t ? "Direct Play" : t.VideoDecision == "transcode" ? "Transcode" : t.AudioDecision == "transcode" ? "Transcode (audio only)" : "Direct Stream";
    /// <summary>What arrives there, such as "4K HEVC  ·  20.1 Mbps".</summary>
    [JsonIgnore] public string Quality
    {
        get
        {
            var m = Media?.FirstOrDefault();
            var size = m?.VideoResolution switch { null or "" => "", "4k" => "4K", "sd" => "SD", var r when r.All(char.IsAsciiDigit) => r + "p", var r => r.ToUpperInvariant() };
            var rate = Session?.Bandwidth is > 0 and var kbps ? (kbps / 1000.0).ToString("0.0", CultureInfo.CurrentCulture) + " Mbps" : "";
            return string.Join("  ·  ", new[] { $"{size} {m?.VideoCodec?.ToUpperInvariant()}".Trim(), rate }.Where(x => x.Length > 0));
        }
    }

    /// <summary>The title as the pages know it, to open it from here. Null for what they do not show, such as music.</summary>
    public PlexItem? ToItem() => Type switch
    {
        "movie" => new() { RatingKey = RatingKey, Type = Type, Title = Title, Year = Year, Thumb = Thumb, Art = Art },
        "episode" when Show is { } show => new() { RatingKey = show, Type = "show", Title = GrandparentTitle ?? Title, Thumb = GrandparentThumb, Art = Art },
        _ => null,
    };
    private string? Show => GrandparentRatingKey ?? GrandparentKey?.Split('/').LastOrDefault(p => p.Length > 0 && p.All(char.IsAsciiDigit));
}

public sealed class PlexPlayer
{
    public string? Title { get; set; }
    public string? Product { get; set; }
    /// <summary>"playing", "paused" or "buffering".</summary>
    public string? State { get; set; }
    public bool Local { get; set; }
}

public sealed class PlexSession
{
    public string Id { get; set; } = "";
    /// <summary>In kilobits per second.</summary>
    public int Bandwidth { get; set; }
}

public sealed class PlexTranscode
{
    public string? VideoDecision { get; set; }
    public string? AudioDecision { get; set; }
}

/// <summary>Who watched what, and the names to the numbers in it.</summary>
public sealed record PlexHistory(List<PlexSeen> Seen, Dictionary<string, string> Names);

public sealed partial class PlexServer
{
    private async Task<ManageResponse> Ask(string path, CancellationToken ct)
    {
        using var req = PlexAccount.Request(HttpMethod.Get, BaseUri + path, clientId, token);
        using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync(PlexJson.Default.ManageResponse, ct).ConfigureAwait(false) ?? new();
    }
    private async Task<ManageContainer> Told(string path, CancellationToken ct) => (await Ask(path, ct).ConfigureAwait(false)).MediaContainer ?? new();

    /// <summary>These were GET before Plex wrote them down as POST, so a server that doesn't know the one is asked the other way.</summary>
    private async Task Order(string path, CancellationToken ct)
    {
        try { await Send(HttpMethod.Post, path, ct).ConfigureAwait(false); }
        catch (HttpRequestException e) when (e.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.MethodNotAllowed) { await Send(HttpMethod.Get, path, ct).ConfigureAwait(false); }
    }

    /// <summary>Its name, version and system.</summary>
    public Task<ManageContainer> GetAboutAsync(CancellationToken ct = default) => Told("/", ct);

    /// <summary>The version there is to update to, or null when it is up to date, and when it last looked.</summary>
    /// <param name="look">Has the server look now.</param>
    public async Task<(PlexRelease? Newer, long CheckedAt)> GetUpdateAsync(bool look, CancellationToken ct = default)
    {
        if (look) await Send(HttpMethod.Put, "/updater/check?download=0", ct).ConfigureAwait(false);
        var c = await Told("/updater/status", ct).ConfigureAwait(false);
        return (c.Release?.Find(r => r.Version.Length > 0 && r.State != "done"), c.CheckedAt);
    }

    public async Task<PlexReach?> GetReachAsync(CancellationToken ct = default) => (await Ask("/myplex/account", ct).ConfigureAwait(false)).MyPlex;
    public async Task<List<PlexSeen>> GetPlayingAsync(CancellationToken ct = default) => (await Told("/status/sessions", ct).ConfigureAwait(false)).Metadata ?? [];
    public async Task<List<PlexActivity>> GetActivitiesAsync(CancellationToken ct = default) => (await Told("/activities", ct).ConfigureAwait(false)).Activity ?? [];

    /// <summary>Ends what somebody plays. Plex shows them the reason.</summary>
    public Task StopAsync(string session, string reason, CancellationToken ct = default) => Order($"/status/sessions/terminate?sessionId={E(session)}&reason={E(reason)}", ct);

    /// <summary>All libraries, also those of music and photos that VibeCast has no pages for.</summary>
    public async Task<List<PlexDirectory>> GetAllLibrariesAsync(CancellationToken ct = default) => (await Told("/library/sections", ct).ConfigureAwait(false)).Directory ?? [];

    /// <summary>How much is in a library, such as "31 series, 1,204 episodes".</summary>
    public async Task<string> CountAsync(PlexDirectory library, CancellationToken ct = default)
    {
        (int Type, string One, string Many)[] kinds = library.Type switch
        {
            "movie" => [(1, "film", "films")], "show" => [(2, "series", "series"), (4, "episode", "episodes")],
            "artist" => [(8, "artist", "artists"), (9, "album", "albums")], "photo" => [(13, "photo", "photos")], _ => [],
        };
        var counts = await Task.WhenAll(kinds.Select(async k =>
        {
            var n = (await Told($"/library/sections/{E(library.Key)}/all?type={k.Type}&X-Plex-Container-Start=0&X-Plex-Container-Size=0", ct).ConfigureAwait(false)).TotalSize ?? 0;
            return $"{n.ToString("N0", CultureInfo.CurrentCulture)} {(n == 1 ? k.One : k.Many)}";
        })).ConfigureAwait(false);
        return string.Join(", ", counts);
    }

    /// <summary>Looks for new files.</summary>
    /// <param name="all">Also gets the descriptions and pictures of everything again, which takes long.</param>
    public Task ScanAsync(PlexDirectory library, bool all = false, CancellationToken ct = default) => Order($"/library/sections/{E(library.Key)}/refresh{(all ? "?force=1" : "")}", ct);

    /// <summary>Gets the description and pictures of one title again.</summary>
    public Task RefreshAsync(PlexItem item, CancellationToken ct = default) => Send(HttpMethod.Put, $"/library/metadata/{E(item.RatingKey)}/refresh", ct);

    /// <summary>What was watched last, the newest first. The owner gets everyone's, others their own.</summary>
    public async Task<PlexHistory> GetHistoryAsync(int count, CancellationToken ct = default)
    {
        var seen = Told($"/status/sessions/history/all?sort=viewedAt:desc&X-Plex-Container-Start=0&X-Plex-Container-Size={count}", ct);
        Dictionary<string, string> names = [];
        try { names = ((await Told("/accounts", ct).ConfigureAwait(false)).Account ?? []).Where(a => a.Name is { Length: > 0 }).DistinctBy(a => a.Id).ToDictionary(a => a.Id, a => a.Name!); }
        catch (HttpRequestException e) when (e.StatusCode is not null) { } // Only for the owner.
        return new((await seen.ConfigureAwait(false)).Metadata?.Take(count).ToList() ?? [], names);
    }

    // ---- Playlists and collections ----

    public async Task<List<PlexItem>> GetPlaylistsAsync(CancellationToken ct = default) =>
        [.. ((await Told("/playlists?playlistType=video", ct).ConfigureAwait(false)).Metadata ?? []).Where(p => p.Type == "playlist").Select(p => Gathered(p, p.LeafCount))];

    public async Task<List<PlexItem>> GetCollectionsAsync(PlexDirectory library, CancellationToken ct = default) =>
        [.. ((await Told($"/library/sections/{E(library.Key)}/collections", ct).ConfigureAwait(false)).Metadata ?? []).Where(p => p.Type == "collection").Select(p => Gathered(p, p.ChildCount))];

    private static PlexItem Gathered(PlexSeen p, int? titles) => new()
    {
        RatingKey = p.RatingKey, Type = p.Type, Title = p.Title, Thumb = p.Thumb ?? p.Composite, Art = p.Art, Tagline = titles switch { null => "", 1 => "1 title", var n => $"{n:N0} titles" },
    };

    /// <summary>What is in a playlist or collection, in its own order.</summary>
    public async Task<List<PlexItem>> GetGatheredAsync(PlexItem list, CancellationToken ct = default)
    {
        const int page = 200;
        var all = new List<PlexItem>();
        var asked = 0;
        while (true)
        {
            var c = await Get($"/{(list.Type == "playlist" ? "playlists" : "library/collections")}/{E(list.RatingKey)}/items?excludeFields=summary&X-Plex-Container-Start={asked}&X-Plex-Container-Size={page}", ct).ConfigureAwait(false);
            var some = c.Metadata ?? [];
            asked += some.Count;
            all.AddRange(some.Where(i => i.Type is "movie" or "show" or "season" or "episode"));
            if (some.Count == 0 || asked >= (c.TotalSize ?? 0)) return all;
        }
    }
}
