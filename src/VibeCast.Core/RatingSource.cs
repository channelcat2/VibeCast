namespace VibeCast.Core;

/// <summary>Whose ratings somebody wants to see. One choice for all of VibeCast. A source without a picture of its own, such as TVDB, only shows with all of them.</summary>
public static class RatingSource
{
    public const string All = "all";

    /// <summary>What can be chosen, with the name that Plex's scores have for it. See <see cref="TitleDetails.Parse"/>.</summary>
    public static readonly (string Id, string Name, string Source)[] Choices =
    [
        (All, "All sources", ""), ("imdb", "IMDb", "IMDb"), ("critics", "Rotten Tomatoes critics", "Rotten Tomatoes"), ("audience", "Rotten Tomatoes audience", "Audience"), ("tmdb", "TMDB", "TMDB"),
    ];

    /// <summary>A choice that is known, so that a setting from another version does no harm.</summary>
    public static string Of(string? id) => Choices.Any(c => c.Id == id) ? id! : All;

    /// <summary>Those of the scores that are to be shown. When only one source is wanted and it has none, there are none: another number in its place would mislead.</summary>
    public static IReadOnlyList<Score> Shown(IEnumerable<Score> scores, string? id)
    {
        var name = Choices.First(c => c.Id == Of(id)).Source;
        return [.. scores.Where(s => name.Length == 0 || s.Source == name)];
    }
}
