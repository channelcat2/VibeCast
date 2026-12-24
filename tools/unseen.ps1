# A Debug build does this by itself now, see src/VibeCast/TestCopy.cs. This is for limits on time, and for worktrees from before that.
# Starts the Debug build on a Windows desktop that is never shown and waits for it. That desktop has a keyboard focus of its own,
# so the script steps "focus" and "hit" can check where keys go without taking anybody's keyboard. The VIBECAST_ variables apply.
#   $env:VIBECAST_WINDOW = '1280x720'; $env:VIBECAST_DATA = "$scratch\data"; $env:VIBECAST_SCRIPT = 'wait:3000;focus:window;hit:27;where;quit'
#   .\tools\unseen.ps1
param([int]$Seconds = 170)
if (-not $env:VIBECAST_WINDOW -or -not $env:VIBECAST_DATA) { throw 'Set VIBECAST_WINDOW and VIBECAST_DATA first.' }
$exe = Join-Path $PSScriptRoot '..\src\VibeCast\bin\Debug\net10.0-windows10.0.19041.0\win-x64\VibeCast.exe' | Resolve-Path
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Unseen
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Startup { public int Size; public string Reserved, Desktop, Title; public int X, Y, W, H, Cols, Rows, Fill, Flags; public short Show, R2; public IntPtr R3, In, Out, Err; }
    [StructLayout(LayoutKind.Sequential)] struct Info { public IntPtr Process, Thread; public int Id, ThreadId; }
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktopW(string name, IntPtr a, IntPtr b, int flags, uint access, IntPtr c);
    [DllImport("user32")] static extern bool CloseDesktop(IntPtr d);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, string line, IntPtr a, IntPtr b, bool inherit, int flags, IntPtr env, string dir, ref Startup s, out Info i);
    [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32")] static extern bool TerminateProcess(IntPtr h, uint code);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    public static bool Run(string exe, uint ms)
    {
        var desktop = CreateDesktopW("VibeCastUnseen", IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        try
        {
            var s = new Startup { Desktop = "WinSta0\\VibeCastUnseen" };
            s.Size = Marshal.SizeOf(typeof(Startup));
            Info i;
            if (!CreateProcessW(exe, null, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, null, ref s, out i)) throw new System.ComponentModel.Win32Exception();
            var ended = WaitForSingleObject(i.Process, ms) == 0;
            if (!ended) TerminateProcess(i.Process, 1);
            CloseHandle(i.Thread); CloseHandle(i.Process);
            return ended;
        }
        finally { CloseDesktop(desktop); }
    }
}
'@
if (-not [Unseen]::Run($exe.Path, $Seconds * 1000)) { Write-Error "Stopped after $Seconds seconds." }
