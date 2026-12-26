namespace VibeCast.Core;

/// <summary>Says when the presses of a remote are worth a line in the log: the first by each way after a connection, and the first after a long rest. Knows nothing of which button it was.</summary>
public sealed class PressLog
{
    private const long RestMs = 120000, UseMs = 90000;
    private readonly Dictionary<string, long> _last = [];
    private long _connected = -1, _pressed = -1;

    /// <summary>A press came since the connection.</summary>
    public bool Any { get; private set; }

    /// <summary>Somebody has the remote in hand: a press came not long ago, also before the last connection. A remote only goes to sleep after half an hour without one.</summary>
    public bool InUse(long now) => _pressed >= 0 && now - _pressed < UseMs;

    public void Connected(long now) { (_connected, Any) = (now, false); _last.Clear(); }

    /// <returns>The line for the log, or null.</returns>
    public string? Came(string by, long now)
    {
        Any = true;
        _pressed = now;
        var before = _last.TryGetValue(by, out var at) ? at : -1;
        _last[by] = now;
        if (before >= 0) return now - before < RestMs ? null : FormattableString.Invariant($"a press by way of {by}, after {(now - before) / 1000} s without");
        return _connected < 0 ? $"the first press by way of {by}" : FormattableString.Invariant($"the first press by way of {by}, {(now - _connected) / 1000.0:0.0} s after the connection");
    }
}
