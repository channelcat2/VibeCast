namespace VibeCast.Core;

/// <summary>What Plex does to its Continue Watching when a film is closed, done here at once, so that the page need not wait for the server.</summary>
public static class Resuming
{
    /// <summary>The list with this film first, at its new place. An episode takes the place of the one before it. Null when the film is not in the list.</summary>
    public static List<PlexItem>? After(IReadOnlyList<PlexItem> list, PlexItem film, long at)
    {
        var was = list.FirstOrDefault(i => i.RatingKey == film.RatingKey)
            ?? list.FirstOrDefault(i => film.Type == "episode" && i.Type == "episode" && film.GrandparentRatingKey is { } series && i.GrandparentRatingKey == series);
        if (was is null) return null;
        var now = was.RatingKey == film.RatingKey ? was : film;
        (now.ViewOffset, now.LastViewedAt) = (at, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        return [now, .. list.Where(i => i != was)];
    }
}
