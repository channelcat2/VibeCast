namespace VibeCast.Core;

/// <summary>A film or series as it stands in the video store. It has all that others in a party need to see the same box.</summary>
/// <param name="Id">The number on the Plex server it came from.</param>
public sealed record StoreTitle(string Id, string Name)
{
    /// <summary>What every Plex server calls it, such as "plex://movie/5d77…".</summary>
    public string? Key { get; init; }
    public bool Series { get; init; }
    public int? Year { get; init; }
    public int Minutes { get; init; }
    public int Episodes { get; init; }
    /// <summary>Such as "PG-13".</summary>
    public string? Rated { get; init; }
    /// <summary>Such as "IMDb 7.9".</summary>
    public string? Score { get; init; }
    /// <summary>What it is about, in a few lines.</summary>
    public string? About { get; init; }
    /// <summary>Its poster, as the server calls it.</summary>
    public string? Poster { get; init; }

    private const int MostAbout = 420;

    /// <summary>Whether it is a published title, see <see cref="KnownTitles"/>. Home movies never stand in the store.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Known => KnownTitles.Is(new PlexItem { GuidUri = Key });

    public static StoreTitle Of(PlexItem i) => new(i.RatingKey, i.Type == "episode" ? $"{i.DisplayTitle}, S{i.ParentIndex} E{i.Index}" : i.DisplayTitle)
    {
        Key = i.GuidUri, Series = i.Type == "show", Year = i.Year, Minutes = (int)Math.Round(i.Duration / 60_000.0), Episodes = i.LeafCount ?? 0, Rated = i.ContentRating, Score = i.Ratings.FirstOrDefault(), Poster = i.PosterThumb,
        About = i.Summary is not { Length: > MostAbout } s ? i.Summary : s[..(s.LastIndexOf(' ', MostAbout) is > 0 and var end ? end : MostAbout)] + "…",
    };
}

public enum StoreKind { Aisle, New, Picks, Going }

/// <summary>What stands together in the store under one sign.</summary>
public sealed record StoreSection(string Name, StoreKind Kind, IReadOnlyList<StoreTitle> Titles);

/// <summary>Sorts a library into the sections of the video store.</summary>
public static class StoreStock
{
    /// <summary>A genre with fewer titles gets no sign of its own.</summary>
    public const int Fewest = 12;
    /// <summary>So many series stand together before they are sorted by genre.</summary>
    private const int SeriesTogether = 70;
    public const int MostNew = 105, MostPicks = 70, MostGoing = 35;

    /// <summary>Where a title belongs that has several genres: at the first of these it has. What says most about a film comes first, and drama, which nearly all are, last.</summary>
    private static readonly (string Name, string[] Tags)[] Order =
    [
        ("Documentary", ["documentary", "biography documentary"]), ("Animation", ["animation", "anime"]), ("Family", ["family", "children", "kids", "kids & family"]), ("Horror", ["horror"]),
        ("Westerns", ["western"]), ("War", ["war", "war & politics"]), ("Music", ["music", "musical"]), ("Science fiction", ["science fiction", "sci-fi", "sci-fi & fantasy"]), ("Fantasy", ["fantasy"]),
        ("Comedy", ["comedy"]), ("Crime and mystery", ["crime", "mystery", "film-noir"]), ("Action", ["action", "action/adventure", "action & adventure", "martial arts"]), ("Adventure", ["adventure"]),
        ("Romance", ["romance"]), ("Thriller", ["thriller", "suspense"]), ("Drama", ["drama", "history", "biography"]),
    ];
    /// <summary>In which order one walks past them.</summary>
    private static readonly string[] Walk = ["Action", "Adventure", "Science fiction", "Fantasy", "Horror", "Thriller", "Crime and mystery", "Comedy", "Romance", "Drama", "War", "Westerns", "Family", "Animation", "Music", "Documentary"];
    public const string Rest = "More films", RestSeries = "More TV";

    /// <summary>Home movies and whatever else is in no catalog are left out, for a whole party may walk through here.</summary>
    /// <param name="films">In the order in which they stand beside each other, as from A to Z.</param>
    /// <param name="picks">Staff picks.</param>
    /// <param name="going">What somebody is in the middle of.</param>
    public static List<StoreSection> Sort(IReadOnlyList<PlexItem> films, IReadOnlyList<PlexItem> series, IEnumerable<PlexItem> picks, IEnumerable<PlexItem> going)
    {
        static List<PlexItem> Known(IEnumerable<PlexItem> all) => [.. all.Where(KnownTitles.Is)];
        (films, series, picks, going) = (Known(films), Known(series), Known(picks), Known(going));
        var all = new List<StoreSection>();
        void Add(string name, StoreKind kind, IEnumerable<PlexItem> items) { var t = items.DistinctBy(i => i.RatingKey).Select(StoreTitle.Of).ToList(); if (t.Count > 0) all.Add(new(name, kind, t)); }
        Add("Continue watching", StoreKind.Going, going.Take(MostGoing));
        Add("Staff picks", StoreKind.Picks, picks.Take(MostPicks));
        Add("New releases", StoreKind.New, films.Concat(series).Where(i => i.OriginallyAvailableAt is { Length: > 0 }).OrderByDescending(i => i.OriginallyAvailableAt, StringComparer.Ordinal).Take(MostNew));
        foreach (var (name, items) in Genres(films, Rest)) Add(name, StoreKind.Aisle, items);
        if (series.Count <= SeriesTogether) Add("TV series", StoreKind.Aisle, series);
        else foreach (var (name, items) in Genres(series, RestSeries)) Add(name == RestSeries ? name : "TV " + char.ToLowerInvariant(name[0]) + name[1..], StoreKind.Aisle, items);
        return all;
    }

    private static List<(string Name, List<PlexItem> Items)> Genres(IReadOnlyList<PlexItem> titles, string rest)
    {
        // Each title stands in one place. When its genre is too small for a sign, it goes to the next one it has.
        var has = titles.Select(t => (T: t, In: Order.Where(o => t.Genres.Any(g => o.Tags.Contains(g.ToLowerInvariant()))).Select(o => o.Name).ToList())).ToList();
        var open = Order.Select(o => o.Name).ToHashSet();
        while (true)
        {
            var at = has.ToLookup(h => h.In.FirstOrDefault(open.Contains) ?? rest, h => h.T);
            var small = Order.Select(o => o.Name).Where(open.Contains).Where(n => at[n].Count() < Fewest).OrderBy(n => at[n].Count()).FirstOrDefault();
            if (small is not null) { open.Remove(small); continue; }
            return [.. Walk.Append(rest).Where(n => at.Contains(n)).Select(n => (n, at[n].ToList()))];
        }
    }
}
