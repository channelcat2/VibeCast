using System.Windows;
using System.Windows.Media;

namespace VibeCast;

/// <summary>
/// What a look has at the edges of its panels, from a garland to a row of grass. It stands still, stays out from under the words as far as there is room, and
/// is fainter over a film or a game. A panel is painted rarely, so none of this is kept.
/// </summary>
internal static class LookPaint
{
    /// <summary>What lies under the panel and looks out around it.</summary>
    public static void Behind(DrawingContext dc, Rect r, double round)
    {
        var look = Theming.Now;
        if (look.Touches.Length == 0 || r.Width < 60 || r.Height < 40) return;
        if (look.Touch == LookTouch.Paper)
            foreach (var i in new[] { 2, 1 })
            {
                var sheet = r;
                sheet.Inflate(-7 * i, 0);
                sheet.Offset(0, 6 * i);
                dc.DrawGeometry(Solid(look.Touches[i], Theming.Quiet ? 0.6 : 1), new Pen(Solid(Colors.Black, 0.35), 1.5), Theming.Outline(sheet, round));
            }
        if (look.Touch == LookTouch.Neon && !Theming.Quiet)
            foreach (var (wide, how) in new[] { (15.0, 0.10), (8.0, 0.16) }) dc.DrawGeometry(null, new Pen(Solid(look.Touches[0], how), wide), Theming.Outline(r, round));
    }

    public static void Inside(DrawingContext dc, Rect r, double round)
    {
        var look = Theming.Now;
        var t = look.Touches;
        if (t.Length == 0 || r.Width < 60 || r.Height < 40) return;
        var how = Theming.Quiet ? 0.45 : 1.0;
        var dice = new Random(7); // The same each time.
        dc.PushClip(Theming.Outline(r, round));
        dc.PushOpacity(how);
        switch (look.Touch)
        {
            case LookTouch.Silk:
                foreach (var (at, wide, k) in new[] { (0.0, 90.0, 0), (0.16, 46.0, 1), (0.30, 70.0, 2) })
                {
                    var x = r.Right - r.Width * (0.06 + at * 0.8);
                    dc.DrawGeometry(null, new Pen(Solid(t[k], 0.075), wide), Curve(new(x + 160, r.Top - 60), new(x - 40, r.Top + r.Height * 0.3), new(x + 120, r.Top + r.Height * 0.6), new(x - 120, r.Bottom + 60)));
                }
                Glint(dc, r, t[1], 0.55);
                break;

            case LookTouch.Aurora:
                // A curtain that hangs from the top edge.
                var high = Math.Min(86, r.Height * 0.5);
                foreach (var (k, left, right) in new[] { (0, 1.0, 0.0), (1, 0.0, 1.0) })
                {
                    dc.PushOpacityMask(new LinearGradientBrush([new(Thin(Colors.Black, left), 0.2), new(Thin(Colors.Black, right), 0.85)], 0));
                    dc.DrawRectangle(Fade(t[k], 0.32, 90), null, new Rect(r.Left, r.Top, r.Width, high));
                    dc.Pop();
                }
                Glint(dc, r, t[0], 0.9, t[1]);
                for (var i = 0; i < 9; i++) Star(dc, r, dice, t[2]);
                break;

            case LookTouch.Paper:
                // Hills cut from paper, one behind the other.
                var tall = Slim(r) ? 15 : 24;
                foreach (var (k, up, wave, shift) in new[] { (3, 1.0, 330.0, 0.0), (4, 0.6, 250.0, 1.9) })
                {
                    var hill = Hills(r, tall * up, wave, shift);
                    dc.PushTransform(new TranslateTransform(0, -2.5));
                    dc.DrawGeometry(Solid(Colors.Black, 0.28), null, hill);
                    dc.Pop();
                    dc.DrawGeometry(Solid(t[k], 0.9), null, hill);
                }
                break;

            case LookTouch.Lights:
                Garland(dc, r, t, round);
                break;

            case LookTouch.Embers:
                dc.DrawRectangle(new RadialGradientBrush(Thin(t[0], 0.34), Thin(t[0], 0)) { Center = new(0.5, 1.1), GradientOrigin = new(0.5, 1.1), RadiusX = 0.62, RadiusY = Math.Min(1, 130 / r.Height) }, null, r);
                for (var i = 0; i < r.Width / 90; i++)
                {
                    var (x, y, size) = (r.Left + dice.NextDouble() * r.Width, r.Bottom - Math.Pow(dice.NextDouble(), 1.6) * (Slim(r) ? 9 : 44) - 4, 1.2 + dice.NextDouble() * 1.8);
                    dc.DrawEllipse(Solid(t[1], 0.16), null, new(x, y), size * 2.6, size * 2.6);
                    dc.DrawEllipse(Solid(t[1], 0.85), null, new(x, y), size, size);
                }
                Glint(dc, r, t[1], 0.5);
                break;

            case LookTouch.Pixels:
                // Light from above, and grass on earth along the lower edge.
                var dot = Slim(r) ? 4.0 : 6;
                dc.DrawRectangle(Solid(Colors.White, 0.16), null, new Rect(r.Left, r.Top + 2, r.Width, dot));
                var ground = r.Bottom - 2 * dot;
                dc.DrawRectangle(Solid(t[1], 1), null, new Rect(r.Left, ground, r.Width, 2 * dot));
                dc.DrawRectangle(Solid(t[0], 1), null, new Rect(r.Left, ground - dot, r.Width, dot));
                for (var x = r.Left; x < r.Right; x += dot)
                {
                    var roll = dice.Next(9);
                    if (roll < 4) dc.DrawRectangle(Solid(t[0], 1), null, new Rect(x, ground, dot + 0.3, dot)); // Hangs over the earth.
                    if (roll == 5 && !Slim(r)) dc.DrawRectangle(Solid(t[0], 1), null, new Rect(x, ground - 2 * dot, dot, dot));
                    if (roll == 7) dc.DrawRectangle(Solid(t[2], 1), null, new Rect(x, ground + dot, dot, dot));
                }
                break;

            case LookTouch.Neon:
                var tube = r;
                tube.Inflate(-7, -7);
                if (tube.IsEmpty) break;
                // The second tube runs along two corners only.
                dc.PushOpacityMask(new LinearGradientBrush([new(Colors.Black, 0), new(Colors.Transparent, 0.32), new(Colors.Transparent, 0.68), new(Colors.Black, 1)], new Point(0, 0), new Point(1, 1)));
                foreach (var (wide, part) in new[] { (7.0, 0.20), (2.0, 0.95) }) dc.DrawGeometry(null, new Pen(Solid(t[1], part), wide), Theming.Outline(tube, Math.Max(4, round - 7)));
                dc.Pop();
                break;

            case LookTouch.Marquee:
                foreach (var y in new[] { r.Top + 9, r.Bottom - 9 })
                    for (var (x, i) = (r.Left + round, 0); x <= r.Right - round + 1; x += (r.Width - 2 * round) / Math.Max(1, Math.Floor((r.Width - 2 * round) / 34)), i++)
                        Bulb(dc, new(x, y), 2.6, t[i % 2]);
                break;

            case LookTouch.Beam:
                // The light of the tower goes out over the water.
                var from = new Point(r.Left + 26, r.Top - 8);
                dc.DrawGeometry(new RadialGradientBrush(Thin(t[0], 0.20), Thin(t[0], 0)) { MappingMode = BrushMappingMode.Absolute, Center = from, GradientOrigin = from, RadiusX = Math.Min(900, r.Width * 0.8), RadiusY = Math.Min(900, r.Width * 0.8) },
                    null, Shape(from, new(r.Left + r.Width * 0.9, r.Top + 6), new(r.Left + r.Width * 0.9, r.Top + Math.Min(r.Height * 0.55, 190))));
                foreach (var (k, up, wave, shift) in new[] { (1, 0.9, 120.0, 0.0), (2, 0.5, 90.0, 1.2) }) dc.DrawGeometry(Solid(t[k], 0.55), null, Hills(r, (Slim(r) ? 11 : 16) * up, wave, shift));
                break;

            case LookTouch.Ridges:
                foreach (var (k, up, step) in new[] { (0, 1.0, 74.0), (1, 0.55, 52.0) })
                {
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        var most = (Slim(r) ? 16 : 44) * up;
                        c.BeginFigure(new(r.Left, r.Bottom), true, true);
                        for (var (x, i) = (r.Left, 0); x < r.Right + step; x += step * (0.5 + dice.NextDouble() * 0.6), i++) c.LineTo(new(x, r.Bottom - most * (i % 2 == 0 ? 0.25 + 0.2 * dice.NextDouble() : 0.6 + 0.4 * dice.NextDouble())), true, false);
                        c.LineTo(new(r.Right + step, r.Bottom), true, false);
                    }
                    dc.DrawGeometry(Solid(t[k], 0.5), null, g);
                }
                Glint(dc, r, t[2], 0.6);
                break;

            case LookTouch.Dial:
                // The scale of an instrument along the top.
                for (var (x, i) = (r.Left + round + (r.Width - 2 * round) % 75 / 2, 0); x <= r.Right - round - (r.Width - 2 * round) % 75 / 2 + 1; x += 15, i++)
                    dc.DrawRectangle(Solid(i % 10 == 5 ? t[1] : t[0], i % 5 == 0 ? 0.8 : 0.38), null, new Rect(x, r.Top + 3, i % 5 == 0 ? 2 : 1.4, i % 5 == 0 ? 11 : 6));
                break;

            case LookTouch.Ring:
                var near = Slim(r) ? 0.5 : 1; // The rings keep to the corner.
                var middle = new Point(r.Right - Math.Min(120, r.Width * 0.1), r.Top - 40);
                dc.PushTransform(new RotateTransform(-16, middle.X, middle.Y));
                foreach (var (wide, size, k, part) in new[] { (16.0, 330.0, 0, 0.15), (5.0, 352.0, 1, 0.2), (26.0, 385.0, 0, 0.10), (3.0, 412.0, 1, 0.22) }) dc.DrawEllipse(null, new Pen(Solid(t[k], part), wide * near), middle, size * near, size * near * 0.34);
                dc.Pop();
                for (var i = 0; i < 12; i++) Star(dc, r, dice, t[2]);
                break;
        }
        dc.Pop();
        dc.Pop();
    }

    /// <summary>What a highlight has on top of its colour.</summary>
    public static void Lit(DrawingContext dc, Rect r, double round)
    {
        if (Theming.Now.Touch != LookTouch.Pixels || r.Height < 30) return;
        dc.PushClip(Theming.Outline(r, round));
        dc.DrawRectangle(Solid(Colors.White, 0.55), null, new Rect(r.Left, r.Top, r.Width, 5));
        dc.DrawRectangle(Solid(Colors.Black, 0.28), null, new Rect(r.Left, r.Bottom - 5, r.Width, 5));
        dc.Pop();
    }

    // ---- Parts ----

    /// <summary>Most panels have words close to the edge.</summary>
    private static bool Slim(Rect r) => r.Height < 600 || r.Width < 700;

    /// <summary>A thin line of light along the top edge, brightest in its middle.</summary>
    private static void Glint(DrawingContext dc, Rect r, Color c, double how, Color? end = null) => dc.DrawRectangle(new LinearGradientBrush([new(Thin(c, 0), 0.04), new(Thin(c, how), 0.35), new(Thin(end ?? c, how), 0.65), new(Thin(end ?? c, 0), 0.96)], 0), null, new Rect(r.Left, r.Top, r.Width, 2.5));

    private static void Star(DrawingContext dc, Rect r, Random dice, Color c)
    {
        var size = 0.8 + dice.NextDouble() * 0.9;
        dc.DrawEllipse(Solid(c, 0.25 + dice.NextDouble() * 0.45), null, new(r.Left + dice.NextDouble() * r.Width, r.Top + dice.NextDouble() * (Slim(r) ? 15 : 60)), size, size);
    }

    private static void Bulb(DrawingContext dc, Point at, double size, Color c)
    {
        dc.DrawEllipse(Solid(c, 0.20), null, at, size * 2.8, size * 2.8);
        dc.DrawEllipse(Solid(c, 1), null, at, size, size);
        dc.DrawEllipse(Solid(Colors.White, 0.7), null, new(at.X - size * 0.25, at.Y - size * 0.3), size * 0.4, size * 0.4);
    }

    private static void Garland(DrawingContext dc, Rect r, Color[] colours, double round)
    {
        var (from, to) = (r.Left + round * 0.5, r.Right - round * 0.5);
        var swags = Math.Max(1, (int)Math.Round((to - from) / 190));
        var (wide, deep, bulbs) = ((to - from) / swags, Math.Min(13, r.Height * 0.12), 5);
        var wire = new Pen(Solid(Colors.White, 0.28), 1.5);
        for (var s = 0; s < swags; s++)
        {
            Point At(double t) => new(from + (s + t) * wide, r.Top + 2 + deep * 4 * t * (1 - t));
            for (var i = 0; i < 12; i++) dc.DrawLine(wire, At(i / 12.0), At((i + 1) / 12.0));
            for (var i = 0; i < bulbs; i++) { var p = At((i + 0.5) / bulbs); Bulb(dc, new(p.X, p.Y + 3), 3, colours[(s * bulbs + i) % colours.Length]); }
        }
    }

    private static Geometry Hills(Rect r, double high, double wave, double shift)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(r.Left, r.Bottom), true, true);
            for (var x = r.Left; x < r.Right + 12; x += 12) c.LineTo(new(x, r.Bottom - high * (0.62 + 0.38 * Math.Sin((x - r.Left) / wave * Math.Tau + shift + 0.7 * Math.Sin((x - r.Left) / wave * 2.1)))), true, true);
            c.LineTo(new(r.Right + 12, r.Bottom), true, false);
        }
        return g;
    }

    private static Geometry Curve(Point a, Point b, Point c, Point d) { var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(a, false, false); o.BezierTo(b, c, d, true, false); } return g; }
    private static Geometry Shape(Point a, params Point[] rest) { var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(a, true, true); foreach (var p in rest) o.LineTo(p, true, false); } return g; }
    private static Color Thin(Color c, double how) => Color.FromArgb((byte)(how * 255), c.R, c.G, c.B);
    private static SolidColorBrush Solid(Color c, double how) { var b = new SolidColorBrush(Thin(c, how)); b.Freeze(); return b; }
    private static LinearGradientBrush Fade(Color c, double how, double angle) => new(Thin(c, how), Thin(c, 0), angle);
}
