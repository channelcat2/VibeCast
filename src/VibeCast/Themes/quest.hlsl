// A game from the early nineties that plays itself: a fox with a blue scarf runs through a land of hills, woods and floating islands. Everything is drawn on a coarse
// grid with few colours, as consoles did it then, each layer moving at a speed of its own. The hour is that of today.

// ---- Small pictures: 24 pixels wide, a number of four bits for each. 0 is nothing ----
static const uint Fox[144] = { 0x00000000, 0x00000000, 0x00010001, 0x00000000, 0x10000000, 0x00121012, 0x00000000, 0x10000000, 0x00132132, 0x00001100, 0x10000000, 0x00122222, 0x00014410, 0x21000000, 0x01221222, 0x00122410, 0x21000000, 0x12221222, 0x00122210, 0x21111110, 0x16444442, 0x01222100, 0x55222221, 0x01144444, 0x12222100, 0x55522222, 0x00111155, 0x22231000, 0x52222222, 0x00000015, 0x23110000, 0x22222222, 0x00000012, 0x21000000, 0x22444422, 0x00000012, 0x21000000, 0x21111112, 0x00000012, 0x22100000, 0x21000001, 0x00000012, 0x13310000, 0x10000000, 0x00000133, 0x01110000, 0x00000000, 0x00000111, 0x00000000, 0x00000000, 0x00010001, 0x00000000, 0x10000000, 0x00121012, 0x00000000, 0x10000000, 0x00132132, 0x00001100, 0x10000000, 0x00122222, 0x00014410, 0x21000000, 0x01221222, 0x00122410, 0x21000000, 0x12221222, 0x00122210, 0x21111110, 0x16444442, 0x01222100, 0x55222221, 0x01144444, 0x12222100, 0x55522222, 0x00111155, 0x22231000, 0x52222222, 0x00000015, 0x23110000, 0x22222222, 0x00000012, 0x21000000, 0x22444422, 0x00000012, 0x21000000, 0x22211122, 0x00000001, 0x10000000, 0x01221122, 0x00000000, 0x00000000, 0x00131131, 0x00000000, 0x00000000, 0x00111111, 0x00000000, 0x00000000, 0x00000000, 0x00010001, 0x00000000, 0x10000000, 0x00121012, 0x00000000, 0x10000000, 0x00132132, 0x00001100, 0x10000000, 0x00122222, 0x00014410, 0x21000000, 0x01221222, 0x00122410, 0x21000000, 0x12221222, 0x00122210, 0x21111110, 0x16444442, 0x01222100, 0x55222221, 0x01144444, 0x12222100, 0x55522222, 0x00111155, 0x22231000, 0x52222222, 0x00000015, 0x23110000, 0x22222222, 0x00000012, 0x21000000, 0x22444422, 0x00000012, 0x21000000, 0x12211112, 0x00000000, 0x21000000, 0x12210012, 0x00000000, 0x31000000, 0x13310013, 0x00000000, 0x11000000, 0x01110001, 0x00000000 };
static const uint Slime[33] = { 0x00000000, 0x00000000, 0x00000000, 0x11100000, 0x00000111, 0x00000000, 0x88811000, 0x00011888, 0x00000000, 0x777F8100, 0x00188777, 0x00000000, 0x7777F810, 0x01887777, 0x00000000, 0x77177810, 0x01877717, 0x00000000, 0x77177781, 0x18777717, 0x00000000, 0x77777781, 0x18777777, 0x00000000, 0x11777771, 0x17777771, 0x00000000, 0x77777710, 0x01777777, 0x00000000, 0x11111100, 0x00111111, 0x00000000 };
static const uint Gem[24] = { 0x11111000, 0x00000000, 0x00000000, 0xCEEDD100, 0x00000001, 0x00000000, 0xCEEDD410, 0x0000001B, 0x00000000, 0xCEEDD410, 0x0000001B, 0x00000000, 0xCEEDD100, 0x00000001, 0x00000000, 0x1CED1000, 0x00000000, 0x00000000, 0x01E10000, 0x00000000, 0x00000000, 0x00100000, 0x00000000, 0x00000000 };
static float day, dusk, night;
static float3 Shine; // The light of the hour on things near by.

float3 ink(uint c)
{
    switch (c)
    {
    case 1: return rgb(0x1E1428); case 2: return rgb(0xE8782A); case 3: return rgb(0xA8481C); case 4: return rgb(0xFFF4E0); case 5: return rgb(0x3078E0); case 6: return rgb(0x3A2030);
    case 7: return rgb(0x4CB85A); case 8: return rgb(0x2C8A4C); case 9: return rgb(0xB07040); case 10: return rgb(0x7C4828); case 11: return rgb(0xC02850); case 12: return rgb(0xF05878);
    case 13: return rgb(0xFFF0F4); case 14: return rgb(0xFF9CB4); case 15: return rgb(0xB8F4B0); default: return 0;
    }
}
uint pixel(uint what, int2 q, int from, int rows)
{
    if (q.x < 0 || q.x > 23 || q.y < 0 || q.y >= rows) return 0;
    int i = (from + q.y) * 3 + (q.x >> 3); uint w = what == 0 ? Fox[i] : what == 1 ? Slime[i] : Gem[i];
    return (w >> ((q.x & 7) * 4)) & 15;
}

/// The pattern that old consoles mixed colours with.
float bayer(int2 q) { int2 a = q & 3; int m = a.x ^ a.y; return ((((m & 1) << 3) | ((a.y & 1) << 2) | ((m & 2)) | ((a.y & 2) >> 1)) + 0.5) / 16; }
float rough(float x, float seed) { return noise(float2(x, seed)); }

/// How many tiles the ground is high at a column of tiles. It stays the same for some of them, and then there is a step.
float step_(float n) { return 3 + floor(2.99 * hash1(fmod(n, 997) + 0.5)); }
static const float Run = 12, Long = Run * 16; // Tiles between two steps, and pixels.
float ground(float tile) { return step_(floor(tile / Run)); }

// ---- What happens on the way ----
// All of it goes by where the middle of the fox is, in whole pixels of the land, and not by the clock. So each picture knows what the fox has touched by then.
// ThemeShots <folder> touches looks at the drawn pixels of a long way and says whether that is so.
static const float Pull = 0.042, Pounce = 92; // How fast it falls, and where on each step it comes down on a slime, or is highest among the stones.
static uint seen = 0; // For ThemeShots, what is drawn here: 1 a stone, 2 a slime, 4 one that was jumped on, 8 the fox, 16 the path.
bool slime(float n) { return hash1(fmod(n, 997) + 9) > 0.45; }
bool stones(float n) { return hash1(fmod(n, 997) + 3) >= 0.2; }
float arc(float x, float top) { return top - Pull * x * x; }

/// How high the feet of the fox are when its middle is at x, and whether it is in the air (y).
float2 fox(float x)
{
    // It jumps up a step, or down from it, so that neither its nose nor its hind feet go through the corner.
    float seg_ = floor(x / Long + 0.5), h0 = step_(seg_ - 1) * 16, h1 = step_(seg_) * 16, u = x - seg_ * Long - (h1 > h0 ? 4 : -3);
    float on = u < 0 ? h0 : h1, z = h0 == h1 ? on : arc(u, max(h0, h1) + (h1 > h0 ? 8 : 10));
    // On the step: onto the slime, which is 10 high, and up again from it. Or once through the bow of stones.
    float n = floor(x / Long), b = step_(n) * 16; u = x - n * Long - Pounce;
    if (slime(n)) z = max(z, b + max(arc(u + 21.8, 30), arc(u - 18.3, 24))); else if (stones(n)) z = max(z, b + arc(u, 26));
    return float2(floor(max(on, z) + 0.5), z > on + 0.5);
}

/// A crown of leaves, in three tones, lit from the upper left. q is from its middle in pixels. Gives the tone, or -1.
float crown(float2 q, float2 size, float seed)
{
    float2 u = q / size; float edge = length(u) + (noise(q * 0.21 + seed) - 0.5) * 0.44;
    if (edge > 1) return -1;
    float l = dot(u, float2(-0.55, -0.75)) + (noise(floor(q / 2) * 0.62 + seed * 3) - 0.5) * 0.95;
    return edge > 0.88 && l < 0.4 ? 0 : l > 0.34 ? 3 : l > -0.12 ? 2 : 1;
}
float3 leaves(float tone, float3 a, float3 b) { return tone < 0.5 ? a * 0.42 : tone < 1.5 ? a : tone < 2.5 ? lerp(a, b, 0.5) : b; }

/// An island in the air with grass on it, a tree, and water that runs over its edge. q is from the middle of its top.
float4 island(float2 q, float size, float seed, float t)
{
    float4 c = 0;
    float2 tree = q - float2(-size * 0.35, -15); float tone = crown(tree, float2(11, 9), seed);
    if (abs(q.x + size * 0.35) < 2 && q.y < 0 && q.y > -10) c = float4(ink(10), 1);
    if (tone >= 0) c = float4(leaves(tone, rgb(0x2F7A4A), rgb(0x9CDC6A)), 1);
    float2 tree2 = q - float2(size * 0.18, -9); tone = crown(tree2, float2(7, 6), seed + 4); if (tone >= 0) c = float4(leaves(tone, rgb(0x2F7A4A), rgb(0x9CDC6A)), 1);
    float w = 1 - abs(q.x) / size;
    if (w > 0)
    {
        float deep = (6 + size * 0.62 * pow(w, 0.7)) + 7 * (noise(float2(q.x * 0.22, seed)) - 0.4), g = noise(q * float2(0.24, 0.13) + seed);
        if (q.y >= 0 && q.y < deep) { float l = saturate(0.75 - q.x / size * 0.45 - q.y / deep * 0.5 + (g - 0.5) * 0.9); c = float4(l > 0.62 ? rgb(0xC09070) : l > 0.36 ? rgb(0x8E5E54) : rgb(0x5A3A48), 1); }
        float turf = 3 + 3 * step(0.5, noise(float2(q.x * 0.45, seed + 3)));
        if (q.y >= -1 && q.y < turf) c = float4(q.y < 1 ? rgb(0xB4EC6C) : rgb(0x4CB05A), 1);
        float fall = q.x - size * 0.58;
        if (fall >= 0 && fall < 5 && q.y >= 0) c = float4(lerp(rgb(0x58B4F0), rgb(0xE8FAFF), step(0.55, noise(float2(fall * 0.9, (q.y - t * 42) * 0.13)))), saturate(1.35 - q.y / 62));
    }
    else if (q.x - size * 0.58 >= 0 && q.x - size * 0.58 < 5 && q.y >= 0) c = float4(rgb(0xE8FAFF), saturate(1 - q.y / 62));
    return c;
}

float4 Show(Point v) : SV_Target
{
    float t = Time.x, h = Sun.w;
    day = smoothstep(-5, 11, h); dusk = exp(-pow((h - 1.5) / 7, 2)); night = 1 - day;
    // One pixel of the game is a whole number of those of the screen.
    float big = max(1, floor(Size.y / 234 + 0.35)), rows = Size.y / big, columns = Size.x / big;
    float2 on_ = v.uv * Size.xy, s = floor(on_ / big); s.x -= floor(columns * 0.5); s.y -= floor(rows - 240); // 240 rows, the lowest at the lower edge.
    int2 cell = int2(s) + 4096; float mix_ = bayer(cell);
    float run = floor(t * 34);
    const float Sea = 156;

    // ---- Sky, in bands ----
    float3 top = lerp(rgb(0x101040), rgb(0x3088E8), day), mid = lerp(rgb(0x283878), rgb(0x78C8F8), day), low = lerp(rgb(0x485CA0), rgb(0xD8F4F8), day);
    top = lerp(top, rgb(0x4A3890), dusk * 0.85); mid = lerp(mid, rgb(0xE06890), dusk * 0.85); low = lerp(low, rgb(0xFFC070), dusk * 0.9);
    Shine = lerp(float3(0.30, 0.40, 0.80), 1, day); Shine = lerp(Shine, float3(1.05, 0.68, 0.60), dusk * 0.65);
    float y = saturate((s.y + 14) / 156), band = floor(y * 13 + mix_) / 13;
    float3 c = band < 0.5 ? lerp(top, mid, band * 2) : lerp(mid, low, band * 2 - 1);
    float2 r = hash2(s); c += step(r.x, 0.0035) * step(s.y, 120) * (0.4 + 0.6 * step(0.3, frac(t * 0.4 + r.y * 7))) * night * float3(0.9, 0.95, 1.1);
    // The sun, or the moon.
    float2 sun = float2(floor(Sun.x / Sun.z * 210), floor(118 - Sun.y / Sun.z * 150)), moon = float2(floor(Moon.x / Moon.z * 210), floor(96 - Moon.y / Moon.z * 130));
    float d = length(s - sun + 0.5); if (h > -5) { c = d < 13 ? lerp(rgb(0xFFE888), rgb(0xFFFCE0), step(d, 9)) * (1 + 0.15 * dusk) : c + float3(1.0, 0.70, 0.36) * 0.22 * step(mix_, saturate(1.9 - d / 17)); }
    d = length(s - moon + 0.5); if (night > 0.4) { float2 m = moonface((s - moon + 0.5) / 11, Moon.w, 0.05); c = d < 11 ? lerp(c, rgb(0xFFF4D0) * (m.x > 0.62 ? 1.0 : m.x > 0.3 ? 0.72 : 0.10), 1) : c + float3(0.4, 0.5, 0.9) * 0.16 * step(mix_, saturate(1.8 - d / 16)); }

    // Clouds in two layers: heaps with flat feet.
    [unroll] for (int k = 0; k < 2; k++)
    {
        float2 q = float2(s.x + floor(run * (k ? 0.10 : 0.05) + t * (k ? 1.6 : 0.8)) + 300 * k, s.y); float each = k ? 150 : 104, n = floor(q.x / each); float2 a = hash2(float2(n, k + 7));
        float2 o = q - float2((n + 0.3 + 0.4 * a.x) * each, (k ? 62 : 104) - 34 * a.y); float size = k ? 1.0 : 0.62, best = 9;
        [unroll] for (int i = 0; i < 5; i++) { float2 b = hash2(float2(n * 7 + i, k + 3)); float2 e = (o - float2((i - 2) * 13 * size, -(5 + 7 * b.x) * size * (1 - 0.32 * abs(i - 2)))) / (size * (9 + 6 * b.y - 1.5 * abs(i - 2))); best = min(best, length(e)); }
        if (best < 1 && o.y < 3)
        {
            float l = (-o.y / (22 * size)) + (1 - best) * 0.35 + (noise(q * 0.2) - 0.5) * 0.3; float3 white = lerp(rgb(0x6878B8), rgb(0xFFFFFF), day), shade = lerp(rgb(0x3A4888), rgb(0xA8D0F0), day);
            white = lerp(white, rgb(0xFFD8B0), dusk * 0.8); shade = lerp(shade, rgb(0xB868A0), dusk * 0.8);
            c = l > 0.62 + mix_ * 0.12 ? white : l > 0.26 + mix_ * 0.12 ? lerp(white, shade, 0.45) : shade; if (k == 0) c = lerp(c, mid, 0.30);
        }
    }

    // ---- Mountains, far and near, with snow and a lit side ----
    [unroll] for (int m = 0; m < 2; m++)
    {
        float x = s.x + floor(run * (m ? 0.12 : 0.06)) + 900 * m, e = 0;
        // Sharp peaks: the highest of a few triangles.
        float each = m ? 74 : 104, n = floor(x / each), side = 0;
        [unroll] for (int i = -1; i <= 1; i++) { float2 a = hash2(float2(n + i, m + 11)); float at = (n + i + 0.25 + 0.5 * a.x) * each, tall = (m ? 34 : 56) + (m ? 30 : 38) * a.y, z = tall - abs(x - at) * (m ? 0.95 : 0.88) + 5 * (noise(float2(x * 0.16, m + i)) - 0.5); if (z > e) { e = z; side = x - at + 9 * (noise(float2(s.y * 0.11, n + i)) - 0.5); } }
        float edge = (m ? 162 : 158) - e, deep = s.y - edge;
        if (deep >= 0 && s.y < 175)
        {
            float3 far_ = lerp(low, mid, 0.45), rock = m ? lerp(rgb(0x2C3468), rgb(0x5878A8), day) : lerp(rgb(0x303C78), rgb(0x88A8D0), day), lit = m ? lerp(rgb(0x44508C), rgb(0x88ACC8), day) : lerp(rgb(0x4C5A98), rgb(0xB0CCE4), day);
            float jag = 6 * noise(float2(x * 0.42, 3 + m)) + 3 * step(0.5, frac(x / 6)); bool snow = edge + deep < (m ? 116 : 108) + jag && deep < 24 + jag;
            float3 o = snow ? (side < 0 ? lerp(rgb(0x98A8E0), rgb(0xFFFFFF), day) : lerp(rgb(0x6878B8), rgb(0xB8D0F0), day)) : side < 0 ? lit : rock;
            if (!snow && noise(float2(x * 0.13 + deep * 0.10, s.y * 0.18)) > 0.62) o = lerp(o, rock, 0.6);
            o = lerp(o, o * float3(1.25, 0.72, 0.75), dusk * 0.6);
            c = lerp(o, far_, m ? 0.10 : 0.34); if (s.y > 146 + mix_ * 22) c = lerp(c, far_, 0.35);
        }
    }

    // ---- A lake, which shows the sky, with the light of sun or moon on it ----
    if (s.y >= Sea)
    {
        float a = (s.y - Sea) / 60; float3 water = lerp(lerp(rgb(0x20408C), rgb(0x3CA0E0), day), lerp(rgb(0x101C58), rgb(0x1C68C0), day), floor(a * 6 + mix_) / 6); water = lerp(water, rgb(0xD06890), dusk * 0.45);
        float wave = noise(float2((s.x + run * 0.2) * 0.07 / (0.4 + a), s.y * 0.9 + floor(t * 3) * 0.37)); if (wave > 0.70) water = lerp(water, low, 0.55);
        float2 from = h > -3 ? sun : moon; if (abs(s.x - from.x) < 5 + (s.y - Sea) * 0.5 && noise(float2(s.x * 0.22, s.y * 1.3 + floor(t * 5) * 0.7)) > 0.50) water = h > -3 ? lerp(rgb(0xFFF0B0), rgb(0xFFB070), dusk) : rgb(0xC8D8FF);
        c = water;
    }
    // Hills with a castle, in the haze over the lake.
    {
        float x = s.x + floor(run * 0.22), edge = 166 - floor(13 * rough(x * 0.018, 21) + 5 * rough(x * 0.07, 22));
        float3 a = lerp(rgb(0x24446C), rgb(0x58A878), day), b = lerp(rgb(0x345C84), rgb(0x90D088), day); a = lerp(a, a * float3(1.4, 0.8, 0.8), dusk * 0.7); b = lerp(b, b * float3(1.4, 0.8, 0.75), dusk * 0.7);
        // The castle comes by again and again: towers with cones, a wall with teeth, and lit windows.
        float each = 620, cx = x - (floor(x / each) * each + 300), foot = 166 - floor(13 * rough((x - cx) * 0.018, 21) + 5 * rough((x - cx) * 0.07, 22)) + 2, up = foot - s.y;
        if (abs(cx) < 40 && up > 0)
        {
            float3 stone = lerp(rgb(0x5C68A0), rgb(0xD8D0C8), day), dark = lerp(rgb(0x3C4480), rgb(0x9890A8), day), roof = lerp(rgb(0x503070), rgb(0xD85048), day); stone = lerp(stone, rgb(0xF0A890), dusk * 0.6); dark = lerp(dark, rgb(0x9A5880), dusk * 0.6);
            bool on = false; float3 o = 0;
            [unroll] for (int i = 0; i < 5; i++)
            {
                float at = i == 0 ? 0 : i == 1 ? -15 : i == 2 ? 15 : i == 3 ? -29 : 29, wide = i == 0 ? 7 : i < 3 ? 5 : 4, tall = i == 0 ? 46 : i < 3 ? 33 : 24, u = cx - at;
                if (abs(u) <= wide && up < tall) { on = true; o = u < -wide * 0.2 ? stone : dark; if (up > tall - 3) o = lerp(o, dark, 0.7); if (abs(u) < 1.5 && fmod(up, 11) > 6 && fmod(up, 11) < 10) o = lerp(rgb(0x403858), rgb(0xFFD868) * 1.3, max(night, dusk * 0.8)); }
                float cone = tall + (wide + 2 - abs(u)) * 1.9; if (abs(u) <= wide + 1 && up >= tall && up < cone) { on = true; o = u < 0 ? roof : roof * 0.62; }
                float pole = tall + (wide + 2) * 1.9; if (u == 0 && up >= pole - 2 && up < pole + 7) { on = true; o = dark; } if (i < 3 && u > 0 && u < 8 && up > pole + 2 + floor(1.5 * sin(t * 4 - u * 0.8)) && up < pole + 7 + floor(1.5 * sin(t * 4 - u * 0.8))) { on = true; o = lerp(rgb(0x803058), rgb(0xF8C838), day); }
            }
            if (!on && abs(cx) < 30 && up < 14 + 3 * step(0.5, frac(cx / 6))) { on = true; o = fmod(up, 4) < 1 || frac((cx + 3 * fmod(floor(up / 4), 2)) / 7) < 0.15 ? dark : lerp(stone, dark, 0.35); if (abs(cx) < 4 && up < 9) o = rgb(0x302038); }
            if (on) c = lerp(o, mid, 0.14);
        }
        if (s.y >= edge) { float g = noise(float2(x * 0.10, s.y * 0.22)); c = s.y < edge + 2 ? b : g > 0.55 + mix_ * 0.1 ? lerp(a, b, 0.5) : a; if (s.y > edge + 12 && s.y < 182 && noise(float2(x * 0.05, 40)) > 0.42 && s.y > 174) c = lerp(c, a * 0.8, 0.6); }
    }
    // Islands in the air.
    [unroll] for (int j = 0; j < 3; j++)
    {
        float move = floor(run * (0.26 + 0.10 * j)), each = 330 + 60 * j, x = s.x + move + 170 * j, n = floor(x / each); float2 a = hash2(float2(n, j + 31));
        float2 q = float2(x - (n + 0.35 + 0.3 * a.x) * each, s.y - (64 + 40 * a.y + floor(2.5 * sin(t * 0.7 + a.x * 9 + j)))); if (a.y > 0.86) continue;
        float4 o = island(floor(q), 20 + 9 * j + 8 * a.x, a.x * 50 + j, t);
        if (o.a > mix_) c = lerp(o.rgb * Shine, mid, 0.26 - 0.10 * j);
    }
    // Woods behind the path, in two rows.
    [unroll] for (int w = 0; w < 2; w++)
    {
        float x = s.x + floor(run * (w ? 0.62 : 0.42)) + 500 * w, each = w ? 34 : 24, n = floor(x / each), foot = w ? 200 : 188; float3 a = w ? rgb(0x1C6048) : rgb(0x2C7858), b = w ? rgb(0x5CB858) : rgb(0x6CB878); float best = -1; bool stem = false;
        [unroll] for (int i = -1; i <= 1; i++)
        {
            float2 e = hash2(float2(n + i, w + 41)); float at = floor((n + i + 0.2 + 0.6 * e.x) * each), tall = (w ? 40 : 27) + (w ? 22 : 13) * e.y; float2 q = float2(x - at, s.y - (foot - tall));
            if (e.y > 0.58)
            {
                // A fir: skirts one over the other.
                float u = q.y / tall; if (u > 0 && u < 0.92) { float tier = frac(u * 5), wide = (2 + u * tall * 0.26) * (0.55 + 0.45 * tier); if (abs(q.x) < wide) { float l = -q.x / wide * 0.6 + (1 - tier) * 0.7 - 0.2 + (noise(floor(q / 2) * 0.7 + at) - 0.5) * 0.7; best = abs(q.x) > wide - 1.2 ? 0 : l > 0.42 ? 3 : l > 0.05 ? 2 : 1; } } if (abs(q.x) < 2 && u >= 0.9 && u < 1.2) { stem = true; }
            }
            else { float z = crown(q - float2(0, 9), float2(w ? 15 : 10, w ? 15 : 11), at); if (z >= 0) { best = z; stem = false; } else if (abs(q.x) < 2.5 && q.y > 14 && q.y < tall + 4 && best < 0) stem = true; }
        }
        if (stem && best < 0) c = rgb(0x5C3C34) * Shine * (w ? 1 : 1.2);
        if (best >= 0) c = leaves(best, a, b) * Shine;
        float turf = foot - 5 - floor(5 * rough(x * 0.045, 50 + w)); if (s.y >= turf) c = (s.y < turf + 2 ? b * 1.1 : noise(float2(x, s.y) * 0.2) > 0.55 ? lerp(a, b, 0.35) : a) * Shine;
        c = lerp(c, mid, best >= 0 || stem || s.y >= turf ? (w ? 0.03 : 0.20) : 0);
    }

    // ---- The path: tiles of 16 pixels ----
    float wx = s.x + run, tile = floor(wx / 16), high = ground(tile), edge = 240 - high * 16; float2 in_ = float2(wx - tile * 16, s.y - edge);
    float3 dirt = rgb(0xB87848), dirt2 = rgb(0x8C5038), grass1 = rgb(0x9CE458), grass2 = rgb(0x44AC50), dark1 = rgb(0x5C3030);
    // Small things that stand on it.
    if (in_.y < 0 && in_.y >= -24)
    {
        float2 a = hash2(float2(fmod(tile, 997), 61)); float2 q = float2(in_.x, -in_.y - 1);
        if (a.x < 0.20) { float sway = floor(0.9 * sin(t * 2 + tile) * step(5, q.y)); float2 b = q - float2(8 + sway, 8); if (q.x == 8 && q.y < 7) c = grass2 * Shine; if ((q.x == 6 && q.y == 3) || (q.x == 10 && q.y == 4) || (q.x == 7 && q.y == 2) || (q.x == 9 && q.y == 3)) c = grass1 * Shine; if (dot(b, b) < 7.5) c = (dot(b, b) < 1.5 ? rgb(0xFFE060) : a.y < 0.33 ? rgb(0xF05878) : a.y < 0.66 ? rgb(0xF8F0FF) : rgb(0x8888F8)) * Shine; }
        else if (a.x < 0.52) { float blade = floor(2 + 6 * hash1(in_.x + tile * 3)); if (q.y < blade && fmod(in_.x, 2) < 1) c = lerp(grass2, grass1, step(blade - 2, q.y)) * Shine; }
        else if (a.x < 0.62) { float z = crown(float2(in_.x - 8, in_.y + 6), float2(9, 8), tile); if (z >= 0) { c = leaves(z, rgb(0x1C7044), rgb(0x74CC58)) * Shine; if (hash(float2(in_.x, in_.y) + tile) > 0.95) c = rgb(0xF05878) * Shine; } }
        else if (a.x < 0.69)
        {
            // A lamp, which burns when it gets dark.
            if (abs(in_.x - 8) < 1.5 && q.y < 15) c = rgb(0x5A4048) * Shine; float2 b = float2(in_.x - 8, q.y - 18); if (abs(b.x) < 3.5 && abs(b.y) < 4.5) { c = rgb(0x3A2838); if (abs(b.x) < 2.5 && abs(b.y) < 2.5) c = lerp(rgb(0xD8E8E0) * Shine, rgb(0xFFD870) * 1.5, max(night, dusk)); }
        }
    }
    if (in_.y >= 0)
    {
        float2 q = floor(in_ / 1); float2 u = float2(wx, s.y); float g = hash(floor(u / 2) + 7), pebbles = noise(floor(u) * 0.17 + 5);
        float left = ground(tile - 1), right = ground(tile + 1);
        c = lerp(dirt, dirt2, step(0.52, noise(floor(u / 2) * 0.35))); if (g > 0.93) c = dark1; if (pebbles > 0.72) c = pebbles > 0.80 ? rgb(0xD8B898) : rgb(0xA08078);
        c = lerp(c, dark1, saturate(floor(in_.y / 16 + mix_ - 0.5) * 0.24));
        if ((left < high && in_.x < 2) || (right < high && in_.x > 13)) c = in_.x < 2 ? rgb(0xE0A870) : dark1;
        float fringe = 5 + 2 * step(0.5, frac(wx / 5)) + 2 * step(0.6, hash1(floor(wx / 3)));
        if (in_.y < fringe) c = in_.y < 2 ? grass1 : in_.y > fringe - 2 ? rgb(0x28804C) : grass2;
        c *= Shine; seen |= 16;
    }
    // Light around the lamps.
    if (night + dusk > 0.1) { [unroll] for (int i = -2; i <= 2; i++) { float n = tile + i, a = hash2(float2(fmod(n, 997), 61)).x; if (a >= 0.62 && a < 0.69) { float2 q = float2(wx - n * 16 - 8, s.y - (240 - ground(n) * 16 - 19)); float z = length(q); c += (c * 1.6 + 0.05) * float3(1.0, 0.62, 0.22) * floor(saturate(1 - z / 34) * 4 + mix_) / 4 * max(night, dusk * 0.6); } } }

    float mid_ = run - 67, part = floor(wx / Long), base = step_(part) * 16; // The middle of the fox, and the step that is here.
    // Stones that shine. Each hangs where the tip of the fox's nose gets to it, and is gone from that pixel on. Then it sparkles for a moment.
    if (stones(part))
    {
        bool after = slime(part); int many = after ? 3 : 5;
        [unroll] for (int i = 0; i < 5; i++)
        {
            float at = part * Long + Pounce + (after ? 9 + 14 * i : (i - 2) * 17), gone = mid_ - at; if (i >= many) break;
            float2 q = float2(wx - at - 11, s.y - (240 - fox(at).x - 13));
            if (gone < 0)
            {
                uint k = pixel(2, int2(q.x, q.y - floor(1.5 * sin(gone * 0.088))), 0, 8);
                if (k) { c = ink(k) * lerp(1, Shine, 0.4) * (k == 1 ? 1 : 1 + 0.35 * step(0.93, sin(t * 4 + i * 1.3 + q.x * 0.3))); seen |= 1; }
            }
            else if (gone < 13)
            {
                float2 e = abs(q - float2(5, 3)); float far_ = floor(3 + gone * 0.5), slant = floor(far_ * 0.7);
                if ((min(e.x, e.y) == 0 && abs(max(e.x, e.y) - far_) < (gone < 6 ? 1.5 : 0.5)) || (e.x == slant && e.y == slant)) c = gone < 7 ? rgb(0xFFF8E0) * 1.2 : rgb(0xFF9CB4);
            }
        }
    }
    // Slimes, that hop on their step until the fox comes down on them. That makes them flat, and then they are a puff.
    if (slime(part))
    {
        float gone = mid_ - part * Long - Pounce, x = part * Long + Pounce - 8 + floor(9 * sin(gone * 0.0176) + 0.5), hop = sin(gone * 0.091); int2 q = int2(wx - x, s.y - (240 - base - 11));
        if (gone < 0) { uint k = pixel(1, int2(q.x, q.y + floor(7 * hop * hop)), 0, 11); if (k) { c = ink(k) * lerp(1, Shine, 0.75); seen |= 2; } }
        else if (gone < 15) { q.x = wx - (part * Long + Pounce - 8); uint k = q.y < 7 ? 0 : pixel(1, int2(q.x, 1 + (q.y - 7) * 3), 0, 11); if (k) { c = ink(k) * lerp(1, Shine, 0.75); seen |= 4; } }
        else if (gone < 27) { float2 e = float2(abs(wx - part * Long - Pounce) - floor(gone * 0.7 - 4), s.y - (240 - base - 3 - floor((gone - 15) * 0.4))); if (dot(e, e) < (gone < 21 ? 5 : 2)) c = rgb(0xF0F8E0) * Shine; }
    }
    // The fox. It stands still on the screen, and the land runs below it.
    {
        float2 now = fox(mid_); bool jumps = now.y > 0; float feet = 240 - now.x; int frame = jumps ? 0 : (int)fmod(floor(t * 11), 4); frame = frame == 3 ? 2 : frame;
        float down = mid_ - floor(mid_ / Long) * Long - Pounce; if (jumps && abs(down + 5) < 11 && slime(floor(mid_ / Long))) frame = 1; // Its legs together, to come down on a slime.
        int2 q = int2(s.x + 78, s.y - (feet - 16)); uint k = pixel(0, q, frame * 16, 16);
        if (k) { c = ink(k) * lerp(1, Shine, 0.70); seen |= 8; }
        // The ends of its scarf fly behind it.
        float2 e = float2(q.x - 13, q.y - 7); float flag = floor(1.8 * sin(t * 9 + e.x * 0.55)); if (e.x < 0 && e.x > -10 && e.y + 2 >= flag && e.y + 2 < flag + 2 + step(-6, e.x) && !k) c = (e.x > -8 ? ink(5) : ink(5) * 0.6) * lerp(1, Shine, 0.7);
        if (!jumps && q.y == 16 - 1 && q.x < 6 && q.x > -9 && hash(float2(q.x, floor(t * 11))) > 0.72) c = rgb(0xE8D0B0) * Shine; // Dust from its feet.
    }
    // Fireflies in the dark, and leaves in the wind by day.
    [unroll] for (int z = 0; z < 14; z++)
    {
        float2 a = hash2(float2(z, 77)); float2 q = float2(fmod(a.x * 900 - run * 0.8 - t * 9 * day + 9e5, 480) - 240 + 9 * sin(t * (0.5 + a.y) + z), 120 + 74 * a.y + 10 * sin(t * (0.7 + a.x) + z * 2) + 8 * day * sin(t + z));
        float2 e = s - floor(q); float glow = saturate(sin(t * (0.9 + a.x) + z) * 1.6);
        if (night > 0.3) { if (all(e == 0)) c = rgb(0xF0FF90) * 1.4 * (0.3 + glow); else if (dot(e, e) < 9 && mix_ < glow * 0.6) c += float3(0.35, 0.45, 0.08) * 0.5; }
        else if (z < 9 && e.y == 0 && (e.x == 0 || (e.x == 1 && frac(t * 1.7 + a.x) > 0.4))) c = lerp(rgb(0xF8A8C0), rgb(0xA8E060), step(0.5, a.x));
    }

    // Few colours, mixed by a pattern, and the grid of an old screen, hardly there.
    float3 o = shown(c, float2(0, 0)).rgb; o = floor(o * 31 + mix_ * 0.85 + 0.05) / 31;
    float2 f = frac(on_ / big); if (big >= 3) o *= 1 - 0.10 * step(f.y, 1.0 / big) - 0.045 * step(f.x, 1.0 / big);
    return float4(saturate(o), 1);
}
