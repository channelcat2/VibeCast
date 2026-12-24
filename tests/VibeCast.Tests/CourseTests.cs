using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Real reports come once a minute, late, and after the aircraft has turned.</summary>
public class CourseTests
{
    private const double Each = 1 / 120.0;

    /// <summary>Flies one that turns and changes its speed as at a busy airport, with reports as they really come. Says how it moved in the picture.</summary>
    private static (double Slowest, double Fastest, double Jerk, double Turn, double Apart, double Last) Fly(int seed, double knots, double turns)
    {
        var chance = new Random(seed);
        var (e, n, speed, heading, climb, feet) = (-20.0, 5.0, knots * 1.852 / 3600, chance.NextDouble() * 6, 0.0, 9000.0);
        var (turning, next, answer) = (0.0, 0.0, 0.0);
        (double E, double N, double Feet, double Speed, double Heading, double Climb, double At) said = default;
        var c = new Course();
        var (slowest, fastest, jerk, turn, apart, last) = (9.0, 0.0, 0.0, 0.0, 0.0, 0.0);
        double before = 0;
        for (var t = 0.0; t < 900; t += Each)
        {
            if (t >= next) { next = t + 20 + chance.NextDouble() * 70; turning = chance.Next(3) == 0 ? (chance.NextDouble() - 0.5) * turns : 0; climb = (chance.NextDouble() - 0.5) * 3000; }
            heading += turning * Each; e += Math.Sin(heading) * speed * Each; n += Math.Cos(heading) * speed * Each; feet = Math.Clamp(feet + climb / 60 * Each, 1000, 40000);
            if (t >= answer)
            {
                // Up to 15 seconds old, and the clock of whoever sent it is a bit off.
                var (age, off) = (chance.NextDouble() * 15, chance.NextDouble() * 4 - 2);
                said = (e - Math.Sin(heading) * speed * off, n - Math.Cos(heading) * speed * off, feet, speed * (1 + (chance.NextDouble() - 0.5) * 0.04), heading + (chance.NextDouble() - 0.5) * 0.03, climb, t);
                answer = t + 60 + chance.NextDouble() * 5;
            }
            var later = t - said.At;
            var (te, tn, tf) = (said.E + Math.Sin(said.Heading) * said.Speed * later, said.N + Math.Cos(said.Heading) * said.Speed * later, said.Feet + said.Climb / 60 * later);
            if (!c.Set) c.Put(te, tn, tf, said.Speed, said.Heading, said.Climb);
            var (x, y, was) = (c.East, c.North, c.Heading);
            c.Fly(Each, te, tn, tf, said.Speed, said.Heading, said.Climb);
            var v = Math.Sqrt((c.East - x) * (c.East - x) + (c.North - y) * (c.North - y)) / Each / speed;
            if (before > 0) jerk = Math.Max(jerk, Math.Abs(v / before - 1));
            before = v;
            (slowest, fastest, turn, last) = (Math.Min(slowest, v), Math.Max(fastest, v), Math.Max(turn, Math.Abs(Math.IEEERemainder(c.Heading - was, Math.Tau)) / Each), c.Off(te, tn));
            apart = Math.Max(apart, last);
        }
        return (slowest, fastest, jerk, turn, apart, last);
    }

    [Theory, InlineData(450, 0.02), InlineData(250, 0.06), InlineData(110, 0.1)]
    public void AnAircraftNeverRushesOrStopsForANewReport(double knots, double turns)
    {
        for (var seed = 0; seed < 12; seed++)
        {
            var f = Fly(seed, knots, turns);
            Assert.InRange(f.Slowest, 0.84, 1.16);
            Assert.InRange(f.Fastest, 0.84, 1.16);
            Assert.InRange(f.Jerk, 0, 0.001); // From picture to picture.
            Assert.InRange(f.Turn, 0, 0.046);
            Assert.InRange(f.Apart, 0, 25);
        }
    }

    [Fact]
    public void ItComesToWhereItShouldBe()
    {
        var c = new Course();
        c.Put(-4, 3, 30000, 0.23, 1.2, 0);
        for (var t = 0.0; t < 300; t += Each) c.Fly(Each, 0.23 * t, 0, 32000, 0.23, Math.PI / 2, 0);
        Assert.InRange(c.Off(0.23 * 300, 0), 0, 0.3);
        Assert.InRange(c.Feet, 31900, 32100);
        Assert.InRange(c.Heading, 1.55, 1.6);
    }

    [Fact]
    public void AHelicopterThatHoversStays()
    {
        var c = new Course();
        c.Put(0, 0, 900, 0, 2, 0);
        for (var t = 0.0; t < 120; t += Each) c.Fly(Each, 0.2, -0.1, 900, 0, 2, 0);
        Assert.InRange(c.Off(0.2, -0.1), 0, 0.01);
        Assert.InRange(c.Heading, 1.99, 2.01);
    }
}
