namespace VibeCast.Core;

/// <summary>
/// How an aircraft flies in the picture. What is known of it comes once a minute, late and after it has turned, so it is never quite where the last
/// report made it fly. Pulling it there would make it rush, stop or slide sideways, and everything around the camera with it. So it is steered there like an
/// aircraft: in soft curves, and hardly faster or slower than it really is.
/// </summary>
public sealed class Course
{
    /// <summary>Kilometres to the east and to the north, and feet above the sea.</summary>
    public double East, North, Feet;
    /// <summary>Kilometres in a second, where its nose points in radians, how fast that turns, and feet in a minute.</summary>
    public double Speed, Heading, Turns, Climb;
    /// <summary>It has a place already.</summary>
    public bool Set { get; private set; }

    /// <summary>So much faster or slower than reported it may be, to get where it should be.</summary>
    public const double Spare = 0.12;
    private const double Ahead = 35, Hovers = 0.02, MostTurn = 0.045;

    public void Put(double east, double north, double feet, double speed, double heading, double climb)
    {
        (East, North, Feet, Speed, Heading, Turns, Climb, Set) = (east, north, feet, speed, heading, 0, climb, true);
    }

    /// <summary>How far it is from where it should be, in kilometres.</summary>
    public double Off(double east, double north) => Math.Sqrt((east - East) * (east - East) + (north - North) * (north - North));

    /// <summary>Flies on for so many seconds, towards where the reports have it by now.</summary>
    public void Fly(double gone, double east, double north, double feet, double speed, double heading, double climb)
    {
        for (; gone > 0; gone -= 0.1) Step(Math.Min(gone, 0.1), east, north, feet, speed, heading, climb);
    }

    private void Step(double gone, double east, double north, double feet, double speed, double heading, double climb)
    {
        var (e, n) = (east - East, north - North);
        double Near(double seconds) => 1 - Math.Exp(-gone / seconds);
        double want;
        if (speed < Hovers)
        {
            // A helicopter in one place, or something that only rolls.
            (East, North) = (East + e * Near(12), North + n * Near(12));
            (want, Speed) = (heading, Speed + (speed - Speed) * Near(4));
        }
        else
        {
            var (s, c) = Math.SinCos(heading);
            var along = e * s + n * c;
            // It aims for a point further on along the way that was reported, so it comes onto that by itself. Never for one behind it.
            var far = speed * Ahead + Math.Max(0, -along);
            want = Math.Atan2(e + s * far, n + c * far);
            Speed += (speed * (1 + Math.Clamp(along / (speed * 60), -Spare, Spare)) - Speed) * Near(4);
        }
        var turn = Math.Clamp(Math.IEEERemainder(want - Heading, Math.Tau) * 0.3, -MostTurn, MostTurn);
        Turns += (turn - Turns) * Near(1.5);
        Heading = Math.IEEERemainder(Heading + Turns * gone, Math.Tau);
        (East, North) = (East + Math.Sin(Heading) * Speed * gone, North + Math.Cos(Heading) * Speed * gone);
        Climb += (climb + Math.Clamp((feet - Feet) * 2, -1500, 1500) - Climb) * Near(2.5);
        Feet = Math.Max(0, Feet + Climb / 60 * gone);
    }
}
