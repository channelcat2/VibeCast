using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The volume of the receiver or of this PC, small at the top of the screen for a moment whenever it changes. Lies over films, websites and games too.
/// Everything that moves follows one clock that only runs while something moves, and once it is gone there is no window left over the picture.
/// </summary>
public sealed class VolumeView
{
    private const double Wide = 372, Narrow = 318, High = 56, Bar = 186, Thick = 6, Top = 34, UnderBar = 108, Room = 10, Quietest = -80, Loudest = 11;
    private const string Speaker = "M4 9.5V14.5H8L13 19V5L8 9.5Z", Near = "M16.3 9.2A4.1 4.1 0 0 1 16.3 14.8", Far = "M19 6.5A8 8 0 0 1 19 17.5", Cross = "M16.5 9.5L21 14.5M21 9.5L16.5 14.5";
    private const int StaysMs = 1300;

    private readonly MainWindow _window;
    private readonly Receivers _receivers;
    private readonly OverlayWindow _overlay;
    private readonly Border _pill;
    private readonly TextBlock _value = Ui.Label("", 21, bold: true), _message = Ui.Label("", 19, Ui.Dim);
    private readonly Grid _track, _icon;
    private readonly Border _fill;
    private readonly TranslateTransform _level = new(-Bar, 0), _rise = new();
    private readonly ScaleTransform _grow = new(1, 1);
    private readonly System.Windows.Shapes.Path _near = Sign(Near), _far = Sign(Far), _cross = Sign(Cross);
    private readonly ScaleTransform _crossGrow = new(1, 1, 18.75, 12);
    private readonly DispatcherTimer _leave = new() { Interval = TimeSpan.FromMilliseconds(StaysMs) };

    // How loud it is, how much of it is there, how silent it is, and the little push at the end of the scale.
    private readonly Spring _loud = new(26, rest: 0.0005), _there = new(24), _silent = new(24), _push = new(30, 0.42, 0.02);
    private TimeSpan _drawn;
    private bool _moving, _ofReceiver;
    private VolumeLook? _look, _was, _latest; // The last two only of the receiver, which says how it is and not how it was.

    public bool IsOpen { get; private set; }
    internal Window Window => _overlay;

    public VolumeView(MainWindow window, Receivers receivers, PcVolume pc)
    {
        (_window, _receivers) = (window, receivers);
        _fill = new Border { Width = Bar, Height = Thick, CornerRadius = new CornerRadius(Thick / 2), Background = Ui.Text, RenderTransform = _level };
        _track = new Grid
        {
            Width = Bar, Height = Thick, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Clip = new RectangleGeometry(new Rect(0, 0, Bar, Thick), Thick / 2, Thick / 2), Children = { new Border { Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)) }, _fill },
        };
        _cross.RenderTransform = _crossGrow;
        _icon = new Grid { Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Children = { Sign(Speaker), _near, _far, _cross } };
        Typography.SetNumeralAlignment(_value, FontNumeralAlignment.Tabular); // So that nothing trembles while it counts.
        _value.TextWrapping = _message.TextWrapping = TextWrapping.NoWrap;
        _value.VerticalAlignment = _message.VerticalAlignment = VerticalAlignment.Center;
        _value.HorizontalAlignment = HorizontalAlignment.Right;
        _pill = new Border
        {
            Background = Ui.Glass, BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(High / 2),
            Padding = new Thickness(19, 0, 23, 0), Height = High, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(Room), RenderTransformOrigin = new Point(0.5, 0),
            RenderTransform = new TransformGroup { Children = { _grow, _rise } },
            Child = new Grid { Children = { _icon, _track.Margin(41, 0, 0, 0), _message.Margin(43, 0, 0, 2), _value.Margin(0, 0, 0, 1) } },
        };
        _overlay = new OverlayWindow(window, new Grid { IsHitTestVisible = false, Children = { _pill } });
        _leave.Tick += (_, _) => { _leave.Stop(); (_there.Goal, _there.Pull) = (0, 15); Move(); };
        receivers.Show += () => { if (OfReceiver() is { } look) { _ofReceiver = true; Show(_was, look); } };
        receivers.Changed += () =>
        {
            (_was, _latest) = (_latest, OfReceiver());
            if (IsOpen && _ofReceiver) { if (_latest is { } look) Paint(look); else Close(); }
        };
        pc.Turned += (before, now) => { _ofReceiver = false; Show(before, now); };
    }

    private static System.Windows.Shapes.Path Sign(string data) => MenuIcons.Draw(data, 28, Ui.Text);

    private VolumeLook? OfReceiver()
    {
        if (_receivers.Current is not { } r) return null;
        var v = _receivers.Volume;
        if (!_receivers.Answers || v.On == false) return new(0, false, "", Message: $"{r.Title}: {_receivers.Status}");
        // The bar is full where VibeCast stops, so it can be seen why it gets no louder.
        var top = Math.Clamp(_window.Settings.VolumeLimit, Quietest + 1, Loudest);
        return new(v.Db is { } db ? Math.Clamp((db - Quietest) / (top - Quietest), 0, 1) : 0, v.Muted, v.Muted && v.Db is { } was ? Receivers.Words(was) : _receivers.Status, v.AtLimit);
    }

    /// <summary>Shows it. What was before is where the bar sets out from, when it is not up already.</summary>
    private void Show(VolumeLook? before, VolumeLook now)
    {
        if (_window.WindowState == WindowState.Minimized) return;
        if (!IsOpen)
        {
            var from = before is { Message: null } && now.Message is null ? before : now;
            _loud.Jump(from.Level);
            _silent.Jump(from.Muted ? 1 : 0);
            _there.Jump(0);
            _push.Jump(0);
        }
        Paint(now);
        if (now.AtEnd) _push.Push(260);
        (_there.Goal, _there.Pull) = (1, 24);
        IsOpen = true;
        Draw();
        Reposition();
        Move();
        _leave.Stop();
        _leave.Start();
    }

    private void Paint(VolumeLook look)
    {
        _look = look;
        var words = look.Message is not null;
        _message.Text = look.Message ?? "";
        _value.Text = look.Value;
        _pill.Width = words || _ofReceiver ? Wide : Narrow; // Percent need less room than decibels.
        _track.Visibility = _value.Visibility = words ? Visibility.Collapsed : Visibility.Visible;
        _loud.Goal = look.Level;
        _silent.Goal = look.Muted ? 1 : 0;
        Move();
    }

    private void Move()
    {
        if (_moving || !IsOpen) return;
        (_moving, _drawn) = (true, TimeSpan.Zero);
        CompositionTarget.Rendering += Frame;
    }

    private void Frame(object? sender, EventArgs e)
    {
        var at = ((RenderingEventArgs)e).RenderingTime;
        if (at == _drawn) return; // Asked twice for the same picture.
        var seconds = _drawn == TimeSpan.Zero ? 1 / 120.0 : Math.Min((at - _drawn).TotalSeconds, 0.05);
        _drawn = at;
        foreach (var s in (ReadOnlySpan<Spring>)[_loud, _there, _silent, _push]) s.Step(seconds);
        Draw();
        if (_there is { Goal: 0, Value: < 0.004 }) { Close(); return; }
        if (_loud.Resting && _there.Resting && _silent.Resting && _push.Resting) Still();
    }

    private void Still()
    {
        if (!_moving) return;
        _moving = false;
        CompositionTarget.Rendering -= Frame;
    }

    private void Draw()
    {
        var (loud, there, silent) = (Math.Clamp(_loud.Value, 0, 1), Math.Clamp(_there.Value, 0, 1), Math.Clamp(_silent.Value, 0, 1));
        _level.X = (loud - 1) * Bar;
        _pill.Opacity = there;
        _rise.Y = (there - 1) * 14;
        _grow.ScaleX = 0.95 + 0.05 * there + _push.Value / Wide;
        _grow.ScaleY = 0.95 + 0.05 * there;
        _near.Opacity = Math.Clamp(loud / 0.04, 0, 1) * (1 - silent);
        _far.Opacity = Math.Clamp((loud - 0.4) / 0.2, 0, 1) * (1 - silent);
        _cross.Opacity = silent;
        _crossGrow.ScaleX = _crossGrow.ScaleY = 0.5 + 0.5 * silent;
        _fill.Opacity = 1 - 0.68 * silent;
        _value.Opacity = 1 - 0.5 * silent;
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.ViewSize);
        var (w, h) = ((Wide + 2 * Room) * s, (High + 2 * Room) * s);
        // The home page and Plex have their tabs and buttons at the top, which it must not hide.
        var at = _window.PointAt((view.Width - w) / 2, ((_window.PadPlace == PadHints.Place.Page ? UnderBar : Top) - Room) * s);
        // Below whatever else is at the top just now, such as the card of a party.
        foreach (var other in _window.AtTop)
            if (other.IsVisible && other.Left < at.X + w && other.Left + other.Width > at.X && other.Top < at.Y + h && other.Top + other.Height > at.Y) at.Y = other.Top + other.Height;
        _overlay.ShowAt(at, w, h, s);
        _overlay.Raise();
    }

    public void Close()
    {
        _leave.Stop();
        Still();
        if (!IsOpen) return;
        IsOpen = false;
        _overlay.Hide();
    }

    internal string Describe() => $"volume open={IsOpen} moving={_moving} says={_look?.Message ?? _look?.Value} muted={_look?.Muted} bar={_loud.Value:0.000} of {_look?.Level:0.000}";
}
