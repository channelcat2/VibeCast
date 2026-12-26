using System.Globalization;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The look of the menus for each theme of the home page. All of them have light words on a dark ground, since plugins and other parts paint theirs like
/// that, and MenuLookTests checks how well they can be read. A new theme needs a line here, and has the classic look until then.
/// </summary>
internal static class MenuLooks
{
    private static readonly Dictionary<string, MenuLook> All = new MenuLook[]
    {
        new("silk")
        {
            High = C(0x2A1C2B), Low = C(0x130D16), GroundHigh = C(0x1B1220), GroundLow = C(0x0F0B12), Panel = C(0x271C2A), PanelHigh = C(0x3B2B3E), Rim = A(0x80, 0xF3C9D6), RimEnd = A(0x1C, 0xC98FA8), Soft = 1.15,
            Accent = C(0xEFB59A), LitHigh = C(0xF9D8C2), LitLow = C(0xE0A088), Gleam = C(0xFFE4D2), Halo = C(0xF2B7A6), OnAccent = C(0x24100F), Dim = C(0xBCACB8), Second = C(0x8E4C7E), Wash = C(0xE9A6B4), WashBy = 0.35,
            Touch = LookTouch.Silk, Touches = [C(0xD98CA8), C(0xF3CDB4), C(0x9A6AA8)],
        },
        new("lights")
        {
            High = C(0x0F2630), Low = C(0x060E16), GroundHigh = C(0x0A1A22), GroundLow = C(0x060D13), Panel = C(0x122730), PanelHigh = C(0x1E3B46), Rim = A(0x80, 0x9DF5D0), RimEnd = A(0x20, 0x9C7BEA),
            Accent = C(0x5FE3A8), LitHigh = C(0xA2F7CB), LitLow = C(0x3FCB93), Gleam = C(0xBDFFDC), Halo = C(0x5DF0B0), OnAccent = C(0x04190F), Dim = C(0xA0B8BE), Second = C(0x7A3FC4), Wash = C(0x7FE8C6), WashBy = 0.25,
            Touch = LookTouch.Aurora, Touches = [C(0x4BE39C), C(0x9A62E8), C(0xDFF6FF)],
        },
        new("valley") { Touch = LookTouch.Paper }, // By season, see Valley.
        new("holidays") { Touch = LookTouch.Lights }, // By holiday, see Town.
        new("fireside")
        {
            High = C(0x33211A), Low = C(0x170D0A), GroundHigh = C(0x221510), GroundLow = C(0x110A08), Panel = C(0x2E1E17), PanelHigh = C(0x472F23), Rim = A(0x88, 0xF4B47C), RimEnd = A(0x24, 0xB0683A), Soft = 0.8,
            Accent = C(0xFF9F4A), LitHigh = C(0xFFC777), LitLow = C(0xF08A2E), Gleam = C(0xFFD68A), Halo = C(0xFF9A3C), OnAccent = C(0x230E03), Dim = C(0xC2AC9E), Second = C(0xA33A1C), Wash = C(0xFFB070), WashBy = 0.3,
            Touch = LookTouch.Embers, Touches = [C(0xFF7A24), C(0xFFB65C)],
        },
        new("quest")
        {
            High = C(0x23346B), Low = C(0x151F47), GroundHigh = C(0x1B2957), GroundLow = C(0x121A3C), Panel = C(0x23326A), PanelHigh = C(0x34488C), Rim = A(0xFF, 0xF4F7FF), RimEnd = A(0xFF, 0x9FB4E8), Soft = 0.9,
            Accent = C(0xFFD23F), LitHigh = C(0xFFDD55), LitLow = C(0xFFC02A), Gleam = C(0xFFE066), Halo = C(0x0B1230), OnAccent = C(0x2A1A05), Dim = C(0xB9C6EA), Second = C(0x2F8E54), Edge = LookEdge.Pixel,
            Touch = LookTouch.Pixels, Touches = [C(0x5BC24B), C(0x8A5A34), C(0xB98A5A)],
        },
        new("neon")
        {
            High = C(0x1F1038), Low = C(0x0C0619), GroundHigh = C(0x160B29), GroundLow = C(0x0A0515), Panel = C(0x211238), PanelHigh = C(0x371F58), Rim = A(0xFF, 0xFF5FC4), RimEnd = A(0xE0, 0xC23BE0),
            Accent = C(0x3FE6F2), LitHigh = C(0xFF9BDD), LitLow = C(0xFF6CC5), Gleam = C(0xFFADE3), Halo = C(0xFF3FB4), OnAccent = C(0x25041C), Dim = C(0xBBA9D6), Second = C(0x18A6C8), Wash = C(0xFF6FD0), WashBy = 0.25, Edge = LookEdge.Cut,
            Touch = LookTouch.Neon, Touches = [C(0xFF3FB4), C(0x3FE6F2)],
        },
        new("arcade")
        {
            High = C(0x231548), Low = C(0x0E0922), GroundHigh = C(0x180F34), GroundLow = C(0x0C081C), Panel = C(0x251849), PanelHigh = C(0x3A2869), Rim = A(0xB0, 0x5DB8FF), RimEnd = A(0x80, 0xFF4FA0), Soft = 0.6,
            Accent = C(0xFFD84A), LitHigh = C(0xFFE778), LitLow = C(0xFFC31F), Gleam = C(0xFFEE90), Halo = C(0xFF4FA0), OnAccent = C(0x25130A), Dim = C(0xB6AEDB), Second = C(0x2A6BE0),
            Touch = LookTouch.Marquee, Touches = [C(0xFFE07A), C(0xFF6FB0)],
        },
        new("sea")
        {
            High = C(0x2B2140), Low = C(0x0E1A2B), GroundHigh = C(0x1F1930), GroundLow = C(0x0B141F), Panel = C(0x262241), PanelHigh = C(0x3A3459), Rim = A(0x90, 0xFFC2A0), RimEnd = A(0x24, 0x6FA8C8),
            Accent = C(0xFF9E7A), LitHigh = C(0xFFC9A4), LitLow = C(0xF98B6C), Gleam = C(0xFFD9B8), Halo = C(0xFF9472), OnAccent = C(0x2A0D0A), Dim = C(0xB7B2CA), Second = C(0x1C6E8E), Wash = C(0xFFA98C), WashBy = 0.25,
            Touch = LookTouch.Beam, Touches = [C(0xFFE9C4), C(0x2F6E8C), C(0x1C4A66)],
        },
        new("weather")
        {
            High = C(0x1C3540), Low = C(0x0C181F), GroundHigh = C(0x14262E), GroundLow = C(0x0B151A), Panel = C(0x1B323B), PanelHigh = C(0x2B4B57), Rim = A(0x88, 0xDDF2FA), RimEnd = A(0x24, 0x8FC7A8),
            Accent = C(0x8FDCF5), LitHigh = C(0xD6F4FD), LitLow = C(0x8CD0EC), Gleam = C(0xE6FAFF), Halo = C(0x9ADCF2), OnAccent = C(0x06202B), Dim = C(0xA9BEC6), Second = C(0x3F8F5C), Wash = C(0xA9E2EE), WashBy = 0.25,
            Touch = LookTouch.Ridges, Touches = [C(0x4C7484), C(0x2E5A4C), C(0xF2FBFF)],
        },
        new("planes")
        {
            High = C(0x18233A), Low = C(0x0A101C), GroundHigh = C(0x111A2B), GroundLow = C(0x090E18), Panel = C(0x192439), PanelHigh = C(0x293853), Rim = A(0x88, 0xC9DCF5), RimEnd = A(0x20, 0x7E9CC6), Soft = 0.55,
            Accent = C(0x7DBBFF), LitHigh = C(0xCFE6FF), LitLow = C(0x86BDF7), Gleam = C(0xE0F0FF), Halo = C(0x7DB8FF), OnAccent = C(0x061A33), Dim = C(0xA8B6CC), Second = C(0x2858B0), Wash = C(0x9CCBFF), WashBy = 0.2,
            Touch = LookTouch.Dial, Touches = [C(0xDCEAFF), C(0xFFB84D)],
        },
        new("planet")
        {
            High = C(0x23222F), Low = C(0x0B0B13), GroundHigh = C(0x181822), GroundLow = C(0x090910), Panel = C(0x23222E), PanelHigh = C(0x373544), Rim = A(0x80, 0xF1DDBE), RimEnd = A(0x1C, 0x9C6CA8), Soft = 1.2,
            Accent = C(0xF0C58F), LitHigh = C(0xFBE8C8), LitLow = C(0xE2B27A), Gleam = C(0xFFF3DC), Halo = C(0xF0CC98), OnAccent = C(0x23160A), Dim = C(0xB4B0BC), Second = C(0x7C3560), Wash = C(0xF0D2A8), WashBy = 0.3,
            Touch = LookTouch.Ring, Touches = [C(0xF2DDB8), C(0xC99A6C), C(0xFFFFFF)],
        },
    }.ToDictionary(l => l.Id);

    /// <summary>The look that goes with this theme today.</summary>
    public static MenuLook Of(HomeTheme theme, DateTime day, bool south = false, bool? american = null) => theme.Id switch
    {
        "valley" => Valley(Math.Clamp((int)Almanac.Season(day, south), 0, 3)),
        "holidays" => Almanac.Celebrated(day, american ?? RegionInfo.CurrentRegion.TwoLetterISORegionName == "US") is var h and not Holiday.None ? Town(h) : Town(Math.Clamp((int)Almanac.Season(day, south), 0, 3)),
        var id => All.GetValueOrDefault(id, MenuLook.Classic),
    };

    /// <summary>Paper in the colours of the season: the sheets under the panel are second and third, the hills fourth and fifth.</summary>
    private static MenuLook Valley(int season) => season switch
    {
        0 => Paper(season, 0x213D45, 0x182E34, 0xF7A8BC, 0xFFD0DB, 0xF595AF, 0x2E1018, [0, 0x3D7A6A, 0xC98A9A, 0x3F7F5E, 0x5C9E6B]),
        1 => Paper(season, 0x1E3F4A, 0x152E37, 0xFFD166, 0xFFE59A, 0xFBC54B, 0x2B1D04, [0, 0x3A7F8C, 0xD9A85A, 0x3B7A4C, 0x69A54F]),
        2 => Paper(season, 0x40302F, 0x2E2223, 0xF9A45C, 0xFFC78C, 0xF29247, 0x2C1304, [0, 0x8A5540, 0xC98A44, 0x8C5632, 0xB9743A]),
        _ => Paper(season, 0x2B3C54, 0x1F2C40, 0xA9D8F5, 0xDDF2FF, 0x9CCDEC, 0x08202F, [0, 0x5A7696, 0x9DB6CC, 0x6F8CA8, 0xB9CDDD]),
    };

    private static MenuLook Paper(int season, uint high, uint low, uint accent, uint litHigh, uint litLow, uint on, uint[] sheets) => new("valley" + season)
    {
        High = C(high), Low = C(low), GroundHigh = C(high), GroundLow = C(low), Panel = MenuLook.Mix(C(high), Colors.White, 0.05), PanelHigh = MenuLook.Mix(C(high), Colors.White, 0.16),
        Rim = A(0x58, 0xFFF6E4), RimEnd = A(0x30, 0xFFF6E4), Accent = C(accent), LitHigh = C(litHigh), LitLow = C(litLow), Gleam = C(litHigh), Halo = C(0x000000), OnAccent = C(on),
        Dim = MenuLook.Mix(C(0xC6CDD0), C(accent), 0.12), Second = C(sheets[1]), Wash = C(litHigh), WashBy = 0.3, Soft = 0.7, Touch = LookTouch.Paper, Touches = [.. sheets.Select(C)],
    };

    private static MenuLook Town(Holiday h) => h switch
    {
        Holiday.Christmas => Night("christmas", 0x3A1620, 0x14100F, 0xFFD36B, 0xFFE6A0, 0xF5BC45, 0x2A1504, 0x1F6B42, [0xFF5A4F, 0xFFD36B, 0x58D07A, 0x6FB6FF]),
        Holiday.NewYear => Night("newyear", 0x1D2142, 0x0B0C1A, 0xFFE08A, 0xFFF1C2, 0xF1CB66, 0x261A05, 0x6A4FC0, [0xFFE08A, 0xFFFFFF, 0xC7A6FF, 0x8FD6FF]),
        Holiday.LunarNewYear => Night("lunar", 0x4A1216, 0x1C080A, 0xFFCE5A, 0xFFE596, 0xF6B93C, 0x2E1204, 0xB02420, [0xFF6A4A, 0xFFCE5A, 0xFF8E5E]),
        Holiday.Valentines => Night("valentines", 0x431A30, 0x190B14, 0xFF9CBB, 0xFFC9D9, 0xFB86AA, 0x2E0615, 0xA02A58, [0xFF6F9A, 0xFFD0DD, 0xFF9CBB]),
        Holiday.StPatricks => Night("stpatricks", 0x143A28, 0x08170F, 0x9BE27A, 0xCDF5AE, 0x7FD060, 0x0C2206, 0xB98A2A, [0x6FD66A, 0xFFD36B, 0xBDF0A0]),
        Holiday.Easter => Night("easter", 0x2C2C4C, 0x12131F, 0xF9E08C, 0xFFF1BE, 0xF3D36C, 0x261C06, 0x6DA88A, [0xF9E08C, 0xF6A9C8, 0x9FD8F5, 0xB4E6A6]),
        Holiday.Independence => Night("independence", 0x18264C, 0x0A0F1F, 0xFF9A8C, 0xFFC9C0, 0xF98577, 0x2B0806, 0xB03038, [0xFF6A5E, 0xFFFFFF, 0x7DB0FF]),
        Holiday.Halloween => Night("halloween", 0x2A1838, 0x100914, 0xFF9B3D, 0xFFC27A, 0xF58722, 0x261002, 0x5F8E2A, [0xFF8A2A, 0xB57BFF, 0x9BE05A]),
        Holiday.Thanksgiving => Night("thanksgiving", 0x3D2518, 0x180E09, 0xF6A95A, 0xFFCF96, 0xEC9440, 0x291203, 0x8E3B22, [0xF08A3C, 0xFFCF70, 0xC9563A]),
        _ => throw new ArgumentOutOfRangeException(nameof(h)),
    };

    private static MenuLook Town(int season) => season switch
    {
        0 => Night("townspring", 0x24394A, 0x0E171D, 0xFFB3CB, 0xFFD8E4, 0xF79DBA, 0x2C0D18, 0x4E9A62, [0xFFB3CB, 0xBDEBA2, 0xFFF0B8]),
        1 => Night("townsummer", 0x173C48, 0x0A181D, 0xFFD55E, 0xFFEA9E, 0xFAC53E, 0x2A1C03, 0x2E9A8E, [0xFFD55E, 0xFF9166, 0x7FE0D0]),
        2 => Night("townautumn", 0x3C281C, 0x170F0A, 0xFBAA55, 0xFFCE92, 0xF09439, 0x2A1303, 0x8A4A1E, [0xF6923C, 0xFFD070, 0xD8603A]),
        _ => Night("townwinter", 0x1C3049, 0x0B121C, 0xB4DEFA, 0xE2F4FF, 0xA2D2F2, 0x0A2030, 0x4C6FB8, [0xCFEBFF, 0xFFFFFF, 0xFFE3A6]),
    };

    private static MenuLook Night(string id, uint high, uint low, uint accent, uint litHigh, uint litLow, uint on, uint second, uint[] bulbs) => new(id)
    {
        High = C(high), Low = C(low), GroundHigh = MenuLook.Mix(C(high), C(low), 0.45), GroundLow = C(low), Panel = MenuLook.Mix(C(high), C(low), 0.18), PanelHigh = MenuLook.Mix(C(high), Colors.White, 0.12),
        Rim = MenuLook.Thin(C(litHigh), 0x80), RimEnd = MenuLook.Thin(C(litLow), 0x24), Accent = C(accent), LitHigh = C(litHigh), LitLow = C(litLow), Gleam = MenuLook.Mix(C(litHigh), Colors.White, 0.25), Halo = C(litLow), OnAccent = C(on),
        Dim = MenuLook.Mix(C(0xB6BAC4), C(litHigh), 0.15), Second = C(second), Wash = C(litHigh), WashBy = 0.2, Touch = LookTouch.Lights, Touches = [.. bulbs.Select(C)],
    };

    /// <summary>Every look there is, for the tests.</summary>
    internal static IEnumerable<MenuLook> Each => [MenuLook.Classic, .. All.Values.Where(l => l.Touches.Length > 0), .. Enumerable.Range(0, 4).SelectMany(s => new[] { Valley(s), Town(s) }), .. Enum.GetValues<Holiday>().Where(h => h != Holiday.None).Select(Town)];

    private static Color C(uint rgb) => MenuLook.Rgb(rgb);
    private static Color A(byte a, uint rgb) => MenuLook.Thin(C(rgb), a);
}
