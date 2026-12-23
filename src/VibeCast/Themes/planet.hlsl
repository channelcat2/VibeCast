// A ringed giant with two moons, in front of a cloud of stars. Real shapes in space: every pixel looks along a ray.

static const float3 Middle = float3(1.62, 0.34, 6.2);
static const float Round = 1.72;

float sphere(float3 o, float3 d, float3 at, float r)
{
    float3 q = o - at;
    float b = dot(q, d), c = dot(q, q) - r * r, h = b * b - c;
    return h < 0 ? -1 : -b - sqrt(h);
}
/// How dense the ring is, by how far out it is.
float ring(float r)
{
    float x = (r - 1.28) / 1.05;
    if (x < 0 || x > 1) return 0;
    float n = noise(float2(x * 34, 3)) * 0.5 + noise(float2(x * 95, 9)) * 0.3 + noise(float2(x * 260, 5)) * 0.2;
    float a = smoothstep(0, 0.05, x) * smoothstep(1, 0.95, x) * lerp(0.25, 1, smoothstep(0.30, 0.62, n));
    a *= 1 - 0.92 * exp(-pow((x - 0.63) * 38, 2));
    a *= lerp(0.45, 1, smoothstep(0.10, 0.25, x));
    return a;
}

float3 giant(float3 n, float t, float far)
{
    float turned = t * 0.012;
    float lat = asin(clamp(n.y, -1, 1)), lon = atan2(n.x, -n.z);
    float drift = sin(lat * 9) * 0.35;
    float2 q = float2((lon + turned * (1 + drift)) * 2.2, lat * 5);
    float w = clouds(float2(q.x * 1.6, q.y * 2.6), 5);
    float swirl = clouds(float2(q.x * 3.1 + w * 2.6, q.y * 5 + w * 1.6 + t * 0.004), 5);
    float band = lat * 7.5 + (swirl - 0.5) * 1.25 + (w - 0.5) * 0.8;
    float s = 0.5 + 0.5 * sin(band * 2.1), s2 = 0.5 + 0.5 * sin(band * 5.3 + 1.7);
    float3 c = lerp(rgb(0xC98A5E), rgb(0xF2DCB8), s);
    c = lerp(c, rgb(0x9A4E46), 0.55 * smoothstep(0.55, 1, s2) * (1 - s * 0.5));
    c = lerp(c, rgb(0x6E7FA8), 0.55 * smoothstep(0.75, 1.35, abs(lat)));
    // The storm that never ends.
    float2 e = float2(frac((lon + turned * 1.1 + 2.4) / (2 * PI)) * 2 * PI - PI, lat + 0.36);
    e *= float2(1, 2.1);
    float r = length(e);
    float eye = clouds(mul(turn(5 * exp(-r * 4)), e) * 9 + 4, 4);
    c = lerp(c, lerp(rgb(0xE9744A), rgb(0xFBE3C6), eye), smoothstep(0.34, 0.20, r) * 0.85);
    return c * (0.72 + 0.5 * swirl);
}

float3 nebula(float3 d, float t)
{
    float3 q = d * 2.3 + float3(0, t * 0.0016, 0);
    float a = clouds(q + 3, 5), b = clouds(q * 1.7 + a * 1.8 + 9, 5);
    float dust = smoothstep(0.42, 0.75, a) , glow = smoothstep(0.40, 0.80, b);
    float3 c = rgb(0x05060F) + rgb(0x3A2A7A) * dust * 0.42 + rgb(0xB0426E) * glow * dust * 0.60 + rgb(0x1D6E8E) * glow * (1 - dust) * 0.26;
    return c * (0.6 + 0.5 * clouds(q * 6, 3));
}

float4 Show(Point v) : SV_Target
{
    float t = Time.x;
    float2 p = place(v.uv);
    float3 o = float3(0.10 * sin(t * 0.021), 0.06 * sin(t * 0.017 + 1), 0);
    float3 d = normalize(float3(p.x, 0.42 - p.y, 1.06));
    float3 sun = normalize(float3(-0.78, 0.34, -0.34));
    float2x2 tip = turn(0.42), lean = turn(-0.40);
    float3 c = nebula(d, t);
    c += stars(p * 40, 0.34, t) * 0.7 + stars(p * 17 + 30, 0.16, t) * 1.1 + falling(p, t + 4, Size.w);

    // The small moons go around it.
    float3 moonAt[2];
    float a0 = t * 0.020 + 2.75, a1 = t * 0.013 + 0.5;
    moonAt[0] = float3(cos(a0) * 4.0, sin(a0) * 0.75, sin(a0) * 4.0);
    moonAt[1] = float3(cos(a1) * 5.6, -sin(a1) * 1.1 + 0.3, sin(a1) * 5.2);
    float near = 1e5;

    float hit = sphere(o, d, Middle, Round);
    float3 q = o + d * dot(Middle - o, d) - Middle;
    float beside = length(q) / Round;
    if (hit > 0)
    {
        near = hit;
        float3 n = (o + d * hit - Middle) / Round, m = n;
        m.xy = mul(lean, m.xy); m.yz = mul(tip, m.yz);
        float l = dot(n, sun);
        float day = smoothstep(-0.10, 0.75, l);
        // The shadow of the ring falls on it.
        float3 s = sun; s.xy = mul(lean, s.xy); s.yz = mul(tip, s.yz);
        float k = -m.y / s.y;
        float shade = k > 0 ? 1 - 0.80 * ring(length((m + s * k).xz)) : 1;
        c = giant(m, t, hit) * (day * 1.45 * shade + 0.006);
        float rim = pow(1 - saturate(dot(n, -d)), 3.2);
        c += float3(0.95, 0.72, 0.55) * rim * day * 0.65 + float3(1.0, 0.42, 0.22) * exp(-pow((l + 0.02) * 9, 2)) * 0.10;
        float edge = inside((beside - 1) * Round, Size.w * 9);
        c = lerp(nebula(d, t), c, edge);
    }
    else
    {
        float halo = exp(-(beside - 1) * 17) * smoothstep(-0.55, 0.6, dot(normalize(q), sun));
        c += float3(1.0, 0.66, 0.44) * halo * 0.40;
    }
    // The ring.
    float3 ro = o - Middle, rd = d;
    ro.xy = mul(lean, ro.xy); ro.yz = mul(tip, ro.yz);
    rd.xy = mul(lean, rd.xy); rd.yz = mul(tip, rd.yz);
    float k = -ro.y / rd.y;
    float ringAt = k;
    float4 band = 0;
    if (k > 0)
    {
        float3 h = ro + rd * k;
        float r = length(h.xz) / Round, a = ring(r);
        float3 s = sun; s.xy = mul(lean, s.xy); s.yz = mul(tip, s.yz);
        // The planet's own shadow lies on it.
        float along = dot(h, s), off = length(h - s * along) / Round;
        float shade = along < 0 ? smoothstep(0.96, 1.05, off) : 1;
        float ice = noise(float2(atan2(h.z, h.x) * 60 + t * 0.25 / max(r, 0.2), r * 140));
        float3 col = lerp(rgb(0xB89878), rgb(0xF4E6CE), noise(float2(r * 30, 1))) * (0.85 + 0.35 * ice);
        band = float4(col * (0.035 + 1.05 * shade), a * 0.90);
        if (hit < 0 || k < hit) c = lerp(c, band.rgb, band.a);
    }
    [unroll] for (int i = 0; i < 2; i++)
    {
        float rr = i ? 0.115 : 0.20;
        float3 at = Middle + moonAt[i];
        float h = sphere(o, d, at, rr);
        if (h > 0 && h < near)
        {
            float3 n = (o + d * h - at) / rr;
            float craters = clouds(n * (i ? 3 : 4.5) + 5 * i, 5);
            float l = saturate(dot(n, sun) + 0.35 * (craters - 0.5));
            float3 m = lerp(i ? rgb(0x7E8AA0) : rgb(0x9B7F6A), i ? rgb(0xE6EEF6) : rgb(0xEAD8C2), craters) * (l * 1.35 + 0.008);
            float3 qq = o + d * dot(at - o, d) - at;
            float cover = k > 0 && k < h ? 1 - band.a : 1;
            c = lerp(c, m, inside(length(qq) - rr, Size.w * h) * cover);
        }
    }
    // Light of the sun, which is just out of the picture.
    float glare = saturate(dot(d, normalize(float3(-1.02, 0.50, 0.75))));
    c += float3(1.0, 0.84, 0.62) * (pow(glare, 26) * 0.16 + pow(glare, 90) * 0.5);
    return shown(c, v.at.xy);
}
