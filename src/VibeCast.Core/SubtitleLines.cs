using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>Something that was said in a film, as its subtitles have it.</summary>
public sealed record SubtitleLine(TimeSpan At, string Text);

/// <summary>Reads subtitle files as plain words, for whoever wants to know what was said. How they look is lost.</summary>
public static partial class SubtitleLines
{
    [GeneratedRegex(@"^\s*((?:\d+:)?\d+:\d+[,.]\d+)\s*-->", RegexOptions.CultureInvariant)] private static partial Regex Times();
    [GeneratedRegex(@"<[^>]*>|\{[^}]*\}", RegexOptions.CultureInvariant)] private static partial Regex Marks();
    [GeneratedRegex(@"\\p[1-9]", RegexOptions.CultureInvariant)] private static partial Regex Drawn();
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)] private static partial Regex Gaps();

    /// <summary>SRT, WebVTT or ASS, the earliest line first. Empty for anything else.</summary>
    public static List<SubtitleLine> Read(string file)
    {
        var all = new List<SubtitleLine>();
        var rows = file.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split('\n');
        if (rows.Any(r => r.StartsWith("Dialogue:", StringComparison.Ordinal)))
        {
            // The format says where the words are. They come last, and may have commas.
            var order = rows.LastOrDefault(r => r.StartsWith("Format:", StringComparison.Ordinal) && r.Contains("Text", StringComparison.Ordinal))?[7..].Split(',').Select(p => p.Trim()).ToList() ?? [];
            var (start, count) = (order.IndexOf("Start") is var i and >= 0 ? i : 1, order.Count > 0 ? order.Count : 10);
            foreach (var r in rows)
                if (r.StartsWith("Dialogue:", StringComparison.Ordinal) && r[9..].Split(',', count) is var parts && parts.Length == count && !Drawn().IsMatch(parts[^1]) && Time(parts[start]) is { } at)
                    Add(at, parts[^1].Replace("\\N", " ").Replace("\\n", " ").Replace("\\h", " "));
        }
        else
            for (var n = 0; n < rows.Length; n++)
            {
                if (Times().Match(rows[n]) is not { Success: true } m || Time(m.Groups[1].Value) is not { } at) continue;
                var words = new List<string>();
                while (n + 1 < rows.Length && rows[n + 1].Trim().Length > 0 && !Times().IsMatch(rows[n + 1])) words.Add(rows[++n]);
                Add(at, string.Join(' ', words));
            }
        return [.. all.OrderBy(l => l.At)];

        void Add(TimeSpan at, string text) { if (Plain(text) is { Length: > 0 } plain) all.Add(new(at, plain)); }
    }

    public static string Plain(string text) => Gaps().Replace(WebUtility.HtmlDecode(Marks().Replace(text, "")), " ").Trim();

    internal static TimeSpan? Time(string text)
    {
        var at = 0.0;
        foreach (var p in text.Trim().Replace(',', '.').Split(':'))
            if (double.TryParse(p, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n)) at = at * 60 + n; else return null;
        return at < 360000 ? TimeSpan.FromSeconds(at) : null;
    }

    /// <summary>What was said until then, and nothing that comes later.</summary>
    public static List<SubtitleLine> Until(IEnumerable<SubtitleLine> all, TimeSpan now) => [.. all.Where(l => l.At <= now).OrderBy(l => l.At)];
}

/// <summary>
/// Remembers the subtitles of one film while they are shown, for films whose subtitles come in no file. What was seen twice, because somebody went
/// back, is there once.
/// </summary>
public sealed class ShownLines
{
    private const int Most = 4000;
    private readonly List<SubtitleLine> _all = [];

    public void Clear() { lock (_all) _all.Clear(); }

    public void Add(TimeSpan at, string text)
    {
        var plain = SubtitleLines.Plain(text);
        if (plain.Length == 0) return;
        lock (_all)
        {
            // The same line is drawn again when its look or the size of the picture changes.
            if (_all.Any(l => l.Text == plain && (l.At - at).Duration() < TimeSpan.FromSeconds(8))) return;
            _all.Add(new(at, plain));
            if (_all.Count > Most) _all.RemoveAt(0);
        }
    }

    public List<SubtitleLine> Until(TimeSpan now) { lock (_all) return SubtitleLines.Until(_all, now); }
}
