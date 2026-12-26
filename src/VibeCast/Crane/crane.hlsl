// The crane machines. Everything in a machine is made of blocks, rods, toys and capsules that CranePainter stretches and places. Light is worked out as it
// is (1 is a white thing in a bright room), and Finish turns it into colours of the screen.
//
// One depth picture from straight above does three things: the shadow under the claw that one aims by, the shade between the things of a heap, and how
// far below the top of the heap something lies.

cbuffer Frame : register(b0)
{
    float4x4 ViewProj;
    float4 Eye;     // Where one looks from, in the space of the machine, and the time.
    float4 Inside;  // How wide, high and deep it is inside, and which machine.
    float4 GlowA;   // The two colours of its lamps, and how bright it is.
    float4 GlowB;   // ... and which wallpaper it has.
    float4 Body;
    float4 Aim;     // Where the claw hangs, how wide it opens, and how much of that is shown.
    float4 Shade;   // For the picture from above: 1 / how wide, 1 / how deep, the height it begins at, and 1 / how deep it goes.
    float4 Fur;     // Layers, a flash of light when something is won, how much it is one of those beside, and nothing.
    float4 Place;   // Where the machine stands in the room, and how large it is.
    float4 RayX, RayY, RayZ; // From the eye to the picture.
    float4 Claw;    // The ends of the prongs, and how wide its shadow is when it is right over something.
    uint4 Marks;    // Which hollow of the takoyaki plate is which, two bits each.
    float4 RoomAt[8];   // The machines in the room, and half how wide they are.
    float4 RoomGlow[8];
};
cbuffer Draw : register(b1) { uint First; uint Layers; float Reach; uint Free; float4 BendsFrom; };
cbuffer Panel : register(b2) { float4 Where, From, Tint, Shape; float4 Screen; };

struct Thing { float4 X, Y, Z, Half, Colour, More; }; // Its place; half its size and its rounding; its colour and paint; its picture, how much it shines, and two more.
StructuredBuffer<Thing> Things : register(t0);
StructuredBuffer<float4> Bends : register(t7);
Texture2D<float> Above : register(t1);
Texture2DArray Covers : register(t2);
Texture2DArray Signs : register(t3);
Texture2DArray Wraps : register(t8);      // The back of a case, and its spine beside it.
Texture2DArray KindWords : register(t9);  // What stands on a case about its kind, one below the other.
Texture2D Picture : register(t4);
Texture2D Bloom : register(t5);
Texture2DMS<float4, 4> Dots : register(t6);
SamplerState Smooth : register(s0);
SamplerState Fine : register(s1);
SamplerComparisonState Under : register(s2);

float3 Lin(float3 c) { return pow(abs(c), 2.2); }
float Hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float Noise(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
        lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// ---- What is around: for reflections ----

/// Lamps far away in the arcade, out of focus.
float3 Lights(float2 p, float soft)
{
    float3 all = 0;
    for (int k = 0; k < 2; k++)
    {
        float2 q = p * (k == 0 ? 2.3 : 4.1) + k * 7.3;
        float2 c = floor(q);
        float2 f = frac(q) - 0.5;
        float r = Hash(float3(c, k + 3));
        float2 o = float2(Hash(float3(c, 11 + k)), Hash(float3(c, 23 + k))) - 0.5;
        float d = length(f - o * 0.5);
        float disc = 1 - smoothstep(0.10 + r * 0.12, 0.10 + r * 0.12 + 0.03 + soft * 0.3, d);
        float3 tone = r < 0.33 ? float3(1.0, 0.25, 0.65) : r < 0.66 ? float3(0.2, 0.75, 1.0) : float3(1.0, 0.72, 0.28);
        all += tone * disc * step(0.45, Hash(float3(c, 41 + k))) * (k == 0 ? 0.55 : 0.35);
    }
    return all;
}

/// What a mirror at this place sees, the rougher the more blurred. The box of the machine is around it.
float3 Around(float3 p, float3 d, float rough)
{
    float3 half3 = float3(Inside.x, Inside.y, Inside.z) * 0.5;
    float3 at = p - float3(0, half3.y, 0);
    float3 t = (sign(d) * half3 - at) / (abs(d) < 1e-4 ? (d < 0 ? -1e-4 : 1e-4) : d);
    float far = max(min(t.x, min(t.y, t.z)), 0);
    float3 q = (at + d * far) / half3; // On the box, from -1 to 1.
    float e = 0.03 + rough * 0.55;
    float3 c;
    if (t.y <= t.x && t.y <= t.z)
    {
        if (d.y > 0)
        {
            // Two long lamps under the roof, and a frame in the colours of the machine.
            float bar = smoothstep(0.17 + e, 0.17, abs(abs(q.x) - 0.52)) * smoothstep(0.86 + e, 0.86, abs(q.z));
            c = float3(1.0, 0.97, 0.92) * bar * 9 + 0.16;
            c += lerp(GlowA.rgb, GlowB.rgb, saturate(q.x * 0.5 + 0.5)) * smoothstep(0.93 - e, 0.93, max(abs(q.x), abs(q.z))) * 2.2;
        }
        else c = lerp(float3(0.34, 0.30, 0.32), GlowA.rgb * 0.4, 0.3) * (0.55 + 0.45 * saturate(1 - dot(q.xz, q.xz) * 0.4));
    }
    else
    {
        bool wall = t.z < t.x && d.z < 0;
        float2 w = wall || t.z < t.x ? q.xy : q.zy;
        if (wall) c = lerp(GlowB.rgb, GlowA.rgb, saturate(0.5 + 0.5 * q.y)) * 0.55 + 0.08;
        else c = float3(0.10, 0.08, 0.13) + Lights(w * 1.6 + (t.z < t.x ? 0 : 9), rough) * 0.8 * (1 - rough);
        // Lamps in the four corners.
        c += (q.x < 0 ? GlowA.rgb : GlowB.rgb) * smoothstep(0.93 - e, 0.95, max(min(abs(q.x), abs(q.z)), 0)) * 4.0 * lerp(1, 0.35, rough);
    }
    float3 flat3 = lerp(0.20, 0.55, saturate(d.y * 0.5 + 0.5)) + (GlowA.rgb * saturate(-d.x) + GlowB.rgb * saturate(d.x)) * 0.25;
    return lerp(c, flat3, saturate(rough * rough * 1.25)) * GlowA.w;
}

// ---- The picture from above ----

float2 Over(float3 p) { return p.xz * Shade.xy + 0.5; }
static const float2 Ring[12] = { float2(0.326, 0.945), float2(-0.840, 0.542), float2(-0.695, -0.719), float2(0.457, -0.889), float2(0.962, 0.272), float2(-0.203, 0.480), float2(0.507, 0.064), float2(-0.419, -0.243), float2(0.171, -0.412), float2(-0.97, -0.10), float2(0.62, 0.62), float2(-0.10, -0.93) };

float Lit(float3 p, float3 n)
{
    float3 q = p + n * 0.0022;
    float2 uv = Over(q);
    float mine = (Shade.z - q.y) * Shade.w - 0.0012;
    if (any(uv < 0.002) || any(uv > 0.998)) return 1;
    // The higher what is over it, the softer its edge.
    float gap = 0, many = 0;
    for (int i = 0; i < 12; i += 2)
    {
        float d = Above.SampleLevel(Smooth, uv + Ring[i] * 0.014 * Shade.xy, 0);
        if (d < mine) { gap += mine - d; many++; }
    }
    if (many == 0 && dot(n, float3(0, 1, 0)) > 0.3) return 1;
    float wide = clamp(gap / max(many, 1) / Shade.w * 0.075, 0.0022, 0.013);
    float all = 0;
    for (int k = 0; k < 12; k++) all += Above.SampleCmpLevelZero(Under, uv + Ring[k] * wide * Shade.xy, mine);
    return all / 12;
}

/// The claw's own soft shadow: how far away it is can be seen, but not to the centimetre. The lamps stand a little to the left and behind, so it falls a little
/// to the right and to the front, less and less as the claw comes down, and it gets smaller and darker.
float Hover(float3 p, float3 n)
{
    float h = Claw.y - p.y;
    if (h < -0.03 * Shade.z) return 1;
    float far = saturate(h / Shade.z);
    float2 d = p.xz - Claw.xz - float2(0.13, 0.10) * max(h, 0);
    float wide = Claw.w * (1 + 0.9 * far);
    float dark = lerp(0.85, 0.70, far) * exp(-dot(d, d) / (wide * wide)) * smoothstep(-0.03 * Shade.z, 0.02 * Shade.z, h);
    return 1 - dark * smoothstep(-0.5, 0.4, n.y);
}

/// How much of what is above is free, among the things of a heap.
float Open(float3 p, float3 n)
{
    float2 uv = Over(p + n * 0.006);
    float shut = 0;
    for (int i = 0; i < 12; i++)
    {
        float r = i % 2 == 0 ? 0.030 : 0.062;
        float h = Shade.z - Above.SampleLevel(Smooth, uv + Ring[i] * r * Shade.xy, 0) / Shade.w;
        float up = h - p.y - 0.004;
        // Not the claw high over it.
        shut += saturate(up / r) * saturate(1 - (up - 0.16) / 0.10);
    }
    shut /= 12;
    return exp(-2.0 * shut * lerp(1.0, 0.75, saturate(n.y)));
}

// ---- Light ----

struct Skin { float3 Colour; float Metal, Rough; float3 Glow; float Fuzz, Clear; };

float3 Light(float3 p, float3 n, float3 v, Skin s, float lit, float open)
{
    float3 warm = float3(1.0, 0.965, 0.90) * GlowA.w;
    float up = n.y;
    float wrap = s.Fuzz * 0.45;
    float3 d = warm * 1.95 * saturate((up + wrap) / (1 + wrap)) * lit;
    // From the front, where the picture of the arcade and the sign shine in.
    d += warm * 0.52 * saturate((dot(n, normalize(float3(0.12, 0.35, 0.93))) + 0.25 + wrap) / (1.25 + wrap)) * lerp(open, 1, 0.35);
    d += (GlowA.rgb * saturate((-n.x + 0.35) / 1.35) + GlowB.rgb * saturate((n.x + 0.35) / 1.35)) * 0.50 * GlowA.w * open;
    d += lerp(float3(0.10, 0.08, 0.12), float3(0.30, 0.29, 0.32), up * 0.5 + 0.5) * GlowA.w * open;
    d *= 1 + Fur.y * 1.2;
    // Before the glass only the lamps of the room and of the front are left.
    float inside = 1 - smoothstep(Inside.z * 0.5 + 0.004, Inside.z * 0.5 + 0.03, p.z);
    d *= lerp(0.30, 1, max(inside, step(2.9, Inside.x)));

    float nv = saturate(dot(n, v));
    float3 f0 = lerp(0.04, s.Colour, s.Metal);
    float3 fresnel = f0 + (max(1 - s.Rough, f0) - f0) * pow(1 - nv, 5);
    float3 r = reflect(-v, n);
    float3 mirror = Around(p, r, s.Rough) * lerp(open, 1, 0.25) * lerp(1, 0.35, s.Fuzz);
    float3 c = s.Colour * (1 - s.Metal) * d * (1 - fresnel * 0.8) + mirror * fresnel;
    if (s.Clear > 0) c += Around(p, r, 0.06) * (0.04 + 0.96 * pow(1 - nv, 5)) * s.Clear * lerp(open, 1, 0.4);
    // Fabric catches light at its edges.
    c += s.Colour * d * s.Fuzz * pow(1 - nv, 3) * 0.75;
    return c + s.Glow;
}

/// A thin ring of light on whatever lies under the claw.
float3 Ringed(float3 p, float3 n)
{
    if (Aim.w <= 0 || p.y > Aim.z * 40 || n.y < 0.05) return 0;
    float2 uv = Over(p);
    float top = Shade.z - Above.SampleLevel(Smooth, uv, 0) / Shade.w;
    float far = length(p.xz - Aim.xy);
    float line1 = smoothstep(0.0032, 0.0012, abs(far - Aim.z)) + smoothstep(0.005, 0.0025, far) * 0.9;
    float dash = step(0.25, frac(atan2(p.z - Aim.y, p.x - Aim.x) * 1.2732 + Eye.w * 0.15));
    return float3(1.0, 0.95, 0.55) * line1 * (far < Aim.z * 0.5 ? 1 : dash) * Aim.w * n.y * 1.3;
}

// ---- Blocks and rods ----

struct Solid { float4 At : SV_Position; float3 P : TEXCOORD0; float3 N : TEXCOORD1; float3 Own : TEXCOORD2; float3 OwnN : TEXCOORD3; nointerpolation uint Id : TEXCOORD4; float4 Colour : TEXCOORD5; };

float3 Turned(Thing t, float3 v) { return float3(dot(t.X.xyz, v), dot(t.Y.xyz, v), dot(t.Z.xyz, v)); }
float3 Moved(Thing t, float3 v) { return Turned(t, v) + float3(t.X.w, t.Y.w, t.Z.w); }

/// Reach is 0 for a block, 1 for a rod, and 2 for a mesh that is as large as it is made.
float3 Stretch(Thing t, float3 at, float3 way)
{
    if (Reach < 0.5) return at * t.Half.xyz + way * t.Half.w;
    if (Reach < 1.5) return float3(0, at.y * t.Half.y, 0) + way * t.Half.w;
    return at * t.Half.x;
}

Solid PlaceThing(float3 at : POSITION, float3 way : NORMAL, uint colour : COLOR, uint i : SV_InstanceID)
{
    Thing t = Things[First + i];
    Solid o;
    o.Own = Stretch(t, at, way);
    o.OwnN = way;
    o.P = Moved(t, o.Own);
    o.N = Turned(t, way);
    o.At = mul(ViewProj, float4(o.P, 1));
    o.Id = First + i;
    o.Colour = float4(colour >> 16 & 255, colour >> 8 & 255, colour & 255, colour >> 24) / 255.0;
    if (Reach > 1.5) o.Colour = colour;
    return o;
}

// ---- Toys give way ----

/// A toy is some pieces that are sewn together, each with its own place, and it is flat where something presses on it and wider around that.
/// Half.y is how many pieces hang on its body, Half.z how many places are pressed, More.z where all that begins in Bends, or -1.
/// Returns how much it is pressed here.
float Bend(Thing t, uint bone, inout float3 at, inout float3 way)
{
    if (t.More.z < 0) return 0;
    uint from = (uint)(BendsFrom.x + t.More.z + 0.5), pieces = (uint)(t.Half.y + 0.5), presses = (uint)(t.Half.z + 0.5);
    float3 p = at, n = way;
    float3 moved = 0, turned = 0;
    [unroll] for (uint k = 0; k < 2; k++)
    {
        uint b = k == 0 ? bone & 255 : bone >> 8 & 255;
        float w = (bone >> 16 & 255) / 255.0;
        if (k == 0) w = 1 - w;
        if (w <= 0) continue;
        if (b == 0) { moved += p * w; turned += n * w; continue; }
        uint r = from + (b - 1) * 3;
        float4 x = Bends[r], y = Bends[r + 1], z = Bends[r + 2];
        moved += float3(dot(x, float4(p, 1)), dot(y, float4(p, 1)), dot(z, float4(p, 1))) * w;
        turned += float3(dot(x.xyz, n), dot(y.xyz, n), dot(z.xyz, n)) * w;
    }
    at = moved;
    way = normalize(turned);
    float pressed = 0;
    for (uint i = 0; i < presses; i++)
    {
        // A place, how wide it is flat there, the way out of the toy, and how deep it is.
        float4 a = Bends[from + pieces * 3 + i * 2], b = Bends[from + pieces * 3 + i * 2 + 1];
        float3 o = at - a.xyz;
        float x = dot(o, b.xyz), wide = a.w, deep = b.w;
        float3 aside = o - b.xyz * x;
        float l = length(aside), soft = max(deep * 0.6, 0.006);
        float w = (1 - smoothstep(wide * 0.85, wide * 1.7, l)) * (1 - smoothstep(deep * 2.5 + 0.03, deep * 4 + 0.07, x));
        float over = max(x + soft, 0);
        float flat1 = x < soft ? x - over * over / (4 * soft) : 0;
        at += b.xyz * (flat1 - x) * w;
        float gone = saturate((x + soft) / (2 * soft)) * w;
        way = normalize(lerp(way, b.xyz, gone * 0.85));
        // What is pressed away goes somewhere.
        float ring = (l - wide * 1.05) / (wide * 0.55), near1 = x / (wide * 0.9);
        at += aside / max(l, 1e-4) * deep * 0.42 * exp(-ring * ring - near1 * near1);
        pressed = max(pressed, gone);
    }
    return pressed;
}

float4 PlaceAbove(float3 at : POSITION, float3 way : NORMAL, uint colour : COLOR, uint bone : BLENDINDICES, uint i : SV_InstanceID) : SV_Position
{
    Thing t = Things[First + i];
    if (Reach > 2.5) Bend(t, bone, at, way);
    float3 p = Moved(t, Stretch(t, at, way));
    if (Layers == 99) p.y = min(p.y, t.Y.w); // Light goes through the upper half of a capsule.
    float2 uv = Over(p);
    return float4(uv.x * 2 - 1, 1 - uv.y * 2, (Shade.z - p.y) * Shade.w, 1);
}

float3 Wallpaper(float3 p, float kind)
{
    float2 q = p.xy / float2(Inside.x, Inside.x);
    float3 a = Lin(sqrt(GlowA.rgb)), b = GlowB.rgb;
    float up = saturate(p.y / Inside.y);
    float3 c = lerp(b * 0.40, a * 0.55, up) + 0.03;
    if (kind < 0.5)
    {
        // Rays behind a rising sun.
        float ang = atan2(q.y - 0.12, q.x);
        float ray = smoothstep(-0.05, 0.05, sin(ang * 14 + Eye.w * 0.10));
        c = lerp(lerp(b, 1, 0.12) * 0.62, a * 0.62, saturate(ray * 0.75 + 0.25 * up));
        c += (a + 0.4) * 0.5 * smoothstep(0.27, 0.262, length(q - float2(0, 0.12)));
    }
    else if (kind < 1.5)
    {
        // Large dots, as on a paper bag for sweets.
        float2 g = q * 9; g.x += floor(g.y) * 0.5;
        float d = length(frac(g) - 0.5);
        c = lerp(c, c * 1.8 + 0.05, smoothstep(0.30, 0.27, d));
    }
    else if (kind < 2.5)
    {
        // Waves like those on an old print.
        float2 g = q * float2(8, 10);
        float row = floor(g.y);
        g.x += frac(row * 0.5);
        float2 f = float2(frac(g.x) - 0.5, frac(g.y));
        float d = length(f * float2(1, 0.9));
        float w = smoothstep(0.03, 0.0, abs(frac(d * 5) - 0.5) - 0.22) * step(d, 0.55);
        c *= 0.75 + 0.75 * w;
    }
    else
    {
        // Stars that twinkle.
        for (int k = 0; k < 2; k++)
        {
            float2 g = q * (k ? 13 : 7) + k * 3.1;
            float2 id = floor(g), f = frac(g) - 0.5;
            float r = Hash(float3(id, k + 1));
            f -= (float2(r, frac(r * 7.7)) - 0.5) * 0.5;
            float star = saturate(0.012 / (abs(f.x) * abs(f.y) * 9 + 0.016 + dot(f, f) * 0.6) - 0.10);
            c += star * (0.4 + 0.6 * sin(Eye.w * (1 + r * 2) + r * 40)) * step(0.45, r) * 0.8;
        }
    }
    return c * lerp(0.05, 1, smoothstep(-0.34, 0.02, p.y));
}

/// The way to the right, up, and out of the front of a box: its picture is on its largest side, and its longest side goes up.
void Upright(float3 h, out float3 r, out float3 u, out float3 f)
{
    if (h.x < h.y && h.x < h.z) { f = float3(1, 0, 0); if (h.z > h.y) { r = float3(0, -1, 0); u = float3(0, 0, -1); } else { r = float3(0, 0, -1); u = float3(0, 1, 0); } }
    else if (h.y < h.z) { f = float3(0, 1, 0); if (h.x > h.z) { r = float3(0, 0, 1); u = float3(1, 0, 0); } else { r = float3(1, 0, 0); u = float3(0, 0, -1); } }
    else { f = float3(0, 0, 1); if (h.x > h.y) { r = float3(0, 1, 0); u = float3(-1, 0, 0); } else { r = float3(1, 0, 0); u = float3(0, 1, 0); } }
}

// ---- Cases of films and boxes of games ----
// The same cases as in the video store, see ShowCase in store.hlsl.

#define VHS 0
#define CLAM 1
#define DVD 2
#define BLURAY 3
#define UHD 4
#define CARD 5

float Within(float2 p, float2 low, float2 high, float soft) { float2 d = min(p - low, high - p); return saturate(min(d.x, d.y) / soft + 0.5); }
/// How much of a printed word is there. The places go from 0 to 1.
float Mark(float2 uv, float row) { return all(uv > 0) && all(uv < 1) ? KindWords.Sample(Fine, float3(uv.x, (row + clamp(uv.y, 0.02, 0.98)) / 8, 0)).r : 0; }

Skin Boxed(Solid i, Thing t, inout float3 n)
{
    Skin s = (Skin)0;
    float3 r, u, f, all3 = t.Half.xyz + t.Half.w;
    Upright(all3, r, u, f);
    int kind = (int)(t.More.z + 0.5);
    float3 h = abs(float3(dot(all3, r), dot(all3, u), dot(all3, f)));
    // As large as such cases stand in the store, where the widths of their frames come from.
    float to = (kind >= BLURAY && kind != CARD ? 0.111 : kind == DVD ? 0.117 : 0.120) / h.y;
    float3 p = float3(dot(i.Own, r), dot(i.Own, u), dot(i.Own, f)) * to;
    h *= to;
    float3 o = float3(dot(i.OwnN, r), dot(i.OwnN, u), dot(i.OwnN, f)), a = abs(o);
    int side = a.z >= a.x && a.z >= a.y ? (o.z > 0 ? 1 : 2) : a.x > a.y ? (o.x < 0 ? 3 : 4) : o.y > 0 ? 5 : 6;
    float aa = clamp(length(fwidth(p)), 0.00004, 0.0012);
    float3 deep = t.Colour.rgb;
    bool paper = kind == VHS || kind == CARD;
    float3 plastic = paper ? deep : kind == CLAM ? float3(0.74, 0.73, 0.70) : kind == BLURAY ? float3(0.006, 0.085, 0.36) : float3(0.016, 0.016, 0.019);
    s.Colour = plastic;
    s.Rough = paper ? 0.30 : 0.28;
    s.Clear = paper ? 0.55 : 0.7;
    float2 low = -h.xy, high = h.xy;
    if (kind == VHS) high.y = low.y + 3 * h.x;
    else if (kind == CLAM) { low += float2(0.0055, 0.0085); high -= 0.0055; high.y = low.y + 1.5 * (high.x - low.x); }
    else if (kind == DVD) { low += 0.0034; high -= 0.0034; }
    else if (kind != CARD) { low += 0.0032; high -= float2(0.0032, 0.0170); }
    float printed = 0;
    // Where the paper lies, for the shadow of its frame.
    float2 at = p.xy, from = low, till = high;
    if (side == 1)
    {
        float2 uv = (p.xy - low) / (high - low);
        // A poster is half as high again as it is wide. What is too much of it is cut off, but the front of a game has its own shape.
        if (kind != CARD) uv = float2(uv.x, 0.5 + (uv.y - 0.5) * (high.y - low.y) / ((high.x - low.x) * 1.5));
        printed = kind == VHS ? step(p.y, high.y) : Within(p.xy, low, high, aa);
        if (t.More.x >= 0) s.Colour = lerp(s.Colour, Covers.Sample(Fine, float3(uv.x, 1 - uv.y, t.More.x)).rgb, printed);
        if (kind == VHS)
        {
            s.Colour = lerp(s.Colour, float3(0.80, 0.42, 0.06), saturate((0.0007 - abs(p.y - high.y - 0.0012)) / aa + 0.5));
            s.Colour = lerp(s.Colour, float3(0.90, 0.82, 0.66), (1 - printed) * Mark((p.xy - float2(-0.060, h.y - 0.0180)) / float2(0.120, 0.0150) * float2(1, -1) + float2(0, 1), 0));
        }
        else if (kind == BLURAY || kind == UHD) s.Colour = lerp(s.Colour, 0.85, (1 - printed) * Mark((p.xy - float2(-0.062, h.y - 0.0150)) / float2(0.124, 0.0155) * float2(1, -1) + float2(0, 1), kind == UHD ? 3 : 2));
    }
    else if (side == 2)
    {
        at = float2(-p.x, p.y);
        from = paper ? -h.xy : -h.xy + 0.0036; till = paper ? h.xy : h.xy - float2(0.0036, kind >= BLURAY ? 0.0170 : 0.0036);
        float2 uv = (at - from) / (till - from);
        printed = Within(at, from, till, aa);
        float3 back = t.More.x >= 0 ? Wraps.Sample(Fine, float3(clamp(uv.x, 0.005, 0.99) * 0.8, 1 - uv.y, t.More.x)).rgb : deep * 0.8;
        s.Colour = lerp(s.Colour, back, printed);
    }
    else if (side == 3)
    {
        at = float2(p.z, p.y);
        from = float2(-h.z, -h.y) + (paper ? 0 : float2(0.0022, 0.0036)); till = float2(h.z, h.y) - (paper ? 0 : float2(0.0022, kind >= BLURAY ? 0.0170 : 0.0036));
        float2 uv = (at - from) / (till - from);
        printed = Within(at, from, till, aa);
        float3 name = t.More.x >= 0 ? Wraps.Sample(Fine, float3(0.8 + clamp(uv.x, 0.03, 0.97) * 0.2, 1 - uv.y, t.More.x)).rgb : deep * 0.9;
        s.Colour = lerp(s.Colour, name, printed);
    }
    else if (!paper)
    {
        // Where it opens.
        s.Colour *= 1 - 0.75 * saturate((0.0005 - abs(p.z)) / aa + 0.5);
        if (kind == BLURAY) s.Colour *= 1.3;
        s.Rough = 0.36;
    }
    else if (kind == VHS && side == 6) s.Colour = lerp(float3(0.014, 0.014, 0.016), deep, 1 - Within(p.xz, -h.xz + 0.0022, h.xz - 0.0022, aa)); // The cassette is seen from below.
    if (paper)
    {
        // Cardboard that many hands have held is worn at its edges, and most at its corners.
        float3 d = h - abs(p);
        float2 e = side <= 2 ? d.xy : side <= 4 ? d.zy : d.xz;
        float corner = length(max(0.012 - e, 0)) / 0.012, grain = Noise(p * 900 + i.Id * 31) * 0.6 + Noise(p.yxz * 260 + i.Id * 17) * 0.5;
        float worn = saturate((0.0016 + 0.0016 * corner - min(e.x, e.y)) / 0.0016) * smoothstep(0.52, 0.80, grain + 0.18 * corner) * saturate(1.6 - aa * 900) * (kind == VHS ? 0.8 : 0.35);
        s.Colour = lerp(s.Colour, float3(0.62, 0.58, 0.51), worn);
        s.Rough = lerp(s.Rough, 0.8, worn);
        s.Clear *= 1 - worn;
    }
    else if (printed > 0)
    {
        // A sheet of paper behind clear film, a little deeper than its frame.
        s.Colour *= 1 - 0.45 * printed * (1 - Within(at, from + 0.0011, till - 0.0011, 0.0011));
        s.Rough = lerp(s.Rough, 0.40, printed);
        s.Clear = lerp(s.Clear, 1, printed);
    }
    // Nothing is quite flat, so the lamps bend in it.
    if (side <= 3)
    {
        float2 wave = float2(Noise(float3(p.xy * float2(44, 17), i.Id * 3.1)), Noise(float3(p.xy * float2(25, 34) + 40, i.Id * 5.7))) - 0.5;
        n = normalize(n + Turned(t, r * wave.x + u * wave.y) * lerp(0.012, 0.034, printed));
    }
    return s;
}

/// What only the cabinets have: their lacquer, and the parts on their front.
Skin Fitted(int paint, Solid i, Thing t, Skin s)
{
    switch (paint)
    {
        case 17: // Lacquer with flakes of metal in it, and a picture on the large front.
        {
            s.Colour = Body.rgb; s.Rough = 0.30; s.Clear = 1;
            float3 whole = t.Half.xyz + t.Half.w;
            float near = saturate(1.4 - fwidth(i.P.x) * 1000);
            s.Colour *= 1 + (Hash(floor(i.P * 1800)) - 0.5) * 0.35 * near;
            bool wide = i.OwnN.z > 0.5 && min(whole.x * 0.5, whole.y) > 0.12;
            bool beside = abs(i.OwnN.x) > 0.5 && whole.y > 0.25;
            if (!wide && !beside) break;
            float2 q = wide ? i.Own.xy / whole.x : float2(i.Own.z, i.Own.y) / whole.z;
            float up = saturate(i.Own.y / whole.y * 0.5 + 0.5), aa = fwidth(q.x) + 1e-4;
            float3 a = Lin(sqrt(GlowA.rgb)), b = GlowB.rgb;
            s.Colour = lerp(s.Colour * 0.55, s.Colour, up);
            // Bands that swing across it.
            for (int k = 0; k < 3; k++)
            {
                float y = q.y + 0.55 - k * 0.20 - 0.26 * sin(q.x * 1.7 + 0.5 + k * 0.35);
                s.Colour = lerp(s.Colour, k == 1 ? b * 0.85 : lerp(a, 1, 0.15) * 0.75, saturate((0.062 - 0.012 * k - abs(y)) / aa + 0.5) * 0.85);
            }
            // Stars of several sizes above them.
            float2 g = q * 4.2; float2 id = floor(g), f = frac(g) - 0.5;
            float r = Hash(float3(id, 3 + Inside.w));
            f -= (float2(r, frac(r * 7.7)) - 0.5) * 0.4;
            float ang = atan2(f.y, f.x) + r * 6, size = 0.10 + 0.16 * frac(r * 13.1);
            float star = length(f) - size * (0.60 + 0.40 * pow(0.5 + 0.5 * cos(ang * 5), 1.6));
            s.Colour = lerp(s.Colour, lerp(b, 1, 0.45) * 0.9, saturate(-star / (aa * 4.2) + 0.5) * step(0.45, r) * smoothstep(0.45, 0.6, up));
            break;
        }
        case 32: // Bulbs: every third is bright, and they run.
        {
            float on = frac((t.More.y - Eye.w * (Fur.y > 0.05 ? 14 : 5)) / 3);
            on = smoothstep(0.75, 0.4, on);
            s.Colour = float3(0.9, 0.7, 0.4); s.Rough = 0.25; s.Clear = 1;
            s.Glow = float3(1.0, 0.72, 0.34) * (0.35 + 4.2 * on); break;
        }
        case 33: // Two figures of seven bars each.
        {
            s.Colour = 0.006; s.Clear = 1; s.Rough = 0.3;
            if (i.OwnN.z < 0.5) break;
            float2 q = float2(i.Own.x / (t.Half.x + t.Half.w), i.Own.y / (t.Half.y + t.Half.w));
            int value = (int)round(t.More.x), digit = q.x < 0 ? (value < 0 ? -1 : value / 10) : (value < 0 ? -1 : value % 10);
            q.x = (q.x + (q.x < 0 ? 0.5 : -0.5)) * 2;
            q.x = q.x * 0.95 - q.y * 0.10;
            uint bars[11] = { 0x77, 0x24, 0x5D, 0x6D, 0x2E, 0x6B, 0x7B, 0x25, 0x7F, 0x6F, 0x08 };
            uint lit = bars[digit < 0 ? 10 : digit];
            float2 h = abs(q);
            float across = 0, bar[7];
            float sx = smoothstep(0.52, 0.44, h.x), th = 0.13;
            bar[0] = sx * smoothstep(th, th - 0.05, abs(q.y - 0.78)); bar[3] = sx * smoothstep(th, th - 0.05, abs(q.y)); bar[6] = sx * smoothstep(th, th - 0.05, abs(q.y + 0.78));
            float hi = smoothstep(0.06, 0.12, q.y) * smoothstep(0.76, 0.70, q.y), lo = smoothstep(0.06, 0.12, -q.y) * smoothstep(0.76, 0.70, -q.y);
            float l = smoothstep(0.14, 0.08, abs(q.x + 0.52)), r = smoothstep(0.14, 0.08, abs(q.x - 0.52));
            bar[1] = l * hi; bar[2] = r * hi; bar[4] = l * lo; bar[5] = r * lo;
            for (int k = 0; k < 7; k++) across += bar[k] * ((lit >> k & 1) ? 1 : 0.02);
            s.Glow = float3(1.0, 0.10, 0.05) * across * 3.2; break;
        }
        case 34: // The door for coins: two slots that glow, a lock, and the cups below.
        {
            s.Colour = float3(0.035, 0.035, 0.040) * (0.85 + 0.3 * Noise(i.Own * 1400)); s.Rough = 0.42; s.Clear = 0.35;
            if (i.OwnN.z < 0.5) break;
            float2 q = i.Own.xy / (t.Half.x + t.Half.w);
            float tall = (t.Half.y + t.Half.w) / (t.Half.x + t.Half.w), aa = fwidth(q.x) + 1e-4;
            float2 m = float2(abs(q.x) - 0.46, q.y - tall * 0.36), e = abs(m) - float2(0.25, 0.27);
            float plate = saturate(-max(e.x, e.y) / aa + 0.5);
            float3 lamp = lerp(float3(1.0, 0.16, 0.05), 1, 0.05) * (1.5 + 0.7 * sin(Eye.w * 3 + (q.x > 0 ? 1.6 : 0)));
            float slot = saturate(-max(abs(m.x) - 0.022, abs(m.y) - 0.15) / aa + 0.5);
            s.Glow = lamp * plate * (1 - slot) * (0.55 + 0.45 * saturate(1 - length(m) * 2.4));
            s.Colour = lerp(s.Colour, 0.002, slot);
            float frame = saturate((0.028 - abs(max(e.x, e.y) - 0.03)) / aa + 0.5);
            m = float2(abs(q.x) - 0.46, q.y + tall * 0.46); e = abs(m) - float2(0.24, 0.24);
            float cup = saturate(-max(e.x, e.y) / aa + 0.5);
            s.Colour = lerp(s.Colour, float3(0.006, 0.006, 0.008) + 0.10 * saturate(-m.y * 3 - 0.3), cup);
            frame = max(frame, saturate((0.024 - abs(max(e.x, e.y) - 0.025)) / aa + 0.5));
            float lock1 = saturate((0.085 - length(q - float2(0, -tall * 0.04))) / aa + 0.5);
            float key = saturate(-max(abs(q.x) - 0.012, abs(q.y + tall * 0.04) - 0.045) / aa + 0.5);
            frame = max(frame, lock1 * (1 - key));
            s.Colour = lerp(s.Colour, float3(0.72, 0.73, 0.76), frame); s.Metal = frame; s.Rough = lerp(s.Rough, 0.18, frame); break;
        }
        case 35: // A card that shows how it is played, in three small pictures.
        {
            s.Colour = float3(0.86, 0.84, 0.78); s.Rough = 0.5; s.Clear = 1;
            if (i.OwnN.y < 0.5) break;
            float2 q = float2(i.Own.x / (t.Half.x + t.Half.w), -i.Own.z / (t.Half.z + t.Half.w));
            float aa = fwidth(q.x) + 1e-4;
            float3 ink = Body.rgb * 0.8;
            float edge = saturate((max(abs(q.x) - 0.95, abs(q.y) - 0.92)) / aa + 0.5) + step(0.52, q.y);
            float2 c = float2((frac(q.x * 1.5 + 0.5) - 0.5) / 0.75, q.y + 0.22) * float2(1, 0.65);
            float n1 = floor(q.x * 1.5 + 0.5);
            float ring = saturate((0.020 - abs(length(c) - 0.27)) / aa + 0.5);
            float2 k = n1 < -0.5 ? c : n1 < 0.5 ? c.yx * float2(-1, 1) : c;
            float sign1 = n1 > 0.5 ? saturate((0.15 - length(c)) / aa + 0.5)
                : saturate(-max(abs(k.x) - 0.15, abs(k.y) - 0.022) / aa + 0.5) + saturate(-max(abs(abs(k.x) - 0.12 + abs(k.y)) - 0.03, abs(k.y) - 0.09) / aa + 0.5);
            s.Colour = lerp(s.Colour, ink, saturate(edge + ring + sign1));
            // Lines of small print in the head.
            float words = step(0.62, q.y) * step(abs(q.x), 0.62) * step(abs(frac((q.y - 0.62) * 6) - 0.5), 0.26) * step(0.25, Hash(float3(floor(q.x * 26), floor((q.y - 0.62) * 6), 2)));
            s.Colour = lerp(s.Colour, 0.9, words); break;
        }
        case 36: // Small holes in black steel, with the loudspeaker behind them.
        {
            float2 g = i.Own.xy / 0.0085; g.x += frac(floor(g.y) * 0.5);
            float hole = smoothstep(0.34, 0.26, length(frac(g) - 0.5)) * step(0.5, i.OwnN.z), far = saturate(fwidth(g.x) * 1.5 - 0.3);
            s.Colour = lerp(0.055, 0.004, lerp(hole, 0.3, far)); s.Rough = 0.4; s.Metal = 0; s.Clear = 0.3 * (1 - hole); break;
        }
        case 37: // The flap where the prizes come out: smoked, with a lamp behind it.
        {
            float2 q = i.Own.xy / (t.Half.xy + t.Half.w);
            s.Colour = 0.012; s.Rough = 0.25; s.Clear = 1;
            s.Glow = lerp(GlowA.rgb, 1, 0.25) * (0.10 + 0.55 * exp(-dot(q - float2(0, 0.7), q - float2(0, 0.7)) * 1.6) + Fur.y * 1.5) * step(0.5, i.OwnN.z);
            float edge = smoothstep(0.90, 0.93, max(abs(q.x), abs(q.y)));
            s.Glow *= 1 - edge; s.Colour = lerp(s.Colour, 0.05, edge); break;
        }
    }
    return s;
}

Skin Painted(Solid i, Thing t, inout float3 n)
{
    Skin s = (Skin)0;
    int paint = (int)(t.Colour.w + 0.5);
    if (paint == 31) return Boxed(i, t, n);
    s.Colour = t.Colour.rgb;
    s.Rough = 0.4;
    s.Clear = 0;
    if (paint == 17 || paint > 31) return Fitted(paint, i, t, s);
    switch (paint)
    {
        case 1: s.Colour = float3(0.90, 0.91, 0.93); s.Metal = 1; s.Rough = 0.10; break;
        case 2: s.Colour = float3(0.52, 0.53, 0.56); s.Metal = 1; s.Rough = 0.32; break;
        case 3: s.Colour = float3(0.045, 0.045, 0.05); s.Rough = 0.7; break;
        case 4: s.Colour = float3(0.86, 0.86, 0.88); s.Rough = 0.35; s.Clear = 0.8; break;
        case 5: s.Colour = float3(0.72, 0.030, 0.045); s.Rough = 0.35; s.Clear = 1; break;
        case 6: s.Colour = float3(0.90, 0.16, 0.38); s.Rough = 0.35; s.Clear = 1; break;
        case 7: s.Colour = float3(1.0, 0.68, 0.24); s.Metal = 1; s.Rough = 0.20; break;
        case 8: // Felt, or what looks like it.
            s.Colour = lerp(GlowA.rgb * 0.45 + 0.05, GlowB.rgb * 0.4 + 0.05, 0.35) * (0.75 + 0.5 * Noise(i.P * 900)); s.Rough = 0.95; s.Fuzz = 0.7; break;
        case 10: s.Colour = float3(0.018, 0.018, 0.022); s.Rough = 0.25; s.Clear = 1; break;
        case 11: s.Colour = float3(0.05, 0.20, 0.75); s.Rough = 0.35; s.Clear = 1; break;
        case 12: s.Colour = float3(0.95, 0.60, 0.05); s.Rough = 0.35; s.Clear = 1; break;
        case 13: s.Colour = float3(0.30, 0.80, 0.62); s.Rough = 0.35; s.Clear = 1; break;
        case 14: s.Colour = 0.1; s.Glow = float3(1.0, 0.85, 0.45) * (1.5 + 2.5 * Fur.y + 1.2 * t.More.y); break;
        case 15: s.Colour = float3(0.95, 0.27, 0.03); s.Rough = 0.35; s.Clear = 1; break;
        case 16: s.Colour = float3(0.30, 0.10, 0.62); s.Rough = 0.35; s.Clear = 1; break;
        case 18: s.Colour = GlowA.rgb * 0.2; s.Glow = (GlowA.rgb + 0.10) * (2.6 + 3 * Fur.y * (0.5 + 0.5 * sin(Eye.w * 18 + i.P.y * 30))); break;
        case 19: s.Colour = GlowB.rgb * 0.2; s.Glow = (GlowB.rgb + 0.10) * (2.6 + 3 * Fur.y * (0.5 + 0.5 * sin(Eye.w * 18 + i.P.y * 30 + 3))); break;
        case 20: s.Colour = Wallpaper(i.P, GlowB.w); s.Rough = 0.75; s.Glow = s.Colour * 0.28; break;
        case 21: // The sign.
        {
            float2 uv = float2(i.Own.x / (t.Half.x + t.Half.w), -i.Own.y / (t.Half.y + t.Half.w)) * 0.5 + 0.5;
            float3 w = Signs.Sample(Fine, float3(uv, t.More.x)).rgb;
            s.Colour = 0.03; s.Clear = 1; s.Rough = 0.4;
            s.Glow = i.OwnN.z > 0.5 ? w * (1.35 + Fur.y) : 0; break;
        }
        case 22: s.Colour = 0.8; s.Glow = float3(1.0, 0.97, 0.92) * 5; break;
        case 23: s.Colour = t.Colour.rgb; s.Glow = t.Colour.rgb * t.More.y; s.Rough = 0.3; s.Clear = 1; break; // Buttons and confetti.
        case 24: // Sweets: light goes a little way into them.
            s.Colour = t.Colour.rgb; s.Rough = 0.22; s.Clear = 1; s.Glow = t.Colour.rgb * 0.10; break;
        case 25: // A ball of dough.
        {
            float b = Noise(i.Own * 160) * 0.6 + Noise(i.Own * 420) * 0.4;
            s.Colour = lerp(float3(0.72, 0.30, 0.07), float3(0.96, 0.62, 0.22), b); s.Rough = 0.5; s.Clear = 0.5; break;
        }
        case 26: // A prize in a box: its picture on the largest sides.
        {
            float3 r, u, f;
            Upright(t.Half.xyz + t.Half.w, r, u, f);
            float3 o = i.Own / (t.Half.xyz + t.Half.w);
            float face = abs(dot(i.OwnN, f));
            float2 uv = float2(dot(o, r) * (dot(i.OwnN, f) < 0 ? -1 : 1), -dot(o, u));
            s.Rough = 0.35; s.Clear = 1;
            if (t.More.x < 0) { s.Colour = t.Colour.rgb; break; }
            if (face > 0.7) s.Colour = Covers.Sample(Fine, float3(uv * 0.5 + 0.5, t.More.x)).rgb;
            else
            {
                float3 e = Covers.SampleLevel(Fine, float3(saturate(uv * 0.5 + 0.5), t.More.x), 4).rgb;
                s.Colour = e * 0.8 + 0.01;
            }
            break;
        }
        case 27: // The golden and the blue hollows of the plate.
        {
            uint m = (uint)(i.Colour.r + 0.5), hole = m & 255;
            uint what = (hole < 16 ? Marks.x >> (hole * 2) : Marks.y >> ((hole - 16) * 2)) & 3;
            bool rim = (m & 512) != 0 && length(i.OwnN) > 0;
            float3 tone = what == 2 ? float3(1.0, 0.62, 0.10) : what == 1 ? float3(0.10, 0.50, 1.0) : float3(0.055, 0.05, 0.055);
            s.Colour = tone; s.Rough = 0.38; s.Metal = what == 0 ? 0.55 : 0.35; s.Clear = 0.6;
            if (what != 0) s.Glow = tone * ((m & 256) != 0 ? 0.55 + 0.35 * sin(Eye.w * 4) : 0.12);
            break;
        }
        case 28: // The carpet in the machine's own dark: where things fall.
            s.Colour = 0.012; s.Rough = 0.9; break;
        default: break;
    }
    return s;
}

float4 ShowThing(Solid i, bool front : SV_IsFrontFace) : SV_Target
{
    Thing t = Things[i.Id];
    float3 n = normalize(i.N), v = normalize(Eye.xyz - i.P);
    Skin s = Painted(i, t, n);
    float lit = 1, open = 1;
    if (Free == 0) { lit = Lit(i.P, n); open = Open(i.P, n); s.Colour *= Hover(i.P, n); }
    float3 c = Light(i.P, n, v, s, lit, open);
    if (Free == 0) c += Ringed(i.P, n);
    return float4(min(c, 60), 1);
}

// ---- Toys ----

struct Soft { float4 At : SV_Position; float3 P : TEXCOORD0; float3 N : TEXCOORD1; float3 Own : TEXCOORD2; float3 OwnN : TEXCOORD6; float High : TEXCOORD3; nointerpolation uint Id : TEXCOORD4; float4 Colour : TEXCOORD5; float Seam : TEXCOORD7; };

Soft PlaceToy(float3 at : POSITION, float3 way : NORMAL, uint colour : COLOR, uint bone : BLENDINDICES, uint i : SV_InstanceID)
{
    uint layers = max(Layers, 1);
    Thing t = Things[First + i / layers];
    float h = Layers == 0 ? 0 : (i % layers + 1) / (float)layers;
    Soft o;
    o.Colour = float4(colour >> 16 & 255, colour >> 8 & 255, colour & 255, colour >> 24) / 255.0;
    o.Own = at;
    o.OwnN = way;
    o.Seam = (bone >> 16 & 255) / 127.0;
    float pressed = Bend(t, bone, at, way);
    float len = 0.030 * t.Half.x * o.Colour.a * h * (1 - 0.75 * pressed);
    o.N = Turned(t, way);
    o.P = Moved(t, at * t.Half.x) + (o.N + float3(0, -0.35 * h, 0)) * len;
    o.At = mul(ViewProj, float4(o.P, 1));
    o.High = h;
    o.Id = First + i / layers;
    return o;
}

float4 ShowToy(Soft i) : SV_Target
{
    float3 n = normalize(i.N), v = normalize(Eye.xyz - i.P);
    float hair = i.Colour.a;
    Skin s = (Skin)0;
    s.Colour = Lin(i.Colour.rgb);
    float alpha = 1;
    float lit = 1, open = 1;
    if (Free == 0) { lit = Lit(i.P, n); open = Open(i.P, n); s.Colour *= Hover(i.P, n); }
    if (hair < 0.02 && Layers == 0) { s.Rough = 0.12; s.Clear = 1; }
    else
    {
        // Threads that stand on the skin, thinner towards their ends.
        float3 q = i.Own * 78;
        float wide = max(length(ddx(q)), length(ddy(q)));
        float3 cell = floor(q), f = frac(q) - 0.5;
        float r = Hash(cell + 0.5);
        f -= i.OwnN * dot(f, i.OwnN);
        float curl = Noise(i.Own * 14 + 3);
        if (i.High > 0)
        {
            if (hair < 0.02) discard;
            float thick = 0.62 * sqrt(saturate(1 - i.High * lerp(0.75, 1.25, r)));
            float thread = smoothstep(thick, thick - 0.22 - wide * 0.5, length(f));
            alpha = lerp(thread, saturate(1 - i.High * 0.95) * 0.75, saturate(wide - 0.55));
            if (alpha < 0.06) discard;
        }
        float root = lerp(0.50, 1.08, Layers == 0 ? 0.35 : i.High);
        // Where two pieces are sewn together the pile lies in a fold.
        root *= 1 - 0.34 * i.Seam * i.Seam * i.Seam;
        s.Colour *= root * (0.86 + 0.20 * r) * (0.90 + 0.18 * curl);
        s.Rough = 0.9;
        s.Fuzz = 1;
        n = normalize(n + (curl - 0.5) * 0.35 * float3(1, 0.4, -1) * hair);
    }
    float3 c = Light(i.P, n, v, s, lit, open);
    if (Free == 0) c += Ringed(i.P, n);
    c += s.Colour * i.High * Things[i.Id].More.y;
    return float4(c, alpha);
}

// ---- Capsules and what one looks through ----

float4 ShowCup(Solid i, bool front : SV_IsFrontFace) : SV_Target
{
    Thing t = Things[i.Id];
    float y = i.Own.y / t.Half.w;
    if (y > 0.045) discard;
    float3 n = normalize(i.N) * (front ? 1 : -1), v = normalize(Eye.xyz - i.P);
    Skin s = (Skin)0;
    s.Colour = t.Colour.rgb * (y > -0.05 ? 0.72 : 1);
    s.Rough = 0.25; s.Clear = 1;
    s.Glow = t.Colour.rgb * 0.05;
    float lit = 1, open = 1;
    if (Free == 0) { lit = Lit(i.P, n); open = Open(i.P, n); s.Colour *= Hover(i.P, n); }
    float3 c = Light(i.P, n, v, s, lit, open);
    if (Free == 0) c += Ringed(i.P, n);
    return float4(c, 1);
}

float4 ShowDome(Solid i, bool front : SV_IsFrontFace) : SV_Target
{
    Thing t = Things[i.Id];
    int paint = (int)(t.Colour.w + 0.5);
    float3 n = normalize(i.N) * (front ? 1 : -1), v = normalize(Eye.xyz - i.P);
    float open = Free == 0 ? Open(i.P, n) : 1;
    float nv = saturate(dot(n, v));
    float edge = pow(1 - nv, 5);
    if (paint == 30)
    {
        // The glass of the machine: only what it mirrors, and a little dust of light.
        float3 r = reflect(-v, n);
        float2 g = r.xy / max(abs(r.z), 0.2) + i.P.xy * 0.9;
        float3 m = Lights(g * 0.7 + 3, 0.6) * 0.050 + (GlowA.rgb + GlowB.rgb) * 0.004;
        float streak = smoothstep(0.05, 0.0, abs(frac((i.P.x + i.P.y * 0.55) * 1.15) - 0.5) - 0.06) * 0.010;
        return float4((m + streak) * lerp(1, 6, edge), edge * 0.25);
    }
    if (paint == 29 && i.Own.y / t.Half.w < 0.03) discard;
    float3 c = Around(i.P, reflect(-v, n), 0.05) * (0.04 + 0.96 * edge) * lerp(open, 1, 0.3);
    float3 tint = paint == 29 ? lerp(1, t.Colour.rgb, 0.25) : float3(0.75, 0.93, 1.0);
    float a = 0.07 + 0.42 * pow(1 - nv, 2.5);
    // The edges of a pane are where its light comes out.
    if (paint == 9) { float3 h = abs(i.Own) / (t.Half.xyz + t.Half.w); float rim = step(1.5, step(0.965, h.x) + step(0.985, h.y) + step(0.985, h.z)); c += (GlowB.rgb * 0.5 + 0.35) * rim; a += rim * 0.3; }
    return float4(c + tint * a * 0.42 * GlowA.w * open, a);
}

// ---- Lights in the air ----

struct Spark { float4 At : SV_Position; float2 Uv : TEXCOORD0; float4 Colour : TEXCOORD1; };
Spark PlaceSpark(uint v : SV_VertexID, uint i : SV_InstanceID)
{
    Thing t = Things[First + i];
    float2 c = float2(v & 1, v >> 1) * 2 - 1;
    Spark o;
    float3 p = float3(t.X.w, t.Y.w, t.Z.w) + normalize(RayX.xyz) * c.x * t.Half.x + normalize(RayY.xyz) * c.y * t.Half.y;
    o.At = mul(ViewProj, float4(p, 1));
    o.Uv = c;
    o.Colour = t.Colour;
    return o;
}
float4 ShowSpark(Spark i) : SV_Target
{
    float r = dot(i.Uv, i.Uv);
    if (i.Colour.w < 0.5) return float4(i.Colour.rgb * pow(saturate(1 - r), 3), 0);
    // A star of light behind what was won.
    float a = atan2(i.Uv.y, i.Uv.x);
    float ray = pow(0.5 + 0.5 * sin(a * 11 + Eye.w * 0.9), 3) + pow(0.5 + 0.5 * sin(a * 7 - Eye.w * 0.6), 4);
    return float4(i.Colour.rgb * (ray * 0.35 * saturate(1 - sqrt(r)) + pow(saturate(1 - r), 6) * 0.8), 0);
}

// ---- The room ----

struct Far { float4 At : SV_Position; float2 Uv : TEXCOORD0; };
Far PlaceWhole(uint v : SV_VertexID) { Far o; o.Uv = float2((v << 1) & 2, v & 2); o.At = float4(o.Uv * float2(2, -2) + float2(-1, 1), 0, 1); return o; }

float4 ShowRoom(Far i) : SV_Target
{
    float2 s = i.Uv * float2(2, -2) + float2(-1, 1);
    float3 d = normalize(RayZ.xyz + RayX.xyz * s.x + RayY.xyz * s.y), e = Eye.xyz * Place.w + Place.xyz;
    const float back = -0.80;
    float3 c = 0;
    float tw = (back - e.z) / min(d.z, -1e-3), tf = -e.y / min(d.y, -1e-3);
    bool floor1 = d.y < 0 && tf < tw;
    float3 p = e + d * (floor1 ? tf : tw);
    float3 glow = 0;
    [loop] for (int k = 0; k < 8; k++)
    {
        float2 o = float2(max(abs(p.x - RoomAt[k].x) - RoomAt[k].w * 0.8, 0), floor1 ? max(p.z - 0.2, 0) : (p.y - 1.4) * 0.8);
        glow += RoomGlow[k].rgb / (1 + dot(o, o) * 9);
    }
    if (floor1)
    {
        // The carpet of the arcade behind the home page: small shapes in many colours on dark cloth.
        float2 q = p.xz / 0.155;
        float aa = fwidth(q.x) + fwidth(q.y), fade = saturate(1.3 - aa * 0.9);
        c = float3(0.013, 0.011, 0.024) * (0.8 + 0.4 * Noise(float3(p.xz * 420, 1)) * fade);
        [unroll] for (int m = 0; m < 2; m++)
        {
            float2 g = q * (m ? 1.0 : 0.62) + m * 5.3, id = floor(g);
            float r = Hash(float3(id, 11 + m)), r2 = frac(r * 91.7), r3 = frac(r * 37.3);
            float2 f = frac(g) - 0.5 - (float2(r2, r3) - 0.5) * 0.35;
            float ang = r * 40, sn = sin(ang), cs = cos(ang);
            f = float2(cs * f.x - sn * f.y, sn * f.x + cs * f.y);
            float form = r2 < 0.25 ? abs(length(f) - 0.15) - 0.022                                       // A ring,
                : r2 < 0.45 ? max(abs(f.x) - 0.24, abs(f.y - 0.07 * (abs(frac(f.x * 5) - 0.5) * 4 - 1)) - 0.024)   // a zigzag,
                : r2 < 0.65 ? max(max(abs(f.x) * 0.87 + f.y * 0.5, -f.y) - 0.09, 0.055 - max(abs(f.x) * 0.87 + f.y * 0.5, -f.y))  // a triangle,
                : r2 < 0.80 ? length(f) - 0.16 * (0.55 + 0.45 * pow(0.5 + 0.5 * cos(atan2(f.y, f.x) * 5), 1.5))    // a star,
                : max(abs(f.x) - 0.20, abs(abs(f.y) - 0.06) - 0.022);                                      // or two lines.
            float3 dye = r3 < 0.2 ? float3(0.55, 0.05, 0.22) : r3 < 0.4 ? float3(0.04, 0.32, 0.42) : r3 < 0.6 ? float3(0.55, 0.30, 0.04) : r3 < 0.8 ? float3(0.24, 0.08, 0.50) : float3(0.06, 0.34, 0.12);
            c += dye * saturate(-form / max(aa * (m ? 1 : 0.62), 0.01) + 0.5) * step(0.28, frac(r * 13.9)) * 0.42 * fade;
        }
        c *= 0.75 + glow * 1.6;
        c += glow * 0.008;
    }
    else
    {
        // Its wall, with two tubes under the ceiling that go on from there.
        float down = max(2.80 - p.y, 0);
        c = float3(0.030, 0.011, 0.066) * (0.40 + 1.5 * exp(-down * 0.95)) * (0.96 + 0.08 * Noise(float3(p.xy * 60, 3)) * saturate(1.5 - fwidth(p.x) * 60)) + glow * 0.030;
        if (p.y > 2.88) c = float3(0.012, 0.007, 0.022);
        float l = smoothstep(0.016, 0.008, abs(p.y - 2.82)), h = exp(-abs(p.y - 2.82) * 8);
        c += float3(1.0, 0.16, 0.70) * (l * 2.6 + h * 0.12);
        l = smoothstep(0.016, 0.008, abs(p.y - 2.70)); h = exp(-abs(p.y - 2.70) * 8);
        c += float3(0.12, 0.60, 1.0) * (l * 2.6 + h * 0.10);
        // A dark board above the floor.
        c *= p.y < 0.12 ? 0.35 : 1;
    }
    return float4(c, 1);
}

// ---- The whole picture ----

/// The four dots of each place become one. Very bright ones count less, or the edges of lamps would be stairs.
float4 ShowOnce(Far i) : SV_Target
{
    float3 c = 0;
    float all = 0;
    for (int k = 0; k < 4; k++) { float3 d = Dots.Load(int2(i.At.xy), k).rgb; float w = 1 / (1 + max(d.r, max(d.g, d.b))); c += d * w; all += w; }
    return float4(c / all, 1);
}
float4 ShowBright(Far i) : SV_Target
{
    float3 c = 0;
    float2 s = Screen.zw;
    c += Picture.Sample(Smooth, i.Uv + s * float2(-0.5, -0.5)).rgb; c += Picture.Sample(Smooth, i.Uv + s * float2(0.5, -0.5)).rgb;
    c += Picture.Sample(Smooth, i.Uv + s * float2(-0.5, 0.5)).rgb; c += Picture.Sample(Smooth, i.Uv + s * float2(0.5, 0.5)).rgb;
    c = min(c / 4, 12);
    float m = max(c.r, max(c.g, c.b));
    return float4(c * saturate((m - 1.05) / max(m, 0.001) * 1.4), 1);
}
float4 ShowHalf(Far i) : SV_Target
{
    float2 s = Screen.zw;
    float3 c = Picture.Sample(Smooth, i.Uv).rgb * 4;
    c += Picture.Sample(Smooth, i.Uv + s * float2(-1, -1)).rgb + Picture.Sample(Smooth, i.Uv + s * float2(1, -1)).rgb + Picture.Sample(Smooth, i.Uv + s * float2(-1, 1)).rgb + Picture.Sample(Smooth, i.Uv + s * float2(1, 1)).rgb;
    return float4(c / 8, 1);
}
float4 ShowTwice(Far i) : SV_Target
{
    float2 s = Screen.zw * 0.75;
    float3 c = 0;
    for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) c += Picture.Sample(Smooth, i.Uv + s * float2(x, y)).rgb * (2 - abs(x)) * (2 - abs(y));
    return float4(c / 16, 1);
}

float3 Film(float3 c)
{
    // Bright colours keep their hue and go to white only when they are very bright.
    c *= 0.92;
    float3 x = c * (2.51 * c * 0.62 + 0.03) / (c * (2.43 * c * 0.62 + 0.59) + 0.14);
    return saturate(x);
}
float4 ShowFinish(Far i) : SV_Target
{
    float3 c = Picture.Sample(Smooth, i.Uv).rgb + Bloom.Sample(Smooth, i.Uv).rgb * 0.16 * (1 - Tint.x);
    float2 q = i.Uv - 0.5;
    c *= 1 - dot(q, q) * 0.55 * (1 - Tint.x);
    c = Film(c) * Tint.w;
    return float4(c + (Hash(float3(i.At.xy, 1)) - 0.5) / 400, 1);
}

// ---- Words over it ----

struct Flat { float4 At : SV_Position; float2 Uv : TEXCOORD0; float2 In : TEXCOORD1; };
Flat PlacePanel(uint v : SV_VertexID)
{
    float2 c = float2(v & 1, v >> 1);
    Flat o;
    o.At = float4((Where.xy + c * Where.zw) * Screen.zw * float2(2, -2) + float2(-1, 1), 0, 1);
    o.Uv = c;
    o.In = c * Where.zw;
    return o;
}
/// The picture that was on the screen before, as the room it shows: each dot of it stands as far away as it was there, so one can move in it. It gives way to the
/// machines from the middle of one of them outwards.
Texture2D Depth : register(t10);
float Deep(float2 uv)
{
    // Its steps would tear what stands at a slant, so they are smoothed.
    float2 px; Depth.GetDimensions(px.x, px.y); px = 1.6 / px;
    return (Depth.SampleLevel(Smooth, uv, 0).r * 2 + Depth.SampleLevel(Smooth, uv + px, 0).r + Depth.SampleLevel(Smooth, uv - px, 0).r + Depth.SampleLevel(Smooth, uv + px * float2(1, -1), 0).r + Depth.SampleLevel(Smooth, uv - px * float2(1, -1), 0).r) / 6;
}
float4 ShowStill(Far i) : SV_Target
{
    float3 from = Where.xyz, ahead = normalize(From.xyz - from), right = normalize(cross(ahead, float3(0, 1, 0))), up = cross(right, ahead);
    float2 s = i.Uv * float2(2, -2) + float2(-1, 1);
    float3 d = normalize(RayZ.xyz + RayX.xyz * s.x + RayY.xyz * s.y), e = Eye.xyz * Place.w + Place.xyz;
    float2 lens = float2(Where.w * Shape.x, Where.w);
    // Where only the machines are to be seen there is nothing to look for.
    float stays = Screen.x;
    float at0 = e.x + d.x * (-0.6 - e.z) / min(d.z, -1e-3);
    if (stays > 0 && From.w > 8 && min(at0, e.x + d.x * 1.0) > -0.35) return 0;
    // Along the ray until it is behind what the picture shows there. Near steps are short.
    float before = 1 / 0.8, behind = 1 / 16.0, k = before; // One through the distance.
    float2 uv = 0.5; bool found = false;
    [loop] for (int n = 0; n < 54; n++)
    {
        k = found ? (before + behind) * 0.5 : lerp(1 / 0.8, 1 / 16.0, (n + 1) / 48.0);
        float3 rel = e + d / k - from;
        float z = dot(rel, ahead);
        uv = z > 0.05 ? float2(dot(rel, right), -dot(rel, up)) / (z * lens) * 0.5 + 0.5 : 0.5;
        float deep = Shape.z / max(Deep((uv - 0.5) * Shape.w * float2(Shape.x / (16.0 / 9), 1) + 0.5), 0.02);
        bool hit = z > 0.05 && length(rel) >= deep;
        if (hit) { behind = k; if (!found) { found = true; n = 47; } } else before = k;
        if (!found && n >= 47) break;
    }
    float2 out2 = abs(uv - 0.5);
    float inside = saturate((0.5 - max(out2.x, out2.y)) * 60 + 1);
    float away = distance(e + d / k, Tint.xyz);
    float3 there = e + d / k;
    // The other games stay beside the machines.
    float a = max(saturate((away - From.w) / 0.7 + 0.5) * Tint.w, stays * smoothstep(-0.52, -0.80, there.x)) * inside;
    if (a <= 0) return 0;
    float3 c = Picture.SampleLevel(Smooth, uv, 0).rgb;
    // While one plays, one looks at the machine, and what is beside it is out of focus.
    if (Screen.y > 0)
    {
        [unroll] for (int m = 1; m < 20; m++) { float r = sqrt(m / 20.0) * Screen.y, w = m * 2.39996; c += Picture.SampleLevel(Smooth, uv + r * float2(cos(w) / Shape.x, sin(w)), 0).rgb; }
        c /= 20;
    }
    return float4(c * a, a);
}

float4 ShowPanel(Flat i) : SV_Target
{
    if (Shape.x < 0.5) return Picture.Sample(Smooth, i.Uv) * Tint.w;
    if (Shape.x < 1.5) { float a = i.Uv.y * i.Uv.y * Tint.w; return float4(Tint.rgb * a, a); }
    float2 h = Where.zw * 0.5, d = abs(i.In - h) - h + Shape.y;
    float far = length(max(d, 0)) + min(max(d.x, d.y), 0) - Shape.y;
    float a2 = saturate(0.5 - far) * Tint.w;
    return float4(Tint.rgb * a2, a2);
}
