// What the themes of the home page have in common. A theme is one file beside this one with a function Show, which gives the colour of a pixel.
cbuffer Moment : register(b0)
{
    float4 Size;    // Width, height, and what one pixel is of them.
    float4 Time;    // Seconds, hour of the day, season from 0 (spring) to 4, how much the page is out of the way.
    float4 Sun;     // Where it is, and its height in degrees.
    float4 Moon;    // Where it is, and its phase: 0.5 is full.
    float4 Bright, Second, Deep; // Of what is highlighted.
    float4 Weather; // Clouds, rain, snow, fog.
    float4 Wind;    // To the right, thunder, how far windmills have turned, how hard it blows.
    float4 Holiday;
    float4 Eye;     // Where a camera that moves is, and how near its lens brings everything.
    float4 Ahead;   // Where it looks, and how it leans.
    float4 Drift;   // How far clouds have gone, and where waves run to.
    float4 Rush;    // Where drops go as seen from the camera, as long as their distance, and how many came past.
};
Texture2D<float2> Chance : register(t0);
SamplerState Wrap : register(s0);
SamplerState Clamp : register(s1);

struct Point { float4 at : SV_Position; float2 uv : TEXCOORD; };

Point Corner(uint i : SV_VertexID)
{
    Point p;
    p.uv = float2((i << 1) & 2, i & 2);
    p.at = float4(p.uv * float2(2, -2) + float2(-1, 1), 0, 1);
    return p;
}

static const float PI = 3.14159265;

// ---- Chance ----

float hash1(float n) { return frac(sin(n * 127.1) * 43758.5453); }
float hash(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
float2 hash2(float2 p) { float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yzx + 33.33); return frac((q.xx + q.yz) * q.zy); }

/// Smooth chance from 0 to 1.
float noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return Chance.SampleLevel(Wrap, (i + f + 0.5) / 256, 0).x;
}
/// The same in space, with one look.
float noise(float3 p)
{
    float3 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    float2 r = Chance.SampleLevel(Wrap, (i.xy + float2(37, 17) * i.z + f.xy + 0.5) / 256, 0);
    return lerp(r.x, r.y, f.z);
}
static const float2x2 Askew = { 0.8, 0.6, -0.6, 0.8 };
float clouds(float2 p, int n)
{
    float s = 0, a = 0.5;
    for (int k = 0; k < n; k++) { s += a * noise(p); p = mul(Askew, p) * 2.03 + 7.1; a *= 0.5; }
    return s;
}
float clouds(float3 p, int n)
{
    float s = 0, a = 0.5;
    for (int k = 0; k < n; k++) { s += a * noise(p); p.xz = mul(Askew, p.xz); p = p * 2.03 + 7.1; a *= 0.5; }
    return s;
}

// ---- Shapes and colours ----

float2x2 turn(float a) { float s, c; sincos(a, s, c); return float2x2(c, -s, s, c); }
/// 1 inside of a shape and 0 outside, with an edge of one pixel. d is how far away its edge is, px what one pixel is.
float inside(float d, float px) { return saturate(0.5 - d / px); }
float box(float2 p, float2 b) { float2 d = abs(p) - b; return length(max(d, 0)) + min(max(d.x, d.y), 0); }
float seg(float2 p, float2 a, float2 b) { float2 q = p - a, r = b - a; return length(q - r * saturate(dot(q, r) / dot(r, r))); }
float3 rgb(uint c) { float3 v = float3((c >> 16) & 255, (c >> 8) & 255, c & 255) / 255.0; return v * v * (0.3 + 0.7 * v); } // To light.
float smin(float a, float b, float k) { float h = saturate(0.5 + 0.5 * (b - a) / k); return lerp(b, a, h) - k * h * (1 - h); }
/// Where the pixel is, with the height going from 0 at the top to 1, and the middle of the width at 0.
float2 place(float2 uv) { return float2((uv.x - 0.5) * Size.x * Size.w, uv.y); }

/// Light to what a screen shows. Bright things keep their colour, and a trace of noise hides the steps of dark skies.
float4 shown(float3 c, float2 at, float clear)
{
    c = max(c, 0);
    c = c * (1 + c * 0.12) / (1 + c * 0.42);
    c = sqrt(c / max(0.3 + 0.7 * sqrt(c), 1e-4)); // The way back of rgb().
    // While the page lies over it, bright places are dimmer, so that white words stay readable on them.
    c *= lerp(lerp(1, 0.68, smoothstep(0.22, 0.80, dot(c, float3(0.3, 0.59, 0.11)))), 1, clear);
    float n = frac(52.9829189 * frac(dot(at, float2(0.06711056, 0.00583715))));
    return float4(saturate(c + (n - 0.5) / 255), 1);
}
float4 shown(float3 c, float2 at) { return shown(c, at, Time.w); }

/// Small stars that twinkle. p is any plane, one star at most in each square of it.
float3 stars(float2 p, float many, float t)
{
    float2 i = floor(p), f = frac(p);
    float2 r = hash2(i);
    if (r.x > many) return 0;
    float2 at = 0.2 + 0.6 * hash2(i + 91.7);
    float size = 0.018 + 0.045 * r.y * r.y * r.y, e = length(f - at), px = max(fwidth(p.y), 1e-4);
    float w = max(size, px * 0.75);
    float s = exp(-e * e / (w * w)) * (size / w) * (size / w);
    return s * (0.55 + 2.2 * r.y) * (0.75 + 0.25 * sin(t * (0.6 + 2.5 * r.y) + r.x * 900)) * lerp(float3(1, 0.82, 0.62), float3(0.7, 0.85, 1.2), hash(i + 5.3));
}

/// A star that falls, once in a while.
float3 falling(float2 p, float t, float px)
{
    float n = floor(t / 11), u = frac(t / 11) * 11;
    if (u > 1.1) return 0;
    float2 from = float2((hash1(n) - 0.5) * 1.5, 0.02 + 0.16 * hash1(n + 9)), way = normalize(float2(hash1(n + 3) > 0.5 ? 1 : -1, 0.34));
    float2 head = from + way * u * 0.62;
    float2 q = p - head;
    float along = -dot(q, way), off = abs(dot(q, float2(-way.y, way.x)));
    float tail = saturate(1 - along / 0.17) * step(0, along);
    return float3(0.85, 0.95, 1.2) * tail * tail * exp(-off * off / (px * px * 1.6)) * 1.6 * sin(PI * saturate(u / 1.1));
}

/// The face of the moon at p, which is 1 at its edge: its light, and how solid it is.
float2 moonface(float2 p, float phase, float px)
{
    float r = length(p);
    if (r > 1.2) return 0;
    float z = sqrt(saturate(1 - r * r));
    float a = phase * 2 * PI;
    float lit = smoothstep(-0.08, 0.16, dot(float3(p.x, -p.y, z), float3(sin(a), 0, -cos(a))));
    float seas = clouds(p * 2.1 + 3, 4);
    return float2(lerp(0.02, 1 - 0.38 * smoothstep(0.42, 0.62, seas), lit), inside(r - 1, px));
}
