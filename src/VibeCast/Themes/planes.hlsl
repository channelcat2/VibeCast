// The aircraft around a place, over a land that nobody has a map of. One measure is a twelfth of how far it looks.
// Things are planes (More.w = 0), their trails (1) and the thin line from a plane down to the land (2).
// It is drawn in steps, see ThemeSteps.cs: MakeMap, MakeShape and MakeLand once, then for each picture Sky, Clouds, Show with the things, Down and Up for the
// glow, and Finish. Until Finish all colours are light as it is outside, without a limit.

static const float Edge = 12, Base = 0.62, Reach = 62;

Texture3D<float4> Shape : register(t1);  // Billows, and finer ones in three sizes.
Texture2D<float4> Land : register(t2);   // How high it is, how that changes to the right and ahead, and how wet it is.
Texture2D<float4> Map : register(t3);    // Where clouds are, where they tower, and two free noises.
Texture2D<float4> AirAt : register(t4);  // The sky in each direction.
Texture2D<float4> CloudAt : register(t5);// The light of the clouds, and how much of what is behind them comes through.
Texture2D<float> CloudFar : register(t6);
Texture2D<float4> Scene : register(t7);  // Everything. Its last number says what stays bright while the page lies over it.
Texture2D<float4> Glow : register(t8);
cbuffer Steps : register(b2) { float4 Past; float4 Part; }; // Time and way of the page in the picture before, a count, how much a new picture counts. Sizes.

struct Eye { float3 o, f, r, u; };
Eye camera(float t, float open)
{
    Eye e;
    float a = 0.10 * sin(t * 0.021);
    // Low over the land while the page is there, so that the horizon is just over the tiles, and higher up when it is not.
    e.o = float3(13 * sin(a), lerp(2.7, 5.6, open), -13 * cos(a));
    e.f = normalize(float3(-sin(a), -lerp(0.185, 0.200, open), cos(a)));
    e.r = normalize(cross(float3(0, 1, 0), e.f));
    e.u = cross(e.f, e.r);
    return e;
}
Eye camera() { return camera(Time.x, Time.w); }
float3 along(Eye e, float2 uv) { float2 p = place(uv); return normalize(e.f * 1.25 + e.r * p.x + e.u * (0.5 - p.y)); }

// ---- Light ----

static const float3 Blue = float3(5.8, 13.5, 33.1) * 1e-3;
float murk() { return 0.0055 * (1 + 5 * Weather.w + 1.5 * max(Weather.y, Weather.z)); }

/// What is left of the light of the sun so many kilometres up, when it stands h degrees high.
float3 sunlight(float km, float h)
{
    float e = h + sqrt(max(km, 0)) * 1.0, up = max(e, 0);
    float mass = 1 / (sin(up * PI / 180) + 0.50572 * pow(up + 6.07995, -1.6364));
    float3 thick = Blue * 8 * exp(-km / 8) + murk() * 1.3 * exp(-km / 1.2) + float3(0.0098, 0.028, 0.0013) * 1.2;
    return exp(-thick * mass) * (e < 0 ? exp(e * 0.8) : 1);
}

struct Lamp { float3 to, light; float day, night, grey; };
/// What shines: the sun, and at night the moon.
Lamp lamp()
{
    Lamp l; float h = Sun.w;
    l.day = smoothstep(-6, 12, h); l.night = smoothstep(0, -12, h);
    l.grey = smoothstep(0.6, 1.0, Weather.x) * 0.75;
    float full = 0.35 + 0.65 * (0.5 - 0.5 * cos(Moon.w * 2 * PI));
    if (h > -8) { l.to = normalize(Sun.xyz + float3(0, 0.03, 0)); l.light = sunlight(4, h) * 15; }
    else { l.to = normalize(float3(Moon.x, max(Moon.y, 0.12), Moon.z)); l.light = float3(0.55, 0.72, 1.0) * 0.16 * full * smoothstep(-8, -12, h); }
    return l;
}

float hg(float mu, float g) { float k = 1 + g * g - 2 * g * mu; return (1 - g * g) / (k * sqrt(k)) / (4 * PI); }

static const float Wideness = 1.7;
float2 airuv(float3 d)
{
    float up = asin(clamp(d.y, -1, 1)) / (PI / 2);
    return float2(atan2(d.x, max(d.z, 1e-4)) / Wideness * 0.5 + 0.5, 0.5 + 0.5 * sign(up) * sqrt(abs(up)));
}
float3 air(float3 d) { return AirAt.SampleLevel(Clamp, airuv(d), 0).rgb; }

/// The sky with the glare around the sun. What is far away fades into this.
float3 glare(Lamp l, float3 d)
{
    float gap = acos(clamp(dot(d, Sun.xyz), -1, 1));
    return sunlight(5, Sun.w) * (1.6 * exp(-gap * 34) + 0.30 * exp(-gap * 9)) * smoothstep(-3, 0, Sun.w) * (1 - 0.93 * l.grey);
}
float3 veil(Lamp l, float3 d) { d = normalize(float3(d.x, 0.010, d.z)); return air(d) + glare(l, d); }
float3 fading(float s) { return 1 - exp(-pow(s * float3(0.0125, 0.0155, 0.0205) * (1 + 3 * Weather.w), 1.45)); }

float4 Sky(Point v) : SV_Target
{
    float az = (v.uv.x * 2 - 1) * Wideness, s = v.uv.y * 2 - 1, el = s * abs(s) * PI / 2;
    float3 d = float3(sin(az) * cos(el), sin(el), cos(az) * cos(el));
    Lamp l = lamp();
    float mu = dot(d, Sun.xyz), g = murk();
    float blue = 3 / (16 * PI) * (1 + mu * mu), white = hg(mu, 0.80) * 0.75 + hg(mu, 0.2) * 0.25;
    const float R = 6371, up = 5;
    float3 c = 0, thick = 0; float t = 0;
    float most = el > 0 ? 70 / (sin(el) + 0.075) : min(up / max(-sin(el), 1e-3), 420);
    for (int i = 0; i < 24; i++)
    {
        float a = (i + 1) / 24.0, to = most * a * a, step1 = to - t, m = t + step1 * 0.5;
        float r = R + up, h = max(sqrt(r * r + m * m + 2 * r * m * sin(el)) - R, 0);
        float dr = exp(-h / 8), dm = exp(-h / 1.2) + 0.02 * exp(-h / 8);
        float3 one = Blue * dr + g * 1.1 * dm + float3(0.65, 1.88, 0.085) * 1e-3 * max(0, 1 - abs(h - 25) / 15);
        float3 on = sunlight(h, Sun.w);
        float3 many = sunlight(h + 6, Sun.w + 1.5);
        c += exp(-thick - one * step1 * 0.5) * (on * (Blue * dr * blue + g * dm * white) + many * (Blue * dr + g * dm) * 0.035) * step1;
        thick += one * step1; t = to;
    }
    c *= 15;
    // Air glows a little at night, and more over the horizon.
    float low = exp(-abs(el) * 5);
    c += (lerp(float3(0.0022, 0.0046, 0.0125), float3(0.010, 0.017, 0.032), low) + float3(0.10, 0.13, 0.19) * 0.05 * pow(saturate(dot(d, Moon.xyz)), 8)) * l.night;
    float3 dull = dot(c, float3(0.3, 0.55, 0.15)) * float3(0.86, 0.97, 1.12);
    c = lerp(c, dull * 0.75, l.grey);
    return float4(c, 1);
}

// ---- What is made once ----

RWTexture3D<unorm float4> OutShape : register(u0);
RWTexture2D<unorm float4> OutMap : register(u0);
RWTexture2D<float4> OutLand : register(u0);

float3 any3(int3 p, int n) { p = ((p % n) + n) % n; float3 q = frac(p * float3(0.1031, 0.1030, 0.0973) + 0.137); q += dot(q, q.yxz + 33.33); return frac((q.xxy + q.yxx) * q.zyx); }
/// Both come back to where they began after n, so that they can lie beside themselves.
float cells(float3 p, int n)
{
    p *= n; int3 i = floor(p); float3 f = frac(p); float best = 1;
    for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) { float3 q = float3(x, y, z) + any3(i + int3(x, y, z), n) - f; best = min(best, dot(q, q)); }
    return 1 - sqrt(best);
}
float soft(float3 p, int n)
{
    p *= n; int3 i = floor(p); float3 f = frac(p); float3 w = f * f * f * (f * (f * 6 - 15) + 10); float s = 0;
    [unroll] for (int k = 0; k < 8; k++)
    {
        int3 c = int3(k & 1, (k >> 1) & 1, k >> 2);
        float3 g = any3(i + c, n) * 2 - 1, u = lerp(1 - w, w, c);
        s += dot(g, f - c) * u.x * u.y * u.z;
    }
    return s;
}
[numthreads(4, 4, 4)] void MakeShape(uint3 id : SV_DispatchThreadID)
{
    float3 p = (id + 0.5) / 96;
    float w = cells(p, 4) * 0.625 + cells(p, 8) * 0.25 + cells(p, 16) * 0.125;
    float s = 0, a = 1; int n = 4; for (int i = 0; i < 4; i++) { s += soft(p, n) * a; a *= 0.5; n *= 2; }
    s = saturate(s * 0.62 + 0.5);
    float billow = saturate((s - (w - 1)) / (2 - w)); // Smooth noise swollen by round cells.
    OutShape[id] = float4(billow, cells(p, 6) * 0.6 + cells(p, 12) * 0.4, cells(p, 12) * 0.6 + cells(p, 24) * 0.4, soft(p, 8) * 0.5 + 0.5);
}

float round2(float2 p, int n) { return soft(float3(p, 0.37), n); }
[numthreads(8, 8, 1)] void MakeMap(uint3 id : SV_DispatchThreadID)
{
    float2 p = (id.xy + 0.5) / 512;
    float a = 1; int n = 4; float4 s = 0;
    for (int i = 0; i < 6; i++) { s += float4(round2(p, n), round2(p + 0.31, max(n / 2, 2)), round2(p + 0.62, n), round2(p.yx + 0.17, n)) * a; a *= 0.52; n *= 2; }
    float w = cells(float3(p, 0.5), 7) * 0.6 + cells(float3(p, 0.2), 15) * 0.4;
    s = saturate(s * 0.72 + 0.5);
    OutMap[id.xy] = float4(saturate(s.x * 0.72 + (w - 0.42) * 0.62), s.yzw);
}

/// The land is kept as it looks from here: fine where it is near, and coarse far away.
static const float2 From = float2(0, -17);
static const float Deep2 = 3.4542; // log(1 + 92 / 3)
float2 landuv(float2 p) { float2 q = p - From; float z = max(q.y, 0.01); return float2(q.x / (z * 1.5 + 3.5) * 0.5 + 0.5, log(1 + z / 3) / Deep2); }

/// Noise and how it changes.
float3 slope(float2 p)
{
    float2 i = floor(p), f = frac(p), u = f * f * f * (f * (f * 6 - 15) + 10), du = 30 * f * f * (f * (f - 2) + 1);
    int2 k = (int2)i;
    float a = Chance.Load(int3(k & 255, 0)).x, b = Chance.Load(int3((k + int2(1, 0)) & 255, 0)).x, c = Chance.Load(int3((k + int2(0, 1)) & 255, 0)).x, d = Chance.Load(int3((k + 1) & 255, 0)).x;
    return float3(a + (b - a) * u.x + (c - a) * u.y + (a - b - c + d) * u.x * u.y, du * (float2(b - a, c - a) + (a - b - c + d) * u.yx));
}
/// Mountains as rain leaves them: smooth where they are steep, and rough on their ridges.
float worn(float2 p, int n)
{
    float a = 0, b = 1; float2 d = 0;
    for (int i = 0; i < n; i++) { float3 s = slope(p); d += s.yz; a += b * s.x / (1 + dot(d, d)); b *= 0.5; p = mul(Askew, p) * 2; }
    return a;
}
float rough(float2 p, int n) { float s = 0, a = 0.5; for (int i = 0; i < n; i++) { s += a * slope(p).x; p = mul(Askew, p) * 2.03 + 7.1; a *= 0.5; } return s; }

float raised(float2 p)
{
    float r = length(p);
    float2 bend = float2(rough(p * 0.11 + 3, 4), rough(p * 0.11 + 40, 4)) - 0.5;
    float shore = rough(p * 0.085 + 11.3 + bend * 0.9, 9) - 0.462;
    shore += 0.16 * exp(-dot(p - float2(-0.6, 0.8), p - float2(-0.6, 0.8)) / 9) - 0.12 * exp(-dot(p - float2(4.6, -3.2), p - float2(4.6, -3.2)) / 14);
    shore += 0.10 * smoothstep(16, 34, r); // Mountains behind the sea.
    float land = saturate(shore * 7);
    float h = shore < 0 ? shore * 0.6 : 0.006 + shore * 0.10;
    float mount = smoothstep(0.40, 0.66, rough(p * 0.075 + 70, 4) + 0.16 * smoothstep(10, 30, r)) * smoothstep(5.5, 15, r) * land;
    h += land * 0.10 * pow(worn(p * 0.62 + 5, 9), 2) * smoothstep(0.6, 3.5, r);
    h += mount * pow(worn(p * 0.27 + 31, 11), 1.6) * (0.62 + 0.40 * smoothstep(16, 36, r));
    h = h > 1.2 ? 1.2 + 1.1 * (1 - exp(-(h - 1.2) / 1.1)) : h;
    // Rivers run where it is low.
    float2 q = p + bend * 2.2;
    float bed = abs(rough(q * 0.17 + 60, 5) - 0.47);
    float wide = 0.0022 + 0.0022 * rough(p * 0.5, 2);
    h = lerp(h, -0.004, smoothstep(wide * 1.7, wide, bed) * smoothstep(0.17, 0.09, h) * step(0, shore));
    return h;
}
[numthreads(8, 8, 1)] void MakeLand(uint3 id : SV_DispatchThreadID)
{
    float2 uv = (id.xy + 0.5) / 2048;
    float z = (exp(uv.y * Deep2) - 1) * 3;
    float2 p = From + float2((uv.x * 2 - 1) * (z * 1.5 + 3.5), z);
    float e = max((z * 1.5 + 3.5) / 1024, (z + 3) * Deep2 / 2048);
    float h = raised(p), wet = rough(p * 0.55 + 17, 6);
    OutLand[id.xy] = float4(h, (raised(p + float2(e, 0)) - raised(p - float2(e, 0))) / (2 * e), (raised(p + float2(0, e)) - raised(p - float2(0, e))) / (2 * e), wet);
}

// ---- Clouds ----

float2 blown(float t) { return float2(t * 0.012 * (0.35 + Wind.w) * (Wind.x < 0 ? -1 : 1), t * 0.0015); }

/// Where clouds stand: how much of them, and how high they reach.
float2 field(float2 p)
{
    float4 m = Map.SampleLevel(Wrap, (p - blown(Time.x)) / 21, 0);
    float2 tall = Map.SampleLevel(Wrap, (p - blown(Time.x)) / 21, 3.2).yz; // Without its small bumps, which would become spires.
    float r = length(p - float2(0, -13));
    float much = m.x + lerp(-0.13, 0.30, pow(saturate(Weather.x), 1.2)) + 0.05 * smoothstep(12, 40, r);
    much = saturate((much - 0.50) * 3.4);
    // Far away some tower up, over the horizon. Not on a fine day, when they would be thin as needles.
    float tower = lerp(0.12, 1, smoothstep(0.42, 0.72, Weather.x)) * smoothstep(0.52, 0.70, tall.x + 0.10 * Weather.x) * smoothstep(17, 27, r);
    return float2(much, Base + 0.24 + 0.80 * (1 - (1 - much) * (1 - much)) * (0.55 + 0.6 * tall.y) + 2.7 * tower * (0.25 + 0.95 * saturate((tall.y - 0.25) * 1.8)) * smoothstep(0.12, 0.75, much) * smoothstep(0.44, 0.56, Map.SampleLevel(Wrap, (p - blown(Time.x)) / 21, 2.6).x + 0.12 * Weather.x));
}
float thickness(float3 p, float2 at, bool fine, float lod)
{
    float h = (p.y - Base) / (at.y - Base);
    if (h <= 0 || h >= 1 || at.x <= 0) return 0;
    float form = saturate(h * 9) * saturate((1 - h * h * h) * 1.25);
    float3 q = p - float3(blown(Time.x).x, 0, blown(Time.x).y);
    float much = at.x * form;
    float3 b = Shape.SampleLevel(Wrap, q * float3(0.46, 0.60, 0.46), lod).xyz;
    float n = b.x * 0.80 + b.y * 0.20;
    float d = saturate((n - (1 - much) * 0.86) / 0.42) * saturate(much * 3);
    if (d <= 0) return 0;
    if (fine)
    {
        float3 f = Shape.SampleLevel(Wrap, q * 1.25 + float3(0, -Time.x * 0.004, 0), lod).xyz;
        float w = f.y * 0.50 + f.z * 0.50;
        if (lod < 0.2) w = lerp(w, Shape.SampleLevel(Wrap, q * 3.7 + 0.3, 0).z, 0.38);
        w = lerp(1 - w, w, saturate(h * 5)); // Threads underneath, and billows above.
        d = saturate((d - (1 - w) * 0.80 * (1 - 0.55 * d)) / 0.50);
    }
    return d;
}

float town(float2 p) { return max(exp(-dot(p, p) * 0.42) * (0.35 + 1.1 * Map.SampleLevel(Wrap, p / 6 + 0.1, 1).z), 0.9 * smoothstep(0.66, 0.84, Map.SampleLevel(Wrap, p / 11 + 0.4, 1).w)); }

struct Two { float4 c : SV_Target0; float far : SV_Target1; };
Two Clouds(Point v)
{
    Eye e = camera(); Lamp l = lamp();
    // Within the pixel another place each time, for smooth edges.
    float2 off = frac(Past.z * float2(0.7548777, 0.5698403)) - 0.5;
    float2 uv = v.uv + off / Part.xy;
    float3 d = along(e, uv);
    Two o; o.c = float4(0, 0, 0, 1); o.far = Reach;
    const float top = 4.6;
    float s, end;
    // Near the camera none reaches higher than this, and what towers is far away.
    const float near = 1.95, away = 16.5;
    if (d.y < 0) { s = min((near - e.o.y) / d.y, max(away, (top - e.o.y) / d.y)); end = min((Base - e.o.y) / d.y, Reach); }
    else { s = away; end = e.o.y > top ? 0 : min((top - e.o.y) / max(d.y, 1e-4), Reach); }
    if (d.y > 0.16) end = 0;
    float start = s;
    float grain = frac(52.9829189 * frac(dot(v.at.xy + 5.588238 * fmod(Past.z, 64), float2(0.06711056, 0.00583715))));
    float mu = dot(d, l.to);
    float3 upper = air(normalize(float3(0.2, 1, 0.5))) * 1.25 + air(normalize(float3(-0.4, 0.25, 0.8))) * 0.35, lower = air(normalize(float3(0.8, 0.03, 0.4))) * 0.42;
    float3 phase = float3(hg(mu, 0.78) * 0.62 + hg(mu, -0.10) * 0.75, hg(mu, 0.42) * 0.50, hg(mu, 0.10) * 0.26);
    float thick = 24 * lerp(1, 1.3, Weather.x);
    float3 c = 0; float through = 1, far = 0, weight = 0;
    float flash = Wind.y * step(0.93, hash1(floor(Time.x * 3))) * (0.4 + 0.6 * frac(Time.x * 9));
    s += (0.03 + 0.022 * s) * grain;
    int blank = 0;
    float lean = 1 + 1.6 * Holiday.z; // Longer steps on a slow graphics card.
    if (end > start) for (int i = 0; i < 150 && s < end; i++)
    {
        float step1 = (0.026 + 0.0115 * s) * lean;
        float3 p = e.o + d * s;
        float2 at = field(p.xz);
        float over = p.y - at.y;
        if (at.x <= 0 || over > 0)
        {
            // Nothing here: as far as is safe at once.
            float any1 = frac(grain + i * 0.618);
            s += max(step1 * (1.6 + 0.8 * any1), over > 0 && d.y < 0 ? min(over * (0.35 + 0.35 * any1) / max(-d.y, 0.05), 1.2) : 0); blank = 4; continue;
        }
        float lod = saturate(s * 0.03 - 0.2) * 2.5;
        float a = thickness(p, at, s < 34, lod);
        if (a <= 0.002) { s += step1 * (blank > 2 ? 1.7 : 1); blank++; continue; }
        if (blank > 2) { s -= step1 * 1.2 * frac(grain + i * 0.618); blank = 0; continue; } // Went in with a long step: back a bit.
        blank = 0;
        // How much of it lies between here and the sun.
        float sum = 0, g = 0.035, w = 0;
        for (int k = 0; k < (Holiday.z > 0 ? 3 : 5); k++) { w += g; float3 q = p + l.to * w; sum += thickness(q, field(q.xz), k < 2, lod + 0.5) * g; g *= 2.0; }
        float deep = sum * thick;
        float h = saturate((p.y - Base) / max(at.y - Base, 0.1));
        float3 bright = l.light * (phase.x * exp(-deep) + phase.y * exp(-deep * 0.28) + phase.z * exp(-deep * 0.06)) * 5.6;
        bright *= lerp(1, 1 - exp(-a * 7), 0.45 * saturate(0.6 - 0.6 * mu)); // Dark edges with the sun behind whoever looks.
        float3 round = lerp(lower, upper, smoothstep(0, 0.9, h)) * lerp(0.34, 0.95, h);
        bright = lerp(bright, dot(bright, 0.333), l.grey) * (1 - 0.72 * l.grey);
        float3 k2 = bright + round * (1 - 0.25 * a);
        k2 += float3(1.0, 0.52, 0.20) * 0.10 * town(p.xz) * exp(-h * 3.5) * l.night;
        k2 += float3(0.7, 0.8, 1.2) * flash * 3 * exp(-pow(length(p.xz - float2(12 * hash1(floor(Time.x)) - 6, 9)) * 0.3, 2));
        float t2 = exp(-a * thick * step1);
        c += through * k2 * (1 - t2); far += through * (1 - t2) * s; weight += through * (1 - t2);
        through *= t2;
        if (through < 0.012) { through = 0; break; }
        s += step1;
    }
    if (weight > 0)
    {
        far /= weight;
        float3 fade = fading(far * 0.85);
        float3 behind = veil(l, d);
        c = c * (1 - fade) + behind * fade * (1 - through);
        float gone = smoothstep(Reach * 0.72, Reach * 0.98, far);
        c *= 1 - gone; through = lerp(through, 1, gone);
        o.far = far;
    }
    o.c = float4(c, through);
    // Together with the ones before, seen from where they were drawn.
    Eye b = camera(Past.x, Past.y);
    float3 q = e.o + along(e, v.uv) * min(o.far, 40) - b.o;
    float z = dot(q, b.f); float2 was = float2(dot(q, b.r) / z * 1.25 / (Size.x * Size.w) + 0.5, 0.5 - dot(q, b.u) / z * 1.25);
    float share = all(abs(was - 0.5) < 0.5) && z > 0 ? Past.w : 1;
    float4 old = CloudAt.SampleLevel(Clamp, was, 0);
    o.c = lerp(old, o.c, share); o.far = lerp(CloudFar.SampleLevel(Clamp, was, 0), o.far, share);
    return o;
}

/// How much of the light comes through the clouds down to the land.
float shaded(float3 p, Lamp l)
{
    float2 q = p.xz + l.to.xz * (Base + 0.22 - p.y) / max(l.to.y, 0.14);
    float2 at = field(q);
    float n = Shape.SampleLevel(Wrap, (float3(q.x, Base + 0.2, q.y) - float3(blown(Time.x).x, 0, blown(Time.x).y)) * float3(0.46, 0.60, 0.46), 1).x;
    return 1 - 0.78 * smoothstep(0, 0.35, n - (1 - at.x) * 0.86);
}

// ---- The land ----

float height(float2 p) { return Land.SampleLevel(Clamp, landuv(p), 0).x; }

/// Fields between hedges. What it is of, and how near its edge.
float3 plots(float2 p)
{
    float2 i = floor(p), f = frac(p), of = 0; float a = 9, b = 9;
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
    {
        float2 g = float2(x, y), q = abs(g + 0.15 + 0.7 * hash2(i + g) - f); float d = max(q.x, q.y) + 0.25 * min(q.x, q.y);
        if (d < a) { b = a; a = d; of = i + g; } else b = min(b, d);
    }
    return float3(of, b - a);
}

float3 ground(Eye e, Lamp l, float3 d, float s, float3 p)
{
    float px = s * Size.w / 1.25, wideness = px / max(-d.y, 0.05);
    float2 at = landuv(p.xz);
    float lod = max(0, log2(wideness * 2048 / ((p.z - From.y + 3) * Deep2)) * 0.55);
    float4 g = Land.SampleLevel(Clamp, at, lod);
    float fine = saturate(1 - px * 26);
    float sn = fmod(Time.z + 0.3, 4), autumn = saturate(1 - abs(sn - 2.5) * 1.5), winter = saturate(1 - abs(sn - 3.55) * 1.6);
    float3 n = normalize(float3(-g.y, 1, -g.z));
    float r = length(p.xz);
    float3 under = air(normalize(float3(0.1, 1, 0.3))) * 1.5 + air(normalize(float3(-0.6, 0.2, 0.6))) * 0.7;
    float built = town(p.xz) * smoothstep(0.35, 0.15, length(g.yz)) * step(0.001, g.x);
    float light = shaded(p, l) * (1 - 0.9 * l.grey);
    float3 c;
    if (g.x < 0.0006 && g.x > -9)
    {
        // Water: what is in it near the shore, the sky above it, and the sun on its waves.
        float2 w = p.xz * 17 + blown(Time.x) * 17;
        float swell = Map.SampleLevel(Wrap, p.xz / 5.3 + Time.x * 0.0006, 0).z;
        float near = saturate(1.3 - wideness * 11);
        float3 m = normalize(float3((noise(w + Time.x * 0.10) - 0.5) * 0.045 * near + (noise(w * 3.1 - Time.x * 0.16) - 0.5) * 0.07 * fine * near, 1, (noise(w + 31 - Time.x * 0.08) - 0.5) * 0.045 * near + (noise(w * 3.1 + 9) - 0.5) * 0.07 * fine * near));
        float f = 0.02 + 0.98 * pow(1 - saturate(dot(m, -d)), 5);
        float3 up = reflect(d, m); up.y = abs(up.y) + 0.02;
        float shore = saturate(1 + g.x * 26);
        float3 deep = lerp(float3(0.004, 0.022, 0.045), float3(0.020, 0.105, 0.110), pow(shore, 3));
        c = deep * (l.light * 0.10 * light + under * 0.55) * (0.8 + 0.4 * swell) + air(normalize(up)) * f * 0.85;
        float3 h = normalize(l.to - d); float rough1 = 0.10 + 0.05 * swell, tan2 = (1 - h.y * h.y) / (h.y * h.y);
        float spark = lerp(1, 0.55 + 1.8 * pow(noise(w * 2.6 + Time.x * 0.5), 3), fine);
        c += l.light * light * exp(-tan2 / (rough1 * rough1)) / (4 * PI * rough1 * rough1) * f * spark * 0.55;
        c += (l.light * 0.10 + under * 0.3) * light * smoothstep(0.975, 1, shore) * (0.35 + 0.65 * noise(p.xz * 60)) * 0.5;
    }
    else
    {
        float2 q = p.xz * 4.6 + 0.7 * (Map.SampleLevel(Wrap, p.xz / 9, 0).zw - 0.5) * 4;
        float3 f = plots(q); float2 k = hash2(f.xy); float k2 = hash(f.xy + 7.7);
        float3 crop = lerp(float3(0.075, 0.125, 0.032), float3(0.235, 0.200, 0.078), k.x * k.x);
        crop = lerp(crop, float3(0.034, 0.072, 0.022), step(0.62, k.y)); crop = lerp(crop, float3(0.115, 0.078, 0.046), step(0.86, k2));
        crop = lerp(crop, float3(0.150, 0.112, 0.056), autumn * 0.5 * k2); crop = lerp(crop, float3(0.105, 0.096, 0.066), winter * 0.55);
        float a = k.x * 6.28, rows = sin(dot(p.xz, float2(cos(a), sin(a))) * 330);
        crop *= 1 + 0.10 * rows * saturate(1 - px * 110) * step(0.3, k2);
        crop = lerp(float3(0.085, 0.108, 0.040), crop, saturate(1.35 - g.x * 7)); // Meadows on the hills.
        float mottled = noise(p.xz * 30) * 0.6 + noise(p.xz * 75) * 0.4;
        float3 trees = lerp(float3(0.014, 0.034, 0.012), float3(0.034, 0.058, 0.020), mottled);
        trees = lerp(trees, lerp(float3(0.115, 0.045, 0.012), float3(0.140, 0.090, 0.018), mottled), autumn * 0.55); trees = lerp(trees, float3(0.045, 0.042, 0.030), winter * 0.4);
        float wood = smoothstep(0.475, 0.500, g.w + 0.05 * (noise(p.xz * 11) - 0.5) + 0.12 * length(g.yz) - built * 0.2);
        wood = max(wood, smoothstep(0.075, 0.035, f.z) * step(0.35, hash(f.xy + 3)) * saturate(1 - px * 40) * 0.8); // Hedges.
        c = lerp(crop, trees, wood * smoothstep(0.52, 0.34, g.x));
        n = normalize(n + float3(noise(p.xz * 42) - 0.5, 0, noise(p.xz * 42 + 50) - 0.5) * (0.10 + 0.55 * wood) * fine);
        float steep = length(g.yz);
        float3 rock = lerp(float3(0.120, 0.108, 0.096), float3(0.230, 0.205, 0.180), noise(float2(p.x * 3, g.x * 46)) * 0.7 + 0.3 * mottled);
        c = lerp(c, rock, smoothstep(0.55, 0.95, steep + max(0, g.x - 0.28) * 1.4 + (mottled - 0.5) * 0.3));
        float line1 = lerp(0.62, 0.30, winter) + 0.10 * (g.w - 0.5) * 2;
        float white = smoothstep(line1, line1 + 0.09, g.x + (mottled - 0.5) * 0.09 - steep * 0.10);
        white = max(white, Holiday.y * (0.90 - 0.45 * wood) * smoothstep(1.6, 0.9, steep));
        c = lerp(c, float3(0.74, 0.79, 0.86), white);
        c = lerp(c, float3(0.30, 0.26, 0.19), smoothstep(0.0045, 0.0010, g.x) * 0.8); // Sand.
        // Houses along their streets.
        float2 u = mul(turn(0.4), p.xz) * 44, cell = floor(u); float2 q2 = hash2(cell);
        float house = step(0.35, q2.x) * inside(box(frac(u) - 0.5, 0.18 + 0.16 * q2), 0.12 + px * 44);
        float3 roofs = lerp(float3(0.17, 0.17, 0.165), lerp(float3(0.27, 0.19, 0.15), float3(0.37, 0.37, 0.37), smoothstep(0.2, 0.5, q2.y)), house);
        c = lerp(c, lerp(c, lerp(float3(0.225, 0.215, 0.20), roofs, 0.55) * (0.75 + 0.5 * Map.SampleLevel(Wrap, p.xz / 2.3, 0).z), 0.80), smoothstep(0.25, 0.85, built + (mottled - 0.5) * 0.5) * (1 - 0.8 * white));
        // Its shadow on itself, long ones when the sun is low.
        float dark = 1, w = 0.03 + px;
        for (int i = 0; i < 9; i++) { float3 o = p + l.to * w; dark = min(dark, 1 + (o.y - height(o.xz)) * 26 / (0.4 + w * 3)); w *= 1.6; }
        light *= saturate(dark);
        float open = saturate(0.55 + 0.45 * n.y);
        c *= l.light * saturate(dot(n, l.to)) * light * 0.55 + under * open * 0.50 + l.light * 0.012;
        // Lights at night: warm streets, white places, and the glow over them.
        float seen = saturate(l.night * 1.15 + smoothstep(6, -4, Sun.w) * 0.35);
        if (seen > 0.01)
        {
            float2 z = mul(turn(0.4), p.xz) * 20, j = floor(z), h = hash2(j), m = frac(z) - 0.5 - (h - 0.5) * 0.5;
            float size = max(0.10, px * 20 * 0.55), dot1 = exp(-dot(m, m) / (size * size)) * min(1, 0.010 / (size * size));
            float much = smoothstep(0.12, 0.9, built), one = step(h.x, 0.018 + 0.95 * much);
            float2 st = abs(frac(mul(turn(0.4), p.xz) * 3.2) - 0.5);
            float street = exp(-min(st.x, st.y) * 60) * much * (0.35 + 0.65 * noise(p.xz * 14));
            float road = exp(-abs(Map.SampleLevel(Wrap, p.xz / 23 + 0.2, 0).w - 0.5) * 420) * 0.22 * (0.4 + 0.6 * noise(p.xz * 22));
            c += (lerp(float3(1.0, 0.50, 0.17), float3(0.9, 0.95, 1.1), step(0.82, h.y)) * dot1 * one * (1.0 + 5 * much) * 1.4 + float3(1.0, 0.47, 0.15) * (street * 0.55 + road + much * much * 0.05)) * seen * 0.62;
        }
    }
    // The rings of a radar, hardly there: how far it is, and which way is north.
    float lines = 0, rp = max(wideness * abs(p.z) / max(r, 0.1) + px * abs(p.x) / max(r, 0.1), 1e-4);
    for (int i2 = 1; i2 <= 3; i2++) lines += inside(abs(r - Edge * i2 / 3) - rp * 0.4, rp * 1.4) * (i2 == 3 ? 0.8 : 0.45);
    float wave = frac(Time.x / 11) * Edge * 1.1;
    lines += exp(-pow((r - wave) * 2.2, 2)) * 0.22 * smoothstep(Edge * 1.1, Edge * 0.3, wave);
    float3 ink = float3(0.45, 0.80, 1.0);
    c += ink * lines * (0.10 * l.day + 0.022) * (0.35 + 0.65 * Time.w);
    // The place itself.
    float beat = frac(Time.x / 3.4);
    c += float3(1.0, 0.62, 0.16) * (exp(-r * r * 420) * 2.2 + exp(-r * 7) * 0.12 + exp(-pow((r - beat * 0.75) * 24, 2)) * 0.35 * (1 - beat) * (1 - beat)) * (0.25 + 0.75 * l.day);
    return c;
}

float4 Show(Point v) : SV_Target
{
    Eye e = camera(); Lamp l = lamp();
    float4 k3 = CloudAt.SampleLevel(Clamp, v.uv, 0);
    if (k3.a < 0.004) return float4(k3.rgb, 0); // Nothing of the rest is to be seen.
    float3 d = along(e, v.uv), c = lerp(air(normalize(float3(d.x, 0.010, d.z))), air(d), smoothstep(0, 0.07, d.y));
    float t = Time.x;
    if (d.y > -0.004)
    {
        float up = max(d.y, 0);
        if (l.night > 0.01)
        {
            float2 q = d.xy / (d.z + 0.4);
            float3 all = stars(q * 105, 0.30, t) * 0.10 + stars(q * 62 + 9, 0.10, t) * 0.30;
            float band = exp(-pow(dot(d, normalize(float3(0.5, 0.78, -0.30))) * 3.4, 2)) * clouds(q * 5 + 2, 5);
            c += (all + float3(0.30, 0.34, 0.50) * band * band * 0.10) * l.night * l.night * (1 - l.grey) * smoothstep(0, 0.12, up);
            float3 m = Moon.xyz; float size = 0.030;
            float3 mr = normalize(cross(float3(0, 1, 0), m)), mu = cross(m, mr);
            float2 face = moonface(float2(dot(d, mr), -dot(d, mu)) / size, Moon.w, Size.w / 1.25 / size);
            c = lerp(c, face.x * float3(1.0, 0.97, 0.90) * 1.7, face.y * l.night * (1 - 0.8 * l.grey));
        }
        // The sun, flat where it goes down, with the air burning around it.
        float gap = acos(clamp(dot(d, Sun.xyz), -1, 1));
        c += glare(l, d) + sunlight(5, Sun.w) * inside(gap - 0.0075, 0.003) * 170 * smoothstep(-3, 0, Sun.w) * (1 - 0.93 * l.grey);
        // Ice high up, drawn out by the wind.
        float2 z = d.xz / (up + 0.10); z -= blown(t) * 0.8;
        float2 bend = float2(noise(z * 0.5 + 5), noise(z * 0.5 + 25)) - 0.5;
        float2 k = mul(turn(0.35), z) + bend * 0.8;
        float sheet = clouds(k * float2(0.55, 1.6), 5), thread = clouds(k * float2(1.3, 5.0) + 11, 6), patch1 = noise(z * 0.36 + 13);
        float ice = smoothstep(0.46, 0.92, sheet * 0.50 + thread * 0.50 + (patch1 - 0.5) * 0.75 + Weather.x * 0.12) * smoothstep(0.0, 0.10, up);
        float mu2 = dot(d, l.to);
        float3 lit = l.light * (hg(mu2, 0.70) * 0.85 + hg(mu2, 0.0) * 0.9) * 1.5 * (1 - 0.8 * l.grey) + air(normalize(float3(d.x, 0.35, d.z))) * 0.5;
        c = lerp(c, lit, ice * 0.55);
    }
    else
    {
        // Down to the land: with steps as long as it is safe.
        float s = max(0, (e.o.y - 2.35) / -d.y), before = s; bool hit = false;
        for (int i = 0; i < 72; i++)
        {
            float3 p = e.o + d * s; float over = p.y - max(height(p.xz), 0);
            if (over < 0.0008 * s) { hit = true; break; }
            before = s; s += max(over / (0.55 - d.y), 0.003 * s);
            if (s > 78) break;
        }
        if (hit)
        {
            float a = before, b = s;
            for (int k = 0; k < 5; k++) { float m = (a + b) * 0.5; float3 p = e.o + d * m; if (p.y > max(height(p.xz), 0)) a = m; else b = m; }
            s = b;
            c = ground(e, l, d, s, e.o + d * s);
        }
        s = min(s, 78);
        float3 fade = fading(s * (1 + 0.6 * max(Weather.y, Weather.z)));
        fade = max(fade, smoothstep(44, 72, s));
        c = lerp(c, veil(l, d), fade);
    }
    return float4(max(c * k3.a + k3.rgb, 0), 0);
}

// ---- Things ----

struct One { float4 where, way, look, more; };
cbuffer All : register(b1) { One Ones[128]; };

struct Spot { float4 at : SV_Position; float2 uv : TEXCOORD0; float3 ray : TEXCOORD1; nointerpolation uint id : TEXCOORD2; };

/// On the page: right, down, and how far ahead.
float3 flat(Eye e, float3 p) { float3 v = p - e.o; float z = max(dot(v, e.f), 0.05); return float3(dot(v, e.r) / z * 1.25, 0.5 - dot(v, e.u) / z * 1.25, z); }

Spot Place(uint i : SV_VertexID, uint n : SV_InstanceID)
{
    One o = Ones[n]; Eye e = camera(); Spot s;
    float2 corners[6] = { float2(-1, -1), float2(1, -1), float2(-1, 1), float2(-1, 1), float2(1, -1), float2(1, 1) };
    float2 c = corners[i];
    float2 at;
    if (o.more.w < 0.5)
    {
        float3 f = flat(e, o.where.xyz);
        float r = o.where.w * 1.25 / f.z * 1.16 + 4 * Size.w;
        at = f.xy + c * r;
        s.uv = c;
    }
    else
    {
        float3 a = flat(e, o.where.xyz), b = flat(e, o.way.xyz);
        float2 way = b.xy - a.xy; float len = max(length(way), 1e-5); way /= len;
        float w = max(o.where.w * 1.25 / min(a.z, b.z), 1.2 * Size.w) * 2.4;
        at = lerp(a.xy, b.xy, c.x * 0.5 + 0.5) + float2(-way.y, way.x) * c.y * w;
        s.uv = float2(c.x * 0.5 + 0.5, c.y);
    }
    s.ray = e.f * 1.25 + e.r * at.x + e.u * (0.5 - at.y);
    s.at = float4(at.x / (Size.x * Size.w) * 2, 1 - at.y * 2, 0, 1);
    s.id = n;
    return s;
}

float capsule(float3 p, float a, float b, float r) { p.x -= clamp(p.x, a, b); return length(p) - r; }

/// A wing on both sides with the profile of a real one. Its front runs back as it goes out, it bends up under its load, and its tip can turn up.
float wing(float3 p, float x, float y, float span, float wide, float mid, float narrow, float sweep, float rise, float thick, float tip)
{
    float z = abs(p.z), u = saturate(z / span);
    float chord = u < 0.36 ? lerp(wide, mid, u / 0.36) : lerp(mid, narrow, (u - 0.36) / 0.64);
    float lift = rise * z + 0.05 * u * u * span + tip * pow(saturate((u - 0.90) / 0.10), 1.7);
    float front = x + wide - sweep * z - tip * 0.7 * saturate((u - 0.90) / 0.10);
    float cx = (p.x - (front - chord)) / chord, q = saturate(1 - cx * cx);
    float foil = thick * (1 - 0.62 * u) * sqrt(q) * (0.62 + 0.38 * cx) + 0.0012;
    float3 a = float3(abs(p.x - (front - chord)) - chord, abs(p.y - y - lift) - foil, z - span);
    return (length(max(a, 0)) + min(max(a.x, max(a.y, a.z)), 0)) * (tip > 0.01 && u > 0.84 ? 0.30 : 0.72);
}
float fin(float3 p, float x, float high, float wide, float sweep, float thick)
{
    float u = saturate(p.y / high), chord = lerp(wide, wide * 0.42, u) + wide * 0.55 * pow(saturate(1 - u * 4.5), 2);
    float front = x + wide - sweep * p.y + wide * 1.1 * pow(saturate(1 - u * 4.5), 2);
    float cx = (p.x - (front - chord)) / chord;
    float3 a = float3(abs(p.x - (front - chord)) - chord, abs(p.y - high * 0.5) - high * 0.5, abs(p.z) - thick * sqrt(saturate(1 - cx * cx)) * (0.7 + 0.3 * cx) * (1 - 0.4 * u) - 0.0014);
    return (length(max(a, 0)) + min(max(a.x, max(a.y, a.z)), 0)) * 0.75;
}
static const float Fat = 0.100;
/// The middle of the hull and how thick it is there.
float2 hull(float x, float fat)
{
    float nose = saturate((x - 0.66) / 0.32), tail = saturate((-0.36 - x) / 0.62);
    return float2(fat * (0.68 * pow(tail, 1.5) - 0.24 * nose * nose), fat * sqrt(saturate(1 - pow(nose, 2.2))) * (1 - 0.90 * pow(tail, 1.45)));
}
float engine(float3 q, float r, float len)
{
    float u = saturate(q.x / len), a = length(q.yz);
    float outer = r * (0.70 + 0.30 * smoothstep(0, 0.55, u)) * (1 - 0.13 * pow(saturate((u - 0.80) / 0.2), 2));
    float d = max(a - outer, abs(q.x - len * 0.5) - len * 0.5);
    d = max(d, -max(a - r * 0.80, len * 0.90 - q.x));
    float cone = max(a - r * 0.36 * saturate(1 + q.x / (len * 0.42)), abs(q.x + len * 0.15) - len * 0.27);
    float spin = length((q - float3(len * 0.88, 0, 0)) / float3(1.5, 1, 1)) - r * 0.24;
    return min(min(d, cone), spin) * 0.85;
}
/// x ahead, y up, z to the right. How far away it is, and what it is: 1 body, 2 wing, 3 tail, 4 engine, 5 a strut.
float2 craft(float3 p, int kind)
{
    float2 r;
    if (kind == 3)
    {
        float cab = (length((p - float3(0.32, -0.06, 0)) / float3(0.40, 0.19, 0.165)) - 1) * 0.15;
        float back1 = (length((p - float3(0.02, 0.04, 0)) / float3(0.34, 0.12, 0.11)) - 1) * 0.10;
        float boom = capsule(p - float3(0, 0.05, 0), -0.90, 0.0, 0.026 + 0.030 * saturate(p.x + 0.9));
        r = float2(smin(smin(cab, back1, 0.07), boom, 0.06), 1);
        float f = fin(p - float3(0, 0.03, 0), -0.88, 0.25, 0.075, 0.55, 0.012); if (f < r.x) r = float2(f, 3);
        f = wing(p, -0.66, 0.05, 0.20, 0.05, 0.05, 0.04, 0.05, 0, 0.010, 0); if (f < r.x) r = float2(f, 3);
        float3 q = float3(p.x, p.y, abs(p.z));
        float skid = capsule(q - float3(0, -0.315 + 0.10 * pow(saturate((p.x - 0.52) / 0.16), 2), 0.17), -0.02, 0.66, 0.012);
        skid = min(skid, min(length(float2(q.x - 0.12, q.z - 0.17 - (q.y + 0.31) * -0.45)) + max(0, max(q.y + 0.17, -0.32 - q.y)), length(float2(q.x - 0.44, q.z - 0.17 - (q.y + 0.31) * -0.45)) + max(0, max(q.y + 0.17, -0.32 - q.y))) - 0.010);
        if (skid < r.x) r = float2(skid, 5);
        float mast = max(length(p.xz - float2(0.24, 0)) - 0.022, abs(p.y - 0.16) - 0.07); mast = min(mast, max(length(p.xz - float2(0.24, 0)) - 0.05, abs(p.y - 0.215) - 0.014)); if (mast < r.x) r = float2(mast, 5);
        return r;
    }
    if (kind == 2 || kind == 4)
    {
        bool glider = kind == 4;
        float f = glider ? 0.055 : 0.092;
        float shape = f * (glider ? 1 : lerp(0.72, 1, smoothstep(0.68, 0.36, p.x))) * lerp(0.24, 1, smoothstep(-0.95, 0.10, p.x));
        float d = capsule(p - float3(0, 0.035 * smoothstep(0, -0.9, p.x), 0), -0.90, glider ? 0.80 : 0.60, shape) * 0.85;
        if (!glider) d = smin(d, (length((p - float3(0.20, 0.085, 0)) / float3(0.34, 0.085, 0.082)) - 1) * 0.075, 0.04);
        r = float2(d, 1);
        float w = glider ? wing(p, 0.12, 0.03, 1.0, 0.065, 0.055, 0.022, 0.02, 0.03, 0.011, 0.03) : wing(p, 0.20, 0.155, 0.98, 0.135, 0.135, 0.095, 0.02, 0.02, 0.019, 0);
        if (w < r.x) r = float2(w, 2);
        float t = wing(p, -0.82, glider ? 0.22 : 0.04, 0.33, 0.085, 0.08, 0.055, 0.08, 0, 0.010, 0); if (t < r.x) r = float2(t, 2);
        float v = fin(p - float3(0, 0.03, 0), -0.84, 0.25, 0.085, 0.45, 0.012); if (v < r.x) r = float2(v, 3);
        if (!glider)
        {
            float3 q = float3(p.x, p.y, abs(p.z));
            float s = seg(float2(q.y, q.z), float2(-0.07, 0.07), float2(0.155, 0.46)); s = length(float2(s, q.x - 0.24)) - 0.010; if (s < r.x) r = float2(s, 5);
            s = seg(float2(q.y, q.z), float2(-0.06, 0.05), float2(-0.20, 0.17)); s = length(float2(s, q.x - 0.14)) - 0.010; if (s < r.x) r = float2(s, 5);
            s = length(float2(max(abs(q.y + 0.13) - 0.07, 0), length(float2(q.x - 0.52, q.z)))) - 0.010; if (s < r.x) r = float2(s, 5);
            s = length(float2(max(length(float2(q.x - 0.14, q.y + 0.21)) - 0.030, 0), max(abs(q.z - 0.18) - 0.012, 0))) - 0.010; s = min(s, length(float2(max(length(float2(q.x - 0.52, q.y + 0.20)) - 0.026, 0), max(q.z - 0.008, 0))) - 0.010); if (s < r.x) r = float2(s, 5);
        }
        return r;
    }
    float fat = kind == 1 ? 0.108 : Fat;
    float2 h = hull(p.x, fat);
    float body = max(length(float2(p.y - h.x, p.z)) - h.y, abs(p.x) - 0.98);
    if (kind == 1 && p.x > 0.2) body = smin(body, (length((p - float3(0.60, 0.055, 0)) / float3(0.33, 0.085, 0.080)) - 1) * 0.07, 0.03);
    body = smin(body, (length((p - float3(0.13, -0.075, 0)) / float3(0.34, 0.052, 0.098)) - 1) * 0.045, 0.03);
    r = float2(body * 0.8, 1);
    float w = wing(p, 0.165, -0.062, 0.96, 0.200, 0.112, 0.036, 0.52, 0.085, 0.026, kind == 1 ? 0.03 : 0.070); if (w < r.x) r = float2(w, 2);
    float t = wing(p, -0.800, 0.062, 0.355, 0.095, 0.078, 0.036, 0.55, 0.09, 0.011, 0); if (t < r.x) r = float2(t, 2);
    float f = fin(p - float3(0, 0.07, 0), -0.800, 0.335, 0.125, 0.74, 0.013); if (f < r.x) r = float2(f, 3);
    float3 q = float3(p.x, p.y, abs(p.z));
    float rr = kind == 1 ? 0.050 : 0.058;
    float g = engine(q - float3(0.125, -0.128, 0.325), rr, 0.215); if (g < r.x) r = float2(g, 4);
    float3 y = abs(q - float3(0.170, -0.066, 0.325)) - float3(0.120, 0.026, 0.006); g = (length(max(y, 0)) + min(max(y.x, max(y.y, y.z)), 0)) * 0.9; if (g < r.x) r = float2(g, 5);
    if (kind == 1)
    {
        g = engine(q - float3(-0.060, -0.092, 0.600), rr, 0.200); if (g < r.x) r = float2(g, 4);
        y = abs(q - float3(-0.015, -0.040, 0.600)) - float3(0.100, 0.024, 0.006); g = (length(max(y, 0)) + min(max(y.x, max(y.y, y.z)), 0)) * 0.9; if (g < r.x) r = float2(g, 5);
    }
    // What moves the flaps, under the wings.
    float m = abs(abs(q.z - 0.41) - 0.10);
    float back = 0.365 - 0.52 * q.z - 2 * (q.z < 0.3456 ? lerp(0.200, 0.112, q.z / 0.3456) : lerp(0.112, 0.036, (q.z - 0.3456) / 0.6144));
    g = (length(float3((q.x - back - 0.01) / 6, q.y + 0.078 - 0.105 * q.z, m)) - 0.0105) * 0.8; if (g < r.x) r = float2(g, 2);
    return r;
}

float3 facing(float3 q, int kind, float e)
{
    float2 k = float2(1, -1);
    return normalize(k.xyy * craft(q + k.xyy * e, kind).x + k.yyx * craft(q + k.yyx * e, kind).x + k.yxy * craft(q + k.yxy * e, kind).x + k.xxx * craft(q + k.xxx * e, kind).x + 1e-7);
}

/// How its paint looks: colour, and how rough (w). glass says where it is glass or bare metal.
float4 painted(float3 q, float what, int kind, float3 own, float px, out float metal, out float lit)
{
    metal = 0; lit = 0;
    float3 white = float3(0.80, 0.82, 0.85);
    float4 c = float4(white, 0.28);
    float seed = frac(dot(own, float3(13.7, 7.3, 3.1)));
    if (kind == 0 || kind == 1)
    {
        float fat = kind == 1 ? 0.108 : Fat; float2 h = hull(q.x, fat); float y = (q.y - h.x) / fat;
        if (what == 3)
        {
            c = float4(own, 0.25);
            // A sign on the tail, another one for each airline.
            float2 u = float2(q.x + 0.845 + (q.y - 0.07) * 0.62, q.y - 0.255) / 0.085;
            float sign1 = seed < 0.33 ? inside(abs(length(u) - 0.62) - 0.20, px / 0.085 * 1.5) : seed < 0.66 ? inside(abs(u.y - abs(u.x) * 0.6 + 0.1) - 0.24, px / 0.085 * 1.5) * step(abs(u.x), 1.0) : inside(abs(frac(u.y * 0.8 + u.x * 0.45 + 0.25) - 0.5) - 0.16, px / 0.085 * 1.5) * step(length(u), 1.15);
            c.rgb = lerp(c.rgb, white, sign1 * 0.92);
            c.rgb *= 1 - 0.35 * inside(abs(q.x + 0.905 + (q.y - 0.07) * 0.86) - 0.0012, px * 1.5); // The rudder.
        }
        else if (what == 1)
        {
            // The colour of the tail runs down over the hull in a curve, and the belly is grey.
            float edge = -0.60 + 0.30 * y - 0.10 * y * y;
            c.rgb = lerp(c.rgb, float3(0.50, 0.53, 0.57), inside(y + 0.52, px / fat) * 0.75);
            float3 second = lerp(own, white, 0.45);
            c.rgb = lerp(c.rgb, second, inside(q.x - edge - 0.045, px * 1.5));
            c.rgb = lerp(c.rgb, own, inside(q.x - edge, px * 1.5));
            if (seed > 0.5) c.rgb = lerp(c.rgb, own, inside(abs(y + 0.42) - 0.045, px / fat) * step(q.x, 0.84));
            float detail = saturate(0.011 / max(px, 1e-4) - 0.35);
            // Windows, doors, and the seams of the hull.
            float row = (kind == 1 ? 0.12 : 0.22), n = 34, x = frac(q.x * n) - 0.5;
            float2 w = float2(x / n, (y - row) * fat);
            float pane = inside(box(w, float2(0.0042, 0.0074)) - 0.0028, px * 1.3) * step(-0.64, q.x) * step(q.x, 0.70);
            if (kind == 1) { w.y = (y - 0.86) * fat; pane = max(pane, inside(box(w, float2(0.0042, 0.0070)) - 0.0028, px * 1.3) * step(0.40, q.x) * step(q.x, 0.74)); }
            pane *= step(0.012, abs(abs(q.x - 0.03) - 0.02) + 0.012);
            c = lerp(c, float4(0.012, 0.016, 0.022, 0.06), pane * saturate(detail * 1.4)); lit = pane * step(0.28, hash1(floor(q.x * n) + (q.z > 0 ? 40 : 0))) + (1 - saturate(detail * 1.4)) * exp(-pow((y - row) * 9, 2)) * 0.22 * step(-0.64, q.x) * step(q.x, 0.7);
            float door = 1;
            [unroll] for (int i = 0; i < 3; i++) { float3 at = float3(0.755, 0.10, -0.655); float2 b = float2(q.x - at[i], (y - row + 0.30) * fat); door = min(door, abs(box(b, float2(0.0125, 0.034)) - 0.003)); }
            float seam = min(door, min(abs(q.x - 0.655), min(abs(q.x - 0.36), min(abs(q.x + 0.12), abs(q.x + 0.42)))) + 0.0004);
            c.rgb *= 1 - 0.42 * inside(seam - 0.0007, px * 1.4) * detail;
            // The windows of the pilots.
            float a = atan2(abs(q.z), 0.10) ;
            float up = q.y - h.x - (0.034 - 0.30 * (q.x - 0.86)) * (fat / 0.1);
            float cock = inside(max(abs(up - 0.004) - 0.0125, max(0.832 - q.x, q.x - 0.922)), px * 1.4);
            float bars = min(abs(abs(q.z) - 0.0), min(abs(q.x - 0.862), abs(q.x - 0.889)));
            c = lerp(c, float4(0.010, 0.014, 0.020, 0.05), cock * (1 - 0.8 * inside(bars - 0.0014, px * 1.4)));
        }
        else if (what == 2)
        {
            float z = abs(q.z);
            c = float4(0.36, 0.385, 0.42, 0.36);
            float front = 0.365 - 0.52 * z;
            if (q.x > -0.55)
            {
                c = lerp(c, float4(0.72, 0.74, 0.77, 0.16), inside(front - q.x - 0.014, px * 1.5)); metal = inside(front - q.x - 0.014, px * 1.5) * 0.8;
                float chord = z < 0.3456 ? lerp(0.200, 0.112, z / 0.3456) : lerp(0.112, 0.036, (z - 0.3456) / 0.6144), v = (front - q.x) / (2 * chord);
                float s = min(abs(v - 0.74) * 2 * chord, min(abs(v - 0.16) * 2 * chord, min(abs(z - 0.36) + 9 * step(v, 0.74), abs(z - 0.70) + 9 * step(v, 0.74))));
                c.rgb *= 1 - 0.38 * inside(s - 0.0008, px * 1.4);
                if (z > 0.925 * 0.96) c = float4(lerp(own, white, 0.05), 0.25);
            }
        }
        else if (what == 4)
        {
            float3 e = float3(q.x, q.y, abs(q.z)); bool outer = kind == 1 && e.z > 0.47;
            e -= outer ? float3(-0.060, -0.092, 0.600) : float3(0.125, -0.128, 0.325);
            float len = outer ? 0.200 : 0.215, r = length(e.yz), rr = kind == 1 ? 0.050 : 0.058, u = e.x / len;
            c = float4(seed > 0.35 ? own : white, 0.24);
            if (u > 0.945) { c = float4(0.80, 0.81, 0.83, 0.14); metal = 1; }
            if (u < 0.02) { c = float4(0.24, 0.22, 0.21, 0.42); metal = 1; }
            if (u > 0.60 && r < rr * 0.81)
            {
                float a = atan2(e.z, e.y);
                c = float4(lerp(float3(0.020, 0.022, 0.026), float3(0.09, 0.095, 0.105), 0.5 + 0.5 * sin(a * 22 + r * 60)), 0.35);
                if (r < rr * 0.27) c = float4(lerp(float3(0.05, 0.05, 0.055), 0.75, inside(abs(frac(a / 6.283 + r / rr * 1.8 - Time.x * 1.7) - 0.5) - 0.05, 0.05)), 0.3);
            }
        }
        else c = float4(0.50, 0.52, 0.55, 0.35);
        return c;
    }
    if (what == 3) c = float4(own, 0.28);
    if (what == 5) c = float4(0.16, 0.17, 0.18, 0.4);
    if (kind == 3)
    {
        if (what == 1)
        {
            c.rgb = lerp(own, white, inside(q.y + 0.065 + 0.10 * (q.x - 0.2), px * 1.5) * step(-0.3, q.x));
            float glass = inside(max(0.355 - q.x - 0.5 * (q.y + 0.10), -0.115 - q.y), px * 1.5); glass = max(glass, inside(max(abs(q.x - 0.20) - 0.095, abs(q.y + 0.01) - 0.055) , px * 1.5) * step(0.09, abs(q.z)));
            c = lerp(c, float4(0.012, 0.018, 0.026, 0.05), glass * (1 - 0.8 * inside(min(abs(q.z), abs(q.x - 0.40)) - 0.006, px * 1.5))); lit = glass * 0.10;
        }
        return c;
    }
    if (what == 1)
    {
        if (kind == 2)
        {
            c.rgb = lerp(c.rgb, own, inside(abs(q.y + 0.005 + 0.03 * q.x) - 0.017, px * 1.5)); c.rgb = lerp(c.rgb, own, inside(-0.045 - q.y, px) * 0 + inside(q.x + 0.78, px));
            float glass = inside(max(max(-0.06 - q.x, q.x - 0.40 + 1.0 * (q.y - 0.07)), max(0.052 - q.y, q.y - 0.128)), px * 1.5);
            c = lerp(c, float4(0.012, 0.018, 0.026, 0.05), glass * (1 - 0.8 * inside(min(abs(q.x - 0.255), abs(q.x - 0.09)) - 0.007, px * 1.5))); lit = glass * 0.10;
        }
        else c = lerp(c, float4(0.012, 0.018, 0.026, 0.04), inside(length((q - float3(0.52, 0.035, 0)) / float3(0.20, 0.05, 1)) - 1, px * 8));
    }
    if (what == 2) { c = float4(lerp(white, own, step(0.86, abs(q.z))), 0.30); c.rgb *= 1 - 0.3 * inside(abs(q.x - 0.03 + 0.02 * abs(q.z)) - 0.0012, px * 1.4) * step(-0.4, q.x); }
    return c;
}

float4 Thing(Spot v) : SV_Target
{
    One o = Ones[v.id]; Eye e = camera(); Lamp l = lamp();
    float t = Time.x;
    float4 c = 0;
    // Behind a cloud it is not to be seen.
    float2 page = v.at.xy * Size.zw;
    float3 d = normalize(v.ray);
    float4 k0 = CloudAt.SampleLevel(Clamp, page, 0); float kf = CloudFar.SampleLevel(Clamp, page, 0);
    float3 high = air(normalize(float3(d.x * 0.5, 0.8, 0.5))), level = air(normalize(float3(d.x, 0.02, d.z)));
    if (o.more.w > 0.5)
    {
        float y = v.uv.y, x = v.uv.x, s = lerp(length(o.where.xyz - e.o), length(o.way.xyz - e.o), x);
        float a; float3 k;
        if (o.more.w < 1.5)
        {
            // Two bands that swirl, run into each other and are blown apart.
            float len = length(o.where.xyz - o.way.xyz), seed = o.where.w * 77 + floor(o.where.y * 3);
            float2 q = float2(x * len * 3.1 + seed, y);
            float swirl = (noise(q * float2(1.4, 1.5)) - 0.5) * smoothstep(0.05, 0.7, x) * 0.55;
            float gap = lerp(0.20, 0.27, x), w = lerp(0.055, 0.36, pow(x, 0.62));
            float left = exp(-pow((y - gap + swirl) / w, 2)), right = exp(-pow((y + gap + swirl) / w, 2));
            a = max(left, right) * 0.75 + 0.25 * (left + right);
            float puffs = 0.62 + 0.75 * (noise(float2(q.x * 3.4, y * 2.6 + seed)) * 0.6 + noise(float2(q.x * 8.5, y * 6)) * 0.4);
            a *= lerp(1, puffs * puffs, smoothstep(0.0, 0.35, x)) * pow(1 - x, 1.15) * smoothstep(0, 0.012, x) * smoothstep(1, 0.72, abs(y));
            float mu = dot(d, l.to);
            k = l.light * (hg(mu, 0.72) * 0.9 + hg(mu, 0) * 1.2) * lerp(1.15, 0.75, smoothstep(-0.4, 0.4, y)) * 1.6 * (1 - 0.8 * l.grey) + high * 0.55 + level * 0.18;
        }
        else { a = exp(-y * y * 9) * 0.5 * step(0.5, frac(x * 16)) * (1 - x * 0.5); k = float3(0.35, 0.62, 0.85) * (0.15 + 0.6 * l.day); }
        float3 fade = fading(s * 0.8);
        k = lerp(k, level, fade);
        a = saturate(a * o.look.w * o.more.y) * (1 - (1 - k0.a) * smoothstep(kf - 0.6, kf + 0.6, s));
        return float4(k * o.look.rgb * a, a);
    }
    float3 at = (e.o - o.where.xyz) / o.where.w;
    // Into the directions of the plane.
    float sh, ch, sp, cp, sr, cr; sincos(o.way.x, sh, ch); sincos(o.way.y, sp, cp); sincos(o.way.z, sr, cr);
    float3 X = float3(sh * cp, sp, ch * cp), Z0 = normalize(float3(ch, 0, -sh)), Y0 = cross(X, Z0) * -1;
    Y0 = Y0.y < 0 ? -Y0 : Y0;
    float3 Z = Z0 * cr - Y0 * sr, Y = Y0 * cr + Z0 * sr;
    float3 ro = float3(dot(at, X), dot(at, Y), dot(at, Z)), rd = float3(dot(d, X), dot(d, Y), dot(d, Z));
    int kind = (int)(o.way.w + 0.5);
    float b = dot(ro, rd), near = -b - 1.12, s = near, best = 9;
    float px = 0.8 * Size.w / 1.25 * length(at) * 0.8; // What a pixel is here.
    float2 r = 0; bool hit = false; float sat = near;
    if (dot(ro, ro) - b * b < 1.35) for (int i = 0; i < 72; i++)
    {
        r = craft(ro + rd * s, kind);
        if (r.x < best) { best = r.x; sat = s; }
        if (r.x < px * 0.20) { hit = true; break; }
        s += max(r.x, 0.002 + px * 0.2);
        if (s > near + 2.5) break;
    }
    float cover = hit ? 1 : saturate(1 - best / px);
    float3 fade = fading(length(o.where.xyz - e.o) * 0.9);
    // The light comes from the side of the sun, but always a little from the front, or all of them would be shadows.
    float3 key = normalize(l.to * float3(1, 1, 0.35) + float3(0, 0.38, -0.25));
    if (cover > 0.004)
    {
        float3 q = ro + rd * (hit ? s : sat);
        r = craft(q, kind);
        float3 n = facing(q, kind, 0.0018 + px * 0.35), world = X * n.x + Y * n.y + Z * n.z;
        float metal, lit; float4 paint = painted(q, r.y, kind, o.look.rgb, px, metal, lit);
        float3 kl = float3(dot(key, X), dot(key, Y), dot(key, Z));
        float bright = saturate(dot(n, kl)), open = 1;
        if (px < 0.007)
        {
            // Shadows of its own parts, and the dark where they meet.
            float w = 0.02, dark = 1;
            for (int i2 = 0; i2 < 16 && bright > 0; i2++) { float g = craft(q + n * 0.006 + kl * w, kind).x; dark = min(dark, g * 26 / (0.35 + w)); w += clamp(g, 0.018, 0.12); if (dark < 0.02 || w > 1.1) break; }
            bright *= r.y == 2 && abs(q.z) > 0.80 ? 1 : saturate(dark); // Where a wing turns up, how far away it is is only known roughly.
            open = saturate(0.35 + craft(q + n * 0.03, kind).x / 0.03 * 0.40 + craft(q + n * 0.09, kind).x / 0.09 * 0.25);
        }
        float3 above = high * 1.9 + level * 0.5, below = lerp(level * 0.55, l.light * 0.045 + high * 0.3, 0.5);
        float3 round = lerp(below, above, world.y * 0.5 + 0.5) * open;
        float3 sun = l.light * 0.23 * (1 - 0.85 * l.grey);
        float facing1 = saturate(dot(world, -d)), rough1 = paint.a, f0 = lerp(0.04, 0.75, metal), f = f0 + (1 - f0) * pow(1 - facing1, 5) * (1 - rough1 * 0.5) * saturate(1.5 - px * 170);
        float3 k = paint.rgb * (1 - metal * 0.85) * (sun * bright + round * 0.66 + 0.0022 * l.night);
        // What it mirrors: the sky, the clouds below, and the sun.
        float3 m = reflect(d, world); float3 mirror = lerp(below * 1.4, air(normalize(float3(m.x, abs(m.y) + 0.02, abs(m.z)))) * 1.15, smoothstep(-0.10 - rough1, 0.06 + rough1, m.y));
        k += mirror * f * open * lerp(1, paint.rgb, metal);
        float3 hv = normalize(key - d); float nh = saturate(dot(world, hv)), a2 = max(rough1 * rough1, 0.004); a2 *= a2; float den = nh * nh * (a2 + px * px * 4 - 1) + 1;
        k += sun * bright * min((a2 + px * px * 4) / (PI * den * den), 60) * f * 1.4;
        // The edge against the sun shines.
        k += l.light * 0.10 * pow(1 - facing1, 4) * saturate(dot(d, l.to)) * open * (1 - l.grey) * saturate(1.5 - px * 170);
        k += float3(1.0, 0.74, 0.40) * lit * (0.55 * l.night + 0.20 * smoothstep(8, -2, Sun.w));
        // At night the lamps on the tailplane shine on the sign of the airline.
        if (r.y == 3 && kind < 2) k += paint.rgb * float3(1, 0.95, 0.85) * 0.20 * l.night * saturate(1.2 - (q.y - 0.05) * 2);
        if (r.y == 1 && kind < 2) k += paint.rgb * 0.018 * l.night;
        c = float4(lerp(k, level, fade * 0.9), cover);
    }
    // What turns too fast to be seen.
    if (kind == 3 || kind == 2)
    {
        float u = kind == 3 ? (0.235 - ro.y) / rd.y : (0.70 - ro.x) / rd.x;
        float3 q = ro + rd * u;
        float2 w = kind == 3 ? float2(q.x - 0.24, q.z) : q.yz;
        float len = kind == 3 ? 0.82 : 0.24, a = atan2(w.y, w.x), out1 = length(w) / len;
        float blade = 0.10 + 0.40 * pow(abs(cos(a * (kind == 3 ? 2 : 1) - t * 23)), 18) + 0.10 * smoothstep(0.93, 0.98, out1);
        float seen = inside(length(w) - len, px * 1.5) * blade * step(0, u) * (hit && u > s ? 0 : 1);
        c = float4(lerp(c.rgb, (sunlight(4, Sun.w) + high) * 0.12, seen / max(seen + c.a * (1 - seen), 1e-3)), seen + c.a * (1 - seen));
    }
    c.rgb *= c.a;
    float hidden = (1 - k0.a) * smoothstep(kf - 0.6, kf + 0.6, length(o.where.xyz - e.o)) * 0.92;
    float shown1 = o.more.y * (1 - hidden);
    // Lights: green at the right, red at the left, and white ones that flash.
    float dark2 = 0.18 + 0.82 * saturate(l.night + smoothstep(8, -4, Sun.w) * 0.6);
    float span = kind == 3 ? 0.17 : 0.955, out2 = kind < 2 ? -0.20 : 0.22, lift = kind < 2 ? 0.125 : kind == 3 ? 0 : 0.18;
    float3 tips[4] = { float3(out2, lift, span), float3(out2, lift, -span), float3(-0.975, 0.07, 0), float3(0, kind < 2 ? 0.105 : 0.18, 0) };
    float3 inks[4] = { float3(0.05, 1.0, 0.30), float3(1.0, 0.06, 0.04), float3(1, 1, 1), float3(1.0, 0.08, 0.05) };
    float beat = frac(t / 1.3 + o.more.z);
    float on[4] = { 1.1, 1.1, beat < 0.06 || (beat > 0.13 && beat < 0.19) ? 6 : 0.25, beat > 0.55 && beat < 0.68 ? 4 : 0 };
    float3 glow = 0;
    for (int j = 0; j < 4; j++)
    {
        float3 t1 = tips[j] - ro; float along1 = dot(t1, rd), gap = length(t1 - rd * along1);
        if (hit && along1 > s + 0.05) continue; // On the other side.
        float wide = max(0.011, px * 1.0);
        glow += inks[j] * on[j] * exp(-gap * gap / (wide * wide)) * dark2;
    }
    c.rgb += glow * 1.6;
    c *= shown1 * smoothstep(1.0, 0.95, max(abs(v.uv.x), abs(v.uv.y)));
    return float4(max(c.rgb, 0), saturate(c.a));
}

// ---- As a camera sees it ----

/// Half as large. The first one also takes away what is not bright, without single pixels that flicker.
float4 Down(Point v) : SV_Target
{
    float2 p = Part.xy; float3 s = 0; float w = 0;
    float2 at[5] = { float2(0, 0), float2(-1, -1), float2(1, -1), float2(-1, 1), float2(1, 1) };
    for (int i = 0; i < 5; i++)
    {
        float3 c = Scene.SampleLevel(Clamp, v.uv + at[i] * p, 0).rgb; float k = i == 0 ? 4 : 1;
        if (Past.x < 0.5) k /= 1 + max(c.r, max(c.g, c.b));
        s += c * k; w += k;
    }
    return float4(min(s / w, 60), 1);
}
float4 Up(Point v) : SV_Target
{
    float2 p = Part.xy; float3 s = 0;
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) s += Scene.SampleLevel(Clamp, v.uv + float2(x, y) * p, 0).rgb * (2 - abs(x)) * (2 - abs(y));
    return float4(s / 16 * 0.85, 1);
}

float3 film(float3 c)
{
    // Bright light runs to white softly, and colours stay what they are longer than with one curve for each.
    float3 a = c * (c * 2.51 + 0.03) / (c * (c * 2.43 + 0.59) + 0.14);
    return saturate(a);
}
float4 Finish(Point v) : SV_Target
{
    float4 s = Scene.SampleLevel(Clamp, v.uv, 0);
    Lamp l = lamp();
    float3 glow = Glow.SampleLevel(Clamp, v.uv, 0).rgb / 4.2;
    float3 c = lerp(s.rgb, glow, 0.075 + 0.05 * l.night) ;
    float2 p = v.uv - 0.5;
    c *= 1 - 0.55 * dot(p, p);
    // A camera opens further when it is dark.
    c *= lerp(lerp(0.46, 1.0, smoothstep(16, -4, Sun.w)), 3.2, l.night);
    // While the page lies over it the picture is darker, so that white words stay readable on it.
    float clear = max(Time.w, pow(saturate(s.a), 5) * 0.75);
    c = film(c * lerp(0.56, 1, clear));
    float g = dot(c, float3(0.25, 0.65, 0.10));
    c = saturate(lerp(g, c, 1.10));
    c = c < 0.0031308 ? c * 12.92 : 1.055 * pow(max(c, 1e-6), 1 / 2.4) - 0.055;
    c *= lerp(1 - 0.20 * smoothstep(0.35, 0.95, dot(c, float3(0.3, 0.59, 0.11))), 1, clear);
    float n = frac(52.9829189 * frac(dot(v.at.xy, float2(0.06711056, 0.00583715))));
    return float4(saturate(c + (n - 0.5) / 255), 1);
}
