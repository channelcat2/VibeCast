using System.Globalization;

namespace VibeCast.Core;

/// <summary>What plays a note.</summary>
public enum ArcadeVoicing { Square, Bell, Keys, Flute, Pluck, MusicBox, Brass, Clav, Koto, Celesta, Bass, Tuba, Slap, Pad }

/// <summary>The tune of a machine and what it says when something happens. All of them were written for VibeCast.</summary>
/// <param name="Key">The note that is 1, as a MIDI number.</param>
/// <param name="Scale">How many half tones each step of the scale is above 1.</param>
/// <param name="Bar">How many eighths a bar has.</param>
/// <param name="Swing">How much later every second eighth comes, in parts of an eighth.</param>
/// <param name="Chords">The step each bar stands on.</param>
/// <param name="Lead">Steps with their length in eighths: "5:1.5" is the fifth for one and a half, a ' is an octave higher, a comma one lower, and a dot is silence.</param>
/// <param name="Beat">Kick, snare, hat and something small, a bar of sixteenths each: x is a hit, o a soft one.</param>
public sealed record ArcadeTune(CraneKind Kind, double Pace, int Key, int[] Scale, int Bar, double Swing, int[] Chords, string Lead, ArcadeVoicing Sings, ArcadeVoicing Fills, ArcadeVoicing Low, string Bass, string Fill, string[] Beat)
{
    /// <summary>A try begins, something was won, something special, nothing at all, and nearly.</summary>
    public required string Start { get; init; }
    public required string Win { get; init; }
    public required string Special { get; init; }
    public required string Miss { get; init; }
    public required string Near { get; init; }
    /// <summary>Makes all of them equally loud for people, as measured with tools/ArcadeSounds.</summary>
    public float Level { get; init; } = 1;

    private static readonly int[] Major = [0, 2, 4, 5, 7, 9, 11], Minor = [0, 2, 3, 5, 7, 8, 10], Dorian = [0, 2, 3, 5, 7, 9, 10], Yo = [0, 2, 5, 7, 9];

    public static readonly ArcadeTune[] All =
    [
        // A merry one, as at a fair.
        new(CraneKind.Classic, 126, 72, Major, 8, 0, [1, 6, 4, 5, 1, 3, 4, 5],
            "5:1.5 3:.5 5 1':2 . 7 5 | 6:1.5 5:.5 3 1:3 .:2 | 4 6 1' 6:2 . 5 4 | 5:3 . 2 4 7:2 | 1':1.5 7:.5 1' 3':2 . 2' 1' | 7:1.5 5:.5 3 5:3 .:2 | 6 1' 4' 3' 2' 1' 6:2 | 7 2' 7 5:3 .:2",
            ArcadeVoicing.Square, ArcadeVoicing.MusicBox, ArcadeVoicing.Bass, "1 . 1 . 5 . 1 5", ".1.3.5.3", ["x.......x.......", "....x.......x...", "x.o.x.o.x.o.x.o.", "............o.o."])
        { Level = 1.06f, Start = "1:.5 3:.5 5:.5 1':1.5", Win = "5:.5 5:.5 5:.5 1':1.5 7:.5 1':.5 3':1 2':.5 5':3", Special = "1':.5 3':.5 5':2", Miss = "3 2 1:2", Near = "5:.5 6:.5 7:2.5" },
        // Late in the evening, by the harbour.
        new(CraneKind.Bridge, 104, 69, Dorian, 8, 0.12, [1, 6, 7, 5, 1, 6, 7, 1],
            "1':2 7 5 . 4 5:2 | 3:3 4 5:2 .:2 | 2:2 4 7:2 5 4:2 | 5:5 .:3 | 1':2 7 1' . 2' 3':2 | 1':3 6 5:2 .:2 | 4 5 7:2 2':2 7:2 | 1':5 .:3",
            ArcadeVoicing.Flute, ArcadeVoicing.Keys, ArcadeVoicing.Bass, "1 . . 1 . 1 5 7", "x..x..x.", ["x.....x...x.....", "....x.......x...", "x.x.x.x.x.x.x.x.", "...o......o....o"])
        { Level = 0.97f, Start = "1:.5 5:.5 7:.5 1':1.5", Win = "1:.5 3:.5 5:.5 1':1 7:.5 1':.5 3':1 4':.5 5':3", Special = "5:.5 1':.5 3':2", Miss = "5 4 1:2", Near = "4:.5 5:.5 7:2.5" },
        // Bubbles.
        new(CraneKind.Capsules, 134, 67, Major, 8, 0, [1, 4, 1, 5, 1, 4, 5, 1],
            "1 3 5 3 1' . 5:2 | 4 6 1' 6 4' . 1':2 | 3 5 1' 5 3' 2' 1':2 | 2' 7 5 4 2:2 .:2 | 1 3 5 1' 7 5 3:2 | 6 4 6 1' 2' 1' 6:2 | 5 7 2' 4' 3' 2' 7:2 | 1':2 5 5 1':2 .:2",
            ArcadeVoicing.MusicBox, ArcadeVoicing.Pluck, ArcadeVoicing.Bass, "1 . 5 . 1 . 5 .", "..3...5.", ["x...x...x...x...", "", "..x...x...x...x.", "o.....o...o....."])
        { Level = 0.93f, Start = "1:.5 5:.5 3:.5 1':1.5", Win = "1:.5 3:.5 5:.5 1':.5 3:.5 5:.5 1':.5 3':.5 5':3", Special = "3':.5 5':.5 1'':2", Miss = "5 3 1:2", Near = "2:.5 4:.5 7:2.5" },
        // Under water, three beats to a bar.
        new(CraneKind.Rings, 100, 75, Major, 6, 0, [1, 6, 4, 5, 3, 6, 2, 5],
            "5:3 3 5:2 | 1':4 7 6 | 6:3 4 6:2 | 7:5 . | 7:3 5 7:2 | 3':3 1':3 | 2':2 1' 6 4:2 | 5:5 .",
            ArcadeVoicing.Bell, ArcadeVoicing.Celesta, ArcadeVoicing.Pad, "1 . . . . .", "135353", ["x...........", "", "....o...o...", "........o..."])
        { Level = 0.73f, Start = "1:.5 3:.5 5:.5 7:1.5", Win = "5:.5 1':.5 3':.5 5':1 3':.5 1':.5 2':.5 5':3", Special = "5:.5 7:.5 3':2", Miss = "3 6, 1:2", Near = "3:.5 5:.5 7:2.5" },
        // Somebody large and friendly comes along.
        new(CraneKind.Jumbo, 96, 70, Major, 8, 0.18, [1, 4, 1, 5, 1, 4, 5, 1],
            "3 . 3 4 5:2 1:2 | 6 . 6 7 1':2 4:2 | 5:1.5 4:.5 3:2 1:2 3:2 | 2:4 .:4 | 3 . 3 4 5:2 1':2 | 2' 1' 6:2 4:2 6:2 | 5:1.5 6:.5 7:2 5 4 2:2 | 1:4 .:4",
            ArcadeVoicing.Brass, ArcadeVoicing.Pluck, ArcadeVoicing.Tuba, "1 . . . 5, . . .", "..x...x.", ["x.......x.......", "....x.......x..o", "", "..o...o...o...o."])
        { Level = 1.13f, Start = "1:.5 1:.5 5:.5 1':1.5", Win = "5,:.5 1:.5 3:.5 5:1.5 3:.5 5:1 6:.5 7:.5 1':3", Special = "1:.5 5:.5 1':2", Miss = "3 2 5,:2", Near = "3:.5 4:.5 5:2.5" },
        // Struts about with its hands in its pockets.
        new(CraneKind.Tower, 112, 74, Minor, 8, 0.10, [1, 1, 4, 1, 6, 7, 1, 1],
            "1 . 3 4 . 5 .:2 | 7 5 4 3 . 1 .:2 | 4 . 6 1' . 6 4:2 | 5 4 3 1 .:4 | 6 . 1' 6 . 5 4:2 | 7 . 2' 7 . 5 4:2 | 1' . 7 5 4 5 3:2 | 1:2 .:6",
            ArcadeVoicing.Clav, ArcadeVoicing.Keys, ArcadeVoicing.Slap, "1 . 1' . . 1 7, 1", "...x..x.", ["x..o..x...x.....", "....x..o....x..o", "x.xox.xox.xox.xo", ""])
        { Level = 1.2f, Start = "1:.5 3:.5 4:.5 5:1.5", Win = "1:.5 3:.5 4:.5 5:1 7:.5 5:.5 7:.5 1':.5 3':3", Special = "5:.5 7:.5 1':2", Miss = "4 3 1:2", Near = "3:.5 4:.5 5:2.5" },
        // A summer festival with drums and a flute.
        new(CraneKind.Takoyaki, 120, 74, Yo, 8, 0, [1, 1, 4, 1, 1, 4, 5, 1],
            "5 5 4 5 1':2 5:2 | 4 3 4 5 3:2 .:2 | 2 3 4:2 5 4 3 2 | 3:2 1:2 .:4 | 1' 1' 5 1' 2':2 1':2 | 5 4 5 1' 4:2 .:2 | 3 4 5 4 3 2 1 2 | 1:4 .:4",
            ArcadeVoicing.Flute, ArcadeVoicing.Koto, ArcadeVoicing.Koto, "1, . . . 4, . 1, .", "1.41.4.1", ["x.....x.x...x...", "", "", "x...o.x...o.x..."])
        { Level = 0.84f, Start = "1:.5 2:.5 4:.5 1':1.5", Win = "4:.5 5:.5 1':1 5:.5 1':.5 2':.5 1':.5 2':.5 4':3", Special = "4:.5 1':.5 4':2", Miss = "4 2 1:2", Near = "3:.5 4:.5 5:2.5" },
        // Skips along with a bag of candy.
        new(CraneKind.Sweets, 122, 77, Major, 8, 0.30, [1, 6, 2, 5, 3, 6, 2, 5],
            "3 5 6 5 3:2 .:2 | 1' 7 6 5 6:2 .:2 | 4 6 2' 1' 6:2 4:2 | 5:3 6 7:2 .:2 | 7 5 7 2' 7:2 .:2 | 1' 6 1' 3' 1':2 .:2 | 2' 1' 6 4 5 6 7:2 | 1':4 .:4",
            ArcadeVoicing.Celesta, ArcadeVoicing.Pluck, ArcadeVoicing.Bass, "1 . 3 . 5 . 6 .", "..x...x.", ["x.......x.......", "....o.......o...", "x...x.x.x...x.x.", ""])
        { Start = "3:.5 5:.5 6:.5 1':1.5", Win = "1:.5 3:.5 5:.5 6:.5 1':1 6:.5 1':.5 2':.5 3':3", Special = "6:.5 1':.5 3':2", Miss = "6 5 3:2", Near = "5:.5 6:.5 7:2.5" },
    ];
    public static ArcadeTune Of(CraneKind kind) => All.First(t => t.Kind == kind);

    /// <summary>The note of a step, which may be beyond the scale.</summary>
    public int Note(int step)
    {
        var i = step - 1;
        var up = (int)Math.Floor(i / (double)Scale.Length);
        return Key + up * 12 + Scale[i - up * Scale.Length];
    }

    /// <summary>When each note begins and how long it is, in eighths. The length of all is the last number.</summary>
    public (List<(double At, int Note, double Long)> Notes, double Long) Read(string line)
    {
        var (notes, at) = (new List<(double, int, double)>(), 0.0);
        foreach (var word in line.Split([' ', '|'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = word.Split(':');
            var @long = parts.Length > 1 ? double.Parse(parts[1], CultureInfo.InvariantCulture) : 1;
            if (Step(parts[0]) is { } note) notes.Add((at, note, @long));
            at += @long;
        }
        return (notes, at);
    }
    private int? Step(string word) => word == "." ? null : Note(int.Parse(word.TrimEnd('\'', ','), CultureInfo.InvariantCulture)) + 12 * (word.Count(c => c == '\'') - word.Count(c => c == ','));
}

/// <summary>
/// Plays the tunes, note by note, so that nothing has to be kept and nothing is quite the same twice. It comes out of two small loudspeakers in the sign of
/// the machine: this is the left one, and <see cref="Other"/> the right one, which has to be asked right after it.
/// </summary>
public sealed class ArcadeBand : ArcadeStream
{
    private enum Drum { Kick, Snare, Hat, Small }
    private sealed class Note
    {
        public ArcadeVoicing How; public Drum? Hits;
        public float F, Loud, Left, Right, Turn, Turn2, X, Y;
        public int T, Long, Late;
        public float[]? String; public int At;
    }
    private sealed class Second(ArcadeBand of) : ArcadeStream { public override void Fill(Span<float> to) { of._right.AsSpan(0, to.Length).CopyTo(to); Array.Clear(of._right); } }

    public ArcadeStream Other { get; }
    private readonly float[] _right = new float[ArcadeMixer.Piece];
    private readonly List<Note> _notes = [];
    private readonly Random _r;
    private ArcadeTune _tune = ArcadeTune.All[0];
    private List<(double At, int Note, double Long)> _lead = [];
    private double _at, _whole = 64;
    private int _round;
    private bool _plays;
    private readonly float[] _low = new float[2], _high = new float[2];

    /// <param name="music">Otherwise it only says something now and then, and counts as a sound.</param>
    public ArcadeBand(int seed, bool music = true)
    {
        (Music, Echo) = (music, 1.1f);
        _r = new(seed);
        Other = new Second(this) { Music = music, Echo = 1.1f };
    }

    /// <summary>How much goes on: 0 as it calls for somebody to play, 1 while one plays, 2 while the claw is down and everybody holds their breath.</summary>
    public int Mood { get; set; }
    public ArcadeTune Tune => _tune;

    /// <summary>Begins the tune of another machine from its first bar, or none.</summary>
    public void Take(ArcadeTune? tune)
    {
        if (tune is null) { _plays = false; return; }
        if (_plays && tune == _tune) return;
        // What still sounds of the last one dies away by itself.
        foreach (var n in _notes) n.Long = Math.Min(n.Long, n.T + 1200);
        (_tune, _plays, _at, _round) = (tune, true, -1, 0);
        (_lead, _whole) = tune.Read(tune.Lead);
    }

    /// <summary>Says something in the voice of the machine at once, over its tune.</summary>
    /// <returns>For how many seconds.</returns>
    public double Say(ArcadeTune by, string line, float loud, bool rich)
    {
        var (notes, @long) = by.Read(line);
        var eighth = 30 / Math.Max(by.Pace, 112);
        foreach (var (at, note, l) in notes)
        {
            var late = (int)(at * eighth * Rate);
            Put(by, by.Sings, note, l * eighth, loud, 0.5f, late);
            if (!rich) continue;
            // With a second voice below, and a bell on top.
            Put(by, by.Fills, Below(by, note), l * eighth, loud * 0.55f, 0.25f, late);
            Put(by, ArcadeVoicing.Bell, note + 12, l * eighth, loud * 0.28f, 0.75f, late);
        }
        if (rich)
        {
            var last = notes[^1];
            var late = (int)(last.At * eighth * Rate);
            foreach (var (i, step) in new[] { 1, 3, 5 }.Index()) Put(by, by.Fills, by.Note(by.Scale.Length == 5 ? step is 3 ? 4 : step is 5 ? 6 : 1 : step), last.Long * eighth, loud * 0.4f, 0.3f + 0.2f * i, late);
            Put(by, by.Low == ArcadeVoicing.Pad ? ArcadeVoicing.Bass : by.Low, by.Key - 24, last.Long * eighth * 0.8, loud * 0.8f, 0.5f, late);
            foreach (var at in new[] { 0.0, 1, 2, 3 }) if (at < last.At) Hit(at % 2 == 0 ? Drum.Kick : Drum.Snare, loud * 0.5f, (int)(at * 2 * eighth * Rate));
            Hit(Drum.Kick, loud * 0.7f, late);
        }
        return @long * eighth;
    }
    /// <summary>A third below, in the scale.</summary>
    private static int Below(ArcadeTune by, int note)
    {
        for (var (i, seen) = (1, 0); i < 9; i++) if (by.Scale.Contains(((note - i - by.Key) % 12 + 12) % 12) && ++seen == 2) return note - i;
        return note - 12;
    }

    private void Put(ArcadeTune by, ArcadeVoicing how, int note, double seconds, float loud, float side, int late)
    {
        if (_notes.Count > 48) return;
        // Each player is a little early or late, and never quite as loud.
        var n = new Note { How = how, F = 440 * MathF.Pow(2, (note - 69) / 12f), Loud = loud * by.Level * (0.9f + 0.2f * _r.NextSingle()), Long = (int)(seconds * Rate), Late = late + (int)(_r.NextSingle() * 150), Left = MathF.Cos(side * MathF.PI / 2), Right = MathF.Sin(side * MathF.PI / 2) };
        if (how is ArcadeVoicing.Koto or ArcadeVoicing.Pluck)
        {
            n.String = new float[Math.Max(8, (int)(Rate / n.F))];
            var x = 0f;
            for (var i = 0; i < n.String.Length; i++) n.String[i] = x += (_r.NextSingle() * 2 - 1 - x) * (how == ArcadeVoicing.Koto ? 0.55f : 0.30f);
            var middle = n.String.Average();
            for (var i = 0; i < n.String.Length; i++) n.String[i] -= middle;
        }
        _notes.Add(n);
    }
    private void Hit(Drum what, float loud, int late) { if (_notes.Count <= 48) _notes.Add(new() { Hits = what, Loud = loud * (0.85f + 0.3f * _r.NextSingle()), Late = late, Long = Rate / 3, Left = what == Drum.Hat ? 0.6f : what == Drum.Small ? 0.85f : 0.7f, Right = what == Drum.Hat ? 0.8f : what == Drum.Small ? 0.5f : 0.7f }); }

    /// <summary>What begins between two moments of the tune.</summary>
    private void Begin(double from, double to, double eighth)
    {
        var t = _tune;
        bool In(double at, out int late) { if (at < from || at >= to) { late = 0; return false; } late = (int)((at - from) * eighth * Rate); return true; }
        double Swung(double at) => at + (Math.Abs(at % 1) < 0.01 && (int)at % 2 == 1 ? t.Swing : 0);
        var (bars, loose) = (t.Chords.Length, Mood == 2);
        // While nobody plays, every second round goes without the lead, and a softer one plays it now and then.
        var leads = !loose && (Mood == 1 || _round % 2 == 0);
        if (leads)
            foreach (var (at, note, @long) in _lead)
                if (In(Swung(at), out var late))
                {
                    var up = _round % 4 == 2 && at >= _whole / 2 ? 12 : 0;
                    Put(t, _round % 4 == 3 ? t.Fills : t.Sings, note + (t.Kind == CraneKind.Rings || t.Fills == ArcadeVoicing.Keys && _round % 4 == 3 ? 0 : up), @long * eighth * 0.92, 0.30f, 0.45f, late);
                }
        for (var bar = Math.Max(0, (int)(from / t.Bar)); bar <= Math.Min(bars - 1, (int)(to / t.Bar)); bar++)
        {
            var root = t.Chords[bar];
            int Of(int step) => t.Note(root + step - 1);
            var bass = t.Bass.Split(' ');
            for (var i = 0; i < t.Bar; i++)
            {
                if (!In(Swung(bar * t.Bar + i), out var late)) continue;
                if (bass[i] != ".")
                {
                    var step = bass[i][0] - '0';
                    var o = Of(step) - 24 + 12 * (bass[i].Count(c => c == '\'') - bass[i].Count(c => c == ','));
                    while (o > 57) o -= 12;
                    while (o < 34) o += 12;
                    if (t.Low == ArcadeVoicing.Pad) foreach (var (k, s) in new[] { 1, 3, 5 }.Index()) Put(t, t.Low, Of(s) - 12, t.Bar * eighth, 0.13f, 0.2f + 0.3f * k, late);
                    else Put(t, t.Low, o, eighth * (t.Low == ArcadeVoicing.Tuba ? 1.5 : 0.9), 0.36f, 0.5f, late);
                }
                if (loose) continue;
                var c = t.Fill[i];
                if (c == 'x') foreach (var (k, s) in new[] { 3, 5, 7 }.Index()) { if (s == 7 && t.Low is ArcadeVoicing.Tuba or ArcadeVoicing.Bass && t.Fills != ArcadeVoicing.Keys) continue; Put(t, t.Fills, Down(Of(s)), eighth * 0.8, 0.12f, 0.75f + 0.08f * k, late); }
                else if (c != '.') Put(t, t.Fills, Down(Of(c - '0')) + (t.Fills is ArcadeVoicing.MusicBox or ArcadeVoicing.Celesta ? 12 : 0), eighth, 0.15f, 0.75f, late);
            }
            for (var d = 0; d < 4; d++)
                for (var i = 0; i < t.Beat[d].Length; i++)
                {
                    if (t.Beat[d][i] == '.' || !In(Swung(bar * t.Bar + i / 2.0), out var late)) continue;
                    if (loose && d < 2 || Mood == 0 && d == 1 && _round % 2 == 1) continue;
                    Hit((Drum)d, (t.Beat[d][i] == 'x' ? 1 : 0.5f) * (d switch { 0 => 0.50f, 1 => 0.26f, 2 => 0.10f, _ => 0.20f }) * (Mood == 1 ? 1 : 0.7f), late);
                }
        }
        static int Down(int note) { while (note > 76) note -= 12; return note; }
    }

    public override void Fill(Span<float> to)
    {
        if (_plays)
        {
            var eighth = 30 / _tune.Pace;
            var next = _at + to.Length / (eighth * Rate);
            Begin(_at, next, eighth);
            if (next >= _whole) { next -= _whole; _round++; Begin(0, next, eighth); }
            _at = next;
        }
        for (var k = _notes.Count - 1; k >= 0; k--)
        {
            var n = _notes[k];
            if (n.Late >= to.Length) { n.Late -= to.Length; continue; }
            var over = false;
            for (var i = n.Late; i < to.Length && !over; i++)
            {
                var v = (n.Hits is { } d ? Struck(n, d) : Played(n, out over)) * n.Loud;
                if (n.Hits is not null) over = n.T > n.Long;
                to[i] += v * n.Left;
                _right[i] += v * n.Right;
                n.T++;
            }
            n.Late = 0;
            if (over) _notes.RemoveAt(k);
        }
        Small(to, 0);
        Small(_right.AsSpan(0, to.Length), 1);
    }

    /// <summary>A small loudspeaker has nothing deep and nothing very high in it.</summary>
    private void Small(Span<float> s, int side)
    {
        for (var i = 0; i < s.Length; i++)
        {
            _low[side] += (s[i] - _low[side]) * 0.0135f;
            _high[side] += (s[i] - _low[side] * 0.85f - _high[side]) * 0.62f;
            s[i] = _high[side];
        }
    }

    private float Struck(Note n, Drum what)
    {
        var t = n.T / (float)Rate;
        var x = _r.NextSingle() * 2 - 1;
        switch (what)
        {
            case Drum.Kick:
                var drum = _tune.Kind == CraneKind.Takoyaki;
                n.Turn += (drum ? 82 + 20 * MathF.Exp(-t / 0.02f) : 62 + 70 * MathF.Exp(-t / 0.018f)) / Rate;
                n.X += (x - n.X) * 0.06f;
                return (MathF.Sin(MathF.Tau * n.Turn) * MathF.Exp(-t / (drum ? 0.13f : 0.075f)) + n.X * 1.2f * MathF.Exp(-t / 0.006f)) * Math.Min(1, t / 0.0015f);
            case Drum.Snare:
                n.X += (x - n.X) * 0.38f; n.Y += (n.X - n.Y) * 0.10f;
                n.Turn += 196f / Rate;
                return ((n.X - n.Y) * 0.9f * MathF.Exp(-t / 0.050f) + MathF.Sin(MathF.Tau * n.Turn) * 0.5f * MathF.Exp(-t / 0.030f)) * Math.Min(1, t / 0.001f);
            case Drum.Hat:
                n.X += (x - n.X) * 0.45f;
                return (x - n.X) * MathF.Exp(-t / 0.022f) * Math.Min(1, t / 0.0008f);
            default:
                // A small block of wood.
                n.Turn += 1f / Rate;
                return (MathF.Sin(MathF.Tau * 830 * n.Turn) * 0.7f + MathF.Sin(MathF.Tau * 1310 * n.Turn) * 0.4f) * MathF.Exp(-t / 0.022f) * Math.Min(1, t / 0.0008f);
        }
    }

    private static float Played(Note n, out bool over)
    {
        var t = n.T / (float)Rate;
        var held = n.Long / (float)Rate;
        var f = n.F;
        n.Turn += f / Rate;
        n.Turn -= MathF.Floor(n.Turn);
        var a = MathF.Tau * n.Turn;
        float Fades(float by, float after) => MathF.Exp(-t / by) * (t < held ? 1 : MathF.Exp(-(t - held) / after));
        float v, e;
        switch (n.How)
        {
            case ArcadeVoicing.Square:
                // Not quite even, with a slow tremble, and rounded off.
                var duty = 0.36f + 0.06f * MathF.Sin(t * 5);
                v = (n.Turn < duty ? 1 : -1) + Edge(n.Turn, f) - Edge((n.Turn - duty + 1) % 1, f) + (1 - 2 * duty);
                n.X += (v - n.X) * 0.30f; v = n.X * 0.42f;
                e = Fades(0.45f, 0.03f);
                break;
            case ArcadeVoicing.Bell:
                n.Turn2 = (n.Turn2 + f * 3.5f / Rate) % 1;
                v = MathF.Sin(a + 1.1f * MathF.Exp(-t / 0.18f) * MathF.Sin(MathF.Tau * n.Turn2)) * 0.62f;
                e = Fades(0.55f, 0.35f);
                break;
            case ArcadeVoicing.Keys:
                v = MathF.Sin(a + 0.9f * MathF.Exp(-t / 0.22f) * MathF.Sin(a)) * 0.58f * (1 + 0.12f * MathF.Sin(t * 30));
                e = Fades(0.70f, 0.07f);
                break;
            case ArcadeVoicing.Flute:
                var swell = Math.Min(1, t / 0.045f);
                n.X += (Hash(n.T) - n.X) * 0.25f;
                var shake = 0.035f * Math.Clamp((t - 0.18f) * 4, 0, 1) * MathF.Sin(t * 33);
                v = (MathF.Sin(a + shake * 6) + 0.26f * MathF.Sin(2 * a) + 0.10f * MathF.Sin(3 * a) + n.X * 0.16f) * 0.52f * swell;
                e = t < held ? 1 : MathF.Exp(-(t - held) / 0.045f);
                break;
            case ArcadeVoicing.MusicBox:
                v = (MathF.Sin(a) + 0.34f * MathF.Exp(-t / 0.05f) * MathF.Sin(4.02f * MathF.Tau * f * t) + 0.12f * MathF.Exp(-t / 0.02f) * MathF.Sin(9.1f * MathF.Tau * f * t)) * 0.56f;
                e = MathF.Exp(-t / 0.30f);
                break;
            case ArcadeVoicing.Celesta:
                v = (MathF.Sin(a) + 0.30f * MathF.Exp(-t / 0.12f) * MathF.Sin(2 * a) + 0.18f * MathF.Exp(-t / 0.04f) * MathF.Sin(5.4f * MathF.Tau * f * t)) * 0.56f;
                e = Fades(0.42f, 0.16f);
                break;
            case ArcadeVoicing.Brass or ArcadeVoicing.Tuba:
                v = 2 * n.Turn - 1 - Edge(n.Turn, f);
                // It opens as somebody blows into it.
                var open = Math.Min(1, t / 0.05f) * (0.6f + 0.4f * MathF.Exp(-t / 0.25f));
                var k = 1 - MathF.Exp(-MathF.Tau * (f * (n.How == ArcadeVoicing.Tuba ? 2.0f : 1.2f) + (n.How == ArcadeVoicing.Tuba ? 250 : 1500) * open) / Rate);
                n.X += (v - n.X) * k; n.Y += (n.X - n.Y) * k; v = n.Y * 0.85f;
                e = Math.Min(1, t / 0.022f) * (t < held ? 1 : MathF.Exp(-(t - held) / 0.05f));
                break;
            case ArcadeVoicing.Clav:
                v = (n.Turn < 0.18f ? 1 : -1) + Edge(n.Turn, f) - Edge((n.Turn - 0.18f + 1) % 1, f) + 0.64f;
                var kc = 1 - MathF.Exp(-MathF.Tau * (700 + 2600 * MathF.Exp(-t / 0.07f)) / Rate);
                n.X += (v - n.X) * kc; v = n.X * 0.55f;
                e = Fades(0.22f, 0.02f);
                break;
            case ArcadeVoicing.Slap:
                v = MathF.Sin(a) + 0.5f * MathF.Exp(-t / 0.09f) * MathF.Sin(2 * a) + 0.35f * MathF.Exp(-t / 0.035f) * MathF.Sin(3 * a) + 0.22f * MathF.Exp(-t / 0.014f) * MathF.Sin(7 * a);
                v *= 0.62f;
                e = Fades(0.30f, 0.02f);
                break;
            case ArcadeVoicing.Bass:
                v = (MathF.Sin(a) + 0.38f * MathF.Sin(2 * a) + 0.20f * MathF.Sin(3 * a)) * 0.62f;
                e = Fades(0.55f, 0.025f);
                break;
            case ArcadeVoicing.Pad:
                n.Turn2 = (n.Turn2 + f * 1.004f / Rate) % 1;
                v = (MathF.Sin(a) + MathF.Sin(MathF.Tau * n.Turn2) + 0.3f * MathF.Sin(2 * a)) * 0.40f;
                e = Math.Min(1, t / 0.20f) * (t < held ? 1 : MathF.Exp(-(t - held) / 0.30f));
                break;
            default:
                // A string: what was plucked goes around in it and loses its edges.
                var s = n.String!;
                // It is as long as whole moments allow, so it is played a little faster or slower to be in tune.
                for (n.Turn2 += f * (s.Length + 0.5f) / Rate; n.Turn2 >= 1; n.Turn2--)
                {
                    var next = (n.At + 1) % s.Length;
                    (n.X, n.Y) = (n.Y, s[n.At]);
                    s[n.At] = (0.5f * s[n.At] + 0.5f * s[next]) * (n.How == ArcadeVoicing.Koto ? 0.9965f : 0.988f);
                    n.At = next;
                }
                v = (n.X + (n.Y - n.X) * n.Turn2) * 1.5f;
                e = t < held * 2.5f ? 1 : MathF.Exp(-(t - held * 2.5f) / 0.08f);
                break;
        }
        over = t > held && e < 0.0015f || t > 3 || n.String is not null && t > held * 2.5f + 0.5f;
        return v * e * Math.Min(1, t / 0.002f);
    }
    private static float Hash(int i) { var x = (uint)i * 2654435761u; x ^= x >> 15; x *= 2246822519u; x ^= x >> 13; return x / 2147483648f - 1; }
    /// <summary>Takes the sharp corner off a jump, so that high notes don't whistle.</summary>
    private static float Edge(float turn, float f)
    {
        var d = f / Rate;
        if (turn < d) { var x = turn / d; return x + x - x * x - 1; }
        if (turn > 1 - d) { var x = (turn - 1) / d; return x * x + x + x + 1; }
        return 0;
    }
}
