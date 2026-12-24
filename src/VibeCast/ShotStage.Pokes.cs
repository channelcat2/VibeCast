using System.Windows;
using VibeCast.Core;

namespace VibeCast;

// What people throw at each other in a party, and what is seen when that or a slap arrives.
internal sealed unsafe partial class ShotStage
{
    /// <summary>What flies, how large, and how fast it turns.</summary>
    private static readonly Dictionary<string, (string Art, double Size, double Spin)> Flies = new()
    {
        [Pokes.Popcorn] = ("kernel", 0.62, 500), [Pokes.Tomato] = ("tomato", 0.36, 620), [Pokes.Pie] = ("pastry", 0.62, 25), [Pokes.Snowball] = ("snow", 0.62, 200), [Pokes.Balloon] = ("balloon", 0.55, 160),
        [Pokes.Pillow] = ("pillow", 0.70, 420), [Pokes.Duck] = ("ducky", 0.58, 480), [Pokes.Rose] = ("rose", 0.62, 300), [Pokes.Kiss] = ("heart", 0.62, 0),
    };
    private static readonly Dictionary<string, string[]> Lands = new()
    {
        [Pokes.Slap] = ["star", "flash"], [Pokes.Bonk] = ["star"], [Pokes.HighFive] = ["glint", "star"], [Pokes.Hug] = ["heart"], [Pokes.Kiss] = ["heart"],
        [Pokes.Popcorn] = ["kernel"], [Pokes.Tomato] = ["splat0", "splat1", "pulp"], [Pokes.Pie] = ["icing", "blob", "froth", "pastry"], [Pokes.Snowball] = ["slush", "flake"], [Pokes.Balloon] = ["splash", "water"],
        [Pokes.Pillow] = ["feather", "pillow"], [Pokes.Duck] = ["ducky"], [Pokes.Rose] = ["petal", "heart"],
    };
    /// <summary>Where nobody can go over to somebody else, a sign of it flies.</summary>
    private static (string Art, double Size, double Spin) Fly(string what) => Flies.TryGetValue(what, out var f) ? f : ($"poke.{what}", 0.7, 0);
    /// <summary>Everything that can be thrown or land has its picture.</summary>
    internal static IEnumerable<string> Thrown => Pokes.All.Select(k => Fly(k.Id).Art).Concat(Lands.Values.SelectMany(l => l)).Distinct();

    /// <summary>Has the pictures for this ready, from its throw to its end. False when there is nothing to see.</summary>
    public bool ReadyFor(string what, double scale)
    {
        var lands = Lands.GetValueOrDefault(what) ?? ["star"]; // An emoji bursts into small ones.
        if (_at.Scale != scale) { Close(); _art.Clear(); _at.Scale = scale; }
        Ready([Fly(what).Art, .. lands], scale);
        return true;
    }

    /// <summary>It flies from one to the other in an arc, and is there after so many seconds.</summary>
    public void Throw(string what, Point from, Point to, double takes)
    {
        var f = Fly(what);
        lock (_lock)
        {
            var many = what == Pokes.Popcorn ? 12 : 1;
            for (var i = 0; i < many; i++)
            {
                var (at, time) = (many == 1 ? to : new Point(to.X + Some(-26, 26), to.Y + Some(-24, 24)), takes * (many == 1 ? 1 : Some(0.85, 1.05)));
                var high = Math.Clamp((at - from).Length * 0.32, 50, 260) * (many == 1 ? 1 : Some(0.6, 1.3));
                var weight = 8 * high / (time * time);
                var size = f.Size * (many == 1 ? 1 : Some(0.7, 1.1));
                Add(new()
                {
                    Art = f.Art, Layer = 1, X = from.X, Y = from.Y, Vx = (at.X - from.X) / time, Vy = (at.Y - from.Y) / time - weight * time / 2, Weight = weight, Spin = (to.X < from.X ? -1 : 1) * f.Spin * (many == 1 ? 1 : Some(0.5, 1.5)),
                    Life = time, Age = many == 1 ? 0 : -i * 0.008, Look = t => (size * Math.Min(1, 0.5 + t * 5), 1),
                });
            }
        }
        _go.Set();
    }

    /// <summary>It is there.</summary>
    /// <param name="at">The middle of the head.</param>
    /// <param name="side">Where it came from: 1 for the right.</param>
    public void Land(string what, Point at, int side)
    {
        lock (_lock)
        {
            void Bits(string art, int many, double slow, double fast, double weight, double life, double small, double large, double spin = 0)
            {
                for (var i = 0; i < many; i++)
                {
                    var (a, v) = (Some(-Math.PI * 1.05, Math.PI * 0.05), Some(slow, fast));
                    Add(new() { Art = art, Layer = 1, X = at.X + Math.Cos(a) * 14, Y = at.Y + Math.Sin(a) * 12, Vx = Math.Cos(a) * v, Vy = Math.Sin(a) * v, Weight = weight, Life = life, Small = i > 3, Angle = _random.Next(360), Spin = Some(-spin, spin), Look = Grows(small, Some(small, large), 0.2, life) });
                }
            }
            // It stays on the face for a moment, and runs down.
            void Smear(string art, double size, double life) => Add(new() { Art = art, Layer = 1, X = at.X, Y = at.Y, Life = life, Angle = Some(-14, 14), Weight = 26, Look = t => (size * (t < 0.07 ? 0.5 + 0.65 * t / 0.07 : t < 0.15 ? 1.15 - 0.15 * (t - 0.07) / 0.08 : 1), Math.Min(1, (life - t) / 0.4)) });
            void Rise(string art, int many, double size) { for (var i = 0; i < many; i++) Add(new() { Art = art, Layer = 1, X = at.X + Some(-34, 34), Y = at.Y - 14, Vx = Some(-22, 22), Vy = Some(-150, -90), Drag = 0.5, Sway = 40, Phase = Some(0, 6), Angle = Some(-14, 14), Life = 1.6, Age = -i * 0.14, Look = Grows(0.1, size * Some(0.7, 1.1), 0.3, 1.6, 0.5) }); }

            switch (what)
            {
                default:
                    var one = Fly(what).Art;
                    Add(new() { Art = one, Layer = 1, X = at.X, Y = at.Y, Life = 0.34, Look = t => (0.7 + 1.6 * t, 1 - t / 0.34) });
                    Bits(one, 6, 120, 360, 700, 0.8, 0.22, 0.36, 300);
                    break;
                case Pokes.Slap:
                    Add(new() { Art = "flash", Layer = 1, X = at.X + side * 26, Y = at.Y + 6, Angle = _random.Next(360), Life = 0.14, Look = t => (0.55 + 3 * t, 1 - t / 0.14) });
                    Bits("star", 6, 160, 420, 700, 0.8, 0.35, 0.65, 400);
                    break;
                case Pokes.Bonk:
                    // They go around its head.
                    for (var i = 0; i < 5; i++) { var phase = i * Math.Tau / 5; Add(new() { Art = "star", Layer = 1, X = at.X + 34 * Math.Sin(phase), Y = at.Y - 40 + 7 * Math.Cos(phase), Sway = 34 * 4.2, Phase = phase, Spin = 90, Life = 2.0, Look = Grows(0.1, 0.5, 0.25, 2.0) }); }
                    break;
                case Pokes.HighFive:
                    at = new(at.X + side * 40, at.Y - 24);
                    Bits("star", 5, 120, 340, 500, 0.7, 0.25, 0.5, 300);
                    for (var i = 0; i < 4; i++) { var life = Some(0.3, 0.6); Add(new() { Art = "glint", Layer = 1, X = at.X + Some(-28, 28), Y = at.Y + Some(-28, 28), Life = life, Spin = 90, Look = t => (0.8 * Math.Sin(Math.PI * Math.Clamp(t / life, 0, 1)), 1) }); }
                    break;
                case Pokes.Hug: Rise("heart", 7, 0.5); break;
                case Pokes.Kiss: Rise("heart", 5, 0.55); break;
                case Pokes.Popcorn: Bits("kernel", 9, 90, 330, 1100, 0.9, 0.5, 0.7, 500); break;
                case Pokes.Tomato: Smear($"splat{_random.Next(2)}", 0.30, 1.3); Bits("pulp", 12, 120, 430, 1300, 0.7, 0.5, 0.8); break;
                case Pokes.Pie:
                    Smear("icing", 0.32, 1.4);
                    Bits("blob", 7, 90, 330, 1100, 0.8, 0.3, 0.6);
                    Bits("froth", 9, 150, 460, 1200, 0.7, 0.5, 0.9);
                    Add(new() { Art = "pastry", Layer = 1, X = at.X, Y = at.Y + 22, Vx = side * 60, Vy = -60, Weight = 1300, Spin = side * 260, Life = 0.8, Look = Grows(0.5, 0.5, 0.1, 0.8) });
                    break;
                case Pokes.Snowball: Smear("slush", 0.26, 1.1); Bits("flake", 18, 100, 460, 1000, 0.9, 0.5, 1.1); break;
                case Pokes.Balloon: Smear("splash", 0.33, 0.7); Bits("water", 26, 150, 620, 1500, 0.9, 0.5, 1.1); break;
                case Pokes.Pillow:
                    Add(new() { Art = "pillow", Layer = 1, X = at.X + side * 16, Y = at.Y, Vx = side * 170, Vy = -240, Weight = 1300, Spin = side * 300, Life = 0.9, Look = Grows(0.7, 0.7, 0.1, 0.9) });
                    for (var i = 0; i < 12; i++) Add(new() { Art = "feather", Layer = 1, X = at.X, Y = at.Y, Vx = Some(-420, 420), Vy = Some(-420, -120), Weight = 190, Drag = 2.4, Sway = 90, Turns = Some(1, 3), Phase = Some(0, 6), Angle = _random.Next(360), Spin = Some(-80, 80), Life = 2.4, Small = i > 5, Look = Grows(0.4, Some(0.6, 0.9), 0.2, 2.4, 0.6) });
                    break;
                case Pokes.Duck:
                    Add(new() { Art = "ducky", Layer = 1, X = at.X, Y = at.Y - 16, Vx = side * Some(70, 150), Vy = -430, Weight = 1250, Spin = side * 420, Life = 1.9, Floor = 1052, Look = Grows(0.58, 0.58, 0.1, 1.9, 0.4) });
                    break;
                case Pokes.Rose:
                    for (var i = 0; i < 9; i++) Add(new() { Art = "petal", Layer = 1, X = at.X, Y = at.Y - 10, Vx = Some(-240, 240), Vy = Some(-300, -80), Weight = 260, Drag = 1.8, Sway = 70, Turns = Some(2, 5), Phase = Some(0, 6), Angle = _random.Next(360), Spin = Some(-100, 100), Life = 1.9, Small = i > 4, Look = Grows(0.4, 0.8, 0.2, 1.9, 0.5) });
                    Rise("heart", 3, 0.45);
                    break;
            }
        }
        _go.Set();
    }
}
