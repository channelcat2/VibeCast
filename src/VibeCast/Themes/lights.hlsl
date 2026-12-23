// Northern lights over a lake that lies still, with firs at its shore. Drawn flat.

float3 aurora(float2 p, float t, float px)
{
    // A few curtains one behind the other. Each hangs from a line that wanders, and its rays go up from there.
    float3 sum = 0;
    [unroll] for (int k = 0; k < 4; k++)
    {
        float s = k * 7.7;
        float x = p.x * (0.9 + 0.25 * k) + s;
        float bend = clouds(float2(x * 0.8 + t * 0.012, t * 0.020 + s), 3) - 0.45;
        float foot = 0.30 - 0.045 * k + 0.42 * bend + 0.03 * sin(x * 3 + t * 0.05);
        float up = foot - p.y;
        // Folds: where the curtain turns its edge to us, it is brighter.
        float fold = x + 0.55 * noise(float2(x * 2.6 - t * 0.03, s + t * 0.05)) + 0.12 * noise(float2(x * 9 + t * 0.05, s));
        float rays = 0.10 + 1.5 * noise(float2(fold * 15, t * 0.10 + s)) * noise(float2(fold * 4 + 3, t * 0.06 - s)) + 0.42 * pow(noise(float2(fold * 46, t * 0.22)), 2);
        float tall = 0.11 + 0.20 * noise(float2(fold * 2.5, t * 0.05 + s));
        float shine = smoothstep(-0.012, 0.012, up) * exp(-max(up, 0) / tall) * rays;
        float seen = smoothstep(0.34, 0.72, noise(float2(x * 0.7 - t * 0.016, s + t * 0.012)));
        float high = saturate(up / 0.26);
        float3 colour = lerp(float3(0.10, 1.0, 0.42), float3(0.08, 0.55, 0.85), smoothstep(0.1, 0.55, high));
        colour = lerp(colour, float3(0.62, 0.16, 0.95), smoothstep(0.40, 1.0, high));
        colour += float3(0.9, 0.15, 0.45) * exp(-abs(up - 0.004) * 130) * 0.22;
        sum += colour * shine * seen * (1.05 - 0.17 * k);
    }
    return sum;
}

float3 sky(float2 p, float t, float px, bool fine)
{
    float3 c = lerp(rgb(0x020409), rgb(0x07182A), smoothstep(0.0, 0.62, p.y));
    c += float3(0.010, 0.05, 0.045) * smoothstep(0.25, 0.62, p.y);
    if (fine)
    {
        // The band of the milky way.
        float2 q = mul(turn(0.5), p - float2(0.35, 0.1));
        float band = exp(-q.y * q.y * 26) * clouds(q * float2(5, 9), 4);
        c += float3(0.035, 0.045, 0.07) * band * 0.7;
        c += stars(p * 40, 0.30 + 0.4 * band, t) * 0.5 + stars(p * 17 + 40, 0.09, t) * 0.8;
        c += falling(p, t, px);
    }
    c += aurora(p, t, px) * 0.62;
    return c;
}

float hills(float x, float k) { return 0.055 * clouds(float2(x * 2.3 + k * 11, k), 4) + 0.05 * noise(float2(x * 1.1 + k * 5, k + 3)); }

/// How far p is inside of a row of firs that stand at y = 0 and point up. More than 0 is a tree.
float firs(float2 p, float step_, float tall, float seed)
{
    float d = -1;
    float i = floor(p.x / step_);
    [unroll] for (int k = -1; k <= 1; k++)
    {
        float n = i + k;
        float2 r = hash2(float2(n, seed));
        float h = tall * (0.45 + 0.75 * r.x * r.x + 0.2 * r.y);
        float x = p.x - (n + 0.2 + 0.6 * r.y) * step_;
        float y = p.y / h;
        float tier = frac(y * 7 + r.x);
        float wide = h * 0.21 * pow(saturate(1.02 - y), 0.85) * (0.62 + 0.38 * (1 - tier)) * (0.9 + 0.2 * noise(float2(x * 260 + n * 9, y * 40)));
        d = max(d, y > 1 ? -1 : wide - abs(x));
    }
    return d;
}

float4 Show(Point v) : SV_Target
{
    float t = Time.x, px = Size.w;
    float2 p = place(v.uv);
    const float shore = 0.60;
    float3 c;
    float under = p.y - shore;
    float2 q = p;
    if (under > 0)
    {
        // The lake shows the sky again, drawn out by small waves.
        float w = (noise(float2(p.x * 5, under * 90 - t * 0.35)) - 0.5) * 0.030 + (noise(float2(p.x * 22, under * 260 + t * 0.6)) - 0.5) * 0.010;
        q = float2(p.x + w * (0.3 + under * 2), shore - under * 1.25 + w * 0.8);
    }
    c = sky(q, t, px, under <= 0);
    // Mountains far away, with snow that takes the light, then hills with firs.
    float up = shore - q.y;
    float ridge = hills(q.x, 1) * 1.55 + 0.012;
    float snow = smoothstep(0.42, 0.62, noise(float2(q.x * 22 + up * 40, up * 55)) + (up - ridge * 0.55) * 7);
    float3 light = float3(0.10, 0.42, 0.30) * 0.16 + 0.03;
    c = lerp(c, lerp(rgb(0x0A1A2A), rgb(0x31506A) * (0.4 + light * 3), snow * 0.8), inside(up - ridge, px));
    float bank = hills(q.x * 1.3, 4) * 0.55;
    c = lerp(c, rgb(0x081420), saturate(max(inside(up - bank, px), smoothstep(0, px * 1.5, firs(float2(q.x, up - bank + 0.004), 0.016, 0.050, 2)))));
    float near = hills(q.x * 1.7 + 4, 6) * 0.30;
    c = lerp(c, rgb(0x040A11), saturate(max(inside(up - near, px), smoothstep(0, px * 1.5, firs(float2(q.x, up - near + 0.004), 0.030, 0.105 * (0.5 + smoothstep(0.35, 0.8, abs(q.x))), 5)))));
    if (under > 0)
    {
        c *= lerp(0.72, 0.30, saturate(under * 2.4));
        c += rgb(0x061019) * 0.5;
        c += float3(0.10, 0.45, 0.35) * 0.05 * exp(-under * 60);
    }
    // Mist over the water.
    float mist = exp(-abs(p.y - shore + 0.004) * 42) * (0.35 + 0.65 * clouds(float2(p.x * 2.4 - t * 0.02, p.y * 9), 4));
    c += float3(0.05, 0.13, 0.14) * mist * 0.55;
    return shown(c, v.at.xy);
}
