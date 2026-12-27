namespace VibeCast.Core;

/// <summary>What is said in all of a film, from the subtitles beside it or inside of it. It needs only the server, so it also works for one that isn't open.</summary>
public static partial class FilmScript
{
    /// <summary>Those that are text, which can be read.</summary>
    public static bool Readable(PlexStream s) => s.IsExternal ? s.Codec is "srt" or "subrip" or "ass" or "ssa" or "vtt" or "webvtt" : s is { Index: not null, Codec: "srt" or "subrip" or "ass" or "ssa" };

    /// <summary>Those that are pictures of the writing, as on a Blu-ray. Somebody has to look at them, which takes a while.</summary>
    public static bool Seen(PlexStream s) => s is { IsExternal: false, Index: not null, Codec: "pgs" or "hdmv_pgs_subtitle" };

    /// <summary>Made for people who can't hear it, with "(BELL TOLLING)" beside what is said.</summary>
    internal static bool Sounds(PlexStream s) => Impaired().IsMatch($"{s.Label} {s.Title}");
    [System.Text.RegularExpressions.GeneratedRegex(@"\b(?:SDH|CC|HI)\b|hearing", System.Text.RegularExpressions.RegexOptions.CultureInvariant)] private static partial System.Text.RegularExpressions.Regex Impaired();
    private static string Spoken(PlexStream s) => s.Language ?? s.Label.Split(' ', '(')[0];

    /// <summary>In a whole film there are more lines than this in each minute. Fewer are only the foreign parts, or what is written on signs.</summary>
    private const double Few = 2;

    /// <summary>The language of this PC, as the names of subtitles have it.</summary>
    public static string Language
    {
        get
        {
            var c = System.Globalization.CultureInfo.CurrentUICulture;
            return (c.IsNeutralCulture ? c : c.Parent).EnglishName;
        }
    }

    /// <summary>
    /// Reads the ones that are on, or those in <paramref name="language"/>. In the same language, those that describe sounds too come first, for many a
    /// scene has no words. Ones that can't be read or have only a few lines make way for the next.
    /// </summary>
    /// <param name="duration">Of the film, in milliseconds. 0 when it is not known.</param>
    /// <param name="pictures">Also those that are pictures, when none that is text has all lines.</param>
    /// <returns>The lines, and whether these are all of them. Empty when there are none that can be read.</returns>
    public static async Task<(bool Whole, List<SubtitleLine> Lines)> Best(IReadOnlyList<PlexStream> subtitles, PlexStream? chosen, long duration, string language, Func<PlexStream, Task<(bool Whole, List<SubtitleLine> Lines)>> read, bool pictures = false)
    {
        bool Known(PlexStream s) => s == chosen || s.Label.Contains(language, StringComparison.OrdinalIgnoreCase);
        bool Enough(List<SubtitleLine> l) => l.Count > 0 && l.Count >= duration / 60_000.0 * Few;
        var text = subtitles.Where(Readable).ToList();
        if (!pictures || !subtitles.Any(s => Seen(s) && !s.Forced && Known(s))) return await Walk(text, chosen, duration, language, read).ConfigureAwait(true);
        var best = await Walk(text.Where(Known), chosen, duration, language, read).ConfigureAwait(true);
        if (Enough(best.Lines)) return best;
        // Not many of them, for each takes a while, and never the foreign parts alone. In a language they know, pictures are better than text in another one.
        var seen = await Walk(subtitles.Where(s => Seen(s) && !s.Forced && Known(s)).Take(2), chosen, duration, language, read).ConfigureAwait(true);
        if (seen.Lines.Count > best.Lines.Count) best = seen;
        return best.Lines.Count > 0 ? best : await Walk(text.Where(s => !Known(s)), chosen, duration, language, read).ConfigureAwait(true);
    }

    private static async Task<(bool Whole, List<SubtitleLine> Lines)> Walk(IEnumerable<PlexStream> readable, PlexStream? chosen, long duration, string language, Func<PlexStream, Task<(bool Whole, List<SubtitleLine> Lines)>> read)
    {
        var left = readable.ToList();
        var next = chosen is not null && left.Contains(chosen) ? chosen : null;
        var speaks = next is null ? language : Spoken(next);
        if (next is null || !Sounds(next)) next = left.Find(s => Sounds(s) && Spoken(s).Equals(speaks, StringComparison.OrdinalIgnoreCase)) ?? next;
        (bool Whole, List<SubtitleLine> Lines) best = (false, []);
        while (left.Count > 0)
        {
            var one = next ?? left[MediaChoice.PreferredSubtitle([.. left.Select(s => s.Label)], language)];
            // Better a few lines in a language they know than all of them in another.
            if (best.Lines.Count > 0 && !one.Label.Contains(language, StringComparison.OrdinalIgnoreCase)) break;
            next = null;
            left.Remove(one);
            var got = await read(one).ConfigureAwait(true);
            if (got.Lines.Count > best.Lines.Count) best = got;
            if (best.Lines.Count > 0 && best.Lines.Count >= duration / 60_000.0 * Few) break;
        }
        return best;
    }

    /// <summary>For the log, when there are no lines: what there is instead, such as "none of 3 subtitles is text (pgs, vobsub)".</summary>
    public static string Why(IReadOnlyList<PlexStream> subtitles) => subtitles.Count == 0 ? "it has no subtitles"
        : subtitles.Count(Readable) is > 0 and var n ? $"{n} of {subtitles.Count} subtitles are text, but no line could be read"
        : $"none of {subtitles.Count} subtitles is text ({string.Join(", ", subtitles.Select(s => s.Codec ?? "unknown").Distinct())})";

    /// <summary>The lines of one of them. Throws when the server does not answer.</summary>
    /// <param name="file">The film they are in, as the server calls it.</param>
    public static async Task<(bool Whole, List<SubtitleLine> Lines)> Read(PlexServer server, string file, PlexStream stream, Action<string>? log, CancellationToken ct, Func<PgsPicture, Task<string>>? see = null)
    {
        if (stream is { IsExternal: true, Key: { } key })
        {
            var bytes = await server.GetImageAsync(key, ct).ConfigureAwait(false);
            string text;
            try { text = new System.Text.UTF8Encoding(false, true).GetString(bytes); }
            catch (System.Text.DecoderFallbackException) { text = System.Text.Encoding.Latin1.GetString(bytes); }
            return (true, await Task.Run(() => SubtitleLines.Read(text), ct).ConfigureAwait(false));
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var read = await Task.Run(() => MkvSubtitles.Read((from, count, stop) => server.GetPieceAsync(file, from, count, stop), stream.Index!.Value, see is null ? TimeSpan.FromSeconds(8) : TimeSpan.FromMinutes(5), ct, see), ct).ConfigureAwait(false);
        log?.Invoke(read is { } r ? $"read {r.Lines.Count} lines of the subtitles inside the film in {clock.ElapsedMilliseconds} ms{(r.Whole ? "" : ", not all")}" : "the subtitles inside the film can't be read by its index");
        return read is { } all ? (all.Whole, all.Lines) : (false, []);
    }
}
