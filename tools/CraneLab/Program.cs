// Plays the crane machines without a picture, to see how often somebody wins and whether anything goes wrong.
//   CraneLab [machine or all] [tries] [help] [miss in mm] [verbose]
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using VibeCast.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var kinds = args.Length < 1 || args[0] == "all" ? Enum.GetValues<CraneKind>() : [Enum.Parse<CraneKind>(args[0], true)];
var tries = args.Length > 1 ? int.Parse(args[1]) : 30;
var help = args.Length > 2 ? float.Parse(args[2]) : 0.35f;
var miss = (args.Length > 3 ? float.Parse(args[3]) : 8) / 1000;
var loud = args.Length > 4;
foreach (var kind in kinds)
{
    var results = new int[4].Select((_, seed) => seed).AsParallel().Select(seed => CraneBot.Play(kind, tries / 4 + 1, help, miss, seed, loud && seed == 0)).ToList();
    Console.WriteLine($"{kind,-9} {results.Sum(r => r.Wins)} of {results.Sum(r => r.Tries)} tries won, {results.Sum(r => r.Prizes)} prizes, fill {results.Average(r => r.Fill):0} ms, step {results.Average(r => r.Step):0.000} ms, worst {results.Max(r => r.Worst):0.0} ms, {results.Average(r => r.Seconds):0.0} s a try, escaped {results.Sum(r => r.Escaped)}, longest without {results.Max(r => r.Dry)}");
}

static class CraneBot
{
    public record Result(int Wins, int Tries, int Prizes, double Fill, double Step, double Worst, double Seconds, int Escaped, int Dry);

    public static Result Play(CraneKind kind, int tries, float help, float miss, int seed, bool loud)
    {
        var chance = new Random(seed + 100);
        var clock = Stopwatch.StartNew();
        var game = CraneGame.Of(kind, [], false, seed);
        var fill = clock.Elapsed.TotalMilliseconds;
        game.Help = help;
        var (wins, prizes, escaped, dry, most, steps, worst, played) = (0, 0, 0, 0, 0, 0L, 0.0, false);
        IReadOnlyList<CranePrize> got = [];
        game.Played += g => { played = true; got = g; };
        clock.Restart();
        for (var i = 0; i < tries; i++)
        {
            for (var k = 0; k < 150; k++) One(default);
            var at = Aim(game, i, chance);
            at += new Vector2(chance.NextSingle() - 0.5f, chance.NextSingle() - 0.5f) * 2 * miss;
            if (loud) Console.WriteLine($"-- try {i} aims at {at}");
            played = false;
            var stage = game.Stage;
            for (var k = 0; !played && k < 120 * 120; k++)
            {
                var d = at - new Vector2(game.Carriage.X, game.Carriage.Z);
                var near = d.Length() < 0.003f;
                var go = near ? default : d / Math.Max(0.03f, d.Length());
                var press = near && game.CarriageSpeed.Length() < 0.01f && k % 60 == 30;
                if (press && game is DropGame) { at = Aim(game, i, chance) + new Vector2(chance.NextSingle() - 0.5f, chance.NextSingle() - 0.5f) * 2 * miss; }
                One(new(new(go.X, -go.Y), press && game.Stage == CraneStage.Steering));
                if (loud && game.Stage != stage) { stage = game.Stage; var t = Target(game, i); Console.WriteLine($"   {stage} arm {game.TheArm.Tip} target {t?.Body.At} asleep {game.Things.Count(x => x.Body.Asleep)}/{game.Things.Count}"); }
            }
            if (!played) Console.WriteLine($"{kind}: try {i} never ended, stage {game.Stage}");
            if (got.Count > 0) { wins++; dry = 0; } else most = Math.Max(most, ++dry);
            prizes += got.Count;
            escaped += game.Things.Count(t => !t.Won && (Math.Abs(t.Body.At.X) > game.Size.X / 2 + 0.02f || Math.Abs(t.Body.At.Z) > game.Size.Z / 2 + 0.02f || t.Body.At.Y > game.Size.Y + 0.1f || float.IsNaN(t.Body.At.X)));
        }
        return new(wins, tries, prizes, fill, clock.Elapsed.TotalMilliseconds / steps, worst, steps / 120.0 / tries, escaped, most);

        void One(CraneInput input) { var was = clock.Elapsed.TotalMilliseconds; game.Step(input); steps++; worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds - was); }
    }

    static CraneThing? Target(CraneGame g, int i) => g switch
    {
        BridgeGame or RingGame => g.Things.Where(t => !t.Won).ElementAtOrDefault(0),
        TowerGame => g.Things.Where(t => !t.Won).OrderByDescending(t => t.Body.At.Z).ThenBy(t => t.Body.At.Y).FirstOrDefault(),
        ClawGame => g.Things.Where(t => !t.Won && t.Body.At.Y > 0 && t.Body.At.X > g.Room.From.X && t.Body.At.X < g.Room.To.X && t.Body.At.Z < g.Room.To.Y && t.Body.At.Z > g.Room.From.Y).OrderByDescending(t => t.Body.At.Y).FirstOrDefault(),
        _ => g.Things.FirstOrDefault(t => t.Prize is not null && !t.Won),
    };

    static Vector2 Aim(CraneGame g, int i, Random chance)
    {
        var t = Target(g, i);
        if (g is TakoyakiGame k) { var c = TakoyakiGame.At(Array.IndexOf(k.Hollows, 2)); return new(c.X, c.Z); }
        if (t is null) return new(0, 0);
        var at = t.Body.At;
        if (g is BridgeGame)
        {
            // One end, then the other: whichever still lies on its bar.
            var way = Vector3.Transform(Vector3.UnitZ, t.Body.Turn);
            var end = at + way * (i % 2 == 0 ? 0.055f : -0.055f);
            return new(end.X, end.Z);
        }
        if (g is RingGame) { var r = t.Body.Out(new(0, t.Half.Y + 0.034f, 0.004f)); return new(r.X, r.Z); }
        if (g is TowerGame) { var m = g.Things.Where(x => !x.Won).Aggregate(Vector3.Zero, (a, x) => a + x.Body.At) / g.Things.Count(x => !x.Won); return new(m.X, m.Z + 0.03f); }
        return new(at.X, at.Z);
    }
}
