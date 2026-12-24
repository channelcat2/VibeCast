namespace VibeCast.Core;

/// <summary>
/// How long a note stays once its time is over. Somebody who moves the mouse over it gets a little longer to click it. A pointer that only lies there
/// doesn't count, for it may have been left at that place, hidden, by somebody with a remote: the note would never go.
/// </summary>
public sealed class NoteStay
{
    public const int MoreMs = 2500, Most = 4;
    private (int X, int Y) _at;
    private int _times;

    /// <summary>It comes up while the pointer is there.</summary>
    public void Begin((int X, int Y) pointer) => (_at, _times) = (pointer, 0);

    /// <summary>Its time is over. True when it stays for another <see cref="MoreMs"/>.</summary>
    /// <param name="over">The pointer is over it, and shows.</param>
    public bool More(bool over, (int X, int Y) pointer)
    {
        var moved = pointer != _at;
        _at = pointer;
        return over && moved && ++_times <= Most;
    }
}
