namespace VibeCast.Core;

/// <summary>A stretch of film and television history: a single year, a decade, or an era that has a character of its own.</summary>
/// <param name="About">What it was about, in one sentence. Null for years and decades.</param>
/// <param name="Has">Which titles of those years belong to it. Null for all.</param>
public sealed record Period(string Name, int From, int To, string? About = null, Func<AtlasTitle, bool>? Has = null)
{
    /// <summary>Such as "1967–1979". An era that goes on ends with "today".</summary>
    public string Span => From == To ? $"{From}" : To >= 9999 ? $"{From}–today" : $"{From}–{To}";
}

/// <summary>The ways to go through the years in Discover. Each gives its periods with their best titles, the oldest first, and no title is in two of them.</summary>
public static class Periods
{
    private const int Now = 9999, Least = 4;

    public static List<(Period Period, List<AtlasTitle> Best)> Years(Atlas atlas, int most, Func<AtlasTitle, float> worth) =>
        Fill(atlas, atlas.Titles.Select(t => t.Year).Distinct().Order().Select(y => new Period($"{y}", y, y)), most, worth);

    /// <summary>There is little from before the twenties, so that is one.</summary>
    public static List<(Period Period, List<AtlasTitle> Best)> Decades(Atlas atlas, int most, Func<AtlasTitle, float> worth) =>
        Fill(atlas, atlas.Titles.Select(t => t.Year < 1920 ? 0 : t.Year / 10 * 10).Distinct().Order().Select(d => d == 0 ? new Period("Before 1920", atlas.Titles.Min(t => t.Year), 1919) : new Period($"{d}s", d, d + 9)), most, worth);

    public static List<(Period Period, List<AtlasTitle> Best)> Eras(Atlas atlas, int most, Func<AtlasTitle, float> worth)
    {
        var noir = atlas.Genre("Film noir");
        bool Dark(AtlasTitle t) => noir >= 0 && (t.Genres >> noir & 1) != 0;
        static bool Film(AtlasTitle t) => !t.Series;
        static bool Series(AtlasTitle t) => t.Series;
        return Fill(atlas,
        [
            new("Silent film", 1880, 1928, "Stories told without a spoken word.", Film),
            new("Golden Age of Hollywood", 1929, 1945, "Sound arrives, and the big studios make stars.", t => Film(t) && !Dark(t)),
            new("Film noir", 1940, 1959, "Detectives, long shadows and bad luck.", t => Film(t) && Dark(t)),
            new("Post-war classics", 1946, 1959, "Widescreen epics, musicals and suspense.", t => Film(t) && !Dark(t)),
            new("The sixties", 1960, 1966, "New waves from Europe and Japan, and the first Bond films.", Film),
            new("New Hollywood", 1967, 1979, "Young directors take over, and take risks.", Film),
            new("Classic television", 1950, 1998, "The series everybody watched on the same evening.", Series),
            new("Eighties blockbusters", 1980, 1989, "Adventure, action and the video store.", Film),
            new("Nineties indie boom", 1990, 1999, "Small films get big, and computers join the cast.", Film),
            new("Golden age of television", 1999, 2015, "Series grow as ambitious as films.", Series),
            new("Digital era", 2000, 2007, "Fantasy sagas and digital worlds.", Film),
            new("Superhero era", 2008, 2018, "Shared universes fill the cinemas.", Film),
            new("Streaming era", 2016, Now, "Premieres move to the living room.", t => t.Series || t.Year >= 2019),
        ], most, worth);
    }

    private static List<(Period, List<AtlasTitle>)> Fill(Atlas atlas, IEnumerable<Period> all, int most, Func<AtlasTitle, float> worth)
    {
        var today = DateTime.Today.Year;
        var known = atlas.Titles.Where(t => t.Year <= today).ToLookup(t => t.Year);
        var result = new List<(Period, List<AtlasTitle>)>();
        foreach (var p in all)
        {
            var best = Enumerable.Range(p.From, Math.Max(0, Math.Min(p.To, today) - p.From + 1)).SelectMany(y => known[y]).Where(t => p.Has?.Invoke(t) != false).OrderByDescending(worth).Take(most).ToList();
            if (best.Count >= Least) result.Add((p, best));
        }
        return result;
    }
}
