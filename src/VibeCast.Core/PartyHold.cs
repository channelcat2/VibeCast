namespace VibeCast.Core;

/// <summary>
/// Lets a party wait for those whose film loads, and lets it go on once they are there. The server asks it, for it hears how it goes for each.
/// Without it the party ran on, and whoever had fallen behind jumped after it. On a slow line that jump took so long to load that they were
/// behind again, and so on: one PC played while the other stood still. Times are in milliseconds, of the clock of the server.
/// </summary>
public sealed class PartyHold
{
    /// <summary>Only films that VibeCast plays itself. A streaming service shows advertisements, and those of one are not for all.</summary>
    public static bool For(PartyItem? item) => item?.App == PartyPlaces.Plex;

    /// <summary>The party waits for nobody longer than this at once.</summary>
    public const long Most = 25_000;
    /// <summary>Whoever is behind by more than this has to go there. For less, the others wait, which costs far less than to load a place.</summary>
    public const long Near = 5000;
    /// <summary>So close together nobody notices.</summary>
    public const long Slack = 700;
    /// <summary>Whoever the party no longer waited for has kept up this long, so it does again.</summary>
    private const long Steady = 20_000;
    /// <summary>It goes back a little at most this often.</summary>
    private const long Between = 8000;
    /// <summary>Whoever comes to a film that is on for longer than this finds their own way to the others.</summary>
    private const long Beginning = 60_000;

    private string? _item;
    private long _began, _since, _back;
    private readonly Dictionary<string, (PartyHere Here, long When)> _heard = [];
    private readonly HashSet<string> _there = [];
    private readonly Dictionary<string, long> _kept = [];
    private readonly HashSet<string> _late = [];

    /// <summary>For whom it doesn't wait, because it did for long enough, or because they came later.</summary>
    public IReadOnlyCollection<string> Late => _late;

    public void Hear(string who, PartyHere here, long clock) => _heard[who] = (here, clock);
    public void Forget(string who) { _heard.Remove(who); _there.Remove(who); _kept.Remove(who); _late.Remove(who); }

    /// <summary>Somebody made it go on although it waited, so it goes on without those who load.</summary>
    public void GoOn(string waited) => _late.UnionWith(waited.Split(' '));

    /// <summary>What the party has on from now on, or null when that stays as it is.</summary>
    /// <param name="there">Those in it who are connected.</param>
    public PartyPlay? Weigh(PartyPlay? now, IEnumerable<string> there, bool apart, long clock)
    {
        if (now?.Item.Id != _item)
        {
            (_item, _began, _since, _back) = (now?.Item.Id, clock, clock, clock);
            _there.Clear(); _kept.Clear(); _late.Clear();
        }
        if (now is null || !For(now.Item)) return null;
        if (apart) return now.For is null ? null : now with { Paused = false, For = null, Since = clock };
        List<string> loads = [];
        long behind = 0;
        foreach (var who in there)
        {
            if (!_heard.TryGetValue(who, out var h)) continue; // Their VibeCast is too old to say.
            var known = h.Here.Item == now.Item.Id;
            if (!known || h.Here.Behind is null && h.Here.Is is PartyIs.Loading or PartyIs.Buffering)
            {
                _kept.Remove(who);
                if (!_there.Contains(who) && clock - _began > Beginning) _late.Add(who);
                if (!_late.Contains(who)) loads.Add(who);
                continue;
            }
            if (h.Here.Behind is not { } by) continue; // They look at something else, or can't say.
            _there.Add(who);
            if (Math.Abs(by) > Slack) _kept.Remove(who);
            else if (_kept.TryAdd(who, clock) || clock - _kept[who] < Steady) { }
            else _late.Remove(who);
            // What was said before the party went somewhere else is about where it was then.
            if (h.When > now.Since && by <= Near) behind = Math.Max(behind, by);
        }
        if (now.For is not null)
        {
            var on = string.Join(' ', loads);
            if (loads.Count > 0 && clock - _since < Most) return on == now.For ? null : now with { For = on };
            _late.UnionWith(loads);
            _back = clock;
            return now with { Paused = false, For = null, At = Math.Max(0, now.At - behind), Since = clock };
        }
        if (now.Paused) return null; // Somebody wanted that.
        if (loads.Count > 0)
        {
            _since = clock;
            return now with { Paused = true, For = string.Join(' ', loads), At = now.Where(clock), Since = clock };
        }
        if (behind <= Slack || clock - _back < Between || clock - now.Since < 3000) return null;
        // Those who are ahead stand still for a moment, and nobody has to load anything.
        _back = clock;
        return now with { At = Math.Max(0, now.Where(clock) - behind), Since = clock };
    }
}
