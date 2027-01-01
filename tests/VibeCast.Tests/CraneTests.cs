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
}

public class CraneSameTests
{
    [Theory, MemberData(nameof(CraneTests.Kinds), MemberType = typeof(CraneTests))]
    public void The_same_presses_give_the_same_game(CraneKind kind)
    {
        Vector3[] Run()
        {
            var g = CraneGame.Of(kind, CraneTests.Films(12), true, 7);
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
}

/// <summary>Takoyaki Drop: ping-pong balls are scooped out of their pool, and dropped over the plate.</summary>
public class CraneScoopTests
{
    private static void Until(CraneGame g, Func<bool> done, string what) { for (var i = 0; !done(); i++) { Assert.True(i < 120 * 60, what); g.Step(default); } }
    private static List<CraneThing> Balls(CraneGame g) => [.. g.Things.Where(t => t.Prize is null)];

    [Fact]
    public void One_scoops_up_balls_and_lets_them_go_over_the_plate()
    {
        for (var seed = 0; seed < 3; seed++)
        {
            var g = (TakoyakiGame)CraneGame.Of(CraneKind.Takoyaki, [], false, seed);
            Assert.Equal(0, g.Held);
            for (var i = 0; i < 30; i++) g.Step(new(new(0.5f, 0), false));
            g.Step(new(default, true));
            Until(g, () => g.Stage == CraneStage.Aiming, "nothing was scooped up");
            Assert.InRange(g.Held, 2, 14);
            var held = Balls(g).Where(t => t.Body.At.Y > g.TheArm.Tip.Y - 0.01f).ToList();
            Assert.Equal(g.Held, held.Count);
            // They stay in the bucket for as long as one steers, and only over the plate.
            for (var i = 0; i < 120 * 2; i++) g.Step(new(new(i < 120 ? -1 : 1, 0.6f), false));
            Assert.Equal(held.Count, g.Held);
            Assert.InRange(g.Carriage.X, TakoyakiGame.Plate.X - TakoyakiGame.Wide * TakoyakiGame.Pitch / 2, g.Size.X / 2);
            for (var i = 0; i < 120 * 2; i++) { var d = TakoyakiGame.Plate - g.Carriage; g.Step(new(new(d.X * 9, -d.Z * 9), false)); }
            g.Step(new(default, true));
            // Where each of them comes down first. Later some leap over the glass around the plate.
            var first = new Dictionary<CraneThing, float>();
            for (var i = 0; i < 90; i++) { g.Step(default); foreach (var t in held) if (t.Body.At.Y < 0.25f && t.Body.Speed.Y > 0) first.TryAdd(t, t.Body.At.Y); }
            Assert.Equal(0, g.Held);
            Assert.Equal(held.Count, first.Count);
            Assert.All(first.Values, y => Assert.InRange(y, -0.02f, 0.20f)); // On the plate, or on another ball.
        }
    }

    [Fact]
    public void A_ball_leaps_back_like_a_ping_pong_ball()
    {
        var g = CraneGame.Of(CraneKind.Takoyaki, [], false, 1);
        var ball = Balls(g)[0];
        Assert.InRange(ball.Body.Mass, 0.0025f, 0.0029f);
        // Onto the flat between four hollows.
        ball.Body.Put((TakoyakiGame.At(7) + TakoyakiGame.At(14)) / 2 + new Vector3(0, 0.30f + TakoyakiGame.Ball, 0), Quaternion.Identity);
        var (high, hit) = (0f, false);
        for (var i = 0; i < 90; i++) { g.Step(default); hit |= ball.Body.Speed.Y > 0; if (hit) high = Math.Max(high, ball.Body.At.Y - TakoyakiGame.Ball); }
        Assert.InRange(high, 0.14f, 0.22f);
    }

    /// <summary>What fell beside the plate comes back at once, what lies in the hollows when the next try begins.</summary>
    [Fact]
    public void Every_ball_comes_back_into_the_pool()
    {
        var g = (TakoyakiGame)CraneGame.Of(CraneKind.Takoyaki, [], false, 2);
        for (var tries = 0; tries < 2; tries++)
        {
            var played = false;
            g.Played += _ => played = true;
            for (var i = 0; i < 30; i++) g.Step(new(new(0, 0.3f), false));
            for (var i = 0; !played; i++) { Assert.True(i < 120 * 120, "a try never ended"); g.Step(new(default, g.Steers && g.Since > 0.5f)); }
        }
        g.Step(new(new(0.1f, 0), false));
        for (var i = 0; i < 120 * 6; i++) g.Step(default);
        var balls = Balls(g);
        Assert.Equal(TakoyakiGame.Many, balls.Count);
        Assert.All(balls, t => Assert.True(t.Body.At is { X: < -0.11f, Y: > -0.08f and < 0.16f, Z: > 0.03f }, $"a ball at {t.Body.At}"));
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

/// <summary>The grip for whoever plays for something to watch. Each machine in a class of its own, so that they run beside each other: they only compute, and Sweets takes longest.</summary>
public abstract class CraneEasyGripTests(CraneKind kind)
{
    [Fact]
    public void The_easy_grip_wins_nearly_always_and_often_several()
    {
        // Sweets has the most to compute by far, so its eight tries are in four machines beside each other.
        var machines = kind == CraneKind.Sweets ? 4 : 1;
        var all = Enumerable.Range(1, machines).AsParallel().Select(seed => CraneBot.Play(kind, 8 / machines, 0.2f, kind == CraneKind.Takoyaki ? 0.008f : 0.03f, seed, false, CraneTests.Films(24), new(CraneGrip.Easy))).ToList();
        var (wins, prizes) = (all.Sum(r => r.Wins), all.Sum(r => r.Prizes));
        Assert.True(wins >= 5, $"{wins} of 8");
        Assert.True(prizes > wins, $"{prizes} prizes");
        Assert.All(all, r => Assert.Equal((0, 0), (r.Escaped, r.Stuck)));
    }
}
public class CraneEasyClassicTests() : CraneEasyGripTests(CraneKind.Classic);
public class CraneEasyCapsulesTests() : CraneEasyGripTests(CraneKind.Capsules);
public class CraneEasyJumboTests() : CraneEasyGripTests(CraneKind.Jumbo);
public class CraneEasyBridgeTests() : CraneEasyGripTests(CraneKind.Bridge);
public class CraneEasyRingsTests() : CraneEasyGripTests(CraneKind.Rings);
public class CraneEasyTowerTests() : CraneEasyGripTests(CraneKind.Tower);
public class CraneEasyTakoyakiTests() : CraneEasyGripTests(CraneKind.Takoyaki);
public class CraneEasySweetsTests() : CraneEasyGripTests(CraneKind.Sweets);
/// <summary>The bridge of a real arcade, and how the claw hangs.</summary>
public class CraneGripTests
{
    [Fact]
    public void A_real_bridge_gives_nothing_for_the_middle_and_the_box_for_its_ends()
    {
        var middle = CraneBot.Play(CraneKind.Bridge, 20, 0.35f, 0.008f, 1, rules: new(CraneGrip.Real), middle: true);
        Assert.Equal(0, middle.Wins);
        var ends = CraneBot.Play(CraneKind.Bridge, 60, 0.35f, 0.004f, 1, rules: new(CraneGrip.Real));
        Assert.InRange(ends.Wins, 4, 30);
    }

    [Theory]
    [InlineData(CraneKind.Classic), InlineData(CraneKind.Jumbo), InlineData(CraneKind.Bridge), InlineData(CraneKind.Capsules), InlineData(CraneKind.Sweets)]
    public void The_claw_calms_down_within_a_second(CraneKind kind)
    {
        var g = CraneGame.Of(kind, [], false, 3);
        for (var i = 0; i < 70; i++) g.Step(new(new(1, 0), false));
        // It stops at once, and then hangs still under the carriage.
        for (var i = 0; i < 160; i++) g.Step(default);
        var off = g.TheArm.Top - g.Carriage;
        Assert.True(new Vector2(off.X, off.Z).Length() < 0.004f * g.Size.Y, $"{off}");
        Assert.True(g.TheArm.Pieces[0].Speed.Length() < 0.02f * g.Size.Y, $"{g.TheArm.Pieces[0].Speed}");
    }
}

/// <summary>What the menu of the machines sets.</summary>
public class CraneRulesTests
{
    /// <summary>Plays with <see cref="CraneBot"/>'s aim until something is won, and says how many prizes were in the machine before and after.</summary>
    private static (int Before, int After, CraneGame Game) Won(bool refill)
    {
        var g = CraneGame.Of(CraneKind.Classic, [], false, 3);
        g.Rules = new(CraneGrip.Strong, Refill: refill);
        int Inside() => g.Things.Count(t => t is { Prize: not null, Won: false });
        var before = Inside();
        var won = 0;
        g.Played += got => won += got.Count;
        for (var tries = 0; tries < 12 && won == 0; tries++)
        {
            var target = g.Things.Where(t => t is { Prize: not null, Won: false }).OrderByDescending(t => t.Body.At.Y).ElementAt(tries % 4);
            for (var i = 0; i < 120 * 6; i++)
            {
                var way = new Vector2(target.Body.At.X - g.Carriage.X, target.Body.At.Z - g.Carriage.Z);
                if (way.Length() < 0.006f) break;
                g.Step(new(way / Math.Max(way.Length(), 0.05f), false));
            }
            g.Step(new(default, true));
            for (var i = 0; i < 120 * 60 && g.Stage != CraneStage.Ready; i++) g.Step(default);
        }
        Assert.True(won > 0, "Nothing won in twelve tries with a strong claw.");
        for (var i = 0; i < 240; i++) g.Step(default);
        return (before, Inside(), g);
    }

    [Fact]
    public void Nothing_is_refilled_until_one_leaves()
    {
        var (before, after, g) = Won(false);
        Assert.True(after < before, $"{before} before, {after} after");
        g.Restock();
        for (var i = 0; i < 120 * 60 && g.Things.Count(t => t is { Prize: not null, Won: false }) < before; i++) g.Step(default);
        Assert.Equal(before, g.Things.Count(t => t is { Prize: not null, Won: false }));
    }

    [Fact]
    public void A_strong_claw_wins_more_than_a_real_one()
    {
        int With(CraneGrip grip) => new[] { 1, 2, 3 }.AsParallel().Sum(seed => CraneBot.Play(CraneKind.Classic, 6, 0.35f, 0.004f, seed, false, null, new(grip, 18)).Wins);
        var (strong, real) = (With(CraneGrip.Strong), With(CraneGrip.Real));
        Assert.True(strong > real, $"{strong} with a strong claw, {real} with a real one");
    }
}

/// <summary>The cases of films.</summary>
public class CraneCaseTests
{
    private static CranePrize Film(int year, string? detail = null) => new("a", "A film") { Kind = CraneKindOf.Film, Year = year, Detail = detail };

    [Fact]
    public void Old_films_come_on_tape_and_newer_ones_on_disc()
    {
        var old = CraneCase.Of(Film(1984))!.Value;
        Assert.Equal((int)StoreMedium.Vhs, old.Print);
        Assert.NotEqual((int)StoreMedium.Vhs, CraneCase.Of(Film(2004))!.Value.Print);
        Assert.NotEqual((int)StoreMedium.Vhs, CraneCase.Of(Film(0))!.Value.Print);
        Assert.Null(CraneCase.Of(new("bear", "Bear")));
    }

    public static TheoryData<float, float, float> Halves => new() { { 0.07f, 0.1f, 0.014f }, { 0.1f, 0.07f, 0.014f }, { 0.014f, 0.1f, 0.07f }, { 0.014f, 0.07f, 0.1f }, { 0.07f, 0.014f, 0.1f }, { 0.1f, 0.014f, 0.07f } };

    /// <summary>However a box lies, its front is on its widest side and its height along the longest.</summary>
    [Theory, MemberData(nameof(Halves))]
    public void A_case_lies_as_the_box_did(float x, float y, float z)
    {
        var box = new Vector3(x, y, z);
        var half = CraneCase.Of(Film(2004))!.Value.In(box);
        var (turn, size) = (CraneCase.Front(half), new[] { half.X, half.Y, half.Z });
        float Along(Vector3 own) { var d = Vector3.Abs(Vector3.Transform(own, turn)); return Vector3.Dot(d, half); }
        Assert.Equal(1, turn.Length(), 0.001f);
        Assert.Equal(size.Max(), Along(Vector3.UnitY), 0.0001f);
        Assert.Equal(size.Min(), Along(Vector3.UnitZ), 0.0001f);
        Assert.Equal(0.1f, size.Max(), 0.0001f);
    }
}
