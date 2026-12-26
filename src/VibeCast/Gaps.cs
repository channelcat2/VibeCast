namespace VibeCast;

/// <summary>How evenly something came.</summary>
public sealed class Gaps
{
    private double _last, _longest, _at;
    private int _count;

    /// <param name="now">In milliseconds since the beginning, which counts as the first.</param>
    public void Add(double now)
    {
        Until(now);
        (_last, _count) = (now, _count + 1);
    }

    public bool Empty => _count == 0;
    /// <summary>It is counted from this moment on.</summary>
    public void From(double now) => _last = now;

    /// <summary>Nothing came until now, and nobody waits any longer.</summary>
    public void Until(double now) { if (now - _last > _longest) (_longest, _at) = (now - _last, _last); }

    public override string ToString() => FormattableString.Invariant($"{_count} pictures, longest pause {_longest:0} ms after {_at:0} ms");
}
