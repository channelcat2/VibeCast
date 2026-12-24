using System.Runtime.InteropServices;
using System.Windows.Interop;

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
    public event Action<int>? Wheel;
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
                SetCursor(Pointer.Hidden ? 0 : LoadCursorW(0, Hand ? 32649 : 32512));
                handled = true;
                return 1;
            case 0x200:
                // Windows says it also when only the picture under the mouse has changed.
                var at = ((int)(short)l, (int)(short)(l >> 16));
                if (at == _last) break;
                _last = at;
                Pointer.Moved();
                if (!Pointer.Hidden) { var p = At(); Moved?.Invoke(p.X, p.Y); }
                break;
            case 0x201: { Pointer.Show(); var p = At(); Clicked?.Invoke(p.X, p.Y); break; }
            case 0x205: Pointer.Show(); RightClicked?.Invoke(); break;
            case 0x20A: Wheel?.Invoke((short)(w >> 16)); handled = true; break;
        }
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)] private struct WndClass { public uint Style; public nint Proc; public int Extra, WndExtra; public nint Instance, Icon, Cursor, Background, Menu, Name; }
    private struct Box { public int L, T, R, B; }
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
