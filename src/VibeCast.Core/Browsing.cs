using System.Text.Json;

namespace VibeCast.Core;

/// <summary>What somebody in the party looks at, before anything is on: the page, and what is in focus there.</summary>
/// <param name="App">The app, such as "youtube", "plex", "home" or that of a plugin.</param>
public sealed record Browsing(string App)
{
    /// <summary>The kind of the message that carries it, in both directions.</summary>
    public const string Kind = "browsing";
    public const string Home = "home";

    /// <summary>What the app is called, for those who don't have it.</summary>
    public string? Name { get; init; }
    /// <summary>The page, as the app calls it. Null for its first one.</summary>
    public string? Place { get; init; }
    /// <summary>What is in focus, as the app calls it.</summary>
    public string? Item { get; init; }
    /// <summary>The same in words, for those who can't be shown it.</summary>
    public string? Title { get; init; }
    /// <summary>A second line, such as the console of a game.</summary>
    public string? Detail { get; init; }
    /// <summary>The address of a picture of it.</summary>
    public string? Picture { get; init; }
    /// <summary>The commercials that are on, on a channel of cable TV, by the clock of the server. See <see cref="CableSpot"/>.</summary>
    public string? Break { get; init; }
    /// <summary>The next ones, which already play unseen for the host, so that everybody has them ready when the break begins.</summary>
    public string? Soon { get; init; }
    /// <summary>Filled in by the server.</summary>
    public string Who { get; init; } = "";
    /// <summary>When it became this, by the clock of the server. Filled in by the server.</summary>
    public long Since { get; init; }

    /// <summary>As the others may get it, whatever was sent. Null when it is none.</summary>
    public Browsing? Clean(string who, long now) => !IsApp(App) ? null : new(App)
    {
        Name = ServerText.Clean(Name, 40), Place = Short(Place), Item = Short(Item), Title = ServerText.Clean(Title, 200), Detail = ServerText.Clean(Detail, 120),
        Picture = Picture is { Length: <= 1000 } p && p.StartsWith("https://", StringComparison.Ordinal) ? p : null, Break = CableSpot.Parse(Break)?.ToString(), Soon = CableSpot.Parse(Soon)?.ToString(), Who = who, Since = now,
    };

    /// <summary>The same place and focus, whoever looks at it and since when.</summary>
    public bool Same(Browsing? other) => other is not null && this with { Who = "", Since = 0 } == other with { Who = "", Since = 0 };

    private static bool IsApp(string? app) => app is { Length: > 0 and <= 30 } && app.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');
    private static string? Short(string? s) => s is { Length: > 0 and <= 300 } && !s.Any(char.IsControl) ? s : null;
}

/// <summary>In a message: what somebody looks at now, or that they no longer browse.</summary>
public sealed record Browsed(string Who, Browsing? Now)
{
    public static Browsed? Read(JsonElement data)
    {
        try { return data.Deserialize<Browsed>(ServerClient.Json); }
        catch (JsonException) { return null; }
    }
}
