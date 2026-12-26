// A ringed giant with two moons, in front of a cloud of stars. Real shapes in space: every pixel looks along a ray.

static const float3 Middle = float3(1.62, 0.34, 6.2);
static const float Round = 1.72;
static const float3 giantShine = float3(0.075, 0.058, 0.042); // What the planet gives back to its ring.

float sphere(float3 o, float3 d, float3 at, float r)
{
    float3 q = o - at;
    float b = dot(q, d), c = dot(q, q) - r * r, h = b * b - c;
    return h < 0 ? -1 : -b - sqrt(h);
}
/// The ring by how far out it is: its colour, and how dense it is. It is made of thousands of ringlets, in a few broad parts with gaps between them.
float4 ring(float r, float px)
{
    float x = (r - 1.24) / 1.12;
    if (x < 0 || x > 1) return 0;
    // Ringlets finer than a pixel become their middle.
    float fine = saturate(0.0022 / max(px, 1e-5)), n = noise(float2(x * 21, 3)), m = noise(float2(x * 74, 9)), f = lerp(0.5, noise(float2(x * 310, 5)), fine), g = lerp(0.5, noise(float2(x * 900, 7)), saturate(fine * 1.6 - 0.8));
    float grain = n * 0.42 + m * 0.30 + f * 0.18 + g * 0.10;
    // From the inside: a veil, the bright broad part, a dark gap, the outer part with a thin gap of its own, and a lone thread.
    float veil = smoothstep(0.0, 0.16, x) * 0.26, broad = smoothstep(0.17, 0.20, x) * smoothstep(0.605, 0.595, x), outer = smoothstep(0.655, 0.665, x) * smoothstep(0.915, 0.905, x);
    float a = veil * (1 - broad) * smoothstep(0.62, 0.58, x) * (0.5 + n) + broad * lerp(0.52, 1.0, smoothstep(0.34, 0.60, grain)) + outer * lerp(0.36, 0.80, smoothstep(0.36, 0.60, grain));
    a *= 1 - 0.88 * exp(-pow((x - 0.845) * 210, 2)) * outer;
    a += 0.05 * smoothstep(0.60, 0.62, x) * smoothstep(0.66, 0.64, x) + 0.42 * exp(-pow((x - 0.962) * 260, 2));
    float3 c = lerp(rgb(0x8C6A50), rgb(0xF3E2C6), smoothstep(0.30, 0.66, grain));
    c = lerp(c, rgb(0xC9A07C), broad * smoothstep(0.55, 0.20, x) * 0.45); c = lerp(c, rgb(0xB9B6B8), outer * 0.45);
    return float4(c, saturate(a));
}

/// Winds of a giant: jets that go to both sides, and between them the air rolls up.
float3 giant(float3 n, float t, float px)
{
    float lat = asin(clamp(n.y, -1, 1)), lon = atan2(n.x, -n.z);
    float jet = sin(lat * 11.0 + 0.6) * exp(-lat * lat * 1.1), roll = 1 - abs(jet);
    float2 q = float2((lon + t * 0.010) * 2.0 + jet * 0.35 + t * 0.0035 * jet, lat * 5);
    // Each turn moves the place by what the one before found, as wind does with clouds.
    float2 w = float2(clouds(q * float2(1.4, 2.4) + 3, 4), clouds(q * float2(1.6, 2.2) + 17, 4)) - 0.47;
    float2 z = q + w * float2(1.1, 0.75) * (0.35 + 0.65 * roll);
    float2 w2 = float2(noise(z * float2(5, 9) + float2(t * 0.012, 4)), noise(z * float2(6, 8) + 31)) - 0.5;
    z += w2 * float2(0.34, 0.16) * (0.3 + 0.7 * roll);
    float swirl = clouds(z * float2(2.6, 7.0), 6), thread = clouds(z * float2(3.2, 34), 4);
    float band = z.y / 5 * 7.4 + (swirl - 0.5) * 0.75;
    float s = 0.5 + 0.5 * sin(band * 2.1), s2 = 0.5 + 0.5 * sin(band * 5.3 + 1.7), s3 = 0.5 + 0.5 * sin(band * 11.7 + 0.4);
    float3 c = lerp(rgb(0xBD7748), rgb(0xF6E6CA), smoothstep(0.12, 0.88, s));
    c = lerp(c, rgb(0x8E4536), 0.62 * smoothstep(0.58, 1, s2) * (1 - s * 0.6));
    c = lerp(c, rgb(0xE9B98A), 0.35 * smoothstep(0.6, 1, s3));
    c = lerp(c, rgb(0xFFF6E4), 0.55 * smoothstep(0.56, 0.74, swirl) * s);
    c = lerp(c, rgb(0x5F7598), 0.62 * smoothstep(0.80, 1.35, abs(lat)));
    // The storm that never ends, in a collar of white clouds, and smaller ones behind it.
    float2 e = float2(frac((lon + t * 0.011 + 2.4) / (2 * PI)) * 2 * PI - PI, lat + 0.36);
    float2 k = e * float2(1, 2.0); float r = length(k);
    float2 o = mul(turn(6.5 * exp(-r * 5.5) + t * 0.01), k);
    float eye = clouds(o * float2(9, 13) + 4, 5);
    c = lerp(c, rgb(0xFFF3E0), smoothstep(0.44, 0.34, r) * smoothstep(0.22, 0.32, r) * 0.65);
    c = lerp(c, lerp(rgb(0xC4502E), rgb(0xF6C6A0), smoothstep(0.30, 0.72, eye)) * (1 - 0.25 * exp(-r * r * 90)), smoothstep(0.31, 0.24, r) * 0.92);
    [unroll] for (int i = 0; i < 4; i++)
    {
        float2 b = (e - float2(0.62 + i * 0.29, -0.13 + 0.02 * sin(i * 5.0))) * float2(1, 1.35);
        float d = length(b) / (0.070 - 0.009 * i);
        c = lerp(c, rgb(0xFFF4E2) * (0.86 + 0.14 * sin(atan2(b.y, b.x) * 2 + d * 7)), smoothstep(1.0, 0.70, d) * 0.75);
    }
    return c * (0.60 + 0.42 * swirl + 0.34 * thread);
}

float3 nebula(float3 d, float t)
{
    float3 q = d * 2.1 + float3(0, t * 0.0012, 0);
    float3 w = float3(clouds(q + 3, 4), clouds(q + 19, 4), clouds(q + 31, 3)) - 0.47;
    float a = clouds(q * 1.2 + w * 1.7 + 3, 5), b = clouds(q * 2.2 + w * 2.9 + 9, 5), fine = clouds(q * 7 + w * 6, 4);
    // Gas that glows, and dust in front of it that takes the light away. Where they meet, the edge is brightest.
    float gas = smoothstep(0.34, 0.80, a), dust = smoothstep(0.46, 0.66, b + (fine - 0.5) * 0.35), edge = smoothstep(0.30, 0.52, b) * (1 - dust);
    float3 c = rgb(0x04050C) + rgb(0x2B2470) * gas * 0.45 + rgb(0x135C80) * smoothstep(0.40, 0.75, 1 - a) * edge * 0.26;
    c += rgb(0xC04A70) * gas * gas * edge * 0.75 + rgb(0xFFA878) * pow(gas * edge, 3) * 0.75;
    return c * (0.55 + 0.75 * fine) * (1 - 0.72 * dust * gas);
}

/// A few bright stars, with the cross that a telescope gives them.
float3 suns(float2 p, float t)
{
    float2 i = floor(p), f = frac(p) - 0.5, r = hash2(i + 3.1);
    if (r.x > 0.17) return 0;
    float2 e = f - (hash2(i + 47) - 0.5) * 0.5; float d = length(e), size = 0.5 + r.y;
    float cross_ = exp(-abs(e.x) * 150) * exp(-abs(e.y) * 16 / size) + exp(-abs(e.y) * 150) * exp(-abs(e.x) * 16 / size);
    float3 tone = lerp(float3(1.0, 0.72, 0.50), float3(0.62, 0.78, 1.25), hash(i + 8.3));
    return tone * (0.0016 * size / (d * d + 0.0007) + cross_ * 0.42 * size) * smoothstep(0.5, 0.2, d) * (0.9 + 0.1 * sin(t * 1.3 + r.y * 70)) * 0.62;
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
    float veil = saturate(1 - dot(c, 1.6)); // Dust hides those behind it.
    c += (stars(p * 96, 0.42, t) * 0.22 + stars(p * 52, 0.34, t) * 0.45 + stars(p * 23 + 30, 0.14, t) * 0.75) * (0.4 + 0.6 * veil) + suns(p * 3.4 + 11, t) + falling(p, t + 4, Size.w);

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
        float day = saturate(l * 1.05 + 0.03); day *= lerp(0.55, 1, smoothstep(0, 0.35, l)); // Air bends a little light over the edge of the day.
        // The shadow of the ring falls on it.
        float3 s = sun; s.xy = mul(lean, s.xy); s.yz = mul(tip, s.yz);
        float k = -m.y / s.y;
        float shade = k > 0 ? 1 - 0.86 * ring(length((m + s * k).xz), Size.w * 5).a : 1;
        float3 skin = giant(m, t, Size.w * hit);
        // By night the ring lights it, more on the side that it shows itself to.
        c = skin * (float3(1.62, 1.50, 1.36) * day * shade + float3(0.020, 0.015, 0.012) * (0.3 + saturate(0.6 - abs(m.y))) + rgb(0x1B2A48) * 0.02);
        float rim = pow(1 - saturate(dot(n, -d)), 3.2);
        c *= 1 - 0.38 * rim;
        c += float3(0.62, 0.72, 1.0) * rim * day * 0.52 + skin * float3(1.0, 0.36, 0.14) * exp(-pow((l - 0.03) * 10, 2)) * 0.22;
        float edge = inside((beside - 1) * Round, Size.w * 9);
        c = lerp(nebula(d, t), c, edge);
    }
    else
    {
        float halo = smoothstep(-0.25, 0.8, dot(normalize(q), sun));
        c += (float3(0.55, 0.70, 1.0) * exp(-(beside - 1) * 90) * 0.55 + float3(1.0, 0.72, 0.50) * exp(-(beside - 1) * 13) * 0.10) * halo;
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
        float r = length(h.xz) / Round; float4 z = ring(r, Size.w * k / Round / max(abs(rd.y), 0.12));
        float3 s = sun; s.xy = mul(lean, s.xy); s.yz = mul(tip, s.yz);
        // The planet's own shadow lies on it.
        float along = dot(h, s), off = length(h - s * along) / Round;
        float shade = along < 0 ? smoothstep(0.985, 1.03 + 0.02 * length(h), off) : 1;
        // Lumps of ice run around it, the inner ones faster. Now and then one of them glints.
        float2 i = float2((atan2(h.z, h.x) + t * 0.030 / pow(max(r, 0.5), 1.5)) * 130, r * 260);
        float ice = noise(i) * 0.6 + noise(i * float2(3.1, 1.7)) * 0.4, glint = smoothstep(0.86, 0.98, noise(i * 2.3)) * smoothstep(0.6, 1, sin(t * 1.7 + hash(floor(i * 2.3)) * 90)) * saturate(0.0014 * 900 / (Size.y) + 0.4);
        // Light comes through where it is thin, so it shines more when the sun stands behind it.
        float through = pow(saturate(dot(d, sun)), 3) * (1 - z.a) * 1.6;
        float3 col = z.rgb * (0.80 + 0.45 * ice);
        float3 shine = giantShine * saturate(dot(normalize(-h), s) * -0.5 + 0.5) * exp(-(r - 1) * 1.5);
        band = float4(col * (0.012 + (0.90 + through) * shade + shine) + glint * shade * 0.9, z.a * 0.96);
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
            float craters = clouds(n * (i ? 3 : 4.5) + 5 * i, 5), pits = 0;
            // Craters: a dark floor, and a wall that is bright on the side away from the sun.
            [unroll] for (int j = 0; j < 3; j++)
            {
                float many = 2.6 + j * 2.7; float3 g = n * many + j * 7, u = floor(g), w = frac(g) - 0.5;
                float2 e = hash2(u.xy + u.z * 17.3 + i * 5); float3 o2 = w - (float3(e, frac(e.x * 7.7)) - 0.5) * 0.45;
                float z = length(o2) / (0.20 + 0.16 * e.y);
                pits += (smoothstep(1.0, 0.8, z) * (dot(normalize(o2 + 1e-4), sun) * -1.0) - 0.25 * smoothstep(0.7, 0.3, z)) * step(z, 1) * (0.9 - 0.22 * j);
            }
            float l = saturate(dot(n, sun) * (1 + 0.4 * pits) + 0.30 * (craters - 0.5) * saturate(dot(n, sun) * 4 + 0.6) + 0.16 * pits * saturate(dot(n, sun) * 5));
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
