using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Popups over what plays, at the moments they belong to: facts, rules of a game, what is different elsewhere. A plugin brings them, see
/// <see cref="IPopups"/>. They go with the film: they rest while it isn't in front, and go on when it is again. In a party the others see each one too.
/// </summary>
internal sealed partial class Popups(MainWindow window)
{
    private const int LookMs = 250, AskMs = 1500;

    private sealed class Track(Popups all, string name, string id) : IPopups
    {
        public PopupTrack Items { get; } = new();
        public string Id { get; } = id;
        public string Name { get; } = name;
        public bool Open => all._track == this;
        public bool Paused { get; set { field = value; if (value && Open) all.View.Close(); } }
        /// <summary>Where the film is. Null while it isn't in front.</summary>
        public TimeSpan? At { get; set; }
        public int Left => Items.Left;
        public IReadOnlyList<(Popup Popup, bool Shown)> All => Items.All;
        public Popup? Last { get; set; }
        public int Remove(Func<Popup, bool> which) => Items.Remove(which);
        public void Add(IEnumerable<Popup> popups) => Items.Add(popups);
        public void Show(Popup popup)
        {
            if (!Open || Paused || popup.Fitting() is not { } p) return;
            if (p.Tally.Length > 0) Items.Showed(p); // It counts also while something lies over the film.
            if (!all.Free(true)) return;
            if (!p.Silent) Last = p;
            all.Put(this, p);
        }
        public void End() { if (Open) all.Stop(); }

        public IReadOnlyList<PopupTally> Tallies { get; private set; } = [];
        public void Counts(IReadOnlyList<PopupTally> tallies)
        {
            var gone = Tallies;
            Tallies = [.. tallies.Select(t => t.Fitting()).OfType<PopupTally>().DistinctBy(t => t.Name.ToLowerInvariant()).Take(TallyView.Most)];
            foreach (var t in gone.Where(t => Of(t.Name) is null)) all.Tell(this, t, null);
            if (Open) all.ShowCounts(this);
        }
        public PopupTally? Of(string name) => Tallies.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        public int Total(string tally) => (Of(tally)?.Start ?? 0) + Items.Total(tally);
        public void Count(string tally, int by) { Items.MoveOn(tally, by); if (Open) all.ShowCounts(this); }
        public bool Quiet { get; set; }
        public string State { get; set; } = "";
        public Action<string>? Change { get; set; }
        public Func<IEnumerable<MenuItem>>? Menu { get; set; }
        /// <summary>What the others in the party know of each tally.</summary>
        public Dictionary<string, int> Told { get; } = new(StringComparer.OrdinalIgnoreCase);
        public long ToldAt { get; set; }
    }

    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(LookMs) };
    private Track? _track;
    private bool _asks, _ticks;
    private double _length; // Of what is on in an app.
    private (string Id, long At, bool Runs, long When)? _web; // What the page said last, and when.

    internal PopupView View => field ??= new(window);
    private bool _made; // The view has a window, which is only made when it is needed.

    /// <summary>For the film that is on. Null when nothing plays.</summary>
    public async Task<IPopups?> Begin(string name)
    {
        if (await FilmId() is not { } id) return null;
        Stop();
        _track = new(this, name, id);
        if (!_ticks) { _clock.Tick += (_, _) => Look(); _ticks = true; }
        _clock.Start();
        // The first popup must not hold up the film, so its window is made and drawn now, far off the screen.
        if (!_made) { _made = true; View.Warm(); }
        Toys.ReadyForPopups();
        return _track;
    }

    private void Stop()
    {
        if (_track is { } track) foreach (var t in track.Tallies) Tell(track, t, null);
        _clock.Stop();
        (_track, _web) = (null, null);
        _others.Clear();
        if (_made) View.Close();
        if (_counts) Tally.Close();
    }

    private async Task<string?> FilmId() => window.Playback is { Active: true, Item: { } film } ? OfPlex(film) : window.Web.App is not null && await window.Web.FilmHere() is { } on ? OfWeb(on) : null;
    private static string OfPlex(PlexItem film) => $"plex:{film.RatingKey}";
    private static string OfWeb(WebHost.Film film) => $"{film.App}:{(film.Key is { Length: > 0 } key ? key : $"{film.Title}/{film.Detail}")}";

    private void Look()
    {
        if (_track is not { } track) { if (!window.Playback.Active && window.Web.App is null) Stop(); else ShowCounts(null); return; }
        TimeSpan? at = null;
        if (!window.Escape.IsOpen) _picked = null;
        if (window.Playback is { Active: true, Item: { } film } play) { if (play.Started && OfPlex(film) == track.Id) at = TimeSpan.FromMilliseconds(play.Time.At); }
        else if (window.Web.App is not null)
        {
            var now = Environment.TickCount64;
            if (!_asks && (_web is not { } last || now - last.When >= AskMs)) Ask(track);
            // Between two looks at the page it is counted on.
            if (_web is { } w && w.Id == track.Id && now - w.When < 3 * AskMs) at = TimeSpan.FromMilliseconds(w.At + (w.Runs ? now - w.When : 0));
        }
        track.At = at;
        ShowCounts(track);
        if (at is not { } here || track.Paused) { if (_made && View.IsOpen && at is null && View.Own) View.Close(); return; }
        if (track.Items.Leaps(here) && _made && View.Own) View.Close(); // It was about something else.
        var due = track.Items.Due(here, Free(false));
        if (track.Items.Passing.Count > 0 && Free(true)) foreach (var p in track.Items.Passing) Put(track, p);
        if (due is not null) { track.Last = due; Put(track, due); }
        // The others hear of a count now and then, however fast it goes.
        if (Environment.TickCount64 - track.ToldAt > PartyPopup.EveryMs + 500 && track.Tallies.FirstOrDefault(t => track.Told.GetValueOrDefault(t.Name, int.MinValue) != track.Total(t.Name)) is { } news) Tell(track, news, track.Total(news.Name));
    }

    private async void Ask(Track track)
    {
        _asks = true;
        try { var film = await window.Web.FilmHere(); if (_track == track && film is not null) _length = film.Length; if (_track == track) _web = film is null || film.Ended ? ("", 0, false, Environment.TickCount64) : (OfWeb(film), film.Player.At, film.Player is { Paused: false, Busy: false }, Environment.TickCount64); }
        finally { _asks = false; }
    }

    /// <summary>Nothing lies over the film, and no other one is up.</summary>
    /// <param name="next">It takes the place of the one that is up.</param>
    private bool Free(bool next) => window.WindowState != WindowState.Minimized && !window.Home.Covering && window.Over is not { IsOpen: true } && window.Trying is not { IsOpen: true } && !window.Escape.IsOpen && !window.Saver.On && (next || !_made || !View.IsOpen);

    private void Put(Track track, Popup popup)
    {
        if (popup.Tally.Length > 0)
        {
            if (track.Of(popup.Tally) is not { } tally) { popup = popup with { Tally = "" }; if (popup.Kind == PopupKind.Count) return; }
            else
            {
                var total = track.Total(tally.Name);
                popup = popup with { Tally = tally.Name, Total = total, Counted = tally.Emoji };
                if (tally.Reached(total - popup.By, total)) popup = popup with { Effect = popup.Effect.Length > 0 ? popup.Effect : "confetti", Sound = popup.Sound.Length > 0 ? popup.Sound : "fanfare" };
                ShowCounts(track);
            }
        }
        if (track.Quiet) popup = popup with { Sound = "" };
        Happens(popup, null);
        if (popup.Kind == PopupKind.Count && popup.Effect.Length + popup.Sound.Length == 0) return; // The number alone goes to the others with the next ones.
        if (popup is { Tally.Length: > 0, Total: { } told }) track.Told[popup.Tally] = told;
        track.ToldAt = Environment.TickCount64;
        window.Together.ShowsAll(popup);
    }

    /// <summary>What is seen and heard of it here.</summary>
    private void Happens(Popup popup, Person? from)
    {
        var at = PlaceOf(popup);
        if (popup.Effect.Length > 0) window.Together.Happen(popup.Effect, popup.Emoji.Length > 0 ? popup.Emoji : popup.Counted.Length > 0 ? popup.Counted : "⭐", at ?? (popup.Silent ? new(0.5, 0.42) : View.BadgeAt), popup.Effect is "circle" or "arrow" ? 4 : popup.Silent ? 5 : Math.Min(8, popup.Stays.TotalSeconds));
        if (popup.Sound.Length > 0) Toys.Popup(popup.Sound, at?.X ?? 0.5, from is null);
        if (popup.Silent) return;
        _made = true;
        View.Show(popup, from, at, popup.Effect == "arrow" ? new(250, 180) : popup.Effect is "circle" or "spotlight" ? new(200, 0) : popup.Kind == PopupKind.Moment ? default : new(120, 0));
    }

    // ---- Places ----

    /// <summary>A place of a picture of that shape, which lies as large as it can in the middle of a window. From 0 to 1, as everything here.</summary>
    internal static Point Within(double x, double y, double shape, Size view)
    {
        if (view.Width <= 0 || view.Height <= 0 || shape <= 0) return new(x, y);
        var (w, h) = (Math.Min(1, view.Height * shape / view.Width), Math.Min(1, view.Width / shape / view.Height));
        return new((1 - w) / 2 + x * w, (1 - h) / 2 + y * h);
    }

    private Point? PlaceOf(Popup p) => p is not { X: { } x, Y: { } y } ? null : window.Playback.Active ? window.Playback.PlaceOf(x, y, window.ViewSize) : Within(x, y, 16.0 / 9, window.ViewSize);

    // ---- Tallies ----

    internal TallyView Tally => field ??= new(window);
    private bool _counts;
    /// <summary>What somebody else in the party counts.</summary>
    private readonly Dictionary<string, (string Emoji, int Total)> _others = new(StringComparer.OrdinalIgnoreCase);

    private void ShowCounts(Track? track)
    {
        List<(string, string, int)> all = [.. track?.Tallies.Select(t => (t.Name, t.Emoji, track.Total(t.Name))) ?? [], .. _others.Where(o => track?.Of(o.Key) is null).Select(o => (o.Key, o.Value.Emoji, o.Value.Total))];
        var state = track?.State ?? "";
        if (all.Count == 0 && state.Length == 0 && !_counts) return;
        _counts = true;
        if (track is { At: null } or { Paused: true } || !Free(true)) Tally.Close();
        else Tally.Show(all, state);
    }

    /// <summary>Tells the others in the party what a tally has come to. Null when it is gone.</summary>
    private void Tell(Track track, PopupTally tally, int? total)
    {
        if (total is { } n) track.Told[tally.Name] = n; else if (!track.Told.Remove(tally.Name)) return;
        track.ToldAt = Environment.TickCount64;
        window.Together.ShowsAll(new Popup(TimeSpan.Zero, PopupKind.Count, "", "") { Tally = tally.Name, Counted = tally.Emoji, Total = total, By = 0 });
    }

    /// <summary>Somebody in the party has one, and the same film is in front here.</summary>
    internal void Take(Popup popup, Person? from)
    {
        if (!window.Playback.Active && window.Web.App is null) return;
        if (popup.Tally.Length > 0)
        {
            if (popup.Total is not { } total) _others.Remove(popup.Tally);
            else if (_others.ContainsKey(popup.Tally) || _others.Count < TallyView.Most) _others[popup.Tally] = (popup.Counted, total);
            if (!_ticks) { _clock.Tick += (_, _) => Look(); _ticks = true; }
            _clock.Start(); // So that they go with the film.
            ShowCounts(_track);
        }
        if (Free(popup.Silent || _made && !View.Own)) Happens(popup, from);
    }

    /// <summary>Something opens over the film.</summary>
    internal void Reposition() { if (_made) View.Reposition(); if (_counts) Tally.Reposition(); }
    internal void Close() { Stop(); }
    internal IEnumerable<Window> Windows => [.. _made && View.Window.IsVisible ? [View.Window] : Array.Empty<Window>(), .. _counts && Tally.Window.IsVisible ? [Tally.Window] : Array.Empty<Window>()];
    internal string Describe() => $"popups {(_track is null ? "none" : $"{(_track.Paused ? "paused" : "on")} at={_track.At?.TotalSeconds.ToString("0") ?? "away"} all={_track.Items.Count} left={_track.Items.Left} games={_track.Items.Games}")} open={_made && View.IsOpen} {(_made ? View.Said : "")} counts={(_counts && Tally.IsOpen ? Tally.Said : "none")}";
}

/// <summary>One popup at the top left, where neither subtitles nor the controls are: an emoji that springs up, and a card that slides out from behind it. It takes no clicks and no buttons.</summary>
internal sealed class PopupView
{
    private const double Wide = 780, High = 470, Badge = 96, Edge = 34, Room = 70;
    private readonly MainWindow _window;
    private readonly OverlayWindow _overlay;
    private readonly Canvas _sparks = new() { IsHitTestVisible = false };
    private readonly Grid _badge = new() { Width = Badge, Height = Badge, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Room, Room, 0, 0), RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly LookBorder _card = new()
    {
        Background = Theming.Ground, BorderBrush = Theming.Frame, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(30), Padding = new Thickness(Badge / 2 + 26, 16, 30, 19), MinHeight = Badge, MaxWidth = 600,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Room + Badge / 2, Room, 0, 0),
    };
    private readonly TranslateTransform _slide = new();
    private readonly ScaleTransform _pop = new(1, 1);
    private readonly RotateTransform _turn = new();
    private readonly DispatcherTimer _leave = new();
    private int _shown;

    public bool IsOpen { get; private set; }
    /// <summary>It is from the popups here, and not from somebody else in the party.</summary>
    internal bool Own { get; private set; } = true;
    internal Window Window => _overlay;
    internal string Said { get; private set; } = "";

    public PopupView(MainWindow window)
    {
        _window = window;
        _badge.RenderTransform = new TransformGroup { Children = { _pop, _turn } };
        _card.RenderTransform = _slide;
        _overlay = new OverlayWindow(window, new Grid { Children = { _card, _sparks, _badge } });
        // The mouse goes through it, to the film and its controls.
        _overlay.SourceInitialized += (_, _) => _overlay.LetClicksThrough();
        _leave.Tick += (_, _) => Close();
    }

    /// <summary>Where its emoji is when it has no place of its own, from 0 to 1 of the window.</summary>
    internal Point BadgeAt => new((_window.Frame.Left + (Edge + 20 + Badge / 2) * _window.UiScale) / Math.Max(1, _window.ViewSize.Width), (Edge + 20 + Badge / 2) * _window.UiScale / Math.Max(1, _window.ViewSize.Height));

    /// <summary>The emoji on the other side, for a place in the right half.</summary>
    private bool _right;
    private Point? _at;
    /// <summary>So far its emoji stays away from there, so that what is meant can be seen.</summary>
    private Vector _off;

    private void Side(bool right)
    {
        _right = right;
        var side = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        (_badge.HorizontalAlignment, _card.HorizontalAlignment) = (side, side);
        _badge.Margin = right ? new(0, Room, Room, 0) : new(Room, Room, 0, 0);
        _card.Margin = right ? new(0, Room, Room + Badge / 2, 0) : new(Room + Badge / 2, Room, 0, 0);
        _card.Padding = right ? new(30, 16, Badge / 2 + 26, 19) : new(Badge / 2 + 26, 16, 30, 19);
    }

    /// <param name="at">The place of its emoji, from 0 to 1 of the window. Null for the usual one.</param>
    internal void Show(Popup p, Person? from, Point? at, Vector off = default)
    {
        (Own, Said) = (from is null, $"{p.Kind} {p.Emoji} {p.Title} / {p.Text.Replace('\n', '|')}{(p.Other.Length > 0 ? $" <> {p.Other}" : "")}");
        (_at, _off) = (at, off);
        Side(at is { X: > 0.5 });
        var emoji = Fill(p, from);

        IsOpen = true;
        Reposition();
        var spring = new BackEase { Amplitude = 0.55, EasingMode = EasingMode.EaseOut };
        foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(_pop, side, 1, 420, 60, from: 0.2, ease: spring);
        Ui.Move(_badge, UIElement.OpacityProperty, 1, 160, 60, from: 0);
        Ui.Move(_slide, TranslateTransform.XProperty, 0, 420, 240, from: _right ? 70 : -70);
        Ui.Move(_card, UIElement.OpacityProperty, 1, 300, 240, from: 0);
        Wiggle();
        if (p.Kind is PopupKind.Game or PopupKind.Moment) Sparks(emoji, 6);
        _shown++;
        _leave.Stop();
        _leave.Interval = p.Stays;
        _leave.Start();
    }

    /// <returns>Its emoji, which may be the usual one of its kind.</returns>
    private string Fill(Popup p, Person? from)
    {
        var plain = p.Kind == PopupKind.Moment && p.Text.Length == 0;
        var emoji = p.Emoji.Length > 0 ? p.Emoji : p.Kind switch { PopupKind.Game => "🍻", PopupKind.Difference => "🔀", PopupKind.Rules => "🎲", _ => "💡" };
        _badge.Children.Clear();
        if (!plain) _badge.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Theming.PanelHigh, Stroke = p.Kind == PopupKind.Game ? Theming.Accent : Theming.Frame, StrokeThickness = 3 });
        var drawn = Emoji.Draw(emoji, plain ? Badge : 60);
        (drawn.HorizontalAlignment, drawn.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        _badge.Children.Add(drawn);
        _card.Visibility = plain ? Visibility.Collapsed : Visibility.Visible;
        if (!plain) _card.Child = Words(p, from);
        _sparks.Children.Clear();
        return emoji;
    }

    private static FrameworkElement Words(Popup p, Person? from)
    {
        var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = p.Title.Length > 0 ? p.Title : p.Kind switch { PopupKind.Difference => "What's different", PopupKind.Rules => "The rules", _ => "" };
        if (title.Length > 0 || p.Number > 0 || from is not null)
        {
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3) };
            if (title.Length > 0) head.Children.Add(Ui.Label(title, 20, Theming.Accent, true));
            if (p.Number > 0) head.Children.Add(new LookBorder { Background = Theming.PanelHigh, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 1, 10, 3), Margin = new Thickness(title.Length > 0 ? 12 : 0, 0, 0, 0), Child = Ui.Label($"No. {p.Number}", 17, Theming.Dim, true) });
            if (from is not null) head.Children.Add(Ui.Label($"from {from.Name}", 17, Theming.Dim).Margin(12, 3, 0, 0));
            all.Children.Add(head);
        }
        const double size = 25, wide = 490;
        if (p.Kind == PopupKind.Difference)
        {
            all.Children.Add(Side(p.OtherName.Length > 0 ? p.OtherName : "There", p.Other, Theming.Dim));
            all.Children.Add(Side(p.HereName.Length > 0 ? p.HereName : "Here", p.Text, Theming.Text).Margin(0, 9, 0, 0));
        }
        else foreach (var line in p.Text.Split('\n')) all.Children.Add(Emoji.Words(line, p.Kind == PopupKind.Rules ? 23 : size, Theming.Text, wide).Margin(0, p.Kind == PopupKind.Rules ? 5 : 0, 0, 0));
        return all;

        static StackPanel Side(string name, string text, Brush colour) => Ui.Stack(Ui.Label(name, 17, Theming.Dim, true), Emoji.Words(text, 23, colour, wide));
    }

    private void Wiggle()
    {
        var a = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(420) };
        foreach (var (at, to) in new[] { (0, 0.0), (110, -13), (240, 11), (370, -7), (490, 4), (600, 0) }) a.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(at)), new SineEase()));
        _turn.BeginAnimation(RotateTransform.AngleProperty, a);
    }

    /// <summary>A few small ones fly out from behind the emoji and fade. They stay close, so that they cover little of the film.</summary>
    private void Sparks(string emoji, int many)
    {
        var turn = _shown * 0.7;
        for (var i = 0; i < many; i++)
        {
            var angle = turn + i * 2 * Math.PI / many;
            var far = 78 + i % 3 * 14;
            var size = 24 + i % 3 * 7.0;
            var one = Emoji.Draw(emoji, size);
            var (move, grow) = (new TranslateTransform(), new ScaleTransform(1, 1));
            (one.RenderTransform, one.RenderTransformOrigin, one.Opacity) = (new TransformGroup { Children = { grow, move } }, new Point(0.5, 0.5), 0);
            Canvas.SetLeft(one, (_right ? Wide - Room - Badge : Room) + Badge / 2 - size / 2);
            Canvas.SetTop(one, Room + Badge / 2 - size / 2);
            _sparks.Children.Add(one);
            var delay = 260 + i * 35;
            Ui.Move(move, TranslateTransform.XProperty, Math.Cos(angle) * far, 900, delay, from: 0);
            Ui.Move(move, TranslateTransform.YProperty, Math.Sin(angle) * far, 900, delay, from: 0);
            foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(grow, side, 1, 400, delay, from: 0.3);
            var fade = new DoubleAnimationUsingKeyFrames();
            foreach (var (at, to) in new[] { (0, 0.0), (delay, 0), (delay + 140, 1), (delay + 520, 1), (delay + 950, 0) }) fade.KeyFrames.Add(new LinearDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(at))));
            one.BeginAnimation(UIElement.OpacityProperty, fade);
        }
    }

    /// <summary>Makes the window and draws one of each part, where nobody sees it.</summary>
    internal void Warm()
    {
        Fill(new Popup(TimeSpan.Zero, PopupKind.Difference, "🎬", "Here") { Title = "Title", Other = "There", Number = 1 }, null);
        _overlay.ShowAt(new Point(-32000, 0), Wide * _window.UiScale, High * _window.UiScale, _window.UiScale);
        _overlay.Vanish(100); // On its way out at once, so nothing takes it for open.
    }

    internal void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        if (_at is not { } at) { _overlay.ShowAt(_window.PointAt(view.Left + (Edge - Room + 20) * s, (Edge - Room + 20) * s), Wide * s, High * s, s); return; }
        // With the emoji at its place, as far as all of the card stays on the screen and off the subtitles.
        double high = Badge;
        if (_card.Visibility == Visibility.Visible) { _card.Measure(new(Wide, High)); high = Math.Max(high, _card.DesiredSize.Height - Room); }
        var wide = _card.Visibility == Visibility.Visible ? _card.DesiredSize.Width - Room : Badge;
        var (w, h) = (_window.ViewSize.Width / s, _window.ViewSize.Height / s);
        var x = Math.Clamp(at.X * w + (_right ? -_off.X : _off.X) - (_right ? wide - Badge / 2 : Badge / 2), Edge, Math.Max(Edge, w - Edge - wide));
        var y = Math.Clamp(at.Y * h + (at.Y > 0.35 ? -_off.Y : _off.Y) - Badge / 2, Edge, Math.Max(Edge, h * 0.82 - high));
        _overlay.ShowAt(_window.PointAt((x - (_right ? Wide - Room - wide : Room)) * s, (y - Room) * s), Wide * s, High * s, s);
    }

    internal void Close()
    {
        _leave.Stop();
        if (!IsOpen) return;
        IsOpen = false;
        Ui.Animate(_slide, TranslateTransform.XProperty, _right ? 50 : -50, 240);
        Ui.Animate(_card, UIElement.OpacityProperty, 0, 200);
        foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Animate(_pop, side, 0.4, 260, delay: 60);
        _overlay.Vanish(300);
    }
}
