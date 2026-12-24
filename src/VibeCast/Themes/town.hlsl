// The town of Holiday town. How light falls on it was worked out ahead of time, see tools/HolidayTown: from the sky, from windows and lanterns, and from four
// groups of bulbs. Here it comes together again, and everything that moves is drawn: sky, moon, clouds, mist, smoke, twinkling lights and snow.
Texture2D<float4> SkyLit : register(t1);  // Light of the sky, and 0 where nothing but sky is.
Texture2D<float4> WarmLit : register(t2); // Light of windows and lanterns, and how near it is: 36 through its distance in metres.
Texture2D<float4> BulbLit : register(t3); // How much comes from each group of bulbs.
Texture2D<float4> Marks : register(t4);   // Snow, water, and what the wind moves.
Texture2D<float4> Glowing : register(t5); // What a lens spreads around windows and lanterns,
Texture2D<float4> Shining : register(t6); // and around the first three groups.

static const float Wide = 3440.0 / 1440, View = 0.46602; // Of the pictures: how wide they are for their height, and how high at a distance of one.
static const float3 Low = float3(0.085, 0.130, 0.235), Top = float3(0.010, 0.026, 0.085), Night = float3(0.17, 0.24, 0.42);
static const float3 Tone[4] = { float3(1.00, 0.055, 0.030), float3(0.045, 0.72, 0.11), float3(0.065, 0.23, 1.00), float3(1.00, 0.52, 0.15) };
static const float2 MoonAt = float2(0.137, 0.080);

float3 light(float3 e) { return (exp2(e * 9.00282) - 1) / 64; } // log2(1 + 64 * 8), as in finish.py.
float light1(float e) { return (exp2(e * 9.00282) - 1) / 64; }

/// From where a point is, as place() says it, to the pictures.
float2 spot(float2 p) { return float2(p.x / Wide + 0.5, p.y); }

float3 heaven(float2 p, float t)
{
    float up = saturate((0.309 - p.y) * View); // The horizon is a bit above the middle.
    float3 c = lerp(Top, Low, pow(1 - up, 9.0));
    float2 q = p - MoonAt; float far = length(q);
    const float big = 0.0300;
    float3 white = float3(1.0, 0.95, 0.84);
    // Stars, fewer around the moon.
    float3 s = stars(p * 52, 0.34, t) * 0.34 + stars(p * 21 + 3, 0.15, t) * 0.75;
    c += s * smoothstep(0.30, 0.02, p.y) * smoothstep(0.04, 0.35, far) * 0.75;
    float2 m = moonface(mul(turn(-0.35), q / big), max(0.20, Moon.w), Size.w / big);
    c = lerp(c, c + white * m.x * 1.35, m.y);
    float3 moon = white * (0.090 * exp(-far * 13) + 0.055 * exp(-far * 3.6));
    // Two layers of thin clouds. The moon shines through where they are thin and lights their edges.
    float2 w = float2(p.x, (p.y + 0.10) * 3.1);
    float bend = clouds(w * 2.1 + float2(t * 0.0035, 3), 3);
    float a = clouds(w * float2(2.3, 2.6) + float2(t * 0.0085, 0) + bend * 0.9, 5), b = clouds(w * float2(6.1, 7.5) + float2(t * 0.012, 9) + bend * 1.6, 4);
    float thick = smoothstep(0.44, 0.86, a * 0.78 + b * 0.26);
    float3 lit = lerp(Low * 0.75, Low * 1.25, b) + white * (0.36 * exp(-far * 8) + 0.05 * exp(-far * 2)) * (1.15 - thick * 0.8);
    c = lerp(c, lit, thick * 0.72 * smoothstep(0.42, 0.05, p.y));
    return c + moon * (1 - thick * 0.35);
}

// ---- Snow ----

/// Flakes that are so many metres away: how much of the pixel they cover.
float flakes(float2 p, float away, float t, float layer, float px)
{
    float cell = 0.34 / pow(away, 0.80), breeze = 0.16 + 0.10 * sin(t * 0.13 + layer) + 0.10 * Wind.x;
    float2 q = p + float2(-t * breeze - 0.35 * sin(t * 0.21 + layer * 1.7), -t * 0.62) / (away * View);
    // Air swirls, in waves so long that no flake is pulled out of its shape.
    q += (sin(p.yx * float2(5.1, 4.3) + float2(t * 0.31, t * -0.23) + layer * 2.1) + 0.6 * sin(p.yx * float2(8.7, 9.9) - float2(t * 0.42, t * 0.37) + layer * 5.3)) * 0.017 / pow(away, 0.5);
    q = mul(turn(layer * 0.9), q) / cell;
    float2 i = floor(q), r = hash2(i + layer * 57.3), r2 = hash2(i.yx + layer * 23.1 + 40);
    if (r2.x > 0.62) return 0;
    float2 at = 0.5 + (r - 0.5) * 0.44 + 0.10 * float2(sin(t * (0.5 + r.x) + r.y * 40), cos(t * (0.4 + r.y) + r.x * 40));
    float size = 0.0088 * (0.35 + 0.80 * r2.y * r2.y * r2.y) / away / View;
    // Near ones are out of focus, and far ones smaller than a pixel.
    float blur = 0.0090 * saturate(1.7 / away - 0.10), w = sqrt(size * size + blur * blur) + px * 0.62;
    float d = length((frac(q) - at) * cell);
    float k = d / w, soft = smoothstep(1.35, 0.25, k);
    return min(soft, 1) * min(1, (size * size * 1.7) / (w * w)) * smoothstep(0.23, 0.17, d / cell);
}

// ---- Smoke of the chimneys: where each ends, and how far away it is ----

static const float3 Chimneys[11] = { float3(-0.62774, 0.32325, 63.9), float3(0.686, 0.32241, 72.8), float3(-0.26591, 0.26207, 76.3), float3(0.36937, 0.24743, 82.5), float3(1.19308, 0.31243, 66.8), float3(-1.06716, 0.30426, 59.0),
    float3(1.0092, 0.31653, 91.4), float3(-0.4896, 0.30492, 100.4), float3(0.77029, 0.32422, 95.7), float3(-0.75888, 0.27247, 111.3), float3(1.00182, 0.23069, 127.3) };

float smoke(float2 p, float metres, float t)
{
    float s = 0;
    [loop] for (int i = 0; i < 11; i++)
    {
        float3 c = Chimneys[i];
        float2 q = (p - c.xy) * c.z * View; q.y = -q.y; // In metres from there.
        if (q.y < -0.3 || q.y > 15 || abs(q.x - 2) > 9 || metres < c.z - 5) continue;
        float u = max(q.y, 0), h = hash1(i + 3.7);
        float wind = 0.35 + 0.35 * sin(t * 0.11 + i) + Wind.x;
        float mid = wind * u * u * 0.030 + 0.30 * u * 0.12 * sin(u * 0.7 - t * 0.55 + i * 2.1) + (noise(float2(u * 0.42 - t * 0.38, i * 7.3)) - 0.5) * u * 0.34;
        float w = 0.24 + 0.125 * u;
        float x = (q.x - mid) / w;
        if (abs(x) > 2.4) continue;
        float2 z = float2(q.x - mid * 0.6, u - t * (0.85 + 0.25 * h)) * 0.95;
        float n = clouds(float3(z.x * 1.2, z.y * 0.75, i * 3.1 + t * 0.10), 4);
        s += exp(-x * x * 1.5) * smoothstep(0.24, 0.72, n + 0.16 * exp(-u * 0.6)) * exp(-u * 0.20) * smoothstep(-0.2, 0.3, q.y) * smoothstep(15, 9, u) * (0.45 + 0.55 * h);
    }
    return saturate(s * 0.62);
}

// ---- Somebody comes past now and then ----

float sleigh(float2 s, float t, float px)
{
    float dark = 1e3;
    [loop] for (int i = 0; i < 4; i++)
    {
        // A reindeer at full gallop: its body goes up and down, and its legs reach out and come together.
        float g = t * 7.5 + i * 1.9, up = 0.0016 * sin(g + 1.2), reach = sin(g);
        float2 r = s - float2(-0.050 - 0.036 * i, up - 0.0018 * i);
        float2 e = mul(turn(0.10 * cos(g)), r);
        dark = min(dark, length(e * float2(0.55, 1.18)) - 0.0050);
        dark = min(dark, length((e - float2(-0.0055, -0.0004)) * float2(0.8, 1.0)) - 0.0046);
        dark = min(dark, seg(e, float2(-0.0085, -0.0015), float2(-0.0138, -0.0098)) - 0.0019);
        dark = min(dark, seg(e, float2(-0.0136, -0.0102), float2(-0.0186, -0.0080)) - 0.0015);
        dark = min(dark, seg(e, float2(0.0085, -0.0020), float2(0.0108, -0.0040)) - 0.0010);
        // Antlers.
        dark = min(dark, seg(e, float2(-0.0130, -0.0110), float2(-0.0098, -0.0182)) - 0.00055);
        dark = min(dark, seg(e, float2(-0.0098, -0.0182), float2(-0.0122, -0.0222)) - 0.00045);
        dark = min(dark, seg(e, float2(-0.0112, -0.0152), float2(-0.0146, -0.0186)) - 0.00045);
        dark = min(dark, seg(e, float2(-0.0100, -0.0178), float2(-0.0066, -0.0205)) - 0.00045);
        [loop] for (int l = 0; l < 4; l++)
        {
            float front = l < 2 ? -1 : 1, swing = (l < 2 ? reach : -reach) * 0.85 + (l % 2) * 0.35;
            float2 hip = float2(front * 0.0068, 0.0022), knee = hip + 0.0062 * float2(sin(swing * front * -1 + front * 0.25), cos(swing));
            float2 foot = knee + 0.0062 * float2(sin(swing * 1.5 - 0.5), max(0.25, cos(swing * 1.2 - 0.4)));
            dark = min(dark, min(seg(e, hip, knee) - 0.00105, seg(e, knee, foot) - 0.00065));
        }
        dark = min(dark, seg(s, float2(-0.050 - 0.036 * i, up - 0.0035), float2(-0.012 - 0.036 * i, -0.0040 + 0.0016 * sin(g - 0.7))) - px * 0.35);
    }
    // The sleigh with its curved runner, a sack, and the driver.
    float2 b = s - float2(0.012, 0.0005);
    float hull = max(box(b, float2(0.0170, 0.0075)) - 0.002, -(length(b - float2(-0.0050, -0.0125)) - 0.0105));
    hull = min(hull, length(b - float2(0.0150, -0.0080)) - 0.0040);
    dark = min(dark, hull);
    dark = min(dark, length((b - float2(0.0085, -0.0130)) * float2(0.95, 1)) - 0.0085);
    dark = min(dark, length((b - float2(-0.0050, -0.0090)) * float2(1.1, 0.85)) - 0.0058);
    dark = min(dark, length(b - float2(-0.0062, -0.0170)) - 0.0031);
    dark = min(dark, seg(b, float2(-0.0060, -0.0195), float2(0.0000, -0.0225)) - 0.0014);
    dark = min(dark, seg(b, float2(-0.0060, -0.0110), float2(-0.0140, -0.0095)) - 0.0014);
    dark = min(dark, seg(b, float2(-0.0170, 0.0135), float2(0.0180, 0.0135)) - 0.0008);
    dark = min(dark, abs(length(b - float2(-0.0170, 0.0090)) - 0.0045) - 0.0007 + 10 * max(0, b.x + 0.0170));
    dark = min(dark, min(seg(b, float2(-0.0090, 0.0070), float2(-0.0100, 0.0135)), seg(b, float2(0.0100, 0.0070), float2(0.0110, 0.0135))) - 0.0007);
    return dark;
}

float3 film(float3 c) { return saturate(c * (2.51 * c + 0.03) / (c * (2.43 * c + 0.59) + 0.14)); }

float4 Show(Point v) : SV_Target
{
    float t = Time.x, clear = Time.w;
    // A page that is wider than the pictures loses some above and below.
    float shape = Size.x * Size.w, px = Size.w, zoom = max(1, shape / Wide);
    float2 p = float2((v.uv.x - 0.5) * shape, v.uv.y);
    if (zoom > 1) { p = float2(p.x / zoom, 0.37 + (p.y - 0.37) / zoom); px /= zoom; }
    // The camera breathes: what is near moves more than what is far. A little closer, so that no edge shows.
    p = (p - float2(0, 0.42)) * 0.985 + float2(0, 0.42);
    float2 sway = float2(sin(t * 0.090) + 0.35 * sin(t * 0.213), 0.40 * sin(t * 0.127 + 1)) * 0.0052;
    float2 at = p;
    [unroll] for (int k = 0; k < 3; k++) at = p + sway * (WarmLit.SampleLevel(Clamp, spot(at), 0).a - 0.45);
    float2 uv = spot(at);
    // Wind goes through the trees in gusts.
    float mark = Marks.SampleLevel(Clamp, uv, 0).b;
    float gust = noise(float2(p.x * 1.7 - t * 0.35, t * 0.10)) * (0.6 + Wind.w);
    float near = WarmLit.SampleLevel(Clamp, uv, 0).a;
    uv += mark * gust * near * float2(sin(t * 1.35 + p.x * 23 + p.y * 9), 0.45 * sin(t * 1.1 + p.x * 31)) * 0.00105;

    float4 s = SkyLit.SampleLevel(Clamp, uv, 0), w = WarmLit.SampleLevel(Clamp, uv, 0), b = BulbLit.SampleLevel(Clamp, uv, 0);
    float3 marks = Marks.SampleLevel(Clamp, uv, 0).rgb;
    near = max(w.a, 1e-3);
    float metres = s.a > 0.5 ? 36 / near : 9000;
    float3 c = 0;
    [branch] if (s.a < 0.995) c = heaven(p + sway * -0.45, t) * (1 - s.a);
    float3 day = light(s.rgb);

    // Each bulb twinkles by itself. What they shine on follows more slowly.
    float4 lit = float4(light(b.rgb), light1(b.a));
    float4 quick, slow;
    [unroll] for (int g = 0; g < 4; g++)
    {
        float n = noise(float3(uv * float2(Wide, 1) * 130 + g * 19, t * (0.9 + 0.13 * g))), m = noise(float3(uv * float2(Wide, 1) * 3.5 + g * 7, t * 0.45));
        quick[g] = 0.42 + 1.15 * n * n * 1.35; slow[g] = 0.80 + 0.40 * m;
    }
    float4 bulbs = lit * lerp(slow * 0.62, quick * slow, saturate(lit * 1.2 - 0.1));
    float3 coloured = bulbs.x * Tone[0] + bulbs.y * Tone[1] + bulbs.z * Tone[2] + bulbs.w * Tone[3];
    // Fires and candles are never quite still.
    float candle = 0.93 + 0.14 * noise(float2(uv.x * 40 + uv.y * 17, t * 1.6));
    float3 warm = light(w.rgb) * candle;
    float3 around = light(Glowing.SampleLevel(Clamp, uv, 0).rgb) * (0.96 + 0.08 * noise(float2(uv.x * 9, t * 0.8)));
    float3 rays = light(Shining.SampleLevel(Clamp, uv, 0).rgb) * slow.xyz;
    around += rays.x * Tone[0] + rays.y * Tone[1] + rays.z * Tone[2];

    c += day + warm + coloured;
    // Snow glitters where light falls on it: single crystals, that change as the camera moves.
    if (marks.x > 0.3 && near > 0.38)
    {
        float2 q = at * 620 * float2(1, 1.5), i = floor(q), r = hash2(i);
        float turned = frac(r.x * 7 + t * (0.05 + 0.08 * r.y) + sway.x * 60 * r.y);
        float spark = step(0.955, r.y) * smoothstep(0.10, 0.0, abs(turned - 0.5)) * smoothstep(0.45, 0.1, length(frac(q) - 0.5));
        c += spark * marks.x * (day * 3.5 + (warm + coloured) * 5) * smoothstep(0.38, 0.6, near);
    }
    // The clock shows what time it is.
    {
        float2 q = at - float2(0.02093, 0.31435); q = float2(dot(q, float2(47.3, 0)), -dot(q, float2(0, 46.73)));
        if (dot(q, q) < 1.2)
        {
            float h = Time.y / 12 * 2 * PI, m = frac(Time.y) * 2 * PI, u = px * 47;
            float hand = min(seg(q, -0.14 * float2(sin(h), cos(h)), 0.58 * float2(sin(h), cos(h))) - 0.055, seg(q, -0.18 * float2(sin(m), cos(m)), 0.92 * float2(sin(m), cos(m))) - 0.036);
            c = lerp(c, 0.012, inside(min(hand, length(q) - 0.09), u));
        }
    }

    // Cold air lies between the houses and in the woods, and drifts.
    float2 z = float2(p.x * 1.6 - t * 0.010, p.y * 5.5);
    float deep = saturate((metres - 85) / 320) * smoothstep(0.10, 0.27, p.y);
    [branch] if (deep > 0) c = lerp(c, Low * 0.80 + around * 0.35, deep * smoothstep(0.34, 0.80, clouds(float3(z, t * 0.018), 4)) * 0.62);
    // Smoke, in the light of the moon.
    float grey = smoke(at, metres, t);
    c = lerp(c, Night * 0.95 + around * 0.5, grey * 0.70);

    if ((int)(Holiday.x + 0.5) == 9)
    {
        float u = frac(t / 80 + 0.60) * 80, turned = 0.09 * cos(u * 0.19);
        float2 q = p - float2(0.98 - u * 0.082, 0.150 - 0.050 * sin(u * 0.19));
        q = mul(turn(-turned), q);
        if (metres > 5000 && u < 26 && abs(q.y) < 0.06 && q.x > -0.24 && q.x < 0.26)
        {
            const float size = 0.62;
            float shape2 = sleigh(q / size, t, px / size);
            // A trail of light behind them, in grains that sink and go out.
            float2 f = q / size - float2(0.032, 0.006);
            if (f.x > 0)
            {
                float2 e = float2(f.x * 150 + t * 11, (f.y + 0.010 * sin(f.x * 16 - t * 1.6) * f.x * 4 - f.x * f.x * 0.09) * 210), i = floor(e), r = hash2(i);
                float grain = smoothstep(0.42, 0.0, length(frac(e) - 0.3 - 0.4 * r)) * step(0.62, r.x) * (0.4 + 0.6 * sin(t * 9 + r.y * 60));
                float spread = exp(-pow(e.y / (2.2 + f.x * 26), 2)) * exp(-f.x * 13);
                c += Tone[3] * (saturate(grain) * spread * 2.4 + spread * 0.10);
            }
            c = lerp(c, float3(0.013, 0.019, 0.040), inside(shape2, px / size));
            c += float3(1.0, 0.09, 0.05) * exp(-length(q / size - float2(-0.050 - 0.108 - 0.0190, -0.0135 + 0.0016 * sin(t * 7.5 + 6.9))) * 520) * 1.2;
        }
    }

    c += around * 0.21;
    // Snow falls between here and there, and takes the colour of the light it comes past.
    static const float Away[9] = { 2.3, 3.4, 5.2, 8.0, 12.5, 19, 29, 44, 66 };
    float3 flake = Night * 1.05 + around * 1.5;
    int many = Holiday.z > 0.5 ? 6 : 9;
    [loop] for (int l = 0; l < many; l++)
    {
        float a = Away[l];
        if (metres < a * 0.9) break;
        float k = flakes(p, a, t, l, px) * smoothstep(a * 0.9, a * 1.05, metres);
        c = lerp(c, flake * lerp(1.15, 0.9, l / 8.0), k * lerp(0.42, 0.88, saturate(l / 4.0)));
    }

    // ---- As a camera sees it ----
    float2 o = v.uv - 0.5;
    c *= 1 - 0.60 * dot(o, o);
    c *= lerp(1.12, 1.55, clear);
    c = max(0, c - 0.010) * float3(1.02, 1.0, 0.98); // Dark places are dark.
    // Bright light keeps its colour longer than with a curve for each part of it.
    float most = max(c.r, max(c.g, max(c.b, 1e-4)));
    c = lerp(film(c), c / most * film(most).x, 0.55);
    float grey2 = dot(c, float3(0.25, 0.65, 0.10));
    c = saturate(lerp(grey2, c, 1.08));
    c = c < 0.0031308 ? c * 12.92 : 1.055 * pow(max(c, 1e-6), 1 / 2.4) - 0.055;
    // While the page lies over it, bright places are dimmer, so that white words stay readable on them.
    c *= lerp(lerp(1, 0.70, smoothstep(0.30, 0.90, dot(c, float3(0.3, 0.59, 0.11)))), 1, clear);
    float n = frac(52.9829189 * frac(dot(v.at.xy, float2(0.06711056, 0.00583715))));
    return float4(saturate(c + (n - 0.5) / 255), 1);
}
