using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace VibeCast.Core;

/// <summary>
/// The subtitle files that the player of a streaming service loads for itself, read as they come by. Nothing is ever asked for. A file says neither which
/// film it is of nor from where its times count, so it is believed only once several of its lines were on the screen, and then by when they were.
/// </summary>
public sealed partial class PassingSubtitles
{
    private const int MostTracks = 24, MostLines = 8000, Looks = 60, Agree = 3;
    private static readonly TimeSpan Near = TimeSpan.FromSeconds(1.5);
    private sealed class Track { public readonly List<(SubtitleLine Line, string Bare)> Lines = []; public readonly HashSet<(long, string)> Has = []; public long Used; }

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Track> _tracks = [];
    private long _turn;

    [GeneratedRegex(@"\d+", RegexOptions.CultureInvariant)] private static partial Regex Digits();
    [GeneratedRegex(@"X-TIMESTAMP-MAP=(?=.*MPEGTS:(\d+))(?=.*LOCAL:([\d:.]+))", RegexOptions.CultureInvariant)] private static partial Regex Map();
    [GeneratedRegex(@"vtt|ttml|dfxp|subtitle|caption|timedtext|/text/|stpp", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)] private static partial Regex Named();

    /// <summary>Whether it is worth a look, by its address, its kind and its size in bytes, or -1 when that isn't known.</summary>
    public static bool Perhaps(string url, string? kind, long size)
    {
        if (size is > 4_000_000 or >= 0 and < 20 || kind is not null && (kind.StartsWith("image/", StringComparison.OrdinalIgnoreCase) || kind.Contains("javascript", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("text/css", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))) return false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var at) || at.Scheme != "https" && !at.IsLoopback) return false;
        return kind is not null && Named().IsMatch(kind) || Named().IsMatch(at.AbsolutePath)
            // Netflix names its files by nothing at all. Those of the film are asked for in ranges, and only a subtitle isn't.
            || at.Host.EndsWith(".nflxvideo.net", StringComparison.OrdinalIgnoreCase) && !at.AbsolutePath.Contains("/range/", StringComparison.Ordinal);
    }

    /// <summary>Takes in what came from there. Says how many new lines that were, and 0 for anything that is no subtitle.</summary>
    public int Add(string url, byte[] body) => Add(url, Read(body));

    /// <summary>The same for lines that were read already.</summary>
    public int Add(string url, IReadOnlyList<SubtitleLine> lines)
    {
        if (lines.Count == 0) return 0;
        // The pieces of one track differ by their numbers only.
        var key = Uri.TryCreate(url, UriKind.Absolute, out var at) ? at.Host + (at.AbsolutePath.Length > 1 ? Digits().Replace(at.AbsolutePath, "#") : at.Query) : url;
        lock (_lock)
        {
            if (!_tracks.TryGetValue(key, out var track))
            {
                if (_tracks.Count >= MostTracks) _tracks.Remove(_tracks.MinBy(t => t.Value.Used).Key);
                _tracks[key] = track = new();
            }
            track.Used = ++_turn;
            var before = track.Lines.Count;
            foreach (var l in lines) if (track.Lines.Count < MostLines && track.Has.Add(((long)(l.At.TotalSeconds * 10), l.Text))) track.Lines.Add((l, Bare(l.Text)));
            return track.Lines.Count - before;
        }
    }

    /// <summary>All lines of the track that says what was on the screen, by the clock of the film. Null while none is sure.</summary>
    /// <param name="seen">What was on the screen, and when.</param>
    public List<SubtitleLine>? Fit(IReadOnlyList<SubtitleLine> seen)
    {
        var last = seen.OrderBy(l => l.At).TakeLast(Looks).Select(l => (l.At, Text: Bare(l.Text))).Where(l => l.Text.Length >= 6).ToList();
        if (last.Count < Agree) return null;
        lock (_lock)
        {
            (Track Track, TimeSpan By, int Votes)? best = null;
            foreach (var track in _tracks.Values)
            {
                // How much later on the screen than in the file, for each line that is in both. Ads move it, so the newest agreement counts.
                var later = last.SelectMany(s => track.Lines.Where(l => l.Bare.Length >= 6 && (l.Bare == s.Text || s.Text.Contains(l.Bare, StringComparison.Ordinal))).Select(l => (By: s.At - l.Line.At, s.At, s.Text))).ToList();
                foreach (var one in later.OrderByDescending(l => l.At).Take(12))
                {
                    var same = later.Where(l => (l.By - one.By).Duration() <= Near).ToList();
                    var votes = same.DistinctBy(l => l.Text).Count();
                    if (votes < Agree || best is { } b && votes <= b.Votes) continue;
                    var sorted = same.Select(l => l.By).Order().ToList();
                    best = (track, sorted[sorted.Count / 2], votes);
                }
            }
            if (best is not { } found) return null;
            found.Track.Used = ++_turn;
            return [.. found.Track.Lines.Select(l => new SubtitleLine(l.Line.At + found.By, l.Line.Text)).Where(l => l.At >= TimeSpan.Zero).OrderBy(l => l.At)];
        }
    }

    /// <summary>How much came by until now, for <see cref="Since"/>.</summary>
    public long Turn { get { lock (_lock) return _turn; } }

    /// <summary>The track that something came for since then, when it is only one. By its own clock.</summary>
    public List<SubtitleLine> Since(long turn) { lock (_lock) return _tracks.Values.Where(t => t.Used > turn).ToList() is [var one] ? [.. one.Lines.Select(l => l.Line).OrderBy(l => l.At)] : []; }

    public void Clear() { lock (_lock) _tracks.Clear(); }

    private static string Bare(string text) { var b = new StringBuilder(text.Length); foreach (var c in text) if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c)); return b.ToString(); }

    // ---- Reading ----

    /// <summary>WebVTT, or TTML, which may be packed into pieces of an MP4 file.</summary>
    public static List<SubtitleLine> Read(byte[] body)
    {
        var head = Encoding.UTF8.GetString(body, 0, Math.Min(body.Length, 400));
        if (head.TrimStart('\uFEFF', ' ', '\r', '\n').StartsWith("WEBVTT", StringComparison.Ordinal))
        {
            var text = Encoding.UTF8.GetString(body);
            var lines = SubtitleLines.Read(text);
            if (Map().Match(text) is { Success: true } m && SubtitleLines.Time(m.Groups[2].Value) is { } local && long.TryParse(m.Groups[1].Value, out var ticks))
                lines = [.. lines.Select(l => l with { At = l.At - local + TimeSpan.FromSeconds(ticks / 90000.0) })];
            return lines;
        }
        List<SubtitleLine> all = [];
        var bytes = body.AsSpan();
        // Only what looks like it, and no more than a file has pieces.
        for (var n = 0; n < 200; n++)
        {
            var from = Start(bytes);
            if (from < 0) break;
            var name = bytes[(from + 1)..];
            var end = name.StartsWith("tt:"u8) ? "</tt:tt>"u8 : "</tt>"u8;
            var to = bytes[from..].IndexOf(end);
            if (to < 0) break;
            all.AddRange(Ttml(Encoding.UTF8.GetString(bytes.Slice(from, to + end.Length))));
            bytes = bytes[(from + to + end.Length)..];
        }
        return all;

        static int Start(ReadOnlySpan<byte> s)
        {
            int a = s.IndexOf("<tt "u8), b = s.IndexOf("<tt:tt "u8), c = s.IndexOf("<tt\n"u8);
            return new[] { a, b, c }.Where(i => i >= 0).DefaultIfEmpty(-1).Min();
        }
    }

    private static List<SubtitleLine> Ttml(string text)
    {
        XElement root;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8_000_000 });
            root = XElement.Load(reader);
        }
        catch (XmlException) { return []; }
        double Rate(string name, double or) => root.Attributes().FirstOrDefault(a => a.Name.LocalName == name) is { } a && double.TryParse(a.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : or;
        var frames = Rate("frameRate", 30);
        if (root.Attributes().FirstOrDefault(a => a.Name.LocalName == "frameRateMultiplier")?.Value.Split(' ', ':') is [var up, var down] && double.TryParse(up, NumberStyles.Float, CultureInfo.InvariantCulture, out var u) && double.TryParse(down, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0) frames *= u / d;
        var ticks = Rate("tickRate", 1);
        List<SubtitleLine> all = [];
        foreach (var p in root.Descendants().Where(e => e.Name.LocalName == "p"))
        {
            // Some give each run of words its own time instead.
            var own = Begin(p);
            var at = own ?? p.Descendants().Select(Begin).FirstOrDefault(t => t is not null);
            if (at is not { } begin) continue;
            foreach (var over in p.Ancestors()) begin += Begin(over) ?? 0;
            var words = new StringBuilder();
            foreach (var node in p.DescendantNodes()) if (node is XText t) words.Append(t.Value); else if (node is XElement { Name.LocalName: "br" }) words.Append(' ');
            if (begin is >= 0 and < 360000 && SubtitleLines.Plain(words.ToString()) is { Length: > 0 } plain) all.Add(new(TimeSpan.FromSeconds(begin), plain));
        }
        return all;

        double? Begin(XElement e)
        {
            if (e.Attribute("begin")?.Value.Trim() is not { Length: > 0 } s) return null;
            static double? N(string n) => double.TryParse(n, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? v : null;
            if (s.Contains(':'))
            {
                var parts = s.Split(':').Select(N).ToList();
                if (parts.Count is < 2 or > 4 || parts.Contains(null)) return null;
                var last = parts.Count == 4 ? parts[3]!.Value / frames : 0;
                return parts.Take(3).Aggregate(0.0, (sum, n) => sum * 60 + n!.Value) + last;
            }
            return s.EndsWith("ms") ? N(s[..^2]) / 1000 : s[^1] switch { 's' => N(s[..^1]), 'm' => N(s[..^1]) * 60, 'h' => N(s[..^1]) * 3600, 't' => N(s[..^1]) / ticks, 'f' => N(s[..^1]) / frames, _ => null };
        }
    }
}
