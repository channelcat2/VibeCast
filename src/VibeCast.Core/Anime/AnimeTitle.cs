using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>A place where a title can be watched, as listed on AniList. That list is for the whole world.</summary>
public sealed record AnimePlace(string Site, string Url);

/// <summary>What somebody on AniList wrote about a title in one sentence.</summary>
/// <param name="Agree">How many of those who voted on it agree, from 0 to 1.</param>
public sealed record AnimeVoice(string Text, string By, int Score, int Votes, double Agree);

/// <summary>An anime as AniList knows it. Each season is one of its own there.</summary>
public sealed partial class AnimeTitle
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    /// <summary>All names it goes by, with <see cref="Name"/>.</summary>
    public string[] Names { get; init; } = [];
    public bool Film { get; init; }
    /// <summary>A season or a film, and not a special or a clip.</summary>
    public bool Main { get; init; } = true;
    public int? Year { get; init; }
    public DateOnly? Starts { get; init; }
    /// <summary>"RELEASING", "FINISHED", "NOT_YET_RELEASED", "CANCELLED" or "HIATUS".</summary>
    public string Status { get; init; } = "";
    public int Episodes { get; init; }
    public int Minutes { get; init; }
    /// <summary>The next episode and when it is on in Japan, in Unix seconds.</summary>
    public (int Number, long At)? Next { get; init; }
    /// <summary>From 1 to 100, or 0 while too few have rated it.</summary>
    public int Score { get; init; }
    /// <summary>How many have it on their list.</summary>
    public int Fans { get; init; }
    public int Trending { get; init; }
    public string[] Genres { get; init; } = [];
    /// <summary>What it is about, the most telling first. Those that would give the story away are left out.</summary>
    public string[] Tags { get; init; } = [];
    public string? Cover { get; init; }
    public uint? Colour { get; init; }
    public string? Banner { get; init; }
    public string? Trailer { get; init; }
    public string? Studio { get; init; }
    public AnimePlace[] Places { get; init; } = [];
    public AnimeVoice[] Voices { get; init; } = [];
    /// <summary>What people recommend to those who like it, with how many agreed.</summary>
    public (int Id, int Votes)[] Likes { get; init; } = [];
    /// <summary>The seasons before it, and what it belongs to.</summary>
    public int[] After { get; init; } = [];

    /// <summary>The name of the whole series, without the number of the season.</summary>
    public string Series => field ??= SeriesOf(Name);
    /// <summary>It goes on from an earlier season.</summary>
    public bool Later => After.Length > 0 || Series != Name;
    /// <summary>Not adult for AniList, but not for everybody in a living room either. It is only offered to those who watched the seasons before.</summary>
    public bool Racy => Genres.Contains("Ecchi");

    [GeneratedRegex(@"[\s:,\-–—]+(?:(?:the\s+)?(?:final|last|\d{1,2}(?:st|nd|rd|th)|second|third|fourth|fifth|sixth)\s+(?:season|cour)|season\s+\d{1,2}|s\d{1,2}|part\s+(?:\d{1,2}|[ivx]+)|cour\s+\d|(?:II|III|IV|V|VI)|(?<!\bNo[.:]?\s*)[2-9])(?=$|[\s:,\-–—]).*$", RegexOptions.IgnoreCase)]
    private static partial Regex Numbered();

    /// <summary>"Shangri-La Frontier Season 3" is of "Shangri-La Frontier".</summary>
    public static string SeriesOf(string name) => Numbered().Match(name) is { Success: true, Index: > 1 } m ? name[..m.Index].TrimEnd() : name;

    /// <summary>A name without case, accents or signs, to compare it.</summary>
    public static string Plain(string name)
    {
        var b = new StringBuilder(name.Length);
        foreach (var c in name.Normalize(NormalizationForm.FormD)) if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c));
        return b.ToString();
    }

    // Reviews on AniList carry no sign for this in their one sentence, so any that talks of an ending or a death is left out.
    [GeneratedRegex(@"spoil|\b(?:dies|died|dead|death|deaths|kill(?:s|ed|er)?|murder\w*|betray\w*|twist\w*|ending|ends|finale|reveal\w*|turns out|traitor|sacrific\w*|marr(?:y|ies|ied)|pregnan\w*|resurrect\w*|sex\w*|porn\w*|hentai|incest\w*|rape\w*|fuck\w*|shit\w*|pedo\w*|loli\w*)\b|~!", RegexOptions.IgnoreCase)]
    private static partial Regex Telling();

    /// <summary>Whether a sentence can be shown to somebody who has not seen it, in any living room.</summary>
    public static bool Safe(string text) => text.Length is >= 12 and <= 200 && !Telling().IsMatch(text) && text.Any(char.IsLetter);

    /// <summary>What is best to read about it: by people who liked it, and with whom others agreed.</summary>
    public IEnumerable<AnimeVoice> Best => Voices.Where(v => v.Score >= 60 && v.Agree >= 0.5).OrderByDescending(v => v.Agree * Math.Log(v.Votes + 2));

    /// <summary>When the next episode is on, such as "Episode 8 today at 4:30 PM". In the time of this PC.</summary>
    public string? NextUp(DateTimeOffset now, CultureInfo? culture = null)
    {
        if (Next is not var (number, at)) return null;
        var (when, c) = (DateTimeOffset.FromUnixTimeSeconds(at).ToLocalTime(), culture ?? CultureInfo.CurrentCulture);
        if (when <= now) return null;
        var days = (when.Date - now.ToLocalTime().Date).Days;
        var day = days switch { 0 => "today", 1 => "tomorrow", < 7 => when.ToString("dddd", c), _ => when.ToString("MMM d", c) };
        return $"Episode {number} {day} at {when.ToString("t", c)}";
    }

    /// <summary>The same in a word or two.</summary>
    public string? NextShort(DateTimeOffset now, CultureInfo? culture = null)
    {
        if (Next is not var (number, at) || at <= now.ToUnixTimeSeconds()) return null;
        var (when, c) = (DateTimeOffset.FromUnixTimeSeconds(at).ToLocalTime(), culture ?? CultureInfo.CurrentCulture);
        var days = (when.Date - now.ToLocalTime().Date).Days;
        return $"Ep {number} · {days switch { 0 => "Today", 1 => "Tomorrow", < 7 => when.ToString("ddd", c), _ => when.ToString("MMM d", c) }}";
    }
}
