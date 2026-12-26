using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>From where a machine is looked at, in the room.</summary>
internal static class CraneCamera
{
    /// <summary>From one machine to the next.</summary>
    public const float Apart = 1.14f;
    /// <summary>Half of what is seen at a distance of 1, from the middle to the top.</summary>
    public const float Lens = 0.34f;

    /// <param name="side">0 from the front, 1 from its left side, where one sees how far back the claw is.</param>
    /// <param name="near">How much one leans in, while the claw goes down.</param>
    public static (Vector3 Eye, Vector3 To) Play(CraneStand stand, float side, float near)
    {
        var g = stand.Game;
        var (w, h, d) = (g.Size.X, g.Size.Y, g.Size.Z);
        var claw = new Vector3(g.Carriage.X / w, 0, g.Carriage.Z / d);
        var tall = h * (1.20f - 0.14f * near);
        var far = tall / 2 / Lens + d / 2;
        // One's head goes along a little, so that near and far things shift against each other.
        var angle = -1.18f * side + claw.X * 0.13f * (1 - side) - claw.Z * 0.13f * side;
        var to = new Vector3(claw.X * w * 0.10f * (1 + near), h * (0.41f - 0.04f * near), claw.Z * d * 0.10f);
        var (sin, cos) = MathF.SinCos(angle);
        var high = 0.26f - 0.03f * side;
        var eye = to + new Vector3(sin * MathF.Cos(high), MathF.Sin(high), cos * MathF.Cos(high)) * far;
        return (Room(stand, eye), Room(stand, to));
    }
    private static Vector3 Room(CraneStand s, Vector3 p) => p * s.Scale + new Vector3(s.X, s.Floor, 0);

    /// <summary>Before the row of machines.</summary>
    public static (Vector3 Eye, Vector3 To) Row(CraneStand s)
    {
        // All of it, from its feet to the one on its roof.
        var half = s.Tall / 2 + 0.10f;
        return (new(s.X + 0.10f, half + 0.26f, half / Lens), new(s.X, half - 0.06f, 0));
    }
}
