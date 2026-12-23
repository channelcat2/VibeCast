using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>One place in the order of the players: a person, or with an index above 0 another controller at their PC.</summary>
internal sealed record SeatKey(string Person, int Index);

/// <summary>
/// Who is which player in a party. It stays from one game to the next. While a game runs, nobody's number changes because somebody else goes:
/// their place stays free, and closes up when the next game begins. Whoever comes back later gets it again then.
/// </summary>
internal sealed class Seats
{
    public const int Most = 32, MostAtOne = 8;

    /// <summary>The first is player 1. Also those who have gone since the last game began.</summary>
    public List<SeatKey> Line { get; init; } = [];
    /// <summary>Those whom the host lets only watch.</summary>
    public List<SeatKey> Watch { get; init; } = [];
    /// <summary>Where those were whose place has closed up.</summary>
    public List<Before> Past { get; init; } = [];
    /// <summary>Controllers that are switched off.</summary>
    public List<SeatKey> Off { get; init; } = [];
    public sealed record Before(SeatKey Seat, int At);

    /// <summary>Somebody new is last.</summary>
    public void Add(SeatKey who)
    {
        Off.Remove(who);
        if (!Line.Contains(who) && !Watch.Contains(who) && Line.Count < Most) Line.Add(who);
    }

    /// <summary>A controller other than the first at a PC is off. Its place is kept until the next game begins.</summary>
    public void Rest(SeatKey who) { if (who.Index > 0 && Line.Contains(who) && !Off.Contains(who)) Off.Add(who); }

    /// <summary>Gives somebody this place, and the others move along. Below 0 they only watch.</summary>
    public void Move(SeatKey who, int at)
    {
        Line.Remove(who);
        Watch.Remove(who);
        Past.RemoveAll(p => p.Seat == who);
        if (at < 0) Watch.Add(who); else Line.Insert(Math.Min(at, Line.Count), who);
    }

    /// <summary>A game begins: the places of those who are not there close up, and whoever is back has their old one again.</summary>
    public void Begin(IReadOnlyCollection<string> members)
    {
        bool Here(SeatKey k) => members.Contains(k.Person) && !Off.Contains(k);
        var back = Past.Where(p => Here(p.Seat) && Line.Contains(p.Seat)).OrderBy(p => p.At).ToList();
        foreach (var p in back) { Past.Remove(p); Line.Remove(p.Seat); }
        var gone = Line.Select((k, i) => new Before(k, i)).Where(b => !Here(b.Seat)).ToList();
        foreach (var b in gone)
        {
            Line.Remove(b.Seat);
            // Where they were at first counts, also when they were back only for a moment.
            if (Past.All(p => p.Seat != b.Seat)) Past.Add(b);
        }
        foreach (var p in back) Line.Insert(Math.Min(p.At, Line.Count), p.Seat);
        while (Past.Count > Most) Past.RemoveAt(0);
    }

    public List<PartySeat> Show(IReadOnlyCollection<string> members) =>
        [.. Line.Select((k, i) => new PartySeat(k.Person, k.Index, i)).Concat(Watch.Select(k => new PartySeat(k.Person, k.Index, -1))).Where(s => members.Contains(s.Person))];

    /// <summary>Such as "ab12" or "ab12/1".</summary>
    public static SeatKey? Read(string? id)
    {
        if (id is null) return null;
        var cut = id.IndexOf('/');
        return cut < 0 ? new(id, 0) : int.TryParse(id.AsSpan(cut + 1), out var n) && n is >= 0 and < MostAtOne ? new(id[..cut], n) : null;
    }
}
