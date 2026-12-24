using System.Runtime.InteropServices;
using System.Windows;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Makes the characters of a party answer to the mouse, those in front of a film and those that a game shows beside itself. What draws them lets clicks
/// through, so this is a window over them without any picture, cut to where they are. Everything beside them goes to the film or the game as ever, it
/// never takes the keyboard, and it is only there while the mouse is in use.
/// </summary>
internal sealed class PartyTouch(MainWindow window, Together together)
{
    private readonly MainWindow window = window;
    private delegate nint Procedure(nint window, uint message, nint w, nint l);
    private static readonly Procedure Hears = Hear; // Windows calls it, so it must not go away.
    private static ushort _kind;
    private static PartyTouch? _this;

    private nint _window;
    private List<(string Id, Rect At)> _all = [];
    private List<InFront> _front = [];
    private (Point At, double Scale) _page;
    private string? _over, _down;

    /// <summary>Whom the mouse is on.</summary>
    internal string? Over => _over;
    internal nint Handle => _window;
    internal bool IsOpen => _window != 0 && IsWindowVisible(_window);
    internal event Action? Changed;

    /// <summary>Puts it where they are now, or away without any.</summary>
    /// <param name="all">On a page of 1920 by 1080.</param>
    /// <param name="front">Buttons in front of them, which get their clicks themselves.</param>
    internal void Show(IReadOnlyList<(string Id, Rect At)> all, IReadOnlyList<InFront> front)
    {
        if (all.Count == 0) { Hide(); return; }
        var (s, view, dots) = (window.UiScale, window.Frame, System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX);
        var page = (window.PointAt(view.Left, view.Bottom - 1080 * s), s * dots);
        var up = IsOpen;
        if (up && page == _page && all.SequenceEqual(_all) && front.SequenceEqual(_front)) return;
        var owner = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (_window == 0)
        {
            _this = this;
            if (_kind == 0) _kind = RegisterClassExW(new Kind { Size = Marshal.SizeOf<Kind>(), Hears = Marshal.GetFunctionPointerForDelegate(Hears), Cursor = LoadCursorW(0, 32649), Module = GetModuleHandleW(null), Name = "VibeCastTouch" });
            // It never comes to the front, isn't among the open windows, and has no picture for Windows to keep.
            _window = CreateWindowExW(0x08000000 | 0x80 | 0x200000, "VibeCastTouch", null, 0x80000000, 0, 0, 1, 1, owner, 0, GetModuleHandleW(null), 0);
            if (_window == 0) { window.PartyLog($"characters can't be clicked, {Marshal.GetLastWin32Error()}"); return; }
        }
        (_page, _all, _front) = (page, [.. all], [.. front]);
        var region = CreateRectRgn(0, 0, 0, 0);
        int P(double v) => (int)Math.Round(v * page.Item2);
        foreach (var (_, r) in all)
        {
            var one = CreateRoundRectRgn(P(r.Left), P(r.Top), P(r.Right), P(r.Bottom), P(r.Width * 0.7), P(r.Width * 0.7));
            CombineRgn(region, region, one, 2);
            DeleteObject(one);
        }
        foreach (var f in front)
        {
            var one = CreateRoundRectRgn(P(f.X), P(f.Y), P(f.X + f.Wide), P(f.Y + f.High), P(f.Round * 2), P(f.Round * 2));
            CombineRgn(region, region, one, 4);
            DeleteObject(one);
        }
        SetWindowRgn(_window, region, false); // It has the region from now on.
        // Also over the shade behind the buttons of a film, which would take the clicks. Whatever opens later comes over it.
        SetWindowPos(_window, 0, (int)Math.Round(page.Item1.X * dots), (int)Math.Round(page.Item1.Y * dots), (int)(1920 * page.Item2), (int)(1080 * page.Item2), 0x10 | 0x40);
    }

    internal void Hide()
    {
        if (!IsOpen) return;
        ShowWindow(_window, 0);
        _all = [];
        On(null);
    }

    internal void Close() { Hide(); if (_window != 0) DestroyWindow(_window); _window = 0; }

    private void On(string? id)
    {
        if (id == _over) return;
        _over = id;
        if (id is not null) { together.Faces.Notice(id); AvatarView.TellAll(id, a => a.Notice()); }
        Changed?.Invoke();
    }

#if DEBUG
    /// <summary>Whether a point of the screen, in pixels, is on somebody. A scripted check has to know what Windows does with the region.</summary>
    internal bool Has(int x, int y) => IsOpen && new Spot { X = x, Y = y } is var p && ScreenToClient(_window, ref p) && At((p.Y << 16) | (p.X & 0xFFFF)) is not null;
    private struct Spot { public int X, Y; }
    [DllImport("user32")] private static extern bool ScreenToClient(nint window, ref Spot at);
#endif

    private string? At(nint l)
    {
        var at = new Point((short)(l & 0xFFFF) / _page.Scale, (short)((l >> 16) & 0xFFFF) / _page.Scale);
        if (_front.Any(f => new Rect(f.X, f.Y, f.Wide, f.High).Contains(at))) return null;
        foreach (var (id, r) in _all) if (r.Contains(at)) return id;
        return null;
    }

    private static nint Hear(nint hwnd, uint message, nint w, nint l)
    {
        if (_this is not { } me || me._window != hwnd) return DefWindowProcW(hwnd, message, w, l);
        switch (message)
        {
            case 0x21: return 3; // A click doesn't bring it to the front.
            case 0x14: return 1;
            case 0x200:
                if (Pointer.Moved()) me.window.Playback.Stir(); // The film below hears nothing of it, and its buttons would go away meanwhile.
                me.On(me.At(l));
                TrackMouseEvent(new Track { Size = Marshal.SizeOf<Track>(), Flags = 2, Window = hwnd });
                return 0;
            case 0x2A3:
#if DEBUG
                if (Environment.GetEnvironmentVariable("VIBECAST_SCRIPT") is not null) return 0; // The mouse of a script is only pretended, and the real one is always elsewhere.
#endif
                me.On(null);
                return 0;
            case 0x201:
            case 0x204: me._down = me.At(l); return 0;
            case 0x202: // The left button, and then the right one.
            case 0x205:
                Pointer.Show();
                if (me.At(l) is { } id && id == me._down) me.window.Dispatcher.BeginInvoke(() => me.Press(id));
                return 0;
        }
        return DefWindowProcW(hwnd, message, w, l);
    }

    private void Press(string id)
    {
        window.PartyLog("a character was clicked");
        Hide();
        together.OpenPerson(id);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Kind { public int Size, Style; public nint Hears; public int More, Extra; public nint Module, Icon, Cursor, Back; public string? Menu; public string Name; public nint Small; }
    [StructLayout(LayoutKind.Sequential)] private struct Track { public int Size, Flags; public nint Window; public int Time; }
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassExW(in Kind kind);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowExW(uint more, string kind, string? name, uint style, int x, int y, int w, int h, nint owner, nint menu, nint module, nint data);
    [DllImport("user32")] private static extern nint DefWindowProcW(nint window, uint message, nint w, nint l);
    [DllImport("user32")] private static extern nint LoadCursorW(nint module, nint name);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32")] private static extern bool TrackMouseEvent(in Track track);
    [DllImport("user32")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32")] private static extern bool ShowWindow(nint window, int how);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] private static extern int SetWindowRgn(nint window, nint region, bool draw);
    [DllImport("user32")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("gdi32")] private static extern nint CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32")] private static extern nint CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("gdi32")] private static extern int CombineRgn(nint into, nint a, nint b, int how);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint o);
}
