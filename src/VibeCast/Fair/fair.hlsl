// Draws the packs and games of Discover, see FairPainter. All is made of a few shapes that many things share, and the surfaces are worked out here.
struct Thing
{
    float4 X, Y, Z;  // Where it is and how it is turned.
    float4 Tint;     // Its colour, and how much it glows.
    float4 Size;     // Half of its size, and how round its edges are.
    float4 More;     // The surface, the slot of its picture or -1, how rare it is, and how much of the picture is there.
    float4 Extra;
};
StructuredBuffer<Thing> Things : register(t0);
Texture2DArray Pictures : register(t1);
Texture2D Shadow : register(t2);
Texture2D Scene : register(t3);
Texture2D Soft : register(t4);
SamplerState Smooth : register(s0);
SamplerState Fine : register(s1);
SamplerComparisonState Dark : register(s2);

cbuffer Frame : register(b0)
{
    float4x4 See, Lit;
    float4 Eye;            // And the time.
    float4 Screen;         // Its size, and one through that.
    float4 Key, KeyTint;   // Where the main light comes from, and its colour.
    float4 LampA, TintA;   // Two lamps: place and reach, colour and strength.
    float4 LampB, TintB;
    float4 Low, High;      // The colours of the room, and how many lights are out of focus behind everything.
    float4 Show;           // How bright, how much light spreads, a flash, and how dark the edges are.
};
cbuffer Draw : register(b1) { uint First; uint Step; float2 Texel; };

static const float Pi = 3.14159265;
float hash(float2 p) { float3 q = frac(float3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
float noise(float2 p)
{
    float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
    return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
}
float fbm(float2 p) { return noise(p) * 0.55 + noise(p * 2.03 + 7) * 0.28 + noise(p * 4.1 + 19) * 0.17; }
float3 spectrum(float t) { return saturate(0.5 + 0.5 * cos(2 * Pi * (t + float3(0, 0.33, 0.67)))); }

static const float3 Rare[5] = { float3(0.52, 0.56, 0.62), float3(0.16, 0.72, 0.36), float3(0.12, 0.42, 1.0), float3(0.62, 0.18, 1.0), float3(1.0, 0.62, 0.10) };

// The light of the room at a place of the picture.
float3 room(float2 p)
{
    float3 c = lerp(High.rgb, Low.rgb, smoothstep(-0.5, 0.55, p.y + 0.10 * length(p))) * (1 - 0.35 * dot(p, p));
    return c + High.rgb * 0.8 * exp(-dot(p - float2(0, -0.05), p - float2(0, -0.05)) * 5);
}

// ---- Shapes ----

struct Corner { float3 At : POSITION; float3 Normal : NORMAL; float4 Side : TEXCOORD0; };
struct Dot
{
    float4 Place : SV_Position;
    float3 At : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float3 Own : TEXCOORD2;    // In its own shape, from -1 to 1.
    float3 Flat : TEXCOORD3;   // Its own normal.
    nointerpolation uint Id : TEXCOORD4;
};

float2 tornLine(float x) { return float2(0.80 + 0.016 * (noise(float2(x * 9, 3)) - 0.5) + 0.010 * (noise(float2(x * 37, 5)) - 0.5), 0); }

void Shape(Corner v, Thing t, out float3 p, out float3 n, out float3 own)
{
    // Side.w says what kind of shape: 0 a box with round edges, 1 scaled as it is, 2 a card, 3 a pack, 4 a piece of a wheel.
    p = v.At; n = v.Normal; own = v.At;
    if (v.Side.w < 0.5) { p = v.Side.xyz * (t.Size.xyz - t.Size.w) + v.Normal * t.Size.w; own = p / max(t.Size.xyz, 1e-4); }
    else if (v.Side.w < 1.5) { p = v.At * t.Size.xyz; n = normalize(v.Normal / max(t.Size.xyz, 1e-4)); }
    else if (v.Side.w < 2.5)
    {
        p = v.At * t.Size.xyz;
        float b = t.Extra.x;
        p.z += b * v.At.x * v.At.x * t.Size.x + b * 0.35 * v.At.y * v.At.y * t.Size.y;
        n = normalize(n + float3(-2 * b * v.At.x, -0.7 * b * v.At.y, 0) * n.z);
    }
    else if (v.Side.w < 3.5)
    {
        // A cushion of foil, flat where it is pressed together at the top and at the bottom.
        float2 u = v.At.xy;
        float full = saturate((0.86 - abs(u.y)) / 0.42), side = saturate((1 - abs(u.x)) / 0.55);
        float puff = sqrt(sin(full * Pi / 2)) * pow(sin(side * Pi / 2), 0.7) * t.Extra.w;
        float wrinkle = (fbm(u * float2(3.1, 4.2) + v.Side.x * 11) - 0.5) * 0.10 * (0.35 + full) * (1 + t.Extra.z * 1.6);
        p = float3(u * t.Size.xy, v.Side.x * (0.004 + puff * t.Size.z) + wrinkle * t.Size.z * 2);
        own = float3(u, v.Side.x);
        float3 e = float3(0.012, 0, 0);
        n = float3(0, 0, v.Side.x);
        n.xy = -u * float2(pow(abs(u.x), 3) * 0.95, pow(saturate(abs(u.y) - 0.35) / 0.65, 2) * (abs(u.y) < 0.86 ? 0.8 : 0.15)) * t.Extra.w;
        n = normalize(n);
        // What is torn off curls up towards whoever tears.
        if (t.Extra.y > 0.5 && t.Extra.y < 1.5)
        {
            float front = t.Extra.x * 2 - 1, s = (front - u.x) * t.Size.x, r = 0.17 * t.Size.x * 2;
            if (s > 0)
            {
                float a = min(s / r, 4.4), rest = s - a * r, spin = r * (1 + 0.05 * a);
                p.x = front * t.Size.x - spin * sin(a) - rest * cos(a);
                p.z += spin * (1 - cos(a)) + rest * sin(a);
                p.y += s * 0.16;
                n = float3(n.x * cos(a) + n.z * sin(a), n.y, -n.x * sin(a) + n.z * cos(a));
            }
        }
        else p.z += t.Extra.y < 0.5 ? v.Side.x * 0.09 * t.Size.x * smoothstep(0.35, 0.8, u.y) * saturate((t.Extra.x * 2 - 1 - u.x) * 2) : 0;
    }
    else
    {
        // At is from -1 to 1 along the angle, from 0 to 1 outwards, and front or back.
        float a = v.At.x * t.Size.x, r = lerp(t.Size.y * 0.16, t.Size.y, v.At.y), s, c;
        sincos(a, s, c);
        p = float3(s * r, c * r, v.At.z * t.Size.z);
        n = float3(c * v.Normal.x + s * v.Normal.y, -s * v.Normal.x + c * v.Normal.y, v.Normal.z);
        own = float3(v.At.x, v.At.y, v.At.z);
    }
}

Dot Place(Corner v, uint id : SV_InstanceID)
{
    Thing t = Things[First + id];
    float3 p, n, own; Shape(v, t, p, n, own);
    Dot o;
    o.At = float3(dot(t.X, float4(p, 1)), dot(t.Y, float4(p, 1)), dot(t.Z, float4(p, 1)));
    o.Normal = float3(dot(t.X.xyz, n), dot(t.Y.xyz, n), dot(t.Z.xyz, n));
    o.Place = mul(See, float4(o.At, 1));
    o.Own = own; o.Flat = n; o.Id = First + id;
    return o;
}
float4 Cast(Corner v, uint id : SV_InstanceID) : SV_Position
{
    Thing t = Things[First + id];
    float3 p, n, own; Shape(v, t, p, n, own);
    return mul(Lit, float4(dot(t.X, float4(p, 1)), dot(t.Y, float4(p, 1)), dot(t.Z, float4(p, 1)), 1));
}

// ---- Light ----

// The room as a shiny thing mirrors it: large soft lamps, and the colours of the place.
float3 Room(float3 d, float rough)
{
    float blur = 0.03 + rough * 0.55;
    float3 c = lerp(Low.rgb, High.rgb, smoothstep(-0.7, 0.9, d.y)) * 0.55;
    float above = smoothstep(0.55 - blur, 0.55 + blur, d.y) * smoothstep(-0.75 - blur, -0.2, d.z + 0.55);
    float2 q = d.xz / max(0.05, d.y + 0.35);
    c += KeyTint.rgb * 0.75 * above * smoothstep(1.0 + blur, 0.75 - blur * 0.5, abs(q.x)) * smoothstep(1.1 + blur, 0.8 - blur * 0.5, abs(q.y - 0.2));
    c += TintA.rgb * 1.4 * smoothstep(0.20 + blur, 0.05, abs(d.x + 0.82)) * smoothstep(0.75 + blur, 0.45, abs(d.y - 0.15)) * smoothstep(-0.5, 0.2, d.z);
    c += TintB.rgb * 1.4 * smoothstep(0.20 + blur, 0.05, abs(d.x - 0.82)) * smoothstep(0.75 + blur, 0.45, abs(d.y - 0.15)) * smoothstep(-0.5, 0.2, d.z);
    return c;
}

float Shaded(float3 at, float3 n)
{
    float4 p = mul(Lit, float4(at + n * 0.02, 1));
    p.xyz /= p.w;
    float2 uv = p.xy * float2(0.5, -0.5) + 0.5;
    if (any(abs(uv - 0.5) > 0.499) || p.z > 1) return 1;
    float s = 0, turn = hash(at.xy * 731 + at.z) * 6.28;
    [loop] for (int i = 0; i < 12; i++)
    {
        float a = turn + i * 2.39996, r = sqrt((i + 0.5) / 12) * 0.0034;
        s += Shadow.SampleCmpLevelZero(Dark, uv + float2(cos(a), sin(a)) * r, p.z - 0.0012);
    }
    return s / 12;
}

float Shine(float3 n, float3 h, float3 v, float3 l, float rough)
{
    float a = rough * rough, a2 = a * a, nh = saturate(dot(n, h)), nl = saturate(dot(n, l)), nv = saturate(dot(n, v)) + 1e-3;
    float d = nh * nh * (a2 - 1) + 1, k = (rough + 1) * (rough + 1) / 8;
    return a2 / (Pi * d * d) / (4 * (nl * (1 - k) + k) * (nv * (1 - k) + k)) * nl;
}

float3 Light(float3 at, float3 n, float3 v, float3 base, float rough, float metal, float coat)
{
    float3 f0 = lerp(0.04, base, metal), body = base * (1 - metal);
    float3 l = normalize(Key.xyz - at);
    float shade = Shaded(at, n);
    float nl = saturate(dot(n, l));
    float3 h = normalize(l + v);
    float3 fr = f0 + (1 - f0) * pow(1 - saturate(dot(h, v)), 5);
    float3 c = (body / Pi * nl + fr * min(Shine(n, h, v, l, rough), 12) + coat * 0.05 * min(Shine(n, h, v, l, 0.12), 30)) * KeyTint.rgb * Key.w * shade;
    float4 at4[2] = { LampA, LampB }; float4 tint[2] = { TintA, TintB };
    [unroll] for (int i = 0; i < 2; i++)
    {
        float3 to = at4[i].xyz - at; float d2 = dot(to, to); float3 li = to / sqrt(d2);
        float fall = tint[i].w / (1 + d2 / (at4[i].w * at4[i].w));
        float3 hi = normalize(li + v);
        c += (body / Pi * saturate(dot(n, li) * 0.8 + 0.2) + f0 * min(Shine(n, hi, v, li, rough), 8)) * tint[i].rgb * fall;
    }
    float3 around = lerp(Low.rgb * 0.7, High.rgb, n.y * 0.5 + 0.5) * 0.75 + KeyTint.rgb * 0.13 * saturate(n.y * 0.6 + 0.4);
    c += body * around * (0.55 + 0.45 * shade);
    float3 r = reflect(-v, n);
    float edge = pow(1 - saturate(dot(n, v)), 5);
    float3 mirror = Room(r, rough);
    c += mirror * (f0 + (max(1 - rough, f0) - f0) * edge) * lerp(1, 0.6, rough);
    c += Room(r, 0.04) * coat * (0.04 + 0.7 * edge);
    return c;
}

// ---- Surfaces ----

float3 bump(float2 p, float much)
{
    float e = 0.012, m = fbm(p);
    return float3(m - fbm(p + float2(e, 0)), m - fbm(p + float2(0, e)), 0) / e * much;
}

float3 Turned(Thing t, float3 n) { return normalize(float3(dot(t.X.xyz, n), dot(t.Y.xyz, n), dot(t.Z.xyz, n))); }

// A foil that breaks the light into colours, with small stars in it.
float3 Holo(float2 uv, float3 r, float kind)
{
    float t = r.x * 1.3 + r.y * 0.9;
    float3 wave = spectrum(uv.x * 0.9 + uv.y * 0.6 + t * 1.6);
    float bands = 0.5 + 0.5 * sin((uv.x - uv.y * 0.7) * 16 + t * 15);
    float2 cell = uv * float2(26, 39), i = floor(cell), f = frac(cell) - 0.5;
    float h = hash(i + 3), star = saturate(1 - length(f) * 2.6) * pow(saturate(sin(h * 40 + t * 17)), 12) * step(0.55, h);
    return wave * (0.10 + 0.38 * bands * bands) + star * (kind > 3.5 ? float3(3.2, 2.5, 1.2) : 2.4 * wave + 0.6);
}

float4 Show_(Dot i, bool front)
{
    Thing t = Things[i.Id];
    float3 v = normalize(Eye.xyz - i.At), n = normalize(i.Normal), base = t.Tint.rgb;
    float rough = 0.36, metal = 0, coat = 0.4, kind = t.More.x;
    float3 glow = base * t.Tint.w;
    if (kind > 0.5 && kind < 1.5) // Wood
    {
        float2 p = abs(i.Flat.y) > 0.6 ? i.Own.xz * t.Size.xz : i.Own.xy * t.Size.xy;
        if (t.Size.y > t.Size.x) p = p.yx;
        float plank = floor(p.y / 0.42), g = fbm(float2(p.x * 0.8 + plank * 7.3, p.y * 13)), ring = 0.5 + 0.5 * sin(g * 22 + p.y * 6);
        base *= (0.62 + 0.5 * g) * (0.84 + 0.16 * ring) * (0.9 + 0.2 * hash(float2(plank, 1))) * smoothstep(0, 0.025, abs(frac(p.y / 0.42) - 0.5) < 0.485 ? 1 : 0.004);
        { rough = 0.5; coat = 0.35; }
    }
    else if (kind > 1.5 && kind < 2.5) { rough = t.Extra.x > 0 ? t.Extra.x : 0.24; metal = 1; coat = 0; }
    else if (kind > 2.5 && kind < 3.5) // A card
    {
        int rare = (int)(t.More.z + 0.5);
        float2 uv = float2(i.Own.x, -i.Own.y) * 0.5 + 0.5, real = i.Own.xy * t.Size.xy;
        float edge = min(t.Size.x - abs(real.x), t.Size.y - abs(real.y)) / t.Size.x;
        float3 r = reflect(-v, n);
        if (abs(i.Flat.z) < 0.5) { base = rare > 3 ? float3(1, 0.75, 0.3) : 0.85; }
        else if (i.Flat.z > 0)
        {
            float3 metalTint = Rare[rare] * (0.65 + 0.7 * pow(0.5 + 0.5 * sin(i.Own.y * 3 + i.Own.x * 2 + r.x * 6), 2));
            float3 art = base * (0.35 + 0.35 * uv.y);
            if (t.More.y >= 0)
            {
                float2 q = saturate((uv - 0.5) / float2(0.93, 0.953) + 0.5);
                art = lerp(art, Pictures.Sample(Fine, float3(q, t.More.y)).rgb, t.More.w);
            }
            float inside = smoothstep(0.060, 0.070, edge);
            float line_ = smoothstep(0.012, 0, abs(edge - 0.066));
            float shine = rare >= 2 ? (rare - 1) * 0.30 : 0;
            base = lerp(metalTint, art, inside);
            metal = (1 - inside) * 0.85;
            rough = lerp(0.26, 0.42, inside);
            coat = 0.8;
            float3 holo = Holo(uv, r, t.More.z);
            glow += holo * shine * lerp(1, 0.45, inside) * (0.35 + dot(base, 0.4)) * t.Extra.z;
            glow += Rare[rare] * line_ * (0.15 + 0.35 * rare / 4.0) * t.Extra.z;
        }
        else
        {
            // Its back: a star in rings on dark blue.
            float2 q = i.Own.xy * float2(1, t.Size.y / t.Size.x);
            float a = atan2(q.y, q.x), d = length(q), rays = 0.5 + 0.5 * cos(a * 16);
            float star = smoothstep(0.02, 0, d - 0.42 * (0.62 + 0.38 * cos(a * 5 + Pi / 2)));
            float ring = smoothstep(0.02, 0, abs(d - 0.60) - 0.018) + smoothstep(0.012, 0, abs(d - 0.68) - 0.006);
            float lattice = smoothstep(0.06, 0.02, abs(frac((q.x + q.y) * 4) - 0.5)) + smoothstep(0.06, 0.02, abs(frac((q.x - q.y) * 4) - 0.5));
            float3 blue = lerp(float3(0.030, 0.022, 0.12), float3(0.12, 0.035, 0.26), saturate(0.5 + q.y * 0.35)) * (0.8 + 0.5 * rays * smoothstep(1.4, 0.4, d)) + lattice * 0.018 * smoothstep(0.7, 0.75, d);
            float gold = saturate(star + ring + smoothstep(0.012, 0, abs(edge - 0.075) - 0.008));
            base = lerp(blue, float3(0.95, 0.66, 0.26), gold);
            { metal = gold * 0.9; rough = lerp(0.4, 0.24, gold); coat = 0.7; }
            glow += Holo(uv, r, 1) * 0.05 * t.Extra.z;
        }
        glow *= 1;
        base *= 1 - t.Extra.w;
        glow *= 1 - t.Extra.w;
    }
    else if (kind > 3.5 && kind < 4.5) // The foil of a pack
    {
        float2 u = i.Own.xy, uv = float2(i.Own.z > 0 ? u.x : -u.x, -u.y) * 0.5 + 0.5;
        float torn = tornLine(u.x).x;
        if (t.Extra.y < 0.5 && u.y > torn && u.x < t.Extra.x * 2 - 1) discard;       // The body, where the strip is off.
        if (t.Extra.y < 0.5 && u.y > torn && t.Extra.x > 0) discard;                 // The rest of the strip is drawn by itself.
        if (t.Extra.y > 0.5 && t.Extra.y < 1.5 && u.y < torn) discard;
        if (abs(u.y) > 0.975 - 0.018 * abs(frac(u.x * 17) * 2 - 1)) discard;           // Cut with teeth.
        bool inner = !front;
        float press = smoothstep(0.855, 0.875, abs(u.y));
        float2 p = u * float2(1, 1.5) + i.Own.z * 5;
        float3 dents = bump(p * 3.2, 0.10 + 0.15 * t.Extra.z) + bump(p * 9 + 40, 0.035 + 0.05 * t.Extra.z);
        dents.y += press * 0.55 * cos(u.y * 260);
        // Folds run in from the pressed ends.
        dents.x += (1 - press) * smoothstep(0.35, 0.86, abs(u.y)) * 0.42 * (noise(float2(u.x * 24, sign(u.y) * 9)) - 0.5) * 2;
        n = Turned(t, normalize(float3(i.Flat.xy + dents.xy, i.Flat.z)));
        if (inner) n = -n;
        float4 art = i.Own.z > 0 && t.More.y >= 0 ? Pictures.Sample(Fine, float3(uv, t.More.y)) : float4(base, 0.35);
        art.rgb = lerp(base * (0.4 + 0.5 * uv.y), art.rgb, i.Own.z > 0 ? t.More.w : 0);
        float3 r = reflect(-v, n);
        if (inner) { art.rgb = 0.55; art.a = 0; }
        base = lerp(art.rgb, 0.75, press * 0.55);
        metal = lerp(0.88, 0.25, art.a);
        rough = lerp(0.20, 0.30, art.a);
        coat = 0.7;
        glow += Holo(uv * 1.3, r, 2) * lerp(0.42, 0.09, art.a) * (inner ? 0.3 : 1) * (0.5 + dot(Room(r, 0.2), 0.5));
        // Light comes out where it is open.
        float open = t.Extra.x > 0 ? saturate(t.Extra.x * 2 - 1 - u.x + 0.25) * smoothstep(0.17, 0, abs(u.y - torn)) : 0;
        glow += Rare[(int)(t.More.z + 0.5)] * open * open * t.Tint.w * 5;
        glow -= t.Tint.rgb * t.Tint.w;
    }
    else if (kind > 4.5 && kind < 5.5) return float4(base * (1 + t.Tint.w) + pow(saturate(dot(n, v)), 3) * t.Tint.w * 0.5, 1); // A lamp
    else if (kind > 5.5 && kind < 6.5) // Cloth with stripes
    {
        float s = frac(i.Own.x * t.Extra.x * 0.5 + 0.25), stripe = smoothstep(0.24, 0.26, s) * smoothstep(0.76, 0.74, s);
        base = lerp(base, float3(0.86, 0.80, 0.68), stripe);
        float fold = sin(i.Own.x * t.Extra.x * Pi * 2 + 0.7);
        n = Turned(t, normalize(i.Flat + float3(cos(i.Own.x * t.Extra.x * Pi * 2 + 0.7) * 0.28, 0, 0)));
        base *= (0.80 + 0.20 * fold) * lerp(1, 0.86 + 0.28 * noise(i.Own.xy * t.Size.xy * 90), 0.5);
        { rough = 0.85; coat = 0; }
    }
    else if (kind > 6.5 && kind < 7.5) // A balloon
    {
        float rim = pow(1 - saturate(dot(n, v)), 2);
        glow += base * (0.10 + 0.35 * rim) * (0.4 + dot(KeyTint.rgb, 0.12));
        { rough = 0.16; coat = 1; }
    }
    else if (kind > 7.5 && kind < 8.5) // Only a picture
    {
        float2 uv = float2(i.Own.x, -i.Own.y) * 0.5 + 0.5;
        if (t.More.y >= 0 && i.Flat.z > 0.5) { float4 art = Pictures.Sample(Fine, float3(uv, t.More.y)); base = lerp(base, art.rgb, art.a * t.More.w); glow += art.rgb * art.a * t.Extra.x * t.More.w; }
        { rough = 0.4; coat = 0.4; }
    }
    else if (kind > 8.5 && kind < 9.5) // A bottle, painted white with a band
    {
        float band = smoothstep(0.02, 0, abs(i.Own.y + 0.28) - 0.17), thin = smoothstep(0.012, 0, abs(abs(i.Own.y + 0.28) - 0.21) - 0.010);
        float worn = fbm(float2(atan2(i.Own.x, i.Own.z) * 2, i.Own.y * 3) + t.Extra.x);
        base = lerp(float3(0.86, 0.83, 0.76), t.Tint.rgb, saturate(band + thin)) * (0.86 + 0.2 * worn);
        { rough = 0.3; coat = 0.8; }
    }
    else if (kind > 9.5 && kind < 10.5) // A piece of the wheel
    {
        float3 r = reflect(-v, n);
        int rare = (int)(t.More.z + 0.5);
        float side = 1 - abs(i.Own.x), out_ = i.Own.y, radius = lerp(0.16, 1, out_);
        float gap = side * radius * t.Size.x;
        if (i.Flat.z > 0.5)
        {
            float a = i.Own.x * t.Size.x; float2 at = float2(sin(a), cos(a)) * radius;
            float w = 0.34; float2 q = float2(at.x / (w * 2) + 0.5, 0.5 - (at.y - 0.66) / (w * 3));
            float3 art = Rare[rare] * (0.35 + 0.4 * out_);
            if (t.More.y >= 0) art = lerp(art, Pictures.Sample(Fine, float3(saturate(q), t.More.y)).rgb, t.More.w * smoothstep(0.42, 0.52, radius) * smoothstep(0, 0.04, min(q.x, 1 - q.x) + 0.01));
            float trim = max(smoothstep(0.012, 0.008, gap), smoothstep(0.945, 0.955, radius));
            base = lerp(art, Rare[rare], trim);
            { metal = trim * 0.7; rough = lerp(0.35, 0.25, trim); }
            glow += Rare[rare] * (trim * 0.12 + t.Extra.x * (0.25 + 0.5 * trim));
            if (rare >= 2) glow += Holo(at, r, t.More.z) * 0.10 * (rare - 1);
        }
        coat = 0.8;
    }
    else if (kind > 11.5) // A ticket: thick paper with bitten corners, torn along little holes
    {
        float2 p = i.Own.xy * t.Size.xy, from = t.Size.xy - abs(p);
        if (length(from) < 0.105) discard;
        if (length(float2(from.x, (frac(p.y / 0.075 + 0.5) - 0.5) * 0.075)) < 0.019) discard;
        float stub = 0.5556 * t.Size.x;
        if (length(float2(p.x - stub, from.y)) < 0.055) discard;
        if (abs(i.Flat.z) < 0.5) base = float3(0.80, 0.72, 0.58);
        else if (i.Flat.z > 0)
        {
            // Its picture lies on its side, for all pictures are high.
            if (t.More.y >= 0) base = lerp(base * 0.5, Pictures.Sample(Fine, float3(0.5 - i.Own.y * 0.5, i.Own.x * 0.5 + 0.5, t.More.y)).rgb, t.More.w);
            else base *= 0.5;
        }
        else base = lerp(float3(0.80, 0.72, 0.58), base, 0.25);
        // Paper has a grain, and the gold on it shines.
        float2 q = p * 60;
        n = Turned(t, normalize(i.Flat + bump(q, 0.018)));
        float gold = i.Flat.z > 0.5 ? smoothstep(0.10, 0.22, base.r - base.b) * smoothstep(0.25, 0.5, base.r) * smoothstep(0.050, 0.044, abs(min(from.x, from.y) - 0.062)) : 0;
        metal = gold * 0.8;
        rough = lerp(0.52, 0.24, gold);
        coat = 0.22;
        base *= 1 - t.Extra.w;
    }
    else if (kind > 10.5) // The floor, which mirrors a little
    {
        float d = length(i.At.xz - Eye.xz);
        float g = noise(i.At.xz * 1.3) * 0.5 + noise(i.At.xz * 5) * 0.25;
        base *= 0.8 + 0.4 * g; { rough = 0.34 + 0.2 * g; coat = 0.3; }
        float3 c = Light(i.At, n, v, base, rough, 0, coat);
        return float4(lerp(c, room((i.Place.xy * Screen.zw - 0.5) * float2(Screen.x * Screen.w, 1)), smoothstep(5.5, 14.5, d)), 1);
    }
    return float4(Light(i.At, n, v, base, rough, metal, coat) + glow, 1);
}
float4 Paint(Dot i, bool front : SV_IsFrontFace) : SV_Target { return min(Show_(i, front), 60); }

// ---- What only glows ----

struct Spark { float4 Place : SV_Position; float2 At : TEXCOORD0; nointerpolation float4 Tint : TEXCOORD1; nointerpolation float2 Kind : TEXCOORD2; float Over : TEXCOORD3; };
Spark PlaceSpark(uint c : SV_VertexID, uint id : SV_InstanceID)
{
    Thing t = Things[First + id];
    float2 q = float2(c & 1, c >> 1) * 2 - 1;
    Spark o;
    float3 at = float3(t.X.w, t.Y.w, t.Z.w);
    // Towards the eye, turned by an angle, or lying in the world.
    float3 to = normalize(Eye.xyz - at), right = normalize(cross(float3(0, 1, 0), to)), up = cross(to, right);
    float s, k; sincos(t.Extra.y, s, k);
    float2 w = float2(q.x * t.Size.x, q.y * t.Size.y); w = float2(w.x * k - w.y * s, w.x * s + w.y * k);
    float3 p = t.Extra.z > 0.5 ? float3(dot(t.X, float4(q.x * t.Size.x, q.y * t.Size.y, 0, 1)), dot(t.Y, float4(q.x * t.Size.x, q.y * t.Size.y, 0, 1)), dot(t.Z, float4(q.x * t.Size.x, q.y * t.Size.y, 0, 1))) : at + right * w.x + up * w.y;
    o.Place = mul(See, float4(p, 1));
    o.At = q; o.Tint = t.Tint; o.Kind = t.Extra.xw;
    o.Over = (p.y - t.Size.z) / min(0.8, t.Size.y); // It fades out towards the floor, instead of being cut off there.
    return o;
}
float4 PaintSpark(Spark i) : SV_Target
{
    float d = length(i.At), a = 0;
    if (i.Kind.x < 0.5) a = pow(saturate(1 - d), 2.2);                                                   // A soft light
    else if (i.Kind.x < 1.5) { float2 q = abs(i.At); a = saturate(0.045 / (q.x * q.y * 12 + 0.03) - 0.07) * saturate(1 - d) + pow(saturate(1 - d * 3), 2); } // A star
    else if (i.Kind.x < 2.5) a = smoothstep(0.12, 0, abs(d - 0.84)) ;                                     // A ring
    else if (i.Kind.x < 3.5) { float n = atan2(i.At.y, i.At.x); a = pow(saturate(1 - d), 1.5) * pow(0.5 + 0.5 * noise(float2(n * 6 + 20, i.Kind.y)), 2) * 1.6 * (0.6 + 0.4 * sin(n * 9 + i.Kind.y)); } // Rays
    else if (i.Kind.x < 4.5) a = smoothstep(1, 0, abs(i.At.x)) * pow(saturate(0.5 - i.At.y * 0.5), 1.3) * smoothstep(-1, -0.86, i.At.y);   // Light that rises
    else { float r = abs(d - 0.62); a = smoothstep(0.045, 0.02, r) + smoothstep(0.09, 0.05, d) + smoothstep(0.03, 0.01, min(abs(i.At.x), abs(i.At.y))) * step(0.42, d) * step(d, 0.95); } // What one aims with
    return float4(i.Tint.rgb * i.Tint.w * a * smoothstep(0, 1, i.Over), 0);
}

// ---- Behind everything, and the whole picture ----

struct Whole { float4 Place : SV_Position; float2 At : TEXCOORD0; };
Whole PlaceWhole(uint c : SV_VertexID) { Whole o; o.At = float2((c << 1) & 2, c & 2); o.Place = float4(o.At * float2(2, -2) + float2(-1, 1), 1, 1); return o; }

float4 Behind(Whole i) : SV_Target
{
    float2 p = (i.At - 0.5) * float2(Screen.x * Screen.w, 1); float t = Eye.w;
    float3 c = room(p);
    // Lights of the fair, out of focus.
    [loop] for (int k = 0; k < (int)High.w; k++)
    {
        float4 h = float4(hash(float2(k, 1)), hash(float2(k, 2)), hash(float2(k, 3)), hash(float2(k, 4)));
        float2 at = float2((h.x * 2 - 1) * 1.05, h.y * 0.44 - 0.54) + 0.012 * float2(sin(t * 0.21 + h.z * 40), cos(t * 0.17 + h.w * 40)) - Eye.xy * 0.012 * (0.5 + h.z);
        float r = 0.018 + 0.05 * h.z * h.z, d = length(p - at);
        if (d > r * 1.2) continue;
        float ring = smoothstep(r, r * 0.90, d) * (0.55 + 0.45 * smoothstep(r * 0.55, r, d));
        c += lerp(lerp(TintA.rgb, TintB.rgb, step(0.5, h.w)), float3(1, 0.72, 0.36), step(0.62, h.x * 7.3 % 1)) * ring * (0.10 + 0.22 * h.w) * (0.75 + 0.25 * sin(t * (0.5 + h.z) + h.x * 30));
    }
    return float4(c, 1);
}

float4 Smaller(Whole i) : SV_Target
{
    float2 o = Texel;
    float3 a = Soft.SampleLevel(Smooth, i.At, 0).rgb * 4, b = 0;
    b += Soft.SampleLevel(Smooth, i.At + o * float2(-1, -1), 0).rgb + Soft.SampleLevel(Smooth, i.At + o * float2(1, -1), 0).rgb + Soft.SampleLevel(Smooth, i.At + o * float2(-1, 1), 0).rgb + Soft.SampleLevel(Smooth, i.At + o, 0).rgb;
    float3 c = (a + b) / 8;
    if (Step == 0) { float l = max(c.r, max(c.g, c.b)); c *= max(l - 1.0, 0.03 * l) / max(l, 1e-4); c = min(c, 12); }
    return float4(c, 1);
}
float4 Larger(Whole i) : SV_Target
{
    float2 o = Texel; float3 c = 0;
    [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++) c += Soft.SampleLevel(Smooth, i.At + o * float2(x, y), 0).rgb * (2 - abs(x)) * (2 - abs(y));
    return float4(c / 16, 1);
}

float3 Film(float3 x) { x *= 0.82; return saturate(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14)); }
float4 Finish(Whole i) : SV_Target
{
    float2 q = i.At - 0.5;
    float3 c = Scene.SampleLevel(Smooth, i.At, 0).rgb;
    c += Soft.SampleLevel(Smooth, i.At, 0).rgb * Show.y;
    c = c * Show.x + Show.z;
    c *= 1 - Show.w * smoothstep(0.25, 0.95, length(q * float2(1.05, 1.15)) * 1.25);
    c = pow(Film(c), 1 / 2.2);
    c += (hash(i.Place.xy + frac(Eye.w) * 61) - 0.5) / 255; // No steps in dark colours.
    return float4(c, 1);
}
