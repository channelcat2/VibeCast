namespace VibeCast.Core;

/// <summary>Chooses what to suggest: well rated, not seen, and close to what was watched lately.</summary>
public static class Recommender
{
    /// <param name="pool">Candidates from all libraries.</param>
    /// <param name="watched">What was watched lately. Its genres count for more.</param>
    /// <param name="day">Any number that changes daily, so that the choice does too.</param>
    public static List<PlexItem> Pick(IEnumerable<PlexItem> pool, IEnumerable<PlexItem> watched, int count, int day)
    {
        var taste = watched.Where(IsStarted).SelectMany(i => i.Genres).CountBy(g => g).ToDictionary();
        var most = taste.Values.DefaultIfEmpty(1).Max();
        return pool.Where(i => !IsStarted(i)).DistinctBy(i => i.RatingKey)
            .OrderByDescending(i => (i.AudienceRating ?? i.Rating ?? 5)
                + 1.5 * i.Genres.Select(g => (double)taste.GetValueOrDefault(g) / most).DefaultIfEmpty(0).Max()
                + 1.2 * Chance(i.RatingKey, day))
            .Take(count).ToList();
    }

    private static bool IsStarted(PlexItem i) => i.ViewCount > 0 || i.ViewOffset > 0 || i.ViewedLeafCount > 0;

    /// <summary>From 0 to 1, and the same all day.</summary>
    private static double Chance(string key, int day)
    {
        var h = 2166136261u ^ (uint)day * 2654435761u;
        foreach (var c in key) h = (h ^ c) * 16777619;
        h ^= h >> 15;
        h *= 2246822519u;
        return (h >> 8) / (double)(1 << 24);
    }
}
