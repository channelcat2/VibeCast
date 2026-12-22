using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Everybody in the party at an edge of the screen, with what they feel flying out of their icon and what they write beside it. They come when
/// something happens and leave again, so that most of the time a film has the screen for itself and nothing has to be drawn over it.
/// </summary>
public sealed class PartyFaces
{
    // Films keep their subtitles, and games most of what they show, out of here.
    private const double Wide = 600, High = 700, Face = 68, Step = 84, Low = 150, Aside = 28;
    internal const int Most = 8;
    private const int MostFlying = 24, StayMs = 6000, Rate = 40;

    private sealed class Seat
    {
        public required Person Who;
        public required FrameworkElement Icon;
        public readonly ScaleTransform Hop = new(1, 1);
        public double X = 8, Y;
        /// <summary>The page behind shows this one itself, so only what they feel and write is drawn here.</summary>
        public bool Placed;
        public Border? Bubble;
        public long BubbleUntil;
    }

    private readonly MainWindow _window;
    private readonly bool _right;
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

    /// <param name="right">At the right edge, for those whom the page behind shows there.</param>
    internal PartyFaces(MainWindow window, bool right = false)
    {
        (_window, _right) = (window, right);
        _all = new Grid { Children = { _faces, _flying }, IsHitTestVisible = false };
        _overlay = new OverlayWindow(window, _all);
        _tick.Tick += (_, _) => Look();
    }

    /// <summary>They don't leave while something is on.</summary>
    private bool Stays => _window.Settings.PartyFacesStay && !_window.Shows;
    private bool Wanted => _window.Settings.PartyFaces && _window.WindowState != WindowState.Minimized;

    /// <summary>Shows who is there, for a moment.</summary>
    /// <param name="places">Where the page behind shows some of them itself: the middle of the face, on a page of 1920 by 1080.</param>
    internal void Come(IReadOnlyList<Person> people, IReadOnlyDictionary<string, Point>? places, int ms = StayMs)
    {
        var here = people.Where(p => places?.TryGetValue(p.Id, out var at) == true ? at.X > Middle.Width / 2 == _right : !_right).ToList();
        if (!Wanted || people.Count < 2 || here.Count == 0) { Close(); return; }
        Seats(here, places);
        _until = Math.Max(_until, Environment.TickCount64 + ms);
        if (_leaving || !IsOpen) { _leaving = false; Ui.Animate(_all, UIElement.OpacityProperty, 1, 150); }
        if (IsOpen) return;
        IsOpen = true;
        Reposition();
        _tick.Start();
    }

    private void Seats(IReadOnlyList<Person> people, IReadOnlyDictionary<string, Point>? places)
    {
        // Somebody who only just did something is always among them.
        var there = people.Take(Most).ToList();
        if (there.Count == _seats.Count && there.Zip(_seats).All(p => p.First.Id == p.Second.Who.Id && (p.First.Name, p.First.Face, p.First.Colour) == (p.Second.Who.Name, p.Second.Who.Face, p.Second.Who.Colour) && p.Second.Placed == (places?.ContainsKey(p.First.Id) == true)) && _places == places) return;
        _places = places;
        foreach (var s in _seats.Where(s => there.All(p => p.Id != s.Who.Id)).ToList()) { Drop(s); _faces.Children.Remove(s.Icon); _seats.Remove(s); }
        var y = High - Face - 12;
        foreach (var p in there)
        {
            var seat = _seats.Find(s => s.Who.Id == p.Id);
            Point? place = places is not null && places.TryGetValue(p.Id, out var spot) ? spot : null;
            if (seat is null || (seat.Who.Name, seat.Who.Face, seat.Who.Colour) != (p.Name, p.Face, p.Colour) || seat.Placed != place is not null)
            {
                if (seat is not null) { Drop(seat); _faces.Children.Remove(seat.Icon); _seats.Remove(seat); }
                var icon = new Border { CornerRadius = new CornerRadius(Face), Padding = new Thickness(3), Background = Ui.Background, Child = Faces.Draw(p.Face, p.Colour, Face - 6, p.Name), RenderTransformOrigin = new Point(0.5, 0.5) };
                _seats.Add(seat = new() { Who = p, Icon = icon, Placed = place is not null });
                if (seat.Placed) icon.Visibility = Visibility.Hidden;
                icon.RenderTransform = seat.Hop;
                _faces.Children.Add(icon);
                Spring(seat.Hop, 0.2, 1, 380);
            }
            if (place is { } at) (seat.X, seat.Y) = (Math.Clamp(at.X - Face / 2 - Origin.X, 0, Wide - Face), Math.Clamp(at.Y - Face / 2 - Origin.Y, 0, High - Face));
            else (seat.X, seat.Y, y) = (8, y, y - Step);
            Canvas.SetLeft(seat.Icon, seat.X);
            Canvas.SetTop(seat.Icon, seat.Y);
            if (seat.Bubble is { } b) Canvas.SetBottom(b, High - seat.Y - Face);
        }
        _seats.Sort((a, b) => b.Y.CompareTo(a.Y));
    }

    private IReadOnlyDictionary<string, Point>? _places;
    /// <summary>Where its window begins, on a page of 1920 by 1080.</summary>
    private Point Origin => new(_right ? Middle.Width - Aside - Wide : Aside, 1080 - High - Low);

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
        var (over, up) = (90 + _random.NextDouble() * 260, Math.Min(seat.Y - 10, 230 + _random.NextDouble() * 170));
        Launch(_flying, what, size, new(seat.X + Face / 2, seat.Y + Face / 2), new(_right ? -over : over, -Math.Max(40, up)), _random, Rate);
    }

    /// <summary>Sends an emoji on its way over a canvas, on which it ends by itself.</summary>
    internal static void Launch(Canvas into, string what, double size, Point from, Vector by, Random random, int rate)
    {
        T Paced<T>(T a) where T : Timeline { Timeline.SetDesiredFrameRate(a, rate); return a; }
        var ms = 2000 + random.Next(500);
        var (grow, move, turn) = (new ScaleTransform(0.2, 0.2), new TranslateTransform(), new RotateTransform());
        var one = Emoji.Draw(what, size);
        (one.RenderTransformOrigin, one.RenderTransform) = (new Point(0.5, 0.5), new TransformGroup { Children = { grow, turn, move } });
        Canvas.SetLeft(one, from.X - size / 2);
        Canvas.SetTop(one, from.Y - size / 2);
        into.Children.Add(one);
        Spring(grow, 0.2, 1, 450);
        var side = random.Next(2) == 0 ? -1 : 1;
        var time = TimeSpan.FromMilliseconds(ms);
        move.BeginAnimation(TranslateTransform.XProperty, Paced(new DoubleAnimation(0, by.X, time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }));
        move.BeginAnimation(TranslateTransform.YProperty, Paced(new DoubleAnimation(0, by.Y, time) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }));
        turn.BeginAnimation(RotateTransform.AngleProperty, Paced(new DoubleAnimation(-14 * side, 14 * side, TimeSpan.FromMilliseconds(ms / 3.0)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }));
        var fade = Paced(new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(500)) { BeginTime = TimeSpan.FromMilliseconds(ms - 500) });
        fade.Completed += (_, _) => { turn.BeginAnimation(RotateTransform.AngleProperty, null); into.Children.Remove(one); };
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
            Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = _right ? new CornerRadius(22, 22, 6, 22) : new CornerRadius(22, 22, 22, 6), Padding = new Thickness(18, 8, 20, 11),
            Child = Ui.Stack(Ui.Label(name, 17, new SolidColorBrush(Faces.Tone(seat.Who.Colour)), true), words), RenderTransformOrigin = new Point(_right ? 1 : 0, 1), RenderTransform = pop,
        };
        if (_right) Canvas.SetRight(bubble, Wide - seat.X + 12);
        else Canvas.SetLeft(bubble, seat.X + Face + 12);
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
        if (now < _until || Stays) return;
        if (_leaving) { if (now > _until + 700) Close(); return; }
        _leaving = true;
        Ui.Animate(_all, UIElement.OpacityProperty, 0, 500);
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Left + Origin.X * s, view.Bottom - (High + Low) * s), Wide * s, High * s, s);
        _overlay.Raise();
    }

    public void Close()
    {
        if (!IsOpen) return;
        (IsOpen, _leaving, _until) = (false, false, 0);
        _tick.Stop();
        foreach (var s in _seats) Drop(s);
        _seats.Clear();
        _places = null;
        _faces.Children.Clear();
        _flying.Children.Clear();
        _overlay.Hide();
    }

    internal string Describe() => $"faces{(_right ? " right" : "")} open={IsOpen} {string.Join(", ", _seats.Select(s => s.Who.Name + (s.Bubble is null ? "" : " says")))} flying={_flying.Children.Count}";
}
