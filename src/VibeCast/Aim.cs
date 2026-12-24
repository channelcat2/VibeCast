using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The crosshair for shooting at whatever is on. While it is there it gets the directions, OK and the mouse, and Back gives all of them back. What is
/// on goes on: Play and Pause and the volume still do what they always do.
/// </summary>
internal sealed class Aim
{
    private const int AfterMs = 300, HintMs = 5000;
    private delegate nint Procedure(nint window, uint message, nint w, nint l);
    private static readonly Procedure Hears = Hear; // Windows calls it, so it must not go away.
    private static ushort _kind;
    private static Aim? _this;

    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly OverlayWindow _hint;
    private readonly Border _says = new() { Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(24), Padding = new Thickness(24, 12, 26, 12), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly Lock _lock = new();
    private readonly HashSet<Key> _keys = [];
    private long _downAt;
    private AimPoint _point = new(1920, 1080);
    private Vector2 _held;
    private nint _touch;
    private double _scale = 1; // Pixels of the screen for each unit of the page.
    private bool _takes;
    private (bool, bool, object?, object?, bool) _scene;
    private long _closed = -AfterMs, _opened;
    private double _kick;
    private int _colour;

    /// <summary>Somebody aims.</summary>
    public bool IsOn { get; private set; }
    /// <summary>Buttons are meant for this, or were a moment ago, so a game leaves them alone. Asked from its own thread.</summary>
    internal bool Takes => Volatile.Read(ref _takes) || Environment.TickCount64 - Volatile.Read(ref _closed) < AfterMs;
    internal nint Touch => IsOn ? _touch : 0;
    internal Window Hint => _hint;
    public event Action? Closed;

    internal Aim(MainWindow window, Together together)
    {
        (_window, _together) = (window, together);
        _hint = new OverlayWindow(window, _says);
        _tick.Tick += (_, _) => Look();
        InHand.Changed += () => { if (IsOn) Tell(); };
    }

    internal void Start()
    {
        if (IsOn || !_window.MayAim) return;
        IsOn = true;
        Volatile.Write(ref _takes, true);
        (_opened, _kick, _held) = (Environment.TickCount64, 0, default);
        _keys.Clear();
        _scene = _window.Scene;
        _colour = _together.Who(_together.Me ?? "")?.Colour ?? 0;
        var (s, view) = (_window.UiScale, _window.ViewSize);
        lock (_lock) _point = new(view.Width / s, view.Height / s);
        Place();
        _together.Shots.Cross = Cross;
        _together.Show(_together.Shots, _colour, true);
        _tick.Start();
        Keyboard.Focus(_window); // Not to the page of an app.
        Look();
        Tell();
        _window.PartyLog($"the crosshair is up, {InHand.With}{(_window.InGame ? ", in a game" : "")}");
    }

    internal void Stop()
    {
        if (!IsOn) return;
        IsOn = false;
        Volatile.Write(ref _closed, Environment.TickCount64);
        Volatile.Write(ref _takes, false);
        _tick.Stop();
        _together.Shots.Cross = null;
        _hint.Vanish(130);
        if (_touch != 0) DestroyWindow(_touch);
        _touch = 0;
        _window.PartyLog("the crosshair is gone");
        Closed?.Invoke();
    }

    /// <summary>For the thread that draws it.</summary>
    private (double, double, double, string)? Cross(double seconds)
    {
        lock (_lock)
        {
            var pads = _window.Pads;
            if (seconds > 0) _point.Step(seconds, Environment.TickCount64, _held != default ? _held : pads.Cross != default ? pads.Cross : _window.RemoteActions.Way, pads.Stick);
            _kick *= Math.Exp(-11 * seconds);
            return (_point.X, _point.Y, 0.85 + 0.45 * _kick, $"cross/{_colour}");
        }
    }

    private void Look()
    {
        if (!_window.MayAim || _scene != _window.Scene) { Stop(); return; }
        if (_hint.IsVisible && Environment.TickCount64 - _opened > HintMs) _hint.Vanish(300);
        double x, y;
        lock (_lock) (x, y) = (_point.X, _point.Y);
        _together.Points(new(x, y));
    }

    internal void Fire()
    {
        if (!IsOn) return;
        double x, y;
        lock (_lock) (x, y) = (_point.X, _point.Y);
        if (!_together.Fire(new(x, y))) return;
        lock (_lock) _kick = 1;
    }

    // ---- Buttons ----

    /// <summary>True for all that is not for what is on.</summary>
    internal bool OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Select: Fire(); break;
            case Nav.Back or Nav.Escape or Nav.Menu: Stop(); break;
            case Nav.Up: Press(0, -1); break;
            case Nav.Down: Press(0, 1); break;
            case Nav.Left: Press(-1, 0); break;
            case Nav.Right: Press(1, 0); break;
            case Nav.PlayPause or Nav.Play or Nav.Pause or Nav.Stop: return _window.InGame;
        }
        return true;
    }

    private void Press(int x, int y)
    {
        // What is held is followed all the time, and these are only its repeats.
        if (_window.Pads.Cross != default || _window.Pads.Stick.Length() > 0.3f || _window.RemoteActions.Way != default) return;
        lock (_lock) _point.Press(x, y, Environment.TickCount64);
    }

    /// <summary>The stick and the cross are read all the time, so only what is left comes here.</summary>
    internal void OnPad(PadButton b)
    {
        if (b is PadButton.South or PadButton.RightTrigger or PadButton.RightShoulder or PadButton.LeftTrigger or PadButton.LeftShoulder) Fire();
        else if (b is PadButton.East or PadButton.Menu or PadButton.View) Stop();
    }

    /// <summary>A key of a keyboard goes down or up.</summary>
    /// <returns>False for those that don't belong here, such as the volume.</returns>
    internal bool OnKey(Key key, bool down, bool repeat)
    {
        (int X, int Y)? way = key switch { Key.Up or Key.W => (0, -1), Key.Down or Key.S => (0, 1), Key.Left or Key.A => (-1, 0), Key.Right or Key.D => (1, 0), _ => null };
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return false; // Such as Ctrl+0 for the home page.
        if (way is { } w)
        {
            // Some remotes are keyboards that say at once that it goes up, and say it all again while it is held. Those count as presses.
            if (down) { if (_keys.Add(key)) _downAt = Environment.TickCount64; }
            else if (_keys.Remove(key) && Environment.TickCount64 - _downAt < 25) Press(w.X, w.Y);
            var held = Vector2.Zero;
            foreach (var k in _keys) held += k switch { Key.Up or Key.W => new(0, -1), Key.Down or Key.S => new(0, 1), Key.Left or Key.A => new(-1, 0), _ => new Vector2(1, 0) };
            lock (_lock) _held = held;
            return true;
        }
        if (!down) return false;
        if (key is Key.Enter or Key.Space) { if (!repeat) Fire(); return true; }
        if (key is Key.Escape or Key.Back) { if (!repeat) Stop(); return true; }
        return key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or Key.Tab or Key.PageUp or Key.PageDown or Key.Home or Key.End or Key.Apps or Key.F1;
    }

    // ---- What it says ----

    private void Tell()
    {
        if (Environment.TickCount64 - _opened > HintMs) return; // It is on its way out, and stays as it is.
        _says.Child = InHand.With == Hand.Controller ? PadGlyph.Row(InHand.Pad, 34, [([PadButton.South], "Fire"), ([PadButton.East], "Stop")])
            : Ui.Label(InHand.With == Hand.Mouse ? "Click to fire. Right-click to stop" : $"{InHand.Name(Nav.Select)} to fire. {InHand.Name(Nav.Back)} to stop", 22);
        _says.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (s, view, size) = (_window.UiScale, _window.Frame, _says.DesiredSize);
        // A window is whole pixels wide, and text that lacks a part of one would lose its last words.
        var (w, h) = (size.Width * s + 4, size.Height * s + 4);
        _hint.ShowAt(_window.PointAt(view.Left + (view.Width - w) / 2, view.Top + 40 * s), w, h, s);
        _hint.Raise();
    }

    // ---- The mouse ----

    /// <summary>Over everything lies a window without any picture, which has the mouse for as long as somebody aims.</summary>
    internal void Place()
    {
        if (!IsOn) return;
        var dots = System.Windows.Media.VisualTreeHelper.GetDpi(_window).DpiScaleX;
        var (at, view) = (_window.PointAt(0, 0), _window.ViewSize);
        _scale = _window.UiScale * dots;
        if (_touch == 0)
        {
            _this = this;
            if (_kind == 0) _kind = RegisterClassExW(new Kind { Size = Marshal.SizeOf<Kind>(), Hears = Marshal.GetFunctionPointerForDelegate(Hears), Module = GetModuleHandleW(null), Name = "VibeCastAim" });
            _touch = CreateWindowExW(0x08000000 | 0x80 | 0x200000, "VibeCastAim", null, 0x80000000, 0, 0, 1, 1, new System.Windows.Interop.WindowInteropHelper(_window).Handle, 0, GetModuleHandleW(null), 0);
            if (_touch == 0) { _window.PartyLog($"no mouse for the crosshair, {Marshal.GetLastWin32Error()}"); return; }
        }
        SetWindowPos(_touch, 0, (int)Math.Round(at.X * dots), (int)Math.Round(at.Y * dots), (int)(view.Width * dots), (int)(view.Height * dots), 0x10 | 0x40);
    }

    private static nint Hear(nint hwnd, uint message, nint w, nint l)
    {
        if (_this is not { IsOn: true } me || me._touch != hwnd) return DefWindowProcW(hwnd, message, w, l);
        switch (message)
        {
            case 0x21: return 3; // A click doesn't bring it to the front.
            case 0x14: return 1;
            case 0x20: SetCursor(0); return 1; // The crosshair is there in its place.
            case 0x200: if (Pointer.Moved()) me.Put(l); return 0;
            case 0x201: Pointer.Show(); me.Put(l); me.Fire(); return 0;
            case 0x205: me._window.Dispatcher.BeginInvoke(me.Stop); return 0; // Once the button is up, or what is below would get the rest.
        }
        return DefWindowProcW(hwnd, message, w, l);
    }

    private void Put(nint l) { lock (_lock) _point.Put((short)(l & 0xFFFF) / _scale, (short)((l >> 16) & 0xFFFF) / _scale); }

    internal string Describe() { lock (_lock) return $"aim={IsOn}{(IsOn ? $" at {_point.X:0},{_point.Y:0}" : "")}"; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Kind { public int Size, Style; public nint Hears; public int More, Extra; public nint Module, Icon, Cursor, Back; public string? Menu; public string Name; public nint Small; }
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassExW(in Kind kind);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowExW(uint more, string kind, string? name, uint style, int x, int y, int w, int h, nint owner, nint menu, nint module, nint data);
    [DllImport("user32")] private static extern nint DefWindowProcW(nint window, uint message, nint w, nint l);
    [DllImport("user32")] private static extern nint SetCursor(nint cursor);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
}
