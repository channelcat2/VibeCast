// Writes what the arcade sounds like into waves, without a sound output, and measures it. listen.py beside it looks at the waves more closely.
//   ArcadeSounds <folder> pieces                                     each short sound
//   ArcadeSounds <folder> tunes                                      each tune with all it says
//   ArcadeSounds <folder> play [machine or all] [tries] [channels]   somebody comes in, chooses, plays and leaves. ONLY=music or sounds leaves the other out, FILMS=1 plays for films
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using VibeCast.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var folder = Directory.CreateDirectory(args[0]).FullName;
var bank = await ArcadeGrains.Bank;
switch (args.ElementAtOrDefault(1))
{
    case "pieces":
        foreach (var (name, all) in bank.Hits.Select(h => ($"hit-{h.Key}", h.Value)).Concat(bank.Things.Select(t => (t.Key, t.Value))))
            Write(name, [.. all.SelectMany(s => s.Concat(new float[4800]))], 1);
        break;
    case "tunes":
        foreach (var t in ArcadeTune.All)
        {
            var band = new ArcadeBand(1) { Mood = 1 };
            var o = new List<float>();
            void Go(double seconds) { for (var i = 0; i < seconds * 100; i++) { var (l, r) = (new float[480], new float[480]); band.Fill(l); band.Other.Fill(r); for (var k = 0; k < 480; k++) { o.Add(l[k] * 0.5f); o.Add(r[k] * 0.5f); } } }
            band.Take(t);
            Go(t.Chords.Length * t.Bar * 30 / t.Pace);
            band.Take(null);
            Go(0.8);
            foreach (var (say, rich) in new[] { (t.Start, false), (t.Special, true), (t.Near, false), (t.Miss, false), (t.Win, true) }) Go(band.Say(t, say, 0.35f, rich) + 0.9);
            Write($"tune-{t.Kind}", [.. o], 2);
            // The same alone, to make them equally loud.
            o.Clear(); band = new ArcadeBand(1); Go(band.Say(t, t.Win, 0.35f, true) + 0.9); Write($"win-{t.Kind}", [.. o], 2);
            o.Clear(); band = new ArcadeBand(1); Go(band.Say(t, t.Start, 0.35f, false) + 0.9); Write($"start-{t.Kind}", [.. o], 2);
        }
        break;
    default:
        var kinds = args.ElementAtOrDefault(2) is null or "all" ? Enum.GetValues<CraneKind>() : [Enum.Parse<CraneKind>(args[2], true)];
        foreach (var kind in kinds) Play(kind, int.Parse(args.ElementAtOrDefault(3) ?? "2"), int.Parse(args.ElementAtOrDefault(4) ?? "2"));
        break;
}

void Play(CraneKind kind, int tries, int channels)
{
    int[] years = [1984, 1992, 1999, 2003, 2009, 2013, 2019, 2024];
    List<CranePrize>? films = Environment.GetEnvironmentVariable("FILMS") is null ? null : [.. Enumerable.Range(0, 24).Select(i => new CranePrize($"film{i}", $"Film {i}") { Kind = CraneKindOf.Film, Year = years[i % 8], Rarity = (CraneRarity)(i % 5) })];
    var game = CraneGame.Of(kind, films ?? [], films is not null, 3);
    game.Rules = new(CraneGrip.Strong);
    var only = Environment.GetEnvironmentVariable("ONLY");
    var mix = new ArcadeMixer(channels) { Sounds = only != "music", Tunes = only != "sounds" };
    var foley = new ArcadeFoley(mix, bank);
    var place = new ArcadePlace(game, new(0, 0.92f, 0), kind == CraneKind.Jumbo ? 0.72f : 1);
    var (chance, all, piece) = (new Random(5), new List<float>(), new float[ArcadeMixer.Piece * channels]);
    var (plays, here, eye, to, behind, clock, marks, played, press) = (false, 0f, new Vector3(0.1f, 1.3f, 4.2f), new Vector3(0, 1.1f, 0), 0.0, new Stopwatch(), new List<string>(), false, false);
    IReadOnlyList<CranePrize> got = [];
    var stage = game.Stage;
    game.Played += g => { (played, got) = (true, g); if (g.Count == 0) foley.Missed(); };
    var down = 0f;
    void Mark(string what) => marks.Add($"{all.Count / channels / 48000.0:0.00} {what}");

    // A picture is 1/60 s, which is 800 moments: five pieces for three of them.
    var frame = 0;
    void Picture(Vector2 go, bool pressed)
    {
        const float t = 1 / 60f;
        for (var i = 0; i < 2; i++) game.Step(new(go, pressed && i == 0));
        if (pressed) down = 0.16f;
        down -= t;
        var tall = game.Size.Y * 1.2f * place.Scale;
        var (e, look) = plays ? (new Vector3(0, 1.55f, tall / 2 / 0.34f + place.Size.Z / 2), new Vector3(0, 1.3f, 0)) : (new Vector3(0.1f, 1.3f, 3.2f), new Vector3(0, 1.1f, 0));
        (eye, to) = (Vector3.Lerp(eye, e, 0.07f), Vector3.Lerp(to, look, 0.07f));
        foley.Follow(new(t, ArcadeEar.Of(eye, to), place, kind, plays, go, down > 0, here));
        if (game.Stage != stage) Mark((stage = game.Stage).ToString());
        foreach (var x in game.Events) if (x.Note is CraneNote.Won or CraneNote.Special) Mark(x.Note.ToString());
        game.Events.Clear();
        behind += t * 100;
        frame++;
        for (; behind >= 1; behind--) { clock.Start(); mix.Mix(piece); clock.Stop(); all.AddRange(piece); }
    }
    void Wait(double seconds) { for (var i = 0; i < seconds * 60; i++) Picture(default, false); }

    here = 1;
    Mark("the row");
    Wait(5);
    foley.Walk(0, true);
    plays = true;
    Mark("steps up");
    Wait(1.6);
    for (var n = 0; n < tries; n++)
    {
        played = false;
        var at = CraneBot.Aim(game, n, chance);
        var aims = false;
        for (var i = 0; !played && i < 60 * 100; i++)
        {
            if (aims != (aims = game.Stage == CraneStage.Aiming)) at = CraneBot.Aim(game, n, chance);
            var d = at - new Vector2(game.Carriage.X, game.Carriage.Z);
            var near = d.Length() < 0.004f;
            var go = near ? default : d / Math.Max(0.03f, d.Length());
            press = near && game.CarriageSpeed.Length() < 0.01f && i % 30 == 15 && game.Steers;
            Picture(new(go.X, -go.Y), press);
        }
        Mark(got.Count > 0 ? "WON" : "nothing");
        if (got.Count > 0) { foley.Shows(got.Max(g => g.Rarity)); Wait(3.6); }
        Wait(1);
    }
    plays = false;
    foley.Walk(0, false);
    Mark("steps back");
    Wait(2);
    here = 0;
    Mark("leaves");
    Wait(1.5);
    Write($"play-{kind}{(only is null ? "" : "-" + only)}{(channels == 2 ? "" : "-" + channels)}", [.. all], channels);
    Console.WriteLine($"   mixing took {clock.Elapsed.TotalSeconds / (all.Count / channels / 48000.0):0.000} of the time; {string.Join(", ", marks)}");
    File.WriteAllLines(Path.Combine(folder, $"play-{kind}.txt"), marks);
}

void Write(string name, float[] s, int channels)
{
    using var w = new BinaryWriter(File.Create(Path.Combine(folder, name + ".wav")));
    var bytes = s.Length * 2;
    w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(48000); w.Write(96000 * channels); w.Write((short)(2 * channels)); w.Write((short)16); w.Write("data"u8); w.Write(bytes);
    foreach (var v in s) w.Write((short)(Math.Clamp(v, -1, 1) * 32767));
    Console.WriteLine($"{name,-24} {s.Length / channels / 48000.0,6:0.00} s  peak {s.Max(Math.Abs):0.000}  rms {20 * Math.Log10(Math.Sqrt(s.Average(v => (double)v * v)) + 1e-9):0.0} dB  {(s.All(float.IsFinite) ? "" : "NOT FINITE")}");
}
