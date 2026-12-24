using System.Globalization;
using System.Text.Json;

namespace VibeCast.Core;

/// <summary>
/// The small pictures that stand for who gave a rating, wherever ratings are shown: the scripts draw them in the streaming apps, and RatingMarks in
/// VibeCast's own pages. They are drawn for VibeCast and are not the logos of those sites.
/// </summary>
/// <param name="Id">What the scripts call it.</param>
public sealed record RatingIcon(string Id, RatingIcon.Layer[] Layers)
{
    /// <summary>One shape in a square of 24, from the back to the front. The colours are such as "FA3E26", and null for none.</summary>
    public sealed record Layer(string Path, string? Fill, string? Line = null, double Width = 0);

    /// <summary>From this many percent on Rotten Tomatoes calls a title fresh, and its audience likes it.</summary>
    public const int Fresh = 60;

    public static readonly RatingIcon[] All =
    [
        // IMDb.
        new("star",
        [
            new("M12 2.7L14.88 8.94L21.7 9.75L16.66 14.41L18 21.15L12 17.8L6 21.15L7.34 14.41L2.3 9.75L9.12 8.94Z", "F5C518", "F5C518", 2.2),
        ]),
        // Critics of Rotten Tomatoes who liked it.
        new("fresh",
        [
            new("M12 6.6C15 5 22.6 5.4 22.6 13.4C22.6 19.2 17.8 22.8 12 22.8S1.4 19.2 1.4 13.4C1.4 5.4 9 5 12 6.6Z", "FA3E26"),
            new("M4.9 14.4C4.7 12.3 5.5 10.7 7 9.9", null, "FFA38F", 1.9),
            new("M12 9.2L8.3 11.4L8.4 8.3L4.6 7L9 5.7L11.2 4.5L10.4 1.5L12.8 .9L13.4 4.4L15.2 5.7L19.4 7L15.6 8.3L15.7 11.4Z", "43B649", "43B649", 1),
        ]),
        // And who did not.
        new("rotten",
        [
            new("M12 1C14.24 1.34 12.6 2.73 14.99 3.99C17.37 5.25 17.52 3.11 19.16 4.79C20.79 6.46 18.55 6.41 19.89 9.01C21.24 11.61 23.22 10.14 23.19 12.59C23.17 15.04 21.43 13.78 19.81 16.35C18.2 18.93 20.27 18.99 18.34 20.32C16.42 21.65 16.8 19.38 14.03 20.35C11.27 21.32 12.36 23.53 10.06 23.23C7.75 22.93 9.6 21.31 7.11 19.44C4.63 17.58 3.86 19.74 2.59 17.63C1.32 15.52 3.37 15.96 3.31 13.11C3.25 10.26 1.6 11.26 2.41 9.09C3.23 6.91 3.81 8.62 5.76 6.58C7.71 4.54 6.19 4.82 8.27 2.96C10.35 1.1 9.76 0.66 12 1Z", "7DC242"),
            new("M19.8 20.6A1.8 1.8 0 1 1 23.4 20.6A1.8 1.8 0 1 1 19.8 20.6Z", "7DC242"),
            new("M1.1 3.6A1.8 1.8 0 1 1 4.7 3.6A1.8 1.8 0 1 1 1.1 3.6Z", "7DC242"),
            new("M8.2 12.6C8.1 10.6 9.3 9.2 11 8.9", null, "C6EC97", 1.8),
        ]),
        // The audience of Rotten Tomatoes liked it.
        new("popcorn",
        [
            new("M3.7 8.2A2.9 2.9 0 1 1 9.5 8.2A2.9 2.9 0 1 1 3.7 8.2ZM14.5 8.2A2.9 2.9 0 1 1 20.3 8.2A2.9 2.9 0 1 1 14.5 8.2ZM6.5 5A3.1 3.1 0 1 1 12.7 5A3.1 3.1 0 1 1 6.5 5ZM11.5 4.9A3.1 3.1 0 1 1 17.7 4.9A3.1 3.1 0 1 1 11.5 4.9Z", "FFD766"),
            new("M8.6 8A3.4 3.4 0 1 1 15.4 8A3.4 3.4 0 1 1 8.6 8ZM8.4 4.4A1.5 1.5 0 1 1 11.4 4.4A1.5 1.5 0 1 1 8.4 4.4ZM13.6 4.3A1.4 1.4 0 1 1 16.4 4.3A1.4 1.4 0 1 1 13.6 4.3Z", "FFEDB0"),
            new("M3.6 9.8L20.4 9.8L18.2 23L5.8 23Z", "FFFFFF", "FFFFFF", 0.8),
            new("M3.6 9.8L6.96 9.8L8.28 23L5.8 23ZM10.32 9.8L13.68 9.8L13.24 23L10.76 23ZM17.04 9.8L20.4 9.8L18.2 23L15.72 23Z", "E5322D"),
        ]),
        // And did not.
        new("spilled",
        [
            new("M0.8 20.6A2.4 2.4 0 1 1 5.6 20.6A2.4 2.4 0 1 1 0.8 20.6ZM5.2 21A2.2 2.2 0 1 1 9.6 21A2.2 2.2 0 1 1 5.2 21ZM3 17.2A2.3 2.3 0 1 1 7.6 17.2A2.3 2.3 0 1 1 3 17.2ZM1.7 13.4A1.7 1.7 0 1 1 5.1 13.4A1.7 1.7 0 1 1 1.7 13.4Z", "FFD766"),
            new("M1.6 20.1A1.1 1.1 0 1 1 3.8 20.1A1.1 1.1 0 1 1 1.6 20.1ZM3.9 16.6A1.1 1.1 0 1 1 6.1 16.6A1.1 1.1 0 1 1 3.9 16.6ZM6.2 20.6A1 1 0 1 1 8.2 20.6A1 1 0 1 1 6.2 20.6Z", "FFEDB0"),
            new("M5.9 19.63L10.99 3.97L22.63 10.02L18.87 21.58Z", "FFFFFF", "FFFFFF", 0.8),
            new("M5.9 19.63L6.92 16.5L19.62 19.27L18.87 21.58ZM7.94 13.37L8.96 10.24L21.13 14.64L20.38 16.95ZM9.97 7.1L10.99 3.97L22.63 10.02L21.88 12.33Z", "E5322D"),
        ]),
        // TMDB.
        new("clapper",
        [
            new("M2 11H22V19.4A2.4 2.4 0 0 1 19.6 21.8H4.4A2.4 2.4 0 0 1 2 19.4Z", "22B8DC", "22B8DC", 0.8),
            new("M1.24 5.67L20.87 1.86L21.63 5.78L2 9.6Z", "FFFFFF", "FFFFFF", 0.8),
            new("M3.69 5.2L6.83 4.59L5.63 8.89L2.49 9.5ZM9.58 4.05L12.72 3.44L11.52 7.75L8.38 8.36ZM15.47 2.91L18.61 2.3L17.41 6.6L14.27 7.21Z", "1688A8"),
            new("M10 13.4L15.4 16.4L10 19.4Z", "FFFFFF", "FFFFFF", 0.8),
        ]),
    ];

    /// <summary>The one for a score. A source that is not known has the star.</summary>
    public static RatingIcon Of(Score s) => Named(s.Source switch
    {
        "Rotten Tomatoes" => Liked(s) ? "fresh" : "rotten",
        "Audience" => Liked(s) ? "popcorn" : "spilled",
        "TMDB" => "clapper",
        _ => "star",
    });

    /// <summary>False for a source without a picture of its own, such as TVDB. In a line of words it is named instead.</summary>
    public static bool Knows(Score s) => s.Source is "IMDb" or "Rotten Tomatoes" or "Audience" or "TMDB";

    private static RatingIcon Named(string id) => All.First(i => i.Id == id);
    private static bool Liked(Score s) => double.TryParse(s.Value.TrimEnd('%'), NumberStyles.Float, CultureInfo.CurrentCulture, out var n) && n >= Fresh;

    /// <summary>Who rates, in words, for where there is room and for those who have the page read to them.</summary>
    public static string NameOf(Score s) => s.Source switch { "Rotten Tomatoes" => "Critics", _ => s.Source };

    /// <summary>All of them for the scripts, by their ids.</summary>
    internal static string Script => $"const vibecastRatingIcons = {JsonSerializer.Serialize(All.ToDictionary(i => i.Id, i => i.Layers.Select(l => new object?[] { l.Path, l.Fill, l.Line, l.Width })))};";
}
