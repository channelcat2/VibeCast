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

/// How far p, with the ground at 0 and up being more, is inside of a tree. Firs stand among round ones.
float2 trees(float2 p, float step_, float tall, float seed)
{
    float2 best = float2(-1, 0);
    float i = floor(p.x / step_);
    [unroll] for (int k = -1; k <= 1; k++)
    {
        float n = i + k;
        float2 r = hash2(float2(n, seed));
        if (r.x < 0.28) continue;
        float h = tall * (0.55 + 0.6 * r.y), x = p.x - (n + 0.25 + 0.5 * r.x) * step_, y = p.y / h;
        float d;
        if (!leafy(r.y))
        {
            float tier = frac(saturate(y) * 4 - 0.4);
            d = y > 1 || y < 0 ? -1 : (y < 0.12 ? h * 0.022 - abs(x) : h * 0.25 * (1.06 - y) * (0.60 + 0.40 * (1 - tier)) - abs(x));
        }
        else
        {
            float leaf = h * 0.27 - length(float2(x, (p.y - h * 0.66) * 0.80)) + 0.012 * h * sin(atan2(p.y - h * 0.66, x) * 9);
            d = max(leaf, y < 0.6 && y > 0 ? h * 0.024 - abs(x) : -1);
        }
        if (d > best.x) best = float2(d, r.y + (leafy(r.y) ? 1 : 0));
    }
    return best;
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
    float3 top = lerp(rgb(0x0B1230), pick(0x7CC4E8, 0x4FA9E2, 0x8FB9D6, 0xA9C4DC), day), low = lerp(rgb(0x2A3A6B), pick(0xFCE3E4, 0xE3F3F2, 0xFBE3C0, 0xEEF2F8), day);
    top = lerp(top, pick(0x6C5AA8, 0x5A55A8, 0x7A4A86, 0x5F6AAE), dusk * 0.8); low = lerp(low, pick(0xFFB59A, 0xFF9E62, 0xFF9350, 0xFFC2AC), dusk * 0.9);
    float2 lamp = h > -4 ? sun : moon;
    float r = length(p - lamp);
    float wave = r + 0.010 * sin(atan2(p.y - lamp.y, p.x - lamp.x) * 7 + 1);
    float ring_ = floor(wave * 8.5), in_ = frac(wave * 8.5);
    float3 c = lerp(low, top, saturate(ring_ / 8.5 * 1.25));
    c *= 1 - 0.13 * exp(-in_ * 8) * (ring_ > 0 ? 1 : 0) * (0.4 + 0.6 * day);
    if (night > 0.01)
    {
        c += (stars(p * 38, 0.35, t) * 0.8 + stars(p * 16 + 3, 0.14, t) * 1.2 + falling(p, t, px)) * night;
        float2 m = moonface((p - moon) / 0.052, Moon.w, px / 0.052);
        c = lerp(c, rgb(0xFFF3D2) * max(m.x, 0.06) * 1.25, m.y * night);
        c += rgb(0x9AB2FF) * exp(-length(p - moon) * 9) * 0.10 * night;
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
        c = lerp(c, paper * (0.90 + 0.12 * smoothstep(0.02, -0.07, g.y)), inside(d, px / big) * show * 0.95);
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
        float2 tr = float2(-1, 0), trs = float2(-1, 0);
        float tall = i == 2 ? 0.030 : i == 3 ? 0.055 : i == 4 ? 0.085 : 0.135, gap = tall * 0.62;
        if (i >= 2)
        {
            float bow = 0.0025 * i * sin(t * 0.8 + q.x * 8) * saturate(up / tall);
            tr = trees(float2(q.x + bow, up + 0.004), gap, tall, i * 3.1);
            trs = trees(float2(q.x + bow - 0.004 * i * 0.35, up + 0.004 - 0.003 * i * 0.35), gap, tall, i * 3.1);
        }
        float body = max(-up, tr.x);
        // The shadow it throws on what is behind.
        float soft = 0.030 + 0.006 * i;
        float shade = smoothstep(soft, 0, edge(q.x - 0.006, i) - q.y - 0.004) * 0.55;
        shade = max(shade, smoothstep(-0.006, 0.004, trs.x) * 0.38);
        c *= 1 - shade * (0.22 + 0.32 * day) * step(body, 0);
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
            bool round_ = tr.y >= 1;
            float3 leaf = round_ ? lerp(pick(0xF7A8C0, 0x4E9A4C, 0xE4672B, 0xC9D6E4), pick(0xFBD3DF, 0x7DB955, 0xF0A93A, 0xE8F0F8), a) : lerp(pick(0x3E7A55, 0x2B6B48, 0x4F6B3E, 0x8FA9B8), pick(0x5A9A66, 0x3F8455, 0x6B7F45, 0xDCE8F2), a);
            k = lerp(k * 0.75, leaf, 0.35 + 0.55 * near) * (0.86 + 0.22 * a);
        }
        else k *= 1 + 0.10 * smoothstep(0.012, 0, -up); // Its edge catches the light.
        k *= 0.94 + 0.12 * noise(float2(q.x * 420, q.y * 420)); // Paper has a grain.
        k *= lerp(1, 0.80, smoothstep(0, 0.25, -up));
        // The light of the hour.
        float3 tint = lerp(rgb(0x7C92CC) * lerp(0.80, 0.34, near), 1, day);
        tint = lerp(tint, rgb(0xFFB088) * 0.95, dusk * 0.55);
        k *= tint;
        k = lerp(k, far_, (1 - near) * 0.42 * (1 - night * 0.35));
        c = lerp(c, k, inside(-body, px));
        // A hut with a lamp in its window, and smoke.
        if (i == 3)
        {
            float2 b = q - float2(-0.565, edge(-0.565, 3) - 0.014);
            float wall = box(b, float2(0.024, 0.018)), roof = max(abs(b.x) * 0.72 - (b.y + 0.044) * 0.80, b.y + 0.014);
            float pipe = box(b - float2(0.014, -0.036), float2(0.0032, 0.012));
            float3 wood = rgb(0xA5653F) * tint, tile = lerp(rgb(0x7A3030), rgb(0xF4F8FC), seasons.w) * tint;
            c = lerp(c, tile * 0.7, inside(pipe, px));
            c = lerp(c, wood, inside(wall, px));
            c = lerp(c, tile, inside(roof, px));
            float glow = max(night, dusk * 0.8);
            float win = box(b - float2(-0.008, 0.001), float2(0.0055, 0.0055));
            c = lerp(c, lerp(rgb(0x4A3A34), rgb(0xFFC860) * 1.7, glow), inside(win, px));
            c += rgb(0xFFB040) * exp(-max(win, 0) * 55) * glow * 0.20;
            float2 m = b - float2(0.014, -0.048);
            float rise = saturate(-m.y / 0.12);
            float x = m.x - 0.020 * rise * sin(t * 0.5 + rise * 7) - rise * 0.03 * (1 + Wind.x);
            float smoke = step(m.y, 0) * (1 - rise) * smoothstep(0.004 + 0.014 * rise, 0, abs(x)) * (0.4 + 0.6 * noise(float2(x * 60, m.y * 60 + t * 1.1)));
            c = lerp(c, lerp(rgb(0x8090B8), 1, day), smoke * 0.45);
        }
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
        float fall = seasons.w * 0.050 + seasons.z * 0.045 + seasons.x * 0.030;
        float2 q = p * (5.2 / z * 1.6) + float2(-t * (0.05 + 0.12 * Wind.x) + j * 7.7 + 0.25 * sin(t * 0.35 + j + p.y * 4), -t * fall * 4.4 / z);
        float2 n = floor(q), f = frac(q) - 0.5, rr = hash2(n + j * 31);
        f -= (rr - 0.5) * 0.6;
        float unit = px * 5.2 / z * 1.6;
        if (rr.x < 0.62 * max(seasons.w, 0.0)) { float d = length(f) - 0.030 - 0.03 * rr.y; c = lerp(c, lerp(rgb(0xAFC0E8), 1.1, day), smoothstep(unit * 1.5, -unit, d) * 0.80); }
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
