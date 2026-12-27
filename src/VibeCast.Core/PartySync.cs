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

/// <param name="Stay">The player is where it should be. Going there once more would only make it load.</param>
public readonly record struct SyncStep(SyncDo Do, long At = 0, bool Paused = false, bool Stay = false);

/// <summary>How the server helps to keep a player in step.</summary>
/// <param name="Waits">The party stands still while somebody's film loads.</param>
/// <param name="Late">But not for this one.</param>
/// <param name="Last">Nobody else is waited for now.</param>
/// <param name="Alone">Nor does it go back for this one, who only sees it small.</param>
public readonly record struct SyncHelp(bool Waits = false, bool Late = false, bool Alone = false, bool Last = false);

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
    /// <summary>The party waits, and this one stands still for that.</summary>
    private bool _rests;
    /// <summary>When it stopped loading, while the party waits.</summary>
    private long _came;
    /// <summary>What was told from here and has not come back yet, the oldest first.</summary>
    private readonly List<PartyPlay> _told = [];
    /// <summary>Where the player went while it was busy, and when that was seen.</summary>
    private (long At, long Time)? _went;

    /// <summary>Another film, or this one was opened again.</summary>
    public void Reset()
    {
        (_seen, _known, _wasBusy, _quiet, _moved, _measure, _went, _waits, _again, _rests, _came) = (null, false, false, 0, long.MinValue / 2, false, null, false, false, false, 0);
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
    public SyncStep Step(PartyPlay party, PlayerNow here, long clock, bool may, SyncHelp help = default)
    {
        if (!here.Ready) { _known = false; return default; }
        if (here.Busy)
        {
            // An advertisement has places of its own, so whether somebody went there shows when it is over.
            (_wasBusy, _came) = (true, 0);
            if (_known && Jumped(here.At - _lastAt, clock - _lastTime))
            {
                // Some load a new place only when they go on, so while it is paused nobody waits for that.
                if (may && here is { Goes: true, Paused: true }) return Tell(party, here, clock);
                _went = (here.At, clock);
            }
            return default;
        }
        if (_came == 0) _came = clock;
        var (lastAt, lastTime, known) = (_lastAt, _lastTime, _known);
        (_lastAt, _lastTime, _known) = (here.At, clock, true);
        var went = _went is { } w && here.At >= w.At - slack && here.At <= w.At + clock - w.Time + slack;
        _went = null;
        if (_told.Count > 0 && clock - _told[^1].Since > Answer) { _told.Clear(); _seen = party; if (may) return Tell(party, here, clock); }
        if (help.Waits && party.For is not null)
        {
            // What was told from here is still on its way, and what the server says is older.
            if (_told.Count > 0 && party.Since < _told[^1].Since) return default;
            _told.Clear();
            (_seen, _wasBusy, _waits, _again) = (party, false, false, false);
            return Rest(party, here, clock, may, help.Last, known && (went || Jumped(here.At - lastAt, clock - lastTime)));
        }
        _rests = false;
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
            if (help.Waits) return Catch(party, here, clock, help);
            return here.Paused != party.Paused || Math.Abs(here.At - goal) > (party.Paused ? 300 : slack) ? Follow(party, clock) : default;
        }
        if (_waits)
        {
            if (here.Paused ? goal < here.At - (help.Waits ? 300 : 100) : clock < _quiet) return default;
            _waits = _wasBusy = false;
            if (here.Paused) { (_quiet, _known) = (clock + Settle, false); return new(SyncDo.Play, here.At, Stay: true); }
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
            if (!may) return help.Waits ? Catch(party, here, clock, help, true) : Follow(party, clock);
            return Tell(party, here, clock);
        }
        if (help.Waits) return Catch(party, here, clock, help, soon);
        if (here.Paused != party.Paused) return Follow(party, clock);
        var ahead = here.At - goal;
        if (Math.Abs(ahead) <= slack) _again = false;
        else if (!may && !party.Paused && ahead is > 0 and <= MostWait) return Wait(here, clock);
        else if (soon || clock - _moved > Between) return Follow(party, clock);
        return default;
    }

    /// <summary>Stands still where it is until the others are there.</summary>
    private SyncStep Wait(PlayerNow here, long clock)
    {
        (_waits, _quiet, _known) = (true, clock + Settle, false);
        return here.Paused ? default : new(SyncDo.Pause, here.At, true, true);
    }

    /// <summary>The party waits for somebody, which may be this one.</summary>
    private SyncStep Rest(PartyPlay party, PlayerNow here, long clock, bool may, bool last, bool jumped)
    {
        // The person here went somewhere else, which the others may be waiting for, or made it go on although it stood still.
        if (may && (jumped || _rests && !here.Paused)) { _rests = false; return Tell(party, here with { Paused = false }, clock); }
        if (Math.Abs(here.At - party.At) > MostWait)
        {
            // It loads while it runs. Paused, it would only begin to when the others go on.
            if (clock < _quiet) return default;
            (_rests, _quiet, _moved, _known, _there) = (false, clock + Settle, clock, false, false);
            return new(SyncDo.Play, party.At);
        }
        if (here.Paused) { _rests = true; return default; }
        // One that was waited for gets the time until the others have heard that it is there, so that it needn't stop once more.
        if (last && clock < _came + Settle && clock - _came >= 0 && _came >= party.Since) return default;
        return clock < _quiet ? default : new(SyncDo.Pause, here.At, true, true);
    }

    /// <summary>The way back to the others with a server that helps: who is a little ahead waits, for who is a little behind the others do, and only what is far off is loaded.</summary>
    private SyncStep Catch(PartyPlay party, PlayerNow here, long clock, SyncHelp help, bool soon = false)
    {
        var ahead = here.At - party.Where(clock);
        if (party.Paused)
        {
            if (Math.Abs(ahead) > 2000) return clock < _quiet ? default : Follow(party, clock);
            if (here.Paused) return default;
            (_quiet, _known) = (clock + Settle, false);
            return new(SyncDo.Pause, here.At, true, true);
        }
        if (ahead <= MostWait && ahead > (here.Paused ? 300 : slack)) return Wait(here, clock);
        if (Math.Abs(ahead) <= slack || ahead is < 0 and >= -MostWait && !help.Alone)
        {
            _again = false;
            if (!here.Paused) return default;
            (_quiet, _known) = (clock + Settle, false);
            return new(SyncDo.Play, here.At, Stay: true);
        }
        if (!soon && here.Paused == party.Paused && clock - _moved <= Between && party == _followed) return default;
        // The others wait while it loads, so it goes to where they are. Without that, it aims ahead by what loading takes.
        _followed = party;
        var step = Follow(party, clock);
        if (help is { Late: false, Alone: false }) { _measure = false; return step with { At = party.Where(clock) }; }
        return step;
    }
    /// <summary>What it was last moved for.</summary>
    private PartyPlay? _followed;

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
