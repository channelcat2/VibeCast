using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace VibeCast;

/// <summary>
/// Notes in input.log how smoothly Plex went from one library to another: how long after the press, how evenly the pictures came in the second after it,
/// and what else went on. The page and what draws it are two threads, so late pictures while the page had little to do come from the graphics card or a busy PC.
/// </summary>
internal sealed class TabPace
{
    private const int LastsMs = 1000;
    private static TabPace? _now;
    private static double _answer;

    private readonly long _began = Stopwatch.GetTimestamp();
    private readonly string _way;
    private readonly (double Spent, long Pictures, TimeSpan Stood) _before = (WayHome.Spent, ImageLoader.Loaded, GC.GetTotalPauseDuration());
    private readonly Task<string> _screen;
    private readonly Gaps _page = new();
    private volatile bool _over;

    private double Now => Stopwatch.GetElapsedTime(_began).TotalMilliseconds;

    /// <param name="way">From where to where.</param>
    private TabPace(string way)
    {
        _way = way;
        WayHome.Longest = default;
        Volatile.Write(ref _answer, 0);
        CompositionTarget.Rendering += OnRendering;
        _screen = Task.Factory.StartNew(Watch, TaskCreationOptions.LongRunning);
    }

    /// <summary>Another tab is about to open. Watches for a second, or until the next one does.</summary>
    public static void Begin(string way)
    {
        _now?.End();
        _now = new(way);
    }

    /// <summary>Plex answered, after so many milliseconds. From any thread.</summary>
    public static void Answered(double ms) { if (ms > Volatile.Read(ref _answer)) Volatile.Write(ref _answer, ms); }

    private TimeSpan _last;
    private void OnRendering(object? sender, EventArgs e)
    {
        if (Now > LastsMs) { End(); return; }
        var at = ((RenderingEventArgs)e).RenderingTime;
        if (at == _last) return; // WPF sometimes says it twice for one picture.
        _last = at;
        _page.Add(Now);
    }

    // Windows says each time that it has drawn the screen.
    private string Watch()
    {
        var gaps = new Gaps();
        while (!_over && Now < LastsMs && DwmFlush() >= 0) gaps.Add(Now);
        return gaps.ToString();
    }
    [DllImport("dwmapi")] private static extern int DwmFlush();

    private async void End()
    {
        if (_over) return;
        _over = true;
        _page.Until(Now);
        CompositionTarget.Rendering -= OnRendering;
        if (_now == this) _now = null;
        var (lasted, spent, longest) = (Now, WayHome.Spent - _before.Spent, WayHome.Longest);
        var (pictures, stood, answer) = (ImageLoader.Loaded - _before.Pictures, GC.GetTotalPauseDuration() - _before.Stood, Volatile.Read(ref _answer));
        var screen = await _screen;
        InputLog.Note(FormattableString.Invariant($"{_way}: in {lasted:0} ms the page had {_page}, Windows {screen}. The page was busy for {spent:0} ms, at most {longest.Ms:0} at once{(longest.What is null ? "" : $" ({longest.What})")}, .NET stood still for {stood.TotalMilliseconds:0} ms, {pictures} pictures were loaded, Plex took {answer:0} ms at most"));
    }
}
