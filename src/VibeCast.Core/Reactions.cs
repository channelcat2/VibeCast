namespace VibeCast.Core;

/// <summary>Something somebody in the party felt just now. It is shown for a moment and kept nowhere.</summary>
public sealed record Reaction(string From, string What)
{
    /// <summary>The kind of the message that carries it, in both directions.</summary>
    public const string Kind = "react";
    /// <summary>In the order of the wheel: up, right, down and left, and the same again for the second one.</summary>
    public static IReadOnlyList<string> All { get; } = ["\u2764", "\U0001F602", "\U0001F44D", "\U0001F62E", "\U0001F525", "\U0001F44F", "\U0001F622", "\U0001F389"];
}

/// <summary>Lets a few through at once, and then only as many as are fun for the others.</summary>
public sealed class Patience(int most, int everyMs)
{
    private double _left = most;
    private long _last;

    public bool Take(long now)
    {
        _left = Math.Min(most, _left + Math.Max(0, now - _last) / (double)everyMs);
        _last = now;
        if (_left < 1) return false;
        _left--;
        return true;
    }
}
