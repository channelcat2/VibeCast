using System.Numerics;
using VibeCast.Core;
using VibeCast.Core.Physics;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The crane machines, played by <see cref="CraneBot"/>.</summary>
public class CraneTests
{
    public static TheoryData<CraneKind> Kinds => new(Enum.GetValues<CraneKind>());
    internal static List<CranePrize> Films(int many) => [.. Enumerable.Range(0, many).Select(i => new CranePrize($"film{i}", $"Film {i}") { Rarity = (CraneRarity)(i % 5), Size = (CraneSize)(i % 3) })];

    [Theory, MemberData(nameof(Kinds))]
    public void Each_try_ends_and_nothing_leaves_the_machine(CraneKind kind)
    {
        var r = CraneBot.Play(kind, kind == CraneKind.Sweets ? 1 : 4, 0.35f, 0.008f, 3);
        Assert.Equal((0, 0), (r.Stuck, r.Escaped));
        Assert.All(r.Got, id => Assert.Contains(ToyModel.All, t => t.Id == id));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void The_same_presses_give_the_same_game(CraneKind kind)
    {
        Vector3[] Run()
        {
            var g = CraneGame.Of(kind, Films(12), true, 7);
            for (var i = 0; i < 700; i++) g.Step(new(i < 90 ? new(1, 0.4f) : default, i is 150 or 260));
            return [g.Carriage, .. g.Things.Select(t => t.Body.At)];
        }
        Assert.Equal(Run(), Run());
    }
}

/// <summary>The arms, however long somebody waits.</summary>
public class CraneArmTests
{
    /// <summary>In Takoyaki the halves of the bucket went on closing until they lay on top of it, with the ball on them.</summary>
    [Theory, MemberData(nameof(CraneTests.Kinds), MemberType = typeof(CraneTests))]
    public void No_arm_turns_through_its_stops(CraneKind kind)
    {
        var g = CraneGame.Of(kind, [], false, 4);
        var hinges = g.World.Links.OfType<Hinge>().ToList();
        Assert.NotEmpty(hinges);
        void Go(float seconds, Vector2 go = default, bool press = false)
        {
            for (var i = 0; i < seconds * 120; i++)
            {
                g.Step(new(go, press && i == 0));
                Assert.All(hinges, h => Assert.InRange(h.Angle, h.Least - 0.12f, h.Most + 0.12f));
            }
        }
        Go(5);
        Go(1, new(1, 0.5f));
        Go(4);
        Go(5, press: true);
    }

    [Fact]
    public void Every_ball_falls_out_below_the_bucket_and_onto_the_plate()
    {
        for (var seed = 0; seed < 3; seed++)
        {
            var g = CraneGame.Of(CraneKind.Takoyaki, [], false, seed);
            for (var i = 0; i < 120 * 4; i++) g.Step(default); // Somebody looks at it first.
            while (g.Carriage.X < TakoyakiGame.Plate.X || g.Carriage.Z > TakoyakiGame.Plate.Z) g.Step(new(new(g.Carriage.X < TakoyakiGame.Plate.X ? 1 : 0, g.Carriage.Z > TakoyakiGame.Plate.Z ? 1 : 0), false));
            for (var ball = 0; ball < 3; ball++)
            {
                for (var i = 0; i < 120 * 2; i++) g.Step(default);
                var it = g.Things.Last(t => t.Prize is null);
                Assert.InRange(it.Body.At.Y, g.TheArm.Tip.Y - 0.005f, g.TheArm.Pieces[0].Origin.Y);
                g.Step(new(default, true));
                var low = 9f;
                for (var i = 0; i < 90; i++) { g.Step(default); low = Math.Min(low, it.Body.At.Y); Assert.True(it.Body.At.Y < g.TheArm.Pieces[0].Origin.Y); }
                Assert.InRange(low, -0.02f, 0.07f); // On the plate, or on a ball that lies there.
            }
        }
    }

    /// <summary>One that rolled on under the plate was shot up through it, to the roof.</summary>
    [Fact]
    public void A_ball_beside_the_plate_is_gone()
    {
        var g = CraneGame.Of(CraneKind.Takoyaki, [], false, 1);
        g.Step(new(default, true));
        for (var i = 0; i < 30; i++) g.Step(default);
        var ball = g.Things.Last(t => t.Prize is null);
        g.Step(new(default, true));
        for (var i = 0; i < 20; i++) g.Step(default);
        var edge = TakoyakiGame.Plate + new Vector3(0, -0.075f, TakoyakiGame.Deep * TakoyakiGame.Pitch / 2 + 0.03f);
        ball.Body.Put(edge, Quaternion.Identity);
        ball.Body.Speed = new(0, 0, -1);
        for (var i = 0; i < 20; i++) { g.Step(default); Assert.True(ball.Body.At.Y < edge.Y + 0.001f); }
    }
}

/// <summary>What somebody else puts in, in pictures on boxes: the prizes that come back are theirs.</summary>
public class CranePrizeTests
{
    [Theory, MemberData(nameof(CraneTests.Kinds), MemberType = typeof(CraneTests))]
    public void One_prize_or_forty_fill_every_machine(CraneKind kind)
    {
        foreach (var many in new[] { 1, 40 })
        {
            var films = CraneTests.Films(many);
            var g = CraneGame.Of(kind, films, true, 5);
            Assert.Contains(g.Things, t => t.Prize is not null && t.In);
            Assert.All(g.Things, t => Assert.True(t.Prize is null || films.Contains(t.Prize)));
            Assert.All(g.Things.Where(t => t.In && t.Prize is not null), t => Assert.True(float.IsFinite(t.Body.At.Y) && t.Body.At.Y > -0.05f));
        }
    }

    [Fact]
    public void A_kind_machine_lets_somebody_win_what_was_put_in()
    {
        var films = CraneTests.Films(12);
        foreach (var kind in new[] { CraneKind.Classic, CraneKind.Rings })
        {
            var r = CraneBot.Play(kind, 6, 1, 0.004f, 1, false, films);
            Assert.NotEmpty(r.Got);
            Assert.All(r.Got, id => Assert.Contains(films, f => f.Id == id));
        }
    }

    [Fact]
    public void Whoever_does_nothing_drops_the_claw_in_the_end()
    {
        var g = CraneGame.Of(CraneKind.Capsules, [], false, 2);
        var played = 0;
        g.Played += _ => played++;
        g.Step(new(default, true));
        for (var i = 0; i < 120 * 75 && played == 0; i++) g.Step(default);
        Assert.Equal((1, CraneStage.Ready), (played, g.Stage));
    }
}

public class CraneSoundTests
{
    [Fact]
    public void Every_sound_can_be_heard_and_none_is_too_loud()
    {
        foreach (var (name, make) in ToySounds.Crane)
        {
            var s = make();
            Assert.All(s, v => Assert.True(float.IsFinite(v), name));
            Assert.True(s.Max(Math.Abs) is > 0.05f and < 2.5f, $"{name}: {s.Max(Math.Abs)}");
        }
    }

    /// <summary>One that goes around must not click where its end meets its beginning.</summary>
    [Theory, InlineData("loop-motor"), InlineData("loop-winch"), InlineData("loop-music")]
    public void Loops_have_no_seam(string name)
    {
        var s = ToySounds.Crane[name]();
        var usual = Enumerable.Range(1, s.Length - 1).Max(i => Math.Abs(s[i] - s[i - 1]));
        Assert.True(Math.Abs(s[0] - s[^1]) <= usual);
    }
}
