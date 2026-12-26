// An endless drive along the sea into a sunset of the eighties. The road is real perspective, and moves. The car, the palms, lamps and signs, and the far shore with its
// city were built and lit by this same sunset ahead of time, see tools/Rooms.
Texture2D<float4> Far : register(t1);   // The far shore, and how solid it is.
Texture2D<float4> Side : register(t2);  // What stands along the road: three palms and a lamp, and below them three signs.
Texture2D<float4> Small : register(t3); // The same, a quarter as large, for what is far away.
Texture2D<float4> Car : register(t4);

static const float Sky = 0.555, High = 1.15, Lens = 0.92; // The horizon, how high the camera is over the road in metres, and how much it brings near.
static const float Road = 4.2, Speed = 17;                // Half as wide as the road is, and how fast we go.
static float Px;

float3 light(float3 e) { return (exp2(e * 9.00282) - 1) / 64; } // log2(1 + 64 * 8), as in kit.py.
// The road winds in two long waves, one within the other. All that turns comes from here: the road ahead, what stands along it, and which way we look.
static const float2 Winds = float2(0.115, 0.205), Sways = float2(0.088, 0.028), Waves = Winds / Speed; // How fast we pass each wave, how far it turns us, and how long it is.
static float2 Now_, Next_; static float Head, Aim; // Where we are in the waves, which way the road leads here, and where on the screen what is far away stands.
void steer(float t) { float2 w = Winds * t + float2(0, 2); Now_ = sin(w); Next_ = cos(w); Head = dot(Sways, Next_); Aim = -Head * Lens; }
/// How far the road has turned away at that distance, and how much more it does with each metre. It leads to the far shore in the end, so both turn as one.
float2 winding(float z) { float2 s, c; sincos(Waves * z, s, c); return float2(dot(Sways / Waves, Now_ * c + Next_ * s - Now_) - Head * z, dot(Sways, Next_ * c - Now_ * s) - Head); }
float bend(float z) { return winding(z).x; }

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
    float run = (y - 0.40) * 11.0 - t * 0.09, f = frac(run), wide = lerp(0.05, 0.60, saturate((y - 0.40) / 0.60)), bars = y > 0.40 ? saturate((f - wide) / (one * 1.5) + 0.5) + saturate(0.5 - f / (one * 1.5)) : 1;
    float3 sun = lerp(float3(2.05, 1.22, 0.25), float3(1.75, 0.10, 0.36), smoothstep(0.02, 0.92, y)); sun *= 1 + 0.25 * smoothstep(0.75, 1.0, r / Big);
    float2 e = s * float2(0.80, 1.25); float halo = max(length(e) - Big, 0);
    c += float3(1.0, 0.24, 0.34) * (exp(-max(r - Big, 0) * 16) * 0.50 + exp(-max(r - Big, 0) * 5) * 0.30) + float3(0.95, 0.16, 0.42) * exp(-halo * 2.3) * 0.20;
    c = lerp(c, sun, inside(r - Big, Px) * saturate(bars));
    // Banks of clouds before it, lit from below and with bright edges near the sun.
    float2 k = bank(p, t); float band = smoothstep(0.015, 0.10, up) * smoothstep(0.80, 0.34, up), near = exp(-r * r * 5);
    float3 body = lerp(float3(0.135, 0.022, 0.19), float3(1.15, 0.26, 0.34), k.y * (0.45 + 0.55 * near)) + float3(1.3, 0.62, 0.30) * near * pow(k.y, 3) * 0.55; c = lerp(c, body, k.x * band * lerp(0.90, 0.55, near));
    return c;
}
/// The same as water and wet tar show it: drawn out downwards.
float3 mirrored(float2 p, float t)
{
    float up = max((Sky - p.y) / Sky, 0); float3 c = dusk(up) * 0.8; float y = saturate((p.y - Sun_.y + Big) / (2 * Big)), x = p.x - Aim;
    return c + lerp(float3(2.0, 0.85, 0.34), float3(1.7, 0.20, 0.45), y) * exp(-x * x * 34) * smoothstep(0.02, 0.10, p.y) * 0.95 + float3(1.0, 0.22, 0.36) * exp(-x * x * 5) * 0.20;
}

// ---- What stands there ----

/// Looks into the picture of what stands along the road. The field is where it starts, and how large it is, in parts of the picture; u goes from 0 to 1 in it.
float4 standing(float4 field, float2 u, float across)
{
    if (any(u < 0.002) || any(u > 0.998)) return 0;
    float2 at = field.xy + u * field.zw; float dots = across * field.z * 3072; // So many dots of the picture lie in a pixel.
    float2 o = 0.25 * across * float2(field.z, field.z * 3072 / 2048); float4 c = 0;
    [branch] if (dots < 2.2) c = Side.SampleLevel(Clamp, at + float2(o.x, o.y * 0.4), 0) + Side.SampleLevel(Clamp, at + float2(-o.x, -o.y * 0.4), 0) + Side.SampleLevel(Clamp, at + float2(-o.x * 0.4, o.y), 0) + Side.SampleLevel(Clamp, at + float2(o.x * 0.4, -o.y), 0);
    else c = Small.SampleLevel(Clamp, at + float2(o.x, o.y * 0.4), 0) + Small.SampleLevel(Clamp, at + float2(-o.x, -o.y * 0.4), 0) + Small.SampleLevel(Clamp, at + float2(-o.x * 0.4, o.y), 0) + Small.SampleLevel(Clamp, at + float2(o.x * 0.4, -o.y), 0);
    c *= 0.25; return float4(light(c.rgb), smoothstep(0.03, 0.97, c.a));
}

/// The car at q, in metres, with the road at 0: its light, and how solid it is.
float4 car(float2 q) { float2 u = float2(0.4940 + 0.3112 * q.x, 0.7630 - 0.5190 * q.y); if (any(u < 0.01) || any(u > 0.99)) return 0; float4 c = Car.SampleLevel(Clamp, u, 0); return float4(light(c.rgb), smoothstep(0.04, 0.96, c.a)); }

float4 Show(Point v) : SV_Target
{
    float t = Time.x; Px = Size.w; float2 p = place(v.uv); steer(t); float2 away = float2(p.x - Aim, p.y); // Where we look at what is far away.
    float gone = t * Speed, under = p.y - Sky; float3 c;

    // ---- Sky, and the far shore ----
    if (under <= 0.0005)
    {
        c = heaven(away, t);
        float2 u = float2(away.x / (0.30 * Lens) * 576.0 / 3072 * 0.62 + 0.5, 0.6247 + (p.y - Sky) / (0.30 * Lens) * 0.62);
        u.x = 1 - abs(1 - abs(u.x)); // Beyond its ends the picture goes on as in a mirror.
        if (all(u > 0) && all(u < 1))
        {
            float2 o = float2(Px / (0.30 * Lens) * 0.62 * 576 / 3072, Px / (0.30 * Lens) * 0.62) * 0.25;
            float4 f = (Far.SampleLevel(Clamp, u + float2(o.x, o.y * 0.4), 0) + Far.SampleLevel(Clamp, u + float2(-o.x, -o.y * 0.4), 0) + Far.SampleLevel(Clamp, u + float2(-o.x * 0.4, o.y), 0) + Far.SampleLevel(Clamp, u + float2(o.x * 0.4, -o.y), 0)) * 0.25;
            float3 l = light(f.rgb); float edge = smoothstep(0, 0.02, u.y), city = smoothstep(0.32, 0.22, abs(u.x - 0.5));
            // Windows go on and off, and the lines of the hills glow more and less. Nothing runs sideways there: only the road turns them.
            l *= lerp(0.55 + 0.9 * smoothstep(0.35, 0.75, noise(float2(u.x * 90, u.y * 30 + t * 0.10))), 0.65 + 0.7 * smoothstep(0.30, 0.70, noise(float2(floor(u.x * 1100), floor(u.y * 190) + t * 0.12))), city);
            float haze = exp(-(Sky - p.y) * 15); c = lerp(c, l * lerp(0.80, 1.0, city) + dusk(0.02) * haze * lerp(0.22, 0.42, city) + float3(0.030, 0.006, 0.055), f.a * edge);
        }
    }
    else
    {
        // ---- The ground: how far away it is there, and how far to the side ----
        float z = High / max(under, 1e-4) * Lens, x = p.x * z / Lens - bend(z), wx = z * Px / Lens, wz = z * z / (High * Lens) * Px, along = z + gone, side = abs(x), fog = exp(-z * 0.0115), far = saturate(fog * 1.7);
        float3 back = 0;
        [branch] if (x > 0)
        {
            // At the right a beach, and the sea with the sky in its waves.
            float shore = 12.2 + 0.9 * noise(float2(along * 0.11, 3)) + 0.5 * sin(t * 0.7 + along * 0.05), sea = smoothstep(shore, shore + 0.5, side);
            float grain = noise(float2(x * 7, along * 5)) * 0.5 + noise(float2(x * 1.3, along * 0.9)) * 0.5; c = lerp(float3(0.060, 0.024, 0.075), float3(0.155, 0.058, 0.125), grain) * (0.75 + 0.5 * smoothstep(shore - 3, shore, side)) + float3(0.10, 0.014, 0.05) * exp(-abs(side - 6) * 0.5);
            c = lerp(c, mirrored(float2(p.x, Sky - under * 0.7), t) * 0.22, smoothstep(shore - 1.4, shore, side) * 0.8); // Wet sand.
            float s1 = noise(float2(x * 0.42, along * 0.10 * 6 + t * 0.9 + gone * -0.0)), s2 = noise(float2(x * 1.7 + t * 0.6, along * 2.1 - t * 0.8)), wave = (s1 - 0.5) + 0.55 * (s2 - 0.5) * saturate(1.2 - wz * 0.4);
            float3 water = mirrored(float2(p.x + wave * 0.05, Sky - under * 0.75 - abs(wave) * 0.10 * saturate(under * 10) - 0.002), t) * lerp(0.30, 0.85, exp(-under * 5)) + float3(0.004, 0.020, 0.042);
            water += float3(1.6, 0.62, 0.42) * smoothstep(0.24, 0.48, wave) * exp(-away.x * away.x * 3.2) * 0.75 + float3(0.35, 0.10, 0.30) * smoothstep(0.18, 0.40, wave) * 0.25; c = lerp(c, water, sea);
            float foam = exp(-pow((side - shore - 0.25) * 2.0, 2)) * smoothstep(0.30, 0.70, noise(float2(x * 3, along * 1.3))) + 0.6 * exp(-pow((side - shore - 2.6 - sin(t * 0.5 + along * 0.08)) * 1.6, 2)) * smoothstep(0.45, 0.75, noise(float2(x * 2, along * 0.9 + 9))); c += float3(0.60, 0.42, 0.75) * foam * 0.55 * fog;
        }
        else
        {
            // At the left the land, over which a net of light lies as far as the hills.
            float2 g = float2(x / 2.4, along / 2.4), e = 0.5 - abs(frac(g) - 0.5), w = float2(wx, wz) / 2.4; float2 l = float2(smoothstep(w.x * 1.3 + 0.010, w.x * 0.2 + 0.003, e.x) * saturate(0.09 / w.x), smoothstep(w.y * 1.3 + 0.010, w.y * 0.2 + 0.003, e.y) * saturate(0.09 / w.y));
            float2 h = exp(-e * 11); float3 tone = lerp(float3(1.0, 0.09, 0.62), float3(0.32, 0.16, 1.0), smoothstep(6, 50, side)); float pulse = 0.75 + 0.5 * exp(-pow(frac((z - t * 9) / 90) * 9 - 1, 2));
            c = float3(0.014, 0.006, 0.040) + float3(0.040, 0.008, 0.060) * noise(float2(x * 0.7, along * 0.7)); c += tone * (max(l.x, l.y) * 0.95 + (h.x + h.y) * 0.060) * pulse * smoothstep(Road + 0.6, Road + 2.2, side) * fog;
        }
        // ---- The road, wet from the rain before ----
        float road = smoothstep(Road + 0.35 + wx, Road + 0.35 - wx, side);
        [branch] if (road > 0)
        {
            float fine = saturate(1.3 - wz * 1.4), grain = lerp(0.5, noise(float2(x * 34, along * 26)) * 0.6 + noise(float2(x * 13, along * 9)) * 0.4, fine), patch_ = clouds(float2(x * 0.42, along * 0.13), 4), wet = smoothstep(0.42, 0.62, patch_);
            float3 tar = lerp(float3(0.011, 0.008, 0.022), float3(0.050, 0.032, 0.066), grain) * lerp(1.15, 0.45, wet); tar *= 1 - 0.30 * exp(-pow((abs(side - 1.9) - 0.75) * 2.6, 2)); // Darker where tyres run.
            float crack = abs(noise(float2(x * 1.9, along * 0.55)) - 0.5) + abs(noise(float2(x * 5.1, along * 2.3)) - 0.5) * 0.22; tar *= 1 - 0.6 * smoothstep(0.018, 0.004, crack) * fine * (1 - wet);
            float shake = (grain - 0.5) * lerp(0.085, 0.010, wet) + 0.006 * (noise(float2(x * 2.2, along * 1.1 + t)) - 0.5); back = mirrored(float2(p.x + shake, Sky - under * 0.86 - abs(shake) * 0.5), t);
            tar += back * lerp(0.045, 0.40, wet) * lerp(0.30, 1.0, exp(-under * 4.5));
            float line_ = 0;
            { float dash = smoothstep(0.0, 0.03 + wz / 9, frac(along / 9)) * smoothstep(0.40, 0.37 - min(wz / 9, 0.3), frac(along / 9)); float mid = inside(abs(x) - 0.075, max(wx, 1e-4)) * saturate(0.16 / wx) * lerp(dash, 0.40, saturate(wz / 6)); float rim = inside(abs(side - Road + 0.28) - 0.060, max(wx, 1e-4)) * saturate(0.13 / wx); float worn = lerp(1, 0.78 + 0.30 * noise(float2(x * 90, along * 60)) - 0.25 * smoothstep(0.60, 0.75, clouds(float2(x * 9, along * 2.1), 4)), fine); tar = lerp(tar, float3(0.72, 0.50, 0.44), mid * worn * 0.9); tar = lerp(tar, float3(0.62, 0.52, 0.66), rim * worn * 0.85); }
            // Studs between the lanes that throw our light back.
            float2 stud = float2(x, (frac(along / 9 + 0.32) - 0.5) * 9); tar += float3(1.3, 0.60, 0.20) * exp(-dot(stud * float2(1, 0.5), stud * float2(1, 0.5)) / (0.0030 + wx * wx * 1.2)) * 0.9 * fog;
            tar += float3(0.36, 0.32, 0.42) * exp(-pow(x * 0.36, 2)) * exp(-pow((z - 5.2) * 0.34, 2)) * 0.050; // Our own lamps.
            c = lerp(c, tar, road);
        }
        // A strip of light in the kerb at the left, and what it throws on the road.
        if (x < 0) { float k = side - Road - 0.45; c = lerp(c, float3(0.030, 0.014, 0.050), inside(abs(k) - 0.12, wx)); c += float3(0.08, 0.80, 1.0) * (inside(abs(k + 0.10) - 0.022, max(wx, 1e-4)) * saturate(0.05 / wx) * 2.2 + exp(-abs(k + 0.10) * 7) * 0.22 + exp(-abs(k + 0.10) * 1.5) * 0.050) * fog; }
        c = lerp(lerp(float3(1.05, 0.24, 0.34), dusk(0.0), 0.5) * (0.65 + 0.5 * exp(-away.x * away.x * 3)), c, far * smoothstep(0, 0.010, under));
    }
    c += float3(1.0, 0.30, 0.36) * exp(-abs(p.y - Sky) * 48) * 0.42 * exp(-away.x * away.x * 1.3); // Haze over the water.

    // ---- What comes past, the farthest first ----
    const float each = 13; const int many = 13; float off = frac(gone / each), number = floor(gone / each);
    [loop] for (int i = many; i >= 0; i--)
    {
        float z0 = (i + 1 - off) * each;
        [unroll] for (int s = 0; s < 2; s++)
        {
            float n = number + i, id = fmod(n, 510); float2 r = hash2(float2(id, s + 3)); int kind = (int)fmod(id + s * 3, 6); float way = s ? 1 : -1; // Lamps, palms, and now and then a sign at the left.
            bool lamp = kind % 2 == 0, sign_ = !s && kind == 3; float z = z0 - (lamp ? 0 : 5 * r.x); if (z < 1.6) continue;
            float k = Lens / z, px = Px / k, fog = exp(-z * 0.0115), here = smoothstep(1.6, 3.6, z) * smoothstep((many + 1) * each, (many - 3) * each, z);
            float2 q = float2(p.x / k - bend(z), High - (p.y - Sky) / k); if (q.y < -4 || q.y > 14) continue; // In metres there, up is more.
            float4 f; float3 air = lerp(dusk(0.02) * 0.62, 0, saturate(fog * 1.55)), tone = s ? float3(1.0, 0.16, 0.52) : float3(0.12, 0.72, 1.0);
            if (lamp)
            {
                float2 a = float2((q.x - way * 6.3) * way, q.y); f = standing(float4(0.75, 0, 0.25, 0.5), float2((a.x + 1.3) / 6.0 + 0.5, 1 - (a.y + 0.2) / 8.0), px / 6.0);
                c = lerp(c, f.rgb * lerp(1, tone * 1.5, 0.7) + air, f.a * here);
                float2 b = float2(abs(a.x + 2.55) - 0.45, a.y - 6.53); b.x = max(b.x, 0); float d = length(b); c += tone * (exp(-d * 4.5) * 0.55 + exp(-d * 1.15) * 0.085) * here * lerp(0.6, 1, fog); c += tone * 0.030 * smoothstep(6.5, 0, a.y) * step(a.y, 6.5) * step(0, a.y) * exp(-pow((a.x + 2.55) / (0.5 + (6.5 - a.y) * 0.34), 2) * 1.6) * here * fog; // The light that falls from it.
                if (under > 0) { float2 g = float2(a.x + 2.55, a.y * z * 0.55); c += tone * (0.16 * exp(-dot(g, g) * 0.16) + 0.20 * exp(-g.x * g.x * 5) * exp(a.y * 0.9) * step(a.y, 0.1) * (0.5 + 0.8 * noise(float2(q.x * 7, a.y * 9 + gone * 0.7)))) * here * fog; }
            }
            else if (sign_)
            {
                int w = (int)fmod(floor((number + i) / 6), 3); float2 a = float2(q.x + 11.0, q.y); f = standing(float4(w / 3.0, 0.5, 1 / 3.0, 0.5), float2((a.x - (w == 0 ? 0.2 : 0)) / 7.0 + 0.5, 1 - a.y / 7.0), px / 7.0);
                float hum = 0.90 + 0.10 * step(0.10, noise(float2(t * 6, id))); c = lerp(c, f.rgb * hum * 1.5 + air, f.a * here); float3 shine = w == 0 ? float3(1.0, 0.14, 0.45) : w == 1 ? float3(0.45, 0.45, 0.80) : float3(1.0, 0.30, 0.32);
                float d = max(box(a - float2(0, 4.6), float2(1.7, 0.8)), 0); c += shine * (exp(-d * 1.8) * 0.16 + exp(-d * 0.55) * 0.045) * here * fog; if (under > 0) c += shine * 0.16 * exp(-pow(a.x * 0.45, 2)) * exp(a.y * 0.9) * step(a.y, 0) * here * fog;
            }
            else
            {
                int w = (int)(r.y * 2.99); float grown = 0.86 + 0.34 * r.x, mid = w == 0 ? 0.45 : w == 1 ? -0.30 : 0.75, flip = r.x > 0.5 ? 1 : -1; float2 a = float2((q.x - way * (8.0 + 1.6 * r.y)) * flip, q.y) / grown;
                a.x += 0.012 * sin(t * 0.9 + id) * a.y * a.y * 0.10; f = standing(float4(w * 0.25, 0, 0.25, 0.5), float2((a.x - mid) / 9.0 + 0.5, 1 - a.y / 12.0), px / grown / 9.0);
                c = lerp(c, f.rgb * 1.3 + tone * f.rgb * 1.4 + air, f.a * here); if (under > 0) c *= 1 - 0.35 * exp(-a.x * a.x * 6) * exp(-a.y * a.y * 40) * here;
            }
        }
    }

    // ---- The rail at the right: a band of steel on posts, exactly where the eye meets it ----
    [branch] if (under > 0)
    {
        const float X = 5.55; float z = bend(160) > 0 ? 0 : 160; float2 b; [unroll] for (int k = 0; k < 5; k++) { b = winding(z); z = clamp(z - (X + b.x - p.x * z / Lens) / min(b.y - p.x / Lens, -0.002), 0, 400); } // From the side where the nearest place is met first.
        b = winding(z);
        float y = High - under * z / Lens, px = z * Px / Lens; [branch] if (y > -0.05 && y < 0.95 && z < 160 && z > 0.5 && abs(X + b.x - p.x * z / Lens) < 0.15)
        {
            float along = z + gone, wide = px / max(p.x / Lens - b.y, 0.01), fog = exp(-z * 0.0115), post = smoothstep(0.075 + wide, 0.075, abs(frac(along / 3) - 0.5) * 3) * saturate(0.15 / wide) * step(y, 0.74) * step(0, y), band = inside(abs(y - 0.62) - 0.155, px), wave = sin((y - 0.465) / 0.31 * 4 * PI + 1.57);
            float3 steel = lerp(float3(0.035, 0.020, 0.060), float3(0.34, 0.10, 0.22), 0.5 + 0.5 * wave) + float3(1.2, 0.42, 0.40) * pow(saturate(wave), 6) * 0.35 + float3(0.9, 0.28, 0.40) * exp(-abs(y - 0.775) * 70) * 0.6; steel *= 0.8 + 0.3 * noise(float2(along * 0.6, y * 9));
            // The colours of the lamps run along it as we go by.
            float run = abs(frac((along) / (2 * each)) - 0.5) * 2 * each; steel += float3(1.0, 0.16, 0.52) * exp(-pow(run * 0.30, 2)) * 0.22 * (0.6 + 0.4 * wave);
            float3 air = lerp(dusk(0.0) * 0.55, 0, saturate(fog * 1.6)); c = lerp(c, float3(0.020, 0.012, 0.034) + air, post * 0.95); c = lerp(c, steel * saturate(fog * 1.4) + air, band);
            float2 eye = float2((frac(along / 6) - 0.5) * 6, y - 0.62); c += float3(1.3, 0.50, 0.12) * exp(-(eye.x * eye.x * 9 + eye.y * eye.y * 900) / (1 + px * px * 900)) * 0.8 * fog;
        }
    }

    // ---- The car goes on before us, and wanders a little in its lane ----
    {
        const float z = 6.3; float k = Lens / z; float2 q = float2(p.x / k - bend(z) - 0.95 - 0.32 * sin(t * 0.16), High - (p.y - Sky) / k); q.y -= 0.005 * sin(t * 8.3) * sin(t * 1.3);
        [branch] if (abs(q.x) < 4 && q.y < 2.6 && q.y > -2.2)
        {
            // Its shadow, the light under it, and its lamps in the wet road.
            float2 g = float2(q.x / 1.02, (q.y + 0.015) / 0.13); float ground = smoothstep(0.02, -0.08, q.y); c *= 1 - 0.90 * smoothstep(1.25, 0.55, length(g)) * smoothstep(0.35, 0.1, q.y);
            float d = max(box(q - float2(0, 0.02), float2(0.74, 0.01)), 0); c += float3(0.05, 0.60, 1.0) * (exp(-d * 6.5) * 0.42 + exp(-d * 2.2) * 0.075) * smoothstep(0.25, 0.0, q.y);
            if (q.y < 0.05)
            {
                // Its lamps, drawn out into broken columns, and the dark of its body between them and us.
                float rough = noise(float2(q.x * 5, q.y * 2.2 + gone * 0.5)), fine = noise(float2(q.x * 13, q.y * 11 + gone * 1.7)), x = abs(q.x + (fine - 0.5) * 0.10), soft = 0.05 + 0.10 * -q.y;
                float in_ = smoothstep(0.20 - soft, 0.20 + soft, x) * smoothstep(0.82 + soft, 0.82 - soft, x); c *= 1 - 0.45 * smoothstep(1.05, 0.75, abs(q.x)) * exp(q.y * 1.4) * ground;
                c += float3(1.0, 0.045, 0.060) * in_ * ground * (0.62 * exp(-pow((q.y + 0.46) / 0.30, 2)) + 0.22 * exp(q.y * 1.5)) * (0.25 + 1.0 * smoothstep(0.25, 0.75, rough)) * (0.7 + 0.6 * fine);
            }
            float4 f = car(q); c = lerp(c, f.rgb * 1.35, f.a); float2 l = float2(max(abs(abs(q.x) - 0.515) - 0.30, 0), max(abs(q.y - 0.56) - 0.07, 0)); float a = length(l); c += float3(1.0, 0.040, 0.050) * (exp(-a * 13) * 0.16 + exp(-a * 3.2) * 0.060) * (1 - 0.6 * f.a);
        }
    }

    // What a lens does with such a sun: a veil over all, and a line of light through it.
    float2 s = away - Sun_; c += float3(1.0, 0.30, 0.38) * exp(-dot(s, s) * 3.2) * 0.045 + float3(1.0, 0.45, 0.50) * exp(-s.y * s.y * 2600) * exp(-abs(s.x) * 2.4) * 0.050;
    float2 o = v.uv - 0.5; c *= 1 - 0.80 * dot(o, o); c *= 1 - 0.030 * (0.5 + 0.5 * sin(v.uv.y * min(Size.y, 1080) * PI * 0.5)); // An old screen: fine lines, darker at its edges.
    c = max(c, 0); c = pow(c, 1.42) * 1.02;
    return shown(c, v.at.xy);
}
