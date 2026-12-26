// Plays the crane machines without a picture, to see how often somebody wins and whether anything goes wrong.
//   CraneLab [machine or all] [tries] [help] [miss in mm] [verbose]      GRIP=Real, Kind or Strong: how the claws hold
using System.Globalization;
using VibeCast.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var kinds = args.Length < 1 || args[0] == "all" ? Enum.GetValues<CraneKind>() : [Enum.Parse<CraneKind>(args[0], true)];
var tries = args.Length > 1 ? int.Parse(args[1]) : 30;
var help = args.Length > 2 ? float.Parse(args[2]) : 0.35f;
var miss = (args.Length > 3 ? float.Parse(args[3]) : 8) / 1000;
var loud = args.Length > 4;
// FILMS=1: films in their cases, as in Play for it.
int[] years = [1984, 1992, 1999, 2003, 2009, 2013, 2019, 2024];
List<CranePrize>? films = Environment.GetEnvironmentVariable("FILMS") is null ? null : [.. Enumerable.Range(0, 24).Select(i => new CranePrize($"film{i}", $"Film {i}") { Kind = i % 5 == 4 ? CraneKindOf.Series : i % 7 == 6 ? CraneKindOf.Video : CraneKindOf.Film, Year = years[i % 8], Rarity = (CraneRarity)(i % 5) })];
var rules = new CraneRules(Enum.Parse<CraneGrip>(Environment.GetEnvironmentVariable("GRIP") ?? "Kind", true));
foreach (var kind in kinds)
{
    var results = new int[4].Select((_, seed) => seed).AsParallel().Select(seed => CraneBot.Play(kind, tries / 4 + 1, help, miss, seed, loud && seed == 0, films, rules)).ToList();
    Console.WriteLine($"{kind,-9} {results.Sum(r => r.Wins)} of {results.Sum(r => r.Tries)} tries won, {results.Sum(r => r.Prizes)} prizes, fill {results.Average(r => r.Fill):0} ms, step {results.Average(r => r.Step):0.000} ms, worst {results.Max(r => r.Worst):0.0} ms, {results.Average(r => r.Seconds):0.0} s a try, escaped {results.Sum(r => r.Escaped)}, longest without {results.Max(r => r.Dry)}");
}
