using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>What somebody steers with. The numbers are saved.</summary>
public enum Hand { Keyboard = 0, Remote = 1, Controller = 2, Mouse = 3 }

/// <summary>What the main buttons are called on each of them. Only names of keys that every keyboard has, and that do the same everywhere.</summary>
public static partial class ButtonNames
{
    /// <param name="holds">For a remote without a Menu button, such as Google's, where OK is held instead.</param>
    /// <param name="does">By the button of a controller that does it: South opens, East goes back, North is Menu, West is play or pause, and Menu shows all apps.</param>
    /// <returns>Null when it has nothing for that.</returns>
    public static string? Of(Hand hand, PadStyle pad, bool holds, PadButton does) => (hand, does) switch
    {
        (Hand.Controller, _) => PadNames.Of(pad, does),
        (Hand.Remote, PadButton.South) => "OK", (Hand.Remote, PadButton.East) => "Back", (Hand.Remote, PadButton.North) => holds ? "Hold OK" : "Menu",
        (Hand.Remote, PadButton.West) => holds ? null : "Play/Pause", (Hand.Remote, _) => null,
        (_, PadButton.South) => hand == Hand.Mouse ? "Click" : "Enter", (_, PadButton.East) => "Esc", (_, PadButton.North) => "F1", (_, PadButton.Menu) => "F10", _ => null,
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
        if (hand == Hand.Remote) return holds ? Menu().Replace(text, m => m.Groups[1].Value == "press" ? "hold OK" : "Hold OK") : text;
        if (hand == Hand.Mouse && clicks) text = PressOk().Replace(text, m => m.Groups[1].Value == "P" ? "Click" : "click");
        text = Ok().Replace(text, hand == Hand.Mouse ? "Enter" : Of(hand, pad, holds, PadButton.South)!);
        text = Menu().Replace(text, m => Named(m, PadButton.North));
        return Back().Replace(text, m => Named(m, PadButton.East));
    }
}
