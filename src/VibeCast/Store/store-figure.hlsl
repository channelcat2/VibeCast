// The characters in the store. They are made by VibeCast.Sdk (see AvatarFigure there), whose drawing of the face comes between store.hlsl and this.
cbuffer FigurePiece : register(b5)
{
    float4 Coats[5];            // In linear light.
    float4 Skin;                // Gloss, whether the face is on it, and how much light of its own it has.
};
struct FigureIn { float3 At : POSITION; float3 Normal : NORMAL; uint4 Bones : BONES; float4 Paint : PAINT; };
struct F { float4 Pos : SV_Position; float3 At : TEXCOORD0; float3 Normal : TEXCOORD1; float3 Own : TEXCOORD2; float4 Paint : TEXCOORD3; float3 Facing : TEXCOORD4; float Open : TEXCOORD5; };

float3 Followed(float4 p, uint b) { return float3(dot(p, bones[b * 3]), dot(p, bones[b * 3 + 1]), dot(p, bones[b * 3 + 2])); }

F PlaceFigure(FigureIn i)
{
    F f;
    float w = i.Bones.z / 255.0;
    float4 at = float4(lerp(Followed(float4(i.At, 1), i.Bones.x), Followed(float4(i.At, 1), i.Bones.y), w), 1);
    float3 n = lerp(Followed(float4(i.Normal, 0), i.Bones.x), Followed(float4(i.Normal, 0), i.Bones.y), w);
    f.At = float3(dot(PutX, at), dot(PutY, at), dot(PutZ, at));
    f.Normal = float3(dot(PutX.xyz, n), dot(PutY.xyz, n), dot(PutZ.xyz, n));
    f.Pos = mul(float4(f.At, 1), ViewProj);
    f.Own = i.At; f.Paint = i.Paint; f.Facing = i.Normal; f.Open = i.Bones.w / 255.0;
    return f;
}

float4 ShowFigure(F v) : SV_Target
{
    if (Turned.y < 1) clip(Turned.y - Ign(v.Pos.xy) * 0.998 - 0.001); // It comes and goes in fine grains.
    float3 n = normalize(v.Normal);
    Paint p;
    p.colour = Coats[0].rgb; p.gloss = Skin.x; p.glow = Skin.z;
    float4 soft = max(fwidth(v.Paint) * 1.1, 0.004);
    [unroll] for (int i = 0; i < 4; i++) p.colour = lerp(p.colour, Coats[i + 1].rgb, edge(v.Paint[i], soft[i]));
    float plush = 1 - saturate(p.gloss * 1.6);
    float fine = saturate(1.6 - length(fwidth(v.Own)) * 60);
    float nap = (noise(v.Own * 62) + noise(v.Own * 121) - 1) * fine * plush;
    p.colour *= 1 + nap * 0.16;
    if (Skin.y > 0.5) drawFace(p, v.Own, normalize(v.Facing));
    plush *= 1 - saturate(p.gloss * 1.6);

    Surface s;
    s.colour = p.colour; s.normal = normalize(n + nap * 0.10); s.glow = 0; s.coat = lerp(0.15, 1, saturate(p.gloss)); s.rough = lerp(0.95, 0.22, saturate(p.gloss));
    s.open = lerp(0.45, 1, v.Open * v.Open);
    float3 c = Lit(v.At, s);
    float graze = 1 - saturate(dot(s.normal, normalize(Eye.xyz - v.At)));
    c += (p.colour * 0.6 + 0.04) * plush * pow(graze, 3) * Around(v.At, s.normal) * 0.6 * s.open;
    c = lerp(c, p.colour * 1.15, saturate(p.glow)) + p.colour * max(0, p.glow - 1) * 0.6;
    return float4(Shown(c * (1 - Mood.x)), 1);
}
