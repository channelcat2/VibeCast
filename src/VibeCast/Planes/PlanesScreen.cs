using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;
using Plane = VibeCast.Core.Plane;

namespace VibeCast;

/// <summary>What the page Airplanes needs of the window it is in.</summary>
/// <param name="Shows">Nothing covers the page, and the window is not minimized.</param>
/// <param name="Scale">How many dots of the screen a unit of the page has.</param>
/// <param name="Place">Opens the page to choose a location.</param>
/// <param name="View">The picture behind the home page, which this page shows its own aircraft in while it is open.</param>
/// <param name="Lend">Gives the camera of that picture, and <paramref name="Return"/> takes it back.</param>
internal sealed record PlanesHost(Airspace Air, Func<bool> Shows, Func<double> Scale, Action Place, ThemeView View, Func<PlaneDirector> Lend, Action Return);

/// <summary>
/// Airplanes: the theme of the home page without the page. It lies over the same picture, so nothing begins anew when it opens. One goes from flight to flight, chooses from where to look, and turns around the
/// aircraft with the mouse or the right stick. Without a location it shows made up aircraft and offers to choose one.
/// </summary>
internal sealed class PlanesScreen : Screen, IOutside
{
    /// <summary>What a party calls it.</summary>
    public const string AppId = "planes", Title = "Airplanes";
    public static readonly Look Card = new(Title, "The flights around you, live in 3D", Look.Rgb(0x0B2A55), Look.Rgb(0x2E8FE0), Look.Rgb(0xE08A4A), [(PlaneLook.Shape, 1)]);

    private static readonly (PlaneView View, string Name)[] Views = [(PlaneView.Chase, "Chase"), (PlaneView.Side, "Side"), (PlaneView.Front, "Front"), (PlaneView.Top, "Above"), (PlaneView.Below, "Below"), (PlaneView.Cockpit, "Cockpit")];
    private static readonly PlaneView[] Tour = [PlaneView.Chase, PlaneView.Side, PlaneView.Front, PlaneView.Top, PlaneView.Chase, PlaneView.Cockpit, PlaneView.Side, PlaneView.Below];
    /// <summary>In seconds: until everything but the picture and the flight makes way, until the tour begins by itself, how long it stays with each, and until it all stands still.</summary>
    private const double IdleAfter = 9, TourAfter = 45, TourStays = 26, RestAfter = 1800;
    private const double Side = 56, StripBottom = 74;

    private readonly PlanesHost _host;
    private readonly Airspace _air;
    private readonly ThemeView _view;
    private readonly PlaneDirector _director;
    private readonly PlanePortraits _portraits = new();
    private readonly System.Windows.Threading.DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) }, _go = new() { Interval = TimeSpan.FromMilliseconds(230) };
    private readonly Canvas _labels = new() { IsHitTestVisible = false }, _strip = new() { Height = FlightCard.High, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Grid _wide = new(), _chrome = new() { IsHitTestVisible = false }, _bottom = new();
    private readonly RadarView _radar = new();
    private readonly Reticle _reticle = new();
    private readonly List<FlightCard> _cards = [];
    private readonly long _began = Stopwatch.GetTimestamp();
    private double _touched, _toured, _drawnAt;
    private int _index, _turnOf;
    private PlaneView _chosen = PlaneView.Chase;
    private bool _idle, _tour, _more, _closed, _pictured;
    /// <summary>Names beside the other aircraft.</summary>
    public static bool Names { get; set; } = true;

    private double Now => Stopwatch.GetElapsedTime(_began).TotalSeconds;
    private Aircraft? Chosen => _index < _cards.Count ? _cards[_index].Of : null;

    public PlanesScreen(PlanesHost host)
    {
        (_host, _air, _view, _director) = (host, host.Air, host.View, host.Lend());
        Background = Brushes.Transparent; // For the mouse.
        _pictured = !_view.Fresh;
        _loading.Opacity = _pictured ? 0 : 1;
        _view.Outside = this;
        _view.Showing += Pictured;
        IsVisibleChanged += (_, _) => Run();

        var shade = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1), GradientStops = { new(Color.FromArgb(0x8C, 6, 10, 16), 0), new(Color.FromArgb(0, 6, 10, 16), 0.20), new(Color.FromArgb(0, 6, 10, 16), 0.60), new(Color.FromArgb(0xB4, 6, 10, 16), 1) } };
        _chrome.Children.Add(new Rectangle { Fill = PlaneLook.Made(shade) });
        _wide.Children.Add(_chrome);
        _wide.Children.Add(_labels);
        _labels.Children.Add(_reticle);
        for (var i = 0; i < _tags.Length; i++) _labels.Children.Add((_tags[i] = new()).Box);
        _bottom.Children.Add(_strip);
        _strip.Margin = new Thickness(0, 0, 0, StripBottom);
        _wide.Children.Add(_bottom);
        Children.Add(_wide);

        Children.Add(BuildTop());
        (_radar.HorizontalAlignment, _radar.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Top);
        Children.Add(_radar.Margin(0, 40, Side - 8, 0));
        Children.Add(BuildPanel());
        Children.Add(BuildViews());
        (_hints.HorizontalAlignment, _hints.VerticalAlignment, _hints.IsHitTestVisible) = (HorizontalAlignment.Center, VerticalAlignment.Bottom, false);
        Children.Add(_hints.Margin(0, 0, 0, 22));
        Children.Add(_loading);
        foreach (var (e, _, _, _) in Parts) e.Opacity = 0; // See Enter.

        _tick.Tick += (_, _) => Tick();
        _go.Tick += (_, _) => { _go.Stop(); Follow(false); };
        _air.Changed += OnAir;
        _air.Moved += OnMoved;
        InHand.While(this, Hint);
        OnAir();
        // On with the one that the camera was with, or else to one that is worth seeing. Without a place it shows all of them, and offers to set one.
        var with = _director.Target ?? (_air.Place is null ? null : _air.All.Where(s => !s.Gone && s.Seen > 0.8f && s.P.Y > 2.0f && s.P.X * s.P.X + s.P.Z * s.P.Z < 130)
            .OrderBy(s => _air.Away(s).Km * (s.Plane.Airline is null ? 1.8 : 1)).FirstOrDefault());
        if (with is not null && _cards.All(c => c.Of != with)) AddCard(with);
        if (_director.Target is not null) _chosen = _director.View;
        Focus(Math.Max(0, _cards.FindIndex(c => c.Of == with)), false);
        Follow(false);
        foreach (var c in _cards) Tell(c);
    }

    private void Pictured(bool on) { _pictured = on; Ui.Animate(_loading, OpacityProperty, on ? 0 : 1, 400); }

    // ---- The way in and out ----

    /// <summary>What comes in from the edges, from where, and after how many milliseconds.</summary>
    private (UIElement Part, double X, double Y, int After)[] Parts =>
        [(_chrome, 0, 0, 200), (_top, -70, 0, 520), (_radar, 90, 0, 600), (_panel, -150, 0, 560), (_bottom, 0, 170, 680), (_viewsBox, 110, 0, 800), (_hints, 0, 40, 920), (_labels, 0, 0, 900)];

    /// <summary>The page of before flies past the camera meanwhile, so these wait for that.</summary>
    public void Enter()
    {
        foreach (var (e, x, y, after) in Parts)
        {
            Ui.Move(e, OpacityProperty, 1, 420, after, 0);
            if (x != 0) Ui.Move(Slides(e), TranslateTransform.XProperty, 0, 620, after, x);
            if (y != 0) Ui.Move(Slides(e), TranslateTransform.YProperty, 0, 620, after, y);
        }
        _director.Rush(1.7f, 0.55f);
    }

    /// <summary>Everything goes back to the edges, and the picture belongs to the home page again.</summary>
    public void Exit()
    {
        IsHitTestVisible = false;
        foreach (var (e, x, y, _) in Parts)
        {
            Ui.Animate(e, OpacityProperty, 0, 240);
            if (x != 0) Ui.Animate(Slides(e), TranslateTransform.XProperty, x, 300);
            if (y != 0) Ui.Animate(Slides(e), TranslateTransform.YProperty, y, 300);
        }
        _director.Rush(1.2f, -0.35f);
        Close();
    }

    private static TranslateTransform Slides(UIElement e)
    {
        if (e.RenderTransform is TranslateTransform { IsFrozen: false } t) return t;
        e.RenderTransform = t = new();
        return t;
    }

    /// <summary>Where the camera has the aircraft, or the middle of the sky, in parts of the page.</summary>
    public Point Towards => new(Math.Clamp(0.5 + _director.Spot.X * 9 / 16, 0.2, 0.8), Math.Clamp(_director.Spot.Y, 0.1, 0.6));

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        // On a wide screen the picture and the line of flights go on beside the page.
        if (e.Property == Middle.BesideProperty && _wide is not null) _wide.Margin = new Thickness(-(double)e.NewValue, 0, -(double)e.NewValue, 0);
    }

    // ---- Coming and going ----

    public override void OnShown() => Wake();

    /// <summary>It moves on for longer than the home page does.</summary>
    public bool Runs => !_closed && IsVisible && _host.Shows() && Now - _touched < RestAfter;

    public override void Close()
    {
        if (_closed) return;
        _closed = true;
        _tick.Stop();
        _go.Stop();
        _air.Changed -= OnAir;
        _air.Moved -= OnMoved;
        _air.Look(this, false, true);
        _view.Showing -= Pictured;
        _host.Return();
        _portraits.Dispose();
    }

    /// <summary>Whether it moves, and whether somebody is asked about flights.</summary>
    private void Run()
    {
        if (_closed) return;
        var runs = Runs;
        _view.Moves = runs;
        _air.Look(this, runs, true);
        _tick.IsEnabled = IsVisible;
    }

    private void Tick()
    {
        Run();
        var quiet = Now - _touched;
        if (!_idle && quiet > IdleAfter && !_more && _pictured) Idle(true);
        if (_tour ? Now - _toured > TourStays && _director.Arrived >= 1 : Chosen is null && quiet > TourAfter && _pictured && _cards.Count > 1) { SetTour(true); Next(); }
        if (!_idle) { AddSome(); TellSome(); }
        // What can be read changes once a second at most.
        if (++_ticks % 4 == 0) Say();
    }

    private int _ticks;

    /// <summary>Somebody is there, so everything comes back.</summary>
    private void Wake()
    {
        _touched = Now;
        if (_idle) Idle(false);
        Run();
    }

    private void Idle(bool on)
    {
        _idle = on;
        foreach (var e in new UIElement[] { _bottom, _chrome, _radar, _viewsBox, _hints, _top }) Ui.Animate(e, OpacityProperty, on ? 0 : 1, on ? 900 : 260);
        _bottom.IsHitTestVisible = _viewsBox.IsHitTestVisible = !on;
        Ui.Animate(_panelMove, TranslateTransform.YProperty, on ? 190 : 0, on ? 1000 : 320);
    }

    // ---- Keys ----

    public override bool OnNav(Nav key)
    {
        var slept = _idle;
        Wake();
        key = RemoteGlyph.Meant(key);
        switch (key)
        {
            case Nav.Left or Nav.Rewind or Nav.Previous: StopTour(); Step(-1); return true;
            case Nav.Right or Nav.Forward or Nav.Next: StopTour(); Step(1); return true;
            case Nav.Up or Nav.Down when Chosen is null: _director.Push(0, 0, key == Nav.Up ? 0.8f : 1.25f); return true;
            case Nav.Up or Nav.Down: StopTour(); Turn(key == Nav.Up ? -1 : 1); return true;
            case Nav.PageUp or Nav.PageDown when Chosen is not null: StopTour(); Turn(key == Nav.PageUp ? -1 : 1); return true;
            case Nav.Select:
                if (_air.Place is null && Chosen is null) _host.Place();
                else if (Chosen is null) { Step(1); }
                else More(!_more);
                return true;
            case Nav.PlayPause or Nav.Play or Nav.Pause:
                if (_tour) SetTour(false); else { SetTour(true); Next(); }
                return true;
            case Nav.Back when _more: More(false); return true;
        }
        return slept && key != Nav.Back && key != Nav.Menu;
    }

    public override bool OnText(string text)
    {
        if (text is "t" or "T") return OnNav(Nav.PlayPause);
        if (text is not ("+" or "-" or "=")) return false;
        Wake();
        _director.Push(0, 0, text == "-" ? 1.18f : 0.85f);
        return true;
    }

    /// <summary>The shoulder buttons go through the views as Page up and Page down do, and the triggers are read as they are, see <see cref="Steer"/>.</summary>
    public bool OnPad(PadButton b) => b is PadButton.LeftTrigger or PadButton.RightTrigger;

    /// <summary>The right stick and the triggers, for each picture.</summary>
    private void Steer(double gone)
    {
        var (x, y, zoom) = Controllers.Right;
        if (x == 0 && y == 0 && zoom == 0 || !_host.Shows()) return;
        Wake();
        StopTour();
        _director.Push(x * (float)gone * 2.2f, y * (float)gone * 1.5f, MathF.Exp(-zoom * (float)gone * 1.4f));
    }

    // ---- The mouse ----

    private Point? _press;
    private bool _dragged;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        (_press, _dragged) = (e.GetPosition(this), false);
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var at = e.GetPosition(this);
        if ((at - _mouse).Length < 3) return;
        var by = at - _mouse;
        _mouse = at;
        Wake();
        if (_press is not { } from) return;
        if (!_dragged && (at - from).Length < 8) return;
        _dragged = true;
        StopTour();
        _director.Push((float)by.X * 0.0042f, (float)by.Y * 0.0035f);
    }
    private Point _mouse;

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_press is null) return;
        _press = null;
        ReleaseMouseCapture();
        if (_dragged) return;
        // The aircraft nearest to the click.
        var at = e.GetPosition(_labels);
        var near = _air.All.Where(s => s.Seen > 0.5f && !s.Gone).Select(s => (S: s, Q: _director.Now.Spot(s.P))).Where(x => x.Q is not null)
            .Select(x => (x.S, Off: (On(x.Q!.Value) - at).Length)).OrderBy(x => x.Off).FirstOrDefault();
        if (near.S is null || near.Off > 70 || near.S == Chosen) return;
        StopTour();
        Choose(near.S);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); _press = null; }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        Wake();
        _director.Push(0, 0, MathF.Exp(-e.Delta / 120f * 0.16f));
        e.Handled = true;
    }

    // ---- The line of flights ----

    /// <summary>There are new places, or somebody came or went.</summary>
    private void OnAir()
    {
        if (_closed) return;
        var was = Chosen;
        var there = _air.All.Where(s => !s.Gone).ToHashSet();
        var changed = _cards.Count == 0;
        if (changed) AddCard(null);
        foreach (var c in _cards.Where(c => c.Of is { } s && !there.Contains(s) && s != was).ToList()) { _cards.Remove(c); _strip.Children.Remove(c); changed = true; }
        var known = _cards.Select(c => c.Of).ToHashSet();
        // The nearest first. Airliners go before others, as there is more to tell about them. Some at once and the others in the next moments, for each takes time to make.
        _toAdd.Clear();
        foreach (var s in there.Where(s => !known.Contains(s)).OrderBy(s => _air.Away(s).Km * (s.Plane.Airline is null ? 1.8 : 1)))
            if (_cards.Count < 6) { AddCard(s); changed = true; } else _toAdd.Enqueue(s);
        // All at once only when there are new ones. Otherwise a few with each tick, or this would hold up a picture every second.
        if (changed) foreach (var c in _cards) Tell(c);
        if (changed) { _index = Math.Max(0, _cards.FindIndex(c => c.Of == was)); Focus(_index, false); Say(); }
    }

    private void Tell(FlightCard c) => c.Tell(_portraits, Math.Clamp((int)(FlightCard.Wide * _host.Scale()), 160, 520), _air.All.Count);
    private readonly Queue<Aircraft> _toAdd = [];
    private void AddSome()
    {
        for (var i = 0; i < 2 && _toAdd.TryDequeue(out var s); i++)
        {
            if (s.Gone || _cards.Any(c => c.Of == s)) continue;
            AddCard(s);
            Tell(_cards[^1]);
            Focus(_index, false, true);
        }
    }
    private int _told;
    private void TellSome() { for (var i = 0; i < 4 && _cards.Count > 0; i++) Tell(_cards[_told = (_told + 1) % _cards.Count]); }

    private void OnMoved()
    {
        StopTour();
        More(false);
        _toAdd.Clear();
        foreach (var c in _cards.Skip(1).ToList()) { _cards.Remove(c); _strip.Children.Remove(c); }
        Focus(0, false);
        Follow(false);
    }

    private void AddCard(Aircraft? s)
    {
        var c = new FlightCard(s);
        c.MouseLeftButtonDown += (_, e) => e.Handled = true;
        c.MouseLeftButtonUp += (_, e) => { e.Handled = true; Wake(); StopTour(); if (_cards.IndexOf(c) is var at && at == _index) { if (at > 0) More(!_more); return; } Focus(at, true); Follow(false); };
        _cards.Add(c);
        _strip.Children.Add(c);
    }

    private void Step(int by)
    {
        if (_cards.Count < 2) return;
        Focus((_index + by + _cards.Count) % _cards.Count, true);
        // Running along the line follows only the one where it ends.
        _go.Stop();
        _go.Start();
    }

    /// <param name="last">Only the last card is new, so the others stay as they are, also those that still glide.</param>
    private void Focus(int index, bool glide, bool last = false)
    {
        if (index >= _cards.Count) return;
        _index = index;
        var middle = (_strip.ActualWidth > 0 ? _strip.ActualWidth : Middle.Width) / 2;
        for (var i = last ? _cards.Count - 1 : 0; i < _cards.Count; i++)
        {
            var x = middle + (i - index) * (FlightCard.Wide + FlightCard.Gap) - FlightCard.Wide / 2 + Math.Sign(i - index) * 12;
            _cards[i].Put(x, !glide);
            _cards[i].Focused = i == index;
            // Only what can be seen costs anything.
            _cards[i].Visibility = x > -2 * FlightCard.Wide && x < 2 * middle + 2 * FlightCard.Wide ? Visibility.Visible : Visibility.Hidden;
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo e) { base.OnRenderSizeChanged(e); Dispatcher.BeginInvoke(() => Focus(_index, false), System.Windows.Threading.DispatcherPriority.Loaded); }

    private void Choose(Aircraft s)
    {
        if (_cards.All(c => c.Of != s)) { AddCard(s); Tell(_cards[^1]); Focus(_index, false, true); }
        var at = _cards.FindIndex(c => c.Of == s);
        Focus(at, true);
        Follow(false);
    }

    /// <summary>The camera goes to the one that is chosen.</summary>
    private void Follow(bool cut)
    {
        _go.Stop();
        var s = Chosen;
        if (s is null) More(false);
        if (_director.Target != s || _director.View != _chosen) _director.Go(s, _chosen, cut);
        if (s is null) _reticle.Hide(); else _reticle.Close(_chosen == PlaneView.Cockpit ? 0 : 620);
        ShowViews();
        Fill(s);
        if (s is not null) _ = Ask(s);
    }

    private async Task Ask(Aircraft s)
    {
        await _air.RouteOf(s);
        if (!_closed && s == Chosen) { Fill(s); }
    }

    /// <summary>Another view of the same one.</summary>
    private void Turn(int by)
    {
        var at = Array.FindIndex(Views, v => v.View == _chosen);
        SetView(Views[(at + by + Views.Length) % Views.Length].View);
    }

    private void SetView(PlaneView view)
    {
        _chosen = view;
        if (Chosen is { } s) _director.Go(s, view);
        ShowViews();
    }

    // ---- The tour ----

    private void SetTour(bool on)
    {
        if (_tour == on) return;
        _tour = on;
        Hint();
        Say();
    }
    private void StopTour() => SetTour(false);

    /// <summary>On to a flight that is worth seeing, from another side.</summary>
    private void Next()
    {
        _toured = Now;
        if (_cards.Count < 2) return;
        // None in the clouds or behind the mountains, as long as there are others.
        var at = Enumerable.Range(1, _cards.Count).Select(i => (_index + i) % _cards.Count).Where(i => _cards[i].Of is not null)
            .OrderBy(i => _cards[i].Of!.P is var p && p.Y > 1.9f && p.X * p.X + p.Z * p.Z < 130 ? 0 : 1).First();
        _chosen = Tour[_turnOf++ % Tour.Length];
        Focus(at, true);
        Follow(false);
    }

    // ---- The picture ----

    public RoughPlace? Place => _air.Place;

    void IOutside.Fill(ref ThemeMoment m, double gone, double free)
    {
        _air.Move(gone);
        Steer(gone);
        // The aircraft moves to the middle once nothing is beside it any more.
        var (spot, big) = _idle ? (new Vector2(0.06f, 0.46f), 0.36f) : _more ? (new Vector2(0.24f, 0.40f), 0.25f) : (new Vector2(0.10f, 0.42f), 0.30f);
        var near = (float)(1 - Math.Exp(-gone * 1.6));
        _director.Spot = Vector2.Lerp(_director.Spot, spot, near);
        _director.Big += (big - _director.Big) * near;
        (_director.Unit, _director.Over) = (_air.Unit, _air);
        _director.Step(m.Time.X, gone, (float)free).Into(ref m);
        _air.Fill(ref m, gone, _director.Target, -OutsideView.Drift(_director, gone), _director.Near);
    }

    Aircraft? IOutside.Focus => _director.Target;
    (TrueLand? Land, float Unit, bool Comes) IOutside.Below => (_air.Land, _air.Unit, _air.LandComes);
    string? IOutside.Said() => _director.Said();

    int IOutside.Fill(Vector4[] things, double t, double free)
    {
        var cam = _director.Now;
        var named = Names ? Named(cam) : [];
        var count = PlaneScene.Fill(things, _air, _director, t, (s, _) => new(1, _director.Target is null && named.Contains(s)));
        PlaceTags(cam, named);
        if (_director.Target is { } at && cam.Spot(at.P) is { } q) _reticle.Put(On(q));
        if (!_idle) _radar.Step(t, _air, _director.Target, cam);
        _drawnAt = t;
        return count;
    }

    /// <summary>From the measure of the picture to that of the page.</summary>
    private Point On(Vector2 q) => new(_labels.ActualWidth / 2 + q.X * _labels.ActualHeight, q.Y * _labels.ActualHeight);

    // ---- Names beside the others ----

    private sealed class NameTag
    {
        private readonly TextBlock _one = PlaneLook.Word("", 20, bold: true), _two = PlaneLook.Word("", 16, PlaneLook.Soft);
        private readonly Border _dot = new() { Width = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 3, 10, 2) };
        public readonly Border Box;
        public readonly TranslateTransform Move = new();
        public Aircraft? Of;
        private string? _said;

        public NameTag()
        {
            Box = new Border { Background = PlaneLook.Glass, CornerRadius = new CornerRadius(12), Padding = new Thickness(11, 6, 15, 8), Opacity = 0, RenderTransform = Move, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _dot, Ui.Stack(_one, _two) } } };
        }

        public void Say(Aircraft s)
        {
            var two = string.Join(" · ", new[] { PlaneLook.Name(s.Plane) == s.Plane.TypeName ? null : s.Plane.TypeName, OutsideView.High(s.Plane.Feet) }.OfType<string>());
            if (_said == s.Plane.Callsign + two) return;
            _said = s.Plane.Callsign + two;
            (_one.Text, _two.Text, _dot.Background) = (PlaneLook.Name(s.Plane), two, PlaneLook.Of(Liveries.Accent(s.Livery)));
        }
    }
    private readonly NameTag[] _tags = new NameTag[7];

    /// <summary>Those near enough to be seen well, and not under other things of the page.</summary>
    private List<Aircraft> Named(PlaneCamera cam)
    {
        var half = _labels.ActualHeight > 0 ? _labels.ActualWidth / _labels.ActualHeight / 2 : 0.89;
        var page = Math.Min(half, Middle.Width / 1080 / 2); // The panel and the radar stay on it, however wide the picture is.
        bool Free(Vector2 q) => q.Y > (_idle ? 0.06 : 0.14) && q.Y < (_idle ? 0.92 : 0.70) && q.X > -half + 0.02 && q.X < half - 0.27 && !(q.X > -page - 0.27 && q.X < -page + 0.55 && q.Y > (_more ? 0 : 0.28)) && !(!_idle && q.X > page - 0.58 && q.X < page && q.Y < 0.32)
            && !(_director.Target is not null && Vector2.Distance(q, _director.Spot) < _director.Big + 0.05f);
        return _air.All.Where(s => s != _director.Target && !s.Gone && s.Seen > 0.6f && cam.Spot(s.P) is { } q && Free(q)).OrderBy(s => Vector3.DistanceSquared(s.P, cam.Eye) * (_tags.Any(t => t.Of == s) ? 0.7f : 1))
            .Take(_director.Target is null ? _tags.Length : 3).ToList();
    }

    private void PlaceTags(PlaneCamera cam, List<Aircraft> all)
    {
        all = [.. all];
        foreach (var n in _tags)
        {
            if (n.Of is null) continue;
            // One that slid over another goes, the farther of the two.
            var under = cam.Spot(n.Of.P) is { } here && _tags.Any(o => o != n && o.Of is { } other && cam.Spot(other.P) is { } there && Over(On(here), On(there)) && Vector3.DistanceSquared(other.P, cam.Eye) < Vector3.DistanceSquared(n.Of.P, cam.Eye));
            if (all.Remove(n.Of) && !under) { Put(n); continue; }
            n.Of = null;
            Ui.Animate(n.Box, OpacityProperty, 0, 250);
        }
        foreach (var s in all)
        {
            if (_tags.FirstOrDefault(n => n.Of is null && n.Box.Opacity < 0.02) is not { } n || cam.Spot(s.P) is not { } q) break;
            var p = On(q);
            if (_tags.Any(o => o.Of is not null && Over(new(o.Move.X - 26, o.Move.Y + 26), p, 14))) continue;
            n.Of = s;
            Put(n);
            Ui.Animate(n.Box, OpacityProperty, 0.94, 400);
        }
        static bool Over(Point a, Point b, double room = 0) => Math.Abs(a.X - b.X) < 245 + room && Math.Abs(a.Y - b.Y) < 64 + room;
        void Put(NameTag n)
        {
            if (cam.Spot(n.Of!.P) is not { } q) return;
            n.Say(n.Of);
            var p = On(q);
            (n.Move.X, n.Move.Y) = (p.X + 26, p.Y - 26);
        }
    }

    // ---- At the top ----

    private readonly TextBlock _city = PlaneLook.Word("", 44, bold: true), _sky = PlaneLook.Word("", 23, PlaneLook.Soft);
    private StackPanel _top = null!;

    private StackPanel BuildTop()
    {
        _top = Ui.Stack(_city, _sky.Margin(2, 4, 0, 0));
        (_top.IsHitTestVisible, _top.HorizontalAlignment, _top.VerticalAlignment) = (false, HorizontalAlignment.Left, VerticalAlignment.Top);
        return _top.Margin(Side, 40, 0, 0);
    }

    // ---- The flight ----

    private readonly TextBlock _over = PlaneLook.Word("", 18, Ui.Accent, true), _head = PlaneLook.Word("", 42, bold: true), _under = PlaneLook.Word("", 22, PlaneLook.Soft),
        _fromCode = PlaneLook.Word("", 46, bold: true), _toCode = PlaneLook.Word("", 46, bold: true), _fromCity = PlaneLook.Word("", 19, PlaneLook.Soft), _toCity = PlaneLook.Word("", 19, PlaneLook.Soft), _left = PlaneLook.Word("", 19, PlaneLook.Soft),
        _credits = PlaneLook.Word(Credits, 15, PlaneLook.Soft);
    private const string Credits = "Flights by adsb.lol, weather by Open-Meteo.com";
    private readonly RouteArc _arc = new() { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(18, 0, 18, 4) };
    private readonly Border _accent = new() { Width = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Image _portrait = new() { Stretch = Stretch.Uniform, Height = 0, Opacity = 0 };
    private readonly TranslateTransform _panelMove = new();
    private readonly Grid _route = new();
    private readonly (TextBlock Name, TextBlock Value)[] _facts = new (TextBlock, TextBlock)[8];
    private readonly Grid _factsBox = new(), _moreBox = new() { Height = 0, Opacity = 0, ClipToBounds = true };
    private Border _panel = null!;

    private Border BuildPanel()
    {
        for (var i = 0; i < _facts.Length; i++) _facts[i] = (PlaneLook.Word("", 17, PlaneLook.Soft), PlaneLook.Word("", 28, bold: true));
        void Lay(Grid box, int first)
        {
            for (var i = 0; i < 2; i++) { box.ColumnDefinitions.Add(new()); box.RowDefinitions.Add(new() { Height = new GridLength(first == 0 ? 78 : 72) }); }
            for (var i = 0; i < 4; i++)
            {
                var one = Ui.Stack(_facts[first + i].Name, _facts[first + i].Value);
                Grid.SetColumn(one, i % 2);
                Grid.SetRow(one, i / 2);
                box.Children.Add(one);
            }
        }
        Lay(_factsBox, 0);
        Lay(_moreBox, 4);
        foreach (var i in new[] { 4, 5, 6, 7 }) _facts[i].Value.FontSize = 23;

        _route.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _route.ColumnDefinitions.Add(new());
        _route.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        for (var i = 0; i < 2; i++) _route.RowDefinitions.Add(new() { Height = GridLength.Auto });
        void At(UIElement e, int column, int row, int span = 1) { Grid.SetColumn(e, column); Grid.SetRow(e, row); Grid.SetColumnSpan(e, span); _route.Children.Add(e); }
        At(_fromCode, 0, 0);
        At(_arc, 1, 0);
        At(_toCode, 2, 0);
        _toCity.HorizontalAlignment = HorizontalAlignment.Right;
        (_fromCity.MaxWidth, _toCity.MaxWidth) = (215, 215);
        At(_fromCity, 0, 1, 3);
        At(_toCity, 0, 1, 3);
        _left.HorizontalAlignment = HorizontalAlignment.Center;

        (_head.MaxWidth, _under.MaxWidth, _head.HorizontalAlignment) = (470, 470, HorizontalAlignment.Left);
        var words = Ui.Stack(_portrait, _over, _head.Margin(0, 2, 0, 0), _under.Margin(0, 2, 0, 0), _route.Margin(0, 20, 0, 0), _left.Margin(0, 10, 0, 0), _factsBox.Margin(0, 22, 0, 0), _moreBox, _credits.Margin(0, 6, 0, 0));
        words.Margin = new Thickness(30, 26, 30, 22);
        _accent.Margin = new Thickness(0, 34, 0, 34);
        _panel = new Border
        {
            Width = 532, CornerRadius = new CornerRadius(28), Background = PlaneLook.Glass, BorderBrush = PlaneLook.Rim, BorderThickness = new Thickness(1.5), RenderTransform = _panelMove,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Side, 0, 0, StripBottom + FlightCard.High + 44), Child = new Grid { Children = { _accent, words } },
        };
        _panel.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _panel.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (_air.Place is null && Chosen is null) _host.Place(); else if (Chosen is not null) More(!_more); };
        return _panel;
    }

    private void Fact(int i, string name, string value)
    {
        if (_facts[i].Name.Text != name) _facts[i].Name.Text = name;
        if (_facts[i].Value.Text != value) _facts[i].Value.Text = value;
    }

    /// <summary>The panel is about another flight, or about all of them.</summary>
    private void Fill(Aircraft? s)
    {
        if (!ReferenceEquals(_filled, s) && IsLoaded) Ui.Animate(_panel, OpacityProperty, 1, 380, from: 0.25);
        _filled = s;
        var colour = s is null ? ((SolidColorBrush)Ui.Accent).Color : Liveries.Accent(s.Livery);
        _accent.Background = _over.Foreground = PlaneLook.Of(colour);
        _route.Visibility = _left.Visibility = s?.Route is null ? Visibility.Collapsed : Visibility.Visible;
        _credits.Visibility = s is null && _air.Place is not null ? Visibility.Visible : Visibility.Collapsed;
        _portrait.Source = null;
        if (s is not null) _portraits.Get(s.Frame.Number, s.Livery, Math.Clamp((int)(480 * _host.Scale()), 320, 1100), p => { if (s == _filled) _portrait.Source = p; });
        Say();
    }
    private Aircraft? _filled;

    private void More(bool on)
    {
        if (_more == on || on && Chosen is null) return;
        _more = on;
        Ui.Animate(_moreBox, HeightProperty, on ? 144 : 0, 320);
        Ui.Animate(_moreBox, OpacityProperty, on ? 1 : 0, 260);
        Ui.Animate(_portrait, HeightProperty, on ? 128 : 0, 320);
        Ui.Animate(_portrait, OpacityProperty, on ? 1 : 0, 300);
        if (!_idle) Ui.Animate(_top, OpacityProperty, on ? 0 : 1, 250); // The panel needs its place.
        Hint();
    }

    /// <summary>What changes from moment to moment.</summary>
    private void Say()
    {
        if (_closed) return;
        // The weather and the time are those below the aircraft, as the picture shows them.
        var with = _air.Place is null ? null : Chosen;
        var there = with is null ? _air.Weather : _air.WeatherAt(with);
        var home = _air.City;
        _city.Text = _air.Place is null ? "Airplanes" : with is not null && there is not null ? "Below the aircraft" : home.Length > 0 ? char.ToUpper(home[0], CultureInfo.CurrentCulture) + home[1..] : home;
        _sky.Text = _air.Searching ? "Finding your location…" : _air.Place is null ? "Demo flights. Set your location to see the real ones." : Weather(there ?? _air.Weather);
        var credits = (Credits + "\n" + (_air.Land is not null ? TrueLand.Credits : !_air.LandComes ? "" : _air.LandFailed ? "Map unavailable. VibeCast will try again" : "Loading map…")).TrimEnd();
        if (_credits.Text != credits) _credits.Text = credits;
        if (Chosen is { } s) About(s); else All();
    }

    private static string Weather(WeatherNow? w) => w is null ? "" : $"{w.Degrees(RegionInfo.CurrentRegion.IsMetric)}  ·  {w.Words}" + (w.Clocks is { } c ? $"  ·  {ThemeView.Now.ToOffset(c):t}" : "");

    private void About(Aircraft s)
    {
        var p = s.Plane;
        var (km, direction) = _air.Away(s);
        var wind = OutsideView.Winds[(int)Math.Round(direction / 45) % 8];
        _over.Text = (_tour ? "Tour  ·  " : "") + (_air.Place is null ? "Demo flight" : km < 8 ? "Overhead" : $"{OutsideView.Far(km)} {wind} of {_air.City}");
        _head.Text = PlaneLook.Name(p);
        _under.Text = PlaneLook.Under(p);
        var later = _air.Later(s);
        Fact(0, "Altitude", OutsideView.High(p.Height(later)));
        Fact(1, "Ground speed", OutsideView.Fast(p.Knots));
        Fact(2, "Heading", $"{PlaneLook.Heading(p.Track)} {OutsideView.Winds[(int)Math.Round(((p.Track % 360) + 360) % 360 / 45) % 8]}");
        Fact(3, "Vertical speed", Math.Abs(p.Climb) < 200 ? "Level" : PlaneLook.Rate(p.Climb));
        // Not every aircraft says what it is, and not every type has a shape of its own here.
        Fact(4, s.Sure ? "Type" : "Shown as", s.Sure ? PlaneLook.Kind(s.Form) : p.Type is null ? "Type not reported" : "Similar type");
        Fact(5, s.Sure ? "Length" : "Length, estimated", RegionInfo.CurrentRegion.IsMetric ? $"{PlaneForms.Of(p).Length:0} m" : $"{PlaneForms.Of(p).Length * 3.28084:0} ft");
        Fact(6, "Registration", p.Registration ?? "Unknown");
        if (s.Route is not { } r) { Fact(7, "Callsign", p.Callsign ?? "Unknown"); return; }
        (_fromCode.Text, _toCode.Text, _fromCity.Text, _toCity.Text) = (r.From.Code, r.To.Code, r.From.City, r.To.City);
        var (gone, left) = (Flights.Km(r.From.Latitude, r.From.Longitude, p.Latitude, p.Longitude), Flights.Km(p.Latitude, p.Longitude, r.To.Latitude, r.To.Longitude));
        Fact(7, "Flown", OutsideView.Far(gone));
        _arc.Show(gone / Math.Max(1, gone + left), Liveries.Accent(s.Livery));
        var time = p.Knots > 80 ? TimeSpan.FromHours(left / (p.Knots * Plane.KmPerNauticalMile)) : TimeSpan.Zero;
        _left.Text = OutsideView.Far(left) + " to go" + (time.TotalMinutes < 1 ? "" : $"  ·  about {(time.TotalHours >= 1 ? $"{(int)time.TotalHours} h " : "")}{time.Minutes} min");
    }

    private void All()
    {
        _over.Text = _air.Place is null ? "Demo" : "Live";
        var many = _air.All.Where(s => !s.Gone).ToList();
        if (_air.Place is null) (_head.Text, _under.Text) = ("Airplanes", _air.Searching ? "Finding your location…" : "Press OK to set your location.");
        else if (_air.Answered) (_head.Text, _under.Text) = (_air.Count == 1 ? "1 aircraft" : $"{_air.Count} aircraft", $"In the air within {OutsideView.Far(_air.Range)}");
        else (_head.Text, _under.Text) = ("Airplanes", _air.FlightsUnavailable ? "Flight data unavailable" : "Looking for flights…");
        if (_air.Place is null) _under.Text = InHand.Say(_under.Text);
        string Best(Func<Aircraft, double> by, Func<Aircraft, string> say) => many.Count == 0 ? "–" : say(many.MaxBy(by)!);
        Fact(0, "Highest", Best(s => s.Plane.Feet, s => OutsideView.High(s.Plane.Feet)));
        Fact(1, "Fastest", Best(s => s.Plane.Knots, s => OutsideView.Fast(s.Plane.Knots)));
        Fact(2, "Nearest", Best(s => -_air.Away(s).Km, s => OutsideView.Far(_air.Away(s).Km)));
        if (_air.Place is null) Fact(3, "Aircraft", many.Count.ToString(CultureInfo.CurrentCulture));
        else Fact(3, "Airlines", many.Select(s => s.Plane.Airline).OfType<string>().Distinct().Count().ToString(CultureInfo.CurrentCulture));
    }

    // ---- From where one looks ----

    private readonly StackPanel _viewsRow = new() { Orientation = Orientation.Horizontal };
    private readonly List<(Border Box, TextBlock Text)> _viewChips = [];
    private Border _viewsBox = null!;

    private Border BuildViews()
    {
        foreach (var (view, name) in Views)
        {
            var text = PlaneLook.Word(name, 20, bold: true);
            var chip = new Border { CornerRadius = new CornerRadius(19), Padding = new Thickness(18, 5, 18, 7), Child = text, Cursor = Cursors.Hand, Background = Brushes.Transparent };
            chip.MouseLeftButtonDown += (_, e) => e.Handled = true;
            chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; Wake(); StopTour(); SetView(view); };
            _viewChips.Add((chip, text));
            _viewsRow.Children.Add(chip);
        }
        _viewsBox = new Border { Background = PlaneLook.Glass, BorderBrush = PlaneLook.Rim, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(25), Padding = new Thickness(5), Child = _viewsRow, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, Side, StripBottom + FlightCard.High + 44) };
        return _viewsBox;
    }

    private void ShowViews()
    {
        _viewsBox.Visibility = Chosen is null ? Visibility.Collapsed : Visibility.Visible;
        for (var i = 0; i < Views.Length; i++)
        {
            var on = Views[i].View == _chosen;
            (_viewChips[i].Box.Background, _viewChips[i].Text.Foreground) = (on ? Ui.Text : Brushes.Transparent, on ? PlaneLook.Of(Color.FromRgb(0x10, 0x14, 0x1A)) : Ui.Text);
        }
        Hint();
    }

    // ---- What the buttons do ----

    private readonly Border _hints = new();

    private void Hint()
    {
        if (_closed) return;
        var all = Chosen is null;
        if (InHand.With == Hand.Controller)
        {
            var ok = _air.Place is null && all ? "Set location" : all ? "Follow" : _more ? "Fewer details" : "Details";
            _hints.Child = PadGlyph.Row(InHand.Pad, 28, [([PadButton.Left, PadButton.Right], "Flight"), ([PadButton.Up, PadButton.Down], all ? "Zoom" : "View"), ([PadButton.South], ok), ([PadButton.West], _tour ? "Stop tour" : "Tour"), ([PadButton.LeftTrigger, PadButton.RightTrigger], "Zoom")]);
            return;
        }
        if (InHand.With == Hand.Remote)
        {
            var ok = _air.Place is null && all ? "Set location" : all ? "Follow" : _more ? "Fewer details" : "Details";
            _hints.Child = RemoteGlyph.Row(28, [([Nav.Left, Nav.Right], "Flight"), ([Nav.Up, Nav.Down], all ? "Zoom" : "View"), ([Nav.Select], ok), ([Nav.PlayPause], _tour ? "Stop tour" : "Tour")]);
            return;
        }
        string[] words = InHand.With == Hand.Mouse ? ["Drag to look around", "Scroll to zoom", "Click an aircraft to follow it"]
            : ["←  →  Flight", all ? "↑  ↓  Zoom" : "↑  ↓  View", $"{InHand.Name(Nav.Select) ?? "OK"}  {(_air.Place is null && all ? "Set location" : all ? "Follow" : _more ? "Fewer details" : "Details")}", $"T  {(_tour ? "Stop tour" : "Tour")}"];
        _hints.Child = PlaneLook.Word(string.Join("        ", words.Select(w => w.Trim())), 19, PlaneLook.Soft);
    }

    /// <summary>The first time on a PC the picture takes some seconds.</summary>
    private readonly TextBlock _loading = new() { Text = "Loading…", FontSize = 26, FontFamily = Ui.Font, Foreground = PlaneLook.Soft, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };

    /// <summary>What the menu offers while this page is in front.</summary>
    public IEnumerable<MenuItem> Items()
    {
        yield return new(_tour ? "Stop tour" : "Start tour", () => { Wake(); if (_tour) SetTour(false); else { SetTour(true); Next(); } }) { Icon = _tour ? MenuIcons.Stop : MenuIcons.Play, Help = "Flies from one aircraft to the next by itself." };
        yield return new("Labels", () => Names = !Names, Then.Stay) { Icon = MenuIcons.About, On = () => Names, Help = "Names beside the aircraft in the sky." };
        yield return new("Location", _host.Place) { Icon = PlaceScreen.Icon, Value = () => _air.Says, Help = "Shows the flights and the weather there. Only the area, to about 10 km, is sent." };
    }

    /// <summary>For checks, and for pictures without a window: goes to this one at once.</summary>
    internal void Show(int index, PlaneView view, bool more)
    {
        _chosen = view;
        Focus(Math.Min(index, _cards.Count - 1), false);
        Follow(true);
        More(more);
    }
#if DEBUG
    internal System.Windows.Media.Imaging.BitmapSource Drawn() => _view.Drawn();
    internal string Describe() => $"airplanes: {_cards.Count - 1} flights, {(Chosen?.Plane.Callsign ?? "all")} {_chosen}, tour {_tour}, idle {_idle}, more {_more}, at {_drawnAt:0}, {_view.Describe()}";
#endif
}
