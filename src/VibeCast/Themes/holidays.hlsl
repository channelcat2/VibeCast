// A small town that dresses up for each holiday, and for the season in between. Drawn flat.
#define NEWYEAR 1
#define LUNAR 2
#define VALENTINE 3
#define PATRICK 4
#define EASTER 5
#define FOURTH 6
#define HALLOWEEN 7
#define THANKS 8
#define XMAS 9
#define SPRING 10
#define SUMMER 11
#define AUTUMN 12
#define WINTER 13

struct Dress { float3 top, low, ground, walls, roofs; float snow, light, starry; float3 bulbs[4]; };

Dress dress(int k)
{
    Dress d;
    d.top = rgb(0x0C1538); d.low = rgb(0x4A4E8C); d.ground = rgb(0x20304E); d.walls = rgb(0x4A4668); d.roofs = rgb(0x2C2A48);
    d.snow = 0; d.light = 1; d.starry = 1;
    d.bulbs[0] = rgb(0xFFC25A); d.bulbs[1] = rgb(0xFFC25A); d.bulbs[2] = rgb(0xFFD98A); d.bulbs[3] = rgb(0xFFB040);
    if (k == XMAS) { d.top = rgb(0x081230); d.low = rgb(0x3B5590); d.ground = rgb(0xAFC4EA) * 0.42; d.walls = rgb(0x6A4048); d.roofs = rgb(0x3A2A40); d.snow = 1; d.bulbs[0] = rgb(0xFF3B30); d.bulbs[1] = rgb(0x35D06A); d.bulbs[2] = rgb(0xFFC83A); d.bulbs[3] = rgb(0x3FA0FF); }
    if (k == WINTER) { d.top = rgb(0x0C1A3E); d.low = rgb(0x6E8AC0); d.ground = rgb(0xAFC4EA) * 0.42; d.snow = 1; }
    if (k == NEWYEAR) { d.top = rgb(0x070A20); d.low = rgb(0x3A3A78); d.ground = rgb(0x8FA4D8) * 0.32; d.snow = 0.8; d.bulbs[1] = rgb(0xF2F4FF); d.bulbs[3] = rgb(0xF2F4FF); }
    if (k == LUNAR) { d.top = rgb(0x1E0A28); d.low = rgb(0xA83A3E); d.ground = rgb(0x341626); d.walls = rgb(0x7A2A2E); d.roofs = rgb(0x2C1420); d.bulbs[0] = d.bulbs[2] = rgb(0xFF4A36); }
    if (k == VALENTINE) { d.top = rgb(0x3A2060); d.low = rgb(0xF08AA0); d.ground = rgb(0x5A2A54); d.walls = rgb(0x8A4A70); d.roofs = rgb(0x4A2450); d.starry = 0.5; d.bulbs[0] = rgb(0xFF5A86); d.bulbs[1] = rgb(0xFFD0DC); d.bulbs[2] = rgb(0xFF3A5E); d.bulbs[3] = rgb(0xFFAAC0); }
    if (k == PATRICK) { d.top = rgb(0x1C6A8E); d.low = rgb(0xBFE8C8); d.ground = rgb(0x2E8A48); d.walls = rgb(0xE8E0C8); d.roofs = rgb(0x4A5A50); d.light = 0.25; d.starry = 0; d.bulbs[0] = d.bulbs[2] = rgb(0x4ADE6A); d.bulbs[1] = rgb(0xFFB03A); d.bulbs[3] = rgb(0xF4FFF0); }
    if (k == EASTER || k == SPRING) { d.top = rgb(0x6AB4E8); d.low = rgb(0xFDE4DC); d.ground = rgb(0x7CC46A); d.walls = rgb(0xFBEBD2); d.roofs = rgb(0xD98A7A); d.light = 0.15; d.starry = 0; d.bulbs[0] = rgb(0xFFA8C4); d.bulbs[1] = rgb(0xA8DCFF); d.bulbs[2] = rgb(0xFFF0A0); d.bulbs[3] = rgb(0xC4B0FF); }
    if (k == FOURTH) { d.top = rgb(0x060A24); d.low = rgb(0x34407E); d.ground = rgb(0x1C3A3A); d.bulbs[0] = d.bulbs[2] = rgb(0xFF4040); d.bulbs[1] = rgb(0xF6F8FF); d.bulbs[3] = rgb(0x4A80FF); }
    if (k == HALLOWEEN) { d.top = rgb(0x120A28); d.low = rgb(0xD0622A); d.ground = rgb(0x1A1024); d.walls = rgb(0x2C1E3C); d.roofs = rgb(0x140C20); d.starry = 0.5; d.bulbs[0] = d.bulbs[2] = rgb(0xFF8A20); d.bulbs[1] = rgb(0xA050FF); d.bulbs[3] = rgb(0x70E040); }
    if (k == THANKS || k == AUTUMN) { d.top = rgb(0x4A3868); d.low = rgb(0xFFB060); d.ground = rgb(0x9A5A2A); d.walls = rgb(0x9A5A40); d.roofs = rgb(0x4A2A2C); d.starry = 0.15; d.light = 0.8; d.bulbs[0] = rgb(0xFF8A2A); d.bulbs[2] = rgb(0xE8502A); }
    if (k == SUMMER) { d.top = rgb(0x24306E); d.low = rgb(0xFF9E70); d.ground = rgb(0x2A5A48); d.walls = rgb(0x8A6A70); d.roofs = rgb(0x4A3450); d.starry = 0.35; }
    return d;
}

float land(float x) { return 0.835 - 0.055 * noise(float2(x * 1.3 + 4, 1)) - 0.02 * sin(x * 2.1); }
float back(float x) { return 0.66 - 0.16 * noise(float2(x * 1.1 + 9, 2)) - 0.02 * noise(float2(x * 6, 4)); }

float heart(float2 p) { p.y = -p.y; p.x = abs(p.x); p.y -= 0.25; float a = length(p - float2(0.42, 0.28)) - 0.46; float b = max(dot(p, normalize(float2(1, -1.05))) - 0.53, -(p.y + 9)); float d = min(a, max(b, p.y - 0.30)); return max(d, -10); }

/// Sparks that fly apart from a point, slow down and sink.
float3 burst(float2 p, float t, float seed, float3 a, float3 b)
{
    float n = floor(t + seed), u = frac(t + seed);
    float2 r = hash2(float2(n, seed * 91));
    float2 at = float2((r.x - 0.5) * 1.55, 0.10 + 0.22 * r.y);
    float3 col = lerp(a, b, hash1(n + seed * 7));
    float2 q = p - at;
    if (u < 0.16)
    {
        // On its way up.
        float w = u / 0.16;
        float2 z = p - float2(at.x + 0.012 * sin(w * 9), lerp(0.80, at.y, 1 - (1 - w) * (1 - w)));
        return float3(1, 0.8, 0.5) * exp(-abs(z.x) * 900) * exp(-abs(z.y - 0.015) * 70) * 0.9;
    }
    float v = (u - 0.16) / 0.84, wide = 0.20 * (0.7 + 0.5 * r.x) * (1 - exp(-v * 5.5));
    q.y -= 0.075 * v * v;
    float far = length(q);
    if (far > wide * 1.15 + 0.02) return col * exp(-far * 9) * 0.10 * exp(-v * 6);
    float3 sum = 0;
    float fade = pow(1 - v, 1.4);
    [loop] for (int k = 0; k < 3; k++)
    {
        float many = 26 - k * 7, turned = atan2(q.y, q.x) / (2 * PI) + k * 0.13 + r.y;
        float cell = floor(turned * many), f = (frac(turned * many) - 0.5) / many * 2 * PI * far;
        float reach = wide * (1 - 0.30 * k) * (0.92 + 0.10 * hash(float2(cell, n + k)));
        float tail = saturate((far - reach * (0.45 + 0.4 * v)) / max(reach * (0.55 - 0.4 * v), 1e-4)) * step(far, reach);
        float w = 0.0011 + 0.0008 * (1 - v);
        sum += lerp(col, 1, 0.35 * (k == 2)) * exp(-f * f / (w * w)) * tail * 0.9;
        float d2 = f * f + (far - reach) * (far - reach);
        sum += lerp(col, 1, 0.6) * exp(-d2 / (w * w * 3.2)) * 1.7 * (0.6 + 0.4 * sin(t * 160 + cell * 5));
    }
    return sum * fade + col * exp(-far * 8) * 0.28 * exp(-v * 7);
}

/// A pumpkin with its middle at 0 and about 1 wide. Gives its colour and how far away its edge is.
float4 pumpkin(float2 p, bool face, float t, float px)
{
    float d = length(p * float2(1, 1.22)) - 0.5;
    float rib = abs(cos(asin(clamp(p.x / 0.52, -1, 1)) * 2.6));
    float3 c = lerp(rgb(0x8A3408), rgb(0xF08A28), 0.35 + 0.65 * rib) * (1.0 - 0.45 * saturate(p.y + 0.35));
    float stem = max(abs(p.x - 0.05 * (p.y + 0.4) * -4) - 0.055, abs(p.y + 0.46) - 0.10);
    c = lerp(c, rgb(0x4A6A2A), inside(stem, px));
    if (face)
    {
        float2 e = float2(abs(p.x) - 0.17, p.y + 0.08);
        float eyes = max(abs(e.x) * 1.5 + e.y - 0.075, -e.y - 0.085);
        float2 m = p - float2(0, 0.10);
        float mouth = max(abs(m.y - 0.06 + m.x * m.x * 1.4) - 0.055, abs(m.x) - 0.30);
        mouth = max(mouth, -max(abs(abs(m.x) - 0.10) - 0.035, abs(m.y - 0.02 + m.x * m.x * 1.4) - 0.04));
        float nose = max(abs(p.x) * 1.6 + p.y - 0.05, -p.y - 0.01);
        float g = 0.8 + 0.2 * noise(float2(t * 6, 3));
        c = lerp(c, rgb(0xFFD24A) * 2.0 * g, inside(min(min(eyes, mouth), nose), px));
    }
    return float4(c, min(d, stem));
}

float4 Show(Point v) : SV_Target
{
    float t = Time.x, px = Size.w;
    float2 p = place(v.uv);
    int k = (int)(Holiday.x + 0.5);
    if (k == 0) k = SPRING + (int)floor(Time.z);
    Dress d = dress(k);
    bool fires = k == NEWYEAR || k == FOURTH;
    float3 c = lerp(d.top, d.low, pow(saturate(p.y / 0.72), 1.35));
    c += (stars(p * 38, 0.32, t) * 0.7 + stars(p * 16 + 3, 0.12, t) * 1.1) * d.starry * saturate(1 - p.y * 1.5);

    // ---- The moon, or the sun of a spring day ----
    bool bright = d.starry < 0.01;
    float2 orb = k == HALLOWEEN ? float2(0.42, 0.20) : float2(0.55, 0.17);
    float big = k == HALLOWEEN ? 0.125 : 0.048;
    float2 q = (p - orb) / big;
    if (bright) { c += rgb(0xFFF4C8) * (inside(length(p - orb) - 0.05, px) * 0.8 + exp(-length(p - orb) * 7) * 0.25); }
    else if (!fires && k != LUNAR)
    {
        float2 m = moonface(q, k == HALLOWEEN ? 0.5 : max(0.12, Moon.w), px / big);
        float3 tone = k == HALLOWEEN ? rgb(0xFFD08A) : rgb(0xFFF6E0);
        c = lerp(c, tone * max(m.x, 0.05) * 1.1, m.y);
        c += tone * exp(-max(length(p - orb) - big, 0) * 11) * (k == HALLOWEEN ? 0.24 : 0.12);
    }
    if (k == PATRICK)
    {
        float r = length(p - float2(-0.30, 0.98));
        float w = (r - 0.70) / 0.13;
        if (w > 0 && w < 1) c = lerp(c, saturate(abs(frac(float3(0.0, 0.667, 0.333) + (1 - w) * 0.80) * 6 - 3) - 1) * 0.9 + 0.1, 0.42 * smoothstep(0, 0.12, w) * smoothstep(1, 0.88, w));
    }
    // Clouds, thin.
    float n = clouds(p * float2(1.6, 6) + float2(t * 0.012, 0), 4);
    c = lerp(c, bright ? float3(1, 1, 1) : d.low * 1.15 + 0.01, smoothstep(0.48, 0.80, n) * (bright ? 0.75 : 0.35) * smoothstep(0.65, 0.1, p.y));

    // ---- Things in the sky ----
    if (fires)
    {
        float3 a = k == NEWYEAR ? rgb(0xFFC24A) : rgb(0xFF4438), b = k == NEWYEAR ? rgb(0x9AB8FF) : rgb(0x5A8CFF);
        [loop] for (int i = 0; i < 6; i++) c += burst(p, t * 0.23, i / 6.0 + 0.01, i % 3 == 2 ? (k == NEWYEAR ? rgb(0xFF6AA0) : rgb(0xF6F8FF)) : a, i % 2 ? b : a);
    }
    if (k == XMAS)
    {
        // Somebody comes past now and then.
        float u = frac(t / 75 + 0.55) * 75;
        float2 s = p - float2(0.95 - u * 0.11, 0.24 - 0.10 * sin(u * 0.17));
        s = mul(turn(-0.10 * cos(u * 0.17)), s);
        float dark = 1e3;
        [loop] for (int i = 0; i < 4; i++)
        {
            float2 r = s - float2(-0.034 * i - 0.045, -0.004 + 0.0035 * sin(t * 9 + i * 1.8));
            dark = min(dark, length(r * float2(0.62, 1.3)) - 0.0062);
            dark = min(dark, min(seg(r, float2(-0.007, -0.002), float2(-0.012, -0.012)), seg(r, float2(-0.012, -0.012), float2(-0.016, -0.010))) - 0.0022);
            float leg = 0.006 * sin(t * 9 + i * 1.8);
            dark = min(dark, min(seg(r, float2(-0.006, 0.002), float2(-0.010 - leg, 0.013)), seg(r, float2(0.006, 0.002), float2(0.010 + leg, 0.013))) - 0.0010);
            dark = min(dark, min(seg(r, float2(-0.012, -0.012), float2(-0.010, -0.021)), seg(r, float2(-0.011, -0.017), float2(-0.006, -0.021))) - 0.0008);
        }
        dark = min(dark, seg(s, float2(-0.14, -0.004), float2(0.0, 0.0)) - 0.0006);
        dark = min(dark, max(box(s - float2(0.014, 0.001), float2(0.016, 0.008)), -(length(s - float2(0.008, -0.010)) - 0.008)));
        dark = min(dark, length(s - float2(0.012, -0.010)) - 0.0065);
        dark = min(dark, length(s - float2(0.025, -0.009)) - 0.008);
        dark = min(dark, seg(s, float2(-0.004, 0.013), float2(0.032, 0.013)) - 0.0012);
        c = lerp(c, rgb(0x05070F), inside(dark, px));
        c += float3(1.0, 0.10, 0.06) * exp(-length(s - float2(-0.164, -0.013)) * 420) * 1.6;
        float2 g = s - float2(0.03, 0);
        c += rgb(0xFFD98A) * step(0, g.x) * exp(-g.x * 9) * exp(-abs(g.y + 0.012 * sin(g.x * 30 - t * 3)) * 90) * pow(noise(float2(g.x * 160 + t * 9, g.y * 260)), 5) * 5;
    }
    if (k == HALLOWEEN)
        [loop] for (int i = 0; i < 9; i++)
        {
            float2 r = hash2(float2(i, 5));
            float z = 0.5 + 0.8 * r.x;
            float2 b = p - float2(frac(r.y + t * (0.018 + 0.02 * r.x)) * 2.4 - 1.2, 0.07 + 0.28 * r.x + 0.03 * sin(t * (0.7 + r.y) + i * 2));
            b /= 0.030 * z;
            float x = abs(b.x), flap = 0.55 * sin(t * (9 + 3 * r.y) + i);
            float wing = max(abs(b.y + flap * x * 0.8 - 0.20 * sin(x * 3.1)) - 0.36 * (1 - x) - 0.05, x - 1);
            wing = max(wing, -(length(float2(x - 0.52, b.y + flap * x * 0.8 - 0.42)) - 0.27));
            float body = min(length(b * float2(1.5, 0.9)) - 0.24, max(abs(abs(b.x) - 0.10) * 2 + (-b.y - 0.38), b.y));
            c = lerp(c, rgb(0x0A0614), inside(min(wing, body), px / (0.030 * z)));
        }
    if (k == LUNAR || k == VALENTINE)
        [loop] for (int i = 0; i < 16; i++)
        {
            float2 r = hash2(float2(i, k)); float z = 0.35 + 0.9 * r.y * r.y;
            float rise = frac(r.x * 7.1 + t * 0.012 * (0.6 + z));
            float2 b = p - float2((frac(r.x * 13.7 + r.y * 3) - 0.5) * 1.8 + 0.03 * sin(t * 0.4 + i), 0.95 - rise * 1.1);
            float show = smoothstep(0, 0.15, rise) * smoothstep(1, 0.85, rise);
            if (k == LUNAR)
            {
                b /= 0.038 * z;
                float s = length(b * float2(0.92, 1.12)) - 0.60, rib = 0.75 + 0.25 * cos(asin(clamp(b.x / 0.66, -1, 1)) * 8);
                float caps = box(b - float2(0, clamp(b.y, -1, 1) > 0 ? 0.53 : -0.53), float2(0.24, 0.05));
                float tassel = max(abs(b.x) - 0.05 - 0.03 * (b.y - 0.6), abs(b.y - 0.85) - 0.25);
                float3 red = lerp(rgb(0xE02818), rgb(0xFFB23A), exp(-dot(b, b) * 3.2)) * rib * 1.5;
                float u = px / (0.038 * z);
                c = lerp(c, red, inside(s, u) * show);
                c = lerp(c, rgb(0xF2B030), max(inside(caps, u), inside(tassel, u) * 0.9) * show);
                c += rgb(0xFF6A2A) * exp(-max(s, 0) * 1.6) * 0.09 * z * show;
            }
            else
            {
                b = mul(turn(0.25 * sin(t * 0.6 + i)), b) / (0.034 * z);
                float h = heart(b);
                c = lerp(c, lerp(rgb(0xFF3A62), rgb(0xFFB6C8), r.x) * (1.0 - 0.35 * b.y), inside(h, px / (0.034 * z)) * show * 0.88);
            }
        }

    // ---- The hills, and the town on them ----
    float e = back(p.x);
    float3 hill = lerp(d.ground, d.low, 0.45) * (0.75 + 0.25 * smoothstep(0.1, 0, p.y - e));
    c = lerp(c, lerp(hill, lerp(d.low, 1, 0.25) * 0.62, d.snow * 0.7), inside(e - p.y, px));
    [loop] for (int row = 0; row < 2; row++)
    {
        float wide = row ? 0.215 : 0.125;
        float cell = floor(p.x / wide);
        [loop] for (int j = -1; j <= 1; j++)
        {
            float id = cell + j;
            float2 r = hash2(float2(id, row * 17 + 3));
            float mid = (id + 0.5) * wide, base = row ? land(mid) + 0.012 : back(mid) + 0.035;
            float w = wide * (0.30 + 0.12 * r.x), h = (row ? 0.115 : 0.055) * (0.75 + 0.7 * r.y);
            bool church = row == 1 && abs(id - 2) < 0.5;
            if (church) { w *= 0.72; h *= 1.35; }
            if (row == 1 && abs(id + 1) < 0.5) continue; // The square, with what stands on it.
            float2 b = p - float2(mid, base);
            float wall = max(abs(b.x) - w, max(b.y, -b.y - h));
            float steep = church ? 2.2 : 0.75 + 0.35 * r.x;
            float roof = max((abs(b.x) - w * 1.14) * steep - (-b.y - h) * -1, -(b.y + h) * -1 );
            roof = max((abs(b.x) * steep + (-b.y - h)) - w * 1.14 * steep, b.y + h - 0.004);
            float pipe = box(b - float2(w * 0.5, -h - w * 0.55), float2(w * 0.10, w * 0.42));
            float dim = row ? 1 : 0.62;
            float3 wc = lerp(d.walls * 1.15, lerp(d.walls * 0.7, d.low * 0.45, 0.35), r.x) * dim * (0.70 + 0.30 * saturate(1 + b.y / h));
            wc = lerp(wc, d.low * 0.55, row ? 0 : 0.35);
            float3 rc = lerp(lerp(d.roofs, d.roofs.gbr, r.y * 0.4), d.low * 0.5, row ? 0 : 0.3);
            c = lerp(c, rc * 0.8, inside(pipe, px));
            c = lerp(c, wc, inside(wall, px));
            c = lerp(c, rc, inside(roof, px));
            // Snow on the roof.
            float cap = max(roof, -(roof + 0.0085 + 0.004 * noise(float2(b.x * 90, id))));
            c = lerp(c, lerp(rgb(0xE8F0FF), d.low, 0.25) * 0.72 * dim, inside(cap, px) * step(0.5, d.snow));
            // Windows.
            float2 g = float2(w * 0.62, 0.036 * (row ? 1 : 0.62)), at = float2(b.x / g.x, (-b.y - 0.014) / g.y);
            float2 cc = floor(at), f = (frac(at) - 0.5) * g;
            if (abs(at.x) < 1 && at.y > 0 && (cc.y + 1) * g.y < h - 0.005)
            {
                float lamp = step(0.22, hash(float2(id * 7 + cc.x, cc.y + row * 5 + floor(t / 37 + hash1(id)))));
                float2 s = float2(g.x * 0.22, g.y * 0.32);
                float win = box(f, s);
                float bars = min(abs(f.x), abs(f.y)) - px * 0.35;
                float3 glow = lerp(rgb(0x1C2036), rgb(0xFFC25E) * (1.15 + 0.10 * sin(t * 0.7 + id)), lamp * max(d.light, 0.0));
                if (bright) glow = rgb(0x8AB4D0);
                c = lerp(c, glow * dim * 1.1, inside(win, px) * (1 - inside(bars, px) * 0.55));
                c += rgb(0xFFA040) * exp(-max(win, 0) * 110) * lamp * d.light * 0.13 * dim * inside(wall, px);
            }
            // Lights along the roof.
            if (d.snow > 0.5 && row == 1 || k == HALLOWEEN && row == 1)
            {
                float along = b.x / 0.0135, i = floor(along), x = (i + 0.5) * 0.0135;
                float2 z = b - float2(x, -h - (w * 1.14 - abs(x)) * steep + 0.006);
                if (abs(x) < w * 1.12)
                {
                    float3 bulb = d.bulbs[(uint)(i + 400) % 4];
                    float on = 0.55 + 0.45 * sin(t * 2.2 + i * 2.1);
                    c += bulb * (exp(-dot(z, z) * 160000) * 2.2 + exp(-length(z) * 130) * 0.30) * on;
                }
            }
            if (church) { float2 z = b - float2(0, -h * 0.66); float round_ = length(z) - 0.012; c = lerp(c, rgb(0xFFE0A0) * max(d.light, 0.5), inside(round_, px)); float a = t * 0.02; c = lerp(c, 0.02, inside(min(seg(z, 0, 0.008 * float2(sin(a), -cos(a))), seg(z, 0, 0.006 * float2(sin(a * 12), -cos(a * 12)))) - px * 0.4, px)); }
        }
    }
    float g = land(p.x);
    float3 soil = d.ground * (1.05 - 0.55 * smoothstep(0, 0.2, p.y - g)) * (0.92 + 0.16 * noise(p * float2(60, 260)));
    if (d.snow > 0.5) soil += float3(0.7, 0.8, 1.1) * pow(noise(p * 420), 14) * 1.2;
    c = lerp(c, soil, inside(g - p.y, px));
    // Light from the windows lies on the ground.
    c += rgb(0xFF9A40) * d.light * 0.050 * smoothstep(0.075, 0, abs(p.y - g - 0.02)) * inside(g - p.y, px);

    // ---- The square: the tree, or what belongs to the day ----
    float2 s = p - float2(-0.107, land(-0.107) + 0.012);
    if (k == XMAS || k == WINTER || k == NEWYEAR)
    {
        float y = -s.y / 0.36, tier = frac(y * 6.2);
        float w = 0.105 * (1.03 - y) * (0.66 + 0.34 * (1 - tier)) + 0.003 * sin(s.y * 700);
        float trunk = max(abs(s.x) - 0.009, abs(s.y + 0.010) - 0.012);
        float tr = y > 0.05 && y < 1 ? abs(s.x) - w : 1;
        c = lerp(c, rgb(0x3A2418), inside(trunk, px));
        float3 green = lerp(rgb(0x0C3A2A), rgb(0x1E6A44), 1 - tier) * (0.75 + 0.4 * noise(s * 260));
        green = lerp(green, rgb(0xDCE8FF) * 0.6, smoothstep(0.72, 0.95, 1 - tier + 0.25 * noise(s * 90)) * 0.55);
        c = lerp(c, green, inside(tr, px));
        if (k != WINTER)
        {
            float2 gg = float2(s.x / 0.017 + 0.5 * (floor(-s.y / 0.019) % 2), -s.y / 0.019), i = floor(gg), f = (frac(gg) - 0.5) * 0.018;
            float2 r = hash2(i + 7);
            float cy = (i.y + 0.5) * 0.019 / 0.36;
            if (abs(s.x) < 0.098 * (1.0 - cy) && cy > 0.07 && cy < 0.95 && r.x > 0.25)
            {
                float3 bulb = d.bulbs[(uint)(r.y * 3.99)];
                f -= (r - 0.5) * 0.006;
                c += bulb * (exp(-dot(f, f) * 130000) * 2.4 + exp(-length(f) * 190) * 0.45) * (0.60 + 0.40 * sin(t * (1 + r.x * 1.6) + r.y * 40));
            }
            float2 z = s + float2(0, 0.372);
            float a = atan2(z.x, -z.y), star = length(z) - 0.017 * (0.62 + 0.38 * cos(a * 5));
            c = lerp(c, rgb(0xFFE48A) * 1.8, inside(star, px));
            c += rgb(0xFFC850) * exp(-length(z) * 24) * 0.42;
        }
        // A snowman beside it.
        float2 m = s - float2(0.155, 0.004);
        float sn = min(min(length(m + float2(0, 0.018)) - 0.024, length(m + float2(0, 0.050)) - 0.017), length(m + float2(0, 0.075)) - 0.012);
        c = lerp(c, lerp(rgb(0xF2F6FF), rgb(0x6A86C0), saturate(m.x * 26 + 0.45)) * 0.85, inside(sn, px));
        float hat = min(box(m + float2(0, 0.096), float2(0.0085, 0.009)), box(m + float2(0, 0.086), float2(0.015, 0.0018)));
        c = lerp(c, 0.012, inside(min(hat, min(length(float2(abs(m.x) - 0.0045, m.y + 0.077)) - 0.0015, length(float2(m.x, frac((m.y + 0.06) / 0.011) * 0.011 - 0.0055)) - (m.y < -0.034 && m.y > -0.062 ? 0.0015 : -1))), px));
        c = lerp(c, rgb(0xF07020), inside(max(abs(m.y + 0.0735) - 0.0022 * (1 - m.x / 0.012), max(-m.x, m.x - 0.012)), px));
        c = lerp(c, rgb(0xD03030), inside(min(box(m + float2(0, 0.0635), float2(0.0125, 0.0028)), box(m - float2(0.007, -0.054), float2(0.003, 0.009))), px));
    }
    if (k == HALLOWEEN || k == THANKS || k == AUTUMN)
    {
        [loop] for (int i = 0; i < 9; i++)
        {
            float2 r = hash2(float2(i, 41));
            float x = -0.80 + i * 0.20 + 0.08 * r.x, z = 0.036 + 0.030 * r.y;
            float2 b = (p - float2(x, land(x) + 0.020 + 0.045 * r.x)) / z;
            float4 u = pumpkin(b, k == HALLOWEEN, t + i * 9, px / z);
            if (k == HALLOWEEN) c += rgb(0xFF8A20) * exp(-max(length(b) - 0.4, 0) * 2.6) * 0.16;
            c = lerp(c, u.rgb * (k == HALLOWEEN ? 0.75 : 0.95), inside(u.a, px / z));
        }
    }
    if (k == HALLOWEEN || k == THANKS || k == AUTUMN || k == SPRING || k == EASTER || k == SUMMER || k == VALENTINE || k == LUNAR)
    {
        // One old tree: bare, in leaf or in blossom.
        float y = -s.y;
        float bend = 0.022 * sin(y * 9);
        float wood = max(abs(s.x - bend) - 0.013 * (1.35 - y * 3.4), max(-y, y - 0.30));
        [loop] for (int i = 0; i < 9; i++)
        {
            float h = 0.09 + 0.024 * i, side = i % 2 ? 1 : -1; float2 a = float2(0.022 * sin(h * 9), -h), b = a + float2(side * (0.115 - 0.006 * i), -0.050 - 0.006 * i);
            float2 m = (a + b) / 2 + float2(0, 0.018);
            wood = min(wood, min(seg(s, a, m) - 0.0042, seg(s, m, b) - 0.0026));
            wood = min(wood, seg(s, m, m + float2(side * 0.020, -0.045)) - 0.0018);
        }
        c = lerp(c, k == HALLOWEEN ? rgb(0x0A0612) : rgb(0x3A2420) * (bright ? 1.5 : 0.8), inside(wood, px));
        if (k != HALLOWEEN)
        {
            float crown = length((s + float2(0, 0.245)) * float2(0.80, 1)) - 0.115 + 0.040 * (noise(s * 34 + 0.4 * sin(t * 0.7)) - 0.5) * 2;
            float leaf = clouds(s * 75 + float2(sin(t * 0.9 + s.y * 30), 0) * 0.5, 3) * 1.14;
            float3 a = k == SUMMER ? rgb(0x2E6A40) : k == THANKS || k == AUTUMN ? rgb(0xC8481E) : k == LUNAR ? rgb(0xE05A7A) : rgb(0xF090B4), b = k == SUMMER ? rgb(0x6AA850) : k == THANKS || k == AUTUMN ? rgb(0xF5B040) : rgb(0xFFDDE8);
            c = lerp(c, lerp(a, b, leaf) * (bright ? 1.0 : 0.72) * (1.05 + s.y * 0.9 + 0.2), smoothstep(0.004, -0.004, crown + 0.05 * (leaf - 0.42)));
        }
    }
    if (k == EASTER)
        [loop] for (int i = 0; i < 12; i++)
        {
            float2 r = hash2(float2(i, 77)); float x = -0.84 + i * 0.152 + 0.05 * r.x, z = 0.030 + 0.012 * r.y;
            float2 b = mul(turn((r.x - 0.5) * 0.7), p - float2(x, land(x) + 0.018 + 0.05 * r.y)) / z;
            float egg = length(b * float2(1.28 + 0.22 * -b.y, 1)) - 0.62;
            float3 u = d.bulbs[(uint)i % 4], w = d.bulbs[(uint)(i + 2) % 4];
            float band = step(0.5, frac(b.y * 2.1 + (i % 3 == 0 ? 0.14 * abs(frac(b.x * 3) * 2 - 1) : 0)));
            if (i % 3 == 1) band = step(length(frac(b * 3.2) - 0.5), 0.26);
            c = lerp(c, lerp(u, lerp(w, 1, 0.3), band) * (0.95 - 0.35 * b.x), inside(egg, px / z));
        }
    if (k == PATRICK)
    {
        float2 b = (p - float2(0.345, land(0.345) - 0.012)) / 0.055;
        float pot = max(length(b * float2(1, 1.1)) - 0.72, -b.y - 0.42);
        float gold = 1e3;
        [loop] for (int i = 0; i < 9; i++) gold = min(gold, length((b - float2((i - 4) * 0.13, -0.48 - 0.16 * (1 - pow((i - 4) / 4.0, 2)) - 0.05 * (i % 2)))) - 0.15);
        c += rgb(0xFFD040) * exp(-length(b + float2(0, 0.5)) * 1.7) * 0.30;
        c = lerp(c, rgb(0xFFC83A) * (0.85 + 0.5 * pow(noise(b * 9 + t * 0.6), 3)), inside(gold, px / 0.055));
        c = lerp(c, rgb(0x20242C) * (1 - 0.5 * b.x), inside(min(pot, box(b + float2(0, 0.42), float2(0.74, 0.07))), px / 0.055));
    }

    // ---- Lights on a string over the street ----
    [loop] for (int w = 0; w < 2; w++)
    {
        float span = w ? 0.74 : 0.92, x = p.x / span + 0.5 + w * 0.37, i = floor(x), f = frac(x);
        float sway = 0.004 * sin(t * 0.6 + i * 2 + w);
        float hang = (w ? 0.030 : 0.012) + (w ? 0.075 : 0.105) * 4 * f * (1 - f) + sway * sin(PI * f);
        c = lerp(c, c * 0.35, inside(abs(p.y - hang) * 0.92 - px * 0.5, px) * 0.8);
        const float many = w ? 15 : 19;
        float m = floor(f * many), at = (m + 0.5) / many;
        float2 z = float2((f - at) * span, p.y - ((w ? 0.030 : 0.012) + (w ? 0.075 : 0.105) * 4 * at * (1 - at) + sway * sin(PI * at)) - 0.009);
        float3 bulb = d.bulbs[(uint)(m + w) % 4];
        if (bright || k == FOURTH && w == 1)
        {
            // Small flags instead.
            float flag = max(abs(z.x) * 1.9 + z.y - 0.017, -z.y - 0.009);
            c = lerp(c, bulb * (bright ? 0.95 : 0.5), inside(flag, px));
        }
        else
        {
            float on = 0.75 + 0.25 * sin(t * 1.6 + m * 1.9 + w * 2);
            float shape = length(z * float2(1.25, 0.85)) - 0.0056;
            c = lerp(c, lerp(bulb, 1, 0.25) * 1.7 * on, inside(shape, px));
            float aside = saturate(1 - pow((f - at) * many * 2, 2)); // Fades out before the light of the next one begins.
            c += bulb * exp(-length(z) * 95) * 0.55 * on * aside;
        }
    }

    // ---- What is in the air ----
    bool leaves = k == THANKS || k == AUTUMN || k == HALLOWEEN, petals = k == EASTER || k == SPRING || k == LUNAR, clover = k == PATRICK;
    [loop] for (int l = 0; l < 5; l++)
    {
        float z = 1 + l * 0.6, many = 8.5 / z;
        float fall = d.snow > 0.5 ? 0.055 : 0.035;
        float2 u = p * many + float2(-t * 0.05 * (1 + Wind.x) * 2 + l * 7.7 + 0.3 * sin(t * 0.4 + l + p.y * 4), -t * fall * many / z * 1.6), i = floor(u), f = frac(u) - 0.5, r = hash2(i + l * 31);
        f -= (r - 0.5) * 0.6;
        float unit = px * many;
        if (d.snow > 0.5) { if (r.x < 0.75) { float w = 0.022 + 0.026 * r.y; c = lerp(c, rgb(0xEAF2FF) * 0.95, smoothstep(w + unit, w - unit * 1.5 - 0.012, length(f)) * 0.80); } }
        else if ((leaves || petals || clover) && r.x < (leaves ? 0.40 : 0.28))
        {
            float a = t * (0.7 + r.y) + r.x * 90;
            f = mul(turn(a), f); f.y /= 0.30 + 0.70 * abs(cos(a * 0.8 + 1));
            float s2; float3 col;
            if (leaves) { s2 = max(length(f - float2(0.036, 0)) - 0.074, length(f + float2(0.036, 0)) - 0.074); col = lerp(rgb(0xD8481E), rgb(0xF5B23A), r.y) * (k == HALLOWEEN ? 0.55 : 0.9); }
            else if (petals) { s2 = length(f * float2(1, 1.5)) - 0.042; col = lerp(rgb(0xF9B0CA), rgb(0xFFF2F6), r.y); }
            else { float q3 = atan2(f.y, f.x); s2 = length(f) - 0.060 * (0.45 + 0.55 * abs(cos(q3 * 1.5))); col = lerp(rgb(0x2FA84E), rgb(0x7ADB74), r.y); }
            c = lerp(c, col, smoothstep(unit, -unit, s2) * 0.92);
        }
        else if (k == SUMMER && r.y > 0.72 && p.y > 0.35)
        {
            float2 h = f - 0.2 * float2(sin(t * 0.5 + r.x * 90), cos(t * 0.37 + r.x * 70));
            c += rgb(0xE8FF7A) * exp(-dot(h, h) * 700) * 1.4 * saturate(sin(t * 1.3 + r.x * 200)) * smoothstep(0.35, 0.5, p.y);
        }
    }
    if (k == HALLOWEEN) c = lerp(c, rgb(0x6A4A88) * 0.55, smoothstep(0.35, 0.85, clouds(float2(p.x * 1.8 - t * 0.03, p.y * 7), 4)) * smoothstep(0.62, 0.9, p.y) * 0.8);
    return shown(c, v.at.xy);
}
