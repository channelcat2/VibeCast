using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace VibeCast;

public enum Nav
{
    Up, Down, Left, Right, Select, Back, PageUp, PageDown, Menu, Escape,
    PlayPause, Play, Pause, Stop, Next, Previous, Forward, Rewind,
}

/// <summary>One full page. Every remote, keyboard and media key arrives here as a <see cref="Nav"/>.</summary>
public abstract class Screen : Grid
{
    /// <summary>Returns false when the key was not used, so the window can act on it.</summary>
    public abstract bool OnNav(Nav key);
    public virtual void OnShown() { }
    public virtual void OnLetter(char c) { }
    /// <summary>Digits and other characters from a real keyboard. True when the page has a use for them.</summary>
    public virtual bool OnText(string text) => false;
    /// <summary>Somebody is writing here on a real keyboard, so Space is a space and not OK.</summary>
    public virtual bool Writing => false;
    /// <summary>Another section of the settings takes its place. It may come back.</summary>
    public virtual void OnHidden() { }
    /// <summary>Called with false while the top bar has the focus.</summary>
    public virtual void SetActive(bool active) { }
    /// <summary>Where the title in focus has its picture on this page, and that picture. Films grow out of it and shrink back into it.</summary>
    public virtual (Rect Area, ImageSource? Image)? Picture => null;
    /// <summary>That picture lies behind the page, so a film that ends fades into it instead of covering the words.</summary>
    internal virtual bool PictureBehind => false;
    /// <summary>The button in focus, in its own window. A small menu about it comes up there. Null when the picture is the place for that.</summary>
    internal virtual FrameworkElement? Pressed => null;
    /// <summary>Keys of a real keyboard, before they become a <see cref="Nav"/>. True when the page used it. For games.</summary>
    public virtual bool OnKey(Key key, bool down, bool repeat) => false;
    /// <summary>Esc was pressed, or the button that opens VibeCast's menu. True when the page did something of its own with it, such as a game that shows its menu. Otherwise Esc goes back.</summary>
    public virtual bool OnEscape() => false;
    /// <summary>Something runs that must not be disturbed, such as a game: nothing is downloaded, and no notice comes up.</summary>
    public virtual bool Busy => false;
    /// <summary>
    /// The page stands behind the window of another program, such as a game it has started. While that is in front, the buttons of remotes are left to
    /// it, and only Home brings VibeCast back. So the page need not minimize the window, and nobody sees the desktop between the two. Since version 10.
    /// </summary>
    public virtual bool Behind => false;
    /// <summary>VibeCast is about to be in the background or closing, so save what matters and stand still.</summary>
    public virtual void OnLeaving() { }
    /// <summary>The page is gone for good.</summary>
    public virtual void Close() { }
}

public static class Ui
{
    public static readonly Brush Background = B(0xFF0E1013), Panel = B(0xFF1B1E24), PanelHigh = B(0xFF2A2F38),
        Text = B(0xFFF2F3F5), Dim = B(0xFFA3A9B4), Accent = B(0xFFE5A00D), OnAccent = B(0xFF14110A), Danger = B(0xFFFF8A80),
        Glass = B(0xE60E1013);
    public static readonly FontFamily Font = new("Segoe UI Variable Display, Segoe UI");

    private static Brush B(uint argb)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return b;
    }

    public static TextBlock Label(string text, double size, Brush? color = null, bool bold = false, double maxWidth = double.PositiveInfinity) => new()
    {
        Text = text, FontSize = size, Foreground = color ?? Text, FontFamily = Font, MaxWidth = maxWidth,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    /// <summary>The mark from the app's icon, in white. The same shape as in tools/make_icon.py.</summary>
    public static Viewbox Logo(double height)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        foreach (var (path, width) in new[] { ("M6.9 12.4L12 20 17.1 12.4", 2.9), ("M7.24 8.22A12.7 12.7 0 0 1 16.76 8.22", 1.8), ("M6.01 5.16A16 16 0 0 1 17.99 5.16", 1.8) })
            canvas.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(path), Stroke = Brushes.White, StrokeThickness = width,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            });
        return new Viewbox { Height = height, Width = height, Child = canvas };
    }

    public static StackPanel Stack(params UIElement[] children)
    {
        var s = new StackPanel();
        foreach (var c in children) s.Children.Add(c);
        return s;
    }

    public static T Margin<T>(this T e, double l, double t, double r, double b) where T : FrameworkElement
    {
        e.Margin = new Thickness(l, t, r, b);
        return e;
    }

    /// <summary>The small boxes that say 4K, Dolby Atmos and so on.</summary>
    public static Border Badge(string text, double size = 18) => new()
    {
        BorderBrush = Dim, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(6),
        Padding = new Thickness(11, 3, 11, 5), Margin = new Thickness(0, 0, 10, 0), Child = Label(text, size, bold: true),
    };

    /// <summary>Animates from where it is now. A finished animation costs nothing.</summary>
    public static void Animate(IAnimatable target, DependencyProperty property, double to, int ms, double? from = null, int delay = 0) =>
        target.BeginAnimation(property, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
        {
            From = from, BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        }, HandoffBehavior.SnapshotAndReplace);

    private static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };

    /// <summary>Moves a value after a delay. A start value holds until the movement begins.</summary>
    public static void Move(IAnimatable target, DependencyProperty property, double to, int ms, int delay = 0, double? from = null, IEasingFunction? ease = null, int? rate = null)
    {
        var a = new DoubleAnimationUsingKeyFrames();
        if (rate is not null) Timeline.SetDesiredFrameRate(a, rate);
        if (from is { } start)
        {
            // The start value holds until the movement begins.
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if (delay > 0) a.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
        }
        a.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + ms)), ease ?? Out));
        target.BeginAnimation(property, a, HandoffBehavior.SnapshotAndReplace);
    }

    public static string Time(long ms)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    public static string Duration(long ms)
    {
        var t = TimeSpan.FromMilliseconds(ms);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{Math.Max(1, (int)t.TotalMinutes)} min";
    }
}

/// <summary>A button a remote can reach.</summary>
public sealed class Chip : Border
{
    private readonly TextBlock _text;
    private bool _focused, _current;
    public Action Activate { get; }

    public Chip(string label, Action activate, double size = 24)
    {
        Activate = activate;
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(26, 11, 26, 13);
        Margin = new Thickness(0, 0, 14, 0);
        Child = _text = Ui.Label(label, size, bold: true);
        Cursor = Cursors.Hand;
        Paint();
        Theming.While(this, () => { _backOf = null; Paint(); InvalidateVisual(); });
    }

    protected override void OnRender(DrawingContext dc) { if (!LookBorder.Draw(dc, this)) base.OnRender(dc); }

    /// <summary>A round picture before the words.</summary>
    public void Show(System.Windows.Media.ImageSource picture)
    {
        Child = null;
        _text.VerticalAlignment = VerticalAlignment.Center;
        Padding = new Thickness(14, 7, 24, 8);
        Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { new System.Windows.Shapes.Ellipse { Width = 38, Height = 38, Margin = new Thickness(0, 0, 12, 0), Fill = new ImageBrush(picture) { Stretch = Stretch.UniformToFill } }, _text },
        };
    }

    /// <summary>A drawing before the words, such as somebody's icon.</summary>
    public Chip Show(FrameworkElement picture)
    {
        ((_text.Parent as Panel)?.Children)?.Remove(_text);
        Child = null;
        _text.VerticalAlignment = VerticalAlignment.Center;
        Padding = new Thickness(12, 7, 22, 8);
        Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { picture.Margin(0, 0, 12, 0), _text } };
        return this;
    }

    /// <summary>A line drawing before the words, in their colour.</summary>
    internal Chip Icon(string drawing)
    {
        if (_icon is not null) { _icon.Data = Geometry.Parse(drawing); return this; }
        _icon = MenuIcons.Draw(drawing, _text.FontSize * 1.15, _text.Foreground, 2.2).Margin(0, 1, 11, 0);
        Child = null;
        _text.VerticalAlignment = VerticalAlignment.Center;
        Padding = new Thickness(20, 11, 24, 13);
        Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _icon, _text } };
        return this;
    }
    private System.Windows.Shapes.Path? _icon;

    /// <summary>Only a line drawing. The label is what screen readers say.</summary>
    internal Chip Only(string drawing)
    {
        _icon = MenuIcons.Draw(drawing, _text.FontSize * 1.25, _text.Foreground, 2.2);
        Padding = new Thickness(16, 12, 16, 12);
        Child = new Grid { Children = { _icon } };
        System.Windows.Automation.AutomationProperties.SetName(this, _text.Text);
        return this;
    }

    /// <summary>Only a round picture. The label is what screen readers say.</summary>
    internal Chip Round(FrameworkElement picture)
    {
        Padding = new Thickness(5);
        CornerRadius = new CornerRadius(picture.Height / 2 + 5);
        ((picture.Parent as Panel)?.Children)?.Remove(picture);
        Child = new Grid { Children = { picture } };
        System.Windows.Automation.AutomationProperties.SetName(this, _text.Text);
        return this;
    }

    /// <summary>A small sign at the corner of a round button for what waits behind it.</summary>
    internal Chip Badge(string? drawing)
    {
        if (drawing is null || Child is not Panel inside) return this;
        var sign = MenuIcons.Draw(drawing, 15, Theming.OnAccent, 2.8);
        (sign.HorizontalAlignment, sign.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        inside.Children.Add(new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Theming.Accent, BorderBrush = Ui.Background, BorderThickness = new Thickness(2.5), Child = sign,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -9, -11, 0),
        });
        return this;
    }

    private System.Windows.Shapes.Ellipse? _dot;
    /// <summary>Something new is behind this button.</summary>
    internal bool Dot
    {
        get => _dot is not null;
        set
        {
            if (value == Dot || Child is not Panel inside) return;
            if (!value) { inside.Children.Remove(_dot); _dot = null; return; }
            _dot = new() { Width = 13, Height = 13, Fill = Theming.Accent, Stroke = Ui.Background, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(inside is Grid ? 0 : 6, -6, -8, 0) };
            inside.Children.Add(_dot);
        }
    }

    /// <summary>What it is filled with while nothing is up with it.</summary>
    internal Brush Rest { get => _rest; set { _rest = value; Paint(); } }
    private Brush _rest = Theming.Panel;

    public string Label { get => _text.Text; set { if (_text.Text != value) _text.Text = value; } }
    public bool Focused { get => _focused; set { _focused = value; Paint(); } }
    /// <summary>Marks the page that is open, or the choice in use, when the focus is elsewhere.</summary>
    public bool Current { get => _current; set { _current = value; Paint(); } }

    /// <summary>It stands in a row, whose highlight glides beneath the chips. So this one only makes way for it.</summary>
    internal bool InRow { get; set { field = value; Paint(); } }
    private Brush? _back, _backOf;
    private readonly SolidColorBrush _ink = new(((SolidColorBrush)Ui.Text).Color);
    private const int Fade = 150;

    private void Paint()
    {
        var rest = _current ? Theming.PanelHigh : _rest;
        if (!InRow) Background = _focused ? Theming.Accent : rest;
        else
        {
            if (_backOf != rest) (_backOf, Background) = (rest, _back = rest.Clone());
            Ease(_back!, Brush.OpacityProperty, _focused ? 0.0 : 1.0, () => new DoubleAnimation(_focused ? 0 : 1, TimeSpan.FromMilliseconds(Fade)));
        }
        var ink = ((SolidColorBrush)(_focused ? Theming.OnAccent : _current ? Theming.Accent : Ui.Text)).Color;
        Ease(_ink, SolidColorBrush.ColorProperty, ink, () => new ColorAnimation(ink, TimeSpan.FromMilliseconds(Fade)));
        _text.Foreground = _ink;
        if (_icon is not null) _icon.Stroke = _ink;
    }

    /// <summary>Goes there gently while it can be seen, and at once otherwise.</summary>
    private void Ease(Animatable what, DependencyProperty property, object to, Func<AnimationTimeline> how)
    {
        if (Equals(what.GetAnimationBaseValue(property), to)) return;
        what.BeginAnimation(property, IsLoaded && InRow ? how() : null);
        what.SetValue(property, to); // Under the animation, for whoever asks where it is going.
    }
}

/// <summary>A line of chips with one focus. The highlight glides from chip to chip.</summary>
public sealed class ChipRow : StackPanel
{
    private bool _active;

    // Drawn beneath the chips, and moved without any layout.
    private readonly Light _pill = new();
    private Rect _at = Rect.Empty; // Where it is, or is on its way to. Empty while there is none.
    private const int GlideMs = 200;
    public int Index { get; private set; }
    public event Action? Clicked;
    /// <summary>The focus follows the pointer, as in an ordinary menu.</summary>
    public bool HoverFocus { get; init; }

    public ChipRow(bool vertical = false)
    {
        Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
        AddVisualChild(_pill);
    }

    protected override int VisualChildrenCount => base.VisualChildrenCount + 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? _pill : base.GetVisualChild(index - 1);

    protected override Size ArrangeOverride(Size size)
    {
        var used = base.ArrangeOverride(size);
        _pill.Arrange(new Rect(used));
        PlacePill();
        return used;
    }

    protected override Size MeasureOverride(Size size)
    {
        _pill.Measure(size);
        return base.MeasureOverride(size);
    }

    private sealed class Light : LookShape
    {
        private static readonly IEasingFunction Ease = Slow();
        private Rect _on;
        private static CubicEase Slow() { var e = new CubicEase { EasingMode = EasingMode.EaseOut }; e.Freeze(); return e; }

        public Light() => Opacity = 0;
        protected override void Paint(DrawingContext dc, Geometry shape, Rect at, double round)
        {
            dc.DrawGeometry(Theming.Lit, null, shape);
            if (!Plain) LookPaint.Lit(dc, at, round);
        }

        /// <param name="fresh">Nothing was lit before, so it opens up in its place.</param>
        public void To(Rect to, double round, bool fresh, bool moving)
        {
            Rounded(to, round, 0);
            if (fresh && moving) Put(Rect.Inflate(to, -Math.Min(10, to.Width / 4), -Math.Min(6, to.Height / 4)));
            else if (_on.Width > 0 && moving) Put(_on);
            if (moving) Run(to, GlideMs, Ease); else Put(to);
            _on = to;
        }
    }

    /// <summary>Under the chip in focus, once that has its place.</summary>
    private void PlacePill()
    {
        if (!_active || Index >= Children.Count)
        {
            if (_at.IsEmpty) return;
            _at = Rect.Empty;
            Ui.Animate(_pill, OpacityProperty, 0, 140);
            return;
        }
        var chip = (Chip)Children[Index];
        var to = new Rect((Point)VisualTreeHelper.GetOffset(chip), chip.RenderSize);
        if (to == _at || to.Width <= 0) return;
        if (_at.IsEmpty) Ui.Animate(_pill, OpacityProperty, 1, 120);
        _pill.To(to, chip.CornerRadius.TopLeft, _at.IsEmpty, IsLoaded);
        _at = to;
    }

    public Chip Add(string label, Action activate, double size = 24)
    {
        var chip = new Chip(label, activate, size) { InRow = true };
        if (Orientation == Orientation.Vertical) chip.Margin = new Thickness(0, 0, 0, 10);
        chip.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Focus(Children.IndexOf(chip)); // First, so that the light doesn't start at the chip it was on last.
            Clicked?.Invoke();
            chip.Activate();
        };
        if (HoverFocus) chip.MouseEnter += (_, _) => { if (!Pointer.Hidden) Focus(Children.IndexOf(chip)); };
        Children.Add(chip);
        Paint();
        return chip;
    }

    public void Clear() { Children.Clear(); Index = 0; }
    public bool Active { get => _active; set { _active = value; Paint(); } }

    public void Focus(int index)
    {
        Index = Math.Clamp(index, 0, Math.Max(0, Children.Count - 1));
        Paint();
    }

    private void Paint()
    {
        for (var i = 0; i < Children.Count; i++) ((Chip)Children[i]).Focused = _active && i == Index;
        if (IsArrangeValid) PlacePill(); // Otherwise as soon as the chips have their places.
        if (_active && Index < Children.Count) ((Chip)Children[Index]).BringIntoView();
    }

    public bool OnNav(Nav key)
    {
        var (back, on) = Orientation == Orientation.Vertical ? (Nav.Up, Nav.Down) : (Nav.Left, Nav.Right);
        if (key == back) { if (Index == 0) return false; Focus(Index - 1); Sounds.Play(Cue.Move); return true; }
        if (key == on) { if (Index >= Children.Count - 1) return false; Focus(Index + 1); Sounds.Play(Cue.Move); return true; }
        if (key != Nav.Select || Index >= Children.Count) return false;
        ((Chip)Children[Index]).Activate();
        return true;
    }
}
