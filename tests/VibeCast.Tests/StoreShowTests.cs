using System.Numerics;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What a film came on, walking with the arrows, and the way from the shelf to the film.</summary>
public class StoreShowTests
{
    [Theory]
    [InlineData(1977, false, StoreMedium.Vhs), InlineData(1996, false, StoreMedium.Vhs), InlineData(1994, true, StoreMedium.Clamshell), InlineData(1997, false, StoreMedium.Dvd), InlineData(2006, true, StoreMedium.Dvd)]
    [InlineData(2007, false, StoreMedium.BluRay), InlineData(2015, false, StoreMedium.BluRay), InlineData(2016, false, StoreMedium.UltraHd), InlineData(2026, true, StoreMedium.UltraHd), InlineData(0, false, StoreMedium.Dvd)]
    public void A_film_comes_on_what_was_sold_in_its_time(int year, bool young, StoreMedium on)
    {
        var f = StoreFormat.Of(new("1", "A film") { Year = year }, young);
        Assert.Equal(on, f.Medium);
        Assert.Equal(on is StoreMedium.Vhs or StoreMedium.Clamshell, f.Tape);
        Assert.InRange(f.High / f.Wide, 1.4f, 1.7f);
    }

    [Theory, InlineData(StoreMedium.Vhs), InlineData(StoreMedium.Clamshell), InlineData(StoreMedium.Dvd), InlineData(StoreMedium.UltraHd)]
    public void It_goes_from_the_shelf_to_the_film_in_a_few_seconds(StoreMedium medium)
    {
        foreach (var people in new[] { 0, 2, 12 })
        {
            var show = new StoreShow(medium, people);
            Assert.InRange(show.Whole, 5, 9);
            var (last, seen) = (StoreAct.Leave, new List<StoreAct> { StoreAct.Leave });
            for (var t = 0f; t < show.Whole + 5; t += 0.05f)
            {
                var (act, at) = show.At(t);
                Assert.True(act >= last && at >= 0);
                if (act != last) { seen.Add(act); Assert.InRange(at, 0, 0.051f); }
                last = act;
            }
            Assert.Equal([StoreAct.Leave, StoreAct.Sit, StoreAct.Insert, StoreAct.Watch], seen);
            Assert.Equal(StoreShow.Reads, show.At(show.Whole).For, 0.01f);
        }
    }

    [Theory, InlineData(StoreMedium.Vhs), InlineData(StoreMedium.Clamshell), InlineData(StoreMedium.Dvd), InlineData(StoreMedium.BluRay)]
    public void After_the_film_all_goes_back_into_the_box_the_way_it_came_out(StoreMedium medium)
    {
        var show = new StoreShow(medium, 0);
        Assert.InRange(show.Home, 2, 4);
        Assert.Equal((StoreAct.Over, 0f), show.Back(0));
        var last = show.Insert + 0.01f;
        for (var t = StoreShow.Over; t < show.Home + 1; t += 0.05f)
        {
            var (act, at) = show.Back(t);
            Assert.Equal(StoreAct.Insert, act);
            Assert.InRange(at, 0, last);
            last = at;
        }
        Assert.Equal(0, last);
        Assert.Equal(1.4f, show.Back(show.Undone(1.4f)).For, 0.01f); // Its sound comes when it happens.
    }

    [Fact]
    public void Who_hears_of_it_too_late_does_not_join()
    {
        var show = new StoreShow(StoreMedium.Dvd, 2);
        Assert.True(show.Joins(1000, 1200));
        Assert.True(show.Joins(1000, 900)); // Clocks differ a little.
        Assert.False(show.Joins(1000, 60_000));
    }

    [Fact]
    public void Everybody_has_a_seat_of_their_own_in_the_room()
    {
        for (var of = 1; of <= 12; of++)
        {
            var all = Enumerable.Range(0, of).Select(i => StoreShow.Seat(i, of)).ToList();
            Assert.All(all, s => { Assert.InRange(s.Right, -2.35f, 2.35f); Assert.InRange(s.Back, -0.5f, 1.2f); });
            for (var a = 0; a < of; a++) for (var b = 0; b < a; b++) Assert.True(Vector2.Distance(new(all[a].Right, all[a].Back), new(all[b].Right, all[b].Back)) > 0.7f, $"{a} and {b} of {of}");
            Assert.Equal(0, all.Where(s => s.Back < 0.6f).Sum(s => s.Right), 0.01f);
        }
    }

    [Fact]
    public void Who_goes_straight_on_from_the_door_meets_no_shelf_in_the_aisle()
    {
        var plan = StoreTests.Store(400, 60);
        var floor = new StoreFloor(plan);
        var way = -Vector3.UnitZ;
        var at = floor.Lane(plan.Door, way);
        Assert.InRange(floor.Free(at, way), 3, 12.01f);
        Assert.Equal(at, floor.Lane(at, way)); // It is in the middle already.
    }

    [Fact]
    public void Turning_to_a_shelf_leads_to_a_box_of_it()
    {
        var plan = StoreTests.Store(400, 60);
        var floor = new StoreFloor(plan);
        var met = 0;
        foreach (var (face, i) in plan.Faces.Select((f, i) => (f, i)))
        {
            if (face.Sections.All(s => s < 0)) continue;
            var at = face.At(face.Bays * StorePlan.BayWide / 2) + face.Out * 1.1f;
            Assert.Equal(-1, floor.Front(at, face.Out, 0.5f)); // Not one behind them.
            var front = floor.Front(at, -face.Out, 2.4f);
            Assert.True(front >= 0);
            if (front == i) met++;
            Assert.Equal(front, plan.Places[floor.Before(front, at)].Face);
        }
        Assert.True(met > 3);
    }

    [Fact]
    public void Everybody_in_the_store_can_be_told_of_it()
    {
        Assert.Null(StorePose.Read(StoreShow.Place)); // It is no place in the store.
        var said = new Browsing("store") { Place = StoreShow.Place, Item = "one/2/40" }.Clean("ann", 5000);
        Assert.Equal((StoreShow.Place, 5000), (said!.Place, said.Since));
    }
}
