using System.Runtime.InteropServices;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Buttons that do what they always did when pressed, and lead to the party when held: Menu, whatever is set to open the menu, and Home.
/// </summary>
public sealed class MenuHold
{
    private const int Ms = 550;
    private readonly LongPress _press = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
    private Func<bool>? _sure, _held;
    private int _key;

    /// <param name="held">Opens the party. False where it can't, and then holding is the same as pressing.</param>
    public MenuHold(Func<bool> held) => _timer.Tick += (_, _) =>
    {
        if (_press.Look(Environment.TickCount64) is { } press && (_sure?.Invoke() == false || !(_held ?? held)())) press();
        if (_key != 0 && !IsDown(_key)) _key = 0;
        if (!_press.Waits && _key == 0) _timer.Stop();
    };

    /// <param name="press">What a short press does.</param>
    /// <param name="key">The key of Windows, when it is one. It is then asked for, because a page of a browser keeps to itself that it was let go.</param>
    /// <param name="isDown">Asked instead, when the button is something else.</param>
    /// <param name="held">What holding it does, instead of opening the party's popup. False where it can't.</param>
    /// <param name="sure">For a remote that may not say when the button is let go: whether it really is held.</param>
    public void Down(Action press, int key = 0, Func<bool>? sure = null, int ms = Ms, Func<bool>? isDown = null, Func<bool>? held = null)
    {
        (_sure, _held, _key) = (sure, held, key);
        _press.Down(Environment.TickCount64, ms, press, key == 0 ? isDown : () => IsDown(key));
        _timer.Start();
    }

    /// <summary>It is still the same press of this key, which Windows tells again and again.</summary>
    public bool Holds(int key) => _key == key && IsDown(key);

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
