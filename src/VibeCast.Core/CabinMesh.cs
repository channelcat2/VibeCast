using System.Numerics;

namespace VibeCast.Core;

/// <summary>What the inside of a cockpit is made of. The numbers are those in planes.hlsl, and go on after <see cref="Stuff"/>.</summary>
public enum Inside { Lining = 32, Padded, Panel, Screen, Switches, Grip, Knob, Seat, Floor, Red, Glass, Steel }

/// <summary>What a screen or a gauge shows.</summary>
public enum Dial { Flying, Map, Engines, Systems, Autopilot, Computer, Speed = 10, Horizon, Height, Turn, Compass, Climb, Small, Radio = 20, HeadUp }

/// <summary>
/// The cockpit of a type of aircraft as one sees it from between the pilots: the same hull and windows as outside, and within them what each family has: large screens or
/// round gauges, a yoke, a stick at the side or one between the knees.
/// </summary>
public static class CabinMesh
{
    /// <summary>Where one sits, in metres from the middle of the aircraft.</summary>
    public static Vector3 Seat(Airframe a) => Sizes.Of(a).Seat;

    public static PlaneMesh Of(Airframe a) => new Maker(a).Make();

    /// <summary>The measures of the room, which follow from the hull and its windows.</summary>
    private sealed class Sizes
    {
        public required HullShape Hull; public required Airframe A;
        /// <summary>Where the eyes of the pilots are, from the nose, and how high.</summary>
        public double Eye, High;
        /// <summary>The lower and the upper edge of the windows in front, half of the room's width, and how large everything is for that.</summary>
        public double Low, Up, Half, K;
        public Vector3 Seat;
        public bool Small, Bubble, Fighter, Sail;

        public static Sizes Of(Airframe a)
        {
            var h = new HullShape(a);
            var front = h.Panes[0];
            var z = new Sizes { Hull = h, A = a, Eye = h.Eye, Low = Math.Min(front.Y0, front.Y1), Up = Math.Min(front.Y2, front.Y3), Small = h.Whole, Bubble = a.Nose == NoseShape.Bubble, Fighter = a.Nose == NoseShape.Fighter, Sail = a.Nose == NoseShape.Sail };
            z.High = z.Bubble ? a.High * 0.5 * 0.42 : z.Sail || z.Fighter ? z.Low + 0.30 : z.Low + (z.Up - z.Low) * (z.Small ? 0.62 : 0.55);
            z.Half = z.Wide(z.Eye, z.Low);
            z.K = Math.Clamp(z.Half / 1.25, 0.36, 1.12);
            z.Seat = z.V(z.Eye + (z.Sail || z.Fighter ? 0.05 : z.Small ? 0.30 : 0.56 * z.K), z.High + (z.Small ? 0.02 : 0.07), 0);
            return z;
        }
        public Vector3 V(double s, double y, double z) => new((float)(A.Length / 2 - s), (float)y, (float)z);
        /// <summary>How far the hull is from the middle, at this place and height.</summary>
        public double Wide(double s, double y)
        {
            var (lo, hi) = (0.02, Math.PI - 0.02);
            for (var i = 0; i < 30; i++) { var m = (lo + hi) / 2; if (Hull.At(s, m).Y > y) lo = m; else hi = m; }
            return Math.Max(Hull.At(s, lo).Z - 0.03, 0.02);
        }
        /// <summary>Where the upper line of the nose is as high as this.</summary>
        public double Front(double y)
        {
            var (lo, hi) = (Hull.From, Eye);
            for (var i = 0; i < 30; i++) { var m = (lo + hi) / 2; if (Hull.Top(m) < y) lo = m; else hi = m; }
            return hi;
        }
    }

    private sealed class Maker(Airframe a)
    {
        private readonly List<Corner> _corners = [];
        private readonly List<uint> _all = [];
        private readonly Sizes z = Sizes.Of(a);
        private double K => z.K;
        private Vector3 V(double s, double y, double w) => z.V(s, y, w);

        // ---- Building blocks ----

        private void Sheet(int rows, int cols, Func<double, double, Vector3> at, Func<double, double, Vector2> t, Inside stuff, double more, Vector3 to)
        {
            var first = (uint)_corners.Count;
            var p = new Vector3[rows, cols];
            for (var i = 0; i < rows; i++) for (var j = 0; j < cols; j++) p[i, j] = at(i / (rows - 1.0), j / (cols - 1.0));
            for (var i = 0; i < rows; i++) for (var j = 0; j < cols; j++)
            {
                var n = Vector3.Cross(p[Math.Min(i + 1, rows - 1), j] - p[Math.Max(i - 1, 0), j], p[i, Math.Min(j + 1, cols - 1)] - p[i, Math.Max(j - 1, 0)]);
                n = n.LengthSquared() < 1e-16f ? Vector3.UnitY : Vector3.Normalize(n);
                if (Vector3.Dot(n, to - p[i, j]) < 0) n = -n;
                _corners.Add(new() { P = p[i, j], N = n, T = t(i / (rows - 1.0), j / (cols - 1.0)), Stuff = (float)stuff, More = (float)more });
            }
            for (var i = 0; i < rows - 1; i++) for (var j = 0; j < cols - 1; j++)
            {
                var (k, l) = (first + (uint)(i * cols + j), first + (uint)((i + 1) * cols + j));
                _all.AddRange([k, l, k + 1, k + 1, l, l + 1]);
            }
        }

        /// <summary>A flat piece by its middle and by what goes to its right and up. Its places are measured in metres, or from 0 to 1 on a screen.</summary>
        private void Plate(Vector3 mid, Vector3 right, Vector3 up, Inside stuff, double more = 0, bool share = false, int each = 6)
        {
            var (w, h) = (right.Length(), up.Length());
            // A screen has to know how much wider than high it is.
            if (share && more is < 10 or >= 20) more += Math.Min(w / h, 19) / 20;
            Sheet(each, each, (v, u) => mid + right * (float)(u * 2 - 1) + up * (float)(1 - v * 2), (v, u) => share ? new((float)u, (float)v) : new((float)((u * 2 - 1) * w), (float)((v * 2 - 1) * h)), stuff, more, mid + Vector3.Cross(up, right) * -10 / (w * h));
        }

        private void Block(Vector3 mid, Vector3 x, Vector3 y, Vector3 w, Inside stuff, double more = 0)
        {
            foreach (var (n, u, v) in new[] { (x, w, y), (y, w, x), (w, x, y) })
                foreach (var side in new[] { -1f, 1f })
                    Sheet(3, 3, (i, j) => mid + n * side + u * (float)(j * 2 - 1) + v * (float)(1 - i * 2), (i, j) => new((float)((j * 2 - 1) * u.Length()), (float)((i * 2 - 1) * v.Length())), stuff, more, mid + n * side * 100);
        }
        private void Box(Vector3 mid, double s, double y, double w, Inside stuff, double more = 0) => Block(mid, new((float)s, 0, 0), new(0, (float)y, 0), new(0, 0, (float)w), stuff, more);

        private void Tube(IReadOnlyList<Vector3> way, Func<double, double> thick, Inside stuff, int around = 14)
        {
            // Through the points in a soft curve.
            var pts = new List<Vector3>();
            for (var i = 0; i < way.Count - 1; i++)
            {
                var (p0, p1, p2, p3) = (way[Math.Max(i - 1, 0)], way[i], way[i + 1], way[Math.Min(i + 2, way.Count - 1)]);
                for (var k = 0; k < 6; k++) pts.Add(Curve(p0, p1, p2, p3, k / 6f));
            }
            pts.Add(way[^1]);
            var first = (uint)_corners.Count;
            var last = Vector3.UnitZ;
            for (var i = 0; i < pts.Count; i++)
            {
                var d = Vector3.Normalize(pts[Math.Min(i + 1, pts.Count - 1)] - pts[Math.Max(i - 1, 0)]);
                var u = last - d * Vector3.Dot(last, d); u = u.LengthSquared() < 1e-6f ? Vector3.Normalize(Vector3.Cross(d, Vector3.UnitX + Vector3.UnitY)) : Vector3.Normalize(u); last = u;
                var v = Vector3.Cross(d, u); var r = (float)thick(i / (pts.Count - 1.0));
                for (var j = 0; j <= around; j++) { var (s, c) = MathF.SinCos(j * MathF.Tau / around); var n = u * c + v * s; _corners.Add(new() { P = pts[i] + n * r, N = n, T = new(j / (float)around, i / (pts.Count - 1f)), Stuff = (float)stuff }); }
            }
            for (var i = 0; i < pts.Count - 1; i++) for (var j = 0; j < around; j++)
            {
                var (k, l) = (first + (uint)(i * (around + 1) + j), first + (uint)((i + 1) * (around + 1) + j));
                _all.AddRange([k, l, k + 1, k + 1, l, l + 1]);
            }
        }
        private static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) => 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - 3 * c + d - a) * t * t * t);
        private void Ball(Vector3 mid, double r, Inside stuff, double flat = 1)
        {
            var first = _corners.Count;
            Sheet(9, 15, (i, j) => { var (s, c) = Math.SinCos(i * Math.PI); var (sj, cj) = Math.SinCos(j * Math.Tau); return mid + new Vector3((float)(s * cj * r), (float)(c * r * flat), (float)(s * sj * r)); }, (i, j) => new((float)j, (float)i), stuff, 0, mid);
            for (var i = first; i < _corners.Count; i++) { var c = _corners[i]; c.N = Vector3.Normalize(c.P - mid); _corners[i] = c; }
        }

        // ---- The room ----

        private void Lining()
        {
            if (z.Bubble) { var tip = (z.Hull.Top(0.004) + z.Hull.Bottom(0.004)) / 2; Box(V(0.005, tip, 0), 0.002, (z.Hull.Top(0.004) - z.Hull.Bottom(0.004)) * 0.52, z.Hull.Half(0.004) * 1.02, Inside.Padded); } // The hull is open at its very tip.
            var (from, to) = (z.Bubble ? z.Hull.From + 0.002 : Math.Max(z.Front(z.Low - 0.25 * K) - 0.10, z.Hull.From + 0.02), z.Eye + (z.Small ? Math.Min(1.4, a.Length * 0.25) : 1.5));
            const int rows = 70, cols = 97;
            var first = _corners.Count;
            Sheet(rows, cols, (i, j) =>
            {
                var s = from + (to - from) * i; var (y, w) = z.Hull.At(s, j * Math.Tau);
                var mid = (z.Hull.Top(s) + z.Hull.Bottom(s)) / 2; var d = new Vector2((float)(y - mid), (float)w); var l = d.Length();
                var k = Math.Max(l - (z.Small ? 0.012f : 0.03f), 0.01f) / Math.Max(l, 0.01f);
                return V(s, mid + d.X * k, d.Y * k);
            }, (i, j) => new((float)(from + (to - from) * i), (float)j), Inside.Lining, 0, V(z.Eye, z.Low, 0));
            // The normals of the lining point into the room, whatever is in the way.
            for (var i = first; i < _corners.Count; i++) { var c = _corners[i]; var s = a.Length / 2 - c.P.X; var mid = (float)((z.Hull.Top(s) + z.Hull.Bottom(s)) / 2); if (Vector3.Dot(c.N, new Vector3(0, mid - c.P.Y, -c.P.Z)) < 0) c.N = -c.N; _corners[i] = c; }
            // Behind the seats.
            Sheet(12, 12, (i, j) => { var (y0, y1) = (z.Hull.Bottom(to), z.Hull.Top(to)); var y = y0 + (y1 - y0) * i; var w = z.Wide(to, Math.Clamp(y, y0 + 0.02, y1 - 0.02)); return V(to - 0.01, y, w * (j * 2 - 1)); }, (i, j) => new((float)j, (float)i), Inside.Floor, 0, V(z.Eye, z.High, 0));
        }

        private void Floor(double y)
        {
            var (from, to) = (z.Front(z.Low) - 0.1, z.Eye + 1.4); if (z.Bubble) from = z.Hull.From + 0.02;
            Sheet(20, 14, (i, j) => { var s = from + (to - from) * i; return V(s, Math.Max(y, z.Hull.Bottom(s) + 0.04), z.Wide(s, Math.Max(y, z.Hull.Bottom(s) + 0.06)) * (j * 2 - 1)); }, (i, j) => new((float)i, (float)j), Inside.Floor, 0, V(z.Eye, z.High, 0));
        }

        /// <summary>The padded top of the panel, from the windows to the pilots, with an edge that hangs over.</summary>
        private void Shield(double back, double y, double half, double hang, double bow = 0)
        {
            var front = z.Front(z.Low - 0.02) - 0.02;
            double Half(double s) => Math.Min(z.Wide(s, y), half + (back - s) * 0.5 + 0.0);
            Sheet(14, 30, (i, j) => { var u = j * 2 - 1; var s = front + (back + bow * u * u - front) * i; return V(s, y + 0.012 * Math.Sin(i * Math.PI) - 0.02 * i * i, Half(s) * u); }, (i, j) => new((float)(j * 2 - 1), (float)i), Inside.Padded, 0, V(z.Eye, y + 5, 0));
            // Its round edge.
            Sheet(8, 30, (i, j) => { var u = j * 2 - 1; var g = i * Math.PI * 0.62; var r = 0.022; return V(back + bow * u * u + r * Math.Sin(g), y - 0.02 - r + r * Math.Cos(g) - Math.Max(i - 0.75, 0) * 4 * hang, Half(back) * u); }, (i, j) => new((float)(j * 2 - 1), 1 + (float)i), Inside.Padded, 1, V(back + 5, y, 0));
        }

        private void Screen(Vector3 mid, Vector3 right, Vector3 up, Dial what)
        {
            var n = Vector3.Normalize(Vector3.Cross(up, right)); if (n.X > 0) n = -n; // To the pilots, who are behind.
            // A frame with soft edges, and the glass a bit above it.
            var edge = 0.011f; var (r1, u1) = (Vector3.Normalize(right), Vector3.Normalize(up));
            Block(mid + n * 0.002f, right + r1 * edge, up + u1 * edge, n * 0.007f, Inside.Grip, 1);
            Plate(mid + n * 0.0098f, right, up, Inside.Screen, (int)what, true, 5);
        }
        private void Gauge(Vector3 mid, Vector3 right, Vector3 up, Dial what, double seed = 0)
        {
            var n = Vector3.Normalize(Vector3.Cross(up, right)); if (n.X > 0) n = -n;
            // A ring around a disc.
            Sheet(5, 33, (i, j) => { var (s, c) = MathF.SinCos((float)j * MathF.Tau); var r = 1.0f + 0.16f * (float)i; return mid + (right * s + up * c) * r + n * (0.002f + 0.006f * MathF.Sin((float)i * MathF.PI)); }, (i, j) => new((float)j, (float)i), Inside.Grip, 1, mid + n * 5);
            Plate(mid + n * 0.0015f, right, up, Inside.Screen, (int)what + seed, true, 5);
        }

        /// <summary>The wheel of a yoke on what holds it. Large ones stand on a column, small ones come out of the panel.</summary>
        private void Yoke(double s, double y, double w, double size, bool column, double floor)
        {
            if (column) Tube([V(s - 0.10, floor, w), V(s - 0.07, (floor + y) / 2, w), V(s - 0.035, y - 0.02, w)], u => 0.034 * size * (1.25 - 0.4 * u), Inside.Grip);
            else Tube([V(s - 0.22, y, w), V(s - 0.02, y, w)], _ => 0.013, Inside.Steel);
            Block(V(s - 0.012, y, w), new Vector3(0.022f, 0.004f, 0) * (float)size, new Vector3(-0.004f, 0.034f, 0) * (float)size, new(0, 0, 0.062f * (float)size), Inside.Grip, 1);
            foreach (var side in new[] { -1, 1 })
            {
                Tube([V(s, y, w + side * 0.05 * size), V(s + 0.008, y - 0.012 * size, w + side * 0.12 * size), V(s + 0.012, y + 0.02 * size, w + side * 0.172 * size), V(s + 0.004, y + 0.09 * size, w + side * 0.178 * size), V(s - 0.012, y + 0.155 * size, w + side * 0.160 * size)], u => (0.0155 + 0.0035 * Math.Sin(u * 9)) * size, Inside.Grip);
                Ball(V(s - 0.012, y + 0.158 * size, w + side * 0.160 * size), 0.0195 * size, Inside.Grip);
                Box(V(s + 0.012, y + 0.142 * size, w + side * 0.158 * size), 0.012 * size, 0.008 * size, 0.007 * size, side < 0 ? Inside.Knob : Inside.Red);
            }
        }

        private void Stick(Vector3 foot, double high, double lean, double size)
        {
            var top = foot + new Vector3((float)(-lean), (float)high, 0);
            Tube([foot, Vector3.Lerp(foot, top, 0.45f) + new Vector3((float)(lean * 0.25), 0, 0), top - new Vector3(0, 0.10f * (float)size, 0)], _ => 0.013 * size, Inside.Steel);
            Ball(foot + new Vector3(0, 0.012f, 0), 0.045 * size, Inside.Padded, 0.7);
            Tube([top - new Vector3(0, 0.115f * (float)size, 0), top - new Vector3(-0.004f, 0.06f * (float)size, 0), top + new Vector3(0.006f, 0.0f, 0), top + new Vector3(0.016f, 0.030f * (float)size, 0)], u => (0.021 + 0.004 * Math.Sin(u * 14) + 0.004 * u) * size, Inside.Grip);
            Box(top + new Vector3(-0.012f, 0.026f * (float)size, 0), 0.007 * size, 0.007 * size, 0.008 * size, Inside.Red);
        }

        /// <summary>Something round and soft, between a ball and a box.</summary>
        private void Pillow(Vector3 mid, Vector3 x, Vector3 y, Vector3 w, Inside stuff, double round = 0.45)
        {
            static double P(double v, double e) => Math.Sign(v) * Math.Pow(Math.Abs(v), e);
            var first = _corners.Count;
            Sheet(17, 33, (i, j) => { var (sa, ca) = Math.SinCos((i - 0.5) * Math.PI); var (sb, cb) = Math.SinCos(j * Math.Tau); return mid + x * (float)(P(ca, round) * P(cb, round)) + y * (float)P(sa, round) + w * (float)(P(ca, round) * P(sb, round)); }, (i, j) => new((float)j, (float)i), stuff, 0, mid);
            for (var i = first; i < _corners.Count; i++) { var c = _corners[i]; if (Vector3.Dot(c.N, c.P - mid) < 0) c.N = -c.N; _corners[i] = c; }
        }

        private void Seats(double s, double low, double w)
        {
            var k = (float)Math.Max(K, z.Small ? 0.8 : 0.72); var high = z.High - low + (z.Small ? 0.02 : 0.08);
            foreach (var side in new[] { -1, 1 })
            {
                Pillow(V(s - 0.13 * k, low - 0.05, side * w), new(0.26f * k, 0.02f, 0), new(-0.01f, 0.07f, 0), new(0, 0, 0.235f * k), Inside.Seat);
                Pillow(V(s + 0.20 * k, low + high * 0.40, side * w), new(0.055f * k, 0.012f, 0), new(-0.075f * k, (float)high * 0.42f, 0), new(0, 0, 0.225f * k), Inside.Seat, 0.40);
                Pillow(V(s + 0.27 * k, low + high * 0.93, side * w), new(0.045f * k, 0.01f, 0), new(-0.012f * k, 0.085f * k, 0), new(0, 0, 0.125f * k), Inside.Seat);
                foreach (var e in new[] { -1, 1 })
                {
                    if (!z.Small) Pillow(V(s - 0.04 * k, low + 0.21 * k, side * w + e * 0.27 * k), new(0.19f * k, 0.01f, 0), new(0, 0.026f * k, 0), new(0, 0, 0.034f * k), Inside.Grip);
                }
            }
        }

        // ---- What each family has ----

        private void Large()
        {
            var modern = a.Deck == Deck.Modern; var airbus = a.Deck == Deck.Airbus; var classic = a.Deck == Deck.Classic; var business = a.Deck == Deck.Business;
            var side = airbus || modern && a.Id[0] != 'B' || a.Id.StartsWith("BCS");
            var y = z.Low - 0.035; var back = z.Eye - 0.60 * Math.Max(K, 0.8); var half = Math.Min(1.12 * K, z.Wide(back, y));
            var floor = y - 1.02 * Math.Max(K, 0.8);
            Shield(back, y, half, 0.0, 0.05 * K);
            // Autopilot, under the edge in the middle.
            var strip = 0.047 * Math.Max(K, 0.75);
            Block(V(back - 0.015, y - strip * 0.93, 0), new Vector3(0.05f, 0, 0), new Vector3(-0.008f, (float)strip, 0), new(0, 0, (float)(0.47 * K)), Inside.Grip, 1);
            Plate(V(back + 0.0385, y - strip * 0.93, 0), new(0, 0, (float)(0.455 * K)), new Vector3(-0.008f, (float)strip * 0.9f, 0), Inside.Screen, (int)Dial.Autopilot, true);
            foreach (var e in new[] { -1, 1 })
            {
                Box(V(back + 0.02, y - 0.026, e * 0.66 * K), 0.03, 0.024, 0.075 * K, Inside.Grip, 1);
                Plate(V(back + 0.052, y - 0.026, e * 0.66 * K), new(0, 0, 0.066f * (float)K), new(0, 0.019f, 0), Inside.Switches, 3);
            }
            // The panel itself.
            var top = y - 0.135 * Math.Max(K, 0.8); var tall = 0.44 * Math.Max(K, 0.72); var (ps, pt) = (back - 0.055, back + 0.035);
            var up = Vector3.Normalize(V(ps, top, 0) - V(pt, top - tall, 0)); var wide = Math.Min(z.Wide(back, top), half * 1.06);
            Vector3 On(double w, double down) => V(ps + (pt - ps) * down / tall, top - down, w);
            Sheet(16, 40, (i, j) => On(wide * (j * 2 - 1), tall * (i * 1.18 - 0.18)), (i, j) => new((float)(wide * (j * 2 - 1)), (float)(tall * (i * 1.18 - 0.18))), Inside.Panel, 0, V(z.Eye + 1, z.High, 0));
            Vector3 R(double w) => new(0, 0, (float)w); Vector3 U(double h) => up * (float)h;
            if (modern)
            {
                var (w, h) = (Math.Min(0.158 * K, 0.17), 0.112 * K);
                for (var i = 0; i < 4; i++) Screen(On((i - 1.5) * 0.355 * K * (a.Id[0] == 'B' && a.Id[1] == '7' ? 1.03 : 1), 0.17 * K), R(w), U(h), i switch { 0 or 3 => Dial.Flying, 1 => Dial.Map, _ => Dial.Engines });
                Screen(On(0, 0.385 * K), R(0.135 * K), U(0.062 * K), Dial.Computer);
            }
            else if (classic)
            {
                var r = 0.047 * K;
                foreach (var e in new[] { -1, 1 })
                {
                    Dial[] six = [Dial.Speed, Dial.Horizon, Dial.Height, Dial.Turn, Dial.Compass, Dial.Climb];
                    for (var i = 0; i < 6; i++) Gauge(On(e * 0.68 * K + (i % 3 - 1) * 0.128 * K, (0.095 + i / 3 * 0.135) * K), R(r * (i % 3 == 1 ? 1.12 : 1)), U(r * (i % 3 == 1 ? 1.12 : 1)), six[i]);
                    for (var i = 0; i < 3; i++) Gauge(On(e * 0.68 * K + (i - 1) * 0.095 * K, 0.345 * K), R(r * 0.62), U(r * 0.62), Dial.Small, 0.1 * i + 0.03);
                }
                var many = Math.Clamp(a.Engines, 2, 4);
                for (var j = 0; j < 4; j++) for (var i = 0; i < many; i++) Gauge(On((i - (many - 1) / 2.0) * 0.088 * K, (0.065 + j * 0.092) * K), R(0.034 * K), U(0.034 * K), Dial.Small, 0.1 * j + 0.01 * i);
            }
            else if (business)
            {
                var four = K > 0.72; var (w, h) = (four ? 0.115 * K : 0.150 * K, 0.128 * K); var n = four ? 5 : 3;
                for (var i = 0; i < n; i++) Screen(On((i - (n - 1) / 2.0) * (four ? 0.300 : 0.46) * K, 0.19 * K), R(w), U(h), i == 0 || i == n - 1 ? Dial.Flying : i == n / 2 ? Dial.Engines : Dial.Map);
            }
            else
            {
                var r = (airbus ? 0.092 : 0.098) * Math.Min(K, 1.05);
                foreach (var e in new[] { -1, 1 }) { Screen(On(e * 0.735 * K, 0.165 * K), R(r), U(r), Dial.Flying); Screen(On(e * 0.495 * K, 0.165 * K), R(r), U(r), Dial.Map); }
                Screen(On(0, 0.130 * K), R(r), U(r), Dial.Engines);
                Screen(On(0, 0.350 * K), R(r), U(r), Dial.Systems);
                Gauge(On(0.235 * K, 0.10 * K), R(0.030 * K), U(0.030 * K), Dial.Horizon);
                Box(On(0.245 * K, 0.27 * K), 0.012, 0.055 * K, 0.004, Inside.Steel); Ball(On(0.245 * K, 0.215 * K) + new Vector3(-0.03f, 0, 0), 0.021 * K, Inside.Knob);
            }
            // What else there is on it: clocks, lights and a row of switches below.
            foreach (var e in new[] { -1, 1 })
            {
                if (0.93 * K < wide - 0.05) Gauge(On(e * 0.905 * K, 0.10 * K), R(0.032 * K), U(0.032 * K), Dial.Small, 0.25);
                if (!classic) Plate(On(e * 0.62 * K, 0.365 * K) + new Vector3(-0.004f, 0, 0), R(0.20 * K), U(0.030 * K), Inside.Switches, 5);
                if (!modern && !classic && !business && e < 0) { Plate(On(-0.245 * K, 0.11 * K) + new Vector3(-0.004f, 0, 0), R(0.072 * K), U(0.036 * K), Inside.Switches, 3); Plate(On(-0.245 * K, 0.27 * K) + new Vector3(-0.004f, 0, 0), R(0.070 * K), U(0.085 * K), Inside.Switches, 5); }
            }
            // Between the pilots: computers, thrust, radios.
            var (p0, p1) = (pt - 0.02, z.Eye + 0.62 * K); var (h0, h1) = (top - tall + 0.03, top - tall - 0.10 * K); var pw = 0.205 * K;
            Vector3 Pedestal(double s, double w) => V(s, h0 + (h1 - h0) * Math.Clamp((s - p0) / (0.55 * K), 0, 1), w);
            Sheet(24, 10, (i, j) => Pedestal(p0 + (p1 - p0) * i, pw * (j * 2 - 1)), (i, j) => new((float)(pw * (j * 2 - 1)), (float)((p1 - p0) * i)), Inside.Switches, 1, V(z.Eye, z.High + 3, 0));
            foreach (var e in new[] { -1, 1 }) Sheet(4, 14, (i, j) => { var q = Pedestal(p0 + (p1 - p0) * j, e * pw); q.Y = (float)(q.Y + (floor - q.Y) * i); return q; }, (i, j) => new((float)j, (float)i), Inside.Panel, 1, V(z.Eye, floor, e * 9));
            var slope = Vector3.Normalize(Pedestal(p0 + 0.05, 0) - Pedestal(p0 + 0.15, 0)); var above = Vector3.Normalize(new Vector3(-slope.Y, slope.X, 0)); if (above.Y < 0) above = -above;
            if (!classic && !modern) foreach (var e in new[] { -1, 1 })
            {
                var m = Pedestal(p0 + 0.115 * K, e * 0.108 * K) + above * 0.006f;
                Plate(m, R(0.085 * K), slope * (float)(0.095 * K), Inside.Switches, 4); Plate(m + slope * (float)(0.040 * K) + above * 0.004f, R(0.062 * K), slope * (float)(0.042 * K), Inside.Screen, (int)Dial.Computer, true);
            }
            var levers = Math.Clamp(a.Engines, 2, 4); var ls = p0 + (classic || modern ? 0.17 : 0.30) * K;
            Block(Pedestal(ls + 0.02, 0) + above * 0.010f, slope * (float)(0.085 * K), above * (float)(0.018 * K), R(0.030 * K * levers + 0.012), Inside.Grip, 1);
            for (var i = 0; i < levers; i++)
            {
                var foot = Pedestal(ls + 0.02, (i - (levers - 1) / 2.0) * 0.058 * K); var head = foot + above * (float)(0.115 * K) + slope * (float)(0.050 * K);
                Tube([foot, Vector3.Lerp(foot, head, 0.5f), head], _ => 0.0085 * K, Inside.Steel);
                Tube([head - R(0.024 * K), head, head + R(0.024 * K)], u => 0.0165 * K * (0.8 + 0.2 * Math.Sin(u * Math.PI)), airbus || modern ? Inside.Grip : Inside.Knob);
            }
            // Flaps at the right and the speed brake at the left of them.
            foreach (var e in new[] { -1, 1 }) { var foot = Pedestal(ls + 0.07 * K, e * 0.160 * K); var head = foot + above * (float)(0.075 * K) - slope * (float)(0.02 * K); Tube([foot, head], _ => 0.006 * K, Inside.Steel); Box(head, 0.012 * K, 0.010 * K, 0.024 * K, Inside.Knob); }
            // Their controls.
            var at = 0.60 * K;
            foreach (var e in new[] { -1, 1 })
            {
                if (!side) Yoke(z.Eye - 0.36 * Math.Max(K, 0.8), y - 0.40 * Math.Max(K, 0.8), e * at, Math.Clamp(K * 1.02, 0.7, 1.08), true, floor);
                // A shelf along the wall, and there the stick of those that have one.
                var (c0, c1) = (back - 0.05, z.Eye + 0.9); var cy = y - 0.30 * Math.Max(K, 0.8);
                Sheet(5, 24, (i, j) => { var s = c0 + (c1 - c0) * j; var w = z.Wide(s, cy); return V(s, cy, e * (w - (w - Math.Min(0.93 * K, w - 0.03)) * i)); }, (i, j) => new((float)((c1 - c0) * j), (float)(i * 0.2)), Inside.Switches, 2, V(z.Eye, cy + 5, 0));
                Sheet(4, 24, (i, j) => { var s = c0 + (c1 - c0) * j; var w = Math.Min(0.93 * K, z.Wide(s, cy) - 0.03); return V(s, cy + (floor - cy) * i, e * w); }, (i, j) => new((float)j, (float)i), Inside.Panel, 1, V(z.Eye, cy, 0));
                if (side) { var w = (Math.Min(0.93 * K, z.Wide(z.Eye - 0.30, cy)) + z.Wide(z.Eye - 0.30, cy)) / 2; Stick(V(z.Eye - 0.27, cy, e * w), 0.17, 0.02, 0.95); }
            }
            Seats(z.Eye, floor + 0.40 * Math.Max(K, 0.8), at);
            // Switches overhead.
            var (o0, o1) = (z.Eye - 0.12 * K, z.Eye + 0.95 * K);
            var y0 = Math.Min(z.Up + 0.10 * K, z.Hull.Top(o0) - 0.07);
            Sheet(26, 14, (i, j) => { var s = o0 + (o1 - o0) * i; return V(s, Math.Min(y0 + (z.Hull.Top(o1) - 0.16 - y0) * Math.Pow(i, 0.6), z.Hull.Top(s) - 0.07), 0.36 * K * (j * 2 - 1)); }, (i, j) => new((float)(0.36 * K * (j * 2 - 1)), (float)((o1 - o0) * i)), Inside.Switches, 5, V(z.Eye, z.High - 2, 0));
            Floor(floor);
        }

        private void Light()
        {
            var glass = a.Id is "SR22" or "BE20" or "PC12" or "TBM9" or "BE58" || a.Form == PlaneForm.LowWing && a.Id is not ("P28A" or "SB20");
            var y = z.Low + 0.005; var back = z.Eye - 0.56; if (z.Front(z.Low) > back - 0.12) back = z.Front(z.Low) + 0.12;
            var half = z.Wide(back, y - 0.05); var floor = Math.Max(z.Hull.Bottom(z.Eye) + 0.05, y - 0.95);
            var tall = 0.33;
            Shield(back, y, half, 0, 0.03);
            Vector3 On(double w, double down) => V(back - 0.03 + 0.03 * down / tall, y - 0.055 - down, w);
            var up = Vector3.Normalize(On(0, 0) - On(0, tall));
            Sheet(14, 30, (i, j) => { var w = Math.Min(half, z.Wide(back, y - 0.055 - tall * i)); return On(w * (j * 2 - 1), tall * i); }, (i, j) => new((float)(half * (j * 2 - 1)), (float)(tall * i)), Inside.Panel, 0, V(z.Eye + 1, z.High, 0));
            Vector3 R(double w) => new(0, 0, (float)w); Vector3 U(double h) => up * (float)h;
            if (glass)
            {
                Screen(On(-0.50 * half, 0.110), R(0.36 * half), U(0.088), Dial.Flying); Screen(On(0.38 * half, 0.110), R(0.36 * half), U(0.088), Dial.Map);
                for (var i = 0; i < 3; i++) Gauge(On(-0.86 * half + i * 0.085, 0.262), R(0.031), U(0.031), new[] { Dial.Speed, Dial.Horizon, Dial.Height }[i]);
            }
            else
            {
                Dial[] six = [Dial.Speed, Dial.Horizon, Dial.Height, Dial.Turn, Dial.Compass, Dial.Climb];
                for (var i = 0; i < 6; i++) Gauge(On(-0.55 * half + (i % 3 - 1) * 0.098, 0.060 + i / 3 * 0.100), R(0.040), U(0.040), six[i]);
                for (var i = 0; i < 4; i++) Screen(On(0.23 * half, 0.030 + i * 0.052), R(0.078), U(0.020), Dial.Radio);
                for (var i = 0; i < 4; i++) Gauge(On(0.72 * half + (i % 2 - 0.5) * 0.086, 0.060 + i / 2 * 0.092), R(0.034), U(0.034), Dial.Small, 0.1 * i);
            }
            Plate(On(0, 0.300) + new Vector3(-0.004f, 0, 0), R(half * 0.7), U(0.018), Inside.Switches, 3);
            // Throttle, propeller and mixture, as knobs that one pulls.
            for (var i = 0; i < 3; i++) { var p = On((i - 1) * 0.052, 0.262); var q = p + new Vector3(-0.055f, 0, 0); Tube([p, q], _ => 0.0045, Inside.Steel); Ball(q, 0.015, i == 2 ? Inside.Red : Inside.Grip); }
            foreach (var e in new[] { -1, 1 })
            {
                if (a.Id == "SR22") Stick(On(e * half * 0.80, 0.29) + new Vector3(-0.09f, -0.02f, 0), 0.10, 0.0, 0.8);
                else Yoke(back + 0.20, y - 0.235, e * half * 0.50, 0.86, false, floor);
            }
            // A compass where the windows meet.
            var c = z.Front(z.Low + (z.Up - z.Low) * 0.80) + 0.07; Box(V(c, z.Up - 0.02, 0), 0.028, 0.022, 0.030, Inside.Grip, 1); Plate(V(c + 0.0285, z.Up - 0.022, 0), R(0.021), new(0, 0.012f, 0), Inside.Screen, (int)Dial.Radio, true);
            Box(V(z.Eye + 0.05, floor + 0.10, 0), 0.45, 0.10, 0.055, Inside.Panel, 1);
            Seats(z.Eye + 0.02, floor + 0.30, half * 0.5);
            Floor(floor);
        }

        private void Helicopter()
        {
            var y = z.High - 0.36; var back = z.Eye - 0.62; var floor = z.Hull.Bottom(z.Eye) + 0.10; var half = Math.Min(0.36, z.Wide(back, y) * 0.62);
            var tall = 0.36;
            Vector3 On(double w, double down) => V(back + 0.10 * down / tall, y - 0.05 - down, w);
            var up = Vector3.Normalize(On(0, 0) - On(0, tall));
            Sheet(8, 20, (i, j) => { var u = j * 2 - 1; return V(back - 0.30 + 0.36 * i, y - 0.05 * u * u - 0.06 * (1 - i) + 0.02 * Math.Sin(i * Math.PI), (half + 0.04) * u); }, (i, j) => new((float)(j * 2 - 1), (float)i), Inside.Padded, 0, V(z.Eye, y + 5, 0));
            Sheet(12, 20, (i, j) => On(half * (j * 2 - 1), tall * i), (i, j) => new((float)(half * (j * 2 - 1)), (float)(tall * i)), Inside.Panel, 0, V(z.Eye + 1, z.High, 0));
            Box(V(back - 0.13, y - 0.05 - tall * 0.5, 0), 0.10, tall * 0.5, half * 0.98, Inside.Panel, 1);
            Vector3 R(double w) => new(0, 0, (float)w); Vector3 U(double h) => up * (float)h;
            Screen(On(-half * 0.50, 0.120), R(half * 0.40), U(0.095), Dial.Flying); Screen(On(half * 0.50, 0.120), R(half * 0.40), U(0.095), Dial.Map);
            for (var i = 0; i < 4; i++) Gauge(On((i - 1.5) * half * 0.48, 0.290), R(0.036), U(0.036), i == 1 ? Dial.Horizon : Dial.Small, i == 1 ? 0 : 0.1 * i);
            // The console goes on between the seats.
            Sheet(16, 8, (i, j) => V(back + 0.10 + 0.75 * i, y - 0.05 - tall - 0.12 * i, 0.13 * (j * 2 - 1)), (i, j) => new((float)(0.13 * (j * 2 - 1)), (float)(0.75 * i)), Inside.Switches, 1, V(z.Eye, z.High + 3, 0));
            foreach (var e in new[] { -1, 1 }) Sheet(4, 8, (i, j) => V(back + 0.10 + 0.75 * j, (y - 0.05 - tall - 0.12 * j) * (1 - i) + floor * i, e * 0.13), (i, j) => new((float)j, (float)i), Inside.Panel, 1, V(z.Eye, floor, e * 9));
            foreach (var e in new[] { -1, 1 })
            {
                var w = e * Math.Min(0.36, z.Half * 0.55);
                Stick(V(z.Eye - 0.42, floor, w), 0.56, -0.20, 1);
                Tube([V(z.Eye + 0.25, floor + 0.12, w - 0.24), V(z.Eye - 0.05, floor + 0.26, w - 0.24), V(z.Eye - 0.22, floor + 0.36, w - 0.24)], u => 0.013 + 0.008 * u, Inside.Grip);
                foreach (var f in new[] { -1, 1 }) Block(V(z.Eye - 0.88, floor + 0.12, w + f * 0.09), new Vector3(0.008f, 0.02f, 0), new Vector3(-0.03f, 0.05f, 0), new(0, 0, 0.035f), Inside.Steel);
            }
            Seats(z.Eye, floor + 0.30, Math.Min(0.36, z.Half * 0.55));
            Sheet(12, 8, (i, j) => V(z.Eye - 0.05 + 0.55 * i, Math.Min(z.Up + 0.10, z.Hull.Top(z.Eye - 0.05 + 0.55 * i) - 0.05), 0.15 * (j * 2 - 1)), (i, j) => new((float)(0.15 * (j * 2 - 1)), (float)(0.55 * i)), Inside.Switches, 5, V(z.Eye, z.High - 3, 0));
            Floor(floor);
        }

        private void Single()
        {
            var jet = z.Fighter; var y = z.Low + (jet ? 0.03 : -0.02); var back = z.Eye - (jet ? 0.66 : 0.58); var half = Math.Min(jet ? 0.34 : 0.24, z.Wide(back, y) - 0.01); var floor = Math.Max(z.Hull.Bottom(z.Eye) + 0.06, y - 0.85); var tall = jet ? 0.46 : 0.34;
            Vector3 On(double w, double down) => V(back + 0.02 * down / tall, y - 0.04 - down, w);
            var up = Vector3.Normalize(On(0, 0) - On(0, tall));
            Vector3 R(double w) => new(0, 0, (float)w); Vector3 U(double h) => up * (float)h;
            double Edge(double u) => 1 - Math.Pow(Math.Abs(u), 3) * 0.6;
            Shield(back + 0.02, y, half, 0, 0.0);
            Sheet(12, 20, (i, j) => On(half * (j * 2 - 1) * (1 - 0.25 * i), tall * i), (i, j) => new((float)(half * (j * 2 - 1)), (float)(tall * i)), Inside.Panel, 0, V(z.Eye + 1, z.High, 0));
            if (jet)
            {
                Screen(On(-0.205, 0.17), R(0.088), U(0.088), Dial.Map); Screen(On(0.205, 0.17), R(0.088), U(0.088), Dial.Systems); Screen(On(0, 0.24), R(0.070), U(0.090), Dial.Flying);
                Plate(On(0, 0.075) + new Vector3(-0.012f, 0, 0), R(0.085), U(0.045), Inside.Switches, 4);
                // The glass that he looks through at the numbers that seem to float outside.
                Box(V(back - 0.02, y + 0.02, 0), 0.10, 0.03, 0.085, Inside.Grip, 1);
                Plate(V(back - 0.02, y + 0.135, 0), R(0.085), new Vector3(-0.055f, 0.085f, 0), Inside.Glass, (int)Dial.HeadUp, true);
                foreach (var e in new[] { -1, 1 })
                {
                    var w0 = Math.Min(half, 0.30);
                    Sheet(12, 6, (i, j) => V(back + 0.05 + 1.1 * i, y - 0.32, e * (w0 + (z.Wide(back + 0.05 + 1.1 * i, y - 0.32) - w0) * j)), (i, j) => new((float)(0.2 * j), (float)(1.1 * i)), Inside.Switches, 1, V(z.Eye, y + 5, 0));
                    Sheet(4, 12, (i, j) => V(back + 0.05 + 1.1 * j, y - 0.32 + (floor - y + 0.32) * i, e * w0), (i, j) => new((float)j, (float)i), Inside.Panel, 1, V(z.Eye, y - 0.3, 0));
                }
                Stick(V(z.Eye - 0.22, y - 0.32, 0.36), 0.17, 0.0, 1); Tube([V(z.Eye - 0.12, y - 0.31, -0.36), V(z.Eye - 0.14, y - 0.22, -0.36), V(z.Eye - 0.20, y - 0.19, -0.36)], u => 0.018 + 0.010 * u, Inside.Grip);
            }
            else
            {
                Dial[] all = [Dial.Speed, Dial.Climb, Dial.Height, Dial.Climb, Dial.Turn];
                for (var i = 0; i < 5; i++) Gauge(On(i < 3 ? (i - 1) * 0.105 * Edge(i - 1) : (i - 3.5) * 0.105, i < 3 ? 0.062 : 0.165), R(0.040), U(0.040), all[i]);
                Screen(On(0, 0.255), R(0.055), U(0.032), Dial.Radio);
                Stick(V(z.Eye - 0.36, floor, 0), 0.46, -0.10, 1);
                Tube([V(z.Eye - 0.35, floor + 0.32, -z.Half + 0.05), V(z.Eye - 0.10, floor + 0.32, -z.Half + 0.05)], _ => 0.012, Inside.Steel); Ball(V(z.Eye - 0.10, floor + 0.32, -z.Half + 0.06), 0.022, Inside.Knob);
            }
            Floor(floor);
        }

        public PlaneMesh Make()
        {
            Lining();
            if (z.Fighter || z.Sail) Single(); else if (z.Bubble) Helicopter(); else if (z.Small || a.Nose == NoseShape.King) Light(); else Large();
            var n = (Vector4[])PlaneMesh.Of(a, 0.12f).Numbers.Clone();
            n[45] = new((float)a.Deck, (float)K, (float)z.Low, (float)z.Up);
            n[46] = new(z.Seat, z.Fighter ? 1 : 0);
            n[47] = new(V(z.Eye, z.High, 0), 1);
            return new() { Corners = [.. _corners], Triangles = [.. _all], Solid = _all.Count, Numbers = n };
        }
    }
}
