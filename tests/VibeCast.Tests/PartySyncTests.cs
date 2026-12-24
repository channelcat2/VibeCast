using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public sealed class PartySyncTests
{
    /// <summary>A player that does what it is told, a little late, and can hang.</summary>
    private sealed class Player(long late)
    {
        public bool Ready = true, Paused, Busy;
        public double At;
        private long _wait;
        public void Run(long ms)
        {
            if (Busy) return;
            if (_wait > 0) { var used = Math.Min(_wait, ms); _wait -= used; ms -= used; }
            if (!Paused) At += ms;
        }
        public void Do(SyncStep s) { if (s.Do is SyncDo.Pause or SyncDo.Play) (Paused, At, _wait) = (s.Do == SyncDo.Pause, s.At, s.Do == SyncDo.Play ? late : 0); }
        public PlayerNow Now => new(Ready, Paused, (long)At, Busy);
    }

    private static readonly PartyItem Film = new("1", "plex", "x", "X", null, "a");
    private long _clock = 1_000_000;

    /// <summary>Everybody for some time. Gives how often each was moved, and what was told is what the party does.</summary>
    private int[] Run(ref PartyPlay party, long ms, bool may, params (Player Player, PartySync Sync)[] all)
    {
        var moves = new int[all.Length];
        for (var t = 0L; t < ms; t += 250)
        {
            _clock += 250;
            for (var i = 0; i < all.Length; i++)
            {
                all[i].Player.Run(250);
                var s = all[i].Sync.Step(party, all[i].Player.Now, _clock, may);
                if (s.Do == SyncDo.Tell) party = party with { Paused = s.Paused, At = s.At, Since = _clock };
                else if (s.Do != SyncDo.Nothing) { all[i].Player.Do(s); moves[i]++; }
            }
        }
        return moves;
    }

    private long Off(PartyPlay p, Player a) => Math.Abs(p.Where(_clock) - (long)a.At);

    [Fact]
    public void Everybody_is_at_the_same_place()
    {
        var (a, b) = ((new Player(200), new PartySync()), (new Player(1200), new PartySync()));
        var party = new PartyPlay(Film, false, 60_000, _clock); // They come in a minute late.
        Run(ref party, 30_000, true, a, b);
        Assert.InRange(Off(party, a.Item1), 0, 700);
        Assert.InRange(Off(party, b.Item1), 0, 700);
        // From then on nobody is touched.
        Assert.Equal([0, 0], Run(ref party, 600_000, true, a, b));

        // One of them pauses and goes on.
        b.Item1.Paused = true;
        Run(ref party, 5000, true, a, b);
        Assert.True(party.Paused && a.Item1.Paused);
        Assert.InRange(Math.Abs(a.Item1.At - b.Item1.At), 0, 300);
        a.Item1.Paused = false;
        Run(ref party, 20_000, true, a, b);
        Assert.False(party.Paused || b.Item1.Paused);
        Assert.InRange(Math.Abs(a.Item1.At - b.Item1.At), 0, 1000);

        // One moves far ahead, and the other goes with them.
        a.Item1.At += 300_000;
        Run(ref party, 20_000, true, a, b);
        Assert.InRange(Math.Abs(a.Item1.At - b.Item1.At), 0, 1000);
        Assert.True(b.Item1.At > 400_000);
    }

    [Fact]
    public void A_player_that_hangs_catches_up_and_holds_up_nobody()
    {
        var (a, b) = ((new Player(200), new PartySync()), (new Player(300), new PartySync()));
        var party = new PartyPlay(Film, false, 0, _clock);
        Run(ref party, 10_000, true, a, b);
        var before = party;
        b.Item1.Busy = true;
        Run(ref party, 12_000, true, a, b);
        b.Item1.Busy = false;
        Assert.Equal(0, Run(ref party, 20_000, true, a, b)[0]);
        Assert.Equal(before, party); // Nobody was told that somebody had moved.
        Assert.InRange(Off(party, b.Item1), 0, 700);
    }

    [Theory]
    [InlineData(300_000)]
    [InlineData(2_000)]
    public void A_place_that_has_to_load_first_is_still_where_somebody_went(double to)
    {
        var (a, b) = ((new Player(200), new PartySync()), (new Player(300), new PartySync()));
        var party = new PartyPlay(Film, false, 0, _clock);
        Run(ref party, 10_000, true, a, b);
        (a.Item1.At, a.Item1.Busy) = (to, true);
        Run(ref party, 2_000, true, a, b);
        a.Item1.Busy = false;
        Run(ref party, 10_000, true, a, b);
        Assert.InRange(party.Where(_clock), to + 9_000, to + 12_500);
        Assert.InRange(Off(party, b.Item1), 0, 700);
    }

    /// <summary>What the host tells takes a while to the server and back, and a skip takes the player a while to load.</summary>
    [Theory]
    [InlineData(250, 0, false)]
    [InlineData(1000, 0, false)]
    [InlineData(1000, 0, true)]
    [InlineData(500, 2000, false)]
    [InlineData(2000, 9000, false)]
    public void Wherever_the_host_goes_the_others_go_and_the_host_is_never_moved_back(long way, long loads, bool paused)
    {
        var (host, guest) = ((P: new Player(200), S: new PartySync()), (P: new Player(1200), S: new PartySync()));
        var party = new PartyPlay(Film, false, 600_000, _clock);
        Run(ref party, 20_000, false, host, guest);
        host.P.Paused = paused;
        var under = new Queue<(long When, PartyPlay Play)>();
        var (moved, until) = (0, 0L);
        void Go(long ms, long[] skips, long every)
        {
            for (var t = 0L; t < ms; t += 250)
            {
                _clock += 250;
                if (t % every == 0 && t / every < skips.Length) { host.P.At += skips[t / every]; if (loads > 0) (host.P.Busy, until) = (true, _clock + loads); }
                if (_clock >= until) host.P.Busy = false;
                while (under.TryPeek(out var u) && u.When <= _clock) party = under.Dequeue().Play;
                foreach (var (p, s, may) in new[] { (host.P, host.S, true), (guest.P, guest.S, false) })
                {
                    p.Run(250);
                    var step = s.Step(party, p.Now, _clock, may);
                    if (step.Do == SyncDo.Tell) under.Enqueue((_clock + way, party with { Paused = step.Paused, At = step.At, Since = _clock }));
                    else if (step.Do != SyncDo.Nothing) { p.Do(step); if (may) moved++; }
                }
            }
        }
        foreach (var every in new[] { 250L, 750, 1500, 3000 })
        {
            Go(45_000, [10_000, 10_000, 10_000, -30_000, 60_000, 10_000, -10_000, -10_000], every);
            Assert.Equal(0, moved);
            Assert.InRange(Math.Abs(host.P.At - guest.P.At), 0, 1000);
            Assert.InRange(Off(party, host.P), 0, 700);
            Assert.Equal(paused, party.Paused);
        }
    }

    [Fact]
    public void A_paused_film_need_not_load_a_place_before_the_others_go_there()
    {
        var (host, sync) = (new Player(200), new PartySync());
        var party = new PartyPlay(Film, false, 600_000, _clock);
        Run(ref party, 20_000, true, (host, sync));
        host.Paused = true;
        Run(ref party, 2000, true, (host, sync));
        foreach (var to in new[] { 300_000, 200_000 })
        {
            var s = sync.Step(party, new(true, true, to, true, true), _clock += 600, true);
            Assert.Equal(new SyncStep(SyncDo.Tell, to, true), s);
            party = party with { At = to, Since = _clock };
        }
        // They go on, and it loads now.
        Assert.Equal(default, sync.Step(party, new(true, false, 200_000, true, true), _clock += 600, true));
        Assert.Equal(new SyncStep(SyncDo.Tell, 200_100, false), sync.Step(party, new(true, false, 200_100), _clock += 600, true));
    }

    [Fact]
    public void What_did_not_arrive_is_told_again()
    {
        var (host, sync) = (new Player(200), new PartySync());
        var party = new PartyPlay(Film, false, 600_000, _clock);
        Run(ref party, 20_000, true, (host, sync));
        host.At += 60_000;
        Assert.Equal(SyncDo.Tell, sync.Step(party, host.Now, _clock += 250, true).Do);
        Run(ref party, 10_000, true, (host, sync));
        Assert.InRange(host.At, 680_000, 700_000);
        Assert.InRange(Off(party, host), 0, 700);
    }

    [Fact]
    public void Only_the_host_changes_it_when_the_host_wants_that()
    {
        var guest = (new Player(200), new PartySync());
        var party = new PartyPlay(Film, false, 0, _clock);
        Run(ref party, 10_000, false, guest);
        var before = party;
        guest.Item1.Paused = true;
        Run(ref party, 10_000, false, guest);
        guest.Item1.At += 90_000;
        Run(ref party, 10_000, false, guest);
        Assert.Equal(before, party);
        Assert.False(guest.Item1.Paused);
        Assert.InRange(Off(party, guest.Item1), 0, 700);
    }

    /// <summary>On a slow line each place takes many seconds to load. It used to stay behind by six of nine seconds, and loaded again and again.</summary>
    [Theory]
    [InlineData(4000)]
    [InlineData(9000)]
    public void One_that_loads_slowly_is_in_step_all_the_same(long loads)
    {
        var (guest, sync) = (new Player(200), new PartySync());
        var party = new PartyPlay(Film, false, 600_000, _clock);
        var (until, seeks, paused) = (0L, 0, 0);
        void Go(long ms)
        {
            for (var t = 0L; t < ms; t += 250)
            {
                _clock += 250;
                if (_clock >= until) guest.Busy = false;
                guest.Run(250);
                var before = guest.At;
                var s = sync.Step(party, guest.Now, _clock, false);
                guest.Do(s);
                if (guest.Paused) paused++;
                if (s.Do != SyncDo.Nothing && Math.Abs(s.At - before) > 250) { (guest.Busy, until) = (true, _clock + loads); seeks++; }
            }
        }
        Go(40_000);
        Assert.InRange(Off(party, guest), 0, 700);
        Assert.False(guest.Paused);
        Assert.InRange(seeks, 1, 3);
        // From then on it is left alone.
        (seeks, paused) = (0, 0);
        Go(300_000);
        Assert.Equal((0, 0), (seeks, paused));

        // The host skips to a place that is there at once this time, so it is ahead, and waits instead of loading again.
        loads = 1000;
        party = party with { At = 60_000, Since = _clock };
        Go(40_000);
        Assert.InRange(Off(party, guest), 0, 700);
        Assert.False(guest.Paused);
        // The host pauses, and goes on.
        party = party with { At = party.Where(_clock), Paused = true, Since = _clock };
        Go(10_000);
        Assert.True(guest.Paused);
        Assert.InRange(Off(party, guest), 0, 300);
        party = party with { Paused = false, Since = _clock };
        Go(40_000);
        Assert.False(guest.Paused);
        Assert.InRange(Off(party, guest), 0, 700);
    }

    [Fact]
    public void The_clock_comes_from_the_fastest_answer()
    {
        var c = new FarClock();
        Assert.Equal(500, c.At(500));
        c.Take(1000, 51_900, 3000); // Slow on the way back.
        c.Take(4000, 54_020, 4040);
        c.Take(5000, 55_600, 5700);
        Assert.Equal(60_000, c.At(10_000));
    }
}
