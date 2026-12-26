// A valley cut out of paper. Each layer throws a shadow on the one behind it. The sun, the season and the light are those of today.

static float day, dusk, night;
static float4 seasons; // How much of spring, summer, autumn and winter it is.

float3 pick(uint a, uint b, uint c, uint d) { return rgb(a) * seasons.x + rgb(b) * seasons.y + rgb(c) * seasons.z + rgb(d) * seasons.w; }

/// The upper edge of a hill, from the top of the picture. 2 is the farthest. The mountains are behind those.
float edge(float x, int k)
{
    float s = k * 13.7 + 2;
    if (k == 2) return 0.555 - 0.13 * noise(float2(x * 1.7 + s, 1)) - 0.018 * noise(float2(x * 7 + s, 2));
    if (k == 3) return 0.665 - 0.13 * noise(float2(x * 1.25 + s, 1)) - 0.012 * noise(float2(x * 6 + s, 2));
    if (k == 4) return 0.785 - 0.11 * noise(float2(x * 1.15 + s, 1)) - 0.010 * noise(float2(x * 5 + s, 2));
    return 0.925 - 0.10 * noise(float2(x * 1.3 + s, 1));
}

/// Where the stream runs through hill i, u below its crest, and how far below it the road is. ValleyScene.cs has the same.
float stream(float u, int i) { return (i == 3 ? 0.175 : 0.215) + 0.055 * sin(u * 34 + i * 2.2) + 0.25 * u * (i == 3 ? 0.5 : -0.6); }
float road(float x, int i) { return i == 3 ? 0.040 + 0.010 * sin(x * 5.1 + 1) : i == 4 ? 0.062 + 0.012 * sin(x * 4.3) : 0.030 + 0.006 * sin(x * 3.7); }
float tall(float y) { return 0.083 * (y - 0.36); } // A person whose feet are there.

/// How paper takes light: long fibres, and a fine tooth.
float paperlike(float2 q, float seed)
{
    float f = noise(mul(turn(seed * 1.7), q) * float2(46, 420)) * 0.5 + noise(mul(turn(seed * 1.7 + 0.9), q) * float2(380, 60)) * 0.5;
    return 0.90 + 0.12 * f + 0.10 * noise(q * 640 + seed * 9) - 0.05 * noise(q * 17 + seed);
}

static float px, t, light, s, seed, way, own; // One pixel, the time, how much lamps are on, and of this piece: its size, chance, where it looks and its own number.
static float4 pose;
static float2 lamp;
static float side; // Where the light comes from: 1 is the right.
static float3 tint, haze; static float hazy;
// What is on this pixel so far: paper as much as cover says, on a ground of which through is still to be seen, and light that is added.
static float3 c, glow; static float cover, through;

static float3 top, low; static float2 sun, moon;

/// What everything here goes by: the light and the season of this moment.
void Now()
{
    float h = Sun.w; t = Time.x; px = Size.w;
    day = smoothstep(-5, 12, h); dusk = exp(-pow((h - 2) / 7.5, 2)); night = smoothstep(1, -11, h); light = max(night, dusk * 0.8);
    float n = fmod(Time.z + 0.32, 4); // On its first day a season is already there.
    float4 away = abs(float4(n, n, n, n) - float4(0.5, 1.5, 2.5, 3.5)); away = min(away, 4 - away);
    seasons = saturate(1.15 - away * 1.15); seasons = pow(seasons, 3); seasons /= dot(seasons, 1);
    top = lerp(rgb(0x0B1230), pick(0x7CC4E8, 0x4FA9E2, 0x8FB9D6, 0xA9C4DC), day); low = lerp(rgb(0x3A4C8A), pick(0xFCE3E4, 0xE3F3F2, 0xFBE3C0, 0xEEF2F8), day);
    top = lerp(top, pick(0x6C5AA8, 0x5A55A8, 0x7A4A86, 0x5F6AAE), dusk * 0.8); low = lerp(low, pick(0xFFB59A, 0xFF9E62, 0xFF9350, 0xFFC2AC), dusk * 0.9);
    sun = float2(Sun.x / Sun.z * 1.15, 0.40 - Sun.y / Sun.z * 0.78); sun.y = smin(-sun.y, -0.125, 0.06) * -1; moon = float2(Moon.x / Moon.z * 1.15, 0.36 - Moon.y / Moon.z * 0.70);
    lamp = h > -4 ? sun : moon;
}
/// The light on hill g, and how much of the air is before it.
void air(float g)
{
    float near = g / 5;
    tint = lerp(lerp(rgb(0x90A6E4), rgb(0x6C86D2), near) * lerp(0.80, 0.52, near), 1, day); tint = lerp(tint, rgb(0xFFB088) * 0.95, dusk * 0.55);
    haze = lerp(low, top, 0.35); hazy = (1 - near) * 0.42 * (1 - night * 0.35);
}

// ---- What stands in the valley, one piece of paper after the other ----
// ValleyScene.cs says what is where. All of it goes by one rule of depth: how large something is comes only from where its feet are. What stands behind the crest of a
// hill is hidden by it from the feet up, and what stands on a slope has its shadow lying on the ground.

struct Piece
{
    float4 at;   // Where its foot is, how large it is, and on which hill it stands. Half a hill less is behind the crest of that hill, 9 is in the air.
    float4 how;  // What it is, chance, 1 for looking to the right and -1 to the left, and a number of its own.
    float4 pose; // Four more.
    float4 room; // What it takes up: left, bottom, right and top, in its own size.
};
cbuffer Pieces : register(b2) { Piece All[1024]; };

struct Cut { float4 at : SV_Position; float2 p : TEXCOORD0; float2 page : TEXCOORD1; nointerpolation uint n : TEXCOORD2; };

/// The hills go sideways a bit, the near ones more.
float sway(float hill) { return hill > 8 ? 0 : 0.012 * sin(Time.x * 0.045) * (ceil(hill) + 1); }

Cut Place(uint i : SV_VertexID, uint n : SV_InstanceID)
{
    static const float2 corners[6] = { float2(0, 1), float2(1, 1), float2(0, 0), float2(0, 0), float2(1, 1), float2(1, 0) };
    Piece o = All[n]; Cut c; float more = 3 * Size.w;
    float2 k = corners[i], b = lerp(o.room.xy * o.at.z - more, o.room.zw * o.at.z + more, k);
    c.p = b; c.page = float2(o.at.x - sway(o.at.w) + b.x, o.at.y - b.y); c.n = n;
    c.at = float4(c.page.x / (Size.x * Size.w * 0.5), 1 - 2 * c.page.y, 0, 1);
    return c;
}

float3 lit(float3 k) { return lerp(k * tint, haze, hazy); }
void lay(float3 k, float a) { c = lerp(c, k, a); cover = lerp(cover, 1, a); through *= 1 - a; }
/// What was laid down on this pixel, to go over the picture so far.
float4 done(float dark, float2 at)
{
    float3 k = shown(c * dark / max(cover, 1e-4), at).rgb * cover;
    // Light that is added counts more where it is dark, as eyes have it.
    return float4(k + max(shown(glow + 0.05, at).rgb - shown(0.05, at).rgb, 0), 1 - through);
}
void shade(float m) { c *= m; through *= pow(m, 0.62); }
/// Lays a piece of paper down. The cut edge catches the light. d is in the size of the piece.
void put(float3 k, float d) { d *= s; lay(lit(k) * (1 + 0.16 * smoothstep(-2.4, -0.8, d / px)), inside(d, px)); }
/// The same for what shines.
void shine(float3 k, float d, float a) { lay(k, inside(d * s, px) * a); }
/// The shadow of something r wide on the ground, away from the light.
void ground(float2 b, float r)
{
    float2 g = (b + float2(side * r * 0.55, 0)) / float2(r * (1.05 + 0.5 * abs(side)), r * 0.26);
    shade(1 - 0.34 * smoothstep(1.15, 0.35, length(g)) * (0.5 + 0.5 * day));
}
float3 cloth(float r)
{
    float k = floor(frac(r) * 8);
    return k < 1 ? rgb(0xE8473F) : k < 2 ? rgb(0x2F74C8) : k < 3 ? rgb(0xF5B32E) : k < 4 ? rgb(0x7A4FB0) : k < 5 ? rgb(0x18A08C) : k < 6 ? rgb(0xF07AA0) : k < 7 ? rgb(0xF3EEE2) : rgb(0xF07F2E);
}
float3 skin(float r) { float k = frac(r); return k < 0.3 ? rgb(0xF8D3B4) : k < 0.55 ? rgb(0xE2AC82) : k < 0.8 ? rgb(0xB0764C) : rgb(0x754A30); }
/// A shape with three corners.
float corner(float2 v, float2 a, float2 b, float2 e)
{
    float w = (b.x - a.x) * (e.y - a.y) - (b.y - a.y) * (e.x - a.x) > 0 ? 1 : -1;
    float2 n1 = normalize(float2(b.y - a.y, a.x - b.x)), n2 = normalize(float2(e.y - b.y, b.x - e.x)), n3 = normalize(float2(a.y - e.y, e.x - a.x));
    return max(max(dot(v - a, n1) * w, dot(v - b, n2) * w), dot(v - e, n3) * w);
}

/// How far p, with its foot at 0, is inside of a tree of height 1, where it is from left to right, and how high. Firs stand among round ones, whose crowns are cut like clouds.
float3 shape(float2 p, bool round_)
{
    float x = p.x, y = p.y, d, at = x / 0.27;
    if (!round_)
    {
        float tier = frac(saturate(y) * 4 - 0.4);
        d = y > 1 || y < 0 ? -1 : (y < 0.12 ? 0.022 - abs(x) : 0.25 * (1.06 - y) * (0.58 + 0.42 * (1 - tier)) - abs(x));
        at = (y < 0.12 ? 2.5 : at) + 10 * floor(saturate(tier) * 7); // Each bough lies on the one below it.
    }
    else
    {
        float2 q = float2(x, y - 0.66);
        float leaf = 0.200 - length(q * float2(1, 0.80));
        leaf = max(leaf, 0.115 - length(q - float2(0.130, -0.045))); leaf = max(leaf, 0.110 - length(q - float2(-0.135, -0.030)));
        leaf = max(leaf, 0.110 - length(q - float2(0.085, 0.115))); leaf = max(leaf, 0.105 - length(q - float2(-0.080, 0.125)));
        float stem = y < 0.6 && y > 0 ? 0.022 + 0.016 * saturate(0.2 - y) * 5 - abs(q.x + 0.010 * sin(y * 5)) : -1;
        float bough = y > 0.36 && y < 0.62 ? 0.011 - abs(abs(q.x) - (y - 0.36) * 0.42) : -1;
        d = max(leaf, stem);
        if (max(stem, bough) > 0 && (leaf < 0 || y < 0.66)) at = 3;
    }
    return float3(d, at, y);
}

void tree(float2 b, float2 page)
{
    bool round_ = own > 0.5; float a = seed;
    if (pose.x > 0) ground(b, 0.24);
    b.x += 0.05 * sin(t * 0.8 + a * 40) * pow(saturate(b.y), 2);
    shade(1 - 0.24 * smoothstep(-0.02, 0.03, shape(b + float2(0.030 * side, 0.030), round_).x) * step(0, b.y));
    float3 v = shape(b, round_);
    float fold = frac(v.y / 10 + 0.35) * 10 - 3.5, sheet = floor(v.y / 10 + 0.35);
    float3 leaf = round_ ? lerp(pick(0xF7A8C0, 0x4E9A4C, 0xE4672B, 0xE2ECF8), pick(0xFBD3DF, 0x7DB955, 0xF0A93A, 0xF6FAFF), a) : lerp(pick(0x3E7A55, 0x2B6B48, 0x4F6B3E, 0x6F97A4), pick(0x5A9A66, 0x3F8455, 0x6B7F45, 0x9CBCC8), a);
    leaf = lerp(leaf, lerp(rgb(0x6A4632), rgb(0x8A98B0), seasons.w * 0.4), step(1.9, abs(fold)) * 0.95); // The stem.
    // Folded along its middle: one half turns to the light and one away from it.
    float bright = (fold * side > 0 ? 1.13 : 0.80) * (round_ ? 1 : 0.82 + 0.05 * sheet);
    leaf = lerp(leaf, rgb(0xF6FAFF), seasons.w * (round_ ? smoothstep(0.62, 0.86, v.z) : smoothstep(1.5, 4.5, sheet)) * step(abs(fold), 1.9) * 0.85); // Snow lies on it.
    put(leaf * (0.86 + 0.22 * a) * bright * paperlike(page, 3), -v.x);
}

/// A house with its front and one side, folded from one sheet. pose: the colours of its walls and of its roof, and whether it is a church.
void house(float2 b)
{
    float3 wood = rgb((uint)pose.x), roof_ = lerp(rgb((uint)pose.y), rgb(0xF4F8FC), seasons.w * 0.92); bool church = pose.z > 0.5;
    float o = px / s, real = b.x; b.x *= way;
    shade(1 - 0.36 * smoothstep(0.55, -0.2, max(box(b + float2(0.25 * side * way, 0.05), float2(1.9, 0.16)), 0)) * (0.5 + 0.5 * day));
    shade(1 - 0.22 * smoothstep(0.30, -0.10, box(b + float2(0.16 * side * way, -1.05), float2(1.75, 0.95))));
    float sunny = side * way > 0 ? 1 : 0; // Whether the light comes from the long side.
    if (!church) { put(wood * 0.60, box(b - float2(0.95, 2.35), float2(0.15, 0.55))); put(roof_ * 0.9, box(b - float2(0.95, 2.92), float2(0.20, 0.07))); }
    // The long side.
    put(wood * (0.70 + 0.26 * sunny) * (0.93 + 0.07 * step(0.2, frac(b.y * 5))), box(b - float2(0.75, 0.68), float2(1.0, 0.70)));
    // The front, with its gable.
    float front = max(max(abs(b.x + 1) - 0.76, -b.y), (b.y - 1.35) * 0.62 - (0.76 - abs(b.x + 1)) * 0.78);
    put(wood * (1.04 - 0.20 * sunny) * (0.93 + 0.07 * step(0.2, frac(b.y * 5))), front);
    shade(1 - 0.30 * smoothstep(0.30, 0.0, 1.36 - b.y) * step(abs(b.x - 0.75), 1.0) * step(0, 1.36 - b.y));
    // The roof: the slab over the long side, and its edge over the front.
    float up = (b.y - 1.22) / 1.12, lean = 0.90 * up;
    float slab = max(abs(b.x - (0.88 - lean)) - 1.02, abs(b.y - 1.78) - 0.56);
    put(roof_ * (0.88 + 0.20 * sunny) * (0.90 + 0.10 * step(0.16, frac(b.y * 3.6))), slab);
    put(roof_ * 0.72, max(max(abs((b.y - 2.32) * 0.62 + abs(b.x + 1) * 0.78 - 0.02) - 0.085, abs(b.x + 1) - 0.95), 1.1 - b.y));
    // The door, the windows and their light.
    put(wood * 0.40, box(b - float2(-1.18, 0.50), float2(0.21, 0.50)));
    bool gable = b.x < -0.3 && !church; // The tower stands before the front of a church.
    float2 w = gable ? b - float2(-0.62, 0.78) : float2(abs(b.x - 0.75) - 0.45, b.y - 0.72); float win = box(w, gable ? float2(0.17, 0.20) : float2(0.24, 0.22));
    if (!church) win = min(win, length(b - float2(-1, 1.72)) - 0.15);
    put(rgb(0xF6EBD8) * 0.9, win - 0.055);
    float bars = min(abs(w.x), abs(w.y)) - 0.02;
    float3 inner = rgb(0xFFC45C) * (1.75 + 0.10 * sin(t * 1.9 + seed) * sin(t * 1.1));
    lay(lerp(lit(rgb(0x4A5A6A)), inner, light * pose.w), inside(win, o) * (1 - 0.75 * inside(bars, o)));
    glow += rgb(0xFFA63C) * (exp(-max(win, 0) * 3.2) * 0.22 + exp(-max(win, 0) * 1.3) * 0.09 * smoothstep(2.9, 1.2, abs(b.x))) * light * pose.w;
    if (church)
    {
        float2 k = b - float2(-1, 0);
        put(wood * 0.97, box(k - float2(0, 1.9), float2(0.52, 1.95))); put(wood * 0.80, box(k - float2(0.27, 1.9), float2(0.25, 1.95)));
        put(roof_ * (k.x * side * way > 0 ? 1.05 : 0.80), max(abs(k.x) * 0.95 - (5.5 - k.y) * 0.36, 3.78 - k.y));
        put(rgb(0xFFF6E0), length(k - float2(0, 3.1)) - 0.27);
        float a = Time.y * PI / 6, m = Time.y * 2 * PI; float2 z = (k - float2(0, 3.1)) * float2(way, 1);
        put(rgb(0x40342C), min(seg(z, 0, float2(sin(a), cos(a)) * 0.13), seg(z, 0, float2(sin(m), cos(m)) * 0.21)) - 0.028);
        put(wood * 0.40, box(k - float2(0, 0.48), float2(0.22, 0.48)));
    }
    else if (b.y > 2.9)
    {
        // Rings of smoke, cut out too.
        float2 m = float2(real - 0.95 * way, b.y - 3.0); float rise = saturate(m.y / 6.5); m.x -= 0.9 * rise * sin(t * 0.42 + seed + rise * 6) + rise * 1.6 * (1 + Wind.x);
        float u = -m.y * 0.62 + t * 0.55, n = floor(u); float2 g = float2(m.x / (0.22 + 0.55 * rise), (frac(u) - 0.5) / 0.62 / (0.26 + 0.5 * rise));
        float puff = length(g + float2(0.5 * sin(n * 2.4), 0)) - 0.95;
        lay(lerp(rgb(0x8E9CC4) * 0.6, 1, day), saturate(0.5 - puff * 3) * (1 - rise) * smoothstep(0, 0.08, rise) * 0.62);
    }
}

/// One of the paper people. pose: where in their stride they are, how far they stride, and how far each arm is lifted, 0 hangs down and PI is straight up. own is 1 for who sits.
void someone(float2 b)
{
    if (own < 0.5) ground(b, 0.17);
    b.x *= way;
    float2 r = hash2(float2(seed, 5.5)), r2 = hash2(float2(seed, 17.5)); bool skirt = r2.x > 0.55;
    float bob = abs(cos(pose.x)) * 0.030 * saturate(pose.y * 5) - own * 0.20; b.y -= bob;
    float a = sin(pose.x) * pose.y, lift = 0.05 * saturate(pose.y * 5);
    float2 f1 = float2(a, 0.03 + lift * max(0, cos(pose.x)) - bob), f2 = float2(-a, 0.03 + lift * max(0, -cos(pose.x)) - bob);
    f1 = lerp(f1, float2(0.27, 0.23), own); f2 = lerp(f2, float2(0.22, 0.23), own);
    float3 coat = cloth(r.x * 5.3), legs = lerp(rgb(0x37415C), rgb(0x6A4A3A), step(0.5, r2.y)), hair = r.y < 0.4 ? rgb(0x3A2A24) : r.y < 0.65 ? rgb(0x7A4A28) : r.y < 0.85 ? rgb(0xD9A24C) : rgb(0xC9CCD2), face = skin(r2.y * 3.7);
    float2 hip = float2(0, 0.43), neck = float2(0, 0.72);
    float body = max(abs(b.x) - lerp(skirt ? 0.215 : 0.150, 0.095, saturate((b.y - 0.34) / 0.42)), abs(b.y - (skirt ? 0.545 : 0.575)) - (skirt ? 0.235 : 0.205));
    float2 h1 = neck + float2(sin(pose.z), -cos(pose.z)) * 0.31, h2 = neck + float2(sin(pose.w), -cos(pose.w)) * 0.31;
    float head = length(b - float2(0.012, 0.905)) - 0.128;
    // The sheet behind them gets their shadow.
    float2 o = b + float2(0.055 * side * way, 0.050);
    shade(1 - 0.30 * smoothstep(0.045, -0.03, min(length(o - float2(0, 0.90)) - 0.12, seg(o, float2(0, 0.10 - bob), float2(0, 0.70)) - 0.13)) * step(-bob, b.y));
    put(coat * 0.62, seg(b, neck, h2) - 0.042); put(face * 0.8, length(b - h2) - 0.045);
    put(legs * 0.72, seg(b, hip, f2) - 0.050); put(legs, seg(b, hip, f1) - 0.050);
    put(rgb(0x2C2622), min(seg(b, f1, f1 + float2(0.06, 0)), seg(b, f2, f2 + float2(0.06, 0))) - 0.035);
    put(coat * (b.x > 0 ? 1.10 : 0.86), body);
    put(face, head);
    float locks = max(head - 0.018, 0.030 - (b.y - 0.905) + b.x * 0.55); if (skirt) locks = min(locks, seg(b, float2(-0.10, 0.92), float2(-0.13, 0.72)) - 0.045);
    put(hair, locks);
    put(rgb(0x2A201C), length((b - float2(0.070, 0.905)) * float2(1, 0.75)) - 0.016);
    // A cap of wool in winter, straw against the sun in summer.
    if (seasons.w + seasons.z * 0.5 > 0.4 + 0.3 * r.x)
    {
        put(cloth(r2.x * 9 + 0.3), min(max(head - 0.026, 0.955 - b.y), length(b - float2(-0.01, 1.065)) - 0.042));
        put(cloth(r2.x * 9 + 0.45), min(box(b - float2(0, 0.755), float2(0.10, 0.032)), seg(b, float2(-0.08, 0.74), float2(-0.20, 0.66 + 0.03 * sin(t * 5 + seed))) - 0.03));
    }
    else if (seasons.y > 0.5 && r.x > 0.45) put(rgb(0xF0D28A), min(box(b - float2(0.01, 0.985), float2(0.215, 0.014)), max(length(b - float2(0.01, 0.985)) - 0.115, 0.985 - b.y)));
    put(coat * 0.88, seg(b, neck - float2(0, 0.02), h1) - 0.042); put(face, length(b - h1) - 0.045);
}

void dog(float2 b)
{
    ground(b, 0.20); b.x *= way;
    float3 fur = seed > 0.6 ? rgb(0xF0E6D4) : seed > 0.3 ? rgb(0x9A6236) : rgb(0x4A3A34);
    float a = sin(pose.x) * 0.075; b.y -= 0.02 * abs(cos(pose.x));
    put(fur * 0.75, min(min(seg(b, float2(-0.17, 0.2), float2(-0.17 + a, 0.02)), seg(b, float2(-0.13, 0.2), float2(-0.13 - a, 0.02))), min(seg(b, float2(0.15, 0.2), float2(0.15 - a, 0.02)), seg(b, float2(0.11, 0.2), float2(0.11 + a, 0.02)))) - 0.026);
    put(fur * 0.9, seg(b, float2(-0.20, 0.27), float2(-0.33, 0.42 + 0.05 * sin(t * 13 + seed * 9))) - 0.022);
    put(fur, min(seg(b, float2(-0.15, 0.24), float2(0.14, 0.25)) - 0.085, min(length(b - float2(0.25, 0.38)) - 0.085, seg(b, float2(0.25, 0.36), float2(0.36, 0.345)) - 0.042)));
    put(fur * 0.6, seg(b, float2(0.21, 0.44), float2(0.185, 0.33)) - 0.030);
}

/// pose.x: how far down its head is.
void sheep(float2 b)
{
    ground(b, 0.28); b.x *= way;
    float2 at = lerp(float2(0.37, 0.52), float2(0.42, 0.13 + 0.02 * sin(t * 6 + seed * 9)), pose.x);
    put(rgb(0x3E3632), min(seg(float2(abs(b.x) - 0.17, b.y), float2(0, 0.25), float2(0, 0.02)), seg(float2(abs(b.x) - 0.09, b.y), float2(0, 0.25), float2(0, 0.04))) - 0.026);
    float wool = min(length((b - float2(0, 0.36)) * float2(0.72, 1)) - 0.20, min(length(b - float2(-0.20, 0.38)) - 0.14, min(length(b - float2(0.18, 0.40)) - 0.15, length(b - float2(-0.03, 0.47)) - 0.15)));
    put(rgb(0xFBF6EA) * (0.86 + 0.25 * smoothstep(0.2, 0.55, b.y)), wool);
    put(rgb(0x3E3632), min(seg(b, float2(0.25, 0.42), at) - 0.045, length((b - at) * float2(1, 0.9)) - 0.080));
}

/// A windmill with sails of paper. pose.x: how far they have turned.
void mill(float2 b)
{
    ground(b, 1.2);
    put(rgb(0xEFE3CC) * (b.x * side > 0 ? 1.02 : 0.80), max(abs(b.x) - 1.05 + b.y * 0.105, max(-b.y, b.y - 4.7)));
    put(lerp(rgb(0xB24A3C), rgb(0xF4F8FC), seasons.w * 0.9), max(length((b - float2(0, 4.65)) * float2(1, 0.9)) - 0.72, 4.6 - b.y)); put(rgb(0x6A4632), box(b - float2(0, 0.55), float2(0.26, 0.55)));
    lay(lerp(lit(rgb(0x4A5A6A)), rgb(0xFFC45C) * 1.7, light), inside((length((b - float2(0, 2.6)) * float2(1, 0.8)) - 0.20) * s, px));
    float2 h = mul(turn(pose.x), b - float2(0, 4.75)), v = abs(h.x) > abs(h.y) ? float2(abs(h.x), h.y * sign(h.x)) : float2(abs(h.y), -h.x * sign(h.y));
    float sail = box(v - float2(2.05, 0.30), float2(1.25, 0.27)); shade(1 - 0.16 * smoothstep(0.25, -0.05, sail));
    put(rgb(0xFBF4E4) * (frac(v.x * 2.4) < 0.12 || abs(v.y - 0.30) < 0.03 ? 0.72 : 1), sail); put(rgb(0x7A5236), min(seg(v, 0, float2(3.35, 0)) - 0.055, length(h) - 0.17));
}

/// The bridge with high arches between the hills. Its size is 1.
void arches(float2 b)
{
    float cell = 0.066, x = (frac(b.x / cell) - 0.5) * cell, y = -b.y;
    float hole = y > 0.034 ? abs(x) - 0.0245 : length(float2(x, y - 0.034)) - 0.0245, behind = y > 0.037 ? abs(x + 0.003 * side) - 0.0245 : length(float2(x + 0.003 * side, y - 0.037)) - 0.0245;
    shade(1 - 0.24 * smoothstep(0.005, -0.003, max(-behind, -y)));
    put(rgb(0xC9A88C) * (0.90 + 0.10 * step(0.14, frac(y * 150))) * (1 - 0.25 * smoothstep(0, 0.09, y)), max(-hole, -y));
    put(lerp(rgb(0xA88468), rgb(0xF4F8FC), seasons.w * 0.8), abs(y) - 0.0022);
}

/// A wheel with spokes. roll: how far it has turned, clockwise when it goes to the right.
void wheel(float2 q, float r, float roll)
{
    float l = length(q), spoke = abs(frac((atan2(q.y, q.x) + roll) / (2 * PI) * 5) - 0.5) / 5 * 2 * PI * l; // How far from the middle between two spokes, along the rim.
    put(rgb(0x2A262C), l - r); put(rgb(0xF2DFB4), l - r * 0.82);
    put(rgb(0x4A424C), max(l - r * 0.62, spoke - (0.1 * 2 * PI * l - r * 0.10))); put(rgb(0xF2DFB4), l - r * 0.22);
}

/// A train: b goes from its front to its back. own is how many cars, seed its colour. Smoke stays where it came out, and goes up. pose.x: where the front is.
void train(float2 p)
{
    float b = -p.x * way, y = p.y, o = px / s; float3 paint = cloth(seed);
    if (y > 0.016 && b > 0)
    {
        const float gap = 0.021; float whole = pose.x + p.x, k0 = floor(whole / gap);
        [loop] for (int k = -1; k <= 1; k++)
        {
            float x = (k0 + k + 0.5) * gap, age = ((pose.x - x) * way - 0.008) / pose.y; if (age < 0 || age > 5) continue;
            float2 g = float2(whole - x - age * 0.0016, y - 0.028 - 0.0068 * age + 0.0003 * age * age); float size = (0.0036 + 0.0018 * age) * (1 - smoothstep(2.6, 5, age));
            put(lerp(2.0, 1, day) * (g.y > 0 ? 1.03 : 0.90), length(g) - size);
        }
    }
    float len = 0.041 + own * 0.040, gone = pose.x * way; float2 e = float2(b, y);
    if (b < 0.041)
    {
        put(rgb(0x3A3640), min(corner(e, float2(-0.0012, 0.0012), float2(0.0040, 0.0012), float2(0.0040, 0.0068)), box(e - float2(0.0205, 0.0062), float2(0.0190, 0.0010)))); // What clears the track, and the frame.
        put(rgb(0x3A3640), min(box(e - float2(0.0085, 0.0225), float2(0.0018, 0.0055)), box(e - float2(0.0085, 0.0276), float2(0.0030, 0.0010))));
        put(rgb(0xF0C04A), max(length(e - float2(0.0185, 0.0178)) - 0.0030, 0.0150 - y));
        put(paint * (1.08 - 0.30 * smoothstep(0.0165, 0.0085, y)), box(e - float2(0.0165, 0.0126), float2(0.0125, 0.0032)) - 0.0020);
        put(rgb(0xF0C04A), max(abs(abs(b - 0.0170) - 0.0050) - 0.0006, abs(y - 0.0126) - 0.0052)); put(rgb(0x3A3640), box(e - float2(0.0030, 0.0126), float2(0.0010, 0.0050)));
        put(paint, box(e - float2(0.0345, 0.0148), float2(0.0062, 0.0090))); put(paint * 0.62, box(e - float2(0.0345, 0.0098), float2(0.0050, 0.0022))); put(rgb(0x2E2A34), box(e - float2(0.0345, 0.0245), float2(0.0080, 0.0008)) - 0.0004);
        lay(lerp(lit(rgb(0xBFE0EE)), rgb(0xFFC45C) * 1.7, light), inside(box(e - float2(0.0345, 0.0182), float2(0.0032, 0.0028)), o));
        glow += rgb(0xFFE0A0) * light * exp(-length(e - float2(0.001, 0.014)) * 160) * 0.9;
        // Two large wheels go together by a rod, small ones carry its front and the cab.
        bool large = b > 0.0098 && b < 0.0302; float at = large ? (b < 0.0200 ? 0.0149 : 0.0251) : b < 0.02 ? 0.0066 : 0.0352, r = large ? 0.0048 : 0.0029;
        wheel(float2(at - b, y - r), r, gone / r);
        float a = -gone / 0.0048; float2 pin = float2(-cos(a), sin(a)) * 0.0026 + float2(0, 0.0048);
        put(rgb(0xD5DAE2), seg(e, float2(0.0149, 0) + pin, float2(0.0251, 0) + pin) - 0.0007);
    }
    else if (b < len)
    {
        float k = floor((b - 0.041) / 0.040), x = b - 0.041 - k * 0.040 - 0.020;
        put(rgb(0x2E2A34), min(box(float2(x, y - 0.0066), float2(0.0180, 0.0010)), box(float2(x, y - 0.0066), float2(0.0205, 0.0005))));
        put(lerp(paint, rgb(0xFFF1D8), step(0.0132, y) * step(y, 0.0196)) * (0.93 + 0.07 * hash1(k)), box(float2(x, y - 0.0148), float2(0.0174, 0.0070)) - 0.0006); put(paint * 0.55, box(float2(x, y - 0.0230), float2(0.0180, 0.0008)) - 0.0006);
        float w = max(box(float2((frac(x / 0.0072) - 0.5) * 0.0072, y - 0.0164), float2(0.0020, 0.0022)) - 0.0003, abs(x) - 0.0150);
        lay(lerp(lit(rgb(0x5C7C94)), rgb(0xFFC45C) * 1.7, light), inside(w, o));
        const float r = 0.0038; float at = x < 0 ? -0.0115 : 0.0115; wheel(float2(at - x, y - r), r, gone / r);
    }
}

/// An arched bridge over the stream, and its rail, which is before whoever crosses. pose.x: half its length.
void bridge(float2 b, bool rail)
{
    float bow = 0.42 * smoothstep(pose.x, 0, abs(b.x)); float3 wood = lerp(rgb(0xA8703E), rgb(0xD8DCE8), seasons.w * 0.4);
    if (rail)
    {
        bow -= 0.10; float d = min(abs(b.y - bow - 0.36) - 0.035, max(abs(frac(b.x * 1.5) - 0.5) / 1.5 - 0.035, abs(b.y - bow - 0.18) - 0.18));
        put(wood * 1.15, max(d, abs(b.x) - pose.x));
        return;
    }
    shade(1 - 0.30 * smoothstep(0.15, 0, abs(b.y - bow + 0.42)) * step(abs(b.x), pose.x * 0.8));
    put(wood * (0.85 + 0.15 * step(0.18, frac(b.x * 5))), max(abs(b.y - bow + 0.06) - 0.10, abs(b.x) - pose.x));
}

/// A boat folded from paper. pose.x: how it rolls.
void boat(float2 b)
{
    b = mul(turn(pose.x), b);
    shade(1 - 0.25 * smoothstep(0.35, 0, length((b + float2(0, 0.05)) * float2(0.35, 1.4)) - 0.10));
    put(rgb(0xFFFFFF) * (b.x > 0 ? 0.98 : 0.80), max(abs(b.x) * 1.7 - (1.05 - b.y), 0.1 - b.y) * 0.5);
    put((b.x > 0 ? 1.02 : 0.88) * lerp(1, cloth(seed), 0.75), max(max(abs(b.x) - 0.50 - b.y * 0.75, -b.y), b.y - 0.42 - abs(b.x) * 0.16));
}

float bag(float2 v) { return smin(length(v * float2(1, v.y > 0 ? 0.80 : 1)) - 1, max(abs(v.x) - 0.52 + (v.y - 0.90) * 0.6, abs(v.y - 1.16) - 0.32), 0.3); }
/// A balloon with two who look down and wave.
void balloon(float2 b)
{
    b.y = -b.y; float o = px / s;
    float2 h = hash2(float2(seed, 3)); float3 one = h.x < 0.25 ? rgb(0xF25F5C) : h.x < 0.5 ? rgb(0x2F8FC8) : h.x < 0.75 ? rgb(0xF5A52E) : rgb(0x8A55B8);
    shade(1 - 0.30 * smoothstep(0.35, -0.15, bag(b - float2(-0.16 * side, 0.24))));
    float d = bag(b), a = asin(clamp(b.x / sqrt(max(1 - b.y * b.y * (b.y > 0 ? 0.64 : 1), 0.02)), -1, 1)) / PI * 7, stripe = step(0.5, frac(a * 0.5 + 0.25)), fold = frac(a + 0.5);
    float3 k = lerp(one, rgb(0xFFF1D0), stripe) * (0.84 + 0.22 * fold) * (1 + 0.14 * side * b.x); // Each strip is folded.
    k = lerp(k, rgb(0xFFF6E0), step(abs(b.y - 0.02 + 0.06 * (abs(frac(a) - 0.5) * 2)), 0.10)); // A garland around it.
    float fire = smoothstep(0.55, 0.9, sin(t * 0.55 + seed)) * (0.85 + 0.15 * sin(t * 21)), dim = lerp(0.30, 1, day);
    k = k * dim + k * rgb(0xFFC070) * light * (0.55 + 1.9 * fire) * exp(-length(b - float2(0, 0.9)) * 0.8) * 1.6; // Its flame lights it from within.
    glow += one * light * exp(-max(d, 0) * 3) * (0.04 + 0.12 * fire) * smoothstep(0.75, 0.3, d);
    lay(k * (1 + 0.16 * smoothstep(-2.4 * o, -0.8 * o, d)), inside(d, o));
    lay(rgb(0x6A4A34) * dim, inside(seg(float2(abs(b.x), b.y), float2(0.34, 1.42), float2(0.24, 2.05)) - max(0.018, o * 0.45), o));
    [unroll] for (int n = 0; n < 2; n++)
    {
        float2 g = b - float2(n ? 0.12 : -0.12, 1.90); float w = n ? 1 : -1, lift = n ? sin(t * 0.23) : sin(t * 0.31 + 2), arm = lift > 0.1 ? 2.5 + 0.35 * sin(t * 8 + n) : 0.5;
        lay(cloth(seed * 0.37 + n * 0.3) * dim, inside(min(box(g - float2(0, 0.16), float2(0.07, 0.10)), seg(g, float2(w * 0.05, 0.09), float2(w * 0.05, 0.09) + float2(w * sin(arm), cos(arm)) * 0.24) - 0.028), o));
        lay(skin(seed * 0.7 + n * 0.31) * dim, inside(length(g) - 0.085, o)); lay(rgb(0x4A3024) * dim, inside(max(length(g) - 0.095, g.y + 0.02), o));
    }
    lay(rgb(0xB07A3E) * (0.80 + 0.20 * step(0.5, frac(b.x * 7 + floor(b.y * 14) * 0.5))) * dim, inside(box(b - float2(0, 2.23), float2(0.27 - (b.y - 2.23) * 0.10, 0.18)), o)); lay(rgb(0x7A4A28) * dim, inside(box(b - float2(0, 2.06), float2(0.31, 0.035)), o));
    float flame = max(abs(b.x) - 0.10 * (b.y - 1.2) * 2.4, max(1.24 - b.y, b.y - 1.66)); lay(rgb(0xFFC45C) * 1.7, inside(flame, o) * fire);
}

/// A kite, seen from the hand that holds it. pose: where it is, how it leans, and how far it is out.
void kite(float2 p)
{
    float2 k = pose.xy; float v = saturate(p.y / k.y);
    float x = lerp(0, k.x, v) - 0.025 * sin(PI * v); if (p.y > 0 && p.y < k.y) lay(lit(rgb(0xFFFDF4)), inside(abs(p.x - x) * 0.80 - px * 0.4, px) * 0.55 * pose.w); // The string hangs through a bit.
    float2 b = mul(turn(pose.z), p - k) / 0.020; float f = 0.020; float a = pose.w;
    shade(1 - 0.22 * a * smoothstep(0.35, -0.1, abs(b.x + 0.2 * side) * 1.35 + abs(b.y + 0.2) * 0.8 - 1));
    float2 z = float2(b.x - 0.22 * sin(b.y * 2.4 + t * 4.5) * saturate(-b.y - 1.2), (frac(b.y * 1.1) - 0.5) / 1.1);
    if (b.y < -1.2 && b.y > -4.6) { lay(lit(rgb(0xFFF6E0)), inside((abs(z.x) - 0.030) * f, px) * a); lay(lit(cloth(floor(b.y * 1.1) * 0.29 + 0.1)), inside(max(abs(z.y) - abs(z.x) * 0.8, abs(z.x) - 0.26) * f, px) * a); }
    float d = (abs(b.x) * 1.35 + (b.y > 0 ? b.y * 1.15 : -b.y * 0.72) - 1) * 0.6;
    lay(lit((b.x > 0) == (b.y > 0) ? rgb(0xF25F5C) : (b.x > 0 ? rgb(0xF5B32E) : rgb(0x2F9FC8))) * (1 + 0.16 * smoothstep(-2.4, -0.8, d * f / px)), inside(d * f, px) * a);
}

/// A crane folded from paper. pose.x: how its wings are. The far wing is laid down first.
void crane(float2 b)
{
    b.x *= way; float3 sheet = own < 0.5 ? rgb(0xF25F5C) : own < 2.5 ? rgb(0xFFFFFF) : rgb(0x7CC4E8); float f = pose.x;
    float2 top = float2(-0.22, 1.05 * f);
    put(sheet * 0.66, corner(b - float2(0.12, 0.03), float2(0.42, 0.05), float2(-0.42, 0.05), top));
    put(sheet * 0.80, min(min(seg(b, float2(0.95, 0.42), float2(1.20, 0.30)) - 0.05, seg(b, float2(-0.40, 0), float2(-1.10, 0.34)) - 0.055), corner(b, float2(0.55, 0.06), float2(-0.55, 0.06), float2(0, -0.26))));
    put(sheet * 0.92, seg(b, float2(0.40, 0), float2(0.95, 0.42)) - 0.06);
    put(sheet * (f > 0 ? 1.02 : 0.90), corner(b, float2(0.42, 0.05), float2(-0.42, 0.05), top));
}

/// A lantern that rises. own: how much of it is there.
void lantern(float2 b)
{
    float g = length(b); glow += rgb(0xFF9A3C) * (exp(-g * 0.9) * 0.30 + exp(-g * 0.5) * 0.06) * smoothstep(8, 4, g) * own;
    shine(lerp(rgb(0xF07A34), rgb(0xFFD27A), smoothstep(0.8, -0.9, b.y)) * (1.35 + 0.12 * sin(t * 6 + seed)) * (0.86 + 0.14 * step(0.1, frac(b.x * 1.4))), max(abs(b.x) - 0.72 - b.y * 0.16, abs(b.y) - 0.95), own);
}

/// Everything small that somebody holds or stands beside. own says which.
void thing(float2 b)
{
    b.x *= way; float k = own;
    if (k < 0.5) // A wheelbarrow with flowers, or firewood.
    {
        put(rgb(0x8A5A34), seg(b, float2(0.20, 0.47), float2(0.92, 0.24)) - 0.022);
        [unroll] for (int n = 0; n < 3; n++) put(lerp(cloth(n * 0.27 + seed), rgb(0x9A6A40), seasons.w), length(b - float2(0.48 + 0.14 * n, 0.55 - 0.02 * n)) - 0.085);
        put(rgb(0x2F8F9A), max(abs(b.x - 0.63) - 0.12 - b.y * 0.32, abs(b.y - 0.38) - 0.13)); put(rgb(0x3A3634), abs(length(b - float2(0.86, 0.12)) - 0.085) - 0.026);
    }
    else if (k < 1.5) // A balloon on a string.
    {
        float2 up = pose.xy; put(rgb(0xF6F2E8), seg(b, float2(0.31, 0.70), up - float2(0, 0.18)) - 0.010); put(cloth(seed * 3) * (b.x > up.x ? 1.1 : 0.88), length((b - up) * float2(1, 0.86)) - 0.17);
    }
    else if (k < 2.5) // A light to carry.
    {
        float2 at = b - float2(0.24, 0.40); put(rgb(0x4A3426), box(at, float2(0.055, 0.080))); shine(rgb(0xFFC45C) * 1.8, box(at, float2(0.036, 0.056)), light);
        float g = length(at); glow += rgb(0xFFA63C) * (exp(-g * 3.4) * 0.34 + exp(-g * 1.4) * 0.07) * smoothstep(3, 1.5, g) * light;
    }
    else if (k < 3.5) // A bicycle. pose.x: how far its wheels have turned.
    {
        ground(b, 0.36); float2 w = b.x < 0 ? b - float2(-0.34, 0.22) : b - float2(0.36, 0.22); float a = atan2(w.y, w.x) + pose.x;
        put(rgb(0xE8E2D6), max(abs(frac(a / PI * 3) - 0.5) * length(w) - 0.010, length(w) - 0.2)); put(rgb(0x2E2A28), abs(length(w) - 0.20) - 0.026);
        put(cloth(seed), min(min(seg(b, float2(-0.34, 0.22), float2(-0.02, 0.24)), seg(b, float2(-0.02, 0.24), float2(0.26, 0.56))), min(seg(b, float2(-0.34, 0.22), float2(-0.10, 0.55)), min(seg(b, float2(-0.10, 0.55), float2(0.26, 0.56)), seg(b, float2(0.36, 0.22), float2(0.24, 0.72))))) - 0.026);
    }
    else if (k < 4.5) // A snowman.
    {
        ground(b, 0.42); put(rgb(0xF6FAFF) * (0.86 + 0.14 * smoothstep(-0.3, 0.3, b.x * side)), length(b - float2(0, 0.33)) - 0.36); put(rgb(0xF6FAFF) * (0.90 + 0.14 * smoothstep(-0.3, 0.3, b.x * side)), length(b - float2(0, 0.82)) - 0.26); put(rgb(0xF6FAFF) * 1.03, length(b - float2(0, 1.20)) - 0.19);
        put(rgb(0x2E2A30), min(min(box(b - float2(0, 1.36), float2(0.22, 0.02)), box(b - float2(0, 1.48), float2(0.13, 0.12))), length(float2(abs(b.x) - 0.065, b.y - 1.24)) - 0.024));
        put(rgb(0xF07F2E), seg(b, float2(0, 1.18), float2(0.16, 1.16)) - 0.022); put(rgb(0xD8362E), box(b - float2(0, 1.02), float2(0.16, 0.035)));
        put(rgb(0x6A4632), min(seg(b, float2(-0.22, 0.88), float2(-0.56, 1.10)), seg(b, float2(0.22, 0.88), float2(0.56, 1.12))) - 0.018);
    }
    else if (k < 5.5) { ground(b, 0.12); float2 e = b - pose.xy; put(frac(atan2(e.y, e.x) / PI + t * 0.8) < 0.5 ? rgb(0xF25F5C) : rgb(0xFFF6E0), length(e) - 0.15); } // A ball.
    else if (k < 6.5) { float rope = 0.62 + (1 - pow(b.x / 1.05, 2)) * 0.72 * pose.x; put(rgb(0xE8473F), max(abs(b.y - rope) * 0.8 - 0.022, abs(b.x) - 1.05)); } // A long rope.
    else if (k < 7.5) // A blanket with a basket.
    {
        float2 g = float2(b.x + b.y * 0.7, b.y); put((frac(g.x * 2.2) < 0.5) == (frac(g.y * 5) < 0.5) ? rgb(0xF6F0E4) : rgb(0xDE4A48), box(g, float2(1.25, 0.24)));
        put(rgb(0x8A5A2C), abs(length((b - float2(0.05, 0.32)) * float2(1, 0.9)) - 0.17) - 0.02); put(rgb(0xB07A3E), box(b - float2(0.05, 0.20), float2(0.20, 0.13)));
    }
    else if (k < 8.5) // A fire.
    {
        float r = length(b - float2(0, 0.35)); glow += rgb(0xFF8A34) * (exp(-r * 1.6) * 0.30 + exp(-r * 0.7) * 0.09) * smoothstep(4.4, 2, r) * pose.x * (0.9 + 0.1 * sin(t * 9) * sin(t * 5.3));
        put(rgb(0x5A3A28), min(seg(b, float2(-0.36, 0.04), float2(0.30, 0.16)), seg(b, float2(0.36, 0.04), float2(-0.30, 0.16))) - 0.06);
        [unroll] for (int n = 0; n < 3; n++)
        {
            // Flames, cut out one smaller than the other.
            float h = (0.95 - 0.26 * n) * (0.86 + 0.14 * sin(t * (7 + n) + n)), y = (b.y - 0.10) / h, lean = 0.10 * sin(t * 5 + n * 2 + y * 3) * y;
            float d = y < 0 || y > 1 ? 1 : abs(b.x - lean) - (0.36 - 0.09 * n) * sqrt(y * 6) * pow(abs(1 - y), 1.1) * 0.62;
            shine((n == 0 ? rgb(0xF0502A) : n == 1 ? rgb(0xFF9A2E) : rgb(0xFFE27A)) * 1.6, d, pose.x);
        }
    }
    else if (k < 9.5) // A rod with its line. pose.x: how much a fish has bitten.
    {
        float bite = pose.x; float2 up = float2(1.55, 1.25 + 0.45 * bite), hook = lerp(float2(1.75, -0.35 + 0.02 * sin(t * 2)), float2(1.42, 0.55), bite);
        put(rgb(0xF6F2E8), seg(b, up, hook) - 0.010); put(rgb(0x6A4632), seg(b, float2(0.30, 0.62), up) - 0.022);
        if (bite > 0.02) { float2 f = b - hook + float2(0, 0.14); f.x += 0.04 * sin(t * 30); put(rgb(0xF08A4A), min(length(f * float2(1.8, 1)) - 0.14, max(abs(f.x) - (-0.10 - f.y) * 0.8, -0.24 - f.y))); }
        else put(rgb(0xE8473F), length(b - hook) - 0.055);
    }
    else if (k < 10.5) // Washing on a line.
    {
        put(rgb(0x7A5236), seg(float2(abs(b.x) - 1.55, b.y), 0, float2(0, 1.35)) - 0.035);
        float cord = 1.30 - 0.10 * (1 - b.x * b.x / 2.4); if (abs(b.x) < 1.55) put(rgb(0xF6F2E8), abs(b.y - cord) - 0.012);
        float n = floor(b.x / 0.42), x = (frac(b.x / 0.42) - 0.5) * 0.42, hang = 0.40 + 0.22 * hash1(n + 3), blow = 0.06 * sin(t * 2.4 + n * 1.3 + b.y * 4) * (cord - b.y);
        if (abs(n + 0.5) < 3.4) put(cloth(hash1(n + 8) + 0.05) * (1 + 0.12 * sin(t * 2.4 + n + b.y * 9)), box(float2(x + blow, b.y - cord + hang * 0.5), float2(0.155, hang * 0.5)));
    }
    else if (k < 11.5) // A hoe. pose: from where to where it goes.
    {
        float2 along = normalize(pose.zw - pose.xy); put(rgb(0x8A5A34), seg(b, pose.xy - along * 0.35, pose.zw) - 0.022); put(rgb(0x59616C), seg(b, pose.zw, pose.zw + float2(-along.y, along.x) * -0.16) - 0.040);
    }
    else if (k < 12.5) // The large tree with a swing. pose.x: where the swing is.
    {
        ground(b, 1.2); float3 bark = lerp(rgb(0x6A4632), rgb(0x8A98B0), seasons.w * 0.4);
        put(bark * (b.x > -0.9 ? 1.1 : 0.85), min(max(abs(b.x + 0.9 + 0.06 * sin(b.y * 2)) - 0.17 - 0.12 * exp(-b.y * 3), max(-b.y, b.y - 3.6)), seg(b, float2(-0.9, 2.15), float2(1.35, 2.52)) - 0.085));
        float2 q = b - float2(-0.75, 3.35); q.x += 0.03 * sin(t * 0.8) * q.y;
        float leaf = min(min(length(q) - 1.05, length(q - float2(0.95, -0.15)) - 0.72), min(length(q - float2(-0.95, -0.20)) - 0.72, min(length(q - float2(0.50, 0.70)) - 0.70, length(q - float2(-0.50, 0.75)) - 0.68)));
        float inner = min(length(q - float2(-0.15, 0.25)) - 0.62, min(length(q - float2(0.55, 0.05)) - 0.42, length(q - float2(-0.75, 0.0)) - 0.42));
        float3 l = pick(0xF9B4CA, 0x5DA84E, 0xEC7E2E, 0xEEF4FC) * paperlike(b * 0.06, 3); put(l * (q.x * side > 0 ? 1.06 : 0.88), leaf);
        if (leaf < 0) shade(1 - 0.20 * smoothstep(0.12, 0.0, inner) * step(0, inner)); put(l * 1.12, inner);
        float a = pose.x; float2 from = float2(0.72, 2.42), seat = from + float2(sin(a), -cos(a)) * 1.95;
        put(rgb(0xE9DCC0), min(seg(b, from - float2(0.07, 0), seat - float2(0.07, 0)), seg(b, from + float2(0.07, 0), seat + float2(0.07, 0))) - 0.014); put(rgb(0xC0392F), seg(b, seat - float2(0.17, 0), seat + float2(0.17, 0)) - 0.035);
    }
    else if (k < 13.5) // A bench.
    {
        ground(b, 0.8); put(rgb(0x4A4038), box(float2(abs(b.x) - 0.66, b.y - 0.30), float2(0.035, 0.32))); put(rgb(0xA0683C), min(box(b - float2(0, 0.24), float2(0.85, 0.035)), box(b - float2(0, 0.58), float2(0.85, 0.075))));
    }
    else if (k < 14.5) { float2 h = float2(abs(b.x), b.y); put(rgb(0xEE4B5E), min(length(h - float2(0.062, 0.03)) - 0.074, max(h.x * 0.75 - h.y * 0.62 - 0.062 - max(0, h.y) * 9, max(h.x * 0.78 - (h.y + 0.17) * 0.62, h.y - 0.02)))); } // A heart.
    else if (k < 15.5) // A sled. pose.x: how it leans, pose.y: whether it is pulled.
    {
        b = mul(turn(pose.x), b); ground(b, 0.3);
        put(rgb(0xC0392F), min(seg(b, float2(-0.34, 0.16), float2(0.30, 0.16)) - 0.035, min(seg(b, float2(-0.36, 0.03), float2(0.30, 0.03)), seg(b, float2(0.30, 0.03), float2(0.42, 0.18))) - 0.022)); if (pose.y > 0.5) put(rgb(0x6A4632), seg(b, float2(-0.33, 0.14), float2(-0.95, 0.52)) - 0.014);
    }
    else if (k < 16.5) // A guitar, and pose.x: how far a note of it has gone.
    {
        float2 g = b - float2(0.10, 0.40); put(rgb(0xD98A3A), min(length(g) - 0.13, length(g - float2(0.15, 0.07)) - 0.095)); put(rgb(0x5A3A28), min(seg(g, float2(0.2, 0.09), float2(0.50, 0.24)) - 0.022, length(g - float2(0.04, 0.02)) - 0.04));
        float u = pose.x; float2 h = b - float2(0.45 + 0.25 * u + 0.08 * sin(u * 9), 1.0 + 0.9 * u); put(rgb(0x35304A), min(length((h + float2(0.04, 0)) * float2(0.8, 1)) - 0.055, box(h - float2(0.015, 0.13), float2(0.013, 0.13))) + 0.08 * saturate(u * 5 - 4));
    }
    else put(rgb(0x7A5236), seg(b, float2(0.30, 0), float2(0.30, 1.15)) - 0.025); // A staff.
}

float4 Thing(Cut v) : SV_Target
{
    Now(); Piece o = All[v.n];
    s = o.at.z; seed = o.how.y; way = o.how.z; own = o.how.w; pose = o.pose;
    float hill = o.at.w; float2 p = v.page, b = v.p / s;
    side = clamp((lamp.x - p.x + v.p.x) * 1.6, -1, 1); side = abs(side) < 0.25 ? (side < 0 ? -0.25 : 0.25) : side;
    // Hills before it hide it, and throw their shadow on it.
    float seen = 1, dark = 1;
    if (hill < 8)
        [loop] for (int g = (int)ceil(hill + 0.01); g < 6; g++)
        {
            float x = p.x + sway(g), up = edge(x, g) - p.y; seen *= inside(-up, px);
            dark *= 1 - smoothstep(0.024 + 0.004 * g, 0, edge(x - 0.006, g) - p.y - 0.002) * 0.42 * (0.52 + 0.20 * day) * (g > hill + 0.6 ? 1 : 0);
        }
    if (seen <= 0) discard;
    air(hill < 8 ? ceil(hill) : 5); hazy *= hill > 8 ? 0 : frac(hill) > 0.2 ? 0.75 : 0.5;
    c = 0; glow = 0; cover = 0; through = 1;
    int kind = (int)o.how.x;
    [branch] switch (kind)
    {
        case 0: tree(b, p); break;
        case 1: house(b); break;
        case 2: someone(b); break;
        case 3: dog(b); break;
        case 4: sheep(b); break;
        case 5: mill(b); break;
        case 6: arches(b); break;
        case 7: train(b); break;
        case 8: bridge(b, false); break;
        case 9: bridge(b, true); break;
        case 10: boat(b); break;
        case 11: balloon(b); break;
        case 12: kite(b); break;
        case 13: crane(b); break;
        case 14: lantern(b); break;
        default: thing(b); break;
    }
    return done(dark, v.at.xy) * seen;
}

/// One range of mountains, folded from paper: how high its edge is, and of the mountain that is there its middle, its summit and chance.
float4 range(float x, int i)
{
    float wide = i ? 0.46 : 0.40, n0 = floor(x / wide); float4 best = float4(9, 0, 0, 0);
    [unroll] for (int k = -2; k <= 2; k++)
    {
        float n = n0 + k; float2 h = hash2(float2(n + 40, i * 7 + 5)); float mid = (n + 0.5 + (h.x - 0.5) * 0.55) * wide, u = x - mid, far = abs(u);
        float up = (i ? 0.335 : 0.225) - (i ? 0.145 : 0.150) * h.y, e = up + far * (i ? 0.95 : 1.10) / (1 + 1.6 * far);
        e += (noise(float2(x * 26 + i * 9, n)) - 0.5) * 0.020 * smoothstep(0, 0.05, far) + abs(frac(x * 17 + h.x * 5) - 0.5) * 0.012 * smoothstep(0.01, 0.06, far);
        if (e < best.x) best = float4(e, mid, up, h.x + n * 3);
    }
    return best;
}

/// A sheet of a cloud: circles of paper on a straight edge.
float puffs(float2 g, float seed, float wide, float high)
{
    float d = seg(g, float2(-wide, 0), float2(wide, 0)) - 0.014;
    [unroll] for (int j = 0; j < 4; j++)
    {
        float h = hash1(seed + j * 3.7), x = (j - 1.5) / 2 * wide * 1.15 + (h - 0.5) * 0.02, r = high * (1 - 0.55 * pow(abs(x) / wide, 1.6)) * (0.80 + 0.35 * h);
        d = min(d, length(g - float2(x, 0.014 - r)) - r);
    }
    return d;
}

float4 Show(Point v) : SV_Target
{
    Now(); float2 p = place(v.uv);
    c = 0;
    [branch] if (p.y < edge(p.x + 0.036 * sin(t * 0.045), 2) + 3 * px) // The hills hide the rest of it.
    {
        // ---- Sky, in rings of paper around the sun ----
        float r = length(p - lamp);
        float wave = r + 0.008 * sin(atan2(p.y - lamp.y, p.x - lamp.x) * 5 + 1) * smoothstep(0.25, 0.8, r);
        float ring_ = floor(wave * 8.5), in_ = frac(wave * 8.5);
        c = lerp(low, top, saturate(ring_ / 8.5 * 1.25));
        c *= 1 - 0.15 * exp(-in_ * 6.5) * (ring_ > 0 ? 1 : 0) * (0.55 + 0.45 * day);
        c *= 1 + 0.06 * smoothstep(0.965, 1.0, in_); // The cut edge of each ring catches the light.
        c *= lerp(1, paperlike(p, ring_), 0.55);
        if (night > 0.01)
        {
            c += (stars(p * 38, 0.35, t) * 0.8 + stars(p * 16 + 3, 0.14, t) * 1.2 + falling(p, t, px)) * night;
            float2 m = moonface((p - moon) / 0.052, Moon.w, px / 0.052);
            c = lerp(c, rgb(0xFFF3D2) * max(m.x, 0.06) * 1.25, m.y * night);
            c += rgb(0x9AB2FF) * (exp(-length(p - moon) * 9) * 0.16 + exp(-length(p - moon) * 3.2) * 0.05) * night;
        }
        // The sun: a round sheet on two stars with many rays, which turn slowly, one against the other.
        float up_ = smoothstep(-9, -4, Sun.w);
        if (up_ > 0)
        {
            float2 q = p - sun; float disk = length(q), a = atan2(q.y, q.x) / (2 * PI);
            float3 warm = lerp(rgb(0xFF6A3A), rgb(0xFFC94A), saturate(Sun.w / 22)), bright = lerp(rgb(0xFF9A4C), rgb(0xFFF0A8), saturate(Sun.w / 22));
            c = lerp(c, lerp(warm, 1, 0.45) * 1.10, exp(-max(disk - 0.05, 0) * 9) * 0.55 * up_);
            [unroll] for (int k = 0; k < 2; k++)
            {
                float ray = abs(frac(a * 16 + (k ? 0.5 : 0) + t * (k ? -0.010 : 0.008)) * 2 - 1), d = (disk - lerp(k ? 0.066 : 0.074, k ? 0.080 : 0.100, ray)) * 0.62;
                c *= 1 - 0.13 * smoothstep(0.012, 0, d) * up_;
                c = lerp(c, lerp(bright, warm, k ? 0.35 : 0.10) * (k ? 1.04 : 1.10) * (1 + 0.10 * smoothstep(-0.0024, -0.0006, d)) * paperlike(q, k + 2), inside(d, px) * (k ? 0.95 : 0.70) * up_);
            }
            c *= 1 - 0.20 * smoothstep(0.066, 0.050, length(q - float2(0.002, 0.005))) * up_;
            c = lerp(c, lerp(bright, warm, smoothstep(-0.05, 0.06, q.y) * 0.45) * 1.32 * paperlike(q, 5) * (1 + 0.10 * smoothstep(-0.0024, -0.0006, disk - 0.056)), inside(disk - 0.056, px) * up_);
        }

        // Clouds, each of three sheets, the front one the smallest and brightest.
        float3 white = lerp(rgb(0x46568C), rgb(0xFFFFFF), day), grey_ = lerp(rgb(0x2C3A6C), lerp(top, 1, 0.55), day); white = lerp(white, rgb(0xFFDCC4), dusk * 0.75); grey_ = lerp(grey_, rgb(0xE79AA0), dusk * 0.6);
        [unroll] for (int k = 0; k < 2; k++)
        {
            float each = 1.15, x = p.x + t * (0.0030 + 0.0022 * k) * (0.6 + abs(Wind.x)) + k * 0.62, n = floor(x / each); float2 rr = hash2(float2(n + 9, k + 3.0));
            float big = 0.75 + 0.55 * rr.x; float2 g = float2((frac(x / each) - 0.5) * each - (rr.x - 0.5) * 0.45, p.y - 0.105 - 0.085 * rr.y - 0.045 * k) / big;
            if (rr.y > 0.55 + Weather.x || abs(g.x) > 0.22 || abs(g.y) > 0.16) continue;
            [unroll] for (int m = 0; m < 3; m++)
            {
                float2 h = g - float2((m - 1) * (rr.x > 0.5 ? 0.024 : -0.024), 0.006 * m); float wide = 0.105 - 0.022 * m, d = puffs(h, n * 5 + k * 17 + m * 11, wide, 0.050 - 0.011 * m);
                c *= 1 - (m ? 0.12 : 0.16) * smoothstep(0.016, 0, puffs(h - float2(-0.003 * side, 0.005), n * 5 + k * 17 + m * 11, wide, 0.050 - 0.011 * m)) * (0.5 + 0.5 * day);
                float3 sheet = lerp(grey_, white, 0.45 + 0.275 * m) * (1.02 - 0.10 * smoothstep(-0.05, 0.02, h.y)) * paperlike(g, k + m + 3.0) * (1 + 0.08 * smoothstep(-0.0022, -0.0005, d));
                c = lerp(c, sheet * 1.06, inside(d, px / big));
            }
        }

        float3 haze0 = lerp(low, top, 0.35);
        // ---- The mountains ----
        // Two ranges folded from paper, each side of a mountain with its own light, and snow cut out with scissors on top.
        float from = lamp.x > p.x ? 1 : -1;
        [unroll] for (int i = 0; i < 2; i++)
        {
            float x = p.x + 0.012 * sin(t * 0.045) * (i + 1); float4 m = range(x, i); float d = m.x - p.y, down = p.y - m.z, u = x - m.y;
            c *= 1 - smoothstep(0.022 + 0.006 * i, 0, range(x - 0.006 * from, i).x - p.y - 0.004) * 0.30 * (0.52 + 0.20 * day) * step(0, d);
            if (d > px) continue;
            // Its folds run down from the summit, bending this way and that.
            float bend = (noise(float2(down * 17, m.w)) - 0.5) * 0.10 * saturate(down * 9) + (noise(float2(down * 60, m.w + 5)) - 0.5) * 0.014, w = px * 1.5;
            float fold = u - bend, left = fold + down * 0.42 + bend * 0.7, right = fold - down * 0.46 + bend * 0.5, toward = m.y < lamp.x ? 1 : -1;
            float tone = lerp(lerp(0.99, 1.10, smoothstep(-w, w, left)), lerp(0.80, 0.90, smoothstep(-w, w, right)), smoothstep(-w, w, fold));
            if (toward > 0) tone = lerp(lerp(0.90, 0.80, smoothstep(-w, w, left)), lerp(1.10, 0.99, smoothstep(-w, w, right)), smoothstep(-w, w, fold));
            tone = lerp(tone, 0.93, 0.85 * smoothstep(0.05, 0.20, down));
            float3 k = lerp(pick(0x9FB6DC, 0x86AEDA, 0xAFA3C8, 0xA9BEE0), pick(0x7093C2, 0x5588B8, 0x8C7AA6, 0x86A4D0), i) * tone;
            // The higher, the more snow. It goes by the edge alone, so that it goes on from one mountain to the next.
            float thick = ((i ? 0.325 : 0.215) - m.x) * 0.62 + 0.13 * seasons.w - 0.020 * seasons.y + 0.022 * (abs(frac(x * 21) * 2 - 1) - 0.5) + 0.018 * (noise(float2(x * 55, i)) - 0.5);
            float snow = min(-d - thick, down - 0.040 + 0.014 * seasons.y - abs(u) * 0.25 - 0.018 * (abs(frac(u * 36 + 0.5) * 2 - 1) - 0.5)); // And each summit has some.
            k *= 1 - 0.22 * smoothstep(0.007, 0, snow) * step(0, snow);
            k = lerp(k, lerp(rgb(0xDCE6F8), rgb(0xFFFFFF), saturate(tone * 3.3 - 2.6)) * lerp(0.86, 1.02, saturate(tone * 3.3 - 2.6)) * (1 + 0.05 * smoothstep(-0.0035, -0.001, snow)), inside(snow, px * 1.5));
            k *= (1 + 0.12 * smoothstep(0.0036, 0.0008, -d)) * lerp(1, paperlike(float2(x, p.y), i * 1.3), 0.8);
            float3 l = lerp(lerp(rgb(0x90A6E4), rgb(0x6C86D2), i * 0.2) * lerp(0.80, 0.52, i * 0.2), 1, day);
            k = lerp(k * lerp(l, rgb(0xFFB088) * 0.95, dusk * 0.55), haze0, (i ? 0.10 : 0.24) + (i ? 0.45 : 0.55) * smoothstep(0.24, 0.46, p.y) * (1 - night * 0.35)); // Mist lies at their feet.
            c = lerp(c, k, inside(d, px));
        }
    }

    // ---- The hills ----
    [loop] for (int g = 2; g < 6; g++)
    {
        float2 q = p + float2(0.012 * sin(t * 0.045) * (g + 1), 0);
        float e = edge(q.x, g), up = e - q.y, near = g / 5.0;
        air(g);
        // The shadow it throws on what is behind. Hills lie back, so it is softer than that of the mountains.
        c *= 1 - smoothstep(0.024 + 0.004 * g, 0, edge(q.x - 0.006, g) - q.y - 0.002) * 0.50 * (0.52 + 0.20 * day) * step(-up, 0);
        float u = -up;
        if (u > -px)
        {
            float3 k = lerp(pick(0x8DBB74, 0x63A858, 0xD79A4A, 0xDCE6F0), pick(0x3F7F4A, 0x1F6B45, 0x9A4A28, 0xF6FAFF), (g - 2) / 3.0);
            // More sheets lie on it, one lower than the other, so that one sees how it comes nearer.
            [loop] for (int n = 0; n < 2; n++)
            {
                float low_ = (n ? 0.082 : 0.034) + 0.030 * noise(float2(q.x * (2.1 + n) + g * 5.3, n + 4)) - u;
                k *= (1 - 0.13 * smoothstep(0.012, 0, low_) * step(0, low_)) * (1 + 0.15 * smoothstep(0.0024, 0.0006, -low_) * step(0, -low_)) * (low_ < 0 ? 0.955 : 1);
            }
            k *= 1 + 0.24 * smoothstep(0.0042, 0.0010, u) + 0.06 * smoothstep(0.020, 0, u); // The thickness of its cut edge catches the light.
            k *= paperlike(q, g * 1.3) * lerp(1, 0.78, smoothstep(0, 0.22, u));
            // Beds of the village, whose rows run away from the eye.
            if (g == 3)
            {
                float x = q.x - round(q.x / 1.9) * 1.9 + 0.475, d = max(abs(x) - 0.075 - (u - 0.062) * 0.9, abs(u - 0.079) - 0.017), run = frac(x / (0.6 + u * 6) * 90);
                k = lerp(k, lerp(rgb(0x8A5E3E), rgb(0xE8EEF6), seasons.w * 0.75) * (0.86 + 0.14 * step(0.5, run)), inside(d, px));
                k = lerp(k, pick(0x9AD070, 0x5FB04A, 0xF09A34, 0xFFFFFF), inside(d + 0.002, px) * step(0.62, run) * step(0.35, frac(u * 210 + floor(x / (0.6 + u * 6) * 90) * 0.37)));
            }
            // The road.
            float r = abs(u - road(q.x, g)) - tall(e + 0.05) * (g == 5 ? 0.24 : 0.20);
            if (g > 2) { k *= 1 - 0.20 * smoothstep(0.003, 0, abs(r)) * step(0, r); k = lerp(k, pick(0xE8D2A6, 0xE6CB98, 0xDDB98A, 0xD3DCEA) * paperlike(q, 7) * (1 - 0.14 * smoothstep(-0.004, 0, r)), inside(r, px)); }
            // A stream comes down through the meadows, two sheets of blue in a cut.
            if (g == 3 || g == 4)
            {
                float mid = stream(u, g), w0 = (g == 3 ? 0.0050 : 0.0110) + u * (g == 3 ? 0.060 : 0.115), w = abs(q.x - mid) - w0, flow = sin((q.x - mid) / w0 * 2.2 + sin(u * 130 - t * 1.1) * 1.2);
                float3 water = pick(0x6CC3E0, 0x3FA4D8, 0x5C9FC0, 0xBFDDF0);
                water = lerp(water, water * 1.35 + 0.05, smoothstep(0.55, 0.75, flow)) * (1 - 0.40 * smoothstep(-0.0060, 0.0, w));
                k = lerp(k, k * 1.18, inside(w - 0.0012, px)); k = lerp(k, water, inside(w, px));
            }
            c = lerp(c, lerp(k * tint, haze, hazy), inside(-u, px));
        }
    }

    return shown(c, v.at.xy);
}

/// What is in the air before everything: blossoms, fireflies, leaves or snow.
float4 Air(Point v) : SV_Target
{
    Now(); float2 p = place(v.uv); c = 0; glow = 0; cover = 0; through = 1;
    [unroll] for (int j = 0; j < 4; j++)
    {
        float z = 1 + j * 0.55;
        float fall = seasons.w * 0.038 + seasons.z * 0.045 + seasons.x * 0.030;
        float2 q = p * (5.2 / z * 1.6) + float2(-t * (0.05 + 0.12 * Wind.x) + j * 7.7 + 0.25 * sin(t * 0.35 + j + p.y * 4), -t * fall * 4.4 / z);
        float2 n = floor(q), f = frac(q) - 0.5, cell = f, rr = hash2(n + j * 31);
        f -= (rr - 0.5) * 0.6;
        float unit = px * 5.2 / z * 1.6;
        if (rr.x < 0.22 * seasons.w)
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
            shade(1 - 0.10 * ds * (1 - k));
            lay(lerp(rgb(0xC9D6F6), 1.12, day), k * 0.94);
        }
        else if (rr.y < 0.22 * (seasons.x + seasons.z))
        {
            float a = t * (0.7 + rr.x) + rr.y * 30;
            f = mul(turn(a), f); f.y /= 0.30 + 0.70 * abs(cos(a * 0.8 + 1));
            float d = seasons.z > seasons.x ? max(length(f - float2(0.030, 0)) - 0.062, length(f + float2(0.030, 0)) - 0.062) : length(f * float2(1, 1.45)) - 0.040;
            float3 k = seasons.z > seasons.x ? lerp(rgb(0xE2582A), rgb(0xF2B23A), rr.x * 1.6) : lerp(rgb(0xF9BCD0), rgb(0xFFF0F4), rr.x * 1.6);
            lay(k * lerp(0.35, 1, day), smoothstep(unit, -unit, d) * 0.92);
        }
        float fly = seasons.y * max(night, dusk * 0.5);
        if (fly > 0.02 && p.y > 0.40 && rr.x > 0.55)
        {
            float2 g = f - 0.22 * float2(sin(t * 0.5 + rr.y * 40), cos(t * 0.37 + rr.x * 40));
            glow += rgb(0xE8FF7A) * exp(-dot(g, g) * 1500) * smoothstep(0.5, 0.42, max(abs(cell.x), abs(cell.y))) * fly * 1.5 * saturate(sin(t * 1.3 + rr.y * 60)) * smoothstep(0.40, 0.55, p.y);
        }
    }
    return done(1, v.at.xy);
}
