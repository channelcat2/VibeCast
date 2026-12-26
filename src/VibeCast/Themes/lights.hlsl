// Northern lights over a lake that lies still, with mountains and firs at its shore, and a cabin where somebody is awake.
// The curtains hang in space: a ray of sight goes up through them, so they come nearer over our heads and lean together far away.

Texture2D<float4> Trees : register(t1);  // Eight spruces beside each other, and below them the same ones half as large, four times. tools/NorthernTrees grows them.

static const float Shore = 0.63;

/// How bright the curtains are over a place on the ground, seen from above. They are lines that wander, thin on one side and soft on the other.
float curtain(float2 q, float t)
{
    float2 bend = float2(noise(q * 0.55 + float2(t * 0.011, 3)), noise(q * 0.55 + float2(8, t * 0.013))) - 0.5;
    float2 w = q + bend * 2.3;
    float a = noise(float2(w.x * 0.36 + t * 0.006, w.y * 0.95 - t * 0.010)), b = noise(float2(w.x * 0.50 - t * 0.008 + 20, w.y * 1.35 + 7));
    float one = 1 - abs(a * 2 - 1), two = 1 - abs(b * 2 - 1);
    one *= one; one *= one; one *= one; two *= two; two *= two; two *= two;
    // Folds stand side by side along each line. Being the same at every height, they become the rays.
    float rays = noise(float2(w.x * 6.5 + t * 0.10, w.y * 2.2)) * 0.60 + noise(float2(w.x * 17 - t * 0.16, w.y * 6)) * 0.40;
    float wide = smoothstep(0.30, 0.62, noise(q * 0.21 + float2(t * 0.007, 40)));
    return (one * one * 1.55 + two * two * 0.80 * wide) * (0.10 + 2.6 * rays * rays * rays);
}

float3 aurora(float2 p, float t, float chance, int steps)
{
    float rise = Shore - p.y;
    float3 d = normalize(float3(p.x, rise * 1.05 + 0.075, 0.92)), sum = 0;
    [branch] if (rise < 0.03) return 0; // Land and mist are there.
    [loop] for (int i = 0; i < steps; i++)
    {
        float u = (i + chance) / steps, high = u * u * 0.4 + u * 0.6; // More looks near the lower edge, which is the sharpest.
        float2 q = d.xz * ((1 + high * 0.62) / (d.y + 0.05));
        float k = curtain(q * 0.62 + float2(2.2, 1.4), t);
        // Oxygen glows green below and red far above, and nitrogen blue and violet in between.
        float3 tone = lerp(float3(0.13, 1.0, 0.34), float3(0.06, 0.62, 0.62), smoothstep(0.10, 0.45, high));
        tone = lerp(tone, float3(0.48, 0.20, 0.98), smoothstep(0.22, 0.60, high));
        tone = lerp(tone, float3(0.85, 0.12, 0.42), smoothstep(0.70, 1.0, high));
        tone += float3(0.75, 0.10, 0.50) * exp(-high * 34) * 0.55;
        sum += tone * k * smoothstep(0, 0.05, high) * (0.80 * exp(-high * 6.5) + 0.34 * exp(-high * 1.8)) * (1 - 0.8 * u * u);
    }
    // Air near the horizon takes most of it.
    return sum * (30.0 / steps) * 0.27 * smoothstep(0.03, 0.24, rise);
}

float3 sky(float2 p, float t, float px, float chance, bool fine)
{
    float3 c = lerp(rgb(0x02040C), rgb(0x0A2236), pow(saturate(p.y / Shore), 1.7));
    c += float3(0.006, 0.045, 0.036) * smoothstep(0.25, Shore, p.y);
    float3 far = aurora(p, t, chance, fine ? 22 : 11);
    if (fine)
    {
        // The band of the milky way, with dust in its middle.
        float2 q = mul(turn(0.62), p - float2(0.30, 0.16));
        float n = clouds(q * float2(4, 8), 5), band = exp(-q.y * q.y * 30), dust = smoothstep(0.42, 0.66, clouds(q * float2(6, 15) + 9, 4)) * exp(-q.y * q.y * 160);
        float hide = saturate(1 - dot(far, 0.9));
        c += (float3(0.050, 0.055, 0.085) + float3(0.05, 0.02, 0.01) * n) * band * n * (1 - 0.75 * dust) * hide;
        float3 s = stars(p * 74, 0.24 + 0.5 * band, t) * 0.30 + stars(p * 40, 0.26 + 0.3 * band, t) * 0.55 + stars(p * 17 + 40, 0.10, t) * 0.9;
        c += (s * hide + falling(p, t, px)) * smoothstep(Shore, Shore - 0.22, p.y);
    }
    return c + far;
}

/// Smooth chance without the small steps of the graphics card between two numbers. They would put teeth on the edge of a mountain.
float even(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    float4 g = Chance.GatherRed(Wrap, (i + 1) / 256);
    return lerp(lerp(g.w, g.z, f.x), lerp(g.x, g.y, f.x), f.y);
}

/// The upper edge of mountains at x: sharp ridges, and smaller ones on them.
float ridge(float x, float seed, int n)
{
    float s = 0, a = 0.5, w = 1;
    for (int k = 0; k < n; k++) { float g = 1 - abs(even(float2(x, seed + k * 3.7)) * 2 - 1); g *= g; s += g * a * w; w = saturate(g * 1.4 + 0.25); x = x * 2.07 + 5.3; a *= 0.5; }
    return s;
}

/// What the curtains give to a tree from its left, from its right and from the whole sky.
struct Lamps { float3 left, right, all; };

/// One spruce, its foot at 0 and its top at 1: its light, dimmed already where it is not solid, and how solid it is. dot is what a pixel is of its height.
float4 spruce(float2 q, float kind, float dot, Lamps by)
{
    if (abs(q.x) > 0.262 || q.y < 0 || q.y > 1.03) return 0;
    // The row whose dots are no smaller than those of the screen. Each row begins where the one above it ends.
    float row = clamp(floor(log2(max(dot * 600, 1)) + 0.35), 0, 4), small = exp2(-row);
    float2 cell = float2(320, 640) * small, at = float2((0.5 + q.x * 1.875) * 320, (1.0133 - q.y) * 600 + 32 - 8) * small;
    at = float2(kind * cell.x, 1280 * (1 - small)) + clamp(at, 1, cell - 1);
    float4 c = Trees.SampleLevel(Clamp, at / float2(2560, 1240), 0);
    c.rgb *= c.rgb;
    return float4(c.r * by.left + c.g * by.right + c.b * by.all, smoothstep(0.03, 0.97, c.a));
}

/// Lays a row of spruces over c. They stand on the line ground, one in each stretch of the width, and wind goes through them.
/// tall is how high the highest are, bare how many places stay empty, and air what lies between them and us.
float3 wood(float3 c, float2 p, float up, float every, float tall, float bare, float seed, float px, float t, Lamps by, float4 air, float2 clearing)
{
    [branch] if (up > tall * 1.04 + 0.01) return c;
    float i = floor(p.x / every);
    bool odd = frac(i * 0.5) > 0.25;
    // Every second one stands behind its neighbours, and those come first.
    [loop] for (int k = 0; k < 5; k++)
    {
        float n = i + (odd ? (k < 3 ? k * 2 - 2 : k * 2 - 7) : (k < 2 ? k * 2 - 1 : k * 2 - 6));
        float2 r = hash2(float2(n + 300, seed)), r2;
        [branch] if (abs(p.x - (n + 0.12 + 0.76 * r.x) * every) > tall * 0.27) continue;
        r2 = hash2(float2(n + 300, seed + 17));
        // Trees stand in groups, with old ones among young ones.
        float x = (n + 0.12 + 0.76 * r.x) * every, group = noise(float2(x * 7 + seed * 3.1, seed));
        float h = tall * lerp(0.36, 1, r.y * r.y * 0.65 + 0.35 * r2.x) * lerp(0.62, 1, smoothstep(0.25, 0.7, group));
        float y = (up - 0.004 * noise(float2(x * 9, seed + 2))) / h + 0.045, off = (p.x - x) / h;
        [branch] if (r2.y * 0.6 + (1 - group) * 0.4 < bare || abs(x - clearing.x) < clearing.y || y > 1.03 || abs(off) > 0.29 * saturate(1.25 - y)) continue;
        // Gusts wander along the shore. The top gives way most, and boughs tremble a little by themselves.
        float gust = noise(float2(x * 1.9 - t * 0.16, seed + t * 0.03)), sway = (sin(t * (0.62 + 0.35 * r.x) + r.y * 40) * 0.0045 + 0.008 * (gust - 0.35)) * (0.4 + 1.1 * gust);
        float q = off - ((r.x - 0.5) * 0.035 + sway * y) * y;
        q += 0.0011 * gust * sin(t * 1.9 + y * 26 + r.x * 30 + q * 9) * saturate(abs(q) * 14);
        // One that is turned around has its left at its right, and so has its light.
        Lamps on = by;
        if (r2.x > 0.5) { q = -q; on.left = by.right; on.right = by.left; }
        float4 one = spruce(float2(q, y), floor(frac(r.x * 7.31 + r.y * 3.7) * 7.999), px / h, on);
        one.rgb = lerp(one.rgb * (0.80 + 0.35 * r.y), air.rgb * one.a, air.a * (1.25 - 0.5 * r2.y));
        c = c * (1 - one.a) + one.rgb;
    }
    return c;
}

/// All that stands between the sky and the water. up is the height over the shore.
float3 land(float3 c, float2 p, float up, float px, float3 glow, Lamps by, float t, bool fine)
{
    // Three rows of mountains. Air lies between them.
    [loop] for (int k = 0; k < 3; k++)
    {
        float scale = 1.5 + k * 0.75, seed = 11 + k * 23, x = p.x * scale + k * 4.1 + 0.6;
        float tall = k == 0 ? 0.245 : k == 1 ? 0.150 : 0.085;
        float edge = tall * (0.25 + 1.05 * ridge(x, seed, 6)) * (0.70 + 0.30 * smoothstep(0.0, 0.7, abs(p.x + 0.1)));
        if (up > edge + px) continue;
        // Slopes that look to the left take the light of the sky, by the shape of the edge above them.
        float down = (edge - up) / tall, lean = (ridge(x + 0.05 + down * 0.10, seed, 4) - ridge(x - 0.05 + down * 0.10, seed, 4)) * 6;
        float grain = clouds(float2(p.x * 26 * scale + down * 5, up * 34 * scale), 4), gully = noise(float2(p.x * 40 * scale + down * 9 * (noise(p.xx * 30) - 0.5), down * 3 + seed));
        float lit = saturate(0.40 + lean * 0.9 + (gully - 0.5) * 0.9 + (grain - 0.5) * 1.6);
        float snow = smoothstep(0.90, 0.55, down * 0.9 + (grain - 0.5) * 1.5 + (1 - lit) * 0.45);
        float3 rock = lerp(rgb(0x060D18), rgb(0x142434), grain), white = lerp(rgb(0x152A40), rgb(0x5E86A0), lit) * 0.55 + glow * lit * 0.42;
        float3 m = lerp(rock + glow * 0.05 * lit, white, snow * 0.92);
        m = lerp(m, rgb(0x0C2434) + glow * 0.16, (k == 0 ? 0.42 : k == 1 ? 0.24 : 0.10) + 0.35 * exp(-up * 34));
        c = lerp(c, m, inside(up - edge, px));
    }
    // Woods on the other side, and spruces nearer by. The farther, the more air lies before them.
    float side = abs(p.x + 0.06), low = 0.010 + 0.016 * noise(float2(p.x * 3.1, 5)), bank = 0.007 + 0.022 * smoothstep(0.30, 0.95, side) + 0.007 * noise(float2(p.x * 5 + 4, 6));
    float3 haze = rgb(0x16384A) * 0.75 + glow * 0.14, floor0 = rgb(0x1A3442) * 0.8 + glow * 0.12; // Snow under the trees, in their shade.
    c = wood(c, p, up - low, 0.0090, 0.050, 0.06, 2, px, t, by, float4(haze, 0.50), float2(0, -1));
    c = lerp(c, lerp(floor0, haze, 0.40), inside(up - low - 0.002 * noise(float2(p.x * 160, 3)), px * 1.5));
    c = wood(c, p, up - low * 0.6, 0.019, 0.066 + 0.100 * smoothstep(0.16, 0.62, side), 0.20, 9, px, t, by, float4(haze, 0.26), float2(0.300, 0.040));
    float rise = smoothstep(0.30, 0.84, side);
    // The cabin: a dark shape with snow on its roof and light in two windows.
    float2 b = float2(p.x - 0.300, up - 0.020);
    float walls = box(b - float2(0, 0.010), float2(0.0215, 0.0105)), roof = max(abs(b.x) * 0.62 + (b.y - 0.0375) * 0.80, 0.0175 - b.y), under = max(abs(b.x) * 0.62 + (b.y - 0.0345) * 0.80, 0.0170 - b.y);
    c = lerp(c, lerp(floor0, haze, 0.12) * (0.45 + 0.95 * noise(float2(p.x * 34, up * 260))), inside(up - bank - 0.0025 * noise(float2(p.x * 120, 8)), px * 1.5));
    c = lerp(c, rgb(0x0A0B0E), inside(box(b - float2(0.010, 0.040), float2(0.0023, 0.008)), px));
    c = lerp(c, rgb(0x6F93A8) * 0.45 + glow * 0.30, inside(roof, px));
    c = lerp(c, rgb(0x0B0A0B), inside(min(walls, under), px));
    float2 w = float2(abs(b.x + 0.0015) - 0.0092, b.y - 0.0095);
    float pane = box(w, float2(0.0036, 0.0040)), candle = 0.92 + 0.08 * noise(float2(t * 1.7, 4));
    c = lerp(c, float3(1.45, 0.66, 0.20) * candle * (0.75 + 0.5 * smoothstep(0.004, -0.004, w.y)), inside(pane, px) * smoothstep(0, px + 0.0004, min(abs(w.x), abs(w.y)) + 0.0002));
    c += float3(1.0, 0.42, 0.12) * candle * (0.20 * exp(-max(pane, 0) * 190) + 0.045 * exp(-max(pane, 0) * 34));
    // The nearest ones stand at both sides and leave the middle open.
    [branch] if (rise > 0) c = wood(c, p, up - bank + 0.004, 0.034, 0.100 + 0.225 * rise, 0.16 + 0.6 * (1 - rise) * (1 - rise), 5, px, t, by, float4(haze, 0.06), float2(0.300, 0.060));
    if (fine)
    {
        float2 s = b - float2(0.010, 0.049);
        if (s.y > 0 && s.y < 0.17)
        {
            float u = s.y / 0.17, mid = 0.030 * u * u + 0.007 * sin(u * 9 - t * 0.32) * u + 0.004 * u * sin(u * 21 - t * 0.6), wide = 0.0016 + 0.012 * u;
            float puff = clouds(float2((s.x - mid) * 90, s.y * 44 - t * 0.34), 3);
            c = lerp(c, rgb(0x4B6E80) * 0.55 + glow * 0.35, exp(-pow((s.x - mid) / wide, 2)) * smoothstep(0.22, 0.62, puff) * (1 - u) * smoothstep(0, 0.03, u) * 0.55);
        }
    }
    return c;
}

float4 Show(Point v) : SV_Target
{
    float t = Time.x, px = Size.w;
    float2 p = place(v.uv);
    float chance = frac(52.9829189 * frac(dot(v.at.xy, float2(0.06711056, 0.00583715))));
    // What the lights give to all below them, more where they are brighter, and breathing with them.
    float3 glow = aurora(float2(p.x * 0.5, 0.20), t, 0.5, 5) * 0.40 + float3(0.012, 0.070, 0.058);
    // Trees take it from both sides, each from its own part of the sky.
    Lamps by;
    float3 night = float3(0.006, 0.030, 0.040), leaf = float3(0.55, 1, 0.80);
    by.left = by.right = night; by.all = glow * leaf * 0.055 + night * 0.7;
    [branch] if (abs(p.y - Shore) < 0.36)
    {
        by.left += aurora(float2(p.x * 0.5 - 0.45, 0.16), t, 0.5, 4) * leaf * 0.66;
        by.right += aurora(float2(p.x * 0.5 + 0.45, 0.16), t, 0.5, 4) * leaf * 0.66;
        by.left /= 1 + by.left.g * 2.4; by.right /= 1 + by.right.g * 2.4; // Under the brightest curtains they are still trees at night.
    }
    float under = p.y - Shore;
    float3 c;
    if (under <= 0) c = land(sky(p, t, px, chance, true), p, -under, px, glow, by, t, true);
    else
    {
        // The lake: the same picture on its head, drawn out by waves that are finer the farther they are.
        float z = 1 / (under + 0.018), calm = smoothstep(0.25, 0.75, noise(float2(p.x * 1.1 + t * 0.010, z * 0.13 + 3)));
        float2 r = float2(noise(float2(p.x * z * 1.5, z * 2.6 + t * 0.55)), noise(float2(p.x * z * 3.4 + 9, z * 6.5 - t * 0.8))) - 0.5;
        float amount = lerp(0.35, 1.25, calm) * (0.004 + under * 0.115);
        float2 q = float2(p.x + (r.x * 0.35 + r.y * 0.2) * amount, Shore - under * 1.10 - 0.0015 + (r.x + r.y * 0.6) * amount);
        q.y = min(q.y, Shore - 0.0005);
        c = land(sky(q, t, px * 1.6, 0.5, false), q, Shore - q.y, px * 1.8, glow, by, t, false);
        // Looking down into it, less comes back.
        float back = lerp(0.88, 0.40, smoothstep(0, 0.36, under));
        c = c * back + rgb(0x03131C) * (1 - back) + glow * 0.045 * (1 - back);
        c += glow * 0.55 * exp(-under * 85) * 0.5;
        // Stars lie on it where it is calm.
        c += stars(float2(p.x, under * 1.1) * 34 + 60, 0.10, t) * 0.22 * (1 - calm) * smoothstep(0.10, 0.25, under);
        // Our own shore: snow and dry grass, out of focus.
        float edge = 0.352 - 0.075 * smoothstep(0.35, 0.95, abs(p.x - 0.06)) - 0.018 * noise(float2(p.x * 4, 2)) - 0.006 * noise(float2(p.x * 17, 8));
        float grass = 0;
        [unroll] for (int k = 0; k < 2; k++)
        {
            float every = k ? 0.0062 : 0.0100, i = floor(p.x / every); float2 g = hash2(float2(i, k + 3));
            float high = (0.022 + 0.060 * g.x * g.x) * smoothstep(0.20, 0.75, noise(float2(p.x * 5 + k * 7, 1))), y = saturate((edge + 0.006 - under) / max(high, 1e-4));
            float x = (frac(p.x / every) - 0.3 - 0.4 * g.y) * every - (g.y - 0.5 + 0.10 * sin(t * 0.7 + p.x * 6)) * 0.020 * y * y;
            grass = max(grass, inside(abs(x) - 0.0011 * (1 - y), px * 1.3) * step(y, 0.999) * step(0.001, high));
        }
        float3 bank = lerp(rgb(0x0B1C2A), rgb(0x3E6478), noise(float2(p.x * 9, under * 30)) * 0.6 + 0.4 * exp(-(under - edge) * 40)) * 0.50 + glow * 0.30;
        c = lerp(c, rgb(0x05090C), grass);
        c = lerp(c, bank * (0.88 + 0.24 * noise(p * float2(200, 330))), inside(edge - under, px * 3));
    }
    // Mist over the water.
    float mist = exp(-abs(p.y - Shore + 0.003) * 48) * (0.25 + 0.75 * smoothstep(0.25, 0.75, clouds(float2(p.x * 2.4 - t * 0.02, p.y * 9), 4)));
    c = lerp(c, rgb(0x1D4152) * 0.8 + glow * 0.5, mist * 0.42);
    return shown(c * 1.12, v.at.xy);
}
