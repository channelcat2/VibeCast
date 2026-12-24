using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Something in a <see cref="GlideRow"/> that can be chosen. It grows a little while it is.</summary>
internal abstract class GlideItem : Grid
{
    internal readonly Spring Place = new(13, rest: 0.05), Size = new(20, 0.62, 0.0005);
    private readonly TranslateTransform _move = new();
    private readonly ScaleTransform _scale = new();

    /// <summary>What it is and shows. One with the same key stays when the row changes.</summary>
    public string Key { get; }
    public Action Activate { get; set; }
    public bool Lit { get; private set; }
    /// <summary>How large it is while it has the focus.</summary>
    protected internal virtual double Grown => 1.04;
    internal abstract double Corner { get; }

    protected GlideItem(string key, Action activate)
    {
        (Key, Activate) = (key, activate);
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = new TransformGroup { Children = { _scale, _move } };
        Size.Jump(1);
    }

    internal void Light(bool on, bool still)
    {
        if (Lit == on) return;
        Lit = on;
        Size.Goal = on ? Grown : 1;
        if (still) Size.Jump(Size.Goal);
        Lighted(on);
    }

    protected abstract void Lighted(bool on);

    /// <summary>Goes in a little and comes back, as a real button does.</summary>
    internal virtual void Press() => Size.Push(-1.7);

    internal bool Step(double gone)
    {
        Place.Step(gone);
        Size.Step(gone);
        Put();
        return !Place.Resting || !Size.Resting;
    }

    internal void Put()
    {
        _move.X = Place.Value;
        _scale.ScaleX = _scale.ScaleY = Size.Value;
    }

    /// <summary>Text that is moved or scaled must not snap from one row of pixels to the next.</summary>
    protected static TextBlock Steady(TextBlock t)
    {
        TextOptions.SetTextHintingMode(t, TextHintingMode.Animated);
        return t;
    }
}

/// <summary>
/// A horizontal row with one focus. A light glides beneath the things in it, and the row glides on when there are more than fit. All of that are
/// springs and transforms: nothing is laid out again, and a held button is one even movement.
/// </summary>
internal sealed class GlideRow : Panel
{
    private readonly double _gap, _rim;
    private readonly List<GlideItem> _items = [];
    private readonly DrawingVisual _under = new();
    private readonly RectangleGeometry _shape = new();
    private readonly Spring _scroll = new(12, rest: 0.05), _x = new(17, rest: 0.05), _w = new(17, rest: 0.05), _show = new(16);
    private readonly Movement _movement;
    private Brush _light = Ui.Accent;
    private bool _active, _placed;

    public int Index { get; private set; }
    public IReadOnlyList<GlideItem> Items => _items;
    public GlideItem? Current => Index < _items.Count ? _items[Index] : null;
    /// <summary>The mouse chose something here.</summary>
    public event Action? Pointed;

    /// <param name="rim">How far the light reaches around what is chosen. 0 for buttons, which are filled by it.</param>
    public GlideRow(double gap, double rim)
    {
        (_gap, _rim) = (gap, rim);
        _movement = new(Step);
        AddVisualChild(_under);
        Paint();
        Unloaded += (_, _) => _movement.Stop();
        Loaded += (_, _) => _movement.Start();
    }

    /// <summary>The colour of the light.</summary>
    public Brush Light { get => _light; set { _light = value; Paint(); } }
    private void Paint() { using var dc = _under.RenderOpen(); dc.DrawGeometry(_light, null, _shape); }

    protected override int VisualChildrenCount => base.VisualChildrenCount + 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? _under : base.GetVisualChild(index - 1);

    public bool Active
    {
        get => _active;
        set { if (_active == value) return; _active = value; Aim(); }
    }

    /// <summary>Changes what is in the row. What was there already stays and glides to its new place, and what is new appears.</summary>
    public void Set(IReadOnlyList<GlideItem> items)
    {
        if (_items.Select(i => i.Key).SequenceEqual(items.Select(i => i.Key)))
        {
            for (var i = 0; i < items.Count; i++) _items[i].Activate = items[i].Activate;
            return;
        }
        var before = _items.ToDictionary(i => i.Key);
        var chosen = Current?.Key;
        var next = items.Select(i => { if (!before.Remove(i.Key, out var old)) return i; old.Activate = i.Activate; return old; }).ToList();
        foreach (var gone in before.Values) Children.Remove(gone);
        foreach (var i in next.Where(i => !Children.Contains(i)))
        {
            Listen(i);
            Children.Add(i);
            _new.Add(i);
        }
        _items.Clear();
        _items.AddRange(next);
        // The focus stays on what it was on. If that is gone, on what took its place.
        Index = _items.FindIndex(i => i.Key == chosen) is >= 0 and var at ? at : Math.Clamp(Index, 0, Math.Max(0, _items.Count - 1));
        InvalidateMeasure();
        InvalidateArrange();
    }
    private readonly HashSet<GlideItem> _new = [];

    private void Listen(GlideItem item)
    {
        item.MouseMove += (_, _) => { if (!Pointer.Hidden && (_items.IndexOf(item) != Index || !_active)) { Pointed?.Invoke(); Focus(_items.IndexOf(item)); } };
        item.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Pointed?.Invoke();
            Focus(_items.IndexOf(item));
            Choose();
        };
    }

    protected override Size MeasureOverride(Size room)
    {
        double w = 0, h = 0;
        foreach (UIElement c in InternalChildren) c.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        foreach (var i in _items) { w += i.DesiredSize.Width + _gap; h = Math.Max(h, i.DesiredSize.Height); }
        return new(double.IsInfinity(room.Width) ? Math.Max(0, w - _gap) : room.Width, h);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double x = 0;
        var order = 0;
        foreach (var i in _items)
        {
            i.Arrange(new(new Point(), i.DesiredSize));
            i.Place.Goal = x;
            if (_new.Remove(i))
            {
                i.Place.Jump(x);
                if (IsLoaded) { i.Place.Jump(x + 46); i.Place.Goal = x; Ui.Move(i, OpacityProperty, 1, 320, 35 * order++, 0); }
                i.Put();
            }
            x += i.DesiredSize.Width + _gap;
        }
        _long = Math.Max(0, x - _gap);
        Aim();
        return size;
    }
    private double _long;

    /// <summary>Sends the light and the row to where they belong.</summary>
    private void Aim()
    {
        for (var i = 0; i < _items.Count; i++) _items[i].Light(_active && i == Index, !IsLoaded);
        _show.Goal = _active && Current is not null ? 1 : 0;
        if (Current is { } c && c.DesiredSize.Width > 0)
        {
            (_x.Goal, _w.Goal) = (c.Place.Goal, c.DesiredSize.Width);
            // It opens up where nothing was lit before, and does not come flying from where it was last.
            if (!_placed || _show.Value < 0.02) { _x.Jump(_x.Goal); _w.Jump(_w.Goal); _placed = true; }
            // Enough of the next one shows that there is one.
            const double Peek = 90;
            var most = Math.Max(0, _long - ActualWidth);
            var to = _scroll.Goal;
            if (_x.Goal + _w.Goal + (Index < _items.Count - 1 ? Peek : 0) - to > ActualWidth) to = _x.Goal + _w.Goal + (Index < _items.Count - 1 ? Peek : 0) - ActualWidth;
            if (_x.Goal - (Index > 0 ? Peek : 0) < to) to = _x.Goal - (Index > 0 ? Peek : 0);
            _scroll.Goal = Math.Clamp(to, 0, most);
        }
        _movement.Start();
    }

    private readonly TranslateTransform _rowMove = new();

    private bool Step(double gone)
    {
        var moves = false;
        foreach (var s in new[] { _scroll, _x, _w, _show }) { s.Step(gone); moves |= !s.Resting; }
        foreach (var i in _items) moves |= i.Step(gone);
        if (Current is { } c)
        {
            // The light is as large as what grows on it, wherever it is on its way.
            var grow = c.Size.Value - 1;
            var (dx, dy) = (_w.Value * grow / 2 + _rim, c.DesiredSize.Height * grow / 2 + _rim);
            var small = (1 - _show.Value) * Math.Min(14, c.DesiredSize.Height / 5);
            var (w, h) = (_w.Value + 2 * (dx - small), c.DesiredSize.Height + 2 * (dy - small));
            _shape.Rect = new(_x.Value - dx + small, -dy + small, Math.Max(0, w), Math.Max(0, h));
            _shape.RadiusX = _shape.RadiusY = c.Corner + _rim;
        }
        _under.Opacity = Math.Clamp(_show.Value, 0, 1);
        if (RenderTransform != _rowMove) RenderTransform = _rowMove;
        _rowMove.X = -_scroll.Value;
        return moves;
    }

    public void Focus(int index)
    {
        Index = Math.Clamp(index, 0, Math.Max(0, _items.Count - 1));
        Aim();
    }

    /// <summary>Takes what has the focus.</summary>
    public void Choose()
    {
        if (Current is not { } c) return;
        c.Press();
        _movement.Start();
        c.Activate();
    }

    public bool OnNav(Nav key)
    {
        if (key is Nav.Left or Nav.Right)
        {
            var to = Index + (key == Nav.Left ? -1 : 1);
            if (to < 0 || to >= _items.Count) return false;
            Focus(to);
            Sounds.Play(Cue.Move);
            return true;
        }
        if (key != Nav.Select || Current is null) return false;
        Choose();
        return true;
    }
}

/// <summary>A button with a drawing or the logo of a service before its words.</summary>
internal sealed class GlideButton : GlideItem
{
    private const double High = 64;
    private readonly SolidColorBrush _ink = new(((SolidColorBrush)Ui.Text).Color), _back = new(Color.FromArgb(0x2B, 255, 255, 255));
    private readonly SolidColorBrush _on;
    private readonly ScaleTransform _pop = new();

    /// <param name="icon">Draws it in the given colour.</param>
    /// <param name="on">The colour of words on the light.</param>
    public GlideButton(string key, string label, Func<Brush, FrameworkElement> icon, SolidColorBrush on, Action activate) : base(key, activate)
    {
        _on = on;
        Height = High;
        var sign = icon(_ink);
        (sign.HorizontalAlignment, sign.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        var box = new Grid { Width = 32, Height = 32, Margin = new Thickness(0, 0, 13, 0), RenderTransform = _pop, RenderTransformOrigin = new Point(0.5, 0.5), Children = { sign } };
        var words = Steady(Ui.Label(label, 23, _ink, true));
        (words.VerticalAlignment, words.TextWrapping, words.Margin) = (VerticalAlignment.Center, TextWrapping.NoWrap, new Thickness(0, -2, 0, 0));
        Children.Add(new Border { CornerRadius = new CornerRadius(Corner), Background = _back });
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 0, 28, 0), Children = { box, words } });
        System.Windows.Automation.AutomationProperties.SetName(this, label);
    }

    internal override double Corner => High / 2;
    protected internal override double Grown => 1.05;

    protected override void Lighted(bool on)
    {
        var time = TimeSpan.FromMilliseconds(160);
        _ink.BeginAnimation(SolidColorBrush.ColorProperty, new System.Windows.Media.Animation.ColorAnimation(on ? _on.Color : ((SolidColorBrush)Ui.Text).Color, time));
        Ui.Animate(_back, Brush.OpacityProperty, on ? 0 : 1, 160);
        if (on) Pop(1.22);
    }

    internal override void Press()
    {
        base.Press();
        Pop(1.35);
    }

    private void Pop(double from)
    {
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(_pop, p, 1, 380, 0, from, new System.Windows.Media.Animation.BackEase { Amplitude = 0.6 });
    }
}

/// <summary>A place to watch a title: the logo of the service on its colours, and what it costs there.</summary>
internal sealed class ServiceCard : GlideItem
{
    public const double Wide = 292, High = 176;
    private const double Top = 100;
    private readonly ScaleTransform _pop = new();
    private readonly Border _shine;

    /// <param name="ways">A drawing and words for each way to watch it there.</param>
    public ServiceCard(string key, string? mark, string name, string? within, IReadOnlyList<(string Icon, string Words)> ways, string quality, Action activate) : base(key, activate)
    {
        (Width, Height) = (Wide, High);
        var logo = ServiceMark.Of(mark);
        var (deep, bright) = logo is null ? (Color.FromRgb(0x23, 0x27, 0x30), Color.FromRgb(0x4A, 0x52, 0x63)) : (logo.Deep, logo.Bright);
        var paint = new LinearGradientBrush(bright, deep, new Point(0, 0), new Point(1, 1.25));
        paint.Freeze();
        FrameworkElement sign;
        if (logo is not null) sign = logo.Draw(168, 50, Brushes.White);
        else
        {
            // Without a logo its name is the picture.
            var letters = Steady(Ui.Label(name, name.Length > 18 ? 23 : name.Length > 11 ? 28 : 34, bold: true, maxWidth: Wide - 40));
            (letters.TextAlignment, letters.MaxHeight) = (TextAlignment.Center, 76);
            sign = letters;
        }
        (sign.HorizontalAlignment, sign.VerticalAlignment, sign.RenderTransform, sign.RenderTransformOrigin) = (HorizontalAlignment.Center, VerticalAlignment.Center, _pop, new Point(0.5, 0.5));
        var light = new RadialGradientBrush(Color.FromArgb(0x66, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)) { Center = new Point(0.5, 0), GradientOrigin = new Point(0.5, 0), RadiusX = 0.8, RadiusY = 1 };
        light.Freeze();
        _shine = new Border { CornerRadius = new CornerRadius(Corner, Corner, 0, 0), Background = light, Opacity = 0, Height = Top, VerticalAlignment = VerticalAlignment.Top };
        Children.Add(new Border { CornerRadius = new CornerRadius(Corner), Background = Below });
        Children.Add(new Border { CornerRadius = new CornerRadius(Corner, Corner, 0, 0), Background = paint, Height = Top, VerticalAlignment = VerticalAlignment.Top });
        Children.Add(_shine);
        Children.Add(new Grid { Height = Top, VerticalAlignment = VerticalAlignment.Top, Children = { sign } });
        if (quality.Length > 0)
            Children.Add(new Border
            {
                CornerRadius = new CornerRadius(6), Background = Shade, Padding = new Thickness(8, 1, 8, 3), Margin = new Thickness(0, 10, 10, 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = Steady(Ui.Label(quality, 15, bold: true)),
            });

        // Its name stands under the logo. Where the name is the picture already, the price has that place for itself.
        var under = logo is null ? within is null ? null : $"On {within}" : within is null ? name : $"{name} on {within}";
        var size = under is null ? 19 : 17;
        var costs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(18, Top + (under is null ? 23 : 39), 8, 0) };
        foreach (var (icon, words) in ways)
        {
            costs.Children.Add(MenuIcons.Draw(icon, size + 1, Showcase.Soft, 2.4).Margin(0, 2, 6, 0));
            var t = Steady(Ui.Label(words, size, under is null ? Ui.Text : Showcase.Soft).Margin(0, 0, 13, 0));
            t.TextWrapping = TextWrapping.NoWrap;
            costs.Children.Add(t);
        }
        Children.Add(costs);
        if (under is not null)
        {
            var title = Steady(Ui.Label(under, 19, bold: true));
            (title.TextWrapping, title.VerticalAlignment, title.Margin) = (TextWrapping.NoWrap, VerticalAlignment.Top, new Thickness(18, Top + 9, 16, 0));
            Children.Add(title);
        }
        System.Windows.Automation.AutomationProperties.SetName(this, $"{name}, {string.Join(", ", ways.Select(w => w.Words))}");
    }

    private static readonly Brush Below = Frozen(0xFF181B21), Shade = Frozen(0x80000000);
    private static Brush Frozen(uint argb)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return b;
    }

    internal override double Corner => 18;
    protected internal override double Grown => 1.07;

    protected override void Lighted(bool on)
    {
        Ui.Animate(_shine, OpacityProperty, on ? 1 : 0, 220);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Animate(_pop, p, on ? 1.08 : 1, 260);
    }
}
