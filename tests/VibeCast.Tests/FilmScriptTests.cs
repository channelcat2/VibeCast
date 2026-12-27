using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class FilmScriptTests
{
    private const long Hour = 3_600_000;
    private static PlexStream Sub(string label, string codec = "srt", int index = 1) => new() { Id = label, Codec = codec, Index = index, DisplayTitle = label };

    [Fact]
    public void TheLogSaysWhyThereAreNoLines()
    {
        Assert.Equal("it has no subtitles", FilmScript.Why([]));
        Assert.Equal("none of 2 subtitles is text (pgs)", FilmScript.Why([Sub("English", "pgs"), Sub("French", "pgs", 2)]));
        Assert.StartsWith("1 of 2", FilmScript.Why([Sub("English", "pgs"), Sub("French", "srt", 2)]));
    }

    private static async Task<(int Lines, string Asked)> Read(PlexStream? chosen, long duration, params (PlexStream Stream, int Lines)[] all)
    {
        var asked = new List<string>();
        var (_, lines) = await FilmScript.Best([.. all.Select(a => a.Stream)], chosen, duration, "English", s =>
        {
            asked.Add(s.Label);
            return Task.FromResult((true, Enumerable.Range(0, all.First(a => a.Stream == s).Lines).Select(i => new SubtitleLine(TimeSpan.FromSeconds(i), "x")).ToList()));
        });
        return (lines.Count, string.Join(", ", asked));
    }

    [Fact]
    public async Task OnlyTheForeignPartsMakeWayForAllLines()
    {
        var some = Sub("English");
        Assert.Equal((900, "English, English Full"), await Read(some, Hour, (some, 40), (Sub("English Full"), 900), (Sub("French"), 1000)));
    }

    [Fact]
    public async Task ThoseThatDescribeSoundsComeFirst()
    {
        var on = Sub("English (SRT)");
        Assert.Equal((900, "English (SDH SRT)"), await Read(on, Hour, (on, 800), (Sub("French (SDH SRT)"), 1000), (Sub("English (SDH SRT)"), 900)));
        Assert.Equal((900, "English (SDH SRT)"), await Read(null, Hour, (on, 800), (Sub("English (SDH SRT)"), 900)));
        Assert.Equal((800, "English (SRT)"), await Read(on, Hour, (on, 800), (Sub("French (SDH SRT)"), 1000))); // Never in another language.
        Assert.Equal((800, "English (SDH SRT), English (SRT)"), await Read(on, Hour, (on, 800), (Sub("English (SDH SRT)"), 0)));
    }

    [Fact]
    public async Task AFewLinesAreBetterThanAnotherLanguage()
    {
        Assert.Equal((40, "English"), await Read(null, Hour, (Sub("French"), 1000), (Sub("English"), 40)));
        Assert.Equal((1000, "English, French"), await Read(null, Hour, (Sub("French"), 1000), (Sub("English"), 0)));
    }

    [Fact]
    public async Task PicturesComeAfterText()
    {
        var (pictures, foreign, text) = (Sub("English (PGS)", "pgs"), new PlexStream { Id = "f", Codec = "pgs", Index = 3, DisplayTitle = "English Forced", Forced = true }, Sub("English"));
        async Task<string> Asked(params PlexStream[] all)
        {
            var asked = new List<string>();
            await FilmScript.Best(all, null, Hour, "English", s => { asked.Add(s.Label); return Task.FromResult((true, Enumerable.Range(0, 900).Select(i => new SubtitleLine(TimeSpan.FromSeconds(i), "x")).ToList())); }, true);
            return string.Join(", ", asked);
        }
        Assert.Equal("English (PGS)", await Asked(foreign, Sub("French (PGS)", "pgs"), pictures));
        Assert.Equal("English", await Asked(foreign, pictures, text));
    }

    [Fact]
    public async Task PicturesAreNotRead() => Assert.Equal((0, ""), await Read(null, Hour, (Sub("English", "pgs"), 900)));
}
