using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace VibeCast;

/// <summary>The frame around what has the focus. It glides, and nothing is laid out for that.</summary>
internal sealed class Halo : FrameworkElement
{
    private readonly RectangleGeometry _shape = new();
    private readonly Pen _pen = new(Ui.Text, 3.5);
    private Rect _at = Rect.Empty;

    public Halo() { IsHitTestVisible = false; }
    protected override void OnRender(DrawingContext dc) => dc.DrawGeometry(null, _pen, _shape);

    internal Rect On => _at;
    public void Hide() { _at = Rect.Empty; BeginAnimation(OpacityProperty, null); Opacity = 0; }

    public void To(Rect to, double round)
    {
        to.Inflate(-2, -2);
        if (to == _at) return;
        var from = _at.IsEmpty ? Rect.Inflate(to, -10, -8) : _shape.Rect;
        if (_at.IsEmpty) Ui.Animate(this, OpacityProperty, 1, 140);
        _at = to;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        foreach (var p in new[] { RectangleGeometry.RadiusXProperty, RectangleGeometry.RadiusYProperty }) _shape.BeginAnimation(p, new DoubleAnimation(round, TimeSpan.FromMilliseconds(180)));
        _shape.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(from, to, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
    }
}
