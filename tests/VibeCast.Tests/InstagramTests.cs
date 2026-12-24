using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Instagram's reels, on an invented page that behaves as the site does. See AppScreenTests for the other apps.</summary>
public class InstagramTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    private const string Feed = "https://www.instagram.com/reels/";
    /// <summary>The reel in front fills the window, and this is its code.</summary>
    private const string Front = "([...document.querySelectorAll('video')].find(v => { const r = v.getBoundingClientRect(); return Math.abs(r.top) < 2 && r.height === innerHeight && r.width === innerWidth; })?.closest('.reel').dataset.code)";
    private const string Film = "[...document.querySelectorAll('video')].find(v => Math.abs(v.getBoundingClientRect().top) < 2)";

    private async Task With(string url, bool party, Func<SamplePage, Task> look)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("instagram", end.Token);
        await page.AddScript($"window.told = []; (window.chrome ??= {{}}).webview = {{ postMessage: m => told.push(m), addEventListener() {{}} }}; window.__vibecastInParty = {(party ? "true" : "false")};");
        await page.AddScript(AppScripts.Of("instagram", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go(url);
        await look(page);
        Assert.Empty(page.Errors);
    }

    /// <summary>What VibeCast asks again and again while a party is on.</summary>
    private static string Now(bool guest, bool more) => $"__vibecastTv.now(false, null, {(guest ? "true" : "false")}, {(more ? "true" : "false")})";

    [Fact]
    public Task A_reel_fills_the_screen_and_Up_and_Down_go_to_the_others() => With(Feed, false, async page =>
    {
        await page.Wait($"{Front} === 'SampleOne01' && !{Film}.muted && {Film}.currentTime > 0");
        await page.Wait("__vibecastTv.now()?.url === 'https://www.instagram.com/reels/SampleOne01/' && __vibecastTv.now().title === 'Words about SampleOne01'");
        await page.Press("ArrowDown", 40);
        await page.Wait($"{Front} === 'SampleTwo02' && location.pathname === '/reels/SampleTwo02/' && !{Film}.paused && __vibecastTv.now()?.length === 12000");
        await page.Press("Enter", 13);
        await page.Wait("__vibecastTv.now()?.paused");
        await page.Press("Enter", 13);
        await page.Wait("__vibecastTv.now()?.paused === false");
        // Left and Right are for the buttons.
        await page.Press("ArrowRight", 39);
        await page.Until(d => d.GetProperty("mode").GetString() == "bar" && d.GetProperty("name").GetString() == "Words about SampleTwo02" && d.GetProperty("button").GetString() == "Pause", "the buttons after Right");
        await Task.Delay(300);
        await page.Press("ArrowUp", 38);
        await page.Until(d => d.GetProperty("mode").GetString() == "", "no buttons after Up");
        await page.Wait($"{Front} === 'SampleOne01'");
        Assert.Equal("0", await page.Evaluate("told.filter(m => m.vibecast === 'ask').length"));
    });

    [Fact]
    public Task Without_an_account_the_question_of_the_site_is_in_sight() => With(Feed, false, async page =>
    {
        await page.Wait($"{Front} === 'SampleOne01'");
        foreach (var next in new[] { "SampleTwo02", "SampleThr03", "SampleFou04" })
        {
            await Task.Delay(300);
            await page.Press("ArrowDown", 40);
            await page.Wait($"{Front} === '{next}'");
        }
        await Task.Delay(300);
        await page.Press("ArrowDown", 40);
        await page.Wait("document.querySelector('[role=dialog]') && !document.documentElement.hasAttribute('vibecast-reels') && document.activeElement?.textContent === 'Log in' && document.querySelector('vibecast-hint')");
        // It lies in front of everything, and the arrows are for its buttons again.
        Assert.Equal("true", await page.Evaluate("!!document.elementFromPoint(innerWidth / 2, innerHeight / 2).closest('[role=dialog]')"));
        await page.Press("ArrowUp", 38);
        await page.Wait("document.activeElement?.textContent === 'Sign up'");
    });

    [Fact]
    public Task In_a_party_reels_are_one_s_own_until_one_is_meant_for_everyone() => With(Feed, true, async page =>
    {
        await page.Wait($"{Front} === 'SampleOne01' && __vibecastTv.chosen()?.url === 'https://www.instagram.com/reels/SampleOne01/'");
        Assert.Equal("null", await page.Evaluate(Now(false, false)));
        await page.Press("Enter", 13);
        await page.Wait("told.some(m => m.vibecast === 'ask' && m.url === 'https://www.instagram.com/reels/SampleOne01/')");
        Assert.Equal("false", await page.Evaluate($"{Film}.paused"));
        Assert.Equal("null", await page.Evaluate(Now(false, false)));
        await page.Evaluate("__vibecastAnswer(told.find(m => m.vibecast === 'ask').turn, true)");
        await page.Wait($"{Now(false, false)}?.url === 'https://www.instagram.com/reels/SampleOne01/' && told.some(m => m.vibecast === 'chosen')");
        Assert.Equal("null", await page.Evaluate("__vibecastTv.chosen()"));
        // The host goes on to the next, which is everyone's too.
        await page.Press("ArrowDown", 40);
        await page.Wait($"{Now(false, false)}?.url === 'https://www.instagram.com/reels/SampleTwo02/'");
    });

    [Fact]
    public Task A_reel_of_the_queue_ends_and_the_next_one_takes_its_place() => With(Feed + "SampleThr03/", true, async page =>
    {
        await page.Wait($"{Front} === 'SampleThr03' && {Now(false, true)}?.ended === false");
        var steps = await page.Evaluate("history.length");
        await page.Evaluate($"{Film}.currentTime = 11.5");
        await page.Wait($"{Now(false, true)}?.ended");
        await Task.Delay(500);
        Assert.Equal("true", await page.Evaluate($"{Now(false, true)}.ended && {Now(false, true)}.at === 12000 && !{Now(false, true)}.paused"));
        Assert.Equal("true", await page.Evaluate("__vibecastTv.goOn({ url: 'https://www.instagram.com/reels/SampleFiv05/', title: 'Five', image: null })"));
        await page.Wait($"{Front} === 'SampleFiv05' && {Now(false, false)}?.url === 'https://www.instagram.com/reels/SampleFiv05/' && !{Now(false, false)}.ended && !__vibecastTv.covering");
        Assert.Equal(steps, await page.Evaluate("history.length"));
        // With nothing after it, it begins anew as on the site.
        await page.Evaluate($"{Film}.currentTime = 11.5");
        await page.Wait($"{Now(false, false)}?.at < 3000");
        Assert.Equal("false", await page.Evaluate($"{Now(false, false)}.ended"));
    });

    [Fact]
    public Task Guests_wait_for_the_host() => With(Feed + "SampleThr03/", true, async page =>
    {
        await page.Wait($"{Front} === 'SampleThr03' && {Now(true, false)} !== null");
        await page.Press("ArrowDown", 40);
        await Task.Delay(400);
        Assert.Equal("\"SampleThr03\"", await page.Evaluate(Front));
        await page.Evaluate($"{Film}.currentTime = 11.5; {Now(true, false)}");
        await page.Wait($"{Film}.ended");
        Assert.Equal("true", await page.Evaluate($"!{Now(true, false)}.ended && !{Now(true, false)}.paused"));
        // The host's begins anew, and so does this one.
        await page.Evaluate("__vibecastTv.put(false, 200)");
        await page.Wait($"!{Film}.paused && !{Film}.ended && {Film}.currentTime < 3");
    });

    [Fact]
    public Task A_reel_that_is_gone_says_so() => With(Feed + "GoneForever1/", true, async page =>
    {
        await page.Wait("__vibecastTv.stuck && document.querySelector('vibecast-hint')");
        Assert.Equal("null", await page.Evaluate(Now(false, false)));
    });

    /// <summary>The small page of a single post, as links to a reel lead to it, is not the large one.</summary>
    [Fact]
    public Task A_link_to_a_post_opens_large() => With("https://www.instagram.com/reel/SampleTwo02/?igsh=x", false, page => page.Wait($"{Front} === 'SampleTwo02' && location.pathname === '/reels/SampleTwo02/'"));
}
