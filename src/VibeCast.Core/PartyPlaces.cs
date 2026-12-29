using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>
/// What a party calls a film, and how each app opens it. The address is always built here out of an id, so nobody in a party can send
/// somebody else to a page of their choice.
/// </summary>
public static partial class PartyPlaces
{
    public const string Plex = "plex";

    /// <summary>For each service: what the address of a film looks like, and that address again. The id is what lies between.</summary>
    private static readonly Dictionary<string, (string Host, Regex Path, string Address)> All = new()
    {
        ["youtube"] = ("www.youtube.com", YouTube(), "https://www.youtube.com/watch?v="),
        ["netflix"] = ("www.netflix.com", Netflix(), "https://www.netflix.com/watch/"),
        ["crunchyroll"] = ("www.crunchyroll.com", Crunchyroll(), "https://www.crunchyroll.com/watch/"),
        ["twitch"] = ("www.twitch.tv", Twitch(), "https://www.twitch.tv/"),
        ["disney"] = ("www.disneyplus.com", Disney(), "https://www.disneyplus.com/play/"),
        ["hulu"] = ("www.hulu.com", Hulu(), "https://www.hulu.com/watch/"),
        ["max"] = ("play.hbomax.com", Max(), "https://play.hbomax.com/video/watch/"),
        ["prime"] = ("www.primevideo.com", Prime(), "https://www.primevideo.com/detail/"),
        ["appletv"] = ("tv.apple.com", Apple(), "https://tv.apple.com/"),
        ["instagram"] = ("www.instagram.com", Instagram(), "https://www.instagram.com/reels/"),
    };

    /// <summary>What a party calls the film at this address of a service, or null when that is no film.</summary>
    public static string? Key(string app, string? address) =>
        All.TryGetValue(app, out var s) && Uri.TryCreate(address, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host == s.Host && s.Path.Match(u.PathAndQuery) is { Success: true } m ? m.Groups["id"].Value : null;

    /// <summary>Where a service has it, or null when this can't be the name of a film there.</summary>
    public static string? Address(string app, string key) => All.TryGetValue(app, out var s) && s.Address + key is var address && Key(app, address) == key ? address : null;

    /// <summary>What Plex calls a film or an episode everywhere, so each finds it on the server they use.</summary>
    public static bool IsPlex(string? key) => key is not null && (Guid().IsMatch(key) || Shelf().IsMatch(key));

    /// <summary>Something that can be recommended: all that a party can watch, and whole series in Plex.</summary>
    public static bool IsTitle(string app, string key) => app == Plex ? IsPlex(key) || Series().IsMatch(key) : Address(app, key) is not null;
    public static bool IsSeries(string key) => Series().IsMatch(key);

    /// <summary>What a party calls a title of Plex. One without a name of its own, such as a home video, can be found by those who use the same server.</summary>
    public static string? PlexKey(PlexItem item, string? server) => item.Type is not ("movie" or "episode") ? null
        : item.GuidUri is { } g && Guid().IsMatch(g) ? g : $"server/{server}/{item.RatingKey}" is var own && Shelf().IsMatch(own) ? own : null;

    /// <summary>The number of a title on this server, when it is named that way.</summary>
    public static string? OnServer(string key, string? server) => key.Split('/') is ["server", var s, var id] && s == server && Shelf().IsMatch(key) ? id : null;

    [GeneratedRegex(@"\Aserver/[0-9a-z]{3,64}/[0-9]{1,12}\z")] private static partial Regex Shelf();

    [GeneratedRegex(@"\Aplex://show/[0-9a-f]{10,40}\z")] private static partial Regex Series();
    [GeneratedRegex(@"^plex://(movie|episode)/[0-9a-f]{10,40}$")] private static partial Regex Guid();
    [GeneratedRegex(@"^/watch\?(?:[^#]*&)?v=(?<id>[\w-]{11})(?:&|$)")] private static partial Regex YouTube();
    [GeneratedRegex(@"^/watch/(?<id>\d{1,12})(?:\?|$)")] private static partial Regex Netflix();
    [GeneratedRegex(@"^/(?:[a-z]{2}(?:-[a-z0-9]{2,3})?/)?watch/(?<id>[A-Z0-9]{6,16})(?:/|\?|$)")] private static partial Regex Crunchyroll();
    [GeneratedRegex(@"^/(?<id>videos/\d{1,14}|(?!videos/)\w{3,25}/clip/[\w-]{5,100}|(?!(?:directory|search|settings|videos|p|u|login|signup|subscriptions|wallet|drops|friends)(?:[/?]|$))\w{3,25})/?(?:\?|$)")] private static partial Regex Twitch();
    [GeneratedRegex(@"^/(?:[a-z]{2}-[a-z0-9]{2,3}/)?(?:play|video)/(?<id>[\w-]{8,60})(?:/|\?|$)")] private static partial Regex Disney();
    [GeneratedRegex(@"^/watch/(?<id>[\w-]{8,60})(?:/|\?|$)")] private static partial Regex Hulu();
    [GeneratedRegex(@"^/video/watch/(?<id>[\w-]{8,60}(?:/[\w-]{8,60})?)/?(?:\?|$)")] private static partial Regex Max();
    [GeneratedRegex(@"^/(?:[\w-]+/)*detail/(?:[^/?]+/)?(?<id>[A-Z0-9]{8,40})(?:/|\?|$)")] private static partial Regex Prime();
    [GeneratedRegex(@"^/(?<id>[a-z]{2}/(?:movie|episode)/[\w%-]{1,120}/umc\.[\w.]{5,60})(?:\?|$)")] private static partial Regex Apple();
    // Only reels: what is under /p/ can also be a photo, which has no length and no end.
    [GeneratedRegex(@"^/(?:[\w.]{1,30}/)?reels?/(?<id>[\w-]{8,60})/?(?:\?|$)")] private static partial Regex Instagram();
}
