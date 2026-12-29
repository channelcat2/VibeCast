using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What a party hears from the film on the page of each service, and what it can do with it. The pages and their films are invented.</summary>
public sealed class PartyPageTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    /// <summary>A film that only has a clock. An advertisement is put into its stream, or has a clock of its own.</summary>
    private const string Film = """
        window.film = (box, sign) => {
          document.body.innerHTML = box;
          const v = document.querySelector('video'), all = { at: 100, since: performance.now(), rate: 1, paused: false, length: 3600, seeks: 0 };
          const now = () => all.paused ? all.at : all.at + (performance.now() - all.since) / 1000 * all.rate, stand = () => { all.at = now(); all.since = performance.now(); };
          v.style.cssText = 'position: fixed; inset: 0; width: 100vw; height: 100vh';
          const has = (name, get, set) => Object.defineProperty(v, name, { configurable: true, get, set });
          has('currentTime', now, t => { stand(); all.at = t; all.seeks++; });
          has('duration', () => all.length); has('readyState', () => 4); has('seeking', () => false); has('ended', () => false); has('paused', () => all.paused);
          has('playbackRate', () => all.rate, r => { stand(); all.rate = r; });
          v.play = async () => { stand(); all.paused = false; }; v.pause = () => { stand(); all.paused = true; };
          window.clock = all; window.placed = now; window.to = t => { stand(); all.at = t; all.seeks++; };
          let before;
          window.advert = (on, own) => { if (own) { stand(); if (on) { before = all.at; all.at = 0; } else all.at = before; } if (on) document.body.insertAdjacentHTML('beforeend', sign); else document.querySelector('[advert]').remove(); };
          window.look = () => window.__vibecastTv.now(false, null, false, false);
        };
        """;

    public static readonly TheoryData<string, string, string, string> All = new()
    {
        { "hulu", "https://www.hulu.com/watch/sample-0001", "<video id=content-video-player></video>", "<div advert class=AdUnitView__adBar>Ad 0:30</div>" },
        { "prime", "https://www.primevideo.com/detail/B0SAMPLE01", "<div id=dv-web-player style='position: fixed; inset: 0'><video></video></div>", "" },
        { "max", "https://play.hbomax.com/video/watch/sample-0001", "<video></video>", "" },
        { "disney", "https://www.disneyplus.com/play/sample-0001", "<disney-web-player><video></video></disney-web-player>", "" },
        { "appletv", "https://tv.apple.com/us/movie/sample/umc.cmc.sample", "<video></video>", "" },
        { "netflix", "https://www.netflix.com/watch/81000001", "<div class=watch-video><video></video></div>", "<div advert data-uia=ads-info-container>Ad 0:30</div>" },
    };

    internal static async Task<SamplePage> Open(HeadlessEdge edge, string id, string url, string box, string sign, CancellationToken end)
    {
        var page = await AppWebsiteTests.Open(edge, id, url, Film, end);
        await page.Wait("document.readyState === 'complete' && window.__vibecastTv");
        await page.Evaluate($"film({JsonSerializer.Serialize(box)}, {JsonSerializer.Serialize(sign)}), 0");
        // Players with a clock of their own beside the one of their video.
        if (id == "disney") await page.Evaluate("""
            (() => { const p = document.querySelector('disney-web-player'); let told = 0; setInterval(() => told = (placed() + 500) * 1000, 250); told = (placed() + 500) * 1000;
              p.mediaPlayer = { seek: ms => to(ms / 1000 - 500), timeline: { info: { get playheadPositionMs() { return told; }, programDurationMs: 7200000, hasEnd: true } } }; })(), 0
            """);
        if (id == "netflix") await page.Evaluate("""
            ((window.netflix ||= {}).appContext ||= { state: {} }).state.playerApp = { getAPI: () => ({ videoPlayer: { getAllPlayerSessionIds: () => ['watch-1'], getVideoPlayerBySessionId: () => player } }) }, window.player = {
              getCurrentTime: () => placed() * 1000, getDuration: () => 3600000, seek: ms => to(ms / 1000), isPaused: () => clock.paused, play: () => document.querySelector('video').play(), pause: () => document.querySelector('video').pause(), getMovieId: () => 81000001 }, 0
            """);
        await page.Wait("look()?.seek");
        return page;
    }

    internal static async Task<double> At(SamplePage page) => JsonSerializer.Deserialize<double>(await page.Evaluate("look().at / 1000"));

    [Theory, MemberData(nameof(All))]
    public async Task APartyCanMoveItAndRunItFaster(string id, string url, string box, string sign)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(edge, id, url, box, sign, end.Token);
        Assert.Equal("[false,false,true]", await page.Evaluate("[look().paused, look().ad, look().paces]"));
        Assert.InRange(await At(page), id == "disney" ? 599 : 99, id == "disney" ? 630 : 130);
        Assert.Equal(id == "disney" ? "7200000" : "3600000", await page.Evaluate("look().length"));
        await page.Evaluate("__vibecastTv.put(false, 900000), 0");
        await page.Wait("look().at > 899000 && look().at < 905000"); // One of them says it only a few times a second.
        // Where it is already it isn't moved, and it can pause where it is.
        await page.Evaluate("clock.seeks = 0, __vibecastTv.put(true, null), 0");
        await page.Wait("look().paused");
        await page.Evaluate("__vibecastTv.put(false, look().at + 100), 0");
        await page.Wait("!look().paused");
        Assert.Equal("0", await page.Evaluate("clock.seeks"));
        await page.Evaluate("__vibecastTv.pace(50), 0");
        Assert.Equal("[1.05,true]", await page.Evaluate("[clock.rate, look().paces]"));
        await page.Evaluate("__vibecastTv.pace(-30), 0");
        Assert.Equal("0.97", await page.Evaluate("clock.rate"));
        // It goes back by itself when nobody asks for it any more.
        await page.Wait("clock.rate === 1");
        // A speed that somebody chose is left alone.
        await page.Evaluate("clock.rate = 1.5, __vibecastTv.pace(50), 0");
        Assert.Equal("[1.5,false]", await page.Evaluate("[clock.rate, look().paces]"));
        Assert.Empty(page.Errors);
    }
}

public sealed class PartyAdvertTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    /// <summary>The clock of the player runs on through an advertisement of one service, and stands still in another. The place in the film is the same.</summary>
    [Theory, InlineData("hulu", false), InlineData("hulu", true), InlineData("netflix", false), InlineData("netflix", true)]
    public async Task AdvertisementsDoNotCount(string id, bool own)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var at = PartyPageTests.All.First(d => (string)d[0] == id).Cast<string>().ToArray();
        await using var page = await PartyPageTests.Open(edge, id, at[1], at[2], at[3], end.Token);
        await page.Evaluate("window.begun = performance.now(), window.from = look().at, look(), 0");
        await Task.Delay(400, end.Token);
        await page.Evaluate($"window.film1 = performance.now() - begun, advert(true, {(own ? "true" : "false")}), 0");
        await page.Wait("look().ad && look().busy && !look().paces");
        await page.Evaluate("__vibecastTv.pace(50), __vibecastTv.put(false, 5000), 0"); // Nothing is done to an advertisement.
        await Task.Delay(3000, end.Token);
        Assert.Equal("[1,0]", await page.Evaluate("[clock.rate, clock.seeks]"));
        await page.Evaluate($"advert(false, {(own ? "true" : "false")}), window.after = performance.now(), 0");
        await page.Wait("!look().ad");
        var off = JsonSerializer.Deserialize<double>(await page.Evaluate("look().at - (from + film1 + performance.now() - after)"));
        Assert.InRange(off, -400, 400);
        foreach (var to in new[] { 900, 50 })
        {
            await page.Evaluate($"__vibecastTv.put(false, {to}000), window.put = performance.now(), 0");
            off = JsonSerializer.Deserialize<double>(await page.Evaluate($"look().at - {to}000 - (performance.now() - put)")); // It plays on until somebody looks.
            Assert.InRange(off, -2000, 500);
        }
        Assert.Empty(page.Errors);
    }
}
