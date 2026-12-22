using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Everybody in the party at the left edge of the screen, with what they feel flying out of their icon and what they write beside it. They come when
/// something happens and leave again, so that most of the time a film has the screen for itself and nothing has to be drawn over it.
/// </summary>
public sealed class PartyFaces
{
    // Films keep their subtitles, and games most of what they show, out of here.
    private const double Wide = 600, High = 700, Face = 68, Step = 84, Low = 150;
    internal const int Most = 8;
    private const int MostFlying = 24, StayMs = 6000, Rate = 40;

    private sealed class Seat
    {
        public required Person Who;
        public required FrameworkElement Icon;
        public readonly ScaleTransform Hop = new(1, 1);
        public double Y;
        public Border? Bubble;
        public long BubbleUntil;
    }

    private readonly MainWindow _window;
    private readonly OverlayWindow _overlay;
    private readonly Canvas _faces = new() { Width = Wide, Height = High }, _flying = new() { Width = Wide, Height = High };
    private readonly Grid _all;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly List<Seat> _seats = [];
    private readonly Random _random = new();
    private long _until;
    private bool _leaving;

    public bool IsOpen { get; private set; }
    internal Window Window => _overlay;

    internal PartyFaces(MainWindow window)
    {
        _window = window;
        _all = new Grid { Children = { _faces, _flying }, IsHitTestVisible = false };
        _overlay = new OverlayWindow(window, _all);
        _tick.Tick += (_, _) => Look();
    }

    private bool Wanted => _window.Settings.PartyFaces && _window.WindowState != WindowState.Minimized;

    /// <summary>Shows who is there, for a moment.</summary>
    internal void Come(IReadOnlyList<Person> people, int ms = StayMs)
    {
        if (!Wanted || people.Count < 2) { Close(); return; }
        Seats(people);
        _until = Math.Max(_until, Environment.TickCount64 + ms);
        if (_leaving || !IsOpen) { _leaving = false; Ui.Animate(_all, UIElement.OpacityProperty, 1, 150); }
        if (IsOpen) return;
        IsOpen = true;
        Reposition();
        _tick.Start();
    }

    private void Seats(IReadOnlyList<Person> people)
    {
        // Somebody who only just did something is always among them.
        var there = people.Take(Most).ToList();
        if (there.Count == _seats.Count && there.Zip(_seats).All(p => p.First.Id == p.Second.Who.Id && (p.First.Name, p.First.Face, p.First.Colour) == (p.Second.Who.Name, p.Second.Who.Face, p.Second.Who.Colour))) return;
        foreach (var s in _seats.Where(s => there.All(p => p.Id != s.Who.Id)).ToList()) { Drop(s); _faces.Children.Remove(s.Icon); _seats.Remove(s); }
        var y = High - Face - 12;
        foreach (var p in there)
        {
            var seat = _seats.Find(s => s.Who.Id == p.Id);
            if (seat is null || (seat.Who.Name, seat.Who.Face, seat.Who.Colour) != (p.Name, p.Face, p.Colour))
            {
                if (seat is not null) { Drop(seat); _faces.Children.Remove(seat.Icon); _seats.Remove(seat); }
                var icon = new Border { CornerRadius = new CornerRadius(Face), Padding = new Thickness(3), Background = Ui.Background, Child = Faces.Draw(p.Face, p.Colour, Face - 6, p.Name), RenderTransformOrigin = new Point(0.5, 0.5) };
                _seats.Add(seat = new() { Who = p, Icon = icon });
                icon.RenderTransform = seat.Hop;
                Canvas.SetLeft(icon, 8);
                _faces.Children.Add(icon);
                Spring(seat.Hop, 0.2, 1, 380);
            }
            seat.Y = y;
            Canvas.SetTop(seat.Icon, y);
            if (seat.Bubble is { } b) Canvas.SetBottom(b, High - y - Face);
            y -= Step;
        }
        _seats.Sort((a, b) => b.Y.CompareTo(a.Y));
    }

    private void Drop(Seat s) { if (s.Bubble is { } b) _faces.Children.Remove(b); s.Bubble = null; }

    private static void Spring(ScaleTransform s, double from, double to, int ms)
    {
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            s.BeginAnimation(p, Paced(new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new BackEase { Amplitude = 0.7, EasingMode = EasingMode.EaseOut } }));
    }

    /// <summary>Not at every picture the screen shows, because the picture of a film has to be put together with each.</summary>
    private static T Paced<T>(T a) where T : Timeline { Timeline.SetDesiredFrameRate(a, Rate); return a; }

    /// <summary>An emoji flies out of somebody's icon.</summary>
    internal void Fly(string from, string what)
    {
        if (!IsOpen || _seats.Find(s => s.Who.Id == from) is not { } seat || _flying.Children.Count >= MostFlying) return;
        Spring(seat.Hop, 1.25, 1, 420);
        const double size = 76;
        var ms = 2000 + _random.Next(500);
        var (grow, move, turn) = (new ScaleTransform(0.2, 0.2), new TranslateTransform(), new RotateTransform());
        var one = Emoji.Draw(what, size);
        (one.RenderTransformOrigin, one.RenderTransform) = (new Point(0.5, 0.5), new TransformGroup { Children = { grow, turn, move } });
        Canvas.SetLeft(one, 8 + (Face - size) / 2);
        Canvas.SetTop(one, seat.Y + (Face - size) / 2);
        _flying.Children.Add(one);
        Spring(grow, 0.2, 1, 450);
        var (right, up, side) = (90 + _random.NextDouble() * 260, Math.Min(seat.Y - 10, 230 + _random.NextDouble() * 170), _random.Next(2) == 0 ? -1 : 1);
        var time = TimeSpan.FromMilliseconds(ms);
        move.BeginAnimation(TranslateTransform.XProperty, Paced(new DoubleAnimation(0, right, time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }));
        move.BeginAnimation(TranslateTransform.YProperty, Paced(new DoubleAnimation(0, -Math.Max(40, up), time) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }));
        turn.BeginAnimation(RotateTransform.AngleProperty, Paced(new DoubleAnimation(-14 * side, 14 * side, TimeSpan.FromMilliseconds(ms / 3.0)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }));
        var fade = Paced(new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(500)) { BeginTime = TimeSpan.FromMilliseconds(ms - 500) });
        fade.Completed += (_, _) => { turn.BeginAnimation(RotateTransform.AngleProperty, null); _flying.Children.Remove(one); };
        one.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>What somebody wrote, beside their icon until it could be read. True when it is on the screen.</summary>
    internal bool Say(string from, string name, string text)
    {
        if (!IsOpen || _seats.Find(s => s.Who.Id == from) is not { } seat) return false;
        Drop(seat);
        var words = Emoji.Words(text, 23, maxWidth: 420);
        (words.MaxHeight, words.TextTrimming) = (96, TextTrimming.CharacterEllipsis);
        var pop = new ScaleTransform(0.4, 0.4);
        var bubble = seat.Bubble = new Border
        {
            Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(22, 22, 22, 6), Padding = new Thickness(18, 8, 20, 11),
            Child = Ui.Stack(Ui.Label(name, 17, new SolidColorBrush(Faces.Tone(seat.Who.Colour)), true), words), RenderTransformOrigin = new Point(0, 1), RenderTransform = pop,
        };
        Canvas.SetLeft(bubble, 8 + Face + 12);
        Canvas.SetBottom(bubble, High - seat.Y - Face);
        _faces.Children.Add(bubble); // Over an older one of somebody below.
        Spring(pop, 0.4, 1, 320);
        Spring(seat.Hop, 1.2, 1, 420);
        var ms = 5000 + Math.Min(7000, text.Length * 50);
        seat.BubbleUntil = Environment.TickCount64 + ms;
        _until = Math.Max(_until, seat.BubbleUntil + 600);
        return true;
    }

    private void Look()
    {
        var now = Environment.TickCount64;
        foreach (var s in _seats)
            if (s.Bubble is { } b && now > s.BubbleUntil)
            {
                s.Bubble = null;
                var fade = Paced(new DoubleAnimation(0, TimeSpan.FromMilliseconds(300)));
                fade.Completed += (_, _) => _faces.Children.Remove(b);
                b.BeginAnimation(UIElement.OpacityProperty, fade);
            }
        if (now < _until) return;
        if (_leaving) { if (now > _until + 700) Close(); return; }
        _leaving = true;
        Ui.Animate(_all, UIElement.OpacityProperty, 0, 500);
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Left + 28 * s, view.Bottom - (High + Low) * s), Wide * s, High * s, s);
        _overlay.Raise();
    }

    public void Close()
    {
        if (!IsOpen) return;
        (IsOpen, _leaving, _until) = (false, false, 0);
        _tick.Stop();
        foreach (var s in _seats) Drop(s);
        _seats.Clear();
        _faces.Children.Clear();
        _flying.Children.Clear();
        _overlay.Hide();
    }

    internal string Describe() => $"faces open={IsOpen} {string.Join(", ", _seats.Select(s => s.Who.Name + (s.Bubble is null ? "" : " says")))} flying={_flying.Children.Count}";
}
