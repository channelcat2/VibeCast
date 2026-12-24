namespace VibeCast.Core;

/// <summary>A service of the catalogue: whose it is, and what to call it.</summary>
/// <param name="Id">Which logo it has, such as "netflix", or null for a service without one here.</param>
/// <param name="Name">Its own name, without the words about where it is sold.</param>
/// <param name="Within">The service through which it is watched, such as "Prime Video" for a channel there.</param>
public sealed record ServiceName(string? Id, string Name, string? Within = null)
{
    private static readonly (string End, string Within)[] Channels =
        [(" Amazon Channel", "Prime Video"), (" Apple TV Channel", "Apple TV"), (" Roku Premium Channel", "The Roku Channel")];

    // By the beginning of the name, longer ones first where one begins like another.
    private static readonly (string Begins, string Id, string? Name)[] Known =
    [
        ("netflix", "netflix", null), ("amazonprimevideo", "prime", "Prime Video"), ("amazonvideo", "prime", "Prime Video"), ("primevideo", "prime", null),
        ("appletvstore", "appletv", null), ("appletv", "appletv", null), ("disneyplus", "disney", "Disney+"), ("disney", "disney", null), ("hulu", "hulu", null), ("hbomax", "max", null),
        ("crunchyroll", "crunchyroll", null), ("plex", "plex", null), ("youtubetv", "youtubetv", null), ("youtube", "youtube", null), ("twitch", "twitch", null),
        ("paramountplus", "paramount", null), ("paramount", "paramount", null), ("tubi", "tubi", null), ("starz", "starz", null), ("mubi", "mubi", null), ("theroku", "roku", null),
        ("fubotv", "fubo", null), ("showtime", "showtime", null), ("vimeo", "vimeo", null), ("nbc", "nbc", null), ("googleplay", "googleplay", null),
    ];

    public static ServiceName Of(string service)
    {
        var (name, within) = (service.Trim(), (string?)null);
        foreach (var (end, where) in Channels)
            if (name.Length > end.Length && name.EndsWith(end, StringComparison.OrdinalIgnoreCase)) (name, within) = (name[..^end.Length].Trim(), where);
        var plain = Catalog.Plain(name.Replace("+", "plus"));
        var known = Known.FirstOrDefault(k => plain.StartsWith(k.Begins, StringComparison.Ordinal));
        if (name.StartsWith("Paramount Plus", StringComparison.OrdinalIgnoreCase)) name = "Paramount+" + name["Paramount Plus".Length..];
        // Its short name where the whole one says no more.
        return new(known.Id, known.Name is { } own && plain == known.Begins ? own : name, within);
    }
}
