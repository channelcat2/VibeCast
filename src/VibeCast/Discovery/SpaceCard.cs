using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>One poster in the space, as the graphics card gets it. The same layout as Card in space.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SpaceCard
{
    /// <summary>So many fit into one picture.</summary>
    public const int Most = 17408;
    /// <summary>The middle, and the height.</summary>
    public Vector4 Place;
    /// <summary>Around y, x and z in radians, and how solid it is.</summary>
    public Vector4 Turn;
    /// <summary>The slot of the small picture and of the large one, and how much of each shows.</summary>
    public Vector4 Look;
    /// <summary>The colour while there is no picture, and how dark it is.</summary>
    public Vector4 Tint;
    /// <summary>Glow, sheen from 0 to 1, how grey, and one that is free.</summary>
    public Vector4 More;
}

/// <summary>The space at one moment. The same layout as Room in space.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SpaceRoom
{
    public Matrix4x4 See;
    public Vector4 Colour1, Colour2, Colour3, Room1, Room2, Room3;
}
