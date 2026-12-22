namespace VibeCast.Core;

public enum HdrKind { Sdr, Hdr10, Hlg, DolbyVision, DolbyVisionOnly }

/// <summary>The exact file version that will be played, and what it contains.</summary>
public sealed class MediaChoice
{
    public required PlexMedia Media { get; init; }
    public required PlexPart Part { get; init; }

    /// <summary>Highest resolution wins, then highest bitrate: files are always played untouched.</summary>
    public static MediaChoice? Best(PlexItem item) => item.Media?
        .Where(m => m.Part is { Count: > 0 } p && p[0].Key.Length > 0)
        .OrderByDescending(m => m.Width).ThenByDescending(m => m.Bitrate)
        .Select(m => new MediaChoice { Media = m, Part = m.Part![0] })
        .FirstOrDefault();

    public PlexStream? Video => Part.Stream?.FirstOrDefault(s => s.StreamType == 1);
    public IReadOnlyList<PlexStream> Audio => Embedded(2);
    public IReadOnlyList<PlexStream> EmbeddedSubtitles => Embedded(3);
    public IReadOnlyList<PlexStream> ExternalSubtitles =>
        Part.Stream?.Where(s => s.StreamType == 3 && s.IsExternal).ToList() ?? [];

    public IReadOnlyList<PlexStream> Subtitles => [.. EmbeddedSubtitles, .. ExternalSubtitles];
    /// <summary>
    /// The subtitles by their number in VLC: those in the film, then the files beside it. VLC puts the files in the order of their priority, and does
    /// not keep the order of equal ones. So each has one of its own, and the chosen file comes first.
    /// </summary>
    public IReadOnlyList<PlexStream> SubtitlesInVlc() => [.. EmbeddedSubtitles, .. ExternalSubtitles.OrderByDescending(s => s.Selected)];
    public PlexStream? CurrentAudio => Audio.FirstOrDefault(s => s.Selected) ?? Audio.FirstOrDefault();
    /// <summary>Null when subtitles are off.</summary>
    public PlexStream? CurrentSubtitle => Subtitles.FirstOrDefault(s => s.Selected);

    private List<PlexStream> Embedded(int type) =>
        Part.Stream?.Where(s => s.StreamType == type && !s.IsExternal).OrderBy(s => s.Index ?? int.MaxValue).ToList() ?? [];

    public HdrKind Hdr
    {
        get
        {
            var v = Video;
            if (v is null) return HdrKind.Sdr;
            // Profile 5 carries no HDR10 fallback picture, so a plain HDR10 player shows wrong colours.
            if (v.DoviPresent) return v.DoviProfile == 5 ? HdrKind.DolbyVisionOnly : HdrKind.DolbyVision;
            return v.ColorTrc switch
            {
                "smpte2084" => HdrKind.Hdr10,
                "arib-std-b67" => HdrKind.Hlg,
                _ => HdrKind.Sdr,
            };
        }
    }

    /// <summary>
    /// The subtitle that "on" means when none was chosen: in the person's language, and with every line rather than only the foreign ones.
    /// Returns its place in the list, or -1 for an empty list.
    /// </summary>
    public static int PreferredSubtitle(IReadOnlyList<string> labels, string language)
    {
        var best = -1;
        var most = -1;
        for (var i = 0; i < labels.Count; i++)
        {
            var label = labels[i];
            bool Has(string t) => label.Contains(t, StringComparison.OrdinalIgnoreCase);
            var score = (Has(language) ? 4 : 0) + (Has("forced") || Has("signs") ? 0 : 2) + (Has("commentary") ? 0 : 1);
            if (score > most) (best, most) = (i, score);
        }
        return best;
    }

    public static bool IsAtmos(PlexStream s) =>
        (s.Title?.Contains("atmos", StringComparison.OrdinalIgnoreCase) ?? false)
        || (s.DisplayTitle?.Contains("atmos", StringComparison.OrdinalIgnoreCase) ?? false)
        || (s.ExtendedDisplayTitle?.Contains("atmos", StringComparison.OrdinalIgnoreCase) ?? false);

    public IEnumerable<string> Badges()
    {
        switch (Media.VideoResolution?.ToLowerInvariant())
        {
            case "4k": yield return "4K"; break;
            case null or "": break;
            case var r: yield return char.IsDigit(r[^1]) ? r + "p" : r.ToUpperInvariant(); break;
        }
        switch (Hdr)
        {
            case HdrKind.Hdr10: yield return "HDR10"; break;
            case HdrKind.Hlg: yield return "HLG"; break;
            case HdrKind.DolbyVision or HdrKind.DolbyVisionOnly: yield return "Dolby Vision"; break;
        }
        if (Audio.Any(IsAtmos)) yield return "Dolby Atmos";
        else if (Media.AudioChannels > 2) yield return $"{Media.AudioChannels - 1}.1";
        else if (Media.AudioChannels > 0) yield return "Stereo";
    }
}
