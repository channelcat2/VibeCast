using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Notes in input.log how smoothly the first movement after a rest went, and a little later one without a rest before it, to compare. Two seconds each: how evenly
/// the page and Windows brought their pictures, and what could have held them up: the page itself, .NET, memory that had to come back, pictures to unpack, or a
/// graphics card that had slowed down. Only what comes first, about the time in which something moved, says whether it stuttered (see <see cref="Motion"/>). The
/// numbers after it are lower as soon as the page stands still for a part of the two seconds. Costs nothing in between.
/// </summary>
internal sealed class FirstMove
{
    private const int Part = 250;
    private static readonly Rests Rests = new();
    private static FirstMove? _now;

    private readonly long _began = Stopwatch.GetTimestamp();
    private readonly string _what;
    private readonly (double Spent, long Pictures, TimeSpan Stood, Memory Memory) _before = (WayHome.Spent, ImageLoader.Loaded, GC.GetTotalPauseDuration(), Memory.Now);
    private readonly Gaps _first = new(), _second = new();
    private readonly Motion _motion = new();
    private readonly int[] _pages = new int[Rests.LastsMs / Part];
    private readonly Task<string> _screen, _card;
    private volatile bool _over;
    private TimeSpan _last;

    private double Now => Stopwatch.GetElapsedTime(_began).TotalMilliseconds;

    /// <summary>Somebody pressed something. On the thread of the interface, before anything comes of it.</summary>
    /// <param name="measured">Whether the page is one that VibeCast draws, and in front.</param>
    /// <param name="state">What is on the screen, and what moved on it until now.</param>
    public static void Press(bool measured, Func<string> state)
    {
        if (Rests.Press(Environment.TickCount64) is not { } rest || !measured || _now is not null) return;
        var given = Lean.Given is { Mb: > 0 } g && Environment.TickCount64 - g.At < rest ? $", {g.Mb} MB went back to Windows meanwhile" : "";
        _now = new(FormattableString.Invariant($"{(rest >= Rests.RestMs ? "First movement after" : "To compare, a movement after")} {rest / 1000.0:0.0} s, {state()}{given}"));
    }

    private FirstMove(string what)
    {
        _what = what;
        WayHome.Longest = default;
        CompositionTarget.Rendering += OnRendering;
        _screen = Task.Factory.StartNew(Watch, TaskCreationOptions.LongRunning);
        _card = Task.Factory.StartNew(Clocks, TaskCreationOptions.LongRunning);
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = Now;
        if (now >= Rests.LastsMs) { End(); return; }
        var at = ((RenderingEventArgs)e).RenderingTime;
        if (at == _last) return; // WPF sometimes says it twice for one picture.
        _last = at;
        _motion.Add(now, Moves);
        _pages[(int)now / Part]++;
        if (now < 1000) _first.Add(now); else { if (_second.Empty) { _first.Until(1000); _second.From(1000); } _second.Add(now); }
    }

    // Windows says each time that it has drawn the screen.
    private string Watch()
    {
        var (first, second) = (new Gaps(), new Gaps());
        while (!_over && Now is < Rests.LastsMs and var now && DwmFlush() >= 0)
        {
            now = Now;
            if (now < 1000) first.Add(now); else { if (second.Empty) second.From(1000); second.Add(now); }
        }
        return $"{first}, then {second}";
    }

    /// <summary>How fast the card ran and how many pages of memory had been fetched, four times a second. It takes a moment to say so the first time, so not on the thread of the page.</summary>
    private string Clocks()
    {
        var all = new List<string>();
        var pages = new List<uint>();
        while (!_over && Now < Rests.LastsMs)
        {
            all.Add($"{CardClock.Now}/{CardClock.Memory}");
            pages.Add(Memory.Now.Faults - _before.Memory.Faults);
            Thread.Sleep((int)Math.Max(1, all.Count * Part - Now));
        }
        return $"{string.Join(" ", all)} MHz (memory after the stroke), and memory pages fetched by then were {string.Join(" ", pages)}";
    }

    private async void End()
    {
        _over = true;
        CompositionTarget.Rendering -= OnRendering;
        _second.Until(Now);
        var (spent, longest, memory) = (WayHome.Spent - _before.Spent, WayHome.Longest, Memory.Now);
        var (pictures, stood) = (ImageLoader.Loaded - _before.Pictures, GC.GetTotalPauseDuration() - _before.Stood);
        var (screen, card) = (await _screen, await _card);
        _now = null;
        InputLog.Note(FormattableString.Invariant($"{_what}: {_motion}. In all the page had {_first}, then {_second}; each quarter of a second {string.Join(" ", _pages)}. Windows {screen}. ")
            + FormattableString.Invariant($"The card ran at {card}. The page was busy for {spent:0} ms, at most {longest.Ms:0} at once{(longest.What is null ? "" : $" ({longest.What})")}, .NET stood still for {stood.TotalMilliseconds:0} ms, {pictures} pictures were unpacked, ")
            + $"{memory.Faults - _before.Memory.Faults} pages of memory were fetched, in use {_before.Memory.Mb} to {memory.Mb} MB");
    }

    /// <summary>Whether a theme moves, or an animation of WPF needs another picture right away. Those that ask for fewer, such as the light around a frame, do not
    /// count. WPF tells nobody outside, and when it no longer says so in this way only themes count.</summary>
    internal static bool Moves => _next is not null && _next() == TimeSpan.Zero || ThemeView.Moving;
    private static readonly Func<TimeSpan>? _next = Next();
    private static Func<TimeSpan>? Next()
    {
        const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
        try
        {
            var type = typeof(CompositionTarget).Assembly.GetType("System.Windows.Media.MediaContext");
            var context = type?.GetMethod("From", Any)?.Invoke(null, [System.Windows.Threading.Dispatcher.CurrentDispatcher]);
            var times = type?.GetProperty("TimeManager", Any)?.GetValue(context);
            return times?.GetType().GetMethod("GetNextTickNeeded", Any)?.CreateDelegate<Func<TimeSpan>>(times);
        }
        catch (Exception e) when (e is System.Reflection.TargetInvocationException or System.Reflection.AmbiguousMatchException or ArgumentException) { return null; }
    }

    /// <summary>What Windows keeps ready of the memory of VibeCast, and how often something was not.</summary>
    private readonly record struct Memory(uint Faults, long Mb)
    {
        public static Memory Now
        {
            get
            {
                var c = new Counters { Size = (uint)Marshal.SizeOf<Counters>() };
                return K32GetProcessMemoryInfo(-1, ref c, c.Size) ? new(c.Faults, (long)(c.Working >> 20)) : default;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Counters { public uint Size, Faults; public nuint PeakWorking, Working, PeakPaged, Paged, PeakNonPaged, NonPaged, Pagefile, PeakPagefile; }
    [DllImport("kernel32")] private static extern bool K32GetProcessMemoryInfo(nint process, ref Counters counters, uint size);
    [DllImport("dwmapi")] private static extern int DwmFlush();
}
