// An endless drive along the coast in the colours of the eighties: a striped sun over the sea, palms and lamps that come past, and a city that never gets nearer.
// The road is real perspective. What stands beside it is drawn from far to near.

static const float Sky = 0.555, High = 1.15; // The horizon, and how high the camera is over the road, in metres.
static float Px;

float bend(float z) { float t = Time.x; return (0.0011 * sin(t * 0.050) + 0.0007 * sin(t * 0.117 + 2)) * z * z; } // How far the road has turned away at that distance.
float hill(float z) { return 0; }

/// Letters and all that shines: a tube of light with a halo.
float3 tube(float d, float w, float3 c) { d = max(d, 0); float k = inside(d - w, Px); return c * (0.40 * exp(-d / (w * 2.2)) + 0.10 * exp(-d / (w * 11))) + lerp(c, 1, 0.65) * k * 1.4; }

float3 heaven(float2 p, float t, bool full)
{
    float up = (Sky - p.y) / Sky;
    float3 c = lerp(float3(1.05, 0.23, 0.36), float3(0.42, 0.055, 0.42), smoothstep(0.0, 0.32, up));
    c = lerp(c, float3(0.070, 0.022, 0.20), smoothstep(0.18, 0.72, up)); c = lerp(c, float3(0.012, 0.010, 0.060), smoothstep(0.55, 1.1, up));
    c += float3(1.0, 0.42, 0.14) * exp(-up * 13) * 0.55;
    if (full) c += (stars(p * 46, 0.32, t) * 0.55 + stars(p * 19 + 5, 0.10, t) * 0.9 + falling(p, t, Px)) * smoothstep(0.25, 0.75, up);
    // Thin clouds, lit from below.
    float2 q = float2(p.x * 1.5 + t * 0.0025, p.y * 9); float n = clouds(q + 0.6 * noise(q * 1.7), 5), n2 = clouds(q + float2(0.02, 0.24) + 0.6 * noise(q * 1.7), 4);
    float k = smoothstep(0.50, 0.78, n) * smoothstep(0.03, 0.18, up) * smoothstep(0.85, 0.40, up);
    c = lerp(c, lerp(float3(0.22, 0.045, 0.30), float3(1.25, 0.36, 0.34), saturate(0.35 + (n - n2) * 5)), k * 0.72);
    if (!full) { float2 e = p - float2(0, 0.42); return c * 0.8 + lerp(float3(1.6, 0.30, 0.42), float3(1.6, 0.95, 0.30), saturate(-e.y * 4)) * exp(-e.x * e.x * 42) * exp(-max(-e.y - 0.20, 0) * 9) * 0.85; } // On water and wet tar it is drawn out.
    // The sun: it burns yellow above and pink below, and bars run down over it.
    float2 s = p - float2(0, 0.375); float r = length(s), big = 0.205;
    float y = (s.y + big) / (2 * big), bars = 1;
    float line_ = (y - 0.42) * 11.5 - t * 0.10, f = frac(line_), wide = lerp(0.06, 0.62, saturate((y - 0.42) / 0.58));
    if (y > 0.42) bars = smoothstep(0, Px * 11.5 / (2 * big) * 1.3, f - wide) + smoothstep(Px * 11.5 / (2 * big) * 1.3, 0, f) * step(wide, 0.99);
    float3 sun = lerp(float3(1.75, 1.18, 0.30), float3(1.55, 0.16, 0.42), smoothstep(0.08, 0.92, y));
    c += float3(1.0, 0.20, 0.36) * (exp(-max(r - big, 0) * 7.5) * 0.42 + exp(-max(r - big, 0) * 2.4) * 0.14);
    c = lerp(c, sun, inside(r - big, Px) * saturate(bars));
    return c;
}

/// Wire mountains at both sides, dark with shining edges.
float3 mountains(float3 c, float2 p, float t)
{
    [unroll] for (int k = 0; k < 2; k++)
    {
        float scale = k ? 7.5 : 5.0, x = p.x * scale + k * 9.3 - bend(60) * 0.35 * (k + 1), n = floor(x), f = x - n;
        float valley = smoothstep(k ? 0.36 : 0.20, k ? 1.05 : 0.70, abs(p.x));
        float a = pow(hash1(n + k * 31), 1.2), b = pow(hash1(n + 1 + k * 31), 1.2), edge = lerp(a, b, f) * (k ? 0.150 : 0.115) * valley + 0.004;
        float up = Sky - p.y, d = (edge - up) / sqrt(1 + pow((b - a) * scale * 0.13 * valley, 2));
        float3 tone = k ? float3(0.10, 0.85, 1.0) : float3(0.95, 0.12, 0.75);
        if (up > -0.01)
        {
            // Faces: each triangle has a light of its own.
            float g = up / max(edge, 1e-3), row = floor(g * 3), tri = step(frac(g * 3), f);
            float3 face = lerp(float3(0.018, 0.008, 0.050), float3(0.11, 0.022, 0.14), hash(float2(n * 2 + tri, row + k * 9)) * (0.4 + 0.6 * step(0.5, f)));
            c = lerp(c, face + tone * 0.05 * smoothstep(1, 0, g), inside(-d, Px));
            float wire = min(abs(d), min(abs(f - 0.0) , 1 - f) / scale + step(edge, up)); float cross_ = abs(frac(g * 3 + f) - 0.5); wire = min(wire, max((0.5 - cross_) * edge / 3 * 0.7, -d)); wire = min(wire, max((0.5 - abs(frac(g * 3) - 0.5)) * edge / 3, -d));
            c += tube(wire, 0.0007, tone) * (0.55 * step(-0.012, d) * (k ? 1.0 : 0.7)) * exp(-max(0, -d) * 200) * valley;
        }
    }
    return c;
}

/// The city over the water, with rows of windows, signs and lamps on its masts.
float3 city(float3 c, float2 p, float t)
{
    [unroll] for (int k = 0; k < 3; k++)
    {
        float scale = 26 + 10 * k, x = (p.x + k * 3.1) * scale, n = floor(x), f = x - n; float2 r = hash2(float2(n, k * 7 + 2));
        float middle = exp(-pow(((n + 0.5) / scale - k * 3.1) / (0.44 - 0.07 * k), 2)), tall = (0.018 + 0.125 * r.x * r.x * (1 - 0.22 * k)) * middle * (1 - 0.22 * k) + 0.004;
        float w = 0.5 - 0.10 * r.y, up = Sky - p.y, step_ = r.y > 0.55 ? step(tall * 0.72, up) * 0.13 : 0, d = max((abs(f - 0.5) - w + step_) / scale, up - tall);
        float mast = max(abs(f - 0.5) / scale - 0.0007, up - tall - 0.028 * step(0.62, r.x) * middle);
        if (up < -0.002) continue;
        float3 body = lerp(float3(0.10, 0.018, 0.13), float3(0.018, 0.008, 0.050), k / 2.0) + float3(0.30, 0.06, 0.12) * exp(-up * 40) * (1 - k * 0.35);
        c = lerp(c, body, inside(min(d, mast), Px));
        float2 g = float2((f - 0.5) * 9 / (w * 2), up * 210); float2 i = floor(g), e = abs(frac(g) - 0.5);
        float on = step(0.60, hash(i + n * 13 + k)) * (0.6 + 0.4 * sin(t * 0.2 * hash(i + n) + n)) * step(e.x, 0.32) * step(e.y, 0.30);
        float3 tone = r.y < 0.33 ? float3(0.15, 0.85, 1.0) : r.y < 0.66 ? float3(1.0, 0.62, 0.22) : float3(1.0, 0.25, 0.62);
        c += tone * on * inside(d + 0.0012, Px) * 0.62 * saturate(0.0024 / Px);
        c += float3(1.6, 0.1, 0.12) * exp(-dot(float2((f - 0.5) / scale, up - tall - 0.028), float2((f - 0.5) / scale, up - tall - 0.028)) * 3e5) * step(0.62, r.x) * step(0.3, middle) * (0.5 + 0.5 * sin(t * 1.6 + n));
    }
    return c;
}

/// A palm whose foot is at 0, in its own height. x to the right, y up. Less than 0 is inside.
float palm(float2 p, float seed, float t)
{
    float lean = (hash1(seed) - 0.5) * 0.30, y = saturate(p.y), x = p.x - lean * y * y;
    float trunk = max(abs(x) - lerp(0.024, 0.013, y) - 0.0022 * abs(frac(p.y * 26) - 0.5) - 0.022 * exp(-p.y * 24), max(p.y - 1, -p.y));
    float2 q = p - float2(lean, 1.0); float d = trunk;
    if (dot(q, q) > 0.30) return d;
    [unroll] for (int i = 0; i < 9; i++)
    {
        float a = (i - 4) * 0.40 + 0.18 * (hash1(seed + i * 3.1) - 0.5) + 0.025 * sin(t * 1.1 + i + seed), long_ = 0.40 + 0.08 * hash1(seed + i);
        // It rises from the crown and hangs over at its end.
        float2 to = float2(sin(a), cos(a) * 0.75 + 0.22), n = normalize(to); float2 e = float2(dot(q, n), dot(q, float2(n.y, -n.x)) * sign(n.x + 1e-3)); float u = e.x / long_;
        if (u < 0 || u > 1.05) continue;
        float droop = 0.23 * u * u * (0.35 + abs(sin(a))), off = e.y - droop, comb = 0.55 + 0.45 * abs(frac(u * 15 + (off > 0 ? 0.25 : 0)) * 2 - 1);
        d = min(d, abs(off) - (off > 0 ? 0.062 : 0.030) * sin(min(u * 3.3 + 0.10, 3.14)) * comb * (1 - 0.35 * u) - 0.003);
    }
    return min(d, length(q - float2(0.012, -0.012)) - 0.030);
}

/// The car, seen from behind, low and wide. In metres, with the road at 0.
void car(inout float3 c, float2 p, float px, float t)
{
    float x = abs(p.x); p.y -= 0.004 * sin(t * 9) * sin(t * 1.3);
    float wheel = box(float2(x - 0.74, p.y - 0.20), float2(0.13, 0.20)) - 0.02;
    float lower = box(p - float2(0, 0.40), float2(0.90 - 0.05 * smoothstep(0.35, 0.15, p.y), 0.215)) - 0.035, upper = max(max(x - lerp(0.76, 0.50, saturate((p.y - 0.62) / 0.42)), p.y - 1.055 + 0.05 * x * x), 0.60 - p.y);
    float wing = min(box(p - float2(0, 0.845), float2(0.86, 0.022)) - 0.012, box(float2(x - 0.66, p.y - 0.74), float2(0.026, 0.10)));
    float under = exp(-pow(p.x / 1.05, 2) * 1.4) * exp(-abs(p.y + 0.02) * 9); c *= 1 - 0.85 * inside(length(p * float2(0.95, 6)) - 1.0, px * 14);
    c += float3(0.15, 0.75, 1.0) * under * 0.55; // Light under it.
    c = lerp(c, 0.004, inside(wheel, px));
    float body = min(lower, upper); float3 paint = lerp(float3(0.012, 0.010, 0.028), float3(0.12, 0.028, 0.14), smoothstep(0.30, 0.66, p.y)); paint += float3(1.0, 0.24, 0.50) * 0.55 * exp(-abs(p.y - 0.640) * 46) + float3(0.9, 0.3, 0.6) * 0.20 * smoothstep(0.05, -0.0, abs(upper)) * step(0.60, p.y);
    c = lerp(c, paint, inside(body, px));
    // The window behind with its slats, and the sky in it.
    float glass = max(max(x - lerp(0.66, 0.44, saturate((p.y - 0.66) / 0.36)), p.y - 0.995), 0.675 - p.y); float slat = frac((p.y - 0.675) * 17);
    c = lerp(c, lerp(float3(0.30, 0.05, 0.22), float3(0.90, 0.24, 0.34), saturate((p.y - 0.70) * 3)) * lerp(0.20, 0.85, step(0.45, slat)), inside(glass, px));
    c = lerp(c, float3(0.022, 0.014, 0.040) + float3(0.9, 0.2, 0.5) * 0.10 * smoothstep(0.84, 0.87, p.y), inside(wing, px));
    // Lights along its whole width.
    float lamp = box(float2(x - 0.50, p.y - 0.515), float2(0.325, 0.040)) - 0.010; float cell = step(0.12, frac((x - 0.175) * 6.2));
    c = lerp(c, float3(2.1, 0.10, 0.10) * (0.55 + 0.45 * cell) * (0.8 + 0.4 * smoothstep(0.55, 0.47, p.y)), inside(lamp, px)); c += float3(1.0, 0.05, 0.07) * (exp(-max(lamp, 0) * 9) * 0.38 + exp(-max(lamp, 0) * 2.6) * 0.09);
    float plate = box(p - float2(0, 0.360), float2(0.150, 0.048)) - 0.006; c = lerp(c, float3(0.75, 0.72, 0.60) * (0.75 + 0.25 * step(0.35, frac(p.x * 24))), inside(plate, px));
    float pipe = length(float2(x - 0.42, p.y - 0.205)) - 0.042; c = lerp(c, lerp(float3(0.45, 0.40, 0.52), 0.01, inside(pipe + 0.014, px)), inside(pipe, px));
    c = lerp(c, float3(0.45, 0.42, 0.55) * (0.3 + 0.7 * smoothstep(0.20, 0.27, p.y)), inside(box(p - float2(0, 0.255), float2(0.88, 0.012)), px) * 0.7);
}

float4 Show(Point v) : SV_Target
{
    float t = Time.x, clear = Time.w; Px = Size.w;
    float2 p = place(v.uv); float2 at = p;
    p.y += 0.0008 * sin(t * 7.1) * sin(t * 1.9);
    const float speed = 17; float gone = t * speed;
    float3 c;
    float under = p.y - Sky;
    if (under <= 0) { c = heaven(p, t, true); c = mountains(c, p, t); c = city(c, p, t); }
    else
    {
        // Every point below the horizon lies on the ground: how far away it is, and how far to the side.
        float z = High / max(under, 1e-4) * 0.92, x = p.x * z / 0.92 - bend(min(z, 90)), pz = z * z / (High * 0.92) * Px, wx = z * Px / 0.92;
        float fog = exp(-z * 0.0125), side = abs(x);
        // The ground: a grid of light over dark land, and on the right the sea.
        float2 g = float2(x / 2.2, (z + gone) / 2.2); float2 e = abs(frac(g) - 0.5); float2 w = float2(wx, pz) / 2.2;
        float2 l = saturate((0.5 - e < 0.010 + w * 0.6) ? 1 : 0); float lx = smoothstep(w.x * 1.2 + 0.006, w.x * 0.2, 0.5 - e.x) , lz = smoothstep(w.y * 1.2 + 0.006, w.y * 0.2, 0.5 - e.y);
        lx *= saturate(0.10 / w.x); lz *= saturate(0.10 / w.y);
        float hx = exp(-(0.5 - e.x) * 13) , hz = exp(-(0.5 - e.y) * 13);
        float3 tone = lerp(float3(1.0, 0.10, 0.72), float3(0.35, 0.16, 1.0), smoothstep(4, 40, side));
        c = float3(0.016, 0.006, 0.042) + float3(0.05, 0.008, 0.06) * exp(-side * 0.05);
        c += tone * (saturate(lx + lz) * 0.85 + (hx + hz) * 0.055) * fog;
        // Water at both sides far out shows the sky, broken by waves.
        float sea = smoothstep(15.5, 16.2, side + 0.5 * noise(float2((z + gone) * 0.18, 3)));
        [branch] if (sea > 0)
        {
            float wave = (noise(float2(x * 0.5, (z + gone * 0.35) * 1.3 + t)) - 0.5) + 0.6 * (noise(float2(x * 1.4 + t, (z + gone * 0.35) * 3.1)) - 0.5);
            float3 back = heaven(float2(p.x + wave * 0.02, Sky - under * 0.9 - abs(wave) * 0.05 * saturate(under * 14) - 0.002), t, false);
            c = lerp(c, back * 0.55 + float3(0.02, 0.10, 0.16) * 0.4 + float3(1.0, 0.35, 0.45) * 0.35 * smoothstep(0.30, 0.55, wave) * exp(-abs(p.x) * 2.4), sea);
            c += float3(0.4, 0.9, 1.0) * 0.55 * exp(-pow((side + 0.5 * noise(float2((z + gone) * 0.18, 3)) - 16.0) * 1.8, 2)) * fog;
        }
        // The road, wet from the rain before: it shows the sun and the lamps.
        const float wide = 4.2; float road = smoothstep(wide + wx, wide - wx, side);
        if (road > 0)
        {
            float grain = noise(float2(x * 9, (z + gone) * 2.2)) * 0.5 + noise(float2(x * 31, (z + gone) * 7)) * 0.5, wet = smoothstep(0.32, 0.72, clouds(float2(x * 0.34, (z + gone) * 0.10), 3));
            float3 tar = lerp(float3(0.020, 0.012, 0.036), float3(0.036, 0.022, 0.056), grain);
            float3 back = heaven(float2(p.x + (grain - 0.5) * 0.03, Sky - under * 0.95 - (grain - 0.5) * 0.05), t, false);
            tar += back * lerp(0.05, 0.30, wet) * (0.35 + 0.65 * exp(-under * 4));
            float dash = step(frac((z + gone) / 7.0), 0.45), mid = inside(abs(x) - 0.075, max(wx, 1e-4)) * lerp(dash, 0.45, saturate(pz / 5)), rim = inside(abs(side - wide + 0.32) - 0.065, max(wx, 1e-4));
            tar += (float3(1.25, 0.90, 0.40) * mid + float3(0.20, 0.95, 1.15) * rim) * 0.95 * (0.35 + 0.65 * fog);
            tar += float3(0.20, 0.85, 1.0) * exp(-abs(side - wide + 0.32) * 2.6) * 0.10 * fog;
            c = lerp(c, tar, road);
        }
        c += float3(0.2, 0.9, 1.0) * exp(-abs(side - wide - 0.05) * 9) * 0.20 * fog;
        // Far away all of it goes into the glow over the horizon.
        c = lerp(float3(0.92, 0.17, 0.36), c, saturate(fog * 1.25) * smoothstep(0, 0.012, under));
    }
    float3 horizon = float3(1.0, 0.30, 0.42) * exp(-abs(p.y - Sky) * 62) * 0.55 * exp(-abs(p.x) * 0.9); c += horizon;

    // ---- What comes past: palms, lamps and signs, the farthest first ----
    const float each = 11; const int many = 13;
    float off = frac(gone / each); float number = floor(gone / each);
    [loop] for (int i = many; i >= 0; i--)
    {
        float z = (i + 1 - off) * each; if (z < 2.0) continue;
        float n = number + i, k = 0.92 / z, px = Px / k, fog = exp(-z * 0.0125), near = smoothstep(2.0, 5.0, z) * smoothstep((many + 1) * each, (many - 2) * each, z);
        float2 q = float2((p.x / k) - bend(z), High - (p.y - Sky) / k); // In metres there, y up.
        if (q.y < -0.4 || q.y > 9.5) continue;
        [unroll] for (int s = 0; s < 2; s++)
        {
            float way = s ? 1 : -1, id = n * 2 + s; float2 r = hash2(float2(fmod(n, 512), s + 3));
            float2 a = float2((q.x * way) - 7.6 - 1.6 * r.x, q.y);
            bool lamp = fmod(n, 2) < 1;
            if (lamp && abs(q.x * way - 4.0) < 4.0)
            {
                // A lamp that bows over the road.
                float2 b = float2(q.x * way - 5.3, q.y); float post = max(abs(b.x) - 0.045, max(b.y - 5.4, -b.y)); float arm = max(abs(length(b - float2(-1.1, 5.0)) - 1.1) - 0.040, max(5.0 - b.y, -1.1 - b.x)); float bar = max(abs(b.y - 6.08) - 0.045, abs(b.x + 1.65) - 0.58);
                c = lerp(c, lerp(float3(0.92, 0.17, 0.36) * 0.5, float3(0.010, 0.006, 0.022), saturate(fog * 1.4)), inside(min(post, min(arm, bar)), px) * near);
                float head = box(b - float2(-1.72, 6.0), float2(0.46, 0.028)); float3 tone = s ? float3(0.18, 0.88, 1.0) : float3(1.0, 0.22, 0.72);
                float d = max(head, 0); c += (lerp(tone, 1, 0.6) * inside(head, px) * 1.7 + tone * (exp(-d * 3.6) * 0.30 + exp(-d * 1.1) * 0.050)) * near * fog;
                float2 pool = float2(b.x + 1.9, b.y * 6.0); c += tone * 0.17 * exp(-dot(pool, pool) * 0.42) * near * fog; // Its light on the road.
            }
            if (!lamp && abs(a.x) < 5.5)
            {
                float size = 5.6 + 2.6 * r.y, d = palm(a / size, floor(r.x * 91) + s, t) * size;
                float3 dark = lerp(float3(0.62, 0.10, 0.30), float3(0.010, 0.005, 0.024), saturate(fog * 1.45));
                // The sun behind it lines its edges.
                dark += float3(1.0, 0.22, 0.50) * 0.36 * smoothstep(-0.05, 0.0, d) * exp(-abs(p.x) * 1.4) * fog;
                c = lerp(c, dark, inside(d, px) * near);
            }
            if (fmod(n + s * 5, 9) < 1)
            {
                // A sign of light tubes: an arrow, a drink, or a sun with waves.
                float2 b = float2(q.x * way - 9.2, q.y - 3.6); float kind = fmod(floor((n + s * 5) / 9), 3), d; float3 tone = kind < 1 ? float3(1.0, 0.55, 0.12) : kind < 2 ? float3(0.15, 0.95, 0.85) : float3(1.0, 0.18, 0.62);
                c = lerp(c, float3(0.010, 0.006, 0.022), inside(min(box(b, float2(1.35, 1.15)) - 0.06, max(abs(abs(b.x) - 0.7) - 0.05, max(b.y, -3.6 - b.y))), px) * near);
                b.x *= way;
                if (kind < 1) d = min(seg(b, float2(-0.95, 0), float2(0.95, 0)), min(seg(b, float2(0.95, 0), float2(0.35, 0.55)), seg(b, float2(0.95, 0), float2(0.35, -0.55))));
                else if (kind < 2) d = min(min(seg(b, float2(-0.7, 0.65), float2(0.7, 0.65)), min(seg(b, float2(-0.7, 0.65), float2(0, -0.12)), seg(b, float2(0.7, 0.65), float2(0, -0.12)))), min(seg(b, float2(0, -0.12), float2(0, -0.80)), min(seg(b, float2(-0.42, -0.80), float2(0.42, -0.80)), seg(b, float2(-0.05, 0.25), float2(0.62, 1.0)))));
                else d = min(max(abs(length(b - float2(0, 0.1)) - 0.62), -0.15 - b.y), min(max(abs(b.y + 0.35 - 0.07 * sin(b.x * 8)), abs(b.x) - 1.0), max(abs(b.y + 0.68 - 0.07 * sin(b.x * 8 + 1.5)), abs(b.x) - 0.8)));
                float hum = 0.85 + 0.15 * step(0.08, noise(float2(t * 5, n))); d = max(d - 0.035, 0); c += (lerp(tone, 1, 0.6) * inside(d, px) * 1.6 + tone * (exp(-d * 9) * 0.45 + exp(-d * 2.0) * 0.07)) * hum * near * fog;
                float frame = abs(box(b, float2(1.35, 1.15))) - 0.02; c += float3(0.4, 0.5, 1.0) * (inside(frame, px) + 0.25 * exp(-max(frame, 0) * 8)) * 0.7 * near * fog;
            }
        }
    }
    // The car goes on before us, and wanders a little in its lane.
    {
        const float z = 6.3; float k = 0.92 / z; float2 q = float2(p.x / k - bend(z) - 0.75 - 0.35 * sin(t * 0.16), High - (p.y - Sky) / k);
        if (abs(q.x) < 3.4 && q.y < 2.6 && q.y > -1.6)
        {
            // Its lights on the wet road.
            if (q.y < 0) { float x = abs(q.x); c += float3(1.0, 0.05, 0.07) * 0.50 * exp(-pow((x - 0.52) * 2.6, 2)) * exp(q.y * 1.9) * (0.55 + 0.45 * noise(float2(q.x * 9, q.y * 7 + gone))); }
            car(c, q, Px / k, t);
        }
    }
    // An old screen: fine lines, colours that part at the edges, and glass that darkens there.
    float2 o = v.uv - 0.5; c *= 1 - 0.85 * dot(o, o);
    c *= 1 - 0.055 * (0.5 + 0.5 * sin(v.uv.y * min(Size.y, 1080) * PI * 0.5));
    c = max(c, 0); c = pow(c, 1.42) * 0.92; // Night, with lights in it.
    return shown(c, v.at.xy);
}
