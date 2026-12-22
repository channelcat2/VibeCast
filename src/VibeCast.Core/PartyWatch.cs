namespace VibeCast.Core;

/// <summary>What is on the screen here right now.</summary>
/// <param name="App">Such as "youtube" or "plex", or null when no film is on.</param>
/// <param name="Key">What a party calls that film, or null when it can't be watched together.</param>
/// <param name="Length">In milliseconds, or 0 while it is not known and for something live.</param>
public readonly record struct Seen(string? App, string? Key, PlayerNow Player, long Length = 0, bool Ended = false)
{
    public bool Is(PartyItem item) => App == item.App && Key == item.Key;
}

public enum PartyMove
{
    Nothing,
    /// <summary>The party's film has to be opened, at this place.</summary>
    Open,
    Pause, Play,
    /// <summary>The party should follow what was done here.</summary>
    Tell,
    /// <summary>The film is over.</summary>
    Next,
    /// <summary>The app went on by itself, such as to the next episode, and the party should too.</summary>
    Put,
}

public readonly record struct PartyStep(PartyMove Do, long At = 0, bool Paused = false);

/// <summary>Follows what a party has on: opens it here, keeps it in step, and notices when somebody goes their own way or the film is over.</summary>
public sealed class PartyWatch
{
    /// <summary>Between two pages there is no film for a moment.</summary>
    private const long Gone = 3000;
    /// <summary>Whoever puts a film on waits for it too, and nobody should miss its beginning for that.</summary>
    private const long Loading = 60_000;
    /// <summary>What is shorter than this can be an advertisement before the film.</summary>
    private const long Short = 180_000;

    private readonly PartySync _sync = new();
    private string? _item, _over;
    private bool _came, _fresh;
    private long _at, _length, _here, _missing;

    /// <summary>The person here left the party's film. Nothing is opened for them until they come back.</summary>
    public bool Aside { get; private set; }
    /// <summary>The party's film is on here.</summary>
    public bool With => _came && !Aside;

    /// <summary>Back to what the others watch.</summary>
    public void Return() => (Aside, _item) = (false, null);
    /// <summary>It can't be watched here.</summary>
    public void Skip() => Aside = true;

    /// <param name="clock">The clock of the server.</param>
    public PartyStep Step(Party? party, string me, Seen here, long clock)
    {
        if (party?.Now is not { } now) { (Aside, _item, _came, _over) = (false, null, false, null); return default; }
        var (item, host) = (now.Item, party.Host == me);
        var same = here.Is(item);
        if (item.Id != _item)
        {
            // Somebody who went their own way is asked, not pulled along.
            (_item, _came, _missing, _length, _at) = (item.Id, false, 0, 0, 0);
            _sync.Reset();
            _fresh = !same;
            if (!same) return Aside ? default : new(PartyMove.Open, now.Where(clock), now.Paused);
        }
        if (Aside)
        {
            if (!same || !here.Player.Ready) return default;
            (Aside, _came) = (false, false); // They opened it themselves.
            _sync.Reset();
        }
        if (_over == item.Id) return default;
        if (!same) return _came ? Away(party, here, host, clock) : default;
        _missing = 0;
        if (!here.Player.Ready) return default;
        if (!_came) (_came, _here) = (true, clock);

        var busy = here.Player.Busy;
        // Another length is another film: an advertisement began or ended.
        if (Math.Abs(here.Length - _length) > 1000) (_length, busy) = (here.Length, true);
        if (here.Length is > 0 and < Short && now.Where(clock) > here.Length + 5000) busy = true;
        if (!busy)
        {
            _at = here.Player.At;
            if (here.Ended && clock - _here > 5000) return Over(PartyMove.Next);
            if (_fresh)
            {
                _fresh = false;
                if (host && !now.Paused && now.Where(clock) - here.Player.At is > 1000 and < Loading) return new(PartyMove.Tell, here.Player.At, here.Player.Paused);
            }
        }
        var step = _sync.Step(now, here.Player with { Busy = busy }, clock, host || party.Open);
        return step.Do switch
        {
            SyncDo.Pause => new(PartyMove.Pause, step.At, true),
            SyncDo.Play => new(PartyMove.Play, step.At),
            SyncDo.Tell => new(PartyMove.Tell, step.At, step.Paused),
            _ => default,
        };
    }

    /// <summary>The party's film was on here and is not any more: it is over, or the person here left.</summary>
    private PartyStep Away(Party party, Seen here, bool host, long clock)
    {
        if (_missing == 0) _missing = clock;
        var end = _length > 0 && _at > _length - Math.Min(Short, _length / 10);
        if (end && here.App == party.Now!.Item.App && here.Key is not null)
        {
            if (party.Queue.Count > 0) return Over(PartyMove.Next);
            return host ? Over(PartyMove.Put) : default; // The others wait for the host, whose app does the same.
        }
        if (clock - _missing < Gone) return default;
        if (end) return Over(PartyMove.Next);
        Aside = true;
        return default;
    }

    private PartyStep Over(PartyMove how) { _over = _item; return new(how); }
}
