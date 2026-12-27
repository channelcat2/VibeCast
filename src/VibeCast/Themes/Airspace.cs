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
    /// <summary>How it flies in the picture.</summary>
    public readonly Course Course = new();
    public float Seen, Bank, Track;
    public bool Gone;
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
    /// <summary>Where it is now, on the map.</summary>
    public (double Latitude, double Longitude) Over;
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

    public RoughPlace? Place => _settings.PlaceOff ? null : _settings.Place ?? Whereabouts.Place;
    /// <summary>Nobody chose a city, so VibeCast finds out by itself.</summary>
    private bool Finds => _settings.Place is null && !_settings.PlaceOff;
    /// <summary>It is about to know where it is.</summary>
    public bool Searching => Finds && Place is null && !Whereabouts.Tried;
    /// <summary>What the menu calls the choice.</summary>
    public string Says => PlaceScreen.Says(_settings);
    /// <summary>What to call the place within a sentence.</summary>
    public string City => Place?.Name.Split(',')[0] is { } name ? name == Whereabouts.Here ? "your location" : name : "";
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
    public float Unit => _unit > 0 ? _unit : (float)Range / Edge;
    private float _floor;
    private float _unit; // Another range comes slowly, or all would leap.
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

    /// <summary>How high the land is below this spot, in the measure of the picture.</summary>
    public float Ground(float x, float z) => Land is { } l ? l.Height(x * Unit / l.Unit, z * Unit / l.Unit) : 0;

    private void Tick()
    {
        if (Finds) _ = Whereabouts.Look();
        if (Place != _of)
        {
            _of = Place;
            (Weather, _askWeather, _askFlights, _range, Answered, WeatherFailed, _flightsFailed) = (null, default, default, 0, false, 0, 0);
            Forget();
            (_with, _covered) = (null, false);
            (_land, _landOf, _askLand, _landFailed, _placed) = (null, null, default, 0, DateTime.UtcNow);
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
            if (_flights && now >= _askLand && !_askingLand && _landOf != (at, Ranges[_range]) && TrueLand.Can(at)) AskLand(at, Ranges[_range]);
            if (_flights && _with is { Gone: false } s && now - _since > Stays && now >= _askThere && !_askingThere) AskThere(s);
        }
        else if (_flights && _planes.Count == 0 && !Searching) Invent();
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

    // ---- The land below ----

    private TrueLand? _land;
    private (RoughPlace, int)? _landOf;
    private DateTime _askLand, _placed;
    private int _landFailed;
    private bool _askingLand;
    /// <summary>The land as it is there, once it has come.</summary>
    public TrueLand? Land => Place is null ? null : _land;

    /// <summary>It isn't there yet, and until then there is only haze: a made-up coast would look like a wrong place.</summary>
    public bool LandComes => Searching || Place is { } at && _land is null && TrueLand.Can(at)
#if DEBUG
        && (Pretended is null || Directory.Exists(Path.Combine(Settings.Folder, "land"))) // In a check, a file put into that folder is the land that comes.
#endif
        ;
    public bool LandFailed => _landFailed > 0;

    /// <summary>
    /// What this PC has is there at once. Otherwise it is asked for, when it is clear how far around the place one looks, and once for each place.
    /// </summary>
    private async void AskLand(RoughPlace at, int miles)
    {
        var folder = Path.Combine(Settings.Folder, "land");
        var now = DateTime.UtcNow;
        var clear = now - _placed > TimeSpan.FromSeconds(Finds ? 10 : 2) && (Answered && _askFlights > now + TimeSpan.FromSeconds(5) || _flightsFailed > 0);
#if DEBUG
        clear &= Pretended is null;
#endif
        if (!clear && !TrueLand.Has(folder, at, miles)) return;
        _askingLand = true;
        try
        {
            var land = await Task.Run(() => TrueLand.Open(folder, at, miles));
            if (land is null && clear)
            {
                PluginManager.Log("theme", $"asks for the land around the place, within {miles} nautical miles");
                land = await TrueLand.Make(folder, at, miles);
                PluginManager.Log("theme", $"the land came after {(DateTime.UtcNow - now).TotalSeconds:0} seconds");
            }
            if (land is null || at != Place) return;
            (_land, _landOf, _landFailed) = (land, (at, miles), 0);
        }
        catch (Exception e) when (IsTrouble(e) || e is InvalidDataException or UnauthorizedAccessException)
        {
            _askLand = DateTime.UtcNow + Wait(++_landFailed);
            PluginManager.Log("theme", "the land didn't come: " + e.Message);
        }
        finally { _askingLand = false; }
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
            // The land goes on for some eight times as far as one looks. Behind that a camera would find nothing but stripes.
            all.RemoveAll(p => !p.Around(at, Ranges[range] * Plane.KmPerNauticalMile));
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
        var first = _all.Count == 0;
        var leaps = _clock.Go(gone, DateTime.UtcNow);
        if (leaps) Leaps++;
        Settle((float)gone, leaps || first);
    }
    private readonly FlightClock _clock = new();
    /// <summary>How often everything had to be somewhere else at once, as nobody had looked for long.</summary>
    public int Leaps { get; private set; }

    /// <param name="anew">Nobody looked for a while, so everything is where it should be at once.</param>
    private void Settle(float ease, bool anew = false)
    {
        var whole = (float)Range / Edge;
        _unit = anew || _unit == 0 || _planes.Count == 0 ? whole : _unit + (whole - _unit) * (1 - MathF.Exp(-ease * 0.8f));
        // Where the ground is high up, planes are as high over it as they really are.
        var floor = Land?.Floor / 1000 * HighUp ?? 0;
        _floor = anew || _planes.Count == 0 ? floor : _floor + (floor - _floor) * (1 - MathF.Exp(-ease * 0.8f));
        var at = Place ?? Nowhere;
        var now = _clock.At(DateTime.UtcNow);
        _all.Clear();
        foreach (var (hex, s) in _planes.ToList())
        {
            var later = (now - s.At).TotalSeconds;
            // Somebody nobody hears of any more flies on for a while, and not for ever.
            if (later > _pause.TotalSeconds + 90 && Place is not null) s.Gone = true;
            s.Seen = Math.Clamp(s.Seen + (s.Gone ? -ease / 1.5f : ease / 1.2f), 0, 1);
            if (s.Gone && s.Seen == 0) { _planes.Remove(hex); continue; }
            var (east, north) = s.Plane.From(at, later);
            var (feet, speed, heading, climb) = (s.Plane.Height(later), s.Plane.Knots * Plane.KmPerNauticalMile / 3600, s.Plane.Track * Math.PI / 180, later < 90 ? s.Plane.Climb : 0);
            var c = s.Course;
            // One that turned out to be somewhere else altogether appears there anew.
            if (anew || !c.Set || s.Seen == 0 || c.Off(east, north) > 30) { if (c.Set && !anew) s.Seen = 0; c.Put(east, north, feet, speed, heading, climb); }
            else c.Fly(ease, east, north, feet, speed, heading, climb);
            (east, north) = (c.East, c.North);
            s.Over = (at.Latitude + north / 110.57, Math.IEEERemainder(at.Longitude + east / (111.32 * Math.Cos(at.Latitude * Math.PI / 180)), 360));
            s.P = new((float)east / Unit, 0.15f + Math.Max(0, (float)c.Feet * 0.0003048f * HighUp - _floor), (float)north / Unit);
            if (Place is null && s.P.X * s.P.X + s.P.Z * s.P.Z > 200)
            {
                // One that was made up turns around at the edge.
                s.Plane = s.Plane with { Track = s.Plane.Track + 220, Latitude = 45 + north / 110.57 * 0.93, Longitude = east / (111.32 * Math.Cos(Math.PI / 4)) * 0.93 };
                (s.At, s.Seen) = (now, 0);
                (east, north) = s.Plane.From(at, 0);
                c.Put(east, north, s.Plane.Feet, speed, s.Plane.Track * Math.PI / 180, 0);
                continue;
            }
            // Banks while it turns, as much as it needs at its speed.
            s.Track = (float)(c.Heading * 180 / Math.PI);
            s.Bank = Math.Clamp((float)Math.Atan(c.Speed * 1000 * c.Turns / 9.81), -0.5f, 0.5f);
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

    /// <summary>How long ago its last report was at the time that the picture shows, in seconds.</summary>
    public double Later(Aircraft s) => (_clock.At(DateTime.UtcNow) - s.At).TotalSeconds;

    /// <summary>Kilometres from the place, along the ground, and to where.</summary>
    public (double Km, double Direction) Away(Aircraft s)
    {
        var (e, n) = s.Plane.From(Place ?? Nowhere, Later(s));
        return (Math.Sqrt(e * e + n * n), (Math.Atan2(e, n) * 180 / Math.PI + 360) % 360);
    }

    // ---- The weather where a plane is ----

    private readonly Dictionary<(double, double), (WeatherNow Weather, DateTime At)> _there = [];
    private Aircraft? _with;
    private DateTime _since, _askThere;
    private int _thereFailed;
    private bool _askingThere;
    /// <summary>Only a camera that stays with a plane for so long asks for its weather.</summary>
    private static readonly TimeSpan Stays = TimeSpan.FromSeconds(3);
    /// <summary>All planes within the same half of a degree, some 50 km, share their weather. So few questions are enough, and none tells where a plane is.</summary>
    internal static (double Latitude, double Longitude) Field((double Latitude, double Longitude) at) => (Math.Round(at.Latitude * 2) / 2, Math.Round(at.Longitude * 2) / 2);

    /// <summary>The weather below this one, or null while it isn't known.</summary>
    public WeatherNow? WeatherAt(Aircraft s) => Place is null ? null : Away(s).Km < 25 ? Weather : _there.TryGetValue(Field(s.Over), out var w) && DateTime.UtcNow - w.At < WeatherOld ? w.Weather : null;

    private async void AskThere(Aircraft s)
    {
        var at = Field(s.Over);
        if (Away(s).Km < 25 || _there.TryGetValue(at, out var had) && DateTime.UtcNow - had.At < WeatherLasts) return;
        _askingThere = true;
        try
        {
            var w = await FromOutside("weather-there.json", WeatherNow.Read) ?? await OpenMeteo.Weather(new("", at.Latitude, at.Longitude));
            _there[at] = (w, DateTime.UtcNow);
            _thereFailed = 0;
            foreach (var old in _there.Where(t => DateTime.UtcNow - t.Value.At > WeatherOld).Select(t => t.Key).ToList()) _there.Remove(old);
            Changed?.Invoke();
        }
        catch (Exception e) when (IsTrouble(e)) { _askThere = DateTime.UtcNow + Wait(++_thereFailed); }
        finally { _askingThere = false; }
    }

    private (double Latitude, double Longitude)? _under;
    private Vector2 _blown, _sea = new(1, 0), _to = new(0.25f, 0);

    /// <summary>
    /// What Airplanes needs besides: sun and moon as they truly stand over the plane that the camera is with, its weather, and where the wind blows to.
    /// </summary>
    /// <param name="rides">How much of the way of clouds and drops comes from the plane that the camera flies with.</param>
    public void Fill(ref ThemeMoment m, double gone, Aircraft? with, Vector2 drift, float rides)
    {
        if (with != _with) (_with, _since) = (with, DateTime.UtcNow);
        var w = (with is null ? null : WeatherAt(with)) ?? Weather ?? WeatherNow.Friendly;
        Fill(ref m, gone, w);
        var near = (float)(1 - Math.Exp(-gone * 0.6));
        m.Weather.X = _cover = _covered ? float.Lerp(_cover, (float)w.Low, near) : (float)w.Low;
        m.Holiday.W = _ice = _covered ? float.Lerp(_ice, (float)w.High, near) : (float)w.High;
        _covered = Weather is not null || Place is null || _covered;

        // Without a place it is the hour of this PC, somewhere in the middle of its time zone.
        var now = ThemeView.Now;
        var home = Place is { } p ? (p.Latitude, p.Longitude) : (Latitude: 40.0, Longitude: TimeZoneInfo.Local.GetUtcOffset(now).TotalHours * 15 - (TimeZoneInfo.Local.IsDaylightSavingTime(now) ? 15 : 0));
        var over = Place is not null && with is not null ? with.Over : home;
        var sun = 1 - Math.Exp(-gone * 1.2);
        _under = _under is { } u && Math.Abs(u.Latitude - over.Latitude) + Math.Abs(u.Longitude - over.Longitude) < 20
            ? (u.Latitude + (over.Latitude - u.Latitude) * sun, u.Longitude + (over.Longitude - u.Longitude) * sun) : over;
        ThemeSky.True(ref m, now, _under.Value.Latitude, _under.Value.Longitude);

        var to = (w.From + 180) * Math.PI / 180;
        var way = new Vector2((float)Math.Sin(to), (float)Math.Cos(to));
        _to = Vector2.Lerp(_to, way * (float)w.Wind, near);
        // Waves keep their way until the wind has really turned: all of them turning at once would look like nothing that water does.
        if (Vector2.Dot(_sea, way) < 0.9f) _sea = way;
        _blown = new((float)Math.IEEERemainder(_blown.X + (_to.X * 0.012 + way.X * 0.004) * gone + drift.X, 21 * 50), (float)Math.IEEERemainder(_blown.Y + (_to.Y * 0.012 + way.Y * 0.004) * gone + drift.Y, 21 * 50));
        m.Drift = new(_blown, _sea.X, _sea.Y);

        // Metres in a second: down, along with the wind, and towards somebody who flies.
        var fall = new Vector3(_to.X * 16, _sky.Z > _sky.Y ? -1.6f : -8.5f, _to.Y * 16);
        if (with is not null) fall -= with.Way * (float)with.Plane.Knots * 0.5144f * Math.Clamp(rides, 0, 1);
        var speed = fall.Length();
        var each = Math.Max(1.5f, speed * 0.11f);
        _drops = (float)((_drops + speed / each * gone) % 512);
        m.Rush = new(fall / speed * each, _drops);
        // Its picture has no use for the hour, and needs to know how far away that plane is.
        m.Time.Y = with is null ? 0 : Vector3.Distance(with.P, new(m.Eye.X, m.Eye.Y, m.Eye.Z)) * Math.Clamp(rides, 0, 1);
    }
    private float _cover, _ice, _drops;
    private bool _covered;

    /// <summary>The weather goes into the picture. A new one comes slowly, as outside.</summary>
    public void Fill(ref ThemeMoment m, double gone, WeatherNow? of = null)
    {
        var w = of ?? Weather ?? WeatherNow.Friendly;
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
    internal string Describe() => $"outside: place {(Place is null ? "none" : Finds ? Whereabouts.Exact ? "found" : "time zone" : "chosen")}, weather {Weather?.Words ?? "unknown"}, {_planes.Count} planes of {Count}, range {Ranges[_range]}, land {(Land is { } l ? $"true, floor {l.Floor:0} m" : "made up")}, asks {_tick.IsEnabled}";
#endif
}
