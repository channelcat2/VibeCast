using System.Runtime.InteropServices;
using System.Windows.Interop;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The piece of the window that the video store is drawn on. WPF can put nothing of its own over it, only windows.</summary>
internal sealed class StoreView : HwndHost
{
    private delegate nint NativeProc(nint hwnd, uint msg, nint w, nint l);
    private static readonly NativeProc Proc = DefWindowProcW;
    private static bool _registered;

    /// <summary>The mouse is at a place, from -1 to 1 from the left and from below.</summary>
    public event Action<float, float>? Moved;
    public event Action<float, float>? Clicked;
    public event Action? RightClicked;
    /// <summary>One step of the wheel, up (1) or down (-1).</summary>
    public event Action<int>? Wheel;
    private readonly WheelSteps _steps = new();
    /// <summary>The mouse was pulled with its button down, or moves while <see cref="Grabbed"/>. In parts of the height, to the right and up.</summary>
    public event Action<float, float>? Pulled, Looked;
    /// <summary>Something else has taken the mouse, so it no longer turns the eyes.</summary>
    public event Action? Lost;

    private bool _grabbed, _down, _pulls;
    private (int X, int Y) _from;
    /// <summary>The pointer is gone, and the mouse turns the eyes instead, as far as one moves it.</summary>
    public bool Grabbed
    {
        get => _grabbed;
        set
        {
            if (_grabbed == value) return;
            _grabbed = value;
            _down = false;
            if (value) { Pointer.Hide(); SetCapture(Handle); Center(); SetCursor(0); }
            else ReleaseCapture();
        }
    }

    /// <summary>Back to the middle, so that it never comes to an edge.</summary>
    private void Center()
    {
        if (!GetClientRect(Handle, out var r)) return;
        _last = (r.R / 2, r.B / 2);
#if DEBUG
        if (FirstDesktop.Unseen) return; // The pointer belongs to whoever uses the PC.
#endif
        var p = new Spot { X = _last.X, Y = _last.Y };
        ClientToScreen(Handle, ref p);
        SetCursorPos(p.X, p.Y);
    }

    /// <summary>What is under the mouse can be clicked.</summary>
    public bool Hand { get; set; }

    protected override unsafe HandleRef BuildWindowCore(HandleRef parent)
    {
        const string name = "VibeCastStore";
        var instance = GetModuleHandleW(null);
        if (!_registered)
            fixed (char* n = name)
            {
                var wc = new WndClass { Proc = Marshal.GetFunctionPointerForDelegate(Proc), Instance = instance, Background = GetStockObject(4), Name = (nint)n };
                _registered = RegisterClassW(&wc) != 0;
            }
        return new(this, CreateWindowExW(0, name, "", 0x40000000 | 0x02000000, 0, 0, 1, 1, parent.Handle, 0, instance, 0));
    }

    protected override void DestroyWindowCore(HandleRef hwnd) => DestroyWindow(hwnd.Handle);

    private (int X, int Y) _last;

    protected override nint WndProc(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        (float X, float Y) At() => GetClientRect(hwnd, out var r) ? ((short)l * 2f / Math.Max(1, r.R) - 1, 1 - (short)(l >> 16) * 2f / Math.Max(1, r.B)) : default;
        switch (msg)
        {
            case 0x20:
                SetCursor(Pointer.Hidden || _grabbed ? 0 : LoadCursorW(0, Hand ? 32649 : 32512));
                handled = true;
                return 1;
            case 0x200:
                // Windows says it also when only the picture under the mouse has changed.
                var at = ((int)(short)l, (int)(short)(l >> 16));
                if (at == _last) break;
                var (dx, dy) = (at.Item1 - _last.X, _last.Y - at.Item2);
                _last = at;
                if (_grabbed)
                {
                    var tall = GetClientRect(hwnd, out var all) ? Math.Max(1, all.B) : 1080;
                    // Where the pointer can't be put back, as over a remote desktop, it comes in leaps. Those are no movement.
                    if (Math.Abs(dx) + Math.Abs(dy) < tall / 3) Looked?.Invoke((float)dx / tall, (float)dy / tall);
                    if (Math.Abs(at.Item1 - all.R / 2) + Math.Abs(at.Item2 - all.B / 2) > tall / 6) Center();
                    break;
                }
                if (_down)
                {
                    if (!_pulls && Math.Abs(at.Item1 - _from.X) + Math.Abs(at.Item2 - _from.Y) > 7) _pulls = true;
                    if (_pulls && GetClientRect(hwnd, out var size)) Pulled?.Invoke((float)dx / Math.Max(1, size.B), (float)dy / Math.Max(1, size.B));
                    break;
                }
                Pointer.Moved();
                if (!Pointer.Hidden) { var p = At(); Moved?.Invoke(p.X, p.Y); }
                break;
            case 0x201:
                if (_grabbed) { Clicked?.Invoke(0, 0); break; }
                Pointer.Show();
                (_down, _pulls, _from, _last) = (true, false, ((short)l, (short)(l >> 16)), ((short)l, (short)(l >> 16)));
                SetCapture(hwnd);
                break;
            case 0x202 when _down:
                var pulled = _pulls;
                _down = false;
                ReleaseCapture();
                if (!pulled) { var p = At(); Clicked?.Invoke(p.X, p.Y); }
                break;
            case 0x215: // Another window has the mouse now.
                _down = false;
                if (_grabbed && l != hwnd) { _grabbed = false; Lost?.Invoke(); }
                break;
            case 0x205: if (!_grabbed) Pointer.Show(); RightClicked?.Invoke(); break;
            case 0x20A:
                handled = true;
                for (var steps = _steps.Turn((short)(w >> 16), Environment.TickCount64); steps != 0; steps -= Math.Sign(steps)) Wheel?.Invoke(Math.Sign(steps));
                break;
        }
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)] private struct WndClass { public uint Style; public nint Proc; public int Extra, WndExtra; public nint Instance, Icon, Cursor, Background, Menu, Name; }
    private struct Box { public int L, T, R, B; }
    private struct Spot { public int X, Y; }
    [DllImport("user32")] private static extern nint SetCapture(nint hwnd);
    [DllImport("user32")] private static extern bool ReleaseCapture();
    [DllImport("user32")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32")] private static extern bool ClientToScreen(nint hwnd, ref Spot p);
    [DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Box r);
    [DllImport("user32")] private static extern nint SetCursor(nint cursor);
    [DllImport("user32")] private static extern nint LoadCursorW(nint instance, nint name);
    [DllImport("user32")] private static extern unsafe ushort RegisterClassW(WndClass* wc);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32")] private static extern nint DefWindowProcW(nint hwnd, uint msg, nint w, nint l);
    [DllImport("user32")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("gdi32")] private static extern nint GetStockObject(int i);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
}
