using System.Numerics;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Who is out in Holiday town: they walk around things, not through them, and nobody appears out of nothing.</summary>
public class TownLifeTests
{
    /// <summary>What stands there on every day, as tools/HolidayTown/town.py puts it: x, y and how much room it takes.</summary>
    private static readonly Vector3[] Solid =
    [
        new(-5.4f, 52, 0.4f), new(-5.8f, 63, 0.4f), new(3.2f, 57.2f, 0.4f), new(3.4f, 69, 0.4f), new(22.2f, 58.4f, 0.4f), new(21.4f, 68, 0.4f), new(-1, 79, 0.4f), new(5.2f, 79.5f, 0.4f), new(-3.8f, 91, 0.4f), new(24.5f, 49, 0.4f), new(-11.5f, 57, 0.4f),
        new(3.4f, 60.2f, 0.3f), new(21.8f, 57, 0.3f), new(5.7f, 56.6f, 0.9f), new(-19, 41, 1.2f), new(-25, 45, 1.2f), new(-14.8f, 38.5f, 1.2f), new(22.8f, 42, 1.2f), new(27.5f, 45, 1.2f),
        new(13.6f, 62, 4.6f),
        new(5.2f, 63.4f, 1.5f), new(7.6f, 68, 1.5f), new(20, 65.6f, 1.5f), new(23.2f, 62.6f, 1.5f), new(-9.5f, 62.2f, 1.5f),
    ];
    private static readonly (Vector2 A, Vector2 B)[] Fences = [(new(-13, 47), new(-7.5f, 48.5f)), (new(-7.5f, 48.5f), new(-6.4f, 45)), (new(27, 55.5f), new(31, 53)), (new(31, 53), new(36, 52))];

    private static float Off(Vector2 p, Vector2 a, Vector2 b) => Vector2.Distance(p, a + (b - a) * Math.Clamp(Vector2.Dot(p - a, b - a) / (b - a).LengthSquared(), 0, 1));

    [Fact]
    public void Ways_lead_around_everything()
    {
        var hit = new List<string>();
        for (var w = 0; w < TownLife.Ways.Length; w++)
            for (var s = 0f; s < TownLife.Ways[w].Length; s += 0.25f)
            {
                var p = TownLife.Ways[w].At(s);
                foreach (var o in Solid) if (Vector2.Distance(p, new(o.X, o.Y)) < o.Z) hit.Add($"way {w} at {p}: what stands at {o.X}, {o.Y}");
                foreach (var (a, b) in Fences) if (Off(p, a, b) < 0.3f) hit.Add($"way {w} at {p}: a fence");
                var q = new Vector2((p.X - TownLife.Pond.X) / TownLife.Pond.Z, (p.Y - TownLife.Pond.Y) / TownLife.Pond.W);
                if (q.Length() < 1.02f) hit.Add($"way {w} at {p}: the pond");
            }
        Assert.Equal([], hit);
    }

    [Theory]
    [InlineData(9, 3, 20)]
    [InlineData(0, 1.5f, 14)]
    [InlineData(7, 2, 21)]
    [InlineData(1, 3, 23.9f)]
    public void Everybody_moves_on_smoothly(int day, float season, float hour)
    {
        var (now, then) = (new Vector4[TownLife.Most * 4], new Vector4[TownLife.Most * 4]);
        for (var start = 0.0; start < 20000; start += 997)
        {
            var had = TownLife.Fill(then, start, day, season, hour);
            for (var f = 1; f <= 60; f++)
            {
                var n = TownLife.Fill(now, start + f / 20.0, day, season, hour);
                Assert.InRange(n, 8, TownLife.Most);
                for (var i = 0; i < n; i++)
                {
                    Vector4 at = now[i * 4], what = now[i * 4 + 1];
                    Assert.True(float.IsFinite(at.X + at.Y + at.Z + at.W + what.Y + what.Z));
                    // Whoever was there before is close to where they were. New ones are at the edge of the picture, or still in a door.
                    var near = Enumerable.Range(0, had).Any(k => then[k * 4 + 1].X == what.X && Vector3.Distance(new(then[k * 4].X, then[k * 4].Y, then[k * 4].Z), new(at.X, at.Y, at.Z)) < (what.X is 4 or 6 ? 2.5f : 0.45f));
                    var ahead = at.Y * 0.9962f - (at.Z - 12) * 0.0872f;
                    var outside = Math.Abs(at.X) / ahead / 0.46602f > 1.15f || at.Y < 37.5f;
                    Assert.True(near || outside || now[i * 4 + 3].W < 0.3f || at.Y > 95, $"{what.X} came out of nothing at {at} after {start + f / 20.0}");
                }
                (now, then) = (then, now);
                had = n;
            }
        }
    }

    [Fact]
    public void Skaters_keep_clear_of_each_other_and_of_the_shore()
    {
        var things = new Vector4[TownLife.Most * 4];
        for (var t = 0.0; t < 3000; t += 0.7)
        {
            var n = TownLife.Fill(things, t, 9, 3, 20);
            var on = Enumerable.Range(0, n).Where(i => things[i * 4 + 1].X == (float)TownLife.Kind.Skates).Select(i => new Vector2(things[i * 4].X, things[i * 4].Y)).ToList();
            Assert.Equal(6, on.Count);
            Assert.All(on, p => Assert.True(new Vector2((p.X - TownLife.Pond.X) / TownLife.Pond.Z, (p.Y - TownLife.Pond.Y) / TownLife.Pond.W).Length() < 0.9f));
            for (var i = 0; i < 6; i++) for (var k = 0; k < i; k++) Assert.True(Vector2.Distance(on[i], on[k]) > 0.9f, $"two at {on[i]} after {t}");
        }
    }

    [Fact]
    public void At_night_fewer_are_out_than_in_the_evening()
    {
        var things = new Vector4[TownLife.Most * 4];
        int Out(float hour) => Enumerable.Range(0, 60).Sum(k => TownLife.Fill(things, k * 71, 9, 3, hour));
        Assert.True(Out(3) < Out(19) * 0.6);
        Assert.True(Enumerable.Range(0, 60).Sum(k => TownLife.Fill(things, k * 71, 9, 3, 19, true)) < Out(19));
    }
}
