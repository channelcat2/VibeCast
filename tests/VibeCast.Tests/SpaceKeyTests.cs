using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Space plays and pauses the film of a website, whatever has the highlight.</summary>
public class SpaceKeyTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>A film that only has a clock, in the place of the page, with buttons of the website and a field to write in.</summary>
    private const string Film = """
        document.body.innerHTML = '<TAG><video style="position: fixed; inset: 0; width: 100vw; height: 100vh"></video><button id=other style="position: fixed; left: 20px; bottom: 20px; width: 90px; height: 40px" onclick="window.pressed = (window.pressed || 0) + 1">Audio</button>'
          + '<input id=words style="position: fixed; left: 200px; bottom: 20px; width: 90px; height: 40px"></TAG>';
        window.film = document.querySelector('video');
        for (const [k, get] of Object.entries({ currentTime: () => 300 + (film.stands ? 0 : performance.now() / 1000), duration: () => 3600, readyState: () => 4, paused: () => !!film.stands, ended: () => false, seeking: () => false })) Object.defineProperty(film, k, { configurable: true, get, set() {} });
        film.play = async () => { film.stands = false; }; film.pause = () => { film.stands = true; };
        0
        """;

    [Fact]
    public Task InTheControlsOfTheWebsite() => SamplePage.Each(
        [("hulu", "https://www.hulu.com/watch/one"), ("disney", "https://www.disneyplus.com/play/one"), ("max", "https://play.hbomax.com/video/watch/one"), ("prime", "https://www.primevideo.com/detail/ONE"), ("twitch", "https://www.twitch.tv/videos/123")], async (id, at) =>
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(id, id, at, "", end.Token);
        await page.Wait("document.readyState === 'complete' && !!window.__vibecast");
        await page.Evaluate(Film.Replace("<TAG>", id == "prime" ? "<div id=dv-web-player style=\"position: fixed; inset: 0\">" : "<div class=video-player>").Replace("</TAG>", "</div>"));
        await page.Wait("__vibecast.watching() && !__vibecastTv.covering && !__vibecastTv.open");
        await page.Press(" ", 32);
        await page.Wait("film.paused");
        // With the controls, and on a button of them: the film, and not the button.
        await page.Press("ArrowDown", 40);
        await page.Evaluate("document.querySelector('#other').focus(), 0");
        await page.Press(" ", 32);
        await page.Wait("!film.paused");
        await page.Evaluate("document.querySelector('#other').focus(), 0");
        await page.Press(" ", 32);
        await page.Wait("film.paused");
        Assert.Equal("0", await page.Evaluate("window.pressed || 0"));
        // Where somebody writes it is a space.
        await page.Evaluate("window.left = 0, addEventListener('keydown', e => { if (e.key === ' ' && !e.defaultPrevented) left++; }), document.querySelector('#words').focus(), 0");
        await page.Press(" ", 32);
        await page.Wait("left === 1");
        Assert.Equal("true", await page.Evaluate("film.paused"));
        Assert.Empty(page.Errors);
    });

    [Fact]
    public async Task OnAButtonAndBesideAListOfYouTube()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("youtube-film", "youtube", "https://www.youtube.com/watch?v=sample00001", "", end.Token);
        await page.Wait("window.__vibecastWatch && JSON.parse(window.__vibecastWatch.describe()).active");
        await page.Evaluate("window.mode = () => JSON.parse(window.__vibecastWatch.describe()).mode, 0");
        await page.Press("ArrowDown", 40);
        await page.Press("ArrowRight", 39);
        await page.Wait("mode() === 'bar'");
        await page.Press(" ", 32);
        await page.Wait("sample.paused && mode() === 'bar'");
        await page.Press("Enter", 13);
        await page.Wait("mode() === 'panel'");
        await page.Press(" ", 32);
        await page.Wait("!sample.paused && mode() === 'panel'");
        Assert.Empty(page.Errors);
    }
}

/// <summary>The same in the bar that takes the place of a service's own controls.</summary>
public class SpaceKeyInTheBarTests(HeadlessEdge edge) : CrunchyrollScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task OnAButtonAndBesideAList()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("/watch/E22", end.Token);
        await page.Wait("window.film = document.querySelector('video')?.currentTime > 0 && !document.querySelector('video').paused && document.querySelector('video')");
        await page.Wait("!JSON.parse(__vibecastTv.describe()).load");
        await page.Evaluate("window.now = () => JSON.parse(__vibecastTv.describe()), 0");
        await page.Press("ArrowDown", 40);
        await page.Press("ArrowRight", 39);
        await page.Wait("now().mode === 'bar'");
        await page.Press(" ", 32);
        await page.Wait("film.paused && now().mode === 'bar'");
        for (var i = 0; i < 9 && await page.Evaluate("now().mode") != "\"panel\""; i++)
        {
            await page.Press("ArrowRight", 39);
            if (await page.Evaluate("now().button === 'Description'") == "true") await page.Press("Enter", 13);
        }
        await page.Wait("now().mode === 'panel'");
        await page.Press(" ", 32);
        await page.Wait("!film.paused && now().mode === 'panel'");
        Assert.Empty(page.Errors);
    }
}
