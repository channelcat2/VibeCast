// The town of Holiday town. How light falls on it was worked out ahead of time, see tools/HolidayTown: from the sky, from windows and lanterns, and from four
// groups of bulbs. Here it comes together again, and everything that moves is drawn: sky, moon, clouds, mist, smoke, twinkling lights and snow.
Texture2D<float4> SkyLit : register(t1);  // Light of the sky, and 0 where nothing but sky is.
Texture2D<float4> WarmLit : register(t2); // Light of windows and lanterns, and how near it is: 36 through its distance in metres.
Texture2D<float4> BulbLit : register(t3); // How much comes from each group of bulbs.
Texture2D<float4> Marks : register(t4);   // Snow, water, and what the wind moves.
Texture2D<float4> Glowing : register(t5); // What a lens spreads around windows and lanterns,
Texture2D<float4> Shining : register(t6); // and around the first three groups.
Texture2D<float4> Indoors : register(t7); // Which window is nearest, and where garlands hang. A quarter as large.

static const float Wide = 3440.0 / 1440, View = 0.46602; // Of the pictures: how wide they are for their height, and how high at a distance of one.
// The colours of the day: of the sky at the horizon and above, as in town.py, and of what floats in the air. Then how many flakes fall.
static int Day; static float3 Low, Top, Night; static float Falls;
// A glow at the horizon and where it is, how much of the stars and the moon there is, whether it is light, how bright lamps are, and how bright all is.
static float3 Glow, MoonTone; static float GlowAt, Stars, MoonBig, Lamps, Bright2, Smokes, Mist;
static bool Light, Fires, Wet;
static int Air; // What comes down: 0 snow, 1 petals, 2 leaves, 3 nothing, but fireflies are about, 4 nothing.
static float3 AirA, AirB;
static float3 Tone[4], Stuff[6];
void dress()
{
    Day = (int)(Holiday.x + 0.5); if (Day == 0) Day = 10 + (int)Time.z;
    Low = float3(0.085, 0.130, 0.235); Top = float3(0.010, 0.026, 0.085); Night = float3(0.17, 0.24, 0.42); Falls = 0.62;
    Glow = 0; GlowAt = -0.42; MoonTone = float3(1.0, 0.95, 0.84); Stars = 0.75; MoonBig = 0.030; Lamps = 1; Bright2 = 1; Smokes = 1; Mist = 0;
    Light = Fires = false; Wet = true; Air = 4; AirA = AirB = 1;
    Tone[0] = float3(1.00, 0.055, 0.030); Tone[1] = float3(0.045, 0.72, 0.11); Tone[2] = float3(0.065, 0.23, 1.00); Tone[3] = float3(1.00, 0.52, 0.15);
    Stuff[0] = float3(1.00, 0.55, 0.16); Stuff[1] = float3(1.00, 0.10, 0.07); Stuff[2] = float3(0.12, 0.85, 0.28); Stuff[3] = float3(0.16, 0.38, 1.00); Stuff[4] = float3(0.80, 0.20, 1.00); Stuff[5] = float3(1.00, 0.86, 0.66);
    [branch] switch (Day)
    {
    case 1: Low = float3(0.040, 0.050, 0.125); Top = float3(0.004, 0.008, 0.034); Night = float3(0.10, 0.13, 0.26); Falls = 0.24; Fires = true; Wet = false; Air = 0; break;
    case 2: Low = float3(0.150, 0.050, 0.095); Top = float3(0.014, 0.012, 0.055); Night = float3(0.20, 0.13, 0.20); Fires = true; Air = 1; AirA = float3(0.75, 0.30, 0.38); AirB = float3(0.95, 0.70, 0.72); Falls = 0.16; Smokes = 0.6;
        Stuff[1] = Stuff[4] = Stuff[2] = float3(1.00, 0.10, 0.05); Stuff[3] = Stuff[0]; break;
    case 3: Low = float3(0.400, 0.185, 0.260); Top = float3(0.070, 0.065, 0.225); Night = float3(0.42, 0.27, 0.40); Glow = float3(0.90, 0.26, 0.20); Stars = 0.22; Air = 1; AirA = float3(0.70, 0.10, 0.20); AirB = float3(1.0, 0.50, 0.58); Falls = 0.36; Smokes = 0.7;
        Tone[0] = float3(1.00, 0.06, 0.07); Tone[1] = float3(1.00, 0.24, 0.36); Tone[2] = float3(1.00, 0.60, 0.55); break;
    case 4: Low = float3(0.370, 0.470, 0.520); Top = float3(0.080, 0.170, 0.400); Night = float3(0.62, 0.66, 0.70); Light = true; Lamps = 0.24; Bright2 = 0.86; Smokes = 0.5; break;
    case 5: Low = float3(0.480, 0.500, 0.560); Top = float3(0.090, 0.200, 0.520); Night = float3(0.66, 0.66, 0.70); Light = true; Lamps = 0.26; Bright2 = 0.86; Air = 1; AirA = float3(0.80, 0.45, 0.52); AirB = float3(1.1, 0.85, 0.88); Falls = 0.26; Smokes = 0.5; break;
    case 6: Low = float3(0.060, 0.085, 0.195); Top = float3(0.008, 0.015, 0.060); Night = float3(0.12, 0.15, 0.28); Fires = true; Air = 3; Smokes = 0; Tone[3] = float3(1.00, 0.60, 0.26);
        Stuff[0] = Stuff[5]; Stuff[2] = float3(1.0, 0.92, 0.82); Stuff[4] = Stuff[1]; break;
    case 7: Low = float3(0.290, 0.105, 0.070); Top = float3(0.030, 0.017, 0.080); Night = float3(0.27, 0.19, 0.27); Glow = float3(0.60, 0.17, 0.03); GlowAt = 0.137; Stars = 0.35; MoonTone = float3(1.0, 0.72, 0.38); MoonBig = 0.066; Mist = 1; Air = 2; AirA = float3(0.42, 0.10, 0.02); AirB = float3(0.60, 0.24, 0.04); Falls = 0.10; 
        Tone[0] = float3(1.00, 0.25, 0.015); Tone[1] = float3(0.42, 0.06, 1.00); Tone[2] = float3(0.16, 0.80, 0.06); Tone[3] = float3(1.0, 0.40, 0.08); break;
    case 8: Low = float3(0.480, 0.275, 0.170); Top = float3(0.062, 0.088, 0.250); Night = float3(0.50, 0.36, 0.32); Glow = float3(1.10, 0.42, 0.10); GlowAt = -0.60; Stars = 0.12; Air = 2; AirA = float3(0.50, 0.10, 0.02); AirB = float3(0.95, 0.45, 0.07); Falls = 0.17; break;
    case 9: Wet = false; Air = 0; break;
    case 10: Low = float3(0.420, 0.520, 0.640); Top = float3(0.090, 0.200, 0.520); Night = float3(0.66, 0.70, 0.76); Light = true; Lamps = 0.24; Bright2 = 0.86; Air = 1; AirA = float3(0.80, 0.42, 0.50); AirB = float3(1.1, 0.82, 0.86); Falls = 0.34; Smokes = 0.5; break;
    case 11: Low = float3(0.500, 0.310, 0.290); Top = float3(0.062, 0.115, 0.330); Night = float3(0.46, 0.38, 0.44); Glow = float3(1.10, 0.45, 0.13); GlowAt = -0.60; Stars = 0.10; Air = 3; Smokes = 0; break;
    case 12: Low = float3(0.420, 0.350, 0.300); Top = float3(0.080, 0.150, 0.340); Night = float3(0.62, 0.54, 0.48); Light = true; Lamps = 0.55; Bright2 = 0.92; Air = 2; AirA = float3(0.60, 0.16, 0.02); AirB = float3(0.95, 0.48, 0.07); Falls = 0.17; break;
    default: Low = float3(0.235, 0.215, 0.285); Top = float3(0.022, 0.060, 0.185); Night = float3(0.34, 0.37, 0.52); Falls = 0.70; Glow = float3(0.64, 0.22, 0.075); Stars = 0.16; Wet = false; Air = 0; break;
    }
}
// >>> life.py
// The windows of Holiday town, from tools/HolidayTown/life.py: the middle and half the size of each, then how much it leans and whether it was dark and can be lit, and where the roof ends that hangs over it.
static const int RoomCount = 59;
static const float4 Rooms[RoomCount + 1] = { float4(0, 0, 0, 0),
    float4(-0.85461, 0.58571, 0.01993, 0.02510), float4(-0.85105, 0.68755, 0.01984, 0.02489), float4(-0.79809, 0.47934, 0.01249, 0.01474), float4(-0.66974, 0.56529, 0.01674, 0.02329), float4(-0.66716, 0.65978, 0.01667, 0.02310),
    float4(-0.62896, 0.45097, 0.01684, 0.02043), float4(-0.59420, 0.56344, 0.01650, 0.02311), float4(-0.59192, 0.65724, 0.01643, 0.02294), float4(-0.51976, 0.56161, 0.01626, 0.02295), float4(-0.51778, 0.65475, 0.01619, 0.02277),
    float4(-0.48794, 0.44907, 0.01638, 0.02015), float4(-0.44639, 0.55980, 0.01602, 0.02278), float4(-0.44471, 0.65228, 0.01596, 0.02261), float4(-0.40400, 0.30593, 0.00578, 0.00723), float4(-0.35479, 0.56920, 0.01386, 0.01747),
    float4(-0.29486, 0.44963, 0.01615, 0.02054), float4(-0.29386, 0.53304, 0.01609, 0.02041), float4(-0.21786, 0.37767, 0.01455, 0.01754), float4(-0.21723, 0.44915, 0.01603, 0.02047), float4(-0.21649, 0.53226, 0.01598, 0.02033),
    float4(-0.14015, 0.44865, 0.01591, 0.02040), float4(-0.13967, 0.53148, 0.01587, 0.02026), float4(-0.13920, 0.61376, 0.01581, 0.02013), float4(0.12908, 0.57909, 0.01334, 0.01742), float4(0.12946, 0.50791, 0.01338, 0.01752),
    float4(0.18863, 0.42424, 0.01227, 0.01549), float4(0.18972, 0.57909, 0.01334, 0.01742), float4(0.25110, 0.50791, 0.01338, 0.01752), float4(0.35124, 0.43630, 0.01434, 0.01824), float4(0.53068, 0.27702, 0.00623, 0.00739),
    float4(0.54367, 0.30719, 0.00600, 0.00866), float4(0.57098, 0.34246, 0.00723, 0.00858), float4(0.60996, 0.37794, 0.00810, 0.01011), float4(0.64897, 0.53126, 0.01496, 0.02042), float4(0.66106, 0.32764, 0.00596, 0.00817),
    float4(0.66195, 0.29433, 0.00597, 0.00819), float4(0.67631, 0.26572, 0.00602, 0.00700), float4(0.70828, 0.31575, 0.00766, 0.00939), float4(0.71492, 0.61600, 0.01508, 0.02040), float4(0.71736, 0.53259, 0.01513, 0.02054),
    float4(0.74890, 0.28283, 0.00702, 0.00807), float4(0.75408, 0.46132, 0.01534, 0.01766), float4(0.78659, 0.53394, 0.01532, 0.02067), float4(0.78676, 0.35445, 0.00783, 0.00948), float4(0.78799, 0.31579, 0.00784, 0.00950),
    float4(0.82973, 0.32923, 0.00648, 0.00892), float4(0.85372, 0.61972, 0.01545, 0.02065), float4(0.85667, 0.53530, 0.01551, 0.02079), float4(0.85937, 0.32934, 0.00656, 0.00897), float4(0.87545, 0.29801, 0.00678, 0.00769),
    float4(0.91979, 0.32956, 0.00673, 0.00909), float4(1.00541, 0.63774, 0.01810, 0.02222), float4(1.00915, 0.54687, 0.01818, 0.02239), float4(1.01679, 0.40196, 0.01269, 0.01479), float4(1.03424, 0.22545, 0.00635, 0.00704),
    float4(1.08870, 0.64177, 0.01855, 0.02249), float4(1.09281, 0.54979, 0.01863, 0.02266), float4(1.13911, 0.47163, 0.01817, 0.01955), float4(1.13980, 0.30585, 0.00780, 0.00918),
};
static const float3 Leans[RoomCount + 1] = { float3(0, 0, 0),
    float3(-0.039, 0, -1.00), float3(-0.054, 0, -1.00), float3(-0.026, 0, -1.00), float3(-0.025, 0, -0.49), float3(-0.034, 0, -1.00), float3(-0.014, 0, -1.00), float3(-0.025, 0, -0.52), float3(-0.034, 0, -1.00), float3(-0.024, 1, -0.48), float3(-0.034, 0, -1.00), float3(-0.014, 0, -1.00), float3(-0.025, 1, -0.51),
    float3(-0.034, 0, -1.00), float3(0.001, 0, -1.00), float3(-0.017, 0, -0.40), float3(-0.006, 0, -1.00), float3(-0.010, 0, -1.00), float3(-0.003, 1, -1.00), float3(-0.006, 1, -1.00), float3(-0.010, 1, -1.00), float3(-0.006, 0, -1.00), float3(-0.010, 0, -1.00), float3(-0.014, 0, -1.00), float3(0.000, 0, -1.00),
    float3(0.000, 0, -0.40), float3(0.000, 0, -1.00), float3(0.000, 0, -1.00), float3(0.000, 0, -0.40), float3(0.005, 0, -1.00), float3(-0.002, 0, -0.81), float3(-0.000, 0, -1.00), float3(0.005, 0, -1.00), float3(0.012, 0, -1.00), float3(0.019, 0, -1.00), float3(0.002, 0, -1.00), float3(-0.002, 1, -1.00),
    float3(-0.006, 0, -1.00), float3(0.001, 0, -1.00), float3(0.027, 0, -1.00), float3(0.020, 0, -1.00), float3(-0.004, 0, -1.00), float3(0.013, 0, -1.00), float3(0.019, 0, -1.00), float3(0.006, 0, -1.00), float3(0.001, 0, -1.00), float3(0.004, 0, -1.00), float3(0.027, 0, -1.00), float3(0.020, 0, -1.00),
    float3(0.003, 0, -1.00), float3(-0.003, 0, -1.00), float3(0.003, 0, -1.00), float3(0.048, 0, -1.00), float3(0.035, 0, -1.00), float3(0.009, 0, -1.00), float3(-0.020, 0, -1.00), float3(0.048, 0, -1.00), float3(0.035, 0, -1.00), float3(0.023, 0, -1.00), float3(-0.002, 0, -1.00),
};
// <<< life.py
static const float2 MoonAt = float2(0.137, 0.080);

float3 light(float3 e) { return (exp2(e * 9.00282) - 1) / 64; } // log2(1 + 64 * 8), as in finish.py.
float light1(float e) { return (exp2(e * 9.00282) - 1) / 64; }

/// From where a point is, as place() says it, to the pictures.
float2 spot(float2 p) { return float2(p.x / Wide + 0.5, p.y); }

/// From the page to the picture, and what one pixel is there.
float2 framed(float2 uv, out float px)
{
    // A page that is wider than the pictures loses some above and below.
    float shape = Size.x * Size.w, zoom = max(1, shape / Wide);
    px = Size.w / zoom;
    float2 p = float2((uv.x - 0.5) * shape, uv.y);
    if (zoom > 1) p = float2(p.x / zoom, 0.37 + (p.y - 0.37) / zoom);
    // A little closer, so that no edge shows when the camera breathes.
    return (p - float2(0, 0.42)) * 0.985 + float2(0, 0.42);
}
float2 unframed(float2 p)
{
    float shape = Size.x * Size.w, zoom = max(1, shape / Wide);
    p = (p - float2(0, 0.42)) / 0.985 + float2(0, 0.42);
    if (zoom > 1) p = float2(p.x * zoom, 0.37 + (p.y - 0.37) * zoom);
    return float2(p.x / shape + 0.5, p.y);
}
/// The camera breathes: what is near moves more than what is far.
float2 swayed(float t) { return float2(sin(t * 0.090) + 0.35 * sin(t * 0.213), 0.40 * sin(t * 0.127 + 1)) * 0.0066; }

/// The two ropes of the cable car, from the valley up to the mountain. TownLife.cs has the same two ends, and the same bow between them.
float ropes(float2 at, float metres, float px)
{
    [branch] if (at.x < 0.30 || at.y > 0.35) return 0;
    float all = 0;
    [unroll] for (int k = 0; k < 2; k++)
    {
        // Where along it the rope is above this place. The bow changes only how high it is, and that hardly how far away.
        float x0 = 75 + (k ? 2.2 : -2.2), X = at.x * 0.46602, zz = 11, u = 0;
        float a0 = 260 * 0.9961947 - zz * 0.0871557, a1 = 940 * 0.9961947 - 133 * 0.0871557;
        u = (x0 - X * a0) / (X * a1 - 406);
        float z = zz + 133 * u - 36 * u * (1 - u) + 4.0, y = 260 + 940 * u, ahead = y * 0.9961947 - z * 0.0871557;
        float high = 0.5 - (z * 0.9961947 + y * 0.0871557) / (ahead * 0.46602), wide = 0.11 / (ahead * 0.46602);
        all += saturate(u * 50) * step(u, 1) * smoothstep(0.62, 0.30, u) * saturate((wide + px * 0.5 - abs(at.y - high)) / px) * min(1, wide * 2 / px) * smoothstep(0.76, 0.84, metres / ahead);
    }
    return saturate(all);
}

/// Clouds of a day: how thick they are, and how much of the sun gets to that place.
float2 heap(float2 p, float t)
{
    float2 w = float2(p.x * 2.1 + t * 0.0045, (p.y + 0.16) * 5.2);
    float bend = clouds(w * 0.7 + float2(t * 0.002, 3), 3);
    float a = clouds(w + bend * 0.8, 6), b = clouds(w + bend * 0.8 + float2(0.16, -0.22), 5);
    float thick = smoothstep(0.50, 0.74, a);
    return float2(thick, saturate(0.72 + (a - b) * 4.2 - thick * 0.25));
}

float3 heaven(float2 p, float t)
{
    float up = saturate((0.309 - p.y) * View); // The horizon is a bit above the middle.
    float3 c = lerp(Top, Low, pow(1 - up, 9.0));
    [branch] if (Light)
    {
        bool late = Day == 12;
        float2 h = heap(p, t);
        float3 sunny = late ? float3(1.05, 0.80, 0.58) : float3(1.02, 0.97, 0.90), shade = late ? float3(0.42, 0.38, 0.42) : float3(0.44, 0.50, 0.60);
        c = lerp(c, lerp(shade, sunny, h.y), h.x * smoothstep(0.33, 0.12, p.y) * 0.92);
        return c;
    }
    float2 q = p - MoonAt; float far = length(q);
    float big = MoonBig;
    float3 white = MoonTone;
    // Stars, fewer around the moon.
    float3 s = stars(p * 52, 0.34, t) * 0.34 + stars(p * 21 + 3, 0.15, t) * 0.75;
    c += s * smoothstep(0.30, 0.02, p.y) * smoothstep(0.04, 0.35, far) * Stars;
    // The last of the sun, behind the mountains.
    float at = (p.x - GlowAt) * 1.5;
    c += Glow * exp(-at * at) * exp(-max(0, 0.27 - p.y) * 9.5);
    float2 m = moonface(mul(turn(-0.35), q / big), Day == 7 ? 0.5 : max(0.20, Moon.w), Size.w / big);
    c = lerp(c, c + white * m.x * (Day == 7 ? 0.95 : 1.35), m.y);
    float3 moon = white * (0.090 * exp(-far * 13) + 0.055 * exp(-far * 3.6)) * (1 + (MoonBig - 0.03) * 40);
    // Two layers of thin clouds. The moon shines through where they are thin and lights their edges.
    float2 w = float2(p.x, (p.y + 0.10) * 3.1);
    float bend = clouds(w * 2.1 + float2(t * 0.0035, 3), 3);
    float a = clouds(w * float2(2.3, 2.6) + float2(t * 0.0085, 0) + bend * 0.9, 5), b = clouds(w * float2(6.1, 7.5) + float2(t * 0.012, 9) + bend * 1.6, 4);
    float thick = smoothstep(0.44, 0.86, a * 0.78 + b * 0.26);
    float3 lit = lerp(Low * 0.75, Low * 1.25, b) + Glow * 0.65 * smoothstep(0.75, 0.35, thick) * smoothstep(1.0, -0.6, (p.x - GlowAt) * 0.8 - 0.3) * smoothstep(0.0, 0.2, p.y + 0.05)
        + white * (0.36 * exp(-far * 8) + 0.05 * exp(-far * 2)) * (1.15 - thick * 0.8);
    c = lerp(c, lit, thick * 0.72 * smoothstep(0.42, 0.05, p.y));
    return c + moon * (1 - thick * 0.35);
}

// ---- Snow ----

/// How far the wind has carried what floats in the air, in metres. Gusts are added to that way and never multiplied with the time: then they would grow for as
/// long as the theme runs.
float blown(float t, float layer, float gust) { return t * (0.22 + 0.45 * Wind.x) + gust * (sin(t * 0.21 + layer * 0.4) + 0.45 * sin(t * 0.47 + layer * 0.9 + 1)); }

/// Flakes that are so many metres away: how much of the pixel they cover. Each column of air falls at a speed of its own, so they never move like one sheet.
float flakes(float2 p, float away, float t, float layer, float px)
{
    float cell = 0.30 / pow(away, 0.80), high = away * View; // One cell, and how many metres the picture is high there.
    // Air that swirls bends the way of all of them a little.
    float2 q = float2(p.x - blown(t, layer, 0.55) / high + 0.010 * sin(p.y * 6.3 + t * 0.33 + layer * 2.1) / sqrt(away), p.y) / cell + layer * float2(3.7, 0);
    float column = floor(q.x);
    float2 own = hash2(float2(column, layer * 17.3 + 5));
    float speed = 0.70 + 0.65 * own.x; // Metres in a second.
    q.y -= frac(t * speed / (high * cell * 64) + own.y) * 64;
    float2 i = float2(column, floor(q.y)); i.y -= 64 * floor(i.y / 64);
    float2 r = hash2(i + layer * 57.3), r2 = hash2(i.yx + layer * 23.1 + 40);
    // They come in flurries, thicker here and thinner there.
    if (r2.x > Falls * (0.55 + 0.75 * noise(float2(p.x * 1.6 - t * 0.05 + layer * 3, p.y * 1.1 - t * 0.09)))) return 0;
    float2 at = 0.5 + (r - 0.5) * float2(0.40, 0.44) + float2(0.13 * sin(t * (0.7 + 0.9 * r.x) + r.y * 40), 0.05 * sin(t * (1.1 + r.y) + r.x * 40));
    float2 d = (frac(q) - at) * cell;
    float size = 0.0062 * (0.40 + 1.10 * r2.y * r2.y) / high;
    // Near ones are out of focus and drawn out by their fall. Far ones are smaller than a pixel.
    float blur = 0.0052 * saturate(2.2 / away - 0.16), way = speed / 105 / high;
    d = mul(turn(0.25 * sin(t * 0.3 + layer)), d);
    d.y = sign(d.y) * max(abs(d.y) - way * 0.5, 0);
    // Several crystals that hang together: never a round dot.
    float2 e = mul(turn(r.x * 6.28 + t * (r.y - 0.5) * 1.6), d);
    float w = sqrt(size * size + blur * blur) + px * 0.55, k = 1 / (w * w);
    float2 e1 = e - float2(0.55, 0.20) * size, e2 = e - float2(-0.40, 0.45) * size;
    float soft = 0.62 * exp(-dot(e, e) * k * 1.5) + 0.42 * exp(-dot(e1, e1) * k * 2.6) + 0.36 * exp(-dot(e2, e2) * k * 3.2);
    float thin = min(1, size * size * 1.9 / (w * w)) * w / (w + way * 0.35);
    // They turn their flat side to the light now and then.
    return soft * thin * (0.72 + 0.28 * sin(t * (1.3 + 2 * r2.y) + r.x * 60)) * smoothstep(0.25, 0.17, length(d) / cell);
}

/// Petals or leaves that many metres away, tumbling as they fall: how much of the pixel they cover, which one it is, and how it is turned to the light.
float3 leaf(float2 p, float away, float t, float layer, float px)
{
    float cell = 0.46 / pow(away, 0.78), high = away * View;
    float2 q = float2(p.x - blown(t * 1.6, layer, 0.85) / high + 0.016 * sin(p.y * 4.3 + t * 0.41 + layer * 2.1) / sqrt(away), p.y) / cell + layer * float2(3.7, 0);
    float column = floor(q.x);
    float2 own = hash2(float2(column, layer * 17.3 + 5));
    q.y -= frac(t * (Air == 1 ? 0.34 : 0.50) * (0.75 + 0.6 * own.x) / (high * cell * 64) + own.y) * 64;
    float2 i = float2(column, floor(q.y)); i.y -= 64 * floor(i.y / 64);
    float2 r = hash2(i + layer * 57.3), r2 = hash2(i.yx + layer * 23.1 + 40);
    [branch] if (r2.x > Falls) return 0;
    float2 at = 0.5 + (r - 0.5) * 0.36 + 0.13 * float2(sin(t * (0.9 + r.x) + r.y * 40), cos(t * (0.7 + r.y) + r.x * 40));
    float size = min((Air == 1 ? 0.024 : 0.050) * (0.7 + 0.6 * r2.y) / away / View, 0.17 * cell);
    float blur = 0.0045 * saturate(2.6 / away - 0.15) + px * 0.7;
    float2 d = mul(turn(r.x * 6.28 + t * (0.6 + r.y) + 0.8 * sin(t * 1.7 + r.y * 30)), (frac(q) - at) * cell);
    float face = sin(t * (1.5 + 1.8 * r.x) + r.y * 60), thin = 0.22 + 0.78 * abs(face);
    // Pointed at both ends, a petal at one.
    float along = d.y / size, wide = (Air == 1 ? 0.62 * sqrt(saturate(1 - along * along)) * (1.0 + 0.35 * along) : 0.52 * saturate(1 - along * along) * (1 + 0.16 * sin(along * 15))) * thin;
    float k = saturate(0.5 + (wide * size - abs(d.x)) / (2 * blur + 1e-5)) * saturate(0.5 + (size - abs(d.y)) / (2 * blur + 1e-5)) * saturate(size / (blur * 0.9));
    return float3(k, r2.y / 1.0, 0.62 + 0.42 * face);
}

/// Fireflies: small lights that wander over the grass and glow now and then.
float3 flies(float2 p, float metres, float t, float px)
{
    float3 c = 0;
    [loop] for (int l = 0; l < 4; l++)
    {
        float away = 14 + 11 * l, cell = 2.6 / away / View * 0.9;
        if (metres < away) break;
        float2 q = p / cell + l * 7.3, i = floor(q), r = hash2(i + l * 31.7), r2 = hash2(i.yx + 9 + l * 5);
        if (r2.x > 0.42) continue;
        float2 at = 0.5 + 0.30 * float2(sin(t * (0.31 + 0.3 * r.x) + r.y * 40), sin(t * (0.27 + 0.3 * r.y) + r.x * 50)) + 0.05 * sin(t * (1.9 + r) + r * 30);
        float d = length((frac(q) - at) * cell), glow = pow(saturate(0.5 + 0.5 * sin(t * (0.55 + 0.6 * r2.y) + r.x * 60)), 5);
        float w = 0.020 / away / View + px * 0.6;
        c += (exp(-d * d / (w * w)) * 2.4 + 0.10 * exp(-d / (w * 4.5))) * glow;
    }
    return c * float3(0.78, 0.95, 0.14) * smoothstep(0.36, 0.50, p.y);
}

/// Lanterns of thin paper that people let go: each climbs slowly, with a small fire inside.
float3 lanterns(float2 p, float t, float px, inout float3 c)
{
    float3 around = 0;
    [loop] for (int i = 0; i < 16; i++)
    {
        float2 r = hash2(float2(i, 5.7)), r2 = hash2(float2(3.3, i));
        float u = frac(t / (110 + 60 * r2.x) + r.y), big = 0.0050 + 0.0085 * r2.y * r2.y;
        float2 at = float2((frac(r.x + i * 0.618) - 0.5) * 2.1 + 0.05 * sin(t * 0.05 + i) + u * 0.12, 0.36 - 0.46 * u);
        float2 q = mul(turn(0.10 * sin(t * 0.4 + i * 2)), p - at) / big;
        float d2 = dot(q, q);
        if (d2 > 90) continue;
        float glow = smoothstep(0, 0.12, u) * (0.88 + 0.12 * noise(float2(t * 2, i * 9)));
        float side = 0.72 + 0.12 * q.y * -1, body = box(q * float2(1 / max(side, 0.3), 1), float2(0.72, 0.98)) - 0.25;
        c = lerp(c, lerp(float3(1.0, 0.16, 0.03), float3(1.0, 0.56, 0.17) * 1.9, smoothstep(-1.2, 1.1, q.y)) * (0.8 + 0.25 * cos(q.x * 1.4)) * glow, saturate(0.5 - body * big / px) * smoothstep(0, 0.05, u));
        around += float3(1.0, 0.36, 0.09) * 0.10 * exp(-sqrt(d2) * 0.65) * glow;
    }
    return around;
}

/// Bats. They beat their wings a few times, and glide.
float bats(float2 p, float t, float px)
{
    float dark = 0;
    [loop] for (int i = 0; i < 9; i++)
    {
        float2 r = hash2(float2(i, 2.9)), r2 = hash2(float2(8.1, i));
        float s = t * (0.045 + 0.03 * r.x) + r.y * 7, size = 0.011 + 0.013 * r2.x;
        float2 at = float2((frac(s * 0.5 + r.x) - 0.5) * 2.6, 0.055 + 0.16 * r2.y + 0.035 * sin(s * 5.1 + i) + 0.012 * sin(t * 1.9 + i * 3));
        float2 q = mul(turn(0.25 * cos(s * 5.1 + i)), p - at) / size;
        if (abs(q.x) > 1.05 || abs(q.y) > 1.2) continue;
        float x = abs(q.x), beat = sin(t * (9 + 3 * r.y) + i * 2) * smoothstep(-0.5, 0.2, sin(t * 0.8 + i * 1.7));
        float top = -0.10 - beat * 0.62 * x * (1 - 0.35 * x) - 0.20 * sin(x * 3.0), low = top + 0.42 * (1 - x) * (1 - x * 0.2) + 0.10 * abs(sin(x * 7.5)) * (1 - x);
        float e = px / size;
        float wing = saturate(0.5 + (q.y - top) / e) * saturate(0.5 + (low - q.y) / e) * saturate(0.5 + (1 - x) / e);
        float body = saturate(0.5 - (length(q * float2(2.0, 1) - float2(0, 0.02)) - 0.24) / e);
        float ears = saturate(0.5 - (max(abs(x - 0.075) * 2.6 + (q.y + 0.36) * -0.4 - 0.05, abs(q.y + 0.27) - 0.10)) / e);
        dark = max(dark, max(wing, max(body, ears)));
    }
    return dark;
}

/// All colours next to each other: 0 is inside.
float3 rainbow(float u) { return saturate(1.35 - abs(u * 4.2 - float3(3.35, 2.2, 1.0)) * 0.95) * smoothstep(0, 0.12, u) * smoothstep(1, 0.88, u); }

// ---- Smoke of the chimneys: where each ends, and how far away it is ----

static const float3 Chimneys[11] = { float3(-0.62774, 0.32325, 63.9), float3(0.686, 0.32241, 72.8), float3(-0.26591, 0.26207, 76.3), float3(0.36937, 0.24743, 82.5), float3(1.19308, 0.31243, 66.8), float3(-1.06716, 0.30426, 59.0),
    float3(1.0092, 0.31653, 91.4), float3(-0.4896, 0.30492, 100.4), float3(0.77029, 0.32422, 95.7), float3(-0.75888, 0.27247, 111.3), float3(1.00182, 0.23069, 127.3) };

float smoke(float2 p, float metres, float t)
{
    float s = 0;
    [loop] for (int i = 0; i < 11; i++)
    {
        float3 c = Chimneys[i];
        float2 q = (p - c.xy) * c.z * View; q.y = -q.y; // In metres from there.
        if (q.y < -0.3 || q.y > 15 || abs(q.x - 2) > 9 || metres < c.z - 5) continue;
        float u = max(q.y, 0), h = hash1(i + 3.7);
        float wind = 0.35 + 0.35 * sin(t * 0.11 + i) + Wind.x;
        float mid = wind * u * u * 0.030 + 0.30 * u * 0.12 * sin(u * 0.7 - t * 0.55 + i * 2.1) + (noise(float2(u * 0.42 - t * 0.38, i * 7.3)) - 0.5) * u * 0.34;
        float w = 0.24 + 0.125 * u;
        float x = (q.x - mid) / w;
        if (abs(x) > 2.4) continue;
        float2 z = float2(q.x - mid * 0.6, u - t * (0.85 + 0.25 * h)) * 0.95;
        float n = clouds(float3(z.x * 1.2, z.y * 0.75, i * 3.1 + t * 0.10), 4);
        s += exp(-x * x * 1.5) * smoothstep(0.24, 0.72, n + 0.16 * exp(-u * 0.6)) * exp(-u * 0.20) * smoothstep(-0.2, 0.3, q.y) * smoothstep(15, 9, u) * (0.45 + 0.55 * h);
    }
    return saturate(s * 0.78);
}

// ---- Somebody comes past now and then ----

float sleigh(float2 s, float t, float px)
{
    float dark = 1e3;
    [loop] for (int i = 0; i < 4; i++)
    {
        // A reindeer at full gallop: its body goes up and down, and its legs reach out and come together.
        float g = t * 7.5 + i * 1.9, up = 0.0016 * sin(g + 1.2), reach = sin(g);
        float2 r = s - float2(-0.050 - 0.036 * i, up - 0.0018 * i);
        float2 e = mul(turn(0.10 * cos(g)), r);
        dark = min(dark, length(e * float2(0.55, 1.18)) - 0.0050);
        dark = min(dark, length((e - float2(-0.0055, -0.0004)) * float2(0.8, 1.0)) - 0.0046);
        dark = min(dark, seg(e, float2(-0.0085, -0.0015), float2(-0.0138, -0.0098)) - 0.0019);
        dark = min(dark, seg(e, float2(-0.0136, -0.0102), float2(-0.0186, -0.0080)) - 0.0015);
        dark = min(dark, seg(e, float2(0.0085, -0.0020), float2(0.0108, -0.0040)) - 0.0010);
        // Antlers.
        dark = min(dark, seg(e, float2(-0.0130, -0.0110), float2(-0.0098, -0.0182)) - 0.00055);
        dark = min(dark, seg(e, float2(-0.0098, -0.0182), float2(-0.0122, -0.0222)) - 0.00045);
        dark = min(dark, seg(e, float2(-0.0112, -0.0152), float2(-0.0146, -0.0186)) - 0.00045);
        dark = min(dark, seg(e, float2(-0.0100, -0.0178), float2(-0.0066, -0.0205)) - 0.00045);
        [loop] for (int l = 0; l < 4; l++)
        {
            float front = l < 2 ? -1 : 1, swing = (l < 2 ? reach : -reach) * 0.85 + (l % 2) * 0.35;
            float2 hip = float2(front * 0.0068, 0.0022), knee = hip + 0.0062 * float2(sin(swing * front * -1 + front * 0.25), cos(swing));
            float2 foot = knee + 0.0062 * float2(sin(swing * 1.5 - 0.5), max(0.25, cos(swing * 1.2 - 0.4)));
            dark = min(dark, min(seg(e, hip, knee) - 0.00105, seg(e, knee, foot) - 0.00065));
        }
        dark = min(dark, seg(s, float2(-0.050 - 0.036 * i, up - 0.0035), float2(-0.012 - 0.036 * i, -0.0040 + 0.0016 * sin(g - 0.7))) - px * 0.35);
    }
    // The sleigh with its curved runner, a sack, and the driver.
    float2 b = s - float2(0.012, 0.0005);
    float hull = max(box(b, float2(0.0170, 0.0075)) - 0.002, -(length(b - float2(-0.0050, -0.0125)) - 0.0105));
    hull = min(hull, length(b - float2(0.0150, -0.0080)) - 0.0040);
    dark = min(dark, hull);
    dark = min(dark, length((b - float2(0.0085, -0.0130)) * float2(0.95, 1)) - 0.0085);
    dark = min(dark, length((b - float2(-0.0050, -0.0090)) * float2(1.1, 0.85)) - 0.0058);
    dark = min(dark, length(b - float2(-0.0062, -0.0170)) - 0.0031);
    dark = min(dark, seg(b, float2(-0.0060, -0.0195), float2(0.0000, -0.0225)) - 0.0014);
    dark = min(dark, seg(b, float2(-0.0060, -0.0110), float2(-0.0140, -0.0095)) - 0.0014);
    dark = min(dark, seg(b, float2(-0.0170, 0.0135), float2(0.0180, 0.0135)) - 0.0008);
    dark = min(dark, abs(length(b - float2(-0.0170, 0.0090)) - 0.0045) - 0.0007 + 10 * max(0, b.x + 0.0170));
    dark = min(dark, min(seg(b, float2(-0.0090, 0.0070), float2(-0.0100, 0.0135)), seg(b, float2(0.0100, 0.0070), float2(0.0110, 0.0135))) - 0.0007);
    return dark;
}

// ---- Fireworks ----

static const int Shells = 6;
/// One after the other from each place: where it opens and how large, how long ago that was, and by chance what it is.
struct Shell { float2 at; float big, age, kind; float3 tone, late; };
Shell shell(int i, float t, float wide)
{
    // Around midnight they come thick and fast.
    bool twelve = Day == 1 && (Time.y < 0.35 || Time.y > 23.97);
    float every = (twelve ? 4.2 : 8.2) + 0.83 * i, u = t / every + i * 0.377, n = floor(u);
    float2 r = hash2(float2(n, i * 7.7 + 3)), q = hash2(float2(i * 3.1 + 11, n));
    Shell s;
    s.age = frac(u) * every - 1.25;
    if (!twelve && q.x > (Day == 2 ? 0.45 : 0.80)) s.age = -9; // Now and then one stays out.
    s.at = float2(((i + 0.5 + (r.x - 0.5) * 0.9) / Shells - 0.5) * wide * 0.92, 0.060 + 0.085 * r.y);
    s.kind = q.y; s.big = q.y < 0.28 ? 0.150 : 0.085 + 0.055 * frac(r.x * 13);
    s.tone = q.y < 0.28 ? Stuff[0] : Stuff[(int)(frac(r.y * 17) * 5.99)];
    s.late = q.y < 0.28 ? float3(0.9, 0.33, 0.07) : Stuff[(int)(frac(r.x * 29) * 5.99)];
    return s;
}
float went(float t) { return 1 - exp(-2.7 * max(t, 0)); }
float sank(float t) { return 0.0105 * t * t; }

/// What burns in the air there.
float3 fire(float2 p, Shell s, float px)
{
    float3 c = 0;
    float2 q = p - s.at;
    if (s.age < 0)
    {
        // It climbs, slower and slower, with sparks behind it.
        float up = -s.age / 1.25;
        if (up > 1) return 0;
        float y = 0.30 * up * up, x = 0.012 * (s.kind - 0.5) * 8 * up;
        float2 h = q - float2(x, y);
        float tail = saturate(1 - h.y / 0.055) * step(0, h.y), w = 0.0009 + px * 0.5 + h.y * 0.022;
        return Stuff[0] * (exp(-pow(h.x / w, 2)) * tail * tail * (0.5 + 0.5 * noise(float2(p.y * 900, s.age * 30))) * 0.9 + exp(-dot(h, h) / (w * w + 1.5e-6)) * 1.4) * smoothstep(1, 0.7, up);
    }
    bool willow = s.kind < 0.28;
    float life = willow ? 3.7 : 2.5, a = s.age / life, far = length(q);
    if (a > 1 || far > s.big * 1.35 + sank(s.age)) return 0;
    // Where it opened, everything is bright for a moment.
    c += (s.tone + 0.20) * exp(-s.age * 11) * (0.9 * exp(-far * far * 5200) + 0.20 * exp(-far * 26));
    float trail = willow ? 0.50 + 1.1 * a : 0.20 + 0.55 * a, now = went(s.age), then = went(s.age - trail);
    float drop = sank(s.age), drop2 = sank(max(0, s.age - trail));
    float2 z = q - float2(0, drop);
    float way = atan2(z.y, z.x) / (2 * PI) + 0.5;
    float3 tone = lerp(s.tone, s.late, smoothstep(0.30, 0.48, a));
    float wide = 0.00062 + px * 0.50, thin = pow(0.0011 / max(wide, 0.0011), 1.0);
    float ends = smoothstep(1.0, 0.55, a);
    // Sparks fly to all sides of a ball. Seen from here that is ring within ring, and on each of them one spark is nearest.
    [loop] for (int k = Holiday.z > 0.5 ? 4 : 0; k < 10; k++)
    {
        float u = (k + 0.35) / 10, round = sqrt(1 - (1 - u) * (1 - u)); // Many near the edge, as on a ball.
        float n = floor(4 + 38 * round), cell = floor(way * n + k * 0.37);
        float2 r = hash2(float2(cell - n * floor(cell / n), k * 5.3 + s.kind * 91));
        float angle = ((cell - k * 0.37 + 0.5 + (r.x - 0.5) * 0.55) / n - 0.5) * 2 * PI;
        float2 to = float2(cos(angle), sin(angle)) * round * (0.80 + 0.30 * r.y) * s.big;
        float2 head = to * now + float2(0, drop), foot = to * then + float2(0, drop2);
        float2 e = q - foot, l = head - foot;
        float along = saturate(dot(e, l) / max(dot(l, l), 1e-9)), d = length(e - l * along);
        float glint = lerp(1, smoothstep(0.35, 0.8, noise(float2(s.age * 17 + r.x * 60, r.y * 91))) * 1.7, smoothstep(0.42, 0.8, a));
        float body = exp(-pow(d / (wide * (0.5 + 0.5 * along)), 2)) * along * along * (willow ? 0.75 + 0.5 * noise(float2(along * 14 + r.x * 50, s.age * 9)) : 1);
        float tip = exp(-dot(q - head, q - head) / (wide * wide * 1.3));
        float halo = exp(-length(q - head) * 260) * 0.10;
        c += (tone * (body * lerp(0.35, 1.3, saturate(s.age * 1.3)) + halo) + lerp(tone, 1, 0.22) * tip * 1.1) * glint * thin * ends * (0.35 + 1.0 * r.x);
    }
    return c * (1 + 1.6 * exp(-s.age * 3.5));
}

float3 film(float3 c) { return saturate(c * (2.51 * c + 0.03) / (c * (2.43 * c + 0.59) + 0.14)); }

/// What is in the air between here and something that many metres away: fog, fireflies, petals, leaves and snow.
float3 between(float3 c, float2 p, float metres, float t, float px, float3 around, float3 flash)
{
    [branch] if (Mist > 0)
    {
        // Fog creeps over the ground, and takes the light of lanterns and faces.
        float low = smoothstep(0.40, 0.72, p.y) * smoothstep(9, 45, metres) + 0.55 * smoothstep(0.86, 1.02, p.y);
        float n = clouds(float3(p.x * 2.3 - t * 0.022, p.y * 7.5 + 0.02 * t, t * 0.045), 5);
        c = lerp(c, Night * 0.62 + around * 0.85, low * smoothstep(0.30, 0.78, n) * 0.46 * Mist);
    }
    [branch] if (Air == 3) c += flies(p, metres, t, px);
    // Snow falls between here and there, and takes the colour of the light it comes past.
    static const float Away[9] = { 2.6, 3.9, 5.8, 8.6, 12.5, 18, 26, 40, 62 };
    float3 flake = Night * 1.05 + around * 1.5 + flash * 2;
    int many = Holiday.z > 0.5 ? 6 : 9;
    [branch] if (Air == 1 || Air == 2)
    {
        [loop] for (int l = 2; l < many - 1; l++)
        {
            float a = Away[l];
            if (metres < a * 0.9) break;
            float3 k = leaf(p, a, t, l, px);
            // They are lit by the same sky as the town, and by lamps they come past.
            c = lerp(c, lerp(AirA, AirB, k.y) * k.z * (Night * 1.15 + around * 1.1 + flash * 2 + 0.02), k.x * smoothstep(a * 0.9, a * 1.05, metres) * 0.95);
        }
    }
    [branch] if (Air == 0) [loop] for (int l = 0; l < many; l++)
    {
        float a = Away[l];
        if (metres < a * 0.9) break;
        float k = saturate(flakes(p, a, t, l, px)) * smoothstep(a * 0.9, a * 1.05, metres);
        c = lerp(c, flake * lerp(1.25, 0.95, l / 8.0), k * lerp(0.50, 0.92, saturate(l / 3.0)));
    }
    return c;
}

/// As a camera sees it.
float4 taken(float3 c, float2 uv, float2 at, float clear)
{
    float2 o = uv - 0.5;
    c *= 1 - 0.60 * dot(o, o);
    c *= lerp(1.12, 1.55, clear) * Bright2;
    c = max(0, c - 0.010) * (Day == 13 ? float3(0.99, 1.02, 0.95) : float3(1.02, 1.0, 0.98)); // Dark places are dark.
    // Bright light keeps its colour longer than with a curve for each part of it.
    float most = max(c.r, max(c.g, max(c.b, 1e-4)));
    c = lerp(film(c), c / most * film(most).x, 0.55);
    float grey2 = dot(c, float3(0.25, 0.65, 0.10));
    c = saturate(lerp(grey2, c, 1.08));
    c = c < 0.0031308 ? c * 12.92 : 1.055 * pow(max(c, 1e-6), 1 / 2.4) - 0.055;
    // While the page lies over it, bright places are dimmer, so that white words stay readable on them.
    c *= lerp(lerp(1, 0.70, smoothstep(0.30, 0.90, dot(c, float3(0.3, 0.59, 0.11)))), 1, clear);
    float n = frac(52.9829189 * frac(dot(at, float2(0.06711056, 0.00583715))));
    return float4(saturate(c + (n - 0.5) / 255), 1);
}

// ---- At home ----

/// How much of a window's own light is left at a place near it, and what comes to it. It goes on and off, and somebody comes past behind the curtain.
float3 home(uint n, float2 at, float t, float px, float3 day, float3 warm, out float3 inner)
{
    inner = 0;
    float4 r = Rooms[n]; float3 lean = Leans[n];
    float2 q = at - r.xy; q.y -= lean.x * q.x;
    float2 u = q / r.zw; // -1 to 1 inside of it.
    float2 out2 = max(abs(q) - r.zw, 0);
    float near = exp(-dot(out2, out2) / (r.w * r.w * 0.22));
    // Each has its own times. At night most are dark.
    float2 a = hash2(float2(n, 3.1)), b;
    float every = 110 + 260 * a.x, k = t / every + a.y * 9, i = floor(k), since = (k - i) * every;
    float night = Time.y < 12 ? smoothstep(6.5, 4.5, Time.y) : smoothstep(22, 24, Time.y);
    float share = lerp(lean.y > 0.5 ? 0.34 : 0.87, lean.y > 0.5 ? 0.06 : 0.34, night * (Day == 1 ? 0.2 : 1));
    b = hash2(float2(n * 1.7, i)); float now = b.x < share ? 1 : 0;
    b = hash2(float2(n * 1.7, i - 1)); float then = b.x < share ? 1 : 0;
    float on = lerp(then, now, smoothstep(0, 0.35, since)), inside2;
    {
        // Glass, without its white frame and the bars.
        float2 w = px / r.zw; float2 k = saturate(0.5 - (abs(u - float2(0, 0.02)) - float2(0.80, 0.86)) / w), bar = saturate((abs(u - float2(0, -0.24)) - float2(0.045, 0.035)) / w + 0.5);
        inside2 = k.x * k.y * bar.x * bar.y * saturate((u.y - lean.z) / w.y);
    }
    float3 seen = 1;
    [branch] if (inside2 > 0 && on > 0)
    {
        // Somebody walks through the room, stops, and goes on. One sees the shadow on the curtain.
        float2 c = hash2(float2(n, 7.7)); float e = t / (19 + 23 * c.x) + c.y * 5, w = frac(e);
        float2 d = hash2(float2(n, floor(e)));
        [branch] if (d.x < 0.55)
        {
            float x = (d.y < 0.5 ? 1 : -1) * lerp(-2.2, 2.2, 0.5 * (smoothstep(0.05, 0.30 + 0.2 * d.y, w) + smoothstep(0.55, 0.85, w)));
            float2 z = float2((u.x - x) * r.z / r.w, u.y - 0.04 * abs(sin(e * 40)));
            float body = min(length((z - float2(0, 0.95)) * float2(1.0, 0.62)) - 0.52, length((z - float2(0, -0.12)) * float2(1.15, 1)) - 0.25);
            seen *= 1 - 0.62 * smoothstep(0.16, -0.10, body);
        }
        // A television in a few of them.
        [branch] if (a.y > 0.86) seen *= lerp(float3(1, 1, 1), float3(0.30, 0.62, 1.35) * (0.55 + 0.9 * noise(float2(t * 1.9, n * 5.3)) * noise(float2(t * 0.45, n * 3.3)) * 2), 0.75);
    }
    if (lean.y > 0.5)
    {
        // It was dark when the town was lit, so its light is made here: between the white bars, where one saw into the room.
        float glass = inside2;
        float curtain = 0.72 + 0.28 * smoothstep(0.35, 0.75, abs(u.x)) + 0.12 * sin(u.x * 26);
        inner = float3(2.3, 1.12, 0.36) * (glass * 0.62 * curtain * (1 - 0.35 * u.y * u.y) + 0.020 * near) * seen * on * Lamps;
        return 1;
    }
    return lerp(1, lerp(0.05, 1, on), near) * lerp(1, seen, inside2);
}

float4 Show(Point v) : SV_Target
{
    dress();
    float t = Time.x, clear = Time.w;
    float shape = Size.x * Size.w, px;
    float2 p = framed(v.uv, px), sway = swayed(t);
    float2 at = p;
    [unroll] for (int k = 0; k < 3; k++) at = p + sway * (WarmLit.SampleLevel(Clamp, spot(at), 0).a - 0.45);
    float2 uv = spot(at);
    // Wind goes through the trees in gusts.
    float3 marks = Marks.SampleLevel(Clamp, uv, 0).rgb;
    float mark = marks.b;
    float gust = noise(float2(p.x * 1.7 - t * 0.35, t * 0.10)) * (0.6 + Wind.w);
    float near = WarmLit.SampleLevel(Clamp, uv, 0).a;
    uv += mark * gust * near * float2(sin(t * 1.35 + p.x * 23 + p.y * 9) + 0.5 * sin(t * 2.9 + p.x * 71 - p.y * 40), 0.45 * sin(t * 1.1 + p.x * 31) + 0.35 * sin(t * 2.3 + p.x * 57 + p.y * 83)) * 0.0021;

    // Open water is never still.
    if (Wet && marks.g > 0.3) uv += marks.g * float2(sin(p.y * 420 + t * 1.3 + 5 * noise(float2(p.x * 14, p.y * 60 + t * 0.3))), 0.6 * sin(p.y * 610 - t * 1.7 + p.x * 40)) * 0.0011;

    // Garlands swing, each part of them a little later than the one beside it.
    float4 room = Indoors.SampleLevel(Clamp, uv, 0);
    float2 swing = room.b * float2(0.5 * sin(t * 1.25 + p.x * 7), sin(t * 1.55 + p.x * 11 + p.y * 30) + 0.4 * sin(t * 2.7 + p.x * 26)) * (0.0007 + 0.0011 * gust);
    if (Light || Day == 2 || Day == 3 || Day == 6) uv += swing;
    float4 s = SkyLit.SampleLevel(Clamp, uv, 0), w = WarmLit.SampleLevel(Clamp, uv, 0), b = BulbLit.SampleLevel(Clamp, Light ? uv : uv + swing, 0);
    near = max(w.a, 1e-3);
    float metres = s.a > 0.5 ? 36 / near : 9000;
    float3 c = 0;
    [branch] if (s.a < 0.995) c = heaven(p + sway * -0.45, t) * (1 - s.a);
    float3 day = light(s.rgb);

    // Each bulb twinkles by itself. What they shine on follows more slowly.
    float4 lit = float4(light(b.rgb), light1(b.a));
    float4 quick, slow;
    [unroll] for (int g = 0; g < 4; g++)
    {
        float n = noise(float3(uv * float2(Wide, 1) * 130 + g * 19, t * (0.9 + 0.13 * g))), m = noise(float3(uv * float2(Wide, 1) * 3.5 + g * 7, t * 0.45));
        quick[g] = 0.42 + 1.15 * n * n * 1.35; slow[g] = 0.80 + 0.40 * m;
    }
    float4 bulbs = lit * lerp(slow * 0.62, quick * slow, saturate(lit * 1.2 - 0.1));
    float3 coloured = bulbs.w * Tone[3], flash = 0;
    Shell shells[Shells];
    float2 high = p + sway * -0.35; // They are above the woods.
    [branch] if (Fires)
    {
        // Every one that opens lights the town, from the left, the middle or the right.
        [loop] for (int i = 0; i < Shells; i++)
        {
            Shell f = shell(i, t, min(shape, Wide) / 1.0);
            shells[i] = f;
            if (f.age < 0) continue;
            float x = clamp(f.at.x / 0.7, -1, 1);
            float3 share = float3(saturate(-x), 1 - abs(x), saturate(x));
            float3 shine = lerp(f.tone, f.late, smoothstep(0.7, 1.2, f.age)) * smoothstep(0, 0.09, f.age) * exp(-f.age * 1.9) * (f.big / 0.12);
            coloured += shine * dot(share, lit.xyz) * lerp(0.45, 0.75, clear); // Calmer behind the page.
            flash += shine * 0.07;
        }
    }
    else coloured += bulbs.x * Tone[0] + bulbs.y * Tone[1] + bulbs.z * Tone[2];
    // Fires and candles are never quite still.
    float candle = 0.93 + 0.14 * noise(float2(uv.x * 40 + uv.y * 17, t * 1.6));
    float3 warm = light(w.rgb) * candle * Lamps;
    float3 around = light(Glowing.SampleLevel(Clamp, uv, 0).rgb) * (0.96 + 0.08 * noise(float2(uv.x * 9, t * 0.8))) * Lamps;
    float3 rays = light(Shining.SampleLevel(Clamp, uv, 0).rgb) * slow.xyz;
    // People are at home behind the windows.
    float3 inner = 0, left = 1;
    {
        uint3 r = (uint3)(Indoors.Load(int3(uv * float2(860, 360), 0)).rgb * 255 + 0.5);
        uint n = r.r;
        [branch] if (n > 0 && n <= RoomCount) { left = home(n, at, t, px, day, warm, inner); left = lerp(1, left, room.g); inner *= room.g; }
    }
    warm = warm * left + inner; around *= lerp(1, left, 0.7);
    around += rays.x * Tone[0] + rays.y * Tone[1] + rays.z * Tone[2];

    coloured *= lerp(1, Lamps, 0.6);
    c += day + warm + coloured;
    // Snow glitters where light falls on it: single crystals, that change as the camera moves.
    if (Air == 0 && marks.x > 0.3 && near > 0.38)
    {
        float2 q = at * 620 * float2(1, 1.5), i = floor(q), r = hash2(i);
        float turned = frac(r.x * 7 + t * (0.05 + 0.08 * r.y) + sway.x * 60 * r.y);
        float spark = step(0.955, r.y) * smoothstep(0.10, 0.0, abs(turned - 0.5)) * smoothstep(0.45, 0.1, length(frac(q) - 0.5));
        c += spark * marks.x * (day * 1.1 + (warm + coloured) * 4) * smoothstep(0.38, 0.6, near);
    }
    // The clock shows what time it is.
    {
        float2 q = at - float2(0.02093, 0.31435); q = float2(dot(q, float2(47.3, 0)), -dot(q, float2(0, 46.73)));
        if (dot(q, q) < 1.2)
        {
            float h = Time.y / 12 * 2 * PI, m = frac(Time.y) * 2 * PI, u = px * 47;
            float hand = min(seg(q, -0.14 * float2(sin(h), cos(h)), 0.58 * float2(sin(h), cos(h))) - 0.055, seg(q, -0.18 * float2(sin(m), cos(m)), 0.92 * float2(sin(m), cos(m))) - 0.036);
            c = lerp(c, 0.012, inside(min(hand, length(q) - 0.09), u));
        }
    }

    [branch] if (Fires && metres > 160 && p.y < 0.36)
    {
        // Smoke hangs where they were, and each new one lights it.
        float3 sparks = 0;
        [loop] for (int i = 0; i < Shells; i++)
        {
            Shell f = shells[i];
            float reach = length(high - f.at);
            [branch] if (f.age < 0 ? f.age > -1.25 && reach < 0.32 : reach < f.big * 1.35 + 0.15) sparks += fire(high, f, px);
            [branch] if (f.age < 0 || f.age > 6.5 || reach > f.big * 1.5) continue;
            float2 q = high - f.at - float2(0.006 * f.age, 0.004 * f.age);
            float ball = exp(-dot(q, q) / (f.big * f.big * 0.42 * (0.3 + went(f.age))));
            [branch] if (ball > 0.02) sparks += (f.tone * exp(-f.age * 1.5) * 0.24 + Night * 0.10) * ball * smoothstep(0.25, 0.75, clouds(float3(q * 21, f.kind * 40 + f.age * 0.15), 4)) * smoothstep(0, 0.4, f.age) * smoothstep(6.5, 2, f.age);
        }
        c += sparks * lerp(0.62, 1, clear) * smoothstep(160, 200, metres) * smoothstep(0.27, 0.21, p.y);
    }

    c = lerp(c, 0.10 * Low, 0.75 * ropes(at, metres, px));
    // Cold air lies between the houses and in the woods, and drifts.
    float2 z = float2(p.x * 1.6 - t * 0.010, p.y * 5.5);
    float deep = saturate((metres - 85) / 320) * smoothstep(0.10, 0.27, p.y);
    [branch] if (deep > 0) c = lerp(c, Low * 0.80 + around * 0.35 + flash, deep * smoothstep(0.34, 0.80, clouds(float3(z, t * 0.018), 4)) * 0.62);
    // Smoke, in the light of the moon.
    [branch] if (Day == 4 && metres > 330)
    {
        float2 q = p - float2(-0.30, 0.60); float far = length(q);
        float seen = smoothstep(0.38, 0.05, p.y) * smoothstep(300, 900, metres) * (0.75 + 0.25 * noise(p * 3 + t * 0.02));
        c += (rainbow((far - 0.520) / 0.060) * 0.34 + rainbow(1 - (far - 0.640) / 0.085) * 0.075 + 0.030 * smoothstep(0.53, 0.45, far)) * seen;
    }
    [branch] if (Day == 2 && metres > 160) c += lanterns(p + sway * -0.2, t, px, c);
    [branch] if (Day == 7 && metres > 160 && p.y < 0.32) c = lerp(c, float3(0.010, 0.006, 0.014), bats(p + sway * -0.2, t, px));
    float grey = 0;
    [branch] if (Smokes > 0) grey = smoke(at, metres, t);
    c = lerp(c, Night * 0.95 + around * 0.5 + flash, grey * 0.70 * Smokes);

    if (Day == 9)
    {
        float u = frac(t / 80 + 0.60) * 80, turned = 0.09 * cos(u * 0.19);
        float2 q = p - float2(0.98 - u * 0.082, 0.150 - 0.050 * sin(u * 0.19));
        q = mul(turn(-turned), q);
        if (metres > 5000 && u < 26 && abs(q.y) < 0.06 && q.x > -0.24 && q.x < 0.26)
        {
            const float size = 0.62;
            float shape2 = sleigh(q / size, t, px / size);
            // A trail of light behind them, in grains that sink and go out.
            float2 f = q / size - float2(0.032, 0.006);
            if (f.x > 0)
            {
                float2 e = float2(f.x * 150 + t * 11, (f.y + 0.010 * sin(f.x * 16 - t * 1.6) * f.x * 4 - f.x * f.x * 0.09) * 210), i = floor(e), r = hash2(i);
                float grain = smoothstep(0.42, 0.0, length(frac(e) - 0.3 - 0.4 * r)) * step(0.62, r.x) * (0.4 + 0.6 * sin(t * 9 + r.y * 60));
                float spread = exp(-pow(e.y / (2.2 + f.x * 26), 2)) * exp(-f.x * 13);
                c += Tone[3] * (saturate(grain) * spread * 2.4 + spread * 0.10);
            }
            c = lerp(c, float3(0.013, 0.019, 0.040), inside(shape2, px / size));
            c += float3(1.0, 0.09, 0.05) * exp(-length(q / size - float2(-0.050 - 0.108 - 0.0190, -0.0135 + 0.0016 * sin(t * 7.5 + 6.9))) * 520) * 1.2;
        }
    }

    c += around * 0.21;
    c = between(c, p, metres, t, px, around, flash);
    return taken(c, v.uv, v.at.xy, clear);
}

// ---- Who is out: TownLife.cs says where, and each is drawn over the picture, behind whatever stands nearer ----

struct One { float3 at; float heading; float kind, phase, gait, size; float3 coat; float style; float3 more; float solid; }; // more: with which hand they hold somebody, 1 the left and -1 the right one.
cbuffer All : register(b1) { One Ones[128]; };

static const float3 EyeAt = float3(0, 0, 12);
static const float2 Down = float2(0.0871557, 0.9961947); // Sine and cosine of how far the camera looks down.
/// Where a point of the town is in the picture, and how far away.
float3 seenAt(float3 p)
{
    p -= EyeAt;
    float ahead = p.y * Down.y - p.z * Down.x, up = p.z * Down.y + p.y * Down.x;
    return float3(p.x / (ahead * View), 0.5 - up / (ahead * View), ahead);
}
float3 lookAt(float2 at) { float x = at.x * View, u = (0.5 - at.y) * View; return normalize(float3(x, Down.y + u * Down.x, u * Down.y - Down.x)); }
/// How much what is that far away moves as the camera breathes, for in the pictures it is where it is without that.
float2 moved(float away, float2 sway) { return sway * (saturate(36 / away) - 0.45); }

/// Where the sun is, and how bright: as SKY in town.py has it.
void sunny(out float3 to, out float3 tone, out float fill)
{
    float side = 52, high = 30, power = 0.55; tone = float3(0.62, 0.76, 1.0); fill = 1;
    [branch] switch (Day)
    {
    case 1: high = 34; power = 0.30; break;
    case 2: high = 34; power = 0.60; tone = float3(0.70, 0.62, 0.95); fill = 1.8; break;
    case 3: side = -120; high = 15; power = 1.6; tone = float3(1.0, 0.50, 0.42); fill = 1.7; break;
    case 4: side = 140; high = 30; power = 3.0; tone = float3(1.0, 0.88, 0.66); break;
    case 5: side = 118; high = 24; power = 3.2; tone = float3(1.0, 0.80, 0.58); break;
    case 6: high = 34; power = 0.50; fill = 1.9; break;
    case 7: side = 44; high = 26; power = 0.85; tone = float3(0.90, 0.70, 0.55); fill = 1.5; break;
    case 8: side = -116; high = 14; power = 2.7; tone = float3(1.0, 0.50, 0.20); fill = 1.6; break;
    case 9: break;
    case 10: side = 122; high = 34; power = 3.2; tone = float3(1.0, 0.86, 0.66); break;
    case 11: side = -116; high = 14; power = 2.6; tone = float3(1.0, 0.50, 0.22); fill = 1.7; break;
    case 12: side = 118; high = 19; power = 3.0; tone = float3(1.0, 0.66, 0.34); break;
    default: side = 118; high = 13; power = 1.25; tone = float3(1.0, 0.52, 0.30); break;
    }
    side *= PI / 180; high *= PI / 180;
    to = float3(sin(side) * cos(high), cos(side) * cos(high), sin(high));
    tone *= power / PI;
}

// How a body stands. x is ahead, y to the left, z up, for somebody 1.72 m tall. They are a bit stout with large heads, like the houses, which are not quite real either.
static float3 Hip[2], Knee[2], Foot[2], Toe[2], Shoulder[2], Elbow[2], Hand[2];
static float3 Pelvis, Chest, Head; static float2 Nod;
static One Who; static float Cold, Child;
/// What they wear: 0 a long coat, 1 a jacket, 2 a long skirt with a shawl, 3 a cape, 4 leather trousers with a waistcoat, 5 a dress with an apron, 6 a shirt.
/// Then how it hangs: how high it ends, how wide it is there, where it begins to widen and how wide it is there.
static int Wear; static float Hem, HemWide, Waist, WaistWide; static float3 Falls2; // Where it hangs to, and how much the legs push it out.

/// By chance from 0 to 1 for each of them, another one for each k.
float own(float k) { return frac(Who.style * (7.3 + 6.7 * k) + 0.37 * k); }

void clothes(int kind)
{
    Cold = Day == 4 || Day == 5 || Day == 6 || Day == 10 || Day == 11 ? 0 : 1;
    float u = own(0);
    if (Cold > 0.5) Wear = kind == 2 ? (u < 0.5 ? 1 : 0) : Child > 0.5 ? (u < 0.5 ? 1 : 0) : u < 0.36 ? 0 : u < 0.60 ? 1 : u < 0.84 ? 2 : Who.more.x != 0 || kind == 1 ? 0 : 3;
    else Wear = u < 0.36 ? 4 : u < 0.70 ? 5 : 6;
    static const float4 Cut[7] = { float4(0.40, 0.225, 0.95, 0.140), float4(0.70, 0.185, 0.95, 0.148), float4(0.12, 0.270, 0.95, 0.135), float4(0.50, 0.300, 1.30, 0.075), float4(0.76, 0.160, 0.94, 0.138), float4(0.33, 0.275, 0.96, 0.118), float4(0.72, 0.170, 0.94, 0.138) };
    float4 c = Cut[Wear]; Hem = c.x; HemWide = c.y; Waist = c.z; WaistWide = c.w;
    if (kind == 2 && Wear == 0) { Hem = 0.52; HemWide = 0.215; }
}

/// Once it is known how they stand: the cloth hangs around the legs, and gives way to them.
void drape()
{
    float low = saturate((0.45 - Hem) * 4);
    float a = lerp(Knee[0].x, Foot[0].x, low), b = lerp(Knee[1].x, Foot[1].x, low), out2 = 0.5 * abs(a - b);
    if (Hem > 0.6) { a *= 0.3; b *= 0.3; out2 *= 0.25; }
    Falls2 = float3(lerp(Pelvis.x, 0.5 * (a + b), 0.75), lerp(Pelvis.y, 0.5 * (Knee[0].y + Knee[1].y), 0.5), out2 * 0.80 / HemWide);
}

float3 bent(float3 a, float3 b, float l1, float l2, float3 pole)
{
    float3 d = b - a; float l = min(length(d), (l1 + l2) * 0.999); d = normalize(d);
    float x = (l1 * l1 - l2 * l2 + l * l) / (2 * l), h = sqrt(max(l1 * l1 - x * x, 0));
    return a + d * x + normalize(pole - d * dot(pole, d)) * h;
}

/// Somebody looks somewhere for a while and then somewhere else, from -1 to 1.
float glance(float t, float seed)
{
    float i = floor(t), a = hash2(float2(i, seed)).x, b = hash2(float2(i + 1, seed)).x;
    return lerp(a, b, smoothstep(0.72, 1.0, t - i)) * 2 - 1;
}

static const float Half = 0.29, Rest = 0.62; // Half a step, and how much of the time a foot is on the ground. TownLife.cs has the length of both steps that comes of it.

void stand()
{
    float f = Who.phase; int kind = (int)(Who.kind + 0.5);
    float g = kind == 1 ? 0 : Who.gait, idle = 1 - g, now = Time.x + Who.style * 300;
    // Whoever stands puts the weight on one leg, and after a while on the other. The hips go there, and the shoulders a bit the other way.
    float leans = glance(now * 0.13, Who.style * 91) , on = clamp(leans * 2.2, -1, 1) * idle * (kind == 2 ? 0 : 1);
    float breath = sin(now * 1.5) * 0.004;
    float c0 = frac(f);
    // Walking: highest while a leg stands straight below, lowest while both feet are on the ground, and always over the foot that carries.
    float up = cos(4 * PI * (f - Rest * 0.5)), aside = cos(2 * PI * (f - Rest * 0.5));
    Pelvis = float3(0, 0.026 * g * aside + 0.040 * on, 0.815 + (0.014 * up - 0.016) * g - 0.010 * abs(on));
    float lean = 0.035 + 0.045 * g, bank = 0, push = 0;
    if (kind == 2)
    {
        // Skating: over the leg that glides, the other one pushes to the side and comes back in a bow. In between they just glide on.
        aside = -cos(2 * PI * (f - 0.27)); push = g; bank = 0.055;
        Pelvis = float3(-0.05, 0.085 * g * aside + 0.03, 0.770 - 0.035 * g + 0.018 * g * cos(4 * PI * (f - 0.02)));
        lean = 0.20 + 0.10 * g;
    }
    [unroll] for (int k = 0; k < 2; k++)
    {
        float side = k ? -1 : 1, c = frac(f + 0.5 * k), pitch = 0;
        float3 foot;
        if (kind == 2)
        {
            float e = smoothstep(0.06, 0.44, c) * (1 - smoothstep(0.50, 0.92, c)), lifted = smoothstep(0.42, 0.56, c) * (1 - smoothstep(0.70, 0.95, c));
            foot = float3(0.03 - 0.24 * e * g - 0.05 * lifted * g + side * 0.05 * (1 - g), side * (0.080 + 0.27 * e * g), 0.105 + 0.075 * lifted * g); pitch = -0.32 * lifted * g;
        }
        else
        {
            float x, z;
            if (c < Rest)
            {
                // The heel comes down first, the whole foot carries, then it rolls off over the toes.
                float u = c / Rest; x = lerp(Half, -Half, u);
                pitch = 0.36 * (1 - smoothstep(0, 0.16, u)) - 0.72 * pow(smoothstep(0.58, 1.0, u), 1.4); z = 0;
            }
            else
            {
                // It swings on as fast as it left, passes low, and reaches out before it lands.
                float u = (c - Rest) / (1 - Rest), m = -2 * Half * (1 - Rest) / Rest, u2 = u * u, u3 = u2 * u;
                x = (2 * u3 - 3 * u2 + 1) * -Half + (u3 - 2 * u2 + u) * m + (3 * u2 - 2 * u3) * Half + (u3 - u2) * m;
                pitch = lerp(-0.72, 0.36, smoothstep(0.05, 0.75, u)); z = 0.045 * sin(PI * pow(u, 0.75));
            }
            // It turns over the toes when the heel is up, and over the heel when the toes are.
            z += pitch < 0 ? 0.135 * sin(-pitch) : 0.030 * sin(pitch); x += pitch < 0 ? 0.135 * (1 - cos(pitch)) : 0;
            foot = float3(x * g, side * lerp(0.105, 0.070, g), 0.085 + z * g); pitch *= g;
            foot.x += idle * (side * on < 0 ? 0.055 * abs(on) : -0.015 * abs(on)); foot.y += idle * side * 0.02;
        }
        // Hips turn with the legs, and sink a little on the side that swings.
        Hip[k] = Pelvis + float3(0.032 * g * cos(2 * PI * c) * (kind == 2 ? 0 : 1), side * 0.080, -0.015 + 0.012 * g * cos(2 * PI * (c - Rest * 0.5)) + 0.014 * on * side);
        Foot[k] = foot;
        Knee[k] = bent(Hip[k], foot, 0.365, 0.365, float3(1, side * (kind == 2 ? 0.30 : 0.14), 0));
        Toe[k] = foot + float3(0.135 * cos(pitch), side * (kind == 2 ? 0.02 + 0.05 * push : 0.025), 0.135 * sin(pitch) - 0.030);
    }
    Chest = float3(Pelvis.x + sin(lean) * 0.40, Pelvis.y * 0.35 + bank, Pelvis.z + cos(lean) * 0.40 + breath);
    // Arms hang from the shoulders and swing against the legs, the lower half a little later.
    [unroll] for (int a = 0; a < 2; a++)
    {
        float side = a ? -1 : 1, c = f + 0.5 * a;
        float mine = 0.75 + 0.5 * own(5); // Some swing them more than others.
        Shoulder[a] = Chest + float3(-0.034 * g * cos(2 * PI * c), side * 0.158, 0.005 - 0.010 * on * side);
        float swing = 0.06 - 0.36 * mine * g * cos(2 * PI * (c - 0.03)), bend = 0.24 + 0.16 * g - 0.20 * mine * g * cos(2 * PI * (c - 0.10)), wide = 0.13;
        if (kind == 2)
        {
            swing = 0.10 - 0.42 * g * aside * side; bend = 0.45 + 0.15 * g; wide = 0.42 - 0.10 * g;
            if (own(5) < 0.35) { swing = -0.42; bend = -0.95; wide = -0.05; } // Hands behind the back.
        }
        else if (kind == 1)
        {
            // A cup that is lifted now and then, hands in front, or one that helps along with the talking.
            float cup = smoothstep(0.35, 0.75, glance(now * 0.21, 3 + Who.style * 57)), talks = smoothstep(0.1, 0.6, glance(now * 0.16, 9 + Who.style * 31));
            if (own(5) > 0.45 && a == 1) { swing = lerp(0.22, 0.78, cup); bend = lerp(1.45, 1.90, cup); wide = lerp(-0.05, -0.18, cup); }
            else if (own(5) < 0.2) { swing = 0.16; bend = 1.10; wide = 0.02; }
            else { swing = 0.05 + 0.40 * talks; bend = 0.35 + (0.95 + 0.12 * sin(now * 3.1)) * talks; wide = 0.14; }
        }
        else if (own(5) < 0.22 && Cold > 0.5 && Child < 0.5) { swing = lerp(-0.10, swing, 0.15); bend = 0.62; wide = 0.20; } // Hands in the pockets.
        else if (a == 1 && own(6) > 0.60 && Child < 0.5) { swing *= 0.3; bend = 0.30; wide = 0.20; } // A basket weighs something.
        Elbow[a] = Shoulder[a] + 0.245 * normalize(float3(sin(swing), side * wide, -cos(swing)));
        Hand[a] = Elbow[a] + 0.225 * normalize(float3(sin(swing + bend), side * (kind == 2 && own(5) < 0.35 ? -0.75 : -0.10), -cos(swing + bend)));
        // Hand in hand.
        if (Who.more.x * side > 0.5)
        {
            float3 to = float3(0.05 + 0.05 * g * sin(2 * PI * f), side * 0.30, 0.76) / float3(1, Who.size, Who.size);
            Elbow[a] = bent(Shoulder[a], to, 0.245, 0.245, float3(-0.6, side, -0.3)); Hand[a] = to;
        }
    }
    // The head stays calmer than the body, and looks around: a little on the way, more when they stand.
    float look = kind == 2 ? 0.25 : glance(now * 0.27, 1 + Who.style * 77) * lerp(0.75, 0.22, g);
    Head = float3(Chest.x + 0.030 + lean * 0.10, Chest.y * 0.75 + bank * 0.3, Chest.z - 0.008 * g * up + 0.268);
    sincos(look, Nod.x, Nod.y);
}

float cone(float3 p, float3 a, float3 b, float r1, float r2)
{
    float3 q = p - a, d = b - a; float h = saturate(dot(q, d) / dot(d, d));
    return length(q - d * h) - lerp(r1, r2, h);
}
float rounded(float3 p, float3 b, float r) { float3 d = abs(p) - b + r; return length(max(d, 0)) + min(max(d.x, max(d.y, d.z)), 0) - r; }
/// What is nearest, and in Next what comes after it.
static float2 Next, Beside;
void nearer(inout float2 d, float e, float m)
{
    if (e < d.x) { if (m != d.y) Next = d; d = float2(e, m); }
    else if (e < Next.x && m != d.y) Next = float2(e, m);
}

/// How far it is to somebody, and what of them is nearest: 0 coat, 1 legs, 2 skin, 3 boots, 4 scarf, 5 hat, 6 hair, 7 fur, 8 basket, 9 linen, 10 red, 14 leather.
/// What is far below or above is only as near as where it begins, so most of it is left out most of the time.
float2 person(float3 p)
{
    float2 d = float2(9, 0);
    [branch] if (Day == 7 && Child > 0.5 && Who.style < 0.5 && Who.kind < 1.5)
    {
        // A ghost: a child under a sheet, with two holes to look through.
        float3 g = p - Head; g.xy = float2(g.x * Nod.y + g.y * Nod.x, g.y * Nod.y - g.x * Nod.x);
        float t = saturate((Head.z - p.z) / 1.15), r = lerp(0.150, 0.330, pow(t, 0.75)) + 0.020 * t * sin(atan2(p.y, p.x) * 8 + Who.style * 40);
        float sheet = min(max(length(p.xy - lerp(Head.xy, Falls2.xy, t)) - r, max(0.17 + 0.025 * sin(atan2(p.y, p.x) * 8) - p.z, p.z - Head.z)), length(g * float3(1, 1, 0.92)) - 0.165) * 0.75;
        d = float2(sheet, g.x > 0.05 && length(float2(abs(g.y) - 0.058, (g.z - 0.005) * 0.7)) < 0.028 ? 3 : 9);
        [unroll] for (int s = 0; s < 2; s++) nearer(d, cone(p, Foot[s] + float3(-0.040, 0, -0.030), Toe[s], 0.056, 0.050), 3);
        return d;
    }
    if (p.z > 0.98) d = float2(p.z - 0.87, 0);
    else
    {
        [unroll] for (int k = 0; k < 2; k++)
        {
            if (Hem > 0.2) nearer(d, cone(p, Hip[k], Knee[k], 0.086, 0.066), p.z > Hem ? 0 : Wear == 4 ? 14 : Wear == 5 ? 2 : 1); // What is above the hem is under the cloth, which gives way.
            nearer(d, cone(p, Knee[k], Foot[k], Cold > 0.5 ? 0.068 : 0.058, Cold > 0.5 ? 0.058 : 0.044), p.z > Hem ? 0 : Cold > 0.5 ? 3 : Wear == 6 ? 1 : 9);
            nearer(d, cone(p, Foot[k] + float3(-0.040, 0, -0.030), Toe[k], 0.056, 0.050), 3);
            if (Who.kind > 1.5) nearer(d, max(cone(p, Foot[k] + float3(-0.09, 0, -0.092), Toe[k] + float3(0.05, 0, -0.062), 0.012, 0.012), 0), 7);
        }
    }
    // The body is wider than deep, and what hangs from it falls in folds.
    float3 q = p; float h = saturate((p.z - Pelvis.z) / (Chest.z - Pelvis.z)), mid = lerp(Pelvis.x, Chest.x, h); q.x = (q.x - mid) * 1.30 + mid;
    float body = cone(q, lerp(Pelvis, Chest, 0.30), Chest + float3(0, 0, -0.03), WaistWide + 0.004, Cold > 0.5 ? 0.158 : 0.146) * 0.82;
    if (p.z < Waist + 0.35)
    {
        float t = saturate((Waist - p.z) / (Waist - Hem));
        float3 high = lerp(Pelvis, Chest, saturate((Waist - Pelvis.z) / 0.40));
        float2 s = p.xy - lerp(high.xy, Falls2.xy, t * (0.4 + 0.6 * t)); s.x *= 1.16 / (1 + Falls2.z * t);
        float turned = atan2(s.y, s.x), wide = lerp(WaistWide, HemWide, pow(t, Wear == 3 ? 0.62 : 0.80)) + (Hem < 0.6 ? 0.011 * t * sin(turned * 9 + Who.style * 40) : 0);
        float flare = max(length(s) - wide, max(Hem - p.z, p.z - Waist - 0.04)) * 0.72;
        body = smin(body, flare, 0.045);
    }
    body = max(body, (Hem - p.z) * 0.8);
    if (Wear != 3)
    {
        body = smin(body, min(cone(p, Shoulder[0], Chest + float3(0, 0, 0.060), 0.066, 0.064), cone(p, Shoulder[1], Chest + float3(0, 0, 0.060), 0.066, 0.064)), 0.06);
        [unroll] for (int a = 0; a < 2; a++)
        {
            float up = cone(p, Shoulder[a], Elbow[a], Cold > 0.5 ? 0.068 : 0.062, Cold > 0.5 ? 0.060 : 0.052), low = cone(p, Elbow[a], Hand[a], Cold > 0.5 ? 0.060 : 0.046, Cold > 0.5 ? 0.056 : 0.032);
            if (Wear == 4 || Wear == 5) { nearer(d, up, 9); nearer(d, low, Wear == 4 ? 9 : 2); }
            else { body = smin(body, up, 0.025); if (Cold > 0.5) body = smin(body, low, 0.02); else nearer(d, low, 2); }
            nearer(d, length(p - Hand[a] - normalize(Hand[a] - Elbow[a]) * 0.040) - (Cold > 0.5 ? 0.052 : 0.044), Cold > 0.5 ? 4 : 2);
        }
    }
    nearer(d, body, 0);
    // A basket or a parcel.
    if (Who.kind < 0.5 && own(6) > 0.60 && Child < 0.5 && Wear != 3)
    {
        float3 b = p - Hand[1] - float3(0, 0, -0.235);
        nearer(d, max(length(b * float3(0.72, 1.15, 1)) - 0.115, b.z - 0.035) * 0.8, 8);
        nearer(d, length(float2(length(b.xz * float2(0.95, 0.60) - float2(0, 0.02)) - 0.110, b.y)) - 0.012, 8);
    }
    if (Who.kind > 0.5 && Who.kind < 1.5 && own(5) > 0.45) nearer(d, max(length((p - Hand[1]).xy - float2(0.06, 0.01)) - 0.036, abs(p.z - Hand[1].z - 0.03) - 0.050), 9);
    if (p.z < 1.06) { nearer(d, 1.19 - p.z, 0); return d; }

    // Around the neck: a scarf with an end that hangs, a collar of fur, or a shawl over the shoulders.
    if (Cold > 0.5)
    {
        float3 n = p - (Chest + float3(0.012, 0, 0.115)); n.z += n.x * 0.22;
        bool fur = Wear == 0 && own(3) < 0.45 || Wear == 3;
        nearer(d, length(float2(length(n.xy) - 0.086, n.z)) - 0.052, fur ? 7 : 4);
        if (!fur && Wear != 2) nearer(d, rounded(p - Chest - float3(0.150, 0.055, -0.05), float3(0.022, 0.044, 0.15), 0.02), 4);
        if (Wear == 2) { float t = saturate((Chest.z + 0.13 - p.z) / 0.34); nearer(d, max(length((p.xy - Chest.xy) * float2(1.22, 1)) - lerp(0.085, 0.262, pow(t, 0.7)), max(Chest.z - 0.21 + 0.10 * abs(p.y) - p.z, p.z - Chest.z - 0.13)) * 0.72, 4); }
    }
    float3 z = p - Head; z.xy = float2(z.x * Nod.y + z.y * Nod.x, z.y * Nod.y - z.x * Nod.x);
    z /= 1 + 0.20 * Child;
    float skull = smin(length(z * float3(1.0, 1.07, 0.94)) - 0.128, length(z - float3(0.128, 0, -0.018)) - 0.014, 0.022);
    nearer(d, min(skull, cone(p, Chest, Head, 0.055, 0.052)) * 0.9, 2);
    float kind = own(1), hat = own(2);
    bool shawled = Wear == 2 && hat < 0.45;
    // Hair: short, down to the shoulders, or in a bun. Some have a beard.
    if (!shawled)
    {
        float hair = max(length((z - float3(-0.014, 0, 0.012)) * float3(1, 1.03, 0.95)) - 0.142, z.x * 0.9 - z.z * 0.42 - 0.052);
        if (Wear == 2 || Wear == 5 || kind > 0.62) hair = kind < 0.45 ? min(hair, length(z - float3(-0.135, 0, 0.045)) - 0.062) : smin(hair, cone(z, float3(-0.060, 0, -0.01), float3(-0.085, 0, -0.17), 0.100, 0.070), 0.03);
        else if (kind < 0.17 && Child < 0.5) hair = min(hair, max(length((z - float3(0.060, 0, -0.085)) * float3(1, 0.92, 0.80)) - 0.078, z.z + 0.040));
        nearer(d, hair, 6);
    }
    else nearer(d, max(length((z - float3(-0.012, 0, 0.004)) * float3(1, 1.02, 0.92)) - 0.152, z.x * 0.95 - z.z * 0.18 - 0.070), 4);
    if (Cold > 0.5 && !shawled)
    {
        bool santa = Day == 9 && own(4) < 0.24;
        if (santa || Child > 0.5 || kind > 0.62 || hat < 0.50)
        {
            // A cap that somebody knitted.
            float cap = max(length((z - float3(-0.010, 0, 0.026)) * float3(1, 1.02, 0.90)) - 0.150, -z.z + 0.034 + z.x * 0.25);
            if (santa) cap = min(cap, min(cone(z, float3(-0.01, 0, 0.12), float3(-0.10, 0.03, 0.235), 0.105, 0.050), cone(z, float3(-0.10, 0.03, 0.235), float3(-0.19, 0.06, 0.14), 0.050, 0.026)));
            nearer(d, cap, santa ? 10 : 5);
            if (santa || own(4) < 0.7) nearer(d, length(z - (santa ? float3(-0.20, 0.065, 0.115) : float3(-0.02, 0, 0.200))) - 0.046, 7);
            float3 e = z - float3(-0.006, 0, 0.046); e.z -= e.x * 0.25;
            nearer(d, length(float2(length(e.xy) - 0.134, e.z * 0.72)) - 0.025, santa ? 7 : 5);
        }
        else if (hat < 0.80 || Day == 7)
        {
            // Felt, with a brim.
            float crown = cone(z, float3(-0.004, 0, 0.085), float3(-0.012, 0, 0.165), 0.122, 0.082), brim = max(length(z.xy * float2(0.94, 1)) - 0.215, abs(z.z - 0.072 - 0.55 * z.y * z.y) - 0.010);
            if (Day == 7) crown = cone(z, float3(0, 0, 0.08), float3(-0.07, 0, 0.38), 0.120, 0.010);
            nearer(d, min(max(crown, 0.066 - z.z), brim * 0.8), 5);
        }
        else nearer(d, max(length((z - float3(-0.008, 0, 0.060)) * float3(1, 1, 0.92)) - 0.158, 0.030 + z.x * 0.2 - z.z), 7); // Of fur.
    }
    else if (Cold < 0.5 && (hat > 0.66 || Day == 4 && hat > 0.30))
        nearer(d, min(max(cone(z, float3(-0.004, 0, 0.080), float3(-0.008, 0, Day == 4 ? 0.200 : 0.130), 0.122, Day == 4 ? 0.112 : 0.108), 0.066 - z.z), max(length(z.xy) - (Day == 4 ? 0.205 : 0.250), abs(z.z - 0.066 - 0.4 * z.y * z.y) - 0.009) * 0.8), 5);
    return d;
}

/// A dog, 0.62 m from its chest to its tail.
float2 dog(float3 p)
{
    float2 d = float2(9, 0); float g = Who.gait, f = Who.phase, up = 0.012 * g * sin(4 * PI * f);
    p.z -= up;
    float3 q = p; q.y *= 1.12;
    float body = smin(cone(q, float3(0.17, 0, 0.40), float3(-0.20, 0, 0.41), 0.105, 0.080), cone(q, float3(0.20, 0, 0.42), float3(0.33, 0, 0.56), 0.075, 0.058), 0.05);
    float3 h = p - float3(0.37, 0, 0.60 + 0.015 * sin(f * 9)); h.y += 0.03 * sin(f * 2.3);
    body = smin(body, cone(h, float3(-0.01, 0, 0.01), float3(0.05, 0, 0.0), 0.070, 0.055), 0.03);
    body = smin(body, cone(h, float3(0.06, 0, -0.015), float3(0.145, 0, -0.03), 0.040, 0.028), 0.02);
    nearer(d, length(h - float3(0.172, 0, -0.020)) - 0.015, 3);
    float3 e = h; e.y = abs(e.y);
    body = min(body, frac(Who.style * 5) < 0.5 ? cone(e, float3(-0.02, 0.045, 0.05), float3(-0.03, 0.058, 0.115), 0.028, 0.008) : cone(e, float3(-0.02, 0.060, 0.045), float3(-0.01, 0.085, -0.055), 0.022, 0.026));
    body = min(body, cone(p, float3(-0.27, 0, 0.44), float3(-0.40, 0.07 * sin(f * 11 + 3 * Who.phase), 0.60), 0.030, 0.014));
    [unroll] for (int k = 0; k < 4; k++)
    {
        float side = k & 1 ? -1 : 1, front = k < 2 ? 1 : 0, c = frac(f + (k == 1 || k == 2 ? 0.5 : 0));
        float x = c < 0.55 ? lerp(0.13, -0.13, c / 0.55) : lerp(-0.13, 0.13, smoothstep(0.55, 1, c)), z = c < 0.55 ? 0 : 0.07 * sin(PI * (c - 0.55) / 0.45);
        float3 a = float3(front ? 0.17 : -0.20, side * 0.062, 0.37), b = float3(a.x + x * g + (front ? 0 : -0.02), side * 0.060, 0.035 + z * g - up);
        float3 n = bent(a, b, 0.18, 0.18, float3(front ? -1 : 1, 0, 0));
        body = smin(body, min(cone(p, a, n, 0.050, 0.030), cone(p, n, b, 0.028, 0.021)), 0.02);
        body = min(body, cone(p, b, b + float3(0.03, 0, -0.01), 0.024, 0.022));
    }
    nearer(d, body, 0);
    nearer(d, length(float2(dot(p - float3(0.27, 0, 0.50), normalize(float3(0.13, 0, 0.14))), length(cross(p - float3(0.27, 0, 0.50), normalize(float3(0.13, 0, 0.14)))) - 0.068)) - 0.012, 4);
    return d;
}

/// The upper part of a duck that swims.
float2 duck(float3 p)
{
    float2 d = float2(9, 0);
    p.z -= 0.012 * sin(Who.phase * 6);
    float nod = 0.012 * sin(Who.phase * 5);
    float3 q = p; q.y *= 0.95; q.z *= 1.15;
    float body = smin(cone(q, float3(0.09, 0, 0.055), float3(-0.10, 0, 0.055), 0.095, 0.075), cone(q, float3(-0.12, 0, 0.075), float3(-0.23, 0, 0.135), 0.05, 0.012), 0.04);
    nearer(d, body, 0);
    nearer(d, smin(cone(p, float3(0.14, 0, 0.10), float3(0.165 + nod, 0, 0.21), 0.040, 0.033), length(p - float3(0.180 + nod, 0, 0.245)) - 0.046, 0.02), Who.style < 0.1 ? 11 : 0);
    nearer(d, rounded(p - float3(0.245 + nod, 0, 0.235), float3(0.036, 0.018, 0.008), 0.006), 12);
    return d;
}

float2 map(float3 p) { return Who.kind < 2.5 ? person(p) : Who.kind < 3.5 ? dog(p) : duck(p); }

/// Follows a ray to them, and in ice then the one that it throws back. How far, what it met, how near it came in pixels, and whether that was in the ice.
/// One loop for both, and one for all looks at the surface: each place that asks map() makes the program larger, and slower to start.
float4 follow(float3 from, float3 to, float start, float stop, float cone2, bool ice)
{
    float s = start, best = 9, at = start, what = 0; bool back = false;
    [loop] for (int k = 0; k < 64; k++)
    {
        Next = 9; float2 d = map(from + to * s);
        float q = d.x / (cone2 * s);
        if (q < best) { best = q; at = s; what = d.y; Beside = float2(Next.x - d.x, Next.y); }
        if (q < 0.25) break;
        s += d.x * 0.92;
        if (s > stop)
        {
            if (back || !ice || best < 1.35) break;
            back = true; from.z = -from.z; to.z = -to.z; s = start; stop += 0.2; best = 9;
        }
    }
    return float4(at, what, best, back ? 1 : 0);
}

static const float3 LampsAt[17] = { float3(-5.4, 52, 3.7), float3(-5.8, 63, 3.7), float3(3.2, 57.2, 3.7), float3(3.4, 69, 3.7), float3(22.2, 58.4, 3.7), float3(21.4, 68, 3.7), float3(-1, 79, 3.7), float3(5.2, 79.5, 3.7), float3(-3.8, 91, 3.9),
    float3(24.5, 49, 3.7), float3(-11.5, 57, 3.7), float3(5.2, 63.4, 2.1), float3(7.6, 68, 2.1), float3(20, 65.6, 2.1), float3(23.2, 62.6, 2.1), float3(-9.5, 62.2, 2.1), float3(0.5, 101, 4) };

/// Colours of coats, caps and bags.
float3 Coat(float u)
{
    // Bricks, shutters, plaster and timber: what the houses are painted with.
    static const float3 All2[9] = { float3(0.330, 0.066, 0.041), float3(0.045, 0.122, 0.064), float3(0.494, 0.259, 0.062), float3(0.619, 0.511, 0.339), float3(0.160, 0.074, 0.036), float3(0.089, 0.157, 0.251), float3(0.205, 0.055, 0.078), float3(0.263, 0.247, 0.227), float3(0.470, 0.125, 0.046) };
    return All2[(int)(u * 8.99)];
}

/// How somebody stands is worked out once for each of them and not for each pixel, and so is where the lamps are. Round: how far they reach from their middle.
struct Quad
{
    float4 at : SV_Position; nointerpolation uint who : WHO; nointerpolation float round : ROUND; nointerpolation float3 lamp : LAMP; nointerpolation float2 nod : NOD;
    nointerpolation float3 body[3] : BODY; nointerpolation float3 legs[8] : LEGS; nointerpolation float3 arms[6] : ARMS;
};
Quad Place(uint i : SV_VertexID, uint who : SV_InstanceID)
{
    dress();
    One o = Ones[who];
    Quad q = (Quad)0; q.who = who;
    int kind = (int)(o.kind + 0.5);
    float reach = kind == 3 ? 0.62 : 0.75;
    [branch] if (kind < 3)
    {
        Who = o; Child = o.size < 0.8 ? 1 : 0; clothes(kind);
        stand(); drape();
        q.body[0] = Pelvis; q.body[1] = Chest; q.body[2] = Head; q.nod = Nod;
        reach = 0.30;
        [unroll] for (int m = 0; m < 2; m++)
        {
            q.legs[m] = Hip[m]; q.legs[2 + m] = Knee[m]; q.legs[4 + m] = Foot[m]; q.legs[6 + m] = Toe[m];
            q.arms[m] = Shoulder[m]; q.arms[2 + m] = Elbow[m]; q.arms[4 + m] = Hand[m];
            reach = max(reach, max(max(length(Toe[m].xy) + 0.12, length(Foot[m].xy) + 0.16), max(length(Hand[m].xy) + (m == 1 && kind == 0 ? 0.19 : 0.11), length(Elbow[m].xy) + 0.09)));
        }
        reach = max(max(reach, HemWide * (1 + Falls2.z) + 0.05 + length(Falls2.xy)), length(Head.xy) + (kind == 0 && Day == 7 ? 0.34 : 0.29));
    }
    q.round = reach;
    [branch] if (kind < 4 || kind == 5)
    {
        float3 lamp = 0, here = o.at + float3(0, 0, 1) * o.size; float all = 1e-4;
        [loop] for (int l = 0; l < 17; l++) { float3 d = LampsAt[l] - here; float w = dot(d, d), k2 = 1 / (w * w + 2); lamp += d / sqrt(w) * k2; all += k2; }
        q.lamp = lamp / all;
    }
    float3 b = kind == 3 ? float3(0.62, 0.62, 0.85) * o.size : kind == 4 ? float3(5, 5, 9) : kind == 5 ? float3(0.75, 0.75, 0.6) : kind == 6 ? float3(1.2, 1.2, 1.0) : float3(reach, reach, 2.0) * o.size;
    float low = kind == 2 ? -b.z : kind == 4 ? -5 : kind == 5 ? -0.5 : kind == 6 ? -1 : -0.12;
    float2 from = 9, to = -9;
    [unroll] for (int k = 0; k < 8; k++)
    {
        float3 s = seenAt(o.at + float3(k & 1 ? b.x : -b.x, k & 2 ? b.y : -b.y, k & 4 ? b.z : low));
        from = min(from, s.xy); to = max(to, s.xy);
    }
    if (kind < 4)
    {
        // Their shadow on the ground.
        float3 sun, tone; float fill; sunny(sun, tone, fill);
        float3 s = seenAt(o.at - float3(sun.xy / max(sun.z, 0.3), 0) * 1.8 * o.size);
        from = min(from, s.xy - 0.012); to = max(to, s.xy + 0.012);
    }
    float2 way = moved(length(o.at - EyeAt), swayed(Time.x));
    float2 a = unframed(from - way) - 2 * Size.zw, z = unframed(to - way) + 2 * Size.zw;
    static const float2 Corners[6] = { float2(0, 0), float2(1, 0), float2(0, 1), float2(0, 1), float2(1, 0), float2(1, 1) };
    float2 uv = lerp(a, z, Corners[i]);
    if (z.x < 0 || a.x > 1 || o.solid <= 0) uv = -1;
    q.at = float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);
    return q;
}

/// The rope of the cable car and one of its cabins.
float4 cabin(One o, float2 at, float px, float3 around)
{
    static const float3 A = float3(75, 260, 23), B = float3(481, 1200, 156); // As in TownLife.cs.
    float away = length(o.at - EyeAt), dot2 = px * away * View; // A pixel in metres there.
    float3 c = seenAt(o.at); float2 q = (at - c.xy) * c.z * View; q.y = -q.y;
    q = mul(turn(0.035 * sin(o.phase * 0.9)), q - float2(0, 4)) + float2(0, 4);
    float shell = box(q - float2(0, -0.9), float2(1.35, 0.95)) - 0.35, k = inside(shell, dot2);
    float hanger = min(seg(q, float2(0, 0.3), float2(0, 4.0)) - 0.10, box(q - float2(0, 4), float2(0.7, 0.10)));
    float glass = inside(max(abs(q.y + 0.55) - 0.55, max(abs(q.x) - 1.35, 0.07 - abs(abs(q.x) - 0.5))), dot2);
    float3 sun, tone; float fill; sunny(sun, tone, fill);
    float3 sky = lerp(Low, Top, 0.4) * fill;
    float3 paint = (o.style < 0.5 ? float3(0.50, 0.03, 0.02) : float3(0.62, 0.40, 0.05)) * (sky * 1.2 + tone * 0.8 * saturate(0.5 - 0.5 * sun.y));
    float people = smoothstep(0.02, -0.05, min(length((q - float2(-0.7, -0.75)) * float2(1, 0.8)) - 0.28, length((q - float2(0.35, -0.7)) * float2(1, 0.8)) - 0.30));
    float3 lit = Light ? sky * 0.6 : float3(1.5, 0.78, 0.28) * (1 - 0.6 * people);
    float3 col = lerp(paint, lit, glass);
    float cover = max(k, inside(hanger, dot2));
    if (k < 0.5) col = lerp(0.03 * sky, col, k);
    // Its light in the snowy air.
    return float4(col * cover + (Light ? 0 : float3(1.0, 0.5, 0.16) * 0.085 * exp(-length(q + float2(0, 0.6)) * 0.55)), cover);
}

float4 Thing(Quad v) : SV_Target
{
    dress();
    One o = Ones[v.who]; Who = o;
    int kind = (int)(o.kind + 0.5);
    float t = Time.x, clear = Time.w, px;
    float2 uv0 = v.at.xy * Size.zw, p = framed(uv0, px), sway = swayed(t);
    float middle = length(o.at - EyeAt);
    float2 at = p + moved(middle, sway);
    // What the picture has here, and how far away that is.
    float2 there = p;
    [unroll] for (int k = 0; k < 3; k++) there = p + sway * (WarmLit.SampleLevel(Clamp, spot(there), 0).a - 0.45);
    float2 uv = spot(there);
    float near = WarmLit.SampleLevel(Clamp, uv, 0).a, some = SkyLit.SampleLevel(Clamp, uv, 0).a;
    float metres = some > 0.5 ? 36 / max(near, 1e-3) : 9000;
    float3 around = light(Glowing.SampleLevel(Clamp, uv, 0).rgb) * Lamps + light(Shining.SampleLevel(Clamp, uv, 0).rgb).x * Tone[0] * (Fires ? 0 : 1);

    [branch] if (kind == 4)
    {
        float4 c = cabin(o, at, px, around);
        c *= smoothstep(0.76, 0.84, metres / middle) * o.solid;
        float haze = 0.42 * smoothstep(200, 1200, middle);
        c.rgb = lerp(c.rgb, Low * c.a, haze) + around * 0.21 * c.a;
        [branch] if (max(c.a, c.r) < 0.004) discard;
        float3 on = taken(c.rgb / max(c.a, 0.02), uv0, v.at.xy, clear).rgb;
        return c.a > 0.02 ? float4(on * c.a, c.a) : float4(taken(c.rgb, uv0, v.at.xy, clear).rgb, 0);
    }
    [branch] if (kind == 6)
    {
        float3 c = seenAt(o.at); float2 q = (at - c.xy) * c.z * View; q.y = -q.y; if (abs(o.heading) > 1) q.x = -q.x;
        // Seen from the side and a bit from below: both wings go up and down, and glide now and then.
        float beat = sin(o.phase * 2 * PI) * smoothstep(-0.7, 0.1, sin(o.phase * 0.61 + v.who)), dot2 = px * middle * View;
        float wing = 9;
        [unroll] for (int s = 0; s < 2; s++) { float2 tip = float2(-0.16 - 0.12 * s, 0.62 * beat + 0.12 - 0.10 * s), arm = float2(0.05, 0.34 * beat + 0.10); wing = min(wing, min(seg(q, float2(0.02, 0.03), arm) - 0.075, seg(q, arm, tip) - 0.045)); }
        float d = min(wing, min(seg(q, float2(-0.30, 0), float2(0.26, 0.03)) - 0.065, seg(q, float2(0.26, 0.04), float2(0.42, 0.05)) - 0.03));
        float a = inside(d, dot2) * smoothstep(-6, 0, metres - middle);
        [branch] if (a < 0.004) discard;
        return float4(taken(lerp(o.coat * 2, Low, 0.35), uv0, v.at.xy, clear).rgb * a, a);
    }

    Child = kind != 3 && o.size < 0.8 ? 1 : 0;
    clothes(kind);
    // Nothing of it shows where something stands nearer. What the ice throws back does: it is seen where the ice is nearer.
    [branch] if (kind != 2 && metres < middle - 3.2) discard;
    float3 to = lookAt(at), sun, tone; float fill; sunny(sun, tone, fill);
    if (kind < 3)
    {
        Pelvis = v.body[0]; Chest = v.body[1]; Head = v.body[2]; Nod = v.nod;
        [unroll] for (int m = 0; m < 2; m++) { Hip[m] = v.legs[m]; Knee[m] = v.legs[2 + m]; Foot[m] = v.legs[4 + m]; Toe[m] = v.legs[6 + m]; Shoulder[m] = v.arms[m]; Elbow[m] = v.arms[2 + m]; Hand[m] = v.arms[4 + m]; }
        drape();
    }
    // To where they are: ahead of them is x, and one is as tall as they are.
    float2 h; sincos(o.heading, h.x, h.y);
    float3 e = (EyeAt - o.at) / o.size, r = to;
    e.xy = float2(e.x * h.y + e.y * h.x, e.y * h.y - e.x * h.x); r.xy = float2(r.x * h.y + r.y * h.x, r.y * h.y - r.x * h.x);
    float cone2 = px * View * 1.0;
    // The ray crosses a post around them that is as thick as they reach, or it never comes near.
    float flat = length(r.xy), mid = -dot(e.xy, r.xy) / (flat * flat), aside = abs(e.x * r.y - e.y * r.x) / flat, wide1 = v.round + cone2 * mid;
    float4 hit = float4(mid, 0, 9, 0);
    [branch] if (aside < wide1)
    {
        float half1 = sqrt(wide1 * wide1 - aside * aside) / flat, start = mid - half1, stop = mid + half1;
        // And only between its top and the ground.
        float top = kind < 3 ? 2.02 : 0.95, falls = min(r.z, -1e-4);
        if (kind != 2) stop = min(stop, (-0.12 - e.z) / falls);
        start = max(start, (top - e.z) / falls);
        [branch] if (start < stop) hit = follow(e, r, start, stop, cone2, kind == 2);
    }
    bool mirrored = hit.w > 0.5;
    float s = hit.x, cover = saturate((1.35 - hit.z) / 1.1), cast = mirrored ? cover : 0; // The last bit of an edge.
    float3 from = mirrored ? float3(e.xy, -e.z) : e, way = mirrored ? float3(r.xy, -r.z) : r;
    if (mirrored) cover = 0;

    // The ground around their feet: shadows on it, and in ice the skater upside down.
    float floor2 = -e.z / min(r.z, -1e-4); float3 g = e + r * floor2;
    float shade = 0;
    float3 ls = float3(sun.x * h.y + sun.y * h.x, sun.y * h.y - sun.x * h.x, sun.z);
    float3 wide = kind == 3 ? float3(0.34, 0.10, 0.5) : float3(0.16, 0.17, 1.6);
    if (kind != 5)
    {
        shade = 0.55 * exp(-dot(g.xy / (wide.xy * 1.35), g.xy / (wide.xy * 1.35)));
        float2 l = -ls.xy / max(ls.z, 0.3) * wide.z, a = g.xy, n = l * saturate(dot(a, l) / dot(l, l));
        float len = length(n) / max(length(l), 1e-3);
        shade = max(shade, (Light ? 0.62 : 0.26) * smoothstep(1.35, 0.25, length(a - n) / (0.17 + 0.05 * len)) * (1 - 0.55 * len));
    }
    float away = mirrored || cover <= 0 ? floor2 * o.size : s * o.size;
    // Whoever sells stands behind the counter.
    float front = smoothstep(-1.5, -0.8, metres - away) * o.solid;
    if (kind == 1 && o.gait > 0.5) front *= smoothstep(-0.5, 0.5, ((e + r * s).z - 1.0) / (cone2 * s));
    [branch] if (front <= 0) discard;
    [branch] if (cover <= 0 && cast <= 0)
    {
        float a = saturate(shade) * front * (kind == 5 ? 0 : 1) * smoothstep(3.0, 1.0, abs(metres - away));
        [branch] if (a < 0.004) discard;
        return float4(0, 0, 0, a);
    }

    // ---- What it looks like there ----
    float3 at3 = from + way * s;
    static const float2 K = float2(1, -1);
    float eps = max(0.004, cone2 * s * 0.7);
    float3 n = 0; float open = 1;
    [loop] for (int f = 0; f < 5; f++)
    {
        float3 k3 = f == 0 ? K.xyy : f == 1 ? K.yyx : f == 2 ? K.yxy : K.xxx;
        if (f == 4) n = normalize(n);
        float d = map(at3 + (f == 4 ? n * 0.10 : k3 * eps)).x;
        if (f == 4) open = saturate(0.35 + 0.65 * d / 0.10); else n += k3 * d; // Folds and creases are darker.
    }
    // Where two things meet, a pixel has some of both.
    float3 colour = 0; float both = Beside.y != hit.y && !mirrored ? 0.5 * saturate(1 - Beside.x / (cone2 * s * 0.8)) : 0; int m = 0;
    [loop] for (int w = both > 0.03 ? 1 : 0; w >= 0; w--)
    {
    float3 paint = o.coat; m = (int)((w ? Beside.y : hit.y) + 0.5);
    float3 second = Coat(own(7)), skin = lerp(float3(0.80, 0.50, 0.36), float3(0.20, 0.105, 0.066), pow(own(8), 2.6));
    if (kind == 3) { paint = lerp(paint, dot(paint, 0.333), 0.2) * (0.62 + 0.38 * noise(at3 * 9 + o.style * 40) + 0.38 * noise(at3 * 45)) * lerp(1.25, 0.8, smoothstep(0.25, 0.50, at3.z)); if (m == 4) paint = float3(0.42, 0.05, 0.035); if (m == 3) paint = 0.012; }
    else if (kind < 3)
    {
        static const float3 Trousers[4] = { float3(0.060, 0.058, 0.066), float3(0.050, 0.070, 0.110), float3(0.120, 0.070, 0.042), float3(0.130, 0.115, 0.090) };
        static const float3 Fur = float3(0.60, 0.54, 0.45), Linen = float3(0.66, 0.60, 0.49), Leather = float3(0.155, 0.075, 0.034);
        float fine = smoothstep(0.022, 0.010, cone2 * s); // Far away nobody sees a stitch.
        float3 z = at3 - Head; z.xy = float2(z.x * Nod.y + z.y * Nod.x, z.y * Nod.y - z.x * Nod.x); z /= 1 + 0.20 * Child;
        if (m == 0)
        {
            bool front2 = at3.x > Pelvis.x + 0.03; float to2 = lerp(Pelvis.y, Chest.y, saturate((at3.z - Pelvis.z) / 0.4)), y = abs(at3.y - to2);
            float up = at3.z - Hem;
            // Woven at the hem and at the cuffs, a belt, and buttons.
            if (Wear == 0 || Wear == 3) { if (own(3) < 0.45) paint = lerp(paint, Fur, smoothstep(0.062, 0.050, up)); else paint *= 1 - 0.35 * smoothstep(0.045, 0.035, up); }
            if (Wear == 2 || Wear == 5) { paint = lerp(paint, second, smoothstep(0.018, 0.010, abs(up - 0.075))); if (Wear == 2) paint = at3.z < Waist ? paint * 0.80 : paint; }
            if (Wear == 5 && at3.z < Waist && front2) paint = lerp(paint, Linen, smoothstep(0.012, 0, y - lerp(0.075, 0.135, saturate((Waist - at3.z) / 0.5))) * smoothstep(0.10, 0.12, up));
            if (Wear == 5 && at3.z > Waist) paint = front2 && y < 0.035 ? Linen : paint * 0.55;
            if (Wear == 4 && front2 && y < 0.030) paint = Linen;
            if (Wear < 2 && at3.x > Pelvis.x) { paint *= 1 - 0.40 * smoothstep(0.012, 0.004, y) * fine; paint = lerp(paint, Leather, smoothstep(0.024, 0.016, length(float2(y - 0.030, frac(at3.z * 7.5) / 7.5 - 0.066))) * fine); }
            if ((Wear == 0 && own(9) < 0.5) || Wear == 2 || Wear == 5) paint = lerp(paint, Leather, smoothstep(0.024, 0.017, abs(at3.z - Waist + 0.01)));
            if (kind == 1 && o.gait > 0.5 && front2) paint = lerp(paint, Linen, smoothstep(0.125, 0.115, y) * step(at3.z, 1.13)); // Who sells wears an apron.
            // Cuffs.
            int nearest = length(at3 - Hand[0]) < length(at3 - Hand[1]) ? 0 : 1;
            if (Wear < 3 && length(at3 - Hand[nearest]) < 0.080 && cone(at3, Elbow[nearest], Hand[nearest], 0.060, 0.056) < 0.006) paint = own(3) < 0.45 && Wear == 0 ? Fur : paint * 0.65;
        }
        else if (m == 1) paint = Trousers[(int)(own(10) * 3.99)]; else if (m == 3) paint = float3(0.072, 0.040, 0.024) * (0.7 + 0.8 * own(11));
        else if (m == 2)
        {
            // Rosy cheeks, and eyes for those who come close.
            paint = skin * lerp(1, float3(1.12, 0.78, 0.74), 0.75 * smoothstep(0.050, 0.015, length(float2(abs(z.y) - 0.066, z.z + 0.030))) * step(0, z.x));
            paint *= lerp(1, 0.12, smoothstep(0.019, 0.011, length(float2(abs(z.y) - 0.046, (z.z - 0.010) * 0.8))) * step(0.05, z.x) * fine);
        }
        else if (m == 4) { paint = second; paint = lerp(paint, Wear == 2 ? o.coat * 0.7 : Linen, 0.75 * smoothstep(0.35, 0.50, abs(frac((at3.z + 0.35 * abs(at3.y)) * 9) - 0.5) * 1.6 - 0.12) * step(0.4, own(12)) * fine); }
        else if (m == 5)
        {
            paint = Day == 7 ? 0.020 : Day == 4 ? float3(0.045, 0.190, 0.070) : Cold > 0.5 ? Coat(own(13)) * (own(2) < 0.5 || Child > 0.5 ? 1 : 0.55) : own(4) < 0.6 ? float3(0.56, 0.42, 0.21) : float3(0.11, 0.15, 0.085);
            if (own(1) <= 0.62 && (Cold < 0.5 || own(2) >= 0.5) && Child < 0.5) paint = lerp(paint, second * 0.8, smoothstep(0.022, 0.016, abs(z.z - 0.112)) * step(length(z.xy), 0.150));
            else paint = lerp(paint, second, 0.7 * smoothstep(0.020, 0.010, abs(z.z - 0.115)) * step(0.5, own(12)));
        }
        else if (m == 6) paint = lerp(float3(0.085, 0.048, 0.028), own(14) < 0.22 ? float3(0.42, 0.40, 0.37) : float3(0.36, 0.20, 0.080), pow(own(9), 1.7));
        else if (m == 7) paint = kind == 2 && at3.z < 0.2 ? 0.42 : Fur; else if (m == 8) paint = float3(0.30, 0.165, 0.070) * (0.70 + 0.45 * step(0.5, frac(at3.z * 26))); else if (m == 9) paint = Linen; else if (m == 10) paint = float3(0.40, 0.030, 0.024); else if (m == 14) paint = Leather;
        // Wool is never of one colour, and what is knitted has rows.
        if (m != 2) paint = lerp(dot(paint, float3(0.3, 0.5, 0.2)), paint, 0.82) * 0.88; // Worn, and dyed with plants.
        if (m != 2 && m != 3) paint *= 0.74 + 0.52 * noise(at3 * float3(26, 26, 17) + o.style * 90);
        if (m == 5 || m == 4 || m == 6) paint *= 1 - 0.16 * fine * (0.5 + 0.5 * sin(at3.z * 118 + 1.5 * sin(at3.y * 60)));
    }
    else if (m == 11) paint = float3(0.015, 0.11, 0.050); else if (m == 12) paint = float3(0.62, 0.34, 0.03);
    colour += paint * (w ? both : 1 - both);
    }
    float3 paint = colour;

    // The light of the town at their feet was worked out with it. Snow gives nearly all of it back, grass and stones only some.
    float3 foot = 0; float count = 1e-3;
    [unroll] for (int a = 0; a < 5; a++)
    {
        // Ice throws back a lamp here and a bulb there, and whoever skates across would change colour all the time: they get the light of the shore.
        float3 there2 = kind == 2 ? float3(o.at.x * 0.6 + 5 + (a - 2) * 2.0, a & 1 ? 56.4 : 44.6, 0.1) : o.at + float3((a - 2) * 0.35, a & 1 ? 0.5 : -0.5, 0);
        float2 f = spot(seenAt(there2).xy);
        float4 w = WarmLit.SampleLevel(Clamp, f, 0); float ok = smoothstep(4, 1.5, abs(36 / max(w.a, 1e-3) - length(there2 - EyeAt)));
        float4 b = BulbLit.SampleLevel(Clamp, f, 0); b = float4(light(b.rgb), light1(b.a));
        foot += ok * (light(w.rgb) * Lamps + (b.w * Tone[3] + (Fires ? 0 : b.x * Tone[0] + b.y * Tone[1] + b.z * Tone[2])) * lerp(1, Lamps, 0.6)); count += ok;
    }
    bool snowy = Air == 0;
    foot = foot / count * (snowy ? 1.15 : 5.0); foot = lerp(dot(foot, float3(0.3, 0.5, 0.2)), foot, 0.72); // From all sides it is whiter than where one lamp shines.
    float3 lamp = v.lamp; lamp.xy = float2(lamp.x * h.y + lamp.y * h.x, lamp.y * h.y - lamp.x * h.x);
    float3 day = SkyLit.SampleLevel(Clamp, spot(seenAt(o.at + float3(0, -0.4, 0)).xy), 0).rgb;
    float3 sky = lerp(lerp(Low, Top, 0.45), Low * (snowy ? 0.85 : 0.35), 0.5 - 0.5 * n.z) * fill;
    // How much sun gets to where they stand.
    float3 ground2 = light(day), dark = lerp(Low, Top, 0.4) * fill * (snowy ? 0.8 : 0.12);
    float sunlit = smoothstep(0.1, 0.8, (dot(ground2, 0.333) - dot(dark, 0.333)) / max(dot(tone, 0.333) * sun.z * (snowy ? 0.8 : 0.12), 1e-4));
    float3 c = paint * (sky * open + tone * saturate(dot(n, ls) * 0.85 + 0.15) * lerp(0.25, 1, sunlit) * lerp(0.6, 1, open) + foot * (0.50 + 1.7 * saturate(dot(n, lamp) * 0.7 + 0.3) + 0.35 * saturate(-n.z)) * lerp(0.45, 1, open));
    // Wool and fur are bright at their edges, against the light.
    float rim = 0.16 * pow(saturate(1 + dot(n, way)), 2);
    c += paint * rim * (sky * 0.9 + foot * 0.8 + tone * 0.5 * saturate(dot(way, ls)));
    float a2 = (mirrored ? cast * 0.42 * smoothstep(0.35, 0.6, Marks.SampleLevel(Clamp, uv, 0).g) * (0.7 + 0.3 * noise(p * float2(300, 90))) : cover) * front;
    [branch] if (a2 < 0.004) discard;
    // The breath of somebody in the cold.
    c += around * 0.21;
    float3 flash = 0;
    c = between(c, p, middle, t, px, around, flash);
    return float4(taken(c, uv0, v.at.xy, clear).rgb * a2, a2);
}
