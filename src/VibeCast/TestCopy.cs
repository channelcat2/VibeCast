#if DEBUG
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>
/// Debug builds only. A copy that was started to try something never shows on the screen of whoever uses the PC: it starts itself again on a
/// Windows desktop that is never shown, and waits for that. All its windows are there, those of its browsers too, and it has a keyboard focus of its own.
/// </summary>
internal static class TestCopy
{
    /// <summary>
    /// Whether this process has nothing more to do. VIBECAST_DESKTOP=current shows the copy on the desktop in use, for somebody who asked to see it.
    /// VIBECAST_DESKTOP=first puts it on Desktop 1 of Windows' virtual desktops, and only when nobody is there.
    /// </summary>
    public static bool Elsewhere()
    {
        var where = Environment.GetEnvironmentVariable("VIBECAST_DESKTOP");
        if (FirstDesktop.Unseen || where == "current") return false;
        if (Dev.Size is null) return No("A Debug build needs VIBECAST_WINDOW, such as 1280x720. To see it on the desktop in use, set VIBECAST_DESKTOP=current.");
        if (where == "first") return FirstDesktop.Free() ? false : No("Desktop 1 is in use, or there is only one. Without VIBECAST_DESKTOP the copy runs where nobody sees it.");
        Environment.ExitCode = Run(Environment.ProcessPath!, Environment.CommandLine);
        return true;
    }

    private static bool No(string why)
    {
        Console.Error.WriteLine(why);
        Environment.ExitCode = 2;
        return true;
    }

    private static int Run(string exe, string line)
    {
        var desktop = CreateDesktopW(FirstDesktop.UnseenName, 0, 0, 0, 0x10000000, 0);
        if (desktop == 0) throw new Win32Exception();
        // Whoever stops this process stops the copy as well.
        var job = CreateJobObjectW(0, null);
        var limits = new Limits { Flags = 0x2000 };
        if (job == 0 || !SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<Limits>())) throw new Win32Exception();
        var start = new Startup { Size = Marshal.SizeOf<Startup>(), Desktop = @"WinSta0\" + FirstDesktop.UnseenName, Flags = 0x100, In = GetStdHandle(-10), Out = GetStdHandle(-11), Error = GetStdHandle(-12) };
        if (!CreateProcessW(exe, line.ToCharArray().Append('\0').ToArray(), 0, 0, true, 4, 0, null, ref start, out var copy)) throw new Win32Exception();
        if (!AssignProcessToJobObject(job, copy.Process)) { TerminateProcess(copy.Process, 1); throw new Win32Exception(); }
        ResumeThread(copy.Thread);
        WaitForSingleObject(copy.Process, uint.MaxValue);
        GetExitCodeProcess(copy.Process, out var code);
        // It may have started its successor, after an update or a crash. Browsers get a moment to close.
        for (var alone = Stopwatch.StartNew(); Left(job) is { Count: > 0 } left && (left.Any(IsOurs) || alone.ElapsedMilliseconds < 5000);) Thread.Sleep(100);
        CloseHandle(job); // Ends what is still there.
        CloseDesktop(desktop);
        return code;
    }

    private static List<int> Left(nint job)
    {
        var all = new nint[1 + 512]; // Two counts of 4 bytes each, and the ids.
        if (!QueryInformationJobObject(job, 3, all, all.Length * nint.Size, 0) && Marshal.GetLastWin32Error() != 234) return [];
        return all.Skip(1).Take((int)(all[0] >> 32)).Select(id => (int)id).ToList();
    }

    private static bool IsOurs(int id)
    {
        try { using var p = Process.GetProcessById(id); return p.ProcessName.StartsWith("VibeCast", StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Startup { public int Size; public string? Reserved, Desktop, Title; public int X, Y, W, H, Columns, Rows, Fill, Flags; public short Show, More; public nint Data, In, Out, Error; }
    [StructLayout(LayoutKind.Sequential)] private struct Started { public nint Process, Thread; public int Id, ThreadId; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Limits
    {
        public long ProcessTime, JobTime; public int Flags; public nuint Least, Most; public int Processes; public nuint Affinity; public int Priority, Scheduling;
        public ulong A, B, C, D, E, F; public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateDesktopW(string name, nint device, nint mode, int flags, uint access, nint security);
    [DllImport("user32")] private static extern bool CloseDesktop(nint desktop);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CreateProcessW(string app, char[] line, nint a, nint b, bool inherit, int flags, nint environment, string? folder, ref Startup start, out Started started);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateJobObjectW(nint security, string? name);
    [DllImport("kernel32", SetLastError = true)] private static extern bool SetInformationJobObject(nint job, int kind, ref Limits limits, int size);
    [DllImport("kernel32", SetLastError = true)] private static extern bool QueryInformationJobObject(nint job, int kind, [Out] nint[] into, int size, nint used);
    [DllImport("kernel32", SetLastError = true)] private static extern bool AssignProcessToJobObject(nint job, nint process);
    [DllImport("kernel32")] private static extern nint GetStdHandle(int which);
    [DllImport("kernel32")] private static extern int ResumeThread(nint thread);
    [DllImport("kernel32")] private static extern uint WaitForSingleObject(nint what, uint ms);
    [DllImport("kernel32")] private static extern bool GetExitCodeProcess(nint process, out int code);
    [DllImport("kernel32")] private static extern bool TerminateProcess(nint process, int code);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint what);
}
#endif
