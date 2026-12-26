using System.Numerics;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Who and what is in Paper valley: everything stands on its hill, is as large as its place says, and nothing jumps.</summary>
public class ValleyTests
{
    private const float Usual = 16 / 18f, Widest = 32 / 18f;
    private static List<PaperPiece> At(ValleyScene scene, double t, float half = Usual, float sun = 40, float season = 1.5f) => [.. scene.At(t, half, sun, season)];
    private static Paper What(PaperPiece p) => (Paper)(int)p.How.X;

    [Fact]
    public void Trees_and_houses_stand_on_their_hill_and_get_smaller_with_the_distance()
    {
        var all = At(new(), 100).Where(p => What(p) is Paper.Tree or Paper.House or Paper.Mill or Paper.Sheep).ToList();
        Assert.True(all.Count(p => What(p) == Paper.Tree) > 80);
        foreach (var p in all)
        {
            var below = p.At.Y - ValleyScene.Crest(p.At.X, (int)MathF.Ceiling(p.At.W));
            // Behind the crest only just, so that the hill hides the feet and nothing hovers.
            Assert.InRange(below, 0.001f, p.At.W % 1 != 0 ? 0.006f : 0.14f);
            Assert.InRange(p.At.Z / ValleyScene.Tall(p.At.Y), 0.9f, 4.2f); // Of the same measure everywhere: how tall a person would be there.
        }
        // What is nearer is laid down later.
        var hills = At(new(), 100).Select(p => MathF.Ceiling(p.At.W)).ToList();
        Assert.Equal(hills.Order(), hills);
    }

    [Theory]
    [InlineData(Usual, 40, 1.5f), InlineData(Widest, 40, 3.4f), InlineData(Widest, -30, 0.6f)]
    public void It_is_calm_but_never_empty_and_there_is_room_for_all_of_it(float half, float sun, float season)
    {
        var scene = new ValleyScene(); var (some, front, looks) = (0, 0, 0);
        for (var t = 0; t < 36000; t += 97)
        {
            var all = At(scene, t, half, sun, season);
            Assert.True(all.Count < ValleyScene.Most, $"{all.Count} at {t} s"); // Otherwise some would be missing.
            var people = all.Count(p => What(p) == Paper.Person); looks++; if (people > 0) some++; front += all.Count(p => What(p) == Paper.Person && p.At.W == 5);
            Assert.True(people <= (half == Usual ? 20 : 32), $"{people} at {t} s");
            Assert.InRange(scene.Shows(0, t).Count(), 1, 2); // So many things to discover at a time.
            Assert.True(all.Count(p => What(p) is Paper.Balloon) <= 1 && all.Count(p => What(p) is Paper.Kite) <= 3);
        }
        Assert.True(some > looks * 0.9, $"{some} of {looks}"); Assert.True(front < looks * (half == Usual ? 1.5 : 3.5), $"{front} in front in {looks}"); // Hardly anybody right in front.
    }

    [Theory]
    [InlineData(40, 1.5f), InlineData(40, 3.4f), InlineData(-30, 1.5f)]
    public void Nothing_jumps_or_comes_out_of_nowhere(float sun, float season)
    {
        const float half = Usual, step = 1 / 30f;
        var scene = new ValleyScene();
        var before = At(scene, 1000, half, sun, season);
        for (var i = 1; i < 30 * 240; i++)
        {
            var now = At(scene, 1000 + i * step, half, sun, season);
            foreach (var p in now)
            {
                // Small things may change what they are, these are looked at by who holds them.
                if (What(p) is Paper.Tree or Paper.House or Paper.Small or Paper.Arches or Paper.Train) continue;
                var near = before.Where(b => b.How.X == p.How.X && b.At.W == p.At.W && b.How.Y == p.How.Y).Select(b => Vector2.Distance(new(b.At.X, b.At.Y), new(p.At.X, p.At.Y))).DefaultIfEmpty(9).Min();
                var small = p.At.Z < ValleyScene.Tall(p.At.Y) * 0.25f || What(p) == Paper.Kite && p.Pose.W < 0.25f || What(p) == Paper.Lantern && p.How.W < 0.05f; // It unfolds, or becomes visible.
                var outside = p.At.X + p.Room.Z * p.At.Z < -half + 0.03f || p.At.X + p.Room.X * p.At.Z > half - 0.03f;
                Assert.True(near < 0.012f || small || outside, $"{What(p)} {p.How.Y} at {p.At.X:0.000}, {p.At.Y:0.000} jumped {near:0.000} at {1000 + i * step:0.00} s");
            }
            before = now;
        }
    }

    [Fact]
    public void The_balloon_is_over_the_hills_and_most_of_the_time_to_be_seen()
    {
        var scene = new ValleyScene(); var seen = 0;
        for (var t = 0; t < 7200; t += 10)
        {
            var balloons = At(scene, t).Where(p => What(p) == Paper.Balloon).ToList();
            Assert.All(balloons, b => Assert.True(b.At.Y + 2.5f * b.At.Z < 0.40f && b.At.Y - b.At.Z > 0.02f));
            if (balloons.Any(b => MathF.Abs(b.At.X) < Usual - 0.05f)) seen++;
        }
        Assert.InRange(seen / 720f, 0.7f, 1);
    }

    [Fact]
    public void Another_time_is_another_scene()
    {
        static string Who(List<PaperPiece> all) => string.Join(",", all.Where(p => What(p) == Paper.Person).Select(p => p.How.Y).Order());
        var scene = new ValleyScene();
        Assert.Equal(40, Enumerable.Range(0, 40).Select(i => Who(At(scene, i * 180 + 20))).Distinct().Count());
    }

    [Fact]
    public void Everything_has_its_turn_and_nothing_comes_twice_in_a_row()
    {
        var scene = new ValleyScene(); At(scene, 0);
        var all = Enumerable.Range(0, 400).Select(i => scene.Shows(0, i * 45 + 1).First().What).ToList();
        Assert.All(all.Zip(all.Skip(1)), p => Assert.NotEqual(p.First, p.Second));
        Assert.Equal(9, all.Distinct().Count());
    }

    /// <summary>Wheels turn as far as the train goes, so its place has to change evenly.</summary>
    [Fact]
    public void Trains_come_now_and_then_and_go_evenly()
    {
        var scene = new ValleyScene(); var (there, before) = (0, (PaperPiece?)null);
        for (var i = 0; i < 20000; i++)
        {
            PaperPiece? now = At(scene, i * 0.1).Where(p => What(p) == Paper.Train).Select(p => (PaperPiece?)p).FirstOrDefault();
            if (now is { } a && before is { } b && a.How.Z == b.How.Z && a.How.Y == b.How.Y) Assert.Equal(0.005f * a.How.Z, a.At.X - b.At.X, 0.0004f);
            if (now is not null) there++; before = now;
        }
        Assert.InRange(there / 20000f, 0.2f, 0.6f);
    }
}
