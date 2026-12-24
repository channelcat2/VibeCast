using System.Runtime.CompilerServices;
using System.Text.Json;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The border of the party's small picture, which moves together with the film in the page.</summary>
public class PartyBorderTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    private static string Common([CallerFilePath] string file = "") => File.ReadAllText(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "src", "VibeCast", "common.js")));

    /// <summary>At every moment its line lies on the edge of the film or just outside of it, on the way there and back, for a film as wide as the window and for one between black sides.</summary>
    [Theory]
    [InlineData(0, 0, 1600, 900)]
    [InlineData(200, 0, 1200, 675)]
    public async Task TheBorderStaysAroundTheFilm(int x, int y, int width, int height)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await using var page = await edge.Open("twitch", end.Token);
        var said = await page.Evaluate($$"""
            (() => {
              {{Common()}}
              const line = 3 / 512, tall = 1.25, move = '450ms cubic-bezier(.3, .7, .1, 1)', r = { x: {{x}}, y: {{y}}, width: {{width}}, height: {{height}} }, corner = { x: .6, y: .5, w: .32, h: .32 };
              vibecastBorder.set('a', btoa('no picture'), tall, line);
              const film = document.createElement('div');
              film.setAttribute('style', `position: fixed; left: 0; top: 0; width: ${r.width}px; height: ${r.height}px; transform-origin: 0 0; transform: translate(${r.x}px, ${r.y}px) scale(1)`);
              document.body.append(film);
              film.getBoundingClientRect();
              const wrong = [];
              const look = (way, start) => {
                start();
                film.style.transition = `transform ${move}`;
                film.style.transform = way === 'in' ? `translate(${corner.x * innerWidth}px, ${corner.y * innerHeight}px) scale(${corner.w * innerWidth / r.width})` : `translate(${r.x}px, ${r.y}px) scale(1)`;
                const all = document.getAnimations(), box = document.querySelector('#vibecast-border');
                if (all.length !== 3) wrong.push(`${way}: ${all.length} movements`);
                for (const a of all) a.pause();
                for (let t = 0; t < 450; t += 10) {
                  for (const a of all) a.currentTime = t;
                  const f = film.getBoundingClientRect(), b = box.getBoundingClientRect(), thick = line * b.width;
                  for (const [side, by] of [['left', f.left - b.left], ['top', f.top - b.top], ['right', b.right - f.right]]) if (by < -1 || by > thick + 1) wrong.push(`${way} ${t} ms ${side}: ${by}`);
                }
                for (const a of all) a.finish();
              };
              look('in', () => vibecastBorder.toCorner(corner, r, move, 450));
              const box = document.querySelector('#vibecast-border'), seen = getComputedStyle(box).opacity;
              look('out', () => vibecastBorder.toWhole(move, 450));
              const after = getComputedStyle(box).opacity;
              vibecastBorder.drop();
              return { wrong, seen, after, left: document.querySelectorAll('#vibecast-border').length };
            })()
            """);
        var got = JsonDocument.Parse(said).RootElement;
        Assert.Equal("[]", got.GetProperty("wrong").GetRawText());
        Assert.Equal("1", got.GetProperty("seen").GetString());
        Assert.Equal("0", got.GetProperty("after").GetString());
        Assert.Equal(0, got.GetProperty("left").GetInt32());
    }
}
