using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A drawing of a controller, by its kind. Its buttons light up. Since version 5.</summary>
public sealed class PadPicture : Viewbox
{
    private const double Wide = 800, High = 530;
    private readonly Canvas _canvas = new() { Width = Wide, Height = High };
    private readonly Dictionary<PadButton, (Shape Shape, Brush Calm)> _buttons = [];

    private static Brush Solid(uint rgb) { var b = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)); b.Freeze(); return b; }
    private static Brush Slope(uint from, uint to) { var b = new LinearGradientBrush(Color.FromRgb((byte)(from >> 16), (byte)(from >> 8), (byte)from), Color.FromRgb((byte)(to >> 16), (byte)(to >> 8), (byte)to), 90); b.Freeze(); return b; }

    /// <summary>What a kind of controller is called.</summary>
    public static string NameOf(PadStyle s) => s switch
    {
        PadStyle.PlayStation5 => "PlayStation 5 controller", PadStyle.PlayStation4 => "PlayStation 4 controller", PadStyle.PlayStation3 => "PlayStation 3 controller", PadStyle.Switch => "Switch Pro Controller",
        PadStyle.Xbox => "Xbox controller", PadStyle.Xbox360 => "Xbox 360 controller", _ => "Controller",
    };

    public PadPicture(PadStyle style)
    {
        Child = _canvas;
        var playStation = style is PadStyle.PlayStation5 or PadStyle.PlayStation4 or PadStyle.PlayStation3;
        var white = style is PadStyle.PlayStation5 or PadStyle.Xbox360 or PadStyle.Other;
        var body = white ? Slope(0xF1F2F5, 0xBFC2CC) : style == PadStyle.Xbox ? Slope(0x3B3D46, 0x24252C) : Slope(0x4A4C57, 0x2C2D35);
        Brush key = white ? Solid(0xCDD0DA) : Solid(0x17181D), stick = Solid(0x15161A), ring = Solid(0x34363F), shoulder = white ? Solid(0xA9ACB8) : Solid(0x5A5C69), trigger = white ? Solid(0x8B8E9C) : Solid(0x44464F), ink = white ? Solid(0x4C4E5A) : Brushes.White;

        foreach (var (left, right, y, h, fill) in new[] { (PadButton.LeftTrigger, PadButton.RightTrigger, 2.0, 70.0, trigger), (PadButton.LeftShoulder, PadButton.RightShoulder, 42.0, 60.0, shoulder) })
        {
            var w = left == PadButton.LeftTrigger ? 104 : 140;
            Button(left, new Rectangle { Width = w, Height = h, RadiusX = 24, RadiusY = 24 }, 208 - w / 2, y, fill);
            Button(right, new Rectangle { Width = w, Height = h, RadiusX = 24, RadiusY = 24 }, 592 - w / 2, y, fill);
            foreach (var (b, x) in new[] { (left, 208.0), (right, 592.0) }) Word(PadNames.Of(style, b), 21, white ? Solid(0x2A2B33) : Brushes.White, x, y + 18);
        }
        var half = Geometry.Parse(style switch
        {
            PadStyle.PlayStation5 => "M401 78H240C168 78 134 100 120 148C96 230 60 345 62 430C64 490 110 515 150 495C195 470 205 400 245 372H401Z",
            PadStyle.PlayStation4 or PadStyle.PlayStation3 => "M401 90H262C244 74 186 72 166 92C124 122 92 250 75 350C60 440 70 500 115 505C165 510 185 432 228 382C240 368 262 362 401 362Z",
            PadStyle.Switch => "M401 78H280C222 64 166 78 142 114C110 182 80 300 75 380C70 450 85 498 125 492C175 485 195 432 244 404C290 382 340 382 401 382Z",
            _ => "M401 82H305C286 64 214 58 178 84C130 116 85 250 70 360C58 450 75 502 120 502C170 502 200 432 257 394C290 374 340 372 401 372Z",
        });
        var mirrored = half.Clone();
        mirrored.Transform = new ScaleTransform(-1, 1, Wide / 2, 0);
        Add(new Path { Data = Geometry.Combine(half, mirrored, GeometryCombineMode.Union, null), Fill = body });

        if (style == PadStyle.PlayStation5)
        {
            Add(new Path { Data = Geometry.Parse("M282 78H518L506 214C500 232 520 372 560 372H240C280 372 300 232 294 214Z"), Fill = Solid(0x2C2D36) });
            Add(new Path { Data = Geometry.Parse("M288 78H512L501 196A20 20 0 0 1 481 214H319A20 20 0 0 1 299 196Z"), Fill = body });
        }
        else if (style == PadStyle.PlayStation4) Add(new Rectangle { Width = 216, Height = 116, RadiusX = 12, RadiusY = 12, Fill = Solid(0x1F2026), Stroke = Solid(0x5A5C69), StrokeThickness = 2 }, 292, 96);
        else if (style == PadStyle.Xbox) Add(new Ellipse { Width = 56, Height = 56, Fill = Solid(0x4A4C57) }, 372, 96);

        // Sticks beside each other on a PlayStation, and one above the cross on the others.
        var (cross, first, second, faces) = playStation ? (new Point(196, 182), new Point(296, 296), new Point(504, 296), new Point(604, 182)) : (new Point(302, 292), new Point(200, 178), new Point(500, 292), new Point(600, 178));
        foreach (var (b, at) in new[] { (PadButton.LeftStick, first), (PadButton.RightStick, second) })
        {
            Add(new Ellipse { Width = 104, Height = 104, Fill = ring }, at.X - 52, at.Y - 52);
            Button(b, new Ellipse { Width = 74, Height = 74 }, at.X - 37, at.Y - 37, stick);
        }
        Add(new Rectangle { Width = 36, Height = 36, Fill = key }, cross.X - 18, cross.Y - 18);
        const string arm = "M0 40V7A7 7 0 0 1 7 0H29A7 7 0 0 1 36 7V40Z";
        foreach (var (b, turn, x, y) in new[] { (PadButton.Up, 0, 0.0, -36.0), (PadButton.Right, 90, 36.0, 0.0), (PadButton.Down, 180, 0.0, 36.0), (PadButton.Left, 270, -36.0, 0.0) })
            Button(b, new Path { Data = Geometry.Parse(arm), RenderTransform = new RotateTransform(turn, 18, 20) }, cross.X - 18 + x, cross.Y - 20 + y, key);
        foreach (var (b, x, y) in new[] { (PadButton.South, 0, 48), (PadButton.East, 48, 0), (PadButton.West, -48, 0), (PadButton.North, 0, -48) })
        {
            Button(b, new Ellipse { Width = 54, Height = 54 }, faces.X + x - 27, faces.Y + y - 27, key);
            var sign = PadGlyph.Sign(style, b, 40, style == PadStyle.PlayStation5 ? Solid(0x7A7D8A) : null);
            sign.IsHitTestVisible = false;
            Add(sign, faces.X + x - 20, faces.Y + y - 20);
        }
        var (view, menu, guide) = style switch
        {
            PadStyle.PlayStation5 => (new Point(268, 112), new Point(532, 112), new Point(400, 296)),
            PadStyle.PlayStation4 or PadStyle.PlayStation3 => (new Point(272, 122), new Point(528, 122), new Point(400, 296)),
            PadStyle.Switch => (new Point(318, 132), new Point(482, 132), new Point(452, 192)),
            _ => (new Point(350, 184), new Point(450, 184), new Point(400, 124)),
        };
        foreach (var (b, at) in new[] { (PadButton.View, view), (PadButton.Menu, menu) })
            if (playStation) Button(b, new Rectangle { Width = 15, Height = 34, RadiusX = 7, RadiusY = 7 }, at.X - 7.5, at.Y - 17, style == PadStyle.PlayStation5 ? Solid(0x9DA0AD) : key);
            else
            {
                Button(b, new Ellipse { Width = 36, Height = 36 }, at.X - 18, at.Y - 18, key);
                if (style is PadStyle.Xbox or PadStyle.Switch) Add(PadGlyph.Sign(style, b, 32, ink), at.X - 16, at.Y - 16);
            }
        Button(PadButton.Guide, new Ellipse { Width = 40, Height = 40 }, guide.X - 20, guide.Y - 20, playStation ? Solid(0x34363F) : style == PadStyle.Switch ? key : Solid(0xE9EAEE));
    }

    private void Add(UIElement e, double x = 0, double y = 0) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); _canvas.Children.Add(e); }
    private void Button(PadButton b, Shape s, double x, double y, Brush calm)
    {
        s.Fill = calm;
        _buttons[b] = (s, calm);
        Add(s, x, y);
    }
    private void Word(string word, double size, Brush ink, double x, double y)
    {
        var t = Ui.Label(word, size, ink, true);
        t.TextWrapping = TextWrapping.NoWrap;
        t.Measure(new Size(200, 100));
        // The upper of the two looks out from behind the other, so its word is near its top.
        Add(t, x - t.DesiredSize.Width / 2, y > 40 ? y - 13 : y - 12);
    }

    /// <summary>Lights the buttons that are held: a bit for each <see cref="PadButton"/>.</summary>
    public void Light(uint held)
    {
        foreach (var (b, (s, calm)) in _buttons) s.Fill = (held & 1u << (int)b) != 0 ? Ui.Accent : calm;
    }
}
