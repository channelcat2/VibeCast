using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What a theme shows of the real world, for <see cref="ThemeView"/>. Both come one after the other for each picture.</summary>
internal interface IOutside
{
    RoughPlace? Place { get; }
    /// <summary>The weather, and where the camera is.</summary>
    /// <param name="free">How much of the page is out of the way.</param>
    void Fill(ref ThemeMoment m, double gone, double free);
    /// <summary>The planes. Says how many things there are to draw.</summary>
    int Fill(Vector4[] things, double t, double free);
    /// <summary>The one that the camera is with.</summary>
    Aircraft? Focus { get; }
    /// <summary>The land as it is there, how many kilometres one measure of the picture is, and whether the land is still to come.</summary>
    (TrueLand? Land, float Unit, bool Comes) Below { get; }
    /// <summary>How evenly its camera moved, for the log.</summary>
    string? Said() => null;
}

/// <summary>What the home page says about the weather and the flights of <see cref="Airspace"/>, and how the camera of Airplanes moves behind it.</summary>
internal sealed class OutsideView : IOutside
{
    private bool _open;
    private HomeTheme _theme = HomeTheme.Classic;

    public Airspace Air { get; }
    /// <summary>At the upper right of the page: the weather, or how many aircraft there are, and now and then one of them.</summary>
    public FrameworkElement Card { get; }
    /// <summary>The names beside the planes.</summary>
    public Canvas Names { get; } = new() { IsHitTestVisible = false, ClipToBounds = true };

    public OutsideView(Airspace air)
    {
        Air = air;
        Card = BuildCard();
        for (var i = 0; i < _names.Length; i++) Names.Children.Add((_names[i] = new Name()).Box);
        Air.Changed += () => { if (!_looks) return; if (_theme.Id == "planes") Tell(); Say(); };
        Air.Moved += () => { _seen.Clear(); _story = null; if (!_lent) _director.Go(null, PlaneView.Chase); Turn(false); };
    }

    public RoughPlace? Place => Air.Place;
    private static bool Metric => RegionInfo.CurrentRegion.IsMetric;
    private bool _looks;

    /// <summary>What the page shows now.</summary>
    /// <param name="moves">Whether the theme moves. While it rests nobody is asked.</param>
    /// <param name="open">Whether the page is there and not something over it.</param>
    public void Look(HomeTheme theme, bool moves, bool open)
    {
        (_theme, _open) = (theme, open && theme.Outside);
        _looks = moves && theme.Outside;
        Ui.Animate(Card, UIElement.OpacityProperty, _open ? 1 : 0, 300);
        if (theme.Id != "planes") Clear();
        Air.Look(this, _looks, theme.Id == "planes");
    }

    // ---- The picture ----

    /// <summary>
    /// The page Airplanes has the camera, or gives it back. It goes on from where it is, also when it comes back: with the same aircraft as before.
    /// </summary>
    public PlaneDirector Lend()
    {
        _lent = true;
        _story = null;
        Turn(false);
        foreach (var n in _names) if (n.Of is not null) { n.Of = null; Ui.Animate(n.Box, UIElement.OpacityProperty, 0, 200); }
        return _director;
    }
    public void Return()
    {
        if (!_lent) return;
        _lent = false;
        (_fromSpot, _fromBig, _back) = (_director.Spot, _director.Big, 1);
        if (_director.View == PlaneView.Cockpit) _director.Go(_director.Target, PlaneView.Chase); else _director.Rest();
        (_until, _next) = (DateTime.UtcNow + TimeSpan.FromSeconds(With / 2), DateTime.UtcNow + TimeSpan.FromSeconds(Without));
    }
    private bool _lent;
    private Vector2 _fromSpot;
    private float _fromBig, _back;

    public Aircraft? Focus => _director.Target;
    public (TrueLand? Land, float Unit, bool Comes) Below => (Air.Land, Air.Unit, Air.LandComes);
    public string? Said() => _director.Said();
    private readonly PlaneDirector _director = new() { Far = PlaneCamera.Over };

    /// <summary>The weather goes into the picture, and the camera.</summary>
    public void Fill(ref ThemeMoment m, double gone, double free)
    {
        if (_theme.Id != "planes") { Air.Fill(ref m, gone); return; }
        Air.Move(gone);
        // In the strip above the tiles, and in the middle once these are gone.
        var f = (float)free;
        _director.Spot = Vector2.Lerp(new(0.03f, 0.185f), new(0, 0.46f), f);
        _director.Big = float.Lerp(0.125f, 0.26f, f);
        if (_back > 0)
        {
            _back = Math.Max(0, _back - (float)gone / 1.1f);
            var u = _back * _back * (3 - 2 * _back);
            (_director.Spot, _director.Big) = (Vector2.Lerp(_director.Spot, _fromSpot, u), float.Lerp(_director.Big, _fromBig, u));
        }
        (_director.Unit, _director.Over) = (Air.Unit, Air);
        _director.Step(m.Time.X, gone, f).Into(ref m);
        Air.Fill(ref m, gone, _director.Target, -Drift(_director, gone), _director.Near);
    }

    /// <summary>Clouds come towards a plane faster than they would, for it is much too large for the land below it.</summary>
    internal static Vector2 Drift(PlaneDirector d, double gone) => d.Target is { } s ? new Vector2(s.Way.X, s.Way.Z) * (float)(gone * 0.07 * d.Near) : default;

    /// <summary>The planes with their trails.</summary>
    public int Fill(Vector4[] things, double t, double free)
    {
        var cam = _director.Now;
        var named = _open && _story is null && _director.Near < 0.05f ? Air.All.Where(s => s.Plane.Callsign is not null && s.Seen > 0.6f && cam.Spot(s.P) is { } q && Free(q)).OrderBy(s => Vector3.DistanceSquared(s.P, cam.Eye)).Take(_names.Length).ToList() : [];
        var count = PlaneScene.Fill(things, Air, _director, t, (s, p) =>
        {
            // They step back behind the words of the page.
            if (!_open || s == _director.Target || cam.Spot(p) is not { } q) return new(1, named.Contains(s));
            var words = Math.Min(Soft(q.X, Math.Min((float)Middle, 0.889f) - 0.40f), 1 - Soft(q.Y, 0.23f));
            return new(1 - 0.75f * words, named.Contains(s));
        });
        PlaceNames(cam, named.Select(s => (s, s.P)).ToList());
        return count;
    }
    /// <summary>From 0 to 1 as it passes an edge.</summary>
    private static float Soft(float x, float edge) { var u = Math.Clamp((x - edge) / 0.05f, 0, 1); return u * u * (3 - 2 * u); }

    // ---- Their names ----

    private sealed class Name
    {
        public readonly TextBlock One = Ui.Label("", 19, bold: true), Two = Ui.Label("", 16, Showcase.Soft);
        public readonly StackPanel Box;
        public readonly TranslateTransform Move = new();
        public Aircraft? Of;
        public Name()
        {
            Box = Ui.Stack(One, Two);
            (Box.RenderTransform, Box.Opacity) = (Move, 0);
            One.TextWrapping = Two.TextWrapping = TextWrapping.NoWrap;
        }
    }
    private readonly Name[] _names = new Name[4];

    /// <summary>Between the title and the card there is room for names, above the tiles.</summary>
    private bool Free(Vector2 q) => q.X is > -0.30f and < 0.36f && q.Y is > 0.112f and < 0.235f;

    private void PlaceNames(PlaneCamera cam, List<(Aircraft S, Vector3 P)> all)
    {
        foreach (var n in _names)
        {
            var i = n.Of is null ? -1 : all.FindIndex(a => a.S == n.Of);
            if (i < 0) { if (n.Of is not null) { n.Of = null; Ui.Animate(n.Box, UIElement.OpacityProperty, 0, 300); } continue; }
            Put(n, all[i].P);
            all.RemoveAt(i);
        }
        foreach (var (s, p) in all)
        {
            if (_names.FirstOrDefault(n => n.Of is null && n.Box.Opacity < 0.02) is not { } n) break;
            if (cam.Spot(p) is not { } q) continue;
            if (_names.Any(o => o.Of is not null && Math.Abs(o.Move.X / Names.ActualHeight - (q.X + Middle)) < 0.17 && Math.Abs(o.Move.Y / Names.ActualHeight - q.Y) < 0.05)) continue; // Two names in one place can't be read.
            n.Of = s;
            n.One.Text = s.Plane.Callsign;
            n.Two.Text = $"{s.Plane.TypeName} · {High(s.Plane.Feet)}".TrimStart(' ', '·');
            Put(n, p);
            Ui.Animate(n.Box, UIElement.OpacityProperty, 0.92, 500);
        }
        void Put(Name n, Vector3 p)
        {
            if (cam.Spot(p) is not { } q) return;
            (n.Move.X, n.Move.Y) = ((q.X + Middle) * Names.ActualHeight + 26, q.Y * Names.ActualHeight - 22);
        }
    }
    private double Middle => Names.ActualHeight > 0 ? Names.ActualWidth / Names.ActualHeight / 2 : 0.89;

    internal static string High(double feet) => Metric ? $"{Math.Round(feet * 0.3048 / 100) * 100:N0} m" : $"{Math.Round(feet / 100) * 100:N0} ft";
    internal static string Fast(double knots) => Metric ? $"{knots * 1.852:0} km/h" : $"{knots * 1.15078:0} mph";
    internal static string Far(double km) => Metric ? $"{km:0} km" : $"{km * 0.621371:0} mi";
    internal static readonly string[] Winds = ["north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest"];

    // ---- The camera flies along with one of them ----

    private readonly HashSet<string> _seen = [];
    private Aircraft? _story;
    private DateTime _until, _next = DateTime.UtcNow + TimeSpan.FromSeconds(9);
    private bool _choosing;
    private int _turnOf;
    /// <summary>How long it stays with one, and how long it shows all of them after that, in seconds.</summary>
    private const double With = 34, Without = 13;
    private static readonly PlaneView[] Views = [PlaneView.Chase, PlaneView.Side, PlaneView.Front, PlaneView.Chase, PlaneView.Top, PlaneView.Side, PlaneView.Below];

    /// <summary>Again and again it follows one that nobody has read about yet, the nearest first, and the card tells about it.</summary>
    private async void Tell()
    {
        if (_lent) return;
        var now = DateTime.UtcNow;
        if (_director.Target is not null)
        {
            if (now < _until && _open) return;
            Rest();
            return;
        }
        if (_choosing || !_open || now < _next || Place is not null && !Air.Answered) return;
        // In the clouds there would be nothing to see, and far out the mountains are in the way.
        bool Clear(Aircraft s) => s.P.Y > 2.0f && s.P.X * s.P.X + s.P.Z * s.P.Z < 130;
        var next = Air.All.Where(s => !s.Gone && s.Seen > 0.9f && (Place is null || s.Plane.Callsign is not null) && !_seen.Contains(s.Plane.Hex))
            .OrderBy(s => (Air.Away(s).Km + 5) * (s.Plane.Airline is null && !s.Plane.Military ? 2 : 1) * (Clear(s) ? 1 : 4)).FirstOrDefault();
        if (next is null) { _seen.Clear(); _next = now + TimeSpan.FromSeconds(20); return; }
        _choosing = true;
        FlightRoute? route;
        try { route = await Air.RouteOf(next); }
        finally { _choosing = false; }
        if (_lent || !_open || !_looks || next.Gone) return;
        _seen.Add(next.Plane.Hex);
        _until = DateTime.UtcNow + TimeSpan.FromSeconds(With);
        _director.Go(next, Views[_turnOf++ % Views.Length]);
        if (Place is null) return; // Nobody flies those, so there is nothing to tell.
        var p = next.Plane;
        var (km, direction) = Air.Away(next);
        _over.Text = (km < 8 ? "Overhead" : $"{Far(km)} {Winds[(int)Math.Round(direction / 45) % 8]} of {City}").ToUpper(CultureInfo.CurrentCulture);
        _head.Text = p.Airline ?? (p.Military ? "Military aircraft" : p.TypeName ?? p.Callsign);
        _line.Text = string.Join("  ·  ", new[] { p.Callsign, p.Airline is null && !p.Military ? null : p.TypeName }.OfType<string>());
        _way.Text = route is { } r ? $"{r.From.City}  →  {r.To.City}" : "";
        _way.Visibility = route is null ? Visibility.Collapsed : Visibility.Visible;
        _facts.Text = $"{High(p.Feet)}  ·  {Fast(p.Knots)}{(p.Climb > 400 ? "  ·  climbing" : p.Climb < -400 ? "  ·  descending" : "")}";
        _story = next;
        Turn(true);
    }

    /// <summary>Back to all of them.</summary>
    private void Rest()
    {
        _director.Go(null, PlaneView.Chase);
        _next = DateTime.UtcNow + TimeSpan.FromSeconds(Without);
        if (_story is null) return;
        _story = null;
        Turn(false);
    }

    private void Clear()
    {
        if (_director.Target is not null) Rest();
        foreach (var n in _names) if (n.Of is not null) { n.Of = null; Ui.Animate(n.Box, UIElement.OpacityProperty, 0, 200); }
    }

    // ---- The card ----

    private readonly TextBlock _big = Ui.Label("", 52, bold: true), _said = Ui.Label("", 24), _where = Ui.Label("", 20, Showcase.Soft), _source = Ui.Label("", 15, Showcase.Soft);
    private readonly TextBlock _over = Ui.Label("", 17, Ui.Accent, true), _head = Ui.Label("", 34, bold: true), _line = Ui.Label("", 21, Showcase.Soft), _way = Ui.Label("", 25, bold: true), _facts = Ui.Label("", 21, Showcase.Soft);
    private StackPanel _steady = null!, _about = null!;
    private string City => Air.City;

    private Grid BuildCard()
    {
        _said.TextWrapping = _where.TextWrapping = _source.TextWrapping = _over.TextWrapping = _head.TextWrapping = _line.TextWrapping = _way.TextWrapping = _facts.TextWrapping = TextWrapping.NoWrap;
        var words = Ui.Stack(_said, _where, _source.Margin(0, 4, 0, 0));
        words.VerticalAlignment = _big.VerticalAlignment = VerticalAlignment.Center;
        _steady = new StackPanel { Orientation = Orientation.Horizontal, Children = { _big.Margin(0, 0, 18, 6), words }, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        _about = Ui.Stack(_over, _head.Margin(0, 2, 0, 0), _line, _way.Margin(0, 6, 0, 0), _facts);
        (_about.HorizontalAlignment, _about.VerticalAlignment, _about.Opacity) = (HorizontalAlignment.Right, VerticalAlignment.Top, 0);
        var shadow = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Opacity = 0.75, Color = Colors.Black };
        shadow.Freeze();
        (_steady.Effect, _about.Effect) = (shadow, shadow);
        return new Grid { Children = { _steady, _about }, IsHitTestVisible = false, Margin = new Thickness(0, 116, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Opacity = 0 };
    }

    /// <summary>The card changes between what is always there and the one that comes past.</summary>
    private void Turn(bool about)
    {
        Ui.Animate(_steady, UIElement.OpacityProperty, about ? 0 : 1, 350);
        Ui.Animate(_about, UIElement.OpacityProperty, about ? 1 : 0, 450);
    }

    private void Say()
    {
        if (!_theme.Outside) return;
        if (Place is null)
        {
            (_big.Text, _said.Text, _where.Text, _source.Text) = ("", Air.Searching ? "Finding your location…" : "No location set", Air.Searching ? "" : "Settings > Apps > Location", "");
            return;
        }
        if (_theme.Id == "weather")
        {
            (_big.Text, _said.Text, _where.Text, _source.Text) = Air.Weather is { } w ? (w.Degrees(Metric), w.Words, City, "Weather data by Open-Meteo.com") : ("", "", Air.WeatherFailed == 0 ? "" : "Weather unavailable", "");
            return;
        }
        (_big.Text, _said.Text, _where.Text, _source.Text) = Air.Answered
            ? (Air.Count.ToString(CultureInfo.CurrentCulture), "aircraft in the air", $"Within {Far(Air.Range)} of {City}", "Flights by adsb.lol, weather by Open-Meteo.com" + (Air.Land is not null ? ", land by EOX, NASA" : !Air.LandComes ? "" : Air.LandFailed ? ". Map unavailable" : ". Loading map…"))
            : ("", "", Air.FlightsUnavailable ? "Flight data unavailable" : "", "");
    }

#if DEBUG
    internal string Describe() => $"{Air.Describe()}, card {(_story?.Plane.Callsign ?? "steady")}, follows {_director.Target?.Plane.Hex ?? "nobody"} {_director.View}";
#endif
}
