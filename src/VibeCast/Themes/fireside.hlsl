// A cabin in the evening: a fire of logs, a cat asleep at the window, and outside the weather of the season at this hour. How light falls in the room was worked out
// ahead of time, see tools/Rooms: from the fire, from lamps and candles, from small lamps on a string, and from the window. The fire was simulated as gas that burns.
// Here all of it comes together, and what is alive moves.
Texture2D<float4> FireLit : register(t1);  // Light of the fire, and how near things are: 2 through their distance in metres.
Texture2D<float4> LampLit : register(t2);  // Light of lamps and candles, and where one sees out of the window.
Texture2D<float4> BulbLit : register(t3);  // Light of the small lamps,
Texture2D<float4> DayLit : register(t4);   // and of the window, if the sky were white.
Texture2D<float4> Flames : register(t5);   // 192 moments of the fire, three in each of 8 by 8 fields.
Texture2D<float4> View : register(t6);     // Outside: how light falls, how much snow lies there (trees below a half, ground above it), and how far away it is.
Texture2D<float4> Cat : register(t7);      // The cat, once for each of the four lights: all of it, its head in 32 poses and its tail in 24.

// Where things are in the pictures, written by finish.py.
static const float4 FireBox = float4(0.24996, 0.60231, 0.36837, 0.79259), Pane = float4(0.59536, 0.20342, 0.85481, 0.54601), Mouth = float4(0.30051, 0.68619, 0.087495, 0.061743);
static const float2 Candle[4] = { float2(0.12649, 0.37758), float2(0.14858, 0.40019), float2(0.43477, 0.39212), float2(0.46009, 0.36626) }, CupAt = float2(0.8398, 0.64568);
static const float4 CatBox = float4(0.672135, 0.619444, 0.116667, 0.0888889);

float3 light(float3 e) { return (exp2(e * 9.00282) - 1) / 64; } // log2(1 + 64 * 8), as in kit.py.

// ---- Outside ----

float3 outside(float2 u, float t, float px)
{
    float h = Sun.w, day = smoothstep(-6, 10, h), dusk = exp(-pow(max(abs(h - 1), 0) / 7, 2)), night = 1 - day;
    float s = fmod(Time.z + 0.3, 4), winter = saturate(1.6 - 2 * abs(s - 3.5)), autumn = saturate(1.5 - 2 * abs(s - 2.5)), spring = saturate(1.5 - 2 * abs(s - 0.5)), wet = max(autumn, spring * 0.8) * (1 - winter);
    float3 top = lerp(rgb(0x060E26), rgb(0x5C93CC), day), low = lerp(rgb(0x1C3560), rgb(0xCFE0EC), day);
    top = lerp(top, rgb(0x33306A), dusk * 0.75); low = lerp(low, rgb(0xF08E5E), dusk * 0.85); top = lerp(top, lerp(rgb(0x0C1422), rgb(0x7A8C9E), day), wet * 0.7); low = lerp(low, lerp(rgb(0x1A2A3E), rgb(0xA6B3BE), day), wet * 0.6);
    float3 c = lerp(top, low, smoothstep(0.0, 0.52, u.y));
    float2 q = u * float2(4.0 / 3, 1); c += stars(q * 30 + 7, 0.24, t) * 0.55 * night * (1 - wet * 0.85) * (1 - dusk) * smoothstep(0.45, 0.1, u.y);
    float2 m = (q - float2(0.97, 0.13)) / 0.036; float2 f = moonface(m, 0.42, px / 0.036); float veil = clouds(float2(q.x * 3 + t * 0.006, q.y * 8), 4);
    c = lerp(c, float3(1.0, 0.95, 0.84) * f.x * 1.4, f.y * night * (1 - wet)); c += float3(0.40, 0.52, 0.85) * (exp(-length(m) * 0.36) * 0.24 + exp(-length(m) * 0.11) * 0.06) * night * (1 - wet);
    c = lerp(c, lerp(low * 0.75, float3(0.95, 0.93, 0.92), day * 0.8), smoothstep(0.50, 0.78, veil) * 0.45 * smoothstep(0.5, 0.1, u.y));
    // Hills and firs, as light falls on them.
    float4 v = View.SampleLevel(Clamp, u, 0); float far = v.b, there = smoothstep(1.0, 0.90, far); bool ground = v.g > 0.5; float up = ground ? (v.g - 0.55) / 0.45 : v.g / 0.45;
    float3 tree = lerp(rgb(0x2E5636), rgb(0x4A5A30), autumn * 0.6), land = lerp(lerp(rgb(0x6C9450), rgb(0x86A85A), spring), rgb(0xA08048), autumn); float lies = winter * (ground ? 1 : smoothstep(0.30, 0.80, up) * 0.85); float3 what = lerp(ground ? land * (0.8 + 0.4 * noise(u * float2(260, 420))) : tree, rgb(0xF0F4FB), lies);
    float lit = v.r * v.r * 1.5; float3 sky = lerp(float3(0.105, 0.165, 0.36), float3(0.92, 0.94, 0.98), day); sky = lerp(sky, float3(0.70, 0.42, 0.40), dusk * 0.7) * lerp(1, 0.75, wet);
    c = lerp(c, lerp(what * lit * sky * 1.25, lerp(low, sky * 0.6, 0.15), smoothstep(0.10, 0.95, far) * lerp(0.62, 0.90, wet)), there);
    // Lanterns along the path, and their light on the ground.
    float glow = lerp(0.22, 1, night);
    [unroll] for (int k = 0; k < 3; k++)
    {
        float2 at = k == 0 ? float2(0.640, 0.790) : k == 1 ? float2(0.455, 0.625) : float2(0.505, 0.560); float big = k == 0 ? 1 : k == 1 ? 0.48 : 0.30; float2 l = (u - at) * float2(4.0 / 3, 1) / big;
        c = lerp(c, 0.010, inside(box(l - float2(0, 0.050), float2(0.0030, 0.048)), px / big)); c = lerp(c, 0.010, inside(max(abs(l.x) + (l.y + 0.020) * 0.8 - 0.014, abs(l.y + 0.014) - 0.005), px / big));
        float live = 0.93 + 0.07 * sin(t * (2.3 + k) + k * 5); c += float3(1.0, 0.52, 0.16) * glow * live * (inside(box(l - float2(0, -0.001), float2(0.0065, 0.0080)), px / big) * 2.6 + exp(-length(l) * 34) * 0.85 + (ground ? 0.55 * lit * exp(-length((l - float2(0.0, 0.10)) * float2(0.8, 2.6)) * 9) : 0.10 * exp(-length(l) * 9) * there));
    }
    // Snow in depths, each column of air at its own speed.
    [branch] if (winter > 0.01) [unroll] for (int i = 0; i < 5; i++)
    {
        float z = 64 - i * 11; float2 w = float2(q.x + 0.014 * sin(t * 0.3 + q.y * 7 + i) - t * 0.006, q.y) * z * 0.62 + i * 7.7; float column = floor(w.x), own = hash1(column + i * 19);
        w.y -= frac(t * (0.028 + 0.012 * i) * (0.75 + 0.6 * own) * z / 64 + own) * 64; float2 j = float2(column, floor(w.y)); j.y -= 64 * floor(j.y / 64); float2 r = hash2(j + i * 37), e = frac(w) - 0.5 - (hash2(j.yx + 5) - 0.5) * 0.6; float size = 0.022 + 0.040 * r.y * r.y + 0.006 * i, soft = size + px * z * 0.35;
        c = lerp(c, lerp(float3(0.42, 0.52, 0.80), 1.05, day), exp(-dot(e, e) / (soft * soft)) * (size / soft) * step(r.x, 0.30 + 0.03 * i) * winter * (0.36 + 0.08 * i));
    }
    // Rain, and drops that run down the glass and show the world upside down.
    [branch] if (wet > 0.01)
    {
        [unroll] for (int a = 0; a < 2; a++) { float2 w = float2((q.x + q.y * 0.10) * (56 + 30 * a), q.y * 2.4 - t * (3.1 + a)); w.y += hash1(floor(w.x) + a * 9) * 9; float2 r = hash2(floor(w) + a * 5); c += lerp(0.05, 0.20, day) * float3(0.8, 0.9, 1.1) * step(r.x, 0.22) * smoothstep(0.5, 0.1, abs(frac(w.x) - 0.5)) * smoothstep(0, 0.6, frac(w.y)) * step(frac(w.y), 0.7) * wet; }
        [unroll] for (int b = 0; b < 2; b++) { float z = 17 + 13 * b; float2 w = q * float2(z, z * 0.42); float col = floor(w.x), r0 = hash1(col + b * 41), run = t * (0.05 + 0.10 * r0); w.y -= run + 0.22 * sin(run * 7 + r0 * 30) + r0 * 9; float2 r = hash2(float2(col, floor(w.y) + b)), e = float2(frac(w.x) - 0.5 - (r.x - 0.5) * 0.4, (frac(w.y) - 0.7) / 0.42); float d = length(e * float2(1, e.y < 0 ? 0.55 : 1)) - 0.09 - 0.07 * r.y, on = step(r.x, 0.5) * wet; c = lerp(c, lerp(low, top, saturate(0.5 - e.y * 3)) * 0.8 + float3(1, 0.6, 0.3) * 0.06, inside(d, px * z * 1.4) * on * 0.85); c += 0.30 * exp(-dot(e + float2(0.04, 0.05), e + float2(0.04, 0.05)) * 1500) * on * (0.3 + day); }
    }
    // Fireflies on warm nights.
    float warm = saturate(1.4 - 2 * abs(s - 1.5)) * night; [branch] if (warm > 0.01) { float2 w = q * 9, n = floor(w), r = hash2(n + 3); float2 e = frac(w) - 0.5 - 0.3 * float2(sin(t * 0.5 + r.x * 40), cos(t * 0.4 + r.y * 40)); c += float3(0.8, 1.0, 0.25) * exp(-dot(e, e) * 420) * saturate(sin(t * (0.7 + r.x) + r.y * 60)) * step(r.x, 0.55) * step(0.48, u.y) * warm * 1.5; }
    return c;
}

// ---- The cat ----

struct Sleeper { float2 at; float inside, ear, turned, tail; int pose; };

/// What the cat does at this moment. It breathes, and now and then an ear twitches, the end of its tail rises, or it lays its head down the other way.
/// Time is cut into pieces, and chance says for each whether something happens in it, when and how much, so that it never repeats.
Sleeper sleeper(float2 at, float t)
{
    Sleeper s; s.at = (at - CatBox.xy) / CatBox.zw * float2(448, 192); s.inside = 0; s.ear = s.turned = s.tail = 0; s.pose = 0;
    float2 e = min(s.at, float2(448, 192) - s.at); s.inside = min(smoothstep(1, 14, min(e.x, e.y)), smoothstep(1, 90, s.at.x)); if (s.inside <= 0) return s;
    // The head: each piece of time has a side that it lies on.
    float n = floor(t / 53), r = hash1(n + 3.7), u = t - n * 53 - 6 - 40 * r, way = u / (2.0 + 1.2 * hash1(n + 8.1)); way = saturate(way); way = way * way * way * (way * (way * 6 - 15) + 10);
    s.turned = lerp(step(0.5, hash1(n - 1 + 0.31)), step(0.5, hash1(n + 0.31)), way);
    // An ear, once or twice, quickly back and slower to the front.
    float n1 = floor(t / 11), a = t - n1 * 11 - 1 - 8 * hash1(n1 + 5.3), twice = step(0.55, hash1(n1 + 6.7)); float2 j = float2(a, a - 0.34); j = smoothstep(0, 0.07, j) * smoothstep(0.30, 0.09, j);
    s.ear = max(j.x, j.y * 0.8 * twice) * (0.45 + 0.55 * hash1(n1 + 9.9)) * step(hash1(n1 + 2.2), 0.55) * saturate(1 - 30 * min(s.turned, 1 - s.turned)); s.pose = (s.turned > 0.5 ? 2 : 0) + (hash1(n1 + 4.4) > 0.5 ? 1 : 0);
    // The end of the tail, and sometimes once more after it.
    float n2 = floor(t / 29), b = t - n2 * 29 - 1 - 22 * hash1(n2 + 1.9), again = step(0.45, hash1(n2 + 7.3)), slow = 0.75 + 0.7 * hash1(n2 + 3.1); float2 k = float2(b, b - 1.05 * slow) / slow; k = smoothstep(0, 0.45, k) * smoothstep(1.55, 0.50, k);
    s.tail = max(k.x, k.y * 0.55 * again) * (0.35 + 0.65 * hash1(n2 + 6.1)) * step(hash1(n2 + 4.9), 0.62);
    // Breath: in, a bit slower out, and a rest. Its side rises most, and its head a little.
    float p = frac(t / 3.7 + 0.35 * noise(float2(t * 0.05, 17))), breath = smoothstep(0, 0.42, p) * smoothstep(0.95, 0.42, p) * (0.75 + 0.5 * noise(float2(t * 0.08, 31)));
    float2 q = (s.at - float2(286, 100)) / float2(105, 62), h = (s.at - float2(171, 108)) / float2(42, 40); float side = exp(-dot(q, q) * 1.1), low = smoothstep(176, 120, s.at.y);
    s.at += breath * low * (float2(-q.x * 0.9, 2.9) * side + float2(0, 0.7) * exp(-dot(h, h))); return s;
}

/// One field of the picture of the cat: 0 is the whole cat, then come its heads and its tails.
float3 field(int light_, int i, float2 u)
{
    float2 at = float2(light_ % 2, light_ / 2) * float2(1024, 1184), size = i == 0 ? float2(448, 192) : i < 33 ? float2(128, 128) : float2(192, 96);
    if (i > 32) at += float2((i - 33) % 5 * 192, 704 + (i - 33) / 5 * 96); else if (i > 0) at += float2((i - 1) % 8 * 128, 192 + (i - 1) / 8 * 128);
    return light(Cat.SampleLevel(Clamp, (at + clamp(u, 0.5, size - 0.5)) / float2(2048, 2368), 0).rgb);
}
float edge(float2 u, float2 size) { float2 e = min(u, size - u); return smoothstep(1, 9, min(e.x, e.y)); }

/// The light on the cat and around it, instead of that on the empty room.
float3 asleep(Sleeper s, int light_, float3 room)
{
    if (s.inside <= 0) return room;
    float3 c = field(light_, 0, s.at); float2 h = s.at - float2(110, 50), l = s.at - float2(242, 90); float on = edge(h, float2(128, 128)), end = edge(l, float2(192, 96));
    [branch] if (on > 0 && s.ear + s.turned > 0)
    {
        float k = s.ear > 0 ? s.ear * 5 : s.turned * 11; int i = min((int)k, s.ear > 0 ? 4 : 10), first = 13 + s.pose * 5; // Before the first of a twitch comes the head as it lies.
        float3 a = s.ear > 0 ? field(light_, i == 0 ? (s.turned > 0.5 ? 12 : 1) : first + i - 1, h) : field(light_, 1 + i, h), b = field(light_, s.ear > 0 ? first + i : 2 + i, h); c = lerp(c, lerp(a, b, k - i), on);
    }
    [branch] if (end > 0 && s.tail > 0) { float k = s.tail * 23; int i = min((int)k, 22); c = lerp(c, lerp(field(light_, 33 + i, l), field(light_, 34 + i, l), k - i), end); }
    return lerp(room, c, s.inside);
}

// ---- The fire ----

float moment(float2 u, float n)
{
    // Dots of a field are softened with four looks, since the simulation is coarser than the page.
    n = fmod(n, 192); float field = floor(n / 3), part = n - 3 * field; float2 at = (float2(fmod(field, 8), floor(field / 8)) + clamp(u, 0.01, 0.99)) / 8, o = float2(0.36 / 1536, 0.36 / 1856);
    float3 a = (Flames.SampleLevel(Clamp, at + float2(-o.x, -o.y), 0).rgb + Flames.SampleLevel(Clamp, at + float2(o.x, -o.y), 0).rgb + Flames.SampleLevel(Clamp, at + float2(-o.x, o.y), 0).rgb + Flames.SampleLevel(Clamp, at + o, 0).rgb) * 0.25;
    return part < 1 ? a.r : part < 2 ? a.g : a.b;
}
float burning(float2 u, float n) { if (any(u < 0) || any(u > 1)) return 0; float f = floor(n); float a = lerp(moment(u, f), moment(u, f + 1), n - f); return pow(max(a, 0), 1 / 0.7); }

float4 Show(Point v) : SV_Target
{
    float t = Time.x; float2 p = place(v.uv); float day = smoothstep(-5, 12, Sun.w);
    // The picture covers the page. We sit there and move a little: what is near moves more than what is far.
    float wide = Size.x * Size.w; float2 q = float2(p.x * 9 / 16, p.y - 0.5) / 1.03 * (wide > 16.0 / 9 ? 16.0 / 9 / wide : 1) + 0.5;
    float2 look = float2(sin(t * 0.071) + 0.3 * sin(t * 0.17 + 1), 0.45 * sin(t * 0.057 + 2)), at = q; [unroll] for (int n = 0; n < 2; n++) at = q + look * float2(0.0100, 0.0080) * (FireLit.SampleLevel(Clamp, at, 0).a - 0.40);
    float2 still = at; float px = Size.w / 1.03;
    Sleeper cat = sleeper(at, t);
    // Hot air bends what is behind it.
    float2 f = (at - FireBox.xy) / (FireBox.zw - FireBox.xy); float over = smoothstep(-0.10, 0.25, f.x) * smoothstep(1.10, 0.75, f.x) * smoothstep(-0.25, 0.1, f.y) * smoothstep(0.85, 0.6, f.y);
    at += over * 0.0011 * float2(noise(float2(f.x * 9, f.y * 7 + t * 3.1)) - 0.5, noise(float2(f.x * 9 + 40, f.y * 7 + t * 3.1)) - 0.5);

    float4 fire = FireLit.SampleLevel(Clamp, at, 0), lamps = LampLit.SampleLevel(Clamp, at, 0);
    // It burns stronger and weaker, and its light comes from a bit to the left and a bit to the right.
    float flick = 0.74 + 0.30 * noise(float2(t * 2.1, 3)) + 0.16 * noise(float2(t * 6.3, 7)) + 0.07 * noise(float2(t * 15, 11)), sway = (noise(float2(t * 2.7, 21)) - 0.5) * 0.30;
    float2 mouth = (still - Mouth.xy) / Mouth.zw; float in_ = mouth.y < 0 ? smoothstep(1.012, 0.988, length(mouth)) : smoothstep(1.006, 0.994, abs(mouth.x)) * smoothstep(3.6, 3.3, mouth.y);
    float3 c = asleep(cat, 0, light(fire.rgb)) * flick * (1 + sway * clamp((at.x - 0.31) * 4, -1, 1)) * lerp(2.3, 1.6, day); c /= 1 + 0.45 * max(c.r, c.g); float lum = c.g;
    c *= lerp(1, float3(0.42, 0.30, 0.24) * lerp(0.35, 1.25, exp(-dot(mouth - float2(0, 1.5), mouth - float2(0, 1.5)) * 0.35)), in_ * smoothstep(3.1, 1.9, mouth.y)); // Behind the flames it is black of soot.
    c += asleep(cat, 1, light(lamps.rgb)) * float3(1.0, 0.94, 0.84) * lerp(1.7, 1.1, day) * (0.985 + 0.03 * noise(float2(t * 1.3, 5)));
    // Small lamps, each with a light of its own that comes and goes slowly.
    float own = noise(float2(at.x * 46 + 5, at.y * 30 + t * 0.35)); float3 bulbs = asleep(cat, 2, light(BulbLit.SampleLevel(Clamp, at, 0).rgb)); bulbs *= float3(1.0, 0.90, 0.72) / (1 + 0.30 * max(bulbs.r, bulbs.g)); c += bulbs * (0.60 + 0.75 * smoothstep(0.25, 0.75, own)) * lerp(1.05, 0.60, day);
    float dusk = exp(-pow(max(abs(Sun.w - 1), 0) / 7, 2)); float3 sun = asleep(cat, 3, light(DayLit.SampleLevel(Clamp, at, 0).rgb)); sun /= 1 + 2.6 * day * sun.g; c += sun * lerp(lerp(float3(0.055, 0.095, 0.235), float3(3.6, 3.7, 3.8), day), float3(1.1, 0.62, 0.52), dusk * 0.6);

    // The window. The room shows in its glass a little, and ice grows from the corners when it is cold.
    [branch] if (lamps.a > 0.01)
    {
        float2 u = (still - Pane.xy) / (Pane.zw - Pane.xy); float s = fmod(Time.z + 0.3, 4), winter = saturate(1.6 - 2 * abs(s - 3.5));
        float3 view = outside(float2(0.04 + 0.92 * u.x, 0.03 + 0.93 * u.y) + look * float2(-0.010, -0.006), t, px / (Pane.w - Pane.y));
        float2 w = frac(u * float2(4, 3)), e = min(w, 1 - w) * float2(1, 1.1); float corner = exp(-length(e) * 7.5) + 0.35 * exp(-min(e.x, e.y) * 26) + 0.5 * smoothstep(0.55, 1.05, u.y) * exp(-e.y * 8), fern = clouds(u * 34 + 4 * float2(noise(u * 15), noise(u * 15 + 9)), 5);
        view = lerp(view, lerp(float3(0.13, 0.19, 0.36), float3(0.85, 0.90, 0.96), day), saturate((corner - 0.42 + (fern - 0.5) * 1.5) * 1.6) * winter * 0.55);
        view += float3(1.0, 0.42, 0.12) * (0.050 * exp(-length((u - float2(0.24, 0.66)) * float2(3.4, 4.2))) * flick + 0.010); c = lerp(c, view, lamps.a);
    }

    // Embers glow under the logs and along them.
    {
        float2 l = float2(f.x - 0.50, f.y); float bed = exp(-pow(abs(l.x) / 0.46, 6)) * smoothstep(0.985, 1.015, l.y) * smoothstep(1.105, 1.050, l.y), along = exp(-pow(abs(l.x) / 0.42, 6)) * smoothstep(0.78, 0.84, l.y) * smoothstep(0.985, 0.95, l.y);
        float coal = clouds(float2(f.x * 30, f.y * 40) + float2(0, t * 0.02), 3), pulse = 0.55 + 0.75 * noise(float2(f.x * 6 - t * 0.30, t * 0.45)), heat = smoothstep(0.24, 0.92, coal + 0.12 * noise(float2(f.x * 90, f.y * 120))) * pulse;
        c += (float3(1.0, 0.13, 0.012) * heat + float3(1.0, 0.55, 0.12) * pow(heat, 4) * 1.4) * (bed * 1.9 + along * 0.32 * smoothstep(0.45, 0.62, coal)) * (0.35 + 1.6 * lum) * flick;
    }
    // Flames: one behind and one before, at different moments of the same fire, so that it never comes back the same.
    [branch] if (all(f > -0.2) && all(f < 1.2))
    {
        float2 bend = float2(0.020 * (noise(float2(f.y * 3 + t * 1.3, 4)) - 0.5) * (1 - f.y), 0); float low = smoothstep(0.80, 0.70, f.y);
        float front = burning(f + bend, t * 30), back = burning(float2(1.0 - f.x, (f.y - 0.9) / 1.08 + 0.9 + 0.03) + bend * 1.6, t * 27.1 + 83) * low, d = (1 - (1 - front) * (1 - 0.72 * back)) * in_;
        // Deep red where it is thin, yellow and nearly white where it is thick, and a trace of blue where gas leaves the wood.
        float3 hot = float3(3.0, 1.18, 0.40) * float3(d, pow(saturate(d), 1.75), pow(saturate(d), 3.6)) * (0.90 + 0.18 * flick); hot += float3(0.0, 0.02, 0.10) * d * (1 - d) * smoothstep(0.66, 0.80, f.y) * 0.8; c = c * (1 - 0.55 * d) + hot * 1.15;
        float2 g = f - float2(0.5, 0.66); c += float3(1.0, 0.30, 0.055) * 0.20 * exp(-dot(g * float2(2.3, 1.7), g * float2(2.3, 1.7)) * 2.2) * flick;
        // Sparks that rise and go out.
        [unroll] for (int k = 0; k < 9; k++) { float2 r = hash2(float2(k, 3.3)); float life = t * (0.22 + 0.25 * r.x) + r.y * 9, u = frac(life), n2 = floor(life); float2 o = float2(0.5 + (hash1(n2 + k * 7) - 0.5) * 0.52 + 0.06 * sin(u * 11 + k + n2) * u, 0.80 - 1.0 * u * (0.6 + 0.5 * r.x)), e = (f - o) * float2(0.75, 1) * (FireBox.w - FireBox.y); float w = px * 0.9 + 0.0004; c += float3(2.6, 0.95, 0.20) * exp(-dot(e, e) / (w * w)) * in_ * (1 - u) * smoothstep(0, 0.05, u) * step(0.35, hash1(n2 * 3 + k)); }
    }

    // Candles.
    [unroll] for (int i = 0; i < 4; i++)
    {
        float2 e = (still - Candle[i]) * float2(16.0 / 9, 1); float up = -e.y / 0.0165, lean = (noise(float2(t * 1.9, i * 9)) - 0.5) * 0.0055 * saturate(up) * saturate(up); e.x += lean;
        float tall = 0.92 + 0.16 * noise(float2(t * 3.1, i * 5 + 3)), y = up / tall, half_ = 0.0031 * pow(saturate(y * 2.6 + 0.12), 0.6) * pow(saturate(1.02 - y), 0.75); float body = smoothstep(half_ + px * 0.8, half_ - px * 1.2, abs(e.x)) * step(-0.05, y) * step(y, 1.02);
        c = lerp(c, lerp(float3(0.10, 0.16, 0.55), float3(3.0, 1.75, 0.62), smoothstep(0.05, 0.36, y)), body * 0.95 * smoothstep(-0.05, 0.12, y)); float2 m = e + float2(0, 0.0090); float r = length(m); c += float3(1.0, 0.50, 0.16) * (exp(-r * 130) * 0.55 + exp(-r * 26) * 0.075) * tall;
    }
    // Steam from the cup.
    { float2 e = (still - CupAt) * float2(16.0 / 9, 1); float rise = saturate(-e.y / 0.095); if (e.y < 0 && rise < 1) { float x = e.x + 0.008 * sin(rise * 6 - t * 0.8) * rise + (noise(float2(rise * 4 - t * 0.35, 3)) - 0.5) * 0.024 * rise; c += float3(0.75, 0.66, 0.58) * 0.085 * exp(-pow(abs(x) / (0.0045 + 0.010 * rise), 2)) * (1 - rise) * smoothstep(0, 0.12, rise) * smoothstep(0.25, 0.7, clouds(float2(x * 80, rise * 5 - t * 0.6), 3)); } }
    // Dust in the light of the fire.
    [unroll] for (int j = 0; j < 2; j++) { float2 g = p * (7 + 5 * j) + float2(t * 0.045, -t * 0.028 * (1 + j)) + j * 9, i2 = floor(g), r = hash2(i2), e = frac(g) - 0.5 - 0.35 * float2(sin(t * r.x * 0.9 + r.y * 40), cos(t * r.y * 0.8 + r.x * 40)); float2 l = (at - float2(0.31, 0.70)) * float2(16.0 / 9, 1); c += float3(1.0, 0.52, 0.20) * exp(-dot(e, e) * (3600 - 900 * j)) * step(0.66, r.y) * 0.40 * exp(-dot(l, l) * 5) * flick; }
    float2 o2 = v.uv - 0.5; c *= 1 - 0.70 * dot(o2, o2);
    return shown(c * 1.10, v.at.xy);
}
