using System.Text;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class PassingSubtitlesTests
{
    private static readonly string[] Said = ["Where did you put the lantern?", "Under the old bridge, as always.", "Nobody goes there at night.", "Then nobody will find it.", "Listen, the river is rising."];
    private static SubtitleLine Seen(double at, string text) => new(TimeSpan.FromSeconds(at), text);

    [Fact]
    public void AFileCountsOnceItsLinesWereSeen()
    {
        var all = new PassingSubtitles();
        var ttml = "<?xml version=\"1.0\"?><tt xmlns=\"http://www.w3.org/ns/ttml\" xmlns:ttp=\"http://www.w3.org/ns/ttml#parameter\" ttp:tickRate=\"10000000\"><body><div>"
            + string.Concat(Said.Select((s, i) => $"<p begin=\"{(10 + i * 60) * 10000000L}t\" end=\"{(13 + i * 60) * 10000000L}t\"><span>{s.Replace(", ", ",<br/>")}</span></p>")) + "</div></body></tt>";
        Assert.Equal(5, all.Add("https://ipv4-c001.oca.nflxvideo.net/?o=1&v=3", Encoding.UTF8.GetBytes(ttml)));
        Assert.Equal(0, all.Add("https://ipv4-c001.oca.nflxvideo.net/?o=1&v=3", Encoding.UTF8.GetBytes(ttml)));
        Assert.Null(all.Fit([Seen(15, Said[0]), Seen(75, Said[1])]));
        // An ad of five seconds came before.
        var fit = all.Fit([Seen(15.2, Said[0]), Seen(75.1, "Under the old bridge,\nas always."), Seen(135.4, Said[2])]);
        Assert.Equal(Said, fit!.Select(l => l.Text));
        Assert.InRange(fit![4].At.TotalSeconds, 254.5, 256);
        // Another film.
        Assert.Null(all.Fit([Seen(15, "Good morning, captain."), Seen(75, "There is no wind today."), Seen(90, "Row, then.")]));
    }

    [Fact]
    public void PiecesOfOneTrackBelongTogether()
    {
        var all = new PassingSubtitles();
        for (var i = 0; i < Said.Length; i++)
        {
            all.Add($"https://cdn.example/subs/en/seg_{i}.vtt?t={i}", Encoding.UTF8.GetBytes($"WEBVTT\nX-TIMESTAMP-MAP=MPEGTS:900000,LOCAL:00:00:00.000\n\n00:0{i}:01.000 --> 00:0{i}:03.000\n{Said[i]}\n"));
            all.Add($"https://cdn.example/subs/de/seg_{i}.vtt", Encoding.UTF8.GetBytes($"WEBVTT\n\n00:0{i}:01.000 --> 00:0{i}:03.000\nZeile Nummer {i} auf Deutsch\n"));
        }
        var fit = all.Fit([Seen(1.2, Said[0]), Seen(61.2, Said[1]), Seen(121.3, Said[2])]);
        Assert.Equal(Said, fit!.Select(l => l.Text));
        Assert.InRange(fit![3].At.TotalSeconds, 180.5, 182);
    }

    [Fact]
    public void TimesOfTtmlAndPiecesOfMp4()
    {
        static List<SubtitleLine> Read(string s) => PassingSubtitles.Read([.. Enumerable.Range(0, 40).Select(i => (byte)i), .. Encoding.UTF8.GetBytes(s), 0, 1, 2]);
        var two = Read("<tt:tt xmlns:tt=\"http://www.w3.org/ns/ttml\" xmlns:p=\"http://www.w3.org/ns/ttml#parameter\" p:frameRate=\"25\"><tt:body begin=\"10s\"><tt:div><tt:p begin=\"00:01:02:05\">One</tt:p><tt:p><tt:span begin=\"1500ms\">Two</tt:span></tt:p></tt:div></tt:body></tt:tt>");
        Assert.Equal([72.2, 11.5], two.Select(l => Math.Round(l.At.TotalSeconds, 3)));
        Assert.Empty(Read("<tt >broken<p begin=\"1s\">"));
        Assert.Empty(PassingSubtitles.Read([]));
    }

    [Theory]
    [InlineData("https://a.nflxvideo.net/?o=1", "application/octet-stream", 90_000, true)]
    [InlineData("https://a.nflxvideo.net/range/0-99999?o=1", "application/octet-stream", 90_000, false)]
    [InlineData("https://cdn.example/a/seg_1.vtt", null, -1, true)]
    [InlineData("https://cdn.example/a/seg_1.mp4", "video/mp4", 900_000, false)]
    [InlineData("https://cdn.example/captions/app.js", "application/javascript", 9000, false)]
    [InlineData("https://cdn.example/a/all.vtt", "text/vtt", 9_000_000, false)]
    public void OnlyWhatMayBeOneIsLookedAt(string url, string? kind, long size, bool perhaps) => Assert.Equal(perhaps, PassingSubtitles.Perhaps(url, kind, size));
}
