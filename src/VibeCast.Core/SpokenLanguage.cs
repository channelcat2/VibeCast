using System.Collections.Concurrent;
using System.Globalization;

namespace VibeCast.Core;

/// <summary>
/// In which language a film is heard. Many files begin with a dubbed version, and Plex takes the first one unless it is set to choose a language for the
/// account. So when nobody chose a track, a dubbed one makes way for one in the language of this PC. A Japanese film stays Japanese.
/// </summary>
public static class SpokenLanguage
{
    /// <summary>Where a language is a film's own. Others are left as Plex has them.</summary>
    private static readonly Dictionary<string, string[]> s_homes = new()
    {
        ["en"] = ["United States", "United Kingdom", "Canada", "Australia", "New Zealand", "Ireland", "South Africa"],
        ["it"] = ["Italy", "Switzerland"],
        ["fr"] = ["France", "Belgium", "Canada", "Switzerland", "Luxembourg", "Senegal"],
        ["de"] = ["Germany", "Austria", "Switzerland", "West Germany", "East Germany", "Luxembourg"],
        ["es"] = ["Spain", "Mexico", "Argentina", "Chile", "Colombia", "Peru", "Uruguay", "Venezuela", "Cuba", "Ecuador", "Bolivia", "Paraguay", "Guatemala", "Costa Rica", "Dominican Republic", "Puerto Rico", "Panama"],
        ["pt"] = ["Portugal", "Brazil"],
        ["ru"] = ["Russia", "Soviet Union", "Belarus", "Ukraine", "Kazakhstan"],
        ["uk"] = ["Ukraine"],
        ["pl"] = ["Poland"],
        ["cs"] = ["Czech", "Czechoslovakia"],
        ["hu"] = ["Hungary"],
        ["tr"] = ["Turkey", "Türkiye"],
        ["nl"] = ["Netherlands", "Belgium"],
        ["da"] = ["Denmark"],
        ["sv"] = ["Sweden", "Finland"],
        ["no"] = ["Norway"],
        ["nb"] = ["Norway"],
        ["fi"] = ["Finland"],
        ["ja"] = ["Japan"],
        ["ko"] = ["Korea"],
        ["zh"] = ["China", "Hong Kong", "Taiwan", "Singapore"],
        ["hi"] = ["India"],
        ["ta"] = ["India", "Sri Lanka"],
        ["te"] = ["India"],
    };

    /// <summary>The language of this PC, such as "en".</summary>
    public static string Here => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    /// <summary>Such as "it", or null when the file doesn't say. Plex writes "it", "it-IT" or "ita".</summary>
    public static string? Of(PlexStream s)
    {
        if (s.LanguageTag is { Length: > 1 } tag) return Short(tag.Split('-', '_')[0].ToLowerInvariant());
        return s.LanguageCode is { Length: > 1 } code ? Short(code.ToLowerInvariant()) : null;
    }

    private static string? Short(string code) => code.Length == 2 ? code : code is "und" or "mis" or "mul" or "zxx" ? null
        : s_codes.Value.GetValueOrDefault(code switch { "ger" => "deu", "fre" => "fra", "dut" => "nld", "cze" => "ces", "chi" => "zho", _ => code });

    private static readonly Lazy<Dictionary<string, string>> s_codes = new(() => CultureInfo.GetCultures(CultureTypes.NeutralCultures)
        .Where(c => c.TwoLetterISOLanguageName.Length == 2).GroupBy(c => c.ThreeLetterISOLanguageName).ToDictionary(g => g.Key, g => g.First().TwoLetterISOLanguageName));

    /// <summary>A film, or the series of an episode: a language chosen for one episode is meant for all of them.</summary>
    public static string TitleOf(PlexItem item) => item is { Type: "episode", GrandparentRatingKey: { Length: > 0 } show } ? show : item.RatingKey;

    /// <summary>The track that is on only because the file begins with it, or marks it as its usual one. Null when somebody chose another.</summary>
    private static PlexStream? Unchosen(MediaChoice c)
    {
        var usual = c.Audio.FirstOrDefault(s => s.Default) ?? c.Audio.FirstOrDefault();
        return !c.Audio.Any(s => s.Selected) || usual is { Selected: true } ? usual : null;
    }

    /// <summary>
    /// Puts the right track on, only in this copy of what Plex said. Nothing is sent to Plex, and a track that somebody chose stays.
    /// </summary>
    /// <param name="here">The language of this PC.</param>
    /// <param name="chosen">The one that was chosen in VibeCast for this title before, or null.</param>
    /// <param name="country">Where it was made, first of all. Only asked when it matters.</param>
    public static async Task Settle(PlexItem item, string here, string? chosen, Func<Task<string?>> country)
    {
        foreach (var media in item.Media ?? [])
        {
            if (media.Part is not { Count: > 0 } parts) continue;
            var c = new MediaChoice { Media = media, Part = parts[0] };
            if (c.Audio.Count < 2 || Unchosen(c) is not { } now || Of(now) is not { } speaks) continue;
            var wanted = chosen ?? here;
            if (speaks == wanted || c.Audio.FirstOrDefault(s => Of(s) == wanted && !IsExtra(s)) is not { } better) continue;
            if (chosen is null && (!s_homes.TryGetValue(speaks, out var homes) || await country().ConfigureAwait(false) is not { } made
                || homes.Any(h => made.Contains(h, StringComparison.OrdinalIgnoreCase)))) continue;
            foreach (var s in c.Audio) s.Selected = s == better;
            // Those that only translate the foreign parts for who hears the dubbed version.
            if (c.CurrentSubtitle is { Forced: true } sub && Of(sub) == speaks) sub.Selected = false;
        }
    }

    /// <summary>Somebody talking about the film, or describing the picture.</summary>
    private static bool IsExtra(PlexStream s) => new[] { "comment", "descri", "narrat" }.Any(w => $"{s.Title} {s.Label}".Contains(w, StringComparison.OrdinalIgnoreCase));
}

public sealed partial class PlexServer
{
    /// <summary>The language that was chosen in VibeCast for the film or series of that number, and what keeps one. See <see cref="SpokenLanguage"/>.</summary>
    public Func<string, string?>? ChosenLanguage { get; set; }
    public Action<string, string>? LanguageChosen { get; set; }

    private readonly ConcurrentDictionary<string, string> _madeIn = new();

    private async Task<PlexItem?> InTheirLanguage(PlexItem? item, CancellationToken ct)
    {
        if (item is not { IsPlayable: true }) return item;
        await SpokenLanguage.Settle(item, SpokenLanguage.Here, ChosenLanguage?.Invoke(SpokenLanguage.TitleOf(item)), async () =>
        {
            if (item.Type != "episode") return item.Country?.FirstOrDefault()?.Tag;
            // Plex tells it only of the series.
            if (item.GrandparentRatingKey is not { Length: > 0 } show) return null;
            if (_madeIn.TryGetValue(show, out var known)) return known;
            try
            {
                var made = (await Get($"/library/metadata/{E(show)}", ct).ConfigureAwait(false)).Metadata?.FirstOrDefault()?.Country?.FirstOrDefault()?.Tag;
                return made is null ? null : _madeIn[show] = made;
            }
            catch (Exception e) when ((e is HttpRequestException or IOException or OperationCanceledException or System.Text.Json.JsonException) && !ct.IsCancellationRequested) { return null; } // Then it plays as Plex has it.
        }).ConfigureAwait(false);
        return item;
    }

    /// <summary>Somebody chose this sound track. Plex remembers the track of this film or episode, and VibeCast the language for the whole series.</summary>
    public Task SelectAudioAsync(PlexItem item, PlexPart part, PlexStream track, CancellationToken ct = default)
    {
        if (SpokenLanguage.Of(track) is { } language) LanguageChosen?.Invoke(SpokenLanguage.TitleOf(item), language);
        return SelectStreamAsync(part, track.Id, null, ct);
    }
}
