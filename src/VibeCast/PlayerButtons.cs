using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace VibeCast;

/// <summary>A button over a film. Its name says what is on now, such as the language, so it is asked for each time.</summary>
/// <param name="Lit">Whether what it stands for is on.</param>
/// <param name="Apart">A little space before it.</param>
/// <param name="Value">Always written beside its picture, which makes it wider, such as the volume.</param>
/// <param name="Wheel">What the wheel of a mouse does over it: up (1) or down (-1).</param>
internal sealed record PlayerButton(string Id, string Icon, Func<string> Name, Action Run, Func<bool>? Lit = null, bool Main = false, bool Apart = false, Func<string>? Value = null, Action<int>? Wheel = null);

/// <summary>
/// The round buttons under the timeline of a film, as over the streaming services: the one in focus grows, turns white and says its name beneath it.
/// Places are worked out here and everything that moves is a transform, so nothing is laid out while a film plays.
/// </summary>
internal sealed class PlayerButtons : Canvas
{
    private const double Size = 66, MainSize = 82, Wide = 138, Gap = 20, Space = 26, NameHeight = 44;
    private static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 };
    private static readonly Color Ink = ((SolidColorBrush)Ui.Text).Color, Dark = Color.FromRgb(0x11, 0x13, 0x17), Gold = ((SolidColorBrush)Ui.Accent).Color, DeepGold = Color.FromRgb(0xA8, 0x70, 0x00);
    private readonly List<Round> _all = [];
    private bool _active;

    public int Index { get; private set; }
    /// <summary>The pointer went to a button, or left them all.</summary>
    public event Action<bool>? Pointed;
    public PlayerButton? Selected => Index < _all.Count ? _all[Index].Button : null;

    public PlayerButtons()
    {
        Height = MainSize + NameHeight;
        MouseLeave += (_, _) =>
        {
            if (_pointed) Pointed?.Invoke(_pointed = false); // The focus of a remote stays where it is.
        };
    }

    /// <summary>Shows these. Those that were there already stay, and move over for new ones.</summary>
    public void Fill(IReadOnlyList<PlayerButton> buttons)
    {
        var focus = Selected?.Id;
        var old = _all.ToDictionary(r => r.Button.Id);
        _all.Clear();
        double x = 0;
        foreach (var b in buttons)
        {
            if (b.Apart) x += Space;
            if (old.Remove(b.Id, out var round)) round.Button = b;
            else
            {
                round = new Round(b, b.Main ? MainSize : Size);
                var made = round;
                made.MouseMove += (_, e) => { if (Moved(e)) Point(made); };
                made.MouseLeftButtonUp += (_, e) => { e.Handled = true; Point(made); made.Press(); };
                if (b.Wheel is not null) made.MouseWheel += (_, e) => { e.Handled = true; Point(made); made.Button.Wheel?.Invoke(Math.Sign(e.Delta)); };
                Children.Add(made);
                if (IsVisible) made.Arrive(0);
            }
            round.PlaceAt(x, IsVisible);
            x += round.Width + Gap;
            _all.Add(round);
        }
        Width = Math.Max(0, x - Gap); // So that what stands beside them knows where they end.
        foreach (var gone in old.Values) Children.Remove(gone);
        Index = Math.Max(0, _all.FindIndex(r => r.Button.Id == focus));
        Paint();
    }

    /// <summary>Where the top of a button is on the screen, for a menu that belongs to it.</summary>
    public Point? PlaceOf(string id) => _all.Find(r => r.Button.Id == id) is { IsVisible: true } r ? r.PointToScreen(new Point(0, 0)) : null;

    private void Point(Round at)
    {
        Focus(_all.IndexOf(at));
        Pointed?.Invoke(_pointed = true);
    }
    private bool _pointed;

    private Point _pointer = new(-1, -1);
    /// <summary>Windows also reports movement when something slides under a pointer that is lying still.</summary>
    private bool Moved(MouseEventArgs e)
    {
        var p = PointToScreen(e.GetPosition(this));
        var moved = _pointer.X >= 0 && (p - _pointer).Length > 1;
        _pointer = p;
        return moved;
    }

    public bool Active { get => _active; set { if (_active == value) return; _active = value; Paint(); } }

    public void Focus(int index)
    {
        Index = Math.Clamp(index, 0, Math.Max(0, _all.Count - 1));
        Paint();
    }

    /// <summary>Reads the names and what is on again.</summary>
    public void Paint()
    {
        for (var i = 0; i < _all.Count; i++) _all[i].Paint(_active && i == Index);
    }

    /// <summary>They come up one after the other.</summary>
    public void Arrive(int delay)
    {
        for (var i = 0; i < _all.Count; i++) _all[i].Arrive(delay + i * 26);
    }

    public bool OnNav(Nav key)
    {
        _pointed = false;
        switch (key)
        {
            case Nav.Left or Nav.Right:
                var to = Index + (key == Nav.Left ? -1 : 1);
                if (to < 0 || to >= _all.Count) return false;
                Focus(to);
                Sounds.Play(Cue.Move);
                return true;
            case Nav.Select when Index < _all.Count: _all[Index].Press(); return true;
            default: return false;
        }
    }

    /// <summary>What is seen of them, each with the radius of its corners, or -1 for a round one.</summary>
    internal IEnumerable<(FrameworkElement, double)> Shapes => _all.SelectMany(r => r.Shapes);

    private sealed class Round : Grid
    {
        public IEnumerable<(FrameworkElement, double)> Shapes => _on ? [((FrameworkElement)Children[0], -1), (_name, 8)] : [((FrameworkElement)Children[0], -1)];

        private readonly ScaleTransform _size = new(), _press = new();
        private readonly TranslateTransform _aside = new(), _rise = new(), _drop = new();
        private readonly Rectangle _white = new() { Fill = Ui.Text, Opacity = 0 };
        private readonly TextBlock? _value;
        private readonly SolidColorBrush _ink = new(Ink);
        private readonly Path _icon;
        private readonly TextBlock _name = Ui.Label("", 21, bold: true, maxWidth: 620);
        private readonly Canvas _below = new() { Opacity = 0, IsHitTestVisible = false };
        private double _left;
        private bool _on, _lit;
        private string _drawn;
        private PlayerButton _button;
        public PlayerButton Button { get => _button; set => _button = value; }

        public Round(PlayerButton button, double size)
        {
            (_button, _drawn) = (button, button.Icon);
            (Width, Height, Cursor) = (button.Value is null ? size : Wide, size, Cursors.Hand);
            _white.RadiusX = _white.RadiusY = size / 2;
            SetTop(this, (MainSize - size) / 2);
            RenderTransform = new TransformGroup { Children = { _aside, _rise } };
            _icon = MenuIcons.Draw(button.Icon, size * 0.43, _ink, 2.1);
            if (button.Main) _icon.Fill = _ink; // Solid, as it is the one that is used most.
            _icon.HorizontalAlignment = HorizontalAlignment.Center;
            (_icon.RenderTransformOrigin, _icon.RenderTransform) = (new Point(0.5, 0.5), _press);
            Children.Add(new Grid { RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _size, Children = { new Rectangle { Fill = Showcase.Glassy, RadiusX = size / 2, RadiusY = size / 2 }, _white, _icon } });
            if (button.Value is not null)
            {
                _icon.HorizontalAlignment = HorizontalAlignment.Left;
                _icon.Margin = new Thickness(20, 0, 0, 0);
                _value = Ui.Label("", 20, bold: true);
                (_value.Foreground, _value.HorizontalAlignment, _value.VerticalAlignment, _value.Margin) = (_ink, HorizontalAlignment.Center, VerticalAlignment.Center, new Thickness(44, 0, 6, 0));
                ((Grid)Children[0]).Children.Add(_value);
            }
            (_name.TextWrapping, _name.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
            _name.RenderTransform = _drop;
            _below.Children.Add(_name);
            Canvas.SetTop(_name, size + (MainSize - size) / 2 + 8);
            Children.Add(_below);
        }

        public void PlaceAt(double x, bool glide)
        {
            if (x == _left && !double.IsNaN(GetLeft(this))) return;
            if (glide && !double.IsNaN(GetLeft(this))) Ui.Move(_aside, TranslateTransform.XProperty, 0, 260, from: _left - x + _aside.X);
            SetLeft(this, _left = x);
        }

        public void Arrive(int delay)
        {
            Ui.Move(this, OpacityProperty, 1, 220, delay, from: 0);
            Ui.Move(_rise, TranslateTransform.YProperty, 0, 380, delay, from: 30, ease: Spring);
        }

        public void Press()
        {
            Pop(0.8);
            _button.Run();
        }

        private void Pop(double from)
        {
            Ui.Move(_press, ScaleTransform.ScaleXProperty, 1, 260, from: from, ease: Spring);
            Ui.Move(_press, ScaleTransform.ScaleYProperty, 1, 260, from: from, ease: Spring);
        }

        public void Paint(bool on)
        {
            if (_drawn != _button.Icon)
            {
                _icon.Data = Geometry.Parse(_drawn = _button.Icon);
                Pop(0.55);
            }
            if (_value is not null && _button.Value?.Invoke() is { } value && _value.Text != value) _value.Text = value;
            var name = _button.Name();
            if (_name.Text != name)
            {
                _name.Text = name;
                _name.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(_name, Math.Max(-_left, (Width - _name.DesiredSize.Width) / 2)); // Never past the first button.
            }
            var lit = _button.Lit?.Invoke() == true;
            if (on == _on && lit == _lit) return;
            var moved = on != _on;
            (_on, _lit) = (on, lit);
            _ink.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(on ? lit ? DeepGold : Dark : lit ? Gold : Ink, TimeSpan.FromMilliseconds(140)));
            if (!moved) return;
            SetZIndex(this, on ? 1 : 0);
            Ui.Animate(_white, OpacityProperty, on ? 1 : 0, 140);
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(_size, p, on ? 1.15 : 1, on ? 260 : 180, ease: on ? Spring : null);
            Ui.Animate(_below, OpacityProperty, on ? 1 : 0, on ? 160 : 90);
            if (on) Ui.Move(_drop, TranslateTransform.YProperty, 0, 220, from: -8);
        }
    }
}
