namespace VibeCast.Core;

/// <summary>
/// Makes commercials about as loud as the programme before them. Recordings of old television are often much louder. It goes by the loudest moments
/// that Windows' mixer tells of, several times a second, and turns the commercials down slowly enough that nobody hears it happen.
/// </summary>
public sealed class Evenness
{
    public const int Usual = 70, Least = 20, Most = 100;
    private const double Silent = 0.004, Slow = 0.06, Step = 0.08;
    private double _programme, _breaks, _level = Usual;
    private int _heard, _told;

    /// <summary>How loud the player should be, up to 100. It stays from one break to the next.</summary>
    public int Level => (int)Math.Round(_level);

    /// <summary>Another programme, which may be louder or softer.</summary>
    public void Anew() => (_programme, _told) = (0, 0);
    /// <summary>Another piece begins.</summary>
    public void Begins() => (_breaks, _heard) = (0, 0);

    /// <summary>A moment of the programme.</summary>
    public void Programme(double peak)
    {
        if (peak < Silent) return; // Pauses say nothing about how loud people talk.
        _told++;
        _programme += (peak - _programme) * Math.Max(Slow / 2, 1.0 / _told);
    }

    /// <summary>A moment of the commercials, as loud as they come out at <see cref="Level"/>.</summary>
    public void Break(double peak)
    {
        if (peak < Silent) return;
        _heard++;
        var whole = peak / (_level / 100); // As it would be at full volume.
        _breaks += (whole - _breaks) * Math.Max(Slow, 1.0 / _heard);
        if (_told < 20 || _heard < 4) return; // Too little to go by.
        var to = Math.Clamp(_programme / _breaks * 100, Least, Most);
        _level *= Math.Clamp(to / _level, 1 - Step, 1 + Step);
        _level = Math.Clamp(_level, Least, Most);
    }
}
