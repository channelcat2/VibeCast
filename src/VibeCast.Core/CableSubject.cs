namespace VibeCast.Core;

/// <summary>What a channel is about, for the icon beside its name.</summary>
public enum CableSubject { Tv, Film, Decade, Action, Comedy, Drama, Space, Suspense, Adventure, Family, Kids, Animation, Horror, Crime, Mystery, Romance, Fantasy, World, History, Western, Music, Contest, Food, Learning }

public static class CableSubjects
{
    // The first that fits counts, so what says more about a title comes before what most titles have.
    private static readonly (string Word, CableSubject Is)[] Genres =
    [
        ("western", CableSubject.Western), ("horror", CableSubject.Horror), ("science fiction", CableSubject.Space), ("sci-fi", CableSubject.Space), ("game show", CableSubject.Contest), ("reality", CableSubject.Contest),
        ("food", CableSubject.Food), ("music", CableSubject.Music), ("documentary", CableSubject.World), ("travel", CableSubject.World), ("animation", CableSubject.Animation), ("anime", CableSubject.Animation),
        ("children", CableSubject.Kids), ("kids", CableSubject.Kids), ("family", CableSubject.Family), ("fantasy", CableSubject.Fantasy), ("history", CableSubject.History), ("war", CableSubject.History), ("biography", CableSubject.History),
        ("mystery", CableSubject.Mystery), ("crime", CableSubject.Crime), ("thriller", CableSubject.Suspense), ("suspense", CableSubject.Suspense), ("adventure", CableSubject.Adventure), ("action", CableSubject.Action),
        ("romance", CableSubject.Romance), ("comedy", CableSubject.Comedy), ("drama", CableSubject.Drama),
    ];

    /// <summary>By what a channel mostly has. The networks go by what people knew them for.</summary>
    public static CableSubject Of(CableChannel channel) => channel.Group switch
    {
        CableGroup.Decades => CableSubject.Decade,
        CableGroup.Marathons => OfGenres(channel.Titles.Count > 0 ? channel.Titles[0].Genres : []),
        _ => channel.Id[(channel.Id.IndexOf('/') + 1)..] switch
        {
            "all" => channel.OfFilms ? CableSubject.Film : CableSubject.Tv,
            "amc" or "million" or "hbo" or "cinemax" or "showtime" or "starz" => CableSubject.Film,
            "nick" => CableSubject.Kids, "toons" => CableSubject.Animation, "disney" => CableSubject.Fantasy, "mtv" => CableSubject.Music, "scifi" => CableSubject.Space, "discovery" => CableSubject.World,
            "ae" => CableSubject.Mystery, "encore" or "west" => CableSubject.Western, "creature" => CableSubject.Horror, "pbs" => CableSubject.Learning, "tnt" => CableSubject.Drama, "tbs" => CableSubject.Comedy,
            "fx" or "spike" => CableSubject.Action,
            var id => OfGenres([id]), // The rest is called after a genre, or has a bit of everything.
        },
    };

    private static CableSubject OfGenres(IEnumerable<string> genres)
    {
        foreach (var g in genres)
            foreach (var (word, subject) in Genres)
                if (g.Contains(word, StringComparison.OrdinalIgnoreCase)) return subject;
        return CableSubject.Tv;
    }
}
