// Folds of silk in the colours of the highlighted app. Drawn flat, with light on it.

float folds(float2 p, float t)
{
    // Each turn of the loop bends the cloth by what the one before made of it.
    float2 q = p;
    [unroll] for (int k = 1; k <= 4; k++)
        q += float2(sin(q.y * (0.55 + k * 0.50) + t * 0.09 * k + k * 1.7), cos(q.x * (0.60 + k * 0.45) - t * 0.07 * k + k * 2.3)) * (0.80 / k);
    float a = q.x * 0.9 + q.y * 1.9;
    // Broad waves with finer ones on them, whose crests are sharper than their hollows.
    float h = 1 - abs(sin(a)); h = h * h * 0.62;
    h += 0.20 * (1 - abs(sin(a * 1.7 + q.x * 1.3 + 1))) + 0.06 * sin(a * 5 + q.x * 2);
    return h;
}

float4 Show(Point v) : SV_Target
{
    float t = Time.x * 0.7;
    float2 p = place(v.uv) * 1.9 + float2(3.1, 0.4);
    p = mul(turn(0.5), p) * float2(0.55, 1.15);
    const float e = 0.004;
    float h = folds(p, t), hx = folds(p + float2(e, 0), t), hy = folds(p + float2(0, e), t);
    float3 n = normalize(float3((h - hx) / e, (h - hy) / e, 2.1));
    float3 light = normalize(float3(-0.55, 0.62, 0.62)), other = normalize(float3(0.8, -0.35, 0.4));
    float d = saturate(dot(n, light)), d2 = saturate(dot(n, other));
    float s = saturate(dot(n, normalize(light + float3(0, 0, 1))));
    float gloss = pow(s, 60), wide = pow(s, 9);
    float3 a = Bright.rgb * Bright.rgb, b = Second.rgb * Second.rgb, c = Deep.rgb * Deep.rgb;
    float3 base = lerp(a, b, smoothstep(0.25, 0.80, clouds(p * 0.55 + t * 0.02, 2) * 1.35));
    base = lerp(base, c, 0.45 * (1 - h));
    float3 col = base * (0.02 + 0.55 * d * d * (0.35 + 0.9 * h) + 0.16 * d2 * d2);
    col += lerp(base, 1, 0.30) * (gloss * 0.40 + wide * 0.10);
    // Its own shadow in the hollows.
    col *= 0.30 + 0.80 * smoothstep(0.0, 0.55, h);
    float2 q = place(v.uv);
    // Dust in the light.
    [unroll] for (int k = 0; k < 2; k++)
    {
        float2 g = q * (6 + 5 * k) + float2(t * 0.09, -t * (0.12 + 0.05 * k)) + k * 13, i = floor(g), f = frac(g);
        float2 r = hash2(i);
        float2 at = 0.5 + 0.35 * float2(sin(t * r.x * 1.2 + r.y * 40), cos(t * r.y * 1.1 + r.x * 40));
        float z = length(f - at);
        col += lerp(a, 1, 0.4) * exp(-z * z * (1400 + 2400 * r.x)) * step(0.55, r.y) * (0.5 + 0.5 * sin(t * (1 + r.x * 2) + r.y * 90)) * 0.45;
    }
    return shown(col * 1.9, v.at.xy);
}
