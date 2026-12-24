using System.Runtime.InteropServices;
using System.Windows;

namespace VibeCast;

/// <summary>
/// Moves and fades a native window as one live picture, so a film keeps playing while it grows, shrinks or appears.
/// Windows itself runs the movement (DirectComposition), so a busy moment in the app cannot make it stutter.
/// The window itself is hidden from view meanwhile. Afterwards it is an ordinary window again, with the shortest way to the screen.
/// All sizes are in screen pixels, from the top left of the main window.
/// </summary>
public sealed unsafe class Glide : IDisposable
{
    /// <summary>Where the window is drawn, and the part of the main window it is seen through.</summary>
    public readonly record struct Look(Rect Window, Rect Seen, double Corner, double Opacity);

    /// <summary>The look in which the picture, which fills the window as far as its shape allows, covers an area entirely. Black bars end up outside.</summary>
    public static Look In(Rect area, Size window, double shape, double corner)
    {
        var picture = window.Width / window.Height > shape ? new Size(window.Height * shape, window.Height) : new Size(window.Width, window.Width / shape);
        var k = Math.Max(area.Width / picture.Width, area.Height / picture.Height);
        var (w, h) = (window.Width * k, window.Height * k);
        return new(new Rect(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h), area, corner, 1);
    }

    private static nint _device;
    private readonly nint _hwnd;
    private nint _target, _frame, _picture, _surface, _effect, _clip, _scale;
    private Size _size;
    private nint _over; // See Lay.
    private nint _root, _ring, _ringScale, _ringEffect; // See Surround.
    private Still? _ringPicture;
    private nint _page, _pageScale, _pageEffect, _dark, _darkScale, _darkEffect; // See Under.

    private Glide(nint hwnd, Size size) => (_hwnd, _size) = (hwnd, size);

    /// <summary>Takes over how a child window is shown. Null when Windows cannot do this: then show and hide the window as it is.</summary>
    public static Glide? Take(nint main, nint child, Look at) => GetClientRect(child, out var r) && r.R > 0 && r.B > 0 ? Take(main, child, 0, new(r.R, r.B), at) : null;

    /// <summary>Shows a still picture over everything in the main window, to move it in the same way. It has to stay until this is disposed.</summary>
    internal static Glide? Of(nint main, Still still, Look at) => Take(main, 0, still.Content, new(still.Width, still.Height), at);

    private static Glide? Take(nint main, nint child, nint content, Size size, Look at)
    {
        var g = new Glide(child, size);
        try
        {
            if (_device == 0)
            {
                var id = new Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"); // IDCompositionDevice
                Check(DCompositionCreateDevice(0, in id, out _device));
            }
            if (child != 0) Offer(child);
            nint p;
            Check(((delegate* unmanaged<nint, nint, int, nint*, int>)At(_device, 6))(_device, main, 1, &p)); g._target = p;
            Check(((delegate* unmanaged<nint, nint*, int>)At(_device, 7))(_device, &p)); g._frame = p;
            Check(((delegate* unmanaged<nint, nint*, int>)At(_device, 7))(_device, &p)); g._picture = p;
            if (child != 0)
            {
                Check(((delegate* unmanaged<nint, nint, nint*, int>)At(_device, 11))(_device, child, &p)); g._surface = p;
            }
            Check(((delegate* unmanaged<nint, nint*, int>)At(_device, 23))(_device, &p)); g._effect = p;
            Check(((delegate* unmanaged<nint, nint*, int>)At(_device, 24))(_device, &p)); g._clip = p;
            Check(((delegate* unmanaged<nint, nint*, int>)At(_device, 13))(_device, &p)); g._scale = p;
            Set(g._picture, 15, child != 0 ? g._surface : content);
            Set(g._picture, 7, g._scale);
            Set(g._picture, 11, 1); // Smooth when scaled.
            Set(g._frame, 10, g._effect);
            Set(g._frame, 13, g._clip);
            Check(((delegate* unmanaged<nint, nint, int, nint, int>)At(g._frame, 16))(g._frame, g._picture, 1, 0));
            Set(g._target, 3, g._frame);
            g.Move(at, at, 0);
            if (child != 0) Cloak(child, true);
            return g;
        }
        catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException)
        {
            VlcEngine.Log("glide: " + e.Message);
            g.Dispose();
            return null;
        }
    }

    /// <summary>Makes a child window one that can be taken, without it being seen.</summary>
    private static void Offer(nint child)
    {
        SetWindowLongPtrW(child, -20, GetWindowLongPtrW(child, -20) | Layered);
        if (!IsWindowVisible(child))
        {
            // Only a window that is shown can be taken. Fully transparent, so it is not seen on its way.
            SetLayeredWindowAttributes(child, 0, 0, 2);
            ShowWindow(child, 8);
            Cloak(child, true);
        }
        SetLayeredWindowAttributes(child, 0, 255, 2);
    }

    /// <summary>Lays what a dissolve draws over the picture. It is seen only inside of what the picture is seen through. The dissolve has to stay until
    /// <see cref="Unlay"/>, or until this is disposed. False when Windows cannot do this.</summary>
    /// <param name="instead">The picture itself goes at the same moment, so what is under it shows through the dissolve.</param>
    internal bool Lay(Dissolve dissolve, Point at, bool instead)
    {
        if (Gone) return false;
        try
        {
            nint p;
            Check(((delegate* unmanaged<nint, nint*, int>)At(_device, 7))(_device, &p)); _over = p;
            Set(_over, 15, dissolve.Content);
            Value(_over, 4, at.X, at.X, 0, 0);
            Value(_over, 6, at.Y, at.Y, 0, 0);
            Check(((delegate* unmanaged<nint, nint, int, nint, int>)At(_frame, 16))(_frame, _over, 1, _picture));
            if (instead) Set(_picture, 15, 0);
            Check(((delegate* unmanaged<nint, int>)At(_device, 3))(_device));
            return true;
        }
        catch (COMException e)
        {
            VlcEngine.Log("glide: " + e.Message);
            return false;
        }
    }

    /// <summary>Takes it off again, before it goes. What it covered is not to be seen any more, so nothing else changes.</summary>
    public void Unlay()
    {
        if (_over != 0) Fade(0, 0, 0);
    }

    /// <summary>Puts a picture around the window, which is not cut off with it and moves in step with it. It is given back with this, or when null takes its place.</summary>
    /// <param name="at">Where it is until <see cref="Move"/>.</param>
    internal void Surround(Still? picture, Rect at)
    {
        if (Gone) { picture?.Dispose(); return; }
        var before = _ringPicture;
        try
        {
            if (_root == 0)
            {
                if (picture is null) return;
                nint p;
                Check(((delegate* unmanaged<nint, nint*, int>)At(_device, 7))(_device, &p)); _root = p;
                Check(((delegate* unmanaged<nint, nint*, int>)At(_device, 7))(_device, &p)); _ring = p;
                Check(((delegate* unmanaged<nint, nint*, int>)At(_device, 13))(_device, &p)); _ringScale = p;
                Check(((delegate* unmanaged<nint, nint*, int>)At(_device, 23))(_device, &p)); _ringEffect = p;
                Set(_ring, 7, _ringScale);
                Set(_ring, 10, _ringEffect);
                Set(_ring, 11, 1);
                Set(_target, 3, _root); // First, because a picture can hang in one place only.
                Check(((delegate* unmanaged<nint, nint, int, nint, int>)At(_root, 16))(_root, _frame, 1, 0));
                Check(((delegate* unmanaged<nint, nint, int, nint, int>)At(_root, 16))(_root, _ring, 1, _frame));
            }
            Set(_ring, 15, picture?.Content ?? 0);
            _ringPicture = picture;
            if (picture is not null) Around(at, at, 1, 1, 0, 0);
            Check(((delegate* unmanaged<nint, int>)At(_device, 3))(_device));
        }
        catch (COMException e)
        {
            VlcEngine.Log("glide: " + e.Message);
            if (_ringPicture != picture) picture?.Dispose();
        }
        if (before != _ringPicture) before?.Dispose();
    }

    /// <summary>
    /// Puts a picture of a whole page behind everything here, over the window itself. It covers the window and settles into its place while what is in
    /// front moves, so nothing that the window draws meanwhile is seen or waited for. Both pictures have to stay until this is disposed.
    /// </summary>
    /// <param name="near">How much larger it is at first.</param>
    /// <param name="dark">One dot of black, which lies over the page at first with this much of its strength.</param>
    /// <returns>False when Windows cannot do it. Then the window shows as before.</returns>
    internal bool Under(Still page, Size window, double near, Still dark, double strength, int ms)
    {
        if (Gone || _root != 0) return false;
        try
        {
            nint Visual() { nint v; Check(((delegate* unmanaged<nint, nint*, int>)At(_device, 7))(_device, &v)); return v; }
            nint Made(int slot) { nint v; Check(((delegate* unmanaged<nint, nint*, int>)At(_device, slot))(_device, &v)); return v; }
            _root = Visual();
            (_page, _pageScale, _pageEffect) = (Visual(), Made(13), Made(23));
            (_dark, _darkScale, _darkEffect) = (Visual(), Made(13), Made(23));
            foreach (var (v, scale, effect, picture) in new[] { (_page, _pageScale, _pageEffect, page), (_dark, _darkScale, _darkEffect, dark) })
            {
                Set(v, 15, picture.Content);
                Set(v, 7, scale);
                Set(v, 10, effect);
                Set(v, 11, 1);
            }
            var (x, y) = (window.Width / page.Width, window.Height / page.Height);
            Value(_pageScale, 4, x * near, x, ms, 0);
            Value(_pageScale, 6, y * near, y, ms, 0);
            Value(_page, 4, window.Width * (1 - near) / 2, 0, ms, 0);
            Value(_page, 6, window.Height * (1 - near) / 2, 0, ms, 0);
            Value(_darkScale, 4, 0, window.Width / dark.Width, 0, 0);
            Value(_darkScale, 6, 0, window.Height / dark.Height, 0, 0);
            Value(_darkEffect, 4, strength, 0, ms, 0);
            Set(_target, 3, _root); // First, because a picture can hang in one place only.
            nint below = 0;
            foreach (var v in new[] { _page, _dark, _frame })
            {
                Check(((delegate* unmanaged<nint, nint, int, nint, int>)At(_root, 16))(_root, v, 1, below));
                below = v;
            }
            return true; // Seen with the next movement, in the same picture of the screen.
        }
        catch (COMException e)
        {
            VlcEngine.Log("glide: " + e.Message);
            return false;
        }
    }

    /// <summary>The page behind melts into what the window itself shows by now.</summary>
    internal void Lift(int ms)
    {
        if (Gone || _pageEffect == 0) return;
        Value(_pageEffect, 4, 1, 0, ms, 0);
        Check(((delegate* unmanaged<nint, int>)At(_device, 3))(_device));
    }

    /// <summary>Moves that picture with the next <see cref="Move"/>, which has to follow at once.</summary>
    internal void Around(Rect from, Rect to, double shown, double then, int ms, int fade)
    {
        if (Gone || _ringPicture is not { } p) return;
        Value(_ringScale, 4, from.Width / p.Width, to.Width / p.Width, ms, 0);
        Value(_ringScale, 6, from.Height / p.Height, to.Height / p.Height, ms, 0);
        Value(_ring, 4, from.X, to.X, ms, 0);
        Value(_ring, 6, from.Y, to.Y, ms, 0);
        Value(_ringEffect, 4, shown, then, fade, 0);
    }

    /// <summary>The window may have another size than when it was taken.</summary>
    public void Refit() { if (GetClientRect(_hwnd, out var r) && r.R > 0 && r.B > 0) _size = new(r.R, r.B); }

    /// <summary>Goes from one look to another, quickly at first and then settling.</summary>
    /// <param name="both">Sets off gently too.</param>
    public void Move(Look from, Look to, int ms, int delay = 0, bool both = false)
    {
        if (Gone) return;
        Value(_scale, 4, from.Window.Width / _size.Width, to.Window.Width / _size.Width, ms, delay, both);
        Value(_scale, 6, from.Window.Height / _size.Height, to.Window.Height / _size.Height, ms, delay, both);
        Value(_picture, 4, from.Window.X, to.Window.X, ms, delay, both);
        Value(_picture, 6, from.Window.Y, to.Window.Y, ms, delay, both);
        Value(_clip, 4, from.Seen.Left, to.Seen.Left, ms, delay, both);
        Value(_clip, 6, from.Seen.Top, to.Seen.Top, ms, delay, both);
        Value(_clip, 8, from.Seen.Right, to.Seen.Right, ms, delay, both);
        Value(_clip, 10, from.Seen.Bottom, to.Seen.Bottom, ms, delay, both);
        for (var slot = 12; slot <= 26; slot += 2) Value(_clip, slot, from.Corner, to.Corner, ms, delay, both);
        Fade(from.Opacity, to.Opacity, ms, delay);
    }

    public void Fade(double from, double to, int ms, int delay = 0)
    {
        if (Gone) return;
        Value(_effect, 4, from, to, ms, delay);
        Check(((delegate* unmanaged<nint, int>)At(_device, 3))(_device));
    }

    /// <summary>Sets a property. Each has two methods side by side: first the one that takes an animation, then the one for a plain number.</summary>
    private static void Value(nint target, int slot, double from, double to, int ms, int delay, bool both = false)
    {
        if (ms <= 0 || Math.Abs(from - to) < 1e-6)
        {
            Check(((delegate* unmanaged<nint, float, int>)At(target, slot))(target, (float)to));
            return;
        }
        nint a;
        Check(((delegate* unmanaged<nint, nint*, int>)At(_device, 25))(_device, &a));
        try
        {
            // from + (to - from) * (1 - (1 - t)^3), written out as a polynomial.
            var (d, t, start) = (to - from, ms / 1000.0, delay / 1000.0);
            var cubic = (delegate* unmanaged<nint, double, float, float, float, float, int>)At(a, 5);
            if (start > 0) Check(cubic(a, 0, (float)from, 0, 0, 0));
            if (both)
            {
                // The first half is 4t^3, the second the same from the other end.
                Check(cubic(a, start, (float)from, 0, 0, (float)(4 * d / (t * t * t))));
                Check(cubic(a, start + t / 2, (float)(from + d / 2), (float)(3 * d / t), (float)(-6 * d / (t * t)), (float)(4 * d / (t * t * t))));
            }
            else Check(cubic(a, start, (float)from, (float)(3 * d / t), (float)(-3 * d / (t * t)), (float)(d / (t * t * t))));
            Check(((delegate* unmanaged<nint, double, float, int>)At(a, 8))(a, start + t, (float)to));
            Set(target, slot - 1, a);
        }
        finally { Marshal.Release(a); }
    }

    /// <summary>It was given back, because something else came in front while whoever moves it was waiting. Nothing moves any more then.</summary>
    private bool Gone => _frame == 0;

    /// <summary>Gives the window back. It shows itself again unless it has been hidden in the meantime.</summary>
    public void Dispose()
    {
        if (_hwnd != 0) Cloak(_hwnd, false);
        if (_target != 0)
        {
            ((delegate* unmanaged<nint, nint, int>)At(_target, 3))(_target, 0);
            ((delegate* unmanaged<nint, int>)At(_device, 3))(_device);
        }
        foreach (var p in new[] { _target, _frame, _picture, _surface, _effect, _clip, _scale, _over, _ring, _ringScale, _ringEffect, _page, _pageScale, _pageEffect, _dark, _darkScale, _darkEffect, _root }) if (p != 0) Marshal.Release(p);
        _root = _ring = _ringScale = _ringEffect = _page = _pageScale = _pageEffect = _dark = _darkScale = _darkEffect = 0;
        _ringPicture?.Dispose();
        _ringPicture = null;
        _target = _frame = _picture = _surface = _effect = _clip = _scale = _over = 0;
        if (_hwnd != 0) SetWindowLongPtrW(_hwnd, -20, GetWindowLongPtrW(_hwnd, -20) & ~Layered);
    }

    private const nint Layered = 0x80000;
    private static nint At(nint p, int slot) => (*(nint**)p)[slot];
    private static void Set(nint p, int slot, nint value) => Check(((delegate* unmanaged<nint, nint, int>)At(p, slot))(p, value));
    private static void Check(int hr) { if (hr < 0) throw new COMException($"DirectComposition 0x{hr:X8}", hr); }
    private static void Cloak(nint hwnd, bool on) 
    {
        var v = on ? 1 : 0;
        var hr = DwmSetWindowAttribute(hwnd, 13, ref v, 4);
        if (hr < 0) VlcEngine.Log($"glide: cloak {on} 0x{hr:X8}");
    }

    private struct Box { public int L, T, R, B; }
    [DllImport("dcomp")] private static extern int DCompositionCreateDevice(nint dxgi, in Guid id, out nint device);
    [DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32")] private static extern bool ShowWindow(nint hwnd, int how);
    [DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Box r);
    [DllImport("user32")] private static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32")] private static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32")] private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
}
