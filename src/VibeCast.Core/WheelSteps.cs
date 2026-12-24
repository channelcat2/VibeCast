namespace VibeCast.Core;

/// <summary>Turns what a mouse wheel or touchpad tells into whole steps. A touchpad sends many small parts of one.</summary>
public sealed class WheelSteps
{
    /// <summary>What Windows calls one notch of a wheel.</summary>
    public const int Notch = 120;
    private const int Pause = 400; // Milliseconds. After that, a part of a step is forgotten.

    private int _left;
    private long _at;

    /// <summary>How many steps this makes, less than none for the other way.</summary>
    /// <param name="now">In milliseconds.</param>
    public int Turn(int delta, long now)
    {
        if (now - _at > Pause || Math.Sign(delta) != Math.Sign(_left)) _left = 0;
        _at = now;
        _left += delta;
        var steps = _left / Notch;
        _left -= steps * Notch;
        return steps;
    }
}
