// The room of the arcade from wherever one is in it. It goes behind arcade.hlsl, whose picture was made from one place. The wall,
// the floor and the ceiling are planes and the old cabinets are shapes, and that picture is laid on them. What it does not show, because it is out of the
// picture or behind a cabinet, comes from pictures of the bare room, or has the colour of what it is made of. From where the picture was made, all is just as on the home page. See tools/Rooms.
//
// Here z is up and y goes to the wall, as in tools/Rooms/arcade.py. The machines have their own space, see CraneCamera.

cbuffer Machines : register(b3)
{
    float4x4 MachineView; float4 MachineEye; float4 NotUsed[7];
    float4 MachinePlace;                                // Where that machine is, and how large.
    float4 RayX, RayY, RayZ; float4 NotUsedEither; uint4 NorThat;
    float4 RoomAt[8], RoomGlow[8];
};
cbuffer Seen : register(b4)
{
    float4 HomeAt;     // Where the picture was made, and half of what it shows at a distance of 1.
    float4 HomeTo;     // Where it looks to, and the time of the home page.
    float4 Row;        // Where the space of the machines begins in the room, and how large a metre is there.
    float4 Look_;      // How far out of focus the old cabinets are, how many pixels are high, and how much ShowLid covers.
};
Texture2D<float> FarAway : register(t6); // In parts of 16 metres.
Texture2D<float4> Wall : register(t7), Ceiling : register(t8), Floor : register(t9), Carpet : register(t10), SoftRoom : register(t11);

struct Far { float4 At : SV_Position; float2 Uv : TEXCOORD0; };

static const float X0 = -3.35, XE = 14.0, H = 2.95, YE = -6.5;

float3 carpet(float2 p) { float3 c = Carpet.Sample(Wrap, float2(p.x - X0, p.y + 7.5) / 1.55 * float2(1, -1)).rgb; return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }

/// The bare room at a place on its wall (0), floor (1) or ceiling (2).
float3 bare(int plane, float3 p)
{
    float u = (p.x - X0) / (XE - X0);
    if (plane == 0) return light(Wall.SampleLevel(Clamp, float2(u, 1 - p.z / H), 0).rgb);
    if (plane == 1) return light(Floor.SampleLevel(Clamp, float2(u, p.y / YE), 0).rgb) * (carpet(p.xy) * 0.65 + 0.047); // Its fibres shine a little, as measured in the picture.
    return light(Ceiling.SampleLevel(Clamp, float2(u, 1 - p.y / YE), 0).rgb);
}

/// Where a place of the room is in the picture, and how far away it was there.
float2 seen(float3 p)
{
    float3 ahead = normalize(HomeTo.xyz - HomeAt.xyz), right = normalize(cross(ahead, float3(0, 0, 1))), up = cross(right, ahead), q = p - HomeAt.xyz;
    return float2(dot(q, right), -dot(q, up)) / (max(dot(q, ahead), 0.05) * HomeAt.w * float2(16.0 / 9, 1)) * 0.5 + 0.5;
}
/// The whole picture, small, to be seen out of focus.
float4 ShowSoft(Far i) : SV_Target { return float4(min(Room(i.Uv, HomeTo.w, 1 / (540 * 0.115)), 24), 1); }
/// While one plays, one looks at the machine, and what is beside it is out of focus.
float3 laid(float2 uv)
{
    float much = saturate(Look_.x * 400); float3 r = 0;
    [branch] if (much < 1) r = Room(uv, HomeTo.w, 1 / (Look_.y * 0.115));
    [branch] if (much > 0)
    {
        float3 all = 0; float level = max(log2(Look_.x * 540 * 0.75), 0);
        [unroll] for (int k = 0; k < 12; k++) { float f = sqrt((k + 0.5) / 12) * Look_.x, w = k * 2.39996; all += SoftRoom.SampleLevel(Clamp, uv + f * float2(cos(w) * 9 / 16, sin(w)), level).rgb; }
        r = lerp(r, all / 12, much);
    }
    return r;
}

float4 ShowRoom(Far i) : SV_Target
{
    float2 s = i.Uv * float2(2, -2) + float2(-1, 1);
    float3 d = normalize(RayZ.xyz + RayX.xyz * s.x + RayY.xyz * s.y), e = (MachineEye.xyz * MachinePlace.w + MachinePlace.xyz) / Row.w;
    d = float3(d.x, -d.z, d.y); e = float3(e.x, -e.z, e.y) + Row.xyz;

    // Where the ray leaves the room.
    float far = d.y > 1e-4 ? -e.y / d.y : 1e4; int plane = 0;
    float to = d.z < 0 ? -e.z / d.z : (H - e.z) / max(d.z, 1e-4);
    if (to < far) { far = to; plane = d.z < 0 ? 1 : 2; }
    to = d.x < 0 ? (X0 - e.x) / d.x : 1e4;
    if (to < far) { far = to; plane = 3; }
    float3 p = e + d * far;

    float2 uv = seen(p);
    if (plane == 3) uv = saturate(uv);
    // How much of the picture counts: not beyond its edges, and not where something stood before it.
    float shows = 1;
    if (plane != 3)
    {
        float2 edge = 0.5 - abs(uv - 0.5);
        shows = saturate(min(edge.x, edge.y) * 25 + 0.5) * step(length(p - HomeAt.xyz) - 0.12, FarAway.SampleLevel(Clamp, uv, 0) * 16);
        // All of it is there from where the picture was made.
        if (all(edge > 0)) shows = max(shows, 1 - saturate(distance(e, HomeAt.xyz) * 8 - 0.4));
    }
    float3 c = shows < 1 ? bare(plane, p) : 0;
    if (shows > 0)
    {
        c = lerp(c, laid(uv), shows);
    }

    // The light of the crane machines on it.
    float3 here = float3((p.x - Row.x) * Row.w, p.z * Row.w, -(p.y - Row.y) * Row.w), glow = 0;
    [loop] for (int g = 0; g < 8; g++)
    {
        float2 o = float2(max(abs(here.x - RoomAt[g].x) - RoomAt[g].w * 0.8, 0), plane == 1 ? max(here.z - 0.2, 0) : (here.y - 1.4) * 0.8);
        glow += RoomGlow[g].rgb / (1 + dot(o, o) * 9);
    }
    if (plane < 2) c += plane == 1 ? glow * (0.010 + carpet(p.xy) * 0.30) : glow * 0.030;
    return float4(c, 1);
}

// ---- The old cabinets ----

struct Old { float4 At : SV_Position; float3 P : TEXCOORD0; float3 Tone : TEXCOORD1; };
Old PlaceOld(float3 p : POSITION, float4 tone : COLOR)
{
    Old o; o.P = p; o.Tone = tone.rgb * tone.rgb;
    float3 here = float3(p.x - Row.x, p.z, -(p.y - Row.y)) * Row.w;
    o.At = mul(MachineView, float4((here - MachinePlace.xyz) / MachinePlace.w, 1));
    return o;
}
float4 ShowOld(Old i) : SV_Target
{
    float2 uv = seen(i.P);
    // Something else stood before it there. An edge there is not one here, so it goes softly.
    float2 px = 1 / float2(1280, 720); float before = 0;
    [unroll] for (int k = 0; k < 5; k++) before += length(i.P - HomeAt.xyz) - 0.05 > FarAway.SampleLevel(Clamp, uv + (k == 4 ? 0 : float2(k & 1, k >> 1) * 2 - 1) * px, 0) * 16 ? 0.2 : 0;
    if (any(abs(uv - 0.5) > 0.5)) before = 1;
    before *= saturate(distance((MachineEye.xyz * MachinePlace.w + MachinePlace.xyz) / Row.w, float3(HomeAt.x - Row.x, HomeAt.z, Row.y - HomeAt.y)) * 8 - 0.4);
    float3 c = before < 1 ? laid(saturate(uv)) : 0;
    if (before > 0)
    {
        // It looks as it does right beside what hid it, unless it is one of the bright edges.
        float3 other = i.Tone * float3(0.10, 0.08, 0.16) + 0.002; float bright = max(i.Tone.r, max(i.Tone.g, i.Tone.b));
        [loop] for (int n = 1; n < 24; n++)
        {
            float2 at = uv + float2((n & 1 ? 1 : -1) * ((n + 1) >> 1) * 0.006, 0);
            if (any(abs(at - 0.5) > 0.49) || abs(length(i.P - HomeAt.xyz) - FarAway.SampleLevel(Clamp, at, 0) * 16) > 0.12) continue;
            other = lerp(laid(at), other, smoothstep(0.25, 0.5, bright)); break;
        }
        c = lerp(c, other, before);
    }
    return float4(c, 1);
}

/// The home page itself, over what is there: for the moment in which one picture takes over from the other.
float4 ShowLid(Far i) : SV_Target
{
    Point p; p.at = i.At; p.uv = i.Uv;
    float3 c = Show(p).rgb; c = lerp(pow((c + 0.055) / 1.055, 2.4), c / 12.92, step(c, 0.04045)); // The screen gets light here.
    return float4(c, 1) * Look_.z;
}
