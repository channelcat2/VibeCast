using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The icons people on a VibeCast server choose from, on a circle in a colour of their choice. All are drawn here, so nothing is ever loaded.</summary>
public static class Faces
{
    /// <summary>W is white, D dark, S a shade of the circle's colour, P pink, Y yellow. A trailing "2" draws the shape once more, mirrored.</summary>
    private static readonly Dictionary<string, (string Name, (string Paint, string Shape)[] Parts)> Drawn = new()
    {
        ["fox"] = ("Fox", [("W2", "M22 22L46 38 24 60Z"), ("S2", "M27 31L38 39 28 48Z"), ("W", "M50 34C68 34 80 44 80 56L50 84 20 56C20 44 32 34 50 34Z"), ("S", "M50 34C60 34 66 38 68 44L50 72 32 44C34 38 40 34 50 34Z"), ("D2", E(37, 54, 4, 5)), ("D", E(50, 80, 6, 5))]),
        ["cat"] = ("Cat", [("W2", "M24 20L48 36 25 56Z"), ("P2", "M29 30L40 38 30 47Z"), ("W", E(50, 56, 30, 26)), ("D2", E(38, 53, 4, 6.5)), ("P", "M45 62H55L50 68Z"), ("D", "M49 67H51V71C54 75 58 74 60 71L61.5 72.5C58 77 53 77 50 73 47 77 42 77 38.5 72.5L40 71C42 74 46 75 49 71Z")]),
        ["dog"] = ("Dog", [("W", E(50, 54, 28, 28)), ("S2", "M30 26C18 24 14 38 16 52 18 62 28 62 30 52Z"), ("D2", E(40, 50, 4, 5)), ("D", E(50, 63, 7, 5)), ("P", "M45 72H55V77A5 5 0 0 1 45 77Z")]),
        ["bear"] = ("Bear", [("W2", E(28, 32, 11, 11)), ("S2", E(28, 32, 6, 6)), ("W", E(50, 55, 31, 29)), ("S", E(50, 66, 14, 11)), ("D2", E(38, 51, 4, 5)), ("D", E(50, 61, 6, 4.5))]),
        ["panda"] = ("Panda", [("D2", E(28, 31, 11, 11)), ("W", E(50, 55, 31, 29)), ("D2", "M29 56C27 47 36 41 43 46 48 52 41 63 34 62 31 61 30 59 29 56Z"), ("W2", E(38, 53, 3.5, 3.5)), ("D", E(50, 66, 6, 4.5))]),
        ["rabbit"] = ("Rabbit", [("W2", E(38, 27, 8, 20)), ("P2", E(38, 28, 4, 14)), ("W", E(50, 61, 27, 24)), ("D2", E(40, 58, 4, 5)), ("P", E(50, 67, 5, 4)), ("D", "M46 74H54V80H51V75H49V80H46Z")]),
        ["owl"] = ("Owl", [("W2", "M22 20L48 32 24 48Z"), ("W", E(50, 54, 30, 31)), ("S2", E(37, 48, 13, 13)), ("W2", E(37, 48, 9.5, 9.5)), ("D2", E(38, 48, 5, 5)), ("Y", "M44 56H56L50 67Z"), ("S", "M38 73L44 69 50 73 56 69 62 73 56 78 50 74 44 78Z")]),
        ["frog"] = ("Frog", [("W2", E(33, 34, 13, 13)), ("W", E(50, 58, 33, 25)), ("D2", E(33, 34, 6, 6)), ("D", "M30 60C38 73 62 73 70 60L72 62C64 78 36 78 28 62Z"), ("P2", E(26, 60, 5, 3.5))]),
        ["penguin"] = ("Penguin", [("D", E(50, 53, 30, 33)), ("W", "M50 42C58 28 76 38 72 56 69 74 62 84 50 84S31 74 28 56C24 38 42 28 50 42Z"), ("D2", E(39, 50, 4, 5)), ("Y", "M42 57H58L50 67Z")]),
        ["octopus"] = ("Octopus", [("W", "M50 18C70 18 78 34 76 50 75 60 86 64 84 74 82 80 74 78 72 72 72 82 60 86 58 74 56 86 44 86 42 74 40 86 28 82 28 72 26 78 18 80 16 74 14 64 25 60 24 50 22 34 30 18 50 18Z"), ("D2", E(40, 46, 4.5, 6)), ("P2", E(31, 55, 4, 3)), ("D", "M44 56C47 60 53 60 56 56L57.5 57.5C54 63 46 63 42.5 57.5Z")]),
        ["ghost"] = ("Ghost", [("W", "M50 16C68 16 78 30 78 48V82L69 75 60 83 50 75 40 83 31 75 22 82V48C22 30 32 16 50 16Z"), ("D2", E(39, 46, 5, 7)), ("D", E(50, 61, 5, 6))]),
        ["robot"] = ("Robot", [("W", "M48 14H52V28H48Z"), ("Y", E(50, 15, 5, 5)), ("S2", "M14 48H22V64H14Z"), ("W", "M30 28H70A8 8 0 0 1 78 36V72A8 8 0 0 1 70 80H30A8 8 0 0 1 22 72V36A8 8 0 0 1 30 28Z"), ("D", "M33 38H67A5 5 0 0 1 72 43V53A5 5 0 0 1 67 58H33A5 5 0 0 1 28 53V43A5 5 0 0 1 33 38Z"), ("Y2", E(39, 48, 5, 5)), ("D", "M38 66H62V71H38Z")]),
        ["alien"] = ("Alien", [("W", "M50 16C72 16 82 32 78 50 74 68 60 84 50 84S26 68 22 50C18 32 28 16 50 16Z"), ("D2", "M28 44C36 42 46 50 46 60 36 62 27 54 28 44Z"), ("D", "M44 72H56V74.500H44Z")]),
        ["unicorn"] = ("Unicorn", [("Y", "M50 8L57 34H43Z"), ("W2", "M27 26L44 36 30 48Z"), ("W", "M50 30C66 30 72 42 70 54L64 78C60 86 40 86 36 78L30 54C28 42 34 30 50 30Z"), ("P", "M50 28C58 28 60 36 54 42 50 47 44 44 45 37 45 32 47 28 50 28Z"), ("S", "M36 68H64L62 78C58 84 42 84 38 78Z"), ("D2", E(39, 55, 4, 5)), ("D2", E(45, 75, 2, 2.5))]),
        ["rocket"] = ("Rocket", [("S2", "M34 52L20 68V80L36 70Z"), ("Y", "M42 74H58L50 94Z"), ("W", "M50 8C64 22 68 40 66 58L60 76H40L34 58C32 40 36 22 50 8Z"), ("D", E(50, 40, 9, 9)), ("S", E(50, 40, 6, 6))]),
        ["pad"] = ("Controller", [("W", "M32 32H68C82 32 88 50 88 64 88 78 76 80 70 70L65 62H35L30 70C24 80 12 78 12 64 12 50 18 32 32 32Z"), ("D", "M30 40H36V46H42V52H36V58H30V52H24V46H30Z"), ("S", E(68, 42, 4, 4)), ("Y", E(76, 49, 4, 4)), ("P", E(60, 49, 4, 4)), ("D", E(68, 56, 4, 4))]),
        ["popcorn"] = ("Popcorn", [("Y2", E(33, 34, 11, 11)), ("W2", E(42, 25, 11, 11)), ("Y", E(50, 34, 12, 12)), ("W", "M24 42H76L69 84H31Z"), ("P", "M34 42H43L45 84H38Z M57 42H66L62 84H55Z")]),
        ["crown"] = ("Crown", [("Y", "M18 34L34 48 50 22 66 48 82 34 75 70H25Z"), ("Y", "M25 74H75V81H25Z"), ("P", E(50, 58, 5, 6)), ("W2", E(35, 60, 3.5, 4.5)), ("W2", E(18, 32, 4, 4)), ("W", E(50, 20, 4.5, 4.5))]),
        ["star"] = ("Star", [("Y", "M50 12L61 37 88 40 68 58 74 85 50 71 26 85 32 58 12 40 39 37Z"), ("D2", E(43, 50, 3, 4.5)), ("D", "M42 60C46 66 54 66 58 60L59.500 61.500C55 69 45 69 40.500 61.500Z")]),
        ["moon"] = ("Moon", [("Y", "M60 14C38 18 34 46 48 62 58 73 72 74 82 68 74 86 50 92 32 78 12 62 14 34 32 20 42 13 52 12 60 14Z"), ("W", "M72 24L75 33 84 36 75 39 72 48 69 39 60 36 69 33Z"), ("D", E(32, 48, 3, 4.5))]),
    };

    public static IReadOnlyList<string> All { get; } = [.. Drawn.Keys];

    private static readonly uint[] Tones = [0xE5A00D, 0xF2643D, 0xE0405E, 0xE255A1, 0x9B5DE5, 0x5B6CF0, 0x2F9BE8, 0x17A9A5, 0x2FA866, 0x86A82B, 0x8A6A52, 0x66707F];
    public static int Colours => Tones.Length;

    public static string Name(string face) => Drawn.TryGetValue(face, out var f) ? f.Name : "";

    public static Color Tone(int colour) { var t = Tones[Math.Abs(colour) % Tones.Length]; return Color.FromRgb((byte)(t >> 16), (byte)(t >> 8), (byte)t); }

    private static string E(double x, double y, double w, double h) => FormattableString.Invariant($"M{x - w} {y}A{w} {h} 0 1 1 {x + w} {y}A{w} {h} 0 1 1 {x - w} {y}Z");

    /// <summary>One that is not known, such as from a newer VibeCast, is only the circle with the first letter of the name.</summary>
    public static FrameworkElement Draw(string face, int colour, double size, string name = "")
    {
        var tone = Tone(colour);
        var shade = Mix(tone, Colors.Black, 0.28);
        var circle = new LinearGradientBrush(Mix(tone, Colors.White, 0.16), Mix(tone, Colors.Black, 0.2), 60);
        circle.Freeze();
        var canvas = new Canvas { Width = 100, Height = 100, Clip = new EllipseGeometry(new Point(50, 50), 50, 50) };
        canvas.Children.Add(new Ellipse { Width = 100, Height = 100, Fill = circle });
        if (!Drawn.TryGetValue(face, out var parts))
        {
            var letter = Ui.Label(name.Length > 0 ? name[..1].ToUpperInvariant() : "?", 52, Brushes.White, true);
            (letter.Width, letter.TextAlignment) = (100, TextAlignment.Center);
            Canvas.SetTop(letter, 12);
            canvas.Children.Add(letter);
        }
        else
            foreach (var (paint, shape) in parts.Parts)
            {
                var fill = new SolidColorBrush(paint[0] switch { 'W' => Color.FromRgb(0xFA, 0xFA, 0xFC), 'D' => Color.FromRgb(0x1B, 0x1E, 0x26), 'P' => Color.FromRgb(0xFF, 0x8F, 0xA3), 'Y' => Color.FromRgb(0xFF, 0xCE, 0x4A), _ => shade });
                fill.Freeze();
                var g = Geometry.Parse(shape);
                canvas.Children.Add(new Path { Data = g, Fill = fill });
                if (paint.EndsWith('2')) canvas.Children.Add(new Path { Data = g, Fill = fill, RenderTransform = new MatrixTransform(-1, 0, 0, 1, 100, 0) });
            }
        // The drawing keeps a little distance from the edge.
        for (var i = 1; i < canvas.Children.Count; i++)
            if (canvas.Children[i] is Path p) p.RenderTransform = new MatrixTransform(p.RenderTransform.Value * new Matrix(0.8, 0, 0, 0.8, 10, 10));
        return new Viewbox { Width = size, Height = size, Child = canvas };
    }

    /// <summary>The icon that comes closest to a character, for a VibeCast that only knows icons.</summary>
    public static string Near(string character) => character.Split(':')[0] is var who && Drawn.ContainsKey(who) ? who : who switch { "koala" => "bear", "raccoon" => "panda", "axolotl" => "octopus", "dragon" => "frog", _ => All[0] };

    /// <summary>The flat icon of a character, for as long as the character itself can't be drawn.</summary>
    internal static FrameworkElement Icon(string character, int colour, double size) => Draw(Near(character), colour, size);

    /// <summary>Somebody's character looking out of a circle in their colour. It moves while it can be seen. Since version 16.</summary>
    public static FrameworkElement Of(Person who, double size, AvatarAct act = AvatarAct.Idle) => Of(who, size, act, out _);

    internal static FrameworkElement Of(Person who, double size, AvatarAct act, out AvatarView view)
    {
        var tone = Tone(who.Colour);
        var fill = new LinearGradientBrush(Mix(tone, Colors.White, 0.30), Mix(tone, Colors.Black, 0.30), 60);
        fill.Freeze();
        // Ears may stand out over it, but below, the circle ends it.
        var round = new CombinedGeometry(GeometryCombineMode.Union, new EllipseGeometry(new Point(size / 2, size / 2), size / 2, size / 2), new RectangleGeometry(new Rect(0, -size * 0.1, size, size * 0.6)));
        round.Freeze();
        view = new AvatarView(who, size, size) { Frame = AvatarFrame.Head, Rate = 30 };
        view.Tell(a => (a.Act, a.Seated) = (act, false));
        return new Grid
        {
            Width = size, Height = size,
            Children = { new Ellipse { Fill = fill }, new Grid { Clip = round, Children = { view } } },
        };
    }

    private static Color Mix(Color a, Color b, double by) => Color.FromRgb((byte)(a.R + (b.R - a.R) * by), (byte)(a.G + (b.G - a.G) * by), (byte)(a.B + (b.B - a.B) * by));
}
