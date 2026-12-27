import re
def sub(path, pairs):
    s=open(path,encoding='utf-8-sig',newline='').read(); crlf='\r\n' in s; s=s.replace('\r\n','\n')
    for a,b in pairs:
        if s.count(a)!=1: print(path,'COUNT',s.count(a),a[:70]); continue
        s=s.replace(a,b)
    open(path,'w',encoding='utf-8',newline='').write(s.replace('\n','\r\n') if crlf else s)
C='src/VibeCast.Core/'; T='src/VibeCast/Themes/'
sub(C+'Almanac.cs',[
('''        var d = Days(at);
        var g = (357.529 + 0.98560028 * d) * Rad;
        var q = 280.459 + 0.98564736 * d;
        var l = (q + 1.915 * Math.Sin(g) + 0.020 * Math.Sin(2 * g)) * Rad;
        var e = (23.439 - 0.00000036 * d) * Rad;
        var right = Math.Atan2(Math.Cos(e) * Math.Sin(l), Math.Cos(l));
        var up = Math.Asin(Math.Sin(e) * Math.Sin(l));
''','''        var d = Days(at);
        return Seen(d, SunAt(d), 0, latitude, longitude);
    }

    /// <summary>The same for the moon. Right to about a degree.</summary>
    public static (double Height, double Direction) Moon(DateTimeOffset at, double latitude, double longitude)
    {
        var d = Days(at);
        return Seen(d, SunAt(d) + MoonPhase(at) * 2 * Math.PI, 5.13 * Math.Sin((93.272 + 13.22935024 * d) * Rad) * Rad, latitude, longitude);
    }

    /// <summary>How far the sun has come on its way through the stars.</summary>
    private static double SunAt(double d)
    {
        var g = (357.529 + 0.98560028 * d) * Rad;
        return (280.459 + 0.98564736 * d + 1.915 * Math.Sin(g) + 0.020 * Math.Sin(2 * g)) * Rad;
    }

    /// <summary>Where something stands that is so far along the way of the sun, and so far beside it.</summary>
    private static (double Height, double Direction) Seen(double d, double l, double beside, double latitude, double longitude)
    {
        var e = (23.439 - 0.00000036 * d) * Rad;
        var right = Math.Atan2(Math.Cos(e) * Math.Sin(l) - Math.Tan(beside) * Math.Sin(e), Math.Cos(l));
        var up = Math.Asin(Math.Sin(beside) * Math.Cos(e) + Math.Cos(beside) * Math.Sin(e) * Math.Sin(l));
''')])
sub(C+'WeatherNow.cs',[
('''    /// <summary>For whoever has not chosen a place: a friendly day.</summary>
    public static readonly WeatherNow Friendly = new(18, 2, 0.4, 0, 0, 0, 0, 0.25, 260, 0);
''','''    /// <summary>For whoever has not chosen a place: a friendly day.</summary>
    public static readonly WeatherNow Friendly = new(18, 2, 0.4, 0, 0, 0, 0, 0.25, 260, 0);

    /// <summary>The clouds that planes fly over, and those of ice above them. Where only all of them together are known, they are taken to be low.</summary>
    public double Low { get => _low ?? Clouds; init => _low = value; }
    public double High { get; init; } = 0.3;
    private readonly double? _low;
    /// <summary>How far the clocks there are ahead of universal time, when that is known.</summary>
    public TimeSpan? Clocks { get; init; }
'''),
('''        if (rain + snow > 0) clouds = Math.Max(clouds, 0.82);
''','''        if (rain + snow > 0) clouds = Math.Max(clouds, 0.82);
        double? low = now.TryGetProperty("cloud_cover_low", out var under) && under.ValueKind == JsonValueKind.Number ? 1 - (1 - Part(under.GetDouble() / 100)) * (1 - 0.8 * Part(Of("cloud_cover_mid") / 100)) : null;
        if (rain + snow > 0 && low < 0.82) low = 0.82;
'''),
('snow > 0 ? 0.3 : 0));','''snow > 0 ? 0.3 : 0))
        {
            Low = low ?? clouds, High = low is null ? 0.3 : Part(Of("cloud_cover_high") / 100),
            Clocks = answer.TryGetProperty("utc_offset_seconds", out var ahead) && ahead.ValueKind == JsonValueKind.Number ? TimeSpan.FromSeconds(ahead.GetDouble()) : null,
        };'''),
('weather_code,cloud_cover,visibility,wind_speed_10m,wind_direction_10m,wind_gusts_10m";','weather_code,cloud_cover,cloud_cover_low,cloud_cover_mid,cloud_cover_high,visibility,wind_speed_10m,wind_direction_10m,wind_gusts_10m&timezone=auto";'),
])
sub(T+'ThemeSky.cs',[('''    /// <param name="height">Of the sun, in degrees.''','''    /// <summary>
    /// Sun and moon where they truly stand over this place, for a picture where x goes to the east and z to the north, as in Airplanes. The other themes
    /// look at the sun all day, whatever its direction is.
    /// </summary>
    public static void True(ref ThemeMoment m, DateTimeOffset now, double latitude, double longitude)
    {
        static Vector3 To((double Height, double Direction) s)
        {
            var (h, d) = (s.Height * Math.PI / 180, s.Direction * Math.PI / 180);
            return new((float)(Math.Sin(d) * Math.Cos(h)), (float)Math.Sin(h), (float)(Math.Cos(d) * Math.Cos(h)));
        }
        var sun = Almanac.Sun(now, latitude, longitude);
        m.Sun = new(To(sun), (float)sun.Height);
        m.Moon = new(To(Almanac.Moon(now, latitude, longitude)), (float)Almanac.MoonPhase(now));
        m.Time.Z = (float)Almanac.Season(now.UtcDateTime.AddHours(longitude / 15), latitude < 0);
    }

    /// <param name="height">Of the sun, in degrees.''')])
sub(T+'ThemePainter.cs',[
('and one that is free.</summary>','and how much ice there is high in the sky, for Airplanes.</summary>') ,
('''    /// <summary>How far clouds have gone besides what the wind does, to the east and to the north.</summary>
    public Vector4 Drift;
''','''    /// <summary>For Airplanes: how far clouds have gone, to the east and to the north, and where waves run to.</summary>
    public Vector4 Drift;
    /// <summary>Where rain and snow go as seen from the camera, as far as the next drop in metres, and how many of those have come past.</summary>
    public Vector4 Rush;
''')])
sub(T+'themes.hlsli',[('''    float4 Drift;   // How far clouds have gone besides the wind.
''','''    float4 Drift;   // How far clouds have gone, and where waves run to.
    float4 Rush;    // Where drops go as seen from the camera, as long as their distance, and how many came past.
''')])
sub(T+'Airspace.cs',[
('''    public Vector3 Way => new(MathF.Sin(Heading), 0, MathF.Cos(Heading));
''','''    public Vector3 Way => new(MathF.Sin(Heading), 0, MathF.Cos(Heading));
    /// <summary>Where it is now, on the map.</summary>
    public (double Latitude, double Longitude) Over;
'''),
('''            s.P = new((float)(east + s.Off.X) / Unit,''','''            s.Over = (at.Latitude + (north + s.Off.Y) / 110.57, at.Longitude + (east + s.Off.X) / (111.32 * Math.Cos(at.Latitude * Math.PI / 180)));
            s.P = new((float)(east + s.Off.X) / Unit,'''),
('''    /// <summary>The weather goes into the picture. A new one comes slowly, as outside.</summary>
    public void Fill(ref ThemeMoment m, double gone)
    {
        var w = Weather ?? WeatherNow.Friendly;
''','''    // ---- The weather where a plane is ----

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
    }
    private float _cover, _ice, _drops;
    private bool _covered;

    /// <summary>The weather goes into the picture. A new one comes slowly, as outside.</summary>
    public void Fill(ref ThemeMoment m, double gone, WeatherNow? of = null)
    {
        var w = of ?? Weather ?? WeatherNow.Friendly;
'''),
('''            if (_flights && now >= _askFlights && !_askingFlights) AskFlights(at);
''','''            if (_flights && now >= _askFlights && !_askingFlights) AskFlights(at);
            if (_flights && _with is { Gone: false } s && now - _since > Stays && now >= _askThere && !_askingThere) AskThere(s);
'''),
('''            Forget();
            Moved?.Invoke();''','''            Forget();
            (_with, _covered) = (null, false);
            Moved?.Invoke();'''),
])
sub(T+'OutsideView.cs',[
('''        Air.Fill(ref m, gone);
        if (_theme.Id != "planes") return;
''','''        if (_theme.Id != "planes") { Air.Fill(ref m, gone); return; }
'''),
('''        _drift -= Drift(_director, gone);
        m.Drift = new(_drift, 0, 0);
''','''        Air.Fill(ref m, gone, _director.Target, -Drift(_director, gone), _director.Near);
'''),
('''    private Vector2 _drift;
''',''),
])
sub('src/VibeCast/Planes/PlanesScreen.cs',[
('''        _air.Fill(ref m, gone);
        _air.Move(gone);
''','''        _air.Move(gone);
'''),
('''        _drift -= OutsideView.Drift(_director, gone);
        m.Drift = new(_drift, 0, 0);
''','''        _air.Fill(ref m, gone, _director.Target, -OutsideView.Drift(_director, gone), _director.Near);
'''),
('''        // The glass comes once the camera sits in the cockpit.
        var inside = _director.Target is not null && _director.View == PlaneView.Cockpit && _director.Arrived > 0.93f;
        if (inside != _inside) { _inside = inside; Ui.Animate(_glass, OpacityProperty, inside ? 0.9 : 0, inside ? 500 : 200); }
        if (_inside) _glass.Step(cam, _director.Target!);
''',''),
('    private readonly HeadUp _glass = new();\n    private bool _inside;\n',''),
('        _wide.Children.Add(_glass);\n',''),
])
p='src/VibeCast/Planes/PlaneParts.cs'; s=open(p,encoding='utf-8-sig',newline='').read()
a=s.index('/// <summary>In the cockpit: where the nose points'); b=s.index('/// <summary>One flight in the line at the bottom'); open(p,'w',encoding='utf-8',newline='').write(s[:a]+s[b:])
# shader
p=T+'planes.hlsl'
sub(p,[
('float2 blown(float t, float2 more) { return more + float2(t * 0.012 * (0.35 + Wind.w) * (Wind.x < 0 ? -1 : 1), t * 0.0015); }\n\nfloat2 blown(float t) { return blown(t, Drift.xy); }','/// How far the wind has carried them.\nfloat2 blown() { return Drift.xy; }'),
('blown(Time.x) - blown(Past.x, PastDrift.xy)','Drift.xy - PastDrift.xy'),
('z -= blown(t) * 0.8;','z -= blown() * 0.8;'),
('    l.grey = smoothstep(0.6, 1.0, Weather.x) * 0.75;\n    float full = 0.35 + 0.65 * (0.5 - 0.5 * cos(Moon.w * 2 * PI));','    // Over the clouds the sky is as blue as on a fine day.\n    l.grey = smoothstep(0.6, 1.0, Weather.x) * 0.75 * smoothstep(3.6, 2.3, Eye.y);\n    float full = 0.35 + 0.65 * (0.5 - 0.5 * cos(Moon.w * 2 * PI)) * smoothstep(-0.05, 0.10, Moon.y);'),
('(patch1 - 0.5) * 0.75 + Weather.x * 0.12)','(patch1 - 0.5) * 0.75 + (Holiday.w - 0.30) * 0.42)'),
('float2 at1','float2 at1') if False else ('float a = 0.35 + 2.1 *','float a = way + 2.1 *'),
('streak = Map.SampleLevel(Wrap, float2(p.x * 0.32 + p.y * 0.11, p.y * 1.9 - p.x * 0.65) / 6 + float2(t * 0.0004, 0), 0).w;','way = atan2(Drift.w, Drift.z), streak = Map.SampleLevel(Wrap, float2(dot(p, Drift.zw) * 0.34, dot(p, float2(-Drift.w, Drift.z)) * 2.0) / 6 - float2(t * 0.0004, 0), 0).w;'),
])
s=open(p,encoding='utf-8-sig',newline='').read(); s=s.replace('blown(Time.x)','blown()')
crlf='\r\n' in s; s=s.replace('\r\n','\n')
i=s.index('float4 Show(Point v) : SV_Target')
# keep doc comment lines before
j=i
while s[:j].rstrip('\n').split('\n')[-1].startswith('//'): j=s[:j].rstrip('\n').rfind('\n')+1
rain='''/// Rain and snow around the camera. The drops are on four pipes around it, which lie as the drops go: straight down where nobody moves, and towards who flies.
float3 falling(View e, Lamp l, float3 d, float3 c)
{
    float rain = Weather.y, snow = Weather.z, much = max(rain, snow) * smoothstep(Base + 0.55, Base + 0.05, e.o.y);
    if (much < 0.01) return c;
    float each = length(Rush.xyz), white = snow > rain ? 1 : 0; float3 w = Rush.xyz / max(each, 1e-3);
    float3 s = normalize(cross(abs(w.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0), w)), b = cross(w, s);
    float on = dot(d, w), off = sqrt(max(1 - on * on, 1e-4)), round1 = atan2(dot(d, b), dot(d, s)) / (2 * PI) + 0.5, px = Size.w / e.k, all = 0;
    [unroll] for (int i = 0; i < 4; i++)
    {
        float r = 1.6 * pow(1.9, i), n = floor(70 * pow(1.55, i));
        float2 q = float2(round1 * n, r * on / off / each - Rush.w), cell = floor(q), f = q - cell; cell.y = cell.y - 512 * floor(cell.y / 512);
        float2 h = hash2(cell + i * 37.3);
        float thin = max(lerp(0.0016, 0.0060, white) / r, px * 0.8), wide = abs(f.x - 0.2 - 0.6 * h.x) * 2 * PI / n * off;
        float tall = lerp(0.20, 0.05, white) * (0.6 + 0.8 * h.y), up = abs(f.y - 0.3 - 0.4 * h.y);
        all += smoothstep(thin, thin * 0.35, wide) * smoothstep(tall, tall * 0.3, up) * step(frac(h.x * 57.3 + h.y * 11.7), much * 0.55) * saturate(lerp(0.0016, 0.0060, white) / r / px * 1.6 + 0.15);
    }
    all *= smoothstep(0.03, 0.22, off);
    float3 light = air(normalize(float3(d.x, 0.30, d.z))) * 1.15 + l.light * 0.012;
    return lerp(c, light, saturate(all * lerp(0.34, 0.80, white)));
}

'''
s=s[:j]+rain+s[j:]
k=s.index('float4 Show(Point v) : SV_Target'); e=s.index('\n}\n',k); body=s[k:e]
body=body.replace('if (k3.a < 0.004) return float4(k3.rgb, 0);','if (k3.a < 0.004) return float4(falling(e, l, along(e, v.uv), k3.rgb), 0);').replace('return float4(max(c * k3.a + k3.rgb, 0), 0);','return float4(falling(e, l, d, max(c * k3.a + k3.rgb, 0)), 0);')
s=s[:k]+body+s[e:]
s=s.replace('//CABIN<\n','').replace('//CABIN>\n','').replace('//CABIN>','')
open(p,'w',encoding='utf-8',newline='').write(s.replace('\n','\r\n') if crlf else s)
# shots
sub('tools/ThemeShots/Program.cs',[('''        m.Holiday = new(Key("holiday", 0), Key("white", 0), Key("low", 0), 0);
''','''        m.Holiday = new(Key("holiday", 0), Key("white", 0), Key("low", 0), Key("ice", 0.3f));
        // Airplanes has them where they truly are. The day of the year comes from the season.
        if (parts[0] == "planes") ThemeSky.True(ref m, new DateTimeOffset(2026, 3, 20, 0, 0, 0, TimeSpan.Zero).AddDays(MathF.Round(Key("season", 1.6f) * 91.3f)).AddHours(hour), Key("lat", 45), 0);
        var windy = Key("from", 260) * MathF.PI / 180;
        m.Drift = new(0, 0, -MathF.Sin(windy), -MathF.Cos(windy));
        m.Rush = new(Key("rx", 0.4f), Key("ry", -1.5f), Key("rz", 0), 3.3f);
''')])
