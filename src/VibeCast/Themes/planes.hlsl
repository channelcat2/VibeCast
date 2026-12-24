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
cbuffer Steps : register(b2)
{
    float4 Past;     // Time in the picture before, free, a count, and how much a new picture counts.
    float4 Part;     // Sizes.
    float4 PastEye, PastAhead, PastDrift;
};

struct View { float3 o, f, r, u; float k; };
/// Where the camera is and where it looks, which PlaneScene.cs decides. k is how near its lens brings everything.
View camera(float4 eye, float4 ahead)
{
    View e;
    e.o = eye.xyz; e.k = eye.w; e.f = ahead.xyz;
    e.r = normalize(cross(float3(0, 1, 0), e.f)); e.u = cross(e.f, e.r);
    float s, c; sincos(ahead.w, s, c); float3 r = e.r; e.r = r * c + e.u * s; e.u = e.u * c - r * s; // It leans with a plane.
    return e;
}
View camera() { return camera(Eye, Ahead); }
float3 along(View e, float2 uv) { float2 p = place(uv); return normalize(e.f * e.k + e.r * p.x + e.u * (0.5 - p.y)); }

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

static const float Wideness = PI; // All around.
float2 airuv(float3 d)
{
    float up = asin(clamp(d.y, -1, 1)) / (PI / 2);
    return float2(atan2(d.x, d.z) / Wideness * 0.5 + 0.5, 0.5 + 0.5 * sign(up) * sqrt(abs(up)));
}
float3 air(float3 d) { return AirAt.SampleLevel(Wrap, clamp(airuv(d), float2(-1, 0.004), float2(2, 0.996)), 0).rgb; }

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

/// The land is kept fine in the middle, where the planes are, and ever coarser away from it.
static const float Middle = 7, Deep2 = 2.6490; // log(1 + 92 / 7)
float2 landuv(float2 p) { return sign(p) * log(1 + abs(p) / Middle) / Deep2 * 0.5 + 0.5; }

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
    float mount = smoothstep(0.40, 0.66, rough(p * 0.075 + 70, 4) + 0.16 * smoothstep(10, 30, r)) * smoothstep(8.5, 19, r) * land;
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
    float2 q = uv * 2 - 1, p = sign(q) * (exp(abs(q) * Deep2) - 1) * Middle;
    float2 e = (abs(p) + Middle) * Deep2 / 1024;
    float h = raised(p), wet = rough(p * 0.55 + 17, 6);
    OutLand[id.xy] = float4(h, (raised(p + float2(e.x, 0)) - raised(p - float2(e.x, 0))) / (2 * e.x), (raised(p + float2(0, e.y)) - raised(p - float2(0, e.y))) / (2 * e.y), wet);
}

// ---- Clouds ----

float2 blown(float t, float2 more) { return more + float2(t * 0.012 * (0.35 + Wind.w) * (Wind.x < 0 ? -1 : 1), t * 0.0015); }

float2 blown(float t) { return blown(t, Drift.xy); }

/// Where clouds stand: how much of them, and how high they reach.
static const float Calm = 15; // Within this no cloud towers up, for there the planes and the camera are.
float2 field(float2 p)
{
    float4 m = Map.SampleLevel(Wrap, (p - blown(Time.x)) / 21, 0);
    float2 tall = Map.SampleLevel(Wrap, (p - blown(Time.x)) / 21, 3.2).yz; // Without its small bumps, which would become spires.
    float r = length(p);
    float much = m.x + lerp(-0.13, 0.30, pow(saturate(Weather.x), 1.2)) + 0.05 * smoothstep(12, 40, r);
    much = saturate((much - 0.50) * 3.4);
    // Far away some tower up, over the horizon. Not on a fine day, when they would be thin as needles.
    float tower = lerp(0.12, 1, smoothstep(0.42, 0.72, Weather.x)) * smoothstep(0.52, 0.70, tall.x + 0.10 * Weather.x) * smoothstep(Calm, Calm + 9, r);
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
    View e = camera(); Lamp l = lamp();
    // Within the pixel another place each time, for smooth edges.
    float2 off = frac(Past.z * float2(0.7548777, 0.5698403)) - 0.5;
    float2 uv = v.uv + off / Part.xy;
    float3 d = along(e, uv);
    Two o; o.c = float4(0, 0, 0, 1); o.far = Reach;
    // In the middle none reaches higher than near, and what towers is far away.
    const float top = 4.6, near = 1.95;
    float s, end;
    if (d.y < 0) { s = max((top - e.o.y) / min(d.y, -1e-5), 0); end = min((Base - e.o.y) / min(d.y, -1e-5), Reach); }
    else { s = max((Base - e.o.y) / max(d.y, 1e-5), 0); end = min((top - e.o.y) / max(d.y, 1e-5), Reach); }
    if (d.y > 0.16 && e.o.y > near) end = 0;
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
        float c0 = dot(p.xz, p.xz) - Calm * Calm;
        if (p.y > near && c0 < 0)
        {
            // Over the lower ones, and not at the tall ones yet: right to where the first can be.
            float a0 = max(dot(d.xz, d.xz), 1e-5), b0 = dot(p.xz, d.xz), out0 = (sqrt(b0 * b0 - a0 * c0) - b0) / a0;
            s += min(out0, d.y < 0 ? (near - p.y) / d.y : 1e6) + step1 * frac(grain + i * 0.618) + 0.002; blank = 4; continue;
        }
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
    View b = camera(PastEye, PastAhead);
    float2 went = blown(Time.x) - blown(Past.x, PastDrift.xy);
    float3 q = e.o + along(e, v.uv) * min(o.far, 40) - float3(went.x, 0, went.y) - b.o;
    float z = dot(q, b.f); float2 was = float2(dot(q, b.r) / z * b.k / (Size.x * Size.w) + 0.5, 0.5 - dot(q, b.u) / z * b.k);
    float share = all(abs(was - 0.5) < 0.5) && z > 0 ? Past.w : 1;
    float4 old = CloudAt.SampleLevel(Clamp, was, 0); float oldfar = CloudFar.SampleLevel(Clamp, was, 0);
    // What was there may be nearer or farther than what is there now. While the camera moves it goes elsewhere then, and must not leave a trail.
    float3 q2 = b.o + along(b, was) * min(oldfar, 40) + float3(went.x, 0, went.y) - e.o;
    float z2 = dot(q2, e.f); float2 goes = float2(dot(q2, e.r) / z2 * e.k / (Size.x * Size.w) + 0.5, 0.5 - dot(q2, e.u) / z2 * e.k);
    share = max(share, 0.65 * smoothstep(0.3, 1.8, length((goes - v.uv) * Part.xy)));
    // How far it is comes from what is cloud, not from the clear sky beside it.
    float2 much = float2(1 - old.a, 1 - o.c.a) * float2(1 - share, share);
    o.far = much.x + much.y > 0.004 ? dot(float2(oldfar, o.far), much) / (much.x + much.y) : Reach;
    o.c = lerp(old, o.c, share);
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

float3 ground(View e, Lamp l, float3 d, float s, float3 p)
{
    float px = s * Size.w / e.k, wideness = px / max(-d.y, 0.05);
    float2 at = landuv(p.xz);
    float lod = max(0, log2(wideness * 1024 / ((max(abs(p.x), abs(p.z)) + Middle) * Deep2)) * 0.55);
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
    View e = camera(); Lamp l = lamp();
    float4 k3 = CloudAt.SampleLevel(Clamp, v.uv, 0);
    if (k3.a < 0.004) return float4(k3.rgb, 0); // Nothing of the rest is to be seen.
    float3 d = along(e, v.uv), c = lerp(air(normalize(float3(d.x, 0.010, d.z))), air(d), smoothstep(0, 0.07, d.y));
    float t = Time.x;
    if (d.y > -0.004)
    {
        float up = max(d.y, 0);
        if (l.night > 0.01)
        {
            float2 q = d.xz / (1 + d.y) * 1.25;
            float3 all = stars(q * 105, 0.30, t) * 0.10 + stars(q * 62 + 9, 0.10, t) * 0.30;
            float band = exp(-pow(dot(d, normalize(float3(0.5, 0.78, -0.30))) * 3.4, 2)) * clouds(q * 5 + 2, 5);
            c += (all + float3(0.30, 0.34, 0.50) * band * band * 0.10) * l.night * l.night * (1 - l.grey) * smoothstep(0, 0.12, up);
            float3 m = Moon.xyz; float size = 0.030;
            float3 mr = normalize(cross(float3(0, 1, 0), m)), mu = cross(m, mr);
            float2 face = moonface(float2(dot(d, mr), -dot(d, mu)) / size, Moon.w, Size.w / e.k / size);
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
    // Down to the land with steps as long as it is safe. Low over it, mountains stand higher than the horizon.
    if (d.y <= -0.004 || e.o.y < 2.4 && d.y < 0.30)
    {
        float s = d.y < 0 ? max(0, (e.o.y - 2.35) / -d.y) : 0, before = s; bool hit = false;
        for (int i = 0; i < 80; i++)
        {
            float3 p = e.o + d * s; float over = p.y - max(height(p.xz), 0);
            if (over < 0.0008 * s) { hit = true; break; }
            before = s; s += max(over / (0.55 - d.y), 0.003 * s + 0.002);
            if (s > 78 || d.y > 0 && p.y > 2.4) break;
        }
        if (hit)
        {
            float a = before, b = s;
            for (int k = 0; k < 5; k++) { float m = (a + b) * 0.5; float3 p = e.o + d * m; if (p.y > max(height(p.xz), 0)) a = m; else b = m; }
            s = b;
            c = ground(e, l, d, s, e.o + d * s);
        }
        if (hit || d.y <= -0.004)
        {
            s = min(s, 78);
            float3 fade = fading(s * (1 + 0.6 * max(Weather.y, Weather.z)));
            fade = max(fade, smoothstep(44, 72, s));
            c = lerp(c, veil(l, d), fade);
        }
    }
    return float4(max(c * k3.a + k3.rgb, 0), 0);
}

// ---- Things ----

struct One { float4 where, way, look, more; };
cbuffer All : register(b1) { One Ones[128]; };

/// How an airline paints its aircraft. Liveries.cs has them all, and says what the numbers mean.
struct Livery { float4 body, belly, tail, tail2, tail3, engine, tip, ink; };
cbuffer Paints : register(b3) { Livery Liveries[192]; };
Texture2D<float> Names : register(t9); // The names of the airlines, one under the other.

struct Spot { float4 at : SV_Position; float2 uv : TEXCOORD0; float3 ray : TEXCOORD1; nointerpolation uint id : TEXCOORD2; };

/// On the page: right, down, and how far ahead.
float3 flat(View e, float3 p) { float3 v = p - e.o; float z = max(dot(v, e.f), 0.004); return float3(dot(v, e.r) / z * e.k, 0.5 - dot(v, e.u) / z * e.k, z); }

Spot Place(uint i : SV_VertexID, uint n : SV_InstanceID)
{
    One o = Ones[n]; View e = camera(); Spot s;
    float2 corners[6] = { float2(-1, -1), float2(1, -1), float2(-1, 1), float2(-1, 1), float2(1, -1), float2(1, 1) };
    float2 c = corners[i];
    float2 at;
    if (o.more.w < 0.5)
    {
        float size = o.where.w * 1.22, gap = length(o.where.xyz - e.o);
        if (gap < size * 1.4) at = float2(c.x * Size.x * Size.w * 0.5, c.y * 0.5 + 0.5); // It is all around the camera.
        else
        {
            float3 f = flat(e, o.where.xyz);
            float r = size * e.k / sqrt(max(f.z * f.z - size * size, 1e-6)) * (1 + 0.35 * dot(float2(f.x, f.y - 0.5), float2(f.x, f.y - 0.5))) + 4 * Size.w;
            at = f.xy + c * r;
        }
        s.uv = c;
    }
    else
    {
        // A line with a part behind the camera is cut there.
        float3 p = o.where.xyz, q = o.way.xyz; float zp = dot(p - e.o, e.f), zq = dot(q - e.o, e.f); const float least = 0.03;
        float u0 = 0, u1 = 1;
        if (zp < least && zq > least) u0 = (least - zp) / (zq - zp); else if (zq < least && zp > least) u1 = (least - zp) / (zq - zp);
        float3 a = flat(e, lerp(p, q, u0)), b = flat(e, lerp(p, q, u1));
        float2 way = b.xy - a.xy; float len = max(length(way), 1e-5); way /= len;
        float x = c.x * 0.5 + 0.5, w = max(o.where.w * e.k / (x < 0.5 ? a.z : b.z), 1.2 * Size.w) * 2.4;
        at = lerp(a.xy, b.xy, x) + float2(-way.y, way.x) * c.y * w;
        if (zp < least && zq < least) at = -9;
        s.uv = float2(lerp(u0, u1, x), c.y);
    }
    s.ray = e.f * e.k + e.r * at.x + e.u * (0.5 - at.y);
    s.at = float4(at.x / (Size.x * Size.w) * 2, 1 - at.y * 2, 0, 1);
    s.id = n;
    return s;
}

/// What an airline paints on its fin. u goes from its front, 0, to its back, 1, and v up from the hull.
float3 sign1(Livery y, float u, float v, float px)
{
    int how = (int)(y.tail.w + 0.5); float k = y.tail2.w;
    float3 a = y.tail.rgb, b = y.tail2.rgb, c = y.tail3.rgb;
    float2 q = float2((u - 0.5) * 0.62, v - 0.56); // Round is round here.
    float e = px * 1.5;
    if (how == 1) { float s = frac((v + 0.30 * u) * k); return lerp(lerp(a, b, inside(0.34 - s, e * k)), c, inside(0.67 - s, e * k)); }        // Bands across.
    if (how == 2) return lerp(a, b, inside(length(q) - k, e));                                                                               // A disc.
    if (how == 3) return lerp(a, b, inside(abs(length(q) - k) - k * 0.17, e));                                                                // A ring.
    if (how == 4) { float s = v - 0.92 + abs(q.x) * 1.25; return lerp(lerp(a, b, inside(s + 0.02, e) * inside(0.42 - v, e)), c, inside(s + 0.26, e) * inside(0.42 - v, e)); } // A peak in two colours.
    if (how == 5) return lerp(a, lerp(b, c, inside(v - k - 0.17 - 0.55 * (0.5 - u), e)), inside(v - k - 0.30 - 0.55 * (0.5 - u), e));          // Parted by lines that rise.
    if (how == 6) { float s = v * 1.08 + 0.07 * sin(u * 7 + v * 2.5) - 0.05; return s > 0.68 ? lerp(b, a, inside(0.68 - s, e)) : s > 0.36 ? lerp(c, b, inside(0.36 - s, e)) : c; } // A flag in the wind.
    if (how == 7) { float2 g = float2(u * 0.62, v) * k, i = floor(g), f = frac(g) - 0.5; float n = hash(i + 3.1); return lerp(a, lerp(b, c, step(0.6, n)), inside(length(f) - 0.16 - 0.26 * n * v, e * k)); } // Dots.
    if (how == 8) { float s = min(max(abs(q.x) - 0.055, abs(q.y) - 0.19), max(abs(q.y) - 0.055, abs(q.x) - 0.19)); return lerp(a, b, inside(s, e)); } // A cross.
    if (how == 9) { float w = atan2(q.x, q.y), s = length(q) * cos(fmod(abs(w) + PI / 5, 2 * PI / 5) - PI / 5 ) / (0.42 + 0.58 * abs(cos(w * 2.5))); return lerp(a, b, inside(s - k * 0.62, e)); } // A star.
    if (how == 10) return lerp(lerp(a, b, smoothstep(0.05, 0.80, v + 0.25 * (0.5 - u))), c, smoothstep(0.70, 1.15, v + 0.25 * (0.5 - u)));       // From one colour into the next.
    if (how == 11) // A curved feather.
    {
        float s = max(length(q - float2(0.10, -0.16)) - 0.36, 0.30 - length(q - float2(0.19, -0.22))), t2 = max(length(q - float2(0.10, -0.24)) - 0.26, 0.21 - length(q - float2(0.17, -0.29)));
        return lerp(lerp(a, b, inside(s, e)), c, inside(t2, e));
    }
    if (how == 12) { float2 g = float2(u * 0.62 + v * 0.35, v) * k, i = floor(g); float n = hash(i + 1.7); return n < 0.34 ? a : n < 0.70 ? b : c; }   // Fields of colour.
    if (how == 13) { float s = abs(frac((u * 0.8 - v * 0.62) * k) - 0.5) - 0.17; return lerp(a, lerp(b, c, step(0.52, v)), inside(s, e * k)); } // Lines that lean.
    if (how == 14) { float w = atan2(q.x, q.y + 0.30), s = length(q + float2(0, 0.30)); return lerp(a, lerp(b, c, step(0.36, s)), inside(abs(frac(w * k / PI) - 0.5) - 0.24, e * 8) * step(0.12, s) * step(s, 0.62)); } // Rays.
    return a;
}

/// A line behind a plane, one down to the land, or mist. All that is not made of triangles.
float4 Thing(Spot v) : SV_Target
{
    One o = Ones[v.id]; View e = camera(); Lamp l = lamp();
    // Behind a cloud it is not to be seen.
    float2 page = v.at.xy * Size.zw;
    float3 d = normalize(v.ray);
    float4 k0 = CloudAt.SampleLevel(Clamp, page, 0); float kf = CloudFar.SampleLevel(Clamp, page, 0);
    float3 high = air(normalize(float3(d.x * 0.5, 0.8, 0.5))), level = air(normalize(float3(d.x, 0.02, d.z)));
    float y = v.uv.y, x = v.uv.x, s = lerp(length(o.where.xyz - e.o), length(o.way.xyz - e.o), x);
    float a; float3 k;
    float mu = dot(d, l.to);
    float3 mist = l.light * (hg(mu, 0.72) * 0.9 + hg(mu, 0) * 1.2) * 1.6 * (1 - 0.8 * l.grey);
    if (o.more.w < 1.5)
    {
        // Two bands that swirl, run into each other and are blown apart.
        float len = length(o.where.xyz - o.way.xyz), seed = o.more.z * 9, thin = o.where.w;
        float2 q = float2(x * len / max(thin * 14, 0.02) + seed, y);
        float swirl = (noise(q * float2(1.4, 1.5)) - 0.5) * smoothstep(0.05, 0.7, x) * 0.55;
        float gap = lerp(0.20, 0.27, x), w = lerp(0.045, 0.36, pow(x, 0.62));
        float left = exp(-pow((y - gap + swirl) / w, 2)), right = exp(-pow((y + gap + swirl) / w, 2));
        a = max(left, right) * 0.75 + 0.25 * (left + right);
        float puffs = 0.62 + 0.75 * (noise(float2(q.x * 3.4, y * 2.6 + seed)) * 0.6 + noise(float2(q.x * 8.5, y * 6)) * 0.4);
        a *= lerp(1, puffs * puffs, smoothstep(0.0, 0.35, x)) * pow(1 - x, 1.15) * smoothstep(0, 0.012, x) * smoothstep(1, 0.72, abs(y));
        k = mist * lerp(1.15, 0.75, smoothstep(-0.4, 0.4, y)) + high * 0.55 + level * 0.18;
    }
    else if (o.more.w < 2.5) { a = exp(-y * y * 9) * 0.5 * step(0.5, frac(x * 16)) * (1 - x * 0.5); k = float3(0.35, 0.62, 0.85) * (0.15 + 0.6 * l.day); }
    else
    {
        // Mist that rushes past the camera, which shows how fast it goes.
        float n = noise(float2(x * 3 + o.more.z * 40, y * 1.6 + 9)) * 0.65 + noise(float2(x * 9 + o.more.z * 40, y * 5)) * 0.35;
        a = smoothstep(0.30, 0.85, n) * sin(PI * saturate(x)) * exp(-y * y * 5) * smoothstep(1, 0.6, abs(y)); k = mist + high * 0.7 + level * 0.3;
    }
    float3 fade = fading(s * 0.8);
    k = lerp(k, level, fade);
    a = saturate(a * o.look.w * o.more.y) * (1 - (1 - k0.a) * smoothstep(kf - 0.6, kf + 0.6, s));
    return float4(k * o.look.rgb * a, a);
}

// ---- Planes ----
// They are made of triangles, which PlaneMesh.cs makes from the measures of each type. All measures here are metres: x to the nose, y up and z to the right.

cbuffer Craft : register(b4)
{
    float4 At;          // Where it is, and how long a metre is there.
    float4 AX, AY, AZ;  // Its directions. Then how much of it is to be seen, which colours it has, and chance.
    float4 Key;         // Where the light comes from, in its directions. 1 is a model in a studio.
    float4 How;         // 1 when it has a skin of its own, 1 when Shadow is of it, and half of what Shadow shows.
};
cbuffer Frame : register(b5) { float4 F[48]; }; // See Say() in PlaneMesh.cs.
struct Corner1 { float3 p, n; float2 t; float stuff, more; };
StructuredBuffer<Corner1> Corners : register(t10);
StructuredBuffer<float2> Open : register(t11);   // How much of the sky each corner sees.
Texture2D<float> Shadow : register(t12);
Texture2DArray<float4> Tails : register(t16);    // The tails that are drawn in PlaneSkins.cs, small. Its left side is beside its right one.
Texture2D<float4> Art : register(t13);           // What is on the fin of the one in focus, see PlaneSkins.cs.
Texture2D<float4> Words : register(t14);         // And its name and number.

struct Bit
{
    float4 at : SV_Position; centroid float3 p : TEXCOORD0; centroid float3 n : TEXCOORD1; centroid float3 t : TEXCOORD2; centroid float open : TEXCOORD3; nointerpolation float stuff : TEXCOORD4;
};

float4 seenat(View e, float3 w, float nearer)
{
    float3 v = w - e.o; float z = dot(v, e.f);
    return float4(dot(v, e.r) * e.k * 2 / (Size.x * Size.w), dot(v, e.u) * e.k * 2, 0.0002 * (1 + nearer), z);
}
Bit Body(uint i : SV_VertexID)
{
    Corner1 c = Corners[i]; View e = camera(); Bit b;
    float3 w = At.xyz + (AX.xyz * c.p.x + AY.xyz * c.p.y + AZ.xyz * c.p.z) * At.w;
    // Thin parts far away would come and go between the pixels, so they are a bit thicker there.
    float px = dot(w - e.o, e.f) * Size.w / e.k / At.w;
    float3 p = c.p + c.n * clamp(px * 0.42 - 0.01, 0, 0.4) * step(c.stuff, 16.5);
    w = At.xyz + (AX.xyz * p.x + AY.xyz * p.y + AZ.xyz * p.z) * At.w;
    b.at = seenat(e, w, 0); b.p = c.p; b.n = c.n; b.t = float3(c.t, c.more); b.stuff = c.stuff;
    float2 o = Open[i]; b.open = o.y > 0 ? saturate(o.x / o.y) : 1;
    return b;
}

/// As the light sees it. All of it lies within half1 around the middle.
float3 bylight(float3 p, float3 to, float half1)
{
    float3 a = normalize(cross(abs(to.y) > 0.9 ? float3(1, 0, 0) : float3(0, 1, 0), to)), b = cross(to, a);
    return float3(dot(p, a), dot(p, b), dot(p, to)) / half1;
}
float4 Shade(uint i : SV_VertexID) : SV_Position { float3 q = bylight(Corners[i].p, Key.xyz, How.z); return float4(q.xy, q.z * 0.5 + 0.5, 1); }

RWStructuredBuffer<float2> OutOpen : register(u0);
/// Once for each of many directions: which corners see that part of the sky.
[numthreads(64, 1, 1)] void Skylight(uint3 id : SV_DispatchThreadID)
{
    uint n, s; Corners.GetDimensions(n, s); if (id.x >= n) return;
    Corner1 c = Corners[id.x]; float w = dot(c.n, Key.xyz); if (w <= 0.02) return;
    float3 q = bylight(c.p + c.n * How.z * 0.006, Key.xyz, How.z);
    uint sw, sh; Shadow.GetDimensions(sw, sh);
    float d = Shadow.Load(int3((float2(q.x, -q.y) * 0.5 + 0.5) * sw, 0));
    // What is far away takes less of the light, since that comes around it.
    float gap = (d - (q.z * 0.5 + 0.5)) * 2 * How.z;
    OutOpen[id.x] += float2(w * (gap < How.z * 0.004 ? 1 : saturate(gap / (How.z * 1.1)) * 0.75), w);
}

/// How far it is from an area with four corners, less than 0 within.
float quad(float2 p, float2 a, float2 b, float2 c, float2 d)
{
    float2 v[4] = { a, b, c, d }; float s = 1, r = dot(p - a, p - a);
    [unroll] for (int i = 0, j = 3; i < 4; j = i, i++)
    {
        float2 e = v[j] - v[i], w = p - v[i], q = w - e * saturate(dot(w, e) / max(dot(e, e), 1e-6)); r = min(r, dot(q, q));
        bool3 k = bool3(p.y >= v[i].y, p.y < v[j].y, e.x * w.y > e.y * w.x); if (all(k) || !any(k)) s = -s;
    }
    return s * sqrt(r);
}
struct Paint1 { float3 c; float rough, metal, lit, coat; float3 n; };
void lay(inout Paint1 k, float3 c, float rough, float much) { k.c = lerp(k.c, c, much); k.rough = lerp(k.rough, rough, much); }
/// A thin line that becomes fainter where it is thinner than a pixel.
float rule(float d, float w, float px) { return saturate((w + px * 0.5 - abs(d)) / px) * min(1, 2 * w / px); }

void name(inout Paint1 k, Livery y, float s, float w, float3 p, float px, float half1, inout float word)
{
    if (y.ink.w < 0 || abs(p.z) < F[0].y * 0.12) return;
    float fat = F[0].z, big = min(y.tip.w, 1), aspect = y.engine.w; // 0 is over the windows, and 1 across them.
    float high = fat * (big > 0.5 ? 0.98 * y.tip.w : 0.46), len = min(high * aspect, F[0].x * (big > 0.5 ? 0.36 : 0.33)); high = len / aspect;
    float from = max(F[0].x * (big > 0.5 ? 0.185 : 0.165), F[3].z * 1.75 + 0.6), x = p.z < 0 ? (s - from) / len : (from + len - s) / len;
    float v = 0.5 - (p.y - fat * lerp(F[2].w > 30 ? 0.30 : 0.60, 0.42 / max(y.tip.w, 1), big)) / high;
    if (x <= 0 || x >= 1 || v <= 0 || v >= 1) return;
    if (How.x > 0.5) word = Words.SampleBias(Clamp, float2(x, v * 0.75), -0.5).x;
    else
    {
        float lod = max(0, log2(px / high * 48));
        float one = Names.SampleLevel(Clamp, float2(x * aspect * 48 / 1024, (y.ink.w + clamp(v, 0.02, 0.98)) / 192), lod);
        word = saturate((one - 0.5) * lerp(2.2, 1, saturate(lod)) + 0.5) * step(0.02, one);
    }
    k.c = lerp(k.c, y.ink.rgb, word);
}

/// The windows of the pilots, or of the cabin of a small one. x is how much of it is glass, and y how much is the frame around it.
float2 lookout(float3 p, float s, float px)
{
    float2 r = 0; int n = (int)(F[3].w + 0.5); float small = F[5].z;
    float eye = F[3].z, turned = atan2(abs(p.z), eye - s), wide = max(length(float2(p.z, eye - s)), 0.3);
    if (s > F[0].x * 0.62) return 0;
    [loop] for (int i = 0; i < n; i++)
    {
        float4 a = F[16 + i * 2], b = F[17 + i * 2]; bool round1 = F[28 + i].x > 0.5;
        if (!round1 && abs(p.z) < F[0].y * 0.45) continue;
        float2 q = float2(round1 ? turned * wide : s, p.y), m = float2(round1 ? wide : 1, 1);
        float soft1 = small > 0.5 ? 0.05 : 0.07, d = quad(q, a.xy * m, a.zw * m, b.xy * m, b.zw * m) + soft1 * 0.4;
        d = max(d, -1) - soft1 * 0.4;
        r = max(r, float2(inside(d, px * 1.3), inside(d - (small > 0.5 ? 0.025 : 0.055), px * 1.3)));
    }
    return r;
}

Paint1 hullpaint(Bit b, Livery y, float px)
{
    float doors[6] = { F[4].x, F[4].y, F[4].z, F[4].w, F[5].x, F[5].y };
    Paint1 k; k.c = y.body.rgb; k.rough = 0.20; k.metal = 0; k.lit = 0; k.coat = 1; k.n = 0;
    float3 p = b.p; float M = F[0].x * 0.5, s = M - p.x, fat = F[0].z; int form = (int)(F[5].w + 0.5);
    float angle = b.t.y * 2 * PI, w = form == 1 ? clamp(p.y / fat, -1, 1) : cos(angle), q = p.x / M;
    bool fairing = b.stuff > 0.5 && b.stuff < 1.5; if (fairing) w = min(p.y / fat, -0.5);
    float3 own = y.tail.rgb; int how = (int)(y.body.w + 0.5); float at1 = y.tail3.w; bool freight = y.belly.w > 5; float waist = freight ? y.belly.w - 10 : y.belly.w;
    float e = px / fat, ex = px / M; bool small = F[5].z > 0.5, copter = form == 3;
    // ---- Colours ----
    if (copter)
    {
        float rise = p.y / fat + 0.30 - 0.8 * q * 0.6;
        k.c = lerp(own, y.body.rgb, inside(rise * fat, px)); k.c = lerp(k.c, y.tail2.rgb, inside(abs(rise * fat - 0.09) - 0.06, px));
        k.c = lerp(k.c, own, inside(q + 0.66, ex));
    }
    else if (small && form != 4)
    {
        // Lines along it that rise to the tail, as nearly all of them have.
        float line1 = p.y / fat + 0.12 + 0.30 * q; k.c = lerp(k.c, own, inside((abs(line1) - 0.13) * fat, px)); k.c = lerp(k.c, y.tail2.rgb, inside((abs(line1 + 0.21) - 0.045) * fat, px));
        k.c = lerp(k.c, own, inside(q + 0.80, ex));
    }
    else
    {
        k.c = lerp(k.c, y.belly.rgb, inside(w - waist, e * 1.4));
        if (how == 1 || how == 4 || how == 7)
        {
            float edge = at1 + 0.30 * w - 0.10 * w * w + (how == 7 ? 0.55 * pow(saturate(0.55 - w * 0.75), 2) : 0), g = how == 4 ? 0.095 : 0.045;
            if (how == 4) k.c = lerp(k.c, y.tail3.rgb, inside(q - edge - g * 2, ex * 1.5));
            k.c = lerp(k.c, y.tail2.rgb, inside(q - edge - g, ex * 1.5)); k.c = lerp(k.c, own, inside(q - edge, ex * 1.5));
        }
        else if (how == 2) k.c = lerp(k.c, y.tail2.rgb, inside(abs(w - waist - 0.05) - 0.055, e * 1.4));
        else if (how == 3) { k.c = lerp(k.c, own, inside(abs(w + 0.08) - 0.10, e * 1.4)); k.c = lerp(k.c, y.tail2.rgb, inside(abs(w + 0.25) - 0.045, e * 1.4)); }
        else if (how == 5) k.c = lerp(k.c, own, inside(abs(frac(q * 5.5) - 0.5) - 0.25, ex * 5.5));
        else if (how == 6) k.c = lerp(k.c, y.tail3.rgb, inside(0.70 + 0.08 * w * w - q, ex * 1.5));
    }
    if (fairing) { k.c = lerp(k.c, lerp(0.55, k.c, 0.5), 0.5); k.rough = 0.32; }
    float word = 0; if (!fairing && !small) name(k, y, s, w, p, px, M, word);
    // ---- What it is built of ----
    float ink = 0, lum = dot(k.c, 0.333); float3 dark = lum > 0.12 ? k.c * 0.42 : k.c * 2.2 + 0.02;
    if (!small)
    {
        // The parts of its hull, joined every few metres, and sheets that overlap along it.
        float each1 = fat > 2.5 ? 5.8 : 4.3, x = frac(s / each1 + 0.37) - 0.5; ink = max(ink, rule(x * each1, 0.006, px));
        float turn1 = abs(b.t.y - 0.5) * 2; float around1 = abs(frac(turn1 * 7 + 0.5) - 0.5) / 7 * PI * fat; if (!fairing) ink = max(ink, rule(around1, 0.004, px) * 0.6 * step(F[2].x * 0.8, s));
        // Rows of rivets beside them.
        if (px < 0.011) { float2 g = float2(abs(x * each1) - 0.035, frac(b.t.y * 2 * PI * fat / 0.045) * 0.045 - 0.0225); ink = max(ink, inside(length(g) - 0.0045, px * 1.4) * 0.35 * saturate(1.4 - px * 120)); }
    }
    // ---- Windows ----
    float2 eyes = fairing ? 0 : lookout(p, s, px);
    bool rows = !freight && F[2].y > F[2].x && !fairing && !small && form != 10 && form != 11;
    if (rows && abs(p.z) > F[0].y * 0.5)
    {
        float n = (s - F[2].x) / F[1].x, i = floor(n); float2 hw = F[1].yz; float r = min(hw.x, hw.y) * (hw.x > 0.3 ? 0.98 : 0.72);
        float2 g = float2((frac(n) - 0.5) * F[1].x, p.y - F[1].w); float row = 0;
        float on = step(F[2].x, s) * step(s, F[2].y);
        if (F[2].z > 0 && p.y > F[1].w + 1.2) { g.y = p.y - F[3].x; on = step(F[2].z, s) * step(s, F[2].w - 1.5); row = 1; }
        [unroll] for (int j = 0; j < 6; j++) { float at2 = doors[j]; if (at2 > 0) on *= step(fat > 2.5 ? 0.85 : 0.72, abs(s - at2)); }
        float d = length(max(abs(g) - hw + r, 0)) - r, blur = saturate(px / (hw.x * 1.1) - 0.8);
        float glass = lerp(inside(d, px * 1.2), 4 * hw.x * hw.y / F[1].x / (hw.y * 2 + px * 0.5) * inside(abs(g.y) - hw.y, px * 1.3), blur) * on * 1, frame = inside(d - 0.030, px * 1.2) * on * (1 - blur);
        float n1 = hash(float2(i, row * 31 + (p.z > 0 ? 7 : 3)) + AZ.w * 19.7);
        lay(k, lerp(k.c, 0.42, 0.55), 0.35, frame * 0.8);
        // Some have their blinds down.
        float shade1 = step(0.42, n1) * inside(hw.y * (1 - 2.1 * frac(n1 * 7.3)) - g.y, px * 1.3) * (1 - blur);
        float3 within = lerp(float3(0.016, 0.019, 0.024), float3(0.30, 0.30, 0.29), shade1 * 0.8) * (0.55 + 0.45 * smoothstep(-hw.y, hw.y, -g.y));
        lay(k, within, 0.04, glass); ink *= 1 - glass; k.lit = glass * lerp(step(0.35, n1) * (1 - 0.8 * shade1), 0.6, blur);
    }
    if (!fairing && !small && form != 4)
    {
        // ---- Doors ----
        float door = 9, inside1 = 9, floor1 = F[1].w - 0.98; bool big = fat > 2.5; float2 size = big ? float2(0.53, 0.94) : float2(0.43, 0.90);
        [unroll] for (int j = 0; j < 6; j++)
        {
            float at2 = doors[j]; if (at2 == 0) continue;
            bool over = at2 < 0; float2 h = over ? float2(0.27, 0.48) : size, g = float2(s - abs(at2), p.y - (over ? F[1].w - 0.08 : floor1 + h.y)); float r = over ? 0.10 : 0.16;
            door = min(door, abs(length(max(abs(g) - h + r, 0)) + min(max(abs(g.x) - h.x + r, abs(g.y) - h.y + r), 0) - r));
            if (!over)
            {
                float2 z = g - float2(0, 0.42); lay(k, float3(0.016, 0.019, 0.024), 0.05, inside(length(max(abs(z) - float2(0.03, 0.06), 0)) - 0.06, px * 1.2) * step(F[0].y * 0.4, abs(p.z)));
                ink = max(ink, inside(box(g - float2(0.05, -0.10), float2(0.13, 0.035)), px * 1.2) * 0.8 * step(F[0].y * 0.4, abs(p.z)));
            }
        }
        // Where the bags go in, on its right side, and what is large on the left side of those that carry freight.
        if (p.z > 0) { float2 h = big ? float2(1.35, 0.85) : float2(0.68, 0.55); float y1 = -fat * (big ? 0.50 : 0.52); door = min(door, min(abs(box(float2(s - F[0].x * 0.265, p.y - y1), h)), abs(box(float2(s - F[0].x * 0.665, p.y - y1), h)))); }
        else if (freight && form != 10 && form != 11) door = min(door, abs(box(float2(s - F[0].x * 0.245, p.y - fat * 0.28), big ? float2(1.85, 1.50) : float2(1.7, 1.05))));
        ink = max(ink, rule(door, 0.014, px) * step(F[0].y * 0.25, abs(p.z)) * 1.25);
        // Its number, near the tail.
        if (How.x > 0.5) { float2 h = float2(fat * 0.62, fat * 0.155), g = float2((s - F[7].z * 1.045) * (p.z < 0 ? 1 : -1) / h.x, -(p.y - fat * 0.60) / h.y) * 0.5 + 0.5; if (all(g > 0) && all(g < 1) && abs(p.z) > 0.2) { float n = Words.SampleBias(Clamp, float2(g.x * 0.5, 0.78 + g.y * 0.2), -0.5).x; k.c = lerp(k.c, lum > 0.2 ? float3(0.05, 0.055, 0.07) : 0.8, n); } }
        // The round front with the radar in it ends in a seam, and small plates behind it measure the air.
        ink = max(ink, rule(s - F[3].z * 0.42, 0.010, px));
        // Oil and dust that the wind drew along underneath.
        float streaks = noise(float2(s * 0.35, b.t.y * 160)) * noise(float2(s * 0.12 + 9, b.t.y * 60)); k.c *= 1 - 0.30 * streaks * smoothstep(-0.55, -1, w) * smoothstep(0.2, 0.6, s / F[0].x);
    }
    k.c = lerp(k.c, dark, saturate(ink) * 0.75); k.rough = lerp(k.rough, 0.5, saturate(ink) * 0.5);
    if (eyes.y > 0)
    {
        float3 rim = small ? 0.30 : lum > 0.12 ? float3(0.055, 0.058, 0.062) : 0.05;
        lay(k, rim, 0.45, eyes.y); lay(k, float3(0.010, 0.012, 0.015), 0.03, eyes.x); k.lit = max(k.lit * (1 - eyes.y), eyes.x * 0.10);
    }
    // Sheets of metal are never quite flat, which only shows in what they mirror.
    if (px < 0.12) k.n = (float3(noise(float2(s * 1.9, b.t.y * 36)), noise(float2(s * 1.9 + 40, b.t.y * 36)), noise(float2(s * 1.9 + 80, b.t.y * 36))) - 0.5) * 0.014 * (1 - eyes.x);
    return k;
}

void wingpaint(inout Paint1 k, inout float ink, Bit b, Livery y, float px)
{
    int stuff = (int)(b.stuff + 0.5); float3 p = b.p; float u = abs(b.t.x), v = b.t.y, chord = max(b.t.z, 0.05); bool top = b.t.x >= 0;
    int form = (int)(F[5].w + 0.5); bool small = F[5].z > 0.5;
    // ---- A wing ----
    k.c = small ? y.body.rgb : float3(0.50, 0.52, 0.54); float semi = F[8].y, z = abs(p.z), out1 = z / semi, d = u * chord; k.rough = 0.30;
    if (form == 10 || form == 11) k.c = y.body.rgb * 0.95;
    float front = small ? 0.05 : top ? 0.115 : 0.05; float edge = inside((u - front) * chord, px * 1.2) * (small ? 0 : 1);
    if (!small)
    {
        // Bare metal in front, in parts, for the heat that keeps ice away and the slats.
        k.c = lerp(k.c, 0.66, edge); k.metal = edge * 0.85; k.rough = lerp(k.rough, 0.22, edge); k.coat = 1 - edge * 0.5;
        ink = max(ink, rule((u - front) * chord, 0.012, px)); float parts = abs(frac(out1 * 5.5) - 0.5) / 5.5 * semi; ink = max(ink, rule(parts, 0.010, px) * edge);
        // Flaps and ailerons, and on top the plates that rise to brake.
        float bend = F[8].z / semi, hinge = out1 < 0.74 ? (top ? 0.72 : 0.66) : 0.76, back1 = step(hinge, u);
        ink = max(ink, rule((u - hinge) * chord, 0.014, px) * step(out1, 0.95));
        float cut = min(abs(out1 - 0.74), min(abs(out1 - bend), abs(out1 - 0.95))) * semi; ink = max(ink, rule(cut, 0.012, px) * back1);
        if (top)
        {
            float fold = 0.585; ink = max(ink, rule((u - fold) * chord, 0.009, px) * step(0.14, out1) * step(out1, 0.72));
            float plates = abs(frac((out1 - 0.14) / 0.0725) - 0.5) * 0.0725 * semi; plates = 0.03625 * semi - plates; ink = max(ink, rule(plates, 0.010, px) * step(fold, u) * step(u, hinge) * step(0.14, out1) * step(out1, 0.72));
            k.c *= 1 - 0.07 * step(fold, u) * step(u, hinge) * step(0.14, out1) * step(out1, 0.72);
            // Where one may walk.
            ink = max(ink, rule((u - 0.17) * chord, 0.012, px) * 0.6 * step(out1, 0.6)); 
            ink = max(ink, rule(abs(frac(out1 * 11 + 0.3) - 0.5) / 11 * semi, 0.005, px) * 0.5 * step(front, u) * step(u, fold));
        }
        else
        {
            // Lids of the tanks along the underside.
            float2 g = float2((frac(out1 * semi / 0.95) - 0.5) * 0.95, (u - 0.36) * chord); ink = max(ink, rule(length(g * float2(1, 1.5)) - 0.24, 0.007, px) * 0.8 * step(0.2, out1) * step(out1, 0.9) * step(0.9, chord));
            k.c *= 1 - 0.10 * noise(float2(z * 5, u * 2)) * step(0.4, u);
        }
    }
    else
    {
        k.c = lerp(k.c, y.tail.rgb, inside((0.88 - out1) * semi, px)); 
        ink = max(ink, rule((u - 0.76) * chord, 0.006, px) * step(out1, 0.96)); ink = max(ink, rule((out1 - 0.55) * semi, 0.006, px) * step(0.76, u));
        ink = max(ink, rule(abs(frac(z / 0.36) - 0.5) * 0.36, 0.0025, px) * 0.4);
    }
}
void finpaint(inout Paint1 k, inout float ink, Bit b, Livery y, float px)
{
    int stuff = (int)(b.stuff + 0.5); float3 p = b.p; float u = abs(b.t.x), v = b.t.y, chord = max(b.t.z, 0.05); bool top = b.t.x >= 0;
    int form = (int)(F[5].w + 0.5); bool small = F[5].z > 0.5;
    // ---- The fin ----
    k.rough = 0.20; float M = F[0].x * 0.5, s = M - p.x;
    float line1 = (s - F[6].x - F[7].x * (p.y - F[6].y)) , wide = lerp(F[6].w, F[7].y, saturate(v)), at1 = line1 / wide; // Without what runs forward at its foot.
    k.c = sign1(y, saturate(at1), v, px / max(F[6].z, 0.5));
    if (y.tail.w > 99)
    {
        // Drawn for a fin that leans back by 40 degrees, in parts of its height. The right side is seen in a mirror.
        float2 g = float2((s - F[6].x) / F[6].z + (0.8391 - F[7].x) * v, v), at2 = float2(clamp((g.x + 0.12) / 1.75, 0.004, 0.996) * 0.5 + (p.z > 0 ? 0.5 : 0), 1 - (g.y + 0.12) / 1.22);
        k.c = 0.88 * (How.w > 0.5 ? Art.SampleBias(Clamp, at2, -0.5).rgb : Tails.SampleBias(Clamp, float3(at2, y.tail.w - 100), -0.5).rgb);
    }
    if (form == 3) k.c = y.tail.rgb;
    float lum = dot(k.c, 0.333), rud = small ? 0.62 : 0.70;
    ink = max(rule((at1 - rud) * wide, 0.012, px), rule((v - 0.52) * F[6].z, 0.010, px) * step(rud, at1) * (small ? 0 : 1)) * step(0.02, v); ink = max(ink, rule((v - 0.965) * F[6].z, 0.010, px) * 0.7);
    if (!small) { float edge = inside((at1 - 0.045) * wide, px) * step(0.10, v); k.c = lerp(k.c, 0.62, edge * 0.9); k.metal = edge * 0.8; }
    if (lum < 0.10) { k.c = lerp(k.c, k.c * 2 + 0.03, ink * 0.6); ink = 0; }
}
void stabpaint(inout Paint1 k, inout float ink, Bit b, Livery y, float px)
{
    int stuff = (int)(b.stuff + 0.5); float3 p = b.p; float u = abs(b.t.x), v = b.t.y, chord = max(b.t.z, 0.05); bool top = b.t.x >= 0;
    int form = (int)(F[5].w + 0.5); bool small = F[5].z > 0.5;
    k.c = small ? y.body.rgb : float3(0.58, 0.60, 0.62); if (form == 10 || form == 11) k.c = y.body.rgb; ink = max(rule((u - 0.70) * chord, 0.010, px), rule((v - 0.5) * F[7].w, 0.006, px) * 0.3);
    float edge = small ? 0 : inside((u - 0.055) * chord, px); k.c = lerp(k.c, 0.64, edge); k.metal = edge * 0.8;
    if (form == 2 || form == 13) k.c = lerp(k.c, y.tail.rgb, inside((0.82 - v) * F[7].w, px));
}
void enginepaint(inout Paint1 k, inout float ink, Bit b, Livery y, float px)
{
    int stuff = (int)(b.stuff + 0.5); float3 p = b.p; float u = abs(b.t.x), v = b.t.y, chord = max(b.t.z, 0.05); bool top = b.t.x >= 0;
    int form = (int)(F[5].w + 0.5); bool small = F[5].z > 0.5;
    // ---- An engine ----
    k.c = y.engine.rgb; k.rough = 0.20; float x = b.t.x, reach1 = F[14].w, a = b.t.y; bool props = F[15].z == 2;
    if (props) { ink = max(rule((x - 0.34) * reach1, 0.008, px), rule((x - 0.62) * reach1, 0.008, px)); float soot = smoothstep(0.35, 0.9, x) * noise(float2(x * 3, a * 40)); k.c *= 1 - 0.45 * soot; }
    else
    {
        float lip = inside((x - 0.075) * reach1, px); k.c = lerp(k.c, 0.76, lip); k.metal = lip * 0.95; k.rough = lerp(k.rough, 0.16, lip); k.coat = 1 - lip;
        ink = max(rule((x - 0.075) * reach1, 0.008, px), max(rule((x - 0.30) * reach1, 0.012, px), rule((x - 0.62) * reach1, 0.012, px)));
        ink = max(ink, rule((abs(a - 0.5) - 0.02) * PI * F[14].z, 0.008, px) * step(0.30, x)); // It opens along its lowest line.
        float2 g = float2((x - 0.46) * reach1, (abs(a - 0.5) - 0.24) * PI * F[14].z); ink = max(ink, rule(box(g, float2(0.20, 0.13)), 0.007, px));
        float end = inside((0.965 - x) * reach1, px); k.c = lerp(k.c, 0.34, end * 0.7); k.metal = max(k.metal, end * 0.6);
    }
}

Paint1 partpaint(Bit b, Livery y, float px)
{
    Paint1 k; k.c = 0.55; k.rough = 0.28; k.metal = 0; k.lit = 0; k.coat = 1; k.n = 0;
    int stuff = (int)(b.stuff + 0.5); float3 p = b.p; float u = abs(b.t.x), v = b.t.y, chord = max(b.t.z, 0.05); bool top = b.t.x >= 0;
    int form = (int)(F[5].w + 0.5); bool small = F[5].z > 0.5; float ink = 0;
    if (stuff == 2) wingpaint(k, ink, b, y, px);
    if (stuff == 3) finpaint(k, ink, b, y, px);
    if (stuff == 4) stabpaint(k, ink, b, y, px);
    if (stuff == 6) enginepaint(k, ink, b, y, px);
    if (stuff == 5) { k.c = y.tip.rgb; k.rough = 0.20; k.metal = 0; ink = rule((u - 0.10) * chord, 0.008, px) * 0.6; }
    if (stuff == 7) { float lip = 1 - smoothstep(0.05, 0.12, b.t.x); k.c = lerp(float3(0.20, 0.205, 0.21), 0.76, lip); k.metal = lip; k.rough = lerp(0.45, 0.16, lip); k.coat = 0; if (px < 0.02) k.c *= 1 - 0.25 * step(0.5, frac(b.t.x * 40)) * (1 - lip); }
    if (stuff == 8)
    {
        // Blades that turn too fast to be seen one by one, except as a shimmer.
        float r = b.t.z, a = b.t.y * 2 * PI; float blade = 0.5 + 0.5 * sin(a * 22 + r * 5.5 - Time.x * 3.1), glint = pow(blade, 3);
        k.c = lerp(float3(0.035, 0.037, 0.042), float3(0.20, 0.205, 0.22), glint) * (0.6 + 0.5 * r); k.metal = 0.6; k.rough = 0.34; k.coat = 0; k.n = float3(0, cos(a + 1.2), sin(a + 1.2)) * 0.45 * (blade - 0.2);
    }
    if (stuff == 9) { float a = b.t.y, r = b.t.z; float swirl = inside(abs(frac(a + r * 0.9 - Time.x * 1.7) - 0.5) - 0.055, 0.03) * step(0.12, r); k.c = lerp(float3(0.05, 0.052, 0.058), 0.78, swirl); k.rough = 0.25; }
    if (stuff == 10) { k.c = float3(0.06, 0.058, 0.056); k.rough = 0.6; k.coat = 0; }
    if (stuff == 11) { k.c = lerp(float3(0.42, 0.36, 0.30), float3(0.30, 0.25, 0.22), noise(float2(b.t.x * 6, b.t.y * 20))); k.metal = 0.9; k.rough = 0.36; k.coat = 0; ink = rule((b.t.x - 0.5) * 0.8, 0.006, px); }
    if (stuff == 12) { k.c = lerp(0.55, y.engine.rgb, 0.4); k.rough = 0.25; }
    if (stuff == 13) { k.c = float3(0.028, 0.029, 0.031); k.rough = 0.4; }
    if (stuff == 14) { k.c = 0.68; k.metal = 1; k.rough = 0.20; k.coat = 0; }
    if (stuff == 15) { float hub = 1 - step(0.62, b.t.z); k.c = lerp(0.020, 0.55, hub); k.rough = 0.7; k.coat = 0; }
    if (stuff == 16) { k.c = small || form == 7 || form == 9 ? y.body.rgb : float3(0.54, 0.56, 0.58); if (form == 3) k.c = y.tail.rgb; k.rough = 0.28; }
    k.c *= 1 - 0.62 * saturate(ink); k.rough = lerp(k.rough, 0.5, saturate(ink) * 0.4);
    return k;
}

/// What is around it: the sky, and below the land with what the clouds give back. In a studio, a large soft light over a grey floor.
float3 around(float3 m, float rough, float3 below, bool studio)
{
    if (studio)
    {
        float box1 = smoothstep(0.45, 0.80, m.y) * 1.25 + 0.30 * smoothstep(-0.15, 0.5, m.y) + 0.10;
        return lerp(0.13, box1, smoothstep(-0.12 - rough, 0.10 + rough, m.y)) * float3(0.97, 1, 1.05);
    }
    return lerp(below, air(normalize(float3(m.x, abs(m.y) + 0.02, m.z))) * 1.15, smoothstep(-0.05 - rough, 0.03 + rough, m.y));
}
float shadowed(float3 p, float3 n, float2 at)
{
    float3 q = bylight(p + n * How.z * 0.0035, Key.xyz, How.z); float2 uv = float2(q.x, -q.y) * 0.5 + 0.5; float z = q.z * 0.5 + 0.5, s = 0;
    float a = frac(52.9829189 * frac(dot(at, float2(0.06711056, 0.00583715)))) * 6.283; float2x2 r = turn(a);
    [unroll] for (int i = 0; i < 10; i++) { float t = i * 2.39996, w = sqrt((i + 0.5) / 10) * 1.9 / 2048; float4 g = Shadow.GatherRed(Clamp, uv + mul(r, float2(cos(t), sin(t))) * w); s += dot(step(g, z + 0.0006), 0.25); }
    return s / 10;
}

float4 Paint(Bit b, uint samples : SV_Coverage) : SV_Target
{
    View e = camera(); bool studio = Key.w > 0.5; Livery y = Liveries[(uint)(AY.w + 0.5)];
    float3 w = At.xyz + (AX.xyz * b.p.x + AY.xyz * b.p.y + AZ.xyz * b.p.z) * At.w, d = w - e.o; float far = length(d); d /= far;
    float3 n1 = normalize(b.n), n = normalize(AX.xyz * n1.x + AY.xyz * n1.y + AZ.xyz * n1.z);
    float px = far * Size.w / e.k / At.w; // Metres.
    float facing1 = dot(n, -d), wide = px / sqrt(max(facing1, 0.10));
    if (b.stuff > 16.5)
    {
        // A propeller.
        float r = b.t.x, many = abs(b.t.z), a = b.t.y * 2 * PI; bool rotor = F[15].z == 4 && b.t.z > 0;
        float blade = rotor ? 0.10 + 0.55 * pow(abs(cos((a * many - Time.x * 21) * 0.5)), 26) : 0.13 + 0.16 * pow(abs(cos((a * many - Time.x * 23) * 0.5)), 6);
        blade *= smoothstep(1.0, 0.985, r) * smoothstep(0.05, 0.14, r); float tip1 = smoothstep(0.91, 0.925, r) * smoothstep(0.985, 0.97, r);
        Lamp l1 = lamp(); float3 lit1 = studio ? 0.5 : l1.light * 0.05 + air(float3(0, 1, 0)) * 0.4;
        float3 c1 = lerp(0.09, float3(0.62, 0.58, 0.50), tip1 * (rotor ? 0 : 1)) * lit1; blade = saturate(blade * (0.5 + tip1 * 0.6 + 0.5 * (1 - r)));
        blade *= AX.w; return float4(c1 * blade, blade);
    }
    Paint1 k; if (b.stuff < 1.5) k = hullpaint(b, y, wide); else k = partpaint(b, y, wide);
    n = normalize(n + (AX.xyz * k.n.x + AY.xyz * k.n.y + AZ.xyz * k.n.z)); facing1 = max(dot(n, -d), 0.02);
    float3 key = AX.xyz * Key.x + AY.xyz * Key.y + AZ.xyz * Key.z;
    float open = b.open; open = lerp(open * open, open, 0.5);
    float bright = saturate(dot(n, key)); if (bright > 0 && How.y > 0.5) bright *= shadowed(b.p, n1, b.at.xy); else if (How.y < 0.5) bright *= saturate(open * 1.8 - 0.25);
    float rough = max(k.rough, 0.03), curve = saturate(px * 1.5); rough = sqrt(rough * rough + curve * curve * 0.12);
    Lamp l = lamp(); float3 sun, above, below, level;
    if (studio) { sun = 0.72; above = 0.80; below = 0.17; level = 0.5; }
    else
    {
        above = air(normalize(float3(d.x * 0.5, 0.8, 0.5))) * 1.5 + air(normalize(float3(0.8, 0.12, 0.1))) * 0.25 + air(normalize(float3(-0.8, 0.12, 0.1))) * 0.25; level = air(normalize(float3(d.x, 0.02, d.z)));
        below = lerp(level * 0.42, l.light * 0.030 * (0.4 + max(l.to.y, 0)) * float3(0.85, 1, 1.05) + above * 0.16, 0.5);
        sun = l.light * 0.26 * (1 - 0.85 * l.grey);
    }
    float3 round = lerp(below, above, smoothstep(-1, 1, n.y)) * open;
    float f0 = lerp(0.045, 0.80, k.metal), f = f0 + (1 - f0) * pow(1 - facing1, 5) * (1 - rough) * (1 - rough);
    float3 c = k.c * (1 - k.metal) * (sun * bright + round * 0.80 + 0.0022 * l.night * (1 - Key.w));
    float3 tint = lerp(1, k.c * 1.15, k.metal), m = reflect(d, n);
    c += around(m, rough * rough * 1.6 + 0.01, below * 1.6, studio) * tint * f * lerp(open, 1, 0.25) * lerp(1, 0.75, rough);
    // The sun itself in it.
    float3 hv = normalize(key - d); float nh = saturate(dot(n, hv)), a2 = max(rough * rough, 0.0035); a2 *= a2; float den = nh * nh * (a2 - 1) + 1;
    c += sun * bright * min(a2 / (PI * den * den), 40) * (f0 + (1 - f0) * pow(1 - saturate(dot(key, hv)), 5)) * tint * 0.9;
    if (!studio)
    {
        c += float3(1.0, 0.74, 0.40) * k.lit * (0.55 * l.night + 0.20 * smoothstep(8, -2, Sun.w));
        // At night the lamps on the tailplane shine on the sign of the airline, and the camera has a soft light of its own for one close by.
        if (abs(b.stuff - 3) < 0.5) c += k.c * float3(1, 0.95, 0.85) * 0.22 * l.night * saturate(1.15 - b.t.y * 0.9);
        if (b.stuff < 0.5) c += k.c * 0.018 * l.night;
        c += k.c * (0.25 + 0.75 * facing1) * 0.026 * l.night * saturate(How.x + How.y);
        c = lerp(c, level, fading(far * 0.9) * 0.9);
    }
    else c = c / (1 + c * 0.18);
    float shown1 = AX.w;
    if (!studio)
    {
        float2 page = b.at.xy * Size.zw; float k0 = CloudAt.SampleLevel(Clamp, page, 0).a, kf = CloudFar.SampleLevel(Clamp, page, 0);
        shown1 *= 1 - (1 - k0) * smoothstep(kf - 0.6, kf + 0.6, far) * 0.92;
    }
    return float4(min(max(c, 0), 9) * shown1, shown1);
}

// ---- Its lamps: green at the right, red at the left, and white and red ones that flash ----

struct Beam { float4 at : SV_Position; float2 uv : TEXCOORD0; nointerpolation float3 ink : TEXCOORD1; nointerpolation float2 how : TEXCOORD2; };
Beam Lamps(uint i : SV_VertexID, uint n : SV_InstanceID)
{
    View e = camera(); Lamp l = lamp(); Beam b;
    float2 corners[6] = { float2(-1, -1), float2(1, -1), float2(-1, 1), float2(-1, 1), float2(1, -1), float2(1, 1) };
    float3 p; float3 inks[7] = { float3(0.05, 1.0, 0.30), float3(1.0, 0.06, 0.04), float3(1, 1, 1), float3(1.0, 0.08, 0.05), float3(1.0, 0.08, 0.05), float3(1, 1, 1), float3(1, 1, 1) };
    if (n < 2) p = F[10 + n].xyz; else if (n == 2) p = F[12].xyz; else if (n == 3) p = float3(F[13].z, F[13].y, 0); else if (n == 4) p = float3(F[13].z, F[13].w, 0); else p = F[5 + n].xyz - float3(0.15, 0, 0);
    // The one that flashes twice is quicker than the red one.
    float beat = frac(Time.x / 1.25 + AZ.w), twice = beat < 0.05 || (beat > 0.12 && beat < 0.17) ? 1 : 0, slow = frac(Time.x / 1.1 + AZ.w * 3.1), red = exp(-pow((slow - 0.5) * 16, 2));
    float on = n < 2 ? 1.0 : n == 2 ? 0.55 + 5 * twice : n < 5 ? red * 5 : twice * 9;
    if (F[5].z > 0.5 && n >= 4) on = 0; 
    float3 w = At.xyz + (AX.xyz * p.x + AY.xyz * p.y + AZ.xyz * p.z) * At.w; float z = max(dot(w - e.o, e.f), 1e-4);
    float px = z * Size.w / e.k, r = max(0.30 * At.w * (on > 3 ? 1.7 : 1), px * (on > 3 ? 4.5 : 2.6));
    w += (e.r * corners[i].x + e.u * corners[i].y) * r - normalize(w - e.o) * 0.30 * At.w;
    float dark2 = 0.14 + 0.86 * saturate(l.night + smoothstep(8, -4, Sun.w) * 0.6);
    b.at = seenat(e, w, 0); if (on < 0.01 || AX.w < 0.01) b.at = float4(-9, -9, 0, 1); b.uv = corners[i]; b.ink = inks[n] * on * dark2 * AX.w * 2.0; b.how = float2(length(w - e.o), 0);
    return b;
}
float4 Beams(Beam b) : SV_Target
{
    float r = dot(b.uv, b.uv), a = exp(-r * 9) * 1.0 + exp(-r * 60) * 2; a *= saturate(1 - r);
    float2 page = b.at.xy * Size.zw; float k0 = CloudAt.SampleLevel(Clamp, page, 0).a, kf = CloudFar.SampleLevel(Clamp, page, 0);
    return float4(b.ink * a * (1 - (1 - k0) * smoothstep(kf - 0.6, kf + 0.6, b.how.x)), 0);
}

// ---- From many samples to one ----

Texture2DMS<float4> Many : register(t15);
float4 many(float2 at)
{
    uint w, h, n; Many.GetDimensions(w, h, n); float4 c = 0;
    [loop] for (uint i = 0; i < n; i++) { float4 s = Many.Load(int2(at), i); c += s; }
    return c / n;
}
float4 Gather(Point v) : SV_Target { float4 c = many(v.at.xy); if (all(c == 0)) discard; return c; }
/// One of them alone, for the cards of the interface.
float4 Card(Point v) : SV_Target
{
    float4 c = many(v.at.xy); if (c.a <= 0) return 0;
    float3 k = c.rgb / c.a; k = k < 0.0031308 ? k * 12.92 : 1.055 * pow(max(k, 1e-6), 1 / 2.4) - 0.055;
    return float4(saturate(k) * c.a, c.a);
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
