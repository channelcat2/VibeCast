using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>What somebody steers with. The numbers are saved.</summary>
public enum Hand { Keyboard = 0, Remote = 1, Controller = 2, Mouse = 3 }

/// <summary>What the main buttons are called on each of them. Only keys that every keyboard has and everybody finds, so none of those with an F.</summary>
public static partial class ButtonNames
{
    /// <param name="holds">For a remote without a Menu button, such as Google's, where Input stands for it.</param>
    /// <param name="does">By the button of a controller that does it: South opens, East goes back, North has the options of a title, West is play or pause, and Menu opens the quick menu.</param>
    /// <returns>Null when it has nothing for that.</returns>
    public static string? Of(Hand hand, PadStyle pad, bool holds, PadButton does) => (hand, does) switch
    {
        (Hand.Controller, _) => PadNames.Of(pad, does),
        (Hand.Remote, PadButton.South) => "OK", (Hand.Remote, PadButton.East) => "Back", (Hand.Remote, PadButton.North) => "Hold OK", (Hand.Remote, PadButton.Menu) => holds ? "Input" : "Menu",
        (Hand.Remote, PadButton.West) => holds ? null : "Play/Pause", (Hand.Remote, _) => null,
        (_, PadButton.South) => hand == Hand.Mouse ? "Click" : "Enter", (_, PadButton.East) => "Esc", (_, PadButton.North) => hand == Hand.Mouse ? "Right-click" : "Hold Enter", (_, PadButton.Menu) => "Hold Esc", _ => null,
    };

    [GeneratedRegex(@"\b([Pp])ress OK\b")] private static partial Regex PressOk();
    [GeneratedRegex(@"\bOK\b")] private static partial Regex Ok();
    [GeneratedRegex(@"\b(Press|press|or) Back\b|\bBack(?=:| returns\b)")] private static partial Regex Back();
    [GeneratedRegex(@"\b(Press|press) Menu\b|\bMenu(?=:)")] private static partial Regex Menu();

    /// <summary>A sentence that was written for a remote, such as "Press OK to add it", for what is used now.</summary>
    /// <param name="clicks">Whether a click does there what OK does.</param>
    public static string Say(Hand hand, PadStyle pad, bool holds, string text, bool clicks = true)
    {
        string Named(Match m, PadButton key) => (m.Groups[1].Success ? m.Groups[1].Value + " " : "") + Of(hand, pad, holds, key);
        // "Press Menu" is what a page says for the options of a title. Where a button is held for those, its name says so already.
        string Options(Match m) => Of(hand, pad, holds, PadButton.North)! is var name && (name.StartsWith("Hold ") || hand == Hand.Mouse) ? m.Groups[1].Value == "press" ? char.ToLowerInvariant(name[0]) + name[1..] : name : Named(m, PadButton.North);
        if (hand == Hand.Remote) return Menu().Replace(text, Options);
        if (hand == Hand.Mouse && clicks) text = PressOk().Replace(text, m => m.Groups[1].Value == "P" ? "Click" : "click");
        text = Ok().Replace(text, hand == Hand.Mouse ? "Enter" : Of(hand, pad, holds, PadButton.South)!);
        text = Menu().Replace(text, Options);
        return Back().Replace(text, m => Named(m, PadButton.East));
    }
}
