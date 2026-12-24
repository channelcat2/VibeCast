namespace VibeCast.Core;

/// <summary>How long nobody has touched anything and nothing has played. Times are milliseconds of one clock.</summary>
public sealed class IdleTime(long now)
{
    private long _since = now;

    /// <summary>It counts from here on, such as after the PC woke up.</summary>
    public void Restart(long at) => _since = Math.Max(_since, at);

    /// <summary>True once it has been so long. What plays keeps the time from running, and so it begins when that is paused or over.</summary>
    /// <param name="input">When a button was pressed last.</param>
    /// <param name="after">In milliseconds. 0 is never.</param>
    public bool Look(long at, long input, bool inUse, long after)
    {
        Restart(inUse ? at : input);
        return after > 0 && at - _since >= after;
    }
}
