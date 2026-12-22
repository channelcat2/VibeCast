using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace VibeCast;

/// <summary>The colour of a frame around what has the focus, with a light that travels slowly around it. Only while somebody is there: standing still it costs nothing.</summary>
internal sealed class RingLight
{
    private const double SecondsAround = 5;
    private readonly RotateTransform _turn = new(0, 0.5, 0.5);
    private AnimationClock? _clock;
    public Brush Brush { get; }

    public RingLight(Color rest, Color light) => Brush = new LinearGradientBrush
    {
        StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5), RelativeTransform = _turn,
        GradientStops = { new(light, 0), new(light, 0.12), new(rest, 0.55), new(rest, 1) },
    };

    public bool Running
    {
        get => _clock is not null;
        set
        {
            if (Running == value) return;
            if (value)
            {
                var from = _turn.Angle;
                var a = new DoubleAnimation(from, from + 360, TimeSpan.FromSeconds(SecondsAround)) { RepeatBehavior = RepeatBehavior.Forever };
                Timeline.SetDesiredFrameRate(a, 30);
                _turn.ApplyAnimationClock(RotateTransform.AngleProperty, _clock = a.CreateClock());
                return;
            }
            // Taken away rather than paused, because even a paused animation keeps the processor busy.
            var at = _turn.Angle % 360;
            _clock!.Controller!.Remove();
            _turn.ApplyAnimationClock(RotateTransform.AngleProperty, _clock = null);
            _turn.Angle = at;
        }
    }
}
