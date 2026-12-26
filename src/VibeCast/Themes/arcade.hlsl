// An arcade after closing time. Rows of machines play by themselves, tubes of light run along the ceiling, and the carpet glows as it did under black light.
// The hall is a real space that a ray of sight goes through. We walk along it slowly, and it never ends.

static const float Each = 0.92, Hall = 2.35, Roof = 3.05; // From one machine to the next, from the middle of the hall to its walls, and its height, in metres.
static const float3 Pink = float3(1.0, 0.10, 0.52), Cyan = float3(0.06, 0.72, 1.0), Gold = float3(1.0, 0.52, 0.10), Mint = float3(0.10, 1.0, 0.52), Violet = float3(0.42, 0.16, 1.0);

float3 hue(float n) { float k = frac(n * 0.618 + 0.11) * 5; return k < 1 ? Pink : k < 2 ? Cyan : k < 3 ? Gold : k < 4 ? Mint : Violet; }
float number(float z, float side) { return fmod(floor(z / Each + 0.5), 256) + (side > 0 ? 300 : 0); }

/// The machine at that place: how far away, and what: 1 its body, 2 the glass of its screen, 3 the sign above, 4 the board with sticks and buttons, 5 those themselves, 6 the coin door.
/// p.x is from the wall into the hall, y up, z along the wall with 0 in the middle of it.
float2 machine(float3 p)
{
    float z = abs(p.z);
    float slope = (p.y - 1.10) * 0.30; // The front leans back above the board.
    float sides = max(max(z - 0.36, 0.325 - z), max(-p.y, p.y - 1.93));
    float outline = p.y < 0.86 ? p.x - 0.74 + 0.10 * smoothstep(0.12, 0.0, p.y) : p.y < 1.04 ? p.x - 0.90 : p.y < 1.62 ? p.x - 0.80 + slope : p.x - 0.80 + smoothstep(1.80, 1.93, p.y) * 0.10;
    sides = max(sides, outline * 0.92);
    float inner = max(z - 0.335, max(p.y - 1.88, -p.y));
    float base = max(inner, max(p.x - 0.70, p.y - 0.90)), screen = max(inner, max((p.x - 0.66 + slope) * 0.95, abs(p.y - 1.33) - 0.33));
    float sign_ = max(inner, max(p.x - 0.745, abs(p.y - 1.765) - 0.105)), above = max(inner, max(p.x - 0.70, max(p.y - 1.90, 1.60 - p.y)));
    float3 b = p - float2(0.72, 0.965).xyy * float3(1, 1, 0); b.xy = mul(turn(0.20), b.xy); float board = max(max(z - 0.335, abs(b.x) - 0.165), abs(b.y) - 0.040) - 0.004;
    float2 r = float2(min(sides, min(base, above)) - 0.004, 1);
    if (screen < r.x) r = float2(screen, 2);
    if (sign_ < r.x) r = float2(sign_, 3);
    if (board < r.x) r = float2(board, 4);
    if (b.y < 0.30 && b.y > -0.1)
    {
        // Two sticks with a ball on them, and three buttons for each.
        float3 s = float3(b.x + 0.01, b.y, z - 0.225); float stick = min(max(length(s.xz) - 0.006, abs(s.y - 0.08) - 0.05), length(s - float3(0, 0.135, 0)) - 0.021);
        float3 k = float3(b.x - 0.02, b.y - 0.045, z - 0.085); k.z = abs(k.z) < 0.066 ? (frac(k.z / 0.044) - 0.5) * 0.044 : 1; float knob = max(length(k.xz) - 0.0150, abs(k.y) - 0.012);
        float all = min(stick, knob); if (all < r.x) r = float2(all, 5);
    }
    float door = max(abs(length(max(abs(float2(z, p.y - 0.45)) - float2(0.10, 0.13), 0)) - 0.012) - 0.006, abs(p.x - 0.705) - 0.008); if (door < r.x) r = float2(door, 6);
    return r;
}

float2 hall(float3 p)
{
    float side = p.x > 0 ? 1 : -1; float3 q = float3(Hall - abs(p.x), p.y, p.z - Each * floor(p.z / Each + 0.5));
    float2 r = machine(q - float3(0.05, 0, 0)); 
    // The one beside it can be nearer than the next step says.
    float room = min(min(p.y, Roof - p.y), Hall - abs(p.x)); if (room < r.x) r = float2(room, 0);
    if (p.y < 0.75) r.x = min(r.x, Each * 0.5 - abs(q.z) + 0.27); // A stool may stand before the next machine.
    // Tubes: two along the ceiling, and one over the machines on each wall.
    float tube = min(length(float2(abs(p.x) - 0.85, p.y - Roof + 0.10)), length(float2(Hall - abs(p.x) - 0.10, p.y - 2.32))) - 0.020; if (tube < r.x) r = float2(tube, 7);
    // Stools here and there.
    float n = number(p.z, side); if (hash1(n + 5) > 0.60) { float3 s = q - float3(1.32, 0, 0.0); float seat = max(length(s.xz) - 0.165, abs(s.y - 0.60) - 0.028) - 0.012, foot = min(max(length(s.xz) - 0.022, abs(s.y - 0.30) - 0.30), max(length(s.xz) - 0.17 + s.y * 0.5, s.y - 0.035)); float d = min(seat, foot); if (d < r.x) r = float2(d, seat < foot ? 8 : 9); }
    return r;
}

/// The game that a machine shows. u goes from 0 to 1, with 0 at the upper left.
float3 game(float2 u, float n, float t)
{
    float kind = fmod(n * 3 + floor(n / 7), 5); t += n * 7.7; float3 c = 0;
    float2 g = floor(u * float2(84, 96)) / float2(84, 96), p = g; // Large pixels.
    if (kind < 1)
    {
        // Ships in the stars: one below that fires, and others that come in a wave.
        [unroll] for (int k = 0; k < 2; k++) { float2 s = float2(p.x * 26, p.y * 30 - t * (3 + 4 * k)); if (hash(floor(s) + k * 9) > 0.965) c += 0.5 + 0.3 * k; }
        float2 a = float2(p.x * 7 + 0.7 * sin(t * 0.8), (p.y - 0.08) * 11), i = floor(a), f = abs(frac(a) - 0.5); if (i.y >= 0 && i.y < 4 && i.x >= 0 && i.x < 7 && hash(i + floor(t / 21)) > frac(t / 21) * 0.9) { float2 e = frac(a) - 0.5; float wing = max(f.x * 0.9 + e.y * (0.5 + 0.3 * step(0.5, frac(t * 1.5))), -e.y * 1.3 + f.x * 0.4) - 0.26; if (wing < 0) c = i.y < 1 ? Gold : i.y < 3 ? Cyan : Mint; if (length(e) < 0.10) c = 1; }
        float x = 0.5 + 0.34 * sin(t * 0.9) * cos(t * 0.37); float2 s2 = p - float2(x, 0.90); if (abs(s2.x) < 0.045 * smoothstep(-0.035, 0.03, s2.y) + 0.006 && abs(s2.y) < 0.032) c = float3(0.9, 0.95, 1); if (abs(s2.x) < 0.010 && s2.y > 0.032 && s2.y < 0.05 + 0.02 * frac(t * 9)) c = Gold;
        float y = 0.86 - frac(t * 1.4) * 0.8, xx = 0.5 + 0.34 * sin((t - frac(t * 1.4) / 1.4) * 0.9) * cos((t - frac(t * 1.4) / 1.4) * 0.37); if (abs(p.x - xx) < 0.007 && abs(p.y - y) < 0.025) c = float3(1, 1, 0.5);
    }
    else if (kind < 2)
    {
        // A race against the setting sun.
        float under = p.y - 0.46;
        if (under < 0) { c = lerp(float3(0.10, 0.02, 0.30), float3(1.0, 0.35, 0.25), pow(p.y / 0.46, 2)); if (length((p - float2(0.5, 0.38)) * float2(0.875, 1)) < 0.13 && (p.y < 0.36 || frac(p.y * 26) > 0.4)) c = float3(1.0, 0.85, 0.30); if (0.46 - p.y < 0.05 * noise(float2(p.x * 9 + t * 0.2, 3)) + 0.015) c = float3(0.10, 0.03, 0.22); }
        else { float z = 0.10 / (under + 0.012), x = (p.x - 0.5) * z * 6 - 0.10 * z * z * sin(t * 0.4), s = step(0.5, frac(z * 1.6 + t * 1.8)); c = abs(x) < 1 ? lerp(0.13, 0.17, s) : abs(x) < 1.16 ? lerp(float3(0.9, 0.1, 0.1), 0.9, s) : lerp(float3(0.05, 0.40, 0.16), float3(0.07, 0.52, 0.20), s); if (abs(x) < 0.03 && s > 0.5) c = 0.9; }
        float2 a = p - float2(0.5 + 0.14 * sin(t * 0.7), 0.86); if (abs(a.x) < 0.085 && abs(a.y) < 0.030) c = float3(0.95, 0.12, 0.10); if (abs(a.x) < 0.055 && a.y > -0.055 && a.y < -0.028) c = float3(0.25, 0.65, 0.9); if (abs(abs(a.x) - 0.066) < 0.016 && abs(a.y - 0.035) < 0.012) c = 0.03; if (abs(abs(a.x) - 0.06) < 0.013 && abs(a.y - 0.004) < 0.007) c = float3(1, 0.9, 0.3);
    }
    else if (kind < 3)
    {
        // A ball that breaks a wall of bricks.
        float2 a = float2(p.x * 9, (p.y - 0.12) * 24), i = floor(a), f = frac(a); if (i.y >= 0 && i.y < 7 && hash(i + floor(t / 26) * 3) > frac(t / 26) * 1.05) c = hue(i.y * 1.0 + 1) * (f.x < 0.92 && f.y < 0.84 ? 0.95 : 0.05);
        float2 b = abs(frac(float2(t * 0.31, t * 0.43)) * 2 - 1); b = float2(0.04 + 0.92 * b.x, 0.44 + 0.46 * b.y); if (length((p - b) * float2(0.875, 1)) < 0.016) c = 1; [unroll] for (int k = 1; k < 4; k++) { float2 q = abs(frac(float2((t - k * 0.05) * 0.31, (t - k * 0.05) * 0.43)) * 2 - 1); q = float2(0.04 + 0.92 * q.x, 0.44 + 0.46 * q.y); if (length((p - q) * float2(0.875, 1)) < 0.012) c += float3(0.2, 0.4, 0.7) / k; }
        if (abs(p.x - clamp(b.x, 0.12, 0.88)) < 0.085 && abs(p.y - 0.925) < 0.010) c = Cyan; if (min(p.x, 1 - p.x) < 0.013 || p.y < 0.075 && p.y > 0.06) c = 0.55; c += float3(0.015, 0.015, 0.06);
    }
    else if (kind < 4)
    {
        // Jewels that fall into place.
        float2 a = p * float2(8, 9.2), i = floor(a), f = frac(a) - 0.5; float turn_ = floor(t * 0.5 + hash(i) * 3), k = floor(hash(i + turn_ * 7) * 5), late = frac(t * 0.5 + hash(i) * 3); f.y += max(0, 0.22 - late) * 3; float d = k < 1 ? length(f) - 0.32 : k < 2 ? abs(f.x) + abs(f.y) - 0.40 : k < 3 ? max(abs(f.x), abs(f.y)) - 0.28 : k < 4 ? max(abs(f.x) * 0.87 + f.y * 0.5, -f.y) - 0.24 : max(abs(f.x) * 0.87 + abs(f.y) * 0.5, abs(f.y)) - 0.30;
        c = fmod(i.x + i.y, 2) < 1 ? float3(0.05, 0.03, 0.14) : float3(0.08, 0.05, 0.20); if (d < 0) c = hue(k * 1.0) * (0.60 + 0.8 * step(f.x + f.y, -0.10) + 0.3 * step(d, -0.16)); if (late > 0.92) c += step(d, 0) * 0.7;
    }
    else
    {
        // Somebody runs and leaps over roofs at night.
        float x = p.x * 6 + t * 1.1, n2 = floor(x), top = 0.62 + 0.20 * hash1(fmod(n2, 200)); c = lerp(float3(0.02, 0.03, 0.14), float3(0.30, 0.08, 0.34), p.y); if (hash(floor(p * 40)) > 0.975 && p.y < 0.5) c = 0.7; if (length((p - float2(0.76, 0.20)) * float2(0.875, 1)) < 0.075) c = float3(1.0, 0.95, 0.70);
        float x2 = p.x * 9 + t * 0.45; if (p.y > 0.52 + 0.16 * hash1(fmod(floor(x2), 200) + 60)) c = float3(0.08, 0.06, 0.24);
        if (p.y > top && frac(x) < 0.93) { c = float3(0.035, 0.025, 0.09); float2 w = float2(frac(x) * 5, (p.y - top) * 26); if (frac(w.x) > 0.35 && frac(w.y) > 0.5 && w.x < 4.6 && w.x > 0.3 && hash(floor(w) + n2) > 0.45) c = Gold * 0.9; if (p.y < top + 0.014) c = Cyan * 0.6; }
        float h = 0.27 * 6 + t * 1.1, a = floor(h), f = frac(h), t0 = 0.62 + 0.20 * hash1(fmod(a, 200)), t1 = 0.62 + 0.20 * hash1(fmod(a + 1, 200)); float y = lerp(t0, t1, smoothstep(0.60, 1, f)) - 0.45 * max(0, (f - 0.55) * (1 - f)) * 4 * 0.9; float2 r = p - float2(0.27, y - 0.035); if (abs(r.x) < 0.016 && abs(r.y) < 0.030) c = Pink; if (length(r - float2(0.004, -0.040)) < 0.015) c = float3(1, 0.8, 0.6); if (abs(r.x) < 0.028 * abs(sin(t * 12)) + 0.008 && r.y > 0.018 && r.y < 0.036) c = float3(0.3, 0.2, 0.7);
    }
    // Points above: a row of small bars.
    if (g.y < 0.045 && g.y > 0.015) { float k = g.x * 21; c = (frac(k) < 0.62 && (floor(k) < 6 || floor(k) > 14) && hash(floor(float2(g.x * 84, g.y * 96)) * 0.5 + floor(t * 2) * step(floor(k), 6)) > 0.35) ? 0.9 : c * 0.25; }
    return c;
}

/// What a glossy thing shows of the hall: the tubes, and the light of the screens on the other side.
float3 mirror(float3 p, float3 d)
{
    float3 c = 0; float up = (Roof - 0.10 - p.y) / max(d.y, 1e-3);
    if (d.y > 0.02) { float x = p.x + d.x * up; c += Pink * exp(-abs(x + 0.85) * 9) * 1.5 + Cyan * exp(-abs(x - 0.85) * 9) * 1.5; }
    float to = (sign(d.x) * (Hall - 0.75) - p.x) / (abs(d.x) < 1e-3 ? 1e-3 : d.x); float3 q = p + d * max(to, 0);
    float z = q.z / Each, n = number(q.z, d.x); c += hue(n) * 0.55 * smoothstep(0.42, 0.24, abs(z - floor(z + 0.5))) * smoothstep(1.75, 1.45, q.y) * smoothstep(0.85, 1.1, q.y) * exp(-to * 0.10);
    return c;
}

/// The light at a place: tubes above, and the screens and signs that are near.
float3 lit(float3 p, float3 n)
{
    float3 c = float3(0.020, 0.012, 0.040);
    [unroll] for (int s = -1; s <= 1; s += 2)
    {
        float3 to = float3(s * 0.85 - p.x, Roof - 0.10 - p.y, 0); float r = max(length(to), 0.05); c += (s < 0 ? Pink : Cyan) * 0.36 * saturate(dot(n, to / r) * 0.8 + 0.2) / (0.35 + r);
        float3 w = float3(s * (Hall - 0.10) - p.x, 2.32 - p.y, 0); r = max(length(w), 0.05); c += Violet * 0.30 * saturate(dot(n, w / r) * 0.7 + 0.3) / (0.15 + r * r);
        float k0 = floor(p.z / Each + 0.5);
        [unroll] for (int k = -1; k <= 1; k++) { float z = (k0 + k) * Each; float3 m = float3(s * (Hall - 0.72), 1.32, z) - p; r = max(length(m), 0.12); float3 f = m / r; c += hue(number(z, s)) * 0.30 * saturate(dot(n, f) * 0.75 + 0.25) * saturate(-f.x * -s * 1.0 + 0.10) / (0.18 + r * r); }
    }
    return c;
}

/// The carpet: rings, bolts and squiggles in colours that glow.
float3 carpet(float2 p, float px)
{
    float3 c = float3(0.010, 0.006, 0.034) * (0.7 + 0.6 * noise(p * 60)); float soft = max(px, 0.004);
    [unroll] for (int k = 0; k < 2; k++)
    {
        float2 q = mul(turn(k * 0.7 + 0.2), p) * (k ? 1.55 : 1.15) + k * 7.3, i = floor(q); float2 r = hash2(i + k * 13); float2 f = mul(turn(r.x * 6.28), frac(q) - 0.5 - (r - 0.5) * 0.30); float kind = floor(r.y * 4.99), d; float w = 0.026;
        if (kind < 1) d = abs(length(f) - 0.17) - w; else if (kind < 2) d = max(abs(f.y - 0.055 * sin(f.x * 24)), abs(f.x) - 0.27) - w * 0.9; else if (kind < 3) d = min(seg(f, float2(-0.06, -0.20), float2(0.06, -0.02)), min(seg(f, float2(0.06, -0.02), float2(-0.06, 0.02)), seg(f, float2(-0.06, 0.02), float2(0.06, 0.20)))) - w;
        else if (kind < 4) d = abs(max(abs(f.x) * 0.87 + f.y * 0.5, -f.y) - 0.10) - w * 0.8; else d = min(length(f - float2(0.10, 0)), min(length(f + float2(0.10, 0)), length(f - float2(0, 0.15)))) - 0.034;
        c = lerp(c, hue(r.x * 40 + k) * (0.32 + 0.16 * noise(p * 90)), saturate(0.5 - d / (soft * (k ? 1.55 : 1.15) * 1.6)));
    }
    return c;
}

float4 Show(Point v) : SV_Target
{
    float t = Time.x; float2 p = place(v.uv);
    float walk = fmod(t * 0.16, Each * 256);
    float3 o = float3(-0.42 + 0.10 * sin(t * 0.05), 1.52 + 0.012 * sin(t * 0.9), walk);
    float yaw = 0.36 + 0.10 * sin(t * 0.043); float3 d = normalize(float3(p.x, 0.445 - p.y, 0.86)); d.xz = mul(turn(-yaw), d.xz);
    float s = 0.05; float2 r = 0; bool hit = false;
    [loop] for (int i = 0; i < 110; i++) { r = hall(o + d * s); if (r.x < 0.0006 * s + 0.0003) { hit = true; break; } s += r.x * 0.80; if (s > 34) break; }
    float3 c = 0, air = float3(0.040, 0.012, 0.070);
    if (hit || s < 34)
    {
        float3 q = o + d * s; float2 e = float2(0.0008 + 0.0006 * s, 0);
        float3 n = normalize(float3(hall(q + e.xyy).x - hall(q - e.xyy).x, hall(q + e.yxy).x - hall(q - e.yxy).x, hall(q + e.yyx).x - hall(q - e.yyx).x) + 1e-6);
        float side = q.x > 0 ? 1 : -1, id = number(q.z, side); float3 m = float3(Hall - abs(q.x) - 0.05, q.y, q.z - Each * floor(q.z / Each + 0.5)); float left = -m.z * side; // From left to right, for who stands before it.
        float px = Size.w * s / 0.86; float3 own = hue(id), other = hue(id + 2); float3 back = reflect(d, n); float rim = 0.04 + 0.60 * pow(1 - saturate(dot(n, -d)), 5);
        if (r.y < 0.5)
        {
            if (q.y < 0.02) { c = carpet(q.xz, px / max(-d.y, 0.08)) * (0.75 + lit(q, n) * 2.6); c *= 0.35 + 0.65 * smoothstep(0.55, 1.15, m.x); }
            else if (q.y > Roof - 0.02) { float2 g = abs(frac(float2(q.x, q.z) / 0.6) - 0.5); c = float3(0.020, 0.016, 0.030) * (0.7 + 0.5 * noise(q.xz * 40)) * lerp(1, 0.3, step(0.485, max(g.x, g.y))) * (1 + lit(q, n) * 3); c += (Pink * exp(-abs(q.x + 0.85) * 5) + Cyan * exp(-abs(q.x - 0.85) * 5)) * 0.20; }
            else
            {
                // The wall, with zigzags and stars painted on it above the machines.
                c = float3(0.030, 0.012, 0.060); float y = q.y - 2.05; float zig = abs(y - 0.12 * abs(frac(q.z * 0.9) * 2 - 1) - 0.42) - 0.018, zig2 = abs(y - 0.12 * abs(frac(q.z * 0.9) * 2 - 1) - 0.50) - 0.010; c = lerp(c, Mint * 0.35, inside(zig, px)); c = lerp(c, Pink * 0.35, inside(zig2, px)); c *= 0.6 + lit(q, n) * 2.6; c += Violet * 0.30 * exp(-abs(q.y - 2.32) * 5);
            }
        }
        else if (r.y < 1.5)
        {
            // Its body, with a picture on the sides: stripes that rise, a sun or a comet.
            float3 a = float3(0.012, 0.010, 0.018);
            if (abs(n.z) > 0.6) { float2 g = float2(m.x, m.y); float w = 0.5 + 0.5 * sin((g.x * 1.2 + g.y * 0.8 + 0.12 * sin(g.y * 5 + id)) * 13 + id); a = lerp(own, other, smoothstep(0.3, 1.6, g.y)) * 0.42 * smoothstep(0.45, 0.60, w); float disk = length(g - float2(0.36, 1.18)) - 0.21; a = lerp(a, lerp(Gold, own, saturate((g.y - 1.0) * 2.2)) * 0.75 * (0.25 + 0.75 * step(0.32, frac(g.y * 17))), inside(disk, px)); a = lerp(a, float3(0.012, 0.010, 0.018), step(g.y, 0.13)); }
            else if (m.y < 0.88) { a = lerp(float3(0.016, 0.013, 0.026), own * 0.16, step(0.5, frac((m.y + abs(m.z) * 0.6) * 5)) * step(0.62, m.y) ); a = lerp(a, 0.02, inside(length(max(abs(float2(m.z, m.y - 0.45)) - float2(0.10, 0.13), 0)) - 0.012, px)); float slot = box(float2(abs(m.z) - 0.045, m.y - 0.50), float2(0.016, 0.022)); c += (hit ? 1 : 0) * Gold * 1.0 * inside(slot, px) * step(abs(m.z), 0.12) * (0.7 + 0.3 * sin(t * 2 + id)); }
            float edge = smoothstep(0.012, 0.0, abs(abs(m.z) - 0.3425)) * step(0.5, abs(n.x) + abs(n.y)); a = lerp(a, own * 0.55, edge * 0.8); // The trim along its edges.
            c += a * (0.10 + lit(q, n) * 2.2) + mirror(q, back) * (rim + 0.035);
            // The screen and the sign light the parts next to them.
            c += a * own * exp(-abs(m.y - 1.35) * 4) * step(0.45, abs(n.z)) * 0.4;
        }
        else if (r.y < 2.5)
        {
            float2 u = float2(left / 0.60 + 0.5, (1.625 - m.y) / 0.50); float2 o2 = (u - 0.5) * 2; u = 0.5 + 0.5 * o2 * (1 + 0.045 * dot(o2.yx * o2.yx, 1)); float frame = max(abs(u.x - 0.5), abs(u.y - 0.5)) - 0.5;
            if (frame < 0)
            {
                // Glass that bulges, with fine lines, and the game behind it.
                float3 g = game(u, id, t); float lines = 0.80 + 0.20 * sin(u.y * 96 * 2 * PI) * saturate(0.004 / px); c = g * lines * 1.55 * (1 - 0.35 * dot(o2, o2) * 0.5) + own * 0.02; c += mirror(q, back) * (0.03 + rim * 0.6); c *= smoothstep(0, 0.02, -frame);
            }
            else { c = float3(0.010, 0.009, 0.014) * (0.5 + lit(q, n) * 2) + own * 0.10 * exp(-frame * 16) + mirror(q, back) * (rim * 0.7 + 0.01); }
        }
        else if (r.y < 3.5)
        {
            // The sign: a name made of blocks nobody can read, between stars.
            float2 u = float2(left / 0.335, (m.y - 1.765) / 0.105); float3 a = lerp(own, other, saturate(u.x * 0.5 + 0.5 + 0.2 * u.y)) * (0.50 + 0.5 * exp(-dot(u, u) * 1.2)); float ray = 0.5 + 0.5 * sin(atan2(u.y, u.x * 2.2) * 14 + t * 0.4); a *= 0.70 + 0.30 * ray;
            float count = 5 + floor(hash1(id) * 3), w = 1.30 / count, x = u.x / w + count * 0.5, k = floor(x), f = frac(x); if (k >= 0 && k < count) { float2 g = float2(f * 5.4, (u.y * 0.92 + 0.62) * 4.0), j = floor(g); if (j.x < 4 && j.y >= 0 && j.y < 5) { float bit = hash(float2(k * 5 + min(j.x, 3), j.y) + id * 3.1); float body = step(j.x, 0.5) + step(3.5, j.y) * step(0.3, hash1(k + id)) + step(j.y, 0.5) * step(0.4, hash1(k + id + 9)) + step(2.5, j.x) * step(0.35, bit) + step(1.5, j.y) * step(j.y, 2.5) * step(0.45, hash1(k * 3 + id)); a = lerp(a, 1.25, saturate(body)); } }
            float dark = hash1(id + 77) > 0.90 ? 0.55 + 0.45 * step(0.25, noise(float2(t * 7, id))) : 1; c = a * 1.25 * dark * smoothstep(1.02, 0.94, max(abs(u.x), abs(u.y))) + mirror(q, back) * rim * 0.4;
        }
        else if (r.y < 4.5) { float3 a = lerp(float3(0.014, 0.012, 0.022), own * 0.20, step(0.80, frac(m.x * 9 + abs(m.z) * 2.2))); c = a * (0.2 + lit(q, n) * 2.4) + own * 0.10 * saturate(n.y) * smoothstep(0.95, 0.60, m.x) + mirror(q, back) * (rim + 0.03); }
        else if (r.y < 5.5) { bool ball = m.y > 1.03 && abs(abs(m.z) - 0.225) < 0.03; float k = floor((abs(m.z) - 0.02) / 0.044); float3 a = ball ? float3(0.75, 0.03, 0.05) : abs(abs(m.z) - 0.225) < 0.02 ? 0.35 : k < 1 ? Gold : k < 2 ? Cyan : Pink; c = a * (0.10 + lit(q, n) * 1.6) + (ball ? 0 : a * 0.16) + mirror(q, back) * (rim + 0.06); }
        else if (r.y < 6.5) c = float3(0.30, 0.28, 0.34) * (0.05 + lit(q, n) * 0.9) + mirror(q, back) * 0.25;
        else if (r.y < 7.5) c = (abs(q.x) > 1.6 ? lerp(Violet, 1, 0.55) : lerp(q.x < 0 ? Pink : Cyan, 1, 0.60)) * 2.1;
        else if (r.y < 8.5) c = lerp(float3(0.45, 0.02, 0.05), float3(0.03, 0.05, 0.40), step(0.5, hash1(id + 2))) * (0.06 + lit(q, n) * 1.3) + mirror(q, back) * (rim + 0.05);
        else c = 0.22 * lit(q, n) + mirror(q, back) * 0.30;
        // Corners are darker, where little light comes to.
        float shut = 0; [unroll] for (int a2 = 1; a2 <= 3; a2++) { float w = 0.05 * a2 * a2; shut += (w - hall(q + n * w).x) / w * (0.5 / a2); } if (r.y < 1.5 || r.y > 7.5) c *= saturate(1 - 0.85 * max(shut, 0));
        c = lerp(air, c, exp(-s * 0.075));
    }
    else c = air;
    // Haze around the tubes and before the screens.
    [unroll] for (int k = 0; k < 2; k++) { float3 l = float3(k ? 0.85 : -0.85, Roof - 0.10, 0) - o; float2 a = l.xy, b = d.xy; float u = clamp(dot(a, b) / max(dot(b, b), 1e-4), 0, s); float gap = length(a - b * u); c += (k ? Cyan : Pink) * (0.013 / (gap + 0.05)) * exp(-u * 0.10); }
    [unroll] for (int w = 0; w < 2; w++) { float3 l = float3(w ? Hall - 0.10 : -Hall + 0.10, 2.32, 0) - o; float2 a = l.xy, b = d.xy; float u = clamp(dot(a, b) / max(dot(b, b), 1e-4), 0, s); float gap = length(a - b * u); c += Violet * (0.010 / (gap + 0.06)) * exp(-u * 0.10); }
    // Dust that drifts through the light.
    [unroll] for (int j = 0; j < 2; j++) { float2 g = p * (9 + 5 * j) + float2(t * 0.06, -t * 0.02 * (1 + j)) + j * 9, i2 = floor(g), h = hash2(i2); float2 e = frac(g) - 0.5 - 0.35 * float2(sin(t * h.x * 0.7 + h.y * 40), cos(t * h.y * 0.6 + h.x * 40)); c += lerp(Pink, Cyan, h.x) * exp(-dot(e, e) * 3000) * step(0.66, h.y) * 0.22; }
    float2 z = v.uv - 0.5; c *= 1 - 0.8 * dot(z, z);
    c = pow(max(c, 0), 1.38) * 1.35; // It is dark in here.
    return shown(c, v.at.xy);
}
