using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>A still picture of what a window shows, video included. Windows makes it, so HDR comes out in ordinary colours.</summary>
internal static class WindowPicture
{
    /// <summary>Null when there is nothing to see in it, such as for a protected film.</summary>
    public static Task<BitmapSource?> Take(nint window) => Task.Run(() =>
    {
        if (!GetClientRect(window, out var r) || r.R <= 0 || r.B <= 0) return null;
        var screen = GetDC(0);
        var dc = CreateCompatibleDC(screen);
        var bmp = CreateCompatibleBitmap(screen, r.R, r.B);
        var old = SelectObject(dc, bmp);
        try
        {
            if (!PrintWindow(window, dc, 3)) return null; // Only its inside, and also what the graphics card draws.
            SelectObject(dc, old);
            var picture = Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            picture.Freeze();
            return IsBlack(picture) ? null : picture;
        }
        catch (Exception e) when (e is COMException or OutOfMemoryException) { return null; }
        finally
        {
            SelectObject(dc, old);
            DeleteObject(bmp);
            DeleteDC(dc);
            ReleaseDC(0, screen);
        }
    });

    private static bool IsBlack(BitmapSource picture)
    {
        // A few lines are enough.
        var line = new byte[picture.PixelWidth * 4];
        for (var i = 1; i < 16; i++)
        {
            picture.CopyPixels(new Int32Rect(0, picture.PixelHeight * i / 16, picture.PixelWidth, 1), line, line.Length, 0);
            for (var x = 0; x < line.Length; x++) if (x % 4 != 3 && line[x] > 12) return false;
        }
        return true;
    }

    private struct Box { public int L, T, R, B; }
    [DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Box r);
    [DllImport("user32")] private static extern bool PrintWindow(nint h, nint dc, uint flags);
    [DllImport("user32")] private static extern nint GetDC(nint h);
    [DllImport("user32")] private static extern int ReleaseDC(nint h, nint dc);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateCompatibleBitmap(nint dc, int w, int h);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint o);
    [DllImport("gdi32")] private static extern bool DeleteDC(nint dc);
}
