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
    /// <summary>It was opened, and the app still plays the one before. It needs a page of its own.</summary>
    Reopen,
    Pause, Play,
    /// <summary>The player should run a little faster or slower for a moment.</summary>
    Pace,
    /// <summary>The party should follow what was done here.</summary>
    Tell,
    /// <summary>The film is over.</summary>
    Next,
    /// <summary>The host opened something, or their app went on by itself, such as to the next episode, and the party should too.</summary>
    Put,
}

/// <param name="Stay">The player is at the right place already.</param>
public readonly record struct PartyStep(PartyMove Do, long At = 0, bool Paused = false, bool Stay = false, int Rate = 0);

/// <summary>Follows what a party has on: opens it here, keeps it in step, and notices when somebody goes their own way or the film is over.</summary>
public sealed class PartyWatch
{
    /// <summary>Between two pages there is no film for a moment.</summary>
    private const long Gone = 1500;
    /// <summary>What the host opens is meant for everybody once it has been on this long, and not only passed by.</summary>
    private const long Meant = 1200;
    /// <summary>Whoever puts a film on waits for it too, and nobody should miss its beginning for that.</summary>
    private const long Loading = 60_000;
    /// <summary>What is shorter than this can be an advertisement before the film.</summary>
    private const long Short = 180_000;

    private readonly PartySync _sync = new();
    private string? _item, _over, _mine, _not;
    private bool _came, _fresh, _leads, _back, _apart;
    /// <summary>The film the party had before this one.</summary>
    private string? _last, _name;
    private bool _again;
    /// <summary>An app that has not let go of the film before by then never will.</summary>
    private const long Changes = 8000;
    private long _at, _length, _here, _missing, _since, _without, _opens;
    /// <summary>What the host has just chosen, which is told to the party before it runs here, and when that was.</summary>
    private (string What, long When)? _chosen;
    /// <summary>The server has it within this time, or it did not arrive.</summary>
    private const long Answer = 4000;
    /// <summary>A film that has not come by then was given up.</summary>
    private const long Comes = 20_000;

    /// <summary>The person here left the party's film. Nothing is opened for them until they come back.</summary>
    public bool Aside { get; private set; }
    /// <summary>They left it themselves, to look around, and may want to go on seeing it small.</summary>
    public bool Browsing { get; private set; }
    /// <summary>The party's film is on here.</summary>
    public bool With => _came && !Aside;

    /// <summary>What is on here is an advertisement, or a film that says it runs and doesn't get anywhere, as during the logo of a service.</summary>
    public bool Ad { get; private set; }
    public bool Stuck { get; private set; }
    private long _still, _stillSince;
    /// <summary>A film that runs moves on within this time.</summary>
    private const long Moves = 900;

    /// <summary>The host here has opened something else, which becomes the party's in a moment.</summary>
    public bool Coming { get; private set; }

    /// <summary>Back to what the others watch.</summary>
    public void Return() => (Aside, Browsing, _item) = (false, false, null);
    /// <summary>VibeCast was away, such as for an update, and the party went on. A host who loads the film again then goes to the others, not they to them.</summary>
    public void Back() => _back = true;
    /// <summary>It can't be watched here.</summary>
    public void Skip() => (Aside, Browsing) = (true, false);
    /// <summary>They have not come along, but want to see it small.</summary>
    public void Browse() => (Aside, Browsing) = (true, true);
    /// <summary>The person here goes to look around, and need not wait until that is noticed.</summary>
    public void Leave() { if (With) (Aside, Browsing) = (true, true); }

    /// <summary>The host here chose this, and the party is being told already. It opens here without being asked to.</summary>
    public void Chose(string app, string key, long clock) => _chosen = ($"{app} {key}", clock);

    /// <param name="clock">The clock of the server.</param>
    /// <param name="small">It is only the small picture, which the server doesn't help.</param>
    public PartyStep Step(Party? party, string me, Seen here, long clock, bool small = false)
    {
        var what = here is { App: { } app, Key: { } key } ? $"{app} {key}" : null;
        Coming = Ad = Stuck = false;
        _apart = party?.Apart == true;
        if (_chosen is { } c && clock - c.When > Comes) _chosen = null;
        if (party?.Now is not { } now)
        {
            // It is off for everybody, so what still runs here is each one's own.
            if (_item is not null) _not = what;
            _back = false;
            (Aside, Browsing, _item, _came, _over) = (false, false, null, false, null);
            if (party is null) (_not, _mine) = (null, null);
            return party?.Host == me ? Mine(what, here, clock) : default;
        }
        var (item, host) = (now.Item, party.Host == me);
        var same = here.Is(item);
        if (item.Id != _item)
        {
            // Somebody who went their own way is asked, not pulled along.
            if (_item is not null) _back = false; // They were here when this one began.
            (_item, _came, _missing, _length, _at, _still, _stillSince) = (item.Id, false, 0, 0, 0, -1, 0);
            _sync.Reset();
            (_last, _name, _again, _opens) = (_name, $"{item.App} {item.Key}", false, clock);
            (_fresh, _leads) = (!same, same && host); // They put on what they see, and may have moved on in it since.
            _not = same ? null : what; // The one before may still be on for a moment.
            if (Aside && !Browsing) Aside = false; // Only the last one could not be watched here.
            if (!same && host && _chosen?.What == $"{item.App} {item.Key}") { (Aside, Browsing) = (false, false); return default; }
            if (!same) return Aside ? default : new(PartyMove.Open, now.Where(clock), now.Paused);
        }
        if (Aside)
        {
            if (host && !same && Mine(what, here, clock) is { Do: PartyMove.Put } other) return other;
            if (!same) return default;
            (Aside, Browsing, _came) = (false, false, false); // They opened it themselves.
            _sync.Reset();
        }
        if (_over == item.Id) return default;
        if (!same)
        {
            if (_came) return Away(party, here, host, clock);
            // Some services make another film of what was chosen, as Netflix does of a series the episode it goes on with. Everybody has to know that one, or nobody is ever in step.
            if (host && here.App == item.App && what is not null && Mine(what, here, clock) is { Do: PartyMove.Put } real) return real;
            if (!_again && clock - _opens > Changes && here.App == item.App && what is not null && (what == _not || what == _last))
            {
                (_again, _opens) = (true, clock);
                return new(PartyMove.Reopen, now.Where(clock), now.Paused);
            }
            if (host && _chosen is null && _fresh && now.Where(clock) > Comes && clock - _opens > Comes && what is null) (Aside, Browsing) = (true, true); // Its host gave it up, and the others have it on.
            return default;
        }
        _missing = 0;
        _chosen = null;
        if (!_came) (_came, _here) = (true, clock);
        if (!here.Player.Ready) return default; // Something live is where it is.

        var busy = here.Player.Busy;
        // Another length is another film: an advertisement began or ended.
        if (Math.Abs(here.Length - _length) > 1000) (_length, busy) = (here.Length, true);
        if (here.Length is > 0 and < Short && now.Where(clock) > here.Length + 5000) busy = Ad = true;
        var web = PartyHold.Web(item);
        Ad |= here.Player.Ad;
        if (here.Player.At != _still || here.Player.Paused || here.Ended) (_still, _stillSince) = (here.Player.At, clock);
        else if (web && !busy && clock - _stillSince > Moves) busy = Stuck = true;
        if (!busy)
        {
            _at = here.Player.At;
            if (here.Ended && clock - _here > 5000) return Over(PartyMove.Next);
            var behind = now.Where(clock) - here.Player.At;
            var tell = now.For is not null ? _leads && Math.Abs(behind) > PartyHold.Near : _leads ? Math.Abs(behind) > 700 || here.Player.Paused != now.Paused : _fresh && !_back && host && !now.Paused && (behind is > 1000 and < Loading || web && behind < -1000 && now.Where(clock) < Loading);
            // Opened by the host it goes on where their account has it, and the others go there.
            tell |= web && _fresh && !_back && host && now.For is not null && behind < -PartyHold.Near && now.Where(clock) < Loading;
            _fresh = _leads = false;
            if (tell) { _sync.Tell(now, here.Player, clock); return new(PartyMove.Tell, here.Player.At, here.Player.Paused); }
        }
        var step = _sync.Step(now, here.Player with { Busy = busy, Ad = Ad }, clock, host || party.Open,
            new(party.Holds && PartyHold.For(item) && !party.Apart, party.Late?.Contains(me) == true, small, now.For == me, web, host && !_back));
        return step.Do switch
        {
            SyncDo.Pause => new(PartyMove.Pause, step.At, true, step.Stay),
            SyncDo.Play => new(PartyMove.Play, step.At, Stay: step.Stay),
            SyncDo.Tell => new(PartyMove.Tell, step.At, step.Paused),
            SyncDo.Pace => new(PartyMove.Pace, Rate: step.Rate),
            _ => default,
        };
    }

    /// <summary>The party's film was on here and is not any more: it is over, or the person here left.</summary>
    private PartyStep Away(Party party, Seen here, bool host, long clock)
    {
        if (host && _chosen is { } c) return Mine(here is { App: { } on, Key: { } id } && c.What == $"{on} {id}" ? c.What : null, here, clock); // The next one is on its way.
        if (_missing == 0) _missing = clock;
        var end = _length > 0 && _at > _length - Math.Min(Short, _length / 10);
        if (end && here.App == party.Now!.Item.App && here.Key is not null)
        {
            if (party.Next() is not null) return Over(PartyMove.Next);
            return host ? Over(PartyMove.Put) : default; // The others wait for the host, whose app does the same.
        }
        if (host && Mine(here is { App: { } app, Key: { } key } ? $"{app} {key}" : null, here, clock) is { Do: PartyMove.Put } other) return other;
        if (clock - _missing < Gone) return default;
        if (end) return Over(PartyMove.Next);
        // The host's next one is about to be the party's, so nobody has gone anywhere.
        if (!host || here.Key is null) (Aside, Browsing) = (true, true);
        return default;
    }

    /// <summary>What the host opens is for everybody, once it runs.</summary>
    private PartyStep Mine(string? what, Seen here, long clock)
    {
        if (_apart) { (_mine, _not) = (null, what); return default; } // Each one's own.
        if (what is null)
        {
            _mine = null;
            if (_without == 0) _without = clock;
            else if (clock - _without > Gone) _not = null; // Opened again it is meant.
            return default;
        }
        _without = 0;
        if (_chosen is { } c && what == c.What && clock - c.When < Answer) return default; // It has been told.
        if (what != _not) _not = null;
        Coming = what != _not && !here.Ended;
        if (what == _not || here.Ended || here.Player.Paused || here.Player.Busy) { _mine = null; return default; }
        if (what != _mine) { (_mine, _since) = (what, clock); return default; }
        if (clock - _since < Meant) return default;
        (_not, _mine, Coming) = (what, null, false);
        return new(PartyMove.Put);
    }

    private PartyStep Over(PartyMove how) { _over = _item; return new(how); }
}
