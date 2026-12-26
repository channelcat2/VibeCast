namespace VibeCast.Core;

/// <summary>
/// How evenly pictures came while something moved. A page on which nothing changes is asked for only some 64 pictures a second, by an ordinary timer of Windows,
/// so what comes in between two movements says nothing.
/// </summary>
public sealed class Motion
{
    private double _last, _longest, _at, _lasted;
    private int _count;
    private bool _moving;

    /// <param name="now">In milliseconds since the beginning.</param>
    /// <param name="moving">Whether something moves from this picture on, so that the next one is awaited.</param>
    public void Add(double now, bool moving)
    {
        if (_moving)
        {
            var gap = now - _last;
            _lasted += gap;
            _count++;
            if (gap > _longest) (_longest, _at) = (gap, _last);
        }
        (_last, _moving) = (now, moving);
    }

    public override string ToString() => _count == 0 ? "nothing moved" : FormattableString.Invariant($"in {_lasted:0} ms of movement {_count} pictures, {_count * 1000 / _lasted:0} a second, longest pause {_longest:0} ms after {_at:0} ms");
}
