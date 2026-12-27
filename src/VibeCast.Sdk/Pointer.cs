using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

namespace VibeCast;

/// <summary>
/// Hides the mouse pointer in the whole app while it is used with buttons, until the mouse really moves. Windows also reports
/// movement when something slides under a pointer that is lying still, so the place on the screen decides.
/// </summary>
public static class Pointer
{
    private const int Slack = 4; // Screen pixels. A mouse on a shaky table stays hidden.
    private static Spot _at;
    private static bool _known;

    public static bool Hidden { get; private set; }
    public static event Action? Changed;

#if DEBUG
    /// <summary>A scripted check moves this, and not the pointer of whoever is using the PC.</summary>
    internal static (int X, int Y)? Pretend { get; set; }
#endif

    /// <summary>Watches the mouse over every window of the app. Windows that are not WPF's report to <see cref="Moved"/> themselves.</summary>
    public static void Watch() => InputManager.Current.PreProcessInput += (_, e) =>
    {
        var input = e.StagingItem.Input;
        if (input.RoutedEvent == Mouse.PreviewMouseDownEvent || input.RoutedEvent == Mouse.PreviewMouseWheelEvent) Show();
        else if (!Hidden) { if (input.RoutedEvent == Mouse.PreviewMouseMoveEvent) Moved(); }
        else if (input.RoutedEvent == Mouse.PreviewMouseMoveEvent && !Moved()) e.Cancel(); // Or it would choose whatever slid under it.
    };

    /// <summary>A button was pressed.</summary>
    public static void Hide()
    {
        (_known, _at) = (true, Now());
        if (Hidden) return;
        Hidden = true;
        Mouse.OverrideCursor = Cursors.None;
        Changed?.Invoke();
    }

    public static void Show()
    {
        InHand.Take(VibeCast.Core.Hand.Mouse);
        if (!Hidden) return;
        Hidden = false;
        Mouse.OverrideCursor = null;
        Changed?.Invoke();
    }

    /// <summary>The mouse seems to have moved. Shows the pointer if that is so, and says whether it shows.</summary>
    public static bool Moved()
    {
        if (!Hidden && InHand.With == VibeCast.Core.Hand.Mouse) return true;
        var now = Now();
        // The first time only says where it lies, for the window may have opened under it.
        if (!_known) (_known, _at) = (true, now);
        if (Math.Abs(now.X - _at.X) + Math.Abs(now.Y - _at.Y) > Slack) Show();
        return !Hidden;
    }

    /// <summary>On the screen, also over a browser or a game, which tell nobody.</summary>
    internal static (int X, int Y) Place { get { var s = Now(); return (s.X, s.Y); } }

    private static Spot Now()
    {
#if DEBUG
        if (Pretend is { } p) return new Spot { X = p.X, Y = p.Y };
#endif
        return GetCursorPos(out var s) ? s : _at;
    }

    private static Spot? _turned;
    /// <summary>The wheel was turned. What slides under the pointer since then is not what it points at.</summary>
    internal static void Turned() => _turned = Now();

    /// <summary>What is under the pointer may take the highlight. Not after a turn of the wheel, until the mouse has gone further than a hand on the wheel moves it.</summary>
    internal static bool Chooses
    {
        get
        {
            if (Hidden) return false;
            if (_turned is not { } was) return true;
            var now = Now();
            if (Math.Abs(now.X - was.X) + Math.Abs(now.Y - was.Y) <= 40) return false;
            _turned = null;
            return true;
        }
    }

    private struct Spot { public int X, Y; }
    [DllImport("user32")] private static extern bool GetCursorPos(out Spot p);
}
