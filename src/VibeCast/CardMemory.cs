using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>
/// Notes how much memory of the graphics card is in use, by VibeCast and by Windows' own drawing, which crashes when there is none left. A line is
/// only written when it is something else than before, so that growth over an evening can be seen afterwards.
/// While a theme moves behind the home page, Windows counts one and the same picture again for every time it is shown: the line for VibeCast grows by
/// gigabytes then, and the card itself stays as it was. Only the last number tells the truth in that case.
/// </summary>
internal static class CardMemory
{
    private const int EveryMs = 60_000, Step = 200; // In megabytes.
    private static Timer? _timer;

    /// <param name="say">Writes a line.</param>
    public static void Watch(Action<string> say)
    {
        long[] last = [0, 0, 0];
        var busy = 0;
        _timer = new(_ =>
        {
            if (Interlocked.Exchange(ref busy, 1) != 0) return;
            try
            {
                if (Read() is not { } now || now.Zip(last).All(p => Math.Abs(p.First - p.Second) < Step)) return;
                last = now;
                say($"Graphics memory: VibeCast {now[0]} MB, Windows' drawing {now[1]} MB, all programs {now[2]} MB");
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or System.ComponentModel.Win32Exception) { Debug.WriteLine(e); }
            finally { busy = 0; }
        }, null, 5000, EveryMs);
    }

    public static void Stop() => _timer?.Dispose();

    /// <summary>VibeCast, the drawing of Windows, and all, in megabytes. Null when Windows does not say.</summary>
    internal static long[]? Read()
    {
        using var own = Process.GetCurrentProcess();
        var windows = new HashSet<int>();
        foreach (var p in Process.GetProcessesByName("dwm")) using (p) if (p.SessionId == own.SessionId) windows.Add(p.Id);
        // All programs are asked of the card: the sum of the programs can be many times what it has.
        if (Each(@"\GPU Process Memory(*)\Dedicated Usage") is not { } each || Each(@"\GPU Adapter Memory(*)\Dedicated Usage") is not { } cards) return null;
        long[] sum = [0, 0, cards.Sum(c => c.Value)];
        foreach (var (name, value) in each)
        {
            // Such as pid_1234_luid_0x00000000_0x0000D3C4_phys_0
            if (name.Split('_') is not ["pid", var id, ..] || !int.TryParse(id, out var pid)) continue;
            if (pid == own.Id) sum[0] += value;
            else if (windows.Contains(pid)) sum[1] += value;
        }
        return [.. sum.Select(v => v >> 20)];
    }

    private static unsafe List<(string Name, long Value)>? Each(string path)
    {
        if (PdhOpenQueryW(null, 0, out var query) != 0) return null;
        try
        {
            if (PdhAddEnglishCounterW(query, path, 0, out var counter) != 0 || PdhCollectQueryData(query) != 0) return null;
            const uint large = 0x400, more = 0x800007D2;
            uint size = 0, count = 0;
            if (PdhGetFormattedCounterArrayW(counter, large, ref size, ref count, null) != more) return null;
            var bytes = new byte[size];
            fixed (byte* b = bytes)
            {
                if (PdhGetFormattedCounterArrayW(counter, large, ref size, ref count, b) != 0) return null;
                var all = new List<(string, long)>();
                foreach (var item in new ReadOnlySpan<Item>(b, (int)count)) if (item.Status is 0 or 1) all.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value));
                return all;
            }
        }
        finally { PdhCloseQuery(query); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Item { public nint Name; public uint Status; public long Value; }
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, nint with, out nint query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(nint query, string path, nint with, out nint counter);
    [DllImport("pdh")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh")] private static extern unsafe uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, ref uint count, byte* items);
    [DllImport("pdh")] private static extern uint PdhCloseQuery(nint query);
}
