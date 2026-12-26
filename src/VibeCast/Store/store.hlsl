// The video store: the building, the boxes on its shelves, and the words over the picture. StorePainter.cs draws with it. In metres, light is linear.
cbuffer Frame : register(b0)
{
    float4x4 ViewProj;
    float4 Eye;                 // Where the camera is, and the seconds.
    float4 Size;                // Of the picture in dots, and one by that.
    float4 VolMin, VolInv;      // Where the grid of light begins, and one by its size.
    float4 Room;                // How wide, high and long the inside is, and where the displays have their front.
    float4 Lamps;               // From one ceiling lamp to the next in x and z, and half the size of one.
    float4 Mood;                // How dark it is around the box in the hand, how bright all is, how much the picture fades in, and one that is free.
    float4 Spot;                // The box in focus, and how strongly a lamp shines on it.
    float4 TvAt, TvHalf;        // The middle of the screen of a television that looks to +z, and half its size. The last number is how bright the lamps are.
    float4 TvLight;             // What comes from it.
    float4 Feet[8];             // Who stands on the floor: x, z, how large, and how much of them is there.
};
struct Case { float4 X, Y, Z, Slots, Tint, More, Half, Kind; };
StructuredBuffer<Case> Cases : register(t0);
Texture3D LightR : register(t1);
Texture3D LightG : register(t2);
Texture3D LightB : register(t3);
Texture2DArray Near : register(t4);
Texture2DArray Far : register(t5);
Texture2DArray Signs : register(t6);
Texture2DArray Posters : register(t7);
Texture2D HeldFront : register(t8);
Texture2D HeldBack : register(t9);
Texture2D HeldSpine : register(t10);
Texture2D Panel : register(t11);
Texture2D Scene : register(t12);
Texture2D Marks : register(t13);     // What stands on a box about its kind, one below the other.
Texture2D Backdrop : register(t14);  // The picture behind the menu of a disc.
SamplerState Smooth : register(s0);
SamplerState Fine : register(s1);

static const float3 LampLight = float3(1.0, 0.95, 0.86) * 5.2;
static const float3 Plum = float3(0.052, 0.020, 0.085), Teal = float3(0.010, 0.215, 0.225), Gold = float3(0.88, 0.42, 0.045), Coral = float3(0.80, 0.115, 0.075), Cream = float3(0.80, 0.72, 0.58);

float Hash(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
float2 Hash2(float2 p) { return float2(Hash(p), Hash(p + 71.7)); }
float Noise(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y); }
float Ign(float2 p) { return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715)))); }

/// What the television gives to a place, for a surface that looks along n.
float3 FromTv(float3 at, float3 n)
{
    if (TvLight.r + TvLight.g + TvLight.b <= 0) return 0;
    float3 near = float3(clamp(at.xy, TvAt.xy - TvHalf.xy, TvAt.xy + TvHalf.xy), TvAt.z), to = (near + TvAt.xyz) * 0.5 - at;
    float far = dot(to, to), area = TvHalf.x * TvHalf.y * 4;
    to /= sqrt(max(far, 1e-4));
    return TvLight.rgb * area * saturate(dot(n, to) * 0.85 + 0.15) * saturate(-to.z * 1.2 + 0.05) / (far + area * 0.6);
}

/// The light that comes to a place from everywhere, for a surface that looks along n.
float3 Around(float3 at, float3 n)
{
    float3 q = (at - VolMin.xyz) * VolInv.xyz;
    float4 r = LightR.SampleLevel(Smooth, q, 0), g = LightG.SampleLevel(Smooth, q, 0), b = LightB.SampleLevel(Smooth, q, 0);
    float3 all = float3(r.w, g.w, b.w), side = float3(dot(r.xyz, n), dot(g.xyz, n), dot(b.xyz, n)) * 0.6667;
    return max(all + side, all * 0.12) * TvHalf.w + FromTv(at, n);
}

/// How much of a ceiling lamp is around a point of the ceiling, seen as blurred as this.
float LampAt(float2 at, float blur)
{
    float2 d = abs((frac(at / Lamps.xy) - 0.5) * Lamps.xy);
    float2 inside = saturate((Lamps.zw - d) / max(blur, 0.004) * 0.5 + 0.5);
    float2 whole = min(1, 2 * Lamps.zw / max(blur, 0.01)); // Blurred so far that it is never seen whole.
    float2 there = step(0, at) * step(at, Room.xz);
    return inside.x * inside.y * whole.x * whole.y * there.x * there.y;
}

/// What is mirrored in a surface: the lamps in the ceiling as they are, and everything else as the light from there.
float3 Mirrored(float3 at, float3 way, float rough)
{
    float3 c = Around(at, way) * 0.75;
    if (way.y > 0.03)
    {
        float t = (Room.y - at.y) / way.y;
        c += LampLight * LampAt(at.xz + way.xz * t, 0.02 + rough * t * 1.1) * saturate(way.y * 6);
    }
    return c;
}

struct Surface { float3 colour, normal, glow; float rough, open, coat; };
float3 Lit(float3 at, Surface s)
{
    float3 look = normalize(Eye.xyz - at);
    float facing = saturate(dot(s.normal, look));
    float fresnel = 0.04 + 0.96 * pow(1 - facing, 5) * (1 - s.rough * 0.8);
    float3 c = s.colour * Around(at, s.normal) * s.open;
    c += Mirrored(at, reflect(-look, s.normal), s.rough) * fresnel * s.coat * s.open;
    return c + s.glow;
}

/// A small spotlight that shines on the box in focus and a little on what is beside it.
float3 Spotted(float3 at, float3 n)
{
    float3 to = Spot.xyz - at;
    return float3(1.0, 0.90, 0.72) * Spot.w * exp(-dot(to, to) * 34) * 0.55;
}

float3 Shown(float3 c) // As the screen shows it: true up to bright, and softly to white from there.
{
    c *= Mood.y;
    float m = max(c.r, max(c.g, c.b));
    if (m > 0.65) c *= (0.65 + 0.35 * (1 - exp(-(m - 0.65) / 0.35))) / m;
    float white = saturate((m - 1.2) * 0.25);
    return lerp(c, 1, white);
}

// ---- The building ----

struct WallIn { float3 At : POSITION; float3 Normal : NORMAL; float2 Uv : TEXCOORD0; uint4 What : TEXCOORD1; };
struct W { float4 Pos : SV_Position; float3 At : TEXCOORD0; float3 Normal : TEXCOORD1; float2 Uv : TEXCOORD2; nointerpolation uint3 What : TEXCOORD3; float Open : TEXCOORD4; };

/// Where the boxes of this turn begin, and for everything else where it is and what it is told.
cbuffer Draw : register(b1) { uint First; uint3 _draw; float4 MoveX, MoveY, MoveZ, Told; };

W PlaceWall(WallIn i)
{
    W o;
    float4 p = float4(i.At, 1);
    o.At = float3(dot(MoveX, p), dot(MoveY, p), dot(MoveZ, p));
    o.Normal = float3(dot(MoveX.xyz, i.Normal), dot(MoveY.xyz, i.Normal), dot(MoveZ.xyz, i.Normal));
    o.Pos = mul(float4(o.At, 1), ViewProj);
    o.Uv = i.Uv; o.What = uint3(i.What.x, i.What.y, i.What.w); o.Open = i.What.z / 255.0;
    return o;
}

static const float3 Paints[14] =
{
    float3(0.80, 0.78, 0.74), Teal, Gold, Coral, Cream, Plum, float3(0.018, 0.018, 0.022), float3(0.55, 0.55, 0.57), // White, the colours of the store, black and steel.
    float3(0.30, 0.135, 0.055), float3(0.62, 0.03, 0.03), float3(0.03, 0.25, 0.06), float3(0.9, 0.85, 0.1), float3(0.24, 0.10, 0.36), float3(0.35, 0.33, 0.31),
};

/// The carpet: dark, with the paper streamers and shapes that such carpets had.
float3 Carpet(float2 at, float wide)
{
    float3 c = Plum * (0.75 + 0.5 * Noise(at * 3));
    float2 p = at / 0.34;
    float soft = max(wide / 0.34, 0.015);
    [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++)
    {
        float2 cell = floor(p) + float2(x, y), chance = Hash2(cell);
        float2 q = p - cell - 0.2 - 0.6 * chance;
        float turn = chance.x * 6.283, kind = Hash(cell + 9.1), hue = Hash(cell + 3.7);
        q = float2(q.x * cos(turn) - q.y * sin(turn), q.x * sin(turn) + q.y * cos(turn));
        float d;
        if (kind < 0.36) d = abs(q.y - 0.055 * sin(q.x * 21)) - 0.024 + step(0.24, abs(q.x)) * 9; // A streamer.
        else if (kind < 0.60) d = max(abs(q.x) * 0.866 + q.y * 0.5, -q.y) - 0.062;
        else if (kind < 0.80) d = abs(length(q) - 0.085) - 0.020;
        else d = max(abs(q.x), abs(q.y)) - 0.032;
        float3 own = hue < 0.34 ? Teal * 2.1 : hue < 0.62 ? Gold * 0.72 : hue < 0.86 ? Coral * 0.8 : float3(0.30, 0.13, 0.55);
        c = lerp(c, own, saturate(0.5 - d / soft) * 0.92);
    }
    float fine = saturate(1.4 - wide * 260);
    return c * (1 - 0.34 * fine * (Hash(floor(at * 420)) - 0.3));
}

/// The street at night behind the window.
float3 Street(float3 at, float3 way)
{
    float t = (Room.z + 14 - at.z) / max(way.z, 0.05);
    float3 p = at + way * t;
    float3 c = lerp(float3(0.012, 0.016, 0.045), float3(0.055, 0.030, 0.075), saturate(1 - p.y * 0.09));
    if (p.y < 0) c = float3(0.012, 0.012, 0.018);
    [unroll] for (int i = 0; i < 2; i++)
    {
        float2 q = float2(p.x, p.y) / (i == 0 ? 2.7 : 1.7) + i * 17.3, cell = floor(q), chance = Hash2(cell);
        float d = length(q - cell - 0.3 - 0.4 * chance) * (i == 0 ? 2.7 : 1.7);
        float on = step(0.52, Hash(cell + 5)) * step(0.2, p.y) * step(p.y, i == 0 ? 7 : 4);
        float3 hue = chance.x < 0.4 ? float3(1, 0.55, 0.18) : chance.x < 0.65 ? float3(1, 0.16, 0.10) : chance.x < 0.85 ? float3(0.75, 0.85, 1) : float3(0.15, 0.9, 0.5);
        c += hue * on * (smoothstep(0.30, 0.24, d) * 0.55 + 0.12 * exp(-d * d * 4));
    }
    return c;
}

float4 ShowWall(W v) : SV_Target
{
    Surface s;
    s.normal = normalize(v.Normal); s.glow = 0; s.rough = 0.55; s.open = v.Open; s.coat = 1; s.colour = Paints[min(v.What.y, 13)];
    float3 look = normalize(Eye.xyz - v.At);
    float wide = length(fwidth(v.At));
    switch (v.What.x)
    {
        case 1: // Carpet. It is darker beside what stands on it.
            s.colour = Carpet(v.At.xz, wide); s.rough = 1; s.coat = 0;
            [unroll] for (int k = 0; k < 8; k++) { float2 d = (v.At.xz - Feet[k].xy) / max(Feet[k].z, 0.01); s.open *= 1 - 0.62 * Feet[k].w * exp(-dot(d, d) * 1.6); }
            break;
        case 2: // The ceiling with its lamps.
        {
            float2 tile = abs(frac(v.At.xz / 0.6) - 0.5) * 0.6, aa = max(fwidth(v.At.xz), 0.002);
            float line_ = max(saturate((tile.x - 0.288) / aa.x + 0.5), saturate((tile.y - 0.288) / aa.y + 0.5)) * saturate(1.3 - wide * 14);
            s.colour = 0.95 * (0.94 + 0.12 * Noise(v.At.xz * 40) * saturate(1 - wide * 40)) * (1 - 0.35 * line_); s.rough = 1; s.coat = 0;
            float lamp = LampAt(v.At.xz, max(aa.x, aa.y));
            float2 cell = (frac(v.At.xz / Lamps.xy) - 0.5) * Lamps.xy;
            float tubes = 0.80 + 0.20 * cos(cell.x / Lamps.z * 9.42);
            s.glow = lamp * LampLight * 0.75 * tubes;
            s.colour *= 1 - lamp;
            break;
        }
        case 3: // The walls: cream, with the stripes of the store.
        {
            float y = v.At.y, aa = max(fwidth(y), 0.001);
            #define BAND(a, b) (saturate((y - (a)) / aa + 0.5) * saturate(((b) - y) / aa + 0.5))
            s.colour = Cream * 0.92;
            s.colour = lerp(s.colour, Teal, BAND(2.42, 2.62)); s.colour = lerp(s.colour, Gold, BAND(2.66, 2.72)); s.colour = lerp(s.colour, Coral, BAND(2.76, 2.80));
            s.colour = lerp(s.colour, Plum, BAND(-1, 0.13)); s.rough = 0.8; s.coat = 0.4;
            break;
        }
        case 4: // The back of a shelf, with its slots.
        {
            float slot = frac(v.At.y / 0.08), aa = max(fwidth(v.At.y / 0.08), 0.01);
            s.colour *= 1 - 0.5 * saturate((0.10 - abs(slot - 0.5)) / aa + 0.5) * saturate(1.5 - aa * 2);
            s.open *= 0.42 + 0.35 * v.Uv.y;
            break;
        }
        case 5: // The top of a board: darker to the back, where the board above it is.
            s.open *= lerp(1, 0.34, saturate(v.Uv.y)); s.rough = 0.4;
            break;
        case 6: // A sign with light behind it.
        {
            float4 t = Signs.Sample(Fine, float3(v.Uv, v.What.z));
            s.colour = t.rgb * 0.6; s.glow = t.rgb * 0.62; s.rough = 0.25;
            break;
        }
        case 7: // A framed poster.
            s.colour = Posters.Sample(Fine, float3(v.Uv, v.What.z)).rgb; s.glow = s.colour * 0.30; s.rough = 0.06;
            break;
        case 8: // Neon.
            s.glow = pow(s.colour, 0.8) * (2.4 + 1.6 * saturate(dot(s.normal, look))); s.colour *= 0.3; s.coat = 0;
            break;
        case 9: // The window.
        {
            float3 c = Street(v.At, -look);
            float f = 0.05 + 0.95 * pow(1 - saturate(dot(s.normal, look)), 5);
            return float4(Shown(c + Mirrored(v.At, reflect(-look, s.normal), 0.02) * f * 0.8), 1);
        }
        case 10: s.rough = 0.18; break; // Something polished.
        case 11: // Wood.
        {
            float2 g = v.Uv * float2(2.2, 26);
            s.colour = lerp(float3(0.36, 0.16, 0.062), float3(0.20, 0.080, 0.030), Noise(g + 3 * Noise(v.Uv * 3))) * (0.9 + 0.2 * Noise(g * 6)); s.rough = 0.35;
            break;
        }
        case 12: // The mat and the tiles at the entrance.
        {
            float2 t = v.At.xz / 0.4, i = floor(t), f = abs(frac(t) - 0.5), aa = fwidth(t);
            s.colour = fmod(abs(i.x + i.y), 2) < 0.5 ? Cream * 0.75 : Teal * 0.55;
            s.colour *= 1 - 0.45 * saturate((max(f.x, f.y) - 0.485) / max(aa.x, 0.01) + 0.5);
            s.rough = 0.10; s.coat = 1.6;
            break;
        }
        case 13: // A screen, with one of the posters on it.
        {
            float2 uv = v.Uv;
            float3 t = Posters.Sample(Fine, float3(uv.x, 0.18 + uv.y * 0.42, v.What.z)).rgb;
            float lines = 0.85 + 0.15 * sin(uv.y * 750) * saturate(1.4 - fwidth(uv.y) * 400);
            float edge = smoothstep(0, 0.03, uv.x) * smoothstep(1, 0.97, uv.x) * smoothstep(0, 0.04, uv.y) * smoothstep(1, 0.96, uv.y);
            s.glow = t * lines * edge * 1.25; s.colour = 0.01; s.rough = 0.05;
            break;
        }
    }
    // Everything near the floor and in corners gets a little less light.
    float3 c = Lit(v.At, s) + s.colour * Spotted(v.At, s.normal) * 0.5;
    return float4(Shown(c * (1 - Mood.x)), 1);
}

// ---- The boxes ----

struct CaseIn { float3 At : POSITION; float3 Normal : NORMAL; float2 Uv : TEXCOORD0; uint4 What : TEXCOORD1; uint Id : SV_InstanceID; };
struct C { float4 Pos : SV_Position; float3 At : TEXCOORD0; float3 Normal : TEXCOORD1; float3 Own : TEXCOORD2; nointerpolation uint2 What : TEXCOORD3; };
/// All boxes have the same corners: a point goes to its side of the box, and from there outwards as far as the edges are round.
C PlaceCase(CaseIn i)
{
    C o;
    Case c = Cases[First + i.Id];
    float4 p = float4(i.At * (c.Half.xyz - c.Half.w) + i.Normal * c.Half.w, 1);
    o.At = float3(dot(c.X, p), dot(c.Y, p), dot(c.Z, p));
    o.Normal = float3(dot(c.X.xyz, i.Normal), dot(c.Y.xyz, i.Normal), dot(c.Z.xyz, i.Normal));
    o.Pos = mul(float4(o.At, 1), ViewProj);
    o.Own = p.xyz; o.What = uint2(i.What.x, First + i.Id);
    return o;
}

#define VHS 0
#define CLAM 1
#define DVD 2
#define BLURAY 3
#define UHD 4

/// The picture on the front as sharp as it has come in.
float3 Art(Case c, float2 uv, bool held)
{
    float3 t = c.Tint.rgb;
    if (c.Slots.y >= 0) t = lerp(t, Far.Sample(Fine, float3(uv, c.Slots.y)).rgb, saturate(c.Slots.w));
    if (c.Slots.x >= 0) t = lerp(t, Near.Sample(Fine, float3(uv, c.Slots.x)).rgb, saturate(c.Slots.z));
    if (held) t = lerp(t, HeldFront.Sample(Fine, uv).rgb, c.Tint.w);
    return t;
}
/// How much of a printed word is there. The places go from 0 to 1.
float Mark(float2 uv, float row) { return all(uv > 0) && all(uv < 1) ? Marks.Sample(Fine, float2(uv.x, (row + clamp(uv.y, 0.02, 0.98)) / 8)).r : 0; }
float Inside(float2 p, float2 low, float2 high, float soft) { float2 d = min(p - low, high - p); return saturate(min(d.x, d.y) / soft + 0.5); }

float4 ShowCase(C v) : SV_Target
{
    Case c = Cases[v.What.y];
    Surface s;
    s.normal = normalize(v.Normal); s.glow = 0; s.coat = 1; s.rough = 0.16; s.open = 1;
    bool held = c.More.w > 0.5;
    uint kind = (uint)c.Kind.x, part = (uint)c.Kind.y, side = v.What.x;
    float3 p = v.Own, h = c.Half.xyz, deep = c.Tint.rgb;
    float aa = max(length(fwidth(p)), 0.00004);
    // Its material, where nothing is printed on it.
    float3 plastic = kind == VHS ? deep : kind == CLAM ? float3(0.74, 0.73, 0.70) : kind == BLURAY ? float3(0.006, 0.085, 0.36) : float3(0.012, 0.012, 0.014);
    s.colour = plastic; s.rough = kind == VHS ? 0.24 : 0.30;
    // Where the picture is on the front, and what the frame around it leaves free.
    float2 low = -h.xy, high = h.xy;
    if (kind == VHS) high.y = low.y + 3 * h.x;
    else if (kind == CLAM) { low += float2(0.0055, 0.0085); high -= 0.0055; high.y = low.y + 1.5 * (high.x - low.x); }
    else if (kind == DVD) { low += 0.0034; high -= 0.0034; }
    else { low += 0.0032; high -= float2(0.0032, 0.0170); }
    float printed = 0;
    bool inner = part == 1 && side == 2 || part == 2 && side == 1; // The inside of one that is open.
    if (inner)
    {
        float2 q = part == 1 ? float2(-p.x, p.y) : p.xy;
        s.colour = kind == CLAM ? plastic : kind == BLURAY ? plastic * 0.8 : float3(0.030, 0.030, 0.034);
        float rim = 1 - Inside(q, -h.xy + 0.006, h.xy - 0.006, aa);
        if (part == 1 && kind != CLAM)
        {
            float leaf = Inside(q, -h.xy + float2(0.012, 0.012), h.xy - float2(0.010, 0.014), aa); // The booklet.
            s.colour = lerp(s.colour, lerp(deep, 0.75, 0.10), leaf); s.rough = lerp(0.35, 0.5, leaf);
        }
        if (part == 2 && kind != CLAM)
        {
            float r = length(q - float2(0.002, -0.006)), ring = abs(r - 0.0790);
            s.colour *= 1 - 0.5 * saturate((0.0790 - r) / aa + 0.5) + 1.2 * saturate((0.0012 - ring) / aa + 0.5);
            s.colour = lerp(s.colour, 0.10, saturate((0.0095 - r) / aa + 0.5) * (0.55 + 0.45 * step(0.5, frac(atan2(q.y + 0.006, q.x - 0.002) * 1.2732))));
        }
        if (part == 2 && kind == CLAM) { float well = Inside(q, -float2(0.066, 0.114), float2(0.066, 0.114), aa); s.colour *= 1 - 0.35 * well; }
        s.open *= lerp(0.80, 1, rim);
    }
    else if (side == 1) // Its front.
    {
        float2 uv = (p.xy - low) / (high - low);
        // A poster is half as high again as it is wide. What is too much of it is cut off at the top and at the bottom.
        uv = float2(uv.x, 0.5 - (uv.y - 0.5) * (high.y - low.y) / ((high.x - low.x) * 1.5));
        printed = kind == VHS ? step(p.y, high.y) : Inside(p.xy, low, high, aa);
        s.colour = lerp(s.colour, Art(c, uv, held), printed);
        if (kind == VHS)
        {
            float line_ = saturate((0.0007 - abs(p.y - high.y - 0.0012)) / aa + 0.5);
            s.colour = lerp(s.colour, float3(0.80, 0.42, 0.06), line_);
            s.colour = lerp(s.colour, Cream, (1 - printed) * Mark((p.xy - float2(-0.060, h.y - 0.0180)) / float2(0.120, 0.0150) * float2(1, -1) + float2(0, 1), 0));
        }
        else if (kind >= BLURAY) s.colour = lerp(s.colour, kind == UHD ? 0.75 : 0.85, (1 - printed) * Mark((p.xy - float2(-0.062, h.y - 0.0150)) / float2(0.124, 0.0155) * float2(1, -1) + float2(0, 1), kind == UHD ? 3 : 2));
    }
    else if (side == 2) // Its back.
    {
        float2 a = kind == VHS ? -h.xy : -h.xy + 0.0036, b = kind == VHS ? h.xy : h.xy - float2(0.0036, kind >= BLURAY ? 0.0170 : 0.0036), q = float2(-p.x, p.y), uv = (q - a) / (b - a);
        printed = Inside(q, a, b, aa);
        s.colour = lerp(s.colour, held ? HeldBack.Sample(Fine, float2(uv.x, 1 - uv.y)).rgb : deep * 0.8, printed);
    }
    else if (side == 3) // The side with its name.
    {
        float2 a = float2(-h.z, -h.y) + (kind == VHS ? 0 : float2(0.0022, 0.0036)), b = -a, q = float2(p.z, p.y);
        if (kind >= BLURAY) b.y -= 0.0134;
        printed = Inside(q, a, b, aa);
        float2 uv = (q - a) / (b - a);
        s.colour = lerp(s.colour, held ? HeldSpine.Sample(Fine, float2(uv.x, 1 - uv.y)).rgb : deep * 0.9, printed);
    }
    else if (kind != VHS) // Where it opens.
    {
        float z = p.z + (part == 1 ? -h.z : part == 2 ? h.z : 0);
        s.colour *= part == 0 ? 1 - 0.75 * saturate((0.0005 - abs(z)) / aa + 0.5) : 1;
        if (kind == BLURAY) s.colour *= 1.3;
    }
    else if (side == 6) { float edge = 1 - Inside(p.xz, -h.xz + 0.0022, h.xz - 0.0022, aa); s.colour = lerp(float3(0.014, 0.014, 0.016), deep, edge); s.open = lerp(0.6, 1, edge); } // The cassette is seen from below.

    if (kind == VHS)
    {
        // Cardboard that many hands have held: the print is worn off at its edges, and most at its corners.
        float3 d = h - abs(p);
        float2 e = side <= 2 ? d.xy : side <= 4 ? d.zy : d.xz;
        float near = min(e.x, e.y), corner = length(max(0.012 - e, 0)) / 0.012;
        float grain = Noise(p.xy * 900 + p.z * 700 + c.Kind.z * 31) * 0.6 + Noise(p.yx * 260 + p.z * 210 + c.Kind.z * 17) * 0.5;
        float worn = saturate((0.0016 + 0.0016 * corner - near) / 0.0016) * smoothstep(0.52, 0.80, grain + 0.18 * corner) * saturate(1.6 - aa * 900);
        s.colour = lerp(s.colour, float3(0.62, 0.58, 0.51), worn * 0.8);
        s.rough = lerp(s.rough, 0.8, worn);
        printed = 0.35;
    }
    else if (!inner && printed > 0 && side <= 3)
    {
        // A sheet of paper behind clear film, which lies a little deeper than its frame.
        s.rough = lerp(s.rough, 0.045, printed);
        s.colour *= 1 - 0.45 * printed * (1 - Inside(side == 3 ? p.zy : p.xy, side == 3 ? float2(-h.z, -h.y) + 0.0040 : low + 0.0011, side == 3 ? float2(h.z, h.y) - 0.0040 : high - 0.0011, 0.0011));
    }
    // Nothing is quite flat, so that the lamps bend in it.
    float2 wave = float2(Noise(p.xy * float2(44, 17) + c.Kind.z * 3.1), Noise(p.xy * float2(25, 34) + c.Kind.z * 5.7 + 40)) - 0.5;
    if (side <= 3) s.normal = normalize(s.normal + (wave.x * c.X.xyz + wave.y * c.Y.xyz) * lerp(0.012, 0.034, printed));
    // The board above keeps light from the upper part and from what is further back.
    float shelf = c.More.y;
    s.open *= lerp(1, lerp(0.95, 0.60, smoothstep(0.35, 1.05, p.y / 0.24 + 0.5)), shelf);
    float3 l = Lit(v.At, s);
    float picked = c.More.z;
    l += s.colour * (Spotted(v.At, s.normal) + picked * float3(1.0, 0.94, 0.82) * 0.42);
    if (held) l = lerp(l, s.colour * (0.70 + 0.30 * saturate(dot(s.normal, normalize(Eye.xyz - v.At)))) * 1.02 + (l - s.colour * Around(v.At, s.normal) * s.open) * 0.42, saturate(c.Kind.w));
    else l *= 1 - Mood.x;
    return float4(Shown(l), 1);
}

// ---- Light around the neon ----

struct G { float4 Pos : SV_Position; float2 Uv : TEXCOORD0; nointerpolation float3 Colour : TEXCOORD1; };
G PlaceGlow(uint corner : SV_VertexID, uint id : SV_InstanceID)
{
    Case c = Cases[First + id];
    float2 q = float2(corner & 1, corner >> 1) * 2 - 1;
    G o;
    o.Pos = mul(float4(c.X.xyz + c.Y.xyz * q.x + c.Z.xyz * q.y, 1), ViewProj);
    o.Uv = q; o.Colour = c.Tint.rgb * (1 - Mood.x);
    return o;
}
float4 ShowGlow(G v) : SV_Target { float d = saturate(1 - dot(v.Uv, v.Uv)); return float4(v.Colour * d * d, 0); }
/// The shadow of a box on its board: strong right under it, and gone a little further on.
float4 ShowShade(G v) : SV_Target { float2 d = smoothstep(1, 0.55, abs(v.Uv)); return float4(0, 0, 0, d.x * d.y * v.Colour.r); }

// ---- The whole picture, and words over it ----

cbuffer PanelValues : register(b2) { float4 Where, From, Tint, Shape; };
struct P { float4 Pos : SV_Position; float2 Uv : TEXCOORD0; float2 At : TEXCOORD1; };
P PlaceWhole(uint i : SV_VertexID) { P o; float2 q = float2((i << 1) & 2, i & 2); o.Pos = float4(q * float2(2, -2) + float2(-1, 1), 0, 1); o.Uv = q; o.At = q; return o; }
float4 ShowWhole(P v) : SV_Target
{
    float3 c = Scene.SampleLevel(Smooth, v.Uv, 0).rgb;
    float2 q = v.Uv - 0.5;
    c *= (1 - 0.55 * dot(q, q)) * Mood.z;
    c += (Ign(v.Pos.xy) - 0.5) / 255 * 0.7 * c; // Dark parts without steps.
    return float4(c, 1);
}
P PlacePanel(uint i : SV_VertexID)
{
    P o;
    float2 q = float2(i & 1, i >> 1);
    float2 dot_ = Where.xy + q * Where.zw;
    o.Pos = float4(dot_ * Size.zw * float2(2, -2) + float2(-1, 1), 0, 1);
    o.Uv = lerp(From.xy, From.zw, q); o.At = q * Where.zw;
    return o;
}
float4 ShowPanel(P v) : SV_Target
{
    if (Shape.x < 0.5) return Panel.Sample(Smooth, v.Uv) * Tint.a;
    if (Shape.x < 1.5) { float a = Tint.a * smoothstep(0, 1, v.Uv.y); return float4(Tint.rgb * a, a); } // Dark from below.
    float2 half_ = Where.zw / 2, d = abs(v.At - half_) - half_ + Shape.y;
    float far = length(max(d, 0)) + min(max(d.x, d.y), 0) - Shape.y, a2 = saturate(0.5 - far) * Tint.a;
    return float4(Tint.rgb * a2, a2);
}
