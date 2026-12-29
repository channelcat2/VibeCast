using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What comes over a film of YouTube when it is over: what to watch next, in the middle of the screen, and Replay.</summary>
public class YouTubeEndTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>The film can end here, the site has loaded what it recommends, and what it is asked to open is noted.</summary>
    private const string Site = """
        window.opened = []; window.sent = [];
        window.say = () => JSON.parse(__vibecastWatch.describe());
        window.inside = s => [...document.querySelector('vibecast-watch').shadowRoot.querySelectorAll(s)];
        addEventListener('DOMContentLoaded', () => {
            const video = document.querySelector('video'), player = document.querySelector('#movie_player');
            let over = false;
            video.style.height = '100vh'; // It fills the window at once, so nobody waits for that.
            Object.assign(player, { getPlayerState: () => over ? 0 : sample.paused ? 2 : 1, getDuration: () => 600 });
            Object.defineProperty(video, 'ended', { get: () => over });
            window.finish = () => { over = true; sample.paused = true; sample.now = 600; video.dispatchEvent(new Event('ended', { bubbles: true })); return 0; };
            const play = player.playVideo;
            player.playVideo = () => { over = false; play(); video.dispatchEvent(new Event('play', { bubbles: true })); };
            const flexy = document.querySelector('ytd-app').appendChild(document.createElement('ytd-watch-flexy'));
            flexy.data = { currentVideoEndpoint: { watchEndpoint: { videoId: 'sample00001' } }, contents: { twoColumnWatchNextResults: { secondaryResults: { items: Array.from({ length: 8 }, (_, i) =>
                ({ compactVideoRenderer: { videoId: 'after00000' + i, title: { simpleText: 'After ' + i }, lengthText: { simpleText: '4:0' + i }, shortBylineText: { runs: [{ text: 'Sample' }] } } })) } } } };
            document.querySelector('ytd-app').fire = (what, { endpoint }) => opened.push(endpoint.commandMetadata.webCommandMetadata.url);
        });
        """;

    private async Task<SamplePage> Ended(string more, CancellationToken end)
    {
        var page = await Open("youtube-film", "youtube", "https://www.youtube.com/watch?v=sample00001", Site + more, end);
        await page.Wait("window.__vibecastWatch && say().active");
        await page.Evaluate("finish()");
        await page.Wait("say().mode === 'end' && say().end.count === 8");
        await page.Wait("inside('.card.on b')[0]?.textContent === 'After 0'");
        return page;
    }
    private static Task<string> Chosen(SamplePage page) => page.Evaluate("say().end?.title");
    /// <summary>OK counts only a moment after the end, because until then it was meant for the film.</summary>
    private static Task Settled(SamplePage page) => page.Evaluate("window.since ??= performance.now()").ContinueWith(_ => page.Wait("performance.now() - since > 700")).Unwrap();

    /// <summary>What comes next is on the phone. The recommendations only come when it never did.</summary>
    [Fact]
    public async Task TheQueueOfAPhoneGoesFirst()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("youtube-film", "youtube", "https://www.youtube.com/watch?v=sample00001", Site, end.Token);
        await page.Wait("window.__vibecastWatch && say().active");
        Assert.Contains("sample00001", await page.Evaluate("__vibecastTv.cast(true).url"));
        await page.Evaluate("window.from = performance.now(), window.shown = 0, setInterval(() => { if (!shown && say().mode === 'end') shown = performance.now() - from; }, 20), finish()");
        await page.Wait("shown");
        await page.Wait("shown >= 5900");
    }

    [Fact]
    public async Task ArrowsReachEveryCardAndReplayIsAbove()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Ended("", end.Token);
        await page.Press("ArrowLeft", 37);
        Assert.Equal("\"After 0\"", await Chosen(page));
        await page.Press("ArrowRight", 39);
        await page.Press("ArrowDown", 40);
        Assert.Equal("\"After 4\"", await Chosen(page));
        Assert.Equal("\"after000004\"", await page.Evaluate("__vibecastWatch.chosen().id")); // For the queue of a party.
        await page.Press("ArrowRight", 39);
        await page.Press("ArrowDown", 40);
        Assert.Equal("\"After 7\"", await Chosen(page)); // The last row is shorter.
        foreach (var _ in new int[3]) await page.Press("ArrowUp", 38);
        Assert.Equal("\"Replay\"", await Chosen(page));
        await Settled(page);
        await page.Press("Enter", 13);
        await page.Wait("say().mode !== 'end' && sample.now === 0 && !sample.paused");
        Assert.Equal("[]", await page.Evaluate("opened"));
        await page.Evaluate("finish()"); // The same again, with the first one chosen.
        await page.Wait("say().mode === 'end' && say().end.title === 'After 0' && !say().end.leaves");
        Assert.Equal("true", await page.Evaluate("say().end.count === 8 && !say().soon && inside('.count').length === 0"));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task ACardOpensItsFilmOnce()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Ended("", end.Token);
        await Settled(page);
        await page.Press("ArrowRight", 39);
        await page.Press("Enter", 13);
        await page.Press("Enter", 13);
        await page.Wait("opened.length");
        await page.Wait("inside('.grow').length === 0");
        Assert.Equal("[\"/watch?v=after000001\"]", await page.Evaluate("opened"));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task BackLeavesTheFilmAtOnce()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Ended("", end.Token);
        // True: nothing here kept Back for itself, so that the film is left.
        Assert.Equal("true", await page.Evaluate("dispatchEvent(new CustomEvent('vibecast', { cancelable: true, detail: 'back' })) || opened.length > 0 || !location.pathname.startsWith('/watch')"));
        Assert.Equal("true", await page.Evaluate("say().mode !== 'end'"));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task AutoplayCountsOnTheFirstCardUntilSomebodyChooses()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        const string auto = "addEventListener('DOMContentLoaded', () => document.querySelector('#movie_player').insertAdjacentHTML('beforeend', '<button class=\"ytp-autonav-toggle-button\" aria-checked=\"true\"></button>'));\n";
        await using var page = await Ended(auto, end.Token);
        await page.Wait("/^Plays in \\d+$/.test(say().end.soon) && inside('.card .count').length === 1");
        await page.Press("ArrowRight", 39);
        Assert.Equal("true", await page.Evaluate("!say().end.soon"));
        // Left alone, it goes on by itself.
        await page.Evaluate("document.querySelector('#movie_player').playVideo()");
        await page.Wait("say().mode !== 'end'");
        await page.Evaluate("finish(); 0");
        await page.Wait("say().end?.soon");
        await page.Evaluate("const real = performance.now.bind(performance); performance.now = () => real() + 9500; 0"); // The rest of the time passes at once.
        await page.Wait("opened.join() === '/watch?v=after000000'");
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task APartyIsAskedAndAGuestWhoMayNotReplaysNothing()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        const string party = "window.__vibecastInParty = true; window.chrome ??= {}; window.chrome.webview = { postMessage: m => sent.push(m), addEventListener() { } };\n";
        await using var page = await Ended(party, end.Token);
        await Settled(page);
        await page.Press("Enter", 13);
        await page.Wait("sent.some(m => m.vibecast === 'ask')");
        Assert.Equal("\"end||0\"", await page.Evaluate("[say().mode, say().end?.leaves, opened.length].join('|')"));
        await page.Evaluate("window.__vibecast.fixed(true)");
        await page.Press("ArrowUp", 38);
        await page.Press("Enter", 13);
        Assert.Equal("\"end|600\"", await page.Evaluate("[say().mode, sample.now].join('|')"));
        await page.Evaluate("__vibecastAnswer(sent.findLast(m => m.vibecast === 'ask').turn, true)");
        await page.Wait("opened.join() === '/watch?v=after000000'");
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task CommentsComeBackToTheRecommendations()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Ended("", end.Token);
        await Settled(page);
        await page.Press("ArrowUp", 38);
        await page.Press("ArrowRight", 39);
        await page.Press("Enter", 13);
        await page.Wait("say().mode === 'panel' && say().tab === 'comments'");
        Assert.Equal("false", await page.Evaluate("dispatchEvent(new CustomEvent('vibecast', { cancelable: true, detail: 'back' }))"));
        Assert.Equal("true", await page.Evaluate("say().mode === 'end' && say().end.title === 'Comments' && say().end.count === 8"));
        Assert.Empty(page.Errors);
    }
}
