using System.Windows.Media;

namespace VibeCast;

/// <summary>How the corners of everything in the menus are.</summary>
internal enum LookEdge { Round, Pixel, Cut }

/// <summary>What is drawn at the edges of a panel. It stands still, and never lies behind words in a way that one would notice.</summary>
internal enum LookTouch { None, Silk, Aurora, Paper, Lights, Embers, Pixels, Neon, Marquee, Beam, Ridges, Dial, Ring }

/// <summary>
/// How the menus look, which goes with the theme of the home page. Everything else about them, such as sizes, places and words, is the same in each. The
/// values here are those of the classic look, and VibeCast's MenuLooks.cs has the others.
/// </summary>
internal sealed record MenuLook(string Id)
{
    /// <summary>What a panel is made of, at its top and its bottom.</summary>
    public Color High { get; init; } = Rgb(0x1A1D24);
    public Color Low { get; init; } = Rgb(0x0B0D11);
    /// <summary>The same for the menus at the side and for dialogs, which nothing shines through.</summary>
    public Color GroundHigh { get; init; } = Rgb(0x0E1013);
    public Color GroundLow { get; init; } = Rgb(0x0E1013);
    /// <summary>Boxes on a page and what lies on them.</summary>
    public Color Panel { get; init; } = Rgb(0x1B1E24);
    public Color PanelHigh { get; init; } = Rgb(0x2A2F38);
    /// <summary>The line around a panel, from one end to the other.</summary>
    public Color Rim { get; init; } = Color.FromArgb(0x66, 255, 255, 255);
    public Color RimEnd { get; init; } = Color.FromArgb(0x14, 255, 255, 255);

    /// <summary>The line around a dialog. The classic one is of one colour, and the others have the one above.</summary>
    public Color? Frame { get; init; }
    /// <summary>What a small card of its own is made of, where it is not the same as a panel.</summary>
    public Color? RaisedHigh { get; init; }
    public Color? RaisedLow { get; init; }

    public Color Accent { get; init; } = Rgb(0xE5A00D);
    /// <summary>The highlight, at its top and its bottom.</summary>
    public Color LitHigh { get; init; } = Rgb(0xF7BC35);
    public Color LitLow { get; init; } = Rgb(0xE29808);
    /// <summary>The one of the quick menu begins a little brighter.</summary>
    public Color Gleam { get; init; } = Rgb(0xFFCB4D);
    /// <summary>The light around that.</summary>
    public Color Halo { get; init; } = Rgb(0xFFC03A);
    public Color OnAccent { get; init; } = Rgb(0x14110A);
    public Color Text { get; init; } = Rgb(0xF2F3F5);
    public Color Dim { get; init; } = Rgb(0xA3A9B4);

    /// <summary>The second light on a menu at the side.</summary>
    public Color Second { get; init; } = Rgb(0x8A2FC0);
    /// <summary>The colours of the parts of the quick menu go this far towards this one, so that they belong to the rest.</summary>
    public Color Wash { get; init; } = Colors.White;
    public double WashBy { get; init; }

    public LookEdge Edge { get; init; }
    /// <summary>How round the corners are, compared with the classic ones.</summary>
    public double Soft { get; init; } = 1;
    public LookTouch Touch { get; init; }
    public Color[] Touches { get; init; } = [];

    public static readonly MenuLook Classic = new("classic") { Frame = Rgb(0x2A2F38), RaisedHigh = Rgb(0x232732), RaisedLow = Rgb(0x101217) };

    public static Color Rgb(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    public static Color Mix(Color a, Color b, double by) => Color.FromArgb((byte)(a.A + (b.A - a.A) * by), (byte)(a.R + (b.R - a.R) * by), (byte)(a.G + (b.G - a.G) * by), (byte)(a.B + (b.B - a.B) * by));
    public static Color Thin(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    public Color Tint(Color c) => Mix(c, Wash, WashBy);
}
