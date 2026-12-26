using System.Numerics;

namespace VibeCast.Core.Physics;

/// <summary>A place where two parts touch, or are about to.</summary>
/// <param name="Out">From the first to the second.</param>
/// <param name="Gap">How far they are apart there, below 0 when they are in each other.</param>
internal readonly record struct Touching(Vector3 At, Vector3 Out, float Gap);

/// <summary>Finds where parts touch.</summary>
internal static class Touch
{
    /// <summary>Writes up to eight places and says how many.</summary>
    /// <param name="near">Places with a gap up to this count too, so that nothing passes through anything.</param>
    public static int Find(Part a, Part b, float near, Span<Touching> to)
    {
        switch (a.Kind, b.Kind)
        {
            case (PartKind.Rod, PartKind.Rod): return Rods(a, b, near, to);
            case (PartKind.Rod, PartKind.Block): return RodBlock(a, b, near, to);
            case (PartKind.Block, PartKind.Rod): return Swap(RodBlock(b, a, near, to), to);
            case (PartKind.Block, PartKind.Block): return Blocks(a, b, near, to);
            case (PartKind.Rod, PartKind.Field): return RodField(a, b, near, to);
            case (PartKind.Field, PartKind.Rod): return Swap(RodField(b, a, near, to), to);
            default: return 0;
        }
    }

    private static int Swap(int n, Span<Touching> to) { for (var i = 0; i < n; i++) to[i] = to[i] with { Out = -to[i].Out }; return n; }

    private static int RodField(Part rod, Part ground, float near, Span<Touching> to)
    {
        var n = 0;
        for (var i = 0; i < (rod.A == rod.B ? 1 : 2); i++)
        {
            var p = i == 0 ? rod.At : rod.To;
            var s = ground.Surface!(p);
            var gap = s.W - rod.Radius;
            if (gap > near) continue;
            var o = new Vector3(s.X, s.Y, s.Z);
            to[n++] = new(p - o * (rod.Radius + gap / 2), -o, gap);
        }
        return n;
    }

    private static int Rods(Part a, Part b, float near, Span<Touching> to)
    {
        var (d1, d2, r) = (a.To - a.At, b.To - b.At, a.At - b.At);
        var (l1, l2) = (d1.LengthSquared(), d2.LengthSquared());
        var n = 0;
        // Side by side: both ends of the part where they lie along each other.
        if (l1 > 1e-8f && l2 > 1e-8f && Vector3.Cross(d1, d2).LengthSquared() < 0.012f * l1 * l2)
        {
            var (s0, s1) = (Vector3.Dot(b.At - a.At, d1) / l1, Vector3.Dot(b.To - a.At, d1) / l1);
            var (from, till) = (Math.Clamp(Math.Min(s0, s1), 0, 1), Math.Clamp(Math.Max(s0, s1), 0, 1));
            if (till - from > 0.05f)
            {
                for (var i = 0; i < 2; i++)
                {
                    var p = a.At + d1 * (i == 0 ? from : till);
                    var q = b.At + d2 * Math.Clamp(Vector3.Dot(p - b.At, d2) / l2, 0, 1);
                    n += Balls(p, a.Radius, q, b.Radius, near, to[n..]);
                }
                return n;
            }
        }
        float s, t;
        if (l1 <= 1e-8f && l2 <= 1e-8f) (s, t) = (0, 0);
        else if (l1 <= 1e-8f) (s, t) = (0, Math.Clamp(Vector3.Dot(d2, r) / l2, 0, 1));
        else
        {
            var c = Vector3.Dot(d1, r);
            if (l2 <= 1e-8f) (s, t) = (Math.Clamp(-c / l1, 0, 1), 0);
            else
            {
                var (f, e) = (Vector3.Dot(d2, r), Vector3.Dot(d1, d2));
                var det = l1 * l2 - e * e;
                s = det > 1e-12f ? Math.Clamp((e * f - c * l2) / det, 0, 1) : 0;
                t = (e * s + f) / l2;
                if (t < 0) (s, t) = (Math.Clamp(-c / l1, 0, 1), 0); else if (t > 1) (s, t) = (Math.Clamp((e - c) / l1, 0, 1), 1);
            }
        }
        return Balls(a.At + d1 * s, a.Radius, b.At + d2 * t, b.Radius, near, to);
    }

    private static int Balls(Vector3 p, float rp, Vector3 q, float rq, float near, Span<Touching> to)
    {
        var d = q - p;
        var l = d.Length();
        if (l - rp - rq > near) return 0;
        var o = l > 1e-6f ? d / l : Vector3.UnitY;
        to[0] = new(p + o * (rp + (l - rp - rq) / 2), o, l - rp - rq);
        return 1;
    }

    private static float Of(Vector3 v, int i) => i == 0 ? v.X : i == 1 ? v.Y : v.Z;
    private static Vector3 Unit(int i, float s = 1) => i == 0 ? new(s, 0, 0) : i == 1 ? new(0, s, 0) : new(0, 0, s);

    private static int RodBlock(Part rod, Part block, float near, Span<Touching> to)
    {
        // In the space of the block.
        Vector3 In(Vector3 p) { p -= block.At; return new(Vector3.Dot(p, block.X), Vector3.Dot(p, block.Y), Vector3.Dot(p, block.Z)); }
        Vector3 Back(Vector3 v) => block.X * v.X + block.Y * v.Y + block.Z * v.Z;
        var (h, p, q) = (block.Half, In(rod.At), In(rod.To));
        var d = q - p;
        var thick = rod.Radius + block.Radius;
        var ball = rod.A == rod.B;

        // How far a place on the line is from the block falls and then rises, so where it is smallest can be found by halves.
        float Slope(float s) { var x = p + d * s; return Vector3.Dot(x - Vector3.Clamp(x, -h, h), d); }
        var at = 0f;
        if (!ball)
        {
            if (Slope(0) >= 0) at = 0; else if (Slope(1) <= 0) at = 1;
            else { var (lo, hi) = (0f, 1f); for (var i = 0; i < 18; i++) { at = (lo + hi) / 2; if (Slope(at) < 0) lo = at; else hi = at; } }
        }
        var c = p + d * at;
        var away = c - Vector3.Clamp(c, -h, h);
        var far = away.Length();
        if (far - thick > near) return 0;
        Vector3 o; // From the block to the rod.
        int axis;
        if (far > 1e-5f)
        {
            o = away / far;
            var ab = Vector3.Abs(o);
            axis = ab.X > ab.Y ? ab.X > ab.Z ? 0 : 2 : ab.Y > ab.Z ? 1 : 2;
            if (Of(ab, axis) < 0.985f) axis = -1; else o = Unit(axis, MathF.Sign(Of(o, axis)));
        }
        else
        {
            // The line itself goes into the block: out through the side or edge that is nearest.
            var (best, way) = (float.MaxValue, 0);
            for (var i = 0; i < 6; i++)
            {
                var g = i % 2 == 0 ? 1 : -1;
                var deep = Of(h, i / 2) - Math.Min(g * Of(p, i / 2), g * Of(q, i / 2));
                if (deep < best) (best, way) = (deep, i);
            }
            o = Unit(way / 2, way % 2 == 0 ? 1 : -1);
            axis = way / 2;
            if (!ball)
                for (var i = 0; i < 3; i++)
                {
                    var x = Vector3.Cross(Unit(i), d);
                    var l = x.Length();
                    if (l < 1e-4f * d.Length()) continue;
                    x /= l;
                    var off = Vector3.Dot(x, p);
                    if (off < 0) (x, off) = (-x, -off);
                    var deep = Vector3.Dot(Vector3.Abs(x), h) - off;
                    if (deep < best - 0.0004f) (best, o, axis) = (deep, x, -1);
                }
            if (axis < 0)
            {
                // Across an edge of the block: the place on the line that is deepest along that way.
                var edge = new Vector3(MathF.CopySign(h.X, o.X), MathF.CopySign(h.Y, o.Y), MathF.CopySign(h.Z, o.Z));
                var side = Math.Abs(o.X) < 1e-4f ? 0 : Math.Abs(o.Y) < 1e-4f ? 1 : 2;
                var (u, v) = ((side + 1) % 3, (side + 2) % 3);
                var (du, dv) = (Of(d, u), Of(d, v));
                var s = Math.Clamp(((Of(edge, u) - Of(p, u)) * du + (Of(edge, v) - Of(p, v)) * dv) / Math.Max(1e-9f, du * du + dv * dv), 0, 1);
                to[0] = new(rod.At + (rod.To - rod.At) * s, -Back(o), -best - thick);
                return 1;
            }
        }
        if (ball || axis < 0)
        {
            var gap = axis < 0 || far > 1e-5f ? far - thick : Vector3.Dot(o, c) - Of(h, axis) - thick;
            var on = c - o * (rod.Radius + gap / 2);
            to[0] = new(block.At + Back(on), -Back(o), gap);
            return 1;
        }
        // Lying on a side: both ends of what is over it.
        var (lo1, hi1) = (0f, 1f);
        for (var i = 0; i < 3; i++)
        {
            if (i == axis) continue;
            var (x, dx, w) = (Of(p, i), Of(d, i), Of(h, i));
            if (Math.Abs(dx) < 1e-7f) continue;
            var (s0, s1) = ((-w - x) / dx, (w - x) / dx);
            if (s0 > s1) (s0, s1) = (s1, s0);
            (lo1, hi1) = (Math.Max(lo1, s0), Math.Min(hi1, s1));
        }
        var n = 0;
        if (hi1 < lo1) (lo1, hi1) = (at, at);
        for (var i = 0; i < (hi1 - lo1 < 0.04f ? 1 : 2); i++)
        {
            var x = p + d * (hi1 - lo1 < 0.04f ? at : i == 0 ? lo1 : hi1);
            var gap = Vector3.Dot(o, x) - Of(h, axis) - thick;
            if (gap > near) continue;
            to[n++] = new(block.At + Back(x - o * (rod.Radius + gap / 2)), -Back(o), gap);
        }
        return n;
    }

    private static Vector3 Side(Part p, int i) => i == 0 ? p.X : i == 1 ? p.Y : p.Z;

    private static int Blocks(Part a, Part b, float near, Span<Touching> to)
    {
        var d = b.At - a.At;
        var round = a.Radius + b.Radius;
        Span<float> r = stackalloc float[9];
        for (var i = 0; i < 3; i++) for (var j = 0; j < 3; j++) r[i * 3 + j] = Vector3.Dot(Side(a, i), Side(b, j));
        var (best, which) = (float.MinValue, -1);
        for (var i = 0; i < 3; i++)
        {
            var gap = Math.Abs(Vector3.Dot(d, Side(a, i))) - Of(a.Half, i) - Math.Abs(r[i * 3]) * b.Half.X - Math.Abs(r[i * 3 + 1]) * b.Half.Y - Math.Abs(r[i * 3 + 2]) * b.Half.Z;
            if (gap - round > near) return 0;
            if (gap > best) (best, which) = (gap, i);
        }
        for (var j = 0; j < 3; j++)
        {
            var gap = Math.Abs(Vector3.Dot(d, Side(b, j))) - Of(b.Half, j) - Math.Abs(r[j]) * a.Half.X - Math.Abs(r[3 + j]) * a.Half.Y - Math.Abs(r[6 + j]) * a.Half.Z;
            if (gap - round > near) return 0;
            if (gap > best + 0.0002f) (best, which) = (gap, 3 + j);
        }
        var (edge, ways) = (float.MinValue, (I: 0, J: 0));
        var cross = Vector3.Zero;
        for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
            {
                var x = Vector3.Cross(Side(a, i), Side(b, j));
                var l = x.Length();
                if (l < 0.05f) continue;
                x /= l;
                var off = Vector3.Dot(d, x);
                if (off < 0) (x, off) = (-x, -off);
                var gap = off - Reach(a, x) - Reach(b, x);
                if (gap - round > near) return 0;
                if (gap > edge) (edge, ways, cross) = (gap, (i, j), x);
            }
        if (edge > best + 0.0006f)
        {
            // Two edges cross each other.
            var (pa, pb) = (Corner(a, cross), Corner(b, -cross));
            var (ua, ub) = (Side(a, ways.I), Side(b, ways.J));
            // The middles of those edges, and then the places on them that are nearest.
            pa -= ua * Vector3.Dot(pa - a.At, ua);
            pb -= ub * Vector3.Dot(pb - b.At, ub);
            var (w, e) = (pa - pb, Vector3.Dot(ua, ub));
            var (f, g) = (Vector3.Dot(ua, w), Vector3.Dot(ub, w));
            var det = 1 - e * e;
            var s = Math.Clamp(det > 1e-6f ? (e * g - f) / det : 0, -Of(a.Half, ways.I), Of(a.Half, ways.I));
            var t = Math.Clamp(det > 1e-6f ? (g - e * f) / det : 0, -Of(b.Half, ways.J), Of(b.Half, ways.J));
            to[0] = new((pa + ua * s + pb + ub * t) / 2, cross, edge - round);
            return 1;
        }

        // A side of one of them, and what lies over it of the other.
        var first = which < 3;
        var (on, other) = first ? (a, b) : (b, a);
        var axis = which % 3;
        var o = Side(on, axis);
        if (Vector3.Dot(other.At - on.At, o) < 0) o = -o;
        var (facing, least) = (0, 0f);
        for (var i = 0; i < 3; i++) if (Vector3.Dot(Side(other, i), o) is var k && Math.Abs(k) > Math.Abs(least)) (facing, least) = (i, k);
        var middle = other.At - Side(other, facing) * MathF.Sign(least) * Of(other.Half, facing);
        var (i1, i2) = ((facing + 1) % 3, (facing + 2) % 3);
        var (v1, v2) = (Side(other, i1) * Of(other.Half, i1), Side(other, i2) * Of(other.Half, i2));
        Span<Vector3> poly = stackalloc Vector3[12], next = stackalloc Vector3[12];
        (poly[0], poly[1], poly[2], poly[3]) = (middle + v1 + v2, middle - v1 + v2, middle - v1 - v2, middle + v1 - v2);
        var many = 4;
        for (var k = 1; k <= 2; k++)
        {
            var side = Side(on, (axis + k) % 3);
            var wide = Of(on.Half, (axis + k) % 3);
            for (var g = -1; g <= 1; g += 2)
            {
                var m = 0;
                for (var i = 0; i < many; i++)
                {
                    var (p, q) = (poly[i], poly[(i + 1) % many]);
                    var (gp, gq) = (g * Vector3.Dot(p - on.At, side) - wide, g * Vector3.Dot(q - on.At, side) - wide);
                    if (gp <= 0) next[m++] = p;
                    if (gp * gq < 0) next[m++] = p + (q - p) * (gp / (gp - gq));
                }
                many = m;
                next[..m].CopyTo(poly);
                if (m == 0) return 0;
            }
        }
        var top = Of(on.Half, axis);
        var n = 0;
        var way = first ? o : -o;
        Span<Touching> all = stackalloc Touching[12];
        for (var i = 0; i < many; i++)
        {
            var gap = Vector3.Dot(poly[i] - on.At, o) - top - round;
            if (gap <= near) all[n++] = new(poly[i] - o * (gap / 2 + other.Radius), way, gap);
        }
        if (n <= 4) { all[..n].CopyTo(to); return n; }
        // Four are enough: the deepest, the one farthest from it, and the two that span the most to both sides.
        var one = 0;
        for (var i = 1; i < n; i++) if (all[i].Gap < all[one].Gap - 1e-5f) one = i;
        var two = one;
        for (var (i, l) = (0, 0f); i < n; i++) if ((all[i].At - all[one].At).LengthSquared() is var k && k > l) (two, l) = (i, k);
        var (three, four, most, fewest) = (-1, -1, 1e-9f, -1e-9f);
        for (var i = 0; i < n; i++)
        {
            var k = Vector3.Dot(Vector3.Cross(all[two].At - all[one].At, all[i].At - all[one].At), o);
            if (k > most) (three, most) = (i, k); else if (k < fewest) (four, fewest) = (i, k);
        }
        (to[0], to[1], n) = (all[one], all[two], 2);
        if (three >= 0) to[n++] = all[three];
        if (four >= 0) to[n++] = all[four];
        return n;
    }

    private static float Reach(Part p, Vector3 x) => Math.Abs(Vector3.Dot(p.X, x)) * p.Half.X + Math.Abs(Vector3.Dot(p.Y, x)) * p.Half.Y + Math.Abs(Vector3.Dot(p.Z, x)) * p.Half.Z;
    private static Vector3 Corner(Part p, Vector3 x) => p.At + p.X * MathF.CopySign(p.Half.X, Vector3.Dot(p.X, x)) + p.Y * MathF.CopySign(p.Half.Y, Vector3.Dot(p.Y, x)) + p.Z * MathF.CopySign(p.Half.Z, Vector3.Dot(p.Z, x));
}
