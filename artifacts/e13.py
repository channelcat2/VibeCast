f='src/VibeCast/Themes/planes.hlsl'; t=open(f).read()
a=t.index("        // Water: what is in it near the shore"); b=t.index("    }\n    else\n    {\n        float2 q = p.xz * 4.6")
t=t[:a]+'''        c = water(p.xz, d, l, g.x, light, under, wideness);
'''+t[b:]
i=t.index("float3 ground(View e, Lamp l, float3 d, float s, float3 p)"); 
while t[i-1]!='\n' or t[i-2]!='\n':
    i=t.rfind('\n',0,i-1)+1
t=t[:i]+'''/// Waves that run with the wind, long ones faster than short ones, as they do in water. Those too small for a pixel only make it rougher.
/// <param name="deep">How high the ground under it is, less than 0.</param>
float3 water(float2 p, float3 d, Lamp l, float deep, float light, float3 under, float wideness)
{
    float t = Time.x, wind = saturate(Wind.w * 1.2 + 0.12), much = Map.SampleLevel(Wrap, p / 7.3 + float2(t * 0.00022, 0), 0).z, streak = Map.SampleLevel(Wrap, float2(p.x * 0.32 + p.y * 0.11, p.y * 1.9 - p.x * 0.65) / 6 + float2(t * 0.0004, 0), 0).w;
    // Gusts darken it in patches, and draw lines along the wind.
    float gust = saturate(0.30 + 1.5 * (much - 0.35) + 0.7 * (streak - 0.5)), spread = 0.004 + 0.050 * wind * (0.35 + 0.9 * gust);
    float2 slope = 0; float2 bent = (float2(noise(p * 3.1 + 5), noise(p * 3.1 + 25)) - 0.5) * 0.10 + (float2(noise(p * 13 + 5), noise(p * 13 + 25)) - 0.5) * 0.022;
    float shore = saturate(1 + deep * 26), calm = 1 - 0.55 * shore * shore, long1 = 0.095, lost = 0;
    [unroll] for (int i = 0; i < 9; i++)
    {
        float a = 0.35 + 1.25 * (frac(i * 0.618 + 0.21) - 0.5) * (0.6 + i * 0.09), k = 2 * PI / long1; float2 w = float2(cos(a), sin(a));
        float seen = saturate(1.35 - wideness * k * 0.55), group = 0.45 + 1.1 * noise((p - w * t * 0.0011) / (long1 * 3.3) + i * 7.1), steep = (0.030 + 0.045 * wind) * group * calm;
        // Its crests are sharper than its valleys.
        float h = dot(w, p + bent) * k - sqrt(k) * 0.105 * t + i * 1.7, s1 = sin(h), c1 = cos(h); slope += w * c1 * (1 + 0.55 * s1) * steep * seen; lost += steep * steep * 0.5 * (1 - seen * seen); long1 *= 0.665;
    }
    spread += lost; float3 m = normalize(float3(-slope.x, 1, -slope.y)); float rough1 = sqrt(spread), facing1 = saturate(dot(m, -d));
    // A rough sea mirrors less of the horizon than a flat one.
    float f = 0.02 + 0.98 * pow(1 - facing1, 5 * exp(-2.69 * rough1)) / (1 + 22.7 * pow(rough1, 1.5));
    float3 up = reflect(d, m); up.y = abs(up.y) + 0.03 + rough1 * 0.55; float3 sky = air(normalize(up)); float low = dot(sky, 0.333); sky = lerp(low, sky, 0.85);
    // The deep is dark and blue. Near land its ground shines through, green at first and then the sand.
    float bed = noise(p * 5) * 0.5 + noise(p * 14 + 3) * 0.3 + noise(p * 37) * 0.2, near = saturate(shore + (bed - 0.5) * 0.35 * shore);
    float3 body = lerp(float3(0.0035, 0.0150, 0.0310), float3(0.0060, 0.0330, 0.0480), much); body = lerp(body, float3(0.010, 0.080, 0.095), smoothstep(0.10, 0.75, near)); body = lerp(body, float3(0.075, 0.175, 0.150), smoothstep(0.80, 1.0, near) * 0.8);
    float3 c = body * (l.light * 0.10 * light * (0.6 + 0.4 * saturate(l.to.y * 2)) + under * 0.50) * (1 - f) + sky * f * 0.80;
    // The sun in all the small mirrors that stand right for it.
    float3 h3 = normalize(l.to - d); float2 off = -h3.xz / max(h3.y, 0.05) - slope; float r2 = max(spread * 0.75, 0.0020);
    c += l.light * light * min(exp(-dot(off, off) / r2) / (4 * PI * r2) / pow(max(h3.y, 0.3), 4), 9) * f * 0.42;
    // Waves that break where the wind is strong, which come and go.
    float foam = 0; float2 u = p * 95; u.x += noise(p * 40) * 0.9; float2 cell = floor(u), at = frac(u) - 0.5; float2 q = hash2(cell); float life = frac(t * 0.13 + q.x * 7.3), share = pow(saturate(wind * 1.25 - 0.18), 2) * (0.25 + gust) * 0.16;
    float grain = saturate(1.6 - wideness * 95 * 1.2), one = step(hash(cell + 3.7), share) * smoothstep(0, 0.12, life) * smoothstep(1, 0.25, life); at -= (q - 0.5) * 0.5; at = float2(at.x * 1.3 + at.y * 0.4, at.y - at.x * 0.4);
    foam = lerp(share * 0.10, one * smoothstep(0.30, 0.08, length(at * float2(2.6, 1.0)) + 0.16 * noise(p * 420)), grain);
    // And at the beach, in lines that roll in.
    float roll = 0.5 + 0.5 * sin(deep * 5200 + t * 0.55 + noise(p * 9) * 9), beach = smoothstep(-0.0022, -0.0002, deep) * (0.30 + 0.70 * roll) * smoothstep(0.25, 0.65, noise(p * 62 + float2(0, t * 0.05)) + 0.25); foam = max(foam, beach * 0.75);
    return lerp(c, (l.light * 0.13 * light + under * 0.55) * 0.75, saturate(foam));
}

'''+t[i:]
def r(a,b,n=1):
    global t
    assert t.count(a)==n,(t.count(a),a[:80]); t=t.replace(a,b)
r('''    float wave = frac(Time.x / 11) * Edge * 1.1;
    lines += exp(-pow((r - wave) * 2.2, 2)) * 0.22 * smoothstep(Edge * 1.1, Edge * 0.3, wave);
''','')
open(f,'w',newline='\n').write(t)
