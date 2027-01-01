using System.Diagnostics;
using System.Numerics;

namespace VibeCast.Core;

/// <summary>Plays a crane machine as well as somebody who has done so for a while. For the tool and the tests.</summary>
internal static class CraneBot
{
    public record Result(int Wins, int Tries, int Prizes, double Fill, double Step, double Worst, double Seconds, int Escaped, int Dry)
    {
        /// <summary>By their ids, and how many tries never ended.</summary>
        public List<string> Got { get; } = [];
        public int Stuck { get; set; }
    }

    public static Result Play(CraneKind kind, int tries, float help, float miss, int seed, bool loud = false, IReadOnlyList<CranePrize>? prizesIn = null, CraneRules? rules = null, bool middle = false)
    {
        var chance = new Random(seed + 100);
        var clock = Stopwatch.StartNew();
        var game = CraneGame.Of(kind, prizesIn ?? [], prizesIn is not null, seed, rules);
        var (ids, stuck) = (new List<string>(), 0);
        var fill = clock.Elapsed.TotalMilliseconds;
        game.Help = help;
        if (rules is not null) game.Rules = rules;
        var (wins, prizes, escaped, dry, most, steps, worst, played) = (0, 0, 0, 0, 0, 0L, 0.0, false);
        IReadOnlyList<CranePrize> got = [];
        game.Played += g => { played = true; got = g; };
        clock.Restart();
        for (var i = 0; i < tries; i++)
        {
            for (var k = 0; k < 150; k++) One(default);
            var at = Aim(game, i, chance, middle);
            at += new Vector2(chance.NextSingle() - 0.5f, chance.NextSingle() - 0.5f) * 2 * miss;
            if (loud) Console.WriteLine($"-- try {i} aims at {at}");
            played = false;
            var (stage, turn) = (game.Stage, game.Stage);
            for (var k = 0; !played && k < 120 * 120; k++)
            {
                var d = at - new Vector2(game.Carriage.X, game.Carriage.Z);
                var near = d.Length() < 0.003f;
                var go = near ? default : d / Math.Max(0.03f, d.Length());
                var press = near && game.CarriageSpeed.Length() < 0.01f && k % 60 == 30;
                if (press && game is DropGame) { at = Aim(game, i, chance, middle) + new Vector2(chance.NextSingle() - 0.5f, chance.NextSingle() - 0.5f) * 2 * miss; }
                One(new(new(go.X, -go.Y), press && (game.Steers || k > 240 && game.Stage == CraneStage.Ready)));
                if (game is TakoyakiGame && game.Stage != turn) { turn = game.Stage; if (game.Steers) at = Aim(game, i, chance, middle) + new Vector2(chance.NextSingle() - 0.5f, chance.NextSingle() - 0.5f) * 2 * miss; }
                if (loud && game.Stage != stage) { stage = game.Stage; if (game is TakoyakiGame b) Console.WriteLine($"   holds {b.Held}, {b.Things.Count(x => x.Prize is null)} balls, on the plate {b.Things.Count(x => x.Prize is null && x.Body.At.X > -0.1f && !x.Won)}, scoops {b.Scoops}"); var t = Target(game, i); Console.WriteLine($"   {stage} arm {game.TheArm.Tip} target {t?.Body.At} asleep {game.Things.Count(x => x.Body.Asleep)}/{game.Things.Count}"); }
            }
            if (!played) stuck++;
            ids.AddRange(got.Select(g => g.Id));
            if (!played) Console.WriteLine($"{kind}: try {i} never ended, stage {game.Stage}");
            if (got.Count > 0) { wins++; dry = 0; } else most = Math.Max(most, ++dry);
            prizes += got.Count;
            escaped += game.Things.Count(t => !t.Won && (Math.Abs(t.Body.At.X) > game.Size.X / 2 + 0.02f || Math.Abs(t.Body.At.Z) > game.Size.Z / 2 + 0.02f || t.Body.At.Y > game.Size.Y + 0.1f || float.IsNaN(t.Body.At.X)));
        }
        var all = new Result(wins, tries, prizes, fill, clock.Elapsed.TotalMilliseconds / steps, worst, steps / 120.0 / tries, escaped, most) { Stuck = stuck };
        all.Got.AddRange(ids);
        return all;

        void One(CraneInput input) { var was = clock.Elapsed.TotalMilliseconds; game.Step(input); steps++; worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds - was); }
    }

    static CraneThing? Target(CraneGame g, int i) => g switch
    {
        BridgeGame or RingGame => g.Things.Where(t => !t.Won).ElementAtOrDefault(0),
        TowerGame => g.Things.Where(t => !t.Won).OrderByDescending(t => t.Body.At.Z).ThenBy(t => t.Body.At.Y).FirstOrDefault(),
        ClawGame => g.Things.Where(t => !t.Won && t.Body.At.Y > 0 && t.Body.At.X > g.Room.From.X && t.Body.At.X < g.Room.To.X && t.Body.At.Z < g.Room.To.Y && t.Body.At.Z > g.Room.From.Y).OrderByDescending(t => t.Body.At.Y).FirstOrDefault() ?? g.Things.FirstOrDefault(t => !t.Won),
        _ => g.Things.FirstOrDefault(t => t.Prize is not null && !t.Won),
    };

    internal static Vector2 Aim(CraneGame g, int i, Random chance, bool middle = false)
    {
        var t = Target(g, i);
        // First somewhere in the pool, then over the plate.
        if (g is TakoyakiGame { Stage: not CraneStage.Aiming }) return Vector2.Lerp(g.Room.From, g.Room.To, 0.2f + 0.6f * chance.NextSingle());
        if (g is TakoyakiGame k) { var c = TakoyakiGame.At(Array.IndexOf(k.Hollows, 2)); return new(c.X, c.Z); }
        if (t is null) return new(0, 0);
        var at = t.Body.At;
        if (g is BridgeGame)
        {
            // One end, then the other: whichever still lies on its bar.
            var way = Vector3.Transform(Vector3.UnitZ, t.Body.Turn);
            var end = at + way * (middle ? 0 : i % 2 == 0 ? 0.055f : -0.055f);
            return new(end.X, end.Z);
        }
        if (g is RingGame) { var r = t.Body.Out(new(0, t.Half.Y + 0.034f, 0.004f)); return new(r.X, r.Z); }
        if (g is TowerGame) return new(g.Things.Where(x => !x.Won).MaxBy(x => x.Body.At.Y)!.Body.At.X, -0.012f);
        return new(Math.Clamp(at.X, g.Room.From.X, g.Room.To.X), Math.Clamp(at.Z, g.Room.From.Y, g.Room.To.Y));
    }
}
