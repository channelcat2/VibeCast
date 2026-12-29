using System.Text.Json;

namespace VibeCast.Core;

/// <summary>Whom somebody lets see or do something.</summary>
public enum Audience { Nobody, Friends, Everyone }

/// <summary>How somebody wants to be seen. With Busy their VibeCast shows no messages and invitations over what they do. Hidden looks as if they weren't there.</summary>
public enum Presence { Online, Busy, Hidden }

/// <summary>
/// What somebody on a server decides about others. The server keeps to it, not only VibeCast. What they watch and play is shared with nobody until they say so.
/// All else begins as it was before there was a choice.
/// </summary>
public sealed record SocialPrefs
{
    public Presence Presence { get; init; } = Presence.Online;
    /// <summary>Who sees what they watch or play.</summary>
    public Audience Activity { get; init; } = Audience.Nobody;
    /// <summary>With the title, and not only the app.</summary>
    public bool Titles { get; init; } = true;
    /// <summary>Who may invite them to a party.</summary>
    public Audience Invites { get; init; } = Audience.Everyone;
    /// <summary>Who may write to them and recommend them something.</summary>
    public Audience Messages { get; init; } = Audience.Everyone;
    /// <summary>Who may come into a party of theirs without being invited.</summary>
    public Audience Join { get; init; } = Audience.Nobody;

    /// <summary>A number that this version doesn't know counts as the most careful choice.</summary>
    public SocialPrefs Clean() => this with
    {
        Presence = Enum.IsDefined(Presence) ? Presence : Presence.Hidden, Activity = Known(Activity), Invites = Known(Invites), Messages = Known(Messages), Join = Known(Join),
    };
    private static Audience Known(Audience a) => Enum.IsDefined(a) ? a : Audience.Nobody;
}

/// <summary>What somebody watches or plays. It only leaves their VibeCast when they share it.</summary>
/// <param name="App">Such as "Plex" or "Retro games".</param>
/// <param name="Title">Null when they share only the app.</param>
public sealed record Activity(string App, string? Title, bool Plays)
{
    /// <summary>What a VibeCast tells the server with. Without data, nothing is on any more.</summary>
    public const string Kind = "activity";
    public string Text => (Plays, Title) switch { (true, { } t) => $"Playing {t}", (false, { } t) => $"Watching {t} on {App}", (true, _) => $"Playing {App}", _ => $"Watching {App}" };

    public static Activity? Read(JsonElement data)
    {
        try
        {
            return data.Deserialize<Activity>(ServerClient.Json) is { } a && ServerText.Clean(a.App, 40) is { } app ? new(app, ServerText.Clean(a.Title, 120), a.Plays) : null;
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>How somebody stands to whoever looks at them.</summary>
public enum Bond { None, Friend,
    /// <summary>They would like to be friends, and wait for an answer.</summary>
    Asks,
    /// <summary>They were asked, and have not answered yet.</summary>
    Asked,
    /// <summary>Whoever looks has blocked them. Those who are blocked are not told.</summary>
    Blocked }

/// <summary>Whether one can get into the party that somebody is in.</summary>
public enum Entry { None, Ask, Open }

/// <summary>A film, a series or a video that somebody thinks another one would like.</summary>
public sealed record Recommendation(string Id, string From, PartyItem Item, string? Note, long Time)
{
    /// <summary>Of a new one, and with its id of one that was taken away.</summary>
    public const string Kind = "recommended";
    public const int Most = 100, NoteLength = 200;
}
/// <param name="To">The people it is for.</param>
public sealed record RecommendAsk(List<string> To, PartyItem Item, string? Note = null) { public const int Most = 20; }

/// <summary>Somebody would like to come into the party. It reaches the host, who can invite them.</summary>
public sealed record JoinWish(string From) { public const string Kind = "wish"; }
