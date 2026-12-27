using System.Collections.Concurrent;
using System.Numerics;

namespace VibeCast.Core;

/// <summary>
/// The way of a camera from outside into the seat of a cockpit: along the aircraft, in through the window beside the pilot and back between the seats. All of it is in
/// metres in the directions of the aircraft: x to the nose, y up and z to the right. The way out is the same one back.
/// </summary>
public sealed class CabinWay
{
    private static readonly ConcurrentDictionary<int, CabinWay> _all = new();
    public static CabinWay Of(Airframe a) => _all.GetOrAdd(a.Number, _ => new CabinWay(a));

    /// <summary>Where one sits, the middle of the window at the right, and what the eyes are on while one comes in: the panel.</summary>
    public Vector3 Seat { get; }
    public Vector3 Window { get; }
    public Vector3 Panel { get; }
    /// <summary>From where one comes to that window.</summary>
    public Vector3 From { get; }
    /// <summary>How long the way within is, and so also how near everything is there.</summary>
    public float Long { get; }

    private readonly Vector3 _out, _in;
    private readonly float _clear;

    public CabinWay(Airframe a, (float Turn, float Up, float Clear)? from = null)
    {
        var hull = new HullShape(a);
        Seat = CabinMesh.Seat(a);
        Window = Pane(a, hull, Seat);
        // Large ones: abeam and a little from behind, close along the hull and over the wing. Around all others it stays clear of wings and propellers first.
        // Then it comes in over a low wing, below a high one, and always below a rotor. CabinWayTests looks at what is in the way.
        var high = a.WingY > 0.75; var most = (float)Math.Max(a.Length, a.Span) * 0.65f;
        var (turn, up, clear) = from ?? a.Power switch
        {
            Power.Rotor => (80, 4, most),
            Power.Nose => high ? (58, -10, most) : (100, 20, most),
            Power.Props => high ? (60, 6, most) : (100, 20, most),
            Power.None => (80, -10, most),
            _ => (100f, 6f, a.Length < 20 ? most : 0f),
        };
        _clear = clear;
        var (st, ct) = MathF.SinCos(turn * MathF.PI / 180); var (su, cu) = MathF.SinCos(up * MathF.PI / 180);
        From = new(ct * cu, su, st * cu);
        Long = Math.Max(Vector3.Distance(Window, Seat), 0.3f);
        // In before the head of the pilot, and back between the seats.
        (_out, _in) = (Window - From * (Long * 0.45f) + new Vector3(Long * 0.12f, Long * 0.05f, 0), Seat + new Vector3(Long * 0.45f, Long * 0.08f, 0));
        Panel = Seat + new Vector3(Math.Max(1.15f * Long, 0.6f), -0.28f * Long, 0);
    }

    /// <summary>The window beside the pilots, which is the one that looks most to the side.</summary>
    private static Vector3 Pane(Airframe a, HullShape hull, Vector3 seat)
    {
        double Wide(double s, double y)
        {
            var (lo, hi) = (0.02, Math.PI - 0.02);
            for (var i = 0; i < 30; i++) { var m = (lo + hi) / 2; if (hull.At(s, m).Y > y) lo = m; else hi = m; }
            return hull.At(s, lo).Z;
        }
        var best = (Score: double.MinValue, At: default(Vector3));
        foreach (var p in hull.Panes)
        {
            // Nearer to its front edge, or the head of the pilot is in the way.
            var (at, y) = ((p.A0 + p.A3) * 0.38 + (p.A1 + p.A2) * 0.12, (p.Y0 + p.Y1) * 0.18 + (p.Y2 + p.Y3) * 0.32);
            double s, z;
            if (p.Around)
            {
                var (sin, cos) = Math.SinCos(at * Math.PI / 180);
                var (lo, hi) = (0.0, a.Wide * 2);
                for (var i = 0; i < 40; i++) { var m = (lo + hi) / 2; if (m * sin < Wide(hull.Eye - m * cos, y)) lo = m; else hi = m; }
                (s, z) = (hull.Eye - lo * cos, lo * sin);
            }
            else (s, z) = (at, Wide(at, y));
            var v = new Vector3((float)(a.Length / 2 - s), (float)y, (float)z);
            var d = v - seat;
            // Beside the pilots or a bit ahead of them, and not one of those behind.
            var ahead = MathF.Atan2(d.Z, d.X) * 180 / MathF.PI;
            var score = -Math.Abs(ahead - 62) - Math.Abs(d.Y) * 10;
            if (score > best.Score) best = (score, v);
        }
        return best.At;
    }

    /// <summary>Where the camera is on it.</summary>
    /// <param name="done">0 is outside and 1 in the seat.</param>
    /// <param name="outside">Where it comes from. It may move on meanwhile.</param>
    /// <param name="side">1 is in through the window at the right, and -1 through the one at the left.</param>
    public Vector3 At(float done, Vector3 outside, float side)
    {
        outside.Z *= side;
        var off = outside - Window; var far = off.Length();
        // Far away it covers a share of the distance at a time, and close by the same length, so that it always seems to go as fast.
        var (outer, inner) = (MathF.Log(1 + far / Long), 1.15f);
        var left = (1 - done) * (outer + inner);
        Vector3 p;
        if (left <= inner)
        {
            var u = 1 - left / inner; var v = 1 - u;
            p = Window * (v * v * v) + _out * (3 * v * v * u) + _in * (3 * v * u * u) + Seat * (u * u * u);
        }
        else
        {
            var (r, v) = (Long * (MathF.Exp(left - inner) - 1), (left - inner) / outer);
            // Closer than that it comes straight on.
            var near = Math.Min(MathF.Log(1 + _clear / Long) / outer, 0.6f); v = Math.Max(0, (v - near) / (1 - near));
            p = Window + Between(From, off / far, v * v * (3 - 2 * v)) * r;
        }
        p.Z *= side;
        return p;
    }

    /// <summary>From one direction to another, evenly.</summary>
    private static Vector3 Between(Vector3 a, Vector3 b, float u)
    {
        var angle = MathF.Acos(Math.Clamp(Vector3.Dot(a, b), -1, 1));
        if (angle < 0.001f) return b;
        if (angle > 3.10f) b = Vector3.Normalize(b + new Vector3(0, 0.1f, 0.1f)); // Right through the middle there is no way that is shorter than others.
        var s = MathF.Sin(angle);
        return Vector3.Normalize((a * MathF.Sin((1 - u) * angle) + b * MathF.Sin(u * angle)) / s);
    }
}
