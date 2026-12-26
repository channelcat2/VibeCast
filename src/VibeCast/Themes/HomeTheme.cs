namespace VibeCast;

/// <summary>A picture that moves behind the home page. Its program is the file of the same name beside this one.</summary>
/// <param name="Kind">Whether it is drawn flat or in space.</param>
internal sealed record HomeTheme(string Id, string Name, string About, string Kind)
{
    /// <summary>What makes it change over time, for whoever chooses.</summary>
    public string? Follows { get; init; }
    /// <summary>Things happen in it, so it begins at another moment each time.</summary>
    public bool Varies { get; init; }
    /// <summary>It also draws a number of small things over its picture.</summary>
    public bool Things { get; init; }
    /// <summary>It is drawn in several steps, see ThemeSteps.cs.</summary>
    public bool Steps { get; init; }
    /// <summary>It shows what is outside, so it asks for a location. Without one it makes something up.</summary>
    public bool Outside { get; init; }

    internal const string Icon = "M12 3.5A8.5 8.5 0 1 0 12 20.5C13.4 20.5 14 19.6 14 18.7C14 17.3 12.9 17 12.9 15.8C12.9 14.8 13.7 14.2 14.8 14.2H16.8C19 14.2 20.5 12.7 20.5 10.6C20.5 6.6 16.8 3.5 12 3.5M8 10.2V10.3M12 7.7V7.8M16 10.2V10.3M7.8 14.4V14.5";

    /// <summary>The lights in the colours of the highlighted app, which the home page always had. It needs no program.</summary>
    public static readonly HomeTheme Classic = new("classic", "Classic", "Soft light in the colours of the highlighted app, with artwork from your titles.", "2D");

    public static readonly HomeTheme[] All =
    [
        Classic,
        new("silk", "Silk", "Folds of silk in the colours of the highlighted app.", "2D") { Follows = "Highlighted app" },
        new("lights", "Northern lights", "Curtains of light over a still lake, with a cabin at its shore.", "2D"),
        new("valley", "Paper valley", "A valley cut out of paper, full of little paper people, from cherry blossom to snow.", "2D") { Follows = "Time of day, seasons and moon", Varies = true },
        new("holidays", "Holiday town", "A small town in the mountains that decorates for each holiday, and for the seasons in between.", "3D") { Follows = "Holidays and seasons", Things = true },
        new("fireside", "Fireside", "A cabin with a fire of logs and a sleeping cat. Behind the window is the weather of the season.", "3D") { Follows = "Time of day, seasons" },
        new("quest", "Pixel quest", "A game from the nineties that plays itself, with a fox that runs past castles and floating islands.", "2D") { Follows = "Time of day and moon" },
        new("neon", "Neon drive", "An endless road along the sea, into a sunset of the eighties.", "3D"),
        new("arcade", "Arcade", "An arcade in the evening, where the machines play by themselves. A button at the top opens crane machines to play.", "3D"),
        new("sea", "Lighthouse", "Open sea with a lighthouse, under the sky of this hour.", "3D") { Follows = "Time of day and moon" },
        new("weather", "Mountain lake", "A lake among hills, windmills and mountains, with the live weather and time of day of your location.", "3D") { Follows = "Weather, time of day, seasons and moon", Outside = true },
        new("planes", "Airplanes", "The aircraft around you right now, above clouds, mountains and sea. A button at the top of the home page opens them to explore.", "3D") { Follows = "Flights, weather and time of day", Outside = true, Things = true, Steps = true },
        new("planet", "Ringed planet", "A giant planet with its rings and moons, among the stars.", "3D"),
    ];

    /// <summary>The one with this id. Whatever is not known any more is the classic one.</summary>
    public static HomeTheme Of(string? id) => All.FirstOrDefault(t => t.Id == id) ?? Classic;
}
