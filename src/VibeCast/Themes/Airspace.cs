using System.IO;
using System.Net.Http;
using System.Numerics;
using System.Text.Json;
using VibeCast.Core;
using Plane = VibeCast.Core.Plane;

namespace VibeCast;

/// <summary>One aircraft as it is in the picture.</summary>
internal sealed class Aircraft
{
    public required Plane Plane;
    /// <summary>When the answer came that Plane is from.</summary>
    public DateTime At;
    public Vector2 Off; // How far it still is from where the last answer has it, in kilometres.
    public float Seen, Bank, Track;
    public bool Gone, Turned;
    /// <summary>Where it is in the picture: x to the east, y up and z to the north.</summary>
    public Vector3 P;
    public int Livery;
    public PlaneForm Form;
    /// <summary>The shape of its type, and whether that is known. Otherwise it is that of others of its size.</summary>
    public Airframe Frame = null!;
    public bool Sure;
    /// <summary>Half of its length, when it is close by.</summary>
    public float Half;
    public FlightRoute? Route;
    public bool Asked;

    public float Heading => Track * MathF.PI / 180;
    public Vector3 Way => new(MathF.Sin(Heading), 0, MathF.Cos(Heading));
    public bool Jet => Form is not (PlaneForm.Small or PlaneForm.LowWing or PlaneForm.Helicopter or PlaneForm.Glider or PlaneForm.Turboprop);

    public void Know()
    {
        Livery = Liveries.Of(Plane);
        (Form, var length) = PlaneForms.Of(Plane);
        (Frame, Sure) = Airframe.Of(Plane.Type, Form, Plane.Airline is null ? null : Plane.Callsign is { Length: > 3 } c ? c[..3] : null);
        // Small ones are shown a bit larger than they are beside a jumbo, or nobody would find them.
        Half = 0.05f * MathF.Pow((float)length / 40, 0.6f);
    }

    /// <summary>Half of its length as seen from so far away: those far off are larger than they would be, so that one can still tell what they are.</summary>
    public float Size(float far) => Half + 0.0088f * far * MathF.Sqrt(Half / 0.05f);
}

/// <summary>
/// The weather at the chosen place and the aircraft around it, for the home page and for the page Airplanes. Both use the same one, so nobody is asked
/// twice. It asks only while one of them moves on the screen and a place was chosen. Without a place it makes up a friendly day with a few planes.
/// </summary>
internal sealed class Airspace
{
    private static readonly TimeSpan WeatherLasts = TimeSpan.FromMinutes(15), WeatherOld = TimeSpan.FromHours(2);
    /// <summary>How far to look, in nautical miles. Where few planes fly it looks further.</summary>
    private static readonly int[] Ranges = [40, 80, 160];
    /// <summary>The edge of what is looked at, in the measure of the picture.</summary>
    public const float Edge = 12;
    /// <summary>What a kilometre of height is in it. More than one along the land, or all would seem to creep over the ground.</summary>
    public const float HighUp = 0.44f;
    private static readonly RoughPlace Nowhere = new("", 45, 0);

    private readonly Settings _settings;
    private readonly System.Windows.Threading.DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<object, bool> _who = [];
    private RoughPlace? _of;
    private bool _flights;

    private DateTime _askWeather, _askFlights, _askRoutes, _weatherAt;
    private int _flightsFailed, _routesFailed, _range;
    private TimeSpan _pause = TimeSpan.FromMinutes(1);
    private static TimeSpan Wait(int failures) => OpenMeteo.Wait(failures, Random.Shared.NextDouble());
    private bool _askingWeather, _askingFlights;
    private Vector4 _sky = new(0.35f, 0, 0, 0);
    private float _wind = 0.2f, _thunder, _turned, _lying;
    private bool _eased;
    private readonly Dictionary<string, Aircraft> _planes = [];
    private readonly List<Aircraft> _all = [];

    public Airspace(Settings settings)
    {
        _settings = settings;
        _tick.Tick += (_, _) => Tick();
    }

    /// <summary>Once a second while somebody looks, and when an answer came.</summary>
    public event Action? Changed;
    /// <summary>Another place was chosen, so everything there was is gone.</summary>
    public event Action? Moved;

    public RoughPlace? Place => _settings.Place;
    public string City => Place?.Name.Split(',')[0] ?? "";
    public WeatherNow? Weather { get; private set; }
    public int WeatherFailed { get; private set; }
    /// <summary>All that are in the picture.</summary>
    public IReadOnlyList<Aircraft> All => _all;
    /// <summary>How many there are around the place, also those that are not in the picture.</summary>
    public int Count { get; private set; }
    /// <summary>There is an answer, and it is not too old.</summary>
    public bool Answered { get; private set; }
    public bool FlightsUnavailable => _flightsFailed > 0 || !Answered && DateTime.UtcNow - FlightsAt < TimeSpan.FromHours(20);
    public DateTime FlightsAt { get; private set; }
    /// <summary>How far around the place one can see, in kilometres.</summary>
    public double Range => Ranges[_range] * Plane.KmPerNauticalMile;
    /// <summary>Kilometres in one measure of the picture.</summary>
    public float Unit => (float)Range / Edge;
    public bool Asks => _tick.IsEnabled;

    /// <summary>Somebody shows it now, or does no longer.</summary>
    /// <param name="flights">The planes too, and not only the weather.</param>
    public void Look(object who, bool on, bool flights)
    {
        if (on) _who[who] = flights; else _who.Remove(who);
        _flights = _who.ContainsValue(true);
        if (_tick.IsEnabled == _who.Count > 0) return;
        _tick.IsEnabled = _who.Count > 0;
        if (_tick.IsEnabled) Tick();
    }

    public void Forget() { _planes.Clear(); _all.Clear(); }

    private void Tick()
    {
        if (Place != _of)
        {
            _of = Place;
            (Weather, _askWeather, _askFlights, _range, Answered, WeatherFailed, _flightsFailed) = (null, default, default, 0, false, 0, 0);
            Forget();
            Moved?.Invoke();
        }
        if (_of is { } at)
        {
            var now = DateTime.UtcNow;
            // What is too old is not shown as if it were true now.
            if (Weather is not null && now - _weatherAt > WeatherOld) Weather = null;
            if (Answered && now - FlightsAt > _pause + TimeSpan.FromMinutes(3)) Answered = false;
            if (now >= _askWeather && !_askingWeather) AskWeather(at);
            if (_flights && now >= _askFlights && !_askingFlights) AskFlights(at);
        }
        else if (_flights && _planes.Count == 0) Invent();
        Changed?.Invoke();
    }

    private static bool IsTrouble(Exception e) => e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or IOException or FormatException;

    private async void AskWeather(RoughPlace at)
    {
        _askingWeather = true;
        try
        {
            var w = await FromOutside("weather.json", WeatherNow.Read) ?? await OpenMeteo.Weather(at);
            if (at != Place) return;
            Weather = w;
            (_weatherAt, WeatherFailed) = (DateTime.UtcNow, 0);
            _askWeather = _weatherAt + WeatherLasts;
            Changed?.Invoke();
        }
        catch (Exception e) when (IsTrouble(e)) { _askWeather = DateTime.UtcNow + Wait(++WeatherFailed); }
        finally { _askingWeather = false; }
    }

#if DEBUG
    private static readonly string? Pretended = Environment.GetEnvironmentVariable("VIBECAST_OUTSIDE") is { Length: > 0 } folder ? folder : null;
#endif
    /// <summary>For checks and pictures: answers out of a folder, so that nobody is asked.</summary>
    private static async Task<T?> FromOutside<T>(string file, Func<JsonElement, T?> read) where T : class
    {
#if DEBUG
        if (Pretended is { } folder)
        {
            using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(folder, file)));
            return read(doc.RootElement);
        }
#endif
        return await Task.FromResult<T?>(null);
    }

    private async void AskFlights(RoughPlace at)
    {
        _askingFlights = true;
        try
        {
            var range = _range;
            int? left = null;
            if (await FromOutside("flights.json", Flights.Read) is not { } all) (all, left) = await Flights.Around(at, Ranges[range]);
            if (at != Place) return;
            (FlightsAt, _flightsFailed, _pause) = (DateTime.UtcNow, 0, Flights.Pause(left));
            Count = all.Count;
            // Further where few fly, and closer again where there are many.
            if (all.Count < 12 && range < Ranges.Length - 1) { _range++; _askFlights = DateTime.UtcNow + TimeSpan.FromSeconds(2); }
            else
            {
                _askFlights = DateTime.UtcNow + _pause;
                if (all.Count > 150 && range > 0) _range--;
            }
            Answered = true;
            Take(all.OrderBy(p => p.From(at, 0) is var (e, n) ? e * e + n * n : 0).Take(44));
            Changed?.Invoke();
        }
        catch (FlightsBusy e) { (_askFlights, _pause) = (DateTime.UtcNow + e.Wait, e.Wait < TimeSpan.FromMinutes(15) ? e.Wait : TimeSpan.FromMinutes(15)); }
        catch (Exception e) when (IsTrouble(e)) { _askFlights = DateTime.UtcNow + Wait(++_flightsFailed); }
        finally { _askingFlights = false; }
    }

    private void Take(IEnumerable<Plane> all)
    {
        var at = Place ?? Nowhere;
        var now = DateTime.UtcNow;
        var there = new HashSet<string>();
        foreach (var p in all)
        {
            there.Add(p.Hex);
            if (_planes.TryGetValue(p.Hex, out var s))
            {
                var (was, own) = (s.Plane.From(at, (now - s.At).TotalSeconds), p.From(at, 0));
                s.Off += new Vector2((float)(was.East - own.East), (float)(was.North - own.North));
                if (s.Plane.Callsign != p.Callsign) (s.Route, s.Asked) = (null, false);
                (s.Plane, s.At, s.Gone) = (p, now, false);
            }
            else _planes[p.Hex] = s = new() { Plane = p, At = now };
            s.Know();
        }
        foreach (var (hex, s) in _planes) if (!there.Contains(hex)) s.Gone = true;
        Settle(0);
    }

    /// <summary>A few that nobody flies, for whoever only looks at the theme.</summary>
    private void Invent()
    {
        var chance = new Random(11);
        // Types of all kinds, over and over.
        string[] types = ["A320", "B77W", "B738", "E75L", "A359", "C172", "A21N", "B748", "EC35", "AT76", "A388", "GLF6", "B789", "SR22", "A20N", "CRJ9", "A333", "DA40"];
        var all = types.Select((t, i) =>
        {
            var kind = t is "C172" or "SR22" or "DA40" ? PlaneKind.Small : t == "EC35" ? PlaneKind.Helicopter : t is "B77W" or "A359" or "B748" or "A388" or "B789" or "A333" ? PlaneKind.Large : PlaneKind.Airliner;
            var low = kind is PlaneKind.Small or PlaneKind.Helicopter;
            return new Plane($"~{i}", null, t, kind, 45 + (chance.NextDouble() - 0.5) * 1.1, (chance.NextDouble() - 0.5) * 1.5, low ? 3500 : 15500 + chance.NextDouble() * 21000, low ? 110 : 430, chance.NextDouble() * 360, 0, 0, false);
        }).ToList();
        Count = 0;
        Take(all);
    }

    /// <summary>Flies them on to where they are now.</summary>
    public void Move(double gone)
    {
        // Time goes on by as much as from picture to picture, or they would tremble: when somebody gets to ask for the time is a matter of chance.
        _clock += TimeSpan.FromSeconds(gone);
        var off = DateTime.UtcNow - _clock;
        _clock = Math.Abs(off.TotalSeconds) > 0.4 ? DateTime.UtcNow : _clock + off * (1 - Math.Exp(-gone * 0.7));
        Settle((float)gone);
    }
    private DateTime _clock;

    private void Settle(float ease)
    {
        var at = Place ?? Nowhere;
        var now = Math.Abs((DateTime.UtcNow - _clock).TotalSeconds) > 1 ? DateTime.UtcNow : _clock;
        _all.Clear();
        foreach (var (hex, s) in _planes.ToList())
        {
            var later = (now - s.At).TotalSeconds;
            // Somebody nobody hears of any more flies on for a while, and not for ever.
            if (later > _pause.TotalSeconds + 90 && Place is not null) s.Gone = true;
            s.Seen = Math.Clamp(s.Seen + (s.Gone ? -ease / 1.5f : ease / 1.2f), 0, 1);
            if (s.Gone && s.Seen == 0) { _planes.Remove(hex); continue; }
            s.Off *= MathF.Exp(-ease * 0.5f);
            var (east, north) = s.Plane.From(at, later);
            s.P = new((float)(east + s.Off.X) / Unit, 0.15f + (float)s.Plane.Height(later) * 0.0003048f * HighUp, (float)(north + s.Off.Y) / Unit);
            if (Place is null && s.P.X * s.P.X + s.P.Z * s.P.Z > 200)
            {
                // One that was made up turns around at the edge.
                s.Plane = s.Plane with { Track = s.Plane.Track + 220, Latitude = 45 + north / 110.57 * 0.93, Longitude = east / (111.32 * Math.Cos(Math.PI / 4)) * 0.93 };
                (s.At, s.Seen) = (now, 0);
                continue;
            }
            // Banks while it turns.
            if (!s.Turned) (s.Track, s.Turned) = ((float)s.Plane.Track, true);
            var turn = (float)Math.IEEERemainder(s.Plane.Track - s.Track, 360);
            s.Track += turn * (1 - MathF.Exp(-ease * 0.9f));
            s.Bank += (Math.Clamp(turn * 0.02f, -0.5f, 0.5f) - s.Bank) * (1 - MathF.Exp(-ease * 2));
            _all.Add(s);
        }
    }

    /// <summary>Where it comes from and goes to, when somebody knows and it can be true. Asked once for each flight.</summary>
    public async Task<FlightRoute?> RouteOf(Aircraft s)
    {
        if (s.Asked || s.Plane.Callsign is not { } sign || Place is null) return s.Route;
        FlightRoute? route = null;
        try
        {
            route = await FromOutside($"{sign}.json", Flights.ReadRoute);
#if DEBUG
            if (Pretended is null)
#endif
            {
                if (DateTime.UtcNow < _askRoutes) return null;
                route ??= await Flights.Route(sign);
            }
            _routesFailed = 0;
        }
        catch (FileNotFoundException) { }
        catch (Exception e) when (IsTrouble(e)) { _askRoutes = DateTime.UtcNow + Wait(++_routesFailed); return null; }
        if (s.Plane.Callsign != sign) return null;
        s.Asked = true;
        return s.Route = route is not null && Flights.Fits(route, s.Plane) ? route : null;
    }

    /// <summary>Kilometres from the place, along the ground, and to where.</summary>
    public (double Km, double Direction) Away(Aircraft s)
    {
        var (e, n) = s.Plane.From(Place ?? Nowhere, (DateTime.UtcNow - s.At).TotalSeconds);
        return (Math.Sqrt(e * e + n * n), (Math.Atan2(e, n) * 180 / Math.PI + 360) % 360);
    }

    /// <summary>The weather goes into the picture. A new one comes slowly, as outside.</summary>
    public void Fill(ref ThemeMoment m, double gone)
    {
        var w = Weather ?? WeatherNow.Friendly;
        var south = Place is { Latitude: < 0 };
        var near = _eased ? (float)(1 - Math.Exp(-gone * 0.6)) : 1;
        _eased = Weather is not null || Place is null || _eased;
        _sky = Vector4.Lerp(_sky, new((float)w.Clouds, (float)w.Rain, (float)w.Snow, (float)w.Fog), near);
        _wind += ((float)w.Across(south) - _wind) * near;
        _thunder += ((float)w.Thunder - _thunder) * near;
        _lying += ((float)w.Lying - _lying) * near;
        _turned = (float)((_turned + gone * (0.15 + 2.6 * w.Wind)) % (Math.PI * 2000));
        m.Weather = _sky;
        m.Wind = new(_wind, _thunder, _turned, (float)w.Wind);
        m.Holiday.Y = _lying;
    }

#if DEBUG
    internal string Describe() => $"outside: place {(Place is null ? "none" : "chosen")}, weather {Weather?.Words ?? "unknown"}, {_planes.Count} planes of {Count}, range {Ranges[_range]}, asks {_tick.IsEnabled}";
#endif
}
