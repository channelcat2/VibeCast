using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;

namespace VibeCast;

/// <summary>
/// Lies under the party's popup and over all the rest, without any picture. A click there closes the popup, and what is below hears nothing of it,
/// whether that is a page, a film, the browser of an app or a game.
/// </summary>
internal sealed class Outside(MainWindow window, Action clicked)
{
    private delegate nint Procedure(nint window, uint message, nint w, nint l);
    private static readonly Procedure Hears = Hear; // Windows calls it, so it must not go away.
    private static ushort _kind;
    private static Outside? _this;
    private nint _handle;
    private uint _down;

    internal nint Handle => _handle;

    /// <summary>Over the whole window, right under this one.</summary>
    internal void Place(nint under)
    {
        var dots = VisualTreeHelper.GetDpi(window).DpiScaleX;
        var (at, view) = (window.PointAt(0, 0), window.ViewSize);
        if (_handle == 0)
        {
            (_this, _down) = (this, 0);
            if (_kind == 0) _kind = RegisterClassExW(new Kind { Size = Marshal.SizeOf<Kind>(), Hears = Marshal.GetFunctionPointerForDelegate(Hears), Module = GetModuleHandleW(null), Name = "VibeCastOutside" });
            _handle = CreateWindowExW(0x08000000 | 0x80 | 0x200000, "VibeCastOutside", null, 0x80000000, 0, 0, 1, 1, new WindowInteropHelper(window).Handle, 0, GetModuleHandleW(null), 0);
            if (_handle == 0) { window.PartyLog($"no clicks beside the popup, {Marshal.GetLastWin32Error()}"); return; }
        }
        SetWindowPos(_handle, under, (int)Math.Round(at.X * dots), (int)Math.Round(at.Y * dots), (int)(view.Width * dots), (int)(view.Height * dots), 0x10 | 0x40);
    }

    internal void Close()
    {
        if (_handle != 0) DestroyWindow(_handle);
        _handle = 0;
    }

    private static nint Hear(nint hwnd, uint message, nint w, nint l)
    {
        if (_this is not { } me || me._handle != hwnd) return DefWindowProcW(hwnd, message, w, l);
        switch (message)
        {
            case 0x21: return 3; // A click doesn't bring it to the front.
            case 0x14: return 1;
            case 0x20: SetCursor(Pointer.Hidden ? 0 : LoadCursorW(0, 32512)); return 1;
            case 0x200: Pointer.Moved(); return 0;
            case 0x201 or 0x204: Pointer.Show(); me._down = message; return 0;
            // Only once the button is up, or what is below would get the rest. One that went down elsewhere means nothing here.
            case 0x202 or 0x205:
                if (me._down != message - 1) return 0;
                me._down = 0;
                me.Dispatch();
                return 0;
        }
        return DefWindowProcW(hwnd, message, w, l);
    }

    private void Dispatch() => window.Dispatcher.BeginInvoke(() => { if (_handle != 0) clicked(); });

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Kind { public int Size, Style; public nint Hears; public int More, Extra; public nint Module, Icon, Cursor, Back; public string? Menu; public string Name; public nint Small; }
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassExW(in Kind kind);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowExW(uint more, string kind, string? name, uint style, int x, int y, int w, int h, nint owner, nint menu, nint module, nint data);
    [DllImport("user32")] private static extern nint DefWindowProcW(nint window, uint message, nint w, nint l);
    [DllImport("user32")] private static extern nint SetCursor(nint cursor);
    [DllImport("user32")] private static extern nint LoadCursorW(nint module, nint name);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
}
