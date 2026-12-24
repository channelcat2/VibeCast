namespace VibeCast.Core;

/// <summary>Whose rating stands beside the name of a title. One choice for all of VibeCast. The page of a title shows those of everybody.</summary>
public static class RatingSource
{
    /// <summary>IMDb rates nearly every film and series.</summary>
    public const string Default = "imdb";

    /// <summary>What can be chosen, with the name that Plex's scores have for it. See <see cref="TitleDetails.Parse"/>.</summary>
    public static readonly (string Id, string Name, string Source)[] Choices =
        [("imdb", "IMDb", "IMDb"), ("critics", "Rotten Tomatoes critics", "Rotten Tomatoes"), ("audience", "Rotten Tomatoes audience", "Audience"), ("tmdb", "TMDB", "TMDB")];

    /// <summary>A choice that is known, so that a setting from another version does no harm. One of them was "all".</summary>
    public static string Of(string? id) => Choices.Any(c => c.Id == id) ? id! : Default;

    /// <summary>The id of who gave a score, or empty for one that can't be chosen.</summary>
    public static string IdOf(Score s) => Choices.FirstOrDefault(c => c.Source == s.Source).Id ?? "";

    /// <summary>The one that was chosen, or null when the title has none of that source: another number in its place would mislead.</summary>
    public static Score? One(IEnumerable<Score> scores, string? id) => scores.FirstOrDefault(s => IdOf(s) == Of(id));
}
