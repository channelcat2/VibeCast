using System.Windows;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What was used last: a keyboard, a remote, a controller or the mouse. Everything that names a button asks here. Since version 6.</summary>
public static class InHand
{
    public static Hand With { get; private set; }
    /// <summary>The controller, while it is one.</summary>
    public static PadStyle Pad { get; private set; }
    /// <summary>A remote without a Menu button, where Input opens the menu.</summary>
    internal static bool Holds { get; private set; }
    public static event Action? Changed;

    internal static void Take(Hand with, PadStyle pad = PadStyle.Other, bool holds = false)
    {
        if (with != Hand.Controller) pad = Pad;
        if (with != Hand.Remote) holds = Holds;
        if ((with, pad, holds) == (With, Pad, Holds)) return;
        (With, Pad, Holds) = (with, pad, holds);
        PadInHand.Follow();
        Changed?.Invoke();
    }

    /// <summary>What the button for this is called, such as "Enter", "OK" or "✕". Null when what is used has none.</summary>
    public static string? Name(Nav key) => key switch
    {
        Nav.Select => Of(PadButton.South), Nav.Back => Of(PadButton.East), Nav.Menu => Of(PadButton.North), Nav.PlayPause => Of(PadButton.West), Nav.Escape => Of(PadButton.Menu), _ => null,
    };
    private static string? Of(PadButton b) => ButtonNames.Of(With, Pad, Holds, b);

    /// <summary>A sentence written for a remote, such as "Press OK to add it", with the button of what is used.</summary>
    /// <param name="clicks">False where a click does not do what OK does.</param>
    public static string Say(string text, bool clicks = true) => ButtonNames.Say(With, Pad, Holds, text, clicks);

    /// <summary>Runs this whenever something else is taken up, for as long as the element is on the screen.</summary>
    public static void While(FrameworkElement shown, Action changed)
    {
        var on = false;
        void Set(bool to) { if (on == to) return; on = to; if (to) Changed += changed; else Changed -= changed; }
        shown.Loaded += (_, _) => { Set(true); changed(); };
        shown.Unloaded += (_, _) => Set(false);
        if (shown.IsLoaded) Set(true);
    }
}
