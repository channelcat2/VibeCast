namespace VibeCast.Core;

/// <summary>How far somebody is in a season: the episode they are on, and what is left after it.</summary>
/// <param name="Current">Its place among the episodes, or -1 when all are watched and none is started again.</param>
/// <param name="Left">Unwatched episodes besides the current one.</param>
public sealed record SeasonProgress(int Current, int Count, int Watched, int Left, string Head, string Rest)
{
    /// <param name="episodes">Of one season, in order.</param>
    public static SeasonProgress Of(IReadOnlyList<PlexItem> episodes)
    {
        var (count, watched, current) = (episodes.Count, episodes.Count(e => e.IsWatched), Find(episodes));
        var left = count - watched - (current >= 0 && !episodes[current].IsWatched ? 1 : 0);
        var all = count == 1 ? "1 episode" : $"{count} episodes";
        if (current < 0) return new(current, count, watched, left, all, count == 0 ? "" : "All watched");
        if (watched == 0 && current == 0 && episodes[0].ViewOffset <= 0) return new(current, count, watched, left, all, "Not started");
        // The library may lack episodes, or number them on from the season before. Then the number alone would not fit the total.
        var head = episodes[current].Index is { } n && n != current + 1 ? $"Episode {n}  ·  {current + 1} of {count}" : $"Episode {current + 1} of {count}";
        return new(current, count, watched, left, head, watched == count ? "All watched" : left > 0 ? $"{left} left after this" : "Last one to watch");
    }

    /// <summary>The unwatched one that was started last, or else the first unwatched one. In a season watched before, one that was started again.</summary>
    private static int Find(IReadOnlyList<PlexItem> episodes)
    {
        int Started(bool watched) => Enumerable.Range(0, episodes.Count).Where(i => episodes[i].ViewOffset > 0 && episodes[i].IsWatched == watched)
            .OrderByDescending(i => episodes[i].LastViewedAt).ThenBy(i => i).FirstOrDefault(-1);
        if (Started(false) is >= 0 and var at) return at;
        for (var i = 0; i < episodes.Count; i++) if (!episodes[i].IsWatched) return i;
        return Started(true);
    }
}
