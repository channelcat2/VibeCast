using System.Diagnostics;
using System.Windows.Media;

namespace VibeCast;

/// <summary>Calls once for each picture of the screen while something moves, with the seconds since the one before. At rest it costs nothing.</summary>
internal sealed class Movement(Func<double, bool> step)
{
    private bool _on;
    private TimeSpan? _last;

    public void Start()
    {
        if (_on) return;
        (_on, _last) = (true, null);
        CompositionTarget.Rendering += Picture;
    }

    public void Stop()
    {
        if (!_on) return;
        _on = false;
        CompositionTarget.Rendering -= Picture;
    }

    private void Picture(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _last) return; // WPF may ask twice for the same picture.
        var gone = _last is { } l ? Math.Min(0.25, (now - l).TotalSeconds) : 1 / 60.0;
        _last = now;
        if (!step(gone)) Stop();
    }
}
