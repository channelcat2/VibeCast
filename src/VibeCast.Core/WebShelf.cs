using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>A video or series of a streaming service that was begun and not finished. Times are in seconds, <paramref name="When"/> in Unix seconds.</summary>
public sealed partial record WebPlace(string App, string Id, string Title, string Detail, string? Image, double At, double Length, long When)
{
    [JsonIgnore] public string Key => $"{App}:{Id}";
    /// <summary>Where it goes on. Built here, so that a page can never choose the address.</summary>
    [JsonIgnore] public string Url => App == "youtube" ? $"https://www.youtube.com/watch?v={Id}{(At >= 1 ? $"&t={(long)At}s" : "")}" : App == "crunchyroll" ? $"https://www.crunchyroll.com/watch/{Id}" : $"https://www.netflix.com/watch/{Id}";
    /// <summary>What it says about itself, only when it comes from a search. It is not kept.</summary>
    [JsonIgnore] public string About { get; init; } = "";
    /// <summary>The service called it a series. Older versions did not keep that.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Series { get; init; }
    /// <summary>The series an episode belongs to, for a service whose episodes have ids of their own. Only the last one of each series is kept.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Of { get; init; }
    /// <summary>Whether it is a series. Only their entries name an episode, also in what older versions kept.</summary>
    [JsonIgnore] public bool IsSeries => Series || App == "netflix" && Episode().IsMatch(Detail);
    /// <summary>
    /// Where VibeCast's screen shows the page about it, or null for a service without one. Read by netflix.js. The question makes the browser load
    /// the page anew even when it is there already, and what comes after the # is never sent to anybody.
    /// </summary>
    [JsonIgnore] public string? Page => App != "netflix" ? null
        : $"https://www.netflix.com/browse?vibecast={(IsSeries ? "series" : "film")}#id={Id}&title={Uri.EscapeDataString(Title)}{(Image is null ? "" : "&image=" + Uri.EscapeDataString(Image))}";

    [GeneratedRegex(@"(?:^| · )E[0-9]+(?: · |$)")] private static partial Regex Episode();
}

/// <summary>
/// What was begun on YouTube, Netflix and Crunchyroll, kept on this PC, so that the home page can offer it without starting a browser.
/// The services' pages report it while they are open.
/// </summary>
public sealed partial class WebShelf
{
    public const int Most = 12;
    private static readonly string[] PictureHosts = ["ytimg.com", "nflxso.net", "nflximg.net", "nflxext.com", "crunchyroll.com"];

    private string _file;
    private List<WebPlace> _places = [];

    /// <summary>Newest first.</summary>
    public IReadOnlyList<WebPlace> Places => _places;
    public event Action? Changed;

    public WebShelf(string file) => _places = Load(_file = file);

    /// <summary>Somebody else watches, whose places are in this file.</summary>
    public void Open(string file)
    {
        if (file == _file) return;
        _places = Load(_file = file);
        Changed?.Invoke();
    }

    private static List<WebPlace> Load(string file)
    {
        try { return JsonSerializer.Deserialize<List<WebPlace>>(File.ReadAllText(file))?.Where(Valid).OrderByDescending(p => p.When).ToList() ?? []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; /* Nothing kept yet. */ }
    }

    /// <summary>Takes in a message from a service's page. What it holds is checked, because any script on that page could have sent it.</summary>
    public void Take(string app, JsonElement message, long now)
    {
        if (app is not ("youtube" or "netflix" or "crunchyroll")) return;
        if (Text(message, "vibecast") == "place") { if (Read(app, message, now) is { } p) Put(p, Flag(message, "done"), Flag(message, "quiet")); }
        else if (message.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array)
            Replace(app, list.EnumerateArray().Take(Most).Select(e => Read(app, e, 0)).OfType<WebPlace>().ToList(), now);
    }

    /// <summary>Drops everything of one service, after signing out of it.</summary>
    public void Forget(string app) => Set(_places.Where(p => p.App != app).ToList());

    /// <param name="done">Watched to its end, so there is nothing to go on with.</param>
    /// <param name="quiet">Something older that was found again. It never takes the place of what is known.</param>
    private void Put(WebPlace p, bool done, bool quiet)
    {
        if (quiet && _places.Any(o => o.Key == p.Key)) return;
        var rest = _places.Where(o => o.Key != p.Key && (p.Of is null || o.App != p.App || o.Of != p.Of));
        Set((done ? rest : rest.Append(p)).ToList());
    }

    /// <summary>The service's own list, newest first, which also knows what was watched elsewhere. It does not say when.</summary>
    private void Replace(string app, List<WebPlace> list, long now)
    {
        var known = _places.Where(p => p.App == app).ToDictionary(p => p.Id);
        // What was never seen before gets a day for each place in the list. What moved on since was watched just now, elsewhere.
        var dated = list.DistinctBy(p => p.Id).Select((p, i) => p with
        {
            When = !known.TryGetValue(p.Id, out var k) ? now - i * 86400L : k.Length > 0 && p.Length > 0 && Math.Abs(k.At / k.Length - p.At / p.Length) > 0.05 ? Math.Max(k.When, now - i * 3600L) : k.When,
            Detail = p.Detail.Length > 0 || k is null ? p.Detail : k.Detail, Image = p.Image ?? k?.Image,
        }).ToList();
        for (var i = dated.Count - 2; i >= 0; i--) if (dated[i].When <= dated[i + 1].When) dated[i] = dated[i] with { When = dated[i + 1].When + 1 };
        Set([.. _places.Where(p => p.App != app), .. dated]);
    }

    private void Set(List<WebPlace> places)
    {
        places = places.GroupBy(p => p.App).SelectMany(g => g.OrderByDescending(p => p.When).Take(Most)).OrderByDescending(p => p.When).ToList();
        if (places.SequenceEqual(_places)) return;
        _places = places;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file + ".tmp", JsonSerializer.Serialize(_places));
            File.Move(_file + ".tmp", _file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* It is kept until VibeCast closes. */ }
        Changed?.Invoke();
    }

    private static WebPlace? Read(string app, JsonElement e, long now)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        var when = (long)Number(e, "when");
        var p = new WebPlace(app, Text(e, "id") ?? "", Cut(Text(e, "title"), 200), Cut(Text(e, "detail"), 200), Text(e, "image") is { } i && Picture(i) ? i : null,
            Number(e, "at"), Number(e, "length"), when > 0 && when < now ? when : now) { Series = Flag(e, "series"), Of = Text(e, "of") is { } of && CrunchyrollId().IsMatch(of) ? of : null };
        return Valid(p) ? p : null;
    }

    private static bool Valid(WebPlace p) => p is { Title.Length: > 0, Detail: not null, Id: not null } && p.At >= 0 && p.Length >= 0
        && (p.App == "youtube" ? YouTubeId() : p.App == "netflix" ? NetflixId() : p.App == "crunchyroll" ? CrunchyrollId() : Nothing()).IsMatch(p.Id) && (p.Image is null || Picture(p.Image));

    private static bool Picture(string url) => url.Length < 1000 && Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.IsDefaultPort && PictureHosts.Any(h => u.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
    private static string Cut(string? s, int most) => s is null ? "" : (s.Length > most ? s[..most] : s).ReplaceLineEndings(" ").Trim();
    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    private static double Number(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && d is >= 0 and < 1e11 ? d : 0;

    [GeneratedRegex(@"\A[\w-]{11}\z", RegexOptions.ECMAScript)] private static partial Regex YouTubeId();
    [GeneratedRegex(@"\A[0-9]{1,12}\z")] private static partial Regex NetflixId();
    [GeneratedRegex(@"\A[A-Z0-9]{6,16}\z")] private static partial Regex CrunchyrollId();
    [GeneratedRegex(@"(?!)")] private static partial Regex Nothing();

    /// <summary>One row of all, newest first. Plex keeps its own order. A next episode has no time of its own, so it stays with the title before it.</summary>
    public static List<PlexItem> Merge(IReadOnlyList<PlexItem> plex, IReadOnlyList<WebPlace> web)
    {
        var all = new List<PlexItem>();
        var w = 0;
        var time = plex.FirstOrDefault(p => p.LastViewedAt > 0)?.LastViewedAt ?? long.MaxValue;
        foreach (var p in plex)
        {
            if (p.LastViewedAt > 0) time = Math.Min(time, p.LastViewedAt);
            for (; w < web.Count && web[w].When > time; w++) all.Add(Item(web[w]));
            all.Add(p);
        }
        all.AddRange(web.Skip(w).Select(Item));
        return all;
    }

    private static PlexItem Item(WebPlace p) => new()
    {
        RatingKey = p.Key, Type = "web", Title = p.Title, Tagline = p.Detail, Thumb = p.Image, Web = p,
        ViewOffset = (long)(p.At * 1000), Duration = (long)(p.Length * 1000),
    };
}
