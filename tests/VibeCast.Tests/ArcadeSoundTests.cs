using System.Numerics;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class ArcadeSoundTests
{
    private static readonly ArcadeEar Ear = ArcadeEar.Of(new(0, 1.4f, 2), new(0, 1.4f, 0));
    private static float[] Tone(double pitch, double seconds = 0.5) => [.. Enumerable.Range(0, (int)(seconds * 48000)).Select(i => (float)(0.5 * Math.Sin(Math.Tau * pitch * i / 48000)))];

    /// <summary>How loud each channel is while something plays from there.</summary>
    private static double[] Heard(int channels, Vector3 at, bool inside = false, double pitch = 700, float loud = 0.2f, float near = 1)
    {
        var mix = new ArcadeMixer(channels) { Ear = Ear, Fades = 0, Near = near };
        mix.Play(Tone(pitch), at, loud, inside);
        var sum = new double[channels];
        var piece = new float[ArcadeMixer.Piece * channels];
        for (var k = 0; k < 40; k++) { mix.Mix(piece); if (k > 4) for (var i = 0; i < piece.Length; i++) sum[i % channels] += piece[i] * piece[i]; }
        return [.. sum.Select(s => Math.Sqrt(s / 35 / ArcadeMixer.Piece))];
    }

    [Fact]
    public async Task Every_short_sound_can_be_heard_is_clean_and_has_no_sudden_end()
    {
        var bank = await ArcadeGrains.Bank;
        foreach (var (name, all) in bank.Hits.Select(h => (h.Key.ToString(), h.Value)).Concat(bank.Things.Select(t => (t.Key, t.Value))))
        {
            Assert.True(all.Length >= 2, name);
            foreach (var s in all)
            {
                Assert.True(s.All(float.IsFinite), name);
                Assert.InRange(s.Max(Math.Abs), 0.75f, 0.85f);
                Assert.True(Math.Abs(s[0]) < 0.02f && Math.Abs(s[^1]) < 0.02f, name);
            }
            Assert.False(all[0].SequenceEqual(all[1]), $"{name} is always the same");
        }
    }

    /// <summary>What falls must not ring for long, or a heap of toys sounds like a cartoon.</summary>
    [Fact]
    public async Task Contacts_are_over_quickly()
    {
        var bank = await ArcadeGrains.Bank;
        foreach (var (what, all) in bank.Hits)
            foreach (var s in all)
            {
                var whole = s.Sum(v => (double)v * v);
                var late = s.Skip((int)(48000 * (what is ArcadeStuff.Ring or ArcadeStuff.Bar ? 0.20 : 0.13))).Sum(v => (double)v * v);
                Assert.True(late < whole * 0.05, $"{what}: {late / whole:0.000}");
            }
    }

    [Theory, InlineData(2), InlineData(6), InlineData(8)]
    public void A_sound_comes_from_its_side(int channels)
    {
        var (left, right) = (Heard(channels, new(-1, 1.4f, 0)), Heard(channels, new(1, 1.4f, 0)));
        Assert.True(left[0] > left[1] * 1.5 && right[1] > right[0] * 1.5, $"{string.Join(" ", left)} and {string.Join(" ", right)}");
        Assert.Equal(left[0], right[1], left[0] * 0.25);
        if (channels == 2) return;
        Assert.Equal(0, left[3], 6); // The one for the deepest sounds gets them from the receiver.
        var behind = Heard(channels, new(-2, 1.4f, 4));
        Assert.True(behind[4] > behind[0] && behind[4] > behind[5], string.Join(" ", behind));
    }

    [Fact]
    public void It_gets_quieter_with_the_distance_and_duller_behind_glass()
    {
        double All(double[] c) => Math.Sqrt(c.Sum(v => v * v));
        Assert.True(All(Heard(2, new(0, 1.4f, 0.4f))) > 1.8 * All(Heard(2, new(0, 1.4f, -2.5f))));
        // From afar the glass takes the high ones, and hardly touches the others.
        double Left(double pitch, float near) => All(Heard(2, new(0, 1.4f, 0), true, pitch, near: near)) / All(Heard(2, new(0, 1.4f, 0), false, pitch));
        Assert.True(Left(5000, 0) < 0.5 * Left(300, 0));
        Assert.True(Left(5000, 1) > 2 * Left(5000, 0));
    }

    [Fact]
    public void Many_at_once_are_never_too_loud_and_leaving_ends_in_silence()
    {
        var mix = new ArcadeMixer(2) { Ear = Ear, Fades = 0.5f };
        var piece = new float[ArcadeMixer.Piece * 2];
        for (var k = 0; k < 100; k++)
        {
            for (var i = 0; i < 4; i++) mix.Play(Tone(200 + 90 * i, 0.2), new(i - 2, 1, 0.5f), 1);
            mix.Mix(piece);
            Assert.All(piece, v => Assert.InRange(v, -ArcadeMixer.Ceiling, ArcadeMixer.Ceiling));
        }
        mix.Loud = 0;
        for (var k = 0; k < 60; k++) mix.Mix(piece);
        Assert.True(mix.Silent);
        Assert.All(piece, v => Assert.Equal(0, v));
    }

    [Fact]
    public void Each_machine_has_a_tune_of_its_own_with_full_bars()
    {
        Assert.Equal(Enum.GetValues<CraneKind>().Order(), ArcadeTune.All.Select(t => t.Kind).Order());
        foreach (var t in ArcadeTune.All)
        {
            var bars = t.Lead.Split('|');
            Assert.Equal(t.Chords.Length, bars.Length);
            Assert.All(bars, b => Assert.Equal(t.Bar, t.Read(b).Long, 3));
            Assert.Equal(t.Bar, t.Bass.Split(' ').Length);
            Assert.Equal(t.Bar, t.Fill.Length);
            Assert.All(t.Beat, b => Assert.True(b.Length == 0 || b.Length == t.Bar * 2, $"{t.Kind}: {b}"));
            foreach (var line in new[] { t.Lead, t.Start, t.Win, t.Special, t.Miss, t.Near }) Assert.All(t.Read(line).Notes, n => Assert.InRange(n.Note, 48, 108));
            Assert.InRange(t.Read(t.Win).Long * 30 / Math.Max(t.Pace, 112), 1.2, 3.4); // Over before the prize is put away.
        }
        Assert.Equal(ArcadeTune.All.Length, ArcadeTune.All.Select(t => t.Win + t.Key).Distinct().Count());
    }

    /// <summary>Nobody touches anything, then the claw goes down: that is heard, and with everything switched off it is not.</summary>
    [Fact]
    public async Task A_game_is_heard_unless_it_is_switched_off()
    {
        var bank = await ArcadeGrains.Bank;
        var (on, off) = (Play(true), Play(false));
        Assert.True(on > 0.003, $"{on}");
        Assert.Equal(0, off, 5);

        double Play(bool heard)
        {
            var game = CraneGame.Of(CraneKind.Bridge, [], false, 4);
            var mix = new ArcadeMixer { Sounds = heard, Tunes = heard, Fades = 0 };
            var foley = new ArcadeFoley(mix, bank);
            var (piece, sum, n) = (new float[ArcadeMixer.Piece * 2], 0.0, 0);
            for (var k = 0; k < 300; k++)
            {
                for (var i = 0; i < 2; i++) game.Step(new(k < 60 ? new(1, 0) : default, k == 90 && i == 0));
                foley.Follow(new(1 / 60f, Ear, new(game, new(0, 0.92f, 0), 1), game.Kind, true, k < 60 ? new(1, 0) : default, k is > 90 and < 100, 1));
                game.Events.Clear();
                mix.Mix(piece);
                if (k < 150) continue; // By then the switch has done its work.
                foreach (var v in piece) { Assert.True(float.IsFinite(v)); sum += v * v; n++; }
            }
            return Math.Sqrt(sum / n);
        }
    }
}
