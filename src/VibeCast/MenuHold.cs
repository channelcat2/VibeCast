using System.Runtime.InteropServices;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The Menu button of any remote or keyboard, and a button that is set to open the menu: pressed as ever, and held for the party.
/// </summary>
public sealed class MenuHold
{
    private const int Ms = 550;
    private readonly LongPress _press = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
    private Func<bool>? _sure;

    /// <param name="held">Opens the party. False where it can't, and then holding is the same as pressing.</param>
    public MenuHold(Func<bool> held) => _timer.Tick += (_, _) =>
    {
        if (_press.Look(Environment.TickCount64) is { } press && (_sure?.Invoke() == false || !held())) press();
        if (!_press.Waits) _timer.Stop();
    };

    /// <param name="press">What a short press does.</param>
    /// <param name="key">The key of Windows, when it is one. It is then asked for, because a page of a browser keeps to itself that it was let go.</param>
    /// <param name="sure">For a remote that may not say when the button is let go: whether it really is held.</param>
    public void Down(Action press, int key = 0, Func<bool>? sure = null, int ms = Ms)
    {
        _sure = sure;
        _press.Down(Environment.TickCount64, ms, press, key == 0 ? null : () => IsDown(key));
        _timer.Start();
    }

    /// <summary>The button was let go, or another one was pressed.</summary>
    public void Up() => _press.Up();

#if DEBUG
    /// <summary>For checks: the key that counts as down.</summary>
    internal static int Pretend { get; set; }
    private static bool IsDown(int key) => key == Pretend || GetAsyncKeyState(key) < 0;
#else
    private static bool IsDown(int key) => GetAsyncKeyState(key) < 0;
#endif
    [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
}
