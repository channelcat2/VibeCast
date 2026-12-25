using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VibeCast;

/// <summary>Things in a line that slides when there are more than fit.</summary>
internal sealed class PartyStrip : Canvas
{
    private const double Pad = 12, Gap = 4;
    private readonly double _wide;
    private readonly TranslateTransform _slide = new();
    private readonly StackPanel _line = new() { Orientation = Orientation.Horizontal };
    private readonly List<(Border Ring, string Id, Action Do)> _all = [];
    private bool _active;

    public event Action<int>? Clicked;
    public int Index { get; private set; }
    public int Count => _all.Count;

    public PartyStrip(double wide)
    {
        _wide = wide + 2 * Pad;
        (Width, ClipToBounds, HorizontalAlignment) = (_wide, true, HorizontalAlignment.Left);
        _line.RenderTransform = _slide;
        Children.Add(_line);
    }

    public void Fill(IEnumerable<(FrameworkElement What, string Id, Action Do)> all)
    {
        var at = Index < _all.Count ? _all[Index].Id : null;
        _all.Clear();
        _line.Children.Clear();
        foreach (var (what, id, act) in all)
        {
            var ring = new Border { Child = what, Padding = new Thickness(Pad - 3), BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(22), Margin = new Thickness(0, 0, Gap, 0), Cursor = Cursors.Hand };
            var index = _all.Count;
            ring.MouseLeftButtonUp += (_, e) => { e.Handled = true; Clicked?.Invoke(index); };
            _all.Add((ring, id, act));
            _line.Children.Add(ring);
        }
        _line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Height = _line.DesiredSize.Height;
        Focus(Math.Max(0, _all.FindIndex(a => a.Id == at)));
    }

    public bool Active { set { _active = value; Paint(); } }
    public void Focus(int index) { Index = Math.Clamp(index, 0, Math.Max(0, _all.Count - 1)); Paint(); }
    public void Choose() { if (Index < _all.Count) _all[Index].Do(); }

    private void Paint()
    {
        for (var i = 0; i < _all.Count; i++)
        {
            var on = _active && i == Index;
            (_all[i].Ring.BorderBrush, _all[i].Ring.Background) = (on ? Ui.Accent : Brushes.Transparent, on ? Ui.PanelHigh : Brushes.Transparent);
        }
        if (_all.Count == 0) return;
        var one = _all[0].Ring.DesiredSize.Width;
        Ui.Animate(_slide, TranslateTransform.XProperty, -Math.Clamp(Index * one - (_wide - one) / 2, 0, Math.Max(0, _all.Count * one - _wide)), 220);
    }

    public bool OnNav(Nav key)
    {
        if (key == Nav.Select) { Choose(); return true; }
        if (key is not (Nav.Left or Nav.Right)) return false;
        var to = Index + (key == Nav.Left ? -1 : 1);
        if (to < 0 || to >= _all.Count) return true;
        Focus(to);
        Sounds.Play(Cue.Move);
        return true;
    }
}
