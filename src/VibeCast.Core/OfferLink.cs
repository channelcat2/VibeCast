using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>Where a link to a title leads: into one of VibeCast's apps, or to a web browser for a service without one.</summary>
/// <param name="App">Such as "crunchyroll", or null for the browser.</param>
/// <param name="Url">The page to open there. Null in an app means its own search for the title.</param>
/// <param name="Film">The id of a video of YouTube or a title of Netflix, which plays straight away.</param>
public sealed partial record OfferLink(string? App, string? Url, string? Film = null)
{
    // What each service answers to. An older or foreign address counts too.
    private static readonly (string App, string[] Hosts)[] Sites =
    [
        ("netflix", ["netflix.com"]), ("youtube", ["youtube.com", "youtu.be", "youtube-nocookie.com"]), ("crunchyroll", ["crunchyroll.com"]), ("twitch", ["twitch.tv"]),
        ("disney", ["disneyplus.com"]), ("hulu", ["hulu.com"]), ("max", ["hbomax.com", "max.com"]), ("prime", ["primevideo.com"]),
        ("appletv", ["tv.apple.com", "itunes.apple.com"]), ("instagram", ["instagram.com"]),
    ];

    /// <param name="service">What the catalogue calls the service. It decides when the link itself says nothing.</param>
    /// <param name="title">What it is called, for an app that shows it before it has asked.</param>
    public static OfferLink Of(string url, string? service = null, string title = "")
    {
        var u = Address(url);
        if (u is not null && Lead(u, 0) is { } found) return found is { App: "crunchyroll", Url: { } page } ? found with { Url = $"{page}&title={Uri.EscapeDataString(title)}" } : found;
        return AppOf(service) is { } app ? new(app, null) : new(null, u?.AbsoluteUri);
    }

    /// <summary>The app of a service, going by its name. A channel within another service is watched there.</summary>
    public static string? AppOf(string? service)
    {
        if (string.IsNullOrWhiteSpace(service) || Catalog.Plain(service).StartsWith("disneynow", StringComparison.Ordinal)) return null; // Not Disney+.
        var name = ServiceName.Of(service);
        var app = name.Within switch { null => name.Id, "Prime Video" => "prime", "Apple TV" => "appletv", _ => null };
        return Sites.Any(s => s.App == app) ? app : null;
    }

    private static Uri? Address(string? text) =>
        Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var u) && u.Scheme is "https" or "http" && u.UserInfo.Length == 0
            ? u.Scheme == "https" ? u : new UriBuilder(u) { Scheme = "https", Port = -1 }.Uri : null;

    private static OfferLink? Lead(Uri u, int deep)
    {
        var host = u.Host.ToLowerInvariant();
        if (host == "tv.youtube.com") return null; // YouTube TV is a service of its own.
        if (Sites.FirstOrDefault(s => s.Hosts.Any(h => host == h || host.EndsWith("." + h, StringComparison.Ordinal))).App is { } app) return Page(app, u, host);
        if (Amazon().IsMatch(host) && AtAmazon(u, host) is { } prime) return prime;
        // The catalogue's links often go through somebody who counts them, with the real one inside. That counts only when it leads to an app.
        if (deep < 3)
            foreach (var part in Inside(u))
                if (Address(part) is { } inner && Lead(inner, deep + 1) is { } found) return found;
        return null;
    }

    private static IEnumerable<string> Inside(Uri u)
    {
        var query = System.Web.HttpUtility.ParseQueryString(u.Query);
        foreach (var key in query.AllKeys)
            if (query[key] is { } value && value.StartsWith("http", StringComparison.OrdinalIgnoreCase)) yield return value;
        if (Uri.UnescapeDataString(u.PathAndQuery) is var all && Bracketed().Match(all) is { Success: true } m) yield return m.Groups[1].Value;
    }

    private static OfferLink Page(string app, Uri u, string host)
    {
        var path = u.AbsolutePath;
        string? Ask(string name) => System.Web.HttpUtility.ParseQueryString(u.Query)[name];
        OfferLink At(string address) => new(app, address);
        OfferLink search = new(app, null);
        switch (app)
        {
            case "netflix":
                var film = Netflix().Match(path) is { Success: true } n ? n.Groups[1].Value : Ask("jbv");
                return film is not null && Number().IsMatch(film) ? new(app, null, film) : search;
            case "youtube":
                var video = host == "youtu.be" ? path.Trim('/') : path == "/watch" ? Ask("v") : Video().Match(path) is { Success: true } v ? v.Groups[1].Value : null;
                return video is not null && VideoId().IsMatch(video) ? new(app, null, video) : host == "youtube.com" || host.EndsWith(".youtube.com", StringComparison.Ordinal) && path.Length > 1 ? At(u.AbsoluteUri) : search;
            case "crunchyroll": // The catalogue names an episode of any dub, often a foreign one, so the page of its series opens. See opensAt in crunchyroll.js.
                return Crunchyroll().Match(path) is { Success: true } c ? At("https://www.crunchyroll.com/?vibecast=title#vibecast=title&id=" + c.Groups[1].Value.ToUpperInvariant()) : search;
            case "max":
                if (MaxId().Match(path) is { Success: true } id && host is not ("play.hbomax.com" or "play.max.com")) return At($"https://play.hbomax.com/{(id.Groups[1].Value.StartsWith("mov", StringComparison.Ordinal) ? "movie" : "show")}/{id.Groups[2].Value}");
                return host is "play.hbomax.com" or "play.max.com" && path.Length > 1 ? At("https://play.hbomax.com" + u.PathAndQuery) : search;
            case "prime":
                return path.Contains("/detail", StringComparison.Ordinal) ? At("https://www.primevideo.com" + u.PathAndQuery) : search;
            case "appletv":
                return host == "tv.apple.com" && path.Contains("/umc.", StringComparison.Ordinal) ? At(u.AbsoluteUri) : search;
            default:
                return path.Trim('/').Length > 0 ? At(u.AbsoluteUri) : search;
        }
    }

    /// <summary>Amazon's own shops have Prime Video too. Its page takes the same names of titles.</summary>
    private static OfferLink? AtAmazon(Uri u, string host)
    {
        var gti = System.Web.HttpUtility.ParseQueryString(u.Query)["gti"];
        if (gti is not null && Gti().IsMatch(gti)) return new("prime", "https://www.primevideo.com/detail?gti=" + gti);
        if (AmazonFilm().Match(u.AbsolutePath) is { Success: true } m) return new("prime", "https://www.primevideo.com/detail/" + m.Groups[1].Value);
        return host.StartsWith("watch.", StringComparison.Ordinal) || u.AbsolutePath.StartsWith("/gp/video", StringComparison.Ordinal) ? new("prime", null) : null; // Anything else there is the shop.
    }

    [GeneratedRegex(@"^/(?:[a-z]{2}(?:-[a-z]{2,4})?/)?(?:title|watch)/(\d{1,12})/?$")] private static partial Regex Netflix();
    [GeneratedRegex(@"\A\d{1,12}\z")] private static partial Regex Number();
    [GeneratedRegex(@"^/(?:shorts|embed|live|v)/([\w-]{11})/?$")] private static partial Regex Video();
    [GeneratedRegex(@"\A[A-Za-z0-9_-]{11}\z")] private static partial Regex VideoId();
    [GeneratedRegex(@"^/(?:[a-z]{2}(?:-[a-z0-9]{2,3})?/)?(?:watch|series)/([A-Z0-9]{6,16})(?:/|$)", RegexOptions.IgnoreCase)] private static partial Regex Crunchyroll();
    [GeneratedRegex(@"/(movies?|shows?|series)/(?:[^/]+/)*([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})(?:/|$)")] private static partial Regex MaxId();
    [GeneratedRegex(@"^(?:[a-z]+\.)?amazon\.(?:com?\.)?[a-z]{2,3}$")] private static partial Regex Amazon();
    [GeneratedRegex(@"\A[A-Za-z0-9.-]{1,99}\z")] private static partial Regex Gti();
    [GeneratedRegex(@"^/(?:-/[a-z]{2}/)?gp/video/detail/(?:[^/]+/)?([A-Z0-9]{8,40})(?:/|$)")] private static partial Regex AmazonFilm();
    [GeneratedRegex(@"url\((https?://[^)]+)\)", RegexOptions.IgnoreCase)] private static partial Regex Bracketed();
}
