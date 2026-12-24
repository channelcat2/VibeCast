namespace VibeCast.Core;

/// <summary>
/// Tells a new press from a button being held, for TVs that send the same button again and again while it is down
/// and do not always say when it was let go.
/// </summary>
public sealed class HeldKey
{
    /// <summary>Longest gap between two messages of one held button, in milliseconds.</summary>
    private const int Gap = 500;
    private int _code = -1, _count;
    private long _last;

    /// <summary>Returns true for a new press and false when the button was already down.</summary>
    public bool Press(int code, long now)
    {
        _count = code == _code && now - _last < Gap ? _count + 1 : 1;
        (_code, _last) = (code, now);
        return _count == 1;
    }

    public void Release(int code) { if (code == _code) _code = -1; }

    /// <summary>The TV sent it again while it was down.</summary>
    public bool Repeats => _code >= 0 && _count >= 2;

    /// <summary>True once the TV has repeated the button often enough that it cannot be a double press.</summary>
    public bool IsHeld(long now) => _code >= 0 && _count >= 3 && now - _last < Gap;
}
