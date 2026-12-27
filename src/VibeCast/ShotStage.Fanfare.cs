using System.Windows;

namespace VibeCast;

// The effects of popups, see PopupEffects: confetti, fireworks, something that points at a place. The same stage as for the shots, so Windows moves all of it and the film goes first.
internal sealed unsafe partial class ShotStage
{
    private static readonly string[] Glows = [.. Enumerable.Range(0, 6).Select(i => $"glow/{i}")];

    /// <summary>The pictures that an effect needs.</summary>
    private static string[] Of(string effect, string emoji) => effect switch
    {
        "confetti" => [.. Paper, "flash"], "fireworks" => [.. Glows, "glint"], "burst" or "emoji_rain" => [$"poke.{emoji}"], "emoji_big" => [$"big.{emoji}", "puff", "ring"], "flight" => [$"big.{emoji}", "glint"],
        "sparkles" => ["glint"], "stars" => ["star", "glint"], "hearts" => ["heart"], "bubbles" => ["bubble"], "balloons" => [.. Enumerable.Range(0, 6).Select(i => $"air/{i}")], "money" => ["bill"], "petals" => ["petal"], "snow" => ["flake"],
        "feathers" => ["feather"], "roses" => ["rose", "petal"], "tomatoes" => Needs["tomato"], "ducks" => ["ducky"], "notes" => Needs["note"], "smoke" => ["puff"], "explosion" => Needs["blast"], "shockwave" => ["ring", "flash"],
        "spotlight" => ["rays"], "circle" => ["mark"], "arrow" => ["arrow"], _ => [],
    };

    /// <summary>Has them drawn. An effect that VibeCast doesn't know has none, and is left out.</summary>
    public bool ReadyFor(string effect, string emoji, double scale)
    {
        var names = Of(effect, emoji);
        if (names.Length == 0) return false;
        if (_at.Scale != scale) { Close(); _art.Clear(); _at.Scale = scale; }
        // Emojis are many, and only the last few are of any use.
        if (_art.Count > 60) foreach (var old in _art.Keys.Where(k => k.StartsWith("big.") || k.StartsWith("poke.")).Except(names).ToList()) _art.TryRemove(old, out _);
        Ready(names, scale);
        return true;
    }

    /// <param name="at">Its place, on the page.</param>
    /// <param name="seconds">How long something that points stays.</param>
    public void Celebrate(string effect, Point at, Size page, string emoji, double seconds)
    {
        lock (_lock)
        {
            // Two of them at once are enough for anybody.
            if (_sprites.Count < MostSprites) Celebrates(effect, at, page, emoji, Math.Clamp(seconds, 3, 12));
        }
        _go.Set();
    }

    private void Celebrates(string effect, Point at, Size page, string emoji, double seconds)
    {
        void One(string art, double x, double y, double vx, double vy, double life, Func<double, (double, double)> look, double weight = 0, double drag = 0, double sway = 0, double spin = 0, double turns = 0, double after = 0, double angle = 0, double floor = double.MaxValue, int layer = 1) =>
            Add(new() { Art = art, Layer = layer, X = x, Y = y, Vx = vx, Vy = vy, Life = life, Look = look, Weight = weight, Drag = drag, Sway = sway, Spin = spin, Turns = turns, Phase = Some(0, 6), Age = -after, Angle = angle, Floor = floor, Small = true });
        // Comes in, stays, and goes, whatever else it does.
        static Func<double, (double, double)> Shows(double size, double life, double solid = 1, double fade = 0.5) => t => (size * Math.Min(1, 0.4 + t * 4), solid * Math.Clamp(Math.Min(t / 0.12, (life - t) / fade), 0, 1));
        var (w, h) = (page.Width, page.Height);

        switch (effect)
        {
            case "confetti":
                foreach (var left in new[] { true, false })
                {
                    One("flash", left ? 0 : w, h * 0.86, 0, 0, 0.12, t => (1.3, 1 - t / 0.12));
                    for (var i = 0; i < 62; i++)
                    {
                        var (life, size) = (Some(2.6, 4.4), Some(0.9, 1.7));
                        var v = Some(0.35, 1);
                        One(Paper[_random.Next(Paper.Length)], left ? -10 : w + 10, h * 0.86, (left ? 1 : -1) * v * Some(900, 2700), -v * Some(1900, 3500), life, t => (size, Math.Min(1, (life - t) / 0.6)), 620, Some(1.7, 2.5), Some(40, 200), Some(-300, 300), Some(6, 14), Some(0, 0.12), _random.Next(360));
                    }
                }
                break;
            case "fireworks":
                for (var i = 0; i < 5; i++)
                {
                    var (x, y, after, glow, big) = (w * (i % 2 == 0 ? Some(0.10, 0.42) : Some(0.58, 0.90)), h * Some(0.14, 0.40), i * 0.42 + Some(0, 0.1), Glows[_random.Next(6)], Some(0.8, 1.25));
                    // It climbs, with a tail, and then bursts.
                    const double climbs = 0.55;
                    for (var k = 0; k < 6; k++) One(glow, x, h + 20, 0, (y - h - 20) / climbs * 1.0, climbs, t => (0.16, 0.8 * (1 - t / climbs * 0.5)), after: after + k * 0.018);
                    One("glint", x, y, 0, 0, 0.35, t => (2.6 * big * Math.Sin(Math.PI * Math.Min(1, t / 0.35)), 1), after: after + climbs, spin: 160);
                    var other = Glows[_random.Next(6)];
                    for (var k = 0; k < 38; k++)
                    {
                        var (a, ring, life) = (k * Math.Tau / 38 + Some(-0.05, 0.05), k % 3 == 0 ? 0.55 : 1, Some(1.1, 1.7));
                        var v = big * ring * Some(780, 940);
                        One(ring < 1 ? other : glow, x, y, Math.Cos(a) * v, Math.Sin(a) * v, life, t => (0.46 * (1 - 0.55 * t / life), Math.Pow(Math.Max(0, 1 - t / life), 0.7) * (t > life * 0.6 ? 0.6 + 0.4 * Math.Sin(t * 45) : 1)), 210, 2.3, after: after + climbs);
                    }
                }
                break;
            case "burst":
                for (var i = 0; i < 18; i++)
                {
                    var (a, v, life, size) = (i * Math.Tau / 18 + Some(-0.1, 0.1), Some(420, 1050), Some(1.1, 1.7), Some(0.5, 1));
                    One($"poke.{emoji}", at.X, at.Y, Math.Cos(a) * v, Math.Sin(a) * v - 240, life, t => (size * Math.Min(1, 0.3 + t * 4), Math.Min(1, (life - t) / 0.35)), 1100, 1.1, spin: Some(-260, 260));
                }
                break;
            case "emoji_rain":
                for (var i = 0; i < 46; i++)
                {
                    var (life, size) = (Some(3.2, 4.6), Some(0.45, 1));
                    One($"poke.{emoji}", w * (i + Some(0.1, 0.9)) / 46, -70, 0, Some(260, 380) * (0.6 + size * 0.7), life, t => (size, Math.Min(1, (life - t) / 0.5)), 30, sway: Some(20, 70), spin: Some(-60, 60), after: Some(0, 2.2), angle: Some(-20, 20));
                }
                break;
            case "emoji_big":
            {
                const double life = 2.6;
                One($"big.{emoji}", at.X, at.Y, 0, 0, life, t => (t < 0.16 ? 2.6 - 1.7 * t / 0.16 : t < 0.26 ? 0.9 + 0.1 * (t - 0.16) / 0.1 : 1, Math.Clamp(Math.Min(t / 0.08, (life - t) / 0.4), 0, 1)), angle: Some(-12, 12));
                One("ring", at.X, at.Y, 0, 0, 0.55, t => (0.4 + 2.4 * Math.Sqrt(t / 0.55), 0.8 * (1 - t / 0.55)), after: 0.16, layer: 0);
                for (var i = 0; i < 14; i++) { var a = i * Math.Tau / 14; One("puff", at.X + Math.Cos(a) * 90, at.Y + Math.Sin(a) * 90, Math.Cos(a) * 420, Math.Sin(a) * 420, 0.8, Grows(0.6, 1.6, 0.6, 0.8, 0.6, 0.6), drag: 3, after: 0.16, layer: 0); }
                break;
            }
            case "flight":
            {
                const double takes = 2.6;
                var (from, to) = (at.X < w / 2 ? -160 : w + 160, at.X < w / 2 ? w + 160 : -160);
                One($"big.{emoji}", from, at.Y + 60, (to - from) / takes, -240, takes, t => (0.8, 1), 185, angle: at.X < w / 2 ? 8 : -8);
                for (var i = 0; i < 40; i++) { var t0 = i * takes / 40; One("glint", from + (to - from) * t0 / takes, at.Y + 60 - 240 * t0 + 92 * t0 * t0 + Some(-40, 40), 0, Some(20, 80), 0.8, t => (0.6 * Math.Sin(Math.PI * Math.Clamp(t / 0.8, 0, 1)), 0.9), after: t0 + 0.05, spin: 120, layer: 0); }
                break;
            }
            case "sparkles":
                for (var i = 0; i < 34; i++)
                {
                    var (a, far, life, size) = (Some(0, Math.Tau), Math.Sqrt(Some(0.05, 1)) * 230, Some(0.5, 0.95), Some(0.35, 1.05));
                    One("glint", at.X + Math.Cos(a) * far, at.Y + Math.Sin(a) * far * 0.8, 0, -14, life, t => (size * Math.Sin(Math.PI * Math.Clamp(t / life, 0, 1)), 1), spin: 90, after: Some(0, 1.7));
                }
                break;
            case "stars":
                for (var i = 0; i < 26; i++)
                {
                    var (a, v, life, size) = (Some(0, Math.Tau), Some(300, 1150), Some(1.2, 2), Some(0.7, 1.5));
                    One(i % 4 == 0 ? "glint" : "star", at.X, at.Y, Math.Cos(a) * v, Math.Sin(a) * v - 420, life, t => (size * Math.Min(1, 0.3 + t * 5), Math.Min(1, (life - t) / 0.4)), 1000, 0.9, spin: Some(-420, 420));
                }
                break;
            case "hearts":
                for (var i = 0; i < 26; i++)
                {
                    var (life, size) = (Some(2, 3.2), Some(0.5, 1.5));
                    One("heart", at.X + Some(-90, 90), at.Y + Some(-20, 40), Some(-110, 110), Some(-420, -200), life, t => (size * Math.Min(1, 0.2 + t * 2.5), Math.Min(1, (life - t) / 0.8)), drag: 0.3, sway: Some(40, 120), after: Some(0, 1.3), angle: Some(-14, 14));
                }
                break;
            case "bubbles":
                for (var i = 0; i < 40; i++)
                {
                    var (life, size) = (Some(3.2, 5), Some(0.25, 1.15));
                    One("bubble", w * Some(0.02, 0.98), h + 70, 0, -Some(260, 420) * (1.25 - size * 0.4), life, t => (size * (1 + 0.04 * Math.Sin(t * 9)), 0.9 * Math.Min(1, (life - t) / 0.12)), sway: Some(30, 100), after: Some(0, 2.4));
                }
                break;
            case "balloons":
                for (var i = 0; i < 16; i++)
                {
                    var (life, size) = (Some(4.2, 5.6), Some(0.7, 1.15));
                    One($"air/{i % 6}", w * (i + Some(0.1, 0.9)) / 16, h + 190, 0, -Some(300, 420), life, t => (size, Math.Min(1, (life - t) / 0.4)), sway: Some(25, 60), after: Some(0, 1.6), angle: Some(-5, 5));
                }
                break;
            case "money" or "petals" or "snow" or "feathers":
            {
                var (art, many, falls, turns, low, high) = effect switch { "money" => ("bill", 44, 330.0, 4.5, 0.75, 1.1), "petals" => ("petal", 60, 210, 2.5, 0.8, 1.7), "snow" => ("flake", 120, 230, 0, 0.5, 1.8), _ => ("feather", 40, 170, 1.6, 1.0, 2.0) };
                for (var i = 0; i < many; i++)
                {
                    var (life, size) = (h / falls * Some(0.9, 1.25), Some(low, high));
                    One(art, w * Some(-0.02, 1.02), -60, Some(-40, 60), falls * Some(0.8, 1.2), life, t => (size, 0.95 * Math.Min(1, (life - t) / 0.8)), sway: Some(40, effect == "snow" ? 60 : 170), spin: turns == 0 ? 0 : Some(-80, 80), turns: turns == 0 ? 0 : Some(turns * 0.6, turns * 1.4), after: Some(0, 2.6), angle: _random.Next(360));
                }
                break;
            }
            case "roses":
                for (var i = 0; i < 14; i++) One("rose", w * Some(0.1, 0.9), h + 60, Some(-240, 240), Some(-1650, -1150), 2.8, t => (1.25, Math.Min(1, (2.8 - t) / 0.4)), 1150, spin: Some(-260, 260), after: Some(0, 1.6), angle: Some(-40, 40));
                for (var i = 0; i < 40; i++) One("petal", w * Some(0.05, 0.95), h + 20, Some(-200, 200), Some(-1500, -700), 3, t => (1.1, Math.Min(1, (3 - t) / 0.6)), 420, 1.1, 120, Some(-90, 90), Some(3, 6), Some(0, 1.8));
                break;
            case "tomatoes":
                for (var i = 0; i < 4; i++) Act("tomato", new(w * Some(0.2, 0.8), h + 40), at, page);
                break;
            case "ducks":
                for (var i = 0; i < 14; i++) One("ducky", w * Some(0.06, 0.94), -70, Some(-130, 130), Some(0, 160), 3.6, t => (0.95, Math.Min(1, (3.6 - t) / 0.4)), 1300, spin: Some(-160, 160), after: Some(0, 1.5), floor: h - 46);
                break;
            case "notes":
                for (var i = 0; i < 16; i++)
                {
                    var life = Some(1.8, 2.8);
                    One(Needs["note"][_random.Next(3)], at.X, at.Y, Some(-330, 330), Some(-560, -280), life, t => (Math.Min(1, 0.3 + t * 2), Math.Min(1, (life - t) / 0.6)), 60, 0.7, 150, angle: Some(-14, 14), after: Some(0, 1.4));
                }
                break;
            case "smoke":
                for (var i = 0; i < 26; i++) { var (a, v, life) = (Some(0, Math.Tau), Some(60, 420), Some(1, 1.8)); One("puff", at.X, at.Y, Math.Cos(a) * v, Math.Sin(a) * v - 60, life, Grows(1.2, Some(2.6, 4.4), life, life, life * 0.8, 0.8), -40, 2.2); }
                break;
            case "explosion": Act("blast", at, at, page); Act("blast", new(at.X + 40, at.Y - 30), at, page); break;
            case "shockwave":
                One("flash", at.X, at.Y, 0, 0, 0.14, t => (1.6, 1 - t / 0.14));
                for (var i = 0; i < 3; i++) One("ring", at.X, at.Y, 0, 0, 0.9, t => (0.3 + 4.4 * Math.Sqrt(t / 0.9), 0.85 * (1 - t / 0.9)), after: i * 0.13);
                break;
            case "spotlight":
                One("rays", at.X, at.Y, 0, 0, seconds, Shows(1.7, seconds, 0.6, 0.9), spin: 14, layer: 0);
                One("rays", at.X, at.Y, 0, 0, seconds, Shows(1.2, seconds, 0.5, 0.9), spin: -19, angle: 11, layer: 0);
                break;
            case "circle": One("mark", at.X, at.Y, 0, 0, seconds, t => (1 + 0.5 * Math.Exp(-t * 7) + 0.035 * Math.Sin(t * 5), Math.Clamp(Math.Min(t / 0.15, (seconds - t) / 0.35), 0, 1)), angle: Some(-12, 12)); break;
            case "arrow":
            {
                // From the side where there is more room, with its tip just before the place.
                var (left, up) = (at.X > w * 0.5, at.Y > h * 0.35);
                var a = left ? up ? Math.PI / 5 : -Math.PI / 5 : up ? Math.PI * 4 / 5 : -Math.PI * 4 / 5;
                const double off = 150;
                var turn = a * 180 / Math.PI;
                var (dx, dy) = (Math.Cos(a), Math.Sin(a));
                // It moves to and fro by swinging speed, which is all that a sprite can do.
                One("arrow", at.X - dx * off, at.Y - dy * off, 0, 0, seconds, t => (1 + 0.09 * Math.Sin(t * 7), Math.Clamp(Math.Min(t / 0.15, (seconds - t) / 0.35), 0, 1)), angle: turn);
                break;
            }
        }
    }
}
