using System.Runtime.CompilerServices;
using System.Text.Json;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The canvas that draws a filter over the video of a website, see filter.js.</summary>
public class WebFilterTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    private static string Source(string name, [CallerFilePath] string file = "") => File.ReadAllText(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "src", "VibeCast", name)));

    // A page with one video of a plain colour that fills it, and VibeCast's side: it answers with a filter of one step, which swaps red and blue.
    private static string Page(string more) => $$"""
        (async () => {
          const heard = [];
          window.chrome ??= {};
          window.chrome.webview = { postMessage(m) {
            if (m.vibecast !== 'filter') return;
            heard.push(m);
            if (m.size && !window.quiet) setTimeout(() => window.__vibecastFilter?.use({ turn: m.turn, size: m.size, layers: [], timeAt: 0, numberAt: 4, shaders: [`#version 300 es
              precision highp float;
              uniform sampler2D Src_at;
              layout(std140) uniform Frame { vec4 F; };
              uniform highp float Flip;
              in vec2 v_Uv;
              out vec4 o;
              void main() { o = vec4(texture(Src_at, v_Uv).bgr, 1.) + F * 0.; }`],
              turns: [[{ shader: 0, to: -1, source: -1, a: -2, b: -2, part: m.to, constants: btoa('\0'.repeat(16)) }]] }));
          } };
          const wait = async (what, ms = 8000) => { const until = performance.now() + ms; while (!what() && performance.now() < until) await new Promise(r => setTimeout(r, 30)); return !!what(); };
          document.body.replaceChildren();
          const from = document.createElement('canvas');
          from.width = 320; from.height = 180;
          const pen = from.getContext('2d');
          setInterval(() => { pen.fillStyle = 'rgb(220, 40, 10)'; pen.fillRect(0, 0, 320, 180); }, 30);
          const film = document.createElement('video');
          film.muted = true;
          film.setAttribute('style', 'position: absolute; left: 0; top: 0; width: 640px; height: ' + innerHeight + 'px; object-fit: cover');
          document.body.append(film);
          film.srcObject = from.captureStream(30);
          await film.play();
          const over = () => document.querySelector('.vibecast-filter'), shows = () => !!over() && getComputedStyle(over()).display !== 'none';
          const colour = () => { const c = document.createElement('canvas'); c.width = c.height = 1; const p = c.getContext('2d'); p.drawImage(over(), 0, 0, 1, 1); return [...p.getImageData(0, 0, 1, 1).data].slice(0, 3); };
          const run = () => { {{Source("filter.js")}} };
          {{more}}
        })().then(r => window.done = r, e => window.done = { broke: String(e) }), 0
        """;

    private async Task<JsonElement> Run(string more)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await using var page = await edge.Open("twitch", end.Token);
        await page.Evaluate(Page(more));
        while (true)
        {
            await Task.Delay(50, end.Token);
            if (await page.Evaluate("window.done ?? null") is { Length: > 4 } said) return JsonDocument.Parse(said).RootElement;
        }
    }

    [Fact]
    public async Task DrawsOverTheVideoAndLeavesNothingBehind()
    {
        var got = await Run("""
            run();
            const drew = await wait(shows);
            let c = null;
            await new Promise(r => { const look = () => film.requestVideoFrameCallback(() => { c = colour(); c[0] + c[1] + c[2] > 0 ? r() : look(); }); look(); setTimeout(r, 4000); });
            const a = film.getBoundingClientRect(), b = over()?.getBoundingClientRect(), place = b && [a.left - b.left, a.top - b.top, a.width - b.width, a.height - b.height];
            film.style.transform = 'translate(50px, 20px) scale(.4)';
            await new Promise(r => setTimeout(r, 400));
            const d = film.getBoundingClientRect(), e = over()?.getBoundingClientRect(), moved = e && [d.left - e.left, d.top - e.top, d.width - e.width, d.height - e.height];
            const still = shows();
            window.__vibecastFilter.off();
            return { drew, c, place, moved, still, left: !!over() || !!window.__vibecastFilter, failed: heard.filter(m => m.failed).map(m => m.failed) };
            """);
        Assert.True(got.GetProperty("failed").GetArrayLength() == 0, got.GetProperty("failed").GetRawText());
        Assert.True(got.GetProperty("drew").GetBoolean());
        Assert.True(got.GetProperty("still").GetBoolean());
        var c = got.GetProperty("c").EnumerateArray().Select(v => v.GetInt32()).ToArray();
        Assert.True(c[2] > 180 && c[0] < 60, string.Join(' ', c)); // Red has become blue.
        foreach (var name in new[] { "place", "moved" }) Assert.All(got.GetProperty(name).EnumerateArray(), v => Assert.InRange(v.GetDouble(), -1, 1));
        Assert.False(got.GetProperty("left").GetBoolean());
    }

    [Fact]
    public async Task ProtectedVideosStayAsTheyAre()
    {
        var got = await Run("""
            Object.defineProperty(film, 'mediaKeys', { get: () => ({}) });
            run();
            await wait(() => heard.some(m => m.failed), 3000);
            await new Promise(r => setTimeout(r, 300));
            return { said: heard.map(m => m.failed ?? 'else'), shown: shows() };
            """);
        Assert.Equal("[\"protected\"]", got.GetProperty("said").GetRawText());
        Assert.False(got.GetProperty("shown").GetBoolean());
    }

    [Fact]
    public async Task SmallVideosAndAnUnansweredPageStayAsTheyAre()
    {
        var got = await Run("""
            film.style.height = innerHeight * .4 + 'px';
            run();
            await new Promise(r => setTimeout(r, 700));
            const small = heard.length;
            window.quiet = true;
            film.style.height = innerHeight + 'px';
            await wait(() => heard.length, 3000);
            await new Promise(r => setTimeout(r, 300));
            return { small, asked: heard.length, shown: shows() };
            """);
        Assert.Equal(0, got.GetProperty("small").GetInt32());
        Assert.Equal(1, got.GetProperty("asked").GetInt32());
        Assert.False(got.GetProperty("shown").GetBoolean());
    }

    /// <summary>A step writes four textures at once, and the next one reads them all. That is how the networks of the Anime filter hand on their layers.</summary>
    [Fact]
    public async Task OneStepCanWriteFourTextures()
    {
        var got = await Run("""
            window.quiet = true;
            run();
            await wait(() => heard.length);
            const head = `#version 300 es
              precision highp float;
              layout(std140) uniform Frame { vec4 F; };
              uniform highp float Flip;
              uniform sampler2D A_at, A1_at, A2_at, A3_at;
              in vec2 v_Uv;
            `, m = heard[0], constants = btoa('\0'.repeat(16));
            window.__vibecastFilter.use({ turn: m.turn, size: m.size, layers: [{ width: 8, height: 8, full: false, sheets: 4 }], timeAt: 0, numberAt: 4, shaders: [
              head + 'layout(location = 0) out vec4 a; layout(location = 1) out vec4 b; layout(location = 2) out vec4 c; layout(location = 3) out vec4 d; void main() { a = vec4(1, 0, 0, 1); b = vec4(0, .5, 0, 1); c = vec4(0, 0, 1, 1); d = vec4(0, .25, 0, 1) + F * 0.; }',
              head + 'out vec4 o; void main() { o = vec4(texture(A_at, v_Uv).r, texture(A1_at, v_Uv).g + texture(A3_at, v_Uv).g, texture(A2_at, v_Uv).b, 1) + F * 0.; }'],
              turns: [[{ shader: 0, to: 0, source: -1, a: -2, b: -2, part: null, constants }, { shader: 1, to: -1, source: -2, a: 0, b: -2, part: null, constants }]] });
            await wait(shows);
            let c = null;
            await new Promise(r => { const look = () => film.requestVideoFrameCallback(() => { c = colour(); c[0] > 0 ? r() : look(); }); look(); setTimeout(r, 4000); });
            const s = window.__vibecastFilter.state();
            return { c, wrong: s.wrong, error: s.context.getError(), slow: m.slow };
            """);
        Assert.True(got.GetProperty("wrong").ValueKind == JsonValueKind.Null, got.GetRawText());
        Assert.Equal(0, got.GetProperty("error").GetInt32());
        Assert.Equal(0, got.GetProperty("slow").GetInt32());
        var c = got.GetProperty("c").EnumerateArray().Select(v => v.GetInt32()).ToArray();
        Assert.True(c[0] > 250 && c[1] is > 186 and < 196 && c[2] > 250, string.Join(' ', c));
    }

    /// <summary>The graphics card says that it needs 30 ms for a picture, and there are 30 of them in a second. So the page asks for less, and no more often than that helps.</summary>
    [Fact]
    public async Task AsksForLessWhenTheGraphicsCardIsTooSlow()
    {
        var got = await Run("""
            const real = WebGL2RenderingContext.prototype.getExtension;
            Object.assign(WebGL2RenderingContext.prototype, {
              getExtension(n) { return n === 'EXT_disjoint_timer_query_webgl2' ? { TIME_ELAPSED_EXT: 1, GPU_DISJOINT_EXT: 2 } : real.call(this, n); },
              createQuery: () => ({}), beginQuery() {}, endQuery() {}, deleteQuery() {}, getQueryParameter(q, what) { return what === this.QUERY_RESULT_AVAILABLE ? true : heard.at(-1).slow ? 2e6 : 30e6; },
            });
            const parameter = WebGL2RenderingContext.prototype.getParameter;
            WebGL2RenderingContext.prototype.getParameter = function (n) { return n === 2 ? false : parameter.call(this, n); };
            run();
            const less = await wait(() => heard.some(m => m.slow > 0), 15000);
            await new Promise(r => setTimeout(r, 2500));
            const s = window.__vibecastFilter.state(), slow = heard.filter(m => m.size).map(m => m.slow);
            window.__vibecastFilter.again();
            return { less, slow, wrong: s.wrong, afresh: heard.at(-1).slow };
            """);
        Assert.True(got.GetProperty("less").GetBoolean(), got.GetRawText());
        Assert.Equal("[0,1]", got.GetProperty("slow").GetRawText());
        Assert.Equal(0, got.GetProperty("afresh").GetInt32()); // Another filter or preset begins again with all it can do.
    }

    /// <summary>The next video in the same player asks for its own filter, and doesn't keep the one of the video before.</summary>
    [Fact]
    public async Task EachVideoAsksForItsOwn()
    {
        var got = await Run("""
            let id = 'one';
            window.__vibecastWhich = () => ({ video: id, series: 'UC1' });
            run();
            const drew = await wait(shows);
            window.quiet = true;
            id = 'two';
            const asked = await wait(() => heard.at(-1).of?.video === 'two');
            const before = shows();
            window.__vibecastFilter.rest();
            await new Promise(r => setTimeout(r, 600));
            const none = shows(), count = heard.filter(m => m.size).length;
            window.quiet = false;
            id = 'one';
            const back = await wait(() => heard.at(-1).works) && await wait(shows);
            return { drew, first: heard[0].of, asked, before, none, count, back, failed: heard.filter(m => m.failed).length };
            """);
        Assert.Equal("""{"drew":true,"first":{"video":"one","series":"UC1"},"asked":true,"before":false,"none":false,"count":2,"back":true,"failed":0}""", got.GetRawText());
    }

    /// <summary>What YouTube's player says about itself is all that is asked. The channel counts only once it belongs to the same video.</summary>
    [Fact]
    public async Task KnowsTheVideoAndItsChannel()
    {
        await using var page = await edge.Open("youtube", CancellationToken.None);
        await page.Go("https://www.youtube.com/watch?v=dQw-1_x"); // Answered from the samples.
        for (var i = 0; i < 200 && await page.Evaluate("location.hostname.endsWith('youtube.com') && document.readyState === 'complete'") != "true"; i++) await Task.Delay(50);
        await page.Evaluate("""
            document.querySelector('#movie_player')?.remove();
            window.p = Object.assign(document.createElement('div'), { id: 'movie_player', getVideoData: () => ({ video_id: 'dQw-1_x' }), getPlayerResponse: () => ({ videoDetails: { videoId: window.other || 'dQw-1_x', channelId: 'UCabc' } }) });
            document.body.append(p);
            history.replaceState(null, '', '/watch?v=dQw-1_x'), 0
            """);
        await page.Evaluate($"{Source("which.js")}; 0");
        Assert.Equal("""{"video":"dQw-1_x","series":"UCabc"}""", await page.Evaluate("window.__vibecastWhich()"));
        Assert.Equal("""{"video":"dQw-1_x","series":null}""", await page.Evaluate("window.other = 'before', window.__vibecastWhich()"));
        Assert.Equal("""{"video":null,"series":null}""", await page.Evaluate("history.replaceState(null, '', '/feed/you'), window.__vibecastWhich()"));
    }
}
