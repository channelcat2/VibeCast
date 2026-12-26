using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace VibeCast;

/// <summary>Notes in input.log how smoothly the quick menu came up: how long it took to build, when its first picture was there and how evenly the rest came.</summary>
internal sealed class BarPace
{
    private const int LastsMs = 600;
    private readonly long _began = Stopwatch.GetTimestamp();
    private readonly string _over;
    private readonly Gaps _page = new();
    private readonly double _spent = WayHome.Spent;
    private Task<string>? _screen;
    private readonly TimeSpan _compiled = System.Runtime.JitInfo.GetCompilationTime(true);
    private double _built, _compiling, _first = -1;
    private TimeSpan _last;
    private volatile bool _done;

    private double Now => Stopwatch.GetElapsedTime(_began).TotalMilliseconds;

    /// <param name="over">What it opens over. Never a title.</param>
    public BarPace(string over) => _over = over;

    /// <summary>All of it is there and begins to move.</summary>
    /// <param name="glass">Its window is put together by Windows, and not copied for each picture.</param>
    public void Built(bool glass)
    {
        (_built, _compiling) = (Now, (System.Runtime.JitInfo.GetCompilationTime(true) - _compiled).TotalMilliseconds);
        CompositionTarget.Rendering += Drawn;
        _screen = Task.Factory.StartNew(Watch, TaskCreationOptions.LongRunning);

        async void Drawn(object? sender, EventArgs e)
        {
            var at = ((RenderingEventArgs)e).RenderingTime;
            if (at == _last) return; // WPF sometimes says it twice for one picture.
            _last = at;
            if (_first < 0) _first = Now;
            _page.Add(Now - _first);
            if (Now - _first < LastsMs) return;
            CompositionTarget.Rendering -= Drawn;
            var (pictures, spent) = (_page.ToString(), WayHome.Spent - _spent);
            _done = true;
            InputLog.Note(FormattableString.Invariant($"Quick menu over {_over}: built in {_built:0} ms, {_compiling:0} of them compiling, first picture after {_first:0} ms, then in {LastsMs} ms {pictures}, Windows {await _screen!}. The page was busy for {spent:0} ms{(glass ? "" : ", in a window that is copied")}"));
        }
    }

    private string Watch()
    {
        var (gaps, from) = (new Gaps(), Now);
        while (!_done && Now - from < LastsMs && DwmFlush() >= 0) gaps.Add(Now - from);
        return gaps.ToString();
    }
    [DllImport("dwmapi")] private static extern int DwmFlush();
}
