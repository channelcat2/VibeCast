namespace VibeCast.Core;

/// <summary>
/// Tells a short press from a long one. A short one counts when the button is let go, a long one while it is still down.
/// </summary>
public sealed class LongPress
{
    /// <summary>The most that one look adds, in milliseconds. After a moment in which the program was busy, the button may have been let go without a word yet.</summary>
    private const int Step = 150;
    private Action? _short;
    private Func<bool>? _isDown;
    private int _left;
    private long _last;

    public bool Waits => _short is not null;

    /// <param name="isDown">For a button that nobody tells about when it is let go: whether it is down right now.</param>
    public void Down(long now, int ms, Action isShort, Func<bool>? isDown = null) => (_last, _left, _short, _isDown) = (now, ms, isShort, isDown);

    /// <summary>It was let go. Also for another press that comes in between, which must not overtake this one.</summary>
    public void Up()
    {
        var press = _short;
        _short = null; // First, because the press itself may lead back here.
        press?.Invoke();
    }

    /// <summary>To be asked every few milliseconds. Gives back the short press once it is a long one, for where a long one means nothing.</summary>
    public Action? Look(long now)
    {
        if (_short is null) return null;
        if (_isDown?.Invoke() == false) { Up(); return null; }
        _left -= (int)Math.Clamp(now - _last, 0, Step);
        _last = now;
        if (_left > 0) return null;
        var press = _short;
        _short = null;
        return press;
    }
}
