#if DEBUG
namespace VibeCast;

/// <summary>Lists and drawn posters for test runs with the stand-in server, so that nothing is asked of Plex.</summary>
internal static class MadeUp
{
    public static bool On { get; } = Environment.GetEnvironmentVariable("VIBECAST_SERVER") is not null;

    /// <summary>Ratings that nobody gave. Now and then there is none.</summary>
    public static List<Core.Score> Scores(int title) => title % 7 == 3 ? [] : [new("IMDb", $"{5.5 + title * 13 % 40 / 10.0:0.0}"), new("Rotten Tomatoes", $"{45 + title * 29 % 54}%"), new("Audience", $"{50 + title * 17 % 48}%"), new("TMDB", $"{5.8 + title * 7 % 30 / 10.0:0.0}")];

    /// <summary>Lists like those of Plex, with titles of the map.</summary>
    public static List<Core.FoundRow> Rows(Finds finds)
    {
        var r = new Random(3);
        return [.. new[] { "Trending", "New films", "New series", "Coming soon", "Most watchlisted this week" }.Select(name => new Core.FoundRow(name, name, [.. finds.Atlas.Titles.Where(t => t.Fame > 0.6f && t.Year >= 2015 && (name != "New films" || !t.Series) && (name != "New series" || t.Series))
            .OrderBy(_ => r.Next()).Take(30).Select(t => new Core.FoundTitle { Type = t.Series ? "tv" : "movie", Id = t.Tmdb, PlexId = t.PlexId, Title = t.Name, Year = t.Year.ToString() })]))];
    }
}
#endif
