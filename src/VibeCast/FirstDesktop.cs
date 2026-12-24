#if DEBUG
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace VibeCast;

/// <summary>
/// Debug builds only, and only with VIBECAST_DESKTOP=first. Keeps the windows of a scripted check on Desktop 1 of Windows' virtual desktops, so
/// whoever uses the PC on another one sees nothing of it. Everything else runs unseen, see TestCopy. Also part of VibeCast.Updating.
/// </summary>
internal static class FirstDesktop
{
    /// <summary>VIBECAST_DESKTOP=current leaves the window on the desktop in use, for a check somebody wants to watch.</summary>
    private static readonly bool Wanted = Environment.GetEnvironmentVariable("VIBECAST_WINDOW") is { Length: > 0 }
        && Environment.GetEnvironmentVariable("VIBECAST_DESKTOP") != "current" && !Unseen;

    /// <summary>
    /// Runs on a desktop of its own that is never shown. It has a keyboard focus of its own, apart from
    /// everybody's, so a check may activate the window there and see where keys go.
    /// </summary>
    public static bool Unseen
    {
        get
        {
            var name = new char[80];
            return GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()), 2, name, 160, out _) && new string(name).TrimEnd('\0') == UnseenName;
        }
    }
    public const string UnseenName = "VibeCastUnseen"; // Plugins know it too.

    /// <summary>Whether there is a Desktop 1 and somebody uses another one.</summary>
    public static bool Free()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops");
        return First() is { } first && key?.GetValue("CurrentVirtualDesktop") is byte[] { Length: 16 } now && new Guid(now) != first;
    }

    /// <summary>Hides a window that is about to be shown. Windows can only move it to another desktop once it is up.</summary>
    public static void Prepare(IntPtr window)
    {
        if (!Wanted) return;
        Cloak(window, true);
        if (_hook == IntPtr.Zero) _hook = SetWindowsHookExW(5, Refuse, IntPtr.Zero, GetCurrentThreadId());
    }

    /// <summary>Lets the next steps bring a window to the front, for a check that needs the real keyboard.</summary>
    public static bool MayActivate { get; set; }

    /// <summary>How often a window was kept from coming to the front.</summary>
    public static int Refused { get; private set; }

    /// <summary>
    /// Windows asks this before it activates a window of the program, whoever wants it: WPF, the browser, or Windows itself after another
    /// window closed. An activated window on another desktop makes Windows switch to that desktop. Only a real click gets through.
    /// </summary>
    private static readonly HookProc Refuse = (code, window, how) =>
    {
        if (code != 5 || MayActivate || Marshal.ReadInt32(how) != 0) return CallNextHookEx(IntPtr.Zero, code, window, how);
        Refused++;
        return (IntPtr)1;
    };
    private static IntPtr _hook;
    private delegate IntPtr HookProc(int code, IntPtr window, IntPtr how);

    /// <summary>Moves the window, now that it is up, and lets it be seen there. Windows it owns follow it. Says what came of it.</summary>
    public static string Settle(IntPtr window)
    {
        if (!Wanted) return Unseen ? "desktop: its own, unseen" : "desktop: the one in use";
        try
        {
            var manager = (IVirtualDesktopManager)new VirtualDesktopManager();
            var said = "desktop: only one";
            if (First() is { } first)
            {
                var result = manager.MoveWindowToDesktop(window, ref first);
                said = result == 0 ? "desktop: 1" : $"desktop: NOT MOVED, 0x{result:X8}";
            }
            // Nobody may be interrupted on Desktop 1 either: behind everything that is open there.
            if (manager.IsWindowOnCurrentVirtualDesktop(window, out var here) == 0 && here)
            {
                SetWindowPos(window, (IntPtr)1, 0, 0, 0, 0, 0x13);
                said += ", in use, so behind the other windows";
            }
            return said;
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { return "desktop: NOT MOVED, " + e.Message; }
        finally { Cloak(window, false); }
    }

    /// <summary>Whether the window is on the desktop in use. Giving one elsewhere the keyboard would make Windows switch to it.</summary>
    public static bool InUse(IntPtr window)
    {
        try { return ((IVirtualDesktopManager)new VirtualDesktopManager()).IsWindowOnCurrentVirtualDesktop(window, out var here) == 0 && here; }
        catch (Exception e) when (e is COMException or InvalidCastException) { Debug.WriteLine(e.Message); return false; }
    }

    /// <summary>Windows keeps the ids of all desktops in their order, 16 bytes each. There are none until a second one was made.</summary>
    private static Guid? First()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops");
        if (key?.GetValue("VirtualDesktopIDs") is not byte[] { Length: >= 16 } all) return null;
        var id = new byte[16];
        Array.Copy(all, id, 16);
        return new Guid(id);
    }

    private static void Cloak(IntPtr window, bool on)
    {
        var value = on ? 1 : 0;
        DwmSetWindowAttribute(window, 13, ref value, 4);
    }

    [ComImport, Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a")] private class VirtualDesktopManager;

    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr window, [MarshalAs(UnmanagedType.Bool)] out bool here);
        [PreserveSig] int GetWindowDesktopId(IntPtr window, out Guid desktop);
        [PreserveSig] int MoveWindowToDesktop(IntPtr window, ref Guid desktop);
    }

    [DllImport("user32")] private static extern IntPtr SetWindowsHookExW(int kind, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    [DllImport("user32")] private static extern IntPtr GetThreadDesktop(uint thread);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool GetUserObjectInformationW(IntPtr what, int kind, [Out] char[] name, int bytes, out int needed);
    [DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);
    [DllImport("user32")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
#endif
