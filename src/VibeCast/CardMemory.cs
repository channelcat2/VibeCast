using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>
/// Notes how much memory is in use, by VibeCast and by Windows' own drawing, on the graphics card and of what Windows can give to all programs together.
/// Once that is used up, programs crash, the drawing of Windows among them. A line is only written when it is something else than before, so that growth
/// over an evening can be seen afterwards.
/// </summary>
internal static class CardMemory
{
    private const int EveryMs = 60_000, Step = 200; // In megabytes.
    private static Timer? _timer;

    /// <param name="say">Writes a line.</param>
    public static void Watch(Action<string> say)
    {
        long[] last = [];
        var busy = 0;
        _timer = new(_ =>
        {
            if (Interlocked.Exchange(ref busy, 1) != 0) return;
            try
            {
                if (Read() is not { } now || last.Length > 0 && now.Take(5).Zip(last).All(p => Math.Abs(p.First - p.Second) < Step)) return;
                last = now;
                say($"Memory: VibeCast {now[0]} MB and {now[1]} MB for graphics, Windows' drawing {now[2]} MB for graphics, graphics card {now[3]} MB, all programs {now[4]} of {now[5]} MB");
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or System.ComponentModel.Win32Exception) { Debug.WriteLine(e); }
            finally { busy = 0; }
        }, null, 5000, EveryMs);
    }

    public static void Stop() => _timer?.Dispose();

    /// <summary>
    /// In megabytes: VibeCast's own, what it has for graphics, what the drawing of Windows has for that, what is in use on the graphics card, what Windows
    /// has promised to all programs, and the most it can. Null when Windows does not say.
    /// </summary>
    internal static long[]? Read()
    {
        using var own = Process.GetCurrentProcess();
        var windows = new HashSet<int>();
        foreach (var p in Process.GetProcessesByName("dwm")) using (p) if (p.SessionId == own.SessionId) windows.Add(p.Id);
        // Not "Dedicated Usage": for a program that shows moving pictures it counts the same ones again and again, up to many times what the card has.
        if (Each(@"\GPU Process Memory(*)\Total Committed") is not { } each || Each(@"\GPU Adapter Memory(*)\Dedicated Usage") is not { } cards) return null;
        var all = new Status { Length = (uint)Marshal.SizeOf<Status>() };
        if (!GlobalMemoryStatusEx(ref all)) return null;
        long[] sum = [own.PrivateMemorySize64, 0, 0, cards.Sum(c => c.Value), (long)(all.PageTotal - all.PageLeft), (long)all.PageTotal];
        foreach (var (name, value) in each)
        {
            // Such as pid_1234_luid_0x00000000_0x0000D3C4_phys_0
            if (name.Split('_') is not ["pid", var id, ..] || !int.TryParse(id, out var pid)) continue;
            if (pid == own.Id) sum[1] += value;
            else if (windows.Contains(pid)) sum[2] += value;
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

    [StructLayout(LayoutKind.Sequential)] private struct Status { public uint Length, Load; public ulong Total, Left, PageTotal, PageLeft, OwnTotal, OwnLeft, Extended; }
    [DllImport("kernel32")] private static extern bool GlobalMemoryStatusEx(ref Status status);
    [StructLayout(LayoutKind.Sequential)] private struct Item { public nint Name; public uint Status; public long Value; }
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, nint with, out nint query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(nint query, string path, nint with, out nint counter);
    [DllImport("pdh")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh")] private static extern unsafe uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, ref uint count, byte* items);
    [DllImport("pdh")] private static extern uint PdhCloseQuery(nint query);
}
