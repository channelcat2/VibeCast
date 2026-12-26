using System.Numerics;

namespace VibeCast.Core;

/// <summary>
/// The floor of the video store for somebody who walks freely: what stands in the way, how one gets around it, and which box is in reach. Everything
/// is seen from above, with y as it is.
/// </summary>
public sealed class StoreFloor
{
    /// <summary>How near one gets to a wall or a corner, how much further away one stays from boxes, so that some of them are seen beside each other, and how far one can reach.</summary>
    public const float Body = 0.45f, View = 0.27f, Arm = 2.3f;
    private const float Around = Body + 0.06f;

    private readonly StorePlan _plan;
    /// <summary>What nobody walks through, with <see cref="View"/> before the boxes, from its corner with the smallest x and z to the opposite one.</summary>
    public IReadOnlyList<(Vector2 Min, Vector2 Max)> Solids { get; }
    private readonly List<Vector2> _corners = [];
    private readonly List<int>[] _next;

    public StoreFloor(StorePlan plan)
    {
        _plan = plan;
        var all = new List<(Vector2, Vector2)>();
        for (var i = 0; i < plan.Islands; i++)
        {
            var x = StorePlan.WallDeep + StorePlan.Aisle + i * (StorePlan.Aisle + StorePlan.Deep);
            all.Add((new(x - View, plan.IslandsFrom), new(x + StorePlan.Deep + View, plan.IslandsTo)));
        }
        foreach (var f in plan.Faces.Where(f => f.Wall || f.Out.Z > 0.5f))
        {
            var (a, b) = (f.Start + f.Out * View, f.Start + f.Along * (f.Bays * StorePlan.BayWide) - f.Out * (f.Wall ? StorePlan.WallDeep : StorePlan.Deep / 2 + 0.02f));
            all.Add((new(Math.Min(a.X, b.X), Math.Min(a.Z, b.Z)), new(Math.Max(a.X, b.X), Math.Max(a.Z, b.Z))));
        }
        // From the counter to the wall: behind it is nothing for customers.
        var (at, half) = plan.Counter;
        all.Add((new(at.X - half.X, at.Z - half.Z), new(plan.Wide, at.Z + half.Z)));
        Solids = all;

        foreach (var s in Solids)
            foreach (var c in new[] { new Vector2(s.Min.X - Around, s.Min.Y - Around), new(s.Max.X + Around, s.Min.Y - Around), new(s.Min.X - Around, s.Max.Y + Around), new(s.Max.X + Around, s.Max.Y + Around) })
                if (c.X >= Body && c.Y >= Body && c.X <= plan.Wide - Body && c.Y <= plan.Long - Body && Solids.All(o => Off(o, c) >= Body - 0.01f)) _corners.Add(c);
        _next = [.. _corners.Select(_ => new List<int>())];
        for (var a = 0; a < _corners.Count; a++)
            for (var b = a + 1; b < _corners.Count; b++)
                if (Clear(_corners[a], _corners[b])) { _next[a].Add(b); _next[b].Add(a); }
    }

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);
    /// <summary>How far beside something a place is, or above it, whichever is more. Less than 0 inside.</summary>
    private static float Off((Vector2 Min, Vector2 Max) s, Vector2 p) => Math.Max(Math.Max(s.Min.X - p.X, p.X - s.Max.X), Math.Max(s.Min.Y - p.Y, p.Y - s.Max.Y));

    // ---- One step ----

    /// <summary>
    /// Where a step ends. Along a shelf or a wall one slides, and never gets nearer to it than <see cref="Body"/>. Whoever is nearer already, because
    /// the way of choosing boxes led there, is not pushed away, but gets no nearer.
    /// </summary>
    public Vector3 Slide(Vector3 from, Vector3 by)
    {
        var start = Flat(from);
        var to = start + Flat(by);
        for (var pass = 0; pass < 3; pass++)
        {
            to = Inside(start, to);
            foreach (var s in Solids)
            {
                var room = Room(s, start);
                if (room <= 0) continue;
                var near = Vector2.Clamp(to, s.Min, s.Max);
                var off = Vector2.Distance(to, near);
                if (off >= room) continue;
                if (off > 1e-4f) { to = near + (to - near) / off * room; continue; }
                // So far in one step that it would be inside.
                near = Vector2.Clamp(start, s.Min, s.Max);
                to = near + Vector2.Normalize(start - near) * room;
            }
        }
        // In a corner too narrow for that one stays where one is.
        if (Inside(start, to) != to || Solids.Any(s => Room(s, start) is > 0 and var room && Vector2.Distance(to, Vector2.Clamp(to, s.Min, s.Max)) < room - 0.002f)) to = start;
        return new(to.X, from.Y, to.Y);
    }
    private static float Room((Vector2 Min, Vector2 Max) s, Vector2 start) => Math.Min(Body, Vector2.Distance(start, Vector2.Clamp(start, s.Min, s.Max)));
    private Vector2 Inside(Vector2 start, Vector2 to) => new(
        Math.Clamp(to.X, Math.Min(Body, start.X), Math.Max(_plan.Wide - Body, start.X)), Math.Clamp(to.Y, Math.Min(Body, start.Y), Math.Max(_plan.Long - Body, start.Y)));

    // ---- A way ----

    /// <summary>One gets from one place to the other in a straight line.</summary>
    public bool Clear(Vector3 a, Vector3 b) => Clear(Flat(a), Flat(b));
    private bool Clear(Vector2 a, Vector2 b)
    {
        foreach (var s in Solids)
        {
            var room = new Vector2(Math.Max(0, Math.Min(Body - 0.01f, Math.Min(Off(s, a), Off(s, b)) - 0.005f)));
            var (low, high, from, to) = (s.Min - room, s.Max + room, 0f, 1f);
            if (Cut(a.X, b.X - a.X, low.X, high.X, ref from, ref to) && Cut(a.Y, b.Y - a.Y, low.Y, high.Y, ref from, ref to) && from < to) return false;
        }
        return true;

        static bool Cut(float p, float d, float low, float high, ref float from, ref float to)
        {
            if (Math.Abs(d) < 1e-5f) return p > low && p < high;
            var (s, e) = ((low - p) / d, (high - p) / d);
            (from, to) = (Math.Max(from, Math.Min(s, e)), Math.Min(to, Math.Max(s, e)));
            return from < to;
        }
    }

    /// <summary>The shortest way from anywhere to anywhere, without the place where it begins. Unlike <see cref="StorePlan.Way"/> it needs nobody to stand where boxes are looked at from.</summary>
    public List<Vector3> Route(Vector3 from, Vector3 to)
    {
        var (a, b) = (Flat(from), Flat(to));
        if (Clear(a, b)) return [to];
        var far = new float[_corners.Count];
        var before = new int[_corners.Count];
        var done = new bool[_corners.Count];
        Array.Fill(before, -1);
        for (var i = 0; i < far.Length; i++) far[i] = Clear(a, _corners[i]) ? Vector2.Distance(a, _corners[i]) : float.MaxValue;
        var (best, last) = (float.MaxValue, -1);
        while (true)
        {
            var i = -1;
            for (var k = 0; k < far.Length; k++) if (!done[k] && far[k] < best && (i < 0 || far[k] < far[i])) i = k;
            if (i < 0) break;
            done[i] = true;
            if (far[i] + Vector2.Distance(_corners[i], b) is var all && all < best && Clear(_corners[i], b)) (best, last) = (all, i);
            foreach (var n in _next[i]) if (far[i] + Vector2.Distance(_corners[i], _corners[n]) is var f && f < far[n]) (far[n], before[n]) = (f, i);
        }
        if (last < 0) return _plan.Way(from, to);
        var way = new List<Vector3> { to };
        for (var i = last; i >= 0; i = before[i]) way.Insert(0, new(_corners[i].X, 0, _corners[i].Y));
        return way;
    }

    // ---- With the arrows of a remote, one goes straight ----

    /// <summary>The side of a shelf that stands right before somebody who looks along this axis, up to so far away, or -1.</summary>
    public int Front(Vector3 at, Vector3 way, float most)
    {
        var (best, front) = (most, -1);
        for (var i = 0; i < _plan.Faces.Count; i++)
        {
            var f = _plan.Faces[i];
            if (Vector3.Dot(f.Out, way) > -0.9f || f.Sections.All(s => s < 0)) continue;
            var (far, along) = (Vector3.Dot(at - f.Start, f.Out), Vector3.Dot(at - f.Start, f.Along));
            if (far > 0 && far < best && along > -0.25f && along < f.Bays * StorePlan.BayWide + 0.25f) (best, front) = (far, i);
        }
        return front;
    }

    /// <summary>The box on that side of a shelf where somebody who stands there begins to look: the nearest one, about as high as the eyes.</summary>
    public int Before(int face, Vector3 at)
    {
        var along = _plan.AlongOf(face, at);
        return _plan.Places.Index().Where(p => p.Item.Face == face).OrderBy(p => Math.Abs(_plan.AlongOf(p.Item) - along) + Math.Abs(p.Item.Level - 1) * 0.12f).Select(p => (int?)p.Index).FirstOrDefault() ?? -1;
    }

    /// <summary>The middle of the way that somebody walks on who goes along this axis: the same place, but moved to the side. The place itself when there is no such way near.</summary>
    public Vector3 Lane(Vector3 at, Vector3 way)
    {
        const float near = 1.3f;
        if (Math.Abs(way.Z) > 0.5f)
        {
            var x = Enumerable.Range(0, _plan.Islands + 1).Select(StorePlan.LaneOf).MinBy(x => Math.Abs(x - at.X));
            return Math.Abs(x - at.X) < near ? at with { X = x } : at;
        }
        // Along the back wall, before the shelves, and before the displays.
        var z = new[] { (StorePlan.WallDeep + _plan.IslandsFrom) / 2, _plan.IslandsTo + 1.15f, _plan.Displays + 1.7f }.MinBy(z => Math.Abs(z - at.Z));
        return Math.Abs(z - at.Z) < near && (at.Z < _plan.IslandsFrom - 0.2f || at.Z > _plan.IslandsTo + 0.2f) ? at with { Z = z } : at;
    }

    /// <summary>How far one can go straight on, up to 12 metres.</summary>
    public float Free(Vector3 at, Vector3 way)
    {
        var far = 0f;
        while (far < 12 && Clear(at, at + way * (far + 0.25f)) && at + way * (far + 0.25f) is var to && to.X > Body && to.Z > Body && to.X < _plan.Wide - Body && to.Z < _plan.Long - Body) far += 0.25f;
        return far;
    }

    // ---- Boxes ----

    /// <summary>The box one looks at and can reach, or -1. Between two of them the one from before stays.</summary>
    public int Reach(Vector3 eye, Vector3 ahead, int before = -1)
    {
        var (best, at) = (float.MaxValue, -1);
        for (var face = 0; face < _plan.Faces.Count; face++)
        {
            var f = _plan.Faces[face];
            var (far, down) = (Vector3.Dot(eye - f.Start, f.Out), -Vector3.Dot(ahead, f.Out));
            if (far is <= 0 or > Arm || down < 0.22f) continue;
            var t = far / down;
            // Whoever looks down or up steeply means the lowest or the highest board.
            if (t * MathF.Sqrt(Math.Max(0, 1 - ahead.Y * ahead.Y)) > Arm + 0.7f) continue;
            var spot = eye + ahead * t;
            var along = _plan.AlongOf(face, spot);
            var bay = (int)MathF.Floor(along / StorePlan.BayWide);
            var middle = bay * StorePlan.Columns + (int)Math.Clamp((along - bay * StorePlan.BayWide - StorePlan.Post) / StorePlan.Pitch, 0, StorePlan.Columns - 1);
            for (var column = middle - 2; column <= middle + 2; column++)
                for (var level = 0; level < StorePlan.Levels; level++)
                {
                    if (_plan.PlaceAt(face, column, level) is not { } place) continue;
                    var box = _plan.Middle(_plan.Places[place]);
                    var (aside, up) = (Vector3.Dot(box - spot, f.Along), box.Y - spot.Y);
                    if (Math.Abs(aside) > 0.34f) continue;
                    var off = aside * aside + up * up * 0.5f + t * 0.01f - (place == before ? 0.004f : 0);
                    if (off < best) (best, at) = (off, place);
                }
        }
        return at;
    }

    /// <summary>The box to go to for somebody who wants to choose from the shelves again: the one in reach, or else the nearest before them.</summary>
    public int Nearest(Vector3 eye, Vector3 ahead)
    {
        if (Reach(eye, ahead) is >= 0 and var there) return there;
        var all = _plan.Places.Select((p, i) =>
        {
            var to = _plan.Middle(p) - eye;
            var far = to.Length();
            return (Place: i, Off: far + (1 - Vector3.Dot(to / far, ahead)) * 2.5f + (Vector3.Dot(to, _plan.Faces[p.Face].Out) > 0 ? 8 : 0));
        }).OrderBy(p => p.Off).ToList();
        // Not one on the other side of a shelf, unless there is no other.
        return all.Take(400).Where(p => !_plan.Hides(eye, _plan.Before(_plan.Places[p.Place]))).Select(p => (int?)p.Place).FirstOrDefault() ?? (all.Count > 0 ? all[0].Place : -1);
    }
}
