using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>
/// Whether what a window shows changes, going by a few of its dots. What VibeCast draws says nothing about that: a picture can be finished in time and
/// still never reach the screen.
/// </summary>
internal static class WindowLooks
{
    private const int Dots = 240, Lines = 3;
    /// <summary>All of them are black, or Windows keeps no picture of the window, as on a desktop that is never shown.</summary>
    private const uint Black = 0;

    /// <summary>A number that is another one as soon as one of the dots is. They are in the upper half, where a theme can be seen best.</summary>
    public static uint At(nint window)
    {
        if (!GetClientRect(window, out var r) || r.R < Dots) return 0;
        var from = GetDC(window);
        var to = CreateCompatibleDC(0);
        var bmp = CreateCompatibleBitmap(from, Dots, Lines);
        var old = SelectObject(to, bmp);
        for (var i = 0; i < Lines; i++) BitBlt(to, 0, i, Dots, 1, from, r.R * (1 + i) / 4 - Dots / 2, r.B * (2 + i) / 10, 0xCC0020);
        var bits = new uint[Dots * Lines];
        var read = GetBitmapBits(bmp, bits.Length * 4, bits);
        SelectObject(to, old);
        DeleteObject(bmp);
        DeleteDC(to);
        ReleaseDC(window, from);
        if (read == 0) return 0;
        var sum = 0u;
        foreach (var b in bits) sum = sum * 31 + (b & 0xFFFFFF);
        return sum;
    }

    /// <summary>Looks for so many milliseconds, about thirty times a second. Says how often it saw something, and how often that had changed since the time before.</summary>
    /// <param name="ends">Stops looking, as nothing is meant to change any more. Asked on another thread.</param>
    public static async Task<(int Looks, int Changes)> Watch(nint window, int ms, Func<bool>? ends = null)
    {
        var (looks, changes, before, end) = (0, 0, 0u, Environment.TickCount64 + ms);
        while (Environment.TickCount64 < end && ends?.Invoke() != true)
        {
            var now = await Task.Run(() => At(window)).ConfigureAwait(false);
            if (now != Black)
            {
                if (looks++ > 0 && now != before) changes++;
                before = now;
            }
            await Task.Delay(33).ConfigureAwait(false);
        }
        return (looks, changes);
    }

    private struct Box { public int L, T, R, B; }
    [DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Box r);
    [DllImport("user32")] private static extern nint GetDC(nint window);
    [DllImport("user32")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateCompatibleBitmap(nint dc, int w, int h);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32")] private static extern bool BitBlt(nint to, int x, int y, int w, int h, nint from, int fx, int fy, uint how);
    [DllImport("gdi32")] private static extern int GetBitmapBits(nint bmp, int size, uint[] bits);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint o);
    [DllImport("gdi32")] private static extern bool DeleteDC(nint dc);
}
