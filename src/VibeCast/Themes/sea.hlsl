// The open sea with a lighthouse, under the sky of this hour. The waves are real heights that a ray of light meets.

static const float Eyes = 1.9; // Metres over the water.

float3 heaven(float3 d, float t, bool full)
{
    float h = Sun.w, up = max(d.y, 0);
    float day = smoothstep(-4, 14, h), dusk = exp(-pow((h - 1.5) / 7.0, 2)), night = smoothstep(2, -12, h);
    float3 s = Sun.xyz, m = Moon.xyz;
    float3 zenith = lerp(rgb(0x040817), rgb(0x1D5FB4), day), low = lerp(rgb(0x0B1B33), rgb(0xA9D2EC), day);
    zenith = lerp(zenith, rgb(0x2B2F6B), dusk * 0.75);
    low = lerp(low, rgb(0xFF8A4A), dusk * 0.85);
    float3 c = lerp(low, zenith, pow(saturate(up * 2.2), 0.55));
    float to = saturate(dot(d, s));
    c = lerp(c, rgb(0xF25C7A), dusk * 0.42 * smoothstep(0.34, 0.10, abs(up - 0.16)) * (0.4 + 0.6 * to));
    float seen = smoothstep(-3, 1, h);
    float3 warm = lerp(float3(1.0, 0.42, 0.14), float3(1.0, 0.92, 0.80), saturate(h / 25));
    c += warm * (pow(to, 14) * 0.38 + pow(to, 160) * 0.6) * smoothstep(-9, 3, h);
    if (full) c += warm * 9 * smoothstep(0.99955, 0.99972, dot(d, s)) * seen;
    // Rays between the clouds when it stands low.
    if (full && dusk > 0.05) { float2 e = d.xy - s.xy; float a = atan2(e.x, e.y + 0.06); c += warm * pow(to, 26) * dusk * 0.30 * smoothstep(0.35, 0.8, noise(float2(a * 5 + 9, t * 0.03)) * 0.6 + noise(float2(a * 13, t * 0.05 + 4)) * 0.4); }
    // The moon and stars.
    float tm = saturate(dot(d, m));
    float bright = 0.25 + 0.75 * (0.5 - 0.5 * cos(Moon.w * 2 * PI));
    c += float3(0.45, 0.60, 0.95) * (pow(tm, 40) * 0.16 + pow(tm, 600) * 0.25) * night * bright;
    if (full && night > 0.01)
    {
        c += (stars(d.xy / (d.z + 0.4) * 60, 0.34, t) * 0.6 + stars(d.xy / (d.z + 0.4) * 26 + 9, 0.12, t) * 0.9) * night;
        float3 x = normalize(cross(float3(0, 1, 0), m)), y = cross(m, x);
        float2 q = float2(dot(d, x), -dot(d, y)) / 0.040;
        if (dot(d, m) > 0)
        {
            float2 f = moonface(q, Moon.w, Size.w / 0.040 * 0.8);
            c = lerp(c, float3(1.0, 0.96, 0.88) * f.x * 1.5, f.y * night);
        }
    }
    // Clouds far above, lit by what there is.
    if (d.y > 0.01)
    {
        float2 q = d.xz / (d.y + 0.10) * 0.85 + float2(t * 0.010, 0);
        float2 w = float2(noise(q * 1.3 + 5), noise(q * 1.3 + 27)) - 0.5; q += w * 0.55;
        float n = clouds(q * float2(1, 1.6), full ? 7 : 3), cover = lerp(0.60, 0.36, Weather.x);
        float a = smoothstep(cover - (full ? 0 : 0.14), cover + (full ? 0.26 : 0.40), n) * smoothstep(0.01, 0.14, d.y);
        float n2 = full ? clouds((q + (night > 0.5 ? m.xz : s.xz) * 0.11) * float2(1, 1.6), 5) : n;
        float lit = saturate(0.58 + (n - n2) * 3.4);
        float3 top = lerp(rgb(0x1A2740), lerp(rgb(0xFFFFFF), rgb(0xFFB27A), dusk), max(day, dusk * 0.9)), low2 = lerp(rgb(0x0A1222), lerp(rgb(0x8FA6BC), rgb(0x8A4C73), dusk), max(day, dusk * 0.7));
        float3 k = lerp(low2, top, lit) * (0.8 + 0.4 * to);
        k += float3(0.40, 0.50, 0.75) * (pow(tm, 9) * 0.30 * (0.4 + lit) + pow(tm, 60) * 0.9 * (1 - a)) * night * bright;
        c = lerp(c, k, a * 0.85);
    }
    return c;
}

/// Height of the waves, and with it which way they lean.
float3 waves(float2 p, float t, int n)
{
    float h = 0; float2 lean = 0;
    float a = 0.115, k = 0.55; float2 way = float2(0.35, 0.94);
    for (int i = 0; i < n; i++)
    {
        float x = dot(way, p) * k + t * sqrt(9.8 * k) * 0.62 + i * 1.7;
        float e = exp(sin(x) - 1), de = e * cos(x);
        h += e * a; lean += way * de * a * k;
        p -= way * de * a * 0.9; // Sharper crests.
        way = mul(turn(1.23 + i * 0.41), way); a *= 0.80; k *= 1.235;
    }
    return float3(h - 0.30, lean);
}

float rocks(float3 p)
{
    // Slabs that lean, worn by the sea: a broad one, one behind the house, and a few that only just look out of the water.
    float3 q = p; q.xy = mul(turn(0.16), q.xy);
    float n = clouds(p * 1.5, 4), step_ = abs(frac(q.y * 3.2 + n * 1.1) - 0.5) * 0.16;
    float d = length(p * float3(0.60, 1.25, 0.8) - float3(0, -0.72, 0)) - 1.62;
    d = smin(d, length((p - float3(1.55, -0.30, 0.5)) * float3(0.75, 1.1, 1)) - 0.62, 0.35);
    d = smin(d, length((p - float3(-1.75, -0.42, -0.3)) * float3(0.8, 1.1, 1)) - 0.60, 0.30);
    d = min(d, length((p - float3(3.35, -0.52, -0.4)) * float3(0.7, 1.0, 1)) - 0.56);
    d = min(d, length((p - float3(-3.15, -0.56, 0.2)) * float3(0.8, 0.9, 1)) - 0.55);
    return (d - (n - 0.5) * 0.95 - step_) * 0.52;
}
static const float3 Isle = float3(-13.2, 0.25, 34);
/// The lighthouse on its rock: how far away it is, and what it is.
float2 light(float3 p)
{
    float2 r = float2(rocks(p / 2.1) * 2.1, 1);
    float3 q = p - float3(0, 1.6, 0);
    float high = saturate(q.y / 7.2);
    float tower = max(length(q.xz) - lerp(1.02, 0.66, high), abs(q.y - 3.6) - 3.6);
    if (tower < r.x) r = float2(tower, 2);
    float deck = max(length(q.xz) - 1.05, abs(q.y - 7.25) - 0.10);
    float roof = max(length(q.xz) - max(0.72 * (1 - (q.y - 8.45) / 0.85), 0), abs(q.y - 8.85) - 0.42);
    float rail = max(abs(length(q.xz) - 0.98) - 0.025, abs(q.y - 7.62) - 0.03), post = max(abs(length(q.xz) - 0.98) - 0.03, max(abs(frac(atan2(q.x, q.z) * 14 / (2 * PI)) - 0.5) * 0.44 - 0.025, abs(q.y - 7.45) - 0.18));
    roof = min(roof, min(max(length(q.xz) - 0.03, abs(q.y - 9.55) - 0.35), length(q - float3(0, 9.28, 0)) - 0.11));
    deck = min(deck, min(rail, post * 0.7));
    if (min(deck, roof) < r.x) r = float2(min(deck, roof), 3);
    float lamp = max(length(q.xz) - 0.50, abs(q.y - 7.9) - 0.58);
    if (lamp < r.x) r = float2(lamp, 4);
    float3 b = q - float3(2.0, 0.15, -0.4);
    float walls = box(float2(box(b.xz, float2(1.15, 0.75)), b.y - 0.1), float2(0.02, 0.62));
    float gable = max(max(abs(b.x) - 1.28, abs(b.z) * 0.72 + (b.y - 1.30) * 0.72), 0.65 - b.y);
    if (walls < r.x) r = float2(walls, 5);
    if (gable < r.x) r = float2(gable, 3);
    return r;
}

float4 Show(Point v) : SV_Target
{
    float t = Time.x;
    float2 p = place(v.uv);
    float3 o = float3(0, Eyes + 0.10 * sin(t * 0.55), 0);
    float roll = 0.006 * sin(t * 0.41);
    p = mul(turn(roll), p);
    float3 d = normalize(float3(p.x, 0.47 - p.y + 0.004 * sin(t * 0.55 + 1), 1.05));
    float h = Sun.w;
    float day = smoothstep(-6, 12, h), night = smoothstep(4, -9, h);
    float3 c;
    float far = 1e4;
    float beam = t * 0.55;
    float3 lampAt = Isle + float3(0, 9.5, 0);
    if (d.y > -0.0015) c = heaven(d, t, true);
    else
    {
        // Down to where the highest wave could be, then in steps to the water.
        float s0 = (o.y - 0.25) / -d.y, s1 = (o.y + 0.32) / -d.y, s = s0;
        for (int i = 0; i < 14; i++)
        {
            float3 q = o + d * s;
            float y = waves(q.xz, t, 7).x;
            float gap = q.y - y;
            if (gap < 0.002 * s || s > s1) break;
            s += gap * lerp(1.0, 0.75 / max(-d.y, 0.05) * 0.4, 0.5);
        }
        s = min(s, s1);
        far = s;
        float3 q = o + d * s;
        float3 w = waves(q.xz, t, 15);
        float calm = 1 / (1 + s * 0.030); // Far waves are finer than a pixel.
        // Small ripples ride on them, moved by gusts that darken the water here and there.
        float gust = smoothstep(0.30, 0.75, noise(q.xz * 0.11 + float2(t * 0.06, -t * 0.11))), near = exp(-s * 0.055);
        float2 z = q.xz + w.yz * 0.6, u = float2(noise(z * 2.3 + float2(t * 0.7, t * 0.4)), noise(z * 2.3 + float2(19 - t * 0.5, t * 0.6))) - 0.5;
        u += (float2(noise(z * 6.1 + float2(-t * 1.1, t * 0.8)), noise(z * 6.1 + float2(7, -t * 1.2))) - 0.5) * 0.75 * near;
        u += (float2(noise(z * 15.0 + float2(t * 1.7, 3)), noise(z * 15.0 + float2(31, t * 1.6))) - 0.5) * 0.55 * near * near;
        w.yz = w.yz * 1.25 + u * float2(0.7, 1.0) * (0.045 + 0.085 * gust);
        float3 n = normalize(float3(-w.y * calm, 1, -w.z * calm));
        float f = 0.02 + 0.98 * pow(1 - saturate(dot(n, -d)), 5);
        f = min(f, 0.9);
        float3 r = reflect(d, n); r.y = sqrt(r.y * r.y + 0.012);
        c = heaven(normalize(r), t, false) * f;
        // Glitter.
        float3 warm = lerp(float3(1.0, 0.45, 0.16), float3(1, 0.95, 0.85), saturate(h / 25));
        float3 hs = normalize(Sun.xyz - d), hm = normalize(Moon.xyz - d);
        // By how many of the small mirrors on it face the light. Far away they are all there in one pixel, so it is broader and fainter there.
        float2 rough = float2(0.050, 0.030) * (1 + 1.6 * (1 - calm));
        float3 a1 = float3(dot(n, hs), 0, 0), a2 = float3(dot(n, hm), 0, 0);
        float g = exp((a1.x * a1.x - 1) / max(a1.x * a1.x * rough.x * rough.x * 5, 1e-5)) * smoothstep(-2, 2, h);
        float g2 = exp((a2.x * a2.x - 1) / max(a2.x * a2.x * rough.y * 0.36, 1e-5)), g3 = exp((a2.x * a2.x - 1) / max(a2.x * a2.x * rough.y * 0.055, 1e-5));
        c += warm * g * 3.6;
        c += float3(0.80, 0.90, 1.10) * (g2 * 0.075 + g3 * 0.85) * night * (0.5 - 0.5 * cos(Moon.w * 2 * PI));
        // What comes back out of the water, most where a wave is thin.
        float3 body = lerp(rgb(0x02070F), rgb(0x0B4A63), day), crest = lerp(rgb(0x06202C), rgb(0x2AA79B), day);
        c += lerp(body, crest, saturate((w.x + 0.16) * 2.1) * (0.35 + 0.65 * saturate(dot(d, Sun.xyz)))) * (1 - f) * 0.9;
        float lace = clouds(q.xz * 5.5 + u * 1.5 + t * 0.12, 4), foam = smoothstep(0.20, 0.34, w.x + 0.55 * (lace - 0.47)) * 0.8;
        // The sea breaks on the rock, up and down with the waves.
        float2 isle = (q.xz - Isle.xz) * float2(0.60, 0.95); float surf = length(isle) - 3.75 - 1.2 * (noise(q.xz * 0.9 + 3) - 0.5);
        float wash = 0.5 + 0.5 * sin(t * 0.8 + noise(q.xz * 0.5) * 6);
        foam = max(foam, 2.1 * smoothstep(2.6 + 2.0 * wash, 0.2, surf) * smoothstep(0.34, 0.60, lace + 0.30 * exp(-max(surf, 0) * 0.9)));
        c = lerp(c, lerp(rgb(0x2A3848), rgb(0xF2F8FA), day) * (0.6 + 0.4 * day), saturate(foam * 0.62) * exp(-s * 0.018));
        // The lamp lights the water when it comes past.
        float2 l = q.xz - lampAt.xz;
        float a = atan2(l.x, -l.y);
        float hitb = pow(saturate(cos(a - beam)), 90) + pow(saturate(cos(a - beam + PI)), 90);
        c += float3(1.0, 0.86, 0.55) * hitb * night * 0.14 * (0.4 + saturate(n.z * -2 + 0.5));
        float3 haze = heaven(normalize(float3(d.x, 0.012, d.z)), t, false);
        c = lerp(c, haze, 1 - exp(-s * s * 0.000035));
    }
    // The lighthouse, looked for only where it is.
    float3 to = Isle + float3(0.4, 4.4, 0) - o;
    float along = dot(to, d);
    if (length(to - d * along) < 8.4)
    {
        float s = along - 6.6; float2 r = 0;
        for (int i = 0; i < 48; i++) { r = light(o + d * s - Isle); if (r.x < 0.012 || s > along + 7) break; s += r.x; }
        if (r.x < 0.05 && s < far && s < along + 7)
        {
            float3 q = o + d * s - Isle;
            float2 e = float2(0.02, 0);
            float3 n = normalize(float3(light(q + e.xyy).x - light(q - e.xyy).x, light(q + e.yxy).x - light(q - e.yxy).x, light(q + e.yyx).x - light(q - e.yyx).x));
            float3 m = r.y < 1.5 ? lerp(rgb(0x3E3936), rgb(0x9A9084), clouds(q * float3(1.8, 6, 1.8), 4)) * lerp(0.28, 1, smoothstep(0.05, 0.75, q.y + (noise(q.xz * 2) - 0.5) * 0.5)) + rgb(0x3C5A2C) * 0.5 * smoothstep(0.6, 0.95, n.y) * smoothstep(1.0, 1.5, q.y) * noise(q.xz * 3)
                : r.y < 2.5 ? lerp(rgb(0xF2EEE6), rgb(0xC22E27), smoothstep(-0.02, 0.02, abs(frac((q.y - 1.6) / 2.4) - 0.75) * -1 + 0.25)) * (0.80 + 0.26 * noise(float2(atan2(q.x, q.z) * 9, q.y * 1.1))) * (0.90 + 0.10 * smoothstep(0.02, 0.10, abs(frac(q.y * 3.4) - 0.5)))
                : r.y < 3.5 ? rgb(0x5C2520) : rgb(0xEFE8DA);
            float3 back = Sun.xyz * float3(1, 1, -0.35);
            float l = saturate(dot(n, normalize(back)) * 0.7 + 0.3);
            float3 warm = lerp(float3(1.0, 0.50, 0.26), float3(1, 0.96, 0.9), saturate(h / 20));
            float3 k = m * (warm * l * day * 1.15 + heaven(normalize(float3(n.x, abs(n.y) + 0.2, 0.2)), t, false) * 0.45 + 0.004);
            if (r.y > 3.5 && r.y < 4.5) k += float3(1.0, 0.80, 0.42) * (0.25 + 2.4 * night);
            if (r.y > 4.5) // Windows of the small house.
            {
                float2 g = float2(abs(q.x - 2.0) - 0.55, q.y - 1.85);
                k = lerp(k, float3(1.0, 0.66, 0.26) * (0.10 + 1.3 * night), inside(box(g, float2(0.16, 0.20)), 0.03) * step(n.z, -0.5));
            }
            if (r.y > 1.5 && r.y < 2.5) // And of the tower.
            {
                float2 g = float2(q.x + 0.1, frac((q.y - 2.6) / 2.4) * 2.4 - 1.2);
                k = lerp(k, float3(1.0, 0.70, 0.30) * (0.05 + 1.1 * night), inside(box(g, float2(0.10, 0.18)), 0.03) * step(q.y, 7.6) * step(2.8, q.y));
            }
            float3 haze = heaven(normalize(float3(d.x, 0.02, d.z)), t, false);
            c = lerp(k, haze, 0.10);
            far = s;
        }
    }
    // Its light in the air: two arms that turn.
    if (night > 0.01)
    {
        float3 l = lampAt - o;
        float past = dot(l, d);
        float near = length(l - d * past);
        c += float3(1.0, 0.78, 0.40) * night * (0.016 / (near * near + 0.045) + 0.012 / (near + 0.4) + 0.05 * exp(-abs(l.y - dot(l, d) * d.y) * 9) * exp(-near * 0.9));
        float3 way = float3(sin(beam), 0, -cos(beam));
        // How near the line of sight comes to the arm.
        float b = dot(d, way), dd = dot(-l, d), w = dot(-l, way), q = 1 - b * b;
        float along2 = (w - b * dd) / max(q, 1e-3), s2 = (b * w - dd) / max(q, 1e-3);
        if (s2 > 0 && s2 < far)
        {
            float3 gap = (o + d * s2) - (lampAt + way * along2);
            float wide = 0.22 + abs(along2) * 0.045;
            float fade = exp(-abs(along2) * 0.045) * smoothstep(0.3, 1.5, abs(along2));
            c += float3(1.0, 0.84, 0.52) * exp(-dot(gap, gap) / (wide * wide)) * fade * night * 0.30 * (1 + 2.2 * pow(abs(b), 6)) * (0.70 + 0.60 * noise(float3(p * 5, 0) + float3(t * 0.12, 0, t * 0.08)));
        }
    }
    return shown(c, v.at.xy);
}
