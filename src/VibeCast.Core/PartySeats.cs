namespace VibeCast.Core;

/// <summary>Where the characters of a party sit in front of an app: at the bottom, unless something of the app lies there.</summary>
public static class PartySeats
{
    /// <summary>Whether something of the app lies there. It comes with any button, and is gone a while after the last one.</summary>
    /// <param name="since">When the app, or the film in it, came on. What opened it brings up nothing.</param>
    /// <param name="film">A film is on. Without one the mouse brings up nothing at the bottom.</param>
    public static bool Covered(long now, long input, long since, bool film, bool mouse) => input > since && now - input < 4000 && (film || !mouse);
}
