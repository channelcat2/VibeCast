using System.Numerics;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Tests;

/// <summary>How the posters of Discover move when one after the other is selected, measured in pixels of a 4K picture.</summary>
public class SpaceTests(ITestOutputHelper told)
{
    private sealed class None : IPictures { public PictureSlots Of(int title) => default; }
    private const float Wide = 3840, High = 2160, Beat = 1 / 120f;
    private const int Rows = 3, Columns = 9;

    private static Vector3 Place(int i) => new((i / Rows - (Columns - 1) / 2f) * 0.75f, 0.35f + (1 - i % Rows) * 1.12f, 0);
    private static Sight See(int i) => new(new(Place(i).X, 0.1f, 6.4f), new(Place(i).X, 0, 0), 0.022f, -100, 40);

    private static Space Wall()
    {
        var s = new Space(Rows * Columns);
        s.Jump(See(10));
        s.Arrange(Enumerable.Range(0, Rows * Columns).ToDictionary(i => i, i => new Pose(Place(i))), 0.5f);
        s.Select(10);
        for (var k = 0; k < 600; k++) s.Step(Beat, Wide / High, High, new None());
        return s;
    }

    /// <summary>The largest change of speed from one picture to the next, of any poster, after <paramref name="act"/> at each of these pictures.</summary>
    private static (float Jolt, int Title, int Picture) Worst(Space s, int pictures, Action<int> act)
    {
        var none = new None();
        var last = new Dictionary<int, Vector2>();
        var speed = new Dictionary<int, Vector2>();
        (float Jolt, int Title, int Picture) worst = default;
        for (var k = 0; k < pictures; k++)
        {
            act(k);
            s.Step(Beat, Wide / High, High, none);
            for (var i = 0; i < Rows * Columns; i++)
            {
                if (s.Shown(i) is not { } c || Space.On(s.See, new(c.X, c.Y, c.Z)) is not { } at) { last.Remove(i); speed.Remove(i); continue; }
                var now = at * new Vector2(Wide, High);
                if (last.TryGetValue(i, out var before))
                {
                    var v = now - before;
                    if (speed.TryGetValue(i, out var was) && (v - was).Length() is var jolt && jolt > worst.Jolt) worst = (jolt, i, k);
                    speed[i] = v;
                }
                last[i] = now;
            }
        }
        return worst;
    }

    [Fact]
    public void GoingFromOneToTheNextMovesNothingWithAJolt()
    {
        var s = Wall();
        var once = Worst(s, 160, k => { if (k == 20) { s.Select(13); s.Look(See(13), 0.3f); } });
        told.WriteLine($"one step: {once}");
        // Held down: a step every twelfth of a second, there and back.
        var at = 13;
        var by = 3;
        var held = Worst(s, 400, k => { if (k % 10 == 5) { if (at + by is < 3 or > 23) by = -by; at += by; s.Select(at); s.Look(See(at), 0.3f); } });
        told.WriteLine($"held: {held}");
        Assert.True(once.Jolt < 3 && held.Jolt < 6, $"{once} {held}");
    }

    /// <summary>A ring that turns by one poster, as in New and popular, also while an arrow is held down.</summary>
    [Fact]
    public void ARingTurnsSmoothly()
    {
        var s = new Space(Rows * Columns);
        var at = 13;
        Sight see = new(new(0, 0.25f, 6.1f), new(0, -0.18f, 0));
        void Turn(bool glide) => s.Arrange(Enumerable.Range(0, Rows * Columns).ToDictionary(i => i, i => new Pose(new(MathF.Sin((i - at) * 0.143f) * 7.5f, 0, (1 - MathF.Cos((i - at) * 0.143f)) * 4.65f), 1.42f, (at - i) * 0.114f)), 0.5f, null, glide);
        s.Jump(see);
        Turn(false);
        s.Select(at);
        for (var k = 0; k < 600; k++) s.Step(Beat, Wide / High, High, new None());
        var by = 1;
        var held = Worst(s, 400, k => { if (k % 10 == 5) { if (at + by is < 8 or > 18) by = -by; at += by; Turn(true); s.Select(at); } });
        told.WriteLine($"ring held: {held}");
        for (var k = 0; k < 300; k++) s.Step(Beat, Wide / High, High, new None());
        Assert.Equal(0, s.Of(at).At.X, 3);
        Assert.True(held.Jolt < 9, $"{held}");
    }
}
