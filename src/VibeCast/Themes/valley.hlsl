// A valley cut out of paper. Each layer throws a shadow on the one behind it. The sun, the season and the light are those of today.

static float day, dusk, night;
static float4 seasons; // How much of spring, summer, autumn and winter it is.

float3 pick(uint a, uint b, uint c, uint d) { return rgb(a) * seasons.x + rgb(b) * seasons.y + rgb(c) * seasons.z + rgb(d) * seasons.w; }

/// The upper edge of a layer, from the top of the picture. 0 is the farthest.
float edge(float x, int k)
{
    float s = k * 13.7 + 2;
    if (k == 0) { float a = noise(float2(x * 2.6 + s, 1)), b = noise(float2(x * 7 + s, 2)); return 0.42 - 0.40 * pow(a, 1.7) - 0.050 * abs(b * 2 - 1); }
    if (k == 1) { float a = noise(float2(x * 2.1 + s, 1)), b = noise(float2(x * 6 + s, 2)); return 0.50 - 0.30 * pow(a, 1.6) - 0.040 * abs(b * 2 - 1); }
    if (k == 2) return 0.555 - 0.13 * noise(float2(x * 1.7 + s, 1)) - 0.018 * noise(float2(x * 7 + s, 2));
    if (k == 3) return 0.665 - 0.13 * noise(float2(x * 1.25 + s, 1)) - 0.012 * noise(float2(x * 6 + s, 2));
    if (k == 4) return 0.785 - 0.11 * noise(float2(x * 1.15 + s, 1)) - 0.010 * noise(float2(x * 5 + s, 2));
    return 0.925 - 0.10 * noise(float2(x * 1.3 + s, 1));
}

bool leafy(float r) { return frac(r * 7.3) <= 0.45; }

/// How far p, with the ground at 0 and up being more, is inside of a tree, which one it is, and where in it p is: from left to right, and how high. Firs stand among
/// round ones, whose crowns are cut like clouds.
float4 trees(float2 p, float step_, float tall, float seed)
{
    float4 best = float4(-1, 0, 0, 0);
    float i = floor(p.x / step_);
    [unroll] for (int k = -1; k <= 1; k++)
    {
        float n = i + k;
        float2 r = hash2(float2(n, seed));
        if (r.x < 0.24) continue;
        float h = tall * (0.55 + 0.6 * r.y), x = p.x - (n + 0.25 + 0.5 * r.x) * step_, y = p.y / h, d, side = x / (h * 0.27);
        if (!leafy(r.y))
        {
            float tier = frac(saturate(y) * 4 - 0.4);
            d = y > 1 || y < 0 ? -1 : (y < 0.12 ? h * 0.022 - abs(x) : h * 0.25 * (1.06 - y) * (0.58 + 0.42 * (1 - tier)) - abs(x));
            // Each bough lies on the one below it.
            side = (y < 0.12 ? 2.5 : side) + 10 * floor(saturate(tier) * 7);
        }
        else
        {
            float2 q = float2(x, p.y - h * 0.66) / h;
            float leaf = 0.200 - length(q * float2(1, 0.80));
            leaf = max(leaf, 0.115 - length(q - float2(0.130, -0.045))); leaf = max(leaf, 0.110 - length(q - float2(-0.135, -0.030)));
            leaf = max(leaf, 0.110 - length(q - float2(0.085, 0.115))); leaf = max(leaf, 0.105 - length(q - float2(-0.080, 0.125)));
            float stem = y < 0.6 && y > 0 ? 0.022 + 0.016 * saturate(0.2 - y) * 5 - abs(q.x + 0.010 * sin(y * 5)) : -1;
            float bough = y > 0.36 && y < 0.62 ? 0.011 - abs(abs(q.x) - (y - 0.36) * 0.42) : -1;
            d = max(leaf, stem) * h;
            if (max(stem, bough) > 0 && (leaf < 0 || y < 0.66)) side = 3;
        }
        if (d > best.x) best = float4(d, r.y + (leafy(r.y) ? 1 : 0), side, y);
    }
    return best;
}

/// How paper takes light: long fibres, and a fine tooth.
float paperlike(float2 q, float seed)
{
    float f = noise(mul(turn(seed * 1.7), q) * float2(46, 420)) * 0.5 + noise(mul(turn(seed * 1.7 + 0.9), q) * float2(380, 60)) * 0.5;
    return 0.90 + 0.12 * f + 0.10 * noise(q * 640 + seed * 9) - 0.05 * noise(q * 17 + seed);
}

/// A house cut from paper. b has its middle at 0 and y down. Its colour, and how much there is of it.
void house(inout float3 c, float2 b, float size, float3 wood, float3 tile, float3 tint, float glow, float t, float px, float seed)
{
    b /= size; px /= size;
    float wall = box(b, float2(0.024, 0.018)), roof = max(abs(b.x) * 0.72 - (b.y + 0.046) * 0.80, b.y + 0.013), pipe = box(b - float2(0.014, -0.036), float2(0.0034, 0.013));
    c *= 1 - 0.30 * smoothstep(0.010, -0.002, min(box(b - float2(0.004, 0.005), float2(0.024, 0.018)), max(abs(b.x - 0.004) * 0.72 - (b.y + 0.041) * 0.80, b.y + 0.008)));
    c = lerp(c, wood * 0.62 * tint, inside(pipe, px)); c = lerp(c, rgb(0xF4F8FC) * tint, inside(box(b - float2(0.014, -0.050), float2(0.0044, 0.0022)), px) * seasons.w);
    c = lerp(c, wood * tint * (b.x > 0.006 ? 0.86 : 1.0) * (0.92 + 0.08 * step(0.12, frac(b.y * 150))), inside(wall, px));
    c *= 1 - 0.35 * inside(wall, px) * smoothstep(0.010, 0.0, b.y + 0.013); // The roof throws a shadow on the wall.
    c = lerp(c, tile * tint * (b.x > 0 ? 0.86 : 1.05), inside(roof, px));
    float win = min(box(b - float2(-0.012, 0.000), float2(0.0050, 0.0056)), box(b - float2(0.0135, 0.000), float2(0.0044, 0.0056))), door = box(b - float2(0.0010, 0.0075), float2(0.0044, 0.0108));
    float bars = min(min(abs(b.x + 0.012), abs(b.x - 0.0135)), abs(b.y)) - 0.0005;
    c = lerp(c, wood * 0.42 * tint, inside(door, px));
    float3 light = rgb(0xFFC45C) * (1.75 + 0.15 * sin(t * 1.9 + seed) * sin(t * 1.1));
    c = lerp(c, lerp(rgb(0x4A5A6A) * tint, light, glow), inside(win, px) * (1 - 0.8 * inside(bars, px)));
    c += rgb(0xFFA63C) * (exp(-max(win, 0) * 70) * 0.26 + exp(-max(win, 0) * 17) * 0.10) * glow;
    float2 m = b - float2(0.014, -0.052); float rise = saturate(-m.y / 0.15), x = m.x - 0.026 * rise * sin(t * 0.42 + seed + rise * 6) - rise * 0.04 * (1 + Wind.x);
    if (m.y < 0 && rise < 1)
    {
        // Rings of smoke, cut out too.
        float u = m.y * 34 + t * 0.55, n = floor(u); float2 g = float2(x / (0.0045 + 0.011 * rise), (frac(u) - 0.5) / 34 / (0.0050 + 0.010 * rise));
        float puff = length(g + float2(0.5 * sin(n * 2.4), 0)) - 0.95;
        c = lerp(c, lerp(rgb(0x8E9CC4), rgb(0xFFFFFF), day) * lerp(0.9, 1, day), saturate(0.5 - puff * 3) * (1 - rise) * smoothstep(0, 0.10, rise) * 0.62);
    }
}

float4 Show(Point v) : SV_Target
{
    float t = Time.x, px = Size.w, h = Sun.w;
    float2 p = place(v.uv);
    day = smoothstep(-5, 12, h); dusk = exp(-pow((h - 2) / 7.5, 2)); night = smoothstep(1, -11, h);
    float s = fmod(Time.z + 0.32, 4); // On its first day a season is already there.
    float4 away = abs(float4(s, s, s, s) - float4(0.5, 1.5, 2.5, 3.5)); away = min(away, 4 - away);
    seasons = saturate(1.15 - away * 1.15); seasons = pow(seasons, 3); seasons /= dot(seasons, 1);

    // ---- Sky, in rings of paper around the sun ----
    float2 sun = float2(Sun.x / Sun.z * 1.15, 0.40 - Sun.y / Sun.z * 0.78);
    float2 moon = float2(Moon.x / Moon.z * 1.15, 0.36 - Moon.y / Moon.z * 0.70);
    float3 top = lerp(rgb(0x0B1230), pick(0x7CC4E8, 0x4FA9E2, 0x8FB9D6, 0xA9C4DC), day), low = lerp(rgb(0x3A4C8A), pick(0xFCE3E4, 0xE3F3F2, 0xFBE3C0, 0xEEF2F8), day);
    top = lerp(top, pick(0x6C5AA8, 0x5A55A8, 0x7A4A86, 0x5F6AAE), dusk * 0.8); low = lerp(low, pick(0xFFB59A, 0xFF9E62, 0xFF9350, 0xFFC2AC), dusk * 0.9);
    float2 lamp = h > -4 ? sun : moon;
    float r = length(p - lamp);
    float wave = r + 0.010 * sin(atan2(p.y - lamp.y, p.x - lamp.x) * 7 + 1);
    float ring_ = floor(wave * 8.5), in_ = frac(wave * 8.5);
    float3 c = lerp(low, top, saturate(ring_ / 8.5 * 1.25));
    c *= 1 - 0.26 * exp(-in_ * 6.5) * (ring_ > 0 ? 1 : 0) * (0.55 + 0.45 * day);
    c *= 1 + 0.10 * smoothstep(0.965, 1.0, in_); // The cut edge of each ring catches the light.
    c *= lerp(1, paperlike(p, ring_), 0.55);
    if (night > 0.01)
    {
        c += (stars(p * 38, 0.35, t) * 0.8 + stars(p * 16 + 3, 0.14, t) * 1.2 + falling(p, t, px)) * night;
        float2 m = moonface((p - moon) / 0.052, Moon.w, px / 0.052);
        c = lerp(c, rgb(0xFFF3D2) * max(m.x, 0.06) * 1.25, m.y * night);
        c += rgb(0x9AB2FF) * (exp(-length(p - moon) * 9) * 0.16 + exp(-length(p - moon) * 3.2) * 0.05) * night;
    }
    float disk = length(p - sun);
    c *= 1 - 0.25 * smoothstep(0.075, 0.052, length(p - sun - float2(0.004, 0.008))) * smoothstep(-8, -2, h);
    c = lerp(c, lerp(rgb(0xFF7A3C), rgb(0xFFF0B8), saturate(h / 22)) * 1.35, inside(disk - 0.055, px) * smoothstep(-9, -4, h));

    // Clouds on their strings of wind.
    [unroll] for (int k = 0; k < 2; k++)
    {
        float2 q = p * float2(1, 1) + float2(t * (0.0045 + 0.003 * k) * (0.6 + abs(Wind.x)) + k * 0.7, 0);
        float each = 0.95, n = floor(q.x / each);
        float2 rr = hash2(float2(n, k + 3.0));
        float2 g = float2((frac(q.x / each) - 0.5) * each - (rr.x - 0.5) * 0.3, p.y - 0.075 - 0.13 * rr.y - 0.03 * k);
        float big = 0.7 + 0.5 * rr.x;
        g /= big;
        float d = 1e3;
        [unroll] for (int j = 0; j < 5; j++) d = min(d, length((g - float2((j - 2) * 0.046, -0.010 - 0.022 * (j == 2) - 0.012 * (j == 1)))) - 0.032 - 0.014 * (j == 2) - 0.007 * (j == 1));
        d = max(d, g.y - 0.012);
        float show = rr.y < 0.35 + Weather.x ? 1 : 0;
        float3 paper = lerp(rgb(0x3A4A7A), rgb(0xFFFFFF), day); paper = lerp(paper, rgb(0xFFD0B8), dusk * 0.7);
        c *= 1 - 0.20 * smoothstep(0.022, -0.004, d - 0.002 + 0) * show * smoothstep(0.0, 0.01, d) ;
        float d2 = 1e3; [unroll] for (int m2 = 0; m2 < 4; m2++) d2 = min(d2, length(g - float2((m2 - 1.5) * 0.040 + 0.008, 0.002 - 0.012 * (m2 == 1))) - 0.022 - 0.008 * (m2 == 1)); d2 = max(d2, g.y - 0.012);
        float3 sheet = paper * paperlike(g, k + 3.0) * (0.86 + 0.05 * smoothstep(0.02, -0.07, g.y)) * (1 + 0.16 * smoothstep(-0.0022, -0.0004, d));
        sheet *= 1 - 0.22 * smoothstep(0.012, 0.0, d2 - 0.0005);
        sheet = lerp(sheet, paper * 1.04 * (1 + 0.10 * smoothstep(-0.0022, -0.0004, d2)), inside(d2, px / big));
        c = lerp(c, sheet, inside(d, px / big) * show);
        float cord = abs(g.x + (rr.x - 0.5) * 0.02) - px * 0.35 / big; c = lerp(c, paper * 0.72, inside(cord, px / big) * step(g.y, -0.05) * show * 0.30); // They hang on threads.
    }

    // A balloon by day.
    {
        float2 b = p - float2(0.46 - frac(t / 260) * 1.9 + 0.5, 0.185 + 0.012 * sin(t * 0.31));
        float globe = length(b * float2(1, b.y > 0 ? 0.80 : 1)) - 0.038;
        float neck = max(abs(b.x) - 0.020 + (b.y - 0.034) * 0.6, abs(b.y - 0.044) - 0.012);
        float d = smin(globe, neck, 0.012);
        float stripe = step(0.5, frac(asin(clamp(b.x / sqrt(max(0.038 * 0.038 - b.y * b.y * 0.64, 1e-5)), -1, 1)) / PI * 4 + 0.25));
        float3 k = lerp(rgb(0xF25F5C), rgb(0xFFF1D0), stripe) * (0.80 + 0.3 * smoothstep(0.03, -0.03, b.x * sign(lamp.x - p.x + 1e-4) * -1));
        float on = smoothstep(-6, 2, h);
        float light = lerp(0.35, 1, day);
        c = lerp(c, k * light, inside(d, px) * on);
        float ropes = min(seg(b, float2(-0.012, 0.050), float2(-0.007, 0.072)), seg(b, float2(0.012, 0.050), float2(0.007, 0.072))) - px * 0.4;
        c = lerp(c, rgb(0x6A4A34) * light, inside(min(ropes, box(b - float2(0, 0.077), float2(0.0085, 0.0065))), px) * on);
    }

    // ---- The layers ----
    float3 far_ = lerp(low, top, 0.35);
    [unroll] for (int i = 0; i < 6; i++)
    {
        float2 q = p + float2(0.012 * sin(t * 0.045) * (i + 1), 0);
        float e = edge(q.x, i);
        float up = e - q.y; // More than 0 is over the edge.
        float4 tr = float4(-1, 0, 0, 0); float2 trs = float2(-1, 0);
        float tall = i == 2 ? 0.030 : i == 3 ? 0.055 : i == 4 ? 0.085 : 0.135, gap = tall * 0.62;
        if (i >= 2)
        {
            float bow = 0.0025 * i * sin(t * 0.8 + q.x * 8) * saturate(up / tall);
            tr = trees(float2(q.x + bow, up + 0.004), gap, tall, i * 3.1);
            trs = trees(float2(q.x + bow - 0.0021 * i, up + 0.004 + 0.0014 * i), gap, tall, i * 3.1).xy;
        }
        float body = max(-up, tr.x);
        // The shadow it throws on what is behind.
        float soft = 0.030 + 0.006 * i;
        float shade = smoothstep(soft, 0, edge(q.x - 0.006, i) - q.y - 0.004) * 0.55;
        shade = max(shade * 1.25, smoothstep(-0.006, 0.004, trs.x) * 0.52);
        c *= 1 - shade * (0.52 + 0.20 * day) * step(body, 0);
        float near = i / 5.0;
        float3 k = i < 2 ? lerp(pick(0x9DB9C9, 0x7FA6B8, 0xA98F8C, 0xB9CBDC), pick(0x7FA79A, 0x5E9A86, 0xB3785A, 0x9DB4CA), i)
            : lerp(pick(0x8DBB74, 0x63A858, 0xD79A4A, 0xDCE6F0), pick(0x3F7F4A, 0x1F6B45, 0x9A4A28, 0xF6FAFF), (i - 2) / 3.0);
        // Snow on the peaks, and in winter on everything.
        if (i < 2)
        {
            float line_ = lerp(0.035, 0.30, seasons.w) * lerp(1, 0.55, seasons.y);
            float cut = line_ + 0.020 * (abs(frac(q.x * 26) * 2 - 1) - 0.5) + 0.02 * noise(float2(q.x * 30, i)) - (e - (i ? 0.33 : 0.24)) * 1.1;
            k = lerp(k, rgb(0xF4F8FC), inside(-up - cut, px * 2));
        }
        if (tr.x > -up && tr.x > 0)
        {
            float a = frac(tr.y * 5.7);
            bool round_ = tr.y >= 1; float fold = frac(tr.z / 10 + 0.35) * 10 - 3.5, sheet = floor(tr.z / 10 + 0.35);
            float3 leaf = round_ ? lerp(pick(0xF7A8C0, 0x4E9A4C, 0xE4672B, 0xE2ECF8), pick(0xFBD3DF, 0x7DB955, 0xF0A93A, 0xF6FAFF), a) : lerp(pick(0x3E7A55, 0x2B6B48, 0x4F6B3E, 0x6F97A4), pick(0x5A9A66, 0x3F8455, 0x6B7F45, 0x9CBCC8), a);
            leaf = lerp(leaf, lerp(rgb(0x6A4632), rgb(0x8A98B0), seasons.w * 0.4), step(1.9, abs(fold)) * 0.95); // The stem.
            // Folded along its middle: one half turns to the light and one away from it.
            float bright = (fold * (lamp.x - p.x) > 0 ? 1.13 : 0.80) * (round_ ? 1 : 0.82 + 0.05 * sheet);
            leaf = lerp(leaf, rgb(0xF6FAFF), seasons.w * (round_ ? smoothstep(0.62, 0.86, tr.w) : smoothstep(1.5, 4.5, sheet)) * step(abs(fold), 1.9) * 0.85); // Snow lies on it.
            k = lerp(k * 0.75, leaf, 0.42 + 0.55 * near) * (0.86 + 0.22 * a) * bright;
            k *= 1 + 0.16 * smoothstep(px * 2.2, px * 0.6, tr.x);
        }
        else k *= (1 + 0.24 * smoothstep(0.0042, 0.0010, -up) + 0.06 * smoothstep(0.020, 0, -up)); // The thickness of its cut edge catches the light.
        k *= paperlike(q, i * 1.3); // Paper has a grain.
        k *= lerp(1, 0.70, smoothstep(0, 0.22, -up));
        // A stream comes down through the meadows, two sheets of blue in a cut.
        if (i == 3 || i == 4)
        {
            float u = -up, mid = (i == 3 ? 0.175 : 0.215) + 0.055 * sin(u * 34 + i * 2.2) + 0.25 * u * (i == 3 ? 0.5 : -0.6), wide = (i == 3 ? 0.0050 : 0.0110) + u * (i == 3 ? 0.060 : 0.115);
            float w = abs(q.x - mid) - wide, flow = sin((q.x - mid) / wide * 2.2 + sin(u * 130 - t * 1.1) * 1.2);
            if (tr.x < 0 && u > 0)
            {
                float3 water = pick(0x6CC3E0, 0x3FA4D8, 0x5C9FC0, 0xBFDDF0);
                water = lerp(water, water * 1.35 + 0.05, smoothstep(0.55, 0.75, flow) * smoothstep(0, 0.25, day + night));
                water *= 1 - 0.42 * smoothstep(0.0, -0.0045, w + 0.0045 + 0.001 * i) * 0 - 0.40 * smoothstep(-0.0060, 0.0, w);
                k = lerp(k, k * 1.18, inside(w - 0.0012, px)); k = lerp(k, water, inside(w, px));
            }
        }
        // The light of the hour.
        float3 tint = lerp(lerp(rgb(0x90A6E4), rgb(0x6C86D2), near) * lerp(0.80, 0.52, near), 1, day);
        tint = lerp(tint, rgb(0xFFB088) * 0.95, dusk * 0.55);
        k *= tint;
        k = lerp(k, far_, (1 - near) * 0.42 * (1 - night * 0.35));
        c = lerp(c, k, inside(-body, px));
        // Houses with lamps in their windows, and smoke.
        float glow = max(night, dusk * 0.8);
        float3 snowy = rgb(0xF4F8FC);
        if (i == 3)
        {
            house(c, q - float2(-0.565, edge(-0.565, 3) - 0.014), 1.0, rgb(0xB5714A), lerp(rgb(0x8A3434), snowy, seasons.w), tint, glow, t, px, 1);
            house(c, q - float2(-0.470, edge(-0.470, 3) - 0.009), 0.72, rgb(0xD9B98C), lerp(rgb(0x5A6C8A), snowy, seasons.w), tint, glow, t, px, 4);
        }
        if (i == 2) house(c, q - float2(0.330, edge(0.330, 2) - 0.007), 0.55, rgb(0xC9A27A), lerp(rgb(0x7A4A3A), snowy, seasons.w), tint, glow, t, px, 7);
        if (i == 4) house(c, q - float2(0.600, edge(0.600, 4) - 0.020), 1.42, rgb(0xC4825A), lerp(rgb(0x3F6A5C), snowy, seasons.w), tint, glow, t, px, 9);
    }

    // Birds, far away by day.
    [unroll] for (int b = 0; b < 5; b++)
    {
        float2 q = p - float2(frac(t * 0.011 + 0.31) * 2.6 - 1.3 - 0.030 * abs(b - 2) , 0.13 + 0.016 * (b - 2) + 0.01 * sin(t * 0.4 + b) + 0.05 * sin(t * 0.07));
        float flap = 0.35 + 0.55 * sin(t * 5 + b * 1.4), w = 0.012;
        float a = abs(q.x);
        float d = abs(q.y + flap * a * (1 - a / w) * 0.9 - a * 0.15) - px * 0.9;
        c = lerp(c, c * 0.25, step(a, w) * inside(d, px) * day * (1 - seasons.w));
    }

    // ---- What is in the air: blossoms, fireflies, leaves or snow ----
    [unroll] for (int j = 0; j < 4; j++)
    {
        float z = 1 + j * 0.55;
        float fall = seasons.w * 0.038 + seasons.z * 0.045 + seasons.x * 0.030;
        float2 q = p * (5.2 / z * 1.6) + float2(-t * (0.05 + 0.12 * Wind.x) + j * 7.7 + 0.25 * sin(t * 0.35 + j + p.y * 4), -t * fall * 4.4 / z);
        float2 n = floor(q), f = frac(q) - 0.5, rr = hash2(n + j * 31);
        f -= (rr - 0.5) * 0.6;
        float unit = px * 5.2 / z * 1.6;
        if (rr.x < 0.30 * seasons.w)
        {
            // Flakes with six arms, cut out with scissors, which turn as they come down.
            float a = t * (0.25 + 0.5 * rr.y) * (rr.y > 0.5 ? 1 : -1) + rr.y * 40, size = 0.050 + 0.066 * rr.y;
            float2 g = mul(turn(a), f) / size; g.x /= 0.45 + 0.55 * abs(cos(t * (0.5 + rr.x) + rr.y * 20));
            float w = atan2(g.y, g.x) * 3 / PI; w = (abs(frac(w + 0.5) - 0.5)) * PI / 3; float2 e = length(g) * float2(cos(w), sin(w));
            float u2 = unit / size, d = max(abs(e.y) - 0.085, e.x - 1);
            float side1 = rr.x * 40 % 1 > 0.5 ? 0.42 : 0.55;
            d = min(d, seg(e, float2(side1, 0), float2(side1 + 0.22, 0.26)) - 0.070); d = min(d, seg(e, float2(side1 * 0.5 + 0.38, 0), float2(side1 * 0.5 + 0.54, 0.17)) - 0.055);
            d = min(d, length(e) - 0.24); d = max(d, 0.10 - length(e));
            float k = smoothstep(u2 * 0.9, -u2 * 0.9, d) * saturate(0.35 / u2);
            float ds = smoothstep(0.35, -0.1, d - 0.05);
            c *= 1 - 0.10 * ds * (1 - k);
            c = lerp(c, lerp(rgb(0xC9D6F6), 1.12, day), k * 0.94);
        }
        else if (rr.y < 0.42 * (seasons.x + seasons.z))
        {
            float a = t * (0.7 + rr.x) + rr.y * 30;
            f = mul(turn(a), f); f.y /= 0.30 + 0.70 * abs(cos(a * 0.8 + 1));
            float d = seasons.z > seasons.x ? max(length(f - float2(0.030, 0)) - 0.062, length(f + float2(0.030, 0)) - 0.062) : length(f * float2(1, 1.45)) - 0.040;
            float3 k = seasons.z > seasons.x ? lerp(rgb(0xE2582A), rgb(0xF2B23A), rr.x * 1.6) : lerp(rgb(0xF9BCD0), rgb(0xFFF0F4), rr.x * 1.6);
            c = lerp(c, k * lerp(0.35, 1, day), smoothstep(unit, -unit, d) * 0.92);
        }
        float glow = seasons.y * max(night, dusk * 0.5);
        if (glow > 0.02 && p.y > 0.40 && rr.x > 0.55)
        {
            float2 g = f - 0.22 * float2(sin(t * 0.5 + rr.y * 40), cos(t * 0.37 + rr.x * 40));
            c += rgb(0xE8FF7A) * exp(-dot(g, g) * 520) * glow * 1.5 * saturate(sin(t * 1.3 + rr.y * 60)) * smoothstep(0.40, 0.55, p.y);
        }
    }
    return shown(c, v.at.xy);
}
