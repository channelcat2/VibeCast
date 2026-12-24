using System.Numerics;
using System.Text;
using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public sealed class ReactionTests
{
    [Fact]
    public void Each_emoji_is_one_sign_that_older_versions_know_in_the_same_order()
    {
        Assert.Equal(["\u2764", "\U0001F602", "\U0001F44D", "\U0001F62E", "\U0001F525", "\U0001F44F", "\U0001F622", "\U0001F389"], Reaction.All.Take(8));
        Assert.Equal(Reaction.First, Reaction.All.Take(Reaction.First.Count));
        Assert.All(Reaction.All, e => Assert.Single(e.EnumerateRunes()));
        Assert.Equal(Reaction.All.Count, Reaction.All.Distinct().Count());
        Assert.DoesNotContain(Reaction.Gun, Reaction.All);
        Assert.True(Reaction.Is(Reaction.Gun) && Reaction.Is(Reaction.All[^1]));
        Assert.False(Reaction.Is("x") || Reaction.Is(""));
    }

    [Fact]
    public void Each_emoji_is_in_one_group_of_the_menu_and_has_a_name()
    {
        var all = EmojiGroup.All.SelectMany(g => g.Emojis).ToList();
        Assert.Equal(Reaction.All.Order(), all.Order());
        Assert.All(EmojiGroup.All, g => Assert.True(g.Emojis.Count <= EmojiGroup.Most));
        Assert.All(all.Append(Reaction.Gun), e => Assert.Matches("^[A-Z0-9]", EmojiGroup.NameOf(e)));
        Assert.Equal(all.Count, all.Select(EmojiGroup.NameOf).Distinct().Count());
    }

    [Fact]
    public void Each_emoji_has_its_picture_in_the_app_and_on_the_phone_page()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "CHANGES.md"))) root = root.Parent!;
        var names = Reaction.All.Concat([Reaction.Gun, "\U0001F3AF"]).Select(e => e.EnumerateRunes().First().Value.ToString("x")).Append("laser").ToList();
        foreach (var (folder, kind) in new[] { ("VibeCast.Sdk/emoji", "png"), ("VibeCast.Server/phone/emoji", "webp") })
        {
            bool There(string name) => File.Exists(Path.Combine(root.FullName, "src", folder, $"{name}.{kind}"));
            Assert.All(names, n => Assert.True(There(n), n));
            Assert.All(Pokes.All, k => Assert.True(There(k.Id) || There(k.Emoji.EnumerateRunes().First().Value.ToString("x")), k.Id));
            Assert.True(File.Exists(Path.Combine(root.FullName, "src", folder, "LICENSE.txt")));
        }
    }

    [Theory]
    [InlineData("""{"from":"a","what":"x","to":"b"}""", "b")]
    [InlineData("""{"from":"a","what":"x"}""", null)]
    [InlineData("""{"to":7}""", null)]
    [InlineData("""[1]""", null)]
    [InlineData("""null""", null)]
    public void A_reaction_can_be_for_one_person(string json, string? to) => Assert.Equal(to, Reaction.For(JsonDocument.Parse(json).RootElement));

    [Theory]
    [InlineData("""{"from":"a","x":0.25,"y":0.75}""", true)]
    [InlineData("""{"from":"a","x":-0.2,"y":1.1}""", true)] // Beside the picture on a wide screen.
    [InlineData("""{"x":0.5,"y":0.5}""", true)]
    [InlineData("""{"from":"a","x":9,"y":0.5}""", false)]
    [InlineData("""{"from":"a","x":"left","y":0.5}""", false)]
    [InlineData("""[1,2]""", false)]
    [InlineData("""null""", false)]
    public void A_shot_is_somewhere_on_the_screen(string json, bool good)
    {
        var shot = Shot.Read(JsonDocument.Parse(json).RootElement);
        Assert.Equal(good, shot is not null);
        if (good) Assert.NotNull(shot!.From);
    }

    [Theory]
    [InlineData("""{"from":"a","x":0.25,"y":0.75,"on":true}""", true)]
    [InlineData("""{"x":1.4,"y":-0.4,"on":false}""", true)]
    [InlineData("""{"from":"a","x":1.6,"y":0.5,"on":true}""", false)]
    [InlineData("""{"from":"a","x":0.5,"y":0.5,"on":"yes"}""", false)]
    [InlineData("""null""", false)]
    public void A_laser_shines_somewhere_on_the_screen(string json, bool good)
    {
        var laser = Laser.Read(JsonDocument.Parse(json).RootElement);
        Assert.Equal(good, laser is not null);
        if (good) Assert.NotNull(laser!.From);
    }

    private static double Go(AimPoint p, int steps, Vector2 held = default, Vector2 stick = default, long from = 0)
    {
        for (var i = 0; i < steps; i++) p.Step(1 / 60.0, from + i * 1000 / 60, held, stick);
        return p.X;
    }

    [Fact]
    public void The_crosshair_glides_from_the_first_moment_and_faster_the_longer_it_is_held()
    {
        var p = new AimPoint(1920, 1080);
        Assert.Equal((960, 540), (p.X, p.Y));
        p.Press(1, 0, 1000);
        var tap = Go(p, 40, from: 1000) - 960;
        Assert.InRange(tap, 40, 130);
        Assert.Equal(p.X, Go(p, 40, from: 5000), 0); // And stands still again.

        var held = new AimPoint(1920, 1080);
        var first = Go(held, 12, new(1, 0)) - 960;
        Assert.InRange(first, 80, 250);
        var x = held.X;
        Go(held, 12, new(1, 0));
        Assert.True(held.X - x > first * 1.2);
        Go(held, 200, new(1, 1));
        Assert.Equal((1920, 1080), (held.X, held.Y)); // The edge ends it.
        held.Put(-50, 20);
        Assert.Equal((0, 20), (held.X, held.Y));
    }

    [Fact]
    public void A_remote_that_only_repeats_its_presses_glides_without_a_stop()
    {
        var p = new AimPoint(12000, 1080);
        var (before, slowest) = (p.X, double.MaxValue);
        for (var i = 0; i < 120; i++)
        {
            var now = 1000 + i * 1000 / 60;
            // Pressed, then after 400 ms again and again.
            if (i == 0 || i >= 24 && i % 6 == 0) p.Press(1, 0, now);
            p.Step(1 / 60.0, now, default, default);
            if (i > 6) slowest = Math.Min(slowest, p.X - before);
            before = p.X;
        }
        Assert.True(slowest > 0.5, $"{slowest} in one step");
        Assert.True(p.X > 7500, $"{p.X}");
        var there = Go(p, 60, from: 3200);
        Assert.Equal(there, Go(p, 30, from: 4300), 0); // It ends soon after the last one.
    }

    [Fact]
    public void The_toy_gun_can_be_heard()
    {
        foreach (var (name, make) in ToySounds.Shots.Concat(ToySounds.Hits))
        {
            var s = make();
            Assert.True(s.All(v => float.IsFinite(v) && Math.Abs(v) <= 1), name);
            Assert.InRange(s.Length / (double)ToySounds.Rate, 0.3, 1.6);
            Assert.True(s.Max(Math.Abs) > 0.8 && Math.Sqrt(s.Average(v => v * v)) > 0.05, name);
            Assert.True(Math.Abs(s[0]) < 0.05 && Math.Abs(s[^1]) < 0.05, name + " clicks");
        }
    }

    [Fact]
    public void What_characters_act_out_can_be_sent_and_every_cue_is_known()
    {
        Assert.All(EmojiAct.All, a => Assert.Contains(a.Key, Reaction.All));
        foreach (var act in EmojiAct.All.Values)
        {
            Assert.InRange(act.Seconds, 2, 6);
            Assert.All(act.Cues, c => Assert.InRange(c.At, 0, act.Seconds));
            Assert.Equal(act.Cues.OrderBy(c => c.At), act.Cues);
            Assert.Contains(act.Cues, c => ToySounds.Acts.ContainsKey(c.What));
        }
        var cues = EmojiAct.All.Values.SelectMany(a => a.Cues).Select(c => c.What).Concat(Pokes.All.Select(k => k.Sound)).ToHashSet();
        Assert.All(Pokes.All, k => Assert.Contains(k.Sound, ToySounds.Acts.Keys));
        Assert.All(ToySounds.Acts.Keys, s => Assert.Contains(s, cues));
    }

    [Fact]
    public void Their_things_can_be_heard()
    {
        foreach (var (name, (loud, make)) in ToySounds.Acts)
        {
            var s = make();
            Assert.InRange(loud, 0.1f, 1);
            Assert.True(s.All(v => float.IsFinite(v) && Math.Abs(v) <= 1), name);
            Assert.InRange(s.Length / (double)ToySounds.Rate, 0.05, 3.2);
            Assert.True(s.Max(Math.Abs) > 0.8 && Math.Sqrt(s.Average(v => v * v)) > 0.02, name);
            Assert.True(Math.Abs(s[0]) < 0.05 && Math.Abs(s[^1]) < 0.05, name + " clicks");
        }
    }

    [Fact]
    public void The_emojis_sent_last_are_remembered()
    {
        Assert.Empty(Reaction.Last([]));
        var recent = Reaction.Remember(Reaction.Remember(Reaction.Remember([], EmojiAct.Beer), EmojiAct.Cash), EmojiAct.Beer);
        Assert.Equal([EmojiAct.Beer, EmojiAct.Cash], recent);
        Assert.Equal(recent, Reaction.Remember(recent, Reaction.Gun)); // It has a button of its own.
        Assert.Equal([EmojiAct.Beer, EmojiAct.Cash], Reaction.Last([.. recent, "x", EmojiAct.Beer]));
        // Something else than an emoji can be among them where it is known, and is left out elsewhere.
        static bool Known(string e) => e.StartsWith("do/");
        var mixed = Reaction.Remember(Reaction.Remember(recent, "do/hug/ann", Known), EmojiAct.Pie, Known);
        Assert.Equal([EmojiAct.Pie, "do/hug/ann", .. recent], mixed);
        Assert.Equal(mixed, Reaction.Last(mixed, Known));
        Assert.DoesNotContain("do/hug/ann", Reaction.Last(mixed));
        foreach (var e in Reaction.All) recent = Reaction.Remember(recent, e);
        Assert.Equal(Reaction.All.Reverse().Take(Reaction.Recent), recent);
    }

    [Fact]
    public void A_stick_moves_it_finely_near_its_middle_and_not_when_it_only_rests()
    {
        double Far(float tilt) => Go(new(1920, 1080), 30, stick: new(tilt, 0)) - 960;
        Assert.Equal(0, Far(0.11f));
        Assert.InRange(Far(0.5f), 40, Far(1) / 2);
    }
}
