using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Whole parties in fast motion: players whose lines are slow, the way to the server and back, and what the server makes of it.</summary>
public sealed class PartyHoldTests
{
    private static readonly PartyItem Film = new("1", PartyPlaces.Plex, "x", "X", null, "a");

    /// <summary>A film from a line. It loads where it is sent to, reads ahead a little, and stands still when nothing is left.</summary>
    /// <param name="line">How many seconds of the film come in a second.</param>
    private sealed class Pc(string name, double line, bool helped = true)
    {
        public string Name => name;
        public double Line = line, At;
        public bool Paused, Loads = true;
        public int Seeks, Pauses;
        private double _has;
        private const double Ahead = 4000, Enough = 1500;
        public readonly PartyWatch Watch = new();
        private readonly PartyMirror _mirror = new();
        private PartyHere? _said;
        public readonly Queue<(long When, Party Party)> In = new();
        public Party? Knows;
        public bool Runs => !Loads && !Paused;

        public void Run(long ms)
        {
            _has = Math.Min(Ahead, _has + ms * Line);
            if (Loads) { if (_has >= Enough) Loads = false; return; }
            if (Paused) return;
            var go = Math.Min(ms, _has);
            (At, _has) = (At + go, _has - go);
            if (_has <= 0) Loads = true;
        }

        public Seen Now => new(Film.App, Film.Key, new(true, Paused, (long)At, Loads && !Paused), 7_200_000);
        public void Go(double at) { if (Math.Abs(At - at) > 250) { (At, _has, Loads) = (at, 0, true); Seeks++; } }
        public PartyStep Look(long clock, out PartyHere? says)
        {
            var party = helped ? Knows! : Knows! with { Holds = false };
            var s = Watch.Step(party, name, Now, clock);
            if (s.Do is PartyMove.Pause or PartyMove.Play)
            {
                if (!s.Stay) Go(s.At);
                if (!Paused && s.Do == PartyMove.Pause) Pauses++;
                Paused = s.Do == PartyMove.Pause;
            }
            var here = _mirror.Look(party, name, Now, Watch, clock, null, false, null);
            if (!helped) here = here with { Behind = null };
            says = here == _said ? null : here;
            _said = here;
            return s;
        }
    }

    private sealed class Evening(bool holds, params Pc[] all)
    {
        public long Clock = 1_000_000;
        public PartyPlay Now = new(Film, false, 0, 1_000_000);
        public readonly PartyHold Hold = new();
        public int Together, Apart;
        private readonly Queue<(long When, Action Do)> _way = new();
        private const long Way = 40;

        private void Tell()
        {
            var p = new Party("p", all[0].Name, [.. all.Select(a => a.Name)], [], [], Now, false) { Holds = holds, Late = [.. Hold.Late] };
            foreach (var a in all) a.In.Enqueue((Clock + Way, p));
        }
        private void Weigh()
        {
            if (holds && Hold.Weigh(Now, all.Select(a => a.Name), false, Clock) is { } next) { Now = next; Tell(); }
        }

        public void Run(long ms)
        {
            if (all[0].Knows is null) { foreach (var a in all) Hold.Hear(a.Name, new(a.Name, PartyIs.Nothing), Clock); Weigh(); Tell(); foreach (var a in all) a.Knows = a.In.Dequeue().Party; }
            for (var t = 0L; t < ms; t += 50)
            {
                Clock += 50;
                while (_way.TryPeek(out var w) && w.When <= Clock) _way.Dequeue().Do();
                if (Clock % 1000 == 0) Weigh();
                for (var i = 0; i < all.Length; i++)
                {
                    var a = all[i];
                    a.Run(50);
                    var heard = false;
                    while (a.In.TryPeek(out var p) && p.When <= Clock) (a.Knows, heard) = (a.In.Dequeue().Party, true);
                    if (!heard && (Clock + i * 200) % 600 != 0) continue;
                    var step = a.Look(Clock, out var says);
                    if (step.Do == PartyMove.Tell) _way.Enqueue((Clock + Way, () => Sync(a.Name, step.At, step.Paused)));
                    if (says is not null) _way.Enqueue((Clock + Way, () => { Hold.Hear(a.Name, says, Clock); Weigh(); }));
                }
                if (Now.Paused && Now.For is null) continue;
                if (all.All(a => a.Runs) || all.All(a => !a.Runs)) Together++; else Apart++;
            }
        }
        /// <summary>As the server does it.</summary>
        private void Sync(string who, long at, bool paused)
        {
            if (Now.For is { } waited && !paused && Math.Abs(at - Now.At) <= PartyHold.Near) Hold.GoOn(waited);
            Now = Now with { Paused = paused, At = at, Since = Clock, By = who, For = null };
            Tell();
        }
        public double Between => all.Max(a => a.At) - all.Min(a => a.At);
    }

    [Theory]
    [InlineData(1.05, 20)]
    [InlineData(20, 1.05)]
    [InlineData(0.8, 20)]
    [InlineData(20, 0.8)]
    [InlineData(0.9, 0.85)]
    public void On_slow_lines_they_are_together_all_the_same(double host, double guest)
    {
        var (a, b) = (new Pc("a", host), new Pc("b", guest));
        var e = new Evening(true, a, b);
        e.Run(20_000);
        (e.Together, e.Apart, a.Seeks, b.Seeks) = (0, 0, 0, 0);
        var from = Math.Min(a.At, b.At);
        for (var n = 0; n < 60; n++) { e.Run(5000); Assert.InRange(e.Between, 0, 4500); }
        Assert.Equal((0, 0), (a.Seeks, b.Seeks)); // Nobody loads a place again, which is what kept them apart.
        Assert.True(e.Apart < e.Together * 0.3, $"{e.Apart} apart, {e.Together} together");
        Assert.True(Math.Min(a.At, b.At) - from > 300_000 * Math.Min(1, Math.Min(host, guest)) * 0.6, $"{Math.Min(a.At, b.At) - from}");
    }

    [Fact]
    public void They_begin_together_and_are_left_alone()
    {
        var (a, b) = (new Pc("a", 20), new Pc("b", 0.5));
        var e = new Evening(true, a, b);
        e.Run(2000);
        Assert.InRange(a.At, 0, 1500); // It waits for the other.
        b.Line = 5;
        e.Run(10_000);
        Assert.True(a.Runs && b.Runs);
        Assert.InRange(e.Between, 0, 700);
        (a.Pauses, b.Pauses) = (0, 0);
        e.Run(1_200_000);
        Assert.Equal((0, 0, 0, 0), (a.Pauses, b.Pauses, a.Seeks, b.Seeks));
    }

    [Theory]
    [InlineData(600_000)]
    [InlineData(-20_000)]
    [InlineData(10_000)]
    public void Where_the_host_goes_everybody_begins_together(double by)
    {
        var (a, b) = (new Pc("a", 3), new Pc("b", 1.2));
        var e = new Evening(true, a, b);
        e.Run(60_000);
        var to = a.At + by;
        a.Go(to);
        (a.Seeks, b.Seeks) = (0, 0);
        e.Run(12_000);
        Assert.InRange(a.At, to, to + 12_000);
        Assert.InRange(e.Between, 0, 1000);
        Assert.InRange(a.Seeks + b.Seeks, 1, 2);
        Assert.True(a.Runs && b.Runs);
    }

    [Theory]
    [InlineData(110_000)]
    [InlineData(-50_000)]
    [InlineData(20_000)]
    public void A_place_that_loads_long_at_the_host_is_not_taken_back(double by)
    {
        var (a, b) = (new Pc("a", 3), new Pc("b", 3));
        var e = new Evening(true, a, b);
        e.Run(60_000);
        var to = a.At + by;
        a.Line = 0.25;
        a.Go(to);
        e.Run(9000);
        a.Line = 3;
        e.Run(15_000);
        Assert.InRange(a.At, to, to + 24_000);
        Assert.InRange(e.Between, 0, 1000);
        Assert.True(a.Runs && b.Runs);
    }

    /// <summary>
    /// As on 2026-12-27: the host's film stood still for a moment until the other was there, and whoever skipped just then was taken back, or stood still until
    /// the party had come that far.
    /// </summary>
    [Theory]
    [InlineData(31_000, false)]
    [InlineData(31_000, true)]
    [InlineData(10_000, false)]
    [InlineData(10_000, true)]
    [InlineData(-30_000, false)]
    [InlineData(-30_000, true)]
    public void A_skip_counts_while_the_film_is_held_for_a_moment(double by, bool stays)
    {
        for (var later = 0; later <= 800; later += 50)
        {
            var (a, b) = (new Pc("a", 3), new Pc("b", 3));
            var e = new Evening(true, a, b);
            e.Run(60_000);
            a.At += 1200;
            for (var i = 0; i < 40 && !a.Paused; i++) e.Run(50);
            Assert.True(a.Paused);
            e.Run(later);
            if (!a.Paused) break;
            var to = a.At + by;
            a.Go(to);
            a.Paused = stays;
            e.Run(12_000);
            Assert.True(a.At >= to && a.At <= to + 12_500, $"{later} ms later: at {a.At}, and it went to {to}");
            Assert.InRange(e.Between, 0, 1000);
            Assert.True(a.Runs && b.Runs, $"{later} ms later");
        }
    }

    [Fact]
    public void A_pause_stays_one_and_costs_no_loading()
    {
        var (a, b) = (new Pc("a", 3), new Pc("b", 1.2));
        var e = new Evening(true, a, b);
        e.Run(60_000);
        (a.Seeks, b.Seeks) = (0, 0);
        a.Paused = true;
        e.Run(60_000);
        Assert.True(a.Paused && b.Paused && e.Now is { Paused: true, For: null });
        a.Paused = false;
        e.Run(8000);
        Assert.True(a.Runs && b.Runs);
        Assert.InRange(e.Between, 0, 1000);
        Assert.Equal((0, 0), (a.Seeks, b.Seeks));
    }

    [Fact]
    public void One_whose_line_is_dead_holds_nobody_up_for_ever()
    {
        var (a, b) = (new Pc("a", 20), new Pc("b", 20));
        var e = new Evening(true, a, b);
        e.Run(30_000);
        b.Line = 0;
        e.Run(40_000);
        Assert.True(a.Runs);
        Assert.Contains("b", e.Hold.Late);
        e.Run(60_000);
        Assert.True(a.Runs);
        // It comes back, finds its way, and is waited for again.
        b.Line = 20;
        e.Run(60_000);
        Assert.InRange(e.Between, 0, 1000);
        Assert.Empty(e.Hold.Late);
    }

    [Fact]
    public void The_host_can_go_on_without_waiting()
    {
        var (a, b) = (new Pc("a", 20), new Pc("b", 20));
        var e = new Evening(true, a, b);
        e.Run(30_000);
        b.Line = 0;
        e.Run(9000);
        Assert.True(a.Paused && e.Now.For == "b");
        a.Paused = false; // They press Play.
        e.Run(10_000);
        Assert.True(a.Runs && e.Now is { Paused: false, For: null });
    }

    /// <summary>An older server doesn't wait, and an older VibeCast doesn't know that one does.</summary>
    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, false)]
    public void Old_and_new_ones_are_together_on_good_lines(bool server, bool host, bool guest)
    {
        var (a, b) = (new Pc("a", 20, host), new Pc("b", 8, guest));
        var e = new Evening(server, a, b);
        e.Run(40_000);
        Assert.True(a.Runs && b.Runs);
        Assert.InRange(e.Between, 0, 1500);
        // One hangs once.
        b.Line = 0;
        e.Run(8000);
        b.Line = 8;
        e.Run(40_000);
        Assert.True(a.Runs && b.Runs);
        Assert.InRange(e.Between, 0, 1500);
        // And the host pauses and goes on.
        a.Paused = true;
        e.Run(5000);
        Assert.True(a.Paused && b.Paused);
        a.Paused = false;
        e.Run(20_000);
        Assert.True(a.Runs && b.Runs);
        Assert.InRange(e.Between, 0, 1500);
    }
}
