using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>"Who's watching?": everybody who uses this VibeCast, side by side. It lies over all pages, and the page of whoever is chosen appears from behind it.</summary>
internal sealed class WhoPage : Grid
{
    private const double Tall = 330;
    private static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 }, In = new CubicEase { EasingMode = EasingMode.EaseIn };

    /// <summary>One of the people, or the way to add one.</summary>
    private sealed class Seat(Viewer? who, FrameworkElement picture, TextBlock name, StackPanel all, ScaleTransform size)
    {
        public Viewer? Who => who;
        public FrameworkElement Picture => picture;
        public TextBlock Name => name;
        public StackPanel All => all;
        public ScaleTransform Size => size;
    }

    private readonly MainWindow _window;
    private readonly RadialGradientBrush _glow = new() { Center = new(0.5, 0.42), GradientOrigin = new(0.5, 0.42), RadiusX = 0.62, RadiusY = 0.62, GradientStops = { new(Colors.Transparent, 0), new(Colors.Transparent, 1) } };
    private readonly Grid _page = new() { RenderTransformOrigin = new(0.5, 0.45) };
    private readonly ScaleTransform _depth = new();
    private readonly TextBlock _title = Ui.Label("Who's watching?", 58, bold: true);
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly ChipRow _buttons = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<Seat> _seats = [];
    private int _at;
    private bool _down, _busy;
    private Action? _entered;

    public bool IsOpen { get; private set; }

    public WhoPage(MainWindow window)
    {
        _window = window;
        Background = Ui.Background;
        Visibility = Visibility.Collapsed;
        Children.Add(new Rectangle { Fill = _glow, IsHitTestVisible = false });
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        var all = Ui.Stack(_title, _row.Margin(0, 56, 0, 0), _buttons.Margin(0, 64, 0, 0));
        all.VerticalAlignment = VerticalAlignment.Center;
        _page.RenderTransform = _depth;
        _page.Children.Add(all);
        Children.Add(_page);
        _buttons.Add("Manage profiles", () => { Close(); _window.ShowSettings("Profiles"); }, 24).Icon(MenuIcons.Settings);
        _buttons.Clicked += () => { _down = true; Paint(); };
        MouseLeftButtonUp += (_, e) => e.Handled = true;
        MouseRightButtonUp += (_, e) => e.Handled = true;
    }

    /// <param name="at">Who is highlighted. Otherwise whoever watches now.</param>
    /// <param name="entered">Lets the home page rise when it is seen for the first time.</param>
    public void Open(Viewer? at = null, Action? entered = null)
    {
        _entered = entered;
        (_down, _busy, IsOpen) = (false, false, true);
        IsHitTestVisible = true;
        Fill();
        _at = Math.Max(0, _seats.FindIndex(s => s.Who is not null && s.Who == (at ?? _window.Settings.Now)));
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        Visibility = Visibility.Visible;
        if (entered is null) Ui.Animate(this, OpacityProperty, 1, 220, 0);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(_depth, p, 1, 420, from: 0.95);
        foreach (var (s, i) in _seats.Select((s, i) => (s, i)))
        {
            Ui.Move(s.All, OpacityProperty, 1, 360, 60 + 70 * i, 0);
            var rise = (TranslateTransform)s.All.RenderTransform;
            Ui.Move(rise, TranslateTransform.YProperty, 0, 520, 60 + 70 * i, 60);
        }
        Paint();
    }

    private void Fill()
    {
        _seats.Clear();
        _row.Children.Clear();
        var who = _window.Settings.Viewers;
        var more = who.Count < ViewerLooks.Most;
        // They get smaller only when they would not fit beside each other.
        var wide = Math.Min(300, 1720.0 / (who.Count + (more ? 1 : 0)));
        var tall = Tall * wide / 300;
        foreach (var v in who) Add(v, new AvatarView(v.Avatar, v.Colour, wide, tall), v.Name);
        if (!more) return;
        var plus = MenuIcons.Draw(MenuIcons.Plus, 64, Ui.Dim);
        (plus.HorizontalAlignment, plus.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        var round = Math.Min(170, wide * 0.6);
        var circle = new Border { Width = round, Height = round, CornerRadius = new(round / 2), Background = Ui.Panel, Child = plus, VerticalAlignment = VerticalAlignment.Center };
        Add(null, new Grid { Width = wide, Height = tall, Children = { circle } }, "Add profile");

        void Add(Viewer? v, FrameworkElement picture, string called)
        {
            var name = Ui.Label(called, 30, Ui.Dim, true, wide - 16);
            (name.HorizontalAlignment, name.TextAlignment, name.TextWrapping, name.TextTrimming) = (HorizontalAlignment.Center, TextAlignment.Center, TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
            var size = new ScaleTransform();
            (picture.RenderTransform, picture.RenderTransformOrigin) = (size, new(0.5, 0.8));
            var all = new StackPanel { Width = wide, Background = Brushes.Transparent, Cursor = Cursors.Hand, RenderTransform = new TranslateTransform(), Children = { picture, name.Margin(0, 18, 0, 0) } };
            var seat = new Seat(v, picture, name, all, size);
            all.MouseMove += (_, _) => { if (!Pointer.Hidden && !_busy && (_down || _seats[_at] != seat)) { (_down, _at) = (false, _seats.IndexOf(seat)); Paint(); } };
            all.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (_busy) return; (_down, _at) = (false, _seats.IndexOf(seat)); Paint(); Choose(); };
            _seats.Add(seat);
            _row.Children.Add(all);
        }
    }

    private Seat? _lit;
    private void Paint()
    {
        _buttons.Active = _down;
        var lit = _down ? null : _seats[_at];
        foreach (var s in _seats)
        {
            var on = s == lit;
            s.Name.Foreground = on ? Ui.Text : Ui.Dim;
            Ui.Move(s.Picture, OpacityProperty, on || _down ? 1 : 0.55, 200);
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(s.Size, p, on ? 1.14 : 0.92, 320, ease: Spring);
        }
        if (lit == _lit) return;
        _lit = lit;
        (lit?.Picture as AvatarView)?.Tell(a => a.Feel("\U0001F44B"));
        var c = lit?.Who is { } v ? Faces.Tone(v.Colour) : Color.FromRgb(0x2A, 0x2F, 0x38);
        _glow.GradientStops[0].BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Color.FromArgb(0x5C, c.R, c.G, c.B), TimeSpan.FromMilliseconds(380)));
        _glow.GradientStops[1].BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Color.FromArgb(0, c.R, c.G, c.B), TimeSpan.FromMilliseconds(380)));
    }

    private async void Choose()
    {
        if (_busy) return;
        if (_down) { _buttons.OnNav(Nav.Select); return; }
        if (_seats[_at].Who is not { } who) { Close(); _window.AddViewer(); return; }
        _busy = true;
        Sounds.Play(Cue.Open);
        (_seats[_at].Picture as AvatarView)?.Tell(a => a.Feel("❤"));
        foreach (var s in _seats.Where(s => s.Who != who)) Ui.Move(s.All, OpacityProperty, 0, 220);
        foreach (var e in new UIElement[] { _title, _buttons }) Ui.Move(e, OpacityProperty, 0, 220);
        try { await Task.WhenAll(_window.ChangeViewer(who), Task.Delay(who == _window.Settings.Now ? 260 : 620)); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            // Such as a full disk. Whoever watched before still does.
            InputLog.Note($"The profile could not be changed: {e.Message}");
            _window.Together.Note.Show(null, "Couldn't switch profile", e.Message, MenuIcons.Person);
        }
        Close();
    }

    /// <summary>Makes way for what is behind it.</summary>
    /// <param name="atOnce">Something else takes the screen.</param>
    public async void Close(bool atOnce = false)
    {
        if (!IsOpen) return;
        IsOpen = false;
        IsHitTestVisible = false;
        var entered = _entered;
        _entered = null;
        _window.ShowsHomeAgain(entered);
        if (!atOnce)
        {
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(_depth, p, 1.08, 320, ease: In);
            Ui.Move(this, OpacityProperty, 0, 320);
            await Task.Delay(340);
        }
        if (IsOpen) return; // Opened again meanwhile.
        Visibility = Visibility.Collapsed;
        _row.Children.Clear(); // The characters are not drawn any more.
        _lit = null;
        foreach (var e in new UIElement[] { _title, _buttons }) { e.BeginAnimation(OpacityProperty, null); e.Opacity = 1; }
    }

    public void OnNav(Nav key)
    {
        if (_busy) return;
        switch (key)
        {
            case Nav.Left or Nav.Right when !_down:
                var to = _at + (key == Nav.Left ? -1 : 1);
                if (to < 0 || to >= _seats.Count) return;
                _at = to;
                break;
            case Nav.Down when !_down: _down = true; break;
            case Nav.Up when _down: _down = false; break;
            case Nav.Select: Choose(); return;
            case Nav.Back or Nav.Escape: Close(); return;
            default: return;
        }
        Sounds.Play(Cue.Move);
        Paint();
    }

    internal string Describe() => IsOpen ? $"who: {string.Join(", ", _seats.Select((s, i) => (i == _at && !_down ? "*" : "") + s.Name.Text))}{(_down ? " | *buttons" : "")}" : "who: closed";
}
