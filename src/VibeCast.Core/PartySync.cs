namespace VibeCast.Core;

/// <summary>How a player is right now.</summary>
/// <param name="Busy">It loads, or shows an advertisement, so where it is means nothing.</param>
/// <param name="Goes">It is busy because it goes to a place, and says that place already.</param>
public readonly record struct PlayerNow(bool Ready, bool Paused, long At, bool Busy = false, bool Goes = false);

public enum SyncDo
{
    Nothing,
    /// <summary>The player should pause, and be at this place.</summary>
    Pause,
    /// <summary>The player should run from this place.</summary>
    Play,
    /// <summary>The person here paused, went on or moved in the film, and the party should follow.</summary>
    Tell,
}

public readonly record struct SyncStep(SyncDo Do, long At = 0, bool Paused = false);

/// <summary>
/// Keeps one player where the party is. Asked a few times a second, it says what to do. It tells apart what the person here did, which everybody
/// follows, and a player that only fell behind, which catches up. Times are in milliseconds.
/// </summary>
/// <param name="slack">A player this far off is left alone, because every correction can be seen and heard.</param>
public sealed class PartySync(long slack = 700)
{
    /// <summary>More than this in one go is a person who moved, not a player that hangs.</summary>
    private const long Jump = 2500;
    /// <summary>A player takes this long to do what it was told.</summary>
    private const long Settle = 1500;
    /// <summary>What was told from here comes back from the server within this time, or it did not arrive.</summary>
    private const long Answer = 4000;
    /// <summary>One that can't keep up is not moved again and again.</summary>
    private const long Between = 8000;

    private PartyPlay? _seen;
    /// <summary>The longest that a place may take to load and still be aimed ahead for.</summary>
    private const long MostLate = 12_000;
    /// <summary>One that is ahead by no more than this waits for the others, which costs less than to load a place again.</summary>
    private const long MostWait = 5000;

    private long _lastAt, _lastTime, _quiet, _moved = long.MinValue / 2, _late;
    private bool _known, _wasBusy, _measure, _there;
    /// <summary>It stands still until the others are where it is.</summary>
    private bool _waits;
    /// <summary>It was moved a second time at once, because loading took much longer than expected.</summary>
    private bool _again;
    /// <summary>What was told from here and has not come back yet, the oldest first.</summary>
    private readonly List<PartyPlay> _told = [];
    /// <summary>Where the player went while it was busy, and when that was seen.</summary>
    private (long At, long Time)? _went;

    /// <summary>Another film, or this one was opened again.</summary>
    public void Reset()
    {
        (_seen, _known, _wasBusy, _quiet, _moved, _measure, _went, _waits, _again) = (null, false, false, 0, long.MinValue / 2, false, null, false, false);
        _told.Clear();
    }

    /// <summary>The party is told how it is here. Until it knows, that counts here, so that nothing is taken back that was only just done.</summary>
    public SyncStep Tell(PartyPlay party, PlayerNow here, long clock)
    {
        _told.Add(party with { Paused = here.Paused, At = here.At, Since = clock });
        (_quiet, _measure, _known, _lastAt, _lastTime, _went) = (0, false, true, here.At, clock, null);
        return new(SyncDo.Tell, here.At, here.Paused);
    }

    /// <param name="clock">The clock of the server.</param>
    /// <param name="may">The person here may pause and move for everybody. If not, what they do is taken back.</param>
    public SyncStep Step(PartyPlay party, PlayerNow here, long clock, bool may)
    {
        if (!here.Ready) { _known = false; return default; }
        if (here.Busy)
        {
            // An advertisement has places of its own, so whether somebody went there shows when it is over.
            _wasBusy = true;
            if (_known && Jumped(here.At - _lastAt, clock - _lastTime))
            {
                // Some load a new place only when they go on, so while it is paused nobody waits for that.
                if (may && here is { Goes: true, Paused: true }) return Tell(party, here, clock);
                _went = (here.At, clock);
            }
            return default;
        }
        var (lastAt, lastTime, known) = (_lastAt, _lastTime, _known);
        (_lastAt, _lastTime, _known) = (here.At, clock, true);
        var went = _went is { } w && here.At >= w.At - slack && here.At <= w.At + clock - w.Time + slack;
        _went = null;
        if (_told.Count > 0 && clock - _told[^1].Since > Answer) { _told.Clear(); _seen = party; if (may) return Tell(party, here, clock); }
        if (party != _seen)
        {
            _seen = party;
            var mine = _told.FindIndex(t => t.At == party.At && t.Paused == party.Paused);
            if (mine >= 0) _told.RemoveRange(0, mine + 1); // They may have gone on from there already, which is told below.
            else _told.Clear();
            if (mine < 0) return Other();
        }
        if (_told.Count > 0) party = _told[^1];
        var goal = party.Where(clock);

        SyncStep Other()
        {
            // Somebody else did something.
            var goal = party.Where(clock);
            _wasBusy = _waits = _again = false;
            return here.Paused != party.Paused || Math.Abs(here.At - goal) > (party.Paused ? 300 : slack) ? Follow(party, clock) : default;
        }
        if (_waits)
        {
            if (here.Paused ? goal < here.At - 100 : clock < _quiet) return default;
            _waits = _wasBusy = false;
            if (here.Paused) { (_quiet, _known) = (clock + Settle, false); return new(SyncDo.Play, here.At); }
        }
        if (clock < _quiet)
        {
            // Once it is where it was sent, it is the person who moves it.
            if (may && _there && known && Jumped(here.At - lastAt, clock - lastTime)) return Tell(party, here, clock);
            _there |= Math.Abs(here.At - goal) <= slack;
            return default;
        }
        var soon = false;
        if (_measure && !here.Paused)
        {
            // How much later than meant it went on after the last move. The next one aims ahead by that.
            // A place that takes many seconds to load needs all of that at once, or it stays behind for good.
            _measure = false;
            var gap = goal - here.At;
            _late = Math.Clamp(_late + (Math.Abs(gap) > Jump ? gap : gap / 2), 0, MostLate);
            soon = gap > Jump && !_again;
            _again |= soon;
        }
        // While it loads it may stand still, but it doesn't get anywhere else by itself. Whoever jumps to a new place waits for it to load too.
        var moved = here.At - lastAt;
        var jumped = known && (went || Jumped(moved, clock - lastTime));
        var acted = jumped || _wasBusy && may && known && party.Paused && !here.Paused
            || !_wasBusy && (here.Paused != party.Paused || known && Math.Abs(moved - (here.Paused ? 0 : clock - lastTime)) > Jump);
        _wasBusy = false;
        if (acted)
        {
            if (!may) return Follow(party, clock);
            return Tell(party, here, clock);
        }
        if (here.Paused != party.Paused) return Follow(party, clock);
        var ahead = here.At - goal;
        if (Math.Abs(ahead) <= slack) _again = false;
        else if (!may && !party.Paused && ahead is > 0 and <= MostWait)
        {
            (_waits, _quiet, _known) = (true, clock + Settle, false);
            return new(SyncDo.Pause, here.At, true);
        }
        else if (soon || clock - _moved > Between) return Follow(party, clock);
        return default;
    }

    private static bool Jumped(long moved, long time) => moved < -Jump || moved > time + Jump;

    private SyncStep Follow(PartyPlay party, long clock)
    {
        (_quiet, _moved, _known, _measure, _there, _waits) = (clock + Settle, clock, false, !party.Paused, false, false);
        return party.Paused ? new(SyncDo.Pause, party.At, true) : new(SyncDo.Play, party.Where(clock) + _late);
    }
}

/// <summary>What the clock of the server shows, from messages that went there and back.</summary>
public sealed class FarClock
{
    private readonly List<(long Trip, long Off)> _last = [];
    public bool Known => _last.Count > 0;

    /// <summary>The fastest of the last ones is the most exact, because its way took the least time.</summary>
    public void Take(long sent, long far, long now)
    {
        if (now < sent) return;
        _last.Add((now - sent, far - (sent + now) / 2));
        if (_last.Count > 12) _last.RemoveAt(0);
    }

    public void Clear() => _last.Clear();
    public long At(long now) => now + (_last.Count == 0 ? 0 : _last.MinBy(l => l.Trip).Off);
}
