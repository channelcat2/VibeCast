using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace VibeCast.Core;

/// <summary>Subtitles that a service has for a film.</summary>
/// <param name="Language">As the service writes it, such as "en" or "en-US".</param>
/// <param name="Described">Sounds are written down too.</param>
/// <param name="Files">Where they are, in their order. When <paramref name="Listed"/>, it is one more list, which has them.</param>
public sealed record SubtitleSource(string Language, bool Described, IReadOnlyList<string> Files, bool Listed = false);

/// <summary>
/// What a player is told about its film before it plays has the subtitles too, also while none are shown. It is read as it comes by, so that all of
/// them can be had with a request or a few, for one film that somebody wants something for.
/// </summary>
public static partial class SubtitleLists
{
    /// <summary>More files than that are not asked for: a player would never get them at once either.</summary>
    public const int MostFiles = 40;
    private const int MostTracks = 200;

    [GeneratedRegex("""([A-Z0-9-]+)=("[^"]*"|[^,]*)""", RegexOptions.CultureInvariant)] private static partial Regex Attributes();
    [GeneratedRegex(@"\$(RepresentationID|Number|Time|Bandwidth)(?:%0(\d+)d)?\$", RegexOptions.CultureInvariant)] private static partial Regex Places();
    [GeneratedRegex(@"X-TIMESTAMP-MAP=(?=.*MPEGTS:(\d+))(?=.*LOCAL:([\d:.]+))", RegexOptions.CultureInvariant)] private static partial Regex Map();
    [GeneratedRegex(@"\b(CC|SDH)\b|closed.?caption|hearing", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)] private static partial Regex Describes();

    /// <summary>Whether an answer of this service can be such a list, by its address.</summary>
    public static bool Perhaps(string app, string url) => Uri.TryCreate(url, UriKind.Absolute, out var at) && (at.Scheme == "https" || at.Scheme == "http" && at.IsLoopback) && app switch
    {
        "hulu" => at.AbsolutePath.EndsWith("/playlist", StringComparison.Ordinal),
        "prime" => at.AbsolutePath.Contains("GetVodPlaybackResources", StringComparison.OrdinalIgnoreCase) || at.Query.Contains("GetVodPlaybackResources", StringComparison.OrdinalIgnoreCase),
        "max" => at.AbsolutePath.EndsWith(".mpd", StringComparison.OrdinalIgnoreCase),
        "disney" or "appletv" => at.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    /// <summary>The subtitles in such an answer. Empty when it is something else.</summary>
    public static IReadOnlyList<SubtitleSource> Read(string app, string url, byte[] body)
    {
        try
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var at)) return [];
            return app switch { "hulu" => Hulu(at, body), "prime" => Prime(at, body), "max" => Dash(at, body), "disney" or "appletv" => Master(at, Encoding.UTF8.GetString(body)), _ => [] };
        }
        catch (Exception e) when (e is JsonException or XmlException or InvalidOperationException or FormatException or OverflowException) { return []; }
    }

    /// <summary>The ones to read: in the first of these languages that is there, and rather with the sounds.</summary>
    public static SubtitleSource? Choose(IEnumerable<SubtitleSource> all, params IEnumerable<string> languages)
    {
        var has = all.Where(s => s.Files.Count > 0).ToList();
        static string Short(string l) => l.Split('-', '_')[0].ToLowerInvariant();
        foreach (var l in languages.Where(l => l.Length > 0))
            if (has.Where(s => Short(s.Language) == Short(l)).OrderByDescending(s => s.Described).FirstOrDefault() is { } fits) return fits;
        return has.FirstOrDefault();
    }

    private static string? Whole(Uri at, string? to) => to is { Length: > 0 } && Uri.TryCreate(at, to, out var u) && (u.Scheme == "https" || u.Scheme == "http" && u.IsLoopback) ? u.AbsoluteUri : null;

    private static List<SubtitleSource> Hulu(Uri at, byte[] body)
    {
        using var all = JsonDocument.Parse(body);
        return all.RootElement.ValueKind == JsonValueKind.Object && all.RootElement.TryGetProperty("transcripts_urls", out var t) && t.ValueKind == JsonValueKind.Object && t.TryGetProperty("webvtt", out var v) && v.ValueKind == JsonValueKind.Object
            ? [.. v.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String && !p.Name.Contains("forced", StringComparison.OrdinalIgnoreCase)).Take(MostTracks)
                .Select(p => (p.Name, Url: Whole(at, p.Value.GetString()))).Where(p => p.Url is not null).Select(p => new SubtitleSource(p.Name, true, [p.Url!]))] : [];
    }

    private static List<SubtitleSource> Prime(Uri at, byte[] body)
    {
        using var all = JsonDocument.Parse(body);
        if (all.RootElement.ValueKind != JsonValueKind.Object || !all.RootElement.TryGetProperty("timedTextUrls", out var t) || t.ValueKind != JsonValueKind.Object || !t.TryGetProperty("result", out var r)
            || r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("subtitleUrls", out var urls) || urls.ValueKind != JsonValueKind.Array) return [];
        static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        return [.. urls.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).Take(MostTracks).Select(e => (E: e, Url: Whole(at, Text(e, "url")))).Where(x => x.Url is not null)
            .Select(x => new SubtitleSource(Text(x.E, "languageCode"), Describes().IsMatch($"{Text(x.E, "type")} {Text(x.E, "subtype")} {Text(x.E, "displayName")}"), [x.Url!]))];
    }

    // ---- HLS ----

    private static List<SubtitleSource> Master(Uri at, string text)
    {
        List<SubtitleSource> all = [];
        foreach (var row in text.Split('\n').Where(r => r.StartsWith("#EXT-X-MEDIA:", StringComparison.Ordinal)))
        {
            var has = Attributes().Matches(row[13..]).DistinctBy(m => m.Groups[1].Value).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.Trim().Trim('"'));
            string Of(string name) => has.GetValueOrDefault(name, "");
            if (Of("TYPE") != "SUBTITLES" || Of("FORCED") == "YES" || Whole(at, Of("URI")) is not { } url || all.Count >= MostTracks) continue;
            all.Add(new(Of("LANGUAGE"), Of("CHARACTERISTICS").Contains("describes", StringComparison.Ordinal) || Describes().IsMatch(Of("NAME")), [url], true));
        }
        return all;
    }

    /// <summary>The files of a list that has nothing but subtitles, and how long it goes on in all.</summary>
    public static (IReadOnlyList<string> Files, TimeSpan Length) Pieces(string url, string text)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var at) || !text.TrimStart('\uFEFF').StartsWith("#EXTM3U", StringComparison.Ordinal)) return ([], default);
        List<string> files = [];
        var length = 0.0;
        foreach (var row in text.Split('\n').Select(r => r.Trim()))
            if (row.StartsWith("#EXTINF:", StringComparison.Ordinal)) length += double.TryParse(row[8..].Split(',')[0], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var s) ? s : 0;
            // One file can be named for several stretches of it.
            else if (row.Length > 0 && row[0] != '#' && Whole(at, row) is { } file && !files.Contains(file)) files.Add(file);
        return (files, TimeSpan.FromSeconds(Math.Min(length, 360000)));
    }

    // ---- DASH ----

    private static List<SubtitleSource> Dash(Uri at, byte[] body)
    {
        using var reader = XmlReader.Create(new MemoryStream(body), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8_000_000 });
        var root = XElement.Load(reader);
        static string Of(XElement e, string name) => e.Attribute(name)?.Value ?? "";
        static IEnumerable<XElement> In(XElement e, string name) => e.Elements().Where(c => c.Name.LocalName == name);
        static Uri Base(Uri from, XElement e) => In(e, "BaseURL").FirstOrDefault()?.Value.Trim() is { Length: > 0 } to && Uri.TryCreate(from, to, out var u) ? u : from;
        var tracks = new Dictionary<(string, bool), List<string>>();
        var top = Base(at, root);
        foreach (var period in In(root, "Period"))
        {
            var had = new HashSet<(string, bool)>();
            foreach (var set in In(period, "AdaptationSet"))
            {
                if (In(set, "Representation").FirstOrDefault() is not { } one) continue;
                var kind = $"{Of(set, "contentType")} {Of(set, "mimeType")} {Of(one, "mimeType")} {Of(set, "codecs")} {Of(one, "codecs")}";
                if (!kind.Contains("text", StringComparison.Ordinal) && !kind.Contains("ttml", StringComparison.Ordinal) && !kind.Contains("stpp", StringComparison.Ordinal)) continue;
                var says = string.Join(' ', set.Elements().Where(e => e.Name.LocalName is "Role" or "Accessibility" or "Label").Select(e => $"{Of(e, "value")} {e.Value}"));
                if (says.Contains("forced", StringComparison.OrdinalIgnoreCase)) continue;
                var key = (Of(set, "lang"), says.Contains("caption", StringComparison.OrdinalIgnoreCase) || Describes().IsMatch(says));
                if (!had.Add(key)) continue; // Another form of the same.
                if (!tracks.TryGetValue(key, out var files)) { if (tracks.Count >= MostTracks) continue; tracks[key] = files = []; }
                var from = Base(Base(Base(top, period), set), one);
                foreach (var f in Files(from, one, In(one, "SegmentTemplate").Concat(In(set, "SegmentTemplate")).ToList(), Length(period, root)))
                    if (files.Count <= MostFiles && Whole(from, f) is { } file && !files.Contains(file)) files.Add(file);
            }
        }
        return [.. tracks.Where(t => t.Value.Count > 0).Select(t => new SubtitleSource(t.Key.Item1, t.Key.Item2, t.Value))];

        static double Length(XElement period, XElement root) => (Of(period, "duration") is { Length: > 0 } d ? d : Of(root, "mediaPresentationDuration")) is { Length: > 0 } t ? XmlConvert.ToTimeSpan(t).TotalSeconds : 0;

        static IEnumerable<string> Files(Uri from, XElement one, List<XElement> templates, double length)
        {
            string Said(string name) => templates.Select(t => Of(t, name)).FirstOrDefault(v => v.Length > 0) ?? "";
            if (Said("media") is not { Length: > 0 } media) { if (In(one, "BaseURL").Any()) yield return from.AbsoluteUri; yield break; }
            var number = long.TryParse(Said("startNumber"), out var n) ? n : 1;
            var scale = double.TryParse(Said("timescale"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var s) && s > 0 ? s : 1;
            string File(long number, long time) => Places().Replace(media, m =>
            {
                var is1 = m.Groups[1].Value switch { "RepresentationID" => Of(one, "id"), "Bandwidth" => Of(one, "bandwidth"), "Time" => time.ToString(CultureInfo.InvariantCulture), _ => number.ToString(CultureInfo.InvariantCulture) };
                return m.Groups[2].Success ? is1.PadLeft(Math.Min(int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), 20), '0') : is1;
            });
            var made = 0;
            if (templates.SelectMany(t => In(t, "SegmentTimeline")).FirstOrDefault() is { } line)
            {
                var time = 0L;
                foreach (var part in In(line, "S"))
                {
                    if (long.TryParse(Of(part, "t"), out var t)) time = t;
                    var lasts = long.TryParse(Of(part, "d"), out var d) ? d : 0;
                    var again = long.TryParse(Of(part, "r"), out var r) ? r : 0;
                    if (again < 0) again = lasts > 0 ? (long)Math.Ceiling(length * scale / lasts) - 1 : 0;
                    for (var i = 0L; i <= again; i++) { if (++made > MostFiles + 1) yield break; yield return File(number++, time); time += lasts; }
                }
            }
            else if (double.TryParse(Said("duration"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var each) && each > 0 && length > 0)
                for (var i = 0; i < Math.Ceiling(length * scale / each); i++) { if (++made > MostFiles + 1) yield break; yield return File(number++, (long)(i * each)); }
        }
    }

    // ---- The files ----

    /// <summary>All lines of the files of one track, by the clock of the film.</summary>
    public static List<SubtitleLine> Join(IReadOnlyList<byte[]> files)
    {
        List<SubtitleLine> all = [];
        TimeSpan? first = null;
        foreach (var body in files)
        {
            var text = Encoding.UTF8.GetString(body);
            if (!text.TrimStart('\uFEFF', ' ', '\r', '\n').StartsWith("WEBVTT", StringComparison.Ordinal)) { all.AddRange(PassingSubtitles.Read(body)); continue; }
            // Where the stream begins to count says nothing about the film, but how much further a later file counts does.
            var moved = Map().Match(text) is { Success: true } m && SubtitleLines.Time(m.Groups[2].Value) is { } local && long.TryParse(m.Groups[1].Value, out var ticks) ? TimeSpan.FromSeconds(ticks / 90000.0) - local : (TimeSpan?)null;
            first ??= moved;
            all.AddRange(SubtitleLines.Read(text).Select(l => moved is { } by ? l with { At = l.At + by - first!.Value } : l));
        }
        // A line that goes on into the next file is in both.
        return [.. all.Where(l => l.At >= TimeSpan.Zero).DistinctBy(l => ((long)(l.At.TotalSeconds * 10), l.Text)).OrderBy(l => l.At)];
    }

    /// <summary>Whether they can be those of a film of this length, and not of a trailer or a part of it.</summary>
    public static bool Fits(IReadOnlyList<SubtitleLine> lines, TimeSpan film) => lines.Count >= 3 && (film <= TimeSpan.Zero || lines[^1].At <= film + TimeSpan.FromMinutes(1) && lines[^1].At >= film * 0.6);
}
