namespace VibeCast.Core;

/// <summary>
/// Tells films and series that everybody could know from home movies. What Cable TV and the video store show by themselves, also to others in a party, passes both of these.
/// They name what is allowed, so that anything unknown stays out.
/// </summary>
public static class KnownTitles
{
    private static readonly string[] Catalogues = ["imdb", "themoviedb", "thetvdb", "hama"];
    private const string Old = "com.plexapp.agents.";

    /// <summary>Whether a library is for films or series of a catalogue. One for personal videos has an agent such as "tv.plex.agents.none".</summary>
    public static bool Has(PlexDirectory library) => library.Agent is { } a && (a is "tv.plex.agents.movie" or "tv.plex.agents.series" || a.StartsWith(Old, StringComparison.Ordinal) && Catalogues.Contains(a[Old.Length..]));

    /// <summary>Whether Plex has found a title in a catalogue. A video without a match is called something like "local://123".</summary>
    public static bool Is(PlexItem title) => title.GuidUri is { } g && (
        g.StartsWith("plex://movie/", StringComparison.Ordinal) || g.StartsWith("plex://show/", StringComparison.Ordinal) || g.StartsWith("plex://season/", StringComparison.Ordinal) || g.StartsWith("plex://episode/", StringComparison.Ordinal)
        || g.StartsWith(Old, StringComparison.Ordinal) && g.IndexOf("://", StringComparison.Ordinal) is > 0 and var end && end > Old.Length && Catalogues.Contains(g[Old.Length..end]));
}
