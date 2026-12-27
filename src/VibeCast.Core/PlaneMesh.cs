using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast.Core;

/// <summary>What a part of an aircraft is made of. The numbers are those in planes.hlsl.</summary>
public enum Stuff { Hull, Fairing, Wing, Fin, Stab, Winglet, Nacelle, Inlet, Fan, Spinner, Nozzle, Hot, Pylon, Dark, Metal, Tyre, Plain, Blur }

/// <summary>A corner of it. X goes to the nose, Y up and Z to the right, in metres from its middle.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Corner { public Vector3 P, N; public Vector2 T; public float Stuff, More; }

/// <summary>The shape of a type of aircraft, made of triangles, from its measures.</summary>
public sealed class PlaneMesh
{
    public required Corner[] Corners { get; init; }
    public required uint[] Triangles { get; init; }
    /// <summary>From here on they are propellers that turn too fast to be seen, which come last.</summary>
    public required int Solid { get; init; }
    /// <summary>What the program that paints it has to know, in the order of Frame in planes.hlsl.</summary>
    public required Vector4[] Numbers { get; init; }
    public const int NumbersLong = 48;

    /// <param name="fine">1 for one that fills the screen. Those far away need less.</param>
    public static PlaneMesh Of(Airframe a, float fine = 1) => new Maker(a, fine).Make();

    private sealed class Maker(Airframe a, float fine)
    {
        private readonly List<Corner> _corners = [];
        private readonly List<uint> _all = [];
        private readonly HullShape _hull = new(a);
        private readonly List<(Vector3 At, float Wide, int Blades, bool Flat)> _blurs = [];
        private readonly List<Vector3> _tips = [];
        /// <summary>The back corner of the right wing, where some have their white lamp.</summary>
        private Vector3 _tipBack;
        private double _finFrom, _finY;
        /// <summary>How high the middle of the engine is that goes through the fin.</summary>
        private double TailEngine => _hull.Top(a.Length * 0.5) + a.EngineWide * 0.59;
        private Vector3 _tail;

        private int Many(int n, int least = 3) => Math.Max(least, (int)Math.Round(n * fine));
        /// <summary>From metres behind the nose to where that is.</summary>
        private Vector3 V(double s, double y, double z) => new((float)(a.Length / 2 - s), (float)y, (float)z);

        /// <summary>A sheet of points in rows. What faces out follows from how they lie, and out says roughly where that is.</summary>
        private void Sheet(int rows, int cols, Func<int, int, Vector3> at, Func<int, int, (Vector2 T, float More)> how, Stuff stuff, Func<int, int, Vector3, Vector3>? facing = null, bool closed = false)
        {
            var first = (uint)_corners.Count;
            var p = new Vector3[rows, cols];
            for (var i = 0; i < rows; i++) for (var j = 0; j < cols; j++) p[i, j] = at(i, j);
            for (var i = 0; i < rows; i++)
                for (var j = 0; j < cols; j++)
                {
                    var (i0, i1, j0, j1) = (Math.Max(i - 1, 0), Math.Min(i + 1, rows - 1), closed && j == 0 ? cols - 2 : Math.Max(j - 1, 0), closed && j == cols - 1 ? 1 : Math.Min(j + 1, cols - 1));
                    var n = Vector3.Cross(p[i1, j] - p[i0, j], p[i, j1] - p[i, j0]);
                    if (n.LengthSquared() < 1e-14f) n = Vector3.Cross(p[i1, j] - p[i0, j] + (p[i1, j1] - p[i0, j1]), p[i1, j1] - p[i1, j0] + (p[i0, j1] - p[i0, j0]));
                    n = n.LengthSquared() < 1e-16f ? Vector3.UnitY : Vector3.Normalize(n);
                    if (facing is not null) { var o = facing(i, j, p[i, j]); if (Vector3.Dot(o, n) < 0) n = -n; }
                    var (t, more) = how(i, j);
                    _corners.Add(new() { P = p[i, j], N = n, T = t, Stuff = (float)stuff, More = more });
                }
            for (var i = 0; i < rows - 1; i++)
                for (var j = 0; j < cols - 1; j++)
                {
                    var (k, l) = (first + (uint)(i * cols + j), first + (uint)((i + 1) * cols + j));
                    _all.AddRange([k, l, k + 1, k + 1, l, l + 1]);
                }
        }

        // ---- The hull ----

        private void Hull()
        {
            var (from, long1) = (_hull.From, a.Length);
            var rows = Many(170, 40); var around = Many(96, 24);
            // Many rows at the nose, where it bends most.
            var nose = _hull.Whole ? long1 * 0.4 : a.NoseLong;
            double S(int i)
            {
                var u = i / (double)(rows - 1);
                return u < 0.45 ? from + (nose - from) * Math.Pow(u / 0.45, 2.0) : nose + (long1 - nose) * (u - 0.45) / 0.55;
            }
            Sheet(rows, around + 1, (i, j) => { var s = S(i); var (y, z) = _hull.At(s, j * Math.Tau / around); return V(s, y, z); }, (i, j) => (new((float)S(i), j / (float)around), 0), Stuff.Hull, (_, _, p) => new(0, p.Y - (float)((_hull.Top(a.Length / 2 - p.X) + _hull.Bottom(a.Length / 2 - p.X)) / 2), p.Z), true);
            // Its end, where the small engine blows out, or that of a jet.
            var (yt, yb) = (_hull.Top(long1), _hull.Bottom(long1)); var r = Math.Max((yt - yb) / 2, 0.01);
            _tail = V(long1, (yt + yb) / 2, 0);
            if (_hull.Whole) Ball(_tail, new((float)r * 0.6f, (float)r, (float)Math.Max(_hull.Half(long1), 0.02)), Stuff.Plain);
            else Turned(_tail + Vector3.UnitX * (float)r * 0.02f, -Vector3.UnitX, [(0, r), (0.04 * r, r * 0.86), (-0.7 * r, r * 0.74), (-0.75 * r, 0)], a.Power == Power.Jet ? Stuff.Hot : Stuff.Nozzle, 28);
            if (from > 0) { var (nt, nb) = (_hull.Top(from), _hull.Bottom(from)); Disc(V(from, (nt + nb) / 2, 0), Vector3.UnitX, (float)((nt - nb) / 2), (float)_hull.Half(from), Stuff.Plain); }
        }

        /// <summary>A body by its measures: rows of how far behind the front edge of the wing, how high, how low and half how wide, as far out as given.</summary>
        private void Body(string measures, double z, double square, Stuff stuff)
        {
            var rows = measures.Split(',').Select(r => r.Split(' ').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).ToArray();
            HullShape.Curve Of(int k) => new([.. rows.Select(r => (r[0] - rows[0][0], r[k]))]);
            var (up, down, half) = (Of(1), Of(2), Of(3)); var long1 = rows[^1][0] - rows[0][0]; var (n, around) = (Many(44, 12), Many(40, 14));
            double S(int i) => long1 * (0.5 - 0.5 * Math.Cos(Math.PI * i / (n - 1)));
            Sheet(n, around + 1, (i, j) =>
            {
                var s = S(i); var (sn, cs) = Math.SinCos(j * Math.Tau / around); var (u, d) = (up.At(s), down.At(s));
                return V(a.WingAt + rows[0][0] + s, (u + d) / 2 + (u - d) / 2 * Math.Sign(cs) * Math.Pow(Math.Abs(cs), 2 / square), z + half.At(s) * Math.Sign(sn) * Math.Pow(Math.Abs(sn), 2 / square));
            }, (i, j) => (new((float)(S(i) / long1), j / (float)around), 0.9f), stuff, (i, _, p) => new(0, p.Y - (float)(up.At(S(i)) + down.At(S(i))) / 2, p.Z - (float)z), true);
            // Its front is closed.
            Disc(V(a.WingAt + rows[0][0] + 0.002, (rows[0][1] + rows[0][2]) / 2, z), Vector3.UnitX, (float)(rows[0][1] - rows[0][2]) / 2, (float)rows[0][3], stuff);
        }

        private void Fairing()
        {
            // Where wing and hull meet, a smooth body below that has the wheels in it.
            if (a.Belly != "") { Body(a.Belly, 0, 2.6, Stuff.Fairing); return; }
            if (a.WingY > 0.5 || _hull.Whole || a.Nose == NoseShape.Fighter) return;
            var (from, to) = a.Glove >= 0 ? (a.WingAt - a.Glove - a.Root * 0.20, a.WingAt + a.Root * 1.12) : (a.WingAt - a.Root * 0.32, a.WingAt + a.Root * 1.42);
            var (rows, around) = (Many(40, 12), Many(40, 14));
            var (h, w) = (a.High / 2, a.Wide / 2);
            Sheet(rows, around + 1, (i, j) =>
            {
                var u = i / (double)(rows - 1); var s = from + (to - from) * u;
                var fat = Math.Pow(Math.Sin(Math.PI * Math.Pow(u, 0.80)), 0.55);
                var ang = Math.PI * (0.5 + j / (double)around); // Below only.
                var (sn, cs) = Math.SinCos(ang);
                var b = 0.55; // More square than round.
                return V(s, -h * 0.50 - fat * h * 0.605 * Math.Pow(Math.Abs(cs), b), Math.Sign(sn) * fat * w * 1.10 * Math.Pow(Math.Abs(sn), b));
            }, (i, j) => (new((float)(from + (to - from) * i / (rows - 1)), 0), 0), Stuff.Fairing, (_, _, p) => new(0, p.Y + (float)h * 0.4f, p.Z));
        }

        // ---- Wings, and everything that is shaped like one ----

        /// <summary>A cut through a wing: where its front edge is, how deep it is, which way is up in it, and how thick it is.</summary>
        private readonly record struct Cut(double S, double Y, double Z, double Chord, double Lean, double Thick, double Out);

        /// <summary>How thick a wing is so far from its front.</summary>
        private static double Profile(double c) => 5 * (0.2969 * Math.Sqrt(c) - 0.126 * c - 0.3516 * c * c + 0.2843 * c * c * c - 0.1036 * c * c * c * c);

        private void Wing(List<Cut> cuts, int side, Stuff stuff, double bent = 0.35)
        {
            var half = Many(16, 6); var n = half * 2 + 1;
            // From the back over the upper side to the front, and below to the back again.
            Vector3 At(int i, int j)
            {
                var c = cuts[i]; var t = (j - half) / (double)half;
                var x = 1 - Math.Cos(Math.Abs(t) * Math.PI / 2); x = Math.Abs(t) * Math.Abs(t) * 0.6 + x * 0.4;
                var y = Profile(x) * c.Thick * (t < 0 ? 1 : -1) * (t < 0 ? 1 + bent * 0.35 : 1 - bent * 0.35) + bent * c.Thick * 0.35 * (x - x * x) * 1.6 - 0.02 * (x > 0.8 ? (x - 0.8) * 5 * bent : 0);
                var (sn, cs) = Math.SinCos(c.Lean);
                return V(c.S + x * c.Chord, c.Y + y * c.Chord * cs, side * (c.Z - y * c.Chord * sn));
            }
            float Deep(int j) { var t = Math.Abs(j - half) / (double)half; return (float)(t * t * 0.6 + (1 - Math.Cos(t * Math.PI / 2)) * 0.4); }
            Sheet(cuts.Count, n, At, (i, j) => (new(j < half ? Deep(j) : -Deep(j), (float)cuts[i].Out), (float)cuts[i].Chord), stuff, (i, j, _) => { var c = cuts[i]; var (sn, cs) = Math.SinCos(c.Lean); var up = j < half ? 1 : j > half ? -1 : 0; return new(j == half ? 1 : 0.02f, (float)cs * up, (float)(-sn * up * side)); });
            // The end of it is closed.
            var last = cuts.Count - 1;
            Sheet(2, half + 1, (i, j) => At(last, i == 0 ? half - j : half + j), (_, j) => (new(Deep(half + j), (float)cuts[last].Out), (float)cuts[last].Chord), stuff, (_, _, _) => new(0, (float)Math.Sin(cuts[last].Lean), (float)Math.Cos(cuts[last].Lean) * side));
        }

        private double WingZ0 => Math.Min(a.Wide * 0.30, a.Span * 0.05);
        private double WingFlat => a.Span / 2 - a.End switch { WingEnd.Blended or WingEnd.Split => a.EndHigh * 0.42, WingEnd.Sharklet => a.EndHigh * 0.34, WingEnd.Canted => a.EndHigh * 0.45, WingEnd.Raked => a.Span * 0.045, WingEnd.Sickle => a.EndHigh * 0.8, _ => 0 };
        private double Flex => a.Power is Power.Fans or Power.TailFans && a.WingY < 0.5 ? a.Deck == Deck.Modern ? 0.055 : 0.028 : a.Form == PlaneForm.Glider ? 0.05 : 0;

        /// <summary>The wing so far out: where its front edge is, how high and how deep.</summary>
        private (double S, double Y, double Chord) WingAt(double z)
        {
            var body = a.Wide / 2; var semi = a.Span / 2; var u = Math.Max(z - body * 0.6, 0) / semi;
            var bend = a.Bend * semi; var flat = WingFlat;
            var chord = z < bend ? a.Root + (a.Mid - a.Root) * Math.Max(0, z - body * 0.8) / (bend - body * 0.8) : a.Mid + (a.Tip - a.Mid) * (z - bend) / (flat - bend);
            var s = a.WingAt + Math.Tan(a.Sweep * Math.PI / 180) * (z - body);
            // The front edge is a bit further ahead at the hull.
            if (a.Glove >= 0) s -= a.Glove * Math.Clamp((bend - z) / (bend - body), 0, 1.3);
            else if (!_hull.Whole && a.Sweep > 12) { var g = Math.Clamp((bend * 0.62 - z) / (bend * 0.62), 0, 1); s -= g * g * a.Root * 0.06; }
            return (s, a.WingY * a.High / 2 + Math.Tan(a.Rise * Math.PI / 180) * Math.Max(z - body * 0.6, 0) + Flex * semi * u * u, Math.Max(chord, 0.05));
        }

        private void Wings()
        {
            if (a.Span <= 0) return;
            var semi = a.Span / 2; var flat = WingFlat; var rise = a.Rise * Math.PI / 180;
            var cuts = new List<Cut>();
            var n = Many(26, 7);
            var thick = _hull.Whole ? 0.125 : a.Nose == NoseShape.Fighter ? 0.045 : a.Form is PlaneForm.Turboprop or PlaneForm.Hercules ? 0.155 : 0.125;
            for (var i = 0; i < n; i++)
            {
                var u = i / (double)(n - 1); var z = WingZ0 + (flat - WingZ0) * u;
                var (s, y, c) = WingAt(z);
                var g = Math.Atan(Math.Tan(rise) + Flex * 2 * z / semi);
                cuts.Add(new(s, y, z, c, g, thick * (1.12 - 0.34 * u), z));
            }
            var tip = cuts[^1];
            var lean = tip.Lean;
            // On from there the wing turns up, or runs back, as each type has it.
            void End(double up, double bends, double sweep, double long1, double to, double from = 1, double begin = 0, double power = 1)
            {
                var (s, y, z) = (tip.S + (1 - from) * tip.Chord * 0.55, tip.Y, tip.Z);
                var m = Many(18, 6); var step = long1 / m; var l = cuts;
                for (var i = 1; i <= m; i++)
                {
                    var v = i / (double)m;
                    var e = Math.Clamp(v / bends, 0, 1); var g = lean + (up - lean) * Math.Pow(e, power) * (begin > 0 ? 1 : e * (3 - 2 * e) / Math.Max(e, 1e-6) * (power == 1 ? 1 : 0) + (power == 1 ? 0 : 1));
                    var w = a.Sweep + (sweep - a.Sweep) * Math.Min(1, v * 2);
                    (s, y, z) = (s + step * Math.Tan(w * Math.PI / 180), y + step * Math.Sin(g), z + step * Math.Cos(g));
                    var c = tip.Chord * from * (1 + (to / from - 1) * Math.Pow(v, 0.9));
                    l.Add(new(s, y, z, c * (v > 0.94 ? 1 - (v - 0.94) * 5 : 1), g, 0.085, semi + v));
                }
            }
            var main = cuts.Count;
            var deg = Math.PI / 180;
            switch (a.End)
            {
                case WingEnd.Blended or WingEnd.Split: End((a.Glove >= 0 ? 82 : 77) * deg, 0.36, a.Glove >= 0 ? 34 : 42, a.EndHigh * 1.16, 0.34); break;
                case WingEnd.Sharklet: End(80 * deg, 0.36, 40, a.EndHigh * 1.13, 0.36); break;
                case WingEnd.Canted: End(62 * deg, 0.10, 48, a.EndHigh * 1.12, 0.36, 0.92); break;
                case WingEnd.Sickle: End(84 * deg, 1.0, 58, a.EndHigh * 1.45, 0.26, 1, 0, 1.6); break;
                case WingEnd.Raked: End(lean + 0.05, 1, 58, a.Span * 0.045, 0.24); break;
            }
            foreach (var side in new[] { 1, -1 })
            {
                Wing(cuts[..main], side, Stuff.Wing);
                if (cuts.Count > main) Wing(cuts[(main - 1)..], side, a.End == WingEnd.Raked ? Stuff.Wing : Stuff.Winglet);
                if (a.End == WingEnd.Split)
                {
                    var below = new List<Cut>(); var g = -58 * deg; var m = Many(8, 4);
                    for (var i = 0; i <= m; i++) { var v = i / (double)m; var l = a.EndHigh * 0.52 * v; below.Add(new(tip.S + tip.Chord * 0.30 + l * 0.95, tip.Y - l * 0.80, tip.Z + 0.05 + l * 0.62, tip.Chord * (0.62 - 0.42 * v), g, 0.07, semi + v)); }
                    Wing(below, side, Stuff.Winglet);
                }
                if (a.End == WingEnd.Fence)
                {
                    var plate = new List<Cut>(); var m = Many(10, 5);
                    for (var i = -m; i <= m; i++) { var v = i / (double)m; var k = Math.Abs(v); plate.Add(new(tip.S + tip.Chord * (0.10 + 0.62 * k), tip.Y + a.EndHigh * v, tip.Z + 0.02 + 0.08 * v, tip.Chord * (1.06 - 0.86 * k), 90 * deg, 0.05, semi + k)); }
                    Wing(plate, side, Stuff.Winglet);
                }
                if (a.End == WingEnd.Tank) Pod(V(tip.S - a.EndHigh * 0.38, tip.Y, side * tip.Z), (float)a.EndHigh, (float)(a.EndHigh * 0.065), (float)(a.EndHigh * 0.065), Stuff.Winglet);
                _tips.Add(V(cuts[^1].S + cuts[^1].Chord * 0.2, a.End is WingEnd.Raked or WingEnd.Plain ? cuts[^1].Y : tip.Y, side * (a.End is WingEnd.Raked or WingEnd.Plain ? cuts[^1].Z : tip.Z)));
                if (side > 0) _tipBack = V(tip.S + tip.Chord * 1.0, tip.Y, tip.Z - 0.05);
                if (!_hull.Whole && a.Power is Power.Fans or Power.TailFans && a.WingY < 0.5 && a.Form != PlaneForm.Business)
                    foreach (var at in a.EngineAt2 > 0 ? new[] { 0.30, 0.47, 0.58, 0.70 } : [0.27, 0.46, 0.62])
                    {
                        // What moves the flaps, in a long thin body below the back edge.
                        var z = at * semi; var (s, y, c) = WingAt(z); var l = Math.Min(c * 0.62, a.Root * 0.38); var r = l * 0.075;
                        Pod(V(s + c * 0.60, y - c * 0.040 - r * 0.6, side * z), (float)l, (float)r, (float)(r * 1.35), Stuff.Plain);
                    }
                if (a.Strut) { var (s, y, c) = WingAt(semi * 0.50); Rod(V(s + c * 0.32, y - c * 0.04, side * semi * 0.50), V(a.WingAt + a.Root * 0.30, -a.High * 0.40, side * a.Wide * 0.47), 0.035f * (float)(a.High / 1.34), 0.10f * (float)(a.High / 1.34), Stuff.Plain); }
            }
        }

        private void Tail()
        {
            if (a.FinHigh <= 0 || a.Nose == NoseShape.Bubble) return;
            var back = a.Length - a.FinBack; var tan = Math.Tan(a.FinSweep * Math.PI / 180);
            _finFrom = back - a.FinRoot; _finY = _hull.Top(back - a.FinRoot * 0.45) - (a.Ridge > 0 ? 0 : 0.02 * a.High);
            var n = Many(14, 5); var cuts = new List<Cut>();
            for (var i = -1; i <= n; i++)
            {
                var v = i < 0 ? -0.12 : i / (double)n; var c = a.FinRoot + (a.FinTip - a.FinRoot) * v;
                // A root that runs forward along the back.
                var s = _finFrom + tan * a.FinHigh * v; var run = Math.Pow(Math.Clamp((0.16 - v) / 0.28, 0, 1), 2) * a.FinRoot * (_hull.Whole ? 0.75 : 0.42);
                if (a.Ridge > 0) { var u = Math.Clamp(1 - Math.Max(v, 0) * a.FinHigh / a.RidgeHigh, 0, 1); run = (a.Ridge + tan * a.RidgeHigh) * (a.RidgeBow > 1 ? Math.Pow(u, a.RidgeBow) : u < 0.12 ? u * u / 0.24 : u - 0.06); run = Math.Max(0, run - (v < 0 ? 0.3 : 0)); }
                if (v > 0.97) { c *= 0.94; s += c * 0.05; }
                cuts.Add(new(s - run, _finY + a.FinHigh * v, 0, c + run, Math.PI / 2, 0.095 * (a.FinRoot / (c + run)) * (c / a.FinRoot), v));
            }
            if (a.Vee > 0)
            {
                // Two that lean out, and no wings at the tail.
                var g = (90 - a.Vee) * Math.PI / 180;
                foreach (var side in new[] { 1, -1 }) Wing([.. cuts.Select(c => c with { Z = 0.10 + (c.Y - _finY) * Math.Tan(a.Vee * Math.PI / 180), Lean = g })], side, Stuff.Fin, 0);
                Strakes(); return;
            }
            Wing(cuts, 1, Stuff.Fin, 0); Strakes();
            var high = _finY + a.FinHigh * a.StabUp; var up = a.StabUp;
            var mid = a.StabUp > 0.05 ? _finFrom + tan * a.FinHigh * up + (a.FinRoot + (a.FinTip - a.FinRoot) * up) * (up > 0.8 ? 0.12 : 0.30) : a.Length - a.FinBack - a.StabRoot * 0.86;
            var y0 = up > 0.05 ? high : (_hull.Top(mid) + _hull.Bottom(mid)) / 2 + (_hull.Top(mid) - _hull.Bottom(mid)) * 0.16;
            if (a.StabAt > 0) (mid, y0) = (a.Length - a.StabAt, a.StabY);
            var riseS = a.StabRise > 0 ? a.StabRise * Math.PI / 180 : up > 0.05 ? -0.02 : a.Form is PlaneForm.Small or PlaneForm.LowWing || a.Nose == NoseShape.Fighter ? 0 : 0.105;
            foreach (var side in new[] { 1, -1 })
            {
                var stab = new List<Cut>(); var z0 = up > 0.05 ? 0 : _hull.Half(mid) * 0.35;
                for (var i = 0; i <= n; i++)
                {
                    var v = i / (double)n; var z = z0 + (a.StabSpan / 2 - z0) * v; var c = a.StabRoot + (a.StabTip - a.StabRoot) * v; if (v > 0.97) c *= 0.92;
                    stab.Add(new(mid + Math.Tan(a.StabSweep * Math.PI / 180) * z, y0 + riseS * z, z, c, riseS, 0.09, v));
                }
                Wing(stab, side, Stuff.Stab, 0);
            }
            if (a.Bullet) Pod(V(mid - a.StabRoot * 0.48, y0, 0), (float)(a.StabRoot * 1.95), (float)(a.StabRoot * 0.10), (float)(a.StabRoot * 0.11), Stuff.Plain);
            else if (up > 0.8 && a.StabAt <= 0) Pod(V(mid - a.StabRoot * 0.30, y0, 0), (float)(a.StabRoot * 1.5), (float)(a.StabRoot * 0.085), (float)(a.StabRoot * 0.075), Stuff.Plain);
        }

        /// <summary>The small wings below the tail.</summary>
        private void Strakes()
        {
            void One(double[] m, double lean, int side, double z)
            {
                var (sn, cs) = Math.SinCos(lean);
                Wing([.. new[] { 0, 0.5, 1 }.Select(v => new Cut(m[0] + m[2] * 0.72 * v, m[1] + m[3] * v * sn, z + m[3] * v * cs, m[2] * (1 - 0.66 * v), lean, 0.035, v))], side, Stuff.Plain, 0);
            }
            if (a.Strakes.Length == 4) foreach (var side in new[] { 1, -1 }) One(a.Strakes, -0.7, side, 0.05);
            if (a.Keel.Length == 4) One(a.Keel, -Math.PI / 2, 1, 0);
            if (a.Canard is [var at, var wide, var deep, var high]) foreach (var side in new[] { 1, -1 })
                Wing([.. new[] { 0, 0.5, 0.97, 1 }.Select(v => new Cut(at + 0.12 * v, high - 0.03 * v, wide / 2 * v, deep * (1 - 0.30 * v) * (v == 1 ? 0.86 : 1), 0, 0.12, v))], side, Stuff.Plain, 0);
        }

        // ---- Round things ----

        /// <summary>Turned on a lathe: a line of points (how far along, how far out) goes around an axis.</summary>
        private void Turned(Vector3 at, Vector3 axis, (double X, double R)[] line, Stuff stuff, int around = 48, float more = 0, Func<double, double, double, (double X, double Y, double Z)>? bend = null, bool inside = false)
        {
            var n = Many(around, 10);
            var u = Math.Abs(axis.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY; var w = Vector3.Normalize(Vector3.Cross(axis, u)); u = Vector3.Cross(w, axis);
            var total = Math.Max(1e-6, line.Max(p => p.X) - line.Min(p => p.X)); var most = line.Max(p => p.R);
            Sheet(line.Length, n + 1, (i, j) =>
            {
                var (sn, cs) = Math.SinCos(j * Math.Tau / n);
                var (x, y, z) = (line[i].X, line[i].R * cs, line[i].R * sn);
                if (bend is not null) (x, y, z) = bend(x, y, z);
                return at + axis * (float)x + u * (float)y + w * (float)z;
            }, (i, j) => (new((float)((line[i].X - line[0].X) / total), j / (float)n), more != 0 ? more : (float)(line[i].R / most)), stuff, (i, j, p) =>
            {
                var o = p - at; o -= axis * Vector3.Dot(o, axis); if (o.LengthSquared() < 1e-10f) return axis * (line[^1].X > line[0].X ? 1 : -1);
                // Along a line that goes on, what faces out lies to its left.
                var (a0, b0) = (line[Math.Max(i - 1, 0)], line[Math.Min(i + 1, line.Length - 1)]);
                var turned = Vector3.Normalize(o) * (float)(b0.X - a0.X) - axis * (float)(b0.R - a0.R);
                return inside ? -turned : turned;
            }, true);
        }
        private void Ball(Vector3 at, Vector3 size, Stuff stuff, int around = 16)
        {
            var (n, m) = (Many(around, 6), Many(around / 2, 4));
            Sheet(m + 1, n + 1, (i, j) => { var (s, c) = MathF.SinCos(MathF.PI * i / m); var (s2, c2) = MathF.SinCos(MathF.Tau * j / n); return at + new Vector3(c, s * c2, s * s2) * size; }, (i, j) => (new(i / (float)m, j / (float)n), 1), stuff, (_, _, p) => (p - at) / (size * size), true);
        }
        private void Pod(Vector3 at, float long1, float wide, float high, Stuff stuff, bool blunt = false)
        {
            // A blunt one is a long box with round edges.
            var (m, n) = (Many(blunt ? 28 : 16, blunt ? 12 : 6), Many(blunt ? 28 : 16, blunt ? 12 : 6));
            Sheet(m + 1, n + 1, (i, j) => { var u = i / (float)m; if (blunt) u = 0.5f - 0.5f * MathF.Cos(MathF.PI * u); var r = blunt ? MathF.Pow(MathF.Max(0, 1 - MathF.Pow(MathF.Abs(2 * u - 1), 9)), 0.4f) : MathF.Pow(MathF.Max(0, MathF.Sin(MathF.PI * MathF.Pow(u, 0.62f))), 0.75f); var (s, c) = MathF.SinCos(MathF.Tau * j / n); if (blunt) (s, c) = (MathF.Sign(s) * MathF.Pow(MathF.Abs(s), 0.55f), MathF.Sign(c) * MathF.Pow(MathF.Abs(c), 0.55f)); return at + new Vector3(-u * long1, c * r * high, s * r * wide); }, (i, j) => (new(i / (float)m, j / (float)n), 1), stuff, (_, _, p) => new(0, p.Y - at.Y, p.Z - at.Z), true);
        }
        private void Disc(Vector3 at, Vector3 axis, float high, float wide, Stuff stuff) => Turned(at, axis, [(0, 1), (0.001, 0)], stuff, 28, 0, (x, y, z) => (x, y * high, z * wide));
        private void Rod(Vector3 a1, Vector3 b1, float thick, float deep, Stuff stuff)
        {
            var axis = b1 - a1; var n = Many(12, 6); var x = Vector3.Normalize(Vector3.UnitX - Vector3.Normalize(axis) * Vector3.Dot(Vector3.UnitX, Vector3.Normalize(axis))); if (!float.IsFinite(x.X)) x = Vector3.UnitY; var y = Vector3.Normalize(Vector3.Cross(axis, x));
            Sheet(2, n + 1, (i, j) => { var (s, c) = MathF.SinCos(MathF.Tau * j / n); return a1 + axis * i + x * c * deep + y * s * thick; }, (i, j) => (new(i, j / (float)n), 1), stuff, (i, _, p) => p - a1 - axis * i, true);
        }

        private void Engine(Vector3 at, double wide, double long1, int side, bool pylon, Vector3 toWing, double wingChord)
        {
            // at is the middle of its front, and it goes back from there.
            var r = wide / 2; var l = long1; var axis = -Vector3.UnitX;
            var fan = r * 0.80; var end = a.Mixed ? l : l * (a.EngineWide > 2 && !a.Flat ? 0.70 : 0.78); var endR = a.Mixed ? r * 0.60 : r * 0.80;
            // Flat below: the lower part is pushed up.
            (double, double, double) Bend(double x, double y, double z) { if (!a.Flat) return (x, y, z); var k = Math.Clamp(1 - x / (end * 0.8), 0, 1); return (x, y < 0 ? y * (1 - 0.13 * k) : y, z * (1 + 0.045 * k)); }
            var outer = new List<(double, double)>(); var m = Many(26, 9);
            for (var i = 0; i <= m; i++)
            {
                var u = i / (double)m; u = u * u * 0.45 + u * 0.55;
                var grow = Math.Pow(Math.Sin(Math.PI / 2 * Math.Min(1, u / 0.36)), 0.62);
                var f = u < 0.36 ? 0.885 + 0.115 * grow : 1 - (1 - endR / r) * Math.Pow((u - 0.36) / 0.64, a.Mixed ? 1.7 : 1.9);
                outer.Add((end * u, r * f));
            }
            var waves = a.Waves;
            Turned(at, axis, [.. outer], Stuff.Nacelle, waves ? 72 : 56, 0, (x, y, z) =>
            {
                if (waves && x > end * 0.985) { var g = Math.Atan2(z, y) / Math.Tau * 18; x += r * 0.10 * (1 - 2 * Math.Abs(g - Math.Floor(g) - 0.5)) * 2 - r * 0.10; }
                return Bend(x, y, z);
            });
            // Round the lip and in.
            Turned(at, axis, [(0, r * 0.885), (-0.018 * r, r * 0.868), (-0.022 * r, r * 0.850), (0.01 * r, r * 0.826), (0.10 * r, r * 0.800), (0.35 * r, fan * 0.985), (0.62 * r, fan)], Stuff.Inlet, 56, 0, Bend, true);
            Turned(at, axis, [(0.60 * r, fan * 1.01), (0.62 * r, fan * 0.30)], Stuff.Fan, 48);
            Turned(at, axis, [(0.16 * r, 0), (0.19 * r, fan * 0.055), (0.30 * r, fan * 0.15), (0.46 * r, fan * 0.25), (0.62 * r, fan * 0.31)], Stuff.Spinner, 24);
            // Behind: the slot for the cold air, the hot part and its plug.
            Turned(at, axis, [(end, endR), (end * 0.985, endR * 0.965), (end - 0.55 * r, endR * 0.93), (end - 0.75 * r, endR * 0.4)], Stuff.Nozzle, 40, 0, waves ? (x, y, z) => { if (x > end * 0.97) x -= r * 0.10; return (x, y, z); } : null, true);
            if (a.Mixed) Turned(at, axis, [(end - 0.6 * r, endR * 0.45), (end - 0.2 * r, endR * 0.40), (end + 0.10 * r, endR * 0.16), (end + 0.20 * r, 0)], Stuff.Hot, 28);
            else
            {
                var core = r * 0.56;
                Turned(at, axis, [(end - 0.7 * r, core * 1.02), (end, core), (end + (l - end) * 0.45, core * 0.86), (l, core * 0.66)], Stuff.Hot, 40);
                Turned(at, axis, [(l, core * 0.66), (l * 0.985, core * 0.61), (l - 0.35 * r, core * 0.55)], Stuff.Nozzle, 32, 0, null, true);
                Turned(at, axis, [(l - 0.35 * r, core * 0.42), (l, core * 0.38), (l + 0.35 * r, core * 0.18), (l + 0.55 * r, core * 0.03), (l + 0.56 * r, 0)], Stuff.Hot, 28);
            }
            if (!pylon) return;
            // What it hangs on.
            if (Math.Abs(toWing.Z - at.Z) > r * 0.8f)
            {
                var (z0, z1) = (Math.Abs(toWing.Z), Math.Abs(at.Z) - r * 0.8); var s = a.Length / 2 - at.X;
                Wing([new(s + l * 0.18, toWing.Y, z0, l * 0.62, 0, 0.13, 0), new(s + l * 0.22, at.Y, z1, l * 0.56, 0, 0.12, 1)], side, Stuff.Pylon, 0);
            }
            else
            {
                var s = a.Length / 2 - at.X; var w = a.Length / 2 - toWing.X;
                Wing([new(s + l * 0.10, at.Y + r * 0.70, Math.Abs(at.Z), Math.Max(w - s + wingChord * 0.42, l * 0.8), Math.PI / 2, 0.075, 0), new(s + l * 0.24, at.Y + r * 1.06, Math.Abs(at.Z), Math.Max(w - s + wingChord * 0.50 - l * 0.14, l * 0.6), Math.PI / 2, 0.075, 0.5), new(w - wingChord * 0.03, toWing.Y - wingChord * 0.005, Math.Abs(at.Z), wingChord * 0.66, Math.PI / 2, 0.06, 1)], side, Stuff.Pylon, 0);
            }
        }

        private void Propeller(Vector3 at, double wide, int blades, double hub, bool push = false)
        {
            var ahead = push ? -Vector3.UnitX : Vector3.UnitX;
            Turned(at + ahead * (float)(hub * 1.7), -ahead, [(0, 0), (hub * 0.08, hub * 0.22), (hub * 0.5, hub * 0.62), (hub * 1.1, hub * 0.90), (hub * 1.75, hub)], Stuff.Metal, 28);
            _blurs.Add((at, (float)wide / 2, blades, false));
        }

        private void Engines()
        {
            var semi = a.Span / 2;
            if (a.Power is Power.Fans or Power.Props)
                foreach (var side in new[] { 1, -1 })
                    foreach (var z in new[] { a.EngineAt, a.Engines >= 4 ? a.EngineAt2 : 0 }.Where(z => z > 0))
                    {
                        var (s, y, c) = WingAt(z); var r = a.EngineWide / 2;
                        if (a.Power == Power.Fans)
                        {
                            var under = a.WingY > 0.5 ? r * 1.35 : r * (a.Flat ? 1.02 : a.Glove >= 0 && a.EngineWide > 3.5 ? 1.05 : a.EngineWide > 2.3 && a.Form == PlaneForm.Narrow ? 1.08 : 1.22);
                            var front = s - a.EngineLong * a.EngineAhead;
                            if (a.Id == "B732") { under = r * 1.05; }
                            Engine(V(front, y - under, side * z), a.EngineWide, a.EngineLong, side, true, V(s, y - c * 0.03, side * z), c);
                        }
                        else if (a.Nacelle != "")
                        {
                            var row = a.Nacelle.Split(',')[0].Split(' ').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); var from = a.WingAt + row[0]; var out1 = side * z;
                            Body(a.Nacelle, out1, 2.5, Stuff.Nacelle);
                            // Its mouth is below the propeller, and the pipe on the outer side.
                            Disc(V(from - 0.012, row[2] + (a.Hub - row[2]) * 0.32, out1), Vector3.UnitX, (float)(a.Hub - row[2]) * 0.22f, (float)row[3] * 0.62f, Stuff.Dark);
                            Propeller(V(from - 0.10, a.Hub, out1), a.PropWide, a.Blades, row[3] * 0.72);
                            Rod(V(from + 2.3, a.Hub - 0.12, side * (z + 0.42)), V(from + 2.95, a.Hub - 0.16, side * (z + 0.70)), 0.13f, 0.17f, Stuff.Hot);
                        }
                        else
                        {
                            // A body that carries the propeller in front and runs out under or over the wing.
                            var from = s - a.EngineLong * a.EngineAhead; var l = a.EngineLong; var below = a.WingY > 0.5 ? -r * 0.72 : r * 0.10; var hub = r * 0.44;
                            var (rows, around) = (Many(28, 10), Many(32, 12));
                            Sheet(rows, around + 1, (i, j) =>
                            {
                                var u = i / (double)(rows - 1); if (a.Push) u = 1 - u; var f = u < 0.40 ? 0.50 + 0.50 * Math.Pow(Math.Sin(Math.PI / 2 * u / 0.40), 0.75) : 1 - 0.93 * Math.Pow((u - 0.40) / 0.60, 2.0);
                                var (sn, cs) = Math.SinCos(j * Math.Tau / around); var chin = cs < 0 ? 1 + 0.45 * Math.Exp(-Math.Pow((u - 0.10) / 0.14, 2)) : 1;
                                return V(from + l * (a.Push ? 1 - u : u), y + below + r * 1.12 * f * cs * chin + (a.WingY > 0.5 ? r * 0.55 * u * u : 0), side * (z + r * 0.90 * f * sn));
                            }, (i, j) => (new(i / (float)(rows - 1), j / (float)around), 0.9f), Stuff.Nacelle, (i, j, p) => new(0, p.Y - (float)(y + below), p.Z - side * (float)z), true);
                            if (a.Push) { Propeller(V(from + l + 0.05, y + below, side * z), a.PropWide, a.Blades, hub, true); continue; }
                            Turned(V(from + 0.02, y + below - r * 0.60, side * z), -Vector3.UnitX, [(0, r * 0.26), (0.10, r * 0.22), (0.3, 0)], Stuff.Dark, 20);
                            Propeller(V(from - 0.05, y + below, side * z), a.PropWide, a.Blades, hub);
                            Rod(V(from + l * 0.32, y + below - r * 0.4, side * (z + r * 0.75)), V(from + l * 0.44, y + below - r * 0.55, side * (z + r * 1.02)), (float)r * 0.17f, (float)r * 0.17f, Stuff.Hot);
                        }
                    }
            if (a.Power == Power.TailFans && a.Engines == 1)
            {
                // One on its back.
                var s = a.EngineAhead + a.EngineLong * 0.35; Engine(V(a.EngineAhead, a.EngineY, 0), a.EngineWide, a.EngineLong, 1, false, default, 1);
                Wing([new(s, _hull.Top(s) - 0.15, 0, a.EngineLong * 0.85, Math.PI / 2, 0.16, 0), new(a.EngineAhead + a.EngineLong * 0.2, a.EngineY - a.EngineWide * 0.3, 0, a.EngineLong * 0.75, Math.PI / 2, 0.16, 1)], 1, Stuff.Pylon, 0);
            }
            else if (a.Power == Power.TailFans)
            {
                var r = a.EngineWide / 2; var s = a.EngineAhead + a.EngineLong * 0.4; var half = _hull.Half(s); var y = a.EngineY > 0 ? a.EngineY : a.High * 0.16;
                foreach (var side in new[] { 1, -1 })
                {
                    var on = a.EngineAt > 0; Engine(V(a.EngineAhead, y, side * (on ? a.EngineAt : half + r * 1.22)), a.EngineWide, a.EngineLong, side, !on, V(s, y - r * 0.1, side * half * 0.75), 1);
                    if (!on) continue;
                    // These stand on the wing.
                    var (s1, y1, c1) = WingAt(a.EngineAt); var l = a.EngineLong;
                    Wing([new(s1 + c1 * 0.30, y1, a.EngineAt, l * 0.80, Math.PI / 2, 0.10, 0), new(a.EngineAhead + l * 0.30, y - r * 0.75, a.EngineAt, l * 0.62, Math.PI / 2, 0.11, 1)], side, Stuff.Pylon, 0);
                }
            }
            if (a.Engines == 3)
            {
                if (a.Duct.Length == 4)
                {
                    // Its air comes in before the fin and runs down to the engine in the tail.
                    var (from, top, low, to) = (a.Duct[0], a.Duct[1], a.Duct[2], a.Duct[3]); var r = (top - low) / 2; var y = top - r; var l = to - from; var (rows, around) = (Many(30, 10), Many(40, 14));
                    Sheet(rows, around + 1, (i, j) =>
                    {
                        var u = i / (double)(rows - 1); var (sn, cs) = Math.SinCos(j * Math.Tau / around); var lip = 0.90 + 0.10 * Math.Min(1, Math.Sqrt(u / 0.10)); var thin = u < 0.35 ? 1 : 1 - 0.86 * Math.Pow((u - 0.35) / 0.65, 1.4);
                        // Below it widens into the back it stands on.
                        return V(from + l * u, cs > 0 ? y + r * lip * cs : y + (r * lip + Math.Max(0, low - _hull.Top(from + l * u) + 0.10) * Math.Min(1, u / 0.04)) * cs, r * lip * thin * Math.Sign(sn) * Math.Pow(Math.Abs(sn), cs < 0 && u > 0.03 ? 0.7 : 1));
                    }, (i, j) => (new(i / (float)(rows - 1), j / (float)around), 0), Stuff.Plain, (_, _, p) => new(0, p.Y - (float)y, p.Z), true);
                    Turned(V(from, y, 0), -Vector3.UnitX, [(0, r * 0.90), (-0.02 * r, r * 0.87), (0.02 * r, r * 0.82), (0.5, r * 0.74), (0.9, 0)], Stuff.Inlet, 40, 0, null, true);
                }
                else if (a.FinEngine)
                {
                    // The one that goes through the fin.
                    Engine(V(_finFrom - 0.4, TailEngine, 0), a.EngineWide, a.FinRoot * 1.75, 1, false, default, 0);
                }
                else
                {
                    // An opening at the foot of the fin, whose air runs down to the engine in the tail.
                    var r = a.EngineWide * 0.40; var from = _finFrom - a.FinRoot * 0.52; var y = _hull.Top(from) + r * 0.80;
                    Turned(V(from, y, 0), -Vector3.UnitX, [(0, r * 0.9), (0.1, r), (a.FinRoot * 0.6, r * 1.02), (a.FinRoot * 1.2, r * 0.6)], Stuff.Fairing, 32);
                    Turned(V(from, y, 0), -Vector3.UnitX, [(0, r * 0.9), (0.08, r * 0.82), (0.6, r * 0.7), (0.9, 0)], Stuff.Inlet, 32, 0, null, true);
                }
            }
            if (a.Power == Power.Nose)
            {
                var from = _hull.From > 0 ? _hull.From : 0.02; var y = (_hull.Top(from) + _hull.Bottom(from)) / 2; var hub = a.High * 0.135;
                Propeller(V(from - 0.03, y + (_hull.From > 0 ? a.High * 0.05 : 0), 0), a.PropWide, a.Blades, hub);
                if (_hull.From > 0) foreach (var side in new[] { 1, -1 }) Turned(V(from - 0.012, y + a.High * 0.05, side * a.Wide * 0.17), -Vector3.UnitX, [(0, 0.075), (0.03, 0.07), (0.1, 0)], Stuff.Dark, 16);
                else foreach (var side in new[] { 1, -1 }) Rod(V(1.1, -a.High * 0.10, side * a.Wide * 0.30), V(1.45, -a.High * 0.16, side * a.Wide * 0.42), 0.09f, 0.09f, Stuff.Hot);
            }
        }

        // ---- Things of helicopters and of small ones ----

        private void Rotor()
        {
            var c = a.Own!; double Y(double y) => y - c.Mid; Vector3 At(double s, double y, double z) => V(s, Y(y), z);
            // What the engines and the gears are under.
            var highest = -9.0; var tops = new List<Func<double, double>>();
            foreach (var body in c.Cowl.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var cowl = Copter.Read(body).Select(r => r.Of).ToArray(); var (up1, half1) = (new HullShape.Curve([.. cowl.Select(r => (r[0], r[1]))]), new HullShape.Curve([.. cowl.Select(r => (r[0], r[2]))]));
                var (rows, around) = (Many(56, 14), Many(48, 14)); var (s0, s1) = (cowl[0][0], cowl[^1][0]); var top1 = cowl.Max(r => r[1]); highest = Math.Max(highest, top1);
                double Low(double s) => Math.Max(_hull.Top(s) + c.Mid, tops.Count == 0 ? -9 : tops.Max(t => t(s)) - 0.12) - 0.22;
                Vector3 Skin(double s, double angle, double more)
                {
                    var (up, half) = (up1.At(s), half1.At(s)); var low = Low(s); var (sn, cs) = Math.SinCos(angle); var r = Math.Pow(Math.Pow(Math.Abs(sn), 3.4) + Math.Pow(Math.Abs(cs), 3.4), -1 / 3.4);
                    // Its sides lean inwards.
                    var y = Math.Max(up - low, 0.02) * r * cs; return At(s, low + y + more * cs, (half * r * (1 - 0.13 * Math.Clamp(r * cs, 0, 1)) + more) * sn);
                }
                Sheet(rows, around + 1, (i, j) => Skin(s0 + (s1 - s0) * i / (rows - 1), Math.PI * (j / (double)around - 0.5), 0), (i, j) => (new((float)(s0 + (s1 - s0) * i / (rows - 1)), 0), 0), Stuff.Fairing, (i, _, p) => new(0, p.Y - (float)Y(Low(s0 + (s1 - s0) * i / (rows - 1))) + 0.3f, p.Z));
                // It takes in air at both sides, through a grille that follows its skin.
                var (g0, g1) = tops.Count == 0 ? (s0 + (s1 - s0) * 0.36, s0 + (s1 - s0) * 0.50) : (s0 + (s1 - s0) * 0.10, s0 + (s1 - s0) * 0.20); var bars = 6;
                foreach (var side in new[] { 1, -1 })
                {
                    Sheet(8, 8, (i, j) => { var (u, v) = (i / 3.5 - 1, j / 3.5 - 1); var (u1, v1) = (u * Math.Sqrt(1 - v * v * 0.22), v * Math.Sqrt(1 - u * u * 0.22)); return Skin((g0 + g1) / 2 + u1 * (g1 - g0) / 2, side * (1.13 + v1 * 0.17), 0.006); }, (i, j) => (new(i / 7f, j / 7f), 0), Stuff.Dark, (_, _, p) => new(0, 0.2f, side));
                    if (fine > 0.5f) for (var k = 0; k < bars; k++) { var sk = g0 + (g1 - g0) * (k + 0.7) / (bars + 0.4); Rod(Skin(sk, side * 0.99, 0.008), Skin(sk + 0.02, side * 1.27, 0.008), 0.010f, 0.010f, Stuff.Fairing); }
                }
                tops.Add(s => s < s0 || s > s1 ? -9 : up1.At(s));
            }
            foreach (var (_, p) in Copter.Read(c.Pipes))
                foreach (var side in p[2] == 0 && p[5] == 0 ? new[] { 1 } : [1, -1])
                {
                    var (from, to) = (At(p[0], p[1], side * p[2]), At(p[3], p[4], side * p[5])); var axis = Vector3.Normalize(to - from); var l = Vector3.Distance(from, to); var r = p[6];
                    Turned(from, axis, [(0, r * 0.94), (l * 0.6, r), (l, r * 1.06)], Stuff.Hot, 24); Turned(from, axis, [(l, r * 1.06), (l - 0.01, r * 0.94), (l - r * 1.6, r * 0.88), (l - r * 1.7, 0)], Stuff.Nozzle, 24, 0, null, true);
                }

            // The rotors: a mast, what holds the blades, and the blades as a blur.
            void Main((double S, double Y, double Wide, int Blades) m)
            {
                var foot = Math.Max(_hull.Top(m.S) + c.Mid, tops.Count == 0 ? -9 : tops.Max(t => t(m.S)) - 0.05); var k = m.Wide / 10.5; var high = m.Y - foot;
                Turned(At(m.S, foot, 0), Vector3.UnitY, [(0, 0.17 * k), (high * 0.35, 0.085 * k), (high - 0.10 * k, 0.075 * k), (high - 0.09 * k, 0.21 * k), (high - 0.03 * k, 0.30 * k), (high + 0.05 * k, 0.30 * k), (high + 0.09 * k, 0.16 * k), (high + 0.15 * k, 0.12 * k), (high + 0.17 * k, 0)], Stuff.Dark, 28);
                Turned(At(m.S, foot + high * 0.52, 0), Vector3.UnitY, [(0, 0.08 * k), (0.01, 0.25 * k), (0.05 * k, 0.25 * k), (0.06 * k, 0.08 * k)], Stuff.Metal, 24); // What tilts them.
                foreach (var i in new[] { 0, 1, 2 }) { var (sn, cs) = Math.SinCos(i * Math.Tau / 3 + 0.5); Rod(At(m.S + cs * 0.23 * k, foot + high * 0.55, sn * 0.23 * k), At(m.S + cs * 0.25 * k, m.Y - 0.04 * k, sn * 0.25 * k), 0.014f, 0.014f, Stuff.Metal); }
                _blurs.Add((At(m.S, m.Y + 0.02, 0), (float)m.Wide / 2, m.Blades, true));
            }
            Main(c.Rotor); if (c.Second is { } two) Main(two);

            // ---- Fins and what lies flat ----
            foreach (var (kind, f) in Copter.Read(c.Flats))
            {
                var stuff = kind[0] switch { 'H' => Stuff.Stab, 'M' => Stuff.Fairing, _ => Stuff.Fin }; var up = kind[0] != 'H'; var n = Many(10, 3);
                var many = f.Length / 4; if (many > 2) n = Many(34, 9);
                var lines = Enumerable.Range(0, 4).Select(k => new HullShape.Curve([.. Enumerable.Range(0, many).Select(i => (i / (many - 1.0), f[i * 4 + k]))])).ToArray();
                foreach (var side in f[2] == 0 && f[6] == 0 || kind.Length > 1 ? new[] { 1 } : [1, -1])
                {
                    var cuts = new List<Cut>(); var ring = c.Tail is { In: true } && many > 2;
                    for (var i = 0; i <= n; i++)
                    {
                        var v = i / (double)n; double L(int k) => many == 2 ? f[k] + (f[k + 4] - f[k]) * v : lines[k].At(v); var deep = L(3); var s = L(0);
                        if (v > 0.93 && kind[0] != 'M') { var cut = (v - 0.93) * 1.6 * deep; s += cut; deep -= cut * 1.4; } // Its corners are round.
                        cuts.Add(new(s, Y(L(1)), L(2), deep, up ? Math.PI / 2 * Math.Sign(f[5] - f[1]) : 0, kind[0] == 'M' ? 0.34 : ring ? Math.Clamp(0.29 * a.Length / 10 / deep, 0.10, 0.16) : 0.11, v));
                    }
                    Wing(cuts, side, stuff, 0);
                }
            }
            if (c.Tail is { } t)
            {
                var r = t.Wide / 2;
                if (t.In)
                {
                    // Within the fin: a ring on both sides, and between them the blades.
                    foreach (var side in new[] { 1, -1 })
                    {
                        var out1 = 0.172 * a.Length / 10;
                        Turned(At(t.S, t.Y, side * (out1 - 0.05)), Vector3.UnitZ * side, [(0, r * 1.20), (0.045, r * 1.12), (0.06, r * 1.05), (0.05, r), (-0.02, r * 0.97)], Stuff.Plain, 44);
                        Turned(At(t.S, t.Y, side * (out1 - 0.014)), Vector3.UnitZ * side, [(0, r * 1.0), (0.001, r * 0.24)], Stuff.Fan, 44); Turned(At(t.S, t.Y, side * (out1 - 0.012)), Vector3.UnitZ * side, [(0, r * 0.26), (0.03, r * 0.23), (0.05, 0)], Stuff.Plain, 24);
                        for (var i = 0; i < 3; i++) { var (sn, cs) = Math.SinCos(i * Math.Tau / 3 + 0.9); Rod(At(t.S + cs * r * 0.2, t.Y + sn * r * 0.2, side * (out1 - 0.004)), At(t.S + cs * r, t.Y + sn * r, side * (out1 - 0.004)), 0.018f, 0.018f, Stuff.Plain); }
                    }
                }
                else
                {
                    var z = Math.Sign(t.Z);
                    Turned(At(t.S, t.Y, 0), Vector3.UnitZ * z, [(-0.12, 0), (-0.11, 0.09), (0.02, 0.13), (Math.Abs(t.Z) * 0.6, 0.075), (Math.Abs(t.Z), 0.07), (Math.Abs(t.Z) + 0.07, 0.06), (Math.Abs(t.Z) + 0.08, 0)], Stuff.Dark, 20);
                    _blurs.Add((At(t.S, t.Y, t.Z), (float)r, -t.Blades, false));
                }
            }

            // ---- What it stands on ----
            if (c.Skids is { } k1)
                foreach (var side in new[] { 1, -1 })
                {
                    var z = side * k1.Out; const float tube = 0.05f; var low = 0.05;
                    Rod(At(k1.From + 0.35, low, z), At(k1.To, low, z), tube, tube, Stuff.Dark); var bow = new[] { (0.35, 0.0), (0.18, 0.035), (0.06, 0.12), (0.0, 0.24) };
                    for (var i = 0; i < 3; i++) Rod(At(k1.From + bow[i].Item1, low + bow[i].Item2, z), At(k1.From + bow[i + 1].Item1, low + bow[i + 1].Item2, z), tube, tube, Stuff.Dark);
                    foreach (var s in new[] { k1.A, k1.B })
                    {
                        // The tubes across are bent.
                        var top = _hull.Bottom(s) + c.Mid + 0.05; var last = At(s, top, 0);
                        for (var i = 1; i <= 7; i++) { var u = i / 7.0; var p = At(s, low + (top - low) * Math.Sqrt(Math.Max(0, 1 - Math.Pow(u, 3.2))), z * u); Rod(last, p, tube * 0.85f, tube * 0.85f, Stuff.Dark); last = p; }
                    }
                    Rod(At(k1.A + 0.05, low + 0.16, z * 1.02), At(k1.B - 0.1, low + 0.16, z * 1.02), 0.022f, 0.07f, Stuff.Dark); // A step to climb in.
                }
            foreach (var (_, w) in Copter.Read(c.Wheels))
                foreach (var side in w[2] == 0 ? new[] { 1 } : [1, -1])
                {
                    var r = w[3];
                    Turned(At(w[0], w[1], side * w[2] - r * 0.32), Vector3.UnitZ, [(0, 0), (0, r * 0.5), (0.02 * r, r * 0.86), (0.22 * r, r), (0.42 * r, r), (0.62 * r, r * 0.86), (0.64 * r, r * 0.5), (0.64 * r, 0)], Stuff.Tyre, 28);
                    Rod(At(w[0] - 0.5, _hull.Bottom(w[0] - 0.5) + c.Mid + 0.25, side * w[2] * 0.72), At(w[0], w[1], side * w[2] * 0.86), 0.06f, 0.09f, Stuff.Plain); Rod(At(w[0] - 0.05, _hull.Bottom(w[0]) + c.Mid + 0.7, side * w[2] * 0.76), At(w[0], w[1], side * w[2] * 0.88), 0.05f, 0.05f, Stuff.Metal);
                }
            foreach (var (kind, p) in Copter.Read(c.Pods))
                foreach (var side in new[] { 1, -1 })
                {
                    if (kind != "E") { Pod(At(p[0], p[1], side * p[2]), (float)p[3], (float)p[4], (float)p[5], Stuff.Fairing, kind == "B"); continue; }
                    var at = At(p[0], p[1], side * p[2]); var (l, r) = (p[3], p[4]);
                    Turned(at, -Vector3.UnitX, [(0, r * 0.72), (l * 0.04, r * 0.86), (l * 0.18, r), (l * 0.6, r), (l * 0.86, r * 0.80), (l * 0.98, r * 0.66)], Stuff.Fairing, 40);
                    Turned(at, -Vector3.UnitX, [(0, r * 0.72), (0.03, r * 0.62), (0.25, r * 0.52), (0.4, 0)], Stuff.Dark, 32, 0, null, true); Turned(at, -Vector3.UnitX, [(l * 0.95, r * 0.60), (l, r * 0.62), (l * 0.99, r * 0.52), (l * 0.9, 0)], Stuff.Hot, 32);
                }
            // A Chinook carries its rotors on two towers.
            if (c.Second is { } far)
            {
                Wing([new(1.22, Y(3.45), 0, 2.72, Math.PI / 2, 0.66, 0), new(1.38, Y(4.2), 0, 2.54, Math.PI / 2, 0.60, 0.4), new(1.46, Y(4.5), 0, 1.95, Math.PI / 2, 0.62, 0.8), new(1.62, Y(4.76), 0, 1.15, Math.PI / 2, 0.70, 1)], 1, Stuff.Fairing, 0);
                Wing([new(10.7, Y(2.7), 0, 4.95, Math.PI / 2, 0.36, 0), new(11.35, Y(4.2), 0, 4.28, Math.PI / 2, 0.34, 0.4), new(11.65, Y(4.8), 0, 3.92, Math.PI / 2, 0.32, 0.7), new(12.15, Y(5.25), 0, 3.35, Math.PI / 2, 0.30, 0.9), new(12.95, Y(5.55), 0, 1.95, Math.PI / 2, 0.34, 1)], 1, Stuff.Fairing, 0);
                foreach (var z in new[] { a.Wide / 2, -a.Wide / 2 }) _tips.Add(At(far.S - 3, 2.2, z));
            }
            else { var h = Copter.Read(c.Flats).FirstOrDefault(f => f.Kind.StartsWith('H')).Of; foreach (var side in new[] { 1, -1 }) _tips.Add(h is null ? At(2, 1, side * a.Wide / 2) : At(h[4] + 0.1, h[5], side * h[6])); }
            // Aerials.
            if (fine < 0.5f) return;
            foreach (var s in new[] { 0.52, 0.68 }) { var y = _hull.Bottom(a.Length * s * 0.6); Wing([new(a.Length * s * 0.6, y + 0.02, 0, 0.16, Math.PI / 2, 0.10, 0), new(a.Length * s * 0.6 + 0.08, y - 0.18, 0, 0.08, Math.PI / 2, 0.10, 1)], 1, Stuff.Dark, 0); }
            Rod(V(0.14, (_hull.Top(0.14) + _hull.Bottom(0.14)) / 2, 0), V(-0.28, (_hull.Top(0.14) + _hull.Bottom(0.14)) / 2, 0), 0.012f, 0.012f, Stuff.Metal);
        }

        private void Wheels()
        {
            void Wheel(double s, double y, double z, double r)
            {
                Turned(V(s, y, z - r * 0.32), Vector3.UnitZ, [(0, r * 0.5), (0.02 * r, r * 0.86), (0.22 * r, r), (0.42 * r, r), (0.62 * r, r * 0.86), (0.64 * r, r * 0.5)], Stuff.Tyre, 28);
                if (!a.Bare) Pod(V(s - r * 1.75, y + r * 0.34, z), (float)(r * 4.6), (float)(r * 0.62), (float)(r * 0.86), Stuff.Plain);
            }
            var r1 = a.High * 0.155; var low = -a.High / 2 - a.High * 0.42;
            foreach (var side in new[] { 1, -1 })
            {
                var s = a.WingAt + a.Root * (a.TailWheel ? 0.02 : a.WingY > 0 ? 0.78 : 0.52); var z = side * a.Wide * (a.WingY > 0 ? 1.12 : 1.30);
                Wheel(s, low, z, r1); Rod(V(s, a.WingY > 0 ? -a.High * 0.44 : a.WingY * a.High / 2, side * a.Wide * (a.WingY > 0 ? 0.42 : 1.30)), V(s, low + r1 * 0.3, z), 0.022f, 0.06f, Stuff.Plain);
            }
            if (a.TailWheel) { var back = a.Length * 0.965; var y = _hull.Bottom(back) - r1 * 0.9; Turned(V(back + 0.12, y, -r1 * 0.12), Vector3.UnitZ, [(0, r1 * 0.2), (0, r1 * 0.42), (r1 * 0.24, r1 * 0.42), (r1 * 0.24, r1 * 0.2)], Stuff.Tyre, 20); Rod(V(back - 0.1, _hull.Bottom(back - 0.1) + 0.03, 0), V(back + 0.12, y, 0), 0.02f, 0.03f, Stuff.Metal); return; }
            var nose = a.Length * 0.115; Wheel(nose, low, 0, r1 * 0.9); Rod(V(nose, -a.High * 0.35, 0), V(nose, low + r1 * 0.4, 0), 0.035f, 0.045f, Stuff.Plain);
        }

        private void Small()
        {
            if (fine < 0.5f) return;
            var h = a.High;
            void Aerial(double s, bool up, double size) { var y = up ? _hull.Top(s) - 0.02 : _hull.Bottom(s) + 0.02; var g = up ? 1 : -1; Wing([new(s, y, 0, size * 0.9, Math.PI / 2, 0.10, 0), new(s + size * 0.45, y + g * size, 0, size * 0.42, Math.PI / 2, 0.10, 1)], 1, Stuff.Plain, 0); }
            var one = _hull.Whole ? 0.16 : a.Form == PlaneForm.Business ? 0.22 : 0.34;
            if (a.Nose is not (NoseShape.Bubble or NoseShape.Sail or NoseShape.Fighter)) { Aerial(a.Length * 0.30, true, one); if (!_hull.Whole) { Aerial(a.Length * 0.33, false, one); Aerial(a.Length * 0.64, false, one * 0.8); } }
            if (!_hull.Whole && a.Form is not (PlaneForm.Business or PlaneForm.Airlifter or PlaneForm.Hercules or PlaneForm.Turboprop or PlaneForm.Regional or PlaneForm.FourEngines))
                Pod(V(a.Length * 0.565, _hull.Top(a.Length * 0.58) - h * 0.012, 0), (float)(h * 0.72), (float)(h * 0.15), (float)(h * 0.052), Stuff.Plain); // The dish for the internet.
            Ball(V(a.Length * 0.44, _hull.Top(a.Length * 0.44), 0), new(0.11f, 0.11f, 0.08f), Stuff.Tyre, 10);
            if (!_hull.Whole && a.Nose != NoseShape.Fighter) foreach (var side in new[] { 1, -1 }) foreach (var k in new[] { 0, 1 })
                {
                    // What measures how fast it flies.
                    var s = _hull.Eye * (0.50 + 0.06 * k); var (y, z) = _hull.At(s, side * (1.72 + 0.17 * k)); var f = V(s, y, z);
                    Rod(f, f + new Vector3(0.05f, 0, side * 0.09f), 0.012f, 0.03f, Stuff.Metal); Rod(f + new Vector3(0.03f, 0, side * 0.09f), f + new Vector3(0.26f, 0, side * 0.09f), 0.013f, 0.013f, Stuff.Metal);
                }
        }

        public PlaneMesh Make()
        {
            Hull(); Fairing(); Wings(); Tail(); Engines();
            if (a.Power == Power.Rotor) Rotor();
            if (a.Wheels) Wheels();
            Small();
            var solid = _all.Count;
            foreach (var (at, wide, blades, flat) in _blurs)
            {
                var axis = blades < 0 ? Vector3.UnitZ : flat ? Vector3.UnitY : -Vector3.UnitX; var first = _corners.Count;
                Turned(at, axis, flat ? [.. Enumerable.Range(0, 11).Select(i => (0.045 * wide * Math.Pow(Math.Max(i / 10.0, 0.02), 1.6), wide * Math.Max(i / 10.0, 0.02)))] : [.. Enumerable.Range(0, 5).Select(i => (0.0001 * i, wide * Math.Max(i / 4.0, 0.04)))], Stuff.Blur, 96, blades); // Lift bends the large ones up.
                for (var i = first; i < _corners.Count; i++) { var c = _corners[i]; c.T.X = Vector3.Distance(c.P, at) / wide; _corners[i] = c; }
            }
            return new() { Corners = [.. _corners], Triangles = [.. _all], Solid = solid, Numbers = Say() };
        }

        /// <summary>A place on the fin: how high, where 1 is its top, and how far back.</summary>
        private Vector3 Fin(double v, double u) => V(_finFrom + Math.Tan(a.FinSweep * Math.PI / 180) * a.FinHigh * v + (a.FinRoot + (a.FinTip - a.FinRoot) * v) * u, _finY + a.FinHigh * v, 0);

        /// <summary>Where the white lamp is that shines to the back, and the one there that flashes. It is never in the opening of the small engine, but below it, on the fin, or on both ends of the wings, and then Z is not 0.</summary>
        private (Vector3 Steady, Vector3? Flash) Rear()
        {
            if (a.Own is not null || a.Nose is NoseShape.Fighter or NoseShape.Sail) return (_tail, null);
            if (_hull.Whole) return (a.Id is "SR22" ? _tipBack : Fin(0.55, 1.0), null);
            var s = a.Length - 0.12; var below = V(s, _hull.Bottom(s) - 0.03, 0);
            var narrow = a.Id is "B738" or "B739" or "B737" or "B736" or "B735" or "B734" or "B733" or "B732" or "B752" or "B753" or "B762" or "B763" or "B764" || a.Id.EndsWith('+') && a.Id[0] == 'B';
            if (narrow) return (_tipBack, below);
            // With the tailplane on top of the fin it is there, where nothing is behind it.
            return a.StabUp > 0.8 && a.Power == Power.TailFans ? (Fin(0.99, 1.0), null) : (below, below);
        }

        private Vector4[] Say()
        {
            var n = new Vector4[NumbersLong];
            static Vector4 F(double x, double y = 0, double z = 0, double w = 0) => new((float)x, (float)y, (float)z, (float)w);
            var panes = _hull.Panes; var crown = _hull.Top(a.Length * 0.5); 
            n[0] = F(a.Length, a.Wide / 2, a.High / 2, crown);
            n[1] = F(a.Pitch, a.PaneWide / 2, a.PaneHigh / 2, a.PaneY);
            // The second row is far up in a jumbo, and in the other one all along.
            n[2] = F(a.PaneFrom, a.PaneTo, a.Upper > 0 ? a.Nose == NoseShape.Jumbo ? 9.2 : 12.6 : 0, a.Row != "" ? a.Bits(0) + (a.Oval ? 1 << 20 : 0) : a.Upper);
            // In a helicopter the first of them is where the pilots sit: behind the window of their door.
            var door = Copter.Read(a.Own?.Panes ?? "").FirstOrDefault(p => p.Kind == "S").Of;
            n[3] = F(a.Own is not null ? door is null ? _hull.Eye : (door[0] + door[2] + door[4] + door[6]) / 4 + 0.05 : a.Nose == NoseShape.Jumbo ? 2.45 : 2.7, a.Id is "A359" or "A35K" or "A339" or "A338" ? 1 : 0, _hull.Eye, panes.Length);
            if (a.Row != "") n[3].X = a.Bits(1); // Which windows each side has, instead of an upper row.
            for (var i = 0; i < 6; i++) { var d = i < a.Doors.Length ? a.Doors[i] : 0; if (i < 4) n[4][i] = (float)d; else n[5][i - 4] = (float)d; }
            if (_hull.Whole) { var at = a.Length * (a.Own is null ? 0.70 : 0.645); foreach (var p in panes) if (a.Body != "" && !p.Around) at = Math.Max(at, Math.Max(p.A1, p.A2) + p.Step * p.More + 0.66); var (up, low) = (_hull.Top(at), _hull.Bottom(at)); n[44] = F(at, (up + low) / 2, Math.Min((up - low) * 0.32, a.Own is null ? 0.15 : 0.24)); } // Its registration.
            if (a.Ridge > 0) n[44].W = (float)(a.RidgeHigh / a.FinHigh); // Only above it the front edge of the fin is metal.
            n[5].Z = _hull.Whole ? 1 : 0; n[5].W = (int)a.Form;
            n[6] = F(_finFrom, _finY, a.FinHigh, a.FinRoot);
            n[7] = F(Math.Tan(a.FinSweep * Math.PI / 180), a.FinTip, a.Length - a.TailLong, a.StabSpan / 2);
            n[8] = F(a.Wide / 2, a.Span / 2, a.Bend * a.Span / 2, WingFlat);
            n[9] = F(a.WingAt, a.Root, a.Mid, a.Tip);
            for (var i = 0; i < 2 && i < _tips.Count; i++) n[10 + i] = new(_tips[i], 0);
            var (rear, flash) = Rear();
            n[12] = new(rear, flash?.Y ?? 0); n[13] = F(flash?.X ?? 0, _hull.Top(a.Length * 0.44) + 0.1, a.Length / 2 - a.Length * 0.44, _hull.Bottom(a.Length * 0.44) - 0.05);
            // Small ones have the red one on top of the fin.
            if (_hull.Whole && a.Own is null && a.FinHigh > 0) { var top = Fin(1, 0.45); (n[13].Y, n[13].Z) = (top.Y + 0.05f, top.X); }
            n[14] = F(a.EngineAt, a.EngineAt2, a.EngineWide, a.EngineLong); n[15] = F(a.Blades, a.PropWide, (int)a.Power, a.Own is not null ? a.Engines : a.Mixed ? 1 : 0);
            for (var i = 0; i < panes.Length && i < 6; i++)
            {
                var p = panes[i]; var k = p.Around ? Math.PI / 180 : 1;
                n[16 + i * 2] = F(p.A0 * k, p.Y0, p.A1 * k, p.Y1); n[17 + i * 2] = F(p.A2 * k, p.Y2, p.A3 * k, p.Y3); n[28 + i] = F(p.Around ? 1 : p.Oval ? 0.25 : 0, 0, p.Step, p.More);
            }
            n[29].Y = a.FinEngine ? (float)TailEngine : 0;
            // The longest a name may be: up to the propellers, when those are beside the windows.
            n[28].Y = (float)(a.Nacelle == "" ? a.Length * 0.47 : Math.Max(2.4, a.WingAt + double.Parse(a.Nacelle.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture) - Math.Abs(a.Doors.FirstOrDefault()) - 1.6));
            return n;
        }
    }
}
