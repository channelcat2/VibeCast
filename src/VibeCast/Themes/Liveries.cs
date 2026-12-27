using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;
using Plane = VibeCast.Core.Plane;

namespace VibeCast;

/// <summary>What an airline paints on the tail. The numbers are those of sign1 in planes.hlsl.</summary>
internal enum Sign { Plain, Bands, Disc, Ring, Peak, Lines, Flag, Dots, Cross, Star, Fade, Feather, Fields, Stripes, Rays }
/// <summary>What it paints on the hull besides: the colour of the tail that runs down, lines, rings or a nose of another colour.</summary>
internal enum Hull { Plain, Sweep, Edge, Lines, Colours, Rings, Nose, Wave, Front }

/// <summary>
/// How airlines paint their aircraft: their colours, where these are, and their name in plain letters.
/// The best-known tails are drawn in <see cref="PlaneSkins"/>. All others have simple shapes in the same colours, which come from planes.hlsl.
/// </summary>
/// <param name="Codes">The first three letters of the callsigns, for all that fly in these colours.</param>
/// <param name="Title">The name on the hull.</param>
internal sealed record Livery(string Codes, string Title, uint Tail, Sign Sign = Sign.Plain, uint Tail2 = 0xFFFFFF, uint Tail3 = 0xFFFFFF, float K = 0)
{
    public uint Body { get; init; } = 0xFAFBFC;
    public Hull Hull { get; init; }
    /// <summary>Where on the hull the colour of the tail begins. -1 is the tail and 1 the nose.</summary>
    public float At { get; init; } = -0.50f;
    public uint Belly { get; init; } = 0xE9ECEF;
    /// <summary>Up to where the hull has the colour of the belly: -1 is its lowest line, 0 its middle.</summary>
    public float Waist { get; init; } = -2;
    public uint? Engine { get; init; }
    public uint? Tip { get; init; }
    public uint? Ink { get; init; }
    /// <summary>The name goes across the windows in large letters, and not along above them. Only for those without a <see cref="Place"/>.</summary>
    public bool Big { get; init; }
    /// <summary>Where the name is, measured on photos. All of it for half the height of the hull, so it fits each type.</summary>
    public NamePlace? Place { get; init; }
    /// <summary>The colour of the letters behind <see cref="Split"/>, which is how much of the name comes before it.</summary>
    public uint? Ink2 { get; init; }
    public float Split { get; init; } = 2;
    /// <summary>It carries freight and has no windows.</summary>
    public bool Freight { get; init; }
    /// <summary>b for bold, m for half bold, l for light, i for leaning, s for letters with feet, t for wide ones.</summary>
    public string Font { get; init; } = "b";
    /// <summary>Its number is below the windows, and not above them.</summary>
    public bool Under { get; init; }
    /// <summary>Its engines are painted like its hull, with the colour of the belly below and a line over it.</summary>
    public bool TwoTone { get; init; }
    /// <summary>On those with an engine in the fin its name is on that engine, which has the colour of the fin, and not on the fin.</summary>
    public bool TailEngine { get; init; }
}

/// <summary>The name on the hull: how far it begins behind the first door, how high its middle is over that of the hull, or with 10 more over that of the windows, how high its capitals are, and how long it is.</summary>
internal sealed record NamePlace(float Gap, float Middle, float Capitals, float Length = 0, Emblem Emblem = Emblem.None);
/// <summary>What stands beside the name: the red triangle of Delta, or the eagle of American, which always is on the side of the nose.</summary>
internal enum Emblem { None, Triangle, Eagle, Harp, Latam, Bird }

internal static class Liveries
{
    /// <summary>How many the graphics card has room for, the same as in planes.hlsl.</summary>
    public const int Most = 192;
    public const int NameWidth = 1024, NameHeight = 48;

    /// <summary>Those nobody knows the airline of get one of the last ones: airlines, private ones, military ones, helicopters and gliders.</summary>
    private const int Neutral = 6, Private = 6;

    public static readonly Livery[] All =
    [
        // ---- North America ----
        new("AAL", "American", 0xB3202C, Sign.Bands, 0xF4F6F8, 0x14558F, 4.5f) { Body = 0xB3BCC3, Belly = 0xA9B2B9, Waist = -0.75f, Ink = 0x3A4850, Big = true, Engine = 0xB3BCC3, Tip = 0xB3BCC3, Place = new(1.32f, 10.02f, 0.62f, 4.5f, Emblem.Eagle), Font = "t", Under = true },
        new("ENY,JIA,PDT", "American Eagle", 0xB3202C, Sign.Bands, 0xF4F6F8, 0x14558F, 4.5f) { Body = 0xB3BCC3, Belly = 0xA9B2B9, Waist = -0.75f, Ink = 0x3A4850, Engine = 0xB3BCC3, Tip = 0xB3BCC3, Place = new(0.95f, 9.76f, 0.47f, 3.7f, Emblem.Eagle), Font = "t", Under = true },
        new("DAL", "DELTA", 0x0B2A5B, Sign.Peak, 0xE01933, 0x991933) { Belly = 0x0B2A5B, Waist = -0.72f, Engine = 0x0B2A5B, Ink = 0x0B2A5B, Tip = 0x0B2A5B, Big = true, Place = new(0.90f, 0.57f, 0.33f, 2.5f, Emblem.Triangle) },
        new("EDV", "DELTA", 0x0B2A5B, Sign.Peak, 0xE01933, 0x991933) { Belly = 0x0B2A5B, Waist = -0.72f, Engine = 0x0B2A5B, Ink = 0x0B2A5B, Place = new(0.95f, 0.60f, 0.38f, 1.9f, Emblem.Triangle) },
        new("UAL", "UNITED", 0x0033A0, Sign.Fade, 0x1565C8, 0x69B3E7) { Hull = Hull.Edge, Belly = 0xB8C4D2, Waist = -0.30f, Engine = 0x0033A0, Ink = 0x0033A0, Tip = 0x0033A0, Big = true, Place = new(0.88f, 0.45f, 0.58f, 5.2f) },
        new("SWA", "Southwest", 0x304CB2, Sign.Lines, 0xD5152E, 0xFFBF27, 0.22f) { Body = 0x304CB2, Belly = 0x304CB2, Engine = 0x304CB2, Tip = 0xFFBF27, Ink = 0xFFFFFF, Big = true, Place = new(0.35f, 0.55f, 0.66f, 5.4f) },
        new("ASA,QXE", "Alaska", 0x01284F, Sign.Lines, 0x2B9CC0, 0xB5D334, 0.12f) { Engine = 0xF4F6F8, Tip = 0xF4F6F8, Ink = 0x01426A, Big = true, Font = "bi", Place = new(0.20f, 0.15f, 0.92f, 4.2f) },
        new("HAL", "HAWAIIAN", 0x3B1B7A, Sign.Fade, 0xB01C82, 0xE5569E) { Ink = 0x3B1B7A, Engine = 0xF4F6F8, Tip = 0xF4F6F8, Big = true, Place = new(0.20f, 0.62f, 0.40f, 3.2f), Font = "bi" },
        new("JBU", "jetBlue", 0x003876, Sign.Fields, 0x1C6BC0, 0x5BB4E5, 6) { Body = 0x0A3BC4, Belly = 0x0A3BC4, Engine = 0x0A3BC4, Tip = 0xFF8A45, Ink = 0xFFFFFF, Big = true, Place = new(0.35f, 0.50f, 0.70f, 0f) },
        new("NKS", "spirit", 0xFFE600, Sign.Dots, 0x111111, 0x111111, 13) { Body = 0xFFE600, Belly = 0xFFE600, Engine = 0xFFE600, Ink = 0x111111, Tip = 0x111111, Big = true, Place = new(1.15f, 0.33f, 1.0f, 4.4f), Font = "bi" },
        new("FFT", "FRONTIER", 0x00573C, Sign.Fade, 0x0E8A56, 0x7FC98F) { Ink = 0x0B7A50, Engine = 0x00633F, Tip = 0x3FA9DE, Big = true, Place = new(0.50f, 0.35f, 0.92f, 5.3f) },
        new("AAY", "Allegiant", 0x0A4C96, Sign.Rays, 0xF9A01B, 0xFBC94A, 5) { Engine = 0x0A4C96, Ink = 0x0A4C96, Big = true, Place = new(0.15f, 0.28f, 0.75f, 3.5f) },
        new("SCX", "sun country", 0x0B2D52, Sign.Rays, 0xF47B20, 0xFDB827, 4) { Hull = Hull.Nose, Tail3 = 0xEE5122, At = 0.0f, Ink = 0xFFFFFF, Engine = 0xF47B20, Big = true, Place = new(0.25f, 0.45f, 0.68f, 5.3f) },
        new("MXY", "breeze", 0x1556C5, Sign.Lines, 0x5FC7F0, 0x9BE0FA, 0.10f) { Body = 0x5AA0F0, Belly = 0x5AA0F0, Ink = 0xFFFFFF, Engine = 0x1B3FA6, Big = true },
        new("VXP", "avelo", 0x4B1E87, Sign.Lines, 0xFFC72C, 0x00B2A9, 0.18f) { Ink = 0x4B1E87, Engine = 0x4B1E87, Big = true, Place = new(0.5f, 0.25f, 1.0f, 4.2f) },
        new("SKW", "SkyWest", 0x15396F, Sign.Lines, 0xC8202F, 0xB9C7D8, 0.20f) { Belly = 0xC7CED6, Waist = -0.40f, Ink = 0x15396F },
        new("RPA", "Republic Airways", 0x14395E, Sign.Stripes, 0x8FA6BD, 0xC8202F, 3) { Belly = 0xF4F6F8, Waist = -2f, Ink = 0x14395E, Hull = Hull.Sweep, At = -0.62f, Tail2 = 0xC8202F, Engine = 0x16284E, Place = new(0.4f, 0.6f, 0.45f, 3.9f), Font = "m" },
        new("ACA,JZA", "AIR CANADA", 0x16181A, Sign.Disc, 0xE0202B, 0xE0202B, 0.19f) { Belly = 0x16181A, Waist = -0.62f, Ink = 0x16181A, Engine = 0x16181A, Big = true, Place = new(0.20f, 0.65f, 0.42f, 4.3f) },
        new("ROU", "rouge", 0xB01027, Sign.Disc, 0xF7F7F7, 0xF7F7F7, 0.19f) { Hull = Hull.Sweep, Ink = 0xB01027, Engine = 0xB01027, Big = true },
        new("WJA", "WESTJET", 0x003C71, Sign.Lines, 0x00A7A0, 0x6FD3CE, 0.15f) { Ink = 0x003C71, Engine = 0xF4F6F8, Tip = 0x00A7A0, Big = true, Place = new(0.60f, 0.74f, 0.40f, 5.2f), Ink2 = 0x00A7A0, Split = 0.59f },
        new("POE", "porter", 0x13294B, Sign.Ring, 0xF4F6F8, 0xF4F6F8, 0.18f) { Ink = 0x13294B, Engine = 0xF4F6F8, Big = true },
        new("TSC", "air transat", 0x0084C9, Sign.Star, 0xF4F6F8, 0xF4F6F8, 0.42f) { Hull = Hull.Wave, At = -0.52f, Ink = 0x13365E, Engine = 0x0084C9, Big = true },
        new("AMX", "AEROMEXICO", 0x0B2343, Sign.Lines, 0xE1002A, 0xF4F6F8, 0.12f) { Hull = Hull.Sweep, Ink = 0x0B2343, Engine = 0x0B2343, Big = true, Place = new(0.25f, 0.73f, 0.33f, 3.35f) },
        new("VOI", "volaris", 0x2B2B33, Sign.Fields, 0xA3238E, 0x74C045, 8) { Ink = 0x2B2B33, Engine = 0x2B2B33, Tip = 0xA3238E, Big = true },
        new("VIV", "viva", 0x00853F, Sign.Lines, 0x7AC143, 0xF4F6F8, 0.15f) { Ink = 0x0FA84A, Engine = 0x0FA84A, Tip = 0x0FA84A, Big = true, Font = "bi" },

        // ---- Central and South America ----
        new("CMP", "CopaAirlines", 0x0B3C8C, Sign.Ring, 0xD9B46A, 0xF4F6F8, 0.19f) { Hull = Hull.Edge, Belly = 0xB8C4D2, Waist = -0.35f, Ink = 0x0B3C8C, Engine = 0xF4F6F8, Place = new(0.5f, 0.6f, 0.4f, 3.35f) },
        new("AVA", "avianca", 0xDA1A21, Sign.Feather, 0xF7F7F7, 0xF4A7A9) { Ink = 0xDA1A21, Engine = 0xDA1A21, Place = new(1.30f, 10.02f, 0.76f, 2.9f, Emblem.Bird) },
        new("LAN,TAM,LPE", "LATAM", 0x1B0088, Sign.Lines, 0xED1650, 0xF4F6F8, 0.16f) { Ink = 0x1B0088, Engine = 0xF4F6F8, Tip = 0x1B0088, Place = new(0.95f, 10.30f, 0.36f, 2.1f, Emblem.Latam) },
        new("GLO", "GOL", 0xFF6A13, Sign.Ring, 0xF7F7F7, 0xF7F7F7, 0.20f) { Ink = 0xF25A14, Engine = 0xF25A14, Tip = 0xF25A14, Big = true },
        new("AZU", "Azul", 0x0B2A6B, Sign.Fields, 0x17479E, 0x3FA9DC, 7) { Belly = 0x0B2A6B, Waist = -0.45f, Ink = 0x0B2A6B, Engine = 0x0B2A6B, Big = true },
        new("ARG", "Aerolíneas Argentinas", 0x7FB9E3, Sign.Feather, 0x14406F, 0xF4F6F8) { Ink = 0x0A4DA0, Engine = 0xF7F8F9, Tip = 0x2F95EE },

        // ---- Europe ----
        new("BAW,SHT,CFE", "BRITISH AIRWAYS", 0xC8202F, Sign.Flag, 0xF4F6F8, 0x14255B) { Belly = 0x14255B, Waist = -0.28f, Ink = 0x14255B, Engine = 0x14255B, Place = new(0.40f, 0.02f, 0.36f, 3.4f), Font = "s" },
        new("VIR", "virgin atlantic", 0xC1001F, Sign.Lines, 0xE3242B, 0x8C0018, 0.20f) { Body = 0xEDEFF1, Ink = 0x5B2A6E, Engine = 0xC1001F, Tip = 0xC1001F, Big = true, Place = new(0.50f, 0.35f, 0.85f, 4.5f), Font = "l" },
        new("EZY,EJU,EZS", "easyJet", 0xFF6600) { Hull = Hull.Front, Ink = 0xF7F8FA, Engine = 0xFF6600, Tip = 0xFF6600, Font = "bs", Place = new(0.22f, 10.31f, 0.42f, 2.63f) },
        new("EXS", "Jet2.com", 0xD0021B, Sign.Lines, 0xF4F6F8, 0xB9C2CA, 0.10f) { Body = 0xF6F7F8, Belly = 0xF6F7F8, Ink = 0xE8432E, Engine = 0x2A73DE, Tip = 0xFB9527, Big = true, Font = "bi", Place = new(0.5f, 0.3f, 0.7f, 3.6f) },
        new("TOM", "TUI", 0x0E2A66, Sign.Ring, 0xD40E14, 0xD40E14, 0.20f) { Hull = Hull.Wave, At = -0.45f, Tail2 = 0xF4F8FA, Body = 0x70CBF4, Belly = 0xF4F8FA, Waist = -0.45f, Ink = 0xD40E14, Engine = 0xF4F6F8, Big = true, Place = new(0.8f, 0.25f, 0.85f, 1.7f), Font = "h" },
        new("RYR,RUK", "RYANAIR", 0x0B2A6E, Sign.Feather, 0xF1C933, 0xF1C933) { Hull = Hull.Edge, Tail2 = 0xF2BC1B, Belly = 0x0B2A6E, Waist = -0.36f, Ink = 0x0D3480, Engine = 0xF4F6F8, Tip = 0x0B2A6E, TwoTone = true, Place = new(0.94f, 10.09f, 0.72f, 6.4f, Emblem.Harp) },
        new("WZZ,WMT,WUK", "W!ZZ", 0xE0108E, Sign.Lines, 0xD1007C, 0xF09BC8, 0.20f) { Ink = 0xE0168E, Engine = 0xE0108E, Tip = 0xE0108E, Big = true, Hull = Hull.Sweep, At = 0.0f, Tail2 = 0xE0108E, Tail3 = 0xE0108E, Place = new(0.9f, 0.15f, 0.9f, 2.9f) },
        new("AFR", "AIRFRANCE /", 0xF7F8F9, Sign.Stripes, 0x0B1B4D, 0xD5152E, 3.2f) { Ink = 0x0B1B4D, Engine = 0xF7F8F9, Tip = 0x0B1B4D, Big = true, Place = new(0.7f, 0.55f, 0.45f, 4.4f), Ink2 = 0xD5152E, Split = 0.93f },
        new("KLM,KLC", "KLM", 0xF7F8F9, Sign.Lines, 0x00A1DE, 0x003D7C, 0.02f) { Body = 0x18A0DC, Hull = Hull.Edge, Tail2 = 0x0B2C6B, Belly = 0xE4E8EC, Waist = -0.26f, Ink = 0xFFFFFF, Engine = 0x18A0DC, Tip = 0x18A0DC, Place = new(2.65f, 0.63f, 0.27f, 0.95f) },
        new("DLH,CLH", "Lufthansa", 0x05164D, Sign.Ring, 0xF4F6F8, 0xF4F6F8, 0.21f) { Hull = Hull.Sweep, At = -0.60f, Ink = 0x05164D, Engine = 0xF4F6F8, Place = new(0.30f, 0.67f, 0.44f, 2.8f) },
        new("GEC", "Lufthansa Cargo", 0x05164D, Sign.Ring, 0xF4F6F8, 0xF4F6F8, 0.21f) { Hull = Hull.Sweep, At = -0.60f, Ink = 0x05164D, Engine = 0xF4F6F8, Freight = true },
        new("SWR", "SWISS", 0xE2001A, Sign.Cross) { Ink = 0xE2001A, Engine = 0xF4F6F8, Big = true },
        new("AUA", "Austrian", 0xD81E05, Sign.Lines, 0xF7F7F7, 0xD81E05, 0.05f) { Ink = 0xD81E05, Engine = 0xF4F5F6, Belly = 0xBFC6CC, Waist = -0.60f, Big = true, Place = new(0.4f, 0.5f, 0.78f, 4.2f), Font = "bs" },
        new("EWG", "Eurowings", 0x8E1F51, Sign.Stripes, 0x00AFD7, 0xF4F6F8, 2.4f) { Ink = 0x7A0A35, Engine = 0xF7F8F9, Tip = 0x7A0A35, Big = true, Place = new(0.35f, 0.6f, 0.45f, 3.2f) },
        new("CFG", "condor", 0xFFB000, Sign.Bands, 0xF7F7F7, 0xFFB000, 5.5f) { Tail3 = 0xF7F7F7, Hull = Hull.Rings, Ink = 0x22262A, Engine = 0xF7F8F9, Big = true, Place = new(0.6f, 0.1f, 0.65f, 2.6f) },
        new("IBE,IBS", "IBERIA", 0xB3152A, Sign.Lines, 0xF6A800, 0xD7192D, 0.10f) { Body = 0xF1F2F3, Hull = Hull.Sweep, At = -0.55f, Ink = 0xB3152A, Engine = 0xF1F2F3, Big = true, Place = new(0.6f, 0.6f, 0.5f, 2.9f) },
        new("VLG", "vueling.com", 0xFFCC00, Sign.Dots, 0x55585C, 0x8B8F94, 9) { Ink = 0x5D6063, Engine = 0xF5B400, Tip = 0xF5B400, Big = true, Place = new(0.5f, 0.6f, 0.5f, 3.5f), Ink2 = 0xF5B400, Split = 0.66f },
        new("AEA", "AirEuropa", 0x0E2C8A, Sign.Lines, 0x2C7DE0, 0xE2231A, 0.18f) { Ink = 0x3C87E0, Engine = 0xF7F8F9, Big = true, Place = new(0.5f, 0.3f, 0.8f, 4.6f) },
        new("TAP", "TAP AIRPORTUGAL", 0x007A4D, Sign.Lines, 0xD5152E, 0xF4F6F8, 0.12f) { Ink = 0xD5152E, Engine = 0xF4F6F8, Tip = 0xF4F6F8, Ink2 = 0x1C1E22, Split = 0.23f, Place = new(0.3f, 0.58f, 0.45f, 4.6f) },
        new("ITY", "ITA AIRWAYS", 0x0B4DA2, Sign.Lines, 0x009A44, 0xF4F6F8, 0.10f) { Tail3 = 0xD5152E, Body = 0x1C62B9, Belly = 0x1C62B9, Ink = 0xFFFFFF, Engine = 0xF4F6F8, Tip = 0x1C62B9, Big = true, Place = new(0.6f, 0.55f, 0.5f, 4.0f) },
        new("SAS", "SAS", 0x0A1D8F) { Body = 0xF1EFEA, Ink = 0x9AA3AE, Engine = 0x0A1D8F, Tip = 0x0A1D8F, Big = true },
        new("NAX,NOZ,NSZ", "norwegian", 0xF4F6F8, Sign.Disc, 0xC4CCD4, 0xD81939, 0.21f) { Hull = Hull.Nose, At = 0.50f, Tail3 = 0xD81939, Ink = 0xF7F8F9, Engine = 0xF4F6F8, Tip = 0xD81939, Place = new(-0.1f, -0.38f, 0.28f, 1.7f) },
        new("FIN", "FINNAIR", 0xF7F8F9, Sign.Stripes, 0x0B1560, 0x0B1560, 1.6f) { Ink = 0x0B1560, Engine = 0xF7F8F9, Big = true },
        new("ICE", "ICELANDAIR", 0x0A1E78, Sign.Lines, 0xFFC72C, 0xF4F6F8, 0.08f) { Ink = 0x0A1E78, Engine = 0x0A1E78, Tip = 0x1FA0D2, Big = true, Place = new(0.75f, 0.20f, 0.95f, 7.0f) },
        new("EIN", "Aer Lingus", 0x006E7A, Sign.Rays, 0x7BCB6A, 0xF4F6F8, 3) { Hull = Hull.Sweep, At = -0.48f, Ink = 0x006E7A, Engine = 0x006E7A, Belly = 0x006E7A, Waist = -0.80f, Big = true, Place = new(0.9f, 0.6f, 0.52f, 2.9f) },
        new("LOT", "LOT", 0x1A2A66, Sign.Ring, 0xF4F6F8, 0xF4F6F8, 0.21f) { Hull = Hull.Edge, Belly = 0xD6DCE3, Waist = -0.45f, Ink = 0x1A2A66, Engine = 0xF4F6F8, Big = true, Place = new(0.35f, 0.1f, 1.0f, 2.9f), Font = "h" },
        new("BEL", "brussels airlines", 0xF4F6F8, Sign.Dots, 0xE0002A, 0x8C1020, 9) { Ink = 0x1E2A4A, Engine = 0xF7F8F9, Tip = 0xF7F8F9, Big = true, Place = new(0.5f, 0.6f, 0.42f, 4.2f) },
        new("AEE", "AEGEAN", 0x0C3F85, Sign.Fade, 0x1C78C8, 0x78C4EC) { Ink = 0x14234E, Engine = 0x14234E, Tip = 0x14234E, Big = true, Place = new(0.5f, 0.6f, 0.52f, 3.9f) },
        new("THY", "TURKISH AIRLINES", 0xC70A0C, Sign.Ring, 0xF7F7F7, 0xF7F7F7, 0.20f) { Belly = 0xB8BFC7, Waist = -0.48f, Ink = 0x14255B, Engine = 0xF7F8F9, Place = new(0.65f, 0.72f, 0.32f, 4.2f) },
        new("PGT", "flypgs.com", 0xFFC20E, Sign.Lines, 0xE2231A, 0xF4F6F8, 0.14f) { Ink = 0xDC0018, Engine = 0xF7F8F9, Tip = 0xFFA300, Big = true, Place = new(0.3f, 0.25f, 0.9f, 5.2f), Font = "bi" },
        new("TRA", "transavia", 0x00C764, Sign.Lines, 0x0B2C6B, 0xF4F6F8, 0.06f) { Ink = 0x12B869, Engine = 0xF7F8F9, Tip = 0x12B869, Big = true, Place = new(0.5f, 0.35f, 0.9f, 7.4f) },
        new("TVS", "smartwings.com", 0xF26A21, Sign.Fade, 0xF79433, 0xFFC24A) { Ink = 0x16205E, Engine = 0xF7F8F9, Tip = 0xF4641E, Big = true, Place = new(0.5f, 0.55f, 0.5f, 4.9f), Font = "bi" },

        // ---- Middle East and Africa ----
        new("ELY", "EL AL", 0xF7F8F9, Sign.Bands, 0x0B3C8C, 0xF7F8F9, 1.6f) { Hull = Hull.Edge, Belly = 0xD6DCE3, Waist = -0.40f, Ink = 0x0B3C8C, Engine = 0xF7F8F9, Big = true },
        new("MSR", "EGYPTAIR", 0x0B2A5B, Sign.Disc, 0xD6A54A, 0xD6A54A, 0.18f) { Ink = 0x0D2A60, Engine = 0xF7F8F9, Big = true, Place = new(0.5f, 0.3f, 0.75f, 4.2f), Font = "bi" },
        new("UAE", "Emirates", 0x00793A, Sign.Flag, 0xF4F6F8, 0x16181A) { Ink = 0xC59A42, Engine = 0xF7F8F9, Tip = 0xD5152E, Hull = Hull.Plain, Big = true, Font = "bs", Place = new(0.80f, 0.32f, 0.95f, 4.6f) },
        new("ETD", "ETIHAD", 0xBD8B3A, Sign.Fields, 0xD9C39A, 0xF0E6D2, 6) { Body = 0xF6F1E7, Belly = 0xE7DCC8, Waist = -0.40f, Ink = 0xA47A32, Engine = 0xF6F1E7, Tip = 0xBD8B3A, Big = true, Place = new(0.6f, 0.58f, 0.5f, 3.0f) },
        new("QTR", "QATAR", 0x5C0632, Sign.Ring, 0xC9CDD2, 0xC9CDD2, 0.20f) { Body = 0xD9DCE0, Belly = 0xC9CDD2, Waist = -0.40f, Ink = 0x5C0632, Engine = 0xD9DCE0, Tip = 0x5C0632, Big = true, Place = new(0.10f, 0.30f, 0.85f, 3.8f), Font = "s" },
        new("SVA", "SAUDIA", 0x00533B, Sign.Feather, 0xD9C08A, 0xF4F6F8) { Hull = Hull.Lines, Tail2 = 0x2F86C8, Ink = 0x00533B, Engine = 0x00533B, Tip = 0x00533B },
        new("GFA", "GULF AIR", 0x8C6B38, Sign.Feather, 0xE3CD9A, 0xF4F6F8) { Body = 0xF1ECE1, Belly = 0xE3DCCB, Ink = 0x1F3566, Engine = 0x9A7B3C, Big = true, Place = new(0.5f, 0.35f, 0.7f, 5.0f) },
        new("OMA", "OMAN AIR", 0x007C8A, Sign.Feather, 0xC9A45C, 0xE9D9B0) { Ink = 0x0087B8, Engine = 0xF7F8F9 },
        new("KAC", "KUWAIT", 0x0074BC, Sign.Lines, 0xF4F6F8, 0x8CC8EC, 0.12f) { Ink = 0x0B2C72, Engine = 0x0080D0, Big = true, Place = new(0.6f, 0.3f, 0.72f, 3.3f), Font = "bs" },
        new("RJA", "ROYAL JORDANIAN", 0x2C2A2D, Sign.Lines, 0xC5A15A, 0xC8202F, 0.10f) { Body = 0x2E3338, Belly = 0xC9CCCF, Waist = -0.4f, Ink = 0xDDAA72, Engine = 0x2E3338 },
        new("MEA", "MEA", 0xF7F8F9, Sign.Peak, 0x007A3D, 0x007A3D) { Ink = 0x1C1E22, Engine = 0xF7F8F9, Big = true, Place = new(0.5f, 0.25f, 0.85f, 2.6f) },
        new("ETH", "Ethiopian", 0x008444, Sign.Lines, 0xFDD20E, 0xD5152E, 0.14f) { Ink = 0xB5121F, Engine = 0xF7F8F9, Big = true, Font = "s", Place = new(0.8f, 0.35f, 0.95f, 6.0f) },
        new("RAM", "royal air maroc", 0xB5121B, Sign.Star, 0x00713A, 0x00713A, 0.42f) { Ink = 0xC4122E, Engine = 0xF7F8F9 },
        new("KQA", "Kenya Airways", 0xC8102E, Sign.Bands, 0x16181A, 0x00713A, 1.5f) { Ink = 0xD51F2E, Engine = 0xD51F2E, Font = "bi" },
        new("SAA", "SOUTH AFRICAN", 0x0B2C8C, Sign.Lines, 0xE1512B, 0xFFB612, 0.16f) { Ink = 0x1B2C6B, Engine = 0xF7F8F9 },

        // ---- Asia ----
        new("AIC", "AIR INDIA", 0xC8102E, Sign.Stripes, 0xD4A24C, 0x5A1846, 2.4f) { Hull = Hull.Sweep, At = -0.48f, Belly = 0xC8102E, Waist = -0.72f, Ink = 0xC8102E, Engine = 0x5A1846, Big = true },
        new("IGO", "IndiGo", 0x1B2A8F, Sign.Dots, 0xF4F6F8, 0xF4F6F8, 8) { Ink = 0x12267C, Engine = 0x12267C, Big = true },
        new("SIA", "SINGAPORE AIRLINES", 0x0B2A5B, Sign.Feather, 0xF2A51D, 0xF2A51D) { Hull = Hull.Lines, Ink = 0x0B2A5B, Engine = 0xF7F8F9, Place = new(0.45f, 0.55f, 0.33f, 6.3f), Font = "i" },
        new("TGW", "scoot", 0xFFE100, Sign.Disc, 0x16181A, 0x16181A, 0.13f) { Ink = 0x3C4148, Engine = 0xF7F8F9, Tip = 0xFFAE00, Big = true },
        new("MAS", "malaysia airlines", 0xF6F7F8, Sign.Lines, 0xC8102E, 0xF4F6F8, 0.16f) { Hull = Hull.Plain, Belly = 0xF6F7F8, Waist = -2f, Ink = 0x14286E, Engine = 0xF6F7F8, Big = true, Tip = 0xF6F7F8, Place = new(0.6f, 0.6f, 0.5f, 4.8f) },
        new("AXM", "airasia", 0xE2231A, Sign.Lines, 0xF7F7F7, 0xE2231A, 0.12f) { Body = 0xE2231A, Belly = 0xF7F7F7, Waist = -0.45f, Ink = 0xFFFFFF, Engine = 0xE2231A, Big = true, Font = "bi", Place = new(0.5f, 0.2f, 0.9f, 4.2f) },
        new("THA", "THAI", 0x4B1077, Sign.Feather, 0xE6B422, 0xC2187A) { Hull = Hull.Colours, At = -0.60f, Belly = 0xD6D2DE, Waist = -0.45f, Ink = 0x4B1077, Engine = 0xF4F6F8, Big = true, Place = new(0.5f, 0.6f, 0.5f, 1.7f) },
        new("CPA", "CATHAY PACIFIC", 0x005D5D, Sign.Feather, 0xF4F6F8, 0xBFD9D8) { Hull = Hull.Sweep, At = -0.62f, Belly = 0xC9D0D2, Waist = -0.45f, Ink = 0x005D5D, Engine = 0xF7F8F9, Big = false, Place = new(0.30f, 0.60f, 0.40f, 4.4f) },
        new("HVN", "Vietnam Airlines", 0x065B75, Sign.Rays, 0xE5B84A, 0xE5B84A, 4) { Body = 0x046A8C, Belly = 0xEDE6D6, Waist = -0.62f, Ink = 0xF7F8F9, Engine = 0x046A8C },
        new("PAL", "Philippines", 0x0B3AA0, Sign.Rays, 0xFFCD00, 0xCE1126, 5) { Ink = 0x1F2A68, Engine = 0xF7F8F9 },
        new("GIA", "Garuda Indonesia", 0x007F8C, Sign.Stripes, 0x2BB3C0, 0x9BDDE2, 3) { Ink = 0x14407E, Engine = 0xF7F8F9 },
        new("CAL", "CHINA AIRLINES", 0xB9A3D0, Sign.Disc, 0xD7598F, 0xD7598F, 0.20f) { Hull = Hull.Edge, Tail2 = 0x7A4E9B, Belly = 0xCFD5DD, Waist = -0.35f, Ink = 0x22305F, Engine = 0xF7F8F9 },
        new("EVA", "EVA AIR", 0x00623B, Sign.Ring, 0xF28A1A, 0xF28A1A, 0.20f) { Belly = 0x00623B, Waist = -0.34f, Ink = 0x00623B, Engine = 0x00623B, Big = true, Place = new(1.3f, 0.55f, 0.40f, 3.4f) },
        new("CCA", "AIR CHINA", 0xF7F8F9, Sign.Feather, 0xD5152E, 0xD5152E) { Hull = Hull.Edge, Tail2 = 0x1B4C9C, Belly = 0xB8C4D2, Waist = -0.35f, Ink = 0x16181A, Engine = 0xF7F8F9 },
        new("CES", "CHINA EASTERN", 0xF7F8F9, Sign.Peak, 0xD5152E, 0x14409A) { Ink = 0x14255B, Engine = 0xF7F8F9 },
        new("CSN", "CHINA SOUTHERN", 0x0074BC, Sign.Disc, 0xE2231A, 0xE2231A, 0.19f) { Hull = Hull.Lines, Tail2 = 0x7FC4EA, Ink = 0x0B2C6B, Engine = 0xD0D5DA, Tip = 0x0074BC },
        new("CHH", "Hainan Airlines", 0xC8102E, Sign.Feather, 0xFFC72C, 0xFFC72C) { Hull = Hull.Wave, At = -0.40f, Tail2 = 0xFFC72C, Ink = 0xC8102E, Engine = 0xE4E6E8, Big = true, Place = new(0.5f, 0.6f, 0.42f, 4.0f) },
        new("KAL", "KOREAN AIR", 0x73B9DC, Sign.Disc, 0x14409A, 0xD5152E, 0.19f) { Body = 0x7FC0E0, Hull = Hull.Edge, Tail2 = 0x0B2C6B, Belly = 0xD6DCE3, Waist = -0.32f, Ink = 0x0B2A5B, Engine = 0xD6DCE3, Big = true, Place = new(0.35f, 0.40f, 0.72f, 4.3f) },
        new("AAR", "ASIANA AIRLINES", 0xC8202F, Sign.Stripes, 0xF2B632, 0x1C6BC0, 2.2f) { Body = 0xEDEAE4, Belly = 0xB9B4AB, Waist = -0.45f, Ink = 0x55504A, Engine = 0xEDEAE4 },
        new("JAL", "JAPAN AIRLINES", 0xF7F8F9, Sign.Disc, 0xCC0000, 0xCC0000, 0.24f) { Ink = 0x16181A, Engine = 0xF7F8F9, Big = true, Place = new(0.75f, 0.60f, 0.38f, 5.0f), Font = "bi" },
        new("ANA", "ANA", 0x13448F, Sign.Lines, 0x5BB4E5, 0x13448F, 0.12f) { Hull = Hull.Lines, Tail2 = 0x5BB4E5, Belly = 0xD6DCE3, Waist = -0.50f, Ink = 0x13448F, Engine = 0xF7F8F9, Place = new(0.95f, 0.50f, 0.36f, 1.05f), Font = "bi" },

        // ---- Australia and New Zealand ----
        new("QFA,QLK", "QANTAS", 0xD8001B, Sign.Feather, 0xF7F7F7, 0xF7F7F7) { Hull = Hull.Sweep, At = -0.46f, Ink = 0x2B2B2F, Engine = 0xF7F8F9, Tip = 0xD8001B, Big = true, Place = new(0.55f, 0.70f, 0.35f, 3.1f) },
        new("JST", "Jetstar", 0xF7F8F9, Sign.Star, 0xFF5115, 0xFF5115, 0.44f) { Body = 0xE9EAEC, Ink = 0x17191C, Engine = 0xE9EAEC, Tip = 0xFF5512, Big = true },
        new("VOZ", "Virgin australia", 0xD3121F, Sign.Fade, 0xE0202B, 0xF05A4A) { Body = 0xE9EAEC, Ink = 0x7D838C, Engine = 0xE9EAEC, Tip = 0xC1001F, Big = true },
        new("ANZ", "AIR NEW ZEALAND", 0x111315, Sign.Feather, 0xF7F7F7, 0xF7F7F7) { Hull = Hull.Sweep, At = -0.38f, Ink = 0x111315, Engine = 0xF7F8F9, Tip = 0x111315 },

        // ---- Freight ----
        new("FDX", "FedEx", 0x4D148C, Sign.Lines, 0xFF6200, 0xF4F6F8, 0.02f) { Ink = 0x4D148C, Engine = 0xF7F8F9, Tip = 0x4D148C, Big = true, Freight = true, Place = new(0.85f, 0.10f, 1.0f, 3.4f), Ink2 = 0xFF6200, Split = 0.595f, TailEngine = true },
        new("UPS", "Worldwide Services", 0x3B1D10, Sign.Disc, 0xFFB500, 0xFFB500, 0.20f) { Tail2 = 0xFFB500, Ink = 0x3B1D10, Engine = 0xF7F8F9, Big = true, Freight = true, Place = new(0.90f, 0.35f, 0.35f, 3.9f) },
        new("BCS,DHK,DHX", "DHL", 0xFFCC00, Sign.Bands, 0xD40511, 0xFFCC00, 1.7f) { Body = 0xFFCC00, Belly = 0xFFCC00, Ink = 0xD40511, Engine = 0xFFCC00, Tip = 0xD40511, Big = true, Freight = true, Font = "bi" },
        new("CLX", "cargolux", 0xF7F8F9, Sign.Peak, 0xD5152E, 0x4BA3DB) { Tail2 = 0xD5152E, Ink = 0x23262B, Engine = 0xF7F8F9, Big = true, Freight = true, Place = new(0.5f, 0.15f, 0.75f, 4.3f) },
        new("GTI", "ATLAS AIR", 0x0B2A5B, Sign.Disc, 0xD6A54A, 0xD6A54A, 0.19f) { Ink = 0x16256E, Engine = 0x16256E, Big = true, Freight = true, Place = new(0.4f, 0.3f, 0.8f, 6.8f), Ink2 = 0xF5A623, Split = 0.62f, Font = "bi" },
        new("PAC", "POLAR AIR CARGO", 0xF7F8F9, Sign.Lines, 0x14409A, 0x14409A, 0.10f) { Ink = 0x12254F, Engine = 0xF7F8F9, Big = true, Freight = true },
        new("CKS", "Kalitta Air", 0xD5152E, Sign.Lines, 0xF2B632, 0xF4F6F8, 0.14f) { Ink = 0xD5152E, Engine = 0xF7F8F9, Big = true, Freight = true },
        new("ATN", "AIR TRANSPORT", 0x14409A, Sign.Lines, 0xD5152E, 0xF4F6F8, 0.16f) { Ink = 0x1C1E22, Engine = 0xF7F8F9, Tip = 0xF7F8F9, Freight = true },

        // ---- Business jets ----
        new("EJA,EJM", "", 0xF7F8F9, Sign.Lines, 0x26314A, 0xA79468, 0.10f) { Hull = Hull.Lines, Tail2 = 0x26314A, Engine = 0xF7F8F9 },
        new("LXJ", "", 0x7A1B22, Sign.Fade, 0x8E2A2A, 0xB5533A) { Body = 0xEDE9E2, Hull = Hull.Wave, At = -0.35f, Engine = 0x7A1B22 },
        new("VJT,VJA", "", 0xB9BEC4, Sign.Plain, 0xD5152E, 0xD5152E) { Body = 0xC3C8CE, Belly = 0xB9BEC4, Hull = Hull.Edge, Tail2 = 0xD5152E, Waist = -0.12f, Engine = 0xC3C8CE },
        new("TWY", "", 0x1B2F4B, Sign.Lines, 0xC5A15A, 0xF4F6F8, 0.12f) { Hull = Hull.Wave, At = -0.40f, Engine = 0xF7F8F9 },

        // ---- Everybody else, see Of ----
        new("", "", 0x33506B, Sign.Lines, 0x8FA3B5, 0xF4F6F8, 0.14f) { Hull = Hull.Sweep, At = -0.58f, Engine = 0xF4F6F8 },
        new("", "", 0x5B6670, Sign.Fade, 0x7F8B96, 0xB4BEC7) { Belly = 0xC7CED6, Waist = -0.45f, Engine = 0xF4F6F8 },
        new("", "", 0x2C5F62, Sign.Lines, 0x8DB3B2, 0xF4F6F8, 0.10f) { Hull = Hull.Edge, Belly = 0xC7CED6, Waist = -0.45f, Engine = 0xF4F6F8 },
        new("", "", 0x6B3A44, Sign.Lines, 0xB59AA0, 0xF4F6F8, 0.14f) { Hull = Hull.Sweep, At = -0.58f, Engine = 0xF4F6F8 },
        new("", "", 0x2E4A7A, Sign.Fade, 0x4F74AB, 0x9FB9DA) { Belly = 0xD6DCE3, Waist = -0.50f, Engine = 0xF4F6F8 },
        new("", "", 0x7A6A48, Sign.Lines, 0xC4B48E, 0xF4F6F8, 0.14f) { Hull = Hull.Edge, Belly = 0xD8D3C6, Waist = -0.45f, Engine = 0xF4F6F8 },

        new("", "", 0x1D3F72, Sign.Lines, 0xC8202F, 0xF4F6F8, 0.15f) { Hull = Hull.Lines, Engine = 0xF4F6F8 },
        new("", "", 0xB02A2A, Sign.Lines, 0x2B2B33, 0xF4F6F8, 0.15f) { Hull = Hull.Lines, Engine = 0xF4F6F8 },
        new("", "", 0x1F6A4A, Sign.Lines, 0xD6A54A, 0xF4F6F8, 0.15f) { Hull = Hull.Wave, At = -0.45f, Engine = 0xF4F6F8 },
        new("", "", 0x26282C, Sign.Lines, 0xB9BEC4, 0xF4F6F8, 0.15f) { Body = 0xE6E8EA, Hull = Hull.Wave, At = -0.35f, Engine = 0xE6E8EA },
        new("", "", 0xE07A1F, Sign.Lines, 0x2B3A55, 0xF4F6F8, 0.15f) { Hull = Hull.Lines, Engine = 0xF4F6F8 },
        new("", "", 0x2A78B8, Sign.Lines, 0x8CC8EC, 0xF4F6F8, 0.15f) { Hull = Hull.Wave, At = -0.45f, Engine = 0xF4F6F8 },

        new("", "", 0x7C868E, Sign.Plain, 0x5F6870, 0x5F6870) { Body = 0x86919A, Belly = 0x98A2AA, Waist = -0.30f, Engine = 0x86919A, Tip = 0x7C868E, Freight = true },
        new("", "", 0x4E5642, Sign.Plain, 0x3F4636, 0x3F4636) { Body = 0x5A624C, Belly = 0x5A624C, Engine = 0x4E5642, Tip = 0x4E5642, Freight = true },
        new("", "", 0xC8202F, Sign.Lines, 0xF4F6F8, 0xF4F6F8, 0.15f) { Engine = 0xF4F6F8, Tip = 0xC8202F },
    ];

    private static readonly int Airlines = All.Length - Neutral - Private - 3;
    private static readonly Dictionary<string, int> Known = All.SelectMany((l, i) => l.Codes.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(c => (c, i))).ToDictionary(x => x.c, x => x.i);
    private static readonly int GreyMilitary = All.Length - 3, GreenMilitary = All.Length - 2, Glider = All.Length - 1;

    /// <summary>Whether there are colours of its own for flights with these three letters.</summary>
    public static bool Has(string code) => Known.ContainsKey(code);

    /// <summary>Which one this aircraft has. An airline nobody has painted gets quiet colours without a name, and always the same ones.</summary>
    public static int Of(Plane p)
    {
        if (p.Military) return p.Kind == PlaneKind.Helicopter ? GreenMilitary : GreyMilitary;
        if (p.Kind == PlaneKind.Glider) return Glider;
        var flies = p.Callsign is { Length: > 3 } c && char.IsAsciiDigit(c[3]) && c[..3].All(char.IsAsciiLetterUpper) ? c[..3] : null;
        if (flies is not null && Known.TryGetValue(flies, out var known)) return known;
        var form = PlaneForms.Of(p).Form;
        var own = form is PlaneForm.Small or PlaneForm.LowWing or PlaneForm.Helicopter or PlaneForm.Business || flies is null;
        var n = (flies ?? p.Hex).Aggregate(17, (a, x) => (a * 31 + x) & 0xFFFFFF);
        return own ? Airlines + Neutral + n % Private : Airlines + n % Neutral;
    }

    /// <summary>The colour that stands for it in the interface: that of its tail, or of its name when the tail is white, and light enough for a dark page.</summary>
    public static Color Accent(int livery)
    {
        var l = All[livery];
        foreach (var c in new[] { l.Tail, l.Tail2, l.Ink ?? l.Tail, l.Tail3 })
        {
            var (r, g, b) = ((c >> 16 & 255) / 255.0, (c >> 8 & 255) / 255.0, (c & 255) / 255.0);
            if (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) < 0.10) continue;
            // As light as it must be, with the same tone.
            for (var i = 0; i < 30 && 0.3 * r + 0.59 * g + 0.11 * b < 0.54; i++) (r, g, b) = (r + (1 - r) * 0.08, g + (1 - g) * 0.08, b + (1 - b) * 0.08);
            return Color.FromRgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
        }
        return Color.FromRgb(0xB9, 0xC4, 0xD0);
    }

    // ---- For the graphics card ----

    private static Vector3 Light(uint c)
    {
        static float One(uint v) { var x = v / 255f; return x <= 0.04045f ? x / 12.92f : MathF.Pow((x + 0.055f) / 1.055f, 2.4f); }
        return new Vector3(One(c >> 16 & 255), One(c >> 8 & 255), One(c & 255)) * 0.88f; // No paint gives back all light.
    }

    /// <summary>How many times four numbers there are for each.</summary>
    public const int Each = 10;
    /// <summary>These numbers, in the order of Livery in planes.hlsl.</summary>
    public static Vector4[] Numbers { get { _ = Drawn.Value; return _numbers!; } }
    private static Vector4[]? _numbers;
    /// <summary>The names as one picture, one under the other. A byte says how much of a dot is covered.</summary>
    public static byte[] Names => Drawn.Value[0];

    private static readonly Folded Drawn = new(() =>
    {
        (Vector4[], byte[]) made = ([], []);
        // Letters are drawn by WPF, which leaves something behind in each thread that does it. So this one ends again.
        var t = new Thread(() => { made = Draw(); System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }) { IsBackground = true, Name = "Liveries" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        _numbers = made.Item1;
        return [made.Item2];
    });

    /// <summary>The name in its letters, spaced and stretched as on the hull. Needs a thread of WPF.</summary>
    private static FormattedText Text(Livery l, string words)
    {
        var weight = l.Font.Contains('l') ? FontWeights.Light : l.Font.Contains('h') ? FontWeights.Black : l.Font.Contains('m') ? FontWeights.SemiBold : FontWeights.Bold;
        var face = new Typeface(new FontFamily(l.Font.Contains('s') ? "Georgia" : l.Font.Contains('t') ? "Tahoma" : "Segoe UI"), l.Font.Contains('i') ? FontStyles.Italic : FontStyles.Normal, weight, FontStretches.Normal);
        return new(words, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 38, Brushes.White, 1);
    }
    /// <summary>How high the capitals are in the picture of a name.</summary>
    private const double Capitals = 38 * 0.7;

    private static Geometry Shape(Livery l)
    {
        var all = Text(l, l.Title);
        var made = all.BuildGeometry(new(0, (NameHeight - all.Height) / 2));
        if (l.Place is { Length: > 0 } p)
        {
            var (want, has) = (Math.Min(NameWidth - 8, p.Length / p.Capitals * Capitals), made.Bounds.Width);
            // Wide names have wide letters, and the rest is air between them. Letters that are joined, as in Alaska, only become wider.
            var wide = want < has || l.Title.Any(char.IsLower) ? want / has : Math.Min(1.6, Math.Pow(want / has, 0.8));
            if (want - has * wide > 1)
            {
                var air = (want / wide - has) / (l.Title.Length - 1);
                var apart = new GeometryGroup { FillRule = FillRule.Nonzero };
                for (var i = 0; i < l.Title.Length; i++)
                    apart.Children.Add(all.BuildHighlightGeometry(new(0, 0), i, 1) is { } place ? Text(l, l.Title[i].ToString()).BuildGeometry(new(place.Bounds.X + air * i, (NameHeight - all.Height) / 2)) : Geometry.Empty);
                made = apart;
            }
            var stretched = new GeometryGroup { FillRule = FillRule.Nonzero, Children = { made }, Transform = new ScaleTransform(wide, 1) };
            made = stretched;
        }
        return new GeometryGroup { FillRule = FillRule.Nonzero, Children = { made }, Transform = new TranslateTransform(4 - made.Bounds.X, 0) };
    }
    /// <summary>Draws the name of an airline into a picture of <see cref="NameHeight"/>, and says how long that is.</summary>
    internal static double Write(DrawingContext? into, Livery l)
    {
        var shape = Shape(l);
        into?.DrawGeometry(Brushes.White, null, shape);
        return Math.Min(NameWidth, shape.Bounds.Right + 4);
    }

    /// <summary>Where that picture is on the hull: behind the door, the middle, the height, and what stands beside it.</summary>
    private static Vector4 Where(Livery l)
    {
        var p = l.Place ?? (l.Big ? new(0.5f, 0.42f, 0.62f) : new(0.5f, 0.64f, 0.34f));
        var text = Text(l, l.Title);
        var (high, middle) = (p.Capitals * NameHeight / Capitals, (NameHeight - text.Height) / 2 + text.Baseline - Capitals / 2);
        return new(p.Gap, (float)(p.Middle + (middle / NameHeight - 0.5) * high), (float)high, (int)p.Emblem);
    }

    private static (Vector4[], byte[]) Draw()
    {
        var numbers = new Vector4[Most * Each];
        var names = new byte[NameWidth * NameHeight * Most];
        var picture = new RenderTargetBitmap(NameWidth, NameHeight, 96, 96, PixelFormats.Pbgra32);
        var dots = new byte[NameWidth * NameHeight * 4];
        var tails = PlaneSkins.Drawn.ToList();
        for (var i = 0; i < All.Length; i++)
        {
            var l = All[i];
            var aspect = 0f;
            if (l.Title.Length > 0)
            {
                var v = new DrawingVisual();
                using (var d = v.RenderOpen()) aspect = (float)Write(d, l) / NameHeight;
                picture.Clear();
                picture.Render(v);
                picture.CopyPixels(dots, NameWidth * 4, 0);
                for (var k = 0; k < NameWidth * NameHeight; k++) names[i * NameWidth * NameHeight + k] = dots[k * 4 + 3];
            }
            Vector4 With(uint c, float w) => new(Light(c), w);
            var at = i * Each;
            numbers[at] = With(l.Body, (int)l.Hull);
            numbers[at + 1] = With(l.Belly, l.Waist + (l.Freight ? 10 : 0));
            numbers[at + 2] = With(l.Tail, tails.IndexOf(i) is >= 0 and var t ? 100 + t : (int)l.Sign);
            numbers[at + 3] = With(l.Tail2, l.K);
            numbers[at + 4] = With(l.Tail3, l.At);
            numbers[at + 5] = With(l.Engine ?? l.Body, aspect);
            numbers[at + 6] = With(l.Tip ?? l.Tail, (l.Under ? 1 : 0) + (l.TwoTone ? 2 : 0) + (l.TailEngine ? 4 : 0));
            numbers[at + 7] = With(l.Ink ?? l.Tail, aspect > 0 ? i : -1);
            numbers[at + 8] = aspect > 0 ? Where(l) : default;
            numbers[at + 9] = With(l.Ink2 ?? l.Ink ?? l.Tail, l.Split);
        }
        return (numbers, names);
    }
}
