using System.Globalization;
using System.Text.Json.Serialization;

namespace VibeCast.Core;

/// <summary>One choice of a <see cref="SubtitleStyle"/>, by the name that is saved.</summary>
public sealed record SubtitleChoice(string Id, string Name);

/// <summary>
/// How subtitles look, in films and in the streaming apps. It is for text without a look of its own: styled subtitles (ASS), subtitles that are
/// pictures (Blu-ray, DVD), and words with a colour of their own stay as they were made.
/// </summary>
public sealed record SubtitleStyle
{
    public string Size { get; init; } = "normal";
    public string Font { get; init; } = "modern";
    public string Colour { get; init; } = "white";
    public string Edge { get; init; } = "soft";
    public string Back { get; init; } = "none";
    /// <summary>Also over what the streaming apps play. Off leaves theirs alone.</summary>
    public bool Apps { get; init; } = true;

    public static IReadOnlyList<SubtitleChoice> Sizes { get; } = [new("small", "Small"), new("normal", "Normal"), new("large", "Large"), new("larger", "Very large")];
    public static IReadOnlyList<SubtitleChoice> Fonts { get; } = [new("modern", "Modern"), new("bold", "Bold"), new("classic", "Classic"), new("round", "Rounded"), new("serif", "Serif"), new("typewriter", "Typewriter")];
    public static IReadOnlyList<SubtitleChoice> Colours { get; } = [new("white", "White"), new("soft", "Soft white"), new("yellow", "Yellow")];
    public static IReadOnlyList<SubtitleChoice> Edges { get; } = [new("soft", "Outline and shadow"), new("outline", "Outline"), new("shadow", "Shadow"), new("none", "None")];
    public static IReadOnlyList<SubtitleChoice> Backs { get; } = [new("none", "None"), new("glass", "Transparent"), new("solid", "Black")];

    /// <summary>As a part of each service's own size.</summary>
    [JsonIgnore] public double Scale => Size switch { "small" => 0.8, "large" => 1.25, "larger" => 1.55, _ => 1 };
    /// <summary>Every one of them comes with Windows.</summary>
    [JsonIgnore] public string Family => Font switch { "bold" => "Segoe UI Black", "classic" => "Arial", "round" => "Trebuchet MS", "serif" => "Georgia", "typewriter" => "Consolas", _ => "Segoe UI Semibold" };
    [JsonIgnore] public int Rgb => Colour switch { "soft" => 0xDCDCD6, "yellow" => 0xFFE14D, _ => 0xFFFFFF };
    [JsonIgnore] public bool Outlined => Edge is not ("shadow" or "none");
    [JsonIgnore] public bool Shadowed => Edge is not ("outline" or "none");
    /// <summary>How much of the box behind the words covers the picture, from 0 to 1.</summary>
    [JsonIgnore] public double Cover => Back switch { "glass" => 0.6, "solid" => 1, _ => 0 };

    [JsonIgnore] public string Name => string.Join(", ", new[] { Of(Sizes, Size), Of(Fonts, Font), Of(Colours, Colour) }.Select(c => c.Name));

    /// <summary>The choice with this name, or the first one that is the default.</summary>
    public static SubtitleChoice Of(IReadOnlyList<SubtitleChoice> all, string id) => all.FirstOrDefault(c => c.Id == id) ?? all[all == Sizes ? 1 : 0];

    /// <summary>The one so many places further, round and round.</summary>
    public static string Step(IReadOnlyList<SubtitleChoice> all, string id, int by) =>
        all[(all.ToList().IndexOf(Of(all, id)) + by % all.Count + all.Count) % all.Count].Id;

    // ---- For the streaming apps ----

    /// <summary>Where each player puts its subtitles. They belong to the services, so one that is changed there simply shows its own look again.</summary>
    /// <param name="Text">What holds the words themselves.</param>
    /// <param name="Boxes">What lies behind them, and is made larger or smaller. Its size is left alone when <paramref name="Sized"/> is false.</param>
    /// <param name="Plain">Words in the player's ordinary colour, where that can be told. Others keep theirs.</param>
    /// <param name="Sized">False for a player that has sizes of its own to choose from.</param>
    private sealed record Player(string Text, string Boxes, string? Plain = null, bool Sized = true);

    private const string Disney = ".dss-subtitle-renderer-cue > span, .hive-subtitle-renderer-cue > span, .dss-subtitle-renderer-line, .hive-subtitle-renderer-line", DisneyBoxes = ".dss-subtitle-renderer-cue, .hive-subtitle-renderer-cue";
    private const string NetflixText = ".player-timedtext-text-container span";

    private static readonly Dictionary<string, Player> Players = new()
    {
        ["youtube"] = new(".ytp-caption-segment", ".caption-window, .caption-visual-line", ".ytp-caption-segment[style*=\"fill: rgb(255, 255, 255)\"]", false),
        ["netflix"] = new(NetflixText, ".player-timedtext-text-container",
            $"{NetflixText}[style*=\"color:#ffffff\" i], {NetflixText}[style*=\"color: #ffffff\" i], {NetflixText}[style*=\"color: rgb(255, 255, 255)\"], {NetflixText}:not([style*=\"color:\"], [style*=\"color:\"] *)"),
        ["crunchyroll"] = new(".vibecast-caption, .bmpui-ui-subtitle-label", ".vibecast-caption-box, .bmpui-ui-subtitle-overlay"),
        ["twitch"] = new(".player-captions-container__caption-line, [data-a-target=\"player-captions-container\"] span", ".player-captions-container__caption-window"),
        ["disney"] = new(Disney, DisneyBoxes),
        ["hulu"] = new(".CaptionBox p, .CaptionBox span, " + Disney, ".CaptionBox, " + DisneyBoxes),
        ["max"] = new("[class^=\"TextCue\"]", "[data-testid=\"CueBoxContainer\"]"),
        ["prime"] = new(".atvwebplayersdk-captions-text", ".atvwebplayersdk-captions-region"),
        ["appletv"] = new(".video-player__subtitles span", ".video-player__subtitles"),
    };

    /// <summary>
    /// YouTube rolls its automatic subtitles through a box as tall as their lines, which cut off the edge and shadow below the last one. It scrolls,
    /// so it stays a box, with some room at the bottom. Its other lines come in with a short fade. Other services make their lines anew in ways that
    /// were never seen with a real film, and a fade that starts over and over would hide them, so those have none.
    /// </summary>
    private const string YouTube = """
        .ytp-caption-window-rollup { box-sizing: content-box !important; padding-bottom: 1.8vh !important }
        .ytp-caption-window-rollup.ytp-caption-window-bottom { translate: 0 1.8vh }
        @keyframes vibecast-line { from { opacity: 0 } }
        @media (prefers-reduced-motion: no-preference) { .caption-window:not(.ytp-caption-window-rollup) { animation: vibecast-line .15s ease-out } }

        """;

    /// <summary>Where the words of an app's subtitles are on its page, or null when that is not known.</summary>
    public static string? Words(string app) => Players.TryGetValue(app, out var p) ? p.Text : null;

    /// <summary>The rules for one app's pages. Empty when its subtitles are to stay as they are.</summary>
    public string Css(string app)
    {
        if (!Apps || !Players.TryGetValue(app, out var p)) return "";
        static string F(double n) => n.ToString("0.###", CultureInfo.InvariantCulture);
        var colour = $"#{Rgb:X6}";
        var font = $"\"{Family}\", \"Segoe UI\", sans-serif";
        var shadow = Shadowed ? "0 .05em .14em rgba(0,0,0,.85), 0 0 .35em rgba(0,0,0,.45)" : "none";
        var back = Cover > 0 ? $"rgba(0,0,0,{F(Cover)})" : "transparent";
        var css = $$"""
            :is({{p.Text}}) { font-family: {{font}} !important; font-variant: normal !important; background: {{back}} !important; text-shadow: {{shadow}} !important; -webkit-text-stroke: {{(Outlined ? ".11em rgba(0,0,0,.9)" : "0")}} !important; paint-order: stroke fill !important }
            :is({{p.Boxes}}) { background: transparent !important }
            video::cue { font-family: {{font}}; background: {{back}}; text-shadow: {{shadow}} }

            """;
        // White is what they have already. Left out, so that nothing with a colour of its own loses it.
        if (Rgb != 0xFFFFFF) css += $":is({p.Plain ?? p.Text}) {{ color: {colour} !important; fill: {colour} !important }}\nvideo::cue {{ color: {colour} }}\n";
        if (p.Sized && Scale != 1) css += $":is({p.Boxes}) {{ scale: {F(Scale)}; transform-origin: 50% 100% }}\n";
        return app == "youtube" ? css + YouTube : css;
    }
}
