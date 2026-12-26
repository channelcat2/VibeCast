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

    [Theory, InlineData(true, true, "false"), InlineData(true, false, "false"), InlineData(false, true, "true")]
    public async Task EdgeAnswersTrulyWhereItDecodesDolby(bool decodes, bool surround, string any)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(decodes, surround, end.Token);
        Assert.Equal(any, await page.Evaluate(Can("audio/webm; codecs=\"opus\"; channels=99")));
        Assert.Equal("true", await page.Evaluate(Can("audio/webm; codecs=\"opus\"; channels=2")));
        Assert.Equal("true", await page.Evaluate(Can("audio/mp4; codecs=\"mp4a.40.2\"")));
        Assert.Equal(decodes && surround ? "true" : "false", await page.Evaluate(Can("audio/mp4; codecs=\"ec-3\"; channels=6")));
    }

    /// <summary>YouTube asks about 99 channels once, when its page loads, and about Dolby for each film. So a receiver that is switched on later still gets 5.1.</summary>
    [Fact]
    public async Task ALaterReceiverStillGetsSurround()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(true, false, end.Token);
        Assert.Equal("false", await page.Evaluate(Can("audio/webm; codecs=\"opus\"; channels=99")));
        await page.Evaluate("window.__vibecastSurround = true");
        Assert.Equal("true", await page.Evaluate(Can("audio/mp4; codecs=\"ec-3\"; channels=6")));
        await page.Evaluate("document.dispatchEvent(new Event('yt-navigate-start'))");
        Assert.Equal("true", await page.Evaluate("said.some(m => m.vibecast === 'surround' && m.look)"));
    }

    /// <summary>Each film is told about once, with its sound and why it is not 5.1.</summary>
    [Theory]
    [InlineData(true, true, "ec-3 (328)", "opus 2,mp4a 6,ec-3 6", "")]
    [InlineData(true, true, "opus (251)", "opus 2", "none")]
    [InlineData(true, true, "opus (251)", "opus 2,ec-3 6", "youtube")]
    [InlineData(true, false, "opus (251)", "opus 2,ec-3 6", "output")]
    [InlineData(true, true, "opus (251)", "opus 2,mp4a 6", "format")]
    [InlineData(false, true, "opus (251)", "opus 2,ec-3 6", "decoder")]
    [InlineData(true, true, "opus (251)", "", "unknown")]
    public async Task EachFilmSaysWhichSoundItHas(bool decodes, bool surround, string plays, string offers, string why)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(decodes, surround, end.Token);
        await page.Evaluate("history.replaceState(null, '', '/watch?v=sample00001'); { document.querySelector('#movie_player')?.remove(); const p = document.createElement('div'), v = document.createElement('video'); p.id = 'movie_player';"
            + $"p.getStatsForNerds = () => ({{ codecs: 'av01.0.08M.08 (399) / {plays}' }});"
            + $"p.getPlayerResponse = () => ({{ videoDetails: {{ videoId: 'sample00001' }}, streamingData: {{ adaptiveFormats: '{offers}'.split(',').filter(Boolean).map(f => ({{ mimeType: `audio/mp4; codecs=\"${{f.split(' ')[0]}}\"`, audioChannels: +f.split(' ')[1] }})) }} }});"
            + "p.append(v); document.body.append(p); Object.defineProperty(v, 'paused', { value: false }); Object.defineProperty(v, 'currentTime', { value: 5 }); p.classList.add('ad-showing'); v.dispatchEvent(new Event('timeupdate')); window.early = said.filter(m => m.heard).length;"
            + "p.classList.remove('ad-showing'); for (let i = 0; i < 3; i++) v.dispatchEvent(new Event('timeupdate')); }");
        Assert.Equal("[0,1]", await page.Evaluate("[early, said.filter(m => m.heard).length]"));
        Assert.Equal($"\"{why}|{(why == "" ? "true" : "false")}\"", await page.Evaluate("(m => m.why + '|' + m.six)(said.find(m => m.heard))"));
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

    /// <summary>A film that fails, or whose sound is never decoded while its picture goes on, starts again in stereo where it was.</summary>
    [Theory]
    [InlineData("Object.defineProperty(v, 'error', { value: { code: 3 } }); v.dispatchEvent(new Event('error'));")]
    [InlineData("Object.defineProperty(v, 'webkitAudioDecodedByteCount', { value: 0 }); for (let i = 0; i < 8; i++) { at += .5; v.dispatchEvent(new Event('timeupdate')); }")]
    public async Task WhatCannotBeDecodedGoesOnInStereo(string goes)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(true, true, end.Token);
        await Watch(page, goes);
        await page.Wait("location.search.includes('t=') && document.body");
        Assert.Equal("true", await page.Evaluate("/[?&]t=(40|43|44)s/.test(location.search)"));
        Assert.Equal("true", await page.Evaluate(Can("audio/webm; codecs=\"opus\"; channels=99"))); // So YouTube takes stereo now.
    }

    [Fact]
    public async Task SoundThatIsDecodedStays()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(true, true, end.Token);
        await Watch(page, "let n = 0; Object.defineProperty(v, 'webkitAudioDecodedByteCount', { get: () => n += 100 }); for (let i = 0; i < 20; i++) { at += .5; v.dispatchEvent(new Event('timeupdate')); } window.through = true;");
        await page.Wait("window.through");
        Assert.Equal("false", await page.Evaluate("location.search.includes('t=') || !!sessionStorage.getItem('vibecast-surround-failed')"));
    }

    /// <summary>A film in 5.1 that is 40 seconds in, and then what happens to it.</summary>
    private static async Task Watch(SamplePage page, string goes)
    {
        await page.Evaluate($"history.replaceState(null, '', '/watch?v=sample00001'); begin({Dolby})");
        await page.Wait("said.some(m => m.vibecast === 'surround' && m.on)");
        await page.Evaluate("{ document.querySelector('#movie_player')?.remove(); const p = document.createElement('div'), v = document.createElement('video'); let at = 40; p.id = 'movie_player'; p.getStatsForNerds = () => ({ codecs: 'av01 (398) / ec-3 (328)' }); p.append(v); document.body.append(p);"
            + $"Object.defineProperty(v, 'currentTime', {{ get: () => at }}); {goes} }}");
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
