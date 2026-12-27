using System.Diagnostics;
using System.Reflection;
using System.Windows.Threading;

namespace VibeCast;

/// <summary>
/// Notes in input.log how long each way to the home page took: from the press to the first movement, to the page being there, and what held it up.
/// </summary>
internal sealed class WayHome
{
    private readonly long _pressed = Stopwatch.GetTimestamp();
    private readonly string _from;
    private readonly List<string> _steps = [];
    private double _last, _moving = -1, _shrunk = -1;
    private Task<string>? _pace;
    private volatile bool _over, _still;

    /// <param name="window">The one whose page has to move again afterwards, when a theme is behind it.</param>
    /// <param name="holds">Whether that theme stands still on purpose, as under an open menu.</param>
    public WayHome(string from, nint window = 0, Func<bool>? themed = null, Func<bool>? holds = null) => (_from, _window, _themed, _holds) = (from, window, themed, holds);
    private readonly nint _window;
    private readonly Func<bool>? _themed, _holds;

    private double Now => Stopwatch.GetElapsedTime(_pressed).TotalMilliseconds;

    /// <summary>This part is done, and took the time since the one before.</summary>
    public void Step(string what)
    {
        var now = Now;
        if (!_over) _steps.Add(FormattableString.Invariant($"{what} {now - _last:0}"));
        _last = now;
    }

    /// <summary>What was in front begins to shrink. From here on the pictures that Windows brings to the screen are counted.</summary>
    public void Moving()
    {
        if (_over || _moving >= 0) return;
        _moving = Now;
        _pace = Task.Factory.StartNew(Count, TaskCreationOptions.LongRunning);
    }

    private string Count()
    {
        var (began, last, longest, pictures) = (Now, Now, 0.0, 0);
        while (!_still && last - began < 1000 && DwmFlush() >= 0) // Windows says each time that it has drawn the screen.
        {
            var now = Now;
            (longest, last, pictures) = (pictures == 0 ? 0 : Math.Max(longest, now - last), now, pictures + 1);
        }
        return FormattableString.Invariant($"{pictures * 1000 / Math.Max(1, last - began):0} pictures a second, longest pause {longest:0} ms");
    }
    [System.Runtime.InteropServices.DllImport("dwmapi")] private static extern int DwmFlush();

    /// <summary>The app has gone into its card.</summary>
    public void Shrunk() => (_shrunk, _still) = (Now, true);

    /// <summary>The page itself is there, or something else came in front.</summary>
    public async void Over(string how = "the page itself there")
    {
        if (_over) return;
        if (_shrunk < 0) Shrunk();
        _over = true;
        var end = Now;
        var pace = _pace is null ? "" : ", " + await _pace;
        InputLog.Note(FormattableString.Invariant($"Home from {_from}: moving after {_moving:0} ms, home after {_shrunk:0} ms, {how} after {end:0} ms{pace}. In ms: {string.Join(", ", _steps)}"));
        // Not only whether the theme is drawn, but whether it is seen to move.
        await Task.Delay(1000);
        if (_window == 0 || _themed?.Invoke() != true) return;
        var held = false;
        var (looks, changes) = await WindowLooks.Watch(_window, 1500, () => held |= _holds?.Invoke() == true);
        if (!_themed()) return;
        InputLog.Note("The theme behind the home page: " + (looks == 0 ? held ? "not looked at, as it stood still for a menu or a movement" : "nothing could be seen of it"
            : $"{changes} new pictures seen in {looks} looks after the way home from {_from}{(held ? ", until it stood still for a menu or a movement" : "")}"));
    }

    // ---- What holds the page up at any time ----

    private const int Slow = 100, MostAMinute = 12;
    private static long _began, _minute;
    private static int _said;
    /// <summary>How long the page has been busy since the start, in milliseconds.</summary>
    internal static double Spent { get; private set; }
    /// <summary>With what it is busy with just now.</summary>
    internal static double SpentByNow => Spent + (_began == 0 ? 0 : Stopwatch.GetElapsedTime(_began).TotalMilliseconds);
    /// <summary>What kept it busy for longest since somebody set this back.</summary>
    internal static (double Ms, string? What) Longest { get; set; }
    private static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>Notes everything that keeps the thread of the page busy for so long that one can see it.</summary>
    public static void WatchStalls(Dispatcher page)
    {
        page.Hooks.OperationStarted += (_, _) => _began = Stopwatch.GetTimestamp();
        page.Hooks.OperationCompleted += (_, e) =>
        {
            if (_began == 0) return;
            var ms = Stopwatch.GetElapsedTime(_began).TotalMilliseconds;
            _began = 0; // One that ran inside of another is counted for itself.
            Spent += ms;
            if (ms > Longest.Ms) Longest = (ms, ms < 5 ? null : Name(e.Operation));
            if (ms < Slow) return;
            var minute = Environment.TickCount64 / 60_000;
            if (minute != _minute) (_minute, _said) = (minute, 0);
            if (++_said <= MostAMinute) InputLog.Note(FormattableString.Invariant($"The page stood still for {ms:0} ms: {Name(e.Operation)}"));
        };
    }

    /// <summary>What it was, as far as WPF tells: a method, or the one that went on after something it had waited for.</summary>
    internal static string Name(DispatcherOperation o)
    {
        try
        {
            var name = typeof(DispatcherOperation).GetProperty("Name", Hidden)?.GetValue(o) as string ?? "unknown";
            // Every timer goes through the same method of WPF, so what matters is whose timer it is.
            if ((typeof(DispatcherOperation).GetField("_method", Hidden)?.GetValue(o) as Delegate)?.Target is DispatcherTimer timer
                && typeof(DispatcherTimer).GetField("Tick", Hidden)?.GetValue(timer) is Delegate tick) return $"timer of {tick.Method.DeclaringType?.FullName}.{tick.Method.Name} ({o.Priority})";
            for (var part = typeof(DispatcherOperation).GetField("_args", Hidden)?.GetValue(o); part is Delegate d; part = d.Target)
            {
                name = $"{d.Method.DeclaringType?.Name}.{d.Method.Name}";
                if (d.Target?.GetType() is { IsGenericType: true } box && box.GetGenericArguments().LastOrDefault() is { } machine) return machine.FullName ?? name;
            }
            return $"{name} ({o.Priority})";
        }
        catch (Exception e) when (e is TargetInvocationException or AmbiguousMatchException or MemberAccessException) { return "unknown"; }
    }
}
