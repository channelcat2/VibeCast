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
