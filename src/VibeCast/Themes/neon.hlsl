// An endless drive along the sea into a sunset of the eighties. The sky, the ground, the sea and the wet road are made here. What stands and drives there are models that
// were built and lit by this same evening ahead of time, see tools/Rooms/road.py; ThemeRoad.cs draws them and RoadTrip.cs knows where they are.
Texture2D<float4> Far : register(t1);    // The far shore, and how solid it is.
Texture2D<float4> Walls : register(t2);  // The light on all models.
Texture2D<float4> Mirror : register(t3); // All models upside down, as the wet road shows them.
Texture2DMS<float4> Many : register(t4);
Texture2D<float4> Whole : register(t4);
Texture2D<float4> Scene : register(t5);
SamplerState Slanted : register(s2);
struct Corner_ { float3 at; uint n, uv, c, m; };
struct Placed { float4 x, y, z, more; };
StructuredBuffer<Corner_> Corners : register(t10);
StructuredBuffer<Placed> All : register(t11);
cbuffer Trip : register(b2) { float4 Car, Eye_, Way, Count_; float4 Lights[80]; float4 Cars[8]; }; // See RoadTrip.Scene.
cbuffer Each : register(b3) { uint First, Base_; float Upside, More_; float4 Part; };

static const float Sky = 0.545, Lens = 0.92; // The horizon, and how much the lens brings near.
static const float Speed = 17, Kerb = 4.55;  // How fast we go, and half as wide as the road is.
static float Px;

float3 light(float3 e) { return (exp2(e * 9.00282) - 1) / 64; } // log2(1 + 64 * 8), as in roadpack.py.

// The road winds in two long waves, one within the other. All that turns comes from here: the road ahead, what stands along it, and which way we look.
static const float2 Winds = float2(0.115, 0.205), Sways = float2(0.088, 0.028), Waves = Winds / Speed; // How fast we pass each wave, how far it turns us, and how long it is.
static float2 Now_, Next_; static float Head, Aim; // Where we are in the waves, which way the road leads here, and where on the screen what is far away stands.
void steer(float t) { float2 w = Winds * t + float2(0, 2); Now_ = sin(w); Next_ = cos(w); Head = dot(Sways, Next_); Aim = -Head * Lens; }
/// How far the road has turned away at that distance. It leads to the far shore in the end, so both turn as one.
float bend(float z) { float2 s, c; sincos(Waves * z, s, c); return dot(Sways / Waves, Now_ * c + Next_ * s - Now_) - Head * z; }

// ---- The sky ----

static const float2 Sun_ = float2(0, 0.372); static const float Big = 0.200;

float3 dusk(float up)
{
    float3 c = lerp(float3(1.30, 0.36, 0.30), float3(0.86, 0.10, 0.40), smoothstep(0.0, 0.15, up)); c = lerp(c, float3(0.30, 0.040, 0.40), smoothstep(0.10, 0.42, up));
    c = lerp(c, float3(0.062, 0.018, 0.20), smoothstep(0.34, 0.76, up)); return lerp(c, float3(0.010, 0.008, 0.052), smoothstep(0.66, 1.12, up));
}

/// Clouds in long banks: how thick, and how much of the light from below gets there.
float2 bank(float2 p, float t)
{
    float2 q = float2(p.x * 1.15 + t * 0.0022, (p.y - Sky) * 6.5); q.y *= 1 + 0.6 * (Sky - p.y); float fold = clouds(q * float2(1.1, 0.8) + 3, 3); q += fold * float2(0.9, 0.35);
    float a = clouds(q, 5), b = clouds(q + float2(-p.x * 0.10, 0.20), 4); return float2(smoothstep(0.42, 0.70, a), saturate(0.5 + (a - b) * 4.5));
}

float3 heaven(float2 p, float t)
{
    float up = (Sky - p.y) / Sky; float3 c = dusk(up);
    c += (stars(p * 46, 0.30, t) * 0.50 + stars(p * 19 + 5, 0.10, t) * 0.85 + falling(p, t, Px)) * smoothstep(0.32, 0.80, up);
    // The sun: yellow above and pink below, and bars that run down over it.
    float2 s = p - Sun_; float r = length(s), y = (s.y + Big) / (2 * Big), one = 11.0 / (2 * Big) * Px;
    float run = (y - 0.32) * 11.0 - t * 0.09, f = frac(run), wide = lerp(0.12, 0.62, saturate((y - 0.32) / 0.55)), bars = y > 0.32 ? saturate((f - wide) / (one * 1.5) + 0.5) + saturate(0.5 - f / (one * 1.5)) : 1;
    float3 sun = lerp(float3(2.05, 1.22, 0.25), float3(1.75, 0.10, 0.36), smoothstep(0.02, 0.92, y)); sun *= 1 + 0.25 * smoothstep(0.75, 1.0, r / Big);
    float2 e = s * float2(0.80, 1.25); float halo = max(length(e) - Big, 0);
    c += float3(1.0, 0.24, 0.34) * (exp(-max(r - Big, 0) * 16) * 0.50 + exp(-max(r - Big, 0) * 5) * 0.30) + float3(0.95, 0.16, 0.42) * exp(-halo * 2.3) * 0.20;
    c = lerp(c, sun, inside(r - Big, Px) * saturate(bars));
    // Banks of clouds before it, lit from below and with bright edges near the sun.
    float2 k = bank(p, t); float band = smoothstep(0.015, 0.10, up) * smoothstep(0.80, 0.34, up), near = exp(-r * r * 5);
    float3 body = lerp(float3(0.135, 0.022, 0.19), float3(1.15, 0.26, 0.34), k.y * (0.45 + 0.55 * near)) + float3(1.3, 0.62, 0.30) * near * pow(k.y, 3) * 0.55; c = lerp(c, body, k.x * band * lerp(0.90, 0.55, near));
    return c;
}
/// The air before what is far away, at that place of the screen.
float3 haze(float x) { return lerp(float3(0.42, 0.075, 0.30), float3(1.05, 0.25, 0.33), exp(-x * x * 2.2)); }
float air(float z) { return exp(-max(z - 8, 0) * 0.0052); }

/// The same as water and wet tar show it: drawn out downwards.
float3 mirrored(float2 p, float t)
{
    float up = max((Sky - p.y) / Sky, 0); float3 c = dusk(up) * 0.8; float y = saturate((p.y - Sun_.y + Big) / (2 * Big)), x = p.x - Aim;
    return c + lerp(float3(2.0, 0.85, 0.34), float3(1.7, 0.20, 0.45), y) * exp(-x * x * 34) * smoothstep(0.02, 0.10, p.y) * 0.95 + float3(1.0, 0.22, 0.36) * exp(-x * x * 5) * 0.20;
}
/// What is around the car, as its paint shows it. d is a direction: right, up, ahead.
float3 around(float3 d, float cover)
{
    float az = atan2(d.x, d.z), ahead = exp(-(az - Head * -1) * (az + Head) * 0.75), up = max(d.y, 0);
    float3 c = dusk(up * 1.15) * lerp(0.26, 0.95, ahead); float2 s = float2(az + Head, d.y - 0.17); c += float3(4.2, 1.9, 0.8) * exp(-dot(s, s) * 26) + float3(1.1, 0.34, 0.26) * exp(-dot(s, s) * 4) * 0.5;
    c = lerp(c, float3(0.10, 0.070, 0.075), cover);
    // Houses and trees at the sides, dark, with lights that run by.
    float along = Way.x * 0.045 - d.z / max(abs(d.x), 0.12) * 0.35, high = 0.10 + 0.30 * noise(float2(along * 1.7, d.x > 0 ? 3 : 9)) * (d.x > 0 ? 0.45 : 1), wall = smoothstep(high + 0.05, high - 0.05, d.y) * smoothstep(0.25, 0.6, abs(d.x));
    c = lerp(c, float3(0.045, 0.022, 0.055) + (d.x > 0 ? float3(0.30, 0.10, 0.12) : float3(0.75, 0.30, 0.42) * smoothstep(0.45, 0.8, noise(float2(along * 6, d.y * 9)))) * 0.8, wall);
    return lerp(c, float3(0.030, 0.020, 0.036) + 0.10 * mirrored(float2(d.x * 0.6, Sky), 0) * ahead, smoothstep(0.02, -0.10, d.y));
}
/// How much a roof over the road keeps the sky away at that distance.
float covered(float z) { return smoothstep(Way.z - 3, Way.z + 3, z) * smoothstep(Way.w + 3, Way.w - 3, z); }

// ---- The ground ----

float4 Show(Point v) : SV_Target
{
    float t = Time.x; Px = Size.w; float2 p = place(v.uv); steer(t); float2 away = float2(p.x - Aim, p.y); // Where we look at what is far away.
    float under = p.y - Sky; float3 c;
    if (under <= 0.0005)
    {
        c = heaven(away, t);
        float2 u = float2(away.x / (0.30 * Lens) * 576.0 / 3072 * 0.62 + 0.5, 0.6247 + (p.y - Sky) / (0.30 * Lens) * 0.62);
        u.x = 1 - abs(1 - abs(u.x)); // Beyond its ends the picture goes on as in a mirror.
        if (all(u > 0) && all(u < 1))
        {
            float4 f = Far.SampleLevel(Clamp, u, 0); float3 l = light(f.rgb); float edge = smoothstep(0, 0.02, u.y), city = smoothstep(0.32, 0.22, abs(u.x - 0.5));
            // Windows go on and off, and the lines of the hills glow more and less.
            l *= lerp(0.55 + 0.9 * smoothstep(0.35, 0.75, noise(float2(u.x * 90, u.y * 30 + t * 0.10))), 0.65 + 0.7 * smoothstep(0.30, 0.70, noise(float2(floor(u.x * 1100), floor(u.y * 190) + t * 0.12))), city);
            float mist = exp(-(Sky - p.y) * 15); c = lerp(c, l * lerp(1.0, 1.1, city) + dusk(0.02) * mist * lerp(0.22, 0.42, city) + float3(0.030, 0.006, 0.055), f.a * edge);
        }
        c += float3(1.0, 0.30, 0.36) * exp(-abs(p.y - Sky) * 48) * 0.42 * exp(-away.x * away.x * 1.3); // Haze over the water.
        return float4(c, 1);
    }
    // How far away the ground is there, and how far to the side.
    float High = Eye_.y, z = High / max(under, 1e-4) * Lens, x = p.x * z / Lens - bend(z) + Eye_.x, wx = z * Px / Lens, wz = z * z / (High * Lens) * Px, along = Way.x + z, side = abs(x), fog = air(z);
    float mile = Way.y + z; mile = mile > 2048 ? mile - 2048 : mile; float cover = covered(z);
    float bay = smoothstep(940, 960, mile) * smoothstep(1452, 1440, mile), marina = smoothstep(1452, 1475, mile) * smoothstep(1735, 1705, mile);
    float fine = saturate(1.3 - wz * 1.4), grain = lerp(0.5, noise(float2(x * 60, along * 13)) * 0.4 + noise(float2(x * 31, along * 6)) * 0.35 + noise(float2(x * 11, along * 4)) * 0.25, fine), broad = clouds(float2(x * 0.42, along * 0.13), 4);
    float3 tar; float wet = 0, rough = 0.5, bright = 1; float3 own = 0;

    [branch] if (side < Kerb)
    {
        // ---- The road, wet from the rain before ----
        wet = smoothstep(0.36, 0.60, broad + 0.09 * smoothstep(3.4, 4.4, side));
        tar = lerp(float3(0.022, 0.017, 0.036), float3(0.075, 0.055, 0.092), grain) * lerp(1, 0.45, wet); float lane = abs(side - 1.85);
        tar *= 1 - 0.30 * exp(-pow((lane - 0.80) * 2.8, 2)); tar *= 1 - 0.18 * exp(-lane * lane * 5); // Darker where tyres run, and where oil drips.
        float seam = min(abs(noise(float2(x * 1.9, along * 0.55)) - 0.5) + abs(noise(float2(x * 5.1, along * 2.3)) - 0.5) * 0.22, 1); tar *= 1 - 0.65 * smoothstep(0.016, 0.004, seam) * fine * (1 - wet);
        float2 mend = float2(floor(along / 23), x > 0 ? 1 : 2); if (hash(mend) > 0.55) { float2 q = float2(frac(along / 23) * 23 - 11, side - 1.9); float d = box(q, float2(3 + 4 * hash(mend + 7), 1.1)); tar = lerp(tar, tar * 0.62, smoothstep(0.05, -0.05, d)); }
        rough = lerp(0.80, 0.06, wet); rough = lerp(rough, 0.5, 0.3 * grain);
        // Lines, worn by all who drive over them.
        float dash = smoothstep(0.0, 0.03 + wz / 9, frac(along / 9)) * smoothstep(0.40, 0.37 - min(wz / 9, 0.3), frac(along / 9)), worn = lerp(1, 0.86 + 0.24 * grain - 0.60 * smoothstep(0.56, 0.72, clouds(float2(x * 9, along * 2.1), 4)), fine);
        float mid = inside(abs(x) - 0.065, max(wx, 1e-4)) * saturate(0.13 / wx) * lerp(dash, 0.40, saturate(wz / 6)), rim = inside(abs(side - 3.80) - 0.060, max(wx, 1e-4)) * saturate(0.12 / wx);
        tar = lerp(tar, float3(0.62, 0.60, 0.56) * lerp(1, 0.6, wet), saturate(mid + rim) * worn * 0.88);
        float2 stud = float2(x, (frac(along / 9 + 0.32) - 0.5) * 9); own += float3(1.3, 0.75, 0.25) * exp(-dot(stud * float2(1, 0.5), stud * float2(1, 0.5)) / (0.0016 + wx * wx * 0.9)) * 0.8; // Studs that throw our light back.
    }
    else if (x < 0 || side < 7.6)
    {
        // ---- Pavement and what is behind it ----
        float walk = smoothstep(7.62, 7.58, side) * (1 - bay * step(x, 0)); float2 slab = float2((side - Kerb) / 1.0, along / 1.5), g = abs(frac(slab) - 0.5); float joint = max(smoothstep(0.5 - 0.02 - wx, 0.5, g.x), smoothstep(0.5 - 0.013 - wz / 1.5, 0.5, g.y)) * saturate(1.2 - wz);
        float3 stone = lerp(0.12, 0.21, grain) * float3(1, 0.94, 0.95) * (0.85 + 0.3 * hash(floor(slab))) * (1 - 0.55 * joint);
        float3 lot = lerp(0.055, 0.105, grain) * float3(1, 0.96, 1.02); float park = smoothstep(0.06 + wz, 0.0, abs(frac(along / 2.9) - 0.5) * 2.9) * smoothstep(7.9, 8.0, side) * smoothstep(11.8, 11.7, side) * saturate(1.1 - wz * 0.6); lot = lerp(lot, 0.45, park * 0.7);
        float3 sand = lerp(float3(0.17, 0.125, 0.09), float3(0.36, 0.27, 0.20), grain * 0.5 + broad * 0.5) * 0.8, green = lerp(float3(0.018, 0.034, 0.016), float3(0.05, 0.085, 0.03), noise(float2(x * 9, along * 4)) * fine + 0.5 * (1 - fine)); sand = lerp(sand, green, smoothstep(0.42, 0.56, clouds(float2(x * 0.21, along * 0.11) + 5, 4)));
        float town = 1 - bay; tar = lerp(sand, lot, town * smoothstep(34, 26, side)); tar = lerp(tar, stone, walk); wet = lerp(0.06, 0.30 * smoothstep(0.42, 0.62, broad), town); rough = 0.6;
        // Over the land lies a net of light, as far as the hills.
        if (x < 0)
        {
            float2 g2 = float2(x + 7.6, along) / 2.4, e2 = 0.5 - abs(frac(g2) - 0.5), w = float2(wx, wz) / 2.4; float2 l = float2(smoothstep(w.x * 1.3 + 0.012, w.x * 0.2 + 0.004, e2.x) * saturate(0.09 / w.x), smoothstep(w.y * 1.3 + 0.012, w.y * 0.2 + 0.004, e2.y) * saturate(0.09 / w.y));
            float2 h = exp(-e2 * 11); float3 tone = lerp(float3(1.0, 0.09, 0.62), float3(0.32, 0.16, 1.0), smoothstep(10, 55, side)); float pulse = 0.75 + 0.5 * exp(-pow(frac((z - t * 9) / 90) * 9 - 1, 2));
            float net = 1 - walk; own += tone * (max(l.x, l.y) * 1.05 + (h.x + h.y) * 0.060) * pulse * net; tar = lerp(tar, float3(0.030, 0.012, 0.055), net * 0.85);
        }
        tar *= float3(0.62, 0.50, 0.80);
        float edge = side - Kerb; if (edge < 0.16) { tar = lerp(0.16, 0.30, grain); bright = lerp(0.55, 1, smoothstep(0.03, 0.10, edge)); wet = 0.12; }
        float3 strip = x < 0 ? float3(0.08, 0.80, 1.0) : float3(1.0, 0.12, 0.55); own += strip * (inside(abs(edge - 0.10) - 0.028, max(wx, 1e-4)) * saturate(0.06 / wx) * 3.0 + exp(-abs(edge - 0.10) * 6) * 0.16); // A strip of light in the kerb. // The kerb: its face lies in the dark.
    }
    else
    {
        // ---- A beach, and the sea with the sky in its waves ----
        float shore = lerp(23, 10.5, marina) + (0.9 * noise(float2(along * 0.11, 3)) + 0.7 * sin(t * 0.6 + along * 0.05)) * (1 - marina), sea = smoothstep(shore, shore + 0.5, side);
        float ripple = noise(float2(x * 1.3, along * 0.9)) * 0.5 + noise(float2(x * 4 + 0.6 * sin(along), along * 1.4)) * 0.3 * fine; tar = lerp(float3(0.13, 0.055, 0.15), float3(0.30, 0.12, 0.25), grain * 0.35 + ripple) * lerp(1, 0.42, smoothstep(shore - 3.2, shore - 0.6, side));
        wet = 0.75 * smoothstep(shore - 3.0, shore - 0.4, side); rough = 0.15;
        [branch] if (sea > 0)
        {
            float s1 = noise(float2(x * 0.36, along * 0.55 + t * 0.7)), s2 = noise(float2(x * 1.5 + t * 0.6, along * 1.9 - t * 0.7)), s3 = clouds(float2(x * 0.06 + t * 0.05, along * 0.16), 3), wave = (s1 - 0.5) * 0.8 + 0.5 * (s2 - 0.5) * saturate(1.2 - wz * 0.4) + (s3 - 0.45);
            float3 water = mirrored(float2(p.x + wave * 0.05, Sky - under * 0.75 - abs(wave) * 0.12 * saturate(under * 10) - 0.002), t) * lerp(0.22, 0.75, exp(-under * 6)) + float3(0.004, 0.018, 0.034);
            water += float3(3.4, 1.7, 0.75) * smoothstep(0.20, 0.52, wave + 0.10 * exp(-away.x * away.x * 30)) * exp(-away.x * away.x * 7) * 0.9;
            float4 m = Mirror.SampleLevel(Clamp, v.uv + float2(wave * 0.012, abs(wave) * 0.03), 2.5); water = lerp(water, m.rgb / max(m.a, 0.01), m.a * 0.55);
            float foam = exp(-pow((side - shore - 0.25) * 2.0, 2)) * smoothstep(0.30, 0.70, noise(float2(x * 3, along * 1.3))) + 0.6 * exp(-pow((side - shore - 2.6 - sin(t * 0.5 + along * 0.08)) * 1.6, 2)) * smoothstep(0.45, 0.75, noise(float2(x * 2, along * 0.9 + 9)));
            water += float3(0.50, 0.32, 0.36) * foam * 0.8 * (1 - marina); own = lerp(own, water, sea); tar *= 1 - sea; wet *= 1 - sea;
        }
    }
    if (side < Kerb) own += (x < 0 ? float3(0.08, 0.80, 1.0) : float3(1.0, 0.12, 0.55)) * (exp((side - Kerb) * 5) * 0.16 + exp((side - Kerb) * 1.3) * 0.05);
    // ---- The light that falls there ----
    float open = 1 - 0.93 * cover; float3 e = float3(0.30, 0.10, 0.34) * open + float3(0.42, 0.10, 0.16) * exp(-away.x * away.x * 5) * smoothstep(4, 60, z) * open + 0.012;
    [loop] for (int i = 0; i < (int)Count_.x; i++) { float3 d = float3(Lights[i * 2].x - x, Lights[i * 2].y, Lights[i * 2].z - z); float q = dot(d, d) + 0.6; e += Lights[i * 2 + 1].rgb * d.y / (q * sqrt(q)) * 2.6; }
    // Our own lamps on the road ahead: two beams that lie on the ground from the front of the car on.
    float ahead = z - 8.4; if (ahead > 0) { float beams = 0; [unroll] for (int b = -1; b <= 1; b += 2) { float w = 0.45 + ahead * 0.13, q = (x - Car.x - b * 0.62 - Car.z * 0.6 * ahead * 0.3) / w; beams += exp(-q * q) / (1 + ahead * 0.12); } e += float3(1.0, 0.86, 0.66) * beams * smoothstep(0, 2.5, ahead) * exp(-ahead * 0.035) * 1.5; own *= 1 + beams; }
    // Under each car it is dark, most of all where it comes close to the road.
    float shade = 1; [loop] for (int j = 0; j < (int)Count_.y; j++) { float2 q = float2(x, z) - Cars[j].xy; float d = box(q, Cars[j].zw - 0.25) - 0.25; shade *= 1 - 0.93 * smoothstep(0.42, -0.30, d); float d1 = box(q + float2(0, 0.9), Cars[j].zw) - 0.1; shade *= 1 - 0.28 * smoothstep(1.3, -0.6, d1); }
    e *= shade * bright; c = tar * e;
    // ---- What the wet ground mirrors ----
    [branch] if (wet > 0.01 || side < Kerb)
    {
        float cosine = High / sqrt(High * High + z * z + x * x), f = lerp(0.03, 1, pow(1 - cosine, 5)); f = max(f, 0.10) * lerp(0.16, 0.92, wet);
        float2 bumps = (float2(noise(float2(x * 7, along * 3.1)), noise(float2(x * 5 + 40, along * 2.3))) - 0.5) * lerp(1.0, 0.35, wet) + (grain - 0.5) * lerp(0.9, 0.12, wet) * fine;
        float stretch = lerp(0.055, 0.012, wet), blur = lerp(3.9, 2.2, wet) + (1 - fine) * 0.6; float2 at = v.uv + bumps * float2(0.010, 0.030) * lerp(0.4, 1, saturate(under * 5)); float4 m = 0; float all_ = 0;
        [unroll] for (int k = -2; k <= 2; k++) { float w = 3 - abs(k); m += Mirror.SampleLevel(Clamp, at + float2(0, k * stretch * saturate(under * 6)), blur) * w; all_ += w; } m /= all_;
        float3 above = mirrored(float2(p.x + bumps.x * 0.05, Sky - under * 0.86 - abs(bumps.y) * 0.05), t) * open + float3(0.12, 0.080, 0.055) * cover;
        c += (above * (1 - m.a) * lerp(0.55, 1, shade) + m.rgb) * f;
    }
    { float2 q = float2(x, z) - Cars[0].xy; float d = max(box(q, Cars[0].zw - float2(0.45, 0.45)), 0); own += float3(0.05, 0.60, 1.0) * (exp(-d * d * 1.5) * 0.34 + exp(-d * 1.4) * 0.08); } // The light under our car.
    c += own * lerp(1, shade, 0.25);
    c = lerp(haze(away.x), c, fog); c += haze(away.x) * exp(-under * 60) * 0.25 * (1 - cover);
    return float4(c, 1);
}

// ---- The models ----

struct Seen { float4 at : SV_Position; float3 p : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; float3 own : TEXCOORD3; float up : SV_ClipDistance0; nointerpolation float4 c : COLOR0; nointerpolation float4 m : COLOR1; nointerpolation float4 more : COLOR2; float3 shade : COLOR3; };

Seen Stand(uint i : SV_VertexID, uint k : SV_InstanceID)
{
    steer(Time.x); Corner_ q = Corners[First + i]; Placed o = All[Base_ + k]; Seen s;
    float3 n = float3((int3(q.n << 24, q.n << 16, q.n << 8)) >> 24) / 127.0; float4 h = float4(q.at, 1);
    float3 p = float3(dot(o.x, h), dot(o.y, h), dot(o.z, h)); s.n = float3(dot(o.x.xyz, n), dot(o.y.xyz, n), dot(o.z.xyz, n)); s.own = q.at;
    s.c = float4(q.c & 255, (q.c >> 8) & 255, (q.c >> 16) & 255, 0) / 255; s.c.rgb *= s.c.rgb; s.c.a = (q.n >> 24) & 255; s.m = float4(q.m & 255, (q.m >> 8) & 255, (q.m >> 16) & 255, (q.m >> 24) * 255.0) / 255; s.shade = s.m.w > 1.5 && s.m.w < 2.5 ? s.c.rgb * 2 : s.m.zzz;
    s.uv = float2(q.uv & 65535, q.uv >> 16) / 65535; s.more = o.more; s.p = p; s.up = p.y + 0.02;
    float3 e = float3(p.x + bend(p.z) - Eye_.x, (Upside > 0.5 ? -p.y : p.y) - Eye_.y, p.z);
    s.at = float4(Lens * e.x * 2 * Size.y * Size.z, (1 - 2 * Sky) * e.z + 2 * Lens * e.y, 0.3, e.z);
    return s;
}

/// The face of a wheel at q, which is 1 at its edge, as an eye sees it that is open for a moment: where spokes were in that time.
float spokes(float2 q, out float relief)
{
    float r = length(q), a = atan2(q.y, q.x), one = 2 * PI / 5, x = (frac(a / one + 0.5) - 0.5) * one, w = lerp(0.40, 0.235, smoothstep(0.2, 1, r)), go = 0.62; // So far it turns meanwhile.
    float part = max(0, min(w, x + go / 2) - max(-w, x - go / 2)) / go, slot = max(0, min(0.05, x + go / 2) - max(-0.05, x - go / 2)) / go * smoothstep(0.35, 0.5, r) * smoothstep(0.92, 0.8, r); relief = part;
    return lerp(1, saturate(part - slot * 1.4), smoothstep(0.24, 0.34, r) * smoothstep(1.0, 0.93, r));
}

float4 Look(Seen s) : SV_Target
{
    steer(Time.x); float here = s.more.x; if (here <= 0) discard; int kind = (int)(s.m.w + 0.5); float3 c, p = s.p; float cover = covered(p.z);
    if (kind == 0) 
    {
        // Houses are dark shapes. What shines stays as it is: windows, signs, and the walls right beside them.
        float3 l = light(Walls.Sample(Slanted, s.uv).rgb); float high = max(l.r, max(l.g, l.b)), low = min(l.r, min(l.g, l.b)), much = max(smoothstep(0.32, 1.1, high), 0.55 * smoothstep(0.70, 0.95, 1 - low / max(high, 1e-3)) * smoothstep(0.12, 0.7, high));
        c = lerp(dot(l, float3(0.3, 0.5, 0.2)) * float3(0.17, 0.060, 0.27) + l * 0.09 + float3(0.006, 0.002, 0.014), l * 1.35, much);
    }
    else if (kind == 1) { c = s.c.rgb * 48; if (s.c.a > 1.5 && s.more.z > 0) c = max(c.r, max(c.g, c.b)) * rgb((uint)s.more.z); else if (s.c.a > 0.5) c *= 0.62 + 1.9 * Car.y; }
    else if (kind == 2)
    {
        // Leaves and stems: the lamps of the street reach them too.
        c = s.shade * float3(0.55, 0.30, 0.85) * (0.55 + 0.9 * noise(float2(s.own.x * 3 + s.own.y * 2.3, s.own.z * 6))); float3 n = normalize(s.n); [loop] for (int i = 0; i < (int)min(Count_.x, 16); i++) { float3 d = Lights[i * 2].xyz - p; float q = dot(d, d) + 2; c += Lights[i * 2 + 1].rgb * float3(0.075, 0.060, 0.085) * (0.35 + 0.65 * abs(dot(n, d)) / sqrt(q)) / q; }
    }
    else
    {
        float3 e = float3(Eye_.x - p.x, Eye_.y - p.y, -p.z), n = normalize(s.n); e = normalize(e); if (dot(n, e) < 0) n = -n;
        float3 base = s.c.rgb; float rough = s.m.x, metal = s.m.y, open = s.shade.x, special = s.c.a, coat = 0;
        if (special == 1) { uint w = (uint)s.more.z; if (w > 0) base = rgb(w) * float3(0.30, 0.22, 0.38); coat = 1; }
        if (special == 4)
        {
            // Spokes, and behind them the brake with its clamp, which stands still.
            float2 q = s.own.yz / 0.207; float relief, on = spokes(q, relief), r = length(q), a = atan2(q.y, q.x) + s.more.y; float2 fixed_ = float2(cos(a), sin(a)) * r;
            float3 disc = lerp(float3(0.012, 0.012, 0.014), float3(0.16, 0.155, 0.16) * (0.8 + 0.2 * sin(r * 160)), smoothstep(0.80, 0.78, r) * smoothstep(0.30, 0.34, r)); disc = lerp(disc, float3(0.55, 0.035, 0.03), smoothstep(0.24, 0.20, abs(fixed_.y + 0.05)) * smoothstep(0.40, 0.46, -fixed_.x * (s.own.x < 0 ? 1 : -1)) * smoothstep(0.90, 0.86, r));
            float bolts = smoothstep(0.035, 0.02, abs(r - 0.17)) * 0.35, cap = smoothstep(0.115, 0.10, r); base = lerp(disc, float3(0.80, 0.80, 0.84) * (1 - bolts) * lerp(1, 0.25, cap), on); metal = on * 0.55; rough = lerp(0.6, 0.30, on); open = lerp(0.40, 1, on);
            n = normalize(n + float3(0, 1, 0) * q.y * 0.10 * on);
        }
        // Light from the sky, from the road, and from every lamp that is near.
        float3 up = lerp(float3(0.10, 0.045, 0.080), float3(0.22, 0.105, 0.24), n.y * 0.5 + 0.5) + float3(0.55, 0.20, 0.12) * saturate(n.z * 0.8 + 0.1) * exp(-Head * Head * 8); up *= 1 - 0.85 * cover;
        float3 round = up * open, shine = 0, view = reflect(-e, n); float tight = lerp(900, 14, sqrt(rough));
        [loop] for (int i = 0; i < (int)Count_.x; i++)
        {
            float3 d = Lights[i * 2].xyz - p; float q = dot(d, d) + 0.5; d /= sqrt(q); float3 l = Lights[i * 2 + 1].rgb; round += l * (saturate(dot(n, d)) * 0.8 + 0.05) / q * open;
            float h = saturate(dot(view, d)); shine += l * pow(h, tight * 0.22) * (tight * 0.22 + 2) * 0.010 / (1 + q * 0.03) * open;
        }
        float f0 = lerp(0.04, 1, metal), f = 1 - saturate(dot(n, e)); f *= f * f * f * f; float3 tone = lerp(0.04, base, metal), F = tone + (1 - tone) * f * (1 - rough * 0.8);
        float3 m = around(view, cover) * lerp(1, 0.5, rough) * lerp(0.35, 1, open);
        c = base * (1 - metal) * round + (m * lerp(1, 0.35, rough) + shine) * F;
        if (coat > 0) { float g = 0.045 + 0.75 * f; c = c * (1 - g) + (m + shine * 2) * g * lerp(0.4, 1, open); }
        if (special == 2) c = around(view, cover) * (0.05 + 0.85 * f) + shine * 0.3;
    }
    float2 q = float2(p.x + bend(p.z) - Eye_.x, 0) / max(p.z, 0.5) * Lens; float fog = air(p.z);
    c = lerp(haze(q.x - Aim) * lerp(0.85, 0.55, saturate(p.y / 40)), c, kind == 1 ? sqrt(fog) : fog);
    return float4(c * here, here);
}

// ---- As a camera sees it ----

/// All samples of a pixel become one. Bright ones count less, so that the edge of a neon tube stays smooth.
float4 Gather(Point v) : SV_Target
{
    float3 s = 0; float w = 0; int n = (int)Part.x == 0 ? 4 : (int)Part.x; [loop] for (int i = 0; i < n; i++) { float3 c = max(Many.Load(int2(v.at.xy), i).rgb, 0); float k = 1 / (1 + max(c.r, max(c.g, c.b))); s += c * k; w += k; }
    return float4(s / w, 1);
}
float4 Down(Point v) : SV_Target
{
    float3 s = 0; float w = 0; static const float2 at[5] = { float2(0, 0), float2(-1, -1), float2(1, -1), float2(-1, 1), float2(1, 1) };
    for (int i = 0; i < 5; i++) { float3 c = Scene.SampleLevel(Clamp, v.uv + at[i] * Part.xy, 0).rgb; float k = i == 0 ? 4 : 1; if (Upside < 0.5) { c = max(c - 0.55, 0); k /= 1 + 0.4 * max(c.r, max(c.g, c.b)); } s += c * k; w += k; }
    return float4(min(s / w, 40), 1);
}
float4 Up(Point v) : SV_Target
{
    float3 s = 0; for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) s += Scene.SampleLevel(Clamp, v.uv + float2(x, y) * Part.xy, 0).rgb * (2 - abs(x)) * (2 - abs(y));
    return float4(s / 16 * 0.80, 1);
}
float4 Finish(Point v) : SV_Target
{
    steer(Time.x); Px = Size.w; float2 p = place(v.uv); float3 c = Whole.SampleLevel(Clamp, v.uv, 0).rgb + Scene.SampleLevel(Clamp, v.uv, 0).rgb * 0.085;
    float2 s = p - Sun_ - float2(Aim, 0); c += float3(1.0, 0.36, 0.28) * exp(-dot(s, s) * 3.0) * 0.035 * (1 - Car.w); // What a lens does with such a sun.
    float2 o = v.uv - 0.5; c *= 1 - 0.75 * dot(o, o);
    float line_ = exp(-s.y * s.y * 2600) * exp(-abs(s.x) * 2.4); c += float3(1.0, 0.45, 0.50) * line_ * 0.05 * (1 - Car.w);
    c *= 1 - 0.045 * (0.5 + 0.5 * sin(v.uv.y * min(Size.y, 1080) * PI * 0.5)); // An old screen: fine lines, darker at its edges.
    c = pow(max(c, 0), 1.36) * 1.04;
    return shown(c, v.at.xy);
}
