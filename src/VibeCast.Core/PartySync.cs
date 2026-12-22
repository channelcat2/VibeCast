namespace VibeCast.Core;

/// <summary>How a player is right now.</summary>
/// <param name="Busy">It loads, or shows an advertisement, so where it is means nothing.</param>
public readonly record struct PlayerNow(bool Ready, bool Paused, long At, bool Busy = false);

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
    /// <summary>One that can't keep up is not moved again and again.</summary>
    private const long Between = 8000;

    private PartyPlay? _seen;
    private long _lastAt, _lastTime, _quiet, _moved = long.MinValue / 2, _late;
    private bool _known, _wasBusy, _measure;

    /// <summary>Another film, or this one was opened again.</summary>
    public void Reset() => (_seen, _known, _wasBusy, _quiet, _moved, _measure) = (null, false, false, 0, long.MinValue / 2, false);

    /// <param name="clock">The clock of the server.</param>
    /// <param name="may">The person here may pause and move for everybody. If not, what they do is taken back.</param>
    public SyncStep Step(PartyPlay party, PlayerNow here, long clock, bool may)
    {
        if (!here.Ready) { _known = false; return default; }
        if (here.Busy) { _wasBusy = true; return default; }
        var (lastAt, lastTime, known) = (_lastAt, _lastTime, _known);
        (_lastAt, _lastTime, _known) = (here.At, clock, true);
        var goal = party.Where(clock);
        if (party != _seen)
        {
            // Somebody else did something, or it is what was told from here and all is well already.
            _seen = party;
            _wasBusy = false;
            return here.Paused != party.Paused || Math.Abs(here.At - goal) > (party.Paused ? 300 : slack) ? Follow(party, clock) : default;
        }
        if (clock < _quiet) return default;
        if (_measure && !here.Paused)
        {
            // How much later than meant it went on after the last move. The next one aims ahead by that.
            _measure = false;
            _late = Math.Clamp(_late + (goal - here.At) / 2, 0, 3000);
        }
        // While it loads it may stand still, but it doesn't get anywhere else by itself. Whoever jumps to a new place waits for it to load too.
        var moved = here.At - lastAt;
        var jumped = known && (moved < -Jump || moved > clock - lastTime + Jump);
        var acted = jumped || !_wasBusy && (here.Paused != party.Paused || known && Math.Abs(moved - (here.Paused ? 0 : clock - lastTime)) > Jump);
        _wasBusy = false;
        if (acted)
        {
            if (!may) return Follow(party, clock);
            _quiet = clock + 2 * Settle;
            return new(SyncDo.Tell, here.At, here.Paused);
        }
        if (here.Paused != party.Paused) return Follow(party, clock);
        return Math.Abs(here.At - goal) > slack && clock - _moved > Between ? Follow(party, clock) : default;
    }

    private SyncStep Follow(PartyPlay party, long clock)
    {
        (_quiet, _moved, _known, _measure) = (clock + Settle, clock, false, !party.Paused);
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
