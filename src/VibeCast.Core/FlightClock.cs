namespace VibeCast.Core;

/// <summary>
/// The time at which aircraft are shown. It goes on from picture to picture. After the picture stood still, as under a menu, it goes on from where it was,
/// or everything would leap ahead by as much as was flown meanwhile. It makes up for that so slowly that nobody sees it.
/// </summary>
public sealed class FlightClock
{
    /// <summary>Somebody who looks again after longer than this sees where everything is by then.</summary>
    public static readonly TimeSpan Most = TimeSpan.FromMinutes(3);
    private DateTime _at;

    /// <summary>The time in the picture while it is that late outside.</summary>
    public DateTime At(DateTime now) => (now - _at).Duration() > Most ? now : _at;

    /// <summary>So many seconds further. True when it had to leap, which the first one is not.</summary>
    public bool Go(double gone, DateTime now)
    {
        // Not simply the time there is, or everything would tremble: when somebody gets to ask for it is a matter of chance.
        var first = _at == default;
        _at += TimeSpan.FromSeconds(gone);
        var off = (now - _at).TotalSeconds;
        if (Math.Abs(off) > Most.TotalSeconds) { _at = now; return !first; }
        // A few seconds are made up for more gently than a minute.
        var most = gone * (0.06 + 0.04 * Math.Clamp((Math.Abs(off) - 5) / 25, 0, 1));
        _at += TimeSpan.FromSeconds(Math.Clamp(off * (1 - Math.Exp(-gone * 0.7)), -most, most));
        return false;
    }
}
