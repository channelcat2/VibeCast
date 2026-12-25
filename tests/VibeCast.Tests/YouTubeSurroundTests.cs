using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>YouTube's player chooses 5.1 by what Edge says it can play, and its sound waits until Windows is set to surround. Edge's Dolby decoder is pretended, for not every PC has it.</summary>
public class YouTubeSurroundTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    /// <summary>Edge as it is on a PC with the decoder, or without. "Dolby" sound goes into a buffer that takes MP4 and only notes what it is given.</summary>
    private static string Edge(bool decodes, bool surround) => $$"""
        window.__vibecastSurround = {{(surround ? "true" : "false")}};
        window.said = []; window.fed = []; window.chrome = window.chrome || {}; window.chrome.webview = { postMessage: m => said.push(m), addEventListener() {} };
        { const ask = MediaSource.isTypeSupported, add = MediaSource.prototype.addSourceBuffer;
          MediaSource.isTypeSupported = t => /ec-3|ac-3/.test(t) ? {{(decodes ? "true" : "false")}} : ask.call(MediaSource, t);
          MediaSource.prototype.addSourceBuffer = function (t) { return add.call(this, t.replace('ec-3', 'mp4a.40.2')); };
          SourceBuffer.prototype.appendBuffer = function (d) { fed.push([...new Uint8Array(d.buffer || d)]); this.dispatchEvent(new Event('updateend')); }; }
        window.begin = type => { const m = window.media = new MediaSource(), v = document.createElement('video'); document.body.append(v); v.src = URL.createObjectURL(m);
          m.onsourceopen = () => { window.buffer = m.addSourceBuffer(type); buffer.addEventListener('updateend', () => window.ended = (window.ended || 0) + 1); buffer.appendBuffer(new Uint8Array([1, 2, 3])); }; };
        """;
    private const string Dolby = "'audio/mp4; codecs=\"ec-3\"'";
    private static string Can(string type) => $"MediaSource.isTypeSupported('{type}')";

    private async Task<SamplePage> Open(bool decodes, bool surround, CancellationToken end)
    {
        var page = await edge.Open("youtube", end);
        await page.AddScript(Edge(decodes, surround));
        await page.AddScript(AppScripts.Of("youtube", AppScreenTests.Read));
        await page.Go("https://www.youtube.com/");
        await page.Wait("document.body");
        return page;
    }

    [Theory, InlineData(true, true, "false"), InlineData(true, false, "true"), InlineData(false, true, "true")]
    public async Task EdgeAnswersTrulyOnlyWhereItHelps(bool decodes, bool surround, string any)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(decodes, surround, end.Token);
        Assert.Equal(any, await page.Evaluate(Can("audio/webm; codecs=\"opus\"; channels=99")));
        Assert.Equal("true", await page.Evaluate(Can("audio/webm; codecs=\"opus\"; channels=2")));
        Assert.Equal("true", await page.Evaluate(Can("audio/mp4; codecs=\"mp4a.40.2\"")));
        Assert.Equal(decodes ? "true" : "false", await page.Evaluate(Can("audio/mp4; codecs=\"ec-3\"; channels=6")));
    }

    [Fact]
    public async Task TheSoundWaitsForTheSpeakers()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(true, true, end.Token);
        await page.Evaluate($"begin({Dolby})");
        await page.Wait("said.some(m => m.vibecast === 'surround' && m.on)");
        Assert.Equal("[0,true]", await page.Evaluate("[fed.length, buffer.updating]"));
        await page.Evaluate("__vibecastSpeakers(said.find(m => m.vibecast === 'surround').turn)");
        await page.Wait("fed.length === 1 && ended === 1");
        Assert.Equal("[[1,2,3]]", await page.Evaluate("fed"));
        Assert.Equal("false", await page.Evaluate("buffer.updating"));
        await page.Evaluate("buffer.appendBuffer(new Uint8Array([4]))"); // Only the first piece waits.
        Assert.Equal("[[1,2,3],[4]]", await page.Evaluate("fed"));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task WithoutAnAnswerTheSoundPlaysAnyway()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(true, true, end.Token);
        await page.Evaluate($"begin({Dolby})");
        await page.Wait("window.fed.length === 1");
    }

    [Fact]
    public async Task StereoWaitsForNothing()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(true, true, end.Token);
        await page.Evaluate("begin('audio/webm; codecs=\"opus\"')");
        await page.Wait("fed.length === 1");
        Assert.Equal("false", await page.Evaluate("said.some(m => m.vibecast === 'surround')"));
    }
}
