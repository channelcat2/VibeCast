using System.Windows;

namespace VibeCast;

// What comes out of the things that characters have in their hands, see EmojiAct: bills, foam, tomatoes and all that.
internal sealed unsafe partial class ShotStage
{
    private static readonly string[] Paper = [.. Enumerable.Range(0, 6).Select(i => $"paper/{i}")];
    /// <summary>The pictures that a cue needs. What isn't in here has none, and is only heard.</summary>
    private static readonly Dictionary<string, string[]> Needs = new()
    {
        ["burp"] = ["puff"], ["mist"] = ["froth"], ["can"] = ["can"], ["drop"] = ["amber"], ["cork"] = ["stopper", "flash"], ["foam"] = ["froth", "gold"], ["spat"] = ["brown"], ["spit"] = ["stain0", "stain1"],
        ["tomato"] = ["tomato", "splat0", "splat1", "pulp"], ["cream"] = ["froth", "blob"], ["rose"] = ["rose", "petal"], ["mic"] = ["mic"], ["sigh"] = ["note0/5"], ["ting"] = ["glint"], ["wave"] = ["wave"],
        ["bill"] = ["bill"], ["confetti"] = [.. Paper, "flash"], ["crumbs"] = ["crumb"], ["note"] = ["note0/1", "note1/3", "note0/6"], ["ding"] = ["glint"], ["fanfare"] = ["glint"],
        ["spark"] = ["spark"], ["blast"] = ["flash", "puff", "scrap", "spark"], ["cloud"] = ["puff"],
    };
    private int _bills;

    /// <summary>Has the pictures for this ready. False when there is nothing to see.</summary>
    public bool Ready(string cue, double scale)
    {
        if (!Needs.TryGetValue(cue, out var names)) return false;
        if (_at.Scale != scale) { Close(); _art.Clear(); _at.Scale = scale; }
        Ready(names, scale);
        return true;
    }

    private double Some(double from, double to) => from + _random.NextDouble() * (to - from);
    /// <summary>Grows to its size, and fades at the end.</summary>
    private static Func<double, (double, double)> Grows(double from, double to, double over, double life, double fade = 0.3, double solid = 1) =>
        t => { var x = Math.Min(1, t / over); return (from + (to - from) * x * (2 - x), solid * Math.Min(1, (life - t) / fade)); };

    /// <param name="thing">The end of what it holds.</param>
    /// <param name="page">How wide and high the page is.</param>
    public void Act(string cue, Point thing, Point mouth, Size page)
    {
        lock (_lock)
        {
            void Fly(string art, Point at, double vx, double vy, double weight, double life, Func<double, (double, double)> look, double spin = 0, double drag = 0, double after = 0, bool small = true, double angle = double.NaN) =>
                Add(new() { Art = art, Layer = 1, X = at.X, Y = at.Y, Vx = vx, Vy = vy, Weight = weight, Life = life, Look = look, Spin = spin, Drag = drag, Age = -after, Small = small, Angle = double.IsNaN(angle) ? _random.Next(360) : angle });
            // Something lands on the picture and slides down.
            void Stick(string art, Point at, double size, double life, double after, double slides) =>
                Add(new() { Art = art, Layer = 1, X = at.X, Y = at.Y, Age = -after, Life = life, Angle = Some(-12, 12), Weight = slides, Look = t => (size * (t < 0.07 ? 0.5 + 0.65 * t / 0.07 : t < 0.15 ? 1.15 - 0.15 * (t - 0.07) / 0.08 : 1), Math.Min(1, (life - t) / 0.6)) });

            switch (cue)
            {
                case "burp":
                    for (var i = 0; i < 5; i++) Fly("puff", mouth, 90 + i * 45 + Some(-20, 20), -40 - i * 12, 0, 1.1, Grows(0.25, 1.1 + i * 0.12, 0.8, 1.1, 0.8, 0.75), drag: 1.2, after: i * 0.07);
                    break;
                case "mist":
                    for (var i = 0; i < 14; i++) Fly("froth", thing, Some(-150, 150), Some(-420, -160), 1300, 0.6, Grows(0.4, 0.7, 0.1, 0.6));
                    break;
                case "can":
                    // Towards whoever looks, over the screen, and it comes down with a clank.
                    Add(new() { Art = "can", Layer = 1, X = thing.X, Y = thing.Y, Vx = Some(780, 1050), Vy = -1080, Weight = 2350, Spin = 980, Life = 3.0, Floor = 1040, Look = Grows(0.32, 1, 0.5, 3.0, 0.5) });
                    break;
                case "drop":
                    Fly("amber", new(thing.X + Some(-2, 2), thing.Y), Some(10, 50), Some(0, 40), 900, 0.7, Grows(0.8, 1.1, 0.2, 0.7), angle: 0);
                    break;
                case "cork":
                    Add(new() { Art = "flash", Layer = 1, X = thing.X, Y = thing.Y, Life = 0.10, Look = t => (0.6, 1 - t / 0.10) });
                    Add(new() { Art = "stopper", Layer = 1, X = thing.X, Y = thing.Y, Vx = Some(560, 820), Vy = -1750, Weight = 1900, Spin = 760, Life = 3.2, Floor = 1050, Look = Grows(0.35, 1.2, 0.6, 3.2, 0.5) });
                    break;
                case "foam":
                    for (var i = 0; i < 5; i++) Fly(i % 2 == 0 ? "froth" : "gold", thing, Some(60, 620), Some(-1250, -620), 1650, Some(1.0, 1.6), Grows(0.5, Some(1.0, 2.6), 0.4, 1.0));
                    break;
                case "spat":
                    for (var i = 0; i < 5; i++) Fly("brown", mouth, Some(420, 1500), Some(-620, 60), 1100, Some(0.6, 1.0), Grows(0.4, Some(0.7, 1.7), 0.3, 0.6, 0.2));
                    break;
                case "spit":
                    // Some of it hits the glass.
                    for (var i = 0; i < 9; i++) Stick($"stain{i % 2}", new(mouth.X + Some(180, 900), mouth.Y - Some(60, 560)), Some(0.5, 1.2), Some(1.4, 2.1), 0.16 + i * 0.045, 40);
                    break;
                case "tomato":
                {
                    const double takes = 0.42;
                    var to = new Point(page.Width * Some(0.34, 0.72), Some(270, 620));
                    var up = -900.0;
                    Add(new() { Art = "tomato", Layer = 1, X = thing.X, Y = thing.Y, Vx = (to.X - thing.X) / takes, Vy = (to.Y - thing.Y) / takes + up, Weight = -up * 2 / takes, Spin = 640, Life = takes, Look = t => (0.22 + 1.3 * t / takes, 1) });
                    Stick($"splat{_random.Next(2)}", to, 1.25, 2.4, takes, 55);
                    for (var i = 0; i < 16; i++) { var (a, v) = (Some(0, Math.Tau), Some(200, 760)); Fly("pulp", to, Math.Cos(a) * v, Math.Sin(a) * v - 200, 1700, 0.9, Grows(1.2, 0.8, 0.5, 0.9), after: takes); }
                    break;
                }
                case "cream":
                    for (var i = 0; i < 18; i++) { var a = Some(-Math.PI, 0.3); var v = Some(150, 700); Fly(i % 3 == 0 ? "blob" : "froth", mouth, Math.Cos(a) * v, Math.Sin(a) * v - 120, 1300, 1.0, Grows(0.4, Some(0.7, 1.4), 0.2, 1.0)); }
                    break;
                case "rose":
                    for (var i = 0; i < 2; i++) Add(new() { Art = "rose", Layer = 1, X = thing.X, Y = thing.Y, Vx = Some(350, 1250), Vy = Some(-1450, -1000), Weight = 1250, Drag = 0.35, Angle = Some(-40, 40), Spin = Some(-240, 240), Life = 2.6, Age = -i * 0.05, Look = Grows(0.25, Some(0.9, 1.25), 0.6, 2.6) });
                    for (var i = 0; i < 6; i++) Add(new() { Art = "petal", Layer = 1, X = thing.X, Y = thing.Y, Vx = Some(300, 1300), Vy = Some(-1200, -500), Weight = 420, Drag = 1.9, Sway = 130, Turns = Some(3, 6), Phase = Some(0, 6), Spin = Some(-120, 120), Life = 3.0, Small = true, Angle = _random.Next(360), Look = Grows(0.4, 1, 0.4, 3.0, 0.6) });
                    break;
                case "mic":
                    Add(new() { Art = "mic", Layer = 1, X = thing.X, Y = thing.Y, Vx = 45, Vy = 0, Weight = 2100, Angle = 8, Spin = 210, Life = 2.3, Floor = 1056, Look = Grows(1, 1.15, 0.3, 2.3, 0.4) });
                    break;
                case "sigh":
                    Add(new() { Art = "note0/5", Layer = 1, X = thing.X, Y = thing.Y, Vx = Some(130, 260), Vy = -210, Weight = 230, Drag = 0.4, Sway = 60, Angle = 10, Spin = 16, Life = 2.1, Look = Grows(0.3, 1, 0.4, 2.1, 0.6) });
                    break;
                case "ting":
                    Fly("glint", new(thing.X + 6, thing.Y - 8), 0, 0, 0, 0.45, t => (0.4 + 1.3 * Math.Sin(Math.PI * t / 0.45), 1), 160, small: false);
                    break;
                case "wave":
                    Add(new() { Art = "wave", Layer = 1, X = thing.X + 8, Y = thing.Y - 2, Vx = 720, Vy = -190, Angle = -15, Life = 1.1, Look = t => (0.18 + 1.9 * t, 0.95 * (1 - t / 1.1)) });
                    break;
                case "bill":
                {
                    // Off the stack and into the room, where paper goes its own ways. Now and then one ends up on the glass.
                    if (++_bills % 11 == 5) { var to = new Point(page.Width * Some(0.25, 0.8), Some(180, 700)); Add(new() { Art = "bill", Layer = 1, X = thing.X, Y = thing.Y, Vx = (to.X - thing.X) / 0.5, Vy = (to.Y - thing.Y) / 0.5, Spin = 500, Life = 0.5, Look = t => (0.25 + 4.4 * t, 1) }); Stick("bill", to, 2.6, 1.7, 0.5, 90); break; }
                    for (var i = 0; i < 2; i++)
                        Add(new() { Art = "bill", Layer = 1, X = thing.X, Y = thing.Y, Vx = Some(250, 3500), Vy = Some(-3000, -1500), Weight = Some(620, 900), Drag = Some(1.9, 2.5), Sway = Some(120, 330), Turns = Some(4, 9), Phase = Some(0, 6), Angle = _random.Next(360), Spin = Some(-190, 190), Life = 4.6, Small = true, Age = -i * 0.03, Look = Grows(0.25, Some(0.8, 1.35), 0.5, 4.6, 0.5) });
                    break;
                }
                case "confetti":
                    Fly("flash", thing, 0, 0, 0, 0.1, t => (0.7, 1), small: false);
                    for (var i = 0; i < 80; i++)
                    {
                        var life = Some(2.6, 4.2);
                        Add(new() { Art = Paper[_random.Next(Paper.Length)], Layer = 1, X = thing.X, Y = thing.Y, Vx = Some(100, 2600), Vy = Some(-3200, -1100), Weight = Some(500, 800), Drag = Some(1.9, 2.9), Sway = Some(40, 180), Turns = Some(6, 15), Phase = Some(0, 6), Angle = _random.Next(360), Spin = Some(-360, 360), Life = life, Small = true, Look = Grows(0.6, Some(1.2, 2.3), 0.3, life, 0.5) });
                    }
                    break;
                case "crumbs":
                    for (var i = 0; i < 8; i++) Fly("crumb", mouth, Some(-120, 200), Some(-220, -20), 1100, 0.6, Grows(0.8, 1, 0.1, 0.6));
                    break;
                case "note":
                    for (var i = 0; i < 2; i++) Add(new() { Art = Needs["note"][_random.Next(3)], Layer = 1, X = thing.X, Y = thing.Y, Vx = Some(60, 520), Vy = Some(-820, -480), Weight = 260, Drag = 0.9, Sway = 160, Phase = Some(0, 6), Angle = Some(-18, 18), Life = 2.0, Age = -i * 0.12, Look = Grows(0.3, Some(0.9, 1.4), 0.4, 2.0, 0.5) });
                    break;
                case "ding" or "fanfare":
                    for (var i = 0; i < 7; i++) { var (x, y, life) = (Some(-62, 62), Some(-62, 24), Some(0.4, 0.7)); Fly("glint", new(mouth.X + x, mouth.Y - 52 + y), 0, -12, 0, life, t => (0.75 * Math.Sin(Math.PI * Math.Clamp(t / life, 0, 1)), 1), 90, after: i * 0.07); }
                    break;
                case "spark":
                    for (var i = 0; i < 3; i++) Fly("spark", thing, Some(-130, 130), Some(-230, -30), 700, 0.35, Grows(0.8, 0.4, 0.3, 0.35, 0.1));
                    break;
                case "blast":
                    Fly("flash", thing, 0, 0, 0, 0.2, t => (1.2 + 14 * t, 1 - t / 0.2), small: false);
                    for (var i = 0; i < 16; i++) { var (a, v) = (Some(0, Math.Tau), Some(60, 420)); Fly("puff", thing, Math.Cos(a) * v, Math.Sin(a) * v - 160, -60, 1.5, Grows(0.8, Some(2.4, 4.2), 1.0, 1.5, 1.1, 0.8), drag: 2.4); }
                    for (var i = 0; i < 26; i++) { var (a, v) = (Some(-Math.PI, 0), Some(400, 1900)); Fly(i % 3 == 0 ? "spark" : "scrap", thing, Math.Cos(a) * v + 200, Math.Sin(a) * v, 1500, 1.5, Grows(0.8, Some(0.9, 1.6), 0.2, 1.5), Some(-900, 900), 0.8); }
                    break;
                case "cloud":
                    for (var i = 0; i < 2; i++) { var a = Some(-0.62, 0.06); var v = Some(700, 1700); Fly("puff", thing, Math.Cos(a) * v, Math.Sin(a) * v, -70, 1.7, Grows(0.25, Some(2.6, 5.2), 1.3, 1.7, 1.0, 0.85), drag: 1.7); }
                    break;
            }
        }
        _go.Set();
    }
}
