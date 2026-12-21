using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

namespace VibeCast.RemoteHelper;

/// <summary>Starts VibeCast on the screen of the one it belongs to, with no more rights than that person has.</summary>
public static class Launch
{
    /// <summary>Says to VibeCast that a remote started it. See its Program.cs.</summary>
    private const string Argument = "--from-remote";

    /// <param name="anchor">The updater beside VibeCast's folder, or VibeCast itself when it was not installed.</param>
    /// <param name="unwanted">It was started in some other way meanwhile.</param>
    public static void VibeCast(SecurityIdentifier user, string anchor, Func<bool> unwanted)
    {
        // An update replaces the folder and ends whatever runs from it. It takes seconds, and often starts VibeCast by itself.
        for (var i = 0; i < 120 && Updating(anchor); i++) Thread.Sleep(500);
        if (unwanted() || Updating(anchor)) return;
        var program = Find(anchor);
        if (!File.Exists(program)) return;
        if (Token(user) is not { } token) return; // Not signed in, or on another screen.
        try { Start(token, program); }
        finally { CloseHandle(token); }
    }

    public static string Find(string anchor) => Path.GetFileName(anchor).Equals("Update.exe", StringComparison.OrdinalIgnoreCase)
        ? Path.Combine(Path.GetDirectoryName(anchor)!, "current", "VibeCast.exe") : anchor;

    private static bool Updating(string anchor)
    {
        if (!Path.GetFileName(anchor).Equals("Update.exe", StringComparison.OrdinalIgnoreCase)) return false;
        var found = false;
        foreach (var p in Process.GetProcessesByName("Update"))
            using (p)
                try { found |= string.Equals(p.MainModule!.FileName, anchor, StringComparison.OrdinalIgnoreCase); }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException) { /* Gone, or nobody's business. */ }
        return found;
    }

    /// <summary>The user's own token, from the session that is on a screen now.</summary>
    private static IntPtr? Token(SecurityIdentifier user)
    {
        if (!WTSEnumerateSessionsW(IntPtr.Zero, 0, 1, out var list, out var count)) return null;
        try
        {
            var size = Marshal.SizeOf<Session>();
            foreach (var session in Enumerable.Range(0, count).Select(i => Marshal.PtrToStructure<Session>(list + i * size)).Where(s => s.State == 0))
            {
                if (!WTSQueryUserToken(session.Id, out var token)) continue;
                using (var who = new WindowsIdentity(token)) if (who.User == user) return token;
                CloseHandle(token);
            }
            return null;
        }
        finally { WTSFreeMemory(list); }
    }

    public static int Start(IntPtr token, string program)
    {
        if (!CreateEnvironmentBlock(out var environment, token, false)) throw new Win32Exception();
        var about = new Startup { Size = Marshal.SizeOf<Startup>(), Desktop = @"winsta0\default" };
        try
        {
            if (!CreateProcessAsUserW(token, program, $"\"{program}\" {Argument}", IntPtr.Zero, IntPtr.Zero, false, 0x400, environment, Path.GetDirectoryName(program)!, ref about, out var made)) throw new Win32Exception();
            CloseHandle(made.Thread);
            CloseHandle(made.Process);
            return made.Id;
        }
        finally { DestroyEnvironmentBlock(environment); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Session { public int Id; public IntPtr Name; public int State; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Startup
    {
        public int Size; public string? Reserved, Desktop, Title; public int X, Y, Width, Height, Columns, Rows, Fill, Flags; public short Show, Reserved2; public IntPtr Reserved3, In, Out, Error;
    }
    private struct Made { public IntPtr Process, Thread; public int Id, ThreadId; }

    [DllImport("wtsapi32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool WTSEnumerateSessionsW(IntPtr server, int reserved, int version, out IntPtr sessions, out int count);
    [DllImport("wtsapi32")] private static extern void WTSFreeMemory(IntPtr memory);
    [DllImport("wtsapi32", SetLastError = true)] private static extern bool WTSQueryUserToken(int session, out IntPtr token);
    [DllImport("userenv", SetLastError = true)] private static extern bool CreateEnvironmentBlock(out IntPtr environment, IntPtr token, bool inherit);
    [DllImport("userenv")] private static extern bool DestroyEnvironmentBlock(IntPtr environment);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessAsUserW(IntPtr token, string program, string line, IntPtr process, IntPtr thread, bool inherit, uint flags, IntPtr environment, string folder, ref Startup about, out Made made);
}
