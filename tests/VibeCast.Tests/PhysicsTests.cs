using System.Numerics;
using VibeCast.Core.Physics;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Whether things fall, lie, slip and hang as they do in the world.</summary>
public class PhysicsTests
{
    private static Physical Ground(float friction = 0.5f, Quaternion? turn = null)
    {
        var s = new Physical();
        s.Add(new Solid([Part.Block(new(0, -0.5f, 0), new(5, 0.5f, 5)).Of(friction)], true) { Turn = turn ?? Quaternion.Identity });
        return s;
    }
    private static void Run(Physical s, float seconds, Action? each = null) { for (var i = 0; i < seconds * Physical.Rate; i++) { s.Step(); each?.Invoke(); } }
    private static Solid Box(Physical s, Vector3 at, Vector3 half, float friction = 0.5f, Quaternion? turn = null)
    {
        var b = s.Add(new Solid([Part.Block(Vector3.Zero, half).Of(friction)]));
        b.Put(at, turn ?? Quaternion.Identity);
        return b;
    }

    [Fact]
    public void Something_falls_as_fast_as_it_should()
    {
        var s = Ground();
        var b = Box(s, new(0, 2, 0), new(0.05f));
        b.Drag = 0;
        Run(s, 0.5f);
        Assert.Equal(2 - 9.81f / 2 * 0.25f, b.At.Y, 0.01f);
    }

    [Fact]
    public void A_tower_of_boxes_stands_and_comes_to_rest()
    {
        var s = Ground();
        var all = Enumerable.Range(0, 8).Select(i => Box(s, new(0, 0.05f + i * 0.1005f, 0), new(0.07f, 0.05f, 0.04f))).ToList();
        Run(s, 4);
        for (var i = 0; i < all.Count; i++)
        {
            Assert.Equal(0.05f + i * 0.1f, all[i].At.Y, 0.002f);
            Assert.True(Math.Abs(all[i].At.X) < 0.002f && Math.Abs(all[i].At.Z) < 0.002f, $"box {i} at {all[i].At}");
        }
        Assert.All(all, b => Assert.True(b.Asleep));
    }

    [Theory]
    [InlineData(20, true)]
    [InlineData(32, false)]
    public void On_a_slope_friction_decides(float degrees, bool stays)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, degrees * MathF.PI / 180);
        var s = Ground(0.5f, turn);
        var up = Vector3.Transform(Vector3.UnitY, turn);
        var b = Box(s, up * 0.0301f, new(0.05f, 0.03f, 0.05f), turn: turn); // Slips from 26.6 degrees on.
        Run(s, 1);
        var went = (b.At - up * 0.03f).Length();
        if (stays) Assert.True(went < 0.002f, $"it went {went}");
        else
        {
            var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180);
            Assert.Equal(9.81f * (sin - 0.5f * cos) / 2, went, 0.05f);
        }
    }

    [Fact]
    public void A_ball_rolls_and_one_of_fabric_stops()
    {
        float Rolls(float roll)
        {
            var s = Ground();
            var b = s.Add(new Solid([Part.Ball(Vector3.Zero, 0.04f).Of(0.5f, roll: roll)]) { SpinDrag = 0, Drag = 0 });
            b.Put(new(0, 0.04f, 0), Quaternion.Identity);
            b.Speed = new(0.5f, 0, 0);
            Run(s, 2);
            return b.At.X;
        }
        Assert.Equal(0.5f * 5 / 7 * 2, Rolls(0), 0.06f); // What slipping leaves of its speed.
        Assert.InRange(Rolls(0.004f), 0.05f, 0.4f);
    }

    [Fact]
    public void A_light_ball_bounces()
    {
        var s = Ground();
        var b = s.Add(new Solid([Part.Ball(Vector3.Zero, 0.02f).Of(0.4f, bounce: 0.8f, density: 80)]) { Drag = 0 });
        b.Put(new(0, 0.52f, 0), Quaternion.Identity);
        var (top, touched) = (0f, false);
        Run(s, 0.9f, () => { touched |= b.Speed.Y > 0; if (touched) top = Math.Max(top, b.At.Y); });
        Assert.InRange(top - 0.02f, 0.5f * 0.64f * 0.85f, 0.5f * 0.64f * 1.1f);
    }

    [Fact]
    public void A_box_lies_on_two_bars()
    {
        var s = new Physical();
        s.Add(new Solid([Part.Rod(new(-0.5f, 0, -0.06f), new(0.5f, 0, -0.06f), 0.01f).Of(0.6f), Part.Rod(new(-0.5f, 0, 0.06f), new(0.5f, 0, 0.06f), 0.01f).Of(0.6f)], true));
        var b = Box(s, new(0, 0.0602f, 0), new(0.06f, 0.05f, 0.1f), 0.6f);
        Run(s, 3);
        Assert.Equal(0.06f, b.At.Y, 0.001f);
        Assert.True(b.Asleep);
        // Without one of the bars it falls.
        s = new Physical();
        s.Add(new Solid([Part.Rod(new(-0.5f, 0, -0.06f), new(0.5f, 0, -0.06f), 0.01f).Of(0.6f)], true));
        b = Box(s, new(0, 0.0602f, 0), new(0.06f, 0.05f, 0.1f), 0.6f);
        Run(s, 1);
        Assert.True(b.At.Y < -0.5f);
    }

    [Theory, InlineData(4), InlineData(5), InlineData(6), InlineData(7), InlineData(8), InlineData(9)]
    public void A_heap_of_soft_things_lies_still_and_nothing_sinks(int seed)
    {
        var s = new Physical();
        // Walls as high as the toys fall from, or some bounce out over them.
        s.Add(new Solid([Part.Block(new(0, -0.05f, 0), new(0.3f, 0.05f, 0.3f)), Part.Block(new(-0.35f, 3, 0), new(0.05f, 3, 0.4f)), Part.Block(new(0.35f, 3, 0), new(0.05f, 3, 0.4f)),
            Part.Block(new(0, 3, -0.35f), new(0.4f, 3, 0.05f)), Part.Block(new(0, 3, 0.35f), new(0.4f, 3, 0.05f))], true));
        var r = new Random(seed);
        var all = new List<Solid>();
        for (var i = 0; i < 40; i++)
        {
            var p = s.Add(new Solid([Part.Ball(new(0, 0, 0), 0.05f).Of(0.7f, 0, 18, 0.004f, 90), Part.Ball(new(0, 0.07f, 0.01f), 0.042f).Of(0.7f, 0, 18, 0.004f, 90), Part.Rod(new(-0.03f, -0.02f, 0.03f), new(-0.05f, -0.05f, 0.05f), 0.018f).Of(0.7f, 0, 18, 0.004f, 90)]));
            p.Put(new(r.NextSingle() * 0.4f - 0.2f, 0.1f + i * 0.12f, r.NextSingle() * 0.4f - 0.2f), Quaternion.CreateFromYawPitchRoll(r.NextSingle() * 6, r.NextSingle() * 6, r.NextSingle() * 6));
            all.Add(p);
        }
        Run(s, 9);
        Assert.All(all, p => { Assert.InRange(p.At.Y, 0.02f, 0.9f); Assert.InRange(p.At.X, -0.29f, 0.29f); Assert.InRange(p.At.Z, -0.29f, 0.29f); });
        Assert.True(all.Count(p => p.Asleep) >= 38, $"{all.Count(p => p.Asleep)} lie still");
    }

    [Fact]
    public void Something_on_a_cord_swings()
    {
        var s = new Physical();
        var b = s.Add(new Solid([Part.Ball(Vector3.Zero, 0.02f).Of(0.5f, density: 7000)]) { Drag = 0, SpinDrag = 0 });
        var (sin, cos) = MathF.SinCos(0.15f);
        b.Put(new(sin * 0.5f, 1 - cos * 0.5f, 0), Quaternion.Identity);
        s.Add(new Cord(b, Vector3.Zero) { From = new(0, 1, 0), Long = 0.5f });
        var (times, was, t) = (new List<float>(), b.At.X, 0f);
        Run(s, 5, () => { t += 1 / Physical.Rate; if (was < 0 && b.At.X >= 0) times.Add(t); was = b.At.X; });
        Assert.Equal(2 * MathF.PI * MathF.Sqrt(0.5f / 9.81f), times[1] - times[0], 0.02f);
        Assert.Equal(0.5f, (b.At - new Vector3(0, 1, 0)).Length(), 0.002f);
    }

    [Fact]
    public void Two_prongs_hold_a_box_only_as_strongly_as_they_press()
    {
        // Two plates on hinges press a box of 300 g from both sides. Friction of 0.5 on both sides holds it from 3 N each on.
        float Falls(float torque)
        {
            var s = new Physical();
            var top = s.Add(new Solid([Part.Block(new(0, 0.2f, 0), new(0.1f, 0.01f, 0.03f))], true));
            foreach (var g in new[] { -1, 1 })
            {
                var prong = s.Add(new Solid([Part.Block(new(g * 0.055f, 0.1f, 0), new(0.004f, 0.1f, 0.02f)).Of(0.5f)], mass: 0.05f) { Restless = true });
                foreach (var o in s.Solids) o.Family = 1;
                s.Add(new Hinge(top, prong, new(g * 0.055f, 0.2f, 0), Vector3.UnitZ) { Wish = -g * 2, Strength = torque });
            }
            var b = Box(s, new(0, 0.05f, 0), new(0.05f, 0.05f, 0.05f), 0.5f);
            var by = 0.3f / b.Mass;
            s.Remove(b);
            b = s.Add(new Solid([Part.Block(Vector3.Zero, new(0.05f)).Of(0.5f, density: 200 * by)]));
            b.Put(new(0, 0.03f, 0), Quaternion.Identity);
            Run(s, 2);
            return 0.03f - b.At.Y;
        }
        Assert.InRange(Falls(1.5f), -0.03f, 0.02f);
        Assert.True(Falls(0.12f) > 1);
    }

    [Fact]
    public void The_same_start_gives_the_same_end()
    {
        Vector3 Once()
        {
            var s = Ground();
            var r = new Random(7);
            for (var i = 0; i < 20; i++) Box(s, new(r.NextSingle() * 0.1f, 0.1f + i * 0.1f, r.NextSingle() * 0.1f), new(0.03f, 0.05f, 0.04f), 0.5f, Quaternion.CreateFromYawPitchRoll(i, i * 2, i * 3));
            Run(s, 3);
            return s.Solids.Aggregate(Vector3.Zero, (a, b) => a + b.At);
        }
        Assert.Equal(Once(), Once());
    }
}
