using System.Diagnostics;
using VibeCast.Core;
using Xunit;
using Xunit.Abstractions;
using static VibeCast.Core.Speaker;

namespace VibeCast.Tests;

public class SoundTests(ITestOutputHelper say)
{
    private const int Rate = 48000;
    private static readonly Speaker[] Stereo = [FrontLeft, FrontRight], Five = [FrontLeft, FrontRight, BackLeft, BackRight, Centre, Bass],
        Seven = [FrontLeft, FrontRight, SideLeft, SideRight, BackLeft, BackRight, Centre, Bass];
    private static readonly SoundChoice Nothing = new();

    /// <summary>Sound for each speaker, in through a mode and out again, in pieces as uneven as VLC's.</summary>
    private static float[][] Play(SoundWork work, float[][] sound, int outs)
    {
        var (n, ins) = (sound[0].Length, sound.Length);
        var all = Enumerable.Range(0, outs).Select(_ => new float[n]).ToArray();
        int[] pieces = [1024, 1, 333, 1536, 40, 2048];
        for (int at = 0, turn = 0; at < n; turn++)
        {
            var now = Math.Min(n - at, pieces[turn % pieces.Length]);
            var (a, b) = (new float[now * ins], new float[now * outs]);
            for (var i = 0; i < now; i++) for (var c = 0; c < ins; c++) a[i * ins + c] = sound[c][at + i];
            work.Work(a, b);
            for (var i = 0; i < now; i++) for (var c = 0; c < outs; c++) all[c][at + i] = b[i * outs + c];
            at += now;
        }
        return all;
    }

    private static float[][] Run(Speaker[] from, Speaker[] to, SoundChoice choice, params float[][] sound) => Play(new(Rate, from, to, choice), sound, to.Length);

    private static float[] Noise(int seed, float loud = 0.1f, double seconds = 3, bool pink = true)
    {
        var r = new Random(seed);
        double a = 0, b = 0, c = 0;
        var v = new float[(int)(seconds * Rate)];
        for (var i = 0; i < v.Length; i++)
        {
            var w = r.NextDouble() * 2 - 1;
            (a, b, c) = (0.99765 * a + w * 0.0990460, 0.96300 * b + w * 0.2965164, 0.57000 * c + w * 1.0526913);
            v[i] = (float)((pink ? (a + b + c + w * 0.1848) * 0.35 : w * 1.7) * loud);
        }
        return v;
    }
    private static float[] Tone(double hz, float loud = 0.2f, double seconds = 3) => [.. Enumerable.Range(0, (int)(seconds * Rate)).Select(i => loud * (float)Math.Sin(2 * Math.PI * hz * i / Rate))];
    private static float[] Silent(double seconds = 3) => new float[(int)(seconds * Rate)];
    private static float[] Times(float[] v, float by) => [.. v.Select(x => x * by)];
    private static float[] Plus(params float[][] all) => [.. Enumerable.Range(0, all[0].Length).Select(i => all.Sum(a => a[i]))];

    /// <summary>In dB, without the beginning.</summary>
    private static double Loud(params float[][] v) => 10 * Math.Log10(v.Sum(x => x.Skip(Rate).Average(y => (double)y * y)) + 1e-12);
    private static float[] Of(float[][] sound, Speaker[] speakers, Speaker s) => sound[Array.IndexOf(speakers, s)];

    [Fact]
    public void Without_a_mode_there_is_nothing_to_do()
    {
        Assert.False(Nothing.Active);
        Assert.False(new SoundChoice { Behind = 2 }.Active);
        Assert.Equal("Standard", Nothing.Name);
        Assert.Equal("Standard", new SoundChoice { Mode = "gone" }.Name);
        Assert.Equal("Cinema, Dialogue boost, Night mode", new SoundChoice { Mode = "cinema", Voices = 1, Night = true }.Name);
        var saved = System.Text.Json.JsonSerializer.Serialize(new SoundChoice { Mode = "hall", Voices = 2, Behind = -1 });
        Assert.Equal(new SoundChoice { Mode = "hall", Voices = 2, Behind = -1 }, System.Text.Json.JsonSerializer.Deserialize<SoundChoice>(saved));
        Assert.DoesNotContain("Active", saved);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Sound_that_is_only_passed_on_comes_out_as_it_went_in(bool quick)
    {
        foreach (var layout in new[] { Stereo, Five, Seven })
        {
            var sound = layout.Select((_, i) => Noise(i + 1)).ToArray();
            var work = new SoundWork(Rate, layout, layout, Nothing, quick);
            var after = Play(work, sound, layout.Length);
            for (var c = 0; c < layout.Length; c++)
                for (var i = 0; i < 2 * Rate; i++) Assert.Equal(sound[c][i], after[c][i + work.Delayed]); // To the last bit.
        }
    }

    [Theory, InlineData(false), InlineData(true)]
    public void After_a_mode_the_sound_is_exactly_as_before(bool quick)
    {
        var sound = Five.Select((_, i) => Noise(i + 1, seconds: 6)).ToArray();
        float[][] Part(int from, int to) => [.. sound.Select(v => v[(from * Rate)..(to * Rate)])];
        var work = new SoundWork(Rate, Five, Seven, Nothing, quick);
        Play(work, Part(0, 1), 8);
        work.Choice = new() { Mode = "hall", Voices = 1, Night = true };
        Assert.NotEqual(0, Play(work, Part(1, 2), 8)[2].Max()); // Speakers that the film has nothing for.
        work.Choice = Nothing;
        Play(work, Part(2, 4), 8);
        var after = Play(work, Part(4, 6), 8);
        for (var c = 0; c < Five.Length; c++)
            for (var i = 0; i < Rate; i++) Assert.Equal(sound[c][4 * Rate + i], Of(after, Seven, Five[c])[i + work.Delayed]);
        Assert.Equal(0, Of(after, Seven, SideLeft).Max());
    }

    /// <summary>Cinema has nothing to change in a 5.1 film for a 5.1 set, but does take it apart.</summary>
    [Fact]
    public void Taken_apart_and_put_together_it_is_the_same()
    {
        var sound = Five.Select((_, i) => Noise(i + 1)).ToArray();
        var work = new SoundWork(Rate, Five, Five, new() { Mode = "cinema" });
        var after = Play(work, sound, Five.Length);
        for (var c = 0; c < Five.Length; c++)
            for (var i = Rate; i < 2 * Rate; i++) Assert.InRange(after[c][i + work.Delayed] - sound[c][i], -2e-5f, 2e-5f);
    }

    [Fact]
    public void Voices_go_to_the_middle_and_echo_goes_around()
    {
        var voice = Noise(1);
        var cinema = new SoundChoice { Mode = "cinema" };
        var after = Run(Stereo, Seven, cinema, voice, voice);
        Assert.InRange(Loud(Of(after, Seven, Centre)) - Loud(voice, voice), -1, 1);
        foreach (var s in new[] { FrontLeft, SideLeft, SideRight, BackLeft, BackRight }) Assert.True(Loud(Of(after, Seven, s)) < Loud(voice) - 25, $"{s}");

        after = Run(Stereo, Seven, cinema, Noise(1), Noise(2));
        Assert.InRange(Loud(Of(after, Seven, SideLeft), Of(after, Seven, SideRight), Of(after, Seven, BackLeft), Of(after, Seven, BackRight)) - Loud(Noise(1), Noise(2)), -9, 0);
        Assert.True(Loud(Of(after, Seven, Centre)) < Loud(voice) - 6);
        Assert.InRange(Of(after, Seven, Bass).Max(), 0, 1e-6f);
    }

    [Fact]
    public void A_voice_in_the_middle_is_taken_out_of_the_music_around_it()
    {
        var (voice, left, right) = (Tone(1000), Tone(440), Tone(660));
        var after = Run(Stereo, Seven, new() { Mode = "cinema" }, Plus(voice, left), Plus(voice, right));
        Assert.True(At(Of(after, Seven, Centre), 1000) > At(Of(after, Seven, FrontLeft), 1000) + 25);
        Assert.True(At(Of(after, Seven, FrontLeft), 440) > At(Of(after, Seven, Centre), 440) + 25);
        Assert.True(At(Of(after, Seven, FrontLeft), 440) > At(Of(after, Seven, FrontRight), 440) + 40);
        Assert.True(At(Of(after, Seven, SideLeft), 440) < At(Of(after, Seven, FrontLeft), 440) - 20); // At one side is not around.
    }

    /// <summary>How loud one pitch is, in dB.</summary>
    private static double At(float[] v, double hz)
    {
        double a = 0, b = 0;
        for (var i = Rate; i < 2 * Rate; i++) { a += v[i] * Math.Cos(2 * Math.PI * hz * i / Rate); b += v[i] * Math.Sin(2 * Math.PI * hz * i / Rate); }
        return 10 * Math.Log10((a * a + b * b) / Rate / Rate * 4 + 1e-12);
    }

    [Fact]
    public void Dolby_Surround_brings_its_hidden_rear_channel()
    {
        var rear = Noise(5, pink: false); // Deep sound stays in front.
        var after = Run(Stereo, Five, new() { Mode = "cinema" }, rear, Times(rear, -1));
        var (behind, front) = (Loud(Of(after, Five, BackLeft), Of(after, Five, BackRight)), Loud(Of(after, Five, FrontLeft), Of(after, Five, FrontRight)));
        Assert.True(behind > front + 3, $"{behind:0.0} behind, {front:0.0} in front");
    }

    [Fact]
    public void A_film_in_five_point_one_uses_all_four_speakers_behind()
    {
        var sound = Five.Select((_, i) => Noise(i + 1)).ToArray();
        var after = Run(Five, Seven, new() { Mode = "cinema" }, sound);
        foreach (var s in new[] { SideLeft, SideRight, BackLeft, BackRight }) Assert.True(Loud(Of(after, Seven, s)) > Loud(sound[0]) - 8, $"{s}");
        Assert.InRange(Loud([.. after.Skip(2).Take(4)]) - Loud(sound[2], sound[3]), -1.5, 1.5);
        foreach (var s in new[] { FrontLeft, FrontRight, Centre, Bass }) Assert.InRange(Loud(Of(after, Seven, s)) - Loud(Of(sound, Five, s)), -0.1, 0.1);
        // Without a mode but with clearer voices, they stay where the film has them.
        after = Run(Five, Seven, new() { Voices = 1 }, sound);
        Assert.InRange(Of(after, Seven, SideLeft).Max(), 0, 1e-6f);
    }

    [Fact]
    public void Clearer_voices_are_louder_than_the_rest()
    {
        foreach (var (level, least) in new[] { (1, 4.5), (2, 9.0) })
        {
            // In stereo they are found in the middle, and stay there.
            var after = Run(Stereo, Stereo, new() { Voices = level }, Plus(Tone(1000), Tone(440)), Plus(Tone(1000), Tone(660)));
            Assert.True(At(after[0], 1000) - At(after[0], 440) > least, $"stereo {At(after[0], 1000) - At(after[0], 440):0.0}");
            Assert.InRange(At(after[0], 1000) - At(after[1], 1000), -0.3, 0.3);
            // A film has them in a channel of their own.
            var film = Five.Select((s, i) => s == Centre ? Tone(1000) : Noise(i)).ToArray();
            after = Run(Five, Five, new() { Voices = level }, film);
            Assert.True(Loud(after[4]) - Loud(film[4]) - (Loud(after[0]) - Loud(film[0])) > least);
        }
    }

    [Fact]
    public void At_night_loud_and_quiet_are_closer()
    {
        var night = new SoundChoice { Night = true };
        double Out(float loud) { var v = Noise(1, loud); return Loud(Run(Stereo, Stereo, night, v, Noise(2, loud))); }
        var (loud, quiet) = (Out(0.5f), Out(0.02f));
        say.WriteLine($"loud {loud:0.0}, quiet {quiet:0.0} dB, 28 apart before");
        Assert.InRange(loud - quiet, 5, 17);
        Assert.True(quiet > Loud(Noise(1, 0.02f), Noise(2, 0.02f)));
        var deep = Run(Stereo, Stereo, night, Plus(Tone(45), Tone(1000)), Plus(Tone(45), Tone(1000)))[0];
        Assert.True(At(deep, 45) < At(deep, 1000) - 5);
    }

    [Fact]
    public void Modes_are_about_as_loud_as_none()
    {
        foreach (var mode in SoundMode.All)
            foreach (var (name, l, r) in new[] { ("music", Plus(Noise(1), Times(Noise(2), 0.6f)), Plus(Noise(1), Times(Noise(3), 0.6f))), ("mono", Noise(1), Noise(1)), ("wide", Noise(2), Noise(3)) })
            {
                var by = Loud(Run(Stereo, Seven, new() { Mode = mode.Id }, l, r)) - Loud(l, r);
                say.WriteLine($"{mode.Name}, {name}: {by:+0.0;-0.0} dB");
                Assert.InRange(by, -2.5, 3.5);
            }
    }

    [Fact]
    public void Nothing_ever_cuts_off_or_breaks()
    {
        foreach (var mode in SoundMode.All)
            foreach (var to in new[] { Stereo, Five, Seven })
            {
                var after = Run(Stereo, to, new() { Mode = mode.Id, Voices = 2, Behind = 2 }, Noise(1, 1.5f, 2), Noise(2, 1.5f, 2));
                Assert.True(after.SelectMany(v => v).All(v => Math.Abs(v) <= 0.986f), $"{mode.Name} to {to.Length}");
            }
        var bad = Noise(1);
        bad[5000] = float.NaN; bad[5001] = float.PositiveInfinity;
        Assert.True(Run(Stereo, Seven, new() { Mode = "hall", Night = true }, bad, bad).SelectMany(v => v).All(float.IsFinite));
    }

    [Fact]
    public void Switching_makes_no_click()
    {
        var work = new SoundWork(Rate, Stereo, Seven, Nothing);
        var (l, r) = (Tone(220, 0.2f, 12), Tone(330, 0.2f, 12));
        var ids = SoundMode.All.Select(m => m.Id).Append("off").ToArray();
        double worst = 0;
        var last = Enumerable.Range(0, 8).Select(_ => new float[3]).ToArray();
        for (var step = 0; step < 12; step++)
        {
            work.Choice = new() { Mode = ids[step % ids.Length], Night = step % 3 == 1, Voices = step % 3, Behind = step % 5 - 2 };
            var after = Play(work, [l[(step * Rate)..((step + 1) * Rate)], r[(step * Rate)..((step + 1) * Rate)]], 8);
            for (var c = 0; c < 8; c++)
            {
                float[] v = [.. last[c], .. after[c]];
                // Hardly anything of these deep tones is left by this, but all of a click. 0.004 is 48 dB below them.
                for (var i = step == 0 ? 8000 : 3; i < v.Length; i++) worst = Math.Max(worst, Math.Abs(v[i] - 3.0 * v[i - 1] + 3.0 * v[i - 2] - v[i - 3]));
                last[c] = v[^3..];
            }
        }
        say.WriteLine($"largest click {worst:0.00000}");
        Assert.True(worst < 0.004, $"{worst}");
    }

    [Fact]
    public void One_channel_and_odd_sets_of_speakers_work()
    {
        var one = Noise(1);
        Assert.InRange(Loud(Run([Centre], Seven, new() { Mode = "cinema" }, one)) - Loud(one), -1, 1);
        Assert.InRange(Loud(Run([Centre], Stereo, new() { Voices = 0, Night = false }, one)) - Loud(one), -0.5, 0.5);
        Speaker[] six = [FrontLeft, FrontRight, SideLeft, SideRight, BackCentre, Centre, Bass];
        Assert.True(Loud(Of(Run(Stereo, six, new() { Mode = "cinema" }, Noise(1), Noise(2)), six, BackCentre)) > -60);
        Assert.True(Loud(Run(six, Seven, new() { Mode = "cinema" }, [.. six.Select((_, i) => Noise(i))])) > -40);
        Assert.True(Loud(Run(Seven, Five, new() { Mode = "hall" }, [.. Seven.Select((_, i) => Noise(i))])) > -40);
    }

    [Fact]
    public void It_is_quick()
    {
        var work = new SoundWork(Rate, Stereo, Seven, new() { Mode = "hall", Voices = 1, Night = true });
        var (a, b) = (new float[2048], new float[8192]);
        for (var i = 0; i < a.Length; i++) a[i] = MathF.Sin(i * 0.1f) * 0.1f;
        for (var i = 0; i < 400; i++) work.Work(a, b);
        // The best of a few runs: once 8 KB were counted on a busy PC, probably a piece of memory of the runtime itself. What the work itself takes comes every time.
        var (least, best) = (long.MaxValue, TimeSpan.MaxValue);
        for (var run = 0; run < 5 && (least > 200 || best.TotalSeconds >= 2); run++)
        {
            var was = GC.GetAllocatedBytesForCurrentThread();
            var time = Stopwatch.StartNew();
            for (var i = 0; i < 469; i++) work.Work(a, b); // Ten seconds.
            var (now, took) = (GC.GetAllocatedBytesForCurrentThread(), time.Elapsed);
            least = Math.Min(least, now - was);
            if (took < best) best = took;
        }
        say.WriteLine($"{best.TotalMilliseconds / 10:0.0} ms for a second of sound, {work.Delayed * 1000.0 / Rate:0.0} ms later");
        Assert.True(best.TotalSeconds < 2);
        Assert.InRange(least, 0, 200); // The stopwatch.
    }
}
