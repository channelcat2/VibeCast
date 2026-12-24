using System.Text.RegularExpressions;

namespace VibeCast.Core;

public enum SpokenKind { Nothing, Search, Open, Home, Back, Play, Pause, Stop, Next, Previous, Forward, Rewind, Menu, Settings }

/// <summary>What somebody asked for. The app is an id such as "youtube", "plex" for Plex, or null for the one in use.</summary>
public sealed partial record SpokenRequest(SpokenKind Kind, string Words = "", string? App = null)
{
    private static readonly (string Id, string Names)[] Apps =
        [("youtube", "you ?tube"), ("netflix", "net ?fli(?:x|cks)"), ("crunchyroll", "crunchy ?rolls?"), ("twitch", "twitch"),
         ("disney", "disney(?: ?(?:\\+|plus))?"), ("hulu", "hulu|who lou"), ("max", "(?:hbo|h b o)(?: ?max)?"), ("prime", "(?:amazon )?prime(?: video)?"), ("appletv", "apple ?(?:tv|t\\.v\\.|t v)(?: ?(?:\\+|plus))?"), ("instagram", "insta(?: ?gram)?"), ("plex", "plex|flex|plecks")];

    /// <summary>Sorts a sentence into a command or a search. Only a whole sentence is a command, so films called "Home" or "Play Misty for Me" can be found.</summary>
    public static SpokenRequest Read(string? heard)
    {
        // Speech recognition writes sounds that are not words in brackets.
        var text = Noise().Replace(heard ?? "", " ");
        text = Spaces().Replace(text, " ").Trim(' ', '.', ',', '!', '?', '"', '-', '…');
        if (text.Length == 0 || !text.Any(char.IsLetterOrDigit)) return new(SpokenKind.Nothing);
        var plain = Spaces().Replace(text.ToLowerInvariant().Replace(",", ""), " ");
        if (plain.EndsWith(" please")) (plain, text) = (plain[..^7], text[..^7].TrimEnd(' ', ','));

        SpokenKind? command = plain switch
        {
            "home" or "go home" or "go to home" or "home page" or "go to the home page" => SpokenKind.Home,
            "back" or "go back" => SpokenKind.Back,
            "play" or "resume" or "continue" or "unpause" or "keep playing" => SpokenKind.Play,
            "pause" or "pause it" or "pause the movie" or "pause the video" => SpokenKind.Pause,
            "stop" or "stop it" or "stop watching" or "stop playing" => SpokenKind.Stop,
            "next" or "next episode" or "play the next episode" or "play next episode" or "skip this episode" => SpokenKind.Next,
            "previous" or "previous episode" or "play the previous episode" => SpokenKind.Previous,
            "fast forward" or "forward" or "skip forward" or "skip ahead" or "go forward" => SpokenKind.Forward,
            "rewind" or "skip back" or "go back a bit" => SpokenKind.Rewind,
            "menu" or "open the menu" or "open menu" => SpokenKind.Menu,
            "settings" or "open settings" or "open the settings" or "go to settings" => SpokenKind.Settings,
            _ => null,
        };
        if (command is { } c) return new(c);

        foreach (var (id, names) in Apps)
            if (Regex.IsMatch(plain, $"^(?:(?:open|go to|start|launch|show|switch to|show me) )?(?:{names})$")) return new(SpokenKind.Open, App: id);

        string? app = null;
        foreach (var (id, names) in Apps)
        {
            // "Search YouTube for cats", and "cats on YouTube".
            var first = Regex.Match(text, $"^(?:search|look) (?:in |on )?(?:{names}) for (.+)$", RegexOptions.IgnoreCase);
            var last = first.Success ? first : Regex.Match(text, $"^(.+?),? (?:on|in) (?:{names})$", RegexOptions.IgnoreCase);
            if (!last.Success) continue;
            (app, text) = (id, last.Groups[1].Value);
            break;
        }
        text = Lead().Replace(text, "").Trim();
        return text.Length == 0 ? new(SpokenKind.Nothing) : new(SpokenKind.Search, text, app);
    }

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*|♪")] internal static partial Regex Noise();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"^(?:search for|search|look for|look up|find me|find|show me) ", RegexOptions.IgnoreCase)] private static partial Regex Lead();
}
