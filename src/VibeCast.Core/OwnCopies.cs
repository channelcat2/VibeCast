namespace VibeCast.Core;

/// <summary>What the copies of a title in Plex are like, in plain words, such as "Season 1 in 480p and 720p. Season 2 in 4K with Dolby Vision and Dolby Atmos."</summary>
/// <param name="Words">For the page of the title.</param>
/// <param name="All4K">Nothing of it is there in less than 4K.</param>
public sealed record OwnCopies(string Words, bool All4K)
{
    /// <summary>A copy by its lines, as the quality is called, for a wide film has fewer lines than that. 0 when Plex doesn't say.</summary>
    public static int Lines(PlexMedia m) => m.VideoResolution?.ToLowerInvariant() switch
    {
        "4k" => 2160, { } r when int.TryParse(r, out var n) => n, "sd" => 480, _ => m.Width >= 3000 ? 2160 : m.Width >= 1800 ? 1080 : m.Height,
    };

    private static string Name(int lines) => lines >= 2160 ? "4K" : lines + "p";

    /// <summary>The best copy of a film, and which others are there. Null when Plex doesn't say what they are.</summary>
    public static OwnCopies? OfFilm(PlexItem film)
    {
        if (MediaChoice.Best(film) is not { } best || Lines(best.Media) is not (> 0 and var lines)) return null;
        var others = film.Media!.Select(Lines).Where(l => l > 0 && l != lines).Distinct().OrderDescending().Select(Name).ToList();
        return new($"Your copy is in {Name(lines)}{Extras(best)}.{(others.Count > 0 ? $" There is also one in {Join(others)}." : "")}", lines >= 2160);
    }

    /// <summary>The episodes to ask the server about once more, since only then it tells of HDR and Atmos: the first of each season that is all in one quality.</summary>
    public static List<PlexItem> ToAsk(IEnumerable<PlexItem> episodes) =>
        [.. Seasons(episodes).Where(s => s.Lines is [>= 1080]).OrderByDescending(s => s.Lines[0]).Take(12).Select(s => s.First)];

    /// <summary>The copies of a series, season by season, or counted when that would be a long list. Specials are left out unless there is nothing else.</summary>
    /// <param name="asked">Those of <see cref="ToAsk"/> with all that the server knows.</param>
    public static OwnCopies? OfSeries(IReadOnlyList<PlexItem> episodes, IReadOnlyCollection<PlexItem> asked)
    {
        var seasons = Seasons(episodes);
        if (seasons.Count == 0) return null;
        var all4K = seasons.All(s => s.Lines is [2160]);
        var runs = new List<(int From, int To, string What)>();
        foreach (var s in seasons)
        {
            var what = Join(s.Lines.Select(Name)) + (s.Lines.Count == 1 && asked.FirstOrDefault(a => a.RatingKey == s.First.RatingKey) is { } known && MediaChoice.Best(known) is { } copy ? Extras(copy) : "");
            if (runs.Count > 0 && runs[^1].What == what && runs[^1].To == s.Number - 1) runs[^1] = runs[^1] with { To = s.Number };
            else runs.Add((s.Number, s.Number, what));
        }
        if (runs.Count == 1) return new($"Your copies are in {runs[0].What}.", all4K);
        if (runs.Count <= 4) return new(string.Join(" ", runs.Select(r => $"{(r.From == 0 ? "Specials are" : r.From == r.To ? $"Season {r.From} is" : $"Seasons {r.From} to {r.To} are")} in {r.What}.")), all4K);
        var counts = seasons.SelectMany(s => s.All).GroupBy(l => l).OrderByDescending(g => g.Key).Select(g => $"{g.Count()} in {Name(g.Key)}");
        return new($"Your copies: {Join(counts)}.", all4K);
    }

    /// <summary>One season in a few words that stand beside each other, such as "4K", "Dolby Vision" and "Dolby Atmos", or "480p and 720p". Empty when Plex doesn't say.</summary>
    /// <param name="asked">Those of <see cref="ToAsk"/> with all that the server knows.</param>
    public static List<string> OfSeason(IEnumerable<PlexItem> episodes, IReadOnlyCollection<PlexItem> asked)
    {
        var all = episodes.ToList();
        var lines = all.Select(e => e.Media is { Count: > 0 } m ? m.Max(Lines) : 0).Where(l => l > 0).Distinct().Order().ToList();
        if (lines.Count == 0) return [];
        var more = lines.Count == 1 && asked.FirstOrDefault(a => all.Any(e => e.RatingKey == a.RatingKey)) is { } known && MediaChoice.Best(known) is { } copy ? copy.Badges().Skip(1) : [];
        return [Join(lines.Select(Name)), .. more];
    }

    /// <summary>What the button to the page about downloads says: what is on its way, or that there is a copy in 4K to get.</summary>
    public static string Button(IReadOnlyList<DownloadOption>? options, DownloadProgress? progress) =>
        progress is { Stage: "downloading" } ? "Downloading" : progress is { Stage: "searching" or "pending" or "importing" } ? progress.Short
        : Instead(options) is { } lesser ? lesser.Label : Upgrade(options) is not null ? "Upgrade to 4K" : "Downloads and quality";

    public static DownloadOption? Upgrade(IReadOnlyList<DownloadOption>? options) => options?.FirstOrDefault(o => o.Label.Contains("Upgrade to 4K", StringComparison.OrdinalIgnoreCase));

    /// <summary>What there is when no copy in 4K was found, such as "Upgrade to 1080p instead".</summary>
    public static DownloadOption? Instead(IReadOnlyList<DownloadOption>? options) => options?.FirstOrDefault(o => o.Id == "instead");
    /// <summary>What was looked for: when plain 4K is offered instead, that was the largest kind.</summary>
    public static string Sought(IReadOnlyList<DownloadOption>? options) => Instead(options)?.Label.Contains("4K", StringComparison.Ordinal) == true ? "4K Remux" : "4K";
    /// <summary>Whether to take that has not been answered yet.</summary>
    public static bool Asks(IReadOnlyList<DownloadOption>? options) => Instead(options) is not null && options!.Any(o => o.Id == "keep");

    /// <summary>What the page says under the buttons of a title that is in Plex.</summary>
    /// <param name="from">What downloads, such as "Reelhound".</param>
    public static string Hint(OwnCopies? own, IReadOnlyList<DownloadOption> options, DownloadProgress? progress, string from)
    {
        if (progress is { Stage: "stalled" } && Instead(options) is not null) return $"No {Sought(options)} copy was found, but there is a better one than yours. You can get that instead. Until then {from} keeps looking for {Sought(options)}.";
        if (progress is not null) return progress.Stage == "stalled" ? $"{from} keeps looking and downloads it as soon as there is one." : "";
        if (Upgrade(options) is not null) return "The better copy replaces the current one when its download finishes.";
        if (options.Any(o => o.Label.Contains("4K", StringComparison.Ordinal))) return "";
        return own switch { null => options.Count > 0 ? "" : "No better version is available right now.", { All4K: true } => options.Count > 0 ? "" : "Already in 4K, so there is nothing to upgrade.", _ => $"{from} doesn't offer this in 4K." };
    }

    private sealed record Season(int Number, List<int> Lines, List<int> All, PlexItem First);

    private static List<Season> Seasons(IEnumerable<PlexItem> episodes)
    {
        var all = episodes.Select(e => (Item: e, Lines: e.Media is { Count: > 0 } m ? m.Max(Lines) : 0)).Where(e => e.Lines > 0).GroupBy(e => e.Item.ParentIndex ?? 0).OrderBy(g => g.Key)
            .Select(g => new Season(g.Key, [.. g.Select(e => e.Lines).Distinct().Order()], [.. g.Select(e => e.Lines)], g.First().Item)).ToList();
        return all.Any(s => s.Number > 0) ? [.. all.Where(s => s.Number > 0)] : all;
    }

    private static string Extras(MediaChoice c)
    {
        var picture = c.Hdr switch { HdrKind.DolbyVision or HdrKind.DolbyVisionOnly => "Dolby Vision", HdrKind.Hdr10 => "HDR10", HdrKind.Hlg => "HDR", _ => null };
        var sound = c.Audio.Any(MediaChoice.IsAtmos) ? "Dolby Atmos" : c.Media.AudioChannels switch { > 2 and var n => $"{n - 1}.1 sound", 2 => "stereo sound", 1 => "mono sound", _ => null };
        var both = new[] { picture, sound }.OfType<string>().ToList();
        return both.Count > 0 ? " with " + Join(both) : "";
    }

    private static string Join(IEnumerable<string> words) => words.ToList() is { Count: > 1 } w ? string.Join(", ", w[..^1]) + " and " + w[^1] : string.Concat(words);
}
