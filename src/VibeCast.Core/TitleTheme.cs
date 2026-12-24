namespace VibeCast.Core;

/// <summary>A look for the page of a series, film or game in the streaming apps. The scripts draw it, see looks.js. "classic" is the plain page with rows.</summary>
public sealed record TitleTheme(string Id, string Name, string Help)
{
    public const string Default = "scene";

    public static IReadOnlyList<TitleTheme> All { get; } =
    [
        new(Default, "Living scene", "Moving artwork with effects that match the genre."),
        new("list", "Episode list", "Episodes in a list, one below the other."),
        new("manga", "Manga page", "Episodes as panels of a comic page."),
        new("poster", "Color poster", "Bold shapes in the colors of the title."),
        new("classic", "Classic", "A plain page with rows."),
    ];

    /// <summary>The one with this id, or the usual one when a newer version chose another.</summary>
    public static TitleTheme Of(string? id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];
}
