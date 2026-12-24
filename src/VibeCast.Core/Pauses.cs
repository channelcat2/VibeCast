namespace VibeCast.Core;

/// <summary>
/// Leaves a service alone while it doesn't answer. After a few failures in a row nothing is asked for half a minute, then once, and each time that fails
/// again the pause is twice as long, up to a quarter of an hour.
/// </summary>
/// <param name="clock">The time in milliseconds.</param>
public sealed class Pauses(Func<long>? clock = null)
{
    private const int Few = 3;
    private readonly Func<long> _clock = clock ?? (() => Environment.TickCount64);
    private readonly Lock _gate = new();
    private long _until;
    private int _failed, _pauses;

    /// <summary>Nothing should be asked now.</summary>
    public bool Now { get { lock (_gate) return _clock() < _until; } }

    /// <summary>How it went. What was asked before a pause and fails during it counts no more.</summary>
    public void Say(bool good)
    {
        lock (_gate)
        {
            if (good) { (_failed, _pauses, _until) = (0, 0, 0); return; }
            if (_clock() < _until || ++_failed < Few) return;
            _until = _clock() + Math.Min(900_000, 30_000L << Math.Min(_pauses++, 6));
            _failed = Few - 1;
        }
    }
}
