using System.Runtime.InteropServices;

namespace VibeCast.Core;

/// <summary>How much of the processor something short may take, by what the rest of the PC needs right now.</summary>
public sealed class Cores
{
    /// <summary>The cores this program may use, each counted once however many threads it runs.</summary>
    public static int Count { get; } = Math.Max(1, Math.Min(Read(), Environment.ProcessorCount));

    private long _idle, _all;

    /// <summary>From here on it is looked at how busy the PC is.</summary>
    public void Look() => (_idle, _all) = Times();

    /// <summary>So many threads for work in which all of them wait for the slowest.</summary>
    public int Free(int most)
    {
        var (idle, all) = Times();
        var busy = _all > 0 && all > _all ? 1 - (idle - _idle) / (double)(all - _all) : 0;
        return Share(Count, Environment.ProcessorCount, busy, most);
    }

    /// <summary>
    /// A core that runs two threads has room for this beside something else, which was measured with most of them in use. One that runs a single thread
    /// has not: with one thread more than there are free cores it takes many times as long. So those in use are left out, and one for what comes meanwhile.
    /// </summary>
    /// <param name="places">The threads that can run at once.</param>
    /// <param name="busy">The part of the processor that is in use, from 0 to 1.</param>
    public static int Share(int cores, int places, double busy, int most) =>
        Math.Clamp(places > cores ? cores : cores - 1 - (int)Math.Round(Math.Clamp(busy, 0, 1) * cores), Math.Min(2, cores), Math.Max(2, most));

    private static (long Idle, long All) Times() => OperatingSystem.IsWindows() && GetSystemTimes(out var idle, out var kernel, out var user) ? (idle, kernel + user) : default; // The idle time is a part of the kernel's.

    private static int Read()
    {
        const int entry = 32; // SYSTEM_LOGICAL_PROCESSOR_INFORMATION in 64 bits, whose kind is at 8. 0 is a core.
        if (!OperatingSystem.IsWindows()) return Environment.ProcessorCount;
        var size = 0;
        GetLogicalProcessorInformation(null, ref size);
        var all = new byte[size];
        return size > 0 && GetLogicalProcessorInformation(all, ref size) ? Enumerable.Range(0, size / entry).Count(i => BitConverter.ToInt32(all, i * entry + 8) == 0) : Environment.ProcessorCount / 2;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLogicalProcessorInformation([Out] byte[]? to, ref int size);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
}
