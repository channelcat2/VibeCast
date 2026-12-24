using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>
/// How much memory VibeCast may keep for being quick, by what the PC has and by what Windows has already promised to all programs. A PC with little of it
/// keeps only what is needed soon, and one with plenty keeps more than it used to. What nobody needs any more goes back to Windows once nobody would notice.
/// </summary>
internal static class Lean
{
    /// <param name="Memory">Of the PC, in megabytes.</param>
    /// <param name="Promised">The part of all that Windows can promise to programs that it has promised, from 0 to 1. Once it is all of it, programs crash.</param>
    internal readonly record struct Pc(long Memory, double Promised)
    {
        public bool Tight => Memory < 10_000 || Promised > 0.8;
        public bool Roomy => Memory > 30_000 && Promised < 0.6;

        /// <summary>For the pictures of films in memory, of each of the two kinds. All of them are on the disk as well.</summary>
        public long Pictures => (Tight ? 96L : Roomy ? 512 : 256) << 20;

        /// <summary>So much that .NET only keeps is worth that everything stands still for a moment, about 40 ms.</summary>
        public long Worth => (Tight ? 32L : Roomy ? 512 : 64) << 20;

        /// <summary>How many apps stay open behind the others, and how long the ones after those do. They open again at the same page, only not at once.</summary>
        public (int Kept, TimeSpan Others, TimeSpan All) Apps => Tight ? (1, TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(20))
            : Roomy ? (int.MaxValue, TimeSpan.MaxValue, TimeSpan.MaxValue) : (2, TimeSpan.FromMinutes(20), TimeSpan.FromHours(2));

        /// <param name="open">The apps in the background, and how long ago each was left.</param>
        /// <returns>Those to close.</returns>
        public List<string> Old(IEnumerable<(string Id, TimeSpan Left)> open)
        {
            var (kept, others, all) = Apps;
            return [.. open.OrderBy(o => o.Left).Where((o, i) => o.Left > (i < kept ? all : others)).Select(o => o.Id)];
        }
    }

    private static Pc _now;
    private static long _asked = long.MinValue / 2;
    /// <summary>This PC, as it is just now. Cheap, on any thread.</summary>
    public static Pc Now
    {
        get
        {
            var time = Environment.TickCount64;
            if (time - Volatile.Read(ref _asked) < 5000) return _now;
            _now = Look();
            Volatile.Write(ref _asked, time);
            return _now;
        }
    }

    private static Pc Look()
    {
        // VIBECAST_MEMORY pretends, such as 8000,0.85.
        if (Environment.GetEnvironmentVariable("VIBECAST_MEMORY")?.Split(',') is [var memory, var promised] && long.TryParse(memory, out var m)
            && double.TryParse(promised, System.Globalization.CultureInfo.InvariantCulture, out var p)) return new(m, p);
        var all = new Status { Length = (uint)Marshal.SizeOf<Status>() };
        return GlobalMemoryStatusEx(ref all) && all.PageTotal > 0 ? new((long)(all.Total >> 20), 1 - (double)all.PageLeft / all.PageTotal) : new(16_000, 0.5);
    }

    // ---- Giving it back ----

    /// <summary>Nobody would notice if everything stood still for a moment. On the thread of the interface.</summary>
    public static Func<bool> Calm { private get; set; } = () => false;
    private static int _turn;

    /// <summary>
    /// Something large was left. .NET would keep its room until it runs short itself, and other programs may be long before. First it is cleaned up in the
    /// background, twice: the pictures of WPF only go once the first round has found out that nobody has them. Nothing stands still for that, but it gives
    /// hardly anything back to Windows. So once it is <see cref="Calm"/> it is done thoroughly, if that is worth it.
    /// </summary>
    public static async void Left()
    {
        var turn = Interlocked.Increment(ref _turn);
        foreach (var ms in new[] { 2500, 4000 })
        {
            await Task.Delay(ms).ConfigureAwait(false);
            if (turn != Volatile.Read(ref _turn)) return; // What was left after that takes care of both.
            GC.Collect(2, GCCollectionMode.Forced, blocking: false, compacting: false);
        }
        for (var i = 0; i < 300; i++)
        {
            await Task.Delay(2000).ConfigureAwait(false);
            if (turn != Volatile.Read(ref _turn) || Kept() < Now.Worth) return;
            if (!await System.Windows.Application.Current.Dispatcher.InvokeAsync(Calm, System.Windows.Threading.DispatcherPriority.Background)) continue;
            Thorough();
            return;
        }
    }

    /// <summary>What .NET has from Windows without having anything in it.</summary>
    private static long Kept() => GC.GetGCMemoryInfo(GCKind.Any).TotalCommittedBytes - GC.GetTotalMemory(false);

    private static void Thorough()
    {
        var (before, stood) = (GC.GetGCMemoryInfo(GCKind.Any).TotalCommittedBytes, GC.GetTotalPauseDuration());
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        InputLog.Note($"Memory: {before - GC.GetGCMemoryInfo(GCKind.Any).TotalCommittedBytes >> 20} MB went back to Windows in {(GC.GetTotalPauseDuration() - stood).TotalMilliseconds:0} ms");
    }

    /// <summary>What only makes something quicker is let go, and made again when somebody needs it. On the thread of the interface.</summary>
    public static event Action? Rests;
    /// <summary>Somebody is back, and what they may need next is made ready.</summary>
    public static event Action? Wakes;

    /// <summary>
    /// Nobody looks at anything for a long time, such as under the screensaver: all that can go goes. Call it when the pages are out of sight. Everything stands still
    /// for some tenths of a second. On the thread of the interface.
    /// </summary>
    public static async void Rest()
    {
        var turn = Interlocked.Increment(ref _turn);
        Rests?.Invoke();
        // What hangs on finalizers, such as the pictures of WPF, only goes in the second round.
        for (var i = 0; i < 2; i++)
        {
            await Task.Delay(1500);
            if (turn != Volatile.Read(ref _turn)) return;
            await Task.Run(Thorough);
        }
    }

    /// <summary>The opposite of <see cref="Rest"/>. Everything works without it too, only a little slower at first. On the thread of the interface.</summary>
    public static void Wake()
    {
        Interlocked.Increment(ref _turn);
        Wakes?.Invoke();
    }

    [StructLayout(LayoutKind.Sequential)] private struct Status { public uint Length, Load; public ulong Total, Left, PageTotal, PageLeft, OwnTotal, OwnLeft, Extended; }
    [DllImport("kernel32")] private static extern bool GlobalMemoryStatusEx(ref Status status);
}
