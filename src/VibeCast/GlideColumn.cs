using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The parts of a page, one below the other. When one appears, goes or becomes higher, those below it glide out of its way instead of jumping.
/// The page scrolls the same way.
/// </summary>
internal sealed class GlideColumn : Panel
{
    private sealed class Part(FrameworkElement what, double gap)
    {
        public readonly FrameworkElement What = what;
        public readonly double Gap = gap;
        public readonly Spring Place = new(11, rest: 0.05);
        public readonly TranslateTransform Move = new();
        public bool Shown;
    }

    private readonly List<Part> _parts = [];
    private readonly Spring _scroll = new(11, rest: 0.05);
    private readonly TranslateTransform _all = new();
    private readonly Movement _movement;
    private readonly double _above, _below;

    /// <summary>The page has moved to here.</summary>
    public event Action<double>? Scrolled;
    /// <summary>How high everything is, once it has settled.</summary>
    public double Length { get; private set; }

    /// <param name="above">The space over the first part.</param>
    /// <param name="below">The space under the last one.</param>
    public GlideColumn(double above, double below)
    {
        (_above, _below) = (above, below);
        RenderTransform = _all;
        VerticalAlignment = VerticalAlignment.Top;
        _movement = new(Step);
        Unloaded += (_, _) => _movement.Stop();
        Loaded += (_, _) => _movement.Start();
    }

    /// <param name="gap">The space over it, when it shows.</param>
    public void Add(FrameworkElement what, double gap)
    {
        var part = new Part(what, gap);
        what.RenderTransform = part.Move;
        _parts.Add(part);
        Children.Add(what);
    }

    /// <summary>As high as the window through which it is seen.</summary>
    public double View { get; set { field = value; ScrollTo(ScrollGoal); } }
    public double ScrollGoal => _scroll.Goal;
    public double ScrollValue => _scroll.Value;
    public double Furthest => Math.Max(0, Length - View);
    public void ScrollTo(double y)
    {
        _scroll.Goal = Math.Clamp(y, 0, Furthest);
        if (!_scroll.Resting) _movement.Start();
    }

    /// <summary>Where a part will be when everything has settled.</summary>
    public (double Top, double Bottom) Of(FrameworkElement what) => _parts.Find(p => p.What == what) is { } part ? (part.Place.Goal, part.Place.Goal + what.DesiredSize.Height) : default;

    protected override Size MeasureOverride(Size room)
    {
        var y = _above;
        foreach (var p in _parts)
        {
            p.What.Measure(new(room.Width, double.PositiveInfinity));
            if (p.What.Visibility != Visibility.Collapsed) y += p.What.DesiredSize.Height + p.Gap;
        }
        return new(double.IsInfinity(room.Width) ? 0 : room.Width, y + _below);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var y = _above;
        var order = 0;
        foreach (var p in _parts)
        {
            p.What.Arrange(new(0, 0, size.Width, p.What.DesiredSize.Height));
            var shows = p.What.Visibility != Visibility.Collapsed && p.What.DesiredSize.Height > 0;
            if (shows) y += p.Gap;
            p.Place.Goal = y;
            if (shows && !p.Shown)
            {
                // It rises into its place, one after the other.
                p.Place.Jump(y + 36);
                p.Place.Goal = y;
                Ui.Move(p.What, OpacityProperty, 1, 420, 35 * order++, 0);
            }
            if (!shows) p.Place.Jump(y);
            p.Shown = shows;
            p.Move.Y = p.Place.Value;
            if (shows) y += p.What.DesiredSize.Height;
        }
        Length = y + _below;
        ScrollTo(_scroll.Goal);
        _movement.Start();
        return size;
    }

    private bool Step(double gone)
    {
        var moves = false;
        foreach (var p in _parts)
        {
            if (p.Place.Resting) continue;
            p.Place.Step(gone);
            p.Move.Y = p.Place.Value;
            moves = true;
        }
        if (!_scroll.Resting)
        {
            _scroll.Step(gone);
            _all.Y = -_scroll.Value;
            Scrolled?.Invoke(_scroll.Value);
            moves = true;
        }
        return moves;
    }
}
