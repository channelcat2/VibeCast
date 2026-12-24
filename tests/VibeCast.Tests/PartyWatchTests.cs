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

    /// <summary>A service refused it, and played it once it was tried again.</summary>
    [Fact]
    public void Somebody_who_was_refused_is_back_once_it_plays()
    {
        var now = new PartyPlay(One, false, 0, 1000);
        var (w, mirror) = (new PartyWatch(), new PartyMirror());
        w.Step(With(now), "b", Nowhere, 1000);
        w.Skip();
        Assert.Equal(default, w.Step(With(now), "b", Nowhere, 5000));
        var said = mirror.Look(With(now), "b", Nowhere, w, 5000, null, false, PartyHere.Refused("streams"));
        Assert.Equal((PartyIs.Failed, "Their account has too many streams."), (said.Is, said.Note));
        for (var t = 9000; t < 12_000; t += 500) w.Step(With(now), "b", On(One, now.Where(t)), t);
        Assert.True(w.With);
        Assert.Equal(PartyIs.Sync, mirror.Look(With(now), "b", On(One, now.Where(12_000)), w, 12_000, null, false, null).Is);
    }

    [Fact]
    public void On_their_own_the_host_puts_nothing_on_for_the_others()
    {
        var (shared, apart) = (new PartyWatch(), new PartyWatch());
        var party = With(new(One, false, 0, 1000)) with { Now = null };
        List<PartyMove> Moves(PartyWatch w, Party p) => [.. Enumerable.Range(2, 20).Select(i => w.Step(p, "a", On(One, i * 500), i * 500).Do)];
        shared.Step(party, "a", Nowhere, 500);
        apart.Step(party with { Apart = true }, "a", Nowhere, 500);
        Assert.Contains(PartyMove.Put, Moves(shared, party));
        Assert.DoesNotContain(PartyMove.Put, Moves(apart, party with { Apart = true }));
        // What was opened before isn't put on for everybody by the change alone.
        Assert.DoesNotContain(PartyMove.Put, Moves(apart, party));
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
    public void A_host_who_comes_back_may_take_a_while_to_load_it()
    {
        PartyPlay now = new(One, false, 60_000, 1000);
        var w = Watching("a", now);
        w.Leave();
        w.Return();
        Assert.Equal(PartyMove.Open, w.Step(With(now), "a", Nowhere, 5000).Do);
        w.Step(With(now), "a", Nowhere, 5600);
        w.Step(With(now), "a", Nowhere, 15_000);
        Assert.False(w.Aside);
        w.Step(With(now), "a", Nowhere, 26_000); // They gave it up.
        Assert.True(w.Aside);
    }

    [Fact]
    public void What_the_host_chooses_is_told_before_it_runs()
    {
        var now = new PartyPlay(One, false, 60_000, 1000);
        var w = Watching("a", now);
        w.Chose(Two.App, Two.Key, 5000);
        Assert.Equal(default, w.Step(With(now), "a", Nowhere, 5100)); // The one before is gone, which is no leaving.
        var next = new PartyPlay(Two, false, 0, 5200);
        Assert.Equal(default, w.Step(With(next), "a", Nowhere, 5200)); // It opens already.
        Assert.False(w.Aside);
        for (var t = 6000; t < 9000; t += 500) Assert.NotEqual(PartyMove.Put, w.Step(With(next), "a", On(Two, t - 6000), t).Do); // Nor is it put on once more.
        Assert.True(w.With);
        Assert.Equal(PartyMove.Open, Watching("b", now).Step(With(next), "b", On(One, 64_000), 5200).Do);
    }

    [Fact]
    public void Of_several_quick_choices_only_the_last_one_counts()
    {
        var now = new PartyPlay(One, false, 60_000, 1000);
        var three = Two with { Id = "3", Key = "ccccccccccc", Title = "Three" };
        var w = Watching("a", now);
        w.Chose(Two.App, Two.Key, 5000);
        w.Chose(three.App, three.Key, 5300);
        Assert.NotEqual(PartyMove.Put, w.Step(With(new(Two, false, 0, 5200)), "a", Nowhere, 5400).Do);
        Assert.Equal(default, w.Step(With(new(three, false, 0, 5500)), "a", Nowhere, 5500));
        Assert.False(w.Aside);
    }

    [Fact]
    public void A_choice_that_did_not_arrive_is_told_once_it_runs()
    {
        var now = new PartyPlay(One, false, 60_000, 1000);
        var w = Watching("a", now);
        w.Chose(Two.App, Two.Key, 5000);
        var put = Enumerable.Range(0, 20).Select(i => 5500 + i * 500).Where(t => w.Step(With(now), "a", On(Two, t - 5500), t).Do == PartyMove.Put).ToList();
        Assert.NotEmpty(put);
        Assert.InRange(put[0], 9000, 12_000);
    }

    /// <summary>Netflix is given a series and plays an episode of it, which has another name. Nobody was ever with the party then.</summary>
    [Fact]
    public void What_a_series_turns_into_is_what_the_party_has_on()
    {
        PartyItem series = new("1", "netflix", "81000001", "Sample", null, "a"), episode = series with { Id = "2", Key = "81000002" };
        var now = new PartyPlay(series, false, 0, 1000);
        var (host, guest) = (new PartyWatch(), new PartyWatch());
        host.Chose(series.App, series.Key, 900);
        Assert.Equal(default, host.Step(With(now), "a", Nowhere, 1000));
        Assert.Equal(PartyMove.Open, guest.Step(With(now), "b", Nowhere, 1000).Do);
        var put = Enumerable.Range(0, 10).Select(i => 6000 + i * 500).First(t => host.Step(With(now), "a", On(episode, t - 5000), t).Do == PartyMove.Put);
        Assert.InRange(put, 6000, 8000);
        Assert.Equal(default, guest.Step(With(now), "b", On(episode, 500), 7000)); // Which one it is, is for the host to say.
        var real = new PartyPlay(episode, false, put - 5000, put);
        for (var t = put + 200; t < put + 4000; t += 500)
        {
            Assert.NotEqual(PartyMove.Put, host.Step(With(real), "a", On(episode, t - 5000), t).Do);
            guest.Step(With(real), "b", On(episode, t - 5000), t);
        }
        Assert.True(host.With && guest.With);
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

    [Fact]
    public void What_the_host_opens_is_for_everybody()
    {
        var host = new PartyWatch();
        List<PartyMove> Do(Party p, string me, Seen here, long from, PartyWatch w) => [.. Enumerable.Range(0, 5).Select(i => w.Step(p, me, here, from + i * 500).Do)];
        // Nothing is on yet, and only the host's own film counts.
        Assert.Contains(PartyMove.Put, Do(With(null), "a", On(One, 5000), 1000, host));
        Assert.DoesNotContain(PartyMove.Put, Do(With(null), "b", On(One, 5000), 1000, new()));
        // It is said once, also when the server does not follow.
        Assert.DoesNotContain(PartyMove.Put, Do(With(null), "a", On(One, 9000), 9000, host));
        // Another one, while the first is the party's.
        var now = new PartyPlay(One, false, 0, 1000);
        Assert.Contains(PartyMove.Put, Do(With(now), "a", On(Two, 0), 6000, Watching("a", now)));
        Assert.DoesNotContain(PartyMove.Put, Do(With(now), "b", On(Two, 0), 6000, Watching("b", now)));
        // Also after looking around.
        var back = Watching("a", now);
        Do(With(now), "a", Nowhere, 5000, back);
        Assert.True(back.Browsing);
        Assert.Contains(PartyMove.Put, Do(With(now), "a", On(Two, 0), 20_000, back));
    }

    /// <summary>VibeCast restarted for an update while the others watched on.</summary>
    [Fact]
    public void A_host_who_comes_back_does_not_take_the_others_back()
    {
        var now = new PartyPlay(One, false, 0, 1000);
        var w = new PartyWatch();
        w.Back();
        Assert.Equal(new(PartyMove.Open, 60_000), w.Step(With(now), "a", Nowhere, 61_000));
        w.Step(With(now), "a", On(One, 60_000), 66_000); // Its length is new.
        Assert.Equal(PartyMove.Play, w.Step(With(now), "a", On(One, 60_700), 66_700).Do);
        // The next one begins with them, as ever.
        var next = new PartyPlay(Two, false, 0, 80_000);
        w.Step(With(next), "a", Nowhere, 80_000);
        w.Step(With(next), "a", On(Two, 0), 88_000);
        Assert.Equal(new(PartyMove.Tell, 700), w.Step(With(next), "a", On(Two, 700), 88_700));
    }

    [Fact]
    public void What_was_on_before_is_not_put_back()
    {
        var one = new PartyPlay(One, false, 0, 1000);
        var w = Watching("a", one);
        // The queue goes on, and the old film is still there while the next one opens.
        var next = With(new PartyPlay(Two, false, 0, 5000));
        Assert.Equal(PartyMove.Open, w.Step(next, "a", On(One, 4000), 5000).Do);
        for (var t = 5500; t < 9000; t += 500) Assert.Equal(PartyMove.Nothing, w.Step(next, "a", On(One, t - 1000), t).Do);
        // Stopped for everybody, it goes on for each alone.
        w = Watching("a", one);
        for (var t = 5000; t < 9000; t += 500) Assert.Equal(PartyMove.Nothing, w.Step(With(null), "a", On(One, t - 1000), t).Do);
    }

    /// <summary>The app was led on to the next film and its player kept the one before. Only a new page helps, for a guest and for the host.</summary>
    [Theory, InlineData("a"), InlineData("b")]
    public void An_app_that_keeps_the_film_before_is_loaded_again(string me)
    {
        var w = Watching(me, new PartyPlay(One, false, 0, 1000));
        var next = With(new PartyPlay(Two, false, 0, 5000));
        Assert.Equal(PartyMove.Open, w.Step(next, me, On(One, 4000), 5000).Do);
        for (var t = 5500; t <= 13_000; t += 500) Assert.Equal(PartyMove.Nothing, w.Step(next, me, On(One, t - 1000), t).Do);
        Assert.False(w.With); // The others don't hear that it is in step.
        Assert.Equal(new(PartyMove.Reopen, 8500), w.Step(next, me, On(One, 12_500), 13_500));
        for (var t = 14_000; t < 40_000; t += 500) Assert.NotEqual(PartyMove.Reopen, w.Step(next, me, On(One, t - 1000), t).Do); // Once.
        w = Watching(me, new PartyPlay(One, false, 0, 1000));
        w.Step(next, me, On(One, 4000), 5000);
        for (var t = 5500; t < 40_000; t += 500) Assert.NotEqual(PartyMove.Reopen, w.Step(next, me, t < 9000 ? Nowhere : On(Two, t - 5000), t).Do);
        Assert.True(w.With);
    }

    /// <summary>The host chose the next one, so nothing told their app to open it. It is looked after all the same.</summary>
    [Fact]
    public void What_the_host_chose_is_loaded_again_too()
    {
        var w = Watching("a", new PartyPlay(One, false, 0, 1000));
        w.Chose(Two.App, Two.Key, 5000);
        var next = With(new PartyPlay(Two, false, 0, 5000));
        var all = Enumerable.Range(0, 60).Select(i => 5000 + i * 500).Select(t => w.Step(next, "a", On(One, t - 1000), t).Do).ToList();
        Assert.DoesNotContain(PartyMove.Put, all);
        Assert.Single(all, PartyMove.Reopen);
    }

    [Fact]
    public void One_that_can_not_be_opened_does_not_end_the_evening()
    {
        var w = new PartyWatch();
        w.Step(With(new(One, false, 0, 1000)), "b", Nowhere, 1000);
        w.Skip();
        Assert.False(w.Browsing);
        Assert.Equal(PartyMove.Open, w.Step(With(new(Two, false, 0, 9000)), "b", Nowhere, 9000).Do);
    }
}
