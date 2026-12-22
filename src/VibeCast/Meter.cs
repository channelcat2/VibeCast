#if DEBUG
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace VibeCast;

/// <summary>Debug builds only. What the app, with its browsers, costs over a while: processor time, graphics card, and the pictures it draws.</summary>
internal static class Meter
{
    public static async Task<string> Run(int ms, Func<Task>? meanwhile = null)
    {
        var ids = Family();
        PdhOpenQueryW(null, 0, out var query);
        PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", 0, out var counter);
        var frames = new List<double>();
        TimeSpan last = default;
        // Listening for frames makes WPF draw them, so this is only done when something moves anyway.
        void Frame(object? s, EventArgs e)
        {
            var t = ((RenderingEventArgs)e).RenderingTime;
            if (t == last) return;
            if (last != default) frames.Add((t - last).TotalMilliseconds);
            last = t;
        }
        PdhCollectQueryData(query);
        _ = CyclesPerMs.Value;
        var (before, threadsBefore) = (Cpu(ids), Threads());
        var clock = Stopwatch.StartNew();
        if (meanwhile is not null)
        {
            CompositionTarget.Rendering += Frame;
            await meanwhile();
            CompositionTarget.Rendering -= Frame;
        }
        if (ms > clock.ElapsedMilliseconds) await Task.Delay(ms - (int)clock.ElapsedMilliseconds);
        var (after, threads) = (Cpu(ids), Threads());
        var span = clock.Elapsed.TotalMilliseconds;
        PdhCollectQueryData(query);
        var mine = ids.Select(i => $"pid_{i}_").ToList();
        var gpu = Read(counter).Where(c => mine.Any(c.Name.StartsWith)).GroupBy(c => c.Name[(c.Name.IndexOf("engtype_") + 8)..]).Where(g => g.Sum(c => c.Value) > 0.005)
            .Select(g => $"{g.Key} {g.Sum(c => c.Value):0.00}%").DefaultIfEmpty("none seen");
        PdhCloseQuery(query);
        double Used(Func<int, bool> which) => ids.Where(which).Sum(i => after.GetValueOrDefault(i) - before.GetValueOrDefault(i)) / span * 100;
        var ui = GetCurrentThreadId();
        var busiest = string.Join(" ", threads.Select(t => (t.Key, Used: (t.Value - threadsBefore.GetValueOrDefault(t.Key)) / span * 100)).Where(t => t.Used > 0.05)
            .OrderByDescending(t => t.Used).Take(4).Select(t => $"{(t.Key == ui ? "ui" : "other")} {t.Used:0.0}"));
        frames.Sort();
        var pace = frames.Count == 0 ? "" : $", {frames.Count / span * 1000:0} frames/s, {frames.Count(f => f > 12)} late, median {frames[frames.Count / 2]:0.0} ms, 99% {frames[(int)(frames.Count * .99)]:0.0} ms, worst {frames[^1]:0.0} ms";
        return $"cpu app {Used(i => i == Environment.ProcessId):0.00}%, browser {Used(i => i != Environment.ProcessId):0.00}% of one core ({busiest}); gpu {string.Join(", ", gpu)}{pace}; {Process.GetCurrentProcess().PrivateMemorySize64 >> 20} MB";
    }

    /// <summary>This process and everything it started.</summary>
    private static List<int> Family()
    {
        var parents = new List<(int Id, int Parent)>();
        var snap = CreateToolhelp32Snapshot(2, 0);
        var e = new Entry { Size = Marshal.SizeOf<Entry>() };
        for (var ok = Process32FirstW(snap, ref e); ok; ok = Process32NextW(snap, ref e)) parents.Add((e.Id, e.Parent));
        CloseHandle(snap);
        var all = new List<int> { Environment.ProcessId };
        for (var i = 0; i < all.Count; i++) all.AddRange(parents.Where(p => p.Parent == all[i] && !all.Contains(p.Id)).Select(p => p.Id).ToList());
        return all;
    }

    /// <summary>Milliseconds of work, from the processor's own cycle counts. The usual process times miss work shorter than a clock tick of 16 ms.</summary>
    private static Dictionary<int, double> Cpu(List<int> ids)
    {
        var all = new Dictionary<int, double>();
        foreach (var id in ids)
        {
            var h = OpenProcess(0x1000, false, id);
            if (h == 0) continue;
            if (QueryProcessCycleTime(h, out var cycles)) all[id] = cycles / CyclesPerMs.Value;
            CloseHandle(h);
        }
        return all;
    }

    private static Dictionary<int, double> Threads()
    {
        var all = new Dictionary<int, double>();
        using var me = Process.GetCurrentProcess();
        foreach (ProcessThread t in me.Threads)
        {
            var h = OpenThread(0x800, false, t.Id);
            if (h == 0) continue;
            if (QueryThreadCycleTime(h, out var cycles)) all[t.Id] = cycles / CyclesPerMs.Value;
            CloseHandle(h);
        }
        return all;
    }

    private static readonly Lazy<double> CyclesPerMs = new(() =>
    {
        QueryThreadCycleTime(-2, out var from);
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 100) { }
        QueryThreadCycleTime(-2, out var to);
        return (to - from) / clock.Elapsed.TotalMilliseconds;
    });

    private static List<(string Name, double Value)> Read(nint counter)
    {
        uint size = 0;
        var all = new List<(string, double)>();
        var asked = PdhGetFormattedCounterArrayW(counter, 0x200 | 0x8000, ref size, out _, 0);
        if (size == 0) throw new InvalidOperationException($"No graphics counters: {asked:X}");
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArrayW(counter, 0x200 | 0x8000, ref size, out var count, buffer) is not 0 and var e) throw new InvalidOperationException($"Graphics counters: {e:X}");
            for (var i = 0; i < count; i++) // Name, status, value: 24 bytes.
                if (Marshal.ReadInt32(buffer, i * 24 + 8) is 0 or 1)
                    all.Add((Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, i * 24))!, BitConverter.Int64BitsToDouble(Marshal.ReadInt64(buffer, i * 24 + 16))));
            return all;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Entry { public int Size, Usage, Id; public nint Heap; public int Module, Threads, Parent, Priority, Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File; }
    [DllImport("kernel32")] private static extern nint CreateToolhelp32Snapshot(uint flags, int id);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool Process32FirstW(nint snap, ref Entry e);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool Process32NextW(nint snap, ref Entry e);
    [DllImport("kernel32")] private static extern int GetCurrentThreadId();
    [DllImport("kernel32")] private static extern nint OpenThread(uint access, bool inherit, int id);
    [DllImport("kernel32")] private static extern nint OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32")] private static extern bool QueryProcessCycleTime(nint process, out ulong cycles);
    [DllImport("kernel32")] private static extern bool QueryThreadCycleTime(nint thread, out ulong cycles);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint h);
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern int PdhOpenQueryW(string? source, nint user, out nint query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern int PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);
    [DllImport("pdh")] private static extern int PdhCollectQueryData(nint query);
    [DllImport("pdh")] private static extern int PdhCloseQuery(nint query);
    [DllImport("pdh")] private static extern int PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, nint items);
}
#endif
