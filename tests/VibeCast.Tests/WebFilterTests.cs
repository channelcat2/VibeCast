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
}
