// The aircraft around a place, over a land that nobody has a map of. One measure is a twelfth of how far it looks.
// Things are planes (More.w = 0), their trails (1) and the thin line from a plane down to the land (2).

static const float Edge = 12;

struct Eye { float3 o, f, r, u; };
Eye camera()
{
    Eye e;
    float a = 0.10 * sin(Time.x * 0.021);
    // Low over the land while the page is there, so that the planes cross the open sky over the tiles, and higher up when it is not.
    e.o = float3(13 * sin(a), lerp(2.7, 7.0, Time.w), -13 * cos(a));
    e.f = normalize(float3(-sin(a), -lerp(0.150, 0.265, Time.w), cos(a)));
    e.r = normalize(cross(float3(0, 1, 0), e.f));
    e.u = cross(e.f, e.r);
    return e;
}

struct Air { float3 warm, zenith, low; float day, dusk, night, grey; };
Air air()
{
    Air L; float h = Sun.w;
    L.day = smoothstep(-5, 13, h); L.dusk = exp(-pow((h - 1.5) / 7.0, 2)); L.night = smoothstep(2, -12, h);
    L.grey = smoothstep(0.6, 1.0, Weather.x) * 0.7;
    L.warm = lerp(float3(1.0, 0.44, 0.16), float3(1.0, 0.93, 0.82), saturate(h / 25)) * smoothstep(-6, 4, h) * (1 - 0.7 * L.grey);
    L.zenith = lerp(rgb(0x040A1E), rgb(0x1E62B4), L.day); L.low = lerp(rgb(0x102444), rgb(0x86BCE8), L.day);
    L.zenith = lerp(L.zenith, rgb(0x2E2F70), L.dusk * 0.7); L.low = lerp(L.low, rgb(0xFF9A66), L.dusk * 0.75);
    float3 dull = lerp(rgb(0x0A1220), rgb(0x8F9EAE), L.day);
    L.zenith = lerp(L.zenith, dull * 0.8, L.grey); L.low = lerp(L.low, dull * 1.1, L.grey);
    return L;
}
/// The sun stands before whoever looks, whatever way that is.
float3 sunway() { return Sun.xyz; }

float3 sky(Air L, float3 d, bool full)
{
    float up = max(d.y, 0);
    float3 c = lerp(L.low, L.zenith, pow(saturate(up * 3.4), 0.6));
    float to = saturate(dot(d, sunway()));
    c += L.warm * (pow(to, 10) * 0.32 + pow(to, 120) * 0.5);
    if (full && L.night > 0.01) c += (stars(d.xy / (d.z + 0.4) * 100, 0.30, Time.x) * 0.6 + stars(d.xy / (d.z + 0.4) * 62 + 9, 0.10, Time.x) * 0.9) * L.night * (1 - L.grey);
    return c;
}

float3 land(Air L, float2 p, float far)
{
    float coarse = clouds(p * 0.23 + 4.7, 5), fine = 1 / (1 + far * 0.05);
    float sea = smoothstep(0.455, 0.440, coarse);
    float2 f = p * 2.3 + 0.35 * noise(p * 2.0), cell = floor(f), r = hash2(cell);
    float sn = fmod(Time.z + 0.3, 4), autumn = saturate(1 - abs(sn - 2.5) * 1.5), winter = saturate(1 - abs(sn - 3.55) * 1.6);
    float3 field = lerp(rgb(0x5B8C3E), rgb(0xB8A850), r.x * r.x); field = lerp(field, rgb(0x3F7A3A), step(0.7, r.y));
    field = lerp(field, rgb(0xA8874A), autumn * 0.45); field = lerp(field, rgb(0x857F62), winter * 0.55);
    float wood = smoothstep(0.50, 0.56, clouds(p * 0.9 + 21, 4));
    float3 c = lerp(field, lerp(lerp(rgb(0x1F4C2C), rgb(0xA85A24), autumn * 0.6), rgb(0x3E4A3A), winter * 0.5), wood);
    float hill = clouds(p * 0.8 + 3, 4), hill2 = clouds(p * 0.8 + 3 + float2(0.12, 0.10), 4);
    float height = smoothstep(0.52, 0.72, coarse);
    c = lerp(c, rgb(0x8A8578), height * 0.7);
    c = lerp(c, rgb(0xEDF2FA), max(smoothstep(0.66, 0.74, coarse + (hill - 0.5) * 0.2), Holiday.y * (1 - sea) * 0.85));
    c *= 0.85 + 0.25 * fine * (noise(p * 40) - 0.5);
    c *= 1 + (hill - hill2) * (2.2 + 4 * height);
    float3 round = lerp(L.zenith, L.low, 0.5) * 0.75;
    c *= L.warm * 0.85 + round + 0.006;
    // Water takes the light of the sky.
    float3 water = lerp(rgb(0x04101C), rgb(0x1C5A78), L.day) * 0.55 + round * 0.30;
    c = lerp(c, water, sea);
    c = lerp(c, c + L.warm * 0.05 + round * 0.06, smoothstep(0.468, 0.45, coarse) * smoothstep(0.432, 0.445, coarse));
    // Towns shine at night, and roads between them.
    if (L.night + L.dusk * 0.5 > 0.02)
    {
        float town = smoothstep(0.66, 0.90, noise(p * 0.55 + 40)) * (1 - sea);
        float2 g = p * 15; float2 i = floor(g), q = hash2(i);
        float dotted = exp(-dot(frac(g) - 0.5 - (q - 0.5) * 0.5, frac(g) - 0.5 - (q - 0.5) * 0.5) * 34);
        float road = exp(-abs(noise(p * 0.7 + 9) - 0.5) * 190 * fine) * (1 - sea) * 0.10;
        c += (float3(1.0, 0.66, 0.30) * (dotted * step(q.x, 0.035 + town * 0.8) * (0.30 + 1.5 * town) * fine * fine + town * town * 0.09 + road * fine)) * saturate(L.night * 1.1 + L.dusk * 0.35) * (1 - sea);
    }
    return c;
}

float4 Show(Point v) : SV_Target
{
    Eye e = camera(); Air L = air();
    float2 p = place(v.uv);
    float3 d = normalize(e.f * 1.25 + e.r * p.x + e.u * (0.5 - p.y));
    float3 c = sky(L, d, true);
    float t = Time.x;
    float blow = t * 0.010 * (0.4 + Wind.w) * (Wind.x < 0 ? -1 : 1);
    if (d.y < -0.002)
    {
        float s = -e.o.y / d.y;
        float2 q = e.o.xz + d.xz * s;
        float r = length(q);
        c = land(L, q, s);
        // Rings that say how far it is, and which way is north.
        float px = max(fwidth(r), 1e-4), lines = 0;
        for (int i = 1; i <= 3; i++) lines += inside(abs(r - Edge * i / 3) - px * (i == 3 ? 1.0 : 0.6), px * 1.2) * (i == 3 ? 0.75 : 0.45);
        float a = atan2(q.x, q.y), step1 = PI / 18, w = abs(frac(a / step1 + 0.5) - 0.5) * step1 * r;
        lines += inside(w - px * 0.5, px * 1.2) * smoothstep(Edge * 0.965, Edge * 0.97, r) * step(r, Edge) * 0.8;
        float aim = seg(q, float2(0, Edge * 1.02), float2(0, Edge * 1.07));
        lines += inside(aim - 0.10 * saturate((Edge * 1.09 - q.y) * 1.3), px * 1.2) * 0.9;
        float3 ink = lerp(rgb(0x6FD0FF), float3(1, 1, 1), L.day * 0.6);
        c = lerp(c, ink * (0.35 + 0.65 * L.day), saturate(lines) * (0.35 + 0.25 * L.night));
        // A wave goes out from the place now and then, as from an antenna.
        float wave = frac(t / 9) * Edge * 1.15;
        c += ink * exp(-pow((r - wave) * 1.6, 2)) * 0.10 * smoothstep(Edge * 1.1, Edge * 0.4, wave) * step(r, wave + 0.1);
        c += rgb(0xFFC23A) * (exp(-r * r * 90) * 1.6 + exp(-r * 5) * 0.20 + exp(-pow((r - frac(t / 3) * 0.7) * 16, 2)) * 0.5 * (1 - frac(t / 3)));
        // Clouds under the planes, with their shadows on the land.
        float cover = lerp(0.72, 0.40, Weather.x);
        float s2 = (0.62 - e.o.y) / d.y; float2 z = e.o.xz + d.xz * s2;
        float2 shade = q + float2(0.25 - blow, 0.3);
        c *= 1 - 0.34 * smoothstep(cover, cover + 0.22, clouds(shade * 0.42, 4)) * L.day * (1 - L.grey);
        float n = clouds((z - float2(blow, 0)) * 0.42, 6), n2 = clouds((z - float2(blow, 0) + sunway().xz * float2(0.35, 0.35)) * 0.42, 4);
        float solid = smoothstep(cover, cover + 0.26, n) * lerp(0.92, 0.7, L.night);
        float3 k = (L.warm * saturate(0.75 + (n - n2) * 2.6) * 1.05 + lerp(L.zenith, L.low, 0.55) * 0.85 + float3(0.30, 0.40, 0.65) * L.night * 0.035);
        c = lerp(c, k, solid * smoothstep(0, 0.02, -d.y));
        float haze = 1 - exp(-pow(s * 0.021, 2.4));
        c = lerp(c, sky(L, normalize(float3(d.x, 0.015, d.z)), false), haze);
    }
    else
    {
        // High veils over the horizon.
        float2 z = d.xz / (d.y + 0.05) * 0.35 - float2(blow * 0.4, 0);
        float n = clouds(z * float2(1, 2.2), 5);
        c = lerp(c, L.warm * 0.55 + lerp(L.zenith, L.low, 0.7) * 0.9, smoothstep(0.42, 0.85, n + Weather.x * 0.14) * 0.6 * smoothstep(0, 0.05, d.y));
    }
    if (Weather.y + Weather.z > 0.01) c = lerp(c, lerp(L.low, L.zenith, 0.4), 0.10 * max(Weather.y, Weather.z));
    return shown(c, v.at.xy);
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
        float r = o.where.w * 1.25 / f.z * 1.12 + 3 * Size.w;
        at = f.xy + c * r;
        s.uv = c;
    }
    else
    {
        float3 a = flat(e, o.where.xyz), b = flat(e, o.way.xyz);
        float2 along = b.xy - a.xy; float len = max(length(along), 1e-5); along /= len;
        float w = max(o.where.w * 1.25 / min(a.z, b.z), 1.2 * Size.w) * 2.4;
        at = lerp(a.xy, b.xy, c.x * 0.5 + 0.5) + float2(-along.y, along.x) * c.y * w;
        s.uv = float2(c.x * 0.5 + 0.5, c.y);
    }
    s.ray = e.f * 1.25 + e.r * at.x + e.u * (0.5 - at.y);
    s.at = float4(at.x / (Size.x * Size.w) * 2, 1 - at.y * 2, 0, 1);
    s.id = n;
    return s;
}

float capsule(float3 p, float a, float b, float r) { p.x -= clamp(p.x, a, b); return length(p) - r; }
/// A wing on both sides: its middle goes back as it goes out.
float wing(float3 p, float x, float y, float span, float wide, float narrow, float sweep, float rise, float thick)
{
    float z = abs(p.z), u = saturate(z / span), half1 = lerp(wide, narrow, u);
    float3 q = float3(p.x - x + sweep * z, p.y - y - rise * z, z - span * 0.5);
    q = abs(q) - float3(half1, thick * (1.2 - 0.7 * u), span * 0.5);
    return (length(max(q, 0)) + min(max(q.x, max(q.y, q.z)), 0)) * 0.86;
}
float fin(float3 p, float x, float high, float wide, float sweep)
{
    float u = saturate(p.y / high);
    float3 q = abs(float3(p.x - x + sweep * p.y, p.y - high * 0.5, p.z)) - float3(lerp(wide, wide * 0.55, u), high * 0.5, 0.012);
    return (length(max(q, 0)) + min(max(q.x, max(q.y, q.z)), 0)) * 0.85;
}
/// x ahead, y up, z to the right. How far away it is, and what it is: 1 body, 2 wing, 3 tail, 4 engine, 5 a rotor.
float2 craft(float3 p, int kind)
{
    float2 r;
    if (kind == 3)
    {
        r = float2((length((p - float3(0.30, -0.06, 0)) / float3(0.40, 0.19, 0.17)) - 1) * 0.16, 1);
        float boom = capsule(p - float3(0, 0.02, 0), -0.88, 0.1, 0.045); if (boom < r.x) r = float2(boom, 1);
        float f = fin(p - float3(0, 0.02, 0), -0.84, 0.24, 0.09, 0.4); if (f < r.x) r = float2(f, 3);
        float skid = capsule(float3(p.x, p.y + 0.30, abs(p.z) - 0.15), 0.02, 0.60, 0.014); if (skid < r.x) r = float2(skid, 4);
        float mast = capsule(p.yxz - float3(0, 0.24, 0), 0.05, 0.20, 0.02); if (mast < r.x) r = float2(mast, 4);
        return r;
    }
    bool small = kind == 2, glider = kind == 4;
    float girth = small ? 0.105 : glider ? 0.06 : kind == 1 ? 0.112 : 0.100;
    girth *= lerp(0.30, 1, smoothstep(-1.0, -0.35, p.x)) * lerp(0.55, 1, smoothstep(0.98, 0.70, p.x));
    r = float2(capsule(p - float3(0, 0.03 * smoothstep(-0.3, -1, p.x), 0), -0.92, small ? 0.62 : 0.86, girth) * 0.8, 1);
    float w = small ? wing(p, 0.22, 0.10, 0.98, 0.15, 0.11, 0, 0.03, 0.018) : glider ? wing(p, 0.15, 0.03, 1.0, 0.07, 0.03, 0.02, 0.04, 0.010) : wing(p, 0.16, -0.05, 0.96, 0.20, 0.055, 0.52, 0.10, 0.016);
    if (w < r.x) r = float2(w, 2);
    float t = small ? wing(p, -0.80, 0.03, 0.34, 0.09, 0.06, 0.05, 0, 0.012) : wing(p, -0.76, 0.05, 0.36, 0.11, 0.05, 0.50, 0.08, 0.012);
    if (t < r.x) r = float2(t, 2);
    float f = fin(p - float3(0, 0.05, 0), small || glider ? -0.82 : -0.70, small || glider ? 0.26 : 0.36, small || glider ? 0.09 : 0.14, small ? 0.4 : 0.62);
    if (f < r.x) r = float2(f, 3);
    if (!small && !glider)
    {
        float3 q = float3(p.x, p.y + 0.105, abs(p.z) - 0.33);
        float g = capsule(q, 0.10, 0.27, 0.050); if (g < r.x) r = float2(g, 4);
        if (kind == 1) { q = float3(p.x, p.y + 0.075, abs(p.z) - 0.60); g = capsule(q, -0.06, 0.10, 0.045); if (g < r.x) r = float2(g, 4); }
    }
    return r;
}

float4 Thing(Spot v) : SV_Target
{
    One o = Ones[v.id]; Eye e = camera(); Air L = air();
    float t = Time.x;
    float4 c = 0;
    if (o.more.w > 0.5)
    {
        float y = v.uv.y;
        if (o.more.w < 1.5)
        {
            // Two bands that run into each other and drift apart.
            float gap = 0.30, w = lerp(0.10, 0.34, sqrt(v.uv.x));
            float a = exp(-pow((y - gap) / w, 2)) + exp(-pow((y + gap) / w, 2));
            a *= pow(1 - v.uv.x, 1.3) * smoothstep(0, 0.02, v.uv.x) * smoothstep(1, 0.75, abs(y));
            float3 k = L.warm * 0.9 + lerp(L.zenith, L.low, 0.6) * 0.8 + 0.05 * L.night;
            c = float4(k * o.look.rgb, saturate(a) * o.look.w);
        }
        else c = float4(o.look.rgb * (0.4 + 0.6 * L.day), exp(-y * y * 9) * o.look.w * (0.35 + 0.65 * step(0.5, frac(v.uv.x * 14))));
        c.a = saturate(c.a * o.more.y);
        return float4(shown(c.rgb, v.at.xy, 0.6 + 0.4 * Time.w).rgb * c.a, c.a); // Multiplied already, as the painter mixes it.
    }
    float3 d = normalize(v.ray), at = (e.o - o.where.xyz) / o.where.w;
    // Into the directions of the plane.
    float sh, ch, sp, cp, sr, cr; sincos(o.way.x, sh, ch); sincos(o.way.y, sp, cp); sincos(o.way.z, sr, cr);
    float3 X = float3(sh * cp, sp, ch * cp), Z0 = normalize(float3(ch, 0, -sh)), Y0 = cross(X, Z0) * -1;
    Y0 = Y0.y < 0 ? -Y0 : Y0;
    float3 Z = Z0 * cr - Y0 * sr, Y = Y0 * cr + Z0 * sr;
    float3 ro = float3(dot(at, X), dot(at, Y), dot(at, Z)), rd = float3(dot(d, X), dot(d, Y), dot(d, Z));
    int kind = (int)(o.way.w + 0.5);
    float b = dot(ro, rd), near = -b - 1.1, s = near, best = 9;
    float px = 0.8 * Size.w / 1.25 * length(at); // What a pixel is here.
    float2 r = 0; bool hit = false; float sat = near;
    for (int i = 0; i < 40; i++)
    {
        r = craft(ro + rd * s, kind);
        if (r.x < best) { best = r.x; sat = s; }
        if (r.x < px * 0.25) { hit = true; break; }
        s += max(r.x, 0.004);
        if (s > near + 2.4) break;
    }
    float cover = hit ? 1 : saturate(1 - best / px);
    if (cover > 0.01)
    {
        float3 q = ro + rd * (hit ? s : sat);
        r = craft(q, kind);
        float2 h = float2(0.004 + px * 0.3, 0);
        float3 n = normalize(float3(craft(q + h.xyy, kind).x - craft(q - h.xyy, kind).x, craft(q + h.yxy, kind).x - craft(q - h.yxy, kind).x, craft(q + h.yyx, kind).x - craft(q - h.yyx, kind).x) + 1e-6);
        float3 paint = float3(0.86, 0.88, 0.92);
        if (r.y == 3 || (r.y == 1 && q.x < -0.62)) paint = o.look.rgb;
        if (r.y == 2) paint = float3(0.68, 0.71, 0.76);
        if (r.y == 4) paint = lerp(float3(0.75, 0.77, 0.80), o.look.rgb, 0.4);
        float lit = 0;
        if (kind == 3 || kind == 2) paint = r.y == 1 ? lerp(paint, o.look.rgb, step(abs(q.y - (kind == 3 ? -0.10 : -0.01)), 0.045)) : paint;
        if (r.y == 1)
        {
            if (kind == 3) { if (q.x > 0.36 && q.y > -0.09) paint = float3(0.05, 0.08, 0.12); }
            else if (kind == 2 || kind == 4) { if (q.x > (kind == 2 ? 0.18 : 0.35) && q.x < (kind == 2 ? 0.46 : 0.6) && q.y > 0.045) paint = float3(0.05, 0.08, 0.12); }
            else
            {
                if (q.x > 0.74 && q.x < 0.86 && q.y > 0.030) paint = float3(0.05, 0.08, 0.12);
                if (abs(q.y - 0.028) < 0.011 && q.x > -0.62 && q.x < 0.70)
                {
                    float w = step(0.45, frac(q.x * 26)) * saturate(0.03 / max(px, 1e-4) - 1);
                    paint = lerp(paint, float3(0.10, 0.13, 0.18), w * 0.8); lit = w;
                }
            }
        }
        float3 world = X * n.x + Y * n.y + Z * n.z;
        float3 back = normalize(sunway() * float3(1, 1, -0.7) + float3(0, 0.35, 0));
        float3 round = lerp(L.low * 0.75, L.zenith + L.low * 0.4, world.y * 0.5 + 0.5);
        float3 k = paint * (L.warm * saturate(dot(world, back)) * 1.15 + round * 0.72 + 0.012 + (0.030 + 0.05 * o.look.w) * L.night);
        float3 m = reflect(d, world);
        k += (L.warm * pow(saturate(dot(m, back)), 40) * 0.5 + round * 0.12) * pow(1 - saturate(dot(world, -d)), 3);
        k += float3(1.0, 0.78, 0.45) * lit * (L.night * 0.9 + L.dusk * 0.35);
        c = float4(k, cover);
    }
    // What turns too fast to be seen.
    if (kind == 3 || kind == 2)
    {
        float u = kind == 3 ? (0.21 - ro.y) / rd.y : (0.73 - ro.x) / rd.x;
        float3 q = ro + rd * u;
        float2 w = kind == 3 ? float2(q.x - 0.24, q.z) : q.yz;
        float len = kind == 3 ? 0.80 : 0.27, a = atan2(w.y, w.x);
        float blade = 0.12 + 0.30 * pow(abs(cos(a * (kind == 3 ? 2 : 1) - t * 23)), 14);
        float seen = inside(length(w) - len, px * 1.5) * blade * step(0, u) * (hit && u > s ? 0 : 1);
        c = float4(lerp(c.rgb, (L.warm + L.low) * 0.35 + 0.01, seen * (1 - 0) / max(seen + c.a * (1 - seen), 1e-3)), seen + c.a * (1 - seen));
    }
    // Lights: green at the right, red at the left, and white ones that flash.
    float dark = 0.25 + 0.75 * saturate(L.night + L.dusk * 0.6);
    float span = kind == 3 ? 0.17 : 0.96, back2 = kind == 0 || kind == 1 ? -0.34 : 0.2;
    float3 tips[4] = { float3(back2, 0.05, span), float3(back2, 0.05, -span), float3(-0.96, 0.05, 0), float3(0, 0.14, 0) };
    float3 inks[4] = { float3(0.10, 1.0, 0.35), float3(1.0, 0.10, 0.08), float3(1, 1, 1), float3(1.0, 0.12, 0.08) };
    float beat = frac(t / 1.3 + o.more.z);
    float on[4] = { 0.7, 0.7, beat < 0.06 || (beat > 0.13 && beat < 0.19) ? 2.4 : 0.15, beat > 0.55 && beat < 0.68 ? 1.6 : 0 };
    float3 glow = 0;
    for (int j = 0; j < 4; j++)
    {
        float3 l = tips[j] - ro; float gap = length(l - rd * dot(l, rd));
        float wide = max(0.022, px * 1.1);
        glow += inks[j] * on[j] * (exp(-gap * gap / (wide * wide)) + 0.10 * exp(-gap / (wide * 4))) * dark;
    }
    float g = saturate(max(glow.r, max(glow.g, glow.b)));
    float a2 = g + c.a * (1 - g);
    c = float4((c.rgb * c.a * (1 - g) + glow) / max(a2, 1e-3), a2);
    c.a *= o.more.y * smoothstep(1.0, 0.94, max(abs(v.uv.x), abs(v.uv.y)));
    c.a = saturate(c.a);
    return float4(shown(c.rgb * lerp(1.45, 1, Time.w), v.at.xy, 1).rgb * c.a, c.a);
}
