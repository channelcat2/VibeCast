using System.Numerics;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Walking freely through the video store.</summary>
public class StoreWalkTests
{
    private const float Eyes = 1.58f;
    public static TheoryData<int, int> Sizes => new() { { 1, 0 }, { 30, 5 }, { 400, 60 }, { 9000, 1200 } };

    private static float Off(StoreFloor floor, Vector3 p) => floor.Solids.Min(s => Vector2.Distance(new(p.X, p.Z), Vector2.Clamp(new(p.X, p.Z), s.Min, s.Max)));

    [Theory, MemberData(nameof(Sizes))]
    public void Nobody_gets_into_a_shelf_or_a_wall_and_nothing_jumps(int films, int series)
    {
        var plan = StoreTests.Store(films, series);
        var floor = new StoreFloor(plan);
        var chance = new Random(films);
        var starts = plan.Places.Where((_, i) => i % Math.Max(1, plan.Places.Count / 40) == 0).Select(plan.Before).Append(plan.Door).ToList();
        foreach (var start in starts)
        {
            var at = start;
            var near = Off(floor, at);
            for (var leg = 0; leg < 30; leg++)
            {
                var (sin, cos) = MathF.SinCos(chance.NextSingle() * MathF.Tau);
                for (var i = 0; i < 40; i++)
                {
                    var step = chance.Next(5) == 0 ? 0.21f : 0.03f; // Now and then a picture comes late.
                    var to = floor.Slide(at, new Vector3(sin, 0, cos) * step);
                    Assert.True(Vector3.Distance(at, to) <= step + 0.02f, $"A leap of {Vector3.Distance(at, to)} from {at} to {to}.");
                    Assert.True(Off(floor, to) >= Math.Min(StoreFloor.Body, near) - 0.004f, $"{Off(floor, to)} from something at {to}, from {at}.");
                    Assert.InRange(to.X, Math.Min(0.4f, start.X), Math.Max(plan.Wide - 0.4f, start.X));
                    Assert.InRange(to.Z, Math.Min(0.4f, start.Z), Math.Max(plan.Long - 0.4f, start.Z));
                    (at, near) = (to, Math.Min(StoreFloor.Body, Off(floor, to)));
                }
            }
        }
    }

    [Fact]
    public void Along_a_shelf_one_slides()
    {
        var plan = StoreTests.Store(400, 60);
        var floor = new StoreFloor(plan);
        var side = plan.Faces.First(f => !f.Wall && Math.Abs(f.Out.X) > 0.5f && f.Bays >= 3);
        var at = side.At(3) + side.Out * 1.2f;
        for (var i = 0; i < 200; i++) at = floor.Slide(at, (side.Along - side.Out) * 0.01f);
        Assert.InRange(Vector3.Dot(at - side.Start, side.Out), StoreFloor.Body + StoreFloor.View - 0.005f, StoreFloor.Body + StoreFloor.View + 0.005f);
        Assert.InRange(Vector3.Dot(at - side.At(3), side.Along), 1.9f, 2.01f);
    }

    [Theory, MemberData(nameof(Sizes))]
    public void There_is_a_way_from_everywhere_to_every_box(int films, int series)
    {
        var plan = StoreTests.Store(films, series);
        var floor = new StoreFloor(plan);
        var chance = new Random(films + 1);
        var spots = plan.Places.Where((_, i) => i % Math.Max(1, plan.Places.Count / 30) == 0).SelectMany(p => new[] { plan.Before(p), plan.SpotAt(p.Face, plan.AlongOf(p)) }).Append(plan.Door).ToList();
        // And anywhere on the floor.
        while (spots.Count < 110)
        {
            var p = new Vector3(0.5f + chance.NextSingle() * (plan.Wide - 1), 0, 0.5f + chance.NextSingle() * (plan.Long - 1));
            if (Off(floor, p) >= StoreFloor.Body) spots.Add(p);
        }
        foreach (var from in spots)
            foreach (var to in spots.Where(_ => chance.Next(3) == 0))
            {
                var (at, way) = (from, floor.Route(from, to));
                Assert.Equal(to, way[^1]);
                foreach (var next in way)
                {
                    Assert.True(floor.Clear(at, next), $"Through something from {at} to {next}, on the way from {from} to {to}.");
                    for (var t = 0f; t <= 1; t += 0.05f) Assert.True(Off(floor, Vector3.Lerp(at, next, t)) > 0, $"In a shelf from {at} to {next}.");
                    at = next;
                }
            }
    }

    [Fact]
    public void One_reaches_the_box_one_looks_at_and_none_behind_ones_back()
    {
        var plan = StoreTests.Store(400, 60);
        var floor = new StoreFloor(plan);
        foreach (var (i, p) in plan.Places.Index())
        {
            var eye = plan.Faces[p.Face].At(p.Column) + plan.Faces[p.Face].Out * 1.1f + new Vector3(0, Eyes, 0);
            var to = Vector3.Normalize(plan.Middle(p) - eye);
            Assert.Equal(i, floor.Reach(eye, to));
            Assert.NotEqual(p.Face, floor.Reach(eye, to with { X = -to.X, Z = -to.Z }) is >= 0 and var other ? plan.Places[other].Face : -1);
            Assert.Equal(i, floor.Nearest(eye, to));
        }
        // Straight ahead, as with a remote that can't look up or down, there is a box too.
        var shelf = plan.Faces.First(f => Math.Abs(f.Out.X) > 0.5f);
        Assert.True(floor.Reach(shelf.At(3) + shelf.Out * 1.5f + new Vector3(0, Eyes, 0), -shelf.Out) >= 0);
        Assert.Equal(-1, floor.Reach(plan.Door + new Vector3(0, Eyes, 0), -Vector3.UnitZ));
        Assert.InRange(floor.Nearest(plan.Door + new Vector3(0, Eyes, 0), -Vector3.UnitZ), 0, plan.Places.Count - 1);
    }

    [Fact]
    public void Between_two_boxes_the_one_from_before_stays()
    {
        var plan = StoreTests.Store(400, 60);
        var floor = new StoreFloor(plan);
        var (i, p) = plan.Places.Index().First(o => o.Item.Column is > 1 and < 5 && o.Item.Level == 1 && plan.PlaceAt(o.Item.Face, o.Item.Column + 1, 1) is not null && Math.Abs(plan.Faces[o.Item.Face].Out.X) > 0.5f);
        var face = plan.Faces[p.Face];
        var next = plan.PlaceAt(p.Face, p.Column + 1, 1)!.Value;
        var eye = plan.Middle(p) + face.Along * (StorePlan.Pitch / 2) + face.Out * 1.2f;
        Assert.Equal(i, floor.Reach(eye, -face.Out, i));
        Assert.Equal(next, floor.Reach(eye, -face.Out, next));
    }

    [Fact]
    public void Sticks_keys_and_a_remote_all_walk()
    {
        var (left, right, hurry) = (Vector2.Zero, Vector2.Zero, 0f);
        var woken = 0;
        var legs = new StoreLegs { Sticks = () => (left, right, hurry) };
        legs.Woken += () => woken++;
        Assert.True(legs.Idle(0));
        Assert.False(legs.Take(0).Any);

        left = new(0.1f, 0.1f); // It never rests exactly in the middle.
        Assert.True(legs.Idle(0));
        left = new(0, -1);
        Assert.False(legs.Idle(0));
        Assert.Equal((new Vector2(0, 1), StoreBy.Stick), (legs.Take(0).Go, legs.Take(0).By));
        left = new(0.5f, 0);
        Assert.InRange(legs.Take(0).Go.X, 0.15f, 0.5f);
        (left, right) = (default, new(1, -1));
        // Looking around belongs to choosing boxes too.
        Assert.Equal((new Vector2(1, 1), false, true), (legs.Take(0).Look, legs.Take(0).Walks, legs.Take(0).Any));
        right = default;

        Assert.True(legs.Hold(StoreLeg.Ahead, true));
        Assert.False(legs.Hold(StoreLeg.Ahead, true)); // Windows repeats keys that are held.
        legs.Hold(StoreLeg.Right, true);
        Assert.Equal((StoreBy.Keys, true), (legs.Take(0).By, Math.Abs(legs.Take(0).Go.Length() - 1) < 0.001f));
        legs.Hold(StoreLeg.Quick, true);
        Assert.Equal(1, legs.Take(0).Hurry);
        legs.Hold(StoreLeg.Ahead, false);
        legs.Hold(StoreLeg.Right, false);
        Assert.True(legs.Idle(0)); // Shift alone goes nowhere.
        legs.Rest();

        legs.Turn(0.1f, 0.2f);
        Assert.Equal((new Vector2(0.1f, 0.2f), StoreBy.Mouse), (legs.Take(0) is var s ? s.Drag : default, s.By));
        Assert.True(legs.Idle(0)); // Each movement counts once.
        Assert.True(woken >= 4);
    }

    [Fact]
    public void A_press_is_a_small_step_and_a_held_button_walks_on()
    {
        var legs = new StoreLegs();
        legs.Push(StoreLeg.Ahead, 1000);
        Assert.InRange(legs.Take(1010).Go.Y, 0.3f, 0.8f);
        Assert.False(legs.Take(1000 + StoreLegs.First).Walks);
        // Held: the second one comes after some 500 ms, and then one every 100.
        legs.Push(StoreLeg.Ahead, 1500);
        for (var now = 1600; now < 3000; now += 100)
        {
            legs.Push(StoreLeg.Ahead, now);
            Assert.Equal((1f, StoreBy.Remote), (legs.Take(now + 99).Go.Y, legs.Take(now + 99).By));
        }
        Assert.False(legs.Take(3400).Walks);
        legs.Push(StoreLeg.Ahead, 5000);
        legs.Push(StoreLeg.TurnRight, 5100);
        Assert.Equal(0, legs.Take(5110).Go.Y);
        Assert.True(legs.Take(5110).Look.X > 0);
    }

    [Fact]
    public void The_others_hear_where_somebody_walks()
    {
        var pose = new StorePose(new(12.34f, 0, 5.6f), -3.1f, 0.25f);
        Assert.Equal(pose, StorePose.Read(pose.Say()));
        Assert.All(new[] { null, "", "shelf", "held", "walk", "walk 1 2 3", "walk 1 2 3 4 5", "walk 1 2 x 4", "walk NaN 2 3 4", "walk 1 Infinity 3 4", "walk 1 1e30 3 4" }, s => Assert.Null(StorePose.Read(s)));
    }
}
