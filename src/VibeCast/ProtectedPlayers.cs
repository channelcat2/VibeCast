using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>
/// The browser's helpers for protected 4K films (PlayReady through Media Foundation).
/// One that outlives its page, because the page was only put to sleep, keeps every later film in any service from starting.
/// </summary>
internal static class ProtectedPlayers
{
    private const string Broker = "media.mojom.MediaFoundationServiceBroker";
    private const int QueryLimitedInformation = 0x1000;
    private const int CommandLineInformation = 60;
    private const uint InfoLengthMismatch = 0xC0000004;

    /// <summary>The helpers of this app's browser that were started before a moment.</summary>
    public static List<(int Pid, DateTime Start)> Before(DateTime moment)
    {
        var ours = Path.Combine(Settings.Folder, "Web");
        var found = new List<(int, DateTime)>();
        foreach (var p in Process.GetProcessesByName("msedgewebview2"))
        {
            using (p)
            {
                try
                {
                    var start = p.StartTime;
                    if (start >= moment) continue;
                    if (CommandLine(p.Id) is { } line
                        && line.Contains(Broker, StringComparison.OrdinalIgnoreCase)
                        && line.Contains(ours, StringComparison.OrdinalIgnoreCase))
                        found.Add((p.Id, start));
                }
                catch (Exception e) { Debug.WriteLine(e.Message); } // Gone, or not ours to read.
            }
        }
        return found;
    }

    /// <summary>Ends the helpers, unless a process id has since gone to another program.</summary>
    public static void End(List<(int Pid, DateTime Start)> players)
    {
        foreach (var (pid, start) in players)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                if (p.StartTime == start) p.Kill();
            }
            catch (Exception e) { Debug.WriteLine(e.Message); } // Already gone.
        }
    }

    private static string? CommandLine(int pid)
    {
        var handle = OpenProcess(QueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var size = 1024;
            for (var tries = 0; tries < 4; tries++)
            {
                var buffer = Marshal.AllocHGlobal(size);
                try
                {
                    var status = NtQueryInformationProcess(handle, CommandLineInformation, buffer, size, out var needed);
                    if (status == InfoLengthMismatch) { size = Math.Max(needed, size * 2); continue; }
                    if (status != 0) return null;
                    var text = Marshal.PtrToStructure<UnicodeString>(buffer);
                    return text.Buffer == IntPtr.Zero ? null : Marshal.PtrToStringUni(text.Buffer, text.Length / 2);
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            return null;
        }
        finally { CloseHandle(handle); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(int access, bool inherit, int pid);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("ntdll.dll")]
    private static extern uint NtQueryInformationProcess(IntPtr process, int infoClass, IntPtr info, int length, out int returned);
}
