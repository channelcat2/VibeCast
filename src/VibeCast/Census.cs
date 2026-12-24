#if DEBUG
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>Tells what VibeCast's own memory consists of: objects of .NET, and all else in blocks by their size.</summary>
internal static class Census
{
    public static unsafe string Take(bool tidy)
    {
        var before = GC.GetTotalPauseDuration();
        if (tidy) GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        var stood = GC.GetTotalPauseDuration() - before;
        using var own = Process.GetCurrentProcess();
        var gc = GC.GetGCMemoryInfo();
        var blocks = new Dictionary<nint, (long Bytes, uint Protect)>();
        nint at = 0;
        while (VirtualQuery(at, out var m, (nuint)sizeof(Region)) != 0)
        {
            if (m.State == 0x1000 && m.Type == 0x20000)
            {
                var b = blocks.GetValueOrDefault(m.Base);
                blocks[m.Base] = (b.Bytes + (long)m.Size, m.Protect);
            }
            var next = m.At + (nint)m.Size;
            if (next <= at) break;
            at = next;
        }
        var gens = gc.GenerationInfo;
        var sizes = blocks.Values.GroupBy(b => b.Bytes switch { >= 32 << 20 => "32+", >= 8 << 20 => "8-32", >= 2 << 20 => "2-8", >= 1 << 19 => "0.5-2", _ => "less" }).OrderByDescending(g => g.Sum(b => b.Bytes));
        return $"memory{(tidy ? $" tidied, all stood still for {stood.TotalMilliseconds:0} ms" : "")}: private {own.PrivateMemorySize64 >> 20} MB, in use {own.WorkingSet64 >> 20}, {(CardMemory.Read() is { } r ? $"graphics {r[1]}, browsers {r[6]}, " : "")}.NET committed {gc.TotalCommittedBytes >> 20}, objects {GC.GetTotalMemory(false) >> 20} (gen2 {gens[2].SizeAfterBytes >> 20}, large {gens[3].SizeAfterBytes >> 20}, pinned {gens[4].SizeAfterBytes >> 20})\n"
            + "  blocks of so many MB: " + string.Join(", ", sizes.Select(g => $"{g.Key}: {g.Sum(b => b.Bytes) >> 20} in {g.Count()}"))
            + "\n  largest: " + string.Join(' ', blocks.OrderByDescending(b => b.Value.Bytes).Take(14).Select(b => $"{b.Value.Bytes >> 20}"));
    }

    [StructLayout(LayoutKind.Sequential)] private struct Region { public nint At, Base; public uint First; public ushort Partition; public nuint Size; public uint State, Protect, Type; }
    [DllImport("kernel32")] private static extern nuint VirtualQuery(nint at, out Region region, nuint size);
}
#endif
