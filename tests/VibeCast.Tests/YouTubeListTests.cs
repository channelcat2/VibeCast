using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The list of YouTube stays as it was, whatever the site does around a film.</summary>
public class YouTubeListTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    private const string Inside = "window.inside = s => [...document.querySelector('vibecast-youtube').shadowRoot.querySelectorAll(s)];\n";
    /// <summary>What was kept when the film was opened: its card is the second one of the second row.</summary>
    private const string Kept = """
        const v = (id, title) => ({ id, title, about: 'Sample', image: `https://i.ytimg.com/vi/${id}/hq.jpg`, length: '10:00', live: false, seen: 0 });
        localStorage['vibecast-list'] ??= JSON.stringify({ who: 'false', when: Date.now(), screens: [{ screen: 'home', at: 1, top: 1, rows: [
            { name: 'Recommended', index: 0, offset: 0, items: [v('kept0000001', 'Kept One')] },
            { name: 'Music', index: 1, offset: -374, items: [v('kept0000002', 'Kept Two'), v('sample00001', 'Sample One'), v('kept0000003', 'Kept Three')] }] }] });
        """;

    [Fact]
    public async Task AFilmWhosePageLoadedAsAWholeGoesBackToItsCardWithoutLoadingAnything()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("youtube-film", end.Token);
        await page.AddScript(Inside + Kept + "window.mark ??= Math.random();");
        await page.AddScript(AppScripts.Of("youtube", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.youtube.com/");
        await page.Until(d => d.GetProperty("open").GetBoolean() && Is(d, "Sample One"), "the kept list");
        await page.Go("https://www.youtube.com/watch?v=sample00001");
        // For its first few milliseconds the page has no list yet, and is neither open nor busy.
        await page.Until(d => !d.GetProperty("open").GetBoolean() && !d.GetProperty("busy").GetBoolean() && d.GetProperty("screen").GetString() == "home", "the film");
        await page.Evaluate("""
            window.stays = true; window.asked = [];
            document.querySelector('ytd-app').fire = (what, { endpoint }) => { asked.push(endpoint.commandMetadata.webCommandMetadata.url); history.pushState(null, '', '/'); dispatchEvent(new Event('yt-navigate-finish')); };
            window.__vibecast.back();
            """);
        await page.Until(d => d.GetProperty("open").GetBoolean() && !d.GetProperty("busy").GetBoolean(), "the list again");
        Assert.Equal("true", await page.Evaluate("window.stays === true && location.pathname === '/' && asked.join() === '/'"));
        Assert.Equal("\"Sample One\"", await page.Evaluate("inside('.card.on .title')[0].textContent"));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task APictureThatFailsIsAskedForAgain()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("youtube", end.Token);
        // The first two tries of each picture of a card lead nowhere.
        await page.AddScript(Inside + """
            const src = Object.getOwnPropertyDescriptor(HTMLImageElement.prototype, 'src'), tried = new Map();
            Object.defineProperty(HTMLImageElement.prototype, 'src', { ...src, set(to) {
                const n = (tried.get(this) || 0) + 1, card = /ytimg/.test(to) && this.parentNode?.className === 'pic';
                tried.set(this, n);
                src.set.call(this, card && n < 3 ? 'data:image/png;base64,AAAA' : to);
            } });
            window.tried = tried;
            """);
        await page.AddScript(AppScripts.Of("youtube", AppScreenTests.Read));
        await page.Go("https://www.youtube.com/");
        await page.Wait("inside('.card .pic img').length >= 2 && inside('.card .pic img').filter(i => i.src).every(i => i.classList.contains('in'))");
        Assert.Equal("\"https://i.ytimg.com/vi/sample00001/hqdefault.jpg\"", await page.Evaluate("inside('.card .pic img')[0].src"));
        Assert.Empty(page.Errors);
    }

    /// <summary>
    /// While a preview goes over into its film, the film is silent. The site keeps the same video element for the next one, so when that is broken off
    /// the sound has to come back, or every film after it would be silent too.
    /// </summary>
    [Theory, InlineData("window.__vibecast.back()"), InlineData("__vibecastTv.goOn({ url: 'https://www.youtube.com/watch?v=sample00002', title: 'Sample Two' })")]
    public async Task AFilmThatIsBrokenOffWhileItStartsKeepsItsSound(string breaks)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("youtube", end.Token);
        await page.AddScript(Inside);
        await page.AddScript(AppScripts.Of("youtube", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.youtube.com/");
        await page.Wait("inside('.stage iframe').length");
        await page.Evaluate("""
            for (const m of [{ event: 'onReady' }, { info: { videoData: { video_id: 'sample00001' }, playerState: 1, currentTime: 5 } }])
                dispatchEvent(new MessageEvent('message', { origin: 'https://vibecast-preview.example', source: inside('.stage iframe')[0].contentWindow, data: { vibecastPreview: JSON.stringify(m) } }));
            window.runs = true; // It still loads, so it says that it plays and does not move on: nothing ends the waiting by itself.
            document.querySelector('ytd-app').fire = (what, { endpoint }) => {
                const url = endpoint.commandMetadata.webCommandMetadata.url;
                history.pushState(null, '', url);
                if (url !== '/' && !document.querySelector('#movie_player')) {
                    const p = document.createElement('div'), v = window.film = document.createElement('video');
                    p.id = 'movie_player';
                    p.pauseVideo = () => { runs = false; };
                    Object.defineProperties(v, { paused: { get: () => !runs }, readyState: { get: () => 4 }, currentTime: { get: () => 0 } });
                    p.append(v);
                    document.querySelector('ytd-app').append(p);
                }
                dispatchEvent(new Event('yt-navigate-finish'));
            };
            0
            """);
        await page.Wait("inside('.stage.film').length");
        await page.Press("Enter", 13);
        await page.Wait("window.film?.muted");
        await page.Evaluate("window.since = performance.now()");
        await page.Wait("performance.now() - since > 1600"); // Before that, Back waits for the film.
        Assert.Equal("true", await page.Evaluate("film.muted"));
        await page.Evaluate(breaks);
        await page.Wait("!film.muted");
        Assert.Empty(page.Errors);
    }
}
