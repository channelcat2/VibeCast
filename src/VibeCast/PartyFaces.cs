using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Everybody in the party over what is on, with what they feel flying out of them and what they write. In front of a film they are characters who
/// watch it too, on a <see cref="PartyStage"/>. In a game that doesn't show them itself they are icons at the edge, which come when something
/// happens and leave again. The large window here is only up while something flies or is said.
/// </summary>
public sealed class PartyFaces
{
    // Films keep their subtitles, and games most of what they show, out of here.
    private const double Wide = 600, High = 850, Face = 68, Step = 84, Low = 150, Aside = 28;
    internal const int Most = 8;
    private const int MostFlying = 24, Rate = 40;
    internal const int StayMs = 6000;

    private sealed class Seat
    {
        public required Person Who;
        public required FrameworkElement Icon;
        public readonly ScaleTransform Hop = new(1, 1);
        public double X = 8, Y;
        /// <summary>The page behind shows this one itself, so only what they feel and write is drawn here.</summary>
        public bool Placed;
        /// <summary>Their character sits on the stage, so there is no icon either.</summary>
        public bool Staged;
        public bool Silent;
        public UIElement? Tag;
        public Border? Bubble;
        public long BubbleUntil;
    }

    private readonly MainWindow _window;
    private readonly bool _right;
    private readonly OverlayWindow _overlay;
    private readonly Canvas _faces = new() { Width = Wide, Height = High }, _flying = new() { Width = Wide, Height = High };
    private readonly Grid _all;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly List<Seat> _seats = [];
    private readonly Random _random = new();
    private long _until;
    private bool _leaving, _few;
    private readonly PartyStage? _stage;
    /// <summary>What the characters say, the last one lowest.</summary>
    private readonly StackPanel _said = new() { Width = Wide };

    public bool IsOpen { get; private set; }
    internal Window Window => _overlay;

    /// <param name="right">At the right edge, for those whom the page behind shows there.</param>
    internal PartyFaces(MainWindow window, bool right = false)
    {
        (_window, _right) = (window, right);
        _all = new Grid { Children = { _faces, _flying }, IsHitTestVisible = false };
        _overlay = new OverlayWindow(window, _all);
        _tick.Tick += (_, _) => Look();
        if (!right) _stage = new();
        Canvas.SetLeft(_said, 0);
    }

    /// <summary>They don't leave while something is on, nor from the home page.</summary>
    private bool Stays => !_few && _window.Settings.PartyStays && (!_window.Shows || _window.HomeShows) && !_window.InGame;
    private bool Wanted => _window.Settings.PartyFaces && _window.WindowState != WindowState.Minimized && !_window.Saver.On && PresentationSource.FromVisual(_window) is not null; // Something may still come while VibeCast closes.

    /// <summary>Shows who is there, for a moment.</summary>
    /// <param name="bye">Also when only one is left, for whoever just went still waves.</param>
    /// <param name="places">Where the page behind shows some of them itself: the middle of the face, on a page of 1920 by 1080.</param>
    internal void Come(IReadOnlyList<Person> people, IReadOnlyDictionary<string, Point>? places, int ms = StayMs, bool bye = false)
    {
        var here = people.Where(p => places?.TryGetValue(p.Id, out var at) == true ? at.X > Middle.Width / 2 == _right : !_right).ToList();
        if (!Wanted || people.Count < (bye ? 1 : 2) || here.Count == 0) { Close(); return; }
        Seats(here, places);
        _few = people.Count < 2;
        _until = Math.Max(_until, Environment.TickCount64 + ms);
        if (_leaving || !IsOpen) { _leaving = false; Ui.Animate(_all, UIElement.OpacityProperty, 1, 150); }
        if (IsOpen) { if (_seats.Any(s => s.Staged) && _stage is { IsOpen: false }) Reposition(); else Cover(); return; }
        IsOpen = true;
        Reposition();
        _tick.Start();
    }

    private void Seats(IReadOnlyList<Person> people, IReadOnlyDictionary<string, Point>? places)
    {
        // Somebody who only just did something is always among them.
        var there = people.Take(Most).ToList();
        var stage = _stage is not null && !PartyStage.Broken && !_window.InGame;
        bool Staged(Person p) => stage && places?.ContainsKey(p.Id) != true;
        bool Silent(Person p) => _window.Together.Muted(p.Id);
        if (_stage is not null) { _stage.Silent = _window.Together.Muted; _stage.Names = _window.Settings.PartyNames; _stage.Seat([.. there.Where(Staged)], _window.Together.ActOf); }
        if (there.Count == _seats.Count && there.Zip(_seats).All(p => p.First.Id == p.Second.Who.Id && Same(p.First, p.Second.Who) && p.Second.Silent == Silent(p.First) && p.Second.Staged == Staged(p.First) && p.Second.Placed == (places?.ContainsKey(p.First.Id) == true)) && _places == places) return;
        _places = places;
        foreach (var s in _seats.Where(s => there.All(p => p.Id != s.Who.Id)).ToList()) { Drop(s); _seats.Remove(s); Shrink(s); }
        var y = High - Low - Face - 12;
        foreach (var p in there)
        {
            var seat = _seats.Find(s => s.Who.Id == p.Id);
            Point? place = places is not null && places.TryGetValue(p.Id, out var spot) ? spot : null;
            if (seat is null || !Same(seat.Who, p) || seat.Silent != Silent(p) || seat.Placed != place is not null || seat.Staged != Staged(p))
            {
                if (seat is not null) { Drop(seat); _faces.Children.Remove(seat.Icon); _seats.Remove(seat); }
                var icon = new LookBorder { CornerRadius = new CornerRadius(Face), Padding = new Thickness(3), Background = Ui.Background, Child = Staged(p) ? null : Faces.Of(p, Face - 6), RenderTransformOrigin = new Point(0.5, 0.5) };
                _seats.Add(seat = new() { Who = p, Icon = icon, Placed = place is not null, Staged = Staged(p), Silent = Silent(p) });
                if (seat.Placed || seat.Staged) icon.Visibility = Visibility.Hidden;
                if (!seat.Placed && !seat.Staged)
                {
                    var tag = PartyTag.Sign(p.Name, p.Colour, Silent(p));
                    icon.Child = new Grid { Children = { Faces.Of(p, Face - 6), tag } };
                    (seat.Tag, tag.Visibility) = (tag, _window.Settings.PartyNames ? Visibility.Visible : Visibility.Collapsed);
                }
                icon.RenderTransform = seat.Hop;
                _faces.Children.Add(icon);
                Spring(seat.Hop, 0.2, 1, 380);
            }
            if (place is { } at) (seat.X, seat.Y) = (Math.Clamp(at.X - Face / 2 - Origin.X, 0, Wide - Face), Math.Clamp(at.Y - Face / 2 - Origin.Y, 0, High - Face));
            else if (seat.Staged && _stage!.HeadOf(p.Id) is { } head) (seat.X, seat.Y) = (head.X - Origin.X - Face / 2, High - head.Y - Face / 2);
            else (seat.X, seat.Y, y) = (8, y, y - Step);
            Canvas.SetLeft(seat.Icon, seat.X);
            Canvas.SetTop(seat.Icon, seat.Y);
            if (seat.Bubble is { } b) if (seat.Staged) b.Margin = Beside(seat); else Canvas.SetBottom(b, Under(seat));
        }
        if (stage) Canvas.SetBottom(_said, _stage!.Top + 4);
        _seats.Sort((a, b) => b.Y.CompareTo(a.Y));
    }

    private static bool Same(Person a, Person b) => (a.Name, a.Face, a.Colour, a.Avatar) == (b.Name, b.Face, b.Colour, b.Avatar);
    /// <summary>Above the face on a page that shows it, where others can be beside it.</summary>
    private static double Under(Seat s) => High - s.Y - (s.Placed ? -14 : Face);
    private static Thickness Beside(Seat s) => new(Math.Max(0, s.X - 6), 6, 0, 0);

    private IReadOnlyDictionary<string, Point>? _places;
    /// <summary>Where its window begins, on a page of 1920 by 1080.</summary>
    private Point Origin => new(_right ? Middle.Width - Aside - Wide : Aside, 1080 - High);

    /// <summary>The icon of whoever left gets small and is gone.</summary>
    private void Shrink(Seat s)
    {
        if (s.Icon.Visibility != Visibility.Visible) { _faces.Children.Remove(s.Icon); return; }
        var away = Paced(new DoubleAnimation(0, TimeSpan.FromMilliseconds(320)) { EasingFunction = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseIn } });
        away.Completed += (_, _) => _faces.Children.Remove(s.Icon);
        s.Hop.BeginAnimation(ScaleTransform.ScaleXProperty, away);
        s.Hop.BeginAnimation(ScaleTransform.ScaleYProperty, away);
    }

    /// <summary>The middle of somebody's face on a page of 1920 by 1080, while they are shown here.</summary>
    internal Point? HeadOf(string who) => IsOpen && _seats.Find(s => s.Who.Id == who) is { } s ? new(Origin.X + s.X + Face / 2, Origin.Y + s.Y + Face / 2) : null;
    /// <summary>Where the mouse finds them. Those that a page behind shows itself are for whoever knows that page.</summary>
    internal IEnumerable<(string, Rect)> Spots => !IsOpen || _leaving ? [] : (_stage?.Places() ?? []).Concat(_seats.Where(s => !s.Staged && !s.Placed).Select(s => (s.Who.Id, new Rect(Origin.X + s.X, Origin.Y + s.Y, Face, Face))));
    /// <summary>The mouse has come to somebody.</summary>
    internal void Notice(string who)
    {
        if (!IsOpen) return;
        _stage?.Tell(who, a => a.Notice());
        if (_seats.Find(s => s.Who.Id == who) is { Staged: false, Placed: false } s) Spring(s.Hop, 1.18, 1, 380);
    }

    private void Drop(Seat s) { if (s.Bubble is { } b) (b.Parent as Panel)?.Children.Remove(b); s.Bubble = null; }

    /// <summary>Somebody has only just joined.</summary>
    internal void Greet(string who) { if (IsOpen) _stage?.Greet(who); }

    /// <summary>How it goes for somebody has changed.</summary>
    internal void Wear(string who, string? look) => _stage?.Tell(who, a => a.Wear(look));
    internal void Acts() { if (IsOpen) _stage?.Tell(_window.Together.ActOf); }

    private static void Spring(ScaleTransform s, double from, double to, int ms)
    {
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            s.BeginAnimation(p, Paced(new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new BackEase { Amplitude = 0.7, EasingMode = EasingMode.EaseOut } }));
    }

    /// <summary>Not at every picture the screen shows, because the picture of a film has to be put together with each.</summary>
    private static T Paced<T>(T a) where T : Timeline { Timeline.SetDesiredFrameRate(a, Rate); return a; }

    /// <summary>Somebody's character acts an emoji out in front of the film. False when no character of theirs is there, so it only flies.</summary>
    internal bool Plays(string who, string emoji)
    {
        if (!IsOpen || _seats.Find(s => s.Who.Id == who) is not { Staged: true } seat || _stage?.Plays(who, emoji) != true) return false;
        _until = Math.Max(_until, Environment.TickCount64 + (long)(EmojiAct.All[emoji].Seconds * 1000) + 1500);
        return true;
    }

    /// <summary>Somebody does something to somebody else. False when their characters can't go to each other here.</summary>
    internal bool Does(string from, string to, PokeKind kind, int side)
    {
        if (!IsOpen) return false;
        _until = Math.Max(_until, Environment.TickCount64 + (long)(kind.Seconds * 1000) + 2500);
        if (_seats.Find(s => s.Who.Id == from) is { Staged: false, Placed: false } icon) Spring(icon.Hop, 1.3, 1, 420);
        return _stage?.Does(from, to, kind, side) == true;
    }

    internal void Gets(string to, PokeKind kind, int side)
    {
        if (!IsOpen) return;
        if (_seats.Find(s => s.Who.Id == to) is { Staged: false, Placed: false } icon) Spring(icon.Hop, 0.6, 1, 520);
        _stage?.Tell(to, a => a.Gets(kind, side));
    }

    /// <summary>What somebody said goes.</summary>
    internal void Hush(string who) { if (_seats.Find(s => s.Who.Id == who) is { } seat) Drop(seat); }

    /// <summary>An emoji flies out of somebody's icon.</summary>
    internal void Fly(string from, string what)
    {
        if (!IsOpen || _seats.Find(s => s.Who.Id == from) is not { } seat || what != Reaction.Gun && _flying.Children.Count >= MostFlying) return;
        _stage?.Tell(from, a => a.Feel(what));
        Spring(seat.Hop, 1.25, 1, 420);
        if (what == Reaction.Gun) return; // What comes out of that is on a stage of its own.
        const double size = 52;
        var (over, up) = (30 + _random.NextDouble() * 110, Math.Min(seat.Y - 10, 120 + _random.NextDouble() * 90));
        Launch(_flying, what, size, new(seat.X + Face / 2, seat.Y + Face / 2), new(_right ? -over : over, -Math.Max(40, up)), _random, Rate);
        Cover();
        if (_window.Together.Quick.IsOpen) _overlay.Raise(); // It flies in front of what it was chosen from.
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
        var words = Emoji.Words(text, 25, maxWidth: 420); // To be read from across the room.
        (words.MaxHeight, words.TextTrimming) = (108, TextTrimming.CharacterEllipsis);
        var pop = new ScaleTransform(0.4, 0.4);
        var bubble = seat.Bubble = new LookBorder
        {
            Background = Theming.Ground, BorderBrush = Theming.Frame, BorderThickness = new Thickness(2), CornerRadius = _right ? new CornerRadius(22, 22, 6, 22) : new CornerRadius(22, 22, 22, 6), Padding = new Thickness(18, 8, 20, 11),
            Child = Ui.Stack(Ui.Label(name, 18, new SolidColorBrush(Faces.Tone(seat.Who.Colour)), true), words), RenderTransformOrigin = new Point(_right ? 1 : 0, 1), RenderTransform = pop,
        };
        if (seat.Staged)
        {
            (bubble.HorizontalAlignment, bubble.Margin) = (HorizontalAlignment.Left, Beside(seat));
            _said.Children.Add(bubble);
            if (_said.Parent is null) _faces.Children.Add(_said);
        }
        else
        {
            if (seat.Placed && _right) Canvas.SetRight(bubble, Wide - seat.X - Face);
            else if (seat.Placed) Canvas.SetLeft(bubble, seat.X);
            else if (_right) Canvas.SetRight(bubble, Wide - seat.X + 12);
            else Canvas.SetLeft(bubble, seat.X + Face + 12);
            Canvas.SetBottom(bubble, Under(seat));
            _faces.Children.Add(bubble); // Over an older one of somebody below.
        }
        Spring(pop, 0.4, 1, 320);
        Spring(seat.Hop, 1.2, 1, 420);
        var ms = 5000 + Math.Min(7000, text.Length * 50);
        seat.BubbleUntil = Environment.TickCount64 + ms;
        _until = Math.Max(_until, seat.BubbleUntil + 600);
        _stage?.Tell(from, a => a.Talk(700 + Math.Min(4500, text.Length * 55)));
        Cover();
        return true;
    }

    /// <summary>The buttons of a film lie where they sit, and those of the apps too, which come with any button.</summary>
    private bool Covered => _window.Playback.Active ? _window.Playback.Controls
        : _window.Web.Active && PartySeats.Covered(Environment.TickCount64, _input, _since, _on.Runs, InHand.With == Hand.Mouse);
    /// <summary>When this app came on, or this film in it began to run. While a film loads it has no buttons yet.</summary>
    private long _since;
    private (string? App, string? Film, bool Runs) _on;
    /// <summary>When somebody last moved the mouse or pressed something for the app itself. What is for the party's own menus in front of it brings up no buttons there.</summary>
    private long _input;
    /// <summary>When the party's panel was last open, or somebody last aimed.</summary>
    private long _menu;

    /// <summary>Those that draw their own buttons over a film say where they are. Others only are asked whether there may be some.</summary>
    private void Behind(PartyStage stage)
    {
        var (film, front) = (_window.Playback.Active, _window.Web.Front);
        stage.Front = film ? _window.Playback.InFront : front is { On: true } f ? PartySeats.Read(f.Shapes, _window.ViewSize.Width, _window.ViewSize.Height, _window.Frame.Left, _window.UiScale) : stage.Front; // They go with those buttons where they were.
        stage.Behind = film ? _window.Playback.Controls : _window.Web.Active && front?.On == true;
        stage.Faint = !film && !(_on.Runs && front?.All == true) && Covered;
        var fast = stage.Behind && film; // The buttons of a film move while they come and when one is chosen.
        if (_tick.Interval.TotalMilliseconds is var ms && ms != (fast ? 40 : 150)) _tick.Interval = TimeSpan.FromMilliseconds(fast ? 40 : 150);
    }

    /// <summary>The buttons came, went or moved.</summary>
    internal void Fronts()
    {
        if (_stage is not { IsOpen: true } stage || _leaving) return;
        var was = stage.Behind;
        Behind(stage);
        if (stage.Behind == was) return;
        Canvas.SetBottom(_said, stage.Top + 4);
        if (stage.Behind) Reposition(); // In front of their shade.
    }

    private void Look()
    {
        if (_window.Saver.On) { Close(); return; } // Together.FacesStay brings them back.
        var (app, seen) = (_window.Web.App?.Id, _window.Together.Seen);
        var on = (app, seen.Key, seen.App is not null && (_on.Runs && _on.App == app && _on.Film == seen.Key || !seen.Player.Busy && Math.Max(seen.Length, seen.Player.At) > 0));
        if (on != _on) (_on, _since) = (on, Environment.TickCount64);
        var (all, quick) = (_window.Together, _window.Together.Quick);
        if (_window.Escape.Quick || all.Aim.IsOn) _menu = Environment.TickCount64;
        var input = Math.Max(all.Tab.Moved, _window.LastInput);
        if (input - Math.Max(_menu, Math.Max(quick.Used, all.Talk.Used)) > 50) _input = input;
        else if (quick is { IsOpen: true, Beside: false }) _input = 0; // It stands at one's own character, so that has to be there.
        if (_stage is { IsOpen: true } stage && !_leaving)
        {
            // They always stay at the bottom, with the buttons in front of them.
            var was = stage.Top;
            stage.Names = _window.Settings.PartyNames;
            Behind(stage);
            if (stage.Top != was) Canvas.SetBottom(_said, stage.Top + 4);
        }
        if (_shows != _window.Shows) { _shows = _window.Shows; Acts(); } // They watch a film, and on a page they look at whoever is there.
        Stand();
        // They move up when somebody has gone.
        foreach (var s in _seats.Where(s => s.Staged)) if (_stage?.HeadOf(s.Who.Id) is { } head) (s.X, s.Y) = (head.X - Origin.X - Face / 2, High - head.Y - Face / 2);
        var now = Environment.TickCount64;
        foreach (var s in _seats)
        {
            if (s.Tag is { } tag) tag.Visibility = _window.Settings.PartyNames ? Visibility.Visible : Visibility.Collapsed;
            if (s.Bubble is { } b && now > s.BubbleUntil)
            {
                s.Bubble = null;
                var fade = Paced(new DoubleAnimation(0, TimeSpan.FromMilliseconds(300)));
                fade.Completed += (_, _) => (b.Parent as Panel)?.Children.Remove(b);
                b.BeginAnimation(UIElement.OpacityProperty, fade);
            }
        }
        Cover();
        if (all.Aim.IsOn) _until = Math.Max(_until, now + 1200);
        if (now < _until || Stays) return;
        if (_leaving) { if (now > _until + 700) Close(); return; }
        _leaving = true;
        _stage?.Leave();
        Ui.Animate(_all, UIElement.OpacityProperty, 0, 500);
    }

    private bool _shows;
    /// <summary>The home page leaves room for them, so that they never stand in front of what is chosen there.</summary>
    private void Stand() { if (!_right) _window.HomeFloor = IsOpen && !_leaving && Stays && _seats.Any(s => s.Staged) ? _stage!.Top : 0; }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        if (_seats.Any(x => x.Staged))
        {
            var dots = VisualTreeHelper.GetDpi(_window).DpiScaleX;
            var at = _window.PointAt(view.Left, view.Bottom - PartyStage.High * s);
            _stage!.ShowAt(new System.Windows.Interop.WindowInteropHelper(_window).Handle, (int)Math.Round(at.X * dots), (int)Math.Round(at.Y * dots), s * dots, Displays.CurrentHz(_window.Display.Device), _window.Playback.ControlsWindow);
        }
        Cover(true);
    }

    /// <summary>The large window is there only while it shows something, for a film is drawn together with it.</summary>
    private void Cover(bool moved = false)
    {
        if (!IsOpen) return;
        _said.Opacity = _window.Together.Quick.IsOpen ? 0 : 1; // What was written last is in there.
        if (_seats.All(s => s.Staged) && _flying.Children.Count == 0 && _said.Children.Count == 0) { if (_overlay.IsVisible) _overlay.Hide(); return; }
        if (_overlay.IsVisible && !moved) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Left + Origin.X * s, view.Bottom - High * s), Wide * s, High * s, s);
        _overlay.Raise();
    }

    public void Close()
    {
        if (!IsOpen) return;
        (IsOpen, _leaving, _until) = (false, false, 0);
        Stand();
        _tick.Stop();
        foreach (var s in _seats) Drop(s);
        _seats.Clear();
        _places = null;
        _faces.Children.Clear();
        _flying.Children.Clear();
        _said.Children.Clear();
        _overlay.Hide();
        _stage?.Close();
        if (_stage is not null) (_stage.Behind, _stage.Faint, _stage.Front) = (false, false, []);
        _on = default;
    }

    internal string Describe() => $"faces{(_right ? " right" : "")} open={IsOpen} {string.Join(", ", _seats.Select(s => s.Who.Name + (s.Bubble is null ? "" : " says")))} flying={_flying.Children.Count} cover={_overlay.IsVisible}{(_stage is { IsOpen: true } g ? $" stage {g.Pictures} pictures, {(_stage.Faint ? "faint" : _stage.Behind ? $"behind {_stage.Front.Count}" : "seated")}, {g.Ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / Math.Max(1, g.Pictures):0.00} ms each" : "")}{(PartyStage.Broken ? " stage broken" : "")}";
    internal PartyStage? Stage => _stage;
}
