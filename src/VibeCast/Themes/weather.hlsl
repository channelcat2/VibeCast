// The weather outside, over hills with a lake: clouds with a body, rain, snow, fog and thunder, at this hour and in this season.
// Weather is clouds, rain, snow and fog. Wind is how it blows to the right, thunder, how far the windmills have turned, and how hard it blows.
// Holiday.y says how much snow lies on the ground.

static const float Base = 1.15, Top = 2.5; // Of the clouds, in kilometres.
static const float Lake = 0.062;

struct Light { float3 warm, zenith, low; float day, dusk, night, grey; };
static Light L;

void lights()
{
    float h = Sun.w;
    L.day = smoothstep(-5, 13, h); L.dusk = exp(-pow((h - 1.5) / 7.0, 2)); L.night = smoothstep(2, -12, h);
    L.grey = smoothstep(0.55, 1.0, Weather.x) * (0.75 + 0.25 * max(Weather.y, Wind.y));
    L.warm = lerp(float3(1.0, 0.44, 0.16), float3(1.0, 0.93, 0.82), saturate(h / 25)) * smoothstep(-6, 4, h) * (1 - 0.85 * L.grey);
    L.zenith = lerp(rgb(0x040817), rgb(0x1F62B8), L.day); L.low = lerp(rgb(0x0B1B33), rgb(0xAFD4EC), L.day);
    L.zenith = lerp(L.zenith, rgb(0x2B2F6B), L.dusk * 0.7);
    L.low = lerp(L.low, rgb(0xF2A07C), L.dusk * 0.60 * (1 - 0.7 * L.grey));
    float3 dull = lerp(rgb(0x0A101C), rgb(0x8796A6), L.day) * (1 - 0.35 * Wind.y - 0.2 * Weather.y);
    L.zenith = lerp(L.zenith, dull * 0.8, L.grey); L.low = lerp(L.low, dull * 1.15, L.grey);
}

/// How bright the sky flashes now, and where from left to right.
float2 flash()
{
    if (Wind.y < 0.05) return 0;
    float every = lerp(13, 5.5, Wind.y), n = floor(Time.x / every), u = frac(Time.x / every) * every - hash1(n) * (every - 1.5);
    if (u < 0 || u > 0.9) return 0;
    return float2((exp(-u * 9) + 0.7 * exp(-abs(u - 0.22) * 16) * step(0.14, u)) * Wind.y, (hash1(n + 7) - 0.5) * 1.5);
}

float3 sky(float3 d, bool full)
{
    float up = max(d.y, 0);
    float3 c = lerp(L.low, L.zenith, pow(saturate(up * 2.0), 0.55));
    float to = saturate(dot(d, Sun.xyz));
    c += L.warm * (pow(to, 12) * 0.34 + pow(to, 150) * 0.6);
    if (!full) return c;
    c += L.warm * 9 * smoothstep(0.99955, 0.99972, dot(d, Sun.xyz)) * saturate(1 - L.grey * 1.4);
    float clear = 1 - L.grey;
    float3 m = Moon.xyz;
    float tm = saturate(dot(d, m));
    c += float3(0.45, 0.60, 0.95) * (pow(tm, 40) * 0.12 + pow(tm, 600) * 0.2) * L.night * (0.4 + 0.6 * clear);
    if (L.night > 0.01 && clear > 0.01)
    {
        c += (stars(d.xy / (d.z + 0.4) * 60, 0.34, Time.x) * 0.6 + stars(d.xy / (d.z + 0.4) * 26 + 9, 0.12, Time.x) * 0.9) * L.night * clear;
        float3 x = normalize(cross(float3(0, 1, 0), m)), y = cross(m, x);
        if (dot(d, m) > 0)
        {
            float2 f = moonface(float2(dot(d, x), -dot(d, y)) / 0.040, Moon.w, Size.w / 0.040 * 0.8);
            c = lerp(c, float3(1.0, 0.96, 0.88) * f.x * 1.5, f.y * L.night);
        }
    }
    return c;
}

float cloud(float3 p, int n)
{
    float high = saturate((p.y - Base) / (Top - Base));
    p.x -= Time.x * (0.006 + 0.022 * Wind.w) * (Wind.x < 0 ? -1 : 1);
    float wide = noise(p.xz * 0.42 + 3.7);
    float3 z = p * float3(1.0, 1.35, 1.0) * 1.15;
    float n3 = clouds(z, n);
    // Air eats into them from outside, in small rounds above and in wisps below.
    if (n > 3) { float e = noise(z * 8.3 + float3(0, Time.x * 0.010, 0)) * 0.6 + noise(z * 17.0 + 5) * 0.4; n3 -= (high > 0.35 ? abs(e * 2 - 1) : 1 - e) * 0.085 * (1 - 0.5 * L.grey); }
    float cover = lerp(0.86, 0.36, pow(Weather.x, 0.8)) - (wide - 0.5) * 0.42 * (1 - 0.35 * L.grey);
    float shape = smoothstep(0, 0.16, high) * smoothstep(1, lerp(0.35, 0.75, Weather.x), high);
    return saturate((n3 * (0.45 + 0.55 * shape) + shape * 0.16 - cover) * lerp(5.5, 3.2, L.grey)) * shape;
}

/// What lies in the way: its light, and how much of what is behind still comes through.
float4 over(float3 o, float3 d, float chance, float2 lit)
{
    if (d.y < 0.012 || Weather.x < 0.02) return float4(0, 0, 0, 1);
    float s0 = (Base - o.y) / d.y, s1 = min((Top - o.y) / d.y, s0 + 6);
    if (s0 > 34) return float4(0, 0, 0, 1);
    const int steps = 24;
    float ds = (s1 - s0) / steps, s = s0 + ds * chance, through = 1;
    float3 c = 0;
    float to = saturate(dot(d, Sun.xyz));
    float3 way = normalize(Sun.xyz * float3(1, 1, 0.5) + float3(0, 0.35, 0));
    float3 above = lerp(L.zenith, L.low, 0.45) * 1.15 + lerp(rgb(0x070B16), rgb(0x98A8BC), L.day) * 0.35;
    for (int i = 0; i < steps; i++, s += ds)
    {
        float3 p = o + d * s;
        float a = cloud(p, 4);
        if (a > 0.01)
        {
            float shade = cloud(p + way * 0.13, 3) * 0.9 + cloud(p + way * 0.40, 2) * 1.5;
            float high = saturate((p.y - Base) / (Top - Base));
            float sun = (exp(-shade * 1.7) + 0.22 * exp(-shade * 0.45)) * (0.70 + 1.1 * pow(to, 6)) * (1 - 0.55 * exp(-a * 3.2) * (1 - to));
            // Under a grey sky the heavy places are dark and light comes through the thin ones.
            float heavy = noise(p.xz * 0.9 + 17) * 0.65 + noise(p.xz * 2.6 - Time.x * 0.004) * 0.35;
            float3 k = L.warm * sun * 1.08 + above * lerp(0.42 - 0.22 * max(Weather.y, Wind.y), 1.0, lerp(high, saturate((1 - heavy) * 1.7 - 0.25 + (0.5 - a) * 0.5), L.grey * 0.85));
            k += float3(0.40, 0.50, 0.80) * L.night * pow(saturate(dot(d, Moon.xyz)), 5) * exp(-shade) * 0.35;
            k += float3(0.75, 0.8, 1.1) * lit.x * exp(-pow((p.x / max(p.z, 0.4) - lit.y) * 1.7, 2)) * (0.4 + a);
            float part = 1 - exp(-a * ds * 7.5);
            c += k * part * through; through *= 1 - part;
            if (through < 0.03) break;
        }
    }
    // Far ones go into the haze over the horizon.
    float far = exp(-max(s0 - 3, 0) * 0.075);
    return float4(c * far, lerp(1, through, far));
}

float hills(float2 p, int n)
{
    float h = 0, a = 0.5; float2 q = p * 0.62 + float2(11.3, 4.1);
    for (int i = 0; i < n; i++) { h += a * noise(q); q = mul(Askew, q) * 2.07; a *= i < 2 ? 0.42 : 0.5; }
    float low = exp(-pow((p.x - 0.45) / 1.5, 2) - pow((p.y - 3.1) / 1.25, 2)); // A hollow for the lake.
    float back = smoothstep(3.5, 9.5, p.y);
    float r = h * 0.55 * (0.35 + 0.65 * smoothstep(0.2, 3, p.y)) - 0.20 * low - 0.03;
    if (back > 0) // Mountains.
    {
        float m = 0, b = 0.5, w = 1; float2 z = p * 0.52 + 7.7;
        for (int j = 0; j < min(n, 5); j++) { float g = 1 - abs(noise(z) * 2 - 1); g *= g; m += g * b * w; w = saturate(g * 1.6); z = mul(Askew, z) * 2.1; b *= 0.5; }
        r += back * (0.10 + 1.75 * m * (0.45 + 0.75 * noise(p * 0.21 + 1.3)));
    }
    // The lake lies across the valley, before the mountains, with bays and headlands.
    float2 e = (p - float2(0.25, 4.5)) / float2(3.9, 1.9);
    if (dot(e, e) < 2.6)
    {
        float edge = length(e) + (noise(p * 0.85 + 5.2) - 0.5) * 0.62 + (noise(float2(p.x * 0.75 + 2.4, 8)) - 0.45) * 0.95 * smoothstep(4.2, 5.8, p.y) + (noise(p * 2.7 + 23) - 0.5) * 0.20;
        if (n > 3) edge += (noise(p * 8.5 + 3) - 0.5) * 0.05;
        r = lerp(r, Lake - 0.05, smoothstep(1.22, 0.78, edge));
    }
    return r;
}
float wood(float2 p) { return smoothstep(0.50, 0.62, noise(p * 2.1 + 31)) * smoothstep(0.25, 0.8, p.y); }
/// Trees on the land, which is so high there and has so much wood.
float grown(float2 p, float h, float woods, out float tree)
{
    tree = 0;
    float w = woods * smoothstep(Lake + 0.004, Lake + 0.02, h);
    if (w > 0.01)
    {
        // Slim ones that stand close, each in a place of its own, and never in rows.
        float2 q = mul(Askew, p) * 46, i = floor(q), r = hash2(i);
        float b = saturate(1 - length(frac(q) - 0.5 - (r - 0.5) * 0.55) * (2.5 - 0.7 * r.x));
        tree = step(r.x * 0.75 + 0.12, w); // Fewer at the edge of the wood, and none of them half as high.
        bool fir = r.y > 0.42;
        h += tree * (0.014 + 0.030 * r.y * r.y + 0.006 * r.x) * (fir ? b * (1.12 - 0.12 * b) : sqrt(b) * 0.80);
        tree *= saturate(b * 3);
    }
    return h;
}
float ground(float2 p, int n, out float tree)
{
    float h = hills(p, n);
    tree = 0;
    return p.y < 7 ? grown(p, h, wood(p), tree) : h;
}

// The land never changes, so its heights and its woods are worked out once and kept as a picture. Near places have more room in it than far ones.
Texture2D<float2> Laid : register(t1);
static const float Wide = 2.7, Deep1 = 16.2;
float2 Lay(Point v) : SV_Target
{
    float z = v.uv.y * v.uv.y * Deep1;
    float2 p = float2((v.uv.x - 0.5) * Wide * (z + 0.7), z);
    return float2(hills(p, 5), wood(p));
}
/// How high it is there, for whoever looks for the ground.
float land(float2 p)
{
    float2 at = float2(p.x / (Wide * (p.y + 0.7)) + 0.5, sqrt(max(p.y, 0) / Deep1));
    float u;
    if (any(abs(at - 0.5) > 0.5)) return max(ground(p, 5, u), Lake); // On a very wide screen.
    float2 k = Laid.SampleLevel(Clamp, at, 0);
    return max(p.y < 7 ? grown(p, k.x, k.y, u) : k.x, Lake);
}

/// The land alone, without trees and water.
float bare(float2 p)
{
    float2 at = float2(p.x / (Wide * (p.y + 0.7)) + 0.5, sqrt(max(p.y, 0) / Deep1));
    return any(abs(at - 0.5) > 0.5) ? hills(p, 3) : Laid.SampleLevel(Clamp, at, 0).x;
}

float4 Show(Point v) : SV_Target
{
    lights();
    float t = Time.x, far = 60;
    float2 p = place(v.uv);
    float2 lit = flash();
    float chance = frac(52.9829189 * frac(dot(v.at.xy, float2(0.06711056, 0.00583715))));
    float sway = 0.03 * sin(t * 0.05);
    float3 o = float3(sway, 0.40, 0), d = normalize(float3(p.x, 0.55 - p.y, 1.15));
    float fog = Weather.w, snowy = Holiday.y, wet = Weather.y;
    float3 c, above = sky(d, true);

    // Down to the hills.
    float s = 0.25; bool hit = false;
    if (d.y < 0.24)
    {
        float before = s;
        // A ray that runs low over the land needs many steps. With too few it ends in the air, and sky shows below the mountains.
        for (int i = 0; i < 260 && s < 16; i++)
        {
            float3 q = o + d * s;
            float gap = q.y - land(q.xz);
            if (gap < 0.0011 * s) { hit = true; break; }
            before = s; s += max(gap * (s > 3.4 ? 0.36 : 0.50), 0.0036 * s);
        }
        if (hit) for (int j = 0; j < 4; j++) { float m = (before + s) * 0.5; float3 q = o + d * m; if (q.y < land(q.xz)) s = m; else before = m; }
    }
    float4 k = float4(0, 0, 0, 1);
    if (!hit) k = over(o, d, chance, lit);
    c = above * k.w + k.rgb;
    if (hit)
    {
        far = s;
        float3 q = o + d * s, back = normalize(Sun.xyz * float3(1, 1, -0.55) + float3(0, 0.12, 0));
        float tree, e = 0.0022 * s + 0.0012;
        float h = ground(q.xz, 6, tree);
        float3 round = lerp(L.zenith, L.low, 0.4) + lerp(rgb(0x05080F), rgb(0x5A6A78), L.day) * 0.3 + float3(0.5, 0.55, 0.8) * lit.x * 0.7;
        float3 g;
        if (h <= Lake + 0.0004)
        {
            // Water: the sky the other way round, broken by the wind and the rain.
            float w = 0.012 + 0.05 * Wind.w + 0.05 * wet;
            float deep = saturate((Lake - hills(q.xz, 5)) * 30), breeze = 0.35 + 0.9 * smoothstep(0.3, 0.7, noise(q.xz * 1.3 + float2(t * 0.03, 0)));
            float2 a = q.xz * float2(30, 85); w *= breeze * (0.35 + 0.65 * deep);
            float2 rip = float2(noise(a + t * 0.8) + 0.5 * noise(a * 2.3 - t * 1.1) - 0.75, noise(a.yx * 0.8 - t * 0.7) + 0.5 * noise(a.yx * 1.9 + t) - 0.75) * saturate(3.4 / s);
            float3 n = normalize(float3(rip.x * w, 1, rip.y * w * 2));
            float3 r = reflect(d, n); r.y = abs(r.y) + 0.02 * saturate(1.6 - 0.4 * s); r = normalize(r);
            // The far shore and the mountains stand on their heads.
            float rs = 0.03, rb = 0; bool shore = false;
            for (int i = 0; i < 48 && s + rs < 16; i++)
            {
                float3 z = q + r * rs; float gap = z.y - bare(z.xz);
                if (gap < 0) { shore = true; break; }
                rb = rs; rs += max(gap * 0.45, 0.012 + 0.022 * rs);
            }
            float4 m = float4(0, 0, 0, 1);
            if (!shore) m = over(q, r, 0.5, lit); // Where land is in the way, no cloud is seen.
            g = (sky(r, false) * m.w + m.rgb) * 0.72 + lerp(rgb(0x4E8E86), rgb(0x0A2A38), deep) * L.day * 0.25;
            g += L.warm * pow(saturate(dot(r, Sun.xyz)), 300) * 4;
            if (shore)
            {
                for (int j = 0; j < 4; j++) { float m = (rb + rs) * 0.5; float3 z = q + r * m; if (z.y < bare(z.xz)) rs = m; else rb = m; }
                float2 z = (q + r * rs).xz; float b = 0.03 + 0.006 * rs, high = bare(z);
                float3 side = normalize(float3(bare(z - float2(b, 0)) - bare(z + float2(b, 0)), 2 * b, bare(z - float2(0, b)) - bare(z + float2(0, b))));
                float3 there = lerp(lerp(rgb(0x4E7A3A), rgb(0x22402A), wood(z)), rgb(0x7C7A7A), smoothstep(0.30, 0.55, high));
                there = lerp(there, rgb(0xE9F0FA), max(smoothstep(0.70, 0.95, high + (noise(z * 2.6 + 11) - 0.5) * 0.3) * smoothstep(0.35, 0.62, side.y), snowy * 0.75) * 0.92);
                there *= L.warm * saturate(dot(side, back)) * 1.2 + round * (0.45 + 0.55 * side.y);
                float dim = 1 - exp(-pow((s + rs) * 0.082, 1.7) * (1 + 0.8 * L.grey + 1.1 * wet));
                g = lerp(g, lerp(there, lerp(L.low, L.zenith, 0.22), dim) * 0.82, 0.88);
            }
            float ice = saturate(snowy * 1.6 - 0.9);
            g = lerp(g, lerp(rgb(0x9FB6CC), rgb(0xDCE8F4), noise(q.xz * 9)) * (round + L.warm * 0.4), ice * 0.7);
        }
        else
        {
            float u;
            float3 n = normalize(float3(ground(q.xz - float2(e, 0), 6, u) - ground(q.xz + float2(e, 0), 6, u), 2 * e, ground(q.xz - float2(0, e), 6, u) - ground(q.xz + float2(0, e), 6, u)));
            float sn = fmod(Time.z + 0.3, 4);
            float autumn = saturate(1 - abs(sn - 2.5) * 1.5), winter = saturate(1 - abs(sn - 3.55) * 1.6), spring = saturate(1 - abs(sn - 0.5) * 1.6);
            float patch1 = noise(q.xz * 5 + 2), fine = noise(q.xz * 90);
            float3 grass = lerp(rgb(0x4E8A3A), rgb(0x86A84A), patch1);
            grass = lerp(grass, rgb(0x6FB04A), spring * 0.6); grass = lerp(grass, lerp(rgb(0xA0843E), rgb(0xB89A50), patch1), autumn * 0.65); grass = lerp(grass, rgb(0x7E7A54), winter * 0.7);
            grass *= 0.75 + 0.5 * fine;
            // Fields between the woods.
            float2 f0 = mul(turn(0.35), q.xz) * 1.9 + (float2(noise(q.xz * 1.1), noise(q.xz * 1.1 + 9)) - 0.5) * 0.8, f = floor(f0), f1 = abs(frac(f0) - 0.5);
            float sown = step(0.60, hash(f)) * smoothstep(4.6, 2.6, q.z), hedge = smoothstep(0.462, 0.485, max(f1.x, f1.y) + (fine - 0.5) * 0.03);
            float row = 0.5 + 0.5 * sin((hash(f + 1) > 0.5 ? f0.x : f0.y) * 90); row = lerp(0.5, row, saturate(1.6 - s * 0.9));
            float3 crop = lerp(lerp(rgb(0xBCA452), rgb(0x6C9C46), step(0.45, hash(f + 3))), rgb(0x9A7A50), step(0.82, hash(f + 5)));
            crop = lerp(crop, rgb(0x8A7C5C), winter * 0.7) * (0.78 + 0.30 * row) * (0.80 + 0.4 * fine);
            grass = lerp(grass, crop, sown * 0.80);
            grass = lerp(grass, rgb(0x2E5230) * (0.7 + 0.6 * fine), sown * hedge * 0.75);
            grass *= 0.88 + 0.24 * clouds(q.xz * 14, 3);
            float2 one = floor(mul(Askew, q.xz) * 46); float2 grew = hash2(one); bool fir = grew.y > 0.42; float kind = hash(one + 9);
            float3 leaf = fir ? lerp(rgb(0x16402C), rgb(0x2C5F3A), hash(one)) : lerp(rgb(0x3F6F2E), rgb(0x6C9440), hash(one));
            leaf = lerp(leaf, lerp(rgb(0xC04A1C), rgb(0xE8AC38), kind), fir ? 0 : autumn);
            leaf = lerp(leaf, lerp(rgb(0x9FBF58), rgb(0xE8A8BE), step(0.80, kind)), fir ? 0 : spring * 0.7);
            leaf = lerp(leaf, rgb(0x6E6250), fir ? 0 : winter * 0.8);
            leaf *= 0.62 + 0.55 * saturate((h - hills(q.xz, 6)) * 34); // Dark below, and lighter where the tops are.
            float wetland = smoothstep(Lake + 0.011, Lake + 0.001, h);
            grass = lerp(grass, lerp(rgb(0xB8A67E), rgb(0x7A6C50), smoothstep(Lake + 0.005, Lake, h)), wetland * 0.85);
            g = lerp(grass, leaf, tree);
            float high = smoothstep(0.42, 0.62, h + (fine - 0.5) * 0.12);
            float strata = noise(float2(h * 34 + noise(q.xz * 3) * 3, 2)), steep = smoothstep(0.92, 0.66, n.y);
            g = lerp(g, lerp(rgb(0x5E6068), rgb(0x9C948C), strata) * (0.62 + 0.60 * clouds(q.xz * 16, 3)), max(high * 0.9, steep * smoothstep(0.22, 0.36, h) * 0.85));
            // Snow on the peaks always, and everywhere when it lies.
            float white = max(smoothstep(0.76, 0.92, h + (noise(q.xz * 7) - 0.5) * 0.24 + (noise(q.xz * 0.9 + 40) - 0.5) * 0.55 + (noise(q.xz * 2.6 + 11) - 0.5) * 0.22 + (fine - 0.5) * 0.18 + n.z * 0.10) * smoothstep(0.35, 0.62, n.y), saturate(snowy * 1.5 - (1 - n.y) * 1.6 - tree * (0.30 + 0.35 * step(0.42, hash2(floor(mul(Askew, q.xz) * 46)).y)) + (fine - 0.5) * 0.25 * (1 - snowy)) * step(0.02, snowy));
            g = lerp(g, rgb(0xE9F0FA), white * 0.92);
            g *= 1 - 0.28 * wet * (1 - white);
            // Shadows of the clouds run over the land.
            float shadow = cloud(float3(q.x, 0, q.z) + back * float3(1, 1, -1) * ((Base + 0.4) / max(back.y, 0.25)), 3);
            float l = saturate(dot(n, back)) * (1 - 0.75 * saturate(shadow * 1.4));
            float3 shady = lerp(round, float3(0.30, 0.36, 0.62) * (0.35 + 0.5 * L.day), L.dusk * 0.62 * (1 - L.grey)); // Away from a low sun the land is blue.
            g *= L.warm * l * 1.75 + shady * (0.45 + 0.55 * n.y) * (0.85 + 0.55 * white * L.grey);
            g += float3(0.30, 0.42, 0.75) * L.night * 0.012 * n.y * (1 + white * 3);
            g *= 0.72 + 0.28 * saturate(tree < 0.05 ? 1 : (h - hills(q.xz, 6)) * 42);
            // Somebody lives here: lit windows when it gets dark.
            float2 a = q.xz * 7, i = floor(a);
            if (hash(i + 21) > 0.955 && q.z > 0.9 && q.z < 5)
            {
                float3 z = float3((i.x + 0.5) / 7, 0, (i.y + 0.5) / 7); z.y = hills(z.xz, 5) + 0.006;
                float dotted = length(cross(d, normalize(z - o))) / 0.0017;
                g += float3(1.0, 0.62, 0.24) * (exp(-dotted * dotted) * 2.2 + exp(-dotted * 0.6) * 0.18) * saturate(1.15 - L.day * 1.3 + L.grey * 0.25);
            }
        }
        float haze = 1 - exp(-pow(s * 0.082, 1.7) * (1 + 0.8 * L.grey + 1.1 * wet));
        float3 air = lerp(lerp(L.low, L.zenith, 0.22), rgb(0x8E86B4) * (0.25 + 0.6 * L.day), L.dusk * 0.45 * (1 - L.grey)) + L.warm * pow(saturate(dot(d, Sun.xyz)), 8) * 0.25;
        c = lerp(g, lerp(air, sky(d, false), smoothstep(9, 16, s) * 0.6), saturate(haze)); // Without stars and clouds, which are behind the mountains.
    }

    // Windmills on the hills. They turn as the wind blows.
    for (int w = 0; w < 4; w++)
    {
        float3 at = w == 0 ? float3(-1.50, 0, 2.85) : w == 1 ? float3(-2.10, 0, 3.15) : w == 2 ? float3(2.06, 0, 2.80) : float3(-1.05, 0, 6.2);
        at.y = hills(at.xz, 5) - 0.01;
        float3 r = at - o; float size = 0.36 / r.z * 1.15;
        float2 foot = float2(r.x / r.z * 1.15, 0.55 - r.y / r.z * 1.15), z = p - foot;
        if (abs(z.x) > size * 0.8 || z.y > 0 || z.y < -size * 1.7) continue;
        if (far < length(r) - 0.35) continue;
        float px = Size.w, high = saturate(-z.y / size);
        float a = inside(abs(z.x) - lerp(0.020, 0.011, high) * size - px * 0.3, px) * step(-z.y, size);
        float2 y = z + float2(0, size);
        a = max(a, inside(length(y) - size * 0.026, px));
        float turned = Wind.z * (1 + 0.13 * w) + w * 1.3;
        for (int b = 0; b < 3; b++)
        {
            float2 q = mul(turn(turned + b * 2.0944), y);
            float along = -q.y / (size * 0.56);
            a = max(a, inside(abs(q.x + size * 0.008 * along) - size * lerp(0.022, 0.004, saturate(along)) - px * 0.25, px) * step(0, along) * step(along, 1));
        }
        float3 body = rgb(0xF2F4F6) * (L.warm * 0.75 + lerp(L.zenith, L.low, 0.6) * 0.75 + 0.004 + lit.x * 0.4);
        body = lerp(body, L.low, 1 - exp(-r.z * 0.10 * (1 + L.grey + wet)));
        c = lerp(c, body, a);
        c += float3(1, 0.10, 0.06) * exp(-dot(y, y) / (size * size * 0.0016)) * L.night * (0.5 + 0.5 * sin(t * 2.1 + w)) * 0.8;
    }

    // A bolt, where the sky is brightest.
    if (lit.x > 0.03)
    {
        float2 q = p - float2(lit.y, 0); float n = floor(t / lerp(13, 5.5, Wind.y));
        float x = (noise(float2(p.y * 9, n * 7.3)) - 0.5) * 0.20 + (noise(float2(p.y * 34, n * 3.1)) - 0.5) * 0.05 + (noise(float2(p.y * 120, n)) - 0.5) * 0.012;
        float gap = abs(q.x - x), ends = smoothstep(0.50, 0.44, p.y) * step(far, 59) + step(60, far) * smoothstep(0.56, 0.5, p.y);
        c += float3(0.75, 0.82, 1.2) * (exp(-gap * 900) * 6 + exp(-gap * 60) * 0.35) * lit.x * ends * step(9, far);
        c += float3(0.35, 0.40, 0.60) * lit.x * 0.16;
    }

    // Fog lies in the hollows, and comes and goes.
    if (fog > 0.01)
    {
        float3 q = o + d * min(far, 30);
        float drift = clouds(float2(p.x * 1.3 - t * 0.012, p.y * 3.2 + t * 0.004), 4);
        float a = 1 - exp(-pow(min(far, 14) * 0.62, 1.15) * fog * fog * (0.10 + 1.25 * drift * drift) * exp(-max(d.y, 0) * 7 * (1.3 - fog)));
        c = lerp(c, lerp(L.low, L.zenith, 0.25) * 0.92 + lerp(rgb(0x060A12), rgb(0x8E9AA6), L.day) * 0.15, saturate(a) * 0.96);
    }

    float flakes = 0; // They stay white behind the page too.
    float slant = clamp(Wind.x, -1, 1);
    // Rain in four depths. Near drops are long and few.
    if (wet > 0.01)
    {
        float3 drop = lerp(L.low, float3(0.55, 0.66, 0.80) * (0.10 + 0.9 * L.day), 0.5) + lit.x * 0.6;
        float sum = 0;
        for (int i = 0; i < 4; i++)
        {
            float z = 1 + i * 0.85;
            float2 q = float2(p.x + p.y * slant * 0.55 + i * 0.37, p.y) * float2(34 * z, 2.1 * z);
            q.y -= t * (6.4 + i * 0.7);
            float column = floor(q.x); q.y += hash1(column + i * 57) * 17;
            float2 r = hash2(float2(column, floor(q.y) + i * 13)), f = frac(q);
            float line1 = saturate(1 - abs(f.x - 0.2 - 0.6 * r.y) / max(0.07, Size.w * 34 * z * 0.9)) * smoothstep(0, 0.5, f.y) * smoothstep(0.72, 0.6, f.y);
            sum += line1 * step(r.x, 0.16 + 0.62 * wet) * (0.34 - 0.055 * i);
        }
        c += drop * sum * (0.45 + 0.75 * wet);
        c = lerp(c, lerp(L.low, L.zenith, 0.3), 0.16 * wet);
    }
    // Snow in six.
    if (Weather.z > 0.01)
    {
        float sum = 0;
        for (int i = 0; i < 6; i++)
        {
            float z = 3.2 + i * 2.9;
            // Each column of air falls at its own speed, and what they show is never a round dot.
            float2 q = float2(p.x + slant * (0.16 * p.y - 0.10 * t / (1 + i * 0.35)) + 0.02 * sin(t * 0.31 + p.y * 5 + i * 2), p.y) * z + i * 5.3;
            float column = floor(q.x), own = hash1(column + i * 31);
            q.y -= frac(t * (0.105 - 0.008 * i) * (0.75 + 0.6 * own) * z / 64 + own) * 64;
            float2 j = float2(column, floor(q.y)); j.y -= 64 * floor(j.y / 64);
            float2 r = hash2(j + i * 57), r2 = hash2(j.yx + 40 + i * 7), f = frac(q) - 0.5 - (r2 - 0.5) * 0.44 - float2(0.12 * sin(t * (0.7 + r.y) + r2.y * 40), 0);
            float size = 0.022 + 0.040 * r.y * r.y, blur = 0.030 * saturate(1 - i * 0.6), w = sqrt(size * size + blur * blur) + Size.w * z * 0.55;
            f.y = sign(f.y) * max(abs(f.y) - 0.012, 0); float2 e = f - (r2.yx - 0.5) * size * 1.6;
            sum += (0.70 * exp(-dot(f, f) * 1.6 / (w * w)) + 0.55 * exp(-dot(e, e) * 2.6 / (w * w))) * min(1, size * size * 1.8 / (w * w)) * step(r.x, 0.20 + 0.65 * Weather.z) * (1 - 0.05 * i);
        }
        flakes = saturate(sum);
        float3 flake = lerp(rgb(0x5A6C92), rgb(0xFFFFFF), 0.25 + 0.75 * L.day);
        c = lerp(c, flake * lerp(1.7, lerp(1, 0.86, L.grey), Time.w), saturate(sum) * 0.92);
        c = lerp(c, lerp(L.low, L.zenith, 0.3) * 1.2, 0.08 * Weather.z);
    }
    return shown(c, v.at.xy, max(Time.w, max(0.3, flakes)));
}
