using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Whole parties with streaming services in fast motion: logos and advertisements that only one of them gets, and lines that falter.</summary>
public sealed class PartyGentleTests
{
    /// <summary>The player of a service. It does what it is told a little late, and has a logo and advertisements of its own.</summary>
    private sealed class Pc(string name, PartyItem film, bool paces = true)
    {
        public string Name => name;
        public double At, Speed = 1;
        public bool Paused;
        /// <summary>Until when it loads, shows its logo or an advertisement.</summary>
        public long Loads, Logo, Ad, Late = 400;
        /// <summary>The clock of its player runs during the logo, and leaps back when the film begins.</summary>
        public bool Counts;
        public int Seeks, Pauses;
        public double Fastest = 1, Slowest = 1, Stood;
        private long _paced, _clock;
        public readonly PartyWatch Watch = new();
        private readonly PartyMirror _mirror = new();
        private PartyHere? _said;
        public readonly Queue<(long When, Party Party)> In = new();
        public Party? Knows;

        public void Run(long clock, long ms)
        {
            _clock = clock;
            if (clock > _paced) Speed = 1;
            if (clock < Ad) return;
            if (clock < Loads) { Stood += ms; return; }
            if (Paused) { Stood += ms; if (clock < Logo) Logo += ms; return; }
            if (clock < Logo) { if (Counts) At += ms; if (clock + ms >= Logo && Counts) At = 0; return; }
            At += ms * Speed;
        }
        public Seen Now => new(film.App, film.Key, new(true, Paused, (long)At, _clock < Loads || _clock < Ad, Ad: _clock < Ad, Paces: paces && _clock >= Ad), 7_200_000);
        public PartyStep Look(long clock, out PartyHere? says)
        {
            var s = Watch.Step(Knows, name, Now, clock);
            if (s.Do == PartyMove.Pace) { (Speed, _paced) = (1 + s.Rate / 1000.0, clock + 2500); (Fastest, Slowest) = (Math.Max(Fastest, Speed), Math.Min(Slowest, Speed)); }
            if (s.Do is PartyMove.Pause or PartyMove.Play)
            {
                Speed = 1;
                if (!s.Stay && Math.Abs(At - s.At) > 250) { (At, Loads) = (s.At, clock + Late); Seeks++; }
                if (!Paused && s.Do == PartyMove.Pause) Pauses++;
                Paused = s.Do == PartyMove.Pause;
            }
            var here = _mirror.Look(Knows!, name, Now, Watch, clock, null, false, null);
            says = here == _said ? null : here;
            _said = here;
            return s;
        }
    }

    /// <param name="holds">The server is new enough to let a party with a service wait.</param>
    private sealed class Evening(PartyItem film, bool open, bool holds, params Pc[] all)
    {
        public long Clock = 1_000_000;
        public PartyPlay Now = new(film, false, 0, 1_000_000);
        private readonly PartyHold _hold = new();
        public readonly List<string> Told = [];
        private readonly Queue<(long When, Action Do)> _way = new();
        private const long Way = 60;

        private void Tell() { foreach (var a in all) a.In.Enqueue((Clock + Way, new("p", all[0].Name, [.. all.Select(a => a.Name)], [], [], Now, open) { Holds = true, Late = [.. _hold.Late] })); }
        private void Weigh() { if (holds && _hold.Weigh(Now, all.Select(a => a.Name), false, Clock, all[0].Name) is { } next) { Now = next; Tell(); } }
        public void Run(long ms)
        {
            if (all[0].Knows is null) { Tell(); foreach (var a in all) a.Knows = a.In.Dequeue().Party; foreach (var a in all) a.Watch.Step(a.Knows, a.Name, default, Clock); }
            for (var t = 0L; t < ms; t += 50)
            {
                Clock += 50;
                while (_way.TryPeek(out var w) && w.When <= Clock) _way.Dequeue().Do();
                if (Clock % 1000 == 0) Weigh();
                for (var i = 0; i < all.Length; i++)
                {
                    var a = all[i];
                    a.Run(Clock, 50);
                    var heard = false;
                    while (a.In.TryPeek(out var p) && p.When <= Clock) (a.Knows, heard) = (a.In.Dequeue().Party, true);
                    if (!heard && (Clock + i * 200) % 600 != 0) continue;
                    var step = a.Look(Clock, out var says);
                    if (step.Do == PartyMove.Tell) _way.Enqueue((Clock + Way, () => Sync(a.Name, step.At, step.Paused)));
                    if (says is not null) _way.Enqueue((Clock + Way, () => { _hold.Hear(a.Name, says, Clock); Weigh(); }));
                }
            }
        }
        /// <summary>As the server does it.</summary>
        private void Sync(string who, long at, bool paused)
        {
            Told.Add(who);
            if (Now.For is { } waited && !paused && Math.Abs(at - Now.At) <= PartyHold.Near) _hold.GoOn(waited);
            Now = Now with { Paused = paused, At = at, Since = Clock, By = who, For = null };
            Tell();
        }
        public double Apart => all.Max(a => a.At) - all.Min(a => a.At);
    }

    private static PartyItem Of(string app) => new("1", app, app == "twitch" ? "videos/123" : "81000001", "Sample", null, "a");
    private static (Evening E, Pc Host, Pc Guest) Begin(string app = "netflix", bool open = false, bool holds = true, bool paces = true)
    {
        var film = Of(app);
        var (host, guest) = (new Pc("a", film, paces), new Pc("b", film, paces));
        return (new(film, open, holds, host, guest), host, guest);
    }

    /// <summary>What Michael saw: the guest had a longer logo, was behind from then on, and in the end the host was moved.</summary>
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public void A_longer_logo_is_made_up_for_and_the_host_is_never_moved(bool counts, bool open, bool holds)
    {
        var (e, host, guest) = Begin(open: open, holds: holds);
        (host.Loads, guest.Loads) = (e.Clock + 3000, e.Clock + 3500);
        (host.Logo, guest.Logo) = (e.Clock + 5000, e.Clock + 9000);
        (host.Counts, guest.Counts) = (counts, counts);
        e.Run(20_000);
        Assert.Equal(0, host.Seeks);
        Assert.InRange(guest.Seeks, 0, holds && !counts ? 0 : 1); // Nobody misses the beginning.
        e.Run(60_000);
        Assert.InRange(e.Apart, 0, 700);
        var (told, moves, pauses) = (e.Told.Count, guest.Seeks, host.Pauses);
        e.Run(300_000);
        Assert.Equal((told, moves, pauses, 0), (e.Told.Count, guest.Seeks, host.Pauses, host.Seeks)); // From then on nobody is touched.
        Assert.InRange(e.Apart, 0, 700);
    }

    [Fact]
    public void They_begin_together_when_one_loads_longer()
    {
        var (e, host, guest) = Begin();
        guest.Loads = e.Clock + 12_000;
        e.Run(11_000);
        Assert.InRange(host.At, 0, 1500);
        Assert.Equal(e.Now.For, guest.Name);
        e.Run(6000);
        Assert.False(host.Paused || guest.Paused);
        Assert.InRange(e.Apart, 0, 700);
        Assert.Equal((0, 0), (host.Seeks, guest.Seeks));
    }

    [Theory]
    [InlineData("netflix")]
    [InlineData("crunchyroll")]
    [InlineData("disney")]
    [InlineData("hulu")]
    [InlineData("max")]
    [InlineData("prime")]
    [InlineData("appletv")]
    [InlineData("youtube")]
    [InlineData("twitch")]
    public void An_advertisement_that_only_one_gets_is_waited_for(string app)
    {
        var (e, host, guest) = Begin(app);
        e.Run(60_000);
        guest.Ad = e.Clock + 60_000;
        var at = guest.At;
        e.Run(59_000);
        Assert.InRange(host.At, at, at + 1500);
        Assert.True(host.Paused);
        e.Run(4000);
        Assert.False(host.Paused || guest.Paused);
        Assert.InRange(e.Apart, 0, 700);
        // Nor does it matter when it is the host.
        host.Ad = e.Clock + 30_000;
        e.Run(33_000);
        Assert.False(host.Paused || guest.Paused);
        Assert.InRange(e.Apart, 0, 1500);
        Assert.Equal((0, 0), (host.Seeks, guest.Seeks));
        Assert.Empty(e.Told);
    }

    /// <summary>Both have one at the same place, of different lengths.</summary>
    [Fact]
    public void Advertisements_of_different_lengths_end_together()
    {
        var (e, host, guest) = Begin("hulu");
        e.Run(60_000);
        (host.Ad, guest.Ad) = (e.Clock + 30_000, e.Clock + 75_000);
        e.Run(80_000);
        Assert.False(host.Paused || guest.Paused);
        Assert.InRange(e.Apart, 0, 700);
        Assert.Equal((0, 0), (host.Seeks, guest.Seeks));
    }

    [Fact]
    public void Nobody_waits_for_ever()
    {
        var (e, host, guest) = Begin("hulu");
        e.Run(60_000);
        guest.Ad = e.Clock + 400_000;
        var at = host.At;
        e.Run(160_000);
        Assert.False(host.Paused);
        e.Run(250_000);
        Assert.InRange(guest.Seeks, 1, 3); // It goes to where the others are.
        Assert.Equal(0, host.Seeks);
        Assert.True(host.At > at + 200_000);
        e.Run(30_000);
        Assert.InRange(e.Apart, 0, 700);
    }

    /// <summary>A short gap costs the host nothing, and the guest neither a jump nor a pause.</summary>
    [Theory]
    [InlineData(1500)]
    [InlineData(3000)]
    public void A_guest_that_falters_catches_up_unnoticed(long gap)
    {
        var (e, host, guest) = Begin();
        e.Run(60_000);
        var stood = host.Stood;
        guest.Loads = e.Clock + gap;
        e.Run(60_000);
        Assert.InRange(e.Apart, 0, 700);
        Assert.Equal((0, 0, stood), (host.Seeks, host.Pauses, host.Stood));
        Assert.Equal((0, 0), (guest.Seeks, guest.Pauses));
        Assert.InRange(guest.Fastest, 1.03, 1.08);
        e.Run(10_000);
        Assert.Equal(1, guest.Speed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void When_the_host_falters_the_others_stand_still(bool holds)
    {
        var (e, host, guest) = Begin(holds: holds);
        e.Run(60_000);
        host.Loads = e.Clock + 6000;
        e.Run(50_000);
        Assert.InRange(e.Apart, 0, 700);
        Assert.Equal((0, 0), (host.Seeks, guest.Seeks));
    }

    /// <summary>Whose player can't run faster is moved once when it matters, and not every few seconds.</summary>
    [Fact]
    public void One_that_can_not_run_faster_is_moved_once()
    {
        var (e, host, guest) = Begin(paces: false);
        e.Run(60_000);
        guest.Loads = e.Clock + 3000;
        e.Run(60_000);
        Assert.InRange(guest.Seeks, 1, 2);
        Assert.Equal((0, 0), (host.Seeks, host.Pauses));
        Assert.InRange(e.Apart, 0, 1600);
    }

    /// <summary>A place that never takes is not tried every few seconds.</summary>
    [Fact]
    public void The_same_move_is_not_made_over_and_over()
    {
        var film = Of("prime");
        var sync = new PartySync();
        var party = new PartyPlay(film, false, 600_000, 1_000_000);
        var help = new SyncHelp(true, Web: true);
        var moves = Enumerable.Range(1, 1200).Count(i => sync.Step(party, new(true, false, i * 500), 1_000_000 + i * 500, false, help).Do == SyncDo.Play);
        Assert.InRange(moves, 2, 8); // In ten minutes.
    }

    [Theory]
    [InlineData(10_000)]
    [InlineData(300_000)]
    [InlineData(-30_000)]
    public void Where_the_host_goes_the_others_go(double by)
    {
        var (e, host, guest) = Begin();
        e.Run(60_000);
        (host.At, host.Loads) = (host.At + by, e.Clock + 800);
        var at = host.At;
        e.Run(15_000);
        Assert.True(host.At > at + 8000);
        Assert.InRange(e.Apart, 0, 1500);
        Assert.Equal(0, host.Seeks);
        // Paused and on again.
        host.Paused = true;
        e.Run(3000);
        Assert.True(guest.Paused);
        host.Paused = false;
        e.Run(40_000);
        Assert.False(guest.Paused);
        Assert.InRange(e.Apart, 0, 700);
        Assert.Equal(0, host.Seeks);
    }

    /// <summary>When everybody may, a guest leads all the same.</summary>
    [Fact]
    public void Where_a_guest_goes_the_host_goes_when_everybody_may()
    {
        var (e, host, guest) = Begin(open: true);
        e.Run(60_000);
        (guest.At, guest.Loads) = (guest.At + 120_000, e.Clock + 500);
        e.Run(30_000);
        Assert.InRange(e.Apart, 0, 700);
        Assert.True(host.At > 180_000);
        guest.Paused = true;
        e.Run(3000);
        Assert.True(host.Paused);
    }

    /// <summary>Their account has it half-watched, so it opens there for the host, and at another place for the guest.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void It_goes_on_where_the_host_left_it(bool holds)
    {
        var (e, host, guest) = Begin("disney", holds: holds);
        (host.At, guest.At, host.Loads, guest.Loads) = (1_200_000, 400_000, e.Clock + 3000, e.Clock + 6000);
        e.Run(40_000);
        Assert.Equal(0, host.Seeks);
        Assert.True(host.At > 1_215_000);
        Assert.InRange(e.Apart, 0, 700);
    }

    /// <summary>The party paused while somebody had an advertisement, and their film begins by itself after it.</summary>
    [Fact]
    public void A_film_that_begins_by_itself_after_an_advertisement_does_not_end_the_pause()
    {
        var (e, host, guest) = Begin("hulu", open: true, holds: false);
        e.Run(60_000);
        guest.Ad = e.Clock + 20_000;
        e.Run(3000);
        host.Paused = true;
        e.Run(40_000);
        Assert.True(host.Paused && guest.Paused);
    }

    [Fact]
    public void What_is_live_or_short_is_not_waited_for()
    {
        Assert.True(PartyHold.For(Of("twitch")));
        Assert.False(PartyHold.For(Of("twitch") with { Key = "somebody" }));
        Assert.False(PartyHold.Web(Of("twitch") with { Key = "somebody" }));
        Assert.False(PartyHold.For(Of("instagram")));
        Assert.False(PartyHold.For(new("1", PartyItem.Game, "x", "X", null, "a")));
    }
}
