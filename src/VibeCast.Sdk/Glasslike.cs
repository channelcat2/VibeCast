using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;

namespace VibeCast;

/// <summary>
/// A window one can see through that Windows itself puts together with what is under it. A layered one, WPF's usual way, is copied from the graphics card to
/// the memory and back for each picture, which at 4K takes longer than the picture lasts.
/// </summary>
internal static class Glasslike
{
    /// <summary>For a window that isn't layered. Its background has to be clear.</summary>
    public static void Make(HwndSource source)
    {
        source.CompositionTarget!.BackgroundColor = Colors.Transparent;
        // All of it is frame as far as Windows is concerned, and there it goes by how clear each point is.
        var all = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        _ = DwmExtendFrameIntoClientArea(source.Handle, ref all);
        Say(source.Handle, 3, 1); // Windows adds no movement of its own when it comes and goes,
        Say(source.Handle, 33, 1); // no round corners
        Say(source.Handle, 34, unchecked((int)0xFFFFFFFE)); // and no line around it.
    }

    /// <summary>It is there for WPF, which draws in it, and Windows leaves it out.</summary>
    public static void Hide(nint window, bool on) => Say(window, 13, on ? 1 : 0);

    private static void Say(nint window, int what, int value) => _ = DwmSetWindowAttribute(window, what, ref value, 4);

    [DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(nint window, int what, ref int value, int size);
    private struct Margins { public int Left, Right, Top, Bottom; }
    [DllImport("dwmapi")] private static extern int DwmExtendFrameIntoClientArea(nint window, ref Margins m);
}
