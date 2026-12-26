namespace VibeCast.Core;

/// <summary>Which presses are worth measuring: the first one after a while without any, and one soon after that, to compare it with.</summary>
public sealed class Rests
{
    /// <summary>So long without a press is a rest.</summary>
    public const int RestMs = 10_000;
    /// <summary>How long one is measured, and how long after it began the next one may be the one to compare with.</summary>
    public const int LastsMs = 2000, AgainMs = 2500;

    private long _last = long.MinValue / 2, _first = long.MinValue / 2;
    private bool _compared = true;

    /// <summary>A press, at a time in milliseconds.</summary>
    /// <returns>How long there was none before it when it is to be measured, which is short for the one to compare with. Null for all others.</returns>
    public long? Press(long now)
    {
        var rest = now - _last;
        var known = _last > long.MinValue / 2;
        _last = now;
        if (!known) return null; // The first one of all has everything still to load.
        if (rest >= RestMs) { (_first, _compared) = (now, false); return rest; }
        if (_compared || now - _first < AgainMs) return null;
        _compared = true;
        return rest;
    }
}
