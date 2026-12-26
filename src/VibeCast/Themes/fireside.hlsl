// A cabin in the evening: a fire, a cat asleep at the window, and outside the weather of the season at this hour. Drawn flat, but lit: everything here has a colour
// and a tilt, and at the end the fire, the window and the small lamps shine on it.

static float3 A;  // The colour of what is there,
static float2 N;  // how it is tilted,
static float3 E;  // and what shines by itself.
static float Gloss, Px;

/// Puts a thing over what is there. d is how far away its edge is, and round how wide that edge is rounded.
void put(float3 colour, float d, float round)
{
    float2 g = float2(ddx(d), ddy(d)) / Px;
    float k = inside(d, Px);
    A = lerp(A, colour, k); E *= 1 - k; Gloss *= 1 - k;
    N = lerp(N, g * smoothstep(-round, 0, d), k);
}
/// What stands before something throws a soft shadow on it.
void shade(float d, float soft, float much) { A *= 1 - much * smoothstep(soft, 0, d); }
float ell(float2 p, float2 r) { float k = length(p / r); return (k - 1) * min(r.x, r.y) * lerp(1, k, 0.0); }

static const float2 Hearth = float2(-0.40, 0.745), Pane = float2(0.36, 0.335);
static const float2 PaneHalf = float2(0.235, 0.215);

// ---- Outside ----

float3 outside(float2 p, float t)
{
    float h = Sun.w, day = smoothstep(-5, 12, h), dusk = exp(-pow(max(abs(h - 1), 0) / 7, 2)), night = 1 - day;
    float s = fmod(Time.z + 0.3, 4), winter = saturate(1.6 - 2 * abs(s - 3.5)), autumn = saturate(1.5 - 2 * abs(s - 2.5)), spring = saturate(1.5 - 2 * abs(s - 0.5));
    float2 q = p - Pane; // From -0.2 to 0.2.
    float3 top = lerp(rgb(0x07102A), rgb(0x6FA6D6), day), low = lerp(rgb(0x1E3A66), rgb(0xD3E4EE), day);
    top = lerp(top, rgb(0x3A3570), dusk * 0.7); low = lerp(low, rgb(0xF29A6A), dusk * 0.8);
    float wet = max(autumn, spring * 0.8) * (1 - winter);
    top = lerp(top, lerp(rgb(0x0E1626), rgb(0x7D8FA0), day), wet * 0.7); low = lerp(low, lerp(rgb(0x1C2C40), rgb(0xA9B6C0), day), wet * 0.6);
    float3 c = lerp(top, low, smoothstep(-0.20, 0.09, q.y));
    c += stars(q * 95 + 7, 0.26, t) * 0.7 * night * (1 - wet * 0.85) * (1 - dusk);
    float2 m = (q - float2(0.095, -0.125)) / 0.021; float2 f = moonface(m, 0.42, Px / 0.021);
    c = lerp(c, float3(1.0, 0.95, 0.84) * f.x * 1.5, f.y * night * (1 - wet)); c += float3(0.40, 0.52, 0.85) * exp(-length(m) * 0.32) * 0.22 * night * (1 - wet);
    // Hills with firs, one row behind the other.
    [unroll] for (int k = 0; k < 4; k++)
    {
        float z = k / 3.0, x = q.x * (1.5 - 0.4 * z) + k * 3.3, ground = 0.055 + 0.043 * k - 0.050 * noise(float2(x * 7, k + 2)) - 0.012 * noise(float2(x * 22, k + 9));
        float every = 0.016 + 0.014 * k, best = -1, cap = 0; float n0 = floor(q.x / every);
        [unroll] for (int j = -1; j <= 1; j++)
        {
            float n = n0 + j; float2 r = hash2(float2(n, k * 7.7 + 3));
            if (r.x < 0.18 + 0.12 * k) continue;
            float tall = (0.040 + 0.042 * k) * (0.55 + 0.6 * r.y), y = (ground + 0.004 - q.y) / tall, xx = q.x - (n + 0.2 + 0.6 * r.y) * every - 0.0012 * k * sin(t * 0.8 + n) * y;
            float tier = frac(y * 5.5 + r.x), d = y > 1 || y < -0.1 ? -1 : tall * 0.21 * (1.03 - y) * (0.52 + 0.48 * (1 - tier)) - abs(xx);
            if (d > best) { best = d; cap = smoothstep(0.35, 0.95, 1 - tier); }
        }
        float3 air = lerp(low, top, 0.3), white = lerp(rgb(0x7E9AD0) * 0.55, rgb(0xF2F6FC), day), green = lerp(rgb(0x0A1A24), lerp(rgb(0x2E5A40), rgb(0x5A5A34), autumn), day), land = lerp(lerp(rgb(0x14283A), lerp(rgb(0x6E9A56), rgb(0x9A7A44), autumn), day), white, winter);
        green = lerp(green, white * 1.05, winter * (0.25 + 0.55 * cap));
        c = lerp(c, lerp(air, green, 0.45 + 0.50 * z), smoothstep(0, Px * 1.4, best));
        c = lerp(c, lerp(air, land * (0.92 + 0.16 * noise(q * 60)), 0.5 + 0.45 * z), inside(ground - q.y, Px));
    }
    // A lantern on a post, down at the path.
    float2 l = q - float2(-0.105, 0.120);
    c = lerp(c, 0.012, inside(box(l - float2(0, 0.045), float2(0.0014, 0.045)), Px)); c = lerp(c, 0.012, inside(max(abs(l.x) + (l.y + 0.013) * 0.7 - 0.007, abs(l.y + 0.0085) - 0.004), Px));
    float glow = lerp(0.25, 1, night);
    c += float3(1.0, 0.56, 0.18) * (inside(box(l, float2(0.0036, 0.0052)), Px) * 2.2 + exp(-length(l) * 60) * 0.75 + exp(-length(l * float2(0.7, 1.8) - float2(0, 0.095)) * 26) * 0.30) * glow;
    // Snow, in depths, each column at its own speed.
    [branch] if (winter > 0.01) [unroll] for (int i = 0; i < 4; i++)
    {
        float z = 58 - i * 11; float2 u = float2(q.x + 0.012 * sin(t * 0.3 + q.y * 14 + i) - t * 0.004, q.y) * z + i * 7.7;
        float column = floor(u.x), own = hash1(column + i * 19); u.y -= frac(t * (0.034 + 0.013 * i) * (0.75 + 0.6 * own) * z / 64 + own) * 64;
        float2 j = float2(column, floor(u.y)); j.y -= 64 * floor(j.y / 64); float2 r = hash2(j + i * 37), e = frac(u) - 0.5 - (hash2(j.yx + 5) - 0.5) * 0.5; float w = (0.045 + 0.055 * r.y) + Px * z * 0.5;
        c = lerp(c, lerp(rgb(0xB9CDF4), 1.1, day) + float3(1, 0.6, 0.25) * exp(-length(l) * 30) * glow * 0.6, exp(-dot(e, e) / (w * w)) * step(r.x, 0.42) * winter * 0.62);
    }
    // Rain, and drops that run down the glass and show the world upside down.
    [branch] if (wet > 0.01)
    {
        [unroll] for (int i2 = 0; i2 < 2; i2++) { float2 u = float2((q.x + q.y * 0.10) * (120 + 60 * i2), q.y * 4.5 - t * (3.1 + i2)); u.y += hash1(floor(u.x) + i2 * 9) * 9; float2 r = hash2(floor(u) + i2 * 5); c += lerp(0.08, 0.25, day) * float3(0.8, 0.9, 1.1) * step(r.x, 0.22) * smoothstep(0.5, 0.1, abs(frac(u.x) - 0.5)) * smoothstep(0, 0.6, frac(u.y)) * step(frac(u.y), 0.7) * wet; }
        [unroll] for (int i3 = 0; i3 < 2; i3++)
        {
            float z = 34 + 26 * i3; float2 u = q * float2(z, z * 0.42); float col = floor(u.x), r0 = hash1(col + i3 * 41); float run = t * (0.05 + 0.10 * r0); u.y -= run + 0.22 * sin(run * 7 + r0 * 30) + r0 * 9;
            float2 r = hash2(float2(col, floor(u.y) + i3)), e = float2(frac(u.x) - 0.5 - (r.x - 0.5) * 0.4, (frac(u.y) - 0.7) / 0.42); float d = length(e * float2(1, e.y < 0 ? 0.55 : 1)) - 0.13 - 0.10 * r.y;
            float on = step(r.x, 0.5) * wet;
            c = lerp(c, lerp(low, top, saturate(0.5 - e.y * 3)) * 0.8 + float3(1, 0.6, 0.3) * 0.10, inside(d, Px * z * 1.2) * on * 0.85); c += 0.35 * exp(-dot(e - float2(-0.05, -0.07), e - float2(-0.05, -0.07)) * 900) * on * (0.3 + day);
        }
    }
    // Fireflies on warm nights.
    float warm = saturate(1.4 - 2 * abs(s - 1.5)) * night;
    [branch] if (warm > 0.01) { float2 u = q * 17, i4 = floor(u), r = hash2(i4 + 3); float2 e = frac(u) - 0.5 - 0.3 * float2(sin(t * 0.5 + r.x * 40), cos(t * 0.4 + r.y * 40)); c += float3(0.8, 1.0, 0.25) * exp(-dot(e, e) * 260) * saturate(sin(t * (0.7 + r.x) + r.y * 60)) * step(r.x, 0.5) * step(0.02, q.y) * warm * 1.6; }
    return c;
}

// ---- The fire ----

/// How hot it is there. q is from the middle of the embers, up is less than 0.
float flame(float2 q, float t, float wide, float tall, float seed)
{
    float u = -q.y / tall;
    if (u < -0.12 || u > 1.25) return 0;
    float up = saturate(u);
    float2 w = float2(q.x * 21 + seed * 7, q.y * 14 + t * 2.1 + seed * 3);
    float bend = (clouds(w * 0.55 + float2(0, seed), 3) - 0.45) * 0.115 * up + 0.012 * sin(t * 2.3 + seed * 5 + u * 5) * up;
    float x = (q.x + bend) / wide, body = 1 - abs(x) / max(0.02, pow(1 - up * 0.94, 0.75) * (0.75 + 0.45 * sin(min(up * 3.2 + 0.35, 3.1))));
    float lick = clouds(w * float2(1.0, 0.72) + bend * 26, 4);
    return saturate(body * 1.15 + (lick - 0.50) * 3.0 * (0.30 + up) - up * 0.40 - 0.10) * smoothstep(-0.12, 0.03, u);
}

float4 Show(Point v) : SV_Target
{
    float t = Time.x;
    Px = Size.w;
    float2 p = place(v.uv);
    p += float2(sin(t * 0.07), 0.6 * sin(t * 0.053 + 1)) * 0.0025;
    A = 0; N = 0; E = 0; Gloss = 0;
    float h = Sun.w, day = smoothstep(-5, 12, h);

    // ---- The wall: round logs with moss between them ----
    const float Floor = 0.842;
    {
        float each = 0.0935, y = p.y / each + 0.35, n = floor(y), f = frac(y) * 2 - 1;
        float grain = clouds(float2(p.x * 3.2 + n * 9.1, p.y * 95 + 3 * noise(float2(p.x * 4, n))), 4), knot = length((frac(float2(p.x * 1.3 + hash1(n) * 5, 0.5)) - float2(0.5, 0.5)) * float2(9, 0) + float2(0, f * 3.1 + (hash1(n + 3) - 0.5) * 2));
        A = lerp(rgb(0x6A3F22), rgb(0xB97B45), grain) * (0.86 + 0.24 * hash1(n + 9));
        A *= 1 - 0.55 * smoothstep(0.75, 0.25, knot) * step(0.35, hash1(n + 21)) * (0.6 + 0.4 * sin(knot * 26));
        A *= lerp(1, 0.16, smoothstep(0.80, 0.98, abs(f)));
        N = float2(0, f * 0.95);
        A = lerp(A, rgb(0x3A3222), smoothstep(0.93, 1.0, abs(f)) * 0.8);
    }
    // A beam under the ceiling, from which lamps hang.
    float beam = p.y - 0.052 - 0.0014 * sin(p.x * 31);
    shade(beam, 0.055, 0.55);
    put(lerp(rgb(0x3E2415), rgb(0x7A4C2B), clouds(float2(p.x * 3, p.y * 130), 4)), beam, 0.012);

    // ---- Floor and rug ----
    {
        float deep = (p.y - Floor) / (1 - Floor), z = 1 / (0.42 + max(deep, 0) * 0.9); float2 g = float2(p.x * z * 5.2, z * 5.5); float n = floor(g.x), ends = frac(g.y * 0.55 + hash1(n) * 3);
        float grain = clouds(float2(g.x * 9 + n * 3, g.y * 1.7 + n * 7), 4);
        float3 wood = lerp(rgb(0x5E3820), rgb(0xA76E40), grain) * (0.75 + 0.45 * hash1(n + 2)) * smoothstep(0.0, 0.05, abs(frac(g.x) - 0.5) * -1 + 0.5) * smoothstep(0, 0.012, min(ends, 1 - ends) + 0.004);
        shade(Floor - 0.018 - p.y, 0.03, 0.5);
        put(rgb(0x5B3820) * (0.8 + 0.4 * noise(float2(p.x * 9, 3))), Floor - 0.017 - p.y, 0.006); // The skirting board.
        put(wood, Floor - p.y, 0.0001);
        if (p.y > Floor) { N = float2(0, -0.35); Gloss = 0.55 * grain + 0.15; A *= 0.72 + 0.28 * smoothstep(0, 0.12, deep); }
        float2 r = (p - float2(-0.36, 0.985)) / float2(0.50, 0.098); float d = length(r) - 1 + 0.006 * sin(atan2(r.y, r.x) * 90);
        if (p.y > Floor && d < 0.12)
        {
            float ring = length(r) * 6.2, band = floor(ring), knit = 0.80 + 0.30 * sin(atan2(r.y, r.x) * (18 * band + 24)) * sin(ring * 2 * PI * 2);
            float3 dye = band < 1 ? rgb(0xE9D5B0) : band < 2 ? rgb(0xB23A2E) : band < 3 ? rgb(0xE2C48E) : band < 4 ? rgb(0x2F5D5A) : band < 5 ? rgb(0xE9D5B0) : rgb(0x9A2F28);
            shade(d * 0.1, 0.010, 0.6); put(dye * knit, d * 0.098, 0.004); if (d < 0) { Gloss = 0; N = float2(0, -0.30); }
        }
    }

    // ---- The window ----
    {
        float2 q = p - Pane; float frame = box(q, PaneHalf + 0.024) - 0.004, hole = box(q, PaneHalf);
        shade(frame - 0.004, 0.030, 0.55);
        put(rgb(0xD9C7A8) * (0.80 + 0.25 * clouds(float2(q.x * 60, q.y * 6), 3)), frame, 0.010);
        if (hole < Px)
        {
            float3 view = outside(p, t);
            // Ice flowers and mist grow from the corners, and the room shows in the glass.
            float s = fmod(Time.z + 0.3, 4), winter = saturate(1.6 - 2 * abs(s - 3.5));
            float2 e = PaneHalf - abs(q); float corner = exp(-min(e.x, e.y) * 60) * 0.5 + exp(-length(e) * 21) * 1.2, fern = clouds(q * 60 + 5 * float2(noise(q * 24), noise(q * 24 + 9)), 4);
            view = lerp(view, lerp(rgb(0x7C93C0) * 0.55, rgb(0xEAF2FA), day), saturate(corner * 1.35 * smoothstep(0.30, 0.62, fern + corner * 0.25) - 0.10) * winter * 0.60);
            view += float3(1.0, 0.42, 0.12) * 0.030 * exp(-length((q - float2(-0.11, 0.06)) * float2(1, 1.3)) * 16) * (0.85 + 0.3 * noise(float2(t * 3, 1)));
            float k = inside(hole, Px); A = lerp(A, 0, k); N *= 1 - k; E = lerp(E, view * lerp(1.0, 0.85, day), k);
        }
        float2 b = float2(min(abs(abs(q.x) - PaneHalf.x / 3) , 1), min(abs(q.y + 0.072), abs(q.y - 0.072)));
        float bars = max(min(b.x, b.y) - 0.0042, hole); put(rgb(0xD2BF9E) * (0.82 + 0.2 * noise(q * float2(90, 40))), bars, 0.0036);
        // Curtains, drawn to the sides.
        float side = abs(q.x), fall = q.y + 0.245, hang = 0.275 - 0.060 * smoothstep(0.0, 0.30, fall) + 0.045 * smoothstep(0.30, 0.52, fall) + 0.0015 * sin(t * 0.5 + fall * 12);
        float cloth = max(max(hang - side, side - 0.345 - 0.006 * sin(fall * 21)), max(-fall, fall - 0.505 - 0.006 * sin(side * 120)));
        shade(cloth, 0.022, 0.45);
        float pleat = sin((side - 0.345) / max(0.345 - hang, 0.02) * 24 + 2);
        float3 plaid = lerp(rgb(0x8C2B26), rgb(0xC95A40), 0.35 + 0.3 * pleat); plaid = lerp(plaid, rgb(0xE8CFA0), 0.45 * step(0.88, frac(side * 32)) + 0.45 * step(0.90, frac(fall * 18)));
        put(plaid * (0.62 + 0.38 * pleat * 0.5 + 0.2), cloth, 0.004); if (cloth < 0) N = float2(pleat * 0.6 * sign(q.x), 0);
        put(rgb(0xE8CFA0), max(abs(fall - 0.305 - 0.02 * (side - 0.28)) - 0.006, max(hang - 0.004 - side, side - 0.350)), 0.004);
        float rod = box(q - float2(0, -0.253), float2(0.372, 0.0042)); shade(rod - 0.002, 0.012, 0.4); put(rgb(0x2B211C), rod, 0.004); put(rgb(0x2B211C), length(float2(side - 0.375, q.y + 0.253)) - 0.0095, 0.008);
    }

    // ---- The seat below it, with a cushion, books, a cup and a cat ----
    {
        float2 q = p - float2(0.36, 0.700); float seat = box(q - float2(0, 0.066), float2(0.345, 0.076)), lid = box(q - float2(0, -0.014), float2(0.362, 0.0085)) - 0.002;
        shade(min(seat, lid), 0.040, 0.5);
        float grain = clouds(float2(q.x * 5, q.y * 110), 4);
        put(lerp(rgb(0x7C4E2C), rgb(0xBB8350), grain), seat, 0.004);
        float2 door = float2(abs(abs(q.x) - 0.1725) - 0.0, q.y - 0.070); float panel = box(door, float2(0.148, 0.048)); A *= 1 - 0.45 * smoothstep(0.0035, 0, abs(panel)); put(lerp(rgb(0x6E4426), rgb(0xA9713F), grain), panel + 0.004, 0.004);
        put(rgb(0x2B211C), length(float2(abs(abs(q.x) - 0.1725) - 0.0, q.y - 0.036)) - 0.0065, 0.006);
        put(lerp(rgb(0x8A5732), rgb(0xCB9159), grain), lid, 0.006);
        // The cushion.
        float2 u = q - float2(0, -0.036); float cushion = box(u, float2(0.322, 0.0075)) - 0.0125 - 0.0012 * sin(u.x * 60);
        shade(cushion, 0.010, 0.5); put(rgb(0x47706A) * (0.86 + 0.18 * noise(u * float2(420, 500))) * (1 - 0.35 * smoothstep(0.0022, 0.0, abs(u.y - 0.004))), cushion, 0.012);
        // Pillows at the left.
        float2 a = mul(turn(-0.16), q - float2(-0.262, -0.098)); float pillow = box(a, float2(0.040, 0.036)) - 0.013 + 0.006 * cos(a.x * 38) * cos(a.y * 40);
        shade(pillow, 0.016, 0.5); put(lerp(rgb(0xD8B26A), rgb(0xF0D9A6), step(0.5, frac((a.x + a.y) * 30)) * 0.55) * (0.88 + 0.2 * noise(a * 500)), pillow, 0.022);
        a = mul(turn(0.10), q - float2(-0.196, -0.086)); pillow = box(a, float2(0.031, 0.026)) - 0.012 + 0.005 * cos(a.x * 45) * cos(a.y * 48);
        shade(pillow, 0.014, 0.5); put(rgb(0xA83E34) * (0.86 + 0.2 * noise(a * 500)) + rgb(0xF2DDB6) * 0.75 * inside(max(abs(abs(a.x) + abs(a.y) - 0.020) - 0.0022, 0), Px), pillow, 0.018);

        // The cat, curled up. It breathes, and now and then its ear or the tip of its tail moves.
        float breath = 0.5 + 0.5 * sin(t * 1.15), dream = smoothstep(0.965, 1.0, sin(t * 0.37)) * sin(t * 19);
        float2 c = q - float2(0.045, -0.0500); c.y += 0.0;
        float back = 0.037 + 0.0022 * breath;
        float body = max(ell(c - float2(0, -0.022), float2(0.074, back)), c.y - 0.0015);
        body = smin(body, max(ell(c - float2(0.036, -0.021), float2(0.039, 0.0335 + 0.0014 * breath)), c.y - 0.0015), 0.012);
        float fur = noise(c * float2(520, 260)) * 0.5 + noise(c * float2(260, 620)) * 0.5;
        float stripe = smoothstep(0.35, 0.75, sin(c.x * 190 + 9 * (c.y + 0.03) * (c.x * 60) + 2 * noise(c * 60)) * 0.5 + 0.5) * smoothstep(-0.008, -0.026, c.y);
        float3 coat = lerp(rgb(0xD98A45), rgb(0x9C4E1E), stripe * 0.75) * (0.80 + 0.35 * fur);
        shade(body, 0.014, 0.45); put(coat, body + 0.0016 * (fur - 0.5), 0.030);
        // Tail around the front, then the head on it.
        float2 e = c - float2(-0.012, 0.004); float bow = 0.014 * (1 - pow(saturate(abs(e.x) / 0.066), 2)); float tail = max(abs(e.y + bow - 0.006) - 0.0082 * smoothstep(0.078, 0.045, abs(e.x + 0.004)), abs(e.x) - 0.074);
        tail = min(tail, length(e - float2(-0.070, -0.004 - 0.003 * dream)) - 0.0072);
        A *= 1 - 0.35 * smoothstep(0.008, 0, tail) * inside(body, Px); put(lerp(rgb(0xD98A45), rgb(0x8E4418), step(0.55, frac(e.x * 46)) * 0.7) * (0.82 + 0.3 * fur), tail, 0.009); put(rgb(0xF3E2CC), length((e - float2(-0.071, -0.004 - 0.003 * dream)) * float2(1, 1.1)) - 0.0060, 0.006);
        float2 f = mul(turn(0.16), c - float2(-0.043, -0.0215 - 0.0008 * breath));
        float ear = max(max(-f.y - 0.0345, f.y + 0.010), abs(abs(f.x + 0.0005 * dream) - 0.0145) - 0.0100 * saturate((f.y + 0.0335) / 0.018));
        shade(min(ell(f, float2(0.0255, 0.0205)), ear), 0.009, 0.45);
        put(rgb(0xB8662C) * (0.85 + 0.3 * fur), ear, 0.004); put(rgb(0xE0A08C), ear + 0.0034, 0.003);
        put(lerp(coat, rgb(0xDD9450), 0.6) * lerp(1, 0.62, smoothstep(0.55, 0.9, sin(f.x * 620) * 0.5 + 0.5) * smoothstep(-0.006, -0.014, f.y)), ell(f, float2(0.0255, 0.0205)), 0.016);
        put(rgb(0xF6E8D6) * (0.88 + 0.2 * fur), min(ell(f - float2(-0.0048, 0.0095), float2(0.0082, 0.0066)), ell(f - float2(0.0048, 0.0095), float2(0.0082, 0.0066))), 0.006);
        float2 eye = float2(abs(f.x) - 0.0112, f.y - 0.0012); float lid2 = max(abs(length(eye - float2(0, -0.0035)) - 0.0058) - 0.0006, 0.0008 - eye.y);
        A = lerp(A, rgb(0x2A1408), inside(lid2, Px)); A = lerp(A, rgb(0xC46A62), inside(max(abs(f.x) + (f.y - 0.0048) * 0.9 - 0.0028, 0.0040 - f.y), Px));
        [unroll] for (int w = 0; w < 3; w++) { float2 z = float2(abs(f.x) - 0.010, f.y - 0.0085 - w * 0.0018); A = lerp(A, 0.9, 0.55 * inside(max(abs(z.y - z.x * (0.10 * (w - 1))) - 0.00022, max(-z.x, z.x - 0.021)), Px)); }

        // Books that lie there, and a cup that steams.
        float2 b = q - float2(0.205, -0.058);
        [unroll] for (int i = 0; i < 4; i++)
        {
            float2 g = b - float2(0.004 * sin(i * 2.7), -0.0135 * i); float wide = 0.044 - 0.004 * hash1(i + 2), d = box(g, float2(wide, 0.0060)) - 0.0008;
            float3 dye = i == 0 ? rgb(0x2F4E6E) : i == 1 ? rgb(0xA3392E) : i == 2 ? rgb(0xD0A24A) : rgb(0x3F6B4B);
            shade(d, 0.006, 0.4); put(dye, d, 0.003); put(rgb(0xF0E4CC) * (0.75 + 0.25 * sin(g.y * 3200)), box(g - float2(0.004, 0), float2(wide - 0.004, 0.0042)), 0.001); A = lerp(A, rgb(0xF2D58A) * 0.8, inside(box(g + float2(wide * 0.93, 0), float2(0.0016, 0.0064)), Px));
        }
        float2 m = b - float2(0.004, -0.0632); float cup = max(abs(m.x) - 0.0165 + 0.0010 * smoothstep(0, 0.018, m.y), abs(m.y) - 0.0165), handle = abs(length((m - float2(0.0185, 0.000)) * float2(1, 0.85)) - 0.0088) - 0.0022;
        shade(min(cup, handle), 0.010, 0.4); put(rgb(0xE9DCC4), handle, 0.002); put(lerp(rgb(0xF2E8D4), rgb(0xB8433A), step(abs(m.y - 0.004), 0.0042)), cup, 0.012); if (cup < 0) Gloss = 0.25;
        float rise = saturate(-(m.y + 0.017) / 0.115);
        if (m.y < -0.016 && rise < 1) { float x = m.x + 0.010 * sin(rise * 7 - t * 0.8) * rise + (noise(float2(rise * 5 - t * 0.35, 3)) - 0.5) * 0.028 * rise; E += float3(0.75, 0.70, 0.66) * 0.16 * exp(-pow(x / (0.005 + 0.012 * rise), 2)) * (1 - rise) * smoothstep(0, 0.1, rise) * smoothstep(0.25, 0.7, clouds(float2(x * 70, rise * 6 - t * 0.6), 3)); }
        // A blanket over the edge.
        float2 k = q - float2(0.292, 0.0); float drop = max(abs(k.x + 0.004 * sin(k.y * 40)) - 0.036, max(-0.052 - k.y, k.y - 0.072 - 0.0025 * sin(k.x * 700)));
        shade(drop, 0.012, 0.45); float wool = sin(k.x * 780) * sin(k.y * 620); put(lerp(rgb(0xE6DAC2), rgb(0x6A8FA0), step(0.70, frac(k.y * 21))) * (0.84 + 0.16 * wool), drop, 0.006);
    }

    // ---- A shelf full of books at the right ----
    {
        float2 q = p - float2(0.875, 0.44); float shelf = box(q, float2(0.125, 0.385)) - 0.003;
        shade(shelf, 0.040, 0.55);
        put(lerp(rgb(0x5C381F), rgb(0x9A663A), clouds(float2(q.x * 90, q.y * 5), 4)), shelf, 0.006);
        if (shelf < -0.004)
        {
            float y = (q.y + 0.375) / 0.150, row = floor(y), f = frac(y) * 0.150; float in_ = box(float2(q.x, f - 0.069), float2(0.114, 0.069));
            put(rgb(0x24150D), in_, 0.0005); A *= lerp(0.55, 1, smoothstep(0, 0.02, f)); N = 0;
            float x = q.x * 74 + row * 13, n = floor(x + 0.32 * sin(floor(x) * 2.1)); float2 r = hash2(float2(n, row + 4)); float x2 = frac(x + 0.32 * sin(floor(x) * 2.1)) - 0.5, tall = 0.078 + 0.044 * r.x;
            float lean = r.y > 0.90 ? 0.14 : 0; float bk = max(abs(x2 + lean * (0.138 - f) * 30 * 0.1) / 74 - 0.0061, 0.138 - f - tall);
            float gone = step(hash1(floor(n / 6) + row * 3.7), 0.20);
            float pick = frac(r.x * 7.7 + r.y * 3.1); float3 dye = pick < 0.17 ? rgb(0x7E2B26) : pick < 0.33 ? rgb(0x2E4A66) : pick < 0.48 ? rgb(0x3E5E44) : pick < 0.63 ? rgb(0xC39A54) : pick < 0.78 ? rgb(0xD9C8A6) : pick < 0.9 ? rgb(0x5E4470) : rgb(0xA85A2C);
            if (in_ < 0 && gone < 0.5) { put(dye * (0.85 + 0.2 * noise(q * 600)), bk, 0.004); float gold = min(abs(0.138 - f - tall * 0.82), abs(0.138 - f - tall * 0.74)); A = lerp(A, rgb(0xF0CF80), inside(max(gold - 0.0009, bk), Px) * step(0.4, r.y)); }
            if (in_ < 0 && gone > 0.5)
            {
                // Where no books are: a plant, or a small globe.
                float2 g = float2(((x / 6 - floor(n / 6)) - 0.55) * 6 / 74, f - 0.138);
                if (fmod(row, 2) < 1) { float leaf = 1; [unroll] for (int i = 0; i < 6; i++) { float a = (i - 2.5) * 0.42 + 0.05 * sin(t * 0.5 + i); float2 l = mul(turn(a), g - float2(0, -0.030)); leaf = min(leaf, ell(l - float2(0, -0.028), float2(0.0065, 0.026))); } put(rgb(0x4E8A4E) * (0.8 + 0.3 * noise(g * 200)), leaf, 0.006); put(rgb(0xC97A50), max(abs(g.x) - 0.017 + (g.y + 0.032) * -0.12, abs(g.y + 0.016) - 0.016), 0.010); }
                else { float2 l = g - float2(0, -0.045); put(rgb(0xB88A4A), min(abs(length(l) - 0.0315) - 0.0014, box(g - float2(0, -0.005), float2(0.016, 0.004))), 0.002); put(lerp(rgb(0x3F7FA0), rgb(0x8FAF6A), step(0.5, clouds(l * 45 + float2(t * 0.02, 0), 3))), length(l) - 0.027, 0.024); }
            }
            A = lerp(A, lerp(rgb(0x6A4225), rgb(0xA97243), noise(float2(q.x * 60, row))), inside(max(0.139 - f, -1), Px)); 
        }
    }

    // ---- The fireplace ----
    float flick = 0.86 + 0.16 * noise(float2(t * 3.1, 1)) + 0.10 * noise(float2(t * 7.3, 5));
    {
        float2 q = p - float2(Hearth.x, 0.62); float wide = 0.232 - 0.0, body = box(q - float2(0, 0.012), float2(wide, 0.222)), chimney = box(q - float2(0, -0.41), float2(0.172 + 0.012 * smoothstep(-0.30, -0.18, q.y), 0.205));
        float all = min(body, chimney);
        shade(all, 0.045, 0.55);
        if (all < Px)
        {
            // Stones of the field, each with its own colour and rounded, with mortar between them.
            float2 g = q * float2(16.5, 21); float2 i = floor(g); float best = 9, next = 9; float2 who = 0, to = 0;
            [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++) { float2 c = i + float2(x, y), o = c + 0.5 + float2(0.5 * abs(fmod(c.y, 2)) - 0.25, 0) + (hash2(c + 3) - 0.5) * 0.50; float2 d = (g - o) * float2(0.86, 1.1); float l = dot(d, d); if (l < best) { next = best; best = l; who = c; to = d; } else next = min(next, l); }
            float gap = sqrt(next) - sqrt(best); float2 r = hash2(who + 11);
            float3 stone = lerp(rgb(0x6E6862), rgb(0xA79C8E), r.x); stone = lerp(stone, rgb(0x9A6E54), step(0.74, r.y) * 0.6); stone *= 0.70 + 0.55 * clouds(q * 46 + who * 3, 4);
            put(lerp(rgb(0x3A322C), stone, smoothstep(0.03, 0.17, gap)), all, 0.006); if (all < 0) N = to * 1.25 * smoothstep(0.55, 0.05, gap) * 1.2;
        }
        // The mouth, with an arch, and soot in it.
        float2 m = q - float2(0, 0.075); float mouth = max(abs(m.x) - 0.148, m.y > -0.055 ? m.y - 0.150 : length(float2(m.x * 0.62, m.y + 0.055)) - 0.0918), arch = m.y < -0.040 ? abs(length(float2(m.x * 0.62, m.y + 0.055)) - 0.107) - 0.0150 : 1;
        float key = frac(atan2(m.x * 0.62, -(m.y + 0.055)) * 4.6 + 0.5); put(lerp(rgb(0x7C6A5C), rgb(0xB59C86), hash1(floor(atan2(m.x * 0.62, -(m.y + 0.055)) * 4.6 + 0.5))) * smoothstep(0, 0.09, min(key, 1 - key)) * (0.75 + 0.4 * noise(q * 130)), max(arch, abs(m.x) - 0.172), 0.008);
        put(rgb(0x17100D), mouth, 0.0005);
        if (mouth < 0)
        {
            float2 b = m * float2(20, 32); b.x += 0.5 * fmod(floor(b.y), 2); float brick = min(min(frac(b.x), 1 - frac(b.x)) * 1.6, min(frac(b.y), 1 - frac(b.y)));
            A = lerp(rgb(0x120C0A), rgb(0x5E3426), smoothstep(0.04, 0.16, brick) * (0.55 + 0.4 * hash(floor(b)))) * lerp(0.30, 1, smoothstep(-0.12, 0.10, m.y)); N = float2(0, 0);
            // An iron grate with logs on it.
            float2 l = p - Hearth;
            float coals = clouds(l * 70 + float2(0, t * 0.05), 3), bed = max(abs(l.x) - 0.108, abs(l.y - 0.057 - 0.010 * coals) - 0.017);
            put(rgb(0x1A1210), bed, 0.004); E += inside(bed, Px) * float3(1.6, 0.36, 0.05) * smoothstep(0.40, 0.72, coals + 0.06 * sin(t * 0.9 + l.x * 40)) * flick * 0.85;
            [unroll] for (int i = 0; i < 3; i++)
            {
                float2 g = mul(turn(i == 0 ? 0.07 : i == 1 ? -0.20 : 0.24), l - (i == 0 ? float2(0, 0.036) : i == 1 ? float2(-0.030, 0.010) : float2(0.036, 0.008))); float d = box(g, float2(i ? 0.066 : 0.098, 0.0085)) - 0.0060;
                float bark = clouds(float2(g.x * 34 + i * 9, g.y * 210), 3), burnt = smoothstep(0.40, 0.62, noise(g * float2(46, 90) + i * 7 + t * 0.04) + 0.35 * exp(-abs(g.y - 0.010) * 160));
                put(lerp(rgb(0x4A2C18), rgb(0x8A5A34), bark), d, 0.013); E += inside(d, Px) * float3(1.7, 0.42, 0.06) * burnt * 0.75 * flick; 
                put(rgb(0xC79A62) * (0.7 + 0.3 * sin(length(g - float2(0.070, 0)) * 1500)), length((g - float2(i ? 0.071 : 0.103, 0)) * float2(2.1, 1)) - 0.0128, 0.003);
            }
            // Flames, large behind and small before.
            float f = 0; f = max(f, flame(l - float2(-0.006, 0.030), t, 0.088, 0.170, 1) * 0.80); f = max(f, flame(l - float2(-0.058, 0.036), t * 1.12, 0.040, 0.105, 2) * 0.90); f = max(f, flame(l - float2(0.052, 0.036), t * 1.07, 0.042, 0.115, 3) * 0.90); f = max(f, flame(l - float2(0.012, 0.046), t * 1.25, 0.030, 0.075, 4));
            float3 hot = lerp(float3(0.85, 0.10, 0.010), float3(1.5, 0.52, 0.060), smoothstep(0.10, 0.50, f)); hot = lerp(hot, float3(1.75, 1.02, 0.30), smoothstep(0.50, 1.0, f)); 
            E = lerp(E, hot * 0.95, smoothstep(0.02, 0.34, f) * 0.90); A *= 1 - 0.6 * smoothstep(0.02, 0.3, f);
            E += float3(1.0, 0.30, 0.05) * 0.16 * exp(-length(l * float2(1, 0.8)) * 15) * flick;
            // Sparks that go up.
            [unroll] for (int s = 0; s < 7; s++) { float2 r = hash2(float2(s, 3.3)); float u = frac(t * (0.16 + 0.17 * r.x) + r.y), n2 = floor(t * (0.16 + 0.17 * r.x) + r.y); float2 at = float2((hash1(n2 + s * 7) - 0.5) * 0.13 + 0.022 * sin(u * 9 + s) * u, 0.02 - 0.20 * u), e = l - at; E += float3(1.8, 0.75, 0.18) * exp(-dot(e, e) / (Px * Px * 1.1 + 6e-7)) * (1 - u) * 1.5; }
        }
        // The stone it stands on.
        float slab = box(q - float2(0, 0.232), float2(0.272, 0.0135)) - 0.003; shade(slab, 0.018, 0.5); put(lerp(rgb(0x5E5852), rgb(0x9C9184), clouds(q * float2(20, 60), 4)), slab, 0.007);
        // The mantel, and what is on it.
        float2 b = q - float2(0, -0.205); float shelf = box(b, float2(0.268, 0.0155)) - 0.002; shade(shelf - 0.004, 0.050, 0.6);
        float2 x3 = float2(abs(b.x) - 0.205, b.y - 0.034); put(rgb(0x5A3820), max(abs(x3.x) - 0.014, max(abs(x3.y) - 0.022, x3.y - 0.012 + abs(x3.x) * 0.4)), 0.006);
        put(lerp(rgb(0x6A4022), rgb(0xB67A46), clouds(float2(b.x * 4, b.y * 120), 4)), shelf, 0.008);
        // A picture of mountains in the evening, in an old frame.
        float2 g = q - float2(0, -0.420); float outer = box(g, float2(0.110, 0.080)); shade(outer - 0.003, 0.022, 0.55); put(rgb(0xB08A46) * (0.75 + 0.4 * noise(g * 160)), outer, 0.009); put(rgb(0x6E5226), box(g, float2(0.098, 0.068)), 0.003);
        float inner = box(g, float2(0.094, 0.064));
        if (inner < Px) { float3 pic = lerp(rgb(0x47538A), rgb(0xF0B27E), smoothstep(-0.064, 0.012, g.y)); pic = lerp(pic, rgb(0xFFE7B4), inside(length(g - float2(0.034, -0.012)) - 0.0105, Px)); [unroll] for (int i = 0; i < 3; i++) { float e = 0.006 + 0.020 * i - 0.062 * pow(noise(float2(g.x * (34 - 7 * i) + i * 7 + 2, i + 5)), 1.3); pic = lerp(pic, i == 0 ? rgb(0x7E6E9E) : i == 1 ? rgb(0x4E5480) : rgb(0x2C4450), inside(e - g.y, Px)); } pic *= 0.86 + 0.22 * noise(g * float2(300, 420)); A = lerp(A, pic, inside(inner, Px)); N *= 1 - inside(inner, Px); }
        // Candles, with a small light each.
        [unroll] for (int i2 = 0; i2 < 4; i2++)
        {
            float2 at = float2(i2 == 0 ? -0.218 : i2 == 1 ? -0.186 : i2 == 2 ? 0.176 : 0.222, 0); float tall = i2 == 0 ? 0.050 : i2 == 1 ? 0.032 : i2 == 2 ? 0.042 : 0.060; float2 c = b - at + float2(0, 0.0175);
            float wax = box(c - float2(0, -tall * 0.5), float2(0.0088, tall * 0.5)) - 0.001; shade(wax, 0.008, 0.3); put(lerp(rgb(0xF4E6C8), rgb(0xFFC98A), smoothstep(-tall, -tall + 0.022, c.y) * -1 + 1), wax, 0.009);
            float2 f = c - float2(0.0010 * sin(t * 2.1 + i2 * 3), -tall - 0.0100); f.x += (noise(float2(t * 2.4, i2 * 9)) - 0.5) * 0.004 * saturate(-f.y * 90 + 0.4);
            float drop = length(f * float2(1.9 + max(0, -f.y) * 60, 0.86)) - 0.0068; float live = 0.88 + 0.2 * noise(float2(t * 3.3, i2 * 5));
            E += float3(1.9, 1.10, 0.38) * inside(drop, Px * 1.5) * live + float3(1.0, 0.46, 0.13) * (exp(-length(f) * 75) * 0.42 + exp(-length(f) * 17) * 0.075) * live;
        }
        // A garland of fir under the mantel.
        float sag = 0.026 + 0.026 * (1 - pow(frac((b.x + 0.268) / 0.1786) * 2 - 1, 2)); float2 z = float2(b.x, b.y - sag); if (abs(b.x) < 0.27 && abs(z.y) < 0.03)
        {
            float needle = abs(z.y) - 0.0085 - 0.0060 * noise(float2(z.x * 300, z.y * 160 + 3)); shade(needle, 0.010, 0.45); put(lerp(rgb(0x1E4028), rgb(0x4C7A44), noise(z * float2(420, 300))), max(needle, abs(b.x) - 0.266), 0.008);
            float bx = b.x / 0.031, n = floor(bx); float2 o = float2((frac(bx) - 0.5) * 0.031, z.y - 0.004 * sin(n * 2.4)); float live = 0.75 + 0.25 * sin(t * (0.8 + 0.4 * hash1(n)) + n * 2);
            if (abs(b.x) < 0.262) { E += float3(1.7, 0.95, 0.34) * inside(length(o) - 0.0027, Px) * live + float3(1.0, 0.48, 0.14) * exp(-length(o) * 150) * 0.38 * live; }
        }
    }
    // A basket with wood beside it.
    {
        float2 q = p - float2(-0.735, 0.800); float basket = max(abs(q.x) - 0.070 + 0.10 * (q.y), abs(q.y - 0.020) - 0.046) ; float logs = 9; float ring = 0;
        [unroll] for (int i = 0; i < 6; i++) { float2 c = q - float2(-0.050 + 0.0245 * (i % 5) + 0.012 * (i / 5) , -0.038 - 0.020 * (i % 2) - 0.030 * (i / 5)); float d = length(c) - 0.0168; if (d < logs) { logs = d; ring = length(c); } }
        shade(min(basket, logs), 0.030, 0.5); put(lerp(rgb(0xC99A62), rgb(0xE6C592), 0.5 + 0.5 * sin(ring * 1700)), logs, 0.003); A = lerp(A, rgb(0x5A3A22), inside(-logs - 0.0028, Px) * inside(logs, Px));
        float weave = sin(q.x * 330 + PI * floor(q.y * 85)) * 0.5 + 0.5; put(lerp(rgb(0x6A4524), rgb(0xC08C52), weave) * (0.7 + 0.3 * sin(frac(q.y * 85) * PI)), basket, 0.010);
    }

    // ---- Lamps on a string ----
    float strings = 0;
    [unroll] for (int k = 0; k < 2; k++)
    {
        float each = 0.62 + 0.10 * k, x = p.x / each + 0.31 * k + 0.17, f = frac(x) * 2 - 1, y = 0.052 + (0.052 + 0.022 * k) * (1 - f * f) + 0.0012 * sin(t * 0.6 + x * 4), slope = -4 * f * (0.052 + 0.022 * k) / each;
        float d = abs(p.y - y) / sqrt(1 + slope * slope) - 0.0011; A = lerp(A, 0.02, inside(d, Px)); 
        float n = floor(p.x / 0.052 + k * 0.5); float2 o = float2(p.x - (n + 0.5 - k * 0.5) * 0.052, 0); float xx = ((n + 0.5 - k * 0.5) * 0.052) / each + 0.31 * k + 0.17, ff = frac(xx) * 2 - 1; o.y = p.y - (0.052 + (0.052 + 0.022 * k) * (1 - ff * ff)) - 0.0105;
        float live = 0.80 + 0.20 * sin(t * (0.5 + hash1(n + k * 7)) + n * 1.7), bulb = length(o * float2(1, 0.80)) - 0.0050;
        A = lerp(A, 0.03, inside(box(o - float2(0, -0.0078), float2(0.0026, 0.0030)), Px));
        E += (float3(1.9, 1.18, 0.50) * inside(bulb, Px * 1.4) + float3(1.0, 0.50, 0.15) * (exp(-max(bulb, 0) * 125) * 0.26 + exp(-max(bulb, 0) * 24) * 0.034)) * live;
        strings += exp(-abs(p.y - y) * 7) * 0.5;
    }

    // ---- Light ----
    float2 to = Hearth + float2(0, -0.02) - p; float far = length(to * float2(0.86, 1.12)); float2 way = to / max(length(to), 1e-3);
    float fall = flick / (1 + pow(far / 0.235, 2)) * 1.9;
    float lit = saturate(0.62 + 0.60 * dot(way, N));
    float3 warm = float3(1.0, 0.44, 0.145) * fall * lit * 1.35;
    // The window gives a little blue by night and much light by day, most to what is near it and below.
    float2 win = Pane - p; float wf = length(win * float2(0.9, 0.8)); float3 cool = lerp(float3(0.16, 0.26, 0.55), float3(0.72, 0.80, 0.92), day) * lerp(0.42, 1.0, day) / (1 + pow(wf / 0.30, 2)) * saturate(0.70 + 0.5 * dot(win / max(length(win), 1e-3), N));
    float3 lamps = float3(1.0, 0.58, 0.24) * (0.22 * strings * saturate(0.75 - 0.5 * N.y) + 0.10);
    float3 c = A * (warm * 1.25 + cool + lamps + float3(0.050, 0.040, 0.052));
    // The floor shines a little where the fire stands over it.
    c += Gloss * float3(1.0, 0.42, 0.12) * flick * 0.60 * exp(-abs(p.x - Hearth.x) * 6.5) * exp(-max(p.y - 0.842, 0) * 9) * (0.6 + 0.4 * noise(float2(p.x * 40, p.y * 9)));
    c += E;
    // Dust in the light of the fire.
    [unroll] for (int j = 0; j < 2; j++) { float2 g = p * (8 + 5 * j) + float2(t * 0.05, -t * 0.03 * (1 + j)) + j * 9, i = floor(g), r = hash2(i); float2 e = frac(g) - 0.5 - 0.35 * float2(sin(t * r.x * 0.9 + r.y * 40), cos(t * r.y * 0.8 + r.x * 40)); c += float3(1.0, 0.55, 0.22) * exp(-dot(e, e) * 2600) * step(0.62, r.y) * 0.32 * fall; }
    float2 o = v.uv - 0.5; c *= 1 - 0.75 * dot(o, o);
    return shown(c * 1.28, v.at.xy);
}
