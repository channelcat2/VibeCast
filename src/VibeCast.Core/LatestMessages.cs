namespace VibeCast.Core;

/// <summary>
/// What the party wrote just now, for the card with the reactions. Only the last few minutes of this party belong there. Everything older is in the
/// window with all messages, and what nobody has seen here stays counted as unread until that is opened. Times are of this PC, in milliseconds.
/// </summary>
public sealed class LatestMessages
{
    public const int Most = 3;
    public const long FreshMs = 3 * 60_000;

    private readonly List<(Message Message, long At)> _all = [];
    private readonly HashSet<string> _unread = [];
    private string? _party;

    public int Unread => _unread.Count;

    /// <summary>Nothing of another party stays.</summary>
    public void Enter(string? party)
    {
        if (party == _party) return;
        _party = party;
        _all.Clear();
        _unread.Clear();
    }

    /// <summary>One that arrives now. When it was written is not asked, for the clocks of the PC and the server may differ.</summary>
    public void Take(Message m, long now)
    {
        if (_all.Exists(o => o.Message.Id == m.Id)) return;
        _all.RemoveAll(o => now - o.At > FreshMs);
        _all.Add((m, now));
    }

    /// <summary>What was written before this VibeCast was there to hear it.</summary>
    /// <param name="clock">What time it is for the server now, as in the messages.</param>
    public void Load(IEnumerable<Message> before, long clock, long now) =>
        _all.InsertRange(0, before.Where(m => !_all.Exists(o => o.Message.Id == m.Id)).Select(m => (m, now - Math.Max(0, clock - m.Time))).ToList());

    public void Missed(Message m) => _unread.Add(m.Id);
    public void Read(IEnumerable<Message> seen) { foreach (var m in seen) _unread.Remove(m.Id); }
    public void ReadAll() => _unread.Clear();

    /// <summary>The last ones that are not old yet, the newest at the end.</summary>
    public List<Message> Shown(long now) => [.. _all.Where(o => now - o.At <= FreshMs).TakeLast(Most).Select(o => o.Message)];
}
