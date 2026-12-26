// An arcade in the evening, when nobody is there and the machines play by themselves. How light falls in the room was worked out ahead of time, see tools/Rooms:
// from lamps, tubes and signs, from the neon on the wall and from the screens. Here it comes together again, and the games run.
// The crane machines at the right are those one can go to. Crane/room.hlsl shows this same room from wherever one goes in it, with the machines themselves.
Texture2D<float4> Still : register(t1);  // Light that stays as it is, and how near things are: 2 through their distance in metres.
Texture2D<float4> Neon : register(t2);   // Light of the neon sign, and where screens are.
Texture2D<float4> Glow : register(t3);   // How much light comes from three groups of screens,
Texture2D<float4> Cranes : register(t4); // The crane machines as they are on the screen, and how much they cover. tools/CraneShots draws them.
Texture2D<float4> Chase : register(t5);  // How bright their bulbs are at three moments, as they run around the signs.


static const int Screens = 6;
static const float3x3 Screen[Screens] = { // From the picture to each screen, written by finish.py.
    { 19.364, 1.3128, -5.467, -0.068018, 13.582, -5.32, 0.41066, 0.17442, 1 }, // keep
    { 18.424, 0.91426, -6.6607, -0.01832, 12.054, -4.6156, 0.38143, 0.1477, 1 }, // comet
    { 19.728, 1.1041, -8.974, -0.20366, 17.854, -7.3094, 0.40337, 0.23439, 1 }, // bricks
    { 15.449, 0.47204, -8.3034, 0.0013706, 11.584, -4.3847, 0.41265, 0.14238, 1 }, // coast
    { 17.808, 0.38703, -11.558, -0.13285, 15.67, -6.2715, 0.42474, 0.20079, 1 }, // jewels
    { 15.263, -2.3474, 0.91808, 0.25536, 10.346, -4.0978, -1.5437, 0.22206, 1 }, // deep
};
static const int Lights[6] = { 0, 1, 2, 0, 1, 2 }; // The group of each screen.

float3 light(float3 e) { return (exp2(e * 9.00282) - 1) / 64; } // log2(1 + 64 * 8), as in kit.py.

// ---- The games ----
// Each is drawn in large dots, 96 by 80 of them. g is the dot, with 0 at the upper left.

/// Whether a dot of a figure of 8 by 8 is set. Its rows come from above, eight dots in two digits.
bool set(uint above, uint below, int2 p) { if (any(p < 0) || any(p > 7)) return false; return ((p.y < 4 ? above >> (24 - 8 * p.y) : below >> (56 - 8 * p.y)) >> (7 - p.x)) & 1; }
/// A digit of 3 by 5 dots.
bool digit(int n, int2 p) { if (any(p < 0) || p.x > 2 || p.y > 4) return false; const uint D[10] = { 0x7B6F, 0x2C97, 0x73E7, 0x73CF, 0x5BC9, 0x79CF, 0x79EF, 0x7249, 0x7BEF, 0x7BCF }; return (D[clamp(n, 0, 9)] >> (14 - p.y * 3 - p.x)) & 1; }
bool number(int n, int2 p) { if (p.y < 0 || p.y > 4 || p.x < 0 || p.x > 23) return false; int k = p.x / 4, q = n; [unroll] for (int i = 5; i > 0; i--) if (i > k) q /= 10; return digit(q % 10, int2(p.x % 4, p.y)); }

static const float3 Red = float3(0.95, 0.07, 0.06), Orange = float3(1.0, 0.32, 0.03), Yellow = float3(1.0, 0.76, 0.08), Green = float3(0.08, 0.80, 0.18), Cyan = float3(0.06, 0.72, 1.0), Blue = float3(0.06, 0.16, 0.95), Violet = float3(0.50, 0.14, 1.0), Pink = float3(1.0, 0.14, 0.52);
float3 hue(int n) { const float3 C[7] = { Red, Orange, Yellow, Green, Cyan, Violet, Pink }; return C[(uint)n % 7]; }

/// A castle at night. A knight runs through it, fire falls behind and bats fly.
float3 keep(int2 g, float t)
{
    float run = t * 22; int x = g.x + (int)run, far = g.x + (int)(run * 0.35);
    float3 c = lerp(float3(0.05, 0.015, 0.09), float3(0.42, 0.09, 0.05), saturate(g.y / 60.0));
    if (length(float2(g - int2(74, 18))) < 7) c = float3(1.0, 0.62, 0.25);
    int tower = far / 17, wall = 34 + (int)(hash1(tower % 97 + 3) * 14) + ((far % 17) > 8 ? 4 : 0) + ((far / 2) % 2) * 2; if (g.y > wall) { c = float3(0.075, 0.025, 0.07); if (far % 17 > 3 && far % 17 < 6 && (g.y - wall) % 11 > 6 && hash(float2(tower % 97, (g.y - wall) / 11)) > 0.4) c = float3(1.0, 0.45, 0.08); }
    // The ground of bricks, with steps up and down.
    int part = x / 24, top = 62 - 6 * (int)(hash1(part % 101 + 9) * 2.99); if (g.y >= top) { int row = (g.y - top) / 4; bool joint = (g.y - top) % 4 == 3 || (x + row % 2 * 4) % 8 == 7; c = joint ? float3(0.10, 0.02, 0.02) : g.y - top < 3 ? float3(0.80, 0.30, 0.10) : float3(0.40, 0.10, 0.06); }
    int lamp = x % 24 - 12; if (abs(lamp) < 1 && g.y < top && g.y > top - 7) c = float3(0.25, 0.12, 0.06); if (abs(lamp) < 2 && g.y <= top - 7 && g.y > top - 11 - (int)(t * 9 + part) % 2) c = g.y > top - 9 ? Yellow : Orange;
    // Coins above it.
    int coin = (x + 6) % 12 - 6; if (hash1(part % 101 + 40) > 0.45 && abs(coin) < 2 && abs(g.y - top + 18) < 3 && abs(coin) <= (int)(abs(sin(t * 5)) * 2)) c = Yellow;
    // The knight, who jumps where the ground does.
    int hx = 30, here = (hx + 4 + (int)run) / 24, in_ = (hx + 4 + (int)run) % 24, t0 = 62 - 6 * (int)(hash1(here % 101 + 9) * 2.99), t1 = 62 - 6 * (int)(hash1((here + 1) % 101 + 9) * 2.99); float up = saturate((in_ - 9) / 15.0); int y = (int)(lerp(t0, t1, up) - 34 * up * (1 - up)); bool leap = up > 0;
    int2 p = g - int2(hx, y - 12); if (set(0x3C7E7E66, 0x7E3C0000, p)) c = p.y == 3 ? Yellow : float3(0.75, 0.80, 0.90); if (p.y == 0 && p.x > 1 && p.x < 5) c = Red; if (set(0x3C7E7E3C, leap ? 0xE7C30000 : (int)(t * 11) % 2 ? 0x24660000 : 0x3C180000, p - int2(0, 6))) c = p.y < 8 ? Red : float3(0.35, 0.40, 0.60); if (p.y == 7 && p.x > 6 && p.x < 13) c = 0.95;
    [unroll] for (int k = 0; k < 2; k++) { int2 b = g - int2(98 - (int)fmod(t * (15 + 5 * k) + 60 * k, 112), 20 + 12 * k + (int)(4 * sin(t * 2.4 + k * 2))); if (set((int)(t * 7 + k) % 2 ? 0x0081C3FF : 0x00001800, (int)(t * 7 + k) % 2 ? 0x7E180000 : 0x7EFFC381, b)) c = Violet; }
    return c;
}

/// Ships in the stars: one below that fires, and others that come in rows.
float3 comet(int2 g, float t)
{
    float3 c = 0; [unroll] for (int k = 0; k < 3; k++) { int2 s = int2(g.x, g.y - (int)(t * (8 + 11 * k))); s.y = (s.y % 160 + 160) % 160; if (hash(s + k * 200) > 0.9945) c = float3(0.35, 0.40, 0.60) * (1 + k); }
    float far = length(float2(g.x - 78, g.y - 60 + 0.0)); if (far < 17) c = lerp(float3(0.02, 0.02, 0.10), (g.y + (int)(3 * sin(g.x * 0.3))) % 7 < 3 ? float3(0.36, 0.12, 0.32) : float3(0.22, 0.07, 0.28), saturate((17 - far) / 7 * step(g.x, 78 + 6)));
    float wave = fmod(t, 24); int a = (int)(t / 24); int sway = (int)(7 * sin(t * 0.8)); int2 e = g - int2(12 + sway, 13 + (int)(wave * 0.5)), i = e / int2(12, 10), f = e % int2(12, 10);
    if (all(e >= 0) && i.x < 6 && i.y < 4 && hash(float2(i.x + 7 * a, i.y)) * 22 > wave - 1)
    {
        bool two = (int)(t * 2) % 2; bool on = i.y == 0 ? set(0x183C7EDB, two ? 0xFF5A8142 : 0xFF24A524, f) : i.y < 3 ? set(0x42247EDB, two ? 0xFFBDA524 : 0xFF7E2442, f) : set(0x3C7EFFDB, two ? 0xFF7E42C3 : 0xFF7E6624, f);
        if (on) c = i.y == 0 ? Pink : i.y == 1 ? Cyan : i.y == 2 ? Green : Yellow;
    }
    float w = t * 0.9; int x = 48 + (int)(32 * sin(w) * cos(t * 0.37)); int2 p = g - int2(x - 4, 68); if (set(0x18183C3C, 0x7EFFFFA5, p)) c = p.y < 4 && p.x > 2 && p.x < 5 ? Cyan : 0.85; if (abs(g.x - x) < 1 && g.y > 75 && g.y < 77 + (int)(t * 14) % 3) c = Orange;
    [unroll] for (int j = 0; j < 2; j++) { float u = frac(t * 1.3 + j * 0.5), t0 = t - u / 1.3; int bx = 48 + (int)(32 * sin(t0 * 0.9) * cos(t0 * 0.37)), by = 67 - (int)(u * 62); if (g.x == bx && g.y >= by && g.y < by + 4) c = float3(1, 1, 0.55); }
    float boom = frac(t * 0.65), n = floor(t * 0.65); int2 at = int2(22 + (int)(50 * hash1(n)), 18 + (int)(24 * hash1(n + 9))); float r = length(float2(g - at)); if (boom < 0.35 && r < boom * 22 + 1 && r > boom * 22 - 3 && hash(g + n) > 0.4) c = lerp(Yellow, Red, boom * 3);
    return c;
}

/// A ball that breaks a wall.
float3 bricks(int2 g, float t)
{
    float3 c = (g.x / 4 + g.y / 4) % 2 ? float3(0.012, 0.018, 0.085) : float3(0.018, 0.030, 0.115); int a = (int)(t / 40); float late = frac(t / 40);
    int2 e = g - int2(4, 14), i = e / int2(11, 4), f = e % int2(11, 4); if (all(e >= 0) && i.x < 8 && i.y < 7 && f.x < 10 && f.y < 3 && hash(i + 13 * (a % 50)) * 1.1 > late * (0.5 + 0.12 * i.y)) c = hue(i.y) * (f.y == 0 ? 1.25 : f.x == 9 || f.y == 2 ? 0.55 : 0.9) + (f.y == 0 ? 0.12 : 0);
    float3 ball = 0; [unroll] for (int k = 0; k < 6; k++) { float s = t - k * 0.028; float2 b = abs(frac(float2(s * 0.37 + 0.1, s * 0.52)) * 2 - 1); b = float2(5 + 85 * b.x, 44 + 28 * b.y); if (k == 0) ball = float3(b, 0); if (length(g + 0.5 - b) < (k ? 1.6 : 2.2)) { if (k == 0) c = 1; else c += float3(0.10, 0.30, 0.60) * (1 - k / 6.0); } }
    int x = clamp((int)(ball.x + 4 * sin(t * 1.7)), 12, 84); if (abs(g.x - x) < 9 && g.y > 73 && g.y < 77) c = abs(g.x - x) > 6 ? Red : g.y == 74 ? 0.95 : 0.60; if (g.x < 3 || g.x > 92 || g.y == 10 || g.y == 11) c = g.x == 1 || g.x == 94 || g.y == 10 ? 0.70 : 0.38;
    return c;
}

/// A race along the sea, into the sun.
float3 coast(int2 g, float t)
{
    const int H = 38; float3 c; float bend = sin(t * 0.33) + 0.5 * sin(t * 0.81);
    if (g.y < H)
    {
        c = lerp(float3(0.16, 0.04, 0.42), float3(1.0, 0.33, 0.24), pow(saturate(g.y / (float)H), 1.6)); float2 s = float2(g.x - 48 + bend * 7, g.y - 28); if (length(s) < 13 && (s.y < 0 || (int)(s.y) % 3 != 0)) c = lerp(float3(1.0, 0.26, 0.30), float3(1.0, 0.86, 0.25), saturate(-s.y / 13 * 0.5 + 0.5));
        int m = (int)(g.x + bend * 11 + 200); if (H - g.y < 3 + (int)(9 * noise(float2(m * 0.09, 3)) + 2 * noise(float2(m * 0.5, 7)))) c = float3(0.20, 0.05, 0.32);
    }
    else
    {
        float z = 1 / ((g.y - H + 0.6) / 42.0), mid = 48 + bend * (z - 1) * 3.4 - 0.0, half_ = 46 / z + 1.5, x = (g.x - mid) / half_; bool s = frac(z * 0.9 + t * 2.4) < 0.5;
        c = s ? float3(0.05, 0.42, 0.20) : float3(0.03, 0.34, 0.17); if (x < -1.4) c = lerp(float3(0.03, 0.20, 0.45), float3(1.0, 0.50, 0.35), (hash(float2(g.y, (int)(g.x / 5) + (int)(t * 4) % 60)) > 0.86) * 0.8); else if (x < -1.18) c = float3(0.85, 0.66, 0.38);
        if (abs(x) < 1.14) c = s ? 0.92 : Red; if (abs(x) < 1) c = s ? 0.125 : 0.155; if (abs(x) < 0.028 && s) c = 0.92;
        // Another car, and palms that come nearer.
        float d = 1.3 + 7 * frac(-t * 0.11); float2 o = float2(48 + bend * (d - 1) * 3.4 + 0.42 * (hash1(floor(-t * 0.11)) > 0.5 ? 1 : -1) * 46 / d, H + 42 / d); float2 q = (float2(g) - o) * d / 1.35; if (abs(q.x) < 9 && q.y < 0 && q.y > -7) c = q.y < -4 ? (abs(q.x) < 6 ? float3(0.10, 0.14, 0.25) : c) : abs(q.x) > 5.5 && q.y > -3 ? Orange : Yellow; if (abs(abs(q.x) - 6) < 2 && q.y >= 0 && q.y < 2) c = 0.02;
    }
    [unroll] for (int k = 0; k < 4; k++) { float u = frac(k * 0.25 + t * 0.30), d = 1 / (0.05 + u * u * 1.25), side = k % 2 ? 1 : -1; float2 o = float2(48 + bend * (d - 1) * 3.4 + side * 66 / d, H + 42 / d), q = (float2(g) - o) * d / 1.2; q.x *= side; float lean = q.y * q.y * 0.004; if (abs(q.x + lean) < 1.4 && q.y < 0 && q.y > -40) c = float3(0.16, 0.07, 0.10); float2 l = q - float2(-6.4, -40); float r = length(l), w = atan2(l.y, abs(l.x)); if (r < 17 && l.y < r * 0.55 && frac(w * 1.9 + r * 0.045) < 0.55 - r * 0.018) c = float3(0.03, 0.22, 0.14); }
    int2 p = g - int2(48 + (int)(9 * sin(t * 0.7) + bend * 3), 74); if (abs(p.x) < 14 && p.y > -5 && p.y < 3) { c = abs(p.x) > 12 && p.y < -3 ? c : Red * (p.y < -3 ? 1.25 : p.y > 1 ? 0.45 : 1); if (abs(abs(p.x) - 9) < 4 && p.y > -3 && p.y < 0) c = p.y == -2 ? float3(1.0, 0.45, 0.30) : float3(0.6, 0.02, 0.02); if (abs(p.x) < 4 && p.y > -2 && p.y < 1) c = 0.9; } if (abs(p.x) < 9 - (p.y < -9 ? 2 : 0) && p.y <= -5 && p.y > -11) c = abs(p.x) < 7 && p.y > -10 ? float3(0.12, 0.30, 0.42) : Red * 0.8; if (abs(abs(p.x) - 11) < 3 && p.y >= 3 && p.y < 6) c = 0.015;
    return c;
}

/// Jewels that fall into place in a well.
float3 jewels(int2 g, float t)
{
    float3 c = lerp(float3(0.02, 0.10, 0.14), float3(0.03, 0.03, 0.12), g.y / 80.0) * ((g.x + g.y) % 6 < 3 ? 1 : 1.35); int2 e = g - int2(20, 13), i = e / 8, f = e % 8; bool well = all(e >= 0) && e.x < 56 && e.y < 64;
    if (well)
    {
        c = (i.x + i.y) % 2 ? float3(0.010, 0.010, 0.035) : float3(0.022, 0.020, 0.060); float n = t * 0.42 + hash(i) * 2.5; int turn_ = (int)n; float late = frac(n);
        f.y += (int)(max(0, 0.16 - late) * 60); int k = (int)(hash(i + (turn_ % 60) * 7) * 4.99); bool on = k == 0 ? set(0x3C7EFFFF, 0xFFFF7E3C, f) : k == 1 ? set(0x183C7EFF, 0xFF7E3C18, f) : k == 2 ? set(0x7EFFFFFF, 0xFFFFFF7E, f) : k == 3 ? set(0x18183C3C, 0x7E7EFFFF, f) : set(0x3C7EFFFF, 0x7E3C1818, f);
        if (on) { float3 h = k == 0 ? Pink : k == 1 ? Cyan : k == 2 ? Yellow : k == 3 ? Green : Violet; int s = f.x + f.y; c = h * (s < 5 ? 1.35 : s > 9 ? 0.45 : 0.85) + (s < 4 ? 0.28 : 0); if (late > 0.90) c = 1; }
    }
    else if (e.x >= -2 && e.x < 58 && e.y >= -2 && e.y < 66) c = float3(0.55, 0.62, 0.70);
    int2 s2 = g - int2(80, 20); if (set(0x3C7EFFFF, 0xFFFF7E3C, s2)) c = hue((int)(t * 0.4)) * (s2.x + s2.y < 5 ? 1.3 : 0.8); if (abs(g.x - 9) < 3 && g.y > 76 - (int)(40 * frac(t * 0.05)) && g.y < 77) c = (g.y % 3) ? Green : 0;
    return c;
}

/// Down into the sea.
float3 deep(int2 g, float t)
{
    float3 c = lerp(float3(0.03, 0.34, 0.55), float3(0.004, 0.030, 0.13), saturate(g.y / 66.0)); if ((g.x * 2 + g.y + (int)(t * 5)) % 44 < 9 && g.y < 44) c += float3(0.02, 0.08, 0.10) * (1 - g.y / 44.0);
    int x = g.x + (int)(t * 9), bed = 68 - (int)(7 * noise(float2(x * 0.06, 5)) + 2 * noise(float2(x * 0.31, 8))); int far = 62 - (int)(16 * noise(float2((g.x + (int)(t * 4)) * 0.05, 31))); if (g.y > far) c = float3(0.008, 0.07, 0.16);
    int weed = x / 6; if (hash1(weed % 200) > 0.5 && g.y > bed - 6 - (int)(12 * hash1(weed % 200 + 5)) && x % 6 == 3 + (int)round(1.4 * sin(g.y * 0.5 + t * 2 + weed))) c = (weed % 3) ? float3(0.04, 0.55, 0.25) : float3(0.75, 0.10, 0.35); if (g.y >= bed) c = (g.y == bed) ? float3(0.90, 0.70, 0.35) : hash(int2(x, g.y)) > 0.85 ? float3(0.40, 0.28, 0.14) : float3(0.55, 0.40, 0.20);
    [unroll] for (int k = 0; k < 5; k++) { float v = 9 + 6 * hash1(k + 3), way = k % 2 ? 1 : -1; int2 f = g - int2((int)fmod(t * v + 37 * k, 116) - 10, 14 + 10 * k + (int)(2 * sin(t * 1.6 + k))); if (way < 0) f.x = g.x - (96 - (int)fmod(t * v + 37 * k, 116)); int2 q = way > 0 ? f : int2(7 - f.x, f.y); if (set(0x00388CDE, 0xFFDE8C38, int2(q.x, q.y))) c = q.x == 5 && q.y == 3 ? 0.02 : (q.y % 3 == 1 ? 0.9 : hue(k * 2 + 1)); }
    int2 p = g - int2(40 + (int)(8 * sin(t * 0.5)), 34 + (int)(9 * sin(t * 0.8))); if (set(0x3C7EC3BD, 0xBDC37E3C, p)) c = float3(0.95, 0.55, 0.10); if (p.x > 1 && p.x < 6 && p.y > 2 && p.y < 5) c = float3(0.25, 0.75, 0.95); if (set(0x7EFFFFFF, 0x7E242466, p - int2(0, 8))) c = p.y < 12 ? float3(0.80, 0.42, 0.08) : float3(0.45, 0.22, 0.05); if (g.y < 34 + (int)(9 * sin(t * 0.8)) && g.x == p.x * 0 + 44 + (int)(8 * sin(t * 0.5 + (g.y - 34) * 0.01))) c = lerp(c, 0.7, 0.4);
    [unroll] for (int j = 0; j < 6; j++) { float u = frac(t * 0.24 + j / 6.0); int2 b = int2(44 + (int)(8 * sin(t * 0.5) + 3 * sin(u * 12 + j)), 33 + (int)(9 * sin(t * 0.8)) - (int)(u * 40)); if (all(abs(g - b) < 2) && !all(g == b)) c = float3(0.55, 0.90, 1.0); }
    return c;
}

float3 game(int k, float2 u, float t)
{
    t = fmod(t + k * 57.3, 3600) + 20; int2 g = int2(floor(u * float2(96, 80))); float3 c; [branch] switch (k) { case 0: c = keep(g, t); break; case 1: c = comet(g, t); break; case 2: c = bricks(g, t); break; case 3: c = coast(g, t); break; case 4: c = jewels(g, t); break; default: c = deep(g, t); break; }
    if (g.y < 8) { c *= 0.18; if (number(1000 * (k + 3) + (int)(t * 13) * 10, g - int2(4, 2))) c = 1; if (number(48200 + 7310 * k, g - int2(68, 2))) c = Yellow; if (g.y > 1 && g.y < 6 && abs(g.x - 48) < 12 && (g.x + 1) % 6 < 4) c = (g.x + 1) / 6 - 6 < 3 ? Red : 0.15; }
    return c;
}
/// The same on the glass of a tube: rows of light with a bit of dark between, brighter in the middle, dots that run into each other.
float3 tube(int k, float2 u, float t, float px)
{
    float2 q = u - 0.5; q *= 1 + 0.10 * dot(q, q); u = q + 0.5; float2 e = 0.5 - abs(q); if (min(e.x, e.y) < -0.01) return 0.004;
    float3 c = 0; [loop] for (int n = 0; n < 4; n++) { float2 o = n < 2 ? float2(1, 0.4) : float2(-0.4, 1); c += game(k, u + o * (n % 2 ? 0.25 : -0.25) * px, t); } c *= 0.25; // Four looks into each pixel, so that dots have clean edges.
    float row = 0.80 + 0.32 * cos(u.y * 80 * 2 * PI); c *= lerp(row, 0.80, smoothstep(0.004, 0.010, px)); c *= 1 - 1.1 * dot(q, q); c *= smoothstep(-0.005, 0.020, min(e.x, e.y));
    return c + 0.004;
}

/// The light that comes from a place in the picture of the room. px is how much of a screen a pixel is.
float3 Room(float2 at, float t, float px)
{
    float4 still = Still.SampleLevel(Clamp, at, 0), neon = Neon.SampleLevel(Clamp, at, 0); float3 c = light(still.rgb);
    // The sign. One of its letters is old, and stutters now and then.
    float old = 1; if (at.x > 0.594 && at.x < 0.636 && at.y < 0.26) { float s = fmod(t, 17); old = s < 1.7 ? 0.25 + 0.75 * step(0.45, noise(float2(t * 13, 2))) : 1; }
    c += light(neon.rgb) * (0.97 + 0.03 * sin(t * 47)) * old * lerp(1, 0.985, step(0.5, frac(t * 0.7)));
    // Each group of screens shines in the colours that its games have just now.
    float3 much = light(Glow.SampleLevel(Clamp, at, 0).rgb); float w = t * 0.35;
    c += much.x * lerp(float3(1.15, 0.42, 0.30), float3(0.95, 0.55, 0.62), noise(float2(w, 1))) * (0.75 + 0.35 * noise(float2(t * 2.1, 2))) + much.y * lerp(float3(0.42, 0.42, 1.05), float3(0.30, 0.95, 0.85), noise(float2(w, 5))) * (0.70 + 0.45 * noise(float2(t * 2.6, 7))) + much.z * lerp(float3(0.22, 0.52, 1.20), float3(0.35, 0.85, 1.0), noise(float2(w, 9))) * (0.78 + 0.35 * noise(float2(t * 1.9, 11)));
    // The screens themselves, and what shines around them.
    [loop] for (int k = 0; k < Screens; k++)
    {
        float3 h = mul(Screen[k], float3(at, 1)); float2 u = h.xy / h.z; if (h.z <= 0 || any(abs(u - 0.5) > 1.0)) continue;
        float far = length(max(abs(u - 0.5) - 0.5, 0));
        float3 tone_ = Lights[k] == 0 ? float3(1.0, 0.45, 0.38) : Lights[k] == 1 ? float3(0.45, 0.60, 1.0) : float3(0.30, 0.65, 1.1); c += tone_ * 0.030 * exp(-far * 7);
        [branch] if (far < 0.05 && neon.a > 0.01) c = lerp(c, c * 0.55 + tube(k, u, t, px) * 1.45, neon.a);
    }
    // Dust in the air, where light falls through it.
    float2 p = float2((at.x - 0.5) * 16 / 9, at.y - 0.5) * 1.035 + float2(0, 0.5);
    float air = clouds(float2(p.x * 1.6 + t * 0.012, p.y * 1.9 - t * 0.007), 3); return c + float3(0.016, 0.007, 0.030) * air * smoothstep(1.0, 0.1, p.y);
}
/// How we look about a little: what is near moves more than what is far. ThemeView.Sway says the same.
float2 Look(float t) { return float2(sin(t * 0.083) + 0.3 * sin(t * 0.19 + 1), 0.45 * sin(t * 0.067 + 2)); }

/// While the page lies over it, bright places are dimmer, as in shown().
float4 dimmed(float4 c, float clear) { c.rgb *= lerp(lerp(1, 0.68, smoothstep(0.22, 0.80, dot(c.rgb, float3(0.3, 0.59, 0.11)))), 1, clear); return c; }

float4 Show(Point v) : SV_Target
{
    float t = Time.x; float2 p = place(v.uv);
    // The picture covers the page.
    float wide = Size.x * Size.w; float2 q = float2(p.x * 9 / 16, p.y - 0.5) / 1.035 * (wide > 16.0 / 9 ? 16.0 / 9 / wide : 1) + 0.5;
    float2 at = q, look = Look(t); [unroll] for (int n = 0; n < 2; n++) at = q + look * float2(0.0105, 0.0085) * (Still.SampleLevel(Clamp, at, 0).a - 0.42);
    float3 c = Room(at, t, 1 / (Size.y * 0.115)); float2 o = v.uv - 0.5; c *= 1 - 0.55 * dot(o, o);
    float4 back = shown(c * 1.12, v.at.xy, 1);
    // The machines stand where the room hardly moves.
    float4 cranes = Cranes.SampleLevel(Clamp, q, 0); float3 run = Chase.SampleLevel(Clamp, q, 0).rgb;
    float3 w = saturate(1 - 3 * abs(frac(t / 0.6 - float3(0, 1, 2) / 3 + 0.5) - 0.5));
    back.rgb = saturate(back.rgb * (1 - cranes.a) + cranes.rgb + dot(run, w) * float3(1, 0.88, 0.58));
    return dimmed(back, Time.w);
}
