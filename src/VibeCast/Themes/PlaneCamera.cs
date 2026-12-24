using System.Numerics;

namespace VibeCast;

/// <summary>The camera of Airplanes. The program on the graphics card gets it from here, so both always agree about where something is.</summary>
internal readonly struct PlaneCamera
{
    public const float Usual = 1.25f;
    public readonly Vector3 Eye, Ahead, Right, Up;
    /// <summary>How far it leans to its right, in radians, and how near its lens brings everything.</summary>
    public readonly float Lean, Lens;

    public PlaneCamera(Vector3 eye, Vector3 ahead, float lean = 0, float lens = Usual)
    {
        (Eye, Ahead, Lean, Lens) = (eye, Vector3.Normalize(ahead), lean, lens);
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, Ahead));
        var up = Vector3.Cross(Ahead, right);
        var (s, c) = MathF.SinCos(lean);
        (Right, Up) = (right * c + up * s, up * c - right * s);
    }

    /// <param name="turn">Where it looks: 0 is north and a quarter of a turn is east. In radians, as is up.</param>
    public static Vector3 Way(float turn, float up) => new(MathF.Sin(turn) * MathF.Cos(up), MathF.Sin(up), MathF.Cos(turn) * MathF.Cos(up));

    /// <summary>Where something is on the page, in parts of its height, with the middle of its width at 0. Null is behind the camera.</summary>
    public Vector2? Spot(Vector3 p)
    {
        var v = p - Eye;
        var far = Vector3.Dot(v, Ahead);
        return far < 0.01f ? null : new(Vector3.Dot(v, Right) / far * Lens, 0.5f - Vector3.Dot(v, Up) / far * Lens);
    }

    /// <summary>One that has this at that place of the page.</summary>
    public static PlaneCamera At(Vector3 eye, Vector3 what, Vector2 spot, float lean = 0, float lens = Usual)
    {
        var d = what - eye;
        var (turn, up) = (MathF.Atan2(d.X, d.Z), MathF.Asin(Math.Clamp(Vector3.Normalize(d).Y, -1, 1)));
        var c = new PlaneCamera(eye, Way(turn, up), lean, lens);
        // Turning is not quite the same as moving something on the page, but some steps bring it there.
        for (var i = 0; i < 6; i++)
        {
            if (c.Spot(what) is not { } now) break;
            var off = (now - spot) / lens;
            var (s, k) = MathF.SinCos(lean);
            (turn, up) = (turn + (off.X * k + off.Y * s) / Math.Max(0.25f, MathF.Cos(up)), Math.Clamp(up - (off.Y * k - off.X * s), -1.45f, 1.45f));
            c = new(eye, Way(turn, up), lean, lens);
        }
        return c;
    }

    public void Into(ref ThemeMoment m) => (m.Eye, m.Ahead) = (new(Eye, Lens), new(Ahead, Lean));

    /// <summary>The camera of a page over it that shows everything: slowly from one side to the other.</summary>
    /// <param name="free">How much of the page is out of the way.</param>
    public static PlaneCamera Over(double t, float free)
    {
        var a = (float)(0.10 * Math.Sin(t * 0.021));
        return new(new(13 * MathF.Sin(a), float.Lerp(2.7f, 5.6f, free), -13 * MathF.Cos(a)), new(-MathF.Sin(a), -float.Lerp(0.185f, 0.200f, free), MathF.Cos(a)));
    }

    /// <summary>On the way from one to another, from 0 to 1.</summary>
    public static PlaneCamera Between(in PlaneCamera a, in PlaneCamera b, float u) =>
        u <= 0 ? a : u >= 1 ? b : new(Vector3.Lerp(a.Eye, b.Eye, u), Turned(a.Ahead, b.Ahead, u), float.Lerp(a.Lean, b.Lean, u), float.Lerp(a.Lens, b.Lens, u));

    private static Vector3 Turned(Vector3 a, Vector3 b, float u)
    {
        var (ta, tb) = (MathF.Atan2(a.X, a.Z), MathF.Atan2(b.X, b.Z));
        var (ua, ub) = (MathF.Asin(Math.Clamp(a.Y, -1, 1)), MathF.Asin(Math.Clamp(b.Y, -1, 1)));
        return Way(ta + MathF.IEEERemainder(tb - ta, MathF.Tau) * u, float.Lerp(ua, ub, u));
    }
}
