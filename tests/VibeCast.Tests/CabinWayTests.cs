using Xunit;
using System.Numerics;
using VibeCast.Core;

public class CabinWayTests
{
    private static float Far(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        // From a point to a triangle.
        var (ab, ac, ap) = (b - a, c - a, p - a);
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap); if (d1 <= 0 && d2 <= 0) return ap.Length();
        var bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp); if (d3 >= 0 && d4 <= d3) return bp.Length();
        var vc = d1 * d4 - d3 * d2; if (vc <= 0 && d1 >= 0 && d3 <= 0) return Vector3.Distance(p, a + ab * (d1 / Math.Max(d1 - d3, 1e-12f)));
        var cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp); if (d6 >= 0 && d5 <= d6) return cp.Length();
        var vb = d5 * d2 - d1 * d6; if (vb <= 0 && d2 >= 0 && d6 <= 0) return Vector3.Distance(p, a + ac * (d2 / Math.Max(d2 - d6, 1e-12f)));
        var va = d3 * d6 - d5 * d4; if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return Vector3.Distance(p, b + (c - b) * ((d4 - d3) / Math.Max(d4 - d3 + d5 - d6, 1e-12f)));
        var k = 1 / Math.Max(va + vb + vc, 1e-12f); return Vector3.Distance(p, a + ab * (vb * k) + ac * (vc * k));
    }

    private static (float Far, int Stuff) Nearest(PlaneMesh m, Vector3 p, Func<float, bool> what)
    {
        var best = (Far: 9999f, Stuff: -1);
        for (var i = 0; i + 2 < m.Triangles.Length; i += 3)
        {
            var c = m.Corners[m.Triangles[i]]; if (!what(c.Stuff)) continue;
            var (a, b, e) = (c.P, m.Corners[m.Triangles[i + 1]].P, m.Corners[m.Triangles[i + 2]].P);
            if (Vector3.Distance(p, a) - Math.Max(Vector3.Distance(a, b), Vector3.Distance(a, e)) > best.Far) continue;
            if (Far(p, a, b, e) is var d && d < best.Far) best = (d, (int)c.Stuff);
        }
        return best;
    }

    /// <summary>Chase, side, front, above and below, as the director of Airplanes has them, on this side.</summary>
    internal static IEnumerable<Vector3> Starts(Airframe a)
    {
        foreach (var (turn, up) in new[] { (0.84f, 0.24f), (0.53f, 0.07f), (0.16f, 0.13f), (0.93f, 1.10f), (0.78f, -0.42f) })
        {
            var (st, ct) = MathF.SinCos(turn * MathF.PI); var (su, cu) = MathF.SinCos(up);
            yield return new Vector3(ct * cu, su, st * cu) * (float)a.Length * 2.2f;
        }
    }

    /// <summary>For all types: the camera never goes through a wing, a propeller, the hull beside its window, or a seat.</summary>
    [Fact]
    public void NothingIsInItsWay()
    {
        var wrong = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(Airframe.Every, a =>
        {
            var way = CabinWay.Of(a); var (hull, room) = (PlaneMesh.Of(a, 0.5f), CabinMesh.Of(a));
            var n = 0;
            foreach (var from in Starts(a))
            {
                for (var i = 0; i < 60; i++)
                {
                    var p = way.At(i / 60f, from, 1); var r = Vector3.Distance(p, way.Window);
                    if (r < 0.3f || p.Z < way.Window.Z) break;
                    var (d, stuff) = Nearest(hull, p, _ => true);
                    if (d < Math.Min(r, 1.5f) * 0.24f) wrong.Add($"{a.Id} from {n}: {d:0.00} m from its {(Stuff)stuff}, {r:0.0} m before the window");
                }
                n++;
            }
            for (var i = 0; i <= 120; i++)
            {
                var p = way.At(i / 120f, Starts(a).First(), 1); if (Vector3.Distance(p, way.Window) > 0.02f && p.Z > way.Window.Z) continue;
                var (d, stuff) = Nearest(room, p, s => s > 32.5f);
                if (d < 0.055f) wrong.Add($"{a.Id} inside: {d:0.00} m from its {(Inside)stuff} at {p:0.00}");
            }
        });
        Assert.True(wrong.IsEmpty, string.Join("\n", wrong.Order()));
    }
}
