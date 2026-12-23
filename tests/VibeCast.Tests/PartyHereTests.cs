using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public sealed class PartyHereTests
{
    private static readonly PartyItem One = new("1", "youtube", "aaaaaaaaaaa", "One", null, "a");
    private static Party With(PartyPlay? now) => new("p", "a", ["a", "b"], [], [], now, false);
    private static Seen On(long at, bool paused = false, bool busy = false) => new(One.App, One.Key, new(true, paused, at, busy), 3_600_000);

    /// <summary>What b says while they watch along, look after look.</summary>
    private sealed class Watcher
    {
        private readonly PartyWatch _watch = new();
        private readonly PartyMirror _mirror = new();
        public string Is(PartyPlay now, Seen here, long clock) => Look(now, here, clock).Is;
        public PartyHere Look(PartyPlay now, Seen here, long clock, bool small = false, string? failed = null, bool skip = false)
        {
            if (skip) _watch.Skip(); else _watch.Step(With(now), "b", here, clock);
            return _mirror.Look(With(now), "b", here, _watch, clock, null, small, failed);
        }
    }

    [Fact]
    public void Loading_then_in_sync_and_only_lasting_trouble_is_told()
    {
        var (w, now) = (new Watcher(), new PartyPlay(One, false, 60_000, 1000));
        Assert.Equal(PartyIs.Loading, w.Is(now, new(null, null, default), 1000));
        Assert.Equal(PartyIs.Loading, w.Is(now, On(0, busy: true), 3000));
        Assert.Equal(PartyIs.Loading, w.Is(now, On(0), 4000)); // On its way to where the others are.
        Assert.Equal(PartyIs.Sync, w.Is(now, On(64_000), 5000));
        Assert.Equal(PartyIs.Sync, w.Is(now, On(64_600, busy: true), 5600)); // A blink.
        Assert.Equal(PartyIs.Sync, w.Is(now, On(65_200), 6200));
        Assert.Equal(PartyIs.Sync, w.Is(now, On(65_200, busy: true), 6800));
        Assert.Equal(PartyIs.Buffering, w.Is(now, On(65_200, busy: true), 7800));
        Assert.Equal(PartyIs.Buffering, w.Is(now, On(65_200, busy: true), 12_000));
    }

    [Fact]
    public void Behind_and_back_again()
    {
        var (w, now) = (new Watcher(), new PartyPlay(One, false, 0, 0));
        w.Is(now, On(10_000), 10_000);
        Assert.Equal(PartyIs.Sync, w.Is(now, On(10_600), 10_600));
        Assert.Equal(PartyIs.Sync, w.Is(now, On(7000), 12_000));
        var late = w.Look(now, On(8600), 13_600);
        Assert.Equal((PartyIs.Off, 5000), (late.Is, late.Off));
        Assert.Equal("5 s behind", PartyIs.Say(late.Is, late, now));
        Assert.Equal(PartyIs.Off, w.Is(now, On(12_800), 14_000)); // Nearly.
        Assert.Equal(PartyIs.Sync, w.Is(now, On(14_500), 14_600));
    }

    [Fact]
    public void Whoever_cannot_open_it_says_why()
    {
        var (w, now) = (new Watcher(), new PartyPlay(One, false, 0, 0));
        w.Look(now, new(null, null, default), 0);
        Assert.Equal((PartyIs.Failed, "Not there."), w.Look(now, new(null, null, default), 500, failed: "Not there.", skip: true) is var h ? (h.Is, h.Note) : default);
        Assert.Equal(PartyIs.Small, w.Look(now, new(null, null, default), 900, small: true).Is);
        Assert.Equal(PartyIs.Away, w.Look(now, new(null, null, default), 1200).Is);
    }

    [Fact]
    public void The_host_opening_something_is_told_for_a_while()
    {
        var (w, m, now) = (new PartyWatch(), new PartyMirror(), new PartyPlay(One, false, 0, 0));
        var h = m.Look(With(now), "a", On(0), w, 1000, "Two", false, null);
        Assert.Equal((PartyIs.Opening, "Two"), (h.Is, h.Title));
        Assert.NotEqual(PartyIs.Opening, m.Look(With(now), "a", On(0), w, 30_000, "Two", false, null).Is);
    }

    [Fact]
    public void Others_see_it()
    {
        var now = new PartyPlay(One, false, 0, 0);
        PartyHere Of(string how, string? item = "1") => new("b", how) { Item = item };
        Assert.Equal(PartyIs.Offline, PartyIs.Of(With(now), "b", Of(PartyIs.Sync), false));
        Assert.Equal(PartyIs.Nothing, PartyIs.Of(With(now), "b", null, true)); // An older VibeCast.
        Assert.Equal(PartyIs.Loading, PartyIs.Of(With(now), "b", Of(PartyIs.Sync, "0"), true)); // Still about the one before.
        Assert.Equal(PartyIs.Nothing, PartyIs.Of(With(null), "b", Of(PartyIs.Sync), true));
        Assert.Equal("Ready", PartyIs.Say(PartyIs.Sync, null, now with { Paused = true }));
        Assert.Equal("", PartyIs.Say("something newer", null, now));
    }

    [Fact]
    public void Nothing_strange_gets_through()
    {
        var h = new PartyHere("x", new string('a', 99)) { Item = new string('1', 99), Off = long.MinValue, Title = "a\u202eb", Note = new string('n', 999) }.Clean("b");
        Assert.Equal(("b", 20, null, -36_000_000L, 120), (h.Who, h.Is.Length, h.Item, h.Off, h.Note!.Length));
        Assert.True(Profile.Fits("fox:hat") && Profile.Fits(null) && !Profile.Fits("") && !Profile.Fits("Fox") && !Profile.Fits(new string('a', 41)));
    }
}
