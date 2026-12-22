using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public sealed class PartyWatchTests
{
    private const long Hour = 3_600_000;
    private static readonly PartyItem One = new("1", "youtube", "aaaaaaaaaaa", "One", null, "a"), Two = One with { Id = "2", Key = "bbbbbbbbbbb", Title = "Two" };
    private static Party With(PartyPlay? now, params PartyItem[] queue) => new("p", "a", ["a", "b"], [], [.. queue], now, true);
    private static Seen On(PartyItem i, long at, bool paused = false, long length = Hour, bool ended = false, bool busy = false) => new(i.App, i.Key, new(true, paused, at, busy), length, ended);
    private static readonly Seen Nowhere = new(null, null, default);

    /// <summary>Somebody who watches along since a while.</summary>
    private static PartyWatch Watching(string me, PartyPlay now)
    {
        var w = new PartyWatch();
        w.Step(With(now), me, Nowhere, now.Since);
        for (var t = now.Since; t < now.Since + 3000; t += 500) w.Step(With(now), me, On(now.Item, now.Where(t), length: Hour), t);
        Assert.True(w.With);
        return w;
    }

    [Fact]
    public void The_film_opens_where_the_others_are()
    {
        var w = new PartyWatch();
        Assert.Equal(new(PartyMove.Open, 65_000), w.Step(With(new(One, false, 60_000, 1000)), "b", Nowhere, 6000));
        Assert.Equal(default, w.Step(With(new(One, false, 60_000, 1000)), "b", Nowhere, 6700)); // Once.
    }

    [Fact]
    public void Nobody_misses_the_beginning_while_the_host_loads()
    {
        var now = new PartyPlay(One, false, 0, 1000);
        var w = new PartyWatch();
        w.Step(With(now), "a", Nowhere, 1000);
        w.Step(With(now), "a", On(One, 0), 9000); // Its length is new.
        Assert.Equal(new(PartyMove.Tell, 700), w.Step(With(now), "a", On(One, 700), 9700));
        var guest = new PartyWatch();
        guest.Step(With(now), "b", Nowhere, 1000);
        guest.Step(With(now), "b", On(One, 0), 9000);
        Assert.Equal(PartyMove.Play, guest.Step(With(now), "b", On(One, 700), 9700).Do);
    }

    [Fact]
    public void Whoever_leaves_is_left_alone()
    {
        var now = new PartyPlay(One, false, 60_000, 1000);
        var w = Watching("b", now);
        Assert.Equal(default, w.Step(With(now), "b", Nowhere, 5000));
        Assert.False(w.Aside); // It could be a change of pages.
        Assert.Equal(default, w.Step(With(now), "b", Nowhere, 9000));
        Assert.True(w.Aside);
        Assert.Equal(default, w.Step(With(new(Two, false, 0, 9500)), "b", Nowhere, 9500)); // Nor for the next one.
        w.Return();
        Assert.Equal(PartyMove.Open, w.Step(With(new(Two, false, 0, 9500)), "b", Nowhere, 9900).Do);
    }

    [Fact]
    public void The_queue_goes_on_at_the_end()
    {
        var now = new PartyPlay(One, false, Hour - 4000, 1000);
        var w = Watching("b", now);
        var party = With(now, Two);
        Assert.Equal(PartyMove.Next, w.Step(party, "b", On(One, Hour, true, ended: true), 9000).Do);
        Assert.Equal(default, w.Step(party, "b", On(One, Hour, true, ended: true), 9500)); // It is said once.
    }

    [Fact]
    public void A_series_goes_on_by_itself()
    {
        var now = new PartyPlay(One, false, Hour - 9000, 1000);
        Assert.Equal(PartyMove.Put, Watching("a", now).Step(With(now), "a", On(Two, 0), 7000).Do);
        var guest = Watching("b", now);
        Assert.Equal(default, guest.Step(With(now), "b", On(Two, 0), 20_000));
        Assert.Equal(default, guest.Step(With(new(Two with { Id = "3" }, false, 0, 20_000)), "b", On(Two, 500), 20_500)); // Already there.
        Assert.False(guest.Aside);
        // With a queue it is the queue's turn.
        Assert.Equal(PartyMove.Next, Watching("a", now).Step(With(now, One), "a", On(Two, 0), 7000).Do);
    }

    [Fact]
    public void Advertisements_are_waited_for()
    {
        var now = new PartyPlay(One, false, 600_000, 1000);
        var w = Watching("b", now);
        Assert.Equal(default, w.Step(With(now), "b", On(One, 0, length: 15_000), 4000));
        for (var t = 4500; t < 18_000; t += 500) Assert.Equal(default, w.Step(With(now), "b", On(One, t - 4000, length: 15_000), t));
        Assert.Equal(default, w.Step(With(now), "b", On(One, 603_000), 19_000));
        Assert.Equal(new(PartyMove.Play, 618_500), w.Step(With(now), "b", On(One, 603_500), 19_500)); // Then it catches up, and nobody else goes back.
    }

    [Fact]
    public void A_party_without_a_film_wants_nothing()
    {
        var w = new PartyWatch();
        Assert.Equal(default, w.Step(null, "a", On(One, 5), 1));
        Assert.Equal(default, w.Step(With(null), "a", On(One, 5), 1));
    }
}
