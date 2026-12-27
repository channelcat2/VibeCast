// The aircraft around a place, over the land as it is there (see TrueLand.cs), or without a place over one that nobody has a map of. One measure is a twelfth of how far it looks.
// Things are planes (More.w = 0), their trails (1) and the thin line from a plane down to the land (2).
// It is drawn in steps, see ThemeSteps.cs: MakeMap, MakeShape and MakeLand once, then for each picture Sky, Clouds, Show with the things, Down and Up for the
// glow, and Finish. Until Finish all colours are light as it is outside, without a limit.

static const float Edge = 12, Base = 0.62, Reach = 62;

Texture3D<float4> Shape : register(t1);  // Billows, and finer ones in three sizes.
Texture2D<float4> Land : register(t2);   // How high it is, how that changes to the right and ahead, and how wet it is. The true land has its lights at night there.
Texture2D<float4> Map : register(t3);    // Where clouds are, where they tower, and two free noises.
Texture2D<float4> AirAt : register(t4);  // The sky in each direction.
Texture2D<float4> CloudAt : register(t5);// The light of the clouds, and how much of what is behind them comes through.
Texture2D<float> CloudFar : register(t6);
Texture2D<float4> Scene : register(t7);  // Everything. Its last number says what stays bright while the page lies over it.
Texture2D<float4> Glow : register(t8);
Texture2D<float4> Looks : register(t18); // The true land from above. Empty where water is.
SamplerState Slanted : register(s2);     // Keeps it sharp where one looks along it.
cbuffer Steps : register(b2)
{
    float4 Past;     // Time in the picture before, free, a count, and how much a new picture counts.
    float4 Part;     // Sizes.
    float4 PastEye, PastAhead, PastDrift;
    float4 True;     // How the measure of the picture fits to the true land, or 0 when it is made up. How much mist hides it. How high snow stays all year, and what one and a half kilometres are.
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
    // Over the clouds the sky is as blue as on a fine day.
    l.grey = smoothstep(0.6, 1.0, Weather.x) * 0.75 * smoothstep(3.6, 2.3, Eye.y);
    float full = 0.35 + 0.65 * (0.5 - 0.5 * cos(Moon.w * 2 * PI)) * smoothstep(-0.05, 0.10, Moon.y);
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
static const float Middle = 4, Deep2 = 3.1781; // log(1 + 92 / 4), as in TrueLand.cs
float2 landuv(float2 p) { p *= True.x > 0 ? True.x : 1; return sign(p) * log(1 + abs(p) / Middle) / Deep2 * 0.5 + 0.5; }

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
    float mount = smoothstep(0.40, 0.66, rough(p * 0.075 + 70, 4) + 0.16 * smoothstep(10, 30, r)) * smoothstep(12.2, 21, r) * land; // Beyond where planes fly, see Ground in PlaneScene.cs.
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

/// How far the wind has carried them.
float2 blown() { return Drift.xy; }

/// Where clouds stand: how much of them, and how high they reach.
static const float Calm = 15; // Within this no cloud towers up, for there the planes and the camera are.
float2 field(float2 p)
{
    float4 m = Map.SampleLevel(Wrap, (p - blown()) / 21, 0);
    float2 tall = Map.SampleLevel(Wrap, (p - blown()) / 21, 3.2).yz; // Without its small bumps, which would become spires.
    float r = length(p);
    float much = m.x + (lerp(-0.34, 0.30, pow(saturate(Weather.x), 0.62)) + 0.12 * smoothstep(0.7, 1, Weather.x)) + 0.05 * smoothstep(12, 40, r);
    much = saturate((much - 0.50) * 3.4);
    // Far away some tower up, over the horizon. Not on a fine day, when they would be thin as needles.
    float tower = lerp(0.10, 1, saturate(Wind.y * 1.6)) * smoothstep(0.2, 0.6, Weather.x) * smoothstep(0.52, 0.70, tall.x + 0.10 * Weather.x) * smoothstep(Calm, Calm + 9, r);
    return float2(much, Base + 0.24 + 0.80 * (1 - (1 - much) * (1 - much)) * (0.55 + 0.6 * tall.y) + 1.5 * tower * (0.25 + 0.95 * saturate((tall.y - 0.25) * 1.8)) * smoothstep(0.12, 0.75, much) * smoothstep(0.44, 0.56, Map.SampleLevel(Wrap, (p - blown()) / 21, 2.6).x + 0.12 * Weather.x));
}
float thickness(float3 p, float2 at, bool fine, float lod)
{
    float h = (p.y - Base) / (at.y - Base);
    if (h <= 0 || h >= 1 || at.x <= 0) return 0;
    float form = saturate(h * 9) * saturate((1 - h * h * h) * 1.25);
    float3 q = p - float3(blown().x, 0, blown().y);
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

float town(float2 p) { if (True.x > 0) return Land.SampleLevel(Clamp, landuv(p), 2).w; return max(exp(-dot(p, p) * 0.42) * (0.35 + 1.1 * Map.SampleLevel(Wrap, p / 6 + 0.1, 1).z), 0.9 * smoothstep(0.66, 0.84, Map.SampleLevel(Wrap, p / 11 + 0.4, 1).w)); }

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
    float open1 = max(0.30, Time.y * 1.15); // Thin as far as the plane that the camera is with, or that would be lost in them.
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
        float a = thickness(p, at, s < 34, lod) * smoothstep(open1, open1 + 0.9, s);
        if (a <= 0.002) { s += step1 * (blank > 2 ? 1.7 : 1); blank++; continue; }
        if (blank > 2) { s -= step1 * 1.2 * frac(grain + i * 0.618); blank = 0; continue; } // Went in with a long step: back a bit.
        blank = 0;
        // How much of it lies between here and the sun.
        float sum = 0, g = 0.035, w = 0;
        for (int k = 0; k < (Holiday.z > 0 ? 3 : 5); k++) { w += g; float3 q = p + l.to * w; sum += thickness(q, field(q.xz), k < 2, lod + 0.5) * g; g *= 2.0; }
        float deep = sum * thick;
        float h = saturate((p.y - Base) / max(at.y - Base, 0.1));
        float3 bright = l.light * (phase.x * exp(-deep) + phase.y * exp(-deep * 0.34) + phase.z * exp(-deep * 0.08)) * lerp(4.3, 5.6, smoothstep(-0.7, 0.3, mu));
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
    float2 went = Drift.xy - PastDrift.xy;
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
    float n = Shape.SampleLevel(Wrap, (float3(q.x, Base + 0.2, q.y) - float3(blown().x, 0, blown().y)) * float3(0.46, 0.60, 0.46), 1).x;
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

/// Waves that run with the wind, long ones faster than short ones, as they do in water. Those too small for a pixel only make it rougher.
/// <param name="deep">How high the ground under it is, less than 0.</param>
float3 water(float2 p, float3 d, Lamp l, float deep, float light, float3 under, float wideness)
{
    float t = Time.x, wind = saturate(Wind.w * 1.2 + 0.12), much = Map.SampleLevel(Wrap, p / 7.3 + float2(t * 0.00022, 0), 0).z, way = atan2(Drift.w, Drift.z), streak = Map.SampleLevel(Wrap, float2(dot(p, Drift.zw) * 0.34, dot(p, float2(-Drift.w, Drift.z)) * 2.0) / 6 - float2(t * 0.0004, 0), 0).w;
    // Gusts darken it in patches, and draw lines along the wind.
    float gust = saturate(0.30 + 1.5 * (much - 0.35) + 0.7 * (streak - 0.5)), spread = 0.004 + 0.050 * wind * (0.35 + 0.9 * gust);
    float2 slope = 0; // No crest is long: they bend, begin and end, or it would look like cloth.
    float2 bent = (float2(noise(p * 3.1 + 5), noise(p * 3.1 + 25)) - 0.5) * 0.10 + (float2(noise(p * 13 + 5), noise(p * 13 + 25)) - 0.5) * 0.030 + (float2(noise(p * 47 + 5), noise(p * 47 + 25)) - 0.5) * 0.010;
    float shore = saturate(1 + deep * 26), calm = 1 - 0.55 * shore * shore, reach1 = 0.0130, lost = 0;
    [unroll] for (int i = 0; i < 9; i++)
    {
        float a = way + 2.6 * (frac(i * 0.618 + 0.21) - 0.5) * (0.8 + i * 0.07), k = 2 * PI / reach1; float2 w = float2(cos(a), sin(a));
        float seen = saturate(1.35 - wideness * k * 0.85), group = 0.05 + 1.9 * pow(noise((p - w * t * 0.0007) / (reach1 * 2.1) + i * 7.1), 1.5), steep = (0.020 + 0.045 * wind) * (0.55 + 0.06 * i) * group * calm;
        // Its crests are sharper than its valleys.
        float h = dot(w, p + bent) * k - sqrt(k) * 0.070 * t + i * 1.7, s1 = sin(h), c1 = cos(h); slope += w * c1 * (1 + 0.55 * s1) * steep * seen; lost += steep * steep * 0.5 * (1 - seen * seen); reach1 *= 0.70;
    }
    spread += lost; float3 m = normalize(float3(-slope.x, 1, -slope.y)); float rough1 = sqrt(spread), facing1 = saturate(dot(m, -d));
    // A rough sea mirrors less of the horizon than a flat one.
    float f = 0.02 + 0.98 * pow(1 - facing1, 5 * exp(-2.69 * rough1)) / (1 + 22.7 * pow(rough1, 1.5));
    float3 up = reflect(d, m); up.y = abs(up.y) + 0.03 + rough1 * 0.55; float3 sky = air(normalize(up)); float low = dot(sky, 0.333); sky = lerp(low, sky, 0.85);
    // The deep is dark and blue. Near land its ground shines through, green at first and then the sand.
    float bed = noise(p * 5) * 0.5 + noise(p * 14 + 3) * 0.3 + noise(p * 37) * 0.2, near = saturate(shore + (bed - 0.5) * 0.35 * shore);
    float3 body = lerp(float3(0.0055, 0.0250, 0.0500), float3(0.0090, 0.0480, 0.0700), much); body = lerp(body, float3(0.010, 0.080, 0.095), smoothstep(0.10, 0.75, near)); body = lerp(body, float3(0.075, 0.175, 0.150), smoothstep(0.80, 1.0, near) * 0.8);
    float3 c = body * (l.light * 0.10 * light * (0.6 + 0.4 * saturate(l.to.y * 2)) + under * 0.50) * (1 - f) + sky * f * 0.80;
    // The sun in all the small mirrors that stand right for it.
    float3 h3 = normalize(l.to - d); float2 off = -h3.xz / max(h3.y, 0.05) - slope; float r2 = max(spread * 0.75, 0.0020);
    float many = exp(-dot(off, off) / r2) / (4 * PI * r2) / pow(max(h3.y, 0.3), 4);
    c += l.light * light * many / (1 + many * 0.45) * f * 0.30;
    // Waves that break where the wind is strong, which come and go.
    float foam = 0; float2 u = p * 95; u.x += noise(p * 40) * 0.9; float2 cell = floor(u), at = frac(u) - 0.5; float2 q = hash2(cell); float life = frac(t * 0.13 + q.x * 7.3), share = pow(saturate(wind * 1.25 - 0.18), 2) * (0.25 + gust) * 0.16;
    float grain = saturate(1.6 - wideness * 95 * 7), one = step(hash(cell + 3.7), share) * smoothstep(0, 0.12, life) * smoothstep(1, 0.25, life); at -= (q - 0.5) * 0.5; at = float2(at.x * 1.3 + at.y * 0.4, at.y - at.x * 0.4);
    foam = lerp(share * 0.10, one * smoothstep(0.30, 0.08, length(at * float2(2.6, 1.0)) + 0.16 * noise(p * 420)), grain);
    // And at the beach, in lines that roll in.
    float roll = 0.5 + 0.5 * sin(deep * 5200 + t * 0.55 + noise(p * 9) * 9), beach = smoothstep(-0.0022, -0.0002, deep) * (0.30 + 0.70 * roll) * smoothstep(0.25, 0.65, noise(p * 62 + float2(0, t * 0.05)) + 0.25); foam = max(foam, beach * 0.75);
    return lerp(c, (l.light * 0.13 * light + under * 0.55) * 0.75, saturate(foam));
}

/// Lights at night: warm streets, white places, and the glow over them.
/// <param name="grid">How bright it is there by day, which tells streets from gardens.</param>
float3 lights(float2 p, Lamp l, float px, float built, float grid)
{
    float seen = saturate(l.night * 1.15 + smoothstep(6, -4, Sun.w) * 0.35); bool known = True.x > 0;
    if (seen <= 0.01) return 0;
    float2 way = known ? p : mul(turn(0.4), p), z = way * (known ? 34 : 20), j = floor(z), h = hash2(j), m = frac(z) - 0.5 - (h - 0.5) * (known ? 0.72 : 0.5);
    float fine = known ? 34 : 20, size = max(0.10, px * fine * 0.55), dot1 = exp(-dot(m, m) / (size * size)) * min(1, 0.010 / (size * size));
    float much = smoothstep(0.12, 0.9, built), one = step(known ? hash(j + 5.3) : h.x, known ? much * (0.10 + 0.30 * grid) : 0.018 + 0.95 * much);
    float2 st = abs(frac(way * 3.2) - 0.5);
    float street = exp(-min(st.x, st.y) * 60) * much * (0.35 + 0.65 * noise(p * 14));
    float road = known ? grid * grid * built * 0.017 : exp(-abs(Map.SampleLevel(Wrap, p / 23 + 0.2, 0).w - 0.5) * 420) * 0.22 * (0.4 + 0.6 * noise(p * 22));
    return (lerp(float3(1.0, 0.50, 0.17), float3(0.9, 0.95, 1.1), step(0.82, h.y)) * dot1 * one * (1.0 + 5 * much) * 1.4 * (known ? 0.20 + 0.35 * grid * hash(j + 9.1) : 1) + float3(1.0, 0.47, 0.15) * (street * (known ? 0.08 : 0.55) + road + much * much * (known ? 0.004 : 0.05))) * seen * 0.62;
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
    float3 c, sea = 0;
    if (True.x > 0)
    {
        // As it is there. What is too small for its pictures is added: rough ground, and roofs where lights shine at night.
        float2 each = True.x * 0.5 / (Deep2 * (Middle + abs(p.xz) * True.x)), on = normalize(d.xz + 1e-5), across = float2(-on.y, on.x) * px * each, along1 = on * min(wideness, px * 16) * each;
        float4 k = Looks.SampleGrad(Slanted, at, across, along1); g = Land.SampleGrad(Slanted, at, across, along1);
        n = normalize(float3(-g.y, 1, -g.z));
        float wet = smoothstep(0.62, 0.38, k.a);
        built = saturate(g.w * 1.15) * (1 - wet);
        c = k.rgb / max(k.a, 0.06);
        float lum = dot(c, float3(0.25, 0.60, 0.15));
        c = lerp(lum, c, 0.88) * 0.92 / (1 + 0.95 * lum);
        float steep = length(g.yz), close = saturate(1 - px * 34);
        float mottled = noise(p.xz * 90) * 0.55 + noise(p.xz * 230) * 0.45;
        c *= 1 + (mottled - 0.5) * lerp(0.60, 0.25, built) * close;
        // Gullies too small for the map of its heights.
        float2 bumps = slope(p.xz * 17).yz * 0.20 * saturate(1.5 - px * 34) + slope(p.xz * 41 + 7).yz * 0.16 * close + slope(p.xz * 97 + 3).yz * 0.12 * saturate(1 - px * 97);
        n = normalize(n + float3(bumps.x, 0, bumps.y) * (0.12 + 0.9 * saturate(steep * 1.4)) * (1 - built));
        float2 u = p.xz * 95, cell = floor(u), q2 = hash2(cell);
        float house = step(0.30, q2.x) * inside(box(frac(u) - 0.5, 0.20 + 0.18 * q2), 0.10 + px * 95), near = saturate(1.2 - sqrt(px * wideness) * 95 * 1.6);
        c *= lerp(1, lerp(0.80, 0.85 + 0.75 * q2.y * q2.y, house), built * near * smoothstep(0.35, 0.15, steep));
        // Snow high up, further down in winter and where the sun hardly comes, and where the weather says that some lies.
        float cold = -g.z / (0.6 + steep), line1 = True.z - True.w * (winter + 0.25 * max(0, 1 - abs(sn - 2.8) * 1.5)) - 0.15 * True.w * cold + (noise(p.xz * 3 + 33) - 0.5) * 0.20 * True.w;
        float white = smoothstep(-0.02, 0.12 * True.w + 0.02, g.x - line1 + (mottled - 0.5) * 0.10 * True.w) * lerp(1, 0.45, smoothstep(1.2, 2.4, steep));
        white *= 1 - 0.45 * saturate(1 - lum * 11); // Dark woods show through it.
        white = max(white, Holiday.y * 0.80 * (1 - 0.45 * built) * smoothstep(1.8, 0.9, steep));
        c = lerp(c, float3(0.74, 0.79, 0.86), white);
        float dark = 1, w = 0.02 + px;
        for (int i = 0; i < 9; i++) { float3 o = p + l.to * w; dark = min(dark, 1 + (o.y - height(o.xz)) * 26 / (0.4 + w * 3)); w *= 1.6; }
        if (wet > 0.002)
        {
            // How deep it is: shallow along the shore. The map of its heights is too rough for that.
            float shoal = Looks.SampleLevel(Clamp, at, 4.4).a, deep = -0.0004 - 0.006 * smoothstep(0.40, 0.05, k.a) - 0.034 * smoothstep(0.50, 0.06, shoal);
            sea = water(p.xz, d, l, deep, light, under, wideness) * wet;
        }
        c *= (l.light * saturate(dot(n, l.to)) * light * saturate(dark) * 0.55 + under * saturate(0.55 + 0.45 * n.y) * 0.50 + l.light * 0.012) * (1 - wet);
        c += sea + lights(p.xz, l, px, built, clamp(lum / 0.17, 0.25, 2.6)); // Streets and large roofs are bright.
    }
    else if (g.x < 0.0006 && g.x > -9)
    {
        c = water(p.xz, d, l, g.x, light, under, wideness);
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
        // Where snow begins: every range has its own height, it reaches further down where the sun hardly comes and in the gullies, and ridges and cliffs stay bare.
        float gully = Land.SampleLevel(Clamp, at, max(lod, 2.0) + 2.2).x - g.x, range = rough(p.xz * 0.21 + 90, 2) / 0.75 - 0.5, cold = -g.z / (0.6 + steep);
        float line1 = lerp(0.76, 0.46, winter) + 0.95 * range + 0.16 * (g.w - 0.5) - 0.15 * cold + 0.12 * (noise(p.xz * 2.6 + 33) - 0.5);
        float lies = g.x - line1 + clamp(gully * 2.6, -0.16, 0.24) - 0.16 * smoothstep(0.7, 1.7, steep), patchy = noise(p.xz * 24 + 9) * 0.6 + mottled * 0.4 - 0.5;
        float white = smoothstep(-0.03, 0.10, lies + patchy * 0.16) * lerp(1, 0.25, smoothstep(1.5, 2.6, steep) * smoothstep(0.55, 0.15, lies));
        white = max(white, 0.55 * smoothstep(0.10, 0.45, patchy + lies * 2.2) * step(-0.2, lies)); // Below it only what is left in patches.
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
        c += lights(p.xz, l, px, built, 1);
    }
    // The rings of a radar, hardly there: how far it is, and which way is north.
    float lines = 0, rp = max(wideness * abs(p.z) / max(r, 0.1) + px * abs(p.x) / max(r, 0.1), 1e-4);
    for (int i2 = 1; i2 <= 3; i2++) lines += inside(abs(r - Edge * i2 / 3) - rp * 0.4, rp * 1.4) * (i2 == 3 ? 0.8 : 0.45);
    float3 ink = float3(0.45, 0.80, 1.0);
    c += ink * lines * (0.10 * l.day + 0.022) * (0.35 + 0.65 * Time.w);
    // The place itself.
    float beat = frac(Time.x / 3.4);
    c += float3(1.0, 0.62, 0.16) * (exp(-r * r * 420) * 2.2 + exp(-r * 7) * 0.12 + exp(-pow((r - beat * 0.75) * 24, 2)) * 0.35 * (1 - beat) * (1 - beat)) * (0.25 + 0.75 * l.day);
    return c;
}

/// Rain and snow around the camera. The drops are on four pipes around it, which lie as the drops go: straight down where nobody moves, and towards who flies.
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

float4 Show(Point v) : SV_Target
{
    View e = camera(); Lamp l = lamp();
    float4 k3 = CloudAt.SampleLevel(Clamp, v.uv, 0);
    if (k3.a < 0.004) return float4(falling(e, l, along(e, v.uv), k3.rgb), 0); // Nothing of the rest is to be seen.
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
        float2 z = d.xz / (up + 0.10); z -= blown() * 0.8;
        float2 bend = float2(noise(z * 0.5 + 5), noise(z * 0.5 + 25)) - 0.5;
        float2 k = mul(turn(0.35), z) + bend * 0.8;
        float sheet = clouds(k * float2(0.55, 1.6), 5), thread = clouds(k * float2(1.3, 5.0) + 11, 6), patch1 = noise(z * 0.36 + 13);
        float ice = smoothstep(0.46, 0.92, sheet * 0.50 + thread * 0.50 + (patch1 - 0.5) * 0.75 + (Holiday.w - 0.30) * 0.42) * smoothstep(0.0, 0.10, up);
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
            float3 far = veil(l, d);
            fade = max(fade, smoothstep(44, 72, s));
            c = lerp(c, far, fade);
            if (True.y > 0.001)
            {
                // A layer of white mist hides a land that is still to come. Plain haze would look like the sea.
                float2 q = (e.o.xz + d.xz * (max(e.o.y, 0.3) / max(-d.y, 0.012)) - blown() * 0.5) * 0.30;
                float rolls = clouds(q + 0.6 * clouds(q * 0.6 + 7, 3), 5), side = clouds(q + l.to.xz * 0.12 + 0.6 * clouds(q * 0.6 + 7, 3), 5);
                float3 white = l.light * (0.21 + 0.40 * clamp(rolls - side, -0.25, 0.35) + 0.10 * rolls) * (1 - 0.6 * l.grey) + air(normalize(float3(0.1, 1, 0.3))) * (0.75 + 0.5 * rolls) + 0.004;
                c = lerp(c, lerp(white, far, saturate(1 - exp(-pow(s * 0.030, 1.6)))), True.y);
            }
        }
    }
    return float4(falling(e, l, d, max(c * k3.a + k3.rgb, 0)), 0);
}

// ---- Things ----

struct One { float4 where, way, look, more; };
cbuffer All : register(b1) { One Ones[128]; };

/// How an airline paints its aircraft. Liveries.cs has them all, and says what the numbers mean.
struct Livery { float4 body, belly, tail, tail2, tail3, engine, tip, ink, word, ink2; };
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
    float4 Seat;        // Where in it the camera is, when the last one is 1.
    float4 Dials, Dials1; // Up, to the right, where it flies to, how fast. Then how high, how it climbs, the time in seconds, and how awake the screens are. For what is around the cockpit that last one is how clear its windows are.
};
cbuffer Frame : register(b5) { float4 F[48]; }; // See Say() in PlaneMesh.cs, and for the last three CabinMesh.cs.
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

/// From the camera to a place on it. In the cockpit both are too near for their places in the world.
float3 fromeye(View e, float3 p)
{
    if (Seat.w > 0.5) { p -= Seat.xyz; return (AX.xyz * p.x + AY.xyz * p.y + AZ.xyz * p.z) * At.w; }
    return At.xyz - e.o + (AX.xyz * p.x + AY.xyz * p.y + AZ.xyz * p.z) * At.w;
}
float4 seenat(View e, float3 v, float nearer)
{
    float z = dot(v, e.f);
    return float4(dot(v, e.r) * e.k * 2 / (Size.x * Size.w), dot(v, e.u) * e.k * 2, 0.0002 * (1 + nearer), z);
}
Bit Body(uint i : SV_VertexID)
{
    Corner1 c = Corners[i]; View e = camera(); Bit b;
    // Thin parts far away would come and go between the pixels, so they are a bit thicker there.
    float px = dot(fromeye(e, c.p), e.f) * Size.w / e.k / At.w;
    float3 p = c.p + c.n * clamp(px * 0.42 - 0.01, 0, 0.4) * step(c.stuff, 16.5);
    b.at = seenat(e, fromeye(e, p), 0); b.p = c.p; b.n = c.n; b.t = float3(c.t, c.more); b.stuff = c.stuff;
    float2 o = Open[i]; b.open = o.y > 0 ? saturate(o.x / o.y) : 1;
    return b;
}

/// As the light sees it. All of it lies within half1 around the middle.
float3 bylight(float3 p, float3 to, float half1)
{
    p -= F[47].xyz;
    float3 a = normalize(cross(abs(to.y) > 0.9 ? float3(1, 0, 0) : float3(0, 1, 0), to)), b = cross(to, a);
    return float3(dot(p, a), dot(p, b), dot(p, to)) / half1;
}
struct Dim { float4 at : SV_Position; float3 p : TEXCOORD0; nointerpolation float stuff : TEXCOORD1; };
Dim Shade(uint i : SV_VertexID) { Dim o; float3 q = bylight(Corners[i].p, Key.xyz, How.z); o.at = float4(q.xy, q.z * 0.5 + 0.5, 1); o.p = Corners[i].p; o.stuff = Corners[i].stuff; return o; }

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
    OutOpen[id.x] += float2(w * (gap < How.z * 0.004 ? 1 : F[47].w > 0.5 ? 0 : saturate(gap / (How.z * 1.1)) * 0.75), w);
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
    // Behind the first door, in halves of the height of the hull, see NamePlace.
    float fat = F[0].z, aspect = y.engine.w, high = fat * y.word.z, len = high * aspect, door = abs(F[4].x) + (fat > 2.5 ? 0.53 : 0.43), most = F[28].y;
    if (len > most) { high *= most / len; len = most; }
    float unit = high / y.word.z, left1 = p.z < 0 ? 1 : 0, gap = y.word.x, mid = y.word.y > 5 ? F[1].w + fat * (y.word.y - 10) : fat * y.word.y;
    // The name of Delta begins with its triangle on both sides, so on the right the name itself is nearer to the door.
    if (y.word.w == 1 && left1 < 0.5) gap = 0.27;
    float from = door + gap * unit, x = left1 > 0.5 ? (s - from) / len : (from + len - s) / len, v = 0.5 - (p.y - mid) / high;
    if (y.word.w == 1)
    {
        float size = unit * 0.52, base1 = mid - high * 0.31; float2 q = float2((left1 > 0.5 ? s - (from - 0.12 * unit) + size * 0.5 : (from + len + 0.12 * unit) - s + size * 0.5) / size, (p.y - base1) / size);
        float r1 = q.x > 0 ? 1 : 0, u = -abs(q.x), d1 = quad(float2(u, q.y), float2(0, 0.72), float2(-0.30, 0.20), float2(0, 0.35), float2(0, 0.36)), d2 = quad(float2(u, q.y), float2(-0.34, 0.15), float2(0, 0.29), float2(0, 0.12), float2(-0.5, 0));
        float3 bright = float3(0.62, 0.010, 0.030), deep = float3(0.27, 0.006, 0.025);
        k.c = lerp(k.c, r1 > 0.5 ? deep : bright, inside(d1 * size, px)); k.c = lerp(k.c, r1 > 0.5 ? bright : deep, inside(d2 * size, px));
    }
    else if (y.word.w == 2)
    {
        float size = high * 0.58; float2 q = float2((s - (from - 1.12 * size)) / size, (p.y - (mid - high * 0.30)) / size);
        // Its red wing below and nearer to the nose, with a round corner, and its blue one above.
        float d1 = min(quad(q, float2(-0.757, 0.14), float2(-0.10, 0.14), float2(0.207, 0.62), float2(-0.09, 0.85)), quad(q, float2(-0.20, 0.14), float2(0.03, 0.19), float2(0.14, 0.36), float2(0.14, 0.66)));
        float d2 = quad(q, float2(0.506, 1.02), float2(0.915, 1.37), float2(0.463, 1.37), float2(0.096, 1.02));
        k.c = lerp(k.c, lerp(float3(0.62, 0.030, 0.022), float3(0.44, 0.018, 0.018), saturate(q.y * 1.3)), inside(d1 * size, px)); k.c = lerp(k.c, lerp(float3(0.012, 0.075, 0.30), float3(0.030, 0.18, 0.55), saturate(q.y * 2.8 - 2.8)), inside(d2 * size, px));
    }
    else if (y.word.w > 2)
    {
        // The harp of Ryanair, the sign of LATAM, which looks the same on both sides, and the bird of Avianca.
        int sign1 = (int)(y.word.w + 0.5); float size = unit * (sign1 == 3 ? 0.80 : sign1 == 4 ? 0.74 : 0.80); float2 q = float2((s - (from - (sign1 == 5 ? 1.25 : 1.02) * size)) / size, (p.y - (mid - size * (sign1 == 4 ? 0.62 : 0.5))) / size);
        if (sign1 == 3)
        {
            float d = min(quad(q, float2(0.02, 0.62), float2(0.90, 0.84), float2(0.86, 0.98), float2(0.06, 0.82)), min(quad(q, float2(0.22, 0.32), float2(0.32, 0.40), float2(0.17, 0.72), float2(0.02, 0.72)), quad(q, float2(0.80, 0.0), float2(0.84, 0.08), float2(0.32, 0.42), float2(0.20, 0.32))));
            [unroll] for (int i = 0; i < 4; i++) d = min(d, quad(q, float2(0.42 + i * 0.12, 0.34 - i * 0.07), float2(0.46 + i * 0.12, 0.31 - i * 0.07), float2(0.45 + i * 0.12, 0.75), float2(0.41 + i * 0.12, 0.75)));
            k.c = lerp(k.c, y.ink.rgb, inside(d * size, px));
        }
        else if (sign1 == 4)
        {
            if (left1 < 0.5) q.x = 0.76 - q.x;
            k.c = lerp(k.c, y.tail2.rgb, inside(quad(q, float2(0.02, 0.72), float2(0.76, 0.82), float2(0.56, 1.0), float2(0.02, 0.92)) * size, px));
            k.c = lerp(k.c, y.ink.rgb, inside(min(quad(q, float2(0.30, 0.42), float2(0.70, 0.48), float2(0.76, 0.74), float2(0.08, 0.63)), quad(q, float2(0.36, 0.02), float2(0.44, 0.08), float2(0.47, 0.26), float2(0.32, 0.26))) * size, px));
        }
        else k.c = lerp(k.c, y.ink.rgb, inside(min(quad(q, float2(0.0, 0.0), float2(0.38, 0.06), float2(0.86, 0.36), float2(0.62, 0.40)), quad(q, float2(0.52, 0.47), float2(0.72, 0.42), float2(0.90, 0.66), float2(0.66, 1.0))) * size, px));
    }
    if (x <= 0 || x >= 1 || v <= 0 || v >= 1) return;
    if (How.x > 0.5) word = Words.SampleBias(Clamp, float2(x, v * 0.75), -0.5).x;
    else
    {
        float lod = max(0, log2(px / high * 48));
        float one = Names.SampleLevel(Clamp, float2(x * aspect * 48 / 1024, (y.ink.w + clamp(v, 0.02, 0.98)) / 192), lod);
        word = saturate((one - 0.5) * lerp(2.2, 1, saturate(lod)) + 0.5) * step(0.02, one);
    }
    k.c = lerp(k.c, x < y.ink2.w ? y.ink.rgb : y.ink2.rgb, word);
}

/// The windows of the pilots, or of the cabin of a small one. x is how much of it is glass, and y how much is the frame around it.
float2 lookout(float3 p, float s, float px)
{
    float2 r = 0; int n = (int)(F[3].w + 0.5); float small = F[5].z;
    float eye = F[3].z, turned = atan2(abs(p.z), eye - s), wide = max(length(float2(p.z, eye - s)), 0.3);
    if (s > F[0].x * (small > 0.5 ? 0.8 : 0.62)) return 0;
    [loop] for (int i = 0; i < n; i++)
    {
        float4 a = F[16 + i * 2], b = F[17 + i * 2]; bool round1 = F[28 + i].x > 0.5;
        if (!round1 && abs(p.z) < F[0].y * 0.45) continue;
        float step1 = F[28 + i].z, s1 = step1 > 0 ? s - step1 * clamp(round((s - (a.x + a.z) * 0.5) / step1), 0, F[28 + i].w) : s; // A row of the same ones.
        float2 q = float2(round1 ? turned * wide : s1, p.y), m = float2(round1 ? wide : 1, 1);
        float soft1 = small > 0.5 ? 0.05 : 0.07, d = quad(q, a.xy * m, a.zw * m, b.xy * m, b.zw * m) + soft1 * 0.4;
        if (!round1 && F[28 + i].x > 0.1) { float2 half1 = float2(a.z - a.x, b.y - a.y) * 0.5; d = (length((q - (a.xy + b.xy) * 0.5) / half1) - 1) * min(half1.x, half1.y) + soft1 * 0.4; }
        // Right above the eye all directions are the same, and there the roof begins, unless all of it is glass.
        if (round1 && small > 0.5 && b.y < F[0].z * 1.1) d = max(d, 0.40 - length(float2(p.z, eye - s)));
        if (round1 && a.x < 0 && b.y >= F[0].z * 1.1) d = max(d, s - eye - 0.95);
        d = max(d, -1) - soft1 * 0.4;
        r = max(r, float2(inside(d, px * 1.3), inside(d - (small > 0.5 ? 0.025 : 0.055), px * 1.3)));
    }
    return r;
}

/// The black band around all windows of the cockpit that the newest Airbus types wear.
float mask(float3 p, float s, float px)
{
    float eye = F[3].z, turned = atan2(abs(p.z), eye - s), wide = max(length(float2(p.z, eye - s)), 0.3), d = 1; int n = (int)(F[3].w + 0.5);
    if (s > eye + 2 || p.y < 0) return 0;
    [loop] for (int i = 0; i < n; i++) { float4 a = F[16 + i * 2], b = F[17 + i * 2]; float2 m = float2(wide, 1); d = min(d, quad(float2(turned * wide, p.y), a.xy * m, a.zw * m, b.xy * m, b.zw * m)); }
    return inside(d - 0.15, px * 1.3);
}

static float Glassy = 0; // How much of what is drawn now is a window one can look through.

/// Light comes into a cockpit through its windows.
void Cut(Dim o) { if (abs(o.stuff - 32) < 0.5 && lookout(o.p, F[0].x * 0.5 - o.p.x, 0.01).x > 0.5 || o.stuff > 41.5 && o.stuff < 42.5) discard; }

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
        // The three ways in which most of them are painted, and those of the army have one colour.
        float pick = frac(AZ.w * 7.31 + 0.2), low1 = -fat, x1 = s / F[0].x, cut1; bool army = y.belly.w > 5;
        if (army) k.c = y.body.rgb;
        else if (pick < 0.34) { cut1 = p.y / fat + 0.30 - 0.48 * q; k.c = lerp(own, k.c, inside(cut1 * fat, px)); k.c = lerp(k.c, y.tail2.rgb, inside(abs(cut1 * fat - 0.09) - 0.06, px)); k.c = lerp(k.c, own, inside(q + 0.66, ex)); }
        else if (pick < 0.67)
        {
            // White in front, and behind a round line the colour of the tail, with a second one before it.
            float2 g = float2(s - F[0].x * 0.20, p.y - fat * 0.75); cut1 = length(g * float2(1, 1.35)) - F[0].x * 0.255;
            k.c = lerp(k.c, own, inside(-cut1, px) * step(0, g.x)); k.c = lerp(k.c, y.tail2.rgb, inside(abs(cut1 + 0.14) - 0.045, px) * step(0, g.x)); k.c = lerp(k.c, own, inside(-(p.y - fat * 0.86), px) * step(F[3].z * 0.9, s));
        }
        else
        {
            // Dark, with light lines that sweep up along its sides.
            k.c = own; float up1 = p.y / fat + 0.62 - pow(saturate((s - F[3].z * 0.6) / (F[0].x * 0.42)), 1.7) * 1.45;
            float n1 = up1 / 0.34; k.c = lerp(k.c, n1 > 1 ? y.tail2.rgb : y.body.rgb, inside((abs(frac(n1) - 0.5) - lerp(0.05, 0.30, saturate((s - F[3].z * 0.7) / (F[0].x * 0.3)))) * 0.34 * fat, px) * step(0, n1) * step(n1, 2) * step(F[3].z * 0.7, s));
        }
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
        else if (how == 6) k.c = lerp(k.c, y.tail3.rgb, inside(at1 + 0.08 * w * w - q, ex * 1.5));
        else if (how == 8)
        {
            // From over the cockpit along the windows, and down in a point behind the wing.
            float f = s / F[0].x, over = f < 0.29 ? 2 : f < 0.47 ? lerp(1.0, 0.08, pow((f - 0.29) / 0.18, 1.25)) : lerp(0.08, -0.74, (f - 0.47) / 0.193);
            float under = f < 0.105 ? lerp(0.68, 0.42, (f - 0.06) / 0.045) : f < 0.36 ? lerp(0.42, -0.14, pow(saturate((f - 0.105) / 0.255), 0.8)) : f < 0.504 ? lerp(-0.14, -0.36, (f - 0.36) / 0.144) : lerp(-0.36, -0.77, (f - 0.504) / 0.159);
            k.c = lerp(k.c, own, inside(max(w - over, under - w), e * 1.4) * inside(max(0.055 - f, f - 0.663), ex));
        }
    }
    if (y.tail.w > 99 && !copter && !small)
    {
        // What was drawn for this airline below its fin, from the side and in parts of the height of that fin. See PlaneArt.cs.
        float2 g = float2(((s - F[6].x) / F[6].z * 1000 + 1670) / 3300, (1 - p.y / fat) * 0.5);
        if (g.x > 0 && g.x < 1)
        {
            float2 at2 = float2(clamp(g.x, 0.002, 0.998) * 0.5 + (p.z > 0 ? 0.5 : 0), lerp(0.797, 0.996, saturate(g.y)));
            float wide = px / F[6].z * 0.1515; float4 art = How.w > 0.5 ? Art.SampleLevel(Clamp, at2, log2(max(wide * 3072, 1))) : Tails.SampleLevel(Clamp, float3(at2, y.tail.w - 100), log2(max(wide * 512, 1)));
            k.c = lerp(k.c, 0.88 * art.rgb, art.a);
        }
    }
    if (fairing && !copter) { k.c = lerp(k.c, lerp(0.55, k.c, 0.5), 0.5); k.rough = 0.32; }
    float word = 0; if (!fairing && !small) name(k, y, s, w, p, px, M, word);
    // ---- What it is built of ----
    float ink = 0, lum = dot(k.c, 0.333); float3 dark = lum > 0.12 ? k.c * 0.42 : k.c * 2.2 + 0.02;
    if (!small)
    {
        // The parts of its hull, joined every few metres, and sheets that overlap along it.
        float each1 = fat > 2.5 ? 5.8 : 4.3, x = frac(s / each1 + 0.37) - 0.5; ink = max(ink, rule(x * each1, 0.006, px));
        float turn1 = abs(b.t.y - 0.5) * 2; float around1 = abs(frac(turn1 * 7 + 0.5) - 0.5) / 7 * PI * fat; if (!fairing) ink = max(ink, rule(around1, 0.004, px) * 0.6 * step(F[2].x * 0.8, s));
        // No two of them have quite the same white, or the same shine.
        float own1 = hash(float2(floor(s / each1 + 0.87) * 3.1 + floor(turn1 * 7 + 0.5) * 17.3, p.z > 0 ? 5 : 2)); k.c *= 0.975 + 0.035 * own1; k.rough *= 0.80 + 0.55 * own1;
        // Rows of rivets beside them.
        if (px < 0.011) { float2 g = float2(abs(x * each1) - 0.035, frac(b.t.y * 2 * PI * fat / 0.045) * 0.045 - 0.0225); ink = max(ink, inside(length(g) - 0.0045, px * 1.4) * 0.35 * saturate(1.4 - px * 120)); }
    }
    // ---- Windows ----
    float2 eyes = fairing ? 0 : lookout(p, s, px);
    bool rows = !freight && F[2].y > F[2].x && !fairing && !small && form != 10 && form != 11;
    bool listed = F[2].z == 0 && F[2].w > 0;
    if (rows && abs(p.z) > F[0].y * 0.5)
    {
        float n = (s - F[2].x) / F[1].x, i = floor(n); float2 hw = F[1].yz; float r = min(hw.x, hw.y) * (hw.x > 0.3 ? 0.98 : 0.72);
        float2 g = float2((frac(n) - 0.5) * F[1].x, p.y - F[1].w); float row = 0;
        float on = step(F[2].x, s) * step(s, F[2].y);
        if (F[2].z > 0 && p.y > F[1].w + 1.2) { g.y = p.y - F[3].x; on = step(F[2].z, s) * step(s, F[2].w - 1.5); row = 1; }
        // Business jets have other windows on each side, so they say which.
        if (listed) on *= ((uint)(p.z < 0 ? F[2].w : F[3].x) >> (uint)clamp(i, 0, 19)) & 1;
        else [unroll] for (int j = 0; j < 6; j++) { float at2 = doors[j]; if (at2 > 0) on *= step(fat > 2.5 ? 0.85 : 0.72, abs(s - at2)); }
        float d = length(max(abs(g) - hw + r, 0)) - r; if (listed && F[2].w >= 1048576) d = (length(g / hw) - 1) * min(hw.x, hw.y);
        float blur = saturate(px / (hw.x * 1.1) - 0.8);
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
            float at2 = doors[j]; if (at2 == 0 || listed && (at2 > 0) == (p.z > 0)) continue;
            bool over = at2 < 0; float2 h = over ? float2(0.27, 0.48) : size, g = float2(s - abs(at2), p.y - (over ? F[1].w - 0.08 : floor1 + h.y)); float r = over ? 0.10 : 0.16;
            if (listed) { h = over ? float2(0.24, 0.39) : fat * float2(0.36, 0.785); g.y = p.y - (over ? F[1].w - 0.12 : 0); r = 0.11; }
            door = min(door, abs(length(max(abs(g) - h + r, 0)) + min(max(abs(g.x) - h.x + r, abs(g.y) - h.y + r), 0) - r));
            if (!over)
            {
                float2 z = g - float2(0, 0.42); if (!listed) lay(k, float3(0.016, 0.019, 0.024), 0.05, inside(length(max(abs(z) - float2(0.03, 0.06), 0)) - 0.06, px * 1.2) * step(F[0].y * 0.4, abs(p.z)));
                ink = max(ink, inside(box(g - float2(0.05, -0.10), float2(0.13, 0.035)), px * 1.2) * 0.8 * step(F[0].y * 0.4, abs(p.z)));
            }
        }
        // Where the bags go in, on its right side, and what is large on the left side of those that carry freight.
        if (listed) { }
        else if (p.z > 0) { float2 h = big ? float2(1.35, 0.85) : float2(0.68, 0.55); float y1 = -fat * (big ? 0.50 : 0.52); door = min(door, min(abs(box(float2(s - F[0].x * 0.265, p.y - y1), h)), abs(box(float2(s - F[0].x * 0.665, p.y - y1), h)))); }
        else if (freight && form != 10 && form != 11) door = min(door, abs(box(float2(s - F[0].x * 0.245, p.y - fat * 0.28), big ? float2(1.85, 1.50) : float2(1.7, 1.05))));
        ink = max(ink, rule(door, 0.014, px) * step(F[0].y * 0.25, abs(p.z)) * 1.25);
        // Its number, near the tail.
        if (How.x > 0.5 && !(listed && form == 9)) { float2 h = float2(fat * 0.62, fat * 0.155), g = float2((s - (listed ? F[2].y + h.x + 0.1 : F[7].z * 1.045)) * (p.z < 0 ? 1 : -1) / h.x, -(p.y - (listed ? -0.10 * fat : fmod(y.tip.w, 2) > 0.5 ? F[1].w - fat * 0.30 : fat * (F[2].z > 0 && F[2].w > F[7].z ? 0.36 : 0.60))) / h.y) * 0.5 + 0.5; if (all(g > 0) && all(g < 1) && abs(p.z) > 0.2) { float n = Words.SampleBias(Clamp, float2(g.x * 0.5, 0.78 + g.y * 0.2), -0.5).x; k.c = lerp(k.c, lum > 0.3 ? float3(0.05, 0.055, 0.07) : 0.8, n); } }
        // The round front with the radar in it ends in a seam, and small plates behind it measure the air.
        ink = max(ink, rule(s - F[3].z * 0.42, 0.010, px));
        // Oil and dust that the wind drew along underneath.
        float streaks = noise(float2(s * 0.35, b.t.y * 160)) * noise(float2(s * 0.12 + 9, b.t.y * 60)); k.c *= 1 - 0.30 * streaks * smoothstep(-0.55, -1, w) * smoothstep(0.2, 0.6, s / F[0].x);
    }
    k.c = lerp(k.c, dark, saturate(ink) * 0.75); k.rough = lerp(k.rough, 0.5, saturate(ink) * 0.5);
    if (F[3].y > 0.5 && !fairing) { float band = mask(p, s, px); lay(k, 0.010, 0.10, band); }
    if (eyes.y > 0)
    {
        float3 rim = F[3].y > 0.5 ? 0.012 : copter ? min(k.c * 0.6 + 0.008, 0.10) : small ? 0.30 : lum > 0.12 ? float3(0.20, 0.21, 0.22) : 0.10; float edge = saturate(eyes.y - eyes.x);
        // A frame of metal with bolts, then a dark seal, and behind the glass a hint of the panel and the seats.
        lay(k, rim, 0.40, eyes.y); k.metal = copter ? 0 : edge * 0.5; float deep = saturate(p.y / fat * 1.6 - 0.3);
        lay(k, lerp(float3(0.030, 0.028, 0.026), float3(0.007, 0.009, 0.012), deep) * (0.6 + 0.8 * noise(float2(s * 3, b.t.y * 26))), 0.02, eyes.x); k.metal = lerp(k.metal, 0.05, eyes.x); k.coat *= 1 - 0.7 * eyes.x; k.lit = max(k.lit * (1 - eyes.y), eyes.x * 0.10);
    }
    Glassy = eyes.x;
    if (copter && eyes.y <= 0)
    {
        // Where its sheets meet, its doors with their handles, and rivets.
        float each2 = 0.675 - abs(frac(s / 1.35 + 0.2) - 0.5) * 1.35, seam = rule(each2, 0.005, px) * step(F[3].z * 1.9, s);
        if (!fairing && abs(p.z) > F[0].y * 0.3)
        {
            int n2 = (int)(F[3].w + 0.5), got = 0; float lowest = -fat * 0.70;
            [loop] for (int i = 0; i < n2 && got < 2; i++)
            {
                if (F[28 + i].x > 0.5) continue; got++;
                float4 a = F[16 + i * 2], c2 = F[17 + i * 2]; if (min(a.y, a.w) < -fat * 0.70 + 0.02 || a.w > fat * 0.25) lowest = -fat * 0.86;
                float d2 = quad(float2(s, p.y), float2(a.x - 0.075, lowest), float2(a.z + 0.075, lowest), c2.xy + float2(0.075, 0.075), c2.zw + float2(-0.075, 0.075));
                seam = max(seam * step(0, d2), rule(d2, 0.009, px) * 1.3); float2 g = float2(s - a.z + 0.10, p.y - a.w + 0.10); seam = max(seam, inside(box(g, float2(0.07, 0.016)), px) * 1.4);
            }
        }
        if (px < 0.008) seam = max(seam, inside(length(float2(abs(each2) - 0.03, frac(p.y / 0.05) * 0.05 - 0.025)) - 0.004, px) * 0.4 * step(F[3].z * 1.9, s));
        k.c = lerp(k.c, dot(k.c, 0.333) > 0.10 ? k.c * 0.40 : k.c * 2.0 + 0.03, saturate(seam) * 0.8);
    }
    if (small && !fairing && How.x > 0.5 && (copter || form == 2 || form == 13))
    {
        // Its registration, on the boom or behind the cabin.
        float2 g = float2((s - F[44].x) * (p.z < 0 ? 1 : -1) / (F[44].z * 4), -(p.y - F[44].y) / F[44].z) * 0.5 + 0.5;
        if (all(g > 0) && all(g < 1) && abs(p.z) > 0.04) { float n = Words.SampleBias(Clamp, float2(g.x * 0.5, 0.78 + g.y * 0.2), -0.5).x; k.c = lerp(k.c, dot(k.c, 0.333) > 0.2 ? float3(0.05, 0.055, 0.07) : 0.8, n); }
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
    // With an engine in the fin, what is painted there is above that engine.
    float over = F[29].y > 0 ? saturate((F[29].y + F[14].z * 0.5 - F[6].y) / F[6].z) : 0, rise = (v - over) / (1 - over);
    k.c = sign1(y, saturate(at1), max(rise, 0), px / max(F[6].z * (1 - over), 0.5));
    if (y.tail.w > 99)
    {
        // Drawn for a fin that leans back by 40 degrees, in parts of its height. The right side is seen in a mirror.
        // The stripes of American fill each fin from its front to its back, so theirs is as wide as each type's. It was drawn for an A320.
        float line2 = y.word.w == 2 && at1 > 0 ? at1 * lerp(0.878, 0.309, saturate(v)) : line1 / (F[6].z * (1 - over));
        float2 g = float2(line2 + 0.8391 * rise, max(rise, -0.05)), at2 = float2(clamp((g.x + 0.12) / 1.75, 0.004, 0.996) * 0.5 + (p.z > 0 ? 0.5 : 0), (1 - (g.y + 0.12) / 1.22) * 0.7929); at2.y = min(at2.y, 0.788);
        k.c = 0.88 * (How.w > 0.5 ? Art.SampleBias(Clamp, at2, -0.5).rgb : Tails.SampleBias(Clamp, float3(at2, y.tail.w - 100), -0.5).rgb);
    }
    if (form == 3 || (F[29].y > 0 && y.tip.w > 3.5)) k.c = y.tail.rgb;
    float lum = dot(k.c, 0.333), rud = small ? 0.62 : 0.70;
    ink = max(rule((at1 - rud) * wide, 0.012, px), rule((v - 0.52) * F[6].z, 0.010, px) * step(rud, at1) * (small ? 0 : 1)) * step(0.02, v); ink = max(ink, rule((v - 0.965) * F[6].z, 0.010, px) * 0.7);
    if (!small) { float edge = inside((at1 - 0.045) * wide, px) * step(max(0.10, F[44].w), v); k.c = lerp(k.c, 0.62, edge * 0.9); k.metal = edge * 0.8; }
    if (lum < 0.10) { k.c = lerp(k.c, k.c * 2 + 0.03, ink * 0.6); ink = 0; }
}
void stabpaint(inout Paint1 k, inout float ink, Bit b, Livery y, float px)
{
    int stuff = (int)(b.stuff + 0.5); float3 p = b.p; float u = abs(b.t.x), v = b.t.y, chord = max(b.t.z, 0.05); bool top = b.t.x >= 0;
    int form = (int)(F[5].w + 0.5); bool small = F[5].z > 0.5;
    k.c = small ? y.body.rgb : float3(0.58, 0.60, 0.62); if (form == 10 || form == 11) k.c = y.body.rgb; if (form == 3) k.c = y.tail.rgb; ink = max(rule((u - 0.70) * chord, 0.010, px), rule((v - 0.5) * F[7].w, 0.006, px) * 0.3);
    float edge = small ? 0 : inside((u - 0.055) * chord, px); k.c = lerp(k.c, 0.64, edge); k.metal = edge * 0.8;
    if (form == 2 || form == 13) k.c = lerp(k.c, y.tail.rgb, inside((0.82 - v) * F[7].w, px));
}
void enginepaint(inout Paint1 k, inout float ink, Bit b, Livery y, float px)
{
    int stuff = (int)(b.stuff + 0.5); float3 p = b.p; float u = abs(b.t.x), v = b.t.y, chord = max(b.t.z, 0.05); bool top = b.t.x >= 0;
    int form = (int)(F[5].w + 0.5); bool small = F[5].z > 0.5;
    // ---- An engine ----
    k.c = y.engine.rgb; k.rough = 0.20; float x = b.t.x, reach1 = F[14].w, a = b.t.y; bool props = F[15].z == 2;
    if (fmod(y.tip.w, 4) > 1.5) { float low1 = (abs(a - 0.5) - 0.20) * PI * F[14].z; k.c = lerp(lerp(k.c, y.tail2.rgb, inside(low1 - 0.09, px)), y.belly.rgb, inside(low1, px)); }
    if (form == 9 && F[2].z == 0 && F[2].w > 0 && How.x > 0.5)
    {
        // Business jets have their number here, on the side that faces out.
        float half1 = min(0.26 * reach1, F[14].z * 0.78); float2 g = float2((x - 0.52) * reach1 * (p.z < 0 ? 1 : -1) / half1, (a - (p.z < 0 ? 0.25 : 0.75)) * (p.z < 0 ? 1 : -1) * PI * F[14].z / (half1 * 0.25)) * 0.5 + 0.5;
        if (all(g > 0) && all(g < 1)) { float n = Words.SampleBias(Clamp, float2(g.x * 0.5, 0.78 + g.y * 0.2), -0.5).x; k.c = lerp(k.c, dot(k.c, 0.333) > 0.2 ? float3(0.05, 0.055, 0.07) : 0.8, n); }
    }
    if (F[29].y > 0 && y.tip.w > 3.5 && abs(p.z) < F[14].z * 0.7 && p.y > F[29].y - F[14].z)
    {
        // The engine in the fin has its colour behind the front edge of it, with the name in white.
        float s = F[0].x * 0.5 - p.x, part = 0.43, high = F[0].z * y.word.z * part, len = high * y.engine.w, from = F[6].x + 3.6, left1 = p.z < 0 ? 1 : 0;
        k.c = lerp(k.c, y.tail.rgb, inside(F[6].x + F[7].x * (p.y - F[6].y) - s, px));
        float2 g = float2(left1 > 0.5 ? (s - from) / len : (from + len - s) / len, 0.5 - (p.y - F[29].y - (y.word.y - 0.10) * F[0].z * part) / high);
        if (all(g > 0) && all(g < 1)) k.c = lerp(k.c, g.x < y.ink2.w ? 0.86 : y.ink2.rgb, saturate(Names.SampleLevel(Clamp, float2(g.x * y.engine.w * 48 / 1024, (y.ink.w + clamp(g.y, 0.02, 0.98)) / 192), max(0, log2(px / high * 48))) * 1.6 - 0.3));
    }
    if (props) { ink = max(rule((x - 0.34) * reach1, 0.008, px), rule((x - 0.62) * reach1, 0.008, px)); float soot = smoothstep(0.35, 0.9, x) * noise(float2(x * 3, a * 40)); k.c *= 1 - 0.45 * soot; }
    else
    {
        float lip = inside((x - 0.075) * reach1, px); k.c = lerp(k.c, 0.76, lip); k.metal = lip * 0.95; k.rough = lerp(k.rough, 0.16, lip); k.coat = 1 - lip;
        ink = max(rule((x - 0.075) * reach1, 0.008, px), max(rule((x - 0.30) * reach1, 0.012, px), rule((x - 0.62) * reach1, 0.012, px)));
        ink = max(ink, rule((abs(a - 0.5) - 0.02) * PI * F[14].z, 0.008, px) * step(0.30, x)); // It opens along its lowest line.
        float2 g = float2((x - 0.46) * reach1, (abs(a - 0.5) - 0.24) * PI * F[14].z); ink = max(ink, rule(box(g, float2(0.20, 0.13)), 0.007, px) * (form == 9 ? 0 : 1));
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
    float3 d = fromeye(e, b.p); float far = length(d); d /= far;
    float3 n1 = normalize(b.n), n = normalize(AX.xyz * n1.x + AY.xyz * n1.y + AZ.xyz * n1.z);
    float px = far * Size.w / e.k / At.w; // Metres.
    if (Seat.w > 0.5 && b.stuff < 1.5 && dot(n, d) > 0) discard; // From the inside it is the cockpit that one sees.
    float facing1 = dot(n, -d), wide = px / sqrt(max(facing1, 0.10));
    if (b.stuff > 16.5)
    {
        // A propeller.
        float r = b.t.x, many = abs(b.t.z), a = b.t.y * 2 * PI; bool rotor = F[15].z == 4 && b.t.z > 0;
        float blade = rotor ? 0.10 + 0.55 * pow(abs(cos((a * many - Time.x * 21) * 0.5)), 26) : 0.13 + 0.16 * pow(abs(cos((a * many - Time.x * 23) * 0.5)), 6);
        if (F[15].z == 4)
        {
            // Those of a helicopter are long, so one sees each of them, with a trace behind it.
            float turn1 = frac((a * many - Time.x * (rotor ? 9 : 26)) / (2 * PI)) * 2 * PI / many * r, deep = rotor ? 0.062 : 0.17, d1 = turn1 - deep; float soft1 = max(px / (rotor ? F[15].y * 0.5 : F[15].y * 0.09), 0.004);
            blade = saturate((min(turn1, deep - turn1) + soft1) / soft1) * 0.97 + (d1 > 0 ? 0 : 0) + 0.10; blade = max(blade, 0.42 * exp(-max(2 * PI / many * r - turn1, 0) / (rotor ? 0.10 : 0.30)));
        }
        blade *= smoothstep(1.0, 0.985, r) * (F[15].z == 4 ? smoothstep(0.02, 0.03, r) : smoothstep(0.05, 0.14, r)); float tip1 = smoothstep(0.91, 0.925, r) * smoothstep(0.985, 0.97, r);
        Lamp l1 = lamp(); float3 lit1 = studio ? 0.5 : l1.light * 0.05 + air(float3(0, 1, 0)) * 0.4;
        float3 c1 = lerp(0.09, float3(0.62, 0.58, 0.50), tip1 * (rotor ? 0 : 1)) * lit1; if (F[15].z != 4) blade = saturate(blade * (0.5 + tip1 * 0.6 + 0.5 * (1 - r))); else { c1 = lerp(float3(0.10, 0.105, 0.115), float3(0.62, 0.55, 0.30), tip1) * lit1; blade = saturate(blade); }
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
    if (Glassy > 0 && F[5].z > 0.5 && b.stuff < 0.5)
    {
        // One looks into a small cabin: past the seats, and out through the windows on the other side.
        float3 q = float3(dot(d, AX.xyz), dot(d, AY.xyz), dot(d, AZ.xyz)); float half1 = F[0].y * 0.46, M = F[0].x * 0.5, eye = F[3].x, fat = F[0].z;
        float t1 = min((q.z * b.p.z < 0 ? half1 + abs(b.p.z) : 0.6) / max(abs(q.z), 0.02), 5); t1 = min(t1, (q.y < 0 ? -fat * 0.75 - b.p.y : fat * 0.85 - b.p.y) / (abs(q.y) < 0.001 ? 0.001 : q.y)); t1 = max(t1, 0.05);
        float3 o = b.p + q * t1; float2 through = lookout(o, M - o.x, px); float3 cabin = lerp(float3(0.030, 0.030, 0.032), float3(0.10, 0.10, 0.105), saturate(0.5 + o.y / fat)) * (sun * 0.35 + above * 0.30);
        float3 beyond = studio ? lerp(float3(0.050, 0.060, 0.072), float3(0.13, 0.155, 0.18), saturate(0.5 + o.y / fat)) : around(d, 0.02, below * 1.6, false); cabin = lerp(cabin, beyond * float3(0.50, 0.56, 0.55), through.x);
        [unroll] for (int i = 0; i < 4; i++)
        {
            // Two rows of seats, with rests for the head.
            float side1 = i < 2 ? 1 : -1, z1 = side1 * sign(q.z) * -half1 * 0.48, t2 = (z1 - b.p.z) / (abs(q.z) < 0.001 ? 0.001 : q.z); if (t2 < 0 || t2 > t1) continue;
            float3 at2 = b.p + q * t2; float s2 = M - at2.x - eye - (i % 2) * 1.0 - 0.10, h2 = at2.y - fat * 0.05; float lean = s2 - (h2 + 0.3) * 0.18;
            float seat = min(box(float2(lean, h2 + 0.22), float2(0.055, 0.36)) - 0.04, min(box(float2(lean - 0.01, h2 - 0.30), float2(0.035, 0.07)) - 0.03, box(float2(s2 + 0.22, h2 + 0.52), float2(0.24, 0.05)) - 0.03));
            // Who flies it sits in front on the right, with a headset or a helmet, and a hand at the stick. The panel is ahead of both.
            if (i == 0 || i == 2)
            {
                float2 dash = float2(M - at2.x - eye + 0.55, h2 + 0.44); cabin = lerp(cabin, float3(0.020, 0.021, 0.023) * (1 + above), inside(box(dash, float2(0.08, 0.16)) - 0.03, px * 1.5));
                if (z1 > 0)
                {
                    float2 g = float2(M - at2.x - eye, h2); float round1 = saturate(0.55 + (g.y - 0.20) * 2.2 - g.x * 1.2);
                    float body = min(box(g - float2(0.03 + g.y * -0.12, -0.18), float2(0.055, 0.20)) - 0.07, min(box(g - float2(-0.20, -0.46), float2(0.20, 0.03)) - 0.06, box(float2(g.x + 0.17, g.y + 0.14 - g.x * 0.5), float2(0.15, 0.005)) - 0.035));
                    cabin = lerp(cabin, float3(0.040, 0.050, 0.066) * (0.5 + saturate(0.6 + g.y)) * (sun * 0.35 + above * 0.5), inside(body, px * 1.5));
                    float2 e1 = (g - float2(-0.015, 0.19)) * float2(1, 0.84); float head = length(e1) - 0.098; float3 lit1 = (0.35 + 0.65 * round1) * (sun * 0.35 + above * 0.5);
                    bool helmet = F[15].w > 1.5; // Those with two engines work for hospitals, the police and the forces.
                    cabin = lerp(cabin, (helmet ? float3(0.30, 0.31, 0.32) : float3(0.34, 0.20, 0.14)) * lit1, inside(head, px * 1.5));
                    if (helmet) cabin = lerp(cabin, float3(0.010, 0.012, 0.015), inside(max(head + 0.004, max(g.x + 0.055, abs(g.y - 0.19) - 0.040)), px * 1.5));
                    else
                    {
                        cabin = lerp(cabin, float3(0.030, 0.022, 0.016) * lit1 * 2, inside(max(head - 0.004, min(0.045 - (g.y - 0.19) - g.x * 0.4, 0.02 - g.x)), px * 1.5));
                        cabin = lerp(cabin, 0.03 * (0.5 + round1), inside(min(length((g - float2(-0.005, 0.175)) * float2(1, 0.8)) - 0.034, max(abs(head - 0.008) - 0.007, 0.19 - g.y + abs(g.x) * 1.5)), px * 1.5));
                    }
                }
            }
            float in1 = inside(seat, px * 1.5); cabin = lerp(cabin, (i % 2 ? float3(0.11, 0.095, 0.08) : float3(0.055, 0.057, 0.062)) * (sun * 0.35 + above * 0.45), in1);
        }
        c = lerp(c, cabin + around(m, 0.02, below * 1.6, studio) * f * 0.85, Glassy);
    }
    // Close by one looks right through the windows of the cockpit, and only what they mirror stays. Behind it there is no room to look into.
    float clear1 = 0;
    if (Seat.w > 0.5 && b.stuff < 1.5) { clear1 = Glassy * Dials1.w * smoothstep(0, -0.15, F[0].x * 0.5 - b.p.x - F[3].z - (F[5].z > 0.5 ? min(1.3, F[0].x * 0.23) : 1.4)); c = lerp(c, around(m, 0.02, below * 1.6, studio) * f * 0.8, clear1); }
    // The sun itself in it.
    float3 hv = normalize(key - d); float nh = saturate(dot(n, hv)), a2 = max(rough * rough, 0.0035); a2 *= a2; float den = nh * nh * (a2 - 1) + 1;
    c += sun * bright * min(a2 / (PI * den * den), 40) * (f0 + (1 - f0) * pow(1 - saturate(dot(key, hv)), 5)) * tint * 0.9;
    if (!studio)
    {
        c += float3(1.0, 0.74, 0.40) * k.lit * (0.55 * l.night + 0.20 * smoothstep(8, -2, Sun.w)) * (1 - clear1 * 0.985);
        // At night the lamps on the tailplane shine on the sign of the airline, and the camera has a soft light of its own for one close by.
        // It is not much more than what the hull gets, reaches down onto the end of it, and small ones have none.
        bool fin1 = abs(b.stuff - 3) < 0.5;
        if (fin1 || b.stuff < 0.5)
        {
            float back = F[0].x * 0.5 - b.p.x, root = F[6].w; float3 off = float3(max(max(F[6].x - back, back - F[6].x - root), 0), b.p.y - F[6].y, b.p.z);
            float sign2 = exp(-dot(off.xz, off.xz) / (root * root * 0.12)) * (fin1 ? lerp(1, 0.6, saturate(b.t.y)) : exp(-off.y * off.y / (root * root * 0.12)) * saturate(0.6 + n.y));
            c += k.c * (0.018 + float3(1, 0.95, 0.85) * 0.026 * sign2 * step(F[5].z, 0.5)) * l.night;
        }
        c += k.c * (0.25 + 0.75 * facing1) * 0.026 * l.night * saturate(How.x + How.y);
        c = lerp(c, level, fading(far * 0.9) * 0.9);
    }
    else c = c / (1 + c * 0.18);
    c *= 1 - clear1 * 0.25;
    float shown1 = AX.w;
    if (!studio)
    {
        float2 page = b.at.xy * Size.zw; float k0 = CloudAt.SampleLevel(Clamp, page, 0).a, kf = CloudFar.SampleLevel(Clamp, page, 0);
        shown1 *= 1 - (1 - k0) * smoothstep(kf - 0.6, kf + 0.6, far) * 0.92;
    }
    return float4(min(max(c, 0), 9) * shown1, shown1 * (1 - clear1 * 0.96));
}

// ---- Its lamps: green at the right, red at the left, white to the back, and white and red ones that flash ----
// Say() in PlaneMesh.cs has where they are on each type.

struct Beam { float4 at : SV_Position; float2 uv : TEXCOORD0; nointerpolation float3 ink : TEXCOORD1; nointerpolation float2 how : TEXCOORD2; };
Beam Lamps(uint i : SV_VertexID, uint n : SV_InstanceID)
{
    View e = camera(); Lamp l = lamp(); Beam b;
    float2 corners[6] = { float2(-1, -1), float2(1, -1), float2(-1, 1), float2(-1, 1), float2(1, -1), float2(1, 1) };
    float3 p; float3 inks[9] = { float3(0.05, 1.0, 0.30), float3(1.0, 0.06, 0.04), float3(1, 1, 1), float3(1.0, 0.08, 0.05), float3(1.0, 0.08, 0.05), float3(1, 1, 1), float3(1, 1, 1), float3(1, 1, 1), float3(1, 1, 1) };
    if (n < 2) p = F[10 + n].xyz; else if (n == 2) p = F[12].xyz; else if (n == 3) p = float3(F[13].z, F[13].y, 0); else if (n == 4) p = float3(F[13].z, F[13].w, 0); else if (n < 7) p = F[5 + n].xyz - float3(0.15, 0, 0); else if (n == 7) p = F[12].xyz * float3(1, 1, -1); else p = float3(F[13].x, F[12].w, 0);
    // The one that flashes twice is quicker than the red one.
    float beat = frac(Time.x / 1.25 + AZ.w), twice = beat < 0.05 || (beat > 0.12 && beat < 0.17) ? 1 : 0, slow = frac(Time.x / 1.1 + AZ.w * 3.1), red = exp(-pow((slow - 0.5) * 16, 2));
    float on = n < 2 ? 1.0 : n == 2 || n == 7 ? 0.50 : n < 5 ? red * 5 : twice * (n == 8 ? 5 : 9);
    // The second one to the back is only there when they are at the ends of the wings.
    if (F[5].z > 0.5 && n == 4 || n == 7 && F[12].z < 0.01 || n == 8 && F[13].x > -0.01) on = 0;
    float3 w = fromeye(e, p); float z = max(dot(w, e.f), 1e-4);
    // The coloured ones shine ahead and to their own side, and the white ones to the back, so that others see which way it flies.
    float3 to = -normalize(w); float ahead = dot(to, AX.xyz), side = dot(to, AZ.xyz) * (n == 0 ? 1 : -1);
    if (n < 2) on *= smoothstep(-0.45, -0.25, ahead) * smoothstep(-0.12, 0.02, side);
    else if (n == 2 || n >= 7) on *= smoothstep(-0.20, 0.45, -ahead);
    float px = z * Size.w / e.k, r = max((n == 2 || n == 7 ? 0.17 : 0.26) * clamp(F[0].x / 32, 0.4, 1) * At.w * (on > 3 ? 1.7 : 1), px * (on > 3 ? 4.5 : 2.6));
    w += (e.r * corners[i].x + e.u * corners[i].y) * r - normalize(w) * 0.30 * At.w;
    float dark2 = 0.14 + 0.86 * saturate(l.night + smoothstep(8, -4, Sun.w) * 0.6);
    b.at = seenat(e, w, 0); if (on < 0.01 || AX.w < 0.01) b.at = float4(-9, -9, 0, 1); b.uv = corners[i]; b.ink = inks[n] * on * dark2 * AX.w * 2.0; b.how = float2(length(w), 0);
    return b;
}
float4 Beams(Beam b) : SV_Target
{
    float r = dot(b.uv, b.uv), a = exp(-r * 9) * 1.0 + exp(-r * 60) * 2; a *= saturate(1 - r);
    float2 page = b.at.xy * Size.zw; float k0 = CloudAt.SampleLevel(Clamp, page, 0).a, kf = CloudFar.SampleLevel(Clamp, page, 0);
    return float4(b.ink * a * (1 - (1 - k0) * smoothstep(kf - 0.6, kf + 0.6, b.how.x)), 0);
}

// ---- In a cockpit ----
// CabinMesh.cs makes its shape. What lies on it is drawn here: linings, switches, gauges and what the screens show, which is what the aircraft really does.

Texture2D<float> Glyphs : register(t17); // Letters and digits from the space on, sixteen in a row.

float glyph(uint code, float2 q, float lod)
{
    if (any(q <= 0) || any(q >= 1)) return 0;
    return saturate((Glyphs.SampleLevel(Clamp, (float2(code % 16, code / 16) + clamp(q, 0.04, 0.96)) / float2(16, 4), lod) - 0.5) * lerp(1.6, 1, saturate(lod)) + 0.5);
}
/// Up to ten letters, six bits each, from their left middle.
float word(float2 p, float2 at, float h, uint2 letters, float e)
{
    float2 q = float2((p.x - at.x) / (h * 0.60), (p.y - at.y) / h + 0.5); int i = (int)floor(q.x);
    if (i < 0 || i > 9 || q.y < 0 || q.y > 1) return 0;
    uint code = ((i < 5 ? letters.x : letters.y) >> (6 * (uint)(i % 5))) & 63; if (code == 0) return 0;
    return glyph(code, float2(lerp(0.10, 0.90, frac(q.x)), q.y), max(0, log2(e / h * 48)));
}
/// A number of so many digits. Without zeros before it, unless full is 1.
float number(float2 p, float2 at, float h, float value, int many, float full, float e)
{
    float2 q = float2((p.x - at.x) / (h * 0.60), (p.y - at.y) / h + 0.5); int i = (int)floor(q.x);
    if (i < 0 || i >= many || q.y < 0 || q.y > 1) return 0;
    uint v = (uint)max(value + 0.5, 0), t = 1; [loop] for (int j = 0; j < many - 1 - i; j++) t *= 10;
    if (full < 0.5 && v < t && t > 1) return 0;
    return glyph(16 + v / t % 10, float2(lerp(0.10, 0.90, frac(q.x)), q.y), max(0, log2(e / h * 48)));
}
float box(float2 p, float2 at, float2 h) { float2 q = abs(p - at) - h; return max(q.x, q.y); }
float round2(float2 p, float2 at, float2 h, float r) { float2 q = abs(p - at) - h + r; return length(max(q, 0)) + min(max(q.x, q.y), 0) - r; }
float stroke(float2 p, float2 a, float2 b) { float2 v = b - a, w = p - a; return length(w - v * saturate(dot(w, v) / max(dot(v, v), 1e-6))); }
float seed2(float2 c) { return frac(sin(dot(c, float2(12.9898, 78.233))) * 43758.5453); }

static const float3 White = float3(0.86, 0.90, 0.92), Green = float3(0.10, 0.95, 0.30), Cyan = float3(0.15, 0.80, 0.95), Pink = float3(0.95, 0.20, 0.85), Amber = float3(1.0, 0.55, 0.08);

/// Attitude, speed, height, climb and heading. The place goes from -0.5 to 0.5.
float3 flying(float2 p, float e, bool full)
{
    float3 c = float3(0.006, 0.007, 0.009); float up = Dials.x, bank = Dials.y, knots = Dials.w, feet = Dials1.x, climb = Dials1.y, head = frac(Dials.z / (2 * PI)) * 360;
    float2 m = float2(-0.03, -0.035), q = p - m; float ball = full ? -1 : round2(p, m, float2(0.235, 0.27), 0.05);
    float2 r = mul(turn(bank), q); float deg = 0.0125, y = r.y + up * 57.3 * deg;
    float3 sky = lerp(float3(0.02, 0.22, 0.62), float3(0.05, 0.38, 0.82), saturate(1 + y * 2)), land = float3(0.30, 0.155, 0.045) * (1 - 0.3 * saturate(y * 2));
    float3 a = lerp(land, sky, inside(y, e)); a = lerp(a, White, rule(y, 0.0025, e));
    // Lines every two and a half degrees.
    float g = y / deg / 2.5, n = round(g); if (abs(n) > 0.5 && abs(n) < 9 && abs(r.x) < 0.14)
    {
        float wide = fmod(abs(n), 4) < 0.5 ? 0.075 : fmod(abs(n), 2) < 0.5 ? 0.042 : 0.018; a = lerp(a, White, rule((g - n) * 2.5 * deg, 0.0016, e) * inside(abs(r.x) - wide, e));
        if (fmod(abs(n), 4) < 0.5) a = lerp(a, White, number(float2(r.x, (g - n) * 2.5 * deg), float2(0.084, 0), 0.028, abs(n) * 2.5, 2, 0, e));
    }
    // How far it leans.
    float2 s = q; float t = atan2(s.x, -s.y) * 57.3, l = length(s); float marks = min(min(abs(abs(t) - 10), abs(abs(t) - 20)), min(min(abs(abs(t) - 30), abs(abs(t) - 45)), abs(t)));
    a = lerp(a, White, inside(marks / 57.3 * l - 0.0018, e) * inside(abs(l - 0.232) - (abs(abs(t) - 30) < 2 ? 0.016 : 0.009), e));
    float2 v = r; a = lerp(a, White, inside(max(abs(v.x) - (v.y + 0.222) * 0.7, v.y + 0.200), e) * step(-0.222, v.y));
    // The aircraft itself, which stays where it is.
    float wing = min(box(q, float2(-0.115, 0), float2(0.045, 0.0055)), min(box(q, float2(0.115, 0), float2(0.045, 0.0055)), min(box(q, float2(-0.075, 0.012), float2(0.0055, 0.016)), min(box(q, float2(0.075, 0.012), float2(0.0055, 0.016)), box(q, 0, 0.007)))));
    a = lerp(a, 0.0, inside(wing - 0.004, e)); a = lerp(a, float3(1, 0.85, 0.1), inside(wing, e));
    // It holds its way: the two pink lines.
    a = lerp(a, Pink, max(rule(q.y - 0.012 * sin(Dials1.z * 0.31), 0.0025, e) * inside(abs(q.x) - 0.08, e), rule(q.x - 0.010 * sin(Dials1.z * 0.23), 0.0025, e) * inside(abs(q.y) - 0.08, e)));
    c = lerp(c, a, inside(ball, e));
    // Tapes of speed and height.
    float3 tape = float3(0.055, 0.060, 0.068);
    if (abs(p.x + 0.395) < 0.085 && abs(p.y - m.y) < 0.30)
    {
        c = lerp(c, full ? c * 0.45 : tape, 1); float o = (m.y - p.y) / 0.0050 + knots, i = round(o / 10);
        if (i >= 0) { c = lerp(c, White, rule((o - i * 10) * 0.0050, 0.0016, e) * inside(abs(p.x + 0.325) - 0.012, e)); if (fmod(i, 2) < 0.5) c = lerp(c, White, number(float2(p.x, (i * 10 - o) * 0.0050 * -1), float2(-0.445, 0), 0.036, i * 10, 3, 0, e)); }
        c = lerp(c, Pink, inside(box(p, float2(-0.313, m.y), float2(0.007, 0.016)), e));
        float w = box(p, float2(-0.405, m.y), float2(0.066, 0.034)); c = lerp(c, White, inside(w, e)); c = lerp(c, 0.004, inside(w + 0.004, e)); c = lerp(c, White, number(p, float2(-0.455, m.y), 0.052, knots, 3, 0, e));
    }
    if (abs(p.x - 0.315) < 0.090 && abs(p.y - m.y) < 0.30)
    {
        c = lerp(c, full ? c * 0.45 : tape, 1); float o = (m.y - p.y) / 0.00055 + feet, i = round(o / 100);
        c = lerp(c, White, rule((o - i * 100) * 0.00055, 0.0016, e) * inside(abs(p.x - 0.236) - 0.010, e)); if (fmod(abs(i), 2) < 0.5 && i >= 0) c = lerp(c, White, number(float2(p.x, (o - i * 100) * 0.00055), float2(0.262, 0), 0.032, i * 100, 5, 0, e));
        float w = box(p, float2(0.330, m.y), float2(0.082, 0.034)); c = lerp(c, White, inside(w, e)); c = lerp(c, 0.004, inside(w + 0.004, e)); c = lerp(c, White, number(p, float2(0.256, m.y), 0.046, round(feet / 10) * 10, 5, 0, e));
    }
    // How fast it climbs.
    if (p.x > 0.415 && abs(p.y - m.y) < 0.24)
    {
        c = lerp(c, tape, 1); float z = clamp(climb / 1000, -6, 6), at2 = m.y - sign(z) * (abs(z) < 1 ? abs(z) * 0.09 : abs(z) < 2 ? 0.09 + (abs(z) - 1) * 0.06 : 0.15 + (abs(z) - 2) * 0.016);
        float k = min(min(abs(abs(p.y - m.y) - 0.09), abs(abs(p.y - m.y) - 0.15)), min(abs(abs(p.y - m.y) - 0.214), abs(p.y - m.y))); c = lerp(c, White, inside(k - 0.0015, e) * inside(abs(p.x - 0.428) - 0.008, e));
        c = lerp(c, White, inside(stroke(p, float2(0.436, at2), float2(0.53, m.y + (at2 - m.y) * 0.3)) - 0.003, e));
    }
    // The compass below.
    float2 h = p - float2(-0.03, 0.62); float hl = length(h);
    if (hl < 0.27 && p.y > 0.28)
    {
        c = lerp(c, tape, inside(hl - 0.262, e)); float ha = atan2(h.x, -h.y) * 57.3 + head, i = round(ha / 5); c = lerp(c, White, inside(abs(ha - i * 5) / 57.3 * hl - 0.0016, e) * inside(0.262 - hl - (fmod(abs(i), 2) < 0.5 ? 0.020 : 0.011), e) * inside(hl - 0.262, e));
        c = lerp(c, White, inside(max(abs(h.x) - (-h.y - 0.262) * 0.6, -h.y - 0.285), e) * step(0.262, -h.y));
        float i3 = round(ha / 30), d3 = (ha - i3 * 30) / 57.3 * hl; c = lerp(c, White, number(float2(d3, -hl), float2(-0.018, -0.222), 0.030, fmod(i3 * 3 + 72, 36), 2, 0, e));
    }
    c = lerp(c, Green, max(word(p, float2(-0.25, -0.44), 0.040, uint2(0x24c33, 0x0) /* SPD */, e), max(word(p, float2(-0.09, -0.44), 0.040, uint2(0xda1bac, 0x0) /* LNAV */, e), word(p, float2(0.09, -0.44), 0.040, uint2(0xda1bb6, 0x0) /* VNAV */, e))));
    c = lerp(c, Green, word(p, float2(-0.085, -0.375), 0.040, uint2(0x24b63, 0x0) /* CMD */, e) * (full ? 0 : 1)); c = lerp(c, Green, word(p, float2(0.25, 0.32), 0.036, uint2(0x1264e652, 0x2ea40) /* 29.92 IN */, e)); c = lerp(c, Pink, number(p, float2(-0.455, -0.39), 0.040, round(knots), 3, 0, e)); c = lerp(c, Pink, number(p, float2(0.256, -0.39), 0.040, round(feet / 1000) * 1000, 5, 0, e));
    return c;
}
/// The way ahead from above.
float3 mapped(float2 p, float e)
{
    float3 c = float3(0.004, 0.005, 0.007); float head = frac(Dials.z / (2 * PI)) * 360; float2 q = p - float2(0, 0.34); float l = length(q), a = atan2(q.x, -q.y) * 57.3;
    // Rain ahead, as the radar shows it.
    float2 land = q + float2(0, Dials1.z * -0.0006); float w = noise(land * 7 + 3) * 0.6 + noise(land * 19 + 7) * 0.4; float fan = step(abs(a), 78) * step(l, 0.66);
    c = lerp(c, float3(0.02, 0.35, 0.06), smoothstep(0.62, 0.64, w) * fan); c = lerp(c, float3(0.55, 0.45, 0.04), smoothstep(0.71, 0.73, w) * fan);
    float arc = abs(a) < 62 ? 1 : 0; c = lerp(c, White, rule(l - 0.66, 0.0018, e) * arc); c = lerp(c, White * 0.6, max(rule(l - 0.44, 0.0012, e), rule(l - 0.22, 0.0012, e)) * arc * step(0.5, frac(a / 4)));
    float ha = a + head, i = round(ha / 5); c = lerp(c, White, inside(abs(ha - i * 5) / 57.3 * l - 0.0016, e) * inside(abs(l - 0.645) - (fmod(abs(i), 2) < 0.5 ? 0.016 : 0.009), e) * arc);
    float i3 = round(ha / 30), d3 = (ha - i3 * 30) / 57.3 * l; c = lerp(c, White, number(float2(d3, 0.66 - l), float2(-0.018, 0.05), 0.034, fmod(i3 * 3 + 72, 36), 2, 0, e) * arc);
    // Where it goes, and points on the way.
    float2 way[4] = { float2(0, 0), float2(0.005, -0.27), float2(0.075, -0.50), float2(0.06, -0.80) }; float d = 9; [unroll] for (int j = 0; j < 3; j++) d = min(d, stroke(q, way[j], way[j + 1]));
    c = lerp(c, Pink, inside(d - 0.0028, e)); [unroll] for (int k = 1; k < 3; k++) { float2 s = abs(q - way[k]); c = lerp(c, White, inside(abs(s.x + s.y - 0.018) - 0.003, e)); }
    c = lerp(c, White, max(word(p, float2(0.03, 0.065), 0.030, uint2(0x3aaf7868, 0x0) /* HAWKZ */, e), word(p, float2(0.10, -0.165), 0.030, uint2(0x32d21cab, 0x0) /* KRATR */, e)));
    // Other aircraft.
    float2 o = abs(q - float2(-0.19, -0.33)); c = lerp(c, Cyan, inside(abs(o.x + o.y - 0.015) - 0.0025, e)); c = lerp(c, Cyan, word(p, float2(-0.225, -0.025), 0.028, uint2(0x1244b, 0x0) /* +12 */, e));
    float2 u = q; float tri = max(abs(u.x) * 0.92 - (u.y + 0.02) * 0.36, u.y - 0.035); c = lerp(c, White, inside(abs(tri) - 0.0025, e));
    float w1 = box(p, float2(0, -0.440), float2(0.055, 0.030)); c = lerp(c, 0.003, inside(w1, e)); c = lerp(c, White, max(inside(abs(w1) - 0.0018, e), number(p, float2(-0.040, -0.440), 0.044, head, 3, 1, e)));
    c = lerp(c, White, max(max(word(p, float2(-0.47, -0.445), 0.034, uint2(0xce7, 0x0) /* GS */, e), number(p, float2(-0.42, -0.445), 0.038, Dials.w, 3, 0, e)), word(p, float2(0.30, -0.395), 0.030, uint2(0x32d21cab, 0x0) /* KRATR */, e))); c = lerp(c, Green, word(p, float2(-0.47, -0.395), 0.030, uint2(0x14033874, 0x456) /* TAS 461 */, e)); c = lerp(c, Pink, word(p, float2(0.30, -0.445), 0.034, uint2(0x3aaf7868, 0x0) /* HAWKZ */, e));
    float t = Dials1.z; float2 at = float2(0.30, 0.45); c = lerp(c, Cyan, max(max(number(p, at, 0.034, floor(t / 3600), 2, 1, e), number(p, at + float2(0.055, 0), 0.034, floor(fmod(t / 60, 60)), 2, 1, e)), word(p, at + float2(0.110, 0), 0.034, uint2(0x3a, 0x0) /* Z */, e)));
    c = lerp(c, Cyan, word(p, float2(-0.47, 0.45), 0.030, uint2(0x18027bb2, 0x10) /* RNG 80 */, e)); return c;
}
/// One round scale with a needle of light, and its number.
void scale1(inout float3 c, float2 p, float2 at, float r, float much, float value, float e)
{
    float2 q = p - at; float l = length(q), a = atan2(q.x, -q.y) * 57.3; a = a < -150 ? a + 360 : a; float t = (a - 90 + 210 + 360) % 360 / 210; // From the right over the lower side to the top.
    float in1 = step(t, 1); c = lerp(c, float3(0.10, 0.11, 0.12), inside(l - r, e) * step(t, much) * in1); c = lerp(c, White, rule(l - r, 0.0022, e) * in1);
    c = lerp(c, float3(0.9, 0.08, 0.05), inside(abs(t - 0.93) * 210 / 57.3 * l - 0.003, e) * inside(abs(l - r) - 0.012, e));
    float g = (much * 210 + 90 - 210) / 57.3; float2 d = float2(sin(g), -cos(g)); c = lerp(c, White, inside(stroke(q, 0, d * r) - 0.0028, e));
    float2 b = at + float2(r * 0.52, -r * 0.62); float w = box(p, b, float2(0.052, 0.024)); c = lerp(c, 0.003, inside(w, e)); c = lerp(c, White, inside(abs(w) - 0.0014, e)); c = lerp(c, Green, number(p, b - float2(0.040, 0), 0.036, value, 3, 0, e));
}
float3 engines(float2 p, float e)
{
    float3 c = float3(0.004, 0.005, 0.007); float s = Dials1.z;
    [loop] for (int i = 0; i < 2; i++)
    {
        float x = (i - 0.5) * 0.44, shake = 0.4 * sin(s * 1.7 + i * 2.1), much = 0.66 + 0.12 * saturate(Dials1.y / 2000) - 0.30 * saturate(-Dials1.y / 2500) + shake * 0.002;
        scale1(c, p, float2(x, -0.27), 0.125, much, much * 112, e); scale1(c, p, float2(x, 0.02), 0.105, much * 0.86, much * 780, e);
        c = lerp(c, White, number(p, float2(x - 0.05, 0.215), 0.040, much * 125, 3, 0, e)); c = lerp(c, White, number(p, float2(x - 0.05, 0.285), 0.040, 11 + much * 22, 3, 0, e)); c = lerp(c, White, number(p, float2(x - 0.05, 0.355), 0.040, 74 + i, 3, 0, e)); c = lerp(c, White, number(p, float2(x - 0.05, 0.425), 0.040, 61 + i, 3, 0, e));
    }
    c = lerp(c, Cyan, max(max(word(p, float2(-0.028, -0.40), 0.032, uint2(0x46e, 0x0) /* N1 */, e), word(p, float2(-0.036, -0.11), 0.032, uint2(0x349e5, 0x0) /* EGT */, e)), max(max(word(p, float2(-0.028, 0.215), 0.032, uint2(0x4ae, 0x0) /* N2 */, e), word(p, float2(-0.028, 0.285), 0.032, uint2(0x9a6, 0x0) /* FF */, e)), max(word(p, float2(-0.055, 0.355), 0.030, uint2(0x3002ca6f, 0x0) /* OIL P */, e), word(p, float2(-0.055, 0.425), 0.030, uint2(0x3402ca6f, 0x0) /* OIL T */, e)))));
    c = lerp(c, Green, word(p, float2(-0.47, -0.455), 0.036, uint2(0x3aca3, 0x0) /* CRZ */, e)); c = lerp(c, Green, word(p, float2(0.30, -0.455), 0.036, uint2(0xd034874, 0x452) /* TAT -21 */, e)); return c;
}
float3 systems(float2 p, float e)
{
    float3 c = float3(0.004, 0.005, 0.007); float d = 9; float2 a = float2(abs(p.x), p.y);
    d = min(d, min(stroke(a, float2(0.26, 0.26), float2(0.26, 0.02)), min(stroke(a, float2(0.26, 0.02), float2(0.0, 0.02)), min(stroke(a, float2(0.10, 0.02), float2(0.10, -0.24)), stroke(a, float2(0.10, -0.24), float2(0.33, -0.24))))));
    c = lerp(c, Green, inside(d - 0.003, e)); c = lerp(c, White, inside(abs(round2(a, float2(0.26, 0.31), float2(0.09, 0.055), 0.02)) - 0.0022, e)); float ring = length(a - float2(0.26, 0.13)); c = lerp(c, 0.004, inside(ring - 0.030, e)); c = lerp(c, Green, max(inside(abs(ring - 0.030) - 0.003, e), inside(abs(a.x - 0.26) - 0.003, e) * inside(ring - 0.030, e)));
    ring = length(a - float2(0.10, -0.12)); c = lerp(c, 0.004, inside(ring - 0.030, e)); c = lerp(c, Green, max(inside(abs(ring - 0.030) - 0.003, e), inside(abs(a.x - 0.10) - 0.003, e) * inside(ring - 0.030, e)));
    c = lerp(c, White, word(p, float2(-0.47, -0.445), 0.042, uint2(0x24965b22, 0x0) /* BLEED */, e)); c = lerp(c, Green, max(max(number(p, float2(-0.30, 0.31), 0.044, 42, 2, 0, e), number(p, float2(0.22, 0.31), 0.044, 43, 2, 0, e)), max(number(p, float2(-0.40, -0.19), 0.040, 188, 3, 0, e), number(p, float2(0.30, -0.19), 0.040, 190, 3, 0, e))));
    c = lerp(c, Cyan, max(max(word(p, float2(-0.21, 0.31), 0.036, uint2(0x29cf0, 0x0) /* PSI */, e), word(p, float2(0.29, 0.31), 0.036, uint2(0x29cf0, 0x0) /* PSI */, e)), word(p, float2(-0.05, -0.30), 0.036, uint2(0x2d872, 0x0) /* RAM */, e)));
    c = lerp(c, White, max(rule(p.y - 0.40, 0.0016, e), word(p, float2(-0.47, 0.45), 0.034, uint2(0xd034874, 0x8c0452) /* TAT -21 C */, e))); c = lerp(c, Green, word(p, float2(0.12, 0.45), 0.034, uint2(0x11580de7, 0x10414) /* GW 61400 */, e)); return c;
}
/// A few lines of green and white, as computers have them.
float3 computer(float2 p, float e, float wide)
{
    float3 c = float3(0.004, 0.006, 0.006); float x0 = -wide / 2 + 0.05, x1 = wide / 2 - 0.42;
    c = lerp(c, White, word(p, float2(-0.20, -0.42), 0.085, uint2(0x320348e1, 0x974) /* ACT RTE */, e));
    c = lerp(c, Green, max(max(word(p, float2(x0, -0.24), 0.080, uint2(0x3aaf7868, 0x0) /* HAWKZ */, e), word(p, float2(x0, -0.06), 0.080, uint2(0x32d21cab, 0x0) /* KRATR */, e)), max(word(p, float2(x0, 0.12), 0.080, uint2(0x32ce1b27, 0x0) /* GLASR */, e), word(p, float2(x0, 0.30), 0.080, uint2(0x2baf5ca2, 0x0) /* BRUKK */, e))));
    c = lerp(c, Pink, word(p, float2(x0, -0.24), 0.080, uint2(0x3aaf7868, 0x0) /* HAWKZ */, e)); c = lerp(c, White, max(max(word(p, float2(x1, -0.24), 0.070, uint2(0x263d85ce, 0x2c) /* .78/FL */, e), word(p, float2(x1, -0.06), 0.070, uint2(0x263d85ce, 0x2c) /* .78/FL */, e)), max(word(p, float2(x1, 0.12), 0.070, uint2(0x113d0612, 0x11) /* 280/11 */, e), word(p, float2(x1, 0.30), 0.070, uint2(0x183d0552, 0x0) /* 250/8 */, e))));
    c = lerp(c, Cyan, max(rule(p.y - 0.385, 0.004, e), word(p, float2(x0, 0.445), 0.065, uint2(0x2592ea5c, 0x38) /* <INDEX */, e))); return c;
}

/// A round gauge with a needle, from -1 to 1. y goes up.
float3 gauge(float2 q, int what, float chance, float e, inout float lit)
{
    float l = length(q), a = atan2(q.x, q.y) * 57.3; float3 c = 0.008; float white = 0; a = a < 0 ? a + 360 : a;
    float up = Dials.x, bank = Dials.y, head = frac(Dials.z / (2 * PI)) * 360;
    if (what == 11)
    {
        float2 r = mul(turn(-bank), q); float y = r.y - up * 57.3 * 0.022; c = lerp(float3(0.16, 0.075, 0.03), float3(0.03, 0.17, 0.36), inside(-y, e)); white = max(rule(y, 0.012, e), 0);
        float g = y / 0.022 / 5, n = round(g); white = max(white, rule((g - n) * 0.11, 0.007, e) * inside(abs(r.x) - (fmod(abs(n), 2) < 0.5 ? 0.24 : 0.12), e) * step(abs(n), 4)); c = lerp(c, 0.012, inside(0.80 - l, e));
        float m = abs(abs(a - 180) - 180); white = max(white, inside(min(min(abs(m), abs(m - 30)), min(abs(m - 60), abs(m - 90))) / 57.3 * l - 0.014, e) * inside(abs(l - 0.88) - 0.06, e));
        c = lerp(c, 0.75, white); float w = min(box(float2(abs(q.x), q.y), float2(0.34, 0), float2(0.15, 0.022)), length(q) - 0.035); c = lerp(c, float3(0.95, 0.42, 0.04), inside(w, e)); lit = 0.2; return c;
    }
    if (what == 14)
    {
        float t = a + head, i = round(t / 5); white = inside(abs(t - i * 5) / 57.3 * l - 0.010, e) * inside(abs(l - 0.86) - (fmod(abs(i), 2) < 0.5 ? 0.08 : 0.045), e); float i3 = round(t / 30), d3 = (t - i3 * 30) / 57.3 * l; white = max(white, number(float2(d3, -l), float2(-0.09, -0.64), 0.17, fmod(i3 * 3 + 72, 36), 2, 0, e));
        float2 b = float2(abs(q.x), q.y); float w = min(stroke(b, float2(0, 0.40), float2(0, -0.36)) - 0.035, min(stroke(b, float2(0, 0.10), float2(0.33, -0.02)) - 0.035, stroke(b, float2(0, -0.30), float2(0.14, -0.36)) - 0.03)); c = lerp(c, 0.7, white); c = lerp(c, float3(0.95, 0.42, 0.04), inside(w, e)); lit = white * 0.5; return c;
    }
    // From where to where the marks go, how many there are, and where the needle is.
    float from = 0, over = 360, many = 10, fine = 5, at = 0, each = 1, first = 0; 
    if (what == 10) { from = 30; over = 310; many = 8; fine = 2; at = saturate((Dials.w * 0.55 - 40) / 320) * over; first = 4; each = 4; }
    else if (what == 12) { at = frac(Dials1.x / 1000) * 360; }
    else if (what == 15) { from = 270; over = 172; many = 4; fine = 5; at = clamp(Dials1.y / 4000, -1, 1) * 172; each = 1; }
    else if (what == 13) { over = 360; many = 0; at = 0; }
    else { from = 225; over = 270; many = 5; fine = 4; at = (0.34 + 0.42 * chance * 2.2 + 0.004 * sin(Dials1.z * 2 + chance * 60)) * 270; each = 2; }
    float t = (a - from + 720) % 360; if (what == 15 && t > 180) t = 360 - t;
    if (many > 0)
    {
        float step1 = over / many, i = round(t / step1), j = round(t / step1 * fine); float in1 = t < over + 3 ? 1 : 0;
        white = max(inside(abs(t - i * step1) / 57.3 * l - 0.016, e) * inside(abs(l - 0.86) - 0.09, e), inside(abs(t - j * step1 / fine) / 57.3 * l - 0.008, e) * inside(abs(l - 0.90) - 0.045, e)) * in1;
        float g = (from + (what == 15 && a < 270 && a > 90 ? -1 : 1) * i * step1) / 57.3; float2 o = float2(sin(g), cos(g)) * 0.62; float v = first + i * each; bool wide = v > 9.5; if (what == 12) v = fmod(v, 10);
        white = max(white, number(float2(q.x, -q.y), float2(o.x - (wide ? 0.13 : 0.065), -o.y), 0.21, v, wide ? 2 : 1, 0, e) * in1);
        if (what == 16) { c = lerp(c, float3(0.02, 0.40, 0.06), inside(abs(l - 0.955) - 0.025, e) * step(0.3 * over, t) * step(t, 0.75 * over)); c = lerp(c, float3(0.7, 0.03, 0.02), inside(abs(l - 0.955) - 0.025, e) * step(0.92 * over, t) * step(t, over)); }
        if (what == 10) { c = lerp(c, float3(0.02, 0.40, 0.06), inside(abs(l - 0.965) - 0.02, e) * step(60, t) * step(t, 200)); c = lerp(c, float3(0.75, 0.55, 0.03), inside(abs(l - 0.965) - 0.02, e) * step(200, t) * step(t, 285)); }
    }
    else
    {
        // The small aircraft that leans when it turns, and the ball below.
        float2 r = mul(turn(-clamp(bank * 1.2, -0.8, 0.8)), q - float2(0, 0.12)); white = min(min(stroke(float2(abs(r.x), r.y), 0, float2(0.62, 0)) - 0.028, length(r) - 0.09), stroke(r, 0, float2(0, 0.24)) - 0.022); white = inside(white, e);
        float m = min(abs(a - 90), min(abs(a - 270), min(abs(a - 110), abs(a - 250)))); white = max(white, inside(m / 57.3 * l - 0.03, e) * inside(abs(l - 0.85) - 0.08, e));
        float tube = round2(q, float2(0, -0.46), float2(0.42, 0.10), 0.10); c = lerp(c, float3(0.30, 0.33, 0.20), inside(tube, e)); c = lerp(c, 0.01, inside(length(q - float2(0.02 * sin(Dials1.z), -0.46)) - 0.085, e)); c = lerp(c, 0.01, inside(abs(abs(q.x) - 0.11) - 0.012, e) * inside(tube, e));
    }
    c = lerp(c, 0.74, white); lit = white * 0.6;
    if (what != 13)
    {
        float s1 = from + at, g = s1 / 57.3; float2 d = float2(sin(g), cos(g)); float n = stroke(q, d * -0.18, d * 0.78) - lerp(0.038, 0.014, saturate(dot(q, d) / 0.78));
        if (what == 12) { float g2 = frac(Dials1.x / 10000) * 2 * PI; float2 d2 = float2(sin(g2), cos(g2)); n = min(n, stroke(q, 0, d2 * 0.48) - 0.045); }
        c = lerp(c, c * 0.3, inside(n - 0.03, e * 3)); c = lerp(c, 0.80, inside(n, e)); c = lerp(c, 0.02, inside(l - 0.09, e)); lit = max(lit, inside(n, e) * 0.6);
    }
    return c;
}

/// Rows of switches, buttons and knobs on a panel, by the place in metres. Those far away blend into what they are on average.
void switches(inout Paint1 k, float2 p, int kind, float px, inout float glow)
{
    float3 base = k.c; float one = kind == 4 ? 0.0165 : kind == 3 ? 0.0200 : 0.0240; float2 cell = float2(one, one * (kind == 5 ? 1.35 : kind == 4 ? 1 : 1.2));
    // Modules, with a gap and screws between them.
    float2 mod1 = kind == 4 ? float2(9, 9) : float2(0.146, kind == 5 ? 0.125 : 0.0864); float2 m = float2(p.x + mod1.x * 0.5, p.y), id = floor(m / mod1), q = (frac(m / mod1) - 0.5) * mod1; float seam = max(abs(q.x) - mod1.x * 0.5, abs(q.y) - mod1.y * 0.5) + 0.0012;
    k.c *= lerp(1, 0.90 + 0.2 * seed2(id), 1); k.c *= 1 - 0.75 * inside(-seam, px); float2 corner = abs(q) - mod1 * 0.5 + 0.0075; float screw = length(corner) - 0.0030; k.c = lerp(k.c, 0.30, inside(screw, px) * (kind == 4 ? 0 : 0.9)); k.c = lerp(k.c, 0.03, inside(max(screw, abs(corner.x + corner.y) - 0.0005), px));
    float2 g = p / cell, i = floor(g), f = (g - i - 0.5) * cell; float r = seed2(i + kind * 17), r2 = seed2(i * 1.7 + 5), fade = saturate(1.4 - px / one * 3.2);
    float near = max(abs(corner.x), abs(corner.y)) < 0.010 ? 0 : 1; float3 c = k.c; float h = one * 0.5, lamp1 = 0;
    bool radio = kind == 1 && seed2(id + 3) > 0.45;
    if (radio)
    {
        // Radios: two windows with numbers, and knobs.
        float w = min(round2(q, float2(-0.034, -0.016), float2(0.026, 0.0085), 0.001), round2(q, float2(0.034, -0.016), float2(0.026, 0.0085), 0.001)); c = lerp(c, 0.005, inside(w, px)); float n = max(number(q, float2(-0.054, -0.016), 0.0125, 118 + floor(seed2(id) * 17), 3, 0, px), max(number(q, float2(-0.028, -0.016), 0.0125, floor(seed2(id + 1) * 39) * 25, 3, 1, px), max(number(q, float2(0.014, -0.016), 0.0125, 121 + floor(seed2(id + 2) * 14), 3, 0, px), number(q, float2(0.040, -0.016), 0.0125, floor(seed2(id + 7) * 39) * 25, 3, 1, px)))); c = lerp(c, Amber, n); glow += n * 0.9; glow = min(glow, 1);
        float kn = length(float2(abs(q.x) - 0.044, q.y - 0.018)); c = lerp(c, 0.02, inside(kn - 0.0105, px)); c = lerp(c, 0.085 + 0.09 * saturate(-q.y * 60 + 1.2), inside(kn - 0.0085, px)); c = lerp(c, 0.7, inside(max(abs(abs(q.x) - 0.044) - 0.0006, abs(q.y - 0.0135) - 0.004), px));
        [unroll] for (int j = -1; j <= 1; j++) { float b = round2(q, float2(j * 0.017, 0.018), float2(0.0062, 0.0048), 0.001); c = lerp(c, 0.02, inside(b - 0.0008, px)); c = lerp(c, 0.17, inside(b, px)); }
        k.c = lerp(base * 0.6, c, saturate(1.5 - px / 0.012)); k.rough = 0.45; return;
    }
    if (kind == 4)
    {
        // Keys with a letter each.
        float b = round2(f, 0, h * 0.80, h * 0.2); c = lerp(c, 0.012, inside(b, px)); c = lerp(c, 0.10, inside(b + 0.0010, px)); float t = glyph(33 + (uint)(r * 25.9), f / (h * 1.2) + 0.5, max(0, log2(px / (h * 1.2) * 48))); c = lerp(c, 0.75, t); lamp1 = t;
    }
    else if (near > 0.5 && r < (kind == 2 ? 0.45 : 0.86))
    {
        float sort = kind == 3 ? 0.5 : r2;
        if (sort < 0.40)
        {
            // A toggle with a round collar, that points up or down.
            float2 o = f - float2(0, 0.001); c = lerp(c, 0.33, inside(length(o) - 0.0042, px)); c = lerp(c, 0.10, inside(length(o) - 0.0028, px)); float d = r > 0.4 ? 0.0085 : -0.0085; float s = stroke(o, 0, float2(0, -d)) - lerp(0.0011, 0.0022, saturate(-o.y / d)); c = lerp(c, c * 0.35, inside(stroke(o - float2(0.001, 0.002), 0, float2(0, -d)) - 0.0022, px * 2)); c = lerp(c, 0.62, inside(s, px));
        }
        else if (sort < 0.76)
        {
            float2 w = float2(h * 0.74, h * 0.66); float b = round2(f, 0, w, 0.001); c = lerp(c, 0.010, inside(b - 0.0008, px)); float3 face = 0.055 + 0.03 * saturate(-f.y / w.y + 0.3); c = lerp(c, face, inside(b, px));
            float on = seed2(i + 31), bar1 = box(f, float2(0, -w.y * 0.35), float2(w.x * 0.62, 0.0009)), bar2 = box(f, float2(0, w.y * 0.35), float2(w.x * 0.5, 0.0009)); float3 ink1 = on > 0.93 ? Amber : on > 0.70 ? Green : on > 0.6 ? Cyan : 0.55; float t = max(inside(bar1, px), on > 0.70 ? inside(bar2, px) : 0); c = lerp(c, ink1, t * 0.9); lamp1 = t * (on > 0.6 ? 1.5 : 0.5);
        }
        else
        {
            float l = length(f), g1 = (r - 0.4) * 5; float2 d = float2(sin(g1), -cos(g1)); c = lerp(c, 0.02, inside(l - h * 0.86, px)); c = lerp(c, 0.075 + 0.10 * saturate(0.6 - f.y / h), inside(l - h * 0.70, px)); c = lerp(c, 0.8, inside(stroke(f, d * h * 0.25, d * h * 0.66) - 0.0007, px));
        }
        // A word above it.
        if (kind != 3) { float ly = f.y + cell.y * 0.5 - 0.0024; float letters1 = step(0.35, seed2(float2(floor(p.x / 0.0014), i.y + 3))) * inside(max(abs(ly) - 0.0011, abs(f.x) - h * 0.62), px); c = lerp(c, 0.70, letters1 * 0.75); lamp1 = max(lamp1, letters1 * 0.5); }
    }
    // White lines around what belongs together.
    if (kind == 5) { float l = rule(abs(q.x) - mod1.x * 0.40, 0.0004, px) * step(abs(q.y), mod1.y * 0.36); c = lerp(c, 0.6, l * 0.8); }
    k.c = lerp(base * 0.92 + 0.02, c, fade); glow = max(glow, lamp1 * 0.35 * fade); k.rough = 0.42;
}

float4 Cabin(Bit b) : SV_Target
{
    View e = camera(); Lamp l = lamp(); float3 d = fromeye(e, b.p); float far = length(d); d /= far;
    float3 n1 = normalize(b.n), n = normalize(AX.xyz * n1.x + AY.xyz * n1.y + AZ.xyz * n1.z);
    float px = far * Size.w / e.k / At.w, wide = px / sqrt(max(abs(dot(n, -d)), 0.12)); int stuff = (int)(b.stuff + 0.5), deck = (int)(F[45].x + 0.5);
    if (dot(n, d) > 0) { n = -n; n1 = -n1; }
    float K = F[45].y, night = saturate(l.night + smoothstep(8, -4, Sun.w) * 0.6), a = 1, screen = 0, glow = 0; float3 own = 0;
    float3 walls[8] = { float3(0.36, 0.33, 0.285), float3(0.30, 0.335, 0.37), float3(0.20, 0.205, 0.215), float3(0.27, 0.30, 0.275), float3(0.44, 0.40, 0.34), float3(0.42, 0.395, 0.35), float3(0.13, 0.135, 0.14), float3(0.40, 0.41, 0.42) };
    float3 panels[8] = { float3(0.235, 0.20, 0.165), float3(0.155, 0.19, 0.225), float3(0.085, 0.088, 0.095), float3(0.17, 0.205, 0.19), float3(0.055, 0.056, 0.060), float3(0.105, 0.105, 0.108), float3(0.050, 0.052, 0.055), float3(0.12, 0.125, 0.13) };
    Paint1 k; k.c = 0.1; k.rough = 0.6; k.metal = 0; k.lit = 0; k.coat = 0; k.n = 0; float s = F[0].x * 0.5 - b.p.x;
    float grain = noise(b.p.xz * 420 + b.p.y * 310) * saturate(1.3 - px * 500);
    if (stuff == 32)
    {
        float2 eyes = lookout(b.p, s, wide); a = 1 - eyes.x;
        // Its glass gives back a little of the room and of the sky.
        k.c = walls[deck] * (0.93 + 0.12 * grain); k.rough = 0.62; float rim = saturate(eyes.y - eyes.x);
        k.c = lerp(k.c, 0.018, rim); k.rough = lerp(k.rough, 0.45, rim); float seam = min(abs(frac(s * 1.35) - 0.5) / 1.35, abs(b.p.y - F[45].z + 0.10)); k.c *= 1 - 0.65 * inside(seam - 0.0016, wide) * (1 - eyes.y);
        if (F[46].w > 0.5) k.c = lerp(k.c, 0.06, 0.8);
    }
    else if (stuff == 33) { k.c = (deck == 5 || deck == 7 ? 0.030 : 0.020) * (0.75 + 0.6 * grain); k.rough = 0.72; if (b.t.z < 0.5) { float st = abs(b.t.y - 0.93); k.c = lerp(k.c, 0.055, inside(st * 0.4 - 0.0010, wide) * step(0.5, frac(b.t.x * 70))); } }
    else if (stuff == 34)
    {
        k.c = panels[deck] * (0.92 + 0.14 * grain); k.rough = 0.50;
        if (b.t.z < 0.5)
        {
            float2 g = float2(0.235, 0.21) * max(K, 0.6), q = (frac(b.t.xy / g + float2(0.5, 0.0)) - 0.5) * g; float2 h = abs(q) - g * 0.5; k.c *= 1 - 0.6 * inside(-max(h.x, h.y) - 0.0011, wide);
            float screw = length(h + 0.011) - 0.0034; k.c = lerp(k.c, 0.32, inside(screw, wide)); k.c = lerp(k.c, 0.04, inside(max(screw, abs(h.x - h.y) - 0.0007), wide));
        }
    }
    else if (stuff == 36) { k.c = (deck == 4 || deck == 6 || deck == 5 ? 0.06 : deck == 2 ? 0.085 : panels[deck] * 0.85); switches(k, b.t.xy, (int)(b.t.z + 0.5), wide, glow); own = k.c; }
    else if (stuff == 37) { k.c = (b.t.z > 0.5 ? 0.028 : 0.022) * (0.85 + 0.3 * grain); if (deck == 0 && b.t.z < 0.5) k.c = float3(0.075, 0.066, 0.056); k.rough = 0.42; }
    else if (stuff == 38) { k.c = 0.55; k.rough = 0.35; }
    else if (stuff == 39)
    {
        float3 cloth = deck == 1 ? float3(0.055, 0.085, 0.16) : deck == 0 || deck == 3 ? float3(0.34, 0.30, 0.245) : deck == 4 || deck == 5 ? float3(0.22, 0.165, 0.12) : float3(0.055, 0.058, 0.065);
        k.c = cloth * (0.75 + 0.5 * noise(b.p.xz * 160) * saturate(1.3 - px * 160)); k.rough = 0.85;
    }
    else if (stuff == 40) { k.c = walls[deck] * 0.22 * (0.7 + 0.6 * noise(b.p.xz * 230) * saturate(1.3 - px * 220) + 0.15); k.rough = 0.95; }
    else if (stuff == 41) { k.c = float3(0.55, 0.02, 0.015); k.rough = 0.35; }
    else if (stuff == 43) { k.c = 0.50; k.metal = 0.9; k.rough = 0.32; }
    else
    {
        // Screens and gauges.
        int what = (int)floor(b.t.z + 0.0005); float more = b.t.z - what; float2 q = b.t.xy - 0.5;
        if (what >= 10 && what < 20)
        {
            float2 r = float2(q.x, -q.y) * 2; float px2 = length(float2(ddx(r.x), ddy(r.x))) + length(float2(ddx(r.y), ddy(r.y))); px2 = max(px2 * 0.7, 1e-4);
            if (length(r) > 1.01) discard; k.c = gauge(r, what, more, px2, glow); k.rough = 0.25; own = k.c; k.c *= 0.55 + 0.45 * smoothstep(1.02, 0.80, length(r) + r.y * 0.25);
        }
        else
        {
            float aspect = more * 20; q.x *= aspect; float px2 = max((length(float2(ddx(q.x), ddy(q.x))) + length(float2(ddx(q.y), ddy(q.y)))) * 0.7, 1e-4); float3 c = 0; screen = 1;
            if (what == 0)
            {
                // Large ones show the way beside it.
                if (aspect > 1.25) { float edge = aspect * 0.5 - 0.5; c = q.x < -edge + 0.5 ? flying(q + float2(edge, 0), px2, false) : mapped(float2((q.x - 0.5) / max(aspect - 1, 0.45) * 0.86, q.y), px2 / max(aspect - 1, 0.45)); c = lerp(c, 0.12, rule(q.x - 0.5 + edge, 0.0015, px2)); }
                else c = flying(q / min(aspect, 1), px2, deck == 5 || deck == 6);
            }
            else if (what == 1) c = mapped(q / min(aspect, 1), px2);
            else if (what == 2) { float w = min(aspect, 1); c = aspect > 1.35 ? (q.x < 0 ? engines(float2(q.x + aspect * 0.25, q.y) / min(aspect * 0.5, 1), px2) : systems(float2(q.x - aspect * 0.25, q.y) / min(aspect * 0.5, 1), px2)) : engines(q / w, px2); }
            else if (what == 3) c = systems(q / min(aspect, 1), px2);
            else if (what == 5) c = computer(q, px2, aspect);
            else if (what == 20 && aspect < 2.5) { c = 0.012; float h0 = frac(Dials.z / (2 * PI)) * 360, t = q.x * 50 + h0, i = round(t / 10); c = lerp(c, 0.8, max(rule((t - i * 10) / 50, 0.012, px2) * step(q.y, -0.05), number(float2(q.x + (i * 10 - h0) / -50, q.y), float2(-0.14, 0.18), 0.30, fmod(i + 72, 36), 2, 1, px2))); c = lerp(c, Amber, rule(q.x, 0.012, px2)); }
            else if (what == 20) { c = 0.006; float t = max(number(q, float2(-aspect * 0.42, 0), 0.62, 118 + floor(seed2(floor(b.p.yy * 30)) * 16), 3, 0, px2), max(number(q, float2(-aspect * 0.42 + 1.25, 0), 0.62, 25 * floor(seed2(floor(b.p.yy * 30) + 2) * 39), 3, 1, px2), number(q, float2(aspect * 0.42 - 1.15, 0), 0.62, 1200, 4, 0, px2) * step(4.5, aspect))); c = lerp(c, Amber, t); }
            else if (what == 21)
            {
                // The numbers float in the glass, far away.
                float2 r = q; float o = 0, y = r.y; float2 t = mul(turn(Dials.y), r); t.y += Dials.x * 57.3 * 0.03; float n2 = round(t.y / 0.15); o = rule(t.y - n2 * 0.15, 0.003, px2) * step(abs(n2), 3) * inside(abs(abs(t.x) - 0.16) - (n2 == 0 ? 0.16 : 0.055), px2); o = max(o, inside(abs(length(r) - 0.022) - 0.003, px2));
                o = max(o, max(number(r, float2(-0.46, 0), 0.075, Dials.w, 3, 0, px2), number(r, float2(0.26, 0), 0.075, Dials1.x, 5, 0, px2))); o = max(o, number(r, float2(-0.06, -0.42), 0.070, frac(Dials.z / (2 * PI)) * 360, 3, 1, px2));
                float rim = min(aspect * 0.5 - abs(q.x), 0.5 - abs(q.y)); float3 g = Green * o * lerp(1.3, 0.35, night) + float3(0.05, 0.09, 0.07) * 0.10 * (1 - night); return float4(g, max(o * 0.4, max(0.06, inside(rim - 0.012, px2) * 0.85))) * AX.w;
            }
            else
            {
                // Autopilot: windows with what it holds, and a knob under each.
                k.c = panels[deck] * 0.55; float3 w = k.c; float each = aspect / 6, i = floor((q.x + aspect * 0.5) / each); float2 f = float2(frac((q.x + aspect * 0.5) / each) - 0.5, q.y); f.x *= each; float value = i < 1 ? 91 : i < 2 ? Dials.w : i < 3 ? frac(Dials.z / (2 * PI)) * 360 : i < 4 ? round(Dials1.x / 1000) * 1000 : i < 5 ? abs(round(Dials1.y / 100)) * 100 : 91; int many = i == 3 ? 5 : i == 4 ? 4 : 3;
                float r = box(f, float2(0, -0.17), float2(0.10 + many * 0.085, 0.17)); w = lerp(w, 0.004, inside(r, px2)); float t = number(f, float2(-many * 0.084, -0.17), 0.28, value, many, 0, px2); w = lerp(w, deck == 1 ? Amber : White, t);
                float kn = length(f - float2(0, 0.24)); w = lerp(w, 0.015, inside(kn - 0.17, px2)); w = lerp(w, 0.11 + 0.10 * saturate(0.3 - f.y), inside(kn - 0.14, px2)); w = lerp(w, 0.7, inside(box(f, float2(0, 0.15), float2(0.010, 0.045)), px2));
                float b1 = round2(float2(abs(f.x), f.y), float2(0.40, 0.22), float2(0.10, 0.10), 0.02); w = lerp(w, 0.012, inside(b1, px2)); float g1 = inside(box(float2(abs(f.x), f.y), float2(0.40, 0.17), float2(0.06, 0.014)), px2); w = lerp(w, Green, g1);
                k.c = w; own = w; glow = max(t, g1); screen = 0; k.rough = 0.4;
            }
            if (screen > 0)
            {
                // One after the other they light up when somebody gets in: first grey, and then with what they show.
                float on = saturate(Dials1.w * 2.6 - frac(sin(what * 12.9 + (b.p.z > 0.2 ? 4.1 : b.p.z < -0.2 ? 1.7 : 8.3)) * 43.7) * 1.4);
                own = c * smoothstep(0.35, 1, on) + float3(0.045, 0.055, 0.070) * smoothstep(0, 0.2, on) * smoothstep(1, 0.4, on); k.c = 0.006; k.rough = 0.10;
            }
        }
    }
    if (a < 0.004) discard;
    // Light comes from the sun through the windows, from the sky there, and from what both make bright inside.
    float3 key = AX.xyz * Key.x + AY.xyz * Key.y + AZ.xyz * Key.z; float bright = saturate(dot(n, key)); if (bright > 0) bright *= shadowed(b.p, n1, b.at.xy);
    float3 above = air(normalize(float3(0.3, 0.8, 0.5))) * 1.2 + air(normalize(float3(0.8, 0.12, 0.1))) * 0.3, level = air(normalize(float3(e.f.x, 0.06, e.f.z))), sun = l.light * 0.26 * (1 - 0.85 * l.grey);
    float3 sky = above * 0.62 + level * 0.45, room = (sky * 0.36 + sun * 0.15) * (0.75 + 0.25 * n.y); float open = saturate(b.open);
    float facing1 = saturate(dot(n, -d)), f0 = lerp(0.04, 0.75, k.metal), f = f0 + (1 - f0) * pow(1 - facing1, 5) * (1 - k.rough) * (1 - k.rough);
    float3 c = k.c * (1 - k.metal * 0.8) * (sun * bright * 0.9 + sky * open * 2.4 + room);
    float3 m = reflect(d, n); c += (stuff == 32 ? 0 : 1) * f * (sky * open * 0.8 + room) * lerp(1, 0.4, k.rough) * (k.metal > 0.5 ? 1 : 0.8);
    float3 hv = normalize(key - d); float nh = saturate(dot(n, hv)), a2 = max(k.rough * k.rough, 0.01); a2 *= a2; float den = nh * nh * (a2 - 1) + 1; c += sun * bright * min(a2 / (PI * den * den), 12) * f0 * 0.6;
    // At night small lamps shine from above and behind the panels.
    c += k.c * float3(1.0, 0.72, 0.42) * 0.028 * night * (0.35 + 0.65 * saturate(n.y * 0.6 + 0.4)); c += own * glow * lerp(0.16, 0.30, night) * float3(1, 0.94, 0.85);
    if (screen > 0) c += own * lerp(0.62, 0.20, night);
    // The light of the screens on what is before them.
    if (stuff == 37 || stuff == 39 || stuff == 36) c += k.c * float3(0.35, 0.55, 0.8) * 0.030 * night;
    a *= AX.w; return float4(min(max(c, 0), 9) * a, a);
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
    c *= lerp(lerp(0.46, 1.0, smoothstep(16, -4, Sun.w)) * lerp(1, 0.80, smoothstep(12, 40, Sun.w)), 3.2, l.night);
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
