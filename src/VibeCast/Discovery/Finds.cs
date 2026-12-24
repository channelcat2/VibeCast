using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A film or series in Discover: one of the map, or one that Plex named as new or trending and that the map does not know yet.</summary>
internal sealed class Find
{
    public required int Index { get; init; }
    public AtlasTitle? Atlas { get; init; }
    public FoundTitle? Found { get; set; }
    public required string PlexId { get; init; }
    public required string Name { get; init; }
    public required bool Series { get; init; }
    public int Year { get; init; }
    public required Vector3 Colour { get; init; }
}

/// <summary>All titles that Discover can show. Those of the map come first, with the same numbers as there.</summary>
internal sealed class Finds
{
    private readonly List<Find> _all;
    private readonly Dictionary<string, int> _others = [];
    /// <summary>How many the map does not know, at most.</summary>
    public const int Others = 600;
    public Atlas Atlas { get; }
    public int Most => Atlas.Titles.Length + Others;
    public int Count => _all.Count;
    public Find this[int i] => _all[i];

    public Finds(Atlas atlas)
    {
        Atlas = atlas;
        _all = new(atlas.Titles.Length + Others);
        foreach (var t in atlas.Titles)
            _all.Add(new() { Index = t.Index, Atlas = t, PlexId = t.PlexId, Name = t.Name, Series = t.Series, Year = t.Year, Colour = Colour(t.Main < atlas.Genres.Length ? atlas.Genres[t.Main] : null) });
    }

    /// <summary>The number of a title from Plex's catalog, or -1 when there is no room for another one.</summary>
    public int Take(FoundTitle f)
    {
        var i = Atlas.OfPlex(f.PlexId);
        if (i < 0 && f.Id > 0) i = Atlas.OfTmdb(f.Type == "tv", f.Id);
        var key = f.PlexId ?? $"{f.Type}:{f.Id}";
        if (i < 0 && !_others.TryGetValue(key, out i))
        {
            if (_all.Count >= Most) return -1;
            i = _all.Count;
            _others[key] = i;
            _all.Add(new() { Index = i, PlexId = f.PlexId ?? "", Name = f.Title, Series = f.Type == "tv", Year = int.TryParse(f.Year, out var y) ? y : 0, Colour = Colour(f.Genres.FirstOrDefault()) });
        }
        _all[i].Found ??= f;
        return i;
    }

    /// <summary>Each genre has a colour, so that the map reads like one even before there are pictures.</summary>
    public static Vector3 Colour(string? genre) => genre switch
    {
        "Horror" => new(0.78f, 0.10f, 0.14f), "Thriller" => new(0.60f, 0.24f, 0.42f), "Crime" => new(0.70f, 0.38f, 0.20f), "War" => new(0.58f, 0.50f, 0.28f), "Western" => new(0.86f, 0.52f, 0.14f),
        "Science fiction" or "Science Fiction" => new(0.12f, 0.58f, 0.86f), "Superhero" => new(0.16f, 0.34f, 0.92f), "Anime" => new(0.92f, 0.26f, 0.66f), "Animation" => new(0.98f, 0.74f, 0.12f), "Family" or "Children" => new(0.96f, 0.82f, 0.26f),
        "Comedy" => new(0.94f, 0.78f, 0.30f), "Romance" => new(0.92f, 0.44f, 0.56f), "Drama" => new(0.46f, 0.42f, 0.78f), "Fantasy" => new(0.56f, 0.32f, 0.92f), "Music" or "Musical" => new(0.82f, 0.32f, 0.86f),
        "Documentary" => new(0.30f, 0.62f, 0.56f), "History" => new(0.66f, 0.54f, 0.36f), "Action" => new(0.90f, 0.28f, 0.12f), "Adventure" => new(0.26f, 0.72f, 0.42f), "Mystery" => new(0.34f, 0.36f, 0.76f),
        "Film noir" => new(0.52f, 0.55f, 0.62f), "Biography" => new(0.36f, 0.62f, 0.68f), "Teen" => new(0.42f, 0.80f, 0.34f), "Sport" => new(0.24f, 0.76f, 0.30f), "Reality" => new(0.74f, 0.84f, 0.22f), "Martial arts" => new(0.88f, 0.16f, 0.10f),
        "Spy" => new(0.22f, 0.60f, 0.64f), _ => new(0.42f, 0.40f, 0.60f),
    };
}
