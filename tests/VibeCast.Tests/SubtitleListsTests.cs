using System.Text;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class SubtitleListsTests
{
    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);
    private static SubtitleSource? Of(string app, string url, string body, params string[] languages) => SubtitleLists.Choose(SubtitleLists.Read(app, url, B(body)), languages);

    [Fact]
    public void EachServiceNamesItsSubtitles()
    {
        Assert.Equal(["https://a.example/en.vtt"], Of("hulu", "https://play.hulu.com/v6/playlist", """{"transcripts_urls":{"webvtt":{"es":"https://a.example/es.vtt","en":"https://a.example/en.vtt"}}}""", "nl-NL", "en")!.Files);
        var prime = Of("prime", "https://atv-ps.primevideo.com/x/GetVodPlaybackResources?a=1", """{"timedTextUrls":{"result":{"subtitleUrls":[{"languageCode":"en-us","displayName":"English","type":"subtitle","url":"https://a.example/1"},{"languageCode":"en-us","displayName":"English [CC]","type":"sdh","url":"https://a.example/2"}]}}}""", "en-GB");
        Assert.True(prime is { Described: true, Files: ["https://a.example/2"] });
        var apple = Of("appletv", "https://play.example/film/main.m3u8?a=1", "#EXTM3U\n#EXT-X-MEDIA:TYPE=SUBTITLES,NAME=\"English, forced\",LANGUAGE=\"en\",FORCED=YES,URI=\"f.m3u8\"\n#EXT-X-MEDIA:TYPE=SUBTITLES,NAME=\"English\",LANGUAGE=\"en\",CHARACTERISTICS=\"public.accessibility.describes-music-and-sound\",URI=\"../t/en.m3u8\"\r\n", "en");
        Assert.True(apple is { Listed: true, Described: true, Files: ["https://play.example/t/en.m3u8"] });
        // Something else at such an address, and an address that is no website.
        foreach (var body in new[] { "", "[]", "{}", "null", "{\"transcripts_urls\":[]}", "<MPD", "#EXTM3U\n" })
            foreach (var app in new[] { "hulu", "prime", "max", "disney", "netflix" }) Assert.Empty(SubtitleLists.Read(app, "https://a.example/x", B(body)));
        Assert.Empty(SubtitleLists.Read("hulu", "https://play.hulu.com/v6/playlist", B("""{"transcripts_urls":{"webvtt":{"en":"file:///c:/x.vtt","de":"http://a.example/x.vtt"}}}""")));
        Assert.Null(SubtitleLists.Choose([], "en"));
    }

    [Fact]
    public void AListOfDashNamesEachFile()
    {
        static string Mpd(string periods) => $"""<MPD xmlns="urn:mpeg:dash:schema:mpd:2011" mediaPresentationDuration="PT20S"><BaseURL>https://cdn.example/a/</BaseURL>{periods}</MPD>""";
        const string text = """<Period><AdaptationSet mimeType="text/vtt" lang="en"><SegmentTemplate media="$RepresentationID$_$Number%03d$_$Time$.vtt" timescale="10" startNumber="5"><SegmentTimeline><S d="100" r="-1"/></SegmentTimeline></SegmentTemplate><Representation id="t"/></AdaptationSet></Period>""";
        Assert.Equal(["https://cdn.example/a/t_005_0.vtt", "https://cdn.example/a/t_006_100.vtt"], Of("max", "https://m.example/x.mpd", Mpd(text), "en")!.Files);
        // One file for all periods is there once, and one for each has all of them.
        const string one = """<Period><AdaptationSet contentType="text" lang="en"><Representation id="t"><BaseURL>N.vtt</BaseURL></Representation></AdaptationSet></Period>""";
        Assert.Equal(["https://cdn.example/a/1.vtt", "https://cdn.example/a/2.vtt"], Of("max", "https://m.example/x.mpd", Mpd(one.Replace("N", "1") + one.Replace("N", "1") + one.Replace("N", "2")), "en")!.Files);
        // Never without end.
        Assert.InRange(Of("max", "https://m.example/x.mpd", Mpd(text.Replace("d=\"100\" r=\"-1\"", "d=\"1\" r=\"999999999\"")), "en")!.Files.Count, SubtitleLists.MostFiles + 1, SubtitleLists.MostFiles + 2);
    }

    [Fact]
    public void TheFilesOfOneTrackGoByOneClock()
    {
        static byte[] Part(long ticks, string at, string words) => B($"WEBVTT\nX-TIMESTAMP-MAP=MPEGTS:{ticks},LOCAL:00:00:00.000\n\n{at}.000 --> 00:59:59.000\n{words}\n");
        // Each counts from its own beginning, or all from that of the film.
        Assert.Equal([(5, "One"), (65, "Two")], SubtitleLists.Join([Part(900000, "00:00:05", "One"), Part(900000 + 60 * 90000, "00:00:05", "Two")]).Select(l => ((int)l.At.TotalSeconds, l.Text)));
        var same = SubtitleLists.Join([Part(900000, "00:00:05", "One"), Part(900000, "00:00:05", "One"), Part(900000, "00:01:05", "Two")]);
        Assert.Equal([(5, "One"), (65, "Two")], same.Select(l => ((int)l.At.TotalSeconds, l.Text)));
        var (files, length) = SubtitleLists.Pieces("https://a.example/t/en.m3u8", "#EXTM3U\n#EXTINF:6.5,\na.vtt\n#EXTINF:6.5,\na.vtt\r\n#EXTINF:7,\nb.vtt\n");
        Assert.Equal(["https://a.example/t/a.vtt", "https://a.example/t/b.vtt"], files);
        Assert.Equal(20, length.TotalSeconds);
    }

    [Fact]
    public void ATrailerIsNotTheFilm()
    {
        List<SubtitleLine> lines = [.. new[] { 5, 60, 5000 }.Select(s => new SubtitleLine(TimeSpan.FromSeconds(s), "Words"))];
        Assert.True(SubtitleLists.Fits(lines, TimeSpan.FromSeconds(5400)));
        Assert.False(SubtitleLists.Fits(lines[..2], TimeSpan.FromSeconds(5400)));
        Assert.False(SubtitleLists.Fits(lines, TimeSpan.FromSeconds(9000)));
        Assert.False(SubtitleLists.Fits(lines, TimeSpan.FromSeconds(3000)));
    }
}
