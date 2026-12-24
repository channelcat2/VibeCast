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
        Assert.Equal(0, Reaction.All.Count % 12); // Whole pages.
        Assert.DoesNotContain(Reaction.Gun, Reaction.All);
        Assert.True(Reaction.Is(Reaction.Gun) && Reaction.Is(Reaction.All[^1]));
        Assert.False(Reaction.Is("x") || Reaction.Is(""));
    }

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

    private static double Go(AimPoint p, int steps, Vector2 held = default, Vector2 stick = default, long from = 0)
    {
        for (var i = 0; i < steps; i++) p.Step(1 / 60.0, from + i * 1000 / 60, held, stick);
        return p.X;
    }

    [Fact]
    public void The_crosshair_goes_a_little_with_a_press_and_faster_the_longer_it_is_held()
    {
        var p = new AimPoint(1920, 1080);
        Assert.Equal((960, 540), (p.X, p.Y));
        p.Press(1, 0, 1000);
        var tap = Go(p, 40, from: 1000) - 960;
        Assert.InRange(tap, 15, 80);
        Assert.Equal(p.X, Go(p, 40, from: 5000), 0); // And stands still again.

        var held = new AimPoint(1920, 1080);
        var first = Go(held, 20, new(1, 0)) - 960;
        var x = held.X;
        Go(held, 20, new(1, 0));
        Assert.True(held.X - x > first * 1.5);
        Go(held, 200, new(1, 1));
        Assert.Equal((1920, 1080), (held.X, held.Y)); // The edge ends it.
        held.Put(-50, 20);
        Assert.Equal((0, 20), (held.X, held.Y));
    }

    [Fact]
    public void A_stick_moves_it_finely_near_its_middle_and_not_when_it_only_rests()
    {
        double Far(float tilt) => Go(new(1920, 1080), 30, stick: new(tilt, 0)) - 960;
        Assert.Equal(0, Far(0.12f));
        Assert.InRange(Far(0.5f), 20, Far(1) / 3);
    }
}
