namespace VibeCast.Core;

/// <summary>How far somebody is in a season: the episode they are on, what is left after it, and what is still to come out.</summary>
/// <param name="Current">Its place among all the episodes that were given, or -1 when all are watched and none is started again.</param>
/// <param name="Count">How many of them are out.</param>
/// <param name="Left">Unwatched episodes besides the current one.</param>
public sealed record SeasonProgress(int Current, int Count, int Watched, int Left, string Head, string Rest)
{
    /// <param name="season">The episodes of one season, in order. Those that are not out yet count for nothing but the words about them.</param>
    public static SeasonProgress Of(IReadOnlyList<PlexItem> season)
    {
        var episodes = season.Where(e => e.Comes is null).ToList();
        var coming = season.Count - episodes.Count;
        if (episodes.Count == 0 && coming > 0) return new(-1, 0, 0, 0, coming == 1 ? "1 episode coming" : $"{coming} episodes coming", "");
        var p = Out(episodes, coming > 0);
        return p with { Current = p.Current < 0 ? -1 : season.ToList().IndexOf(episodes[p.Current]), Rest = coming == 0 ? p.Rest : $"{p.Rest}  ·  {coming} more coming" };
    }

    private static SeasonProgress Out(IReadOnlyList<PlexItem> episodes, bool more)
    {
        var (count, watched, current) = (episodes.Count, episodes.Count(e => e.IsWatched), Find(episodes));
        var left = count - watched - (current >= 0 && !episodes[current].IsWatched ? 1 : 0);
        var all = count == 1 ? "1 episode" : $"{count} episodes";
        if (current < 0) return new(current, count, watched, left, all, count == 0 ? "" : "All watched");
        if (watched == 0 && current == 0 && episodes[0].ViewOffset <= 0) return new(current, count, watched, left, all, "Not started");
        // The library may lack episodes, or number them on from the season before. Then the number alone would not fit the total.
        var head = episodes[current].Index is { } n && n != current + 1 ? $"Episode {n}  ·  {current + 1} of {count}" : $"Episode {current + 1} of {count}";
        return new(current, count, watched, left, head, watched == count ? "All watched" : left > 0 ? $"{left} left after this" : more ? "Last one so far" : "Last one to watch");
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
