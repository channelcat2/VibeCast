using System.Numerics;
using System.Windows.Media;
using static VibeCast.AvatarClay;

namespace VibeCast;

/// <summary>A button of a controller, in the same units as its outline.</summary>
/// <param name="Bit">Its number in what <see cref="Avatar.Press"/> is given.</param>
/// <param name="Knob">It is the top of a stick.</param>
/// <param name="Other">It is the second stick.</param>
/// <param name="Shoulder">It sticks out behind the upper edge.</param>
public sealed record AvatarButton(int Bit, Geometry Shape, Color Colour, bool Knob = false, bool Other = false, bool Shoulder = false);

/// <summary>A controller for the hands of an <see cref="Avatar"/>, made from a flat drawing of it. Since version 16.</summary>
public sealed class AvatarPad
{
    internal const int Most = Bone.Hat - Bone.FirstButton;
    private const float Whole = 0.98f; // How wide it is in the world of the characters.

    internal readonly record struct Key(int Bit, Vector2 At, Vector2 Size, bool Knob, bool Other, bool Shoulder);
    internal IReadOnlyList<Key> Buttons { get; }
    internal float Wide { get; }
    /// <summary>Where the thumbs wait.</summary>
    internal Vector2 RestA { get; }
    internal Vector2 RestB { get; }
    /// <summary>Where a cable leaves it: the middle of its upper edge.</summary>
    internal Vector2 Tail { get; }
    private readonly Lazy<AvatarPart[]> _parts;
    /// <summary>Takes a moment the first time.</summary>
    internal AvatarPart[] Parts => _parts.Value;
    internal bool Ready => _parts.IsValueCreated;

    /// <param name="outline">Its body from above, with its upper edge at the top.</param>
    public AvatarPad(Geometry outline, Color body, IReadOnlyList<AvatarButton> buttons)
    {
        var box = outline.Bounds;
        var k = Whole / (float)box.Width;
        Vector2 Of(System.Windows.Point p) => new((float)(p.X - box.X - box.Width / 2) * k, (float)(box.Y + box.Height / 2 - p.Y) * k);
        Vector2[] Line(Geometry g)
        {
            // The longest line of it. None of them has a hole.
            var flat = g.GetFlattenedPathGeometry(0.3, ToleranceType.Absolute);
            return flat.Figures.Select(f => new[] { f.StartPoint }.Concat(f.Segments.SelectMany(s => s switch { PolyLineSegment p => p.Points, LineSegment l => [l.Point], _ => Enumerable.Empty<System.Windows.Point>() })).Select(Of).ToArray()).MaxBy(l => l.Length)!;
        }
        Wide = Whole;
        var taken = buttons.Take(Most).ToList();
        Buttons = [.. taken.Select(b => { var r = b.Shape.Bounds; return new Key(b.Bit, Of(new(r.X + r.Width / 2, r.Y + r.Height / 2)), new Vector2((float)r.Width, (float)r.Height) * k, b.Knob, b.Other, b.Shoulder); })];
        Vector2 Middle(bool left) => Buttons.Where(b => !b.Shoulder && !b.Knob && b.At.X < 0 == left && MathF.Abs(b.At.X) > 0.12f).Select(b => b.At).DefaultIfEmpty(new(left ? -0.25f : 0.25f, 0)).Aggregate(new Vector2(), (a, b) => a + b) / Math.Max(1, Buttons.Count(b => !b.Shoulder && !b.Knob && b.At.X < 0 == left && MathF.Abs(b.At.X) > 0.12f));
        (RestA, RestB) = (Middle(true), Middle(false));
        // Geometry belongs to the thread that made it, so its numbers are read now, and the shapes are made later.
        var edge = Line(outline);
        var back = 0f;
        for (var i = 0; i < edge.Length; i++)
        {
            var (p, q) = (edge[i], edge[(i + 1) % edge.Length]);
            if (p.X < 0 != q.X < 0) back = Math.Max(back, p.Y + (q.Y - p.Y) * p.X / (p.X - q.X));
        }
        Tail = new(0, back);
        var shapes = taken.Select(b => (Line: Line(b.Shape), b.Colour)).ToList();
        static uint Number(Color c) => (uint)(c.R << 16 | c.G << 8 | c.B);
        _parts = new(() =>
        {
            Func<Vector3, (int, int, float)> On(int bone) => _ => (bone, bone, 0);
            var (low, high) = (edge.Aggregate(Vector2.Min), edge.Aggregate(Vector2.Max));
            var side = AvatarClay.Line(edge);
            var parts = new List<AvatarPart> { new(Cast(Slab(side, 0, 0.17f, 0.06f), new(low, -0.1f), new(high, 0.1f), 0.026f, On(Bone.Pad)), [Number(body)], 0.35f) };
            for (var i = 0; i < Buttons.Count; i++)
            {
                var (b, bone) = (Buttons[i], Bone.FirstButton + i);
                var colour = Number(shapes[i].Colour);
                if (b.Knob)
                {
                    parts.Add(new(Cast(Join(0.02f, Bar(new(0, 0, 0.05f), new(0, 0, 0.13f), 0.028f, 0.028f), Ball(0, 0, 0.145f, 0.062f, 0.062f, 0.026f)), new(-0.08f, -0.08f, 0), new(0.08f, 0.08f, 0.18f), 0.016f, On(bone)), [colour], 0.3f));
                    continue;
                }
                var moved = shapes[i].Line.Select(p => p - b.At).ToArray();
                // Larger than drawn, so that they can be seen on a character of a hand's height.
                var grown = AvatarClay.Line([.. moved.Select(p => p * 1.12f)]);
                var (thick, middle) = b.Shoulder ? (0.11f, 0f) : (0.10f, 0.075f);
                var half = b.Size * 0.6f;
                parts.Add(new(Cast(Slab(grown, middle, thick, 0.018f), new(-half.X, -half.Y, middle - thick / 2), new(half.X, half.Y, middle + thick / 2), Math.Min(0.018f, Math.Min(b.Size.X, b.Size.Y) / 4), On(bone)), [colour], 0.55f));
            }
            return [.. parts];
        });
    }

    /// <summary>One like that of most consoles, for when nobody knows what is played with.</summary>
    public static AvatarPad Plain { get; } = Make();

    private static AvatarPad Make()
    {
        static Geometry Round(double x, double y, double r) { var g = new EllipseGeometry(new System.Windows.Point(x, y), r, r); g.Freeze(); return g; }
        static Geometry Bar(double x, double y, double w, double h) { var g = new RectangleGeometry(new System.Windows.Rect(x, y, w, h), 3, 3); g.Freeze(); return g; }
        static Color C(uint c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
        var light = C(0xE8EAF0);
        return new(Geometry.Parse("M44 17C58 13 78 13 86 17H122C130 13 150 13 164 17C188 21 200 48 205 84C207 102 202 111 193 111C181 110 174 98 166 88C154 100 142 108 129 106H79C66 108 54 100 42 88C34 98 27 110 15 111C6 111 1 102 3 84C8 48 20 21 44 17Z"), C(0x4A4F5E),
        [
            new(0, Bar(36.5, 28, 15, 15), light), new(1, Bar(36.5, 57, 15, 15), light), new(2, Bar(22, 42.5, 15, 15), light), new(3, Bar(51, 42.5, 15, 15), light),
            new(4, Round(164, 31, 10.5), C(0xF7C32E)), new(5, Round(183, 50, 10.5), C(0xF0504A)), new(6, Round(164, 69, 10.5), C(0x3FC46B)), new(7, Round(145, 50, 10.5), C(0x4F8DF5)),
            new(8, Round(79, 86, 10), light, Knob: true), new(9, Round(129, 86, 10), light, Knob: true, Other: true),
        ]);
    }
}
