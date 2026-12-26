using System.Numerics;

namespace VibeCast.Core;

/// <summary>The box a prize lies in, when it is known what the prize is: films and series in what they were sold in at their time, games in their own boxes.</summary>
/// <param name="Print">How it looks: the number of its <see cref="StoreMedium"/>, or <see cref="Card"/>.</param>
/// <param name="Size">How wide, high and deep it is. The height is 1.</param>
public readonly record struct CraneCase(int Print, Vector3 Size, StoreFormat Format)
{
    /// <summary>Printed cardboard, as the boxes of most games.</summary>
    public const int Card = 5;
    /// <summary>A little thicker than real ones, for the prongs.</summary>
    private const float Thick = 1.3f;

    public static StoreTitle TitleOf(CranePrize p) => new(p.Id, p.Title) { Series = p.Kind == CraneKindOf.Series, Year = p.Year is > 0 ? p.Year : null, About = p.Story };

    public static CraneCase? Of(CranePrize p)
    {
        if (p.Kind == CraneKindOf.None || p.Form is CraneForm.Plush) return null;
        var young = p.Detail is { } d && (d.Contains("Family", StringComparison.OrdinalIgnoreCase) || d.Contains("Animation", StringComparison.OrdinalIgnoreCase));
        // A video is a disc that somebody burned, however old it is.
        var f = StoreFormat.Of(p.Kind == CraneKindOf.Video ? new(p.Id, p.Title) : TitleOf(p), young);
        var size = new Vector3(f.Wide, f.High, f.Deep * Thick) / f.High;
        if (p.Kind != CraneKindOf.Game) return new((int)f.Medium, size, f);
        if (p.Case is { X: > 0, Y: > 0, Z: > 0 } own) size = new Vector3(Math.Clamp(own.X / own.Y, 0.4f, 1.8f), 1, Math.Clamp(own.Z / own.Y, 0.07f, 0.5f));
        else size = new(0.72f, 1, 0.16f);
        return new(Card, size, f);
    }

    /// <summary>Half of its size where a box of that half stood: it lies the same way, and is as long on its longest side.</summary>
    public Vector3 In(Vector3 half)
    {
        var k = Math.Max(half.X, Math.Max(half.Y, half.Z)) / Math.Max(Size.X, Size.Y);
        Span<float> mine = [Size.X * k, Size.Y * k, Size.Z * k];
        mine.Sort();
        float[] was = [half.X, half.Y, half.Z];
        int[] order = [0, 1, 2];
        Array.Sort(was, order);
        var to = new Vector3();
        for (var i = 0; i < 3; i++) to[order[i]] = mine[i];
        return to;
    }

    /// <summary>How a box of that half lies: what turns one that stands with its picture to the front into it. The same as Upright in crane.hlsl.</summary>
    public static Quaternion Front(Vector3 h)
    {
        var (r, u, f) = h.X < h.Y && h.X < h.Z ? h.Z > h.Y ? (-Vector3.UnitY, -Vector3.UnitZ, Vector3.UnitX) : (-Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX)
            : h.Y < h.Z ? h.X > h.Z ? (Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY) : (Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY)
            : h.X > h.Y ? (Vector3.UnitY, -Vector3.UnitX, Vector3.UnitZ) : (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        return Quaternion.CreateFromRotationMatrix(new(r.X, r.Y, r.Z, 0, u.X, u.Y, u.Z, 0, f.X, f.Y, f.Z, 0, 0, 0, 0, 1));
    }
}
