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

    // The arcade behind the home page is this same room, and the row of machines begins in its picture, so one can go from there to here without a cut. These
    // are its camera and the place of the first machine, with z up and y away from the camera, see tools/Rooms/arcade.py. The wall is at y = 0.
    public static readonly Vector3 HomeEye = new(1.10f, -5.60f, 1.56f), HomeTo = new(-0.27f, 0, 1.06f), HomeClaw = new(1.965f, -0.714f, 0);
    private const float HomeZoom = 1 / 1.035f;
    /// <summary>How large a metre of that room is here.</summary>
    public const float HomeScale = 1.12f;
    /// <summary>Half of what the whole picture of that room shows at a distance of 1.</summary>
    public const float HomeWhole = 0.3575f;
    public static float HomeLens(float aspect) => HomeWhole * HomeZoom * Math.Min(1, 16f / 9 / aspect);
    /// <summary>The games in the first machines are filled in the same way each time, as the picture of them on the home page is.</summary>
    public const int HomeSeed = 5;
    /// <summary>The time of the machines in that picture, with whole rounds of their bulbs, which take this long.</summary>
    public const float HomeMoment = 3, BulbRound = 0.6f;
    /// <summary>From where the home page shows it at this moment, or without a moment where the picture was made. There one looks about a little, see Look in arcade.hlsl.</summary>
    public static (Vector3 Eye, Vector3 To) Home(float? time)
    {
        static Vector3 Here(Vector3 p) { var d = p - HomeClaw; return new Vector3(d.X, d.Z, -d.Y) * HomeScale; }
        // The picture there is only shifted, by more where something is near. That is what a step to the side does, while one goes on looking at what is 4.76 m away.
        var ahead = Vector3.Normalize(HomeTo - HomeEye);
        var right = Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitZ));
        var sway = time is { } t ? new Vector2(MathF.Sin(t * 0.083f) + 0.3f * MathF.Sin(t * 0.19f + 1), 0.45f * MathF.Sin(t * 0.067f + 2)) : default;
        var step = right * (sway.X * 0.0105f * 2 * HomeWhole * 2 * 16 / 9) - Vector3.Cross(right, ahead) * (sway.Y * 0.0085f * 2 * HomeWhole * 2);
        return (Here(HomeEye + step), Here(HomeTo + step * (1 - Vector3.Distance(HomeTo, HomeEye) / 4.76f)));
    }
    /// <summary>Before the row of machines.</summary>
    public static (Vector3 Eye, Vector3 To) Row(CraneStand s)
    {
        // All of it, from its feet to the one on its roof.
        var half = s.Tall / 2 + 0.10f;
        return (new(s.X + 0.10f, half + 0.26f, half / Lens), new(s.X, half - 0.06f, 0));
    }
}
