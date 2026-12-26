// The town of Holiday town. How light falls on it was worked out ahead of time, see tools/HolidayTown: from the sky, from windows and lanterns, and from four
// groups of bulbs. Here it comes together again, and everything that moves is drawn: sky, moon, clouds, mist, smoke, twinkling lights and snow.
Texture2D<float4> SkyLit : register(t1);  // Light of the sky, and 0 where nothing but sky is.
Texture2D<float4> WarmLit : register(t2); // Light of windows and lanterns, and how near it is: 36 through its distance in metres.
Texture2D<float4> BulbLit : register(t3); // How much comes from each group of bulbs.
Texture2D<float4> Marks : register(t4);   // Snow, water, and what the wind moves.
Texture2D<float4> Glowing : register(t5); // What a lens spreads around windows and lanterns,
Texture2D<float4> Shining : register(t6); // and around the first three groups.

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
static const float2 MoonAt = float2(0.137, 0.080);

float3 light(float3 e) { return (exp2(e * 9.00282) - 1) / 64; } // log2(1 + 64 * 8), as in finish.py.
float light1(float e) { return (exp2(e * 9.00282) - 1) / 64; }

/// From where a point is, as place() says it, to the pictures.
float2 spot(float2 p) { return float2(p.x / Wide + 0.5, p.y); }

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
    return saturate(s * 0.62);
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

float4 Show(Point v) : SV_Target
{
    dress();
    float t = Time.x, clear = Time.w;
    // A page that is wider than the pictures loses some above and below.
    float shape = Size.x * Size.w, px = Size.w, zoom = max(1, shape / Wide);
    float2 p = float2((v.uv.x - 0.5) * shape, v.uv.y);
    if (zoom > 1) { p = float2(p.x / zoom, 0.37 + (p.y - 0.37) / zoom); px /= zoom; }
    // The camera breathes: what is near moves more than what is far. A little closer, so that no edge shows.
    p = (p - float2(0, 0.42)) * 0.985 + float2(0, 0.42);
    float2 sway = float2(sin(t * 0.090) + 0.35 * sin(t * 0.213), 0.40 * sin(t * 0.127 + 1)) * 0.0052;
    float2 at = p;
    [unroll] for (int k = 0; k < 3; k++) at = p + sway * (WarmLit.SampleLevel(Clamp, spot(at), 0).a - 0.45);
    float2 uv = spot(at);
    // Wind goes through the trees in gusts.
    float3 marks = Marks.SampleLevel(Clamp, uv, 0).rgb;
    float mark = marks.b;
    float gust = noise(float2(p.x * 1.7 - t * 0.35, t * 0.10)) * (0.6 + Wind.w);
    float near = WarmLit.SampleLevel(Clamp, uv, 0).a;
    uv += mark * gust * near * float2(sin(t * 1.35 + p.x * 23 + p.y * 9), 0.45 * sin(t * 1.1 + p.x * 31)) * 0.00105;

    // Open water is never still.
    if (Wet && marks.g > 0.3) uv += marks.g * float2(sin(p.y * 420 + t * 1.3 + 5 * noise(float2(p.x * 14, p.y * 60 + t * 0.3))), 0.6 * sin(p.y * 610 - t * 1.7 + p.x * 40)) * 0.0011;

    float4 s = SkyLit.SampleLevel(Clamp, uv, 0), w = WarmLit.SampleLevel(Clamp, uv, 0), b = BulbLit.SampleLevel(Clamp, uv, 0);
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

    // ---- As a camera sees it ----
    float2 o = v.uv - 0.5;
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
    float n = frac(52.9829189 * frac(dot(v.at.xy, float2(0.06711056, 0.00583715))));
    return float4(saturate(c + (n - 0.5) / 255), 1);
}
