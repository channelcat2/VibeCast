// The space of posters in Discover: a backdrop, and any number of cards in it. Not a theme, but it uses the same helpers. See Discovery/SpacePainter.cs.
cbuffer Room : register(b2)
{
    float4x4 See;       // From a place in the space to the picture.
    float4 Colour1, Colour2, Colour3; // Of the backdrop.
    float4 Room1;       // Seconds, height of the floor, how much there is of it, how much the backdrop moves along with the camera.
    float4 Room2;       // Where the camera is, and one divided by how far it sees clearly.
    float4 Room3;       // Direction in which the camera looks, x and y, how bright the backdrop is, 1 for what the floor mirrors.
};
struct Card
{
    float4 place;       // The middle, and the height. Widths follow from it.
    float4 turn;        // Around y, x and z, and how solid it is.
    float4 look;        // Slot of the small picture, slot of the large one, how much of each shows.
    float4 tint;        // The colour of its genre, and how dark it is.
    float4 more;        // Glow, sheen, how grey, free.
};
StructuredBuffer<Card> Cards : register(t2);
Texture2DArray Small : register(t3);
Texture2DArray Large : register(t4);

struct Pane
{
    float4 at : SV_Position;
    float2 uv : TEXCOORD0;      // 0 to 1 on the card itself, and beyond it for the glow.
    nointerpolation uint id : TEXCOORD1;
    float4 light : TEXCOORD2;   // How the card stands to the light, distance, height over the floor.
};
static const float Beyond = 0.22; // The room for glow and shadow around a card, in heights.

Pane CardCorner(uint v : SV_VertexID, uint id : SV_InstanceID)
{
    static const float2 corners[6] = { {0,0}, {1,0}, {0,1}, {0,1}, {1,0}, {1,1} };
    Card c = Cards[id];
    float2 q = corners[v];
    float2 wide = float2(2.0 / 3 , 1);
    float room = c.more.x > 0.003 ? Beyond : 0.012;
    float2 p = (q - 0.5) * (wide + 2 * room);
    Pane o;
    o.uv = p / wide + 0.5;
    p *= c.place.w; p.y = -p.y;
    float3 s, k; sincos(c.turn.xyz, s, k);
    p = float2(p.x * k.z - p.y * s.z, p.x * s.z + p.y * k.z);
    float3 a = float3(p.x, p.y * k.y, p.y * s.y);
    float3 b = float3(a.x * k.x + a.z * s.x, a.y, -a.x * s.x + a.z * k.x);
    float3 w = c.place.xyz + b;
    float over = w.y - Room1.y;
    if (Room3.w > 0.5) w.y = Room1.y - over;
    o.at = mul(See, float4(w, 1));
    float3 n = float3(s.x * k.y, -s.y, k.x * k.y);
    float3 toEye = normalize(Room2.xyz - c.place.xyz);
    o.light = float4(dot(n, toEye), length(Room2.xyz - w), over, n.x);
    o.id = id;
    return o;
}

/// How far a point is from the edge of a card with round corners. Below 0 is inside.
float Edge(float2 uv, float round)
{
    float2 p = abs((uv - 0.5) * float2(2.0 / 3, 1)) - (float2(1.0 / 3, 0.5) - round);
    return length(max(p, 0)) + min(max(p.x, p.y), 0) - round;
}

float4 CardColour(Pane p) : SV_Target
{
    Card c = Cards[p.id];
    float d = Edge(p.uv, 0.028), soft = max(fwidth(d), 1e-5);
    float inside = saturate(0.5 - d / soft);
    float2 uv = saturate(p.uv);
    // Without a picture yet: the colour of its genre, like light through glass.
    float3 colour = c.tint.rgb * (0.34 + 0.5 * (1 - uv.y) + 0.35 * smoothstep(0.7, 0, length(uv - float2(0.25, 0.12))));
    float small = c.look.z, large = c.look.w;
    if (small > 0.002) colour = lerp(colour, Small.Sample(Clamp, float3(uv, c.look.x)).rgb, small);
    if (large > 0.002) colour = lerp(colour, Large.Sample(Clamp, float3(uv, c.look.y)).rgb, large);
    colour = lerp(colour, dot(colour, float3(0.3, 0.59, 0.11)).xxx, c.more.z);
    // Cards seen from the side are darker, and a band of light goes over the one in focus.
    colour *= lerp(0.55, 1, saturate(abs(p.light.x) * 1.15));
    float band = uv.x * 0.8 + uv.y * 0.45 - c.more.y * 2.2 + 0.5;
    colour += c.more.y > 0 && c.more.y < 1 ? 0.30 * exp(-band * band * 40) : 0;
    colour += (1 - smoothstep(0, 0.012, -d)) * 0.10;                       // The rim catches light.
    float far = saturate(1 - exp(-pow(p.light.y * Room2.w, 2.4)));
    colour = lerp(colour, Colour1.rgb * 0.5, far * 0.85);
    colour *= 1 - c.tint.w;
    float solid = c.turn.w * inside;
    float3 lit = colour * solid;
    if (c.more.x > 0.003)
    {
        float out1 = max(d, 0);
        float glow = c.more.x * (exp(-out1 * 26) * 0.75 + exp(-out1 * 9) * 0.3) * saturate(1 - out1 / Beyond) * (1 - inside) * c.turn.w;
        float ring = saturate(1 - abs(d - 0.006) / 0.0045 ) * saturate(c.more.x);
        lit += c.tint.rgb * glow * 1.1 + ring * (1 - inside * 0.2);
        solid = saturate(max(solid, ring));
    }
    if (Room3.w > 0.5)
    {
        float fade = Room1.z * 0.34 * exp(-max(p.light.z, 0) * 1.9) * (p.light.z > 0);
        lit *= fade; solid *= fade;
    }
    return float4(lit, solid);
}

float4 Backdrop(Point p) : SV_Target
{
    float2 q = (p.uv - 0.5) * float2(Size.x * Size.w, 1);
    float2 far = q * 1.1 + Room3.xy * Room1.w + Room2.xy * 0.02 * Room1.w;
    float t = Room1.x * 0.012;
    float a = clouds(float3(far * 1.4 + 3.1, t), 4), b = clouds(float3(far * 2.1 - 7.7, t * 1.3 + 4), 4);
    float3 c = Colour1.rgb * 0.42;
    c += Colour2.rgb * smoothstep(0.42, 0.85, a) * 0.42;
    c += Colour3.rgb * smoothstep(0.50, 0.9, b) * 0.30;
    c *= 1 - 0.62 * smoothstep(0.25, 1.05, length(q * float2(0.72, 1)));
    // Few and faint stars.
    float2 g = far * 34; float2 cell = floor(g); float2 h = hash2(cell);
    float star = h.x > 0.93 ? exp(-dot(g - cell - 0.2 - 0.6 * hash2(cell + 9), g - cell - 0.2 - 0.6 * hash2(cell + 9)) * 160) * (0.4 + 0.6 * sin(Room1.x * (0.5 + h.y) + h.y * 40)) : 0;
    c += max(star, 0) * 0.35;
    c *= Room3.z;
    c += (hash(p.at.xy + frac(Room1.x) * 61) - 0.5) / 255;
    return float4(max(c, 0), 1);
}
