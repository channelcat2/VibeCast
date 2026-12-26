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
        await page.Until(d => d.GetProperty("open").GetBoolean() && d.GetProperty("title").GetString() == "Sample One", "the kept list");
        await page.Go("https://www.youtube.com/watch?v=sample00001");
        await page.Until(d => !d.GetProperty("open").GetBoolean() && !d.GetProperty("busy").GetBoolean(), "the film");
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
}
