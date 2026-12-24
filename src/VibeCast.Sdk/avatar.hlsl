// Draws a character: plush or polished pieces in soft light, with a face that is drawn on the head.
cbuffer Scene : register(b0)
{
    row_major float4x4 view;    // From its world to the picture.
    float4 eye;                 // Where it is looked at from. w: how bright all of it is.
    float4 lamp;                // The light of the screen it watches: from where, and how strong.
    float4 lampColour;
    float4 headAt;              // For the shadow of the head on what is under it. w: its size.
    float4 eyes, gaze, brows, mouth;
    float4 faceEyes, faceMouth; // x, y, w, h of the eyes; y and width of the mouth, x and y of the cheeks.
    float4 inkEyes, irisMouth;  // The colours, and in w the manner of the eyes and of the mouth.
    float4 bones[48 * 3];
};
cbuffer Piece : register(b1)
{
    float4 coats[5];            // In linear light.
    float4 surface;             // Gloss, whether the face is on it, glow, how solid.
};

// What lies in front of the characters, and lets nothing of them through.
cbuffer Front : register(b2)
{
    float4 shapes[64];          // The middle and half the size of each in pixels, and then the radius of its corners.
    float4 how;                 // How many, how far they are there, how much darker the rest is, and how much of it is left.
};
float4 Across(uint n : SV_VertexID) : SV_Position { return float4(n == 2 ? 3 : -1, n == 1 ? 3 : -1, 0.5, 1); } // Clockwise, or it is taken for its own back.
float4 Before(float4 at : SV_Position) : SV_Target
{
    float open = 0;
    for (uint i = 0; i < (uint)how.x; i++)
    {
        float r = shapes[i * 2 + 1].x;
        float2 q = abs(at.xy - shapes[i * 2].xy) - shapes[i * 2].zw + r;
        open = max(open, saturate(0.5 - (length(max(q, 0)) + min(max(q.x, q.y), 0) - r)));
    }
    float left = (1 - open * how.y) * how.w;
    return float4((1 - left * how.z).xxx, 1 - left);
}

// A small picture that lies over them, such as a name.
Texture2D<float4> tag : register(t0);
cbuffer Tag : register(b3) { float4 spot; } // Where it begins in pixels, and how solid it is.
float4 Name(float4 at : SV_Position) : SV_Target { return tag.Load(int3(at.xy - spot.xy, 0)) * spot.z; }

struct Corner { float3 at : POSITION; float3 normal : NORMAL; uint4 bones : BONES; float4 paint : PAINT; };
struct Spot { float4 at : SV_Position; float3 world : WORLD; float3 normal : NORMAL; float4 paint : PAINT; float3 own : OWN; float3 facing : FACING; float open : OPEN; };

float3 follow(float4 p, uint b) { return float3(dot(p, bones[b * 3]), dot(p, bones[b * 3 + 1]), dot(p, bones[b * 3 + 2])); }

Spot Place(Corner c)
{
    Spot s;
    float w = c.bones.z / 255.0;
    s.world = lerp(follow(float4(c.at, 1), c.bones.x), follow(float4(c.at, 1), c.bones.y), w);
    s.normal = lerp(follow(float4(c.normal, 0), c.bones.x), follow(float4(c.normal, 0), c.bones.y), w);
    s.at = mul(float4(s.world, 1), view);
    s.paint = c.paint;
    s.own = c.at;
    s.facing = c.normal;
    s.open = c.bones.w / 255.0;
    return s;
}

float hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float noise(float3 p)
{
    float3 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(lerp(hash(i), hash(i + float3(1, 0, 0)), f.x), lerp(hash(i + float3(0, 1, 0)), hash(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(hash(i + float3(0, 0, 1)), hash(i + float3(1, 0, 1)), f.x), lerp(hash(i + float3(0, 1, 1)), hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

float ellipse(float2 p, float2 r) { float k = length(p / r); return (k - 1) * min(r.x, r.y); }
float edge(float d, float w) { return saturate(0.5 - d / w); }
float segment(float2 p, float2 a, float2 b) { float2 e = b - a, q = p - a; return length(q - e * saturate(dot(q, e) / dot(e, e))); }
float heart(float2 p)
{
    p.x = abs(p.x); p.y += 0.55; // About 1 high.
    p *= 0.95;
    if (p.y + p.x > 1) return length(p - float2(0.25, 0.75)) - 0.35355;
    float a = 0.5 * max(p.x + p.y, 0);
    float2 q = p - float2(0, 1), r = p - a;
    return sqrt(min(dot(q, q), dot(r, r))) * sign(p.x - p.y);
}
float star(float2 p)
{
    const float2 k1 = float2(0.809016994, -0.587785252), k2 = float2(-k1.x, k1.y);
    p.x = abs(p.x);
    p -= 2 * max(dot(k1, p), 0) * k1;
    p -= 2 * max(dot(k2, p), 0) * k2;
    p.x = abs(p.x);
    p.y -= 1;
    float2 ba = 0.5 * float2(-k1.y, k1.x) - float2(0, 1);
    float h = clamp(dot(p, ba) / dot(ba, ba), 0, 1);
    return length(p - ba * h) * sign(p.y * ba.x - p.x * ba.y);
}

struct Paint { float3 colour; float gloss, glow; };
void lay(inout Paint p, float3 colour, float gloss, float glow, float there) { p.colour = lerp(p.colour, colour, there); p.gloss = lerp(p.gloss, gloss, there); p.glow = lerp(p.glow, glow, there); }

// One eye. q is seen from its middle, and "outer" is 1 or -1 towards the ear.
void drawEye(inout Paint p, float2 q, float2 r, float shape, float open, float outer, float w, float there)
{
    float3 ink = inkEyes.rgb;
    float kind = inkEyes.w;
    r *= gaze.z;
    float lift = 0.06 * gaze.z;
    if (shape < 0.5)
    {
        float o = max(open, 0.06);
        float2 look = gaze.xy * r * float2(0.22, 0.20);
        if (kind == 2) // A large white eye with a dark middle, such as that of an owl.
        {
            float d = ellipse(q, float2(r.x, r.y * o));
            lay(p, float3(0.08, 0.05, 0.05), 0.4, 0, edge(d - 0.018, w) * there);
            lay(p, irisMouth.rgb, 0.16, 0, edge(d, w) * there);
            float pupil = max(d, ellipse(q - look * 1.4, r * 0.56));
            lay(p, float3(0.012, 0.010, 0.014), 0.16, 0, edge(pupil, w) * there);
            lay(p, 1, 0.16, 0.6, edge(max(d, ellipse(q - look * 1.2 - r * float2(-0.20, 0.26), r * 0.20)), w) * there);
            lay(p, 1, 0.16, 0.4, edge(max(d, ellipse(q - look * 1.2 - r * float2(0.20, -0.20), r * 0.09)), w) * there);
        }
        else if (kind == 3) // Two lights on a screen.
        {
            q -= look * 1.6;
            float2 b = abs(q) - float2(r.x, r.y * o) + 0.05;
            float d = length(max(b, 0)) + min(max(b.x, b.y), 0) - 0.05;
            lay(p, ink, 0, 1.5, edge(d, w) * there);
            p.glow += 0.35 * saturate(1 - d / 0.12) * there; p.colour += ink * 0.25 * saturate(1 - d / 0.14) * there;
        }
        else if (kind == 4) // The long ones of somebody from far away.
        {
            float s = 0.42 * outer, c = 0.907;
            float2 t = float2(q.x * c + q.y * s, -q.x * s + q.y * c);
            float d = ellipse(t, float2(r.x * 0.86, r.y * o));
            lay(p, float3(0.010, 0.012, 0.020), 0.16, 0, edge(d, w) * there);
            lay(p, float3(0.05, 0.16, 0.16), 0.16, 0, edge(max(d, -ellipse(t - float2(0, r.y * 0.25), float2(r.x * 0.9, r.y))), 0.06) * there);
            lay(p, 1, 0.16, 0.7, edge(max(d, ellipse(q - look - r * float2(-0.22, 0.34), r * float2(0.24, 0.20))), w) * there);
            lay(p, 1, 0.16, 0.4, edge(max(d, ellipse(q - look - r * float2(0.22, -0.30), r * 0.10)), w) * there);
        }
        else
        {
            q -= look * 0.8;
            float d = ellipse(q, float2(r.x, r.y * o));
            if (kind == 1) lay(p, float3(0.96, 0.95, 0.94), 0.16, 0, edge(d - 0.030, w) * there * saturate(open * 3 - 0.4));
            lay(p, ink, 0.16, 0, edge(d, w) * there);
            // Lighter below, where the light falls through, and two bright spots that make it alive.
            lay(p, ink * 3.2 + float3(0.05, 0.02, 0.01), 0.16, 0, 0.75 * edge(max(d + 0.012, -ellipse(q - float2(0, r.y * 0.30), r * float2(1.05, 0.95))), 0.05) * there);
            float up = saturate(open * 2.5 - 1);
            lay(p, 1, 0.16, 0.7, edge(max(d, ellipse(q - r * float2(-0.26, 0.36) + gaze.xy * r * 0.1, r * float2(0.34, 0.30))), w) * there * up);
            lay(p, 1, 0.16, 0.45, edge(max(d, ellipse(q - r * float2(0.30, -0.36), r * 0.15)), w) * there * up);
        }
        return;
    }
    float2 e = max(r, 0.095);
    if (kind == 2 || kind == 4) e = 0.13;
    float3 line_ = ink;
    float own = kind == 3 ? 1.5 : 0;
    float grow = 0.55 + 0.45 * open;
    q /= grow;
    if (shape < 1.5) { float d = abs(length(q - float2(0, -e.y * 0.55)) - e.x * 1.15) - 0.026; lay(p, line_, 0.3, own, edge(max(d, -(q.y + e.y * 0.30)), w) * there); }
    else if (shape < 2.5)
    {
        float s = e.y * 1.55;
        float d = heart(q / s) * s;
        lay(p, float3(0.86, 0.035, 0.10), 0.16, 0.25, edge(d, w) * there);
        lay(p, 1, 0.16, 0.5, edge(ellipse(q - s * float2(-0.24, 0.20), s * float2(0.13, 0.10)), w) * there);
    }
    else if (shape < 3.5)
    {
        float s = e.y * 1.45;
        float d = star(q / s) * s - 0.012;
        lay(p, float3(1.0, 0.42, 0.02), 0.16, 0.55, edge(d, w) * there);
        lay(p, float3(1.0, 0.85, 0.35), 0.16, 0.7, edge(d + s * 0.24, 0.04) * there);
    }
    else if (shape < 4.5) { float d = abs(length(q - float2(0, e.y * 0.55)) - e.x * 1.15) - 0.022; lay(p, line_, 0.3, own, edge(max(d, q.y + e.y * 0.25), w) * there); }
    else { float x = q.x * outer; float d = min(segment(float2(x, q.y), float2(-e.x * 0.75, 0), float2(e.x * 0.8, e.y * 0.55)), segment(float2(x, q.y), float2(-e.x * 0.75, 0), float2(e.x * 0.8, -e.y * 0.55))) - 0.025; lay(p, line_, 0.3, own, edge(d, w) * there); }
}

void drawFace(inout Paint p, float3 at, float3 facing)
{
    float there = smoothstep(0.02, 0.25, facing.z) * step(0, at.z);
    float2 q = at.xy;
    float w = max(length(fwidth(q)) * 1.1, 0.004); // Asked for before anything is left out, or the graphics card can't tell.
    if (there <= 0) return;
    float side = q.x >= 0 ? 1 : -1;
    float2 m = float2(abs(q.x), q.y);

    float lights = irisMouth.w == 3 ? 1 : 0;
    float3 blush = lights ? inkEyes.rgb : float3(0.95, 0.20, 0.26);
    p.colour = lerp(p.colour, blush, brows.w * 0.55 * there * smoothstep(1, 0.1, length((m - faceMouth.zw) / float2(0.135, 0.085))));

    float2 middle = faceEyes.xy;
    bool a = side > 0;
    drawEye(p, float2(q.x - side * middle.x, q.y - middle.y), faceEyes.zw, a ? eyes.x : eyes.z, a ? eyes.y : eyes.w, side, w, there);

    // Brows, only while it feels something strongly.
    if (brows.z > 0.02)
    {
        float2 b = m - float2(middle.x, middle.y + faceEyes.w * gaze.z + 0.075 + brows.x * 0.07);
        b.y -= b.x * brows.y * 0.55;
        b.y += b.x * b.x * 2.2;
        float d = length(float2(max(abs(b.x) - 0.075, 0), b.y)) - 0.020;
        lay(p, lights ? inkEyes.rgb : inkEyes.rgb * 0.9, 0.2, lights * 1.5, edge(d, w) * there * saturate(brows.z * 1.4));
    }

    // Tears run down from the eyes.
    if (gaze.w > 0.02)
    {
        float2 t = m - float2(middle.x + faceEyes.z * 0.55, middle.y - faceEyes.w * 0.75);
        float run = frac(eye.w * 0.9 + (side > 0 ? 0.35 : 0));
        float2 drop = t - float2(0.05 * run, -0.42 * run);
        float d = ellipse(drop, float2(0.042, 0.060) * (1 - 0.3 * run));
        float pool = ellipse(t - float2(-0.02, 0.0), float2(0.085, 0.034));
        lay(p, float3(0.35, 0.72, 1.0), 1, 0.3, edge(min(d + step(0.92, run), pool), w) * there * gaze.w * 0.9);
        lay(p, 1, 1, 0.6, edge(ellipse(drop - float2(-0.012, 0.012), 0.012), w) * there * gaze.w);
    }

    float manner = irisMouth.w;
    if (manner == 2) return; // A beak is not drawn.
    float2 c = q - float2(0, faceMouth.x);
    float3 ink = lights ? inkEyes.rgb : inkEyes.rgb * 0.8;
    float half_ = faceMouth.y * mouth.z, open = mouth.y;
    float x = c.x / max(half_, 0.01);
    float inside = sqrt(saturate(1 - x * x));
    if (open > 0.06)
    {
        // A round mouth is open upwards too.
        float high = faceMouth.y * 1.25 * open + 0.02;
        float curve = mouth.x * faceMouth.y * 0.40 * (x * x - 0.5);
        float upper = curve + lerp(0.10, 0.85, mouth.w) * high * inside * (mouth.w > 0.5 ? 1 : 0.6);
        float lower = curve - high * inside * lerp(1.15, 0.85, mouth.w);
        float d = max(max(c.y - upper, lower - c.y) * 0.8, (abs(x) - 1) * half_);
        lay(p, ink, 0.2, lights * 1.5, edge(d - 0.020, w) * there);
        lay(p, lights ? inkEyes.rgb * 0.15 : float3(0.23, 0.012, 0.03), 0.3, 0, edge(d, w) * there);
        float tongue = max(d, ellipse(c - float2(0, lower + high * 0.10), float2(half_ * 0.62, high * 0.62)));
        if (!lights) lay(p, float3(0.92, 0.17, 0.22), 0.5, 0, edge(tongue, w) * there);
    }
    float shut = saturate(1 - open * 6);
    if (shut > 0)
    {
        float d;
        if (manner == 1)
        {
            // Two small bows that meet under the nose.
            float h = half_ * 0.5, s = max(0.25, mouth.x);
            float2 k = float2(abs(c.x) - h, c.y);
            d = mouth.x > 0 ? max(abs(length(k * float2(1, 1 / (0.6 + 0.5 * s))) - h) - 0.017, k.y) : abs(c.y - mouth.x * h * (x * x - 0.6)) - 0.017 + max(0, abs(x) - 1);
            d = min(d, max(segment(c, float2(0, 0), float2(0, 0.07)) - 0.013, 0));
        }
        else
        {
            float bow = mouth.x * half_ * 0.55;
            float t = clamp(c.x, -half_, half_);
            float y = bow * ((t * t) / (half_ * half_) - 0.6);
            d = length(float2(c.x - t, (c.y - y) * 0.9)) - 0.018;
        }
        lay(p, ink, 0.2, lights * 1.5, edge(d, w) * there * shut);
    }
}

float4 Show(Spot s) : SV_Target
{
    float3 n = normalize(s.normal), v = normalize(eye.xyz - s.world);
    Paint p;
    p.colour = coats[0].rgb; p.gloss = surface.x; p.glow = surface.z;
    float4 soft = max(fwidth(s.paint) * 1.1, 0.004);
    [unroll] for (int i = 0; i < 4; i++) p.colour = lerp(p.colour, coats[i + 1].rgb, edge(s.paint[i], soft[i]));
    float plush = 1 - saturate(p.gloss * 1.6);
    // The nap of the cloth, only as fine as the picture is.
    float fine = saturate(1.6 - length(fwidth(s.own)) * 60);
    float nap = (noise(s.own * 62) + noise(s.own * 121) - 1) * fine * plush;
    p.colour *= 1 + nap * 0.16;
    n = normalize(n + nap * 0.10);
    if (surface.y > 0.5) drawFace(p, s.own, normalize(s.facing));
    plush *= 1 - saturate(p.gloss * 1.6);

    float open = s.open * s.open;
    // The head keeps light from what is under it.
    float3 h = headAt.xyz - s.world;
    float far = length(h);
    float under = surface.y > 0.5 ? 0 : saturate(dot(n, h / far) * 0.6 + 0.4) * saturate(headAt.w * headAt.w / (far * far)) * step(s.world.y, headAt.y);
    open *= 1 - 0.62 * under;

    const float3 key = normalize(float3(-0.45, 0.80, 0.62));
    float lit = saturate((dot(n, key) + 0.35) / 1.35);
    float3 warm = lerp(float3(1.02, 0.80, 0.74), 1, smoothstep(0, 0.7, lit)); // Light goes a little way into plush.
    float3 light = 1.02 * lit * lit * warm * lerp(1, open, 0.55) * float3(1.0, 0.965, 0.92);
    light += lerp(float3(0.20, 0.17, 0.20), float3(0.40, 0.45, 0.56), n.y * 0.5 + 0.5) * open;
    float shine = saturate(dot(n, normalize(lamp.xyz)) * 0.75 + 0.25);
    light += lampColour.rgb * lamp.w * shine * shine * lerp(0.5, 1, open);
    float graze = 1 - saturate(dot(n, v));
    float3 colour = p.colour * light;
    // Fine hairs catch the light at the rim, and polish shows the lamps.
    colour += (p.colour * 0.55 + 0.05) * plush * pow(graze, 3) * (0.55 + 0.6 * saturate(n.y)) * lerp(0.4, 1, open);
    float3 half1 = normalize(key + v), half2 = normalize(normalize(float3(0.6, 0.35, 0.7)) + v);
    colour += p.gloss * (0.75 * pow(saturate(dot(n, half1)), 90) + 0.18 * pow(saturate(dot(n, half2)), 40) + 0.35 * pow(graze, 4)) * lerp(0.5, 1, open);
    colour = lerp(colour, p.colour * 1.15, saturate(p.glow)) + p.colour * max(0, p.glow - 1) * 0.6;
    colour = colour * (1 + colour * 0.10) / (1 + colour * 0.32); // Bright places stay in their colour.
    colour = pow(saturate(colour * 1.12), 1 / 2.2);
    return float4(colour, 1) * surface.w;
}
