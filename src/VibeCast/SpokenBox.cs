using VibeCast.Core;

namespace VibeCast;

/// <summary>A box that somebody can type in now. What is spoken goes into it in place of what is there, to be read before it is used.</summary>
internal sealed record SpokenBox(SpokenField Field, Action<string> Fill)
{
    /// <summary>It is a search. What is said there is a request like any other, which an assistant hears first.</summary>
    public bool Searches { get; init; }
    /// <summary>It is there all the time, so commands such as "pause" still do what they say.</summary>
    public bool Commands { get; init; }
    /// <summary>What to say, shown while VibeCast listens.</summary>
    public string? Says { get; init; }
    /// <summary>The box that is open on a page, or null.</summary>
    public static SpokenBox? On(Screen? page) => page switch { ITakesSpeech p => p.Box, PinScreen => new(SpokenField.Secret, _ => { }), _ => null };
}

/// <summary>A page with a box to type in.</summary>
internal interface ITakesSpeech { SpokenBox? Box { get; } }
