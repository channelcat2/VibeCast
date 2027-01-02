using System.Diagnostics;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>
/// Opens every streaming app's page in the engine that VibeCast uses, with the scripts put together as the app does it, and looks whether
/// VibeCast's screen really comes up. The pages in the folder Pages are invented: "x.html" is the page and "x.json" what its service answers.
/// Nothing is ever asked of the internet. A service that changes its own page is therefore not noticed here.
/// </summary>
public class AppScreenTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    internal static string Source([CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "src", "VibeCast"));
    internal static string Read(string name) => File.ReadAllText(Path.Combine(Source(), name));

    /// <summary>Every app in the list of the app itself, so that a new one without a sample page fails here. Instagram has reels instead of rows, see InstagramTests.</summary>
    public static TheoryData<string, string> Apps
    {
        get
        {
            var all = new TheoryData<string, string>();
            foreach (Match m in Regex.Matches(Read("WebApps.cs"), """^\s+new\("(\w+)", "[^"]+", "(https://[^"]+)",""", RegexOptions.Multiline)) if (m.Groups[1].Value != "instagram") all.Add(m.Groups[1].Value, m.Groups[2].Value);
            return all;
        }
    }

    internal static bool Chosen(JsonElement d) => d.TryGetProperty("title", out var t) && !string.IsNullOrEmpty(t.GetString());
    internal static int Filled(JsonElement d) => d.GetProperty("rows").EnumerateArray().Count(r => !r.GetString()!.EndsWith(":0", StringComparison.Ordinal));

    [Fact]
    public void TheListOfAppsIsFound() => Assert.True(Apps.Count >= 9, $"Only {Apps.Count} apps were found in WebApps.cs.");

    [Theory, MemberData(nameof(Apps))]
    public async Task TheScreenComesUp(string id, string home)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open(id, end.Token);
        // In the order of the app.
        await page.AddScript(Read("subtitles.js"));
        await page.AddScript(AppScripts.Of(id, Read));
        await page.AddScript(Read("remote.js"));
        await page.Go(home);

        var now = await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 2 && d.TryGetProperty("title", out var t) && t.GetString() == "Sample One", "the screen with its rows");
        Assert.Equal(0, now.GetProperty("at").GetInt32());
        // Not only there, but in front of the website, over the whole window.
        Assert.Equal("true", await page.Evaluate("[[300, 300], [innerWidth / 2, innerHeight / 2], [innerWidth - 60, innerHeight - 60]].every(([x, y]) => !!document.elementFromPoint(x, y)?.shadowRoot && document.elementFromPoint(x, y).matches(':popover-open'))"));

        // The remote moves through it.
        await page.Press("ArrowRight", 39);
        await page.Until(d => d.GetProperty("title").GetString() == "Sample Two", "the second title after Right");
        await page.Press("ArrowDown", 40);
        await page.Until(d => d.GetProperty("at").GetInt32() == 1, "the second row after Down");
        Assert.Empty(page.Errors);
    }

    /// <summary>A notch of the wheel is a row, and so are the small parts of a touchpad together. The card that comes to lie under the pointer does not take the highlight.</summary>
    [Theory, MemberData(nameof(Apps))]
    public async Task TheWheelGoesThroughTheRows(string id, string home)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open(id, end.Token);
        await page.AddScript(AppScripts.Of(id, Read));
        await page.Go(home);
        await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 2 && d.TryGetProperty("title", out var t) && t.GetString() == "Sample One", "the screen with its rows");

        await page.Wheel(0, 1);
        await page.Until(d => d.GetProperty("at").GetInt32() == 1, "the second row after a notch");
        await page.Move(603, 602);
        await page.Move(606, 604);
        await page.Wheel(0, -1, 0.5);
        await Task.Delay(100, end.Token);
        Assert.Equal("1", await page.Evaluate("JSON.parse(window.__vibecastTv.describe()).at"));
        // On a busy PC the next half can come so late that the page has forgotten the one before, as it should. So two follow, right after each other.
        do { await Task.WhenAll(page.Wheel(0, -1, 0.5), page.Wheel(0, -1, 0.5)); await Task.Delay(50, end.Token); }
        while (await page.Evaluate("JSON.parse(window.__vibecastTv.describe()).at") != "0");

        await Task.Delay(450, end.Token);
        await page.Wheel(1, 0);
        await page.Until(d => d.GetProperty("title").GetString() == "Sample Two", "the second title after the wheel was tilted");
        Assert.Empty(page.Errors);
    }
}

/// <summary>The same rows, looked at more closely. In classes of their own, so that they run beside the others.</summary>
public class AppPreviewTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    /// <summary>The preview covers the card, but not how long the film is and how much of it was watched.</summary>
    [Theory, InlineData("crunchyroll", "https://www.crunchyroll.com/", "23 min"), InlineData("youtube", "https://www.youtube.com/", "12:34")]
    public async Task ThePreviewKeepsLengthAndProgress(string id, string home, string length)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open(id, end.Token);
        await page.AddScript("localStorage['vibecast-places'] ??= JSON.stringify({ sample00001: [300, 754, Date.now()] });");
        await page.AddScript(AppScripts.Of(id, AppScreenTests.Read));
        await page.Go(home);
        await page.Until(d => d.GetProperty("open").GetBoolean() && AppScreenTests.Filled(d) >= 2, "the screen with its rows");
        await page.Evaluate("window.inside = s => [...document.querySelectorAll('*')].find(e => e.shadowRoot?.querySelector('.stage')).shadowRoot.querySelector(s)");
        if (id == "youtube")
        {
            // Its player is not there, so what that says is said for it.
            await page.Wait("inside('.stage iframe')");
            await page.Evaluate("""
                for (const m of [{ event: 'onReady' }, { info: { videoData: { video_id: 'sample00001' }, playerState: 1, currentTime: 5 } }])
                    dispatchEvent(new MessageEvent('message', { origin: 'https://vibecast-preview.example', source: inside('.stage iframe').contentWindow, data: { vibecastPreview: JSON.stringify(m) } }))
                """);
        }
        await page.Wait("inside('.stage.on')");
        await page.Wait("getComputedStyle(inside('.marks')).opacity === '1'");
        Assert.Equal($"\"{length}\"", await page.Evaluate("inside('.marks .length').textContent"));
        // Over the preview, in the very places they have on the card.
        await page.Wait("""
            ['.length', '.seen'].every(s => {
                const [a, b] = [`.marks ${s}`, `.card.on ${s}`].map(q => inside(q).getBoundingClientRect());
                return a.width > 5 && ['left', 'top', 'width', 'height'].every(k => Math.abs(a[k] - b[k]) < 1);
            }) && !!(inside('.stage').compareDocumentPosition(inside('.marks')) & Node.DOCUMENT_POSITION_FOLLOWING)
            """);

        // The next title has its own, and none stay behind.
        await page.Press("ArrowRight", 39);
        await page.Wait("!inside('.stage.on') && getComputedStyle(inside('.marks')).opacity === '0'");
        Assert.Empty(page.Errors);
    }

    /// <summary>The large picture of a title comes over its card only once it can be drawn. Before that it would be black, or the title before.</summary>
    [Fact]
    public async Task AChosenCardKeepsItsPictureWhileTheLargeOneLoads()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("crunchyroll", end.Token);
        await page.AddScript("""
            const real = HTMLImageElement.prototype.decode, slow = new Promise(r => window.arrive = r);
            HTMLImageElement.prototype.decode = function () { window.asked = true; return slow.then(() => real.call(this)); };
            """);
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.Go("https://www.crunchyroll.com/");
        await page.Until(d => d.GetProperty("open").GetBoolean() && AppScreenTests.Filled(d) >= 2, "the screen with its rows");
        await page.Evaluate("window.inside = s => [...document.querySelectorAll('*')].find(e => e.shadowRoot?.querySelector('.stage')).shadowRoot.querySelector(s)");
        await page.Wait("window.asked");
        await Task.Delay(300, end.Token);
        Assert.Equal("true", await page.Evaluate("!inside('.stage.on')"));
        await page.Evaluate("arrive()");
        await page.Wait("inside('.stage.on.drift') && inside('.stage img').complete && inside('.stage img').naturalWidth > 0");
        Assert.Empty(page.Errors);
    }
}

public class AppAskedTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    /// <summary>In a party a chosen title waits until it is clear whether it plays now, and it stays that one while the pointer goes elsewhere.</summary>
    [Theory, InlineData("crunchyroll", "https://www.crunchyroll.com/"), InlineData("youtube", "https://www.youtube.com/"), InlineData("twitch", "https://www.twitch.tv/"), InlineData("netflix", "https://www.netflix.com/browse")]
    public async Task APartyIsAskedBeforeATitlePlays(string id, string url)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open(id, end.Token);
        await page.AddScript("window.told = []; (window.chrome ??= {}).webview = { postMessage: m => told.push(m), addEventListener() {} }; window.__vibecastInParty = true;");
        await page.AddScript(AppScripts.Of(id, AppScreenTests.Read));
        await page.Go(url);
        await page.Until(d => d.GetProperty("open").GetBoolean() && AppScreenTests.Chosen(d), "the screen with a title chosen");
        const string asked = "told.filter(m => m.vibecast === 'ask')", chosen = "told.filter(m => m.vibecast === 'chosen')";
        var title = await page.Evaluate("__vibecastTv.chosen().title");
        await page.Press("Enter", 13);
        await page.Wait($"{asked}.length > 0");
        Assert.Equal(title, await page.Evaluate($"{asked}.at(-1).title"));
        Assert.Equal("true", await page.Evaluate($"{asked}.at(-1).url.startsWith('https://') && ['x', 'y'].every(k => {asked}.at(-1)[k] > 0 && {asked}.at(-1)[k] < 1)"));

        // Into the queue: nothing opens. An answer to an older question does nothing either.
        await page.Evaluate($"__vibecastAnswer({asked}.at(-1).turn, false); __vibecastAnswer({asked}.at(-1).turn, true)");
        Assert.Equal("[0,true]", await page.Evaluate($"[{chosen}.length, __vibecastTv.open]"));

        // Now, though the highlight went on.
        await page.Press("Enter", 13);
        await page.Wait($"{asked}.at(-1).turn > 1");
        await page.Press("ArrowRight", 39);
        // Read at once: the film's own page may come right after it, where nothing was told yet.
        Assert.Equal(title, await page.Evaluate($"__vibecastAnswer({asked}.at(-1).turn, true); {chosen}.at(-1)?.title"));
        Assert.Empty(page.Errors);
    }

    /// <summary>The title that a party was asked about plays, also when its row was replaced before the answer came.</summary>
    [Theory, InlineData("crunchyroll", "https://www.crunchyroll.com/"), InlineData("youtube", "https://www.youtube.com/"), InlineData("twitch", "https://www.twitch.tv/"), InlineData("netflix", "https://www.netflix.com/browse")]
    public async Task ATitleAskedAboutPlaysWithoutItsRow(string id, string url)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open(id, end.Token);
        await page.AddScript("window.told = []; (window.chrome ??= {}).webview = { postMessage: m => told.push(m), addEventListener() {} }; window.__vibecastInParty = true;");
        await page.AddScript(AppScripts.Of(id, AppScreenTests.Read));
        await page.Go(url);
        await page.Until(d => d.GetProperty("open").GetBoolean() && AppScreenTests.Chosen(d), "the screen with a title chosen");
        const string asked = "told.filter(m => m.vibecast === 'ask')", chosen = "told.filter(m => m.vibecast === 'chosen')";
        await page.Press("Enter", 13);
        await page.Wait($"{asked}.length > 0");
        var film = await page.Evaluate($"[{asked}.at(-1).title, {asked}.at(-1).url]");
        await page.Press("x", 88); // Typing anywhere starts a search, in place of all rows.
        await page.Until(d => d.GetProperty("rows").GetArrayLength() == 0, "the search without rows");
        Assert.Equal(film, await page.Evaluate($"__vibecastAnswer({asked}.at(-1).turn, true); [{chosen}.at(-1)?.title, {chosen}.at(-1)?.url]"));
        Assert.Empty(page.Errors);
    }

    /// <summary>The same when the rows were loaded again and hold it once more: it plays from its new card.</summary>
    [Theory, InlineData("crunchyroll", "https://www.crunchyroll.com/"), InlineData("twitch", "https://www.twitch.tv/"), InlineData("netflix", "https://www.netflix.com/browse")]
    public async Task ATitleAskedAboutPlaysFromRowsLoadedAgain(string id, string url)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open(id, end.Token);
        await page.AddScript("window.told = []; (window.chrome ??= {}).webview = { postMessage: m => told.push(m), addEventListener() {} }; window.__vibecastInParty = true;");
        await page.AddScript(AppScripts.Of(id, AppScreenTests.Read));
        await page.Go(url);
        await page.Until(d => d.GetProperty("open").GetBoolean() && AppScreenTests.Chosen(d), "the screen with a title chosen");
        const string asked = "told.filter(m => m.vibecast === 'ask')", chosen = "told.filter(m => m.vibecast === 'chosen')";
        await page.Press("Enter", 13);
        await page.Wait($"{asked}.length > 0");
        var film = await page.Evaluate($"[{asked}.at(-1).title, {asked}.at(-1).url]");
        await page.Press("ArrowLeft", 37); // Home in the side menu loads its rows anew.
        await page.Press("Enter", 13);
        await page.Until(d => d.GetProperty("zone").GetString() == "rows" && AppScreenTests.Chosen(d), "the new rows");
        await page.Press("ArrowRight", 39);
        Assert.Equal(film, await page.Evaluate($"__vibecastAnswer({asked}.at(-1).turn, true); [JSON.parse(__vibecastTv.describe()).title, {chosen}.at(-1)?.url]")); // Its card is the chosen one again.
        Assert.Empty(page.Errors);
    }

    /// <summary>What the scripts complain of reaches VibeCast's log, without the addresses in it.</summary>
    [Fact]
    public async Task TroubleIsTold()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("twitch", end.Token);
        await page.AddScript("window.told = []; (window.chrome ??= {}).webview = { postMessage: m => told.push(m), addEventListener() {} }; window.fetch = () => Promise.reject(new Error('No answer from https://gql.twitch.tv/secret?a=b today'));");
        await page.AddScript(AppScripts.Of("twitch", AppScreenTests.Read));
        await page.Go("https://www.twitch.tv/");
        await page.Until(d => d.GetProperty("open").GetBoolean() && d.GetProperty("rows").GetArrayLength() == 1, "the screen without titles");
        var told = await page.Evaluate("told.filter(m => m.vibecast === 'trouble').map(m => m.what)");
        Assert.Contains("Error: No answer from (address) today", told);
        Assert.DoesNotContain("secret", told);
        // Nothing answers at all, so VibeCast's own screen has to say why.
        await page.Wait("told.some(m => m.vibecast === 'empty')");
    }

    /// <summary>The chosen card holds a title. The rows load side by side, so another one can be there before it, and until then OK has nothing to play.</summary>
    /// <summary>How many rows hold something. They are told as "Name:4".</summary>
}

/// <summary>When the website itself has to be in sight, without anybody choosing it, and how VibeCast's screen comes back.</summary>
public class AppWebsiteTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    private static string Read(string name) => AppScreenTests.Read(name);
    private static int Filled(JsonElement d) => AppScreenTests.Filled(d);
    internal const string InSight = "!__vibecastTv.open && !document.querySelector('vibecast-tv:popover-open')";

    internal static async Task<SamplePage> Open(HeadlessEdge edge, string id, string url, string first, CancellationToken end)
    {
        var page = await edge.Open(id, end);
        await page.AddScript(first);
        await page.AddScript(AppScripts.Of(id, AppScreenTests.Read));
        await page.AddScript(Read("remote.js"));
        await page.Go(url);
        return page;
    }

    /// <summary>Without any titles it says so, and OK tries again. Only when that does not help either, the website takes over.</summary>
    [Fact]
    public async Task NothingLoads()
    {
        await SamplePage.Each([("twitch", "https://www.twitch.tv/"), ("youtube", "https://www.youtube.com/"), ("crunchyroll", "https://www.crunchyroll.com/")], Look);
        async Task Look(string id, string home)
        {
            using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            await using var page = await Open(edge, id, home, $$"""
                localStorage.loads = +(localStorage.loads || 0) + 1;
                const real = window.fetch;
                window.fetch = (what, how) => { const url = String(what?.url || what); return localStorage.works || (url === location.href && !localStorage.offline) ? real(what, how) : Promise.reject(new Error('Nothing here')); };
                // Crunchyroll's site has 12 seconds to begin. That it never does shows as well after two.
                const later = window.setTimeout;
                window.setTimeout = (f, ms, ...more) => later(f, ms === 12000 ? 2000 : ms, ...more);
                Object.defineProperty(window, 'ytInitialData', { get: () => localStorage.works ? window.sampleData : undefined, set(v) { window.sampleData = v; } });
                """, end.Token);
            const string note = "document.querySelector('vibecast-tv, vibecast-youtube, :popover-open')?.shadowRoot.querySelector('.note')?.textContent";
            await page.Wait($"{note}?.includes('Press OK to try again')");
            Assert.Equal("1", await page.Evaluate("+localStorage.loads"));

            // Without a connection the page stays, because loading it would end on an error page.
            await page.Evaluate("localStorage.offline = 1");
            await page.Press("Enter", 13);
            await page.Wait($"{note}?.includes('can\\'t be reached')");
            Assert.Equal("1", await page.Evaluate("+localStorage.loads"));

            await page.Evaluate("localStorage.removeItem('offline')");
            await page.Press("Enter", 13);
            await page.Wait("+localStorage.loads === 2 && window.__vibecastTv && !__vibecastTv.open && JSON.parse(__vibecastTv.describe()).site");
            await Task.Delay(2500, end.Token); // It looks once a second whether it should come back.
            Assert.Equal("true", await page.Evaluate("!__vibecastTv.open && document.querySelector('vibecast-hint').shadowRoot.textContent.includes('website')"));

            // The next page is tried as always.
            await page.Evaluate("localStorage.works = 1; location.reload()");
            await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 1, "its titles again");
            Assert.Equal("null", await page.Evaluate("sessionStorage.getItem('vibecast-tried')"));
        }
    }

}

/// <summary>The same for a sign-in, in a class of its own so that it runs beside the others.</summary>
public class AppSignInTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    private const string InSight = AppWebsiteTests.InSight;

    /// <summary>A sign-in at the address of the first page. The titles that follow it at the same address bring the screen back.</summary>
    [Fact]
    public async Task ASignInIsInSight()
    {
        await SamplePage.Each([("disney", "https://www.disneyplus.com/home"), ("hulu", "https://www.hulu.com/hub/home"), ("max", "https://play.hbomax.com/"),
            ("prime", "https://www.primevideo.com/storefront"), ("appletv", "https://tv.apple.com/us/channel/apple-tv/tvs.sbd.4000")], Look);
        async Task Look(string id, string home)
        {
            using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await using var page = await AppWebsiteTests.Open(edge, id, home, """
                // The titles are taken out as they arrive, before anything can read them.
                new MutationObserver((_, o) => {
                  const titles = document.querySelector('main');
                  if (!titles) return;
                  o.disconnect();
                  titles.remove();
                  document.body.insertAdjacentHTML('beforeend', '<input type=email>');
                  window.signIn = () => document.body.replaceChildren(titles);
                }).observe(document, { childList: true, subtree: true });
                """, end.Token);
            await page.Wait($"window.__vibecastTv && document.querySelector('input[type=email]') && {InSight}");
            await Task.Delay(2500, end.Token);
            Assert.Equal("true", await page.Evaluate(InSight));
            await page.Evaluate("signIn()");
            await page.Until(d => d.GetProperty("open").GetBoolean() && AppScreenTests.Filled(d) >= 2, "its titles after the sign-in");
        }
    }


    /// <summary>A page with nothing on it to choose, as when the service is down, is not left in sight. OK tries again.</summary>
    [Fact]
    public async Task AServiceThatIsDownCanBeTriedAgain()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await AppWebsiteTests.Open(edge, "prime", "https://www.primevideo.com/storefront", """
            if (!sessionStorage.down) new MutationObserver((_, o) => { const all = document.querySelector('main'); if (!all) return; o.disconnect(); all.remove(); }).observe(document, { childList: true, subtree: true });
            sessionStorage.down = 1;
            """, end.Token);
        await page.Wait("document.querySelector('vibecast-tv:popover-open')?.shadowRoot.querySelector('.note')?.textContent.includes('Press OK to try again')");
        await page.Press("Enter", 13);
        await page.Until(d => d.GetProperty("open").GetBoolean() && AppScreenTests.Filled(d) >= 2, "its titles after OK");
    }
}

/// <summary>The same for a question whether a person is there.</summary>
public class AppCheckTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    private const string InSight = AppWebsiteTests.InSight;

    /// <summary>A site that wants to know whether a person is there has to be answered on its own page.</summary>
    [Fact]
    public async Task ACheckForPeopleIsInSight()
    {
        await SamplePage.Each(AppScreenTests.Apps.Select(a => ((string)a[0], (string)a[1])), Look);
        async Task Look(string id, string home)
        {
            using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await using var page = await AppWebsiteTests.Open(edge, id, home, "addEventListener('DOMContentLoaded', () => { if (!sessionStorage.passed) document.body.insertAdjacentHTML('beforeend', '<form id=challenge-form></form>'); });", end.Token);
            await page.Wait($"window.__vibecastTv && document.querySelector('#challenge-form') && {InSight}");
            await Task.Delay(2500, end.Token);
            Assert.Equal("true", await page.Evaluate(InSight));
            await page.Evaluate("sessionStorage.passed = 1; location.reload()");
            await page.Until(d => d.GetProperty("open").GetBoolean() && AppScreenTests.Filled(d) >= 2, "its titles after the check");
        }
    }
}

/// <summary>The same for what only Twitch does.</summary>
public class TwitchScreenTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    private async Task<SamplePage> Open(string before, CancellationToken end)
    {
        var page = await edge.Open("twitch", end);
        await page.AddScript(before);
        await page.AddScript(AppScripts.Of("twitch", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.twitch.tv/");
        return page;
    }

    /// <summary>In a party the next channel opens within the page. What still plays from the one before does not count as the new one.</summary>
    [Fact]
    public async Task TheChannelBeforeIsNotTakenForTheNextOne()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("", end.Token);
        await page.Wait("__vibecastTv.open");
        await page.Evaluate("""
            (() => {
              const film = document.createElement('canvas'), pen = film.getContext('2d');
              setInterval(() => { pen.fillStyle = '#123'; pen.fillRect(0, 0, 300, 150); }, 40);
              document.querySelector('#root').innerHTML = '<div class="video-player"><video muted autoplay></video></div>';
              (window.renew = () => document.querySelector('.video-player video').srcObject = film.captureStream(25))();
            })(), __vibecastTv.goOn({ url: 'https://www.twitch.tv/sample1' })
            """);
        const string on = "__vibecastTv.now()?.url", runs = "!__vibecastTv.covering && document.querySelector('.video-player video').currentTime > 0";
        await page.Wait($"location.pathname === '/sample1' && (window.renewed ??= !!renew()) && {runs} && {on} === 'https://www.twitch.tv/sample1'");
        await page.Evaluate("__vibecastTv.goOn({ url: 'https://www.twitch.tv/sample2' })");
        await page.Wait($"location.pathname === '/sample2' && {on} === 'https://www.twitch.tv/sample1' && __vibecastTv.covering");
        await page.Evaluate("renew(), 0");
        await page.Wait($"{on} === 'https://www.twitch.tv/sample2' && {runs}");
    }

    /// <summary>A search stays on VibeCast's screen. Who is not live leads to its videos, and Back to what was found.</summary>
    [Fact]
    public async Task ASearchStaysOnTheScreen()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("", end.Token);
        await page.Until(d => d.GetProperty("open").GetBoolean() && d.TryGetProperty("title", out var t) && t.GetString() == "Sample One", "the first page");
        await page.Evaluate("__vibecastTv.search('sample')");
        await page.Until(d => d.GetProperty("screen").GetString() == "search" && Titled(d, "Sample Live") && Rows(d) == "Channels:2,Categories:1", "what was found, first who is live");
        Assert.Equal("\"/\"", await page.Evaluate("location.pathname"));
        await page.Press("ArrowRight", 39);
        await page.Until(d => Titled(d, "Sample Offline"), "the channel that is not live");
        await page.Press("Enter", 13);
        await page.Until(d => d.GetProperty("screen").GetString() == "channel" && Titled(d, "Sample Broadcast"), "its videos");
        await page.Evaluate("__vibecast.back()");
        await page.Until(d => d.GetProperty("screen").GetString() == "search" && Titled(d, "Sample Offline"), "the search again");
        Assert.Empty(page.Errors);
    }

    /// <summary>The chosen game is shown large while browsing. Its page has what is live, clips, and every theme.</summary>
    [Fact]
    public async Task GamesAreBrowsedAndOpened()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("window.root = () => document.querySelector('vibecast-tv')?.shadowRoot; sessionStorage.setItem('vibecast-tv', JSON.stringify({ trail: [{ screen: 'home' }], now: { screen: 'categories' } }));", end.Token);
        await page.Until(d => Titled(d, "Sample Three") && Theme(d) == "browse", "the games");
        await page.Wait("root().querySelector('.plate .called').innerText === 'Sample Three' && root().querySelector('.who')?.innerText.includes('Sample11')");
        await page.Press("ArrowRight", 39);
        await page.Until(d => Titled(d, "Sample Four"), "the next game");
        await page.Wait("root().querySelector('.plate .called').innerText === 'Sample Four' && root().querySelector('.plate .story').innerText === 'About the fourth.' && root().querySelector('.who')?.innerText.includes('Sample21')");
        await page.Press("ArrowLeft", 37);
        await page.Press("Enter", 13);
        await page.Until(d => d.GetProperty("screen").GetString() == "category" && Titled(d, "Sample Eleven") && Theme(d) == "scene", "the page of the game");
        foreach (var theme in new[] { "list", "manga", "poster", "classic", "scene" })
        {
            await page.Evaluate($"window.__vibecastTitleTheme = '{theme}'; __vibecastTv.rethemed()");
            await page.Until(d => Theme(d) == (theme == "classic" ? "" : theme) && Titled(d, "Sample Eleven"), theme + " at the same stream");
            await page.Wait("(() => { const c = root().querySelector('.card.on .pic').getBoundingClientRect(); return c.x > 100 && c.right <= innerWidth && c.bottom <= innerHeight && c.width > 200; })()");
        }
        await page.Press("ArrowDown", 40);
        await page.Until(d => Titled(d, "Sample Clip"), "the clips of the game");
        await page.Evaluate("__vibecast.back()");
        await page.Evaluate("__vibecast.back()");
        await page.Until(d => d.GetProperty("screen").GetString() == "categories" && Titled(d, "Sample Three") && Theme(d) == "browse", "the games again");
        Assert.Empty(page.Errors);
    }

    private static string? Theme(JsonElement d) => d.TryGetProperty("theme", out var t) ? t.GetString() : null;

    /// <summary>When Twitch does not say who is followed, the list of its own page does.</summary>
    [Fact]
    public async Task FollowedChannelsComeFromThePageWhenTwitchDoesNotTell()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("document.cookie = 'auth-token=sample';", end.Token);
        await page.Until(d => Rows(d).StartsWith("Following:1,") && Titled(d, "Sample Followed"), "the followed channel that is live");
    }

    private static bool Titled(JsonElement d, string title) => d.TryGetProperty("title", out var t) && t.GetString() == title;
    private static string Rows(JsonElement d) => string.Join(',', d.GetProperty("rows").EnumerateArray().Select(r => r.GetString()));
}

/// <summary>What the tests below share. They are in several classes, because classes run beside each other.</summary>
public abstract class AppProgressTestsShared(HeadlessEdge edge)
{
    protected readonly HeadlessEdge edge = edge;

    // Every card of every row as "Title:mark|label|words", the rows with their count.
    protected const string Cards = """
        window.cards = () => {
            const r = [...document.querySelectorAll('*')].find(e => e.shadowRoot?.querySelector('.stage'))?.shadowRoot;
            return [...r?.querySelectorAll('.row') ?? []].filter(w => w.querySelector('.title')).map(w => (w.querySelector('h2')?.dataset.count || '') + '=' + [...w.querySelectorAll('.card')].map(c =>
                [c.querySelector('.title').textContent, c.matches('.done') && c.querySelector('.tick') ? 'watched' : Math.round(parseFloat(c.querySelector('.seen')?.style.width || 0)), c.querySelector('.next')?.textContent || '', c.querySelector('.state')?.textContent || ''].join('|')).join(','));
        };
        """;

    protected async Task<SamplePage> Open(string sample, string id, string url, string before, CancellationToken end)
    {
        var page = await edge.Open(sample, end);
        await page.AddScript(Cards + before);
        await page.AddScript(AppScripts.Of(id, AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go(url);
        return page;
    }
    protected static string Series(string id) => $$"""sessionStorage.setItem('vibecast-tv', JSON.stringify({ trail: [{ screen: 'home' }], now: { screen: 'series', arg: { id: {{id}}, title: 'Sample Series' } } }));""";

    /// <summary>Crunchyroll has a place for each dub, and tells which episode it would go on with.</summary>
    protected const string Heads = """
        const heads = { E21: [1400, true], E22: [1300, false], E23EN: [700, false] }, real = window.fetch;
        window.sent = [];
        window.fetch = async (what, o) => {
            const u = new URL(what?.url || what, location.href), answer = data => new Response(JSON.stringify({ data }));
            if (/playheads/.test(u.pathname)) { sent.push(o?.method || 'GET'); return answer(u.searchParams.get('content_ids').split(',').filter(i => heads[i]).map(i => ({ content_id: i, playhead: heads[i][0], fully_watched: heads[i][1], last_modified: '2026-12-01T00:00:00Z' }))); }
            if (/up_next/.test(u.pathname)) return answer([{ playhead: 700, fully_watched: false, never_watched: !!window.unseen, panel: { id: 'E23EN', type: 'episode', episode_metadata: { series_id: 'S1', season_id: 'B2EN' } } }]);
            return real(what, o);
        };
        """;
    protected static string? Theme(JsonElement d) => d.TryGetProperty("theme", out var t) ? t.GetString() : null;
    protected static bool Is(JsonElement d, string title) => d.TryGetProperty("title", out var t) && t.GetString() == title;
}

/// <summary>What the assistant can ask of the player of YouTube and Twitch, and choose there.</summary>
public class ControlsTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task YouTubeTellsItsQualityAndTakesABetterOne()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var page = await Open("youtube-film", "youtube", "https://www.youtube.com/watch?v=sample00001", "", end.Token);
        await page.Wait("!!window.__vibecastTv?.controls && !!window.__vibecastWatch && !!document.querySelector('#movie_player')");
        await page.Evaluate("""
            window.set = [], window.rate = 1, window.subs = false;
            const tracks = [{ languageCode: 'en', kind: '', displayName: 'English', name: { simpleText: 'English' } }];
            Object.assign(document.querySelector('#movie_player'), {
                getPlayerState: () => 1, getDuration: () => 600, getPlaybackQualityLabel: () => '480p',
                getAvailableQualityData: () => [{ quality: 'hd2160', qualityLabel: '2160p60 HDR', isPlayable: true }, { quality: 'hd1080', qualityLabel: '1080p Premium', isPlayable: false }, { quality: 'large', qualityLabel: '480p', isPlayable: true }],
                setPlaybackQualityRange: (a, b) => set.push([a, b]), getPlaybackRate: () => rate, getAvailablePlaybackRates: () => [1, 1.5], setPlaybackRate: r => rate = r,
                getOption: (_, what) => what === 'tracklist' ? tracks : null, isSubtitlesOn: () => subs, setOption() {},
                toggleSubtitles() { subs = !subs; }, toggleSubtitlesOn() { subs = true; fetch('https://www.youtube.com/api/timedtext?v=sample00001&pot=abc'); },
            }), 0
            """);
        const string told = "JSON.stringify(__vibecastTv.controls().choices.map(c => [c.name, c.now, ...c.options]))";
        await page.Wait($"{told}.includes('Quality')");
        var all = JsonSerializer.Deserialize<string>(await page.Evaluate(told))!;
        Assert.Contains("""["Quality","Auto (480p)","Auto","2160p60 HDR","480p"]""", all);
        Assert.Contains("""["Speed","Normal","Normal","1.5×"]""", all.Replace("\u00D7", "×"));
        Assert.Contains("""["Subtitles","Off","Off",""", all);
        Assert.Equal("true", await page.Evaluate("__vibecastTv.choose('Quality', '2160p60 HDR') && JSON.stringify(set) === '[[\"hd2160\",\"hd2160\"]]' && __vibecastTv.controls().choices.find(c => c.name === 'Quality').now === '2160p60 HDR'"));
        Assert.Equal("false", await page.Evaluate("__vibecastTv.choose('Quality', '1080p Premium') || __vibecastTv.choose('Toaster', 'On')"));
        Assert.Equal("true", await page.Evaluate("__vibecastTv.controls().facts.some(f => f.name === 'Quality' && f.value === '480p')"));
        Assert.Empty(page.Errors);
    }
}

public class ScriptNameTests
{
    /// <summary>JavaScript lets a second function of the same name take the place of the first without a word.</summary>
    [Fact]
    public void NoFunctionIsReplacedByAnotherOfItsName()
    {
        foreach (var file in new[] { "tv.js", "watch.js", "youtube.js", "twitch.js", "crunchyroll.js", "netflix.js" })
            Assert.Empty(System.Text.RegularExpressions.Regex.Matches(AppScreenTests.Read(file), @"^  (?:async )?function\*? (\w+)\(", System.Text.RegularExpressions.RegexOptions.Multiline).GroupBy(m => m.Groups[1].Value).Where(g => g.Count() > 1).Select(g => $"{file}: {g.Key}"));
    }
}

/// <summary>Twitch has its choices of quality in a menu of its player, which is opened and closed for it.</summary>
public class TwitchQualityTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task TheQualityIsReadAndChosen()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var page = await Open("twitch", "twitch", "https://www.twitch.tv/", "", end.Token);
        await page.Wait("!!window.__vibecastTv?.controls");
        await page.Evaluate("""
            (() => {
                window.level = 'Auto';
                const button = document.body.appendChild(document.createElement('button')); button.dataset.aTarget = 'player-settings-button';
                button.onclick = () => {
                    const open = document.querySelector('[data-a-target="player-settings-menu"]');
                    if (open) { open.remove(); return; }
                    const menu = document.body.appendChild(document.createElement('div')); menu.dataset.aTarget = 'player-settings-menu';
                    const item = menu.appendChild(document.createElement('button')); item.dataset.aTarget = 'player-settings-menu-item-quality'; item.textContent = 'Quality';
                    item.onclick = () => { menu.innerHTML = ''; for (const name of ['Auto', '1080p60 (Source)', '480p']) {
                        const o = menu.appendChild(document.createElement('div')), i = document.createElement('input'); o.dataset.aTarget = 'player-settings-submenu-quality-option'; o.textContent = name;
                        i.type = 'radio'; i.checked = name === level; i.onclick = () => window.level = name; o.append(i);
                    } };
                };
            })(), 0
            """);
        await page.Evaluate("__vibecastTv.controls().then(c => window.told = JSON.stringify(c.choices)), 0");
        await page.Wait("window.told === '[{\"name\":\"Quality\",\"now\":\"Auto\",\"options\":[\"Auto\",\"1080p60 (Source)\",\"480p\"]}]'");
        await page.Wait("!document.querySelector('[data-a-target=\"player-settings-menu\"]')");
        await page.Evaluate("__vibecastTv.choose('Quality', '1080p60 (Source)').then(r => window.done = r), 0");
        await page.Wait("window.done === true && level === '1080p60 (Source)' && !document.querySelector('[data-a-target=\"player-settings-menu\"]')");
        await page.Evaluate("__vibecastTv.choose('Quality', '8K').then(r => window.no = r), 0");
        await page.Wait("window.no === false");
        Assert.Empty(page.Errors);
    }
}

/// <summary>What was said until now, for questions about a film.</summary>
public class SaidTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task LinesOnTheScreenAreRemembered()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var page = await Open("youtube-film", "youtube", "https://www.youtube.com/watch?v=sample00001",
            $"{AppScreenTests.Read("subtitles.js")}\nwindow.__vibecastSubtitles('', null, {JsonSerializer.Serialize(SubtitleStyle.Words("youtube"))});\n{AppScreenTests.Read("captions.js")}\n", end.Token);
        await page.Wait("!!window.__vibecastTv?.now && !!document.querySelector('#movie_player')");
        await page.Evaluate("Object.assign(document.querySelector('#movie_player'), { getPlayerState: () => 1, getDuration: () => 600 }), 0");
        await page.Wait("window.__vibecastTv?.now?.()?.title === 'Sample One' && window.__vibecastTv.now().by === 'Sample'");
        const string said = "JSON.stringify(window.__vibecastSubtitles.said())";
        Assert.Equal("""{"whole":false,"lines":[]}""", JsonSerializer.Deserialize<string>(await page.Evaluate(said)));
        await page.Evaluate("window.line = t => { document.querySelector('#line')?.remove(); if (t) { const e = document.createElement('div'); e.id = 'line'; e.innerHTML = '<span class=\"ytp-caption-segment\"></span>'; e.firstChild.textContent = t; document.body.append(e); } }, line('Who is'), 0");
        await page.Wait($"{said} === '{{\"whole\":false,\"lines\":[[20,\"Who is\"]]}}'");
        await page.Evaluate("line('Who is there?'), 0"); // Written word by word.
        await page.Wait($"{said} === '{{\"whole\":false,\"lines\":[[20,\"Who is there?\"]]}}'");
        await page.Evaluate("sample.now = 300, line('Much later'), 0");
        await page.Wait($"{said}.includes('Much later')");
        await page.Evaluate("sample.now = 100, line('In between'), 0"); // Somebody went back, so what came later is not told.
        await page.Wait($"{said} === '{{\"whole\":false,\"lines\":[[20,\"Who is there?\"],[100,\"In between\"]]}}'");

        // Files that VibeCast draws itself have all of it.
        await page.Evaluate("""
            (async () => {
                const files = { a: 'WEBVTT\n\n00:01.000 --> 00:02.000\nFirst\n\n00:50.000 --> 00:52.000\nLast', b: '[Script Info]\n[Events]\nFormat: Start, End, Style, Text\nDialogue: 0:00:03.00,0:00:04.00,D,{\\i1}Second,\\Nstill\nDialogue: 0:00:03.00,0:00:04.00,D,{\\p1}m 0 0' };
                window.fetch = async u => new Response(files[u]);
                const c = vibecastCaptions({ film: () => null });
                await c.show([{ url: 'a', format: 'vtt' }, { url: 'b', format: 'ass' }]);
                window.told = JSON.stringify(c.until(10));
            })(), 0
            """);
        await page.Wait("window.told === '[[1,\"First\"],[3,\"Second, still\"]]'");
        Assert.Empty(page.Errors);
    }
}

/// <summary>The comments beside a YouTube film.</summary>
public class YouTubeCommentTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>Twenty comments to a page, in two orders. The first is pinned, by the creator and long, the second has a heart and a picture of the channel in its words.</summary>
    private const string Comments = """
        (() => {
            window.asked = [];
            const token = t => ({ continuationItemRenderer: { continuationEndpoint: { continuationCommand: { token: t } } } });
            const page = (from, count, more, header) => {
                const mutations = [], continuationItems = header ? [header] : [];
                for (let i = 0; i < count; i++) {
                    const id = from + i, first = id === 'top0', loved = id === 'top1';
                    const content = first ? { content: 'A long story. '.repeat(60) } : loved ? { content: '\u00a0Hi :wave: you', attachmentRuns: [{ startIndex: 4, length: 6, element: { type: { imageType: { image: { sources: [{ url: '/wave=w24-h24' }] } } } } }] } : { content: 'Words of ' + id };
                    mutations.push({ payload: { commentEntityPayload: { key: id, properties: { content, publishedTime: '1 day ago', toolbarStateKey: 'state-' + id }, author: { displayName: '@' + id, isCreator: first }, toolbar: { likeCountNotliked: '5', replyCount: first ? '2' : '0' } } } },
                        { payload: { engagementToolbarStateEntityPayload: { key: 'state-' + id, heartState: loved ? 'TOOLBAR_HEART_STATE_HEARTED' : 'TOOLBAR_HEART_STATE_UNHEARTED' } } });
                    continuationItems.push({ commentThreadRenderer: { commentViewModel: { commentViewModel: { commentKey: id, ...(first && { pinnedText: 'Pinned by @top0' }) } }, ...(first && { replies: { commentRepliesRenderer: { subThreads: [token('replies')] } } }) } });
                }
                if (more) continuationItems.push(token(more));
                return { frameworkUpdates: { entityBatchUpdate: { mutations } }, onResponseReceivedEndpoints: [{ reloadContinuationItemsCommand: { continuationItems } }] };
            };
            const order = (title, selected, token) => ({ title, selected, serviceEndpoint: { continuationCommand: { token } } });
            const header = { commentsHeaderRenderer: { commentsCount: { simpleText: '41' }, sortMenu: { sortFilterSubMenuRenderer: { subMenuItems: [order('Top', true, 'top'), order('Newest', false, 'new')] } } } };
            const pages = { top: () => page('top', 20, 'top-more', header), 'top-more': () => page('more', 20, '', null), new: () => page('new', 20, '', header), replies: () => page('reply', 2, '', null) };
            window.fetch = async (what, o) => {
                const { continuation } = JSON.parse(o.body);
                asked.push(continuation || 'film');
                return new Response(JSON.stringify(continuation ? pages[continuation]() : { contents: { list: [{ itemSectionRenderer: { sectionIdentifier: 'comment-item-section', contents: [token('top')] } }] } }));
            };
            window.inside = () => [...document.querySelectorAll('*')].find(e => e.shadowRoot?.querySelector('.panel')).shadowRoot;
            window.say = () => JSON.parse(window.__vibecastWatch.describe());
            // The frame lies around the chosen one once it has come to rest.
            window.framed = () => { const [a, b, c] = ['.frame.head', '.frame.foot', '.item.on'].map(q => inside().querySelector(q)?.getBoundingClientRect()); return !!c && Math.abs(a.top - c.top) < 2 && Math.abs(b.bottom - c.bottom) < 2 && Math.abs(a.left - c.left) < 2; };
        })(), 0
        """;

    private async Task<SamplePage> Opened(CancellationToken end)
    {
        var page = await Open("youtube-film", "youtube", "https://www.youtube.com/watch?v=sample00001", "", end);
        await page.Wait("window.__vibecastWatch && JSON.parse(window.__vibecastWatch.describe()).active");
        await page.Evaluate(Comments);
        await page.Press("ArrowDown", 40);
        await page.Wait("asked.join() === 'film,top'"); // With the buttons, before anybody opens them.
        await page.Press("ArrowRight", 39);
        await page.Press("Enter", 13);
        await page.Wait("say().tab === 'comments' && say().items === 21 && say().chosen === 1 && framed()");
        return page;
    }

    [Fact]
    public async Task RepliesOpenBelowTheirCommentAndBackFoldsThem()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var page = await Opened(end.Token);
        Assert.Equal("true", await page.Evaluate("asked.join() === 'film,top'")); // Asked for once.
        await page.Wait("inside().querySelector('.item.on .pin')?.textContent === 'Pinned' && inside().querySelector('.item.on .maker').textContent === '@top0' && inside().querySelector('.item.on .act').textContent === 'Read more · 2 replies'");
        await page.Wait("inside().querySelectorAll('.heart').length === 1 && inside().querySelectorAll('.pin').length === 1");
        await page.Wait("(() => { const w = inside().querySelectorAll('.comment .words')[1]; return w.textContent === 'Hi  you' && w.querySelector('img').src.endsWith('/wave=w72-h72'); })()");
        await page.Press("Enter", 13);
        await page.Wait("say().items === 23 && say().chosen === 1 && inside().querySelector('.item.on .act').textContent === 'Hide replies' && !inside().querySelector('.ghost.reply') && framed()");
        for (var i = 0; i < 12 && await page.Evaluate("say().text.startsWith('@reply1')") != "true"; i++) await page.Press("ArrowDown", 40); // The long words first.
        await page.Wait("say().text.startsWith('@reply1') && framed()");
        await page.Evaluate("dispatchEvent(new CustomEvent('vibecast', { detail: 'back', cancelable: true }))");
        await page.Wait("say().mode === 'panel' && say().items === 21 && say().chosen === 1 && inside().querySelector('.item.on .act').textContent.includes('Read more') && !inside().querySelector('.gone') && framed()");
        await page.Evaluate("dispatchEvent(new CustomEvent('vibecast', { detail: 'back', cancelable: true }))");
        await page.Wait("say().mode === ''");
        Assert.Empty(page.Errors);
    }

    /// <summary>Newest and back to Top, which is still there with all that was loaded, and the next page comes before the end.</summary>
    [Fact]
    public async Task TheOrderChangesAndMoreCommentsCome()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var page = await Opened(end.Token);
        for (var i = 0; i < 25 && await page.Evaluate("say().chosen >= 15") != "true"; i++) await page.Press("ArrowDown", 40);
        await page.Wait("say().items === 41 && say().chosen === 15 && !inside().querySelector('.ghost')");
        await page.Evaluate("inside().querySelector('.order').click(), 0");
        await page.Wait("say().items === 21 && say().chosen === 0 && inside().querySelector('.orders .now').textContent === 'Newest' && inside().querySelectorAll('.comment')[0].textContent.includes('@new0') && framed()");
        await page.Press("Enter", 13);
        await page.Wait("say().items === 41 && inside().querySelector('.orders .now').textContent === 'Top' && inside().querySelectorAll('.comment')[0].textContent.includes('@top0')");
        Assert.Equal("\"film,top,top-more,new\"", await page.Evaluate("asked.join()"));
        // The mouse chooses what it is over, without moving the list.
        await page.Move(1300, 300);
        await page.Move(1310, 310);
        await page.Wait("say().chosen > 0 && say().scroll === 0 && framed()");
        Assert.Empty(page.Errors);
    }
}

/// <summary>The round buttons over a YouTube film.</summary>
public class YouTubeButtonTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>VibeCast's own volume has a button with its level, which asks VibeCast for the slider. While a receiver has the volume there is none.</summary>
    [Fact]
    public async Task TheVolumeIsAmongTheButtons()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var page = await Open("youtube-film", "youtube", "https://www.youtube.com/watch?v=sample00001", "", end.Token);
        const string say = "JSON.parse(window.__vibecastWatch.describe())", level = "[...document.querySelectorAll('*')].find(e => e.shadowRoot?.querySelector('.under')).shadowRoot.querySelector('.level')";
        await page.Wait($"window.__vibecastWatch && {say}.active");
        await page.Evaluate("window.asked = [], ((window.chrome ??= {}).webview ??= {}).postMessage = m => { if (m.vibecast === 'volume') asked.push(m); }, 0");
        await page.Evaluate("window.__vibecastVolume = '80%', dispatchEvent(new Event('vibecastvolume')), 0");
        await page.Press("ArrowDown", 40);
        for (var i = 0; i < 4; i++) await page.Press("ArrowRight", 39);
        await page.Wait($"{say}.button === 'volume' && {level}.querySelector('.value').textContent === '80%'");
        await page.Press("Enter", 13);
        await page.Wait("asked.length === 1 && asked[0].x > 0 && asked[0].y > .5");
        await page.Evaluate("window.__vibecastVolume = 'Muted', dispatchEvent(new Event('vibecastvolume')), 0");
        await page.Wait($"{level}.querySelector('.value').textContent === 'Muted'");
        await page.Evaluate($"{level}.dispatchEvent(new WheelEvent('wheel', {{ deltaY: 100, cancelable: true }})), 0");
        await page.Wait("asked.length === 2 && asked[1].way === -1");
        await page.Evaluate("window.__vibecastVolume = null, dispatchEvent(new Event('vibecastvolume')), 0");
        await page.Wait($"!{level}.offsetWidth");
        Assert.Empty(page.Errors);
    }

    /// <summary>Start over and Up next are side by side, and so are Like and Dislike. Right goes through them as they stand on the screen, and Left back.</summary>
    [Fact]
    public async Task WhatBelongsTogetherIsSideBySide()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var page = await Open("youtube-film", "youtube", "https://www.youtube.com/watch?v=sample00001", "", end.Token);
        const string say = "JSON.parse(window.__vibecastWatch.describe())";
        // The chosen button as it is drawn: its name, and how many of the others are further left.
        const string drawn = "(() => { const all = [...[...document.querySelectorAll('*')].find(e => e.shadowRoot?.querySelector('.under')).shadowRoot.querySelectorAll('.under .button')].filter(e => e.offsetWidth), on = all.find(e => e.matches('.on')); return on ? all.filter(e => e.offsetLeft < on.offsetLeft).length : -1; })()";
        await page.Wait($"window.__vibecastWatch && {say}.active");
        await page.Evaluate("window.fronts = [], ((window.chrome ??= {}).webview ??= {}).postMessage = m => { if (m.vibecast === 'front') fronts.push(m); }, 0");
        await page.Press("ArrowDown", 40);
        string[] order = ["play", "comments", "subtitles", "settings", "restart", "next", "like", "dislike", "more", "details"];
        for (var i = 0; i < order.Length; i++)
        {
            if (i > 0) await page.Press("ArrowRight", 39);
            await page.Wait($"{say}.button === '{order[i]}' && {drawn} === {i}");
        }
        // The characters of a party let every one of them through, right where it is.
        await page.Wait("""
            (() => {
                const all = [...[...document.querySelectorAll('*')].find(e => e.shadowRoot?.querySelector('.under')).shadowRoot.querySelectorAll('.under .button')].filter(e => e.offsetWidth).map(e => e.getBoundingClientRect());
                const told = fronts.at(-1)?.shapes || [], at = told.filter((_, i) => i % 5 === 0).map((x, i) => [x, told[i * 5 + 1]]);
                return all.length === 10 && all.every(r => at.some(([x, y]) => Math.abs(x - r.left / innerWidth) < .001 && Math.abs(y - r.top / innerHeight) < .001));
            })()
            """);
        for (var i = order.Length - 2; i >= 0; i--)
        {
            await page.Press("ArrowLeft", 37);
            await page.Wait($"{say}.button === '{order[i]}' && {drawn} === {i}");
        }
        Assert.Empty(page.Errors);
    }
}

/// <summary>The bar over a video goes out of sight while the emojis of a party are up, and nothing of it can be clicked then.</summary>
public class QuietBarTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public Task TheBarIsAwayWhileTheEmojisAreUp() => SamplePage.Each([("youtube-film", "https://www.youtube.com/watch?v=sample00001"), ("crunchyroll-film", "https://www.crunchyroll.com/")], async (id, at) =>
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var page = await Open(id, id.Split('-')[0], at, "window.roots = []; const plainly = Element.prototype.attachShadow; Element.prototype.attachShadow = function (o) { const r = plainly.call(this, o); roots.push(r); return r; };", end.Token);
        // What WebHost.Quiet runs.
        var set = System.Text.RegularExpressions.Regex.Matches(AppScreenTests.Read("WebApps.cs"), "[?:] \"(for \\(const [^\"]*--vibecast-bar-seen[^\"]*)\"").Select(m => m.Groups[1].Value).ToArray();
        Assert.Equal(2, set.Length);
        await page.Evaluate("""
            // It is only put on the page once there is something to show.
            window.bar = () => { const r = roots.find(r => r.host.localName === 'vibecast-watch'); if (r && !r.host.isConnected) document.documentElement.append(r.host); return r?.querySelector('.bar'); };
            window.seen = () => { const s = getComputedStyle(bar()); return s.opacity + ' ' + s.visibility; };
            0
            """);
        await page.Wait("bar()");
        await page.Wait("bar().classList.add('in'), seen() === '1 visible'");
        await page.Evaluate(set[0]);
        await page.Wait("bar().classList.add('in'), seen() === '0 hidden'");
        await page.Evaluate(set[1]);
        await page.Wait("bar().classList.add('in'), seen() === '1 visible'");
        Assert.Empty(page.Errors);
    });
}

/// <summary>The other half of <see cref="YouTubeJumpTests"/>, beside it.</summary>
public class YouTubeJumpAwayTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>Back puts the offer away, and skipping back makes none. It stays in sight beside the bar, but OK pauses.</summary>
    [Fact]
    public async Task TheOfferToJumpAheadCanBePutAway()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var page = await Open("youtube-film", "youtube", "https://www.youtube.com/watch?v=sample00001", "", end.Token);
        const string say = "JSON.parse(window.__vibecastWatch.describe())";
        await page.Wait($"window.__vibecastWatch && {say}.active");
        await page.Evaluate("sample.now = 60");
        await page.Press("ArrowRight", 39);
        await page.Wait($"{say}.jump === 'Jump ahead, chosen'");
        await page.Evaluate("dispatchEvent(new CustomEvent('vibecast', { detail: 'back', cancelable: true }))");
        await page.Wait($"{say}.jump === '' && {say}.mode === ''");
        await page.Wait($"{say}.goal === null");
        await page.Press("ArrowLeft", 37);
        await page.Wait($"{say}.jump === 'Jump ahead'");
        await page.Press("Enter", 13);
        await page.Wait("sample.paused && sample.now < 100");
        Assert.Empty(page.Errors);
    }
}

/// <summary>What was watched, how far, and which episode comes next, as each service tells it.</summary>
public class YouTubeJumpTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>After skipping forward in a part that most people skip, OK makes YouTube's own jump. Otherwise OK pauses, as always.</summary>
    [Fact]
    public async Task YouTubeOffersToJumpAhead()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var page = await Open("youtube-film", "youtube", "https://www.youtube.com/watch?v=sample00001", "", end.Token);
        const string say = "JSON.parse(window.__vibecastWatch.describe())";
        await page.Wait($"window.__vibecastWatch && {say}.active");
        await page.Press("ArrowRight", 39); // To 0:30, before that part.
        await page.Wait($"{say}.title === 'Sample One' && {say}.goal === null && sample.now === 30");
        Assert.Equal("\"\"", await page.Evaluate($"{say}.jump"));
        await page.Press("Enter", 13);
        await page.Wait("sample.paused");
        await page.Press("Enter", 13);
        await page.Wait("!sample.paused");

        await page.Wait($"{say}.goal === null");
        await page.Evaluate("sample.now = 50");
        await page.Press("ArrowRight", 39);
        await page.Wait($"{say}.jump === 'Jump ahead, chosen'");
        await page.Press("Enter", 13);
        await page.Wait($"sample.now === 149 && {say}.jump === '' && {say}.toast === 'Jumping ahead'");
        Assert.Equal("false", await page.Evaluate("sample.paused"));
        Assert.Empty(page.Errors);
    }
}

/// <summary>What was watched, how far, and which episode comes next, as each service tells it.</summary>
public class AppProgressTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task ASeriesOpensAtTheNextEpisode()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("crunchyroll-film", "crunchyroll", "https://www.crunchyroll.com/", Heads + Series("'S1'"), end.Token);
        await page.Until(d => NetflixScreenTestsShared.IsOpen(d, "series") && d.TryGetProperty("title", out var t) && t.GetString() == "Third", "the series at the episode that comes next");
        await page.Wait("cards().length === 2");
        Assert.Equal("[\"=Early|0||\",\"2 of 3 watched=First|watched||Watched,Second|watched||Watched,Third|50|Continue|12 min left\"]", await page.Evaluate("cards().map(r => r.replace(/ \\u00b7 /g, ''))"));
        Assert.Equal("true", await page.Evaluate("sent.length > 0 && sent.every(m => m === 'GET')"));
        Assert.Empty(page.Errors);
    }

    /// <summary>Every theme shows the same episodes with their marks, and changing it while the page is there keeps the place.</summary>
    [Fact]
    public async Task TheThemesOfASeriesKeepThePlaceAndTheMarks()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("crunchyroll-film", "crunchyroll", "https://www.crunchyroll.com/", Heads + Series("'S1'") + "window.root = () => document.querySelector('vibecast-tv')?.shadowRoot; window.box = s => { const r = root().querySelector(s).getBoundingClientRect(); return [r.x, r.y, r.width, r.height].map(Math.round); };", end.Token);
        await page.Until(d => NetflixScreenTestsShared.IsOpen(d, "series") && d.TryGetProperty("title", out var t) && t.GetString() == "Third" && Theme(d) == "scene", "the series in the usual theme");
        foreach (var theme in new[] { "list", "manga", "poster", "classic", "scene" })
        {
            await page.Evaluate($"window.__vibecastTitleTheme = '{theme}'; __vibecastTv.rethemed()");
            await page.Until(d => Theme(d) == (theme == "classic" ? "" : theme) && d.GetProperty("title").GetString() == "Third", theme + " at the same episode");
            await page.Wait("cards().at(-1).replace(/ \u00b7 /g, '') === '2 of 3 watched=First|watched||Watched,Second|watched||Watched,Third|50|Continue|12 min left'");
            // The chosen one is on the screen, in the middle of its own card and not under anything.
            await page.Wait("(() => { const c = root().querySelector('.card.on .pic').getBoundingClientRect(), e = root().elementFromPoint(c.x + c.width / 2, c.y + c.height / 2); return c.x > 100 && c.right <= innerWidth && c.bottom <= innerHeight && c.width > 200 && !!e?.closest('.card.on, .stage, .marks'); })()");
        }
        Assert.Empty(page.Errors);
    }

    /// <summary>With the episodes below each other, Up and Down go through them and on into the next season. Left and Right change the season.</summary>
    [Fact]
    public async Task TheEpisodeListIsWalkedUpAndDown()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("crunchyroll-film", "crunchyroll", "https://www.crunchyroll.com/", "window.__vibecastTitleTheme = 'list';" + Heads + Series("'S1'"), end.Token);
        await page.Until(d => Is(d, "Third") && Theme(d) == "list", "the list at the episode that comes next");
        foreach (var (key, code, title) in new[] { ("ArrowUp", 38, "Second"), ("ArrowUp", 38, "First"), ("ArrowUp", 38, "Early"), ("ArrowDown", 40, "First"), ("ArrowLeft", 37, "Early"), ("ArrowRight", 39, "First") })
        {
            await page.Press(key, code);
            await page.Until(d => Is(d, title), $"{title} after {key}");
        }
        await page.Press("ArrowLeft", 37);
        await page.Press("ArrowLeft", 37);
        await page.Until(d => d.GetProperty("zone").GetString() == "rail", "the menu left of the first season");
        Assert.Empty(page.Errors);
    }

    /// <summary>The panels of a manga page hold still under a mouse, or the chosen one would run away from it.</summary>
    [Fact]
    public async Task ThePanelsHoldStillUnderAMouse()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("crunchyroll-film", "crunchyroll", "https://www.crunchyroll.com/", "window.__vibecastTitleTheme = 'manga';" + Heads + Series("'S1'") + """
            window.at = i => { const c = [...document.querySelector('vibecast-tv').shadowRoot.querySelectorAll('.row.on .card, .row:not(.aside) .card')][i].getBoundingClientRect(); return JSON.stringify([c.x, c.y, c.width, c.height].map(Math.round)); };
            """, end.Token);
        await page.Until(d => Is(d, "Third") && Theme(d) == "manga", "the page at the episode that comes next");
        await Task.Delay(600, end.Token); // The panels have come to their places.
        var before = await page.Evaluate("[0, 1, 2].map(at)");
        var spot = JsonSerializer.Deserialize<int[]>(JsonSerializer.Deserialize<string[]>(before)![0])!;
        await page.Move(spot[0] + 40, spot[1] + 60);
        await page.Move(spot[0] + 60, spot[1] + 70);
        await page.Until(d => Is(d, "First"), "the panel under the mouse");
        await Task.Delay(600, end.Token);
        Assert.Equal(before, await page.Evaluate("[0, 1, 2].map(at)"));
        Assert.Empty(page.Errors);
    }

    /// <summary>A series that was never begun starts at its first episode, without a mark.</summary>
    [Fact]
    public async Task ANewSeriesStartsAtItsBeginning()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("crunchyroll-film", "crunchyroll", "https://www.crunchyroll.com/", "window.unseen = true;" + Heads.Replace("E21: [1400, true], E22: [1300, false], E23EN: [700, false]", "") + Series("'S1'"), end.Token);
        await page.Until(d => NetflixScreenTestsShared.IsOpen(d, "series") && AppScreenTests.Filled(d) == 2, "the series");
        Assert.Equal("[\"=Early|0||\",\"=First|0||,Second|0||,Third|0||\"]", await page.Evaluate("cards()"));
        Assert.Equal("\"Early\"", await page.Evaluate("JSON.parse(__vibecastTv.describe()).title"));
        Assert.Empty(page.Errors);
    }

    /// <summary>Netflix only keeps places. One in the credits is the end, and those can be long.</summary>
    [Fact]
    public async Task NetflixCreditsAreTheEnd()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("netflix-film", "netflix", "https://www.netflix.com/browse", """
            const real = window.fetch, at = { 521: 2350, 522: 1200 };
            window.fetch = async (what, o) => {
                const r = await real(what, o), name = typeof o?.body === 'string' && JSON.parse(o.body).operationName;
                if (!/MiniModal|SeasonEpisodes/.test(name)) return r;
                const a = await r.json();
                for (const v of a.data.unifiedEntities || []) if (v.videoId === 50) v.currentEpisode = { videoId: 522, number: 2, title: 'Third', runtimeSec: 2600, bookmark: { position: 1200 }, parentSeason: { videoId: 52 } };
                for (const e of a.data.videos?.[0]?.episodes?.edges || []) Object.assign(e.node, { runtimeSec: 2600, bookmark: at[e.node.videoId] ? { position: at[e.node.videoId] } : null });
                return new Response(JSON.stringify(a));
            };
            """ + Series("50"), end.Token);
        await page.Until(d => NetflixScreenTestsShared.IsOpen(d, "series") && d.TryGetProperty("title", out var t) && t.GetString() == "Third", "the series at the episode that comes next");
        await page.Wait("cards().some(r => r.startsWith('1 of 3 watched=Second|watched||') && r.includes('Third|46|Continue|23 min left') && r.endsWith('Fourth|0||'))");
        Assert.Empty(page.Errors);
    }

    /// <summary>What a service's own cards show is on VibeCast's too, however the site draws it.</summary>
    [Theory, InlineData("hulu", "https://www.hulu.com/hub/home"), InlineData("disney", "https://www.disneyplus.com/home"), InlineData("max", "https://play.hbomax.com/"),
        InlineData("prime", "https://www.primevideo.com/storefront"), InlineData("appletv", "https://tv.apple.com/us/channel/apple-tv/tvs.sbd.4000")]
    public async Task TheMarksOfTheSiteAreKept(string id, string home)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(id, id, home, """
            new MutationObserver((_, o) => {
                const a = [...document.querySelectorAll('main a')];
                if (a.length < 4) return;
                o.disconnect();
                a[0].insertAdjacentHTML('beforeend', '<div role="progressbar" aria-valuenow="40" aria-valuemax="100"></div><span>1h 5m left</span>');
                a[1].insertAdjacentHTML('beforeend', '<div class="card-progress"><div style="width: 100%"><i style="width: 25%"></i></div></div>');
                a[2].insertAdjacentHTML('beforeend', '<progress value="99" max="100"></progress>');
            }).observe(document, { childList: true, subtree: true });
            """, end.Token);
        await page.Wait("cards().length >= 2");
        Assert.Matches("\\|40\\|\\|1 h 5 min left.*\\|25\\|\\|.*\\|watched\\|\\|Watched.*\\|0\\|\\|", await page.Evaluate("cards().join()"));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task YouTubeShowsWhatWasWatched()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("youtube", "youtube", "https://www.youtube.com/", "localStorage['vibecast-places'] = JSON.stringify({ sample00001: [750, 754, 1], sample00002: [100, 201, 1] });", end.Token);
        await page.Wait("cards()[0]?.startsWith('=Sample One|watched||Watched') && cards()[0].includes('Sample Two|50||2 min left')");
        Assert.Empty(page.Errors);
    }

    /// <summary>A past broadcast goes on where the account left it.</summary>
    [Fact]
    public async Task TwitchShowsHowFarABroadcastWas()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("twitch", "twitch", "https://www.twitch.tv/", """
            const real = window.fetch;
            window.fetch = async (what, o) => { const r = await real(what, o); return /viewingHistory/.test(o?.body) ? new Response((await r.text()).replace('"lengthSeconds"', '"self":{"viewingHistory":{"position":4069}},"lengthSeconds"')) : r; };
            sessionStorage.setItem('vibecast-tv', JSON.stringify({ trail: [], now: { screen: 'channel', arg: { id: 'sample5', title: 'Sample' } } }));
            """, end.Token);
        await page.Wait("cards()[0]?.startsWith('=Sample Broadcast|50||1 h 8 min left')");
        Assert.Empty(page.Errors);
    }
}

/// <summary>What the tests below share. They are in several classes, because classes run beside each other.</summary>
public abstract class NetflixScreenTestsShared(HeadlessEdge edge)
{
    protected readonly HeadlessEdge edge = edge;
    protected static string Read(string name) => AppScreenTests.Read(name);
    protected static int Filled(JsonElement d) => AppScreenTests.Filled(d);

    protected async Task<SamplePage> OpenShared(string before, string path, CancellationToken end)
    {
        var page = await edge.Open("netflix-profiles", end);
        await page.AddScript("window.__vibecastWatcher = { id: 'b', name: 'Ben' };" + before);
        await page.AddScript(AppScripts.Of("netflix", Read));
        await page.Go("https://www.netflix.com" + path);
        return page;
    }
    protected const string Asks = "document.querySelector('[data-uia=\"profile-gate-screen\"]')";

    // The controls as Netflix's player draws them over a film, with a button to skip the opening beside them, and a note of every moment they could be seen.
    protected const string Controls = """
        window.seenControls = [];
        window.shown = q => { const e = document.querySelector(q); return !!e && e.checkVisibility({ opacityProperty: true, visibilityProperty: true }); };
        const parts = ['.watch-video--back-container', '.watch-video--flag-container', '.watch-video--bottom-controls-container', '.watch-video--evidence-overlay-container', '[data-uia="watch-video-notification-play"]'];
        window.anyShown = () => parts.filter(shown);
        const add = () => {
          const w = document.querySelector('.watch-video');
          if (w && !w.querySelector('.watch-video--controls-container')) w.insertAdjacentHTML('beforeend', `<div class="watch-video--controls-container" style="position: fixed; inset: 0">
            <div class="watch-video--back-container"><button>Back</button></div><div class="watch-video--flag-container"><button>Flag</button></div>
            <div class="watch-video--skip-content"><button data-uia="player-skip-intro" onclick="window.skipped = true">Skip Intro</button></div>
            <div class="watch-video--bottom-controls-container"><div data-uia="controls-standard"><button>Pause</button></div></div></div>
            <div class="watch-video--evidence-overlay-container">Paused</div><div data-uia="watch-video-notification-play">Play</div>`);
        };
        new MutationObserver(add).observe(document, { childList: true, subtree: true });
        const each = () => { if (/^\/watch/.test(location.pathname)) seenControls.push(...anyShown()); requestAnimationFrame(each); };
        each();
        """;

    protected const string Player = """
        addEventListener('DOMContentLoaded', () => {
          const film = () => document.querySelector('.watch-video video');
          const api = { getMovieId: () => +location.pathname.split('/')[2], getCurrentTime: () => film().currentTime * 1000, getDuration: () => 3600000, isPaused: () => film().paused, play: () => film().play(), pause: () => film().pause(), seek: t => window.sought = t };
          netflix.appContext.state.playerApp = { getAPI: () => ({ videoPlayer: { getAllPlayerSessionIds: () => ['watch-1'], getVideoPlayerBySessionId: () => api } }) };
        });
        """;

    /// <summary>The second row is what was begun: a series, at the second episode of its second season.</summary>
    protected const string Begun = """
        // The highlight goes to the next episode only when that is known within three seconds. A busy PC gets more.
        const later = window.setTimeout, real = window.fetch;
        window.setTimeout = (f, t, ...a) => later(f, t === 3000 ? 15000 : t, ...a);
        window.fetch = async (what, o) => {
            const r = await real(what, o);
            if (!/MiniModal/.test(typeof o?.body === 'string' && JSON.parse(o.body).operationName)) return r;
            const a = await r.json();
            for (const v of a.data.unifiedEntities || []) if (v.videoId === 50) v.currentEpisode = { videoId: 522, number: 2, title: 'Third', runtimeSec: 2600, bookmark: { position: 1200 }, parentSeason: { videoId: 52 } };
            return new Response(JSON.stringify(a));
        };
        let site;
        Object.defineProperty(window, 'netflix', { get: () => site, set(v) {
            site = v;
            const line = v.reactContext.models.graphql.data['Page:1']['sections({"first":8})'].edges[1].node.entities;
            line.edges = line.edges.filter(e => e.node.unifiedEntity.videoId === 50);
            line.edges[0].node.__typename = 'PinotContinueWatchingEntityTreatment';
        } });
        """;

    protected async Task<SamplePage> OpenNetflixFilm(string path, CancellationToken end, string before = "")
    {
        var page = await edge.Open("netflix-film", end);
        if (before.Length > 0) await page.AddScript(before);
        // What the app is told outlives the page here.
        await page.AddScript("(window.chrome ??= {}).webview = { postMessage: m => localStorage.setItem('told', (localStorage.getItem('told') || '') + JSON.stringify(m)), addEventListener() {} };");
        await page.AddScript(AppScripts.Of("netflix", Read));
        await page.AddScript(Read("remote.js"));
        await page.Go("https://www.netflix.com" + path);
        return page;
    }

    internal static bool IsOpen(JsonElement d, string screen) =>
        d.GetProperty("open").GetBoolean() && !d.GetProperty("busy").GetBoolean() && d.GetProperty("screen").GetString() == screen && d.TryGetProperty("title", out _);

    /// <summary>Opens the buttons over a playing film with Down, goes to one of them and presses it.</summary>
    internal static async Task Choose(SamplePage page, string button)
    {
        await page.Until(d => !d.GetProperty("open").GetBoolean() && !d.GetProperty("covering").GetBoolean(), "the film");
        await page.Wait("document.querySelector('video')?.currentTime > 0");
        // A button can have another name until the facts of the film are there. The buttons go by themselves when that takes long.
        JsonElement now;
        do
        {
            await page.Press("ArrowDown", 40);
            now = await page.Until(d => d.GetProperty("mode").GetString() == "bar", "the buttons");
            now = await page.Until(d => d.GetProperty("mode").GetString() != "bar" || d.GetProperty("labels").EnumerateArray().Any(l => l.GetString() == button), $"a button {button}");
        }
        while (now.GetProperty("mode").GetString() != "bar");
        for (var i = 0; i < 9 && now.GetProperty("button").GetString() != button; i++)
        {
            var before = now.GetProperty("button").GetString();
            Assert.DoesNotContain("Episodes", before);
            await page.Press("ArrowRight", 39);
            now = await page.Until(d => d.GetProperty("button").GetString() != before, $"a button after {before}, on the way to {button}");
        }
        Assert.Equal(button, now.GetProperty("button").GetString());
        await page.Press("Enter", 13);
    }
}

/// <summary>The same for what only Netflix does. In a class and an Edge of its own, so that it runs beside the others.</summary>
public class NetflixControlsTests(HeadlessEdge edge) : NetflixScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>The same volume button over the services that share their buttons.</summary>
    [Fact]
    public async Task TheVolumeIsAmongTheButtons()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/watch/1", end.Token, Controls + Player);
        await page.Wait("!!window.__vibecastTv");
        await page.Evaluate("window.asked = [], ((window.chrome ??= {}).webview ??= {}).postMessage = m => { if (m.vibecast === 'volume') asked.push(m); }, window.__vibecastVolume = '80%', dispatchEvent(new Event('vibecastvolume')), 0");
        await Choose(page, "80%Volume");
        await page.Wait("asked.length === 1 && asked[0].x > 0 && asked[0].y > .5");
        await page.Evaluate("window.__vibecastVolume = null, dispatchEvent(new Event('vibecastvolume')), 0");
        await page.Until(d => !d.GetProperty("buttons").EnumerateArray().Any(b => b.GetString() == "volume"), "no volume");
        Assert.Empty(page.Errors);
    }

    /// <summary>Netflix's own controls are never seen: not as a film starts, nor when it is paused, moved or followed by the next one.</summary>
    [Fact]
    public async Task NetflixControlsAreNeverSeen()
    {
        await SamplePage.Each([("from the screen", "/browse"), ("at once", "/watch/1")], Look);
        async Task Look(string _, string path)
        {
            using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await using var page = await OpenNetflixFilm(path, end.Token, Controls + Player);
            if (path == "/browse")
            {
                await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample One" && Filled(d) >= 2, "the screen");
                await page.Press("Enter", 13);
            }
            const string film = "document.querySelector('.watch-video video')";
            await page.Wait($"location.pathname === '/watch/1' && {film}?.currentTime > 0 && !__vibecastTv.covering && !document.querySelector('vibecast-tv:popover-open') && !!document.querySelector('.watch-video--controls-container')");
            Assert.Equal("[]", await page.Evaluate("[...new Set(seenControls)]"));
            // OK presses the button to skip the opening, which is in sight, and pauses once that is gone.
            Assert.Equal("true", await page.Evaluate("shown('[data-uia=\"player-skip-intro\"]')"));
            await page.Press("Enter", 13);
            await page.Wait($"window.skipped && !{film}.paused");
            await page.Evaluate("document.querySelector('.watch-video--skip-content').remove()");
            await page.Press("Enter", 13);
            await page.Wait($"{film}.paused");
            await page.Until(d => d.GetProperty("mode").GetString() == "line", "VibeCast's controls while it is paused");
            await page.Press("Enter", 13);
            await page.Wait($"!{film}.paused");
            await page.Press("ArrowRight", 39);
            await page.Wait("window.sought > 0");
            await page.Evaluate("history.replaceState({}, '', '/watch/2')");
            await Task.Delay(6500, end.Token); // Longer than a film that can't be controlled is given.
            Assert.Equal("[]", await page.Evaluate("[...new Set(seenControls)]"));
            Assert.Empty(page.Errors);
        }
    }
}

/// <summary>The way out of a film: the film itself shrinks into its card, and its picture takes over there.</summary>
public class LeavingAFilmTests(HeadlessEdge edge) : NetflixScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task TheFilmItselfShrinksIntoItsCard()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/browse", end.Token, Player);
        await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample One" && Filled(d) >= 2, "the screen");
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/1' && document.querySelector('.watch-video video')?.currentTime > 0 && !__vibecastTv.covering && !document.querySelector('vibecast-tv:popover-open')");
        await page.Evaluate("""
            window.film = document.querySelector('.watch-video video'), window.way = [], window.was = film.getAttribute('style'),
            setInterval(() => { if (film.matches(':popover-open')) { const r = film.getBoundingClientRect(), s = getComputedStyle(film); way.push([r.x, r.width, +s.opacity, film.paused, new DOMMatrix(s.transform).a, s.clipPath, location.pathname]); } }, 10), 0
            """);
        await page.Evaluate("__vibecast.back()");
        await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample One" && !d.GetProperty("leaving").GetBoolean(), "the screen again");
        await page.Wait("location.pathname === '/browse' && !film.matches(':popover-open')");
        Assert.True(await page.Evaluate("way.some(w => w[1] > 500 && w[1] < 1500 && w[2] === 1 && !w[3])") == "true", "it runs and is whole on the way: " + await page.Evaluate("way"));
        Assert.Equal("true", await page.Evaluate("way.every(w => w[6] === '/watch/1')")); // Its page stays until it is there.
        Assert.True(await page.Evaluate("way.at(-1)[1] < 700 && way.some(w => w[3] && w[2] > 0 && w[2] < 1)") == "true", await page.Evaluate("way.filter((w, i) => i % 6 === 0 || i > way.length - 3)")); // Its card's own picture comes in for the still one.
        // It ends exactly over its card.
        Assert.Equal("true", await page.Evaluate("""
            (() => {
              const c = [...document.querySelectorAll('*')].find(e => e.shadowRoot?.querySelector('.stage')).shadowRoot.querySelector('.card.on .pic').getBoundingClientRect(), [x, w, , , s, clip] = way.at(-1);
              const [cy, cx] = clip.match(/[\d.]+px/g).map(parseFloat);
              return Math.abs(x + cx * s - c.x) < 4 && Math.abs(w - 2 * cx * s - c.width) < 8 || JSON.stringify([c.x, c.width, way.at(-1)]);
            })()
            """));
        Assert.Equal("true", await page.Evaluate("film.getAttribute('style') === was && film.getAttribute('popover') === null"));
        Assert.Empty(page.Errors);
    }
}

/// <summary>The same for what only Netflix does. In a class and an Edge of its own, so that it runs beside the others.</summary>
public class NetflixOwnControlsTests(HeadlessEdge edge) : NetflixScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task NetflixShowsItsOwnQuestionForAPin()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("netflix-pin", end.Token);
        await page.AddScript(AppScripts.Of("netflix", Read));
        await page.Go("https://www.netflix.com/browse");
        await page.Wait("document.querySelector('input[type=tel]')");
        await page.Until(d => !d.GetProperty("open").GetBoolean(), "Netflix's question for the PIN");
    }

    /// <summary>A series that was begun goes on with its episode. Netflix would find that by itself, but a party has to know which one it is.</summary>
    [Fact]
    public async Task ASeriesGoesOnAsTheEpisodeItIsAt()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/browse", end.Token, Player + Begun);
        await page.Until(d => IsOpen(d, "home") && Filled(d) >= 2, "the screen");
        await page.Press("ArrowDown", 40);
        await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample Series", "the series");
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/522'");
        Assert.Contains("https://www.netflix.com/watch/522", await page.Evaluate("localStorage.told"));
        Assert.Empty(page.Errors);
    }

    /// <summary>
    /// Led by its own router from one film to another, Netflix changes the address and its player keeps the first. So a party opens the next one
    /// with a page of its own, and is told what really plays.
    /// </summary>
    [Fact]
    public async Task APartyReallyGoesOnToTheNextFilm()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        const string keeps = "const born = +location.pathname.split('/')[2] || 0;";
        await using var page = await OpenNetflixFilm("/watch/1", end.Token, keeps + Player.Replace("+location.pathname.split('/')[2]", "born"));
        const string runs = "document.querySelector('.watch-video video')?.currentTime > 0 && !__vibecastTv.covering", on = "__vibecastTv.now()?.url";
        await page.Wait($"{runs} && {on} === 'https://www.netflix.com/watch/1'");
        await page.Evaluate("netflix.appContext.state.history.pushState('/watch/2'), 0");
        await page.Wait($"location.pathname === '/watch/2' && {on} === 'https://www.netflix.com/watch/1'");
        await page.Evaluate("window.before = true, __vibecastTv.goOn({ url: 'https://www.netflix.com/watch/3?t=40', title: 'Sample Three' })");
        await page.Wait($"!window.before && {runs} && {on} === 'https://www.netflix.com/watch/3'");
        // The next episode is made ready while this one still plays.
        await page.Evaluate("(() => { const all = netflix.appContext.state.playerApp.getAPI().videoPlayer, one = all.getVideoPlayerBySessionId(); netflix.appContext.state.playerApp = { getAPI: () => ({ videoPlayer: { getAllPlayerSessionIds: () => ['watch-1', 'watch-2'], getVideoPlayerBySessionId: i => i === 'watch-1' ? one : { ...one, getMovieId: () => 9 } } }) }; })(), 0");
        Assert.Equal("\"https://www.netflix.com/watch/3\"", await page.Evaluate(on));
        Assert.Empty(page.Errors);
    }

    /// <summary>While the host has locked the party, Back stays with the film, and says so. After that it leaves as always.</summary>
    [Fact]
    public async Task BackStaysWithTheFilmOfALockedParty()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/watch/1", end.Token, Player);
        await page.Wait("document.querySelector('.watch-video video')?.currentTime > 0 && !__vibecastTv.covering && __vibecast.watching()");
        const string said = "(localStorage.told.match(/\"kept\"/g) || []).length";
        await page.Evaluate("window.polls = setInterval(() => __vibecast.kept(true), 200), __vibecast.kept(true), 0");
        for (var i = 1; i <= 2; i++)
        {
            await page.Evaluate("__vibecast.back()");
            await page.Wait($"{said} === {i}");
        }
        Assert.Equal("\"/watch/1 false\"", await page.Evaluate("location.pathname + ' ' + (localStorage.told.includes('\"back\"') || document.querySelector('.watch-video video').paused)"));
        await page.Evaluate("clearInterval(polls), __vibecast.kept(false), 0");
        await page.Evaluate("__vibecast.back()");
        await page.Wait("location.pathname !== '/watch/1' || localStorage.told.includes('\"back\"')");
        Assert.Equal("2", await page.Evaluate(said));
        Assert.Empty(page.Errors);
    }

    /// <summary>When Netflix changes its player, so that VibeCast can't control it, its own controls are there, and get the keys.</summary>
    [Fact]
    public async Task NetflixControlsComeBackWhenTheyAreNeeded()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/watch/1", end.Token, Controls);
        await page.Wait("anyShown().length >= 4");
        await page.Press("ArrowDown", 40);
        await page.Wait("document.activeElement?.matches('.watch-video button')");
        Assert.Equal("\"\"", await page.Evaluate("JSON.parse(__vibecastTv.describe()).mode"));
        // The player can be controlled again.
        await page.Evaluate(Player.Replace("addEventListener('DOMContentLoaded', () => {", "(() => {").Replace("\n});", "\n})();"));
        await page.Wait("anyShown().length === 0");
    }

    /// <summary>VibeCast can't control the player, and Netflix has no controls either. Every press still does something that is seen.</summary>
    [Theory]
    [InlineData("ArrowDown", 40)]
    [InlineData("ArrowRight", 39)]
    public async Task NoPressIsLostWithoutAnyControls(string key, int code)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/watch/1", end.Token);
        // Until VibeCast has given up on the player, its bar comes as always.
        await page.Until(d => !d.GetProperty("open").GetBoolean() && !d.GetProperty("covering").GetBoolean(), "the film");
        await page.Wait("document.querySelector('.watch-video video')?.currentTime > 6.5");
        await page.Press(key, code);
        var now = await page.Until(d => d.GetProperty("mode").GetString() == "bar", "the buttons");
        Assert.DoesNotContain(now.GetProperty("buttons").EnumerateArray(), b => b.GetString() is "subtitles" or "audio");
        await page.Press("Enter", 13);
        await page.Wait("document.querySelector('.watch-video video').paused");
        await page.Press("ArrowRight", 39);
        await page.Until(d => d.GetProperty("mode").GetString() == "bar" && d.GetProperty("button").GetString() != now.GetProperty("button").GetString(), "the next button");
        await page.Evaluate("__vibecast.back()");
        await page.Until(d => d.GetProperty("mode").GetString() == "", "the film alone");
        Assert.Empty(page.Errors);
    }

    /// <summary>A script that fails on its way leaves Netflix as it is.</summary>
    [Fact]
    public async Task NetflixControlsStayWhenTheScriptFails()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/watch/1", end.Token, Controls + "Object.defineProperty(window, '__vibecastTv', { value: undefined });");
        await page.Wait("document.querySelector('.watch-video--controls-container') && anyShown().length >= 4");
    }
}

/// <summary>The same for what only Netflix does. In a class and an Edge of its own, so that it runs beside the others.</summary>
public class NetflixProfileTests(HeadlessEdge edge) : NetflixScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>Netflix asks who is watching each time it opens. The profile is picked, and the screen does not make way for the question.</summary>
    [Fact]
    public async Task NetflixGoesPastTheQuestionWhoIsWatching()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("netflix-profiles", end.Token);
        await page.AddScript(AppScripts.Of("netflix", Read));
        await page.Go("https://www.netflix.com/browse");
        await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 2, "the screen in front of the question");
        await page.Wait("!document.querySelector('[data-uia=\"profile-gate-screen\"]')");
        Assert.Equal("[\"profile-selector+tile-SAMPLE\"]", await page.Evaluate("clicks"));
        await Task.Delay(700, end.Token); // It looks every 300 ms.
        await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 2, "the screen after the question");
        Assert.Empty(page.Errors);
    }

    /// <summary>Somebody who shares the sign-in chooses their Netflix profile once.</summary>
    [Fact]
    public async Task NetflixAsksSomebodyNewWhoTheyAre()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenShared("", "/browse", end.Token);
        await Task.Delay(2500, end.Token); // The tiles are awake by then, and nothing has been picked.
        Assert.Equal("[true,0]", await page.Evaluate($"[!!{Asks}, clicks.length]"));
        await page.Until(d => !d.GetProperty("open").GetBoolean(), "Netflix's own question");
        await page.Evaluate("document.querySelector('[data-uia$=\"+tile-OTHER\"]').click()");
        Assert.Equal("\"OTHER\"", await page.Evaluate("JSON.parse(localStorage.getItem('vibecast-watchers')).of.b.id"));
        Assert.Empty(page.Errors);
    }

    /// <summary>After that it is chosen for them, also when somebody else used Netflix last.</summary>
    [Fact]
    public async Task NetflixGoesOnAsWhoeverWatches()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenShared("localStorage.setItem('vibecast-netflix-last-profile', 'SAMPLE'); localStorage.vibecastBefore || localStorage.setItem('vibecast-watchers', JSON.stringify({ by: 'main', of: { main: { id: 'SAMPLE' }, b: { id: 'OTHER' } } })); localStorage.vibecastBefore = 1;", "/browse", end.Token);
        // In one look, since the page goes on after the click and then knows nothing of it.
        await page.Wait("JSON.stringify(window.clicks) === '[\"profile-selector+tile-OTHER\"]'");
    }

    /// <summary>A film from VibeCast's own home page waits until the profile is right.</summary>
    [Fact]
    public async Task NetflixChangesTheProfileBeforeAFilm()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenShared("", "/watch/1", end.Token);
        await page.Wait($"location.pathname === '/browse' && {Asks}");
        Assert.Equal("\"https://www.netflix.com/watch/1\"", await page.Evaluate("sessionStorage.getItem('vibecast-watcher-after')"));
    }

    /// <summary>What was kept of an older version of Netflix's site is refused. The screen then reads it anew, instead of staying empty.</summary>
    [Fact]
    public async Task NetflixGetsOverWhatIsOutOfDate()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("netflix", end.Token);
        await page.AddScript("""
            localStorage.setItem('vibecast-netflix', JSON.stringify({ src: 'https://assets.nflxext.com/akiraClient.js', ids: { MiniModalQuery: 'old', VideoDetailsModalSimilars: 'old' }, manner: { headers: {}, version: 1 } }));
            window.refused = 0;
            const real = window.fetch;
            window.fetch = (what, o) => /"id":"old"/.test(o?.body) ? (refused++, Promise.resolve(new Response('{"errors":[{"message":"PersistedQueryNotFound"}]}', { status: 400 }))) : real(what, o);
            """);
        await page.AddScript(AppScripts.Of("netflix", Read));
        await page.Go("https://www.netflix.com/browse");
        await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 2, "the screen with titles");
        Assert.Equal("true", await page.Evaluate("refused > 0"));
        Assert.Contains("mini-1", await page.Evaluate("localStorage.getItem('vibecast-netflix')"));
    }
}

/// <summary>The same for what only Netflix does. In a class and an Edge of its own, so that it runs beside the others.</summary>
public class NetflixScreenTests(HeadlessEdge edge) : NetflixScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task NetflixShowsTheSelectedTitlesMessageAboveItsSynopsis()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/browse", end.Token);
        await page.Until(d => IsOpen(d, "home") && Filled(d) >= 2, "the films and series");
        const string card = "document.querySelector('vibecast-tv').shadowRoot.querySelector('.card.on')";
        await page.Wait($$"""
            (() => {
              const more = {{card}}?.querySelector('.more'), note = more?.querySelector('.tagline');
              return note?.offsetHeight && note.textContent === "We think you're gonna love this" && more.lastChild.textContent === 'A sample film.';
            })()
            """);
        await page.Press("ArrowRight", 39);
        await page.Wait($"{card}?.querySelector('.tagline')?.textContent === 'Leaving soon'");
        await page.Press("ArrowDown", 40);
        await page.Wait($"{card} && !{card}.querySelector('.tagline')");
        Assert.Empty(page.Errors);
    }

    /// <summary>From an episode to its series, at that episode, and back to the screen where it was started.</summary>
    [Fact]
    public async Task NetflixGoesFromAnEpisodeToItsSeries()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/browse", end.Token, Player);
        await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 2, "the screen");
        // As if a row held an episode: the site's own router goes to it, and this screen stays below.
        await page.Evaluate("netflix.appContext.state.history.pushState('/watch/522')");
        await Choose(page, "Go to series");
        var there = await page.Until(d => IsOpen(d, "series") && d.GetProperty("title").GetString() == "Third", "the series at the episode that was on");
        Assert.Equal("Season 2:3", there.GetProperty("rows")[there.GetProperty("at").GetInt32()].GetString());
        Assert.Equal("\"/browse\"", await page.Evaluate("location.pathname"));

        // Going there from an episode that was started on that page does not add a step to the way back.
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/522'");
        await Choose(page, "Go to series");
        await page.Until(d => IsOpen(d, "series") && d.GetProperty("title").GetString() == "Third" && d.GetProperty("trail").GetInt32() == 1, "the series once more");
        await page.Press("Backspace", 8);
        await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample One", "the first page after Back");
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task NetflixGoesFromAFilmToItsPage()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/browse", end.Token, Player);
        await page.Until(d => d.GetProperty("open").GetBoolean() && d.TryGetProperty("title", out var t) && t.GetString() == "Sample One", "the screen");
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/1'");
        await Choose(page, "Go to film");
        await page.Until(d => IsOpen(d, "film") && d.GetProperty("title").GetString() == "Continue", "the page of the film");
        await page.Press("Backspace", 8);
        await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample One", "the first page after Back");
        Assert.Empty(page.Errors);
    }

    /// <summary>An episode that was started on VibeCast's own home page has a page of its own, and Back from the series leads to VibeCast.</summary>
    [Fact]
    public async Task NetflixGoesToTheSeriesAndBackToVibeCast()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/watch/522", end.Token, Player);
        await page.Evaluate("window.__vibecastDirect = true");
        await Choose(page, "Go to series");
        await page.Until(d => IsOpen(d, "series") && d.GetProperty("title").GetString() == "Third", "the series at the episode that was on");
        Assert.Equal("[true,false]", await page.Evaluate("['\"stay\"', '\"start\"'].map(w => localStorage.getItem('told').includes(w))"));
        await page.Press("Backspace", 8);
        await page.Wait("localStorage.getItem('told').includes('\"start\"')");
        Assert.Empty(page.Errors);
    }

    /// <summary>OK held on a series that was begun asks VibeCast for its menu, as on Crunchyroll, which can lead to the series. A short press still plays it.</summary>
    [Fact]
    public async Task ASeriesThatIsHeldOffersItsPage()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/browse", end.Token, Begun);
        await page.Until(d => IsOpen(d, "home") && Filled(d) >= 2, "the screen");
        await page.Press("ArrowDown", 40);
        await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample Series", "the series");
        await Hold(page);
        Assert.Equal("[\"\\\"page\\\":\\\"series\\\"\",true]", await page.Evaluate("[localStorage.told.match(/\"page\":\"\\w+\"/)[0], localStorage.told.includes('/watch/522')]"));
        Assert.Equal("\"/browse\"", await page.Evaluate("location.pathname"));
        await page.Evaluate("__vibecastTv.chose('page'), 0");
        await page.Until(d => IsOpen(d, "series") && d.GetProperty("title").GetString() == "Third", "the series at that episode");
        Assert.Equal("false", await page.Evaluate("__vibecastTv.menu()")); // It is there already.
        await page.Press("Backspace", 8);
        await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample Series", "the first page after Back");
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/522'");
        Assert.Empty(page.Errors);
    }

    /// <summary>A film has no series, so its menu leads to its own page.</summary>
    [Fact]
    public async Task AFilmThatIsHeldOffersItsPage()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/browse", end.Token, Player);
        await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample One", "the screen");
        await Hold(page);
        Assert.Contains("film", await page.Evaluate("localStorage.told.match(/\"page\":\"\\w+\"/)[0]"));
        await page.Evaluate("__vibecastTv.chose('page'), 0");
        await page.Until(d => IsOpen(d, "film") && d.GetProperty("title").GetString() == "Continue", "the page of the film");
        await page.Wait("""document.querySelector('vibecast-tv').shadowRoot.querySelector('.hero > span')?.textContent === "We think you're gonna love this · A sample film." """);
        Assert.Empty(page.Errors);
    }

    private static async Task Hold(SamplePage page)
    {
        await page.Evaluate("document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }))");
        await page.Wait("localStorage.getItem('told').includes('\"vibecast\":\"title\"')");
        await page.Evaluate("document.dispatchEvent(new KeyboardEvent('keyup', { key: 'Enter', bubbles: true }))");
    }

    /// <summary>From VibeCast's own home page to the page about a title, whether the series or an episode of it was kept there, and back to VibeCast.</summary>
    [Theory, InlineData("50", "S2 · E2 · Third", "series"), InlineData("522", "E2", "series"), InlineData("50", "", "series"), InlineData("1", "", "film")]
    public async Task TheHomePageLeadsToThePageOfATitle(string id, string detail, string screen)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var kept = new WebPlace("netflix", id, "Kept & named", detail, null, 10, 100, 1);
        await using var page = await OpenNetflixFilm(new Uri(kept.Page!).PathAndQuery + new Uri(kept.Page!).Fragment, end.Token, Begun);
        await page.Until(d => IsOpen(d, screen), "the page of the title");
        await page.Wait($"document.querySelector('vibecast-tv').shadowRoot.textContent.includes('A sample {screen}.')");
        if (screen == "series") await page.Until(d => IsOpen(d, "series") && d.GetProperty("title").GetString() == "Third", "the episode that comes next");
        Assert.Equal("[\"/browse\",\"\",\"\",true,false]", await page.Evaluate("[location.pathname, location.search, location.hash, localStorage.told.includes('\"stay\"'), localStorage.told.includes('\"start\"')]"));
        await page.Press("Backspace", 8);
        await page.Wait("localStorage.told.includes('\"start\"')");
        await page.Until(d => IsOpen(d, "home"), "Netflix's first page, for the next time");
        Assert.Empty(page.Errors);
    }

    /// <summary>A film that got a page of its own without VibeCast's home page, as when the site's router is missing.</summary>
    [Fact]
    public async Task NetflixGoesToTheSeriesFromAPageOfItsOwn()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/watch/522", end.Token, Player);
        await Choose(page, "Go to series");
        await page.Until(d => IsOpen(d, "series") && d.GetProperty("title").GetString() == "Third", "the series at the episode that was on");
        await page.Press("Backspace", 8);
        await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample One", "the first page after Back");
        Assert.Empty(page.Errors);
    }
}

/// <summary>What the tests below share. They are in several classes, because classes run beside each other.</summary>
public abstract class CrunchyrollScreenTestsShared(HeadlessEdge edge)
{
    protected readonly HeadlessEdge edge = edge;
    protected static bool Shows(JsonElement d, string screen, string title) => NetflixScreenTestsShared.IsOpen(d, screen) && d.GetProperty("title").GetString() == title;

    protected async Task<SamplePage> Open(string path, CancellationToken end)
    {
        var page = await edge.Open("crunchyroll-film", end);
        // What the app is told outlives the page here.
        await page.AddScript("(window.chrome ??= {}).webview = { postMessage: m => localStorage.setItem('told', (localStorage.getItem('told') || '') + JSON.stringify(m)), addEventListener() {} };");
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com" + path);
        return page;
    }

    /// <summary>
    /// A player that is only there when "deliver" is called. Its film can be moved and is as long as the episode. Like the real one it goes to the place in the account by itself.
    /// </summary>
    protected const string SlowPlayer = """
        const hush = () => new Response('{"data": [{"content_id": "E23EN", "playhead": 300}, {"content_id": "E23", "playhead": 700}]}');
        const plain = window.fetch;
        window.fetch = (what, o) => /playheads/.test(what?.url || what) ? Promise.resolve(hush()) : plain(what, o);
        Object.defineProperty(HTMLMediaElement.prototype, 'srcObject', { set() { this.remove(); }, get() { return null; } });
        window.deliver = () => {
          const rate = 3000, n = rate * 1400, head = new DataView(new ArrayBuffer(44)), put = (at, w) => [...w].forEach((c, i) => head.setUint8(at + i, c.charCodeAt(0)));
          put(0, 'RIFF'); head.setUint32(4, 36 + n, true); put(8, 'WAVEfmt '); head.setUint32(16, 16, true); head.setUint16(20, 1, true); head.setUint16(22, 1, true);
          head.setUint32(24, rate, true); head.setUint32(28, rate, true); head.setUint16(32, 1, true); head.setUint16(34, 8, true); put(36, 'data'); head.setUint32(40, n, true);
          const v = document.createElement('video');
          Object.assign(v, { muted: true, autoplay: true, src: URL.createObjectURL(new Blob([head, new Uint8Array(n).fill(128)], { type: 'audio/wav' })) });
          v.style.cssText = 'position: fixed; inset: 0; width: 100vw; height: 100vh';
          v.addEventListener('loadedmetadata', () => { v.currentTime = 300; });
          document.getElementById('content').append(v);
        };
        window.told = () => JSON.parse(__vibecastTv.describe());
        """;

    protected async Task<SamplePage> OpenSlow(CancellationToken end, string path = "/")
    {
        var page = await edge.Open("crunchyroll-film", end);
        await page.AddScript(SlowPlayer + "(window.chrome ??= {}).webview = { postMessage: m => localStorage.setItem('told', (localStorage.getItem('told') || '') + JSON.stringify(m)), addEventListener() {} };");
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com" + path);
        await page.Until(d => Shows(d, "home", "Sample One"), "the screen");
        return page;
    }
    protected const string AtFilm = "location.pathname === '/watch/E23EN' && document.readyState === 'complete' && told().covering";
}

/// <summary>The same for Crunchyroll, where every film has a page of its own.</summary>
public class CrunchyrollLoadingTests(HeadlessEdge edge) : CrunchyrollScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>A link from a title's page: to an episode in some language, to a series, and to something Crunchyroll doesn't have. Back leads to VibeCast again.</summary>
    [Theory, InlineData("E23EN", "series", "Early"), InlineData("S1", "series", "Early"), InlineData("F1", "series", "Sample Film"), InlineData("S4X", "search", "")]
    public async Task ALinkOpensThePageOfItsTitle(string id, string screen, string title)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var to = OfferLink.Of("https://www.crunchyroll.com/watch/GAAAAAAAA", null, "Sample & more").Url!.Replace("GAAAAAAAA", id);
        await using var page = await Open(new Uri(to).PathAndQuery + new Uri(to).Fragment, end.Token);
        await page.Until(d => title == "" ? d.GetProperty("screen").GetString() == screen : Shows(d, screen, title), "the page of the title");
        Assert.Equal("[\"/\",\"\",\"\"]", await page.Evaluate("[location.pathname, location.search, location.hash]"));
        await page.Press("Backspace", 8);
        await page.Wait("localStorage.told.includes('\"start\"')");
        Assert.Empty(page.Errors);
    }

    /// <summary>The controls are there while the episode loads. Where it is moved to, and a pause, count from its first moment.</summary>
    [Fact]
    public async Task TheControlsWorkWhileAnEpisodeLoads()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenSlow(end.Token);
        await page.Press("Enter", 13);
        await page.Wait(AtFilm + " && told().mode === 'line'");
        Assert.Equal("\"5:00 / 23:20\"", await page.Evaluate("told().clock"));
        Assert.Matches("Sample One|Third", await page.Evaluate("told().name"));
        // In front of the picture, which still covers the page.
        Assert.Equal("\"vibecast-watch\"", await page.Evaluate("[...document.querySelectorAll('vibecast-tv, vibecast-watch')].at(-1).localName"));
        Assert.Equal("true", await page.Evaluate("document.querySelector('vibecast-watch').matches(':popover-open') && !document.querySelector('video')"));
        await page.Press("ArrowRight", 39);
        await page.Wait("told().load.at === 310 && /5:10/.test(told().clock)");
        await page.Press("Enter", 13);
        await page.Wait("told().load.paused === true");
        // What needs the player looks so, and is done once that is there.
        await page.Press("ArrowDown", 40);
        await page.Wait("told().mode === 'bar' && told().load.waits.includes('quality') && !told().load.waits.includes('about') && !told().load.waits.includes('audio')");
        await page.Evaluate("deliver()");
        await page.Wait("!told().covering && !told().busy");
        await page.Wait("document.querySelector('video').paused && Math.abs(document.querySelector('video').currentTime - 310) < 2");
        await page.Until(d => d.GetProperty("mode").GetString() == "bar" && d.GetProperty("load").ValueKind == JsonValueKind.Null, "the controls, over the paused film");
        // From here on they are the player's.
        await page.Press("ArrowUp", 38);
        await page.Press("Enter", 13);
        await page.Wait("!document.querySelector('video').paused");
        await page.Press("ArrowRight", 39);
        await page.Wait("document.querySelector('video').currentTime > 318");
        Assert.Empty(page.Errors);
    }

    /// <summary>VibeCast's own home page opens the page of an episode directly. However slow its player is, the website below is never seen.</summary>
    [Fact]
    public async Task AnEpisodeOpenedDirectlyStaysCoveredUntilItPlays()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenDirectly(end.Token);
        Assert.Equal("true", await page.Evaluate(Covered));
        await page.Evaluate("window.later = 20000"); // Long after everything else was given up.
        await page.Evaluate("new Promise(r => setTimeout(r, 300))");
        Assert.Equal("true", await page.Evaluate($"{Covered} && __vibecastTv.loads && !__vibecastTv.stuck"));
        await page.Evaluate("deliver()");
        await page.Wait("!told().covering && !told().busy && !__vibecastTv.loads && document.querySelector('video').currentTime > 300");
        Assert.Empty(page.Errors);
    }

    /// <summary>One that never comes says so over the website, and still plays when it was only slow.</summary>
    [Fact]
    public async Task AnEpisodeOpenedDirectlySaysWhenItDoesNotStart()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenDirectly(end.Token);
        await page.Evaluate("window.later = 46000");
        await page.Wait("__vibecastTv.stuck && /start playback/.test(told().late)");
        Assert.Equal("true", await page.Evaluate($"{Covered} && !__vibecastTv.loads"));
        await page.Evaluate("deliver()");
        await page.Wait("!told().covering && !__vibecastTv.stuck");
        Assert.Empty(page.Errors);
    }

    /// <summary>A page that wants something first, such as a subscription, is let through.</summary>
    [Fact]
    public async Task AnEpisodeOpenedDirectlyLetsAQuestionThrough()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenDirectly(end.Token);
        await page.Evaluate("document.getElementById('content').innerHTML = '<button data-t=\"upsell-btn\">Join</button>', 0");
        await page.Wait("!told().covering && !__vibecastTv.loads");
        Assert.Empty(page.Errors);
    }

    /// <summary>Back leads out of the app, and the website is not seen on the way.</summary>
    [Fact]
    public async Task BackFromAnEpisodeOpenedDirectlyDoesNotShowTheWebsite()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenDirectly(end.Token);
        await page.Evaluate("__vibecast.back()");
        Assert.Equal("true", await page.Evaluate("document.querySelector('vibecast-tv').matches(':popover-open')"));
        await page.Wait("/\"vibecast\":\"(back|start)\"/.test(localStorage.told)");
        Assert.Empty(page.Errors);
    }

    private const string Covered = "(told().covering && [[300, 300], [innerWidth / 2, innerHeight / 2], [innerWidth - 60, 60]].every(([x, y]) => /^vibecast-/.test(document.elementFromPoint(x, y)?.localName)))";
    private async Task<SamplePage> OpenDirectly(CancellationToken end)
    {
        var page = await edge.Open("crunchyroll-film", end);
        await page.AddScript("const clock = performance.now.bind(performance); performance.now = () => clock() + (window.later || 0);" + SlowPlayer
            + "(window.chrome ??= {}).webview = { postMessage: m => localStorage.setItem('told', (localStorage.getItem('told') || '') + JSON.stringify(m)), addEventListener() {} };");
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com/watch/E23EN");
        await page.Wait(AtFilm);
        await page.Evaluate("window.__vibecastDirect = true"); // As the app says of it.
        return page;
    }

    /// <summary>Without any press it starts as ever, and the controls go by themselves.</summary>
    [Fact]
    public async Task AnEpisodeThatIsLeftAloneStartsAsEver()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenSlow(end.Token);
        await page.Press("Enter", 13);
        await page.Wait(AtFilm + " && told().mode === 'line'");
        await page.Evaluate("window.sent = 0, addEventListener('seeking', () => sent++, true), deliver()");
        await page.Wait("!told().covering && !told().busy && document.querySelector('video').currentTime > 300");
        await page.Wait("told().mode === ''");
        Assert.Equal("1", await page.Evaluate("sent")); // Only the player's own.
        Assert.Equal("false", await page.Evaluate("document.querySelector('video').paused"));
        Assert.Empty(page.Errors);
    }

    /// <summary>What is pressed before the page of the film is there goes along with it, also a button that has to wait for the player.</summary>
    [Fact]
    public async Task WhatIsPressedOnTheWayCounts()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenSlow(end.Token);
        await page.Evaluate("""
            window.look = setInterval(() => {
              if (!told().load || !told().open) return;
              clearInterval(look);
              __vibecast.toggle(false); __vibecast.toggle(false);
              localStorage.first = JSON.stringify(told());
            }, 5)
            """);
        await page.Press("Enter", 13);
        await page.Wait(AtFilm + " && told().load.paused === true");
        Assert.Equal("true", await page.Evaluate("JSON.parse(localStorage.first).open && JSON.parse(localStorage.first).load.paused"));
        await page.Press("ArrowDown", 40);
        for (var i = 0; i < 9 && await page.Evaluate("told().button") != "\"Details\""; i++) { await page.Press("ArrowRight", 39); await Task.Delay(50, end.Token); }
        await page.Press("Enter", 13);
        await page.Wait("told().load.press === 'quality'");
        await page.Evaluate("deliver()");
        await page.Until(d => !d.GetProperty("covering").GetBoolean() && d.GetProperty("mode").GetString() == "panel", "the details once the film is there");
        Assert.Equal("true", await page.Evaluate("document.querySelector('video').paused"));
        Assert.Empty(page.Errors);
    }

    /// <summary>Back works at any moment of it: before the page of the film is asked for, and while its player loads.</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task BackWorksWhileAnEpisodeLoads(bool early)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenSlow(end.Token);
        if (early) await page.Evaluate("window.stays = true, window.look = setInterval(() => { if (told().load && told().open) { clearInterval(look); __vibecast.back(); window.gone = true; } }, 5)");
        await page.Press("Enter", 13);
        if (early)
        {
            await page.Wait("window.gone");
            await Task.Delay(2000, end.Token); // Longer than the way to the film takes.
            Assert.Equal("\"true /\"", await page.Evaluate("window.stays + ' ' + location.pathname"));
        }
        else
        {
            await page.Wait(AtFilm);
            await page.Press("Backspace", 8);
            await page.Wait("location.pathname === '/'");
        }
        await page.Until(d => Shows(d, "home", "Sample One") && d.GetProperty("mode").GetString() == "" && !d.GetProperty("leaving").GetBoolean(), "the screen again");
        Assert.DoesNotContain("\"start\"", await page.Evaluate("localStorage.told || ''"));
        // It can be opened again.
        await page.Press("Enter", 13);
        await page.Wait(AtFilm + " && told().mode === 'line'");
        Assert.Empty(page.Errors);
    }
}

/// <summary>Crunchyroll's player gives up a long pause: its film goes, and its page leaves for the one of the series, all in the same document.</summary>
public class CrunchyrollLongPauseTests(HeadlessEdge edge) : CrunchyrollScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    private const string GivesUp = "document.querySelectorAll('video').forEach(v => v.remove()), document.getElementById('content').innerHTML = '<h1>The website</h1>', history.pushState({}, '', '/series/S1/sample'), 0";

    private async Task<SamplePage> Playing(CancellationToken end)
    {
        var page = await OpenSlow(end);
        await page.Press("Enter", 13);
        await page.Wait(AtFilm);
        await page.Evaluate("deliver()");
        await page.Wait("!told().covering && !told().busy && document.querySelector('video').currentTime > 300");
        return page;
    }
    private async Task<SamplePage> Resting(CancellationToken end)
    {
        var page = await Playing(end);
        await page.Evaluate("document.querySelector('video').currentTime = 890, document.querySelector('video').pause(), 0");
        await page.Wait("!document.querySelector('video').seeking && __vibecastTv.now().paused && __vibecastTv.now().at > 889000");
        await page.Evaluate("new Promise(r => setTimeout(r, 1200))"); // It looks once a second.
        await page.Wait("told().mode === 'line'"); // The bar of the pause is up, as with a remote.
        await page.Evaluate(GivesUp);
        Assert.Equal("\"/watch/E23EN true true\"", await page.Evaluate("[location.pathname, told().covering, !!document.getElementById('vibecast-veil')].join(' ')"));
        return page;
    }

    [Fact]
    public async Task APausedEpisodeRestsAndGoesOnFromItsPlace()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Resting(end.Token);
        Assert.Equal("\"14:50 / 23:20\"", await page.Evaluate("told().clock"));
        await page.Wait("[...Array(60).keys()].some(i => [40, 60, 80, 100, 120].some(y => document.elementFromPoint(20 + i * 10, innerHeight - y)?.localName === 'vibecast-watch'))"); // In front of the picture.
        Assert.Equal("\"true 890 false\"", await page.Evaluate("(n => [n.paused, Math.round(n.at / 1000), n.busy].join(' '))(__vibecastTv.now())"));
        Assert.Contains("the website leaves the video by itself, paused for 0 min", await page.Evaluate("localStorage.told"));
        await page.Press("ArrowRight", 39); // It can still be moved.
        await page.Wait("told().load.at === 900");
        await page.Evaluate("window.old = true");
        await page.Press("Enter", 13);
        await page.Wait("!window.old && " + AtFilm);
        await page.Evaluate("deliver()");
        await page.Wait("!told().covering && !document.querySelector('video').paused && Math.abs(document.querySelector('video').currentTime - 901) < 3");
        Assert.Equal("false", await page.Evaluate("!!document.getElementById('vibecast-veil')"));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task BackLeavesARestingEpisode()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Resting(end.Token);
        await page.Press("Backspace", 8);
        await page.Wait("location.pathname === '/'");
        await page.Until(d => Shows(d, "home", "Sample One") && !d.GetProperty("leaving").GetBoolean(), "the screen again");
        Assert.Empty(page.Errors);
    }

    /// <summary>The stream can also have ended while VibeCast slept under the screensaver. The player then only shows a message.</summary>
    [Fact]
    public async Task AMessageOfThePlayerAfterAPauseIsNotShown()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Playing(end.Token);
        await page.Evaluate("document.querySelector('video').pause(), 0");
        await page.Evaluate("new Promise(r => setTimeout(r, 1200))");
        await page.Evaluate("document.getElementById('content').innerHTML = '<div data-testid=\"error-overlay\">Something went wrong</div>', 0");
        await page.Wait("told().covering && told().load.rests && told().mode === 'line' && !!document.getElementById('vibecast-veil')");
        await page.Evaluate("new Promise(r => setTimeout(r, 1000))"); // The controls stay, although the page says that it can't play.
        await page.Evaluate("window.old = true");
        Assert.Equal("\"line\"", await page.Evaluate("told().mode"));
        await page.Press("Enter", 13);
        await page.Wait("!window.old && " + AtFilm);
        Assert.Empty(page.Errors);
    }

    /// <summary>After the last episode there is nothing to go on with, so VibeCast's own page of the series comes.</summary>
    [Fact]
    public async Task TheEndLeadsToTheSeries()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Playing(end.Token);
        await page.Evaluate("document.querySelector('video').currentTime = 1399.5, 0");
        await page.Wait("document.querySelector('video').ended");
        await page.Evaluate("new Promise(r => setTimeout(r, 1200))");
        await page.Evaluate(GivesUp);
        Assert.Equal("true", await page.Evaluate("!!document.getElementById('vibecast-veil')"));
        await page.Wait("location.pathname === '/' && told().screen === 'series' && !told().leaving");
        Assert.Empty(page.Errors);
    }
}

/// <summary>What Crunchyroll's pages tell the home page of VibeCast for its row Continue watching.</summary>
public class CrunchyrollGoingOnTests(HeadlessEdge edge) : CrunchyrollScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    private const string Told = "(window.chrome ??= {}).webview = { postMessage: m => /^places?$/.test(m.vibecast) && (window.kept ??= []).push(m), addEventListener() {} };";
    private async Task<SamplePage> OpenAt(string path, CancellationToken end)
    {
        var page = await edge.Open("crunchyroll-film", end);
        await page.AddScript(SlowPlayer + Told);
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com" + path);
        await page.Wait("document.readyState === 'complete' && !!window.__vibecastTv");
        return page;
    }

    [Fact]
    public async Task ItsOwnListComesWithTheScreen()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenAt("/", end.Token);
        await page.Wait("window.kept?.length === 1");
        Assert.Equal("\"places: E23EN 300 Sample Series S2 - E3 - Sample One true, F1 0 Sample Film  false\"", await page.Evaluate("kept[0].vibecast + ': ' + kept[0].list.map(p => [p.id, p.at, p.title, p.detail.replaceAll('·', '-'), p.series].join(' ')).join(', ')"));
        Assert.Empty(page.Errors);
    }

    /// <summary>An episode opened from VibeCast's home page never passes the screen with the list.</summary>
    [Fact]
    public async Task AnEpisodeTellsWhereItIsAndThenTheNextOne()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenAt("/watch/E22", end.Token);
        await page.Evaluate("deliver()");
        await page.Wait("window.kept?.some(m => m.vibecast === 'places')");
        await page.Evaluate("document.querySelector('video').pause()");
        await page.Wait("kept.at(-1).id === 'E22' && kept.at(-1).at >= 300 && kept.at(-1).at < 330");
        // At its closing song the next one is what goes on, in the list too, although Crunchyroll still names the old one there.
        await page.Evaluate("document.querySelector('video').currentTime = 1390, document.querySelector('video').play(), 0");
        await page.Wait("document.querySelector('video').currentTime > 1390 && !document.querySelector('video').seeking");
        await page.Evaluate("document.querySelector('video').pause()");
        await page.Wait("/^E23/.test(kept.at(-1).id) && kept.at(-1).at === 0 && kept.at(-1).of === 'S1' && kept.at(-1).title === 'Sample Series'");
        await page.Go("https://www.crunchyroll.com/");
        await page.Wait("window.kept?.[0].vibecast === 'places' && kept[0].list[0].at === 0 && /^E23/.test(kept[0].list[0].id) && kept[0].list.length === 2");
        Assert.Empty(page.Errors);
    }
}

/// <summary>The lines that VibeCast draws over Crunchyroll's films, with one for every second that says which second and film it belongs to.</summary>
public class CrunchyrollLineTests(HeadlessEdge edge) : CrunchyrollScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>With a part of Crunchyroll's own before the episode, the files, the places and the length still go by the episode.</summary>
    [Fact]
    public Task TheLinesKeepToTheEpisodeAfterAnIntroOfCrunchyroll() => Look(edge, 17);

    /// <summary>A jump that no event has told of yet: the lines follow by themselves, and it is not taken for lines that came late.</summary>
    [Fact]
    public async Task AJumpIsNotCountedAsLateLines()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("crunchyroll-film", end.Token);
        await page.AddScript(AppScreenTests.Read("captions.js"));
        await page.Go("https://www.crunchyroll.com/watch/E23EN");
        await page.Wait("document.readyState === 'complete'");
        await page.Evaluate("""
            (async () => {
                const two = n => String(n).padStart(2, '0'), time = s => `${two(s / 60 | 0)}:${two(s % 60)}.000`, v = document.createElement('video');
                let start = performance.now() - 300000;
                const at = () => (performance.now() - start) / 1000;
                for (const [k, get] of Object.entries({ currentTime: at, paused: () => false, seeking: () => false, readyState: () => 4 })) Object.defineProperty(v, k, { get });
                v.style.cssText = 'position: fixed; inset: 0; width: 100vw; height: 100vh';
                document.body.append(v);
                window.fetch = async () => new Response('WEBVTT\n\n' + Array.from({ length: 600 }, (_, i) => `${time(i)} --> ${time(i + 1)}\nLine ${i}`).join('\n\n'));
                const c = vibecastCaptions({ film: () => v }), wait = ms => new Promise(r => setTimeout(r, ms)), off = () => Math.abs(at() - .5 - c.describe().lines[0]?.split(' ')[1]) - .5;
                await c.show([{ url: 'a', format: 'vtt' }]);
                await wait(1300);
                const told = [];
                for (const by of [84, -84]) { start -= by * 1000; await wait(1300); told.push(off(), c.timing().late); }
                const until = performance.now() + 2500; // The page itself stands still, so these lines do come late.
                while (performance.now() < until);
                await wait(50);
                told.push(c.timing().late, c.timing().late);
                window.told = told;
            })().catch(e => window.told = String(e)), 0
            """);
        await page.Wait("!!window.told");
        var told = JsonSerializer.Deserialize<double[]>(await page.Evaluate("told"))!;
        Assert.True(told[0] < 0.3 && told[2] < 0.3, $"The lines after a jump: {string.Join(", ", told)}");
        Assert.True(told[1] < 1.2 && told[3] < 1.2, $"A jump counted as late: {string.Join(", ", told)}");
        Assert.InRange(told[4], 1.4, 3);
        Assert.True(told[5] < 0.5, $"Told twice: {string.Join(", ", told)}");
    }

    internal static async Task Look(HeadlessEdge edge, int intro)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("crunchyroll-film", end.Token);
        await page.AddScript($"window.intro = {intro};" + SlowPlayer + """
            const before = window.fetch, two = n => String(n).padStart(2, '0'), time = s => `${two(s / 3600 | 0)}:${two((s / 60 | 0) % 60)}:${two(s % 60)}.000`;
            const lines = id => 'WEBVTT\n\n' + Array.from({ length: 1400 }, (_, i) => `${time(i)} --> ${time(i + 1)}\n${id} ${i}`).join('\n\n');
            window.fetch = (what, o) => {
              const id = String(what?.url || what).match(/\/playback\/v3\/(\w+)\/web\/chrome\/play/)?.[1];
              if (!id) return before(what, o);
              const url = URL.createObjectURL(new Blob([lines(id)]));
              return Promise.resolve(new Response(JSON.stringify({ token: 'x', url: 'https://www.crunchyroll.com/none.mpd', audioLocale: 'ja-JP', hardSubs: {}, captions: {}, subtitles: { 'en-US': { url, format: 'vtt', language: 'en-US' } }, stitchedElements: intro ? [{ id: 'p0', type: 'logo', start: 0, end: intro, track: false, timeline: false, textTracks: [], audioTracks: [] }, { id: 'p1', type: 'main', start: intro, end: 1400, track: true, timeline: true, textTracks: [{ role: 'subtitle', format: 'external', language: 'en-US', externalTextUrl: url }], audioTracks: [] }] : [] }), { headers: { 'content-type': 'application/json' } }));
            };
            window.askFor = id => fetch(`https://www.crunchyroll.com/playback/v3/${id}/web/chrome/play`).then(r => r.json());
            // At every picture: how far the line shown is from the film, in seconds.
            window.worst = 0; window.seen = new Set(); window.others = 0;
            window.watchLines = () => {
              const v = document.querySelector('video'), said = document.querySelector('.vibecast-caption')?.textContent.split(' ');
              if (said && v && !v.seeking && !v.paused) {
                const s = +said[1], t = v.currentTime - intro;
                if (said[0] !== 'E23EN') others++;
                seen.add(s);
                worst = Math.max(worst, s - t, t - s - 1);
              }
              requestAnimationFrame(watchLines);
            };
            """ + "(window.chrome ??= {}).webview = { postMessage: m => localStorage.setItem('told', (localStorage.getItem('told') || '') + JSON.stringify(m)), addEventListener() {} };");
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com/watch/E23EN");
        await page.Wait("document.readyState === 'complete' && !!window.__vibecastTv");
        await page.Evaluate("askFor('E23EN').then(a => { window.told2 = a; deliver(); }), 0");
        await page.Wait($"/^E23EN {(intro > 0 ? 28 : 30)}/.test(document.querySelector('.vibecast-caption')?.textContent)");
        await page.Evaluate("watchLines()");
        await page.Wait("seen.size > 3");
        await page.Evaluate("document.querySelector('video').currentTime = 974 + intro");
        await page.Wait("seen.has(976)");
        // The page asks about the next episode while this one plays.
        await page.Evaluate("askFor('E24EN').then(() => window.asked = true), 0");
        await page.Wait("window.asked && seen.has(980)");
        Assert.Equal("0", await page.Evaluate("others"));
        Assert.InRange(double.Parse(await page.Evaluate("worst"), System.Globalization.CultureInfo.InvariantCulture), 0, 0.5);
        // The page's player draws none of its own, and moving goes to that second of the episode.
        Assert.Equal("true", await page.Evaluate("told2.stitchedElements.every(p => p.textTracks.length === 0) && !Object.keys(told2.subtitles).length"));
        Assert.Equal((1400 - intro).ToString(), await page.Evaluate("Math.round(__vibecastTv.now().length / 1000)"));
        // The log says how it went, without what is watched.
        await page.Wait("/subtitles: words, heard ja-JP, 1400 lines 0-1400; film \\d+.*episode 9/.test(localStorage.told)");
        // What the assistant reads is by the time of the episode too, and it is there also while the subtitles are off.
        const string read = "window.has = '', Promise.resolve(__vibecastScript()).then(all => { const now = __vibecastTv.now().at / 1000, said = __vibecastSaid()?.at(-1)[0]; window.has = `${all.length} ${all[5]} ${said <= now && said > now - 2}`; }), 0";
        await page.Evaluate(read);
        await page.Wait("window.has === '1400 5,E23EN 5 true'");
        await NetflixScreenTestsShared.Choose(page, "Subtitles on");
        await page.Wait("!document.querySelector('.vibecast-caption')?.textContent");
        await page.Evaluate(read);
        await page.Wait("window.has.startsWith('1400 5,E23EN 5')");
        await page.Evaluate(read);
        await page.Wait("window.has === '1400 5,E23EN 5 true'");
        Assert.Empty(page.Errors);
    }
}

public class CrunchyrollFilmLineTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    [Fact]
    public Task TheLinesKeepToTheFilmAfterItResumesAndJumps() => CrunchyrollLineTests.Look(edge, 0);
}

/// <summary>The same for Crunchyroll, where every film has a page of its own.</summary>
public class CrunchyrollHeldTests(HeadlessEdge edge) : CrunchyrollScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>The next episode can be chosen before this one plays, again and again. The way back is still where the first was started.</summary>
    [Fact]
    public async Task TheNextEpisodeCanBeChosenWhileOneLoads()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenSlow(end.Token);
        await page.Evaluate("sessionStorage.setItem('vibecast-pass', JSON.stringify({ token: 'sample', account: 'sample', profile: 'sample', until: Date.now() + 200000 })), localStorage.setItem('vibecast-crunchyroll-language', JSON.stringify({ audio: 'ja-JP' }))");
        await page.Evaluate("sessionStorage.setItem('vibecast-tv', JSON.stringify({ ...JSON.parse(sessionStorage['vibecast-tv'] || '{}'), trail: [], now: { screen: 'series', arg: { id: 'S1', title: 'Sample Series', words: '' }, arrived: true, key: 'Season 1', places: {} } })), location.reload()");
        await page.Until(d => Shows(d, "series", "Early"), "the series");
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/E11' && document.readyState === 'complete' && told().covering && told().mode === 'line'");
        foreach (var next in new[] { "E21", "E22" })
        {
            await page.Press("ArrowDown", 40);
            await page.Wait("told().mode === 'bar' && !told().load.way && !told().load.waits.includes('next')");
            for (var i = 0; i < 9 && await page.Evaluate("told().button") != "\"Next episode\""; i++) { await page.Press("ArrowRight", 39); await Task.Delay(50, end.Token); }
            // On the way the title is the new one already, and nothing of the one before is heard.
            await page.Evaluate("window.look = setInterval(() => { const d = told(); if (d.load?.way) { localStorage.way = JSON.stringify([d.name, d.load.waits]); clearInterval(look); } }, 5)");
            await page.Press("Enter", 13);
            await page.Wait($"location.pathname === '/watch/{next}' && document.readyState === 'complete' && told().covering && told().mode === 'bar' && told().button === 'Next episode'");
            Assert.Contains(next == "E21" ? "First" : "Second", await page.Evaluate("localStorage.way"));
            await page.Press("ArrowUp", 38);
            await page.Wait("told().mode === 'line'");
        }
        await page.Evaluate("deliver()");
        await page.Wait("!told().covering && document.querySelector('video').currentTime > 0");
        await page.Evaluate("__vibecast.back()");
        await page.Wait("told().mode === ''");
        await page.Evaluate("__vibecast.back()");
        await page.Wait("location.pathname === '/'");
        await page.Until(d => NetflixScreenTestsShared.IsOpen(d, "series"), "the series after Back");
        Assert.Empty(page.Errors);
    }

    /// <summary>A film has no next episode, also while it loads.</summary>
    [Fact]
    public async Task AFilmHasNoNextEpisode()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenSlow(end.Token);
        await page.Press("ArrowRight", 39);
        await page.Until(d => Shows(d, "home", "Sample Film"), "the film");
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/F1' && document.readyState === 'complete' && told().covering && told().mode === 'line'");
        var words = await page.Evaluate("document.querySelector('vibecast-watch') && told().buttons.join()");
        Assert.DoesNotContain("next", words);
        Assert.Contains("page", words);
        Assert.Empty(page.Errors);
    }

    /// <summary>Another language takes the place of the one that loads, at the same spot, though it has a place of its own in the account.</summary>
    [Fact]
    public async Task TheLanguageCanBeChangedWhileAnEpisodeLoads()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenSlow(end.Token);
        await page.Press("Enter", 13);
        await page.Wait(AtFilm + " && told().mode === 'line'");
        await page.Press("ArrowDown", 40);
        await page.Wait("told().mode === 'bar' && !told().load.waits.includes('audio')");
        for (var i = 0; i < 9 && await page.Evaluate("told().button") != "\"English\""; i++) { await page.Press("ArrowRight", 39); await Task.Delay(50, end.Token); }
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/E23' && document.readyState === 'complete' && told().covering && told().mode === 'bar'");
        Assert.Equal("300", await page.Evaluate("told().load.at"));
        await page.Evaluate("deliver()");
        await page.Wait("!told().covering && document.querySelector('video').currentTime > 300 && document.querySelector('video').currentTime < 320");
        Assert.Empty(page.Errors);
    }

    /// <summary>OK held on an episode asks VibeCast for its menu, which can lead to the series. A short press still plays it.</summary>
    [Fact]
    public async Task AnEpisodeThatIsHeldOffersItsSeries()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("/", end.Token);
        await page.Until(d => Shows(d, "home", "Sample One"), "the screen");
        await page.Evaluate("document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }))");
        await page.Wait("localStorage.getItem('told').includes('\"vibecast\":\"title\"')");
        await page.Evaluate("document.dispatchEvent(new KeyboardEvent('keyup', { key: 'Enter', bubbles: true }))");
        Assert.Contains("series", await page.Evaluate("localStorage.getItem('told').match(/\"page\":\"\\w+\"/)[0]"));
        await page.Until(d => Shows(d, "home", "Sample One"), "the screen, with nothing opened");
        await page.Evaluate("__vibecastTv.chose('page')");
        await page.Until(d => Shows(d, "series", "Third"), "the series at that episode");
        Assert.Equal("false", await page.Evaluate("__vibecastTv.menu()")); // It is there already.
        await page.Press("Backspace", 8);
        await page.Until(d => Shows(d, "home", "Sample One"), "the first page after Back");
        Assert.Empty(page.Errors);
    }

    /// <summary>The same when Crunchyroll never says where the episode is on that page.</summary>
    [Fact]
    public async Task AnEpisodeThatIsHeldLeadsToItsSeriesWithoutItsSeasons()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("crunchyroll-film", end.Token);
        await page.AddScript("const real = window.fetch; window.fetch = (what, o) => /\\/seasons/.test(what?.url || what) ? new Promise(() => {}) : real(what, o); (window.chrome ??= {}).webview = { postMessage: m => localStorage.setItem('told', (localStorage.getItem('told') || '') + JSON.stringify(m)), addEventListener() {} };");
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com/");
        await page.Until(d => Shows(d, "home", "Sample One"), "the screen");
        await page.Evaluate("document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }))");
        await page.Wait("localStorage.getItem('told')?.includes('\"vibecast\":\"title\"')");
        await page.Evaluate("document.dispatchEvent(new KeyboardEvent('keyup', { key: 'Enter', bubbles: true }))");
        await page.Evaluate("__vibecastTv.chose('page'), 0");
        await page.Until(d => d.GetProperty("open").GetBoolean() && d.GetProperty("screen").GetString() == "series", "the series");
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task AFilmLeadsToItsPage()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("/watch/F1", end.Token);
        await NetflixScreenTestsShared.Choose(page, "Go to film");
        await page.Until(d => Shows(d, "series", "Sample Film") && !d.GetProperty("leaving").GetBoolean(), "the page of the film");
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/F1'");
        Assert.Empty(page.Errors);
    }

    /// <summary>The page of the film is in sight before the site's own page has come. OK already counts then, however slow that is.</summary>
    [Fact]
    public async Task OkCountsWhileThePageStillChanges()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("/watch/F1", end.Token);
        page.Slow = "https://www.crunchyroll.com/";
        // Pressed by the page itself, since the browser holds back what comes from outside while a page is on its way.
        await page.Evaluate("""
            window.before = true;
            navigation.addEventListener('navigate', e => {
              if (new URL(e.destination.url).pathname === '/') setTimeout(() => { for (const type of ['keydown', 'keyup']) document.dispatchEvent(new KeyboardEvent(type, { key: 'Enter', bubbles: true })); localStorage.pressed = location.pathname; fetch('/slow/go'); }, 100);
            }), 0
            """);
        await NetflixScreenTestsShared.Choose(page, "Go to film");
        await page.Wait("location.pathname === '/watch/F1' && !window.before && document.querySelector('video')?.currentTime > 0 && !__vibecastTv.open");
        Assert.Equal("\"/watch/F1\"", await page.Evaluate("localStorage.pressed"));
        Assert.Empty(page.Errors);
    }
}

/// <summary>The same for Crunchyroll, where every film has a page of its own.</summary>
public class CrunchyrollScreenTests(HeadlessEdge edge) : CrunchyrollScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>Somebody who shares the sign-in: a profile of that name is theirs without asking. Otherwise they choose in the side menu.</summary>
    [Theory, InlineData("ben", true), InlineData("Zoe", false)]
    public async Task SomebodyElseHasTheirOwnProfile(string name, bool same)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("crunchyroll", end.Token);
        await page.AddScript($"window.__vibecastWatcher = {{ id: 'b', name: '{name}' }};" + """
            const real = window.fetch;
            window.fetch = async (what, o) => /multiprofile/.test(what?.url || what) ? new Response(JSON.stringify({ profiles: [{ profile_id: 'sample', profile_name: 'Ann', is_selected: true }, { profile_id: 'two', profile_name: 'Ben' }] })) : real(what, o);
            """);
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com/");
        await page.Until(d => d.GetProperty("open").GetBoolean() && AppScreenTests.Filled(d) >= 2, "the screen");
        await page.Wait($"sessionStorage.getItem('vibecast-watcher-{(same ? "tried" : "asked")}')");
        Assert.Equal(same ? "null" : "\"list\"", await page.Evaluate("sessionStorage.getItem('vibecast-watcher-asked')"));
        // The one who was there before is remembered as the first one's.
        Assert.Equal("\"sample\"", await page.Evaluate("JSON.parse(localStorage.getItem('vibecast-watchers')).of.main.id"));
        Assert.Empty(page.Errors);
    }

    /// <summary>From a dub, which the series lists under another number, to its season and episode, and back to where it was started.</summary>
    [Fact]
    public async Task AnEpisodeLeadsToItsSeries()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("/", end.Token);
        await page.Until(d => Shows(d, "home", "Sample One"), "the screen");
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/E23EN'");
        await NetflixScreenTestsShared.Choose(page, "Go to series");
        var there = await page.Until(d => Shows(d, "series", "Third"), "the series at the episode that was on");
        Assert.Equal("Season Two:3", there.GetProperty("rows")[there.GetProperty("at").GetInt32()].GetString());
        await page.Press("Backspace", 8);
        await page.Until(d => Shows(d, "home", "Sample One"), "the first page after Back");
        Assert.Empty(page.Errors);
    }

    /// <summary>On the way from an episode to its series nothing empty covers the film: the series comes in once it is drawn, still on the page of the episode. The film has stopped before that is over.</summary>
    [Fact]
    public async Task TheFilmStaysInSightUntilItsSeriesIsDrawn()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("/watch/E23EN", end.Token);
        await page.Wait("document.querySelector('video')?.currentTime > 0 && !__vibecastTv.covering");
        await page.Evaluate("""
            window.look = () => {
              const d = JSON.parse(__vibecastTv.describe()), host = [...document.querySelectorAll(':popover-open')].find(e => e.shadowRoot?.querySelector('.stage'));
              if (d.open && d.leaving && host && getComputedStyle(host).opacity > 0) localStorage.ways = (localStorage.ways || '') + (d.title !== 'Third' ? 'empty ' : document.querySelector('video').paused ? 'silent ' : 'drawn ');
              if (d.covering) localStorage.ways = (localStorage.ways || '') + 'covered ';
              requestAnimationFrame(look);
            }, look()
            """);
        await NetflixScreenTestsShared.Choose(page, "Go to series");
        await page.Until(d => Shows(d, "series", "Third") && !d.GetProperty("leaving").GetBoolean(), "the series on its own page");
        Assert.Matches("^\"(drawn )*(silent )+\"$", await page.Evaluate("localStorage.ways"));
        Assert.Equal("\"/\"", await page.Evaluate("location.pathname"));
        Assert.Empty(page.Errors);
    }

    /// <summary>An episode that was started on VibeCast's own home page: Back from the series leads to VibeCast.</summary>
    [Fact]
    public async Task TheSeriesLeadsBackToVibeCast()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("/watch/E23EN", end.Token);
        await page.Evaluate("window.__vibecastDirect = true");
        await NetflixScreenTestsShared.Choose(page, "Go to series");
        await page.Until(d => Shows(d, "series", "Third"), "the series at the episode that was on");
        await page.Press("Backspace", 8);
        await page.Wait("localStorage.getItem('told').includes('\"start\"')");
        Assert.Empty(page.Errors);
    }

    /// <summary>Crunchyroll never says where the episode is on the page of its series. The page comes all the same.</summary>
    [Fact]
    public async Task TheSeriesComesWithoutItsSeasons()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("crunchyroll-film", end.Token);
        await page.AddScript("if (/watch/.test(location.pathname)) { const real = window.fetch; window.fetch = (what, o) => /\\/seasons/.test(what?.url || what) ? new Promise(() => {}) : real(what, o); }");
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com/watch/E23EN");
        await NetflixScreenTestsShared.Choose(page, "Go to series");
        await page.Until(d => NetflixScreenTestsShared.IsOpen(d, "series"), "the series");
        Assert.Empty(page.Errors);
    }
}

public class CrunchyrollSkipTests(HeadlessEdge edge) : CrunchyrollScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>On to the next episode, also into the next season.</summary>
    [Theory, InlineData("E22", "E23"), InlineData("E11", "E21")]
    public async Task TheNextEpisodeIsOnePressAway(string from, string to)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("/watch/" + from, end.Token);
        await NetflixScreenTestsShared.Choose(page, "Next episode");
        await page.Wait($"location.pathname === '/watch/{to}' && document.querySelector('video')?.currentTime > 0");
        Assert.Empty(page.Errors);
    }

    /// <summary>What Crunchyroll's file for the episode says: nothing for null. The film is as long as the episode, and starts at 300 s.</summary>
    private async Task<SamplePage> OpenWithSkips(string id, string? marks, CancellationToken end)
    {
        var page = await edge.Open("crunchyroll-film", end);
        await page.AddScript(SlowPlayer + $$"""
            const before = window.fetch;
            window.fetch = (what, o) => /skip-events/.test(what?.url || what) ? Promise.resolve({{(marks is null ? "new Response('', { status: 403 })" : $"new Response(JSON.stringify({marks}))")}}) : before(what, o);
            """);
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com/watch/" + id);
        await page.Wait("document.getElementById('content')");
        await page.Evaluate("deliver(), window.film = () => document.querySelector('video'), 0");
        await page.Wait("film()?.currentTime > 300 && !told().load && !told().covering");
        return page;
    }

    /// <summary>OK alone skips the opening for as long as it runs. Paused, it goes on, and a chosen button of the bar comes first.</summary>
    [Fact]
    public async Task OkSkipsTheOpening()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenWithSkips("E22", "{ intro: { start: 600, end: 690 }, credits: { start: 1290, end: 1380 } }", end.Token);
        Assert.Equal("\"\"", await page.Evaluate("told().offer"));
        await page.Evaluate("film().currentTime = 660, 0");
        await page.Wait("told().offer.startsWith('Skip intro')");
        Assert.Equal("true", await page.Evaluate("document.documentElement.hasAttribute('vibecast-offers')"));
        await page.Wait("told().mode === '' && told().offer === 'Skip intro, chosen'");
        // The player is laid over the page while it is offered. The button comes back in front of it.
        await page.Evaluate("Object.assign(film(), { popover: 'manual' }).showPopover(), 0");
        await page.Wait("document.elementFromPoint(innerWidth - 100, innerHeight - 90)?.localName === 'vibecast-watch'");
        await page.Press("ArrowDown", 40);
        await page.Wait("told().mode === 'bar' && told().offer === 'Skip intro'");
        // The page hears of the pause a moment after the film is paused, looks once more after 150 ms, and would show the timeline if the bar were gone by then.
        await page.Evaluate("film().addEventListener('pause', () => setTimeout(() => window.rested = true, 200), { once: true }), 0");
        await page.Press("Enter", 13);
        await page.Wait("film().paused && window.rested");
        await page.Press("ArrowDown", 40);
        await page.Wait("told().mode === '' && told().offer === 'Skip intro'");
        await page.Press("Enter", 13);
        await page.Wait("!film().paused && film().currentTime < 690 && told().offer === 'Skip intro, chosen'");
        await page.Press("Enter", 13);
        await page.Wait("film().currentTime >= 690 && film().currentTime < 700 && told().offer === ''");
        await page.Press("Enter", 13);
        await page.Wait("film().paused");
        Assert.Empty(page.Errors);
    }

    /// <summary>From the credits on, OK alone goes on to the next episode. Without word of the credits it is offered at the end.</summary>
    [Theory, InlineData("{ credits: { start: 1290, end: 1380 } }", 1250, 1300), InlineData(null, 1360, 1385)]
    public async Task OkGoesOnToTheNextEpisodeAtTheEnd(string? marks, int before, int from)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenWithSkips("E22", marks, end.Token);
        await page.Evaluate($"film().currentTime = {before}, 0");
        await Task.Delay(1500, end.Token);
        Assert.Equal("\"\"", await page.Evaluate("told().offer"));
        await page.Evaluate($"film().currentTime = {from}, 0");
        await page.Wait("told().mode === '' && told().offer === 'Next episode, chosen'");
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/E23'");
        Assert.Empty(page.Errors);
    }

    /// <summary>After the last episode there is nothing to go on to. A scene after the credits can be reached.</summary>
    [Theory, InlineData(1300, "Skip credits"), InlineData(1390, "")]
    public async Task TheLastEpisodeOffersNoOther(int until, string offer)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenWithSkips("E23EN", $"{{ credits: {{ start: 1200, end: {until} }} }}", end.Token);
        await page.Evaluate("film().currentTime = 1250, 0");
        await Task.Delay(3000, end.Token);
        Assert.Equal($"\"{offer}\"", await page.Evaluate("told().offer.replace(', chosen', '')"));
        if (offer != "")
        {
            await page.Wait("told().mode === ''");
            await page.Press("Enter", 13);
            await page.Wait("film().currentTime >= 1300");
            await Task.Delay(2000, end.Token);
            Assert.Equal("\"\"", await page.Evaluate("told().offer"));
        }
        Assert.Empty(page.Errors);
    }
}

public class CrunchyrollRefusalTests(HeadlessEdge edge) : CrunchyrollScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>In a party only the host goes on. The page that comes next knows it too, and it ends with the party.</summary>
    [Fact]
    public async Task AGuestStaysAtTheEpisodeOfTheParty()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("/watch/E22", end.Token);
        await page.Evaluate("window.polls = setInterval(() => __vibecastTv.now(false, null, true), 300), __vibecastTv.now(false, null, true), 0");
        await NetflixScreenTestsShared.Choose(page, "Next episode");
        await page.Wait("[...document.querySelectorAll('vibecast-tv, vibecast-watch, vibecast-toast')].some(e => /Only the host/.test(e.shadowRoot?.textContent || e.textContent)) || /Only the host/.test(document.documentElement.outerHTML)");
        Assert.Equal("\"/watch/E22\"", await page.Evaluate("location.pathname"));
        Assert.Equal("true", await page.Evaluate("Number(sessionStorage['vibecast-guest']) > Date.now()"));
        await page.Evaluate("clearInterval(polls), __vibecastTv.now(false, null, false), 0");
        // The buttons go by themselves after a while, and OK would then pause.
        if (await page.Evaluate("JSON.parse(__vibecastTv.describe()).mode") == "\"bar\"") await page.Press("Enter", 13);
        else await NetflixScreenTestsShared.Choose(page, "Next episode");
        await page.Wait("location.pathname === '/watch/E23'");
        Assert.Empty(page.Errors);
    }

    /// <summary>
    /// Crunchyroll answers that it won't play. That is asked for only once, also when it was asked for on the way to the film, and the screen says why.
    /// Trying again asks once more, and plays when it may.
    /// </summary>
    [Theory, InlineData(420, "TOO_MANY_ACTIVE_STREAMS", "Too many streams", "streams", false), InlineData(429, "", "Wait about 10 minutes", "often", true), InlineData(403, "", "for this account", "account", false)]
    public async Task ARefusalSaysWhy(int status, string code, string says, string why, bool fromTheRows)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("crunchyroll-film", end.Token);
        await page.AddScript("(window.chrome ??= {}).webview = { postMessage: m => localStorage.setItem('told', (localStorage.getItem('told') || '') + JSON.stringify(m)), addEventListener() {} };");
        await page.AddScript($$"""
            const plain = window.fetch;
            window.fetch = (what, o) => {
              if (!/\/play$/.test(new URL(what?.url || what, location.href).pathname)) return plain(what, o);
              localStorage.plays = Number(localStorage.plays || 0) + 1;
              return Promise.resolve(localStorage.may ? new Response('{}') : new Response('{"error":"{{code}}"}', { status: {{status}} }));
            };
            sessionStorage.setItem('cx-tab-id', '"tab"');
            localStorage.setItem('vibecast-play', 'https://www.crunchyroll.com/playback/v3/{id}/web/edge/play');
            // The real player: it asks for its stream, and has no video without one.
            const real = Object.getOwnPropertyDescriptor(HTMLMediaElement.prototype, 'srcObject');
            Object.defineProperty(HTMLMediaElement.prototype, 'srcObject', { configurable: true, set(s) {
              const v = this, id = location.pathname.split('/').pop();
              window.fetch(`/playback/v3/${id}/web/edge/play`).then(r => { if (r.ok) { const p = document.createElement('canvas'), c = p.getContext('2d'); setInterval(() => c.fillRect(0, 0, 9, 9), 40); real.set.call(v, p.captureStream(25)); } else v.remove(); });
            } });
            """);
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com" + (fromTheRows ? "/" : "/watch/E23EN"));
        if (fromTheRows)
        {
            await page.Until(d => Shows(d, "home", "Sample One"), "the screen");
            await page.Press("Enter", 13);
        }
        const string box = "document.getElementById('vibecast-refused')";
        await page.Wait($"{box}?.matches(':popover-open') && !__vibecastTv.covering");
        Assert.Contains(says, await page.Evaluate($"{box}.shadowRoot.textContent"));
        Assert.Equal("null", await page.Evaluate("__vibecastTv.now()"));
        Assert.Contains($"\\\"why\\\":\\\"{why}\\\"", await page.Evaluate("localStorage.told"));
        Assert.Equal("\"1\"", await page.Evaluate("localStorage.plays"));
        if (fromTheRows)
        {
            await page.Press("Backspace", 8);
            await page.Until(d => Shows(d, "home", "Sample One"), "the screen after Back");
            await page.Wait("location.pathname === '/'");
            Assert.Equal("false", await page.Evaluate($"!!{box}"));
            return;
        }
        await page.Evaluate("localStorage.may = 1, 0");
        await page.Press("ArrowDown", 40);
        await page.Press("Enter", 13);
        await page.Wait($"document.querySelector('video')?.currentTime > 0 && !{box}");
        Assert.Equal("true", await page.Evaluate("localStorage.plays == 2 && !!__vibecastTv.now()"));
        Assert.Empty(page.Errors);
    }

    /// <summary>
    /// The page of the small picture of a party: the website is never seen, with its question about cookies or without a film, and also not after it has loaded anew.
    /// The question stays unanswered.
    /// </summary>
    [Fact]
    public async Task TheCornerShowsOnlyTheFilm()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("crunchyroll-film", end.Token);
        await page.AddScript(AppScripts.OnlyFilm);
        await page.AddScript("""
            addEventListener('DOMContentLoaded', () => {
              const ask = document.createElement('div');
              ask.id = 'cookies';
              ask.innerHTML = '<p>We use cookies</p><button style="visibility: visible">Accept all</button>';
              ask.style.cssText = 'position: fixed; inset: 0; z-index: 2147483647; background: #fff; visibility: visible';
              document.body.append(ask);
              ask.querySelector('button').onclick = () => localStorage.accepted = 1;
              if (localStorage.none) setTimeout(() => document.querySelectorAll('video').forEach(v => v.remove()), 50);
            });
            window.seen = () => [...document.querySelectorAll('html, html *')].filter(e => e !== document.documentElement && getComputedStyle(e).visibility !== 'hidden' && e.getClientRects().length).map(e => e.localName).join();
            """);
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com/watch/E23EN");
        await page.Wait("document.getElementById('cookies')");
        await page.Wait("__vibecast.only()");
        Assert.Equal("\"video\"", await page.Evaluate("seen()"));
        // Its player ended and the website is all there is.
        await page.Evaluate("localStorage.none = 1, location.reload()");
        await page.Wait("localStorage.none && document.readyState === 'complete' && document.getElementById('cookies') && !document.querySelector('video')");
        Assert.Equal("false", await page.Evaluate("__vibecast.only()"));
        Assert.Equal("\"\"", await page.Evaluate("seen()"));
        Assert.Equal("true", await page.Evaluate("!localStorage.accepted"));
        Assert.Empty(page.Errors);
    }

    /// <summary>Closing a film brings the screen back as it was, first on the page of the film and then on the site's first page.</summary>
    [Fact]
    public async Task AFilmShrinksIntoItsCard()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("/", end.Token);
        await page.Until(d => Shows(d, "home", "Sample One") && AppScreenTests.Filled(d) >= 3, "the screen");
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/E23EN' && document.querySelector('video')?.currentTime > 0 && !__vibecastTv.covering");
        await page.Evaluate("window.first = null, setInterval(() => { const d = JSON.parse(__vibecastTv.describe()); if (d.leaving && !d.busy) localStorage.shrinks = d.title + ' ' + d.rows.filter(r => !r.endsWith(':0')).length; const v = document.querySelector('video:popover-open'); if (v) localStorage.itself = Math.round(v.getBoundingClientRect().width); }, 20), __vibecast.back()");
        await page.Wait("location.pathname === '/'");
        await page.Until(d => Shows(d, "home", "Sample One") && !d.GetProperty("leaving").GetBoolean(), "the screen on its own page");
        Assert.Matches("Sample One [3-9]", await page.Evaluate("localStorage.shrinks"));
        Assert.True(await page.Evaluate("localStorage.itself < innerWidth / 2") == "true", "its last width: " + await page.Evaluate("localStorage.itself")); // The film itself, not only its picture.
        // It is asked for anew, and still the same.
        await Task.Delay(500, end.Token);
        var after = await page.Until(d => Shows(d, "home", "Sample One"), "the screen afterwards");
        Assert.Equal("Continue watching:2", after.GetProperty("rows")[0].GetString());
        await page.Press("ArrowRight", 39);
        await page.Until(d => Shows(d, "home", "Sample Film"), "the next title");
        Assert.Empty(page.Errors);
    }
}

/// <summary>What was watched on Crunchyroll, for VibeCast's suggestions.</summary>
public class CrunchyrollSeenTests(HeadlessEdge edge) : CrunchyrollScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task EachSeriesComesOnceWithItsLatestTime()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("crunchyroll-film", end.Token);
        await page.AddScript(SeenKeeper.Script + """
            Object.defineProperty(window, 'seenTold', { get: () => told.filter(m => m.vibecast === 'seen') });
            const before = window.fetch, json = data => Promise.resolve(new Response(JSON.stringify({ data }), { headers: { 'content-type': 'application/json' } }));
            const one = (id, series, title, episode, at) => ({ date_played: at, panel: { id, type: 'episode', title: episode ? 'E' + episode : title, episode_metadata: { series_id: series, series_title: title, episode, duration_ms: 1400000 } } });
            window.pages = 0;
            window.fetch = (what, o) => {
              const url = String(what?.url || what), page = +url.match(/watch-history.*[?&]page=(\d+)/)?.[1];
              if (page) pages++;
              if (page === 1) return json([one('A2', 'S1', 'Sample Series', '2', '2026-12-20T10:00:00Z'), ...Array.from({ length: 99 }, () => one('A1', 'S1', 'Sample Series', '1', '2026-12-19T10:00:00Z'))]);
              if (page === 2) return json([one('F1', 'S9', 'Sample Film', '', '2026-11-01T10:00:00Z')]);
              if (/objects\/S9/.test(url)) return json([]);
              if (/objects\/S1/.test(url)) return json([{ id: 'S1', series_metadata: { series_launch_year: 2024 } }]);
              return before(what, o);
            };
            """);
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com/");
        await page.Wait("window.seenTold?.length === 2");
        Assert.Equal("\"S1 Sample Series true 1797760800 2024, S9 Sample Film false 1793527200 undefined\"", await page.Evaluate("seenTold.flatMap(m => m.list).map(s => [s.id, s.title, s.series, s.when, String(s.year)].join(' ')).join(', ')"));
        // Not again with every visit.
        await page.Wait("JSON.parse(localStorage.getItem('app'))?.next === 0 && told.some(m => m.what === 'watched: 101 read in 2 parts')");
        await page.Go("https://www.crunchyroll.com/?again");
        await page.Wait("location.search === '?again' && document.readyState === 'complete' && !!window.__vibecastTv");
        await Task.Delay(6500, end.Token);
        Assert.Equal("0", await page.Evaluate("pages"));
        Assert.Empty(page.Errors);
    }
}

/// <summary>Stands in for VibeCast, which keeps how far the history was read, and lets the pauses of 20 seconds pass quickly.</summary>
internal static class SeenKeeper
{
    public const string Script = """
        window.told = []; window.pauses = 0;
        const later = window.setTimeout;
        window.setTimeout = (f, t, ...a) => { if (t === 20000) { pauses++; t = 200; } return later(f, t, ...a); };
        (window.chrome ??= {}).webview = { addEventListener() {}, postMessage: m => {
          told.push(JSON.parse(JSON.stringify(m)));
          if (m.vibecast === 'seenkeep') localStorage.setItem('app', JSON.stringify(m.place));
          if (m.vibecast === 'seenat') later(() => window.__vibecastSeenAt({ last: 0, next: 0, until: 0, fails: 0, rest: 0, tried: 0, asked: 0, read: 0, total: 0, ...JSON.parse(localStorage.getItem('app')) }), 10);
        } };
        """;
}

/// <summary>What was watched on Netflix, for VibeCast's suggestions and its assistant.</summary>
public abstract class NetflixSeenTestsShared(HeadlessEdge edge)
{
    protected readonly HeadlessEdge edge = edge;

    protected async Task<SamplePage> Open(string answer, CancellationToken end)
    {
        var page = await edge.Open("netflix", end);
        await page.AddScript(SeenKeeper.Script + """
            const before = window.fetch; window.parts = []; window.whose = [];
            window.fetch = (what, o) => {
              const url = new URL(String(what?.url || what), location.href);
              if (!/pathEvaluator/.test(url.pathname)) return before(what, o);
              const [, , at] = JSON.parse(url.searchParams.get('callPath')); parts.push(at); whose.push(new URLSearchParams(o.body).get('param'));
              ANSWER
            };
            """.Replace("ANSWER", answer));
        await page.AddScript(AppScripts.Of("netflix", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.netflix.com/browse");
        return page;
    }

    /// <summary>Opens Netflix again, as if the last time was this many hours ago.</summary>
    protected static async Task Later(SamplePage page, int hours, string more = "")
    {
        await page.Evaluate($"(() => {{ const p = JSON.parse(localStorage.getItem('app')); for (const k of ['tried', 'asked', 'rest']) p[k] = Math.max(0, p[k] - {hours} * 3600000); {more} localStorage.setItem('app', JSON.stringify(p)); return true; }})()");
        await page.Go("https://www.netflix.com/browse?later" + hours);
        await page.Wait($"location.search === '?later{hours}' && document.readyState === 'complete' && !!window.__vibecastTv");
    }

    protected static async Task<string> Parts(SamplePage page) => (await page.Evaluate("parts.join(',')")).Trim('"');
    protected static string Noted(string words) => $"window.told?.some(m => m.what === '{words}')";

    /// <summary>220 films, one for each hour.</summary>
    protected const string Films = """
              const all = 220, entry = n => ({ movieID: 1000 + n, title: 'Film ' + n, date: 1797760800000 - n * 3600000 });
              const answer = new Response(JSON.stringify({ jsonGraph: { aui: { viewingActivity: { value: { vhSize: all, viewedItems: Array.from({ length: Math.max(0, Math.min(50, all - at * 50)) }, (_, i) => entry(at * 50 + i)) } } } } }));
              return new Promise(r => setTimeout(r, window.slowly || 0, answer));
            """;
}

public class NetflixSeenTests(HeadlessEdge edge) : NetflixSeenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task EachSeriesComesOnceWithItsLatestEpisode()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("""
              const one = (movieID, title, date, series, seriesTitle) => ({ movieID, title, date, series, seriesTitle });
              const all = [one(22, 'Sample Show: Season 1: Two', 1797760800000, 20, 'Sample Show'), one(21, 'Sample Show: Season 1: One', 1797760000000, 20, 'Sample Show'), one(5, 'Sample: The Film', 1793527200000)];
              return Promise.resolve(new Response(JSON.stringify({ jsonGraph: { aui: { viewingActivity: { value: { vhSize: 3, viewedItems: all } } } } })));
            """, end.Token);
        await page.Wait(Noted("watched: 3 read in 1 part"));
        Assert.Equal("\"20|Sample Show|true|1797760800|Season 1: Two, 5|Sample: The Film|false|1793527200|\"", await page.Evaluate("told.find(m => m.vibecast === 'seen').list.map(s => [s.id, s.title, s.series, s.when, s.last].join('|')).join(', ')"));
        Assert.Equal("""{"guid":"SAMPLE"}""", JsonSerializer.Deserialize<string>(await page.Evaluate("whose[0]")));
        Assert.Empty(page.Errors);
    }
}

public class NetflixSeenAgainTests(HeadlessEdge edge) : NetflixSeenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task AllIsReadOnceWithPausesAndThenOnlyWhatIsNew()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        await using var page = await Open(Films, end.Token);
        await page.Wait(Noted("watched: 220 read in 5 parts"));
        Assert.Equal("0,1,2,3,4", await Parts(page));
        Assert.Equal("4", await page.Evaluate("pauses"));
        Assert.Equal("220", await page.Evaluate("new Set(told.filter(m => m.vibecast === 'seen').flatMap(m => m.list).map(s => s.id)).size"));
        // Soon afterwards nothing is asked for, and later one part is enough.
        await Later(page, 1);
        await Task.Delay(7500, end.Token);
        Assert.Equal("", await Parts(page));
        await Later(page, 200);
        await page.Wait(Noted("watched: 50 read in 1 part"));
        Assert.Equal("0", await Parts(page));
        // After a long time without VibeCast it reads up to the first one it knows.
        await Later(page, 300, "p.last = 1797760800000 - 120 * 3600000;");
        await page.Wait(Noted("watched: 150 read in 3 parts"));
        Assert.Equal("0,1,2", await Parts(page));
        Assert.Empty(page.Errors);
    }
}

public class NetflixSeenStoppedTests(HeadlessEdge edge) : NetflixSeenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task ItGoesOnWhereItStopped()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("if (at === 3 && !/later/.test(location.search)) return new Promise(() => {});" + Films, end.Token);
        await page.Wait("window.parts?.length === 4");
        await Later(page, 1);
        await page.Wait(Noted("watched: 70 read in 2 parts"));
        Assert.Equal("3,4", await Parts(page));
        Assert.Equal("\"0 220\"", await page.Evaluate("(p => p.next + ' ' + p.read)(JSON.parse(localStorage.getItem('app')))"));
    }
}

public class NetflixRefusalTests(HeadlessEdge edge) : NetflixSeenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task AfterARefusalItRestsLongerEachTime()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var page = await Open("return Promise.resolve(new Response('no', { status: 403 }));", end.Token);
        await page.Wait(Noted("watched: Netflix answered 403, 0 read in 0 parts"));
        await Task.Delay(1500, end.Token);
        Assert.Equal("0", await Parts(page));
        await Later(page, 40);
        await Task.Delay(7500, end.Token);
        Assert.Equal("", await Parts(page));
        await Later(page, 9);
        await page.Wait(Noted("watched: Netflix answered 403, 0 read in 0 parts"));
        Assert.Equal("true", await page.Evaluate("JSON.parse(localStorage.getItem('app')).rest > Date.now() + 143 * 3600000"));
    }
}

public class NetflixSlowTests(HeadlessEdge edge) : NetflixSeenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task ASlowAnswerCountsAndThenItRests()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("window.slowly = 4500;" + Films, end.Token);
        await page.Wait(Noted("watched: slow, 50 read in 1 part"));
        Assert.Equal("true", await page.Evaluate("(p => p.next === 1 && p.read === 50 && p.rest > Date.now() + 5 * 3600000)(JSON.parse(localStorage.getItem('app')))"));
    }

    [Fact]
    public async Task WhenNetflixRefusedTheRowsItIsNotAsked()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(Films, end.Token);
        // On a busy PC the first page may have read everything by now, and then the next one has nothing to ask for. So this one begins as if nothing was ever read.
        await page.AddScript("if (location.search === '?again') { localStorage.removeItem('app'); localStorage.setItem('vibecast-refused', Date.now() - 86400000); }");
        await page.Go("https://www.netflix.com/browse?again");
        await page.Wait("location.search === '?again' && " + Noted("watched: Netflix refused something else, 0 read in 0 parts"));
        Assert.Equal("", await Parts(page));
    }
}

public class NetflixRowsRefusedTests(HeadlessEdge edge) : NetflixSeenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    [Fact]
    public async Task ARefusalOfTheRowsStopsFurtherQuestions()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("netflix", end.Token);
        await page.AddScript("""
            const before = window.fetch; window.asked = 0;
            window.fetch = (what, o) => {
              if (!/graphql/.test(String(what?.url || what))) return before(what, o);
              asked++;
              return Promise.resolve(new Response('no', { status: 429 }));
            };
            """);
        await page.AddScript(AppScripts.Of("netflix", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.netflix.com/browse");
        await page.Wait("window.asked > 0");
        await Task.Delay(3000, end.Token);
        var first = int.Parse(await page.Evaluate("asked"));
        await Task.Delay(4000, end.Token);
        Assert.Equal(first, int.Parse(await page.Evaluate("asked")));
        Assert.InRange(first, 1, 10);
        Assert.Equal("true", await page.Evaluate("localStorage.getItem('vibecast-refused') > 0"));
    }
}

/// <summary>While only the host of a party may pause, nothing that a guest presses moves the film.</summary>
public class YouTubeGuestTests(HeadlessEdge edge) : AppProgressTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>While only the host of a party may pause, YouTube stays as it is too, and goes where the party says.</summary>
    [Fact]
    public async Task AGuestWhoMayNotPauseCannotOnYouTube()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("youtube-film", "youtube", "https://www.youtube.com/watch?v=sample00001", "window.refused = 0; (window.chrome ??= {}).webview = { postMessage: m => { if (m.vibecast === 'barred') refused++; }, addEventListener() {} };", end.Token);
        await page.Wait("window.__vibecastWatch && JSON.parse(window.__vibecastWatch.describe()).active");
        await page.Evaluate("window.polls = setInterval(() => __vibecast.fixed(true), 200), __vibecast.fixed(true), 0");
        var times = 0;
        foreach (var (key, code) in new[] { ("Enter", 13), (" ", 32), ("ArrowRight", 39), ("PageUp", 33) })
        {
            await page.Press(key, code);
            await page.Wait($"refused > {times++}");
        }
        Assert.Equal("\"20 false 4\"", await page.Evaluate("`${sample.now} ${sample.paused} ${refused}`"));
        await page.Evaluate("__vibecastTv.put(true, 90000), 0");
        Assert.Equal("\"90 true\"", await page.Evaluate("`${sample.now} ${sample.paused}`"));
        await page.Evaluate("clearInterval(polls), __vibecast.fixed(false), 0");
        await page.Press("Enter", 13);
        await page.Wait("!sample.paused");

        // Held for a moment to stay with the others: whoever presses it then means pause, and VibeCast hears of it. After that it goes on as ever.
        await page.Evaluate("window.pauses = 0, chrome.webview.postMessage = m => { if (m.vibecast === 'pauses') pauses++; }, __vibecast.brief(60000), __vibecastTv.put(true), 0");
        await page.Press("Enter", 13);
        await page.Wait("pauses === 1");
        Assert.Equal("true", await page.Evaluate("sample.paused"));
        await page.Press("Enter", 13);
        await page.Wait("!sample.paused");
        Assert.Equal("1", await page.Evaluate("pauses"));
        Assert.Empty(page.Errors);
    }
}

/// <summary>The same in Crunchyroll.</summary>
public class CrunchyrollGuestTests(HeadlessEdge edge) : CrunchyrollScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    /// <summary>The characters of a party let the buttons through, so those say where they are, and that they have gone again.</summary>
    [Fact]
    public async Task TheButtonsSayWhereTheyAre()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("/watch/E22", end.Token);
        await page.Wait("window.film = document.querySelector('video')?.currentTime > 0 && !document.querySelector('video').paused && document.querySelector('video')");
        await page.Wait("!JSON.parse(__vibecastTv.describe()).load"); // The screen waits until the film moves. One that is made to stand still before that never gets there, and the bar stays.
        await page.Evaluate("Object.defineProperties(film, { duration: { get: () => 1200 }, currentTime: { get: () => 300, set() {} } }), window.fronts = [], chrome.webview.postMessage = m => { if (m.vibecast === 'front') fronts.push(m); }, 0");
        await page.Press("ArrowDown", 40);
        await page.Wait("fronts.at(-1)?.on && fronts.at(-1).shapes.length >= 15");
        Assert.Equal("true", await page.Evaluate("fronts.at(-1).shapes.length % 5 === 0 && fronts.at(-1).shapes.every(n => n >= 0 && n <= 1) && fronts.at(-1).shapes[1] > 0.7"));
        await page.Wait("fronts.at(-1).on === false && fronts.at(-1).shapes.length === 0");
        Assert.Empty(page.Errors);
    }

    /// <summary>While only the host may pause, nothing that a guest presses stops or moves the film, not even for a moment. The party itself still does.</summary>
    [Fact]
    public async Task AGuestWhoMayNotPauseCannot()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("/watch/E22", end.Token);
        await page.Wait("window.film = document.querySelector('video')?.currentTime > 0 && !document.querySelector('video').paused && document.querySelector('video')");
        await page.Evaluate("window.stops = 0, window.jumps = 0, film.addEventListener('pause', () => stops++), film.addEventListener('seeking', () => jumps++), window.refused = () => (localStorage.told.match(/barred/g) || []).length, window.polls = setInterval(() => __vibecast.fixed(true), 200), __vibecast.fixed(true), 0");
        var times = 0;
        async Task Refused(Func<Task> does)
        {
            await does();
            await page.Wait($"refused() > {times}");
            times = int.Parse(await page.Evaluate("refused()"));
        }
        await Refused(() => page.Press(" ", 32));
        await Refused(() => page.Press("ArrowRight", 39));
        await page.Wait("!JSON.parse(__vibecastTv.describe()).load"); // Until the film is really there, the screen keeps the player's own keys away without a word.
        await Refused(() => page.Press("k", 75));
        await Refused(() => page.Click(800, 300));
        await Refused(() => page.Evaluate("__vibecast.toggle()"));
        // The same with a film that has a length, which VibeCast's own timeline moves.
        await page.Evaluate("Object.defineProperties(film, { duration: { get: () => 1200 }, currentTime: { get: () => 300, set: () => jumps++ } }), 0");
        await Refused(() => page.Press("ArrowRight", 39));
        await Refused(() => page.Evaluate("__vibecast.restart()"));
        await Refused(() => page.Press("Enter", 13));
        Assert.Equal("\"0 0 false\"", await page.Evaluate("`${stops} ${jumps} ${film.paused}`"));
        await page.Evaluate("__vibecastTv.put(true, film.currentTime * 1000), 0");
        await page.Wait("film.paused");
        await page.Evaluate("__vibecastTv.put(false, film.currentTime * 1000), 0");
        await page.Wait("!film.paused");

        // The host allows it, which counts at once.
        await page.Evaluate("clearInterval(polls), __vibecast.fixed(false), 0");
        await page.Press(" ", 32);
        await page.Wait("film.paused");
        Assert.Equal($"{times}", await page.Evaluate("refused()"));

        // Held for a moment to stay with the others: a key, and the button of a remote that only means pause. Play goes on.
        await page.Evaluate("__vibecastTv.put(false), 0");
        await page.Wait("!film.paused");
        await page.Evaluate("window.pauses = () => (localStorage.told.match(/pauses/g) || []).length, __vibecast.brief(60000), __vibecastTv.put(true), 0");
        await page.Wait("film.paused");
        await page.Press(" ", 32);
        await page.Wait("pauses() === 1");
        await page.Evaluate("__vibecast.brief(60000), __vibecast.toggle(false), 0");
        await page.Wait("pauses() === 2");
        Assert.Equal("true", await page.Evaluate("film.paused"));
        await page.Evaluate("__vibecast.brief(60000), __vibecast.toggle(true), 0");
        await page.Wait("!film.paused");
        Assert.Equal("2", await page.Evaluate("pauses()"));
        Assert.Empty(page.Errors);
    }

    /// <summary>With a player's own controls it is the same: its buttons to pause and move do nothing, and all others work.</summary>
    [Fact]
    public async Task AGuestCannotPauseWithTheSitesOwnButtons()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("crunchyroll-film", end.Token);
        await page.AddScript("window.told = []; (window.chrome ??= {}).webview = { postMessage: m => told.push(m.vibecast), addEventListener() {} };");
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com/watch/E22");
        await page.Wait("window.film = document.querySelector('video')?.currentTime > 0 && document.querySelector('video')");
        await page.Evaluate("""
            window.did = [];
            for (const [i, name] of ['Pause', 'Skip Intro', 'Subtitles', 'Skip Ad', 'Next Episode', 'Playback speed'].entries()) {
                const b = document.createElement('button');
                b.setAttribute('aria-label', name);
                b.style = `position: fixed; z-index: 9; left: ${100 + i * 100}px; top: 700px; width: 80px; height: 80px`;
                b.onclick = () => did.push(name);
                film.parentElement.append(b);
            }
            window.polls = setInterval(() => __vibecast.fixed(true), 200);
            __vibecast.fixed(true);
            """);
        for (var i = 0; i < 6; i++) await page.Click(140 + i * 100, 740);
        await page.Wait("did.includes('Playback speed')");
        Assert.Equal("\"Subtitles,Skip Ad,Next Episode,Playback speed 2\"", await page.Evaluate("did + ' ' + told.filter(t => t === 'barred').length"));
        await page.Evaluate("clearInterval(polls), __vibecast.fixed(false), 0");
        await page.Click(140, 740);
        await page.Wait("did.at(-1) === 'Pause'");
        Assert.Empty(page.Errors);
    }
}

/// <summary>What a class of tests has of Edge. All classes share a few of them, because each takes seconds to start. Every page is as alone in it as in one of its own.</summary>
public sealed class HeadlessEdge : IAsyncLifetime
{
    private static readonly SemaphoreSlim Door = new(1);
    private static readonly (EdgeProcess? Edge, int Users)[] All = new (EdgeProcess?, int)[3];
    private int _mine;

    public async Task InitializeAsync()
    {
        await Door.WaitAsync();
        try
        {
            _mine = Enumerable.Range(0, All.Length).MinBy(i => All[i].Users);
            All[_mine].Users++;
            if (All[_mine].Edge is not null) return;
            All[_mine].Edge = new EdgeProcess();
        }
        finally { Door.Release(); }
        await All[_mine].Edge!.Start();
    }

    public async Task<SamplePage> Open(string id, CancellationToken end) => await (await All[_mine].Edge!.Ready.WaitAsync(end)).Open(id, end);

    public async Task DisposeAsync()
    {
        EdgeProcess? last = null;
        await Door.WaitAsync();
        try { if (--All[_mine].Users == 0) (last, All[_mine].Edge) = (All[_mine].Edge, null); }
        finally { Door.Release(); }
        if (last is not null) await last.Stop();
    }
}

/// <summary>Edge without a window and with an empty profile of its own. It is part of Windows, and the engine of WebView2.</summary>
internal sealed class EdgeProcess
{
    private readonly TaskCompletionSource<EdgeProcess> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Itself, once it runs, for those who did not start it.</summary>
    public Task<EdgeProcess> Ready => _ready.Task;
    private readonly string _profile = Path.Combine(Path.GetTempPath(), "vibecast-edge-" + Guid.NewGuid().ToString("N"));
    private Process? _edge;
    private string _address = "";

    public async Task Start()
    {
        try { await Run(); _ready.SetResult(this); } catch (Exception e) { _ready.SetException(e); throw; }
    }

    private async Task Run()
    {
        var exe = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }
            .Select(f => Path.Combine(Environment.GetFolderPath(f), "Microsoft", "Edge", "Application", "msedge.exe")).FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("The tests of the streaming apps need Microsoft Edge.");
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "--headless=new", "--remote-debugging-port=0", "--user-data-dir=" + _profile, "--no-first-run", "--no-default-browser-check", "--disable-gpu", "--mute-audio",
            "--disable-extensions", "--disable-sync", "--disable-background-networking", "--disable-component-update", "--window-size=1600,900",
            "--host-resolver-rules=MAP * ~NOTFOUND , EXCLUDE 127.0.0.1", "about:blank" }) start.ArgumentList.Add(a); // Even what slips past the samples goes nowhere.
        _edge = Process.Start(start)!;
        _edge.OutputDataReceived += (_, _) => { };
        _edge.ErrorDataReceived += (_, _) => { };
        _edge.BeginOutputReadLine();
        _edge.BeginErrorReadLine();
        var port = Path.Combine(_profile, "DevToolsActivePort");
        for (var i = 0; i < 300; i++, await Task.Delay(100))
        {
            try { if (File.Exists(port) && await File.ReadAllLinesAsync(port) is [var number, var path, ..]) { _address = $"ws://127.0.0.1:{number}{path}"; return; } }
            catch (IOException) { } // Being written.
        }
        throw new TimeoutException("Edge did not start.");
    }

    public async Task<SamplePage> Open(string id, CancellationToken end)
    {
        var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri(_address), end);
        var page = new SamplePage(socket, id, end);
        await page.Start();
        return page;
    }

    public async Task Stop()
    {
        try { _edge?.Kill(true); if (_edge is not null) await _edge.WaitForExitAsync(); } catch (InvalidOperationException) { }
        _edge?.Dispose();
        for (var i = 0; i < 20 && Directory.Exists(_profile); i++)
            try { Directory.Delete(_profile, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(100); }
    }
}

/// <summary>One page in it, whose every request is answered from the samples.</summary>
public sealed class SamplePage(ClientWebSocket socket, string id, CancellationToken end) : IAsyncDisposable
{
    private static readonly byte[] Dot = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private readonly string _html = File.ReadAllText(Sample(id, "html"));
    private readonly JsonElement[] _answers = File.Exists(Sample(id, "json")) ? JsonSerializer.Deserialize<JsonElement[]>(File.ReadAllText(Sample(id, "json")))! : [];
    private readonly Dictionary<int, TaskCompletionSource<JsonElement>> _asked = [];
    private readonly SemaphoreSlim _turn = new(1);
    private readonly List<string> _errors = [];
    private string? _session, _context;
    private int _last;

    /// <summary>What went wrong in a script and was not caught.</summary>
    public string[] Errors { get { lock (_errors) return [.. _errors]; } }

    private static string Sample(string id, string kind) => Path.Combine(AppContext.BaseDirectory, "Pages", $"{id}.{kind}");

    public async Task Start()
    {
        _ = Listen();
        // A context of its own, so that no app finds what another one kept.
        _context = (await Call("Target.createBrowserContext", new { })).GetProperty("browserContextId").GetString();
        var target = (await Call("Target.createTarget", new { url = "about:blank", browserContextId = _context })).GetProperty("targetId").GetString();
        _session = (await Call("Target.attachToTarget", new { targetId = target, flatten = true })).GetProperty("sessionId").GetString();
        await Call("Page.enable", new { });
        await Call("Runtime.enable", new { });
        await Call("Fetch.enable", new { patterns = new[] { new { urlPattern = "*" } } });
        await Call("Emulation.setFocusEmulationEnabled", new { enabled = true });
        await Call("Emulation.setDeviceMetricsOverride", new { width = 1600, height = 900, deviceScaleFactor = 0.25, mobile = false }); // As large as ever for the page, but nobody looks, and painting costs the most.
    }

    /// <summary>The same for several apps at once, because they mostly wait. Says which ones it went wrong for.</summary>
    public static async Task Each(IEnumerable<(string Id, string At)> all, Func<string, string, Task> look)
    {
        var wrong = await Task.WhenAll(all.Select(async a =>
        {
            try { await look(a.Id, a.At); return null; }
            catch (Exception e) { return $"{a.Id}, {a.At}: {e}"; }
        }));
        if (wrong.Any(w => w is not null)) throw new Xunit.Sdk.XunitException(string.Join("\n\n", wrong.OfType<string>()));
    }

    public Task AddScript(string source) => Call("Page.addScriptToEvaluateOnNewDocument", new { source });
    public Task Go(string url) => Call("Page.navigate", new { url });
    public async Task Press(string key, int code)
    {
        // Both at once: with a wait in between, a busy PC made it a long press, which opens a menu instead.
        await Task.WhenAll(new[] { "rawKeyDown", "keyUp" }.Select(type => Call("Input.dispatchKeyEvent", new { type, key, code = key, windowsVirtualKeyCode = code })).ToArray());
    }

    public async Task Click(int x, int y)
    {
        foreach (var type in new[] { "mousePressed", "mouseReleased" }) await Call("Input.dispatchMouseEvent", new { type, x, y, button = "left", clickCount = 1 });
    }
    /// <summary>Turns the wheel by a notch, 1 is down or to the right, or by a part of one as a touchpad does.</summary>
    public async Task Wheel(int across, int down, double part = 1)
    {
        // The test browser always tells a whole notch, divided by the size of its picture. The page makes up for that with its zoom, so that is where a part goes.
        await Evaluate($"Object.defineProperty(window, 'outerHeight', {{ configurable: true, value: innerHeight * devicePixelRatio * {part.ToString(System.Globalization.CultureInfo.InvariantCulture)} }}), 0");
        await Call("Input.dispatchMouseEvent", new { type = "mouseWheel", x = 600, y = 600, deltaX = across * 100, deltaY = down * 100 });
    }
    public Task Move(int x, int y) => Call("Input.dispatchMouseEvent", new { type = "mouseMoved", x, y });

    /// <summary>The value of an expression as JSON.</summary>
    public async Task<string> Evaluate(string expression)
    {
        var r = await Call("Runtime.evaluate", new { expression, returnByValue = true });
        return r.GetProperty("result").TryGetProperty("value", out var v) ? v.GetRawText() : "null";
    }

    /// <summary>Waits until something is so on the page.</summary>
    public async Task Wait(string condition)
    {
        for (var clock = Stopwatch.StartNew(); await Holds(condition) is false; await Task.Delay(50, end))
            if (clock.Elapsed > TimeSpan.FromSeconds(20)) throw new Xunit.Sdk.XunitException($"{id} never came to: {condition}\nIt told: {await Evaluate("window.__vibecastTv?.describe()")}\nErrors: {string.Join("\n", Errors)}");
    }

    /// <summary>A page that goes on to another one just then answers nothing, and the next one is asked.</summary>
    private async Task<bool> Holds(string condition)
    {
        try { return await Evaluate($"!!({condition})") == "true"; }
        catch (InvalidOperationException e) when (e.Message.Contains("Inspected target navigated or closed")) { return false; }
    }

    /// <summary>Waits until what the screen tells about itself is as wanted.</summary>
    public async Task<JsonElement> Until(Func<JsonElement, bool> wanted, string what)
    {
        var said = "nothing: the screen is not there";
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(20); await Task.Delay(100, end))
        {
            if (JsonSerializer.Deserialize<string?>(await Evaluate("window.__vibecastTv?.describe() ?? null")) is not { } now)
            {
                if (Errors.Length > 0) break; // A script that stopped does not come back.
                continue;
            }
            var d = JsonSerializer.Deserialize<JsonElement>(said = now);
            if (wanted(d)) return d;
        }
        throw new Xunit.Sdk.XunitException($"{id} never showed {what}.\nIt told: {said}\nErrors: {string.Join("\n", Errors)}");
    }

    private async Task<JsonElement> Call(string method, object values)
    {
        var done = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        await _turn.WaitAsync(end);
        try
        {
            var number = ++_last;
            lock (_asked) _asked[number] = done;
            var message = new Dictionary<string, object> { ["id"] = number, ["method"] = method, ["params"] = values };
            if (_session is not null) message["sessionId"] = _session;
            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message), WebSocketMessageType.Text, true, end);
        }
        finally { _turn.Release(); }
        return await done.Task.WaitAsync(end);
    }

    private async Task Listen()
    {
        var piece = new byte[1 << 16];
        try
        {
            while (true)
            {
                using var whole = new MemoryStream();
                WebSocketReceiveResult got;
                do { got = await socket.ReceiveAsync(piece, end); if (got.MessageType == WebSocketMessageType.Close) return; whole.Write(piece, 0, got.Count); } while (!got.EndOfMessage);
                var m = JsonSerializer.Deserialize<JsonElement>(whole.ToArray());
                if (m.TryGetProperty("id", out var number))
                {
                    TaskCompletionSource<JsonElement>? done;
                    lock (_asked) _asked.Remove(number.GetInt32(), out done);
                    if (m.TryGetProperty("error", out var e)) done?.TrySetException(new InvalidOperationException(e.GetRawText())); else done?.TrySetResult(m.GetProperty("result"));
                }
                else if (m.GetProperty("method").GetString() == "Fetch.requestPaused") _ = Answer(m.GetProperty("params"));
                else if (m.GetProperty("method").GetString() == "Runtime.exceptionThrown")
                {
                    var d = m.GetProperty("params").GetProperty("exceptionDetails");
                    lock (_errors) _errors.Add($"{d.GetProperty("text").GetString()} {(d.TryGetProperty("exception", out var x) && x.TryGetProperty("description", out var w) ? w.GetString() : "")} (line {d.GetProperty("lineNumber").GetInt32() + 1})");
                }
            }
        }
        catch (Exception e)
        {
            lock (_asked) foreach (var a in _asked.Values) a.TrySetException(e);
        }
    }

    /// <summary>This page only comes once another one has asked for /slow/go, as over a slow line.</summary>
    public string? Slow { get; set; }
    private readonly TaskCompletionSource _go = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private async Task Answer(JsonElement paused)
    {
        var asked = paused.GetProperty("request");
        string url = asked.GetProperty("url").GetString()!, method = asked.GetProperty("method").GetString()!, kind = paused.GetProperty("resourceType").GetString()!, sent = asked.TryGetProperty("postData", out var p) ? p.GetString()! : "";
        var (status, type, body) = (404, "text/plain", Array.Empty<byte>());
        if (url.EndsWith("/slow/go")) _go.TrySetResult();
        if (kind == "Document" && url == Slow) await _go.Task.WaitAsync(end);
        if (method == "OPTIONS") status = 204;
        else if (_answers.FirstOrDefault(a => url.Contains(a.GetProperty("url").GetString()!) && (!a.TryGetProperty("body", out var b) || sent.Contains(b.GetString()!))) is { ValueKind: JsonValueKind.Object } known)
            (status, type, body) = known.TryGetProperty("text", out var text) ? (200, known.GetProperty("type").GetString()!, Encoding.UTF8.GetBytes(text.GetString()!)) : (200, "application/json", Encoding.UTF8.GetBytes(known.GetProperty("answer").GetRawText()));
        else if (kind == "Document") (status, type, body) = (200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(url.Contains("vibecast-preview.example") ? "" : _html));
        else if (kind == "Image") (status, type, body) = (200, "image/png", Dot);
        var origin = asked.GetProperty("headers").TryGetProperty("Origin", out var o) ? o.GetString()! : "*";
        try
        {
            await Call("Fetch.fulfillRequest", new
            {
                requestId = paused.GetProperty("requestId").GetString(), responseCode = status, body = Convert.ToBase64String(body),
                responseHeaders = new[] { new { name = "content-type", value = type }, new { name = "access-control-allow-origin", value = origin }, new { name = "access-control-allow-headers", value = "client-id, authorization, content-type" } },
            });
        }
        catch (Exception e) when (e is InvalidOperationException or OperationCanceledException or WebSocketException) { } // The page has gone on.
    }

    public async ValueTask DisposeAsync()
    {
        try { _session = null; await Call("Target.disposeBrowserContext", new { browserContextId = _context }); }
        catch (Exception e) when (e is InvalidOperationException or OperationCanceledException or WebSocketException) { }
        socket.Dispose();
        _turn.Dispose();
    }
}
