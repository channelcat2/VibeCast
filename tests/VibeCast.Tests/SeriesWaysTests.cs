using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>On the page of a series it shows that there are more episodes and seasons, before and after, and it leads there.</summary>
public class SeriesWaysTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    /// <summary>A series with seasons of 6, 20 and 4 episodes. Everything before the eighth episode of the second season was watched.</summary>
    private const string Series = """
        window.told = () => JSON.parse(__vibecastTv.describe());
        window.root = () => [...document.querySelectorAll('*')].map(e => e.shadowRoot).find(r => r?.querySelector('.lane'));
        window.episode = n => [...root().querySelectorAll('.season .card')].find(c => c.innerText.includes(`Part 2-${n}`) && c.checkVisibility({ opacityProperty: true, visibilityProperty: true }))?.getBoundingClientRect();
        window.peeks = () => { const [a, b] = [episode(7), [...Array(20).keys()].map(i => episode(i + 1)).filter(Boolean).find(r => r.left < innerWidth && r.right > innerWidth)]; return !!a && !!b && a.right - 132 > 60 && a.left < 132 && innerWidth - b.left >= 60; };
        sessionStorage['vibecast-tv'] ??= JSON.stringify({ trail: [{ screen: 'home' }], now: { screen: 'series', arg: { id: 'S1', title: 'Many' } } });
        const sizes = [6, 20, 4], plain = window.fetch, say = data => Promise.resolve(new Response(JSON.stringify({ data })));
        window.fetch = (what, o) => {
          const url = String(what?.url || what), season = +url.match(/cms\/seasons\/B(\d)\/episodes/)?.[1];
          if (/series\/S1\/seasons/.test(url)) return say(sizes.map((_, i) => ({ id: `B${i + 1}`, title: `Season ${i + 1}`, versions: [] })));
          if (season) return say(Array.from({ length: sizes[season - 1] }, (_, i) => ({ id: `E${season}_${i + 1}`, type: 'episode', title: `Part ${season}-${i + 1}`, description: '', episode_number: i + 1, episode: String(i + 1), season_id: `B${season}`, series_id: 'S1', versions: [], duration_ms: 1440000, images: {} })));
          if (/up_next/.test(url)) return say([{ playhead: 0, fully_watched: false, never_watched: false, panel: { id: 'E2_8', type: 'episode', episode_metadata: { series_id: 'S1', season_id: 'B2' } } }]);
          if (/playheads/.test(url)) return say(['E1_1', 'E1_2', 'E1_3', 'E1_4', 'E1_5', 'E1_6', ...[1, 2, 3, 4, 5, 6, 7].map(n => `E2_${n}`)].map(content_id => ({ content_id, playhead: 1430, fully_watched: true, last_modified: '2026-12-01T00:00:00Z' })));
          return plain(what, o);
        };
        """;

    private async Task<SamplePage> Open(string theme, CancellationToken end)
    {
        var page = await edge.Open("crunchyroll-film", end);
        await page.AddScript($"window.__vibecastTitleTheme = '{theme}';" + Series);
        await page.AddScript(AppScripts.Of("crunchyroll", AppScreenTests.Read));
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.crunchyroll.com/");
        await page.Until(d => NetflixScreenTestsShared.IsOpen(d, "series") && d.GetProperty("title").GetString() == "Part 2-8", "the series at the episode to go on with");
        return page;
    }

    [Theory, InlineData("scene"), InlineData("poster"), InlineData("classic"), InlineData("manga"), InlineData("list")]
    public async Task ItShowsWhatComesBeforeAndAfter(string theme)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open(theme, end.Token);
        if (theme is "scene" or "poster" or "classic") await page.Wait("peeks()"); // Part of the one before, and of one at the right edge.
        else await page.Wait("!!episode(7) && !!episode(9)");
        // The season in focus says where one is, and the ones beside it can be seen by name.
        await page.Wait("[...root().querySelectorAll('h2')].some(h => /(Episode )?8 of 20/.test(h.dataset.at || ''))");
        await page.Wait("['Season 1', 'Season 3'].every(name => [...root().querySelectorAll('h2')].some(h => { const b = h.getBoundingClientRect(); return h.innerText.toLowerCase().includes(name.toLowerCase()) && b.width > 0 && b.right > 0 && b.left < innerWidth && b.bottom > 0 && b.top < innerHeight; }))");
        Assert.Empty(page.Errors);
    }

    /// <summary>With the mouse, the episode at the left edge comes into view with a click, and does not play yet.</summary>
    [Fact]
    public async Task AClickOnTheEpisodeAtTheEdgeOnlyShowsIt()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("scene", end.Token);
        await page.Wait("peeks()");
        await page.Evaluate("(() => { const r = episode(7), c = root().elementFromPoint(r.right - 20, r.top + 40).closest('.card'); for (const [T, what] of [[PointerEvent, 'pointerdown'], [PointerEvent, 'pointerup'], [MouseEvent, 'click']]) c.dispatchEvent(new T(what, { bubbles: true, composed: true, button: 0 })); })()");
        await page.Until(d => NetflixScreenTestsShared.IsOpen(d, "series") && d.GetProperty("title").GetString() == "Part 2-7", "the episode before, still on the page");
        Assert.Equal("true", await page.Evaluate("told().open && !told().busy && !told().covering"));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task RightGoesOnToTheNextSeason()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await Open("scene", end.Token);
        for (var i = 9; i <= 20; i++)
        {
            await page.Press("ArrowRight", 39);
            await page.Until(d => d.GetProperty("title").GetString() == $"Part 2-{i}", $"episode {i}");
        }
        await page.Press("ArrowRight", 39);
        await page.Until(d => d.GetProperty("title").GetString() == "Part 3-1", "the first episode of the next season");
        Assert.Empty(page.Errors);
    }

    /// <summary>The services' own pages, where Right used to stop at the edge of the window.</summary>
    [Fact]
    public async Task ThePagesOfTheServicesGoOnToo()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("series", end.Token);
        await page.AddScript("window.shown = () => [...document.querySelectorAll('[data-way]')].filter(a => +a.style.opacity > 0).map(a => a.dataset.way).join(' '); window.on = () => document.activeElement.id;");
        await page.AddScript(AppScreenTests.Read("remote.js"));
        await page.Go("https://www.disneyplus.com/browse/entity-1");
        await page.Wait("shown() === 'down'"); // Before anything has the focus.
        await page.Press("ArrowDown", 40);
        await page.Wait("document.activeElement.localName === 'button'");
        await page.Press("ArrowDown", 40);
        await page.Wait("on() === 'e1_5' && /down/.test(shown())");
        // Its line is scrolled.
        await page.Press("ArrowLeft", 37);
        await page.Wait("on() === 'e1_4' && e1_4.getBoundingClientRect().left >= 0");
        await page.Press("ArrowDown", 40);
        await page.Wait("/^e2_/.test(on())");
        for (var i = 0; i < 4 && await page.Evaluate("on()") != "\"e2_4\""; i++) { await page.Press("ArrowRight", 39); await page.Wait("/^e2_/.test(on())"); }
        // This one only moves with the site's own button.
        await page.Press("ArrowRight", 39);
        await page.Wait("on() === 'e2_5' && e2_5.getBoundingClientRect().left >= 80");
        await page.Press("ArrowDown", 40);
        await page.Wait("/^e3_/.test(on()) && /up/.test(shown())");
        Assert.Empty(page.Errors);
    }
}
