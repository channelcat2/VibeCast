using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Numerics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using VibeCast.Core;
using Plane = VibeCast.Core.Plane;

namespace VibeCast;

/// <summary>
/// What is outside, for the themes that show it: the weather at the chosen place and the aircraft around it. It asks only while such a theme moves on the
/// screen and a place was chosen. Without one it makes up a friendly day with a few planes.
/// </summary>
internal sealed class OutsideView
{
    private static readonly TimeSpan WeatherLasts = TimeSpan.FromMinutes(15), WeatherOld = TimeSpan.FromHours(2);
    /// <summary>How far to look, in nautical miles. Where few planes fly it looks further.</summary>
    private static readonly int[] Ranges = [40, 80, 160];
    /// <summary>The edge of what is looked at, in the measure of the picture.</summary>
    private const float Edge = 12;
    /// <summary>What a kilometre of height is in it. More than one along the land, or all would seem to creep over the ground.</summary>
    private const float HighUp = 0.44f;

    private readonly Settings _settings;
    private readonly System.Windows.Threading.DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private RoughPlace? _of;
    private bool _open;
    private HomeTheme _theme = HomeTheme.Classic;

    private WeatherNow? _weather;
    private DateTime _askWeather, _askFlights, _askRoutes, _weatherAt, _flightsAt;
    private int _weatherFailed, _flightsFailed, _routesFailed;
    private TimeSpan _pause = TimeSpan.FromMinutes(1);
    private static TimeSpan Wait(int failures) => OpenMeteo.Wait(failures, Random.Shared.NextDouble());
    private bool _askingWeather, _askingFlights;
    private Vector4 _sky = new(0.35f, 0, 0, 0);
    private float _wind = 0.2f, _thunder, _turned, _lying;
    private bool _eased;

    /// <summary>At the upper right of the page: the weather, or how many aircraft there are, and now and then one of them.</summary>
    public FrameworkElement Card { get; }
    /// <summary>The names beside the planes.</summary>
    public Canvas Names { get; } = new() { IsHitTestVisible = false, ClipToBounds = true };

    public OutsideView(Settings settings)
    {
        _settings = settings;
        Card = BuildCard();
        for (var i = 0; i < _names.Length; i++) Names.Children.Add((_names[i] = new Name()).Box);
        _tick.Tick += (_, _) => Tick();
    }

    public RoughPlace? Place => _settings.Place;
    private static bool Metric => RegionInfo.CurrentRegion.IsMetric;

    /// <summary>What the page shows now.</summary>
    /// <param name="moves">Whether the theme moves. While it rests nobody is asked.</param>
    /// <param name="open">Whether the page is there and not something over it.</param>
    public void Look(HomeTheme theme, bool moves, bool open)
    {
        (_theme, _open) = (theme, open && theme.Outside);
        var on = moves && theme.Outside;
        Ui.Animate(Card, UIElement.OpacityProperty, _open ? 1 : 0, 300);
        if (theme.Id != "planes") Clear();
        if (on == _tick.IsEnabled) return;
        _tick.IsEnabled = on;
        if (on) Tick();
    }

    private void Tick()
    {
        if (Place != _of)
        {
            _of = Place;
            (_weather, _askWeather, _askFlights, _range, _answered, _weatherFailed, _flightsFailed) = (null, default, default, 0, false, 0, 0);
            _planes.Clear();
            _seen.Clear();
            _story = null;
        }
        if (_of is { } at)
        {
            var now = DateTime.UtcNow;
            // What is too old is not shown as if it were true now.
            if (_weather is not null && now - _weatherAt > WeatherOld) _weather = null;
            if (_answered && now - _flightsAt > _pause + TimeSpan.FromMinutes(3)) _answered = false;
            if (now >= _askWeather && !_askingWeather) AskWeather(at);
            if (_theme.Id == "planes" && now >= _askFlights && !_askingFlights) AskFlights(at);
        }
        else if (_theme.Id == "planes" && _planes.Count == 0) Invent();
        if (_theme.Id == "planes") Tell();
        Say();
    }

    private static bool IsTrouble(Exception e) => e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or IOException or FormatException;

    private async void AskWeather(RoughPlace at)
    {
        _askingWeather = true;
        try
        {
            var w = await FromOutside("weather.json", WeatherNow.Read) ?? await OpenMeteo.Weather(at);
            if (at != Place) return;
            _weather = w;
            (_weatherAt, _weatherFailed) = (DateTime.UtcNow, 0);
            _askWeather = _weatherAt + WeatherLasts;
            Say();
        }
        catch (Exception e) when (IsTrouble(e)) { _askWeather = DateTime.UtcNow + Wait(++_weatherFailed); }
        finally { _askingWeather = false; }
    }

    /// <summary>For checks and pictures: answers out of a folder, so that nobody is asked.</summary>
    private static async Task<T?> FromOutside<T>(string file, Func<JsonElement, T?> read) where T : class
    {
#if DEBUG
        if (Environment.GetEnvironmentVariable("VIBECAST_OUTSIDE") is { Length: > 0 } folder)
        {
            using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(folder, file)));
            return read(doc.RootElement);
        }
#endif
        return await Task.FromResult<T?>(null);
    }

    /// <summary>The weather goes into the picture. A new one comes slowly, as outside.</summary>
    public void Fill(ref ThemeMoment m, double gone)
    {
        var w = _weather ?? WeatherNow.Friendly;
        var south = Place is { Latitude: < 0 };
        var near = _eased ? (float)(1 - Math.Exp(-gone * 0.6)) : 1;
        _eased = _weather is not null || Place is null || _eased;
        _sky = Vector4.Lerp(_sky, new((float)w.Clouds, (float)w.Rain, (float)w.Snow, (float)w.Fog), near);
        _wind += ((float)w.Across(south) - _wind) * near;
        _thunder += ((float)w.Thunder - _thunder) * near;
        _lying += ((float)w.Lying - _lying) * near;
        _turned = (float)((_turned + gone * (0.15 + 2.6 * w.Wind)) % (Math.PI * 2000));
        m.Weather = _sky;
        m.Wind = new(_wind, _thunder, _turned, (float)w.Wind);
        m.Holiday.Y = _lying;
    }

    // ---- Planes ----

    /// <summary>One in the picture.</summary>
    private sealed class Shown
    {
        public required Plane Plane;
        public DateTime At;
        public Vector2 Off; // How far it still is from where the last answer has it, in kilometres.
        public float Seen;
        public bool Gone;
        public float Bank, Track;
        public bool Turned;
    }
    private readonly Dictionary<string, Shown> _planes = [];
    private readonly HashSet<string> _seen = [];
    private int _range, _count;
    private bool _answered;
    private float Unit => (float)(Ranges[_range] * Plane.KmPerNauticalMile) / Edge; // Kilometres in one measure of the picture.
    private static readonly RoughPlace Nowhere = new("", 45, 0);

    private async void AskFlights(RoughPlace at)
    {
        _askingFlights = true;
        try
        {
            var range = _range;
            int? left = null;
            if (await FromOutside("flights.json", Flights.Read) is not { } all) (all, left) = await Flights.Around(at, Ranges[range]);
            if (at != Place) return;
            (_flightsAt, _flightsFailed, _pause) = (DateTime.UtcNow, 0, Flights.Pause(left));
            _count = all.Count;
            // Further where few fly, and closer again where there are many.
            if (all.Count < 12 && range < Ranges.Length - 1) { _range++; _askFlights = DateTime.UtcNow + TimeSpan.FromSeconds(2); }
            else
            {
                _askFlights = DateTime.UtcNow + _pause;
                if (all.Count > 150 && range > 0) _range--;
            }
            _answered = true;
            Take(all.OrderBy(p => p.From(at, 0) is var (e, n) ? e * e + n * n : 0).Take(44), at);
            Say();
        }
        catch (FlightsBusy e) { (_askFlights, _pause) = (DateTime.UtcNow + e.Wait, e.Wait < TimeSpan.FromMinutes(15) ? e.Wait : TimeSpan.FromMinutes(15)); }
        catch (Exception e) when (IsTrouble(e)) { _askFlights = DateTime.UtcNow + Wait(++_flightsFailed); }
        finally { _askingFlights = false; }
    }

    private void Take(IEnumerable<Plane> all, RoughPlace at)
    {
        var now = DateTime.UtcNow;
        var there = new HashSet<string>();
        foreach (var p in all)
        {
            there.Add(p.Hex);
            if (_planes.TryGetValue(p.Hex, out var s))
            {
                var (was, own) = (s.Plane.From(at, (now - s.At).TotalSeconds), p.From(at, 0));
                s.Off += new Vector2((float)(was.East - own.East), (float)(was.North - own.North));
                (s.Plane, s.At, s.Gone) = (p, now, false);
            }
            else _planes[p.Hex] = new() { Plane = p, At = now };
        }
        foreach (var (hex, s) in _planes) if (!there.Contains(hex)) s.Gone = true;
    }

    /// <summary>A few that nobody flies, for whoever only looks at the theme.</summary>
    private void Invent()
    {
        var chance = new Random(11);
        var all = new List<Plane>();
        for (var i = 0; i < 16; i++)
        {
            var kind = i % 8 == 3 ? PlaneKind.Small : i % 8 == 6 ? PlaneKind.Helicopter : i % 5 == 0 ? PlaneKind.Large : PlaneKind.Airliner;
            var low = kind is PlaneKind.Small or PlaneKind.Helicopter;
            all.Add(new($"~{i}", null, null, kind, 45 + (chance.NextDouble() - 0.5) * 1.1, (chance.NextDouble() - 0.5) * 1.5, low ? 3500 : 14000 + chance.NextDouble() * 23000, low ? 110 : 430, chance.NextDouble() * 360, 0, 0, false));
        }
        _count = 0;
        Take(all, Nowhere);
    }

    // The camera, the same as in planes.hlsl.
    private static (Vector3 Eye, Vector3 Ahead, Vector3 Right, Vector3 Up) Camera(double t, float free)
    {
        var a = (float)(0.10 * Math.Sin(t * 0.021));
        var eye = new Vector3(13 * MathF.Sin(a), float.Lerp(2.7f, 5.6f, free), -13 * MathF.Cos(a));
        var ahead = Vector3.Normalize(new Vector3(-MathF.Sin(a), -float.Lerp(0.185f, 0.200f, free), MathF.Cos(a)));
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, ahead));
        return (eye, ahead, right, Vector3.Cross(ahead, right));
    }

    /// <summary>The planes with their trails, those far away first. Says how many things there are to draw.</summary>
    public int Fill(Vector4[] things, double t, double gone, double free)
    {
        var count = 0;
        void Add(Vector4 a, Vector4 b, Vector4 c, Vector4 d)
        {
            if (count == ThemePainter.MostThings) return;
            (things[count * 4], things[count * 4 + 1], things[count * 4 + 2], things[count * 4 + 3]) = (a, b, c, d);
            count++;
        }
        var cam = Camera(t, (float)free);
        var at = Place ?? Nowhere;
        var now = DateTime.UtcNow;
        var ease = (float)gone;
        var there = new List<(Shown S, Vector3 P, float Far)>(_planes.Count);
        foreach (var (hex, s) in _planes.ToList())
        {
            var later = (now - s.At).TotalSeconds;
            // Somebody nobody hears of any more flies on for a while, and not for ever.
            if (later > _pause.TotalSeconds + 90 && Place is not null) s.Gone = true;
            s.Seen = Math.Clamp(s.Seen + (s.Gone ? -ease / 1.5f : ease / 1.2f), 0, 1);
            if (s.Gone && s.Seen == 0) { _planes.Remove(hex); continue; }
            s.Off *= MathF.Exp(-ease * 0.5f);
            var (east, north) = s.Plane.From(at, later);
            var p = new Vector3((float)(east + s.Off.X) / Unit, 0.15f + (float)s.Plane.Height(later) * 0.0003048f * HighUp, (float)(north + s.Off.Y) / Unit);
            if (Place is null && p.X * p.X + p.Z * p.Z > 200) { s.Plane = s.Plane with { Track = s.Plane.Track + 180 + 40 }; s.Plane = Moved(s.Plane, east, north); s.At = now; s.Seen = 0; continue; }
            // Banks while it turns.
            if (!s.Turned) (s.Track, s.Turned) = ((float)s.Plane.Track, true);
            var turn = (float)Math.IEEERemainder(s.Plane.Track - s.Track, 360);
            s.Track += turn * (1 - MathF.Exp(-ease * 0.9f));
            s.Bank += (Math.Clamp(turn * 0.02f, -0.5f, 0.5f) - s.Bank) * (1 - MathF.Exp(-ease * 2));
            there.Add((s, p, Vector3.Dot(p - cam.Eye, cam.Ahead)));
        }
        there.Sort((a, b) => b.Far.CompareTo(a.Far));
        var named = _open && _story is null ? there.Where(x => x.S.Plane.Callsign is not null && x.S.Seen > 0.6f && Spot(cam, x.P) is var q && Free(q)).OrderBy(x => x.Far).Take(_names.Length).ToList() : [];
        foreach (var (s, p, far) in there)
        {
            if (far < 1) continue;
            // They step back behind the words of the page.
            var q = Spot(cam, p);
            var words = Math.Min(Soft(q.X, Math.Min((float)Middle, 0.889f) - 0.40f), 1 - Soft(q.Y, 0.23f)) * (_open ? 1 : 0);
            var seen = s.Seen * (1 - 0.75f * words);
            var heading = s.Track * MathF.PI / 180;
            var way = new Vector3(MathF.Sin(heading), 0, MathF.Cos(heading));
            var small = s.Plane.Kind is PlaneKind.Small or PlaneKind.Helicopter or PlaneKind.Glider;
            var size = s.Plane.Kind switch { PlaneKind.Large => 0.52f, PlaneKind.Airliner => 0.42f, _ => 0.30f };
            var colour = Colour(s.Plane);
            var high = Math.Clamp(((float)s.Plane.Feet - 20000) / 10000, 0, 1);
            var tail = p - way * size * 0.9f;
            if (!small) Add(new(tail, 0.022f + 0.03f * high), new(tail - way * (float)(s.Plane.Knots / 430) * (1.2f + 2.6f * high), 0), new(0.9f, 0.95f, 1, 0.22f + 0.5f * high), new(0, seen, 0, 1));
            if (named.Any(n => n.S == s)) Add(new(p, 0.012f), new(p.X, 0, p.Z, 0), new(0.55f, 0.85f, 1, 0.55f), new(0, s.Seen, 0, 2));
            Add(new(p, size), new(heading, Math.Clamp((float)s.Plane.Climb / 9000, -0.25f, 0.25f), s.Bank, Form(s.Plane)), new(colour, 0), new(0, seen, s.Plane.Hex.Sum(c => c) % 17 * 0.13f, 0));
        }
        FlyBy(Add, cam, gone);
        PlaceNames(cam, named.Select(n => (n.S, n.P)).ToList());
        return count;
    }
    /// <summary>From 0 to 1 as it passes an edge.</summary>
    private static float Soft(float x, float edge) { var u = Math.Clamp((x - edge) / 0.05f, 0, 1); return u * u * (3 - 2 * u); }
    /// <summary>What the picture draws: only a few large ones have four engines.</summary>
    private static float Form(Plane p) => p.Kind is PlaneKind.Large or PlaneKind.Airliner ? p.Type is "A388" or "B744" or "B748" or "A343" or "A346" or "A342" or "A345" or "C17" or "A124" or "B742" ? 1 : 0 : (float)p.Kind;
    private static Plane Moved(Plane p, double east, double north) => p with { Latitude = 45 + north / 110.57 * 0.93, Longitude = east / (111.32 * Math.Cos(Math.PI / 4)) * 0.93 };

    /// <summary>The colour of the tail, always the same for an airline.</summary>
    private static Vector3 Colour(Plane p)
    {
        if (p.Military) return new(0.30f, 0.36f, 0.30f);
        var n = (p.Callsign is { Length: > 2 } c ? c[..3] : p.Hex).Aggregate(17, (a, c) => a * 31 + c) & 0xFFFF;
        return Paints[n % Paints.Length];
    }
    /// <summary>Such as airlines use. As light, so they look darker here than on a tail.</summary>
    private static readonly Vector3[] Paints =
    [
        new(0.008f, 0.035f, 0.160f), new(0.010f, 0.110f, 0.480f), new(0.520f, 0.012f, 0.020f), new(0.006f, 0.190f, 0.200f), new(0.010f, 0.130f, 0.055f), new(0.720f, 0.170f, 0.010f), new(0.020f, 0.280f, 0.600f),
        new(0.210f, 0.010f, 0.035f), new(0.680f, 0.400f, 0.020f), new(0.030f, 0.035f, 0.045f), new(0.004f, 0.320f, 0.300f), new(0.120f, 0.020f, 0.230f), new(0.560f, 0.020f, 0.130f), new(0.012f, 0.055f, 0.260f),
    ];

    /// <summary>Where something is on the page, in parts of its height, with the middle of its width at 0.</summary>
    private static Vector2 Spot((Vector3 Eye, Vector3 Ahead, Vector3 Right, Vector3 Up) c, Vector3 p)
    {
        var v = p - c.Eye;
        var far = Math.Max(Vector3.Dot(v, c.Ahead), 0.1f);
        return new(Vector3.Dot(v, c.Right) / far * 1.25f, 0.5f - Vector3.Dot(v, c.Up) / far * 1.25f);
    }

    // ---- Their names ----

    private sealed class Name
    {
        public readonly TextBlock One = Ui.Label("", 19, bold: true), Two = Ui.Label("", 16, Showcase.Soft);
        public readonly StackPanel Box;
        public readonly TranslateTransform Move = new();
        public Shown? Of;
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

    private void PlaceNames((Vector3, Vector3, Vector3, Vector3) cam, List<(Shown S, Vector3 P)> all)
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
            var q = Spot(cam, p);
            if (_names.Any(o => o.Of is not null && Math.Abs(o.Move.X / Names.ActualHeight - (q.X + Middle)) < 0.17 && Math.Abs(o.Move.Y / Names.ActualHeight - q.Y) < 0.05)) continue; // Two names in one place can't be read.
            n.Of = s;
            n.One.Text = s.Plane.Callsign;
            n.Two.Text = $"{s.Plane.TypeName} · {High(s.Plane.Feet)}".TrimStart(' ', '·');
            Put(n, p);
            Ui.Animate(n.Box, UIElement.OpacityProperty, 0.92, 500);
        }
        void Put(Name n, Vector3 p)
        {
            var q = Spot(cam, p);
            (n.Move.X, n.Move.Y) = ((q.X + Middle) * Names.ActualHeight + 26, q.Y * Names.ActualHeight - 22);
        }
    }
    private double Middle => Names.ActualHeight > 0 ? Names.ActualWidth / Names.ActualHeight / 2 : 0.89;

    private static string High(double feet) => Metric ? $"{Math.Round(feet * 0.3048 / 100) * 100:N0} m" : $"{Math.Round(feet / 100) * 100:N0} ft";
    private static string Fast(double knots) => Metric ? $"{knots * 1.852:0} km/h" : $"{knots * 1.15078:0} mph";
    private static string Far(double km) => Metric ? $"{km:0} km" : $"{km * 0.621371:0} mi";
    private static readonly string[] Winds = ["north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest"];

    // ---- One of them comes past ----

    private Shown? _story;
    private DateTime _storyAt, _nextStory = DateTime.UtcNow + TimeSpan.FromSeconds(6);
    private bool _choosing;
    private const double StoryLasts = 15;

    /// <summary>Now and then it tells about one that nobody has read about yet, the nearest first.</summary>
    private async void Tell()
    {
        var now = DateTime.UtcNow;
        if (_story is not null && (now - _storyAt).TotalSeconds > StoryLasts) { _story = null; _nextStory = now + TimeSpan.FromSeconds(28); Turn(false); }
        if (_story is not null || _choosing || !_open || !_answered || now < _nextStory || Place is not { } at) return;
        var next = _planes.Values.Where(s => !s.Gone && s.Plane.Callsign is not null && !_seen.Contains(s.Plane.Hex))
            .OrderBy(s => Away(s) * (s.Plane.Airline is null && !s.Plane.Military ? 2 : 1)).FirstOrDefault();
        if (next is null) { _seen.Clear(); _nextStory = now + TimeSpan.FromSeconds(60); return; }
        _choosing = true;
        FlightRoute? route = null;
        try
        {
            route = await FromOutside($"{next.Plane.Callsign}.json", Flights.ReadRoute);
#if DEBUG
            if (Environment.GetEnvironmentVariable("VIBECAST_OUTSIDE") is not { Length: > 0 })
#endif
            if (DateTime.UtcNow >= _askRoutes) route ??= await Flights.Route(next.Plane.Callsign!);
            _routesFailed = 0;
        }
        catch (Exception e) when (IsTrouble(e)) { _askRoutes = DateTime.UtcNow + Wait(++_routesFailed); } // Without a route it still flies past.
        finally { _choosing = false; }
        if (at != Place || !_open || !_tick.IsEnabled) return;
        _seen.Add(next.Plane.Hex);
        if (route is not null && !Flights.Fits(route, next.Plane)) route = null;
        var p = next.Plane;
        var (east, north) = p.From(at, (DateTime.UtcNow - next.At).TotalSeconds);
        var km = Math.Sqrt(east * east + north * north);
        var side = Winds[(int)Math.Round((Math.Atan2(east, north) * 180 / Math.PI + 360) / 45) % 8];
        _over.Text = (km < 8 ? "Overhead" : $"{Far(km)} {side} of {City}").ToUpper(CultureInfo.CurrentCulture);
        _head.Text = p.Airline ?? (p.Military ? "Military aircraft" : p.TypeName ?? p.Callsign);
        _line.Text = string.Join("  ·  ", new[] { p.Callsign, p.Airline is null && !p.Military ? null : p.TypeName }.OfType<string>());
        _way.Text = route is { } r ? $"{r.From.City}  →  {r.To.City}" : "";
        _way.Visibility = route is null ? Visibility.Collapsed : Visibility.Visible;
        _facts.Text = $"{High(p.Feet)}  ·  {Fast(p.Knots)}{(p.Climb > 400 ? "  ·  climbing" : p.Climb < -400 ? "  ·  descending" : "")}";
        (_story, _storyAt) = (next, DateTime.UtcNow);
        Turn(true);

        double Away(Shown s) { var (e, n) = s.Plane.From(at, 0); return Math.Sqrt(e * e + n * n); }
    }

    /// <summary>The one the card is about flies past close by, from the right to the left.</summary>
    private void FlyBy(Action<Vector4, Vector4, Vector4, Vector4> add, (Vector3 Eye, Vector3 Ahead, Vector3 Right, Vector3 Up) c, double gone)
    {
        if (_story is not { } s) return;
        var u = (float)((DateTime.UtcNow - _storyAt).TotalSeconds / (StoryLasts - 1.5));
        if (u is < 0 or > 1) return;
        const float far = 3.2f;
        var wide = (float)Middle;
        // In fast, along slowly, and away.
        var x = wide + 0.25f - (wide * 2 + 0.75f) * (u + 0.10f * MathF.Sin(u * MathF.Tau));
        var y = 0.150f + 0.030f * MathF.Sin(u * 5) - 0.05f * u;
        var p = c.Eye + (c.Ahead + c.Right * (x / 1.25f) + c.Up * ((0.5f - y) / 1.25f)) * far;
        var way = -c.Right + c.Ahead * (0.34f - 0.5f * u);
        var heading = MathF.Atan2(way.X, way.Z);
        var size = s.Plane.Kind switch { PlaneKind.Large => 0.40f, PlaneKind.Airliner => 0.35f, _ => 0.27f };
        var flat = Vector3.Normalize(new Vector3(way.X, 0, way.Z));
        if (s.Plane.Kind is PlaneKind.Airliner or PlaneKind.Large) add(new(p - flat * size * 0.95f, 0.030f), new(p - flat * 3.2f, 0), new(1, 1, 1, 0.34f), new(0, 1, 0, 1));
        add(new(p, size), new(heading, 0.04f, -0.30f + 0.20f * MathF.Sin(u * 5 + 0.6f), Form(s.Plane)), new(Colour(s.Plane), 1), new(0, 1, 0.3f, 0));
    }

    private void Clear()
    {
        if (_story is not null) { _story = null; Turn(false); }
        foreach (var n in _names) if (n.Of is not null) { n.Of = null; Ui.Animate(n.Box, UIElement.OpacityProperty, 0, 200); }
        if (_planes.Count > 0 && _theme.Id != "planes") _planes.Clear();
    }

    // ---- The card ----

    private readonly TextBlock _big = Ui.Label("", 52, bold: true), _said = Ui.Label("", 24), _where = Ui.Label("", 20, Showcase.Soft), _source = Ui.Label("", 15, Showcase.Soft);
    private readonly TextBlock _over = Ui.Label("", 17, Ui.Accent, true), _head = Ui.Label("", 34, bold: true), _line = Ui.Label("", 21, Showcase.Soft), _way = Ui.Label("", 25, bold: true), _facts = Ui.Label("", 21, Showcase.Soft);
    private StackPanel _steady = null!, _about = null!;
    private string City => Place?.Name.Split(',')[0] ?? "";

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
            (_big.Text, _said.Text, _where.Text, _source.Text) = ("", "No location set", "Settings > Apps > Location", "");
            return;
        }
        if (_theme.Id == "weather")
        {
            (_big.Text, _said.Text, _where.Text, _source.Text) = _weather is { } w ? (w.Degrees(Metric), w.Words, City, "Weather data by Open-Meteo.com") : ("", "", _weatherFailed == 0 ? "" : "Weather unavailable", "");
            return;
        }
        (_big.Text, _said.Text, _where.Text, _source.Text) = _answered
            ? (_count.ToString(CultureInfo.CurrentCulture), "aircraft in the air", $"Within {Far(Ranges[_range] * Plane.KmPerNauticalMile)} of {City}", "Flights by adsb.lol, weather by Open-Meteo.com")
            : ("", "", _flightsFailed == 0 && DateTime.UtcNow - _flightsAt > TimeSpan.FromHours(20) ? "" : "Flight data unavailable", "");
    }

#if DEBUG
    internal string Describe() => $"outside: place {(Place is null ? "none" : "chosen")}, weather {_weather?.Words ?? "unknown"}, {_planes.Count} planes of {_count}, range {Ranges[_range]}, card {(_story?.Plane.Callsign ?? "steady")}, asks {_tick.IsEnabled}";
#endif
}
