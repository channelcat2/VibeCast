using System.Numerics;

namespace VibeCast.Core;

/// <summary>One side of a shelf: a row of bays that one walks along. Seen from the front, column 0 is at the left.</summary>
/// <param name="Start">Its left end, on the floor, at the front of the shelf.</param>
/// <param name="Along">To the right for whoever stands before it.</param>
/// <param name="Out">From the shelf to whoever stands before it.</param>
public sealed record StoreFace(Vector3 Start, Vector3 Along, Vector3 Out, int Bays, bool Wall)
{
    public int Columns => Bays * StorePlan.Columns;
    /// <summary>What stands in each bay, by the number of the section, or -1 for a bay with a poster.</summary>
    public int[] Sections { get; } = [.. Enumerable.Repeat(-1, Bays)];
    /// <summary>The middle of a column, on the floor.</summary>
    public Vector3 At(float column) => Start + Along * ((int)(column / StorePlan.Columns) * StorePlan.BayWide + StorePlan.Post + (column % StorePlan.Columns + 0.5f) * StorePlan.Pitch);
}

/// <summary>Where a box stands.</summary>
/// <param name="Level">0 is the board at the top.</param>
public readonly record struct StorePlace(int Section, int Title, int Face, int Column, int Level);

/// <summary>
/// The video store as a building: which shelves there are, what stands where, and how one walks from one place to another. It follows from the sections
/// alone, so everybody who has the same ones walks through the same store. In metres: x to the right, y up, and z from the back wall to the entrance.
/// </summary>
public sealed class StorePlan
{
    public const int Columns = 7, Levels = 5, InBay = Columns * Levels;
    public const float Pitch = 0.185f, Post = 0.02f, BayWide = Columns * Pitch + 2 * Post;
    /// <summary>The boxes, and the boards they stand on: how high the lowest is, and from each to the next.</summary>
    public const float BoxWide = 0.16f, BoxHigh = 0.24f, Lowest = 0.26f, Rise = 0.325f, ShelfHigh = Lowest + Levels * Rise;
    /// <summary>How deep a shelf is with its two sides, and one at the wall.</summary>
    public const float Deep = 0.62f, WallDeep = 0.36f, Aisle = 2.5f, High = 3.3f;
    /// <summary>How far from a shelf one stands.</summary>
    public const float Stand = 1.62f;
    private const float Back = 3.0f, Cross = 2.3f, Front = 4.4f;

    public IReadOnlyList<StoreSection> Sections { get; }
    /// <summary>In the order in which one passes them, always to the right.</summary>
    public IReadOnlyList<StoreFace> Faces { get; }
    public IReadOnlyList<StorePlace> Places { get; }
    /// <summary>What kind of box stands in each place.</summary>
    public IReadOnlyList<StoreFormat> Formats { get; }
    /// <summary>The inside of the building. Its front wall is the one with the windows.</summary>
    public float Wide { get; }
    public float Long { get; }
    /// <summary>How many shelves stand in the room, and from where to where they go.</summary>
    public int Islands { get; }
    public float IslandsFrom => Back;
    public float IslandsTo { get; }
    /// <summary>Where the displays before the entrance have their front.</summary>
    public float Displays { get; }
    /// <summary>The counter: its middle on the floor, and half its size.</summary>
    public (Vector3 At, Vector3 Half) Counter { get; }

    private readonly Dictionary<(int Face, int Column, int Level), int> _at = [];
    private readonly int[] _first;

    public StorePlan(IReadOnlyList<StoreSection> sections)
    {
        Sections = sections;
        var aisles = sections.Index().Where(s => s.Item.Kind == StoreKind.Aisle).ToList();
        // As long as it is wide, more or less.
        var need = aisles.Sum(s => Bays(s.Item));
        var length = Enumerable.Range(3, 7).MinBy(l => { var faces = Pack(aisles, l).Count; var islands = Math.Max(2, (faces - 1) / 2); return Math.Abs(WideOf(islands) - (l * BayWide + 8) * 1.1f); });
        var packed = Pack(aisles, need == 0 ? 3 : length);
        Islands = Math.Max(2, (packed.Count - 1) / 2);
        while (packed.Count < 2 + 2 * Islands) packed.Add([.. Enumerable.Repeat(-1, length)]);
        Wide = WideOf(Islands);
        IslandsTo = Back + length * BayWide;
        Displays = IslandsTo + Cross + 0.4f;
        Long = Displays + Front;
        Counter = (new(Wide - 1.75f, 0, Displays + 1.0f), new(0.4f, 0.52f, 1.5f));

        var faces = new List<StoreFace>();
        // Before the entrance: what somebody is watching, and what is recommended.
        var shown = new[] { StoreKind.Going, StoreKind.Picks }.Select(k => sections.Index().Where(s => s.Item.Kind == k).Select(s => (int?)s.Index).FirstOrDefault()).OfType<int>().ToList();
        // Between them one walks from the door straight into the nearest aisle, and the longer one is where there is more room.
        const float gap = 2.1f;
        Entry = Enumerable.Range(0, Islands + 1).Select(LaneOf).MinBy(l => Math.Abs(l - Door.X));
        var right = Counter.At.X - Counter.Half.X - Entry > Entry;
        shown = [.. shown.OrderBy(s => right ? Bays(sections[s]) : -Bays(sections[s]))];
        if (shown.Count == 1 && right) shown.Insert(0, -1);
        foreach (var (i, s) in shown.Index().Where(s => s.Item >= 0))
        {
            var bays = Bays(sections[s]);
            var f = new StoreFace(new(i == 0 ? Entry - gap / 2 - bays * BayWide : Entry + gap / 2, 0, Displays), Vector3.UnitX, Vector3.UnitZ, bays, false);
            Array.Fill(f.Sections, s);
            faces.Add(f);
        }
        // The wall at the back.
        foreach (var (i, s) in sections.Index().Where(s => s.Item.Kind == StoreKind.New))
        {
            var bays = Math.Min(Bays(s), (int)((Wide - 1.2f) / BayWide));
            var f = new StoreFace(new((Wide - bays * BayWide) / 2, 0, WallDeep), Vector3.UnitX, Vector3.UnitZ, bays, true);
            Array.Fill(f.Sections, i);
            faces.Add(f);
        }
        // Along the left wall to the back, along the first shelf to the front, around it to the back again, and so on.
        for (var i = 0; i < packed.Count; i++)
        {
            var west = i % 2 == 0; // Whoever stands before it looks to the west.
            var at = i == 0 ? WallDeep : i == packed.Count - 1 ? Wide - WallDeep : WallDeep + Aisle + (i - 1) / 2 * (Aisle + Deep) + (west ? Deep : 0);
            var f = new StoreFace(new(at, 0, west ? IslandsTo : Back), new(0, 0, west ? -1 : 1), new(west ? 1 : -1, 0, 0), length, i == 0 || i == packed.Count - 1);
            packed[i].CopyTo(f.Sections);
            faces.Add(f);
        }
        Faces = faces;

        var places = new List<StorePlace>();
        _first = new int[sections.Count];
        for (var s = 0; s < sections.Count; s++)
        {
            _first[s] = places.Count;
            var bays = faces.Index().SelectMany(f => f.Item.Sections.Index().Where(b => b.Item == s).Select(b => (Face: f.Index, Bay: b.Index))).ToList();
            var (done, many) = (0, Math.Min(sections[s].Titles.Count, bays.Count * InBay));
            for (var b = 0; b < bays.Count; b++)
            {
                // All bays of a section are about as full as each other, and what is empty is at the bottom.
                var here = many * (b + 1) / bays.Count - done;
                for (var i = 0; i < here; i++)
                {
                    // A single row stands in the middle, and as high as the eyes.
                    var p = new StorePlace(s, done + i, bays[b].Face, bays[b].Bay * Columns + i % Columns + (here < Columns ? (Columns - here) / 2 : 0), i / Columns + (here <= Columns ? 1 : 0));
                    _at[(p.Face, p.Column, p.Level)] = places.Count;
                    places.Add(p);
                }
                done += here;
            }
        }
        Places = places;
        var young = sections.Where(s => StoreFormat.Young(s.Name)).SelectMany(s => s.Titles).Select(t => t.Id).ToHashSet();
        Formats = [.. places.Select(p => sections[p.Section].Titles[p.Title]).Select(t => StoreFormat.Of(t, young.Contains(t.Id)))];
    }

    /// <summary>The middle of an aisle between the shelves, counted from the left wall.</summary>
    public static float LaneOf(int aisle) => WallDeep + Aisle / 2 + aisle * (Aisle + Deep);
    /// <summary>The middle of the aisle that one comes to from the door.</summary>
    public float Entry { get; }

    private static float WideOf(int islands) => 2 * WallDeep + Aisle + islands * (Aisle + Deep);
    private static int Bays(StoreSection s) => Math.Max(s.Kind == StoreKind.Picks ? 2 : 1, (s.Titles.Count + InBay - 1) / InBay);

    /// <summary>Sections onto sides of so many bays. A section that fits onto one side is not torn apart.</summary>
    private static List<int[]> Pack(List<(int Index, StoreSection Item)> sections, int length)
    {
        var (faces, left) = (new List<int[]>(), sections.Select(s => (s.Index, Bays: Bays(s.Item))).ToList());
        while (left.Count > 0)
        {
            var (face, free) = (Enumerable.Repeat(-1, length).ToArray(), length);
            while (free > 0 && left.Count > 0)
            {
                // The next one, or else another that still fits. A long one may begin on any side that is empty.
                var i = left.FindIndex(s => s.Bays <= free || free == length);
                if (i < 0) break;
                var take = Math.Min(free, left[i].Bays);
                Array.Fill(face, left[i].Index, length - free, take);
                free -= take;
                if (take == left[i].Bays) left.RemoveAt(i); else left[i] = (left[i].Index, left[i].Bays - take);
            }
            faces.Add(face);
        }
        return faces;
    }

    /// <summary>What stands there, among <see cref="Places"/>, or null.</summary>
    public int? PlaceAt(int face, int column, int level) => _at.TryGetValue((face, column, level), out var i) ? i : null;

    /// <summary>The place of the first title of a section, among <see cref="Places"/>.</summary>
    public int First(int section) => _first[section];

    /// <summary>The lowest board that is in use in a bay, or -1. Below it there is a cupboard.</summary>
    public int LowestIn(int face, int bay) => Enumerable.Range(0, InBay).Where(i => _at.ContainsKey((face, bay * Columns + i % Columns, i / Columns))).Select(i => i / Columns).DefaultIfEmpty(-1).Max();

    /// <summary>The middle of a box that stands on its board.</summary>
    public Vector3 Middle(StorePlace p) => Faces[p.Face].At(p.Column) + new Vector3(0, BoardOf(p.Level) + BoxHigh / 2, 0);
    public static float BoardOf(int level) => Lowest + (Levels - 1 - level) * Rise;

    /// <summary>One box to the side, or up and down. Null at the ends: above the top board, below the last box, and at both ends of the store.</summary>
    public int? Step(int from, int right, int down)
    {
        var p = Places[from];
        if (down != 0)
        {
            for (var level = p.Level + down; level is >= 0 and < Levels; level += down) if (_at.TryGetValue((p.Face, p.Column, level), out var i)) return i;
            return null;
        }
        var (face, column) = (p.Face, p.Column + right);
        while (true)
        {
            if (column < 0) { if (--face < 0) return null; column = Faces[face].Columns - 1; }
            else if (column >= Faces[face].Columns) { if (++face >= Faces.Count) return null; column = 0; }
            // As high as before, or as near to that as there is something.
            for (var off = 0; off < Levels; off++)
                foreach (var level in new[] { p.Level - off, p.Level + off })
                    if (_at.TryGetValue((face, column, level), out var i)) return i;
            column += right;
        }
    }

    /// <summary>Where one stands to look at a box.</summary>
    public Vector3 Before(StorePlace p)
    {
        // Not beyond the ends of the shelf, where one would look at half a shelf and half a wall.
        var f = Faces[p.Face];
        var (at, all) = (Vector3.Dot(f.At(p.Column) - f.Start, f.Along), f.Bays * BayWide);
        const float end = 1.15f;
        return f.Start + f.Along * (all <= 2 * end ? all / 2 : Math.Clamp(at, end, all - end)) + f.Out * Stand;
    }

    // ---- The others in a party ----

    /// <summary>How far from the shelf their characters stand, how far beside a box, how much room each has, and how much the box of whoever looks.</summary>
    public const float Near = 0.46f, Aside = 0.52f, Elbows = 0.78f, Clear = 1.28f;

    /// <summary>How far to the right along its side of the shelf something is.</summary>
    public float AlongOf(StorePlace p) => AlongOf(p.Face, Faces[p.Face].At(p.Column));
    public float AlongOf(int face, Vector3 at) => Vector3.Dot(at - Faces[face].Start, Faces[face].Along);
    /// <summary>The middle of what somebody has before them who looks at this box. At the end of a shelf they stand beside it.</summary>
    public float Mine(StorePlace p) => (AlongOf(p) + AlongOf(p.Face, Before(p))) / 2;
    public Vector3 SpotAt(int face, float along) => Faces[face].Start + Faces[face].Along * along + Faces[face].Out * Near;

    /// <summary>Where somebody's character stands before a box, along its side of the shelf: the nearest place beside it that is free, first on the side they come from.</summary>
    /// <param name="from">Where they are now, along the same line.</param>
    /// <param name="mine">What whoever looks has before them on the same side of the shelf, see <see cref="Mine"/>. Nobody stands in front of it.</param>
    /// <param name="others">Where others stand there.</param>
    public float SpotFor(StorePlace p, float from, float? mine, IReadOnlyList<float> others)
    {
        const float end = 0.1f;
        var (box, length) = (AlongOf(p), Faces[p.Face].Bays * BayWide);
        var side = from < box ? -1 : 1;
        foreach (var i in Enumerable.Range(0, 24))
            foreach (var s in new[] { box + side * (Aside + i * 0.09f), box - side * (Aside + i * 0.09f) })
                if (s > end && s < length - end && (mine is not { } m || Math.Abs(s - m) >= Clear) && others.All(o => Math.Abs(o - s) >= Elbows)) return s;
        // It is full. Then two stand in one place, but still not in the way.
        return Enumerable.Range(0, 60).Select(i => end + (length - 2 * end) * i / 59).OrderBy(s => mine is { } m ? Math.Max(0, Clear - Math.Abs(s - m)) : 0).ThenBy(s => Math.Abs(s - box)).First();
    }

    /// <summary>A shelf stands between two places, seen from above.</summary>
    public bool Hides(Vector3 a, Vector3 b)
    {
        for (var i = 0; i < Islands; i++)
        {
            var x = WallDeep + Aisle + i * (Aisle + Deep);
            if (Crosses(a, b, x, x + Deep, IslandsFrom, IslandsTo)) return true;
        }
        return Faces.Any(f => !f.Wall && f.Out.Z > 0 && Crosses(a, b, f.Start.X, f.Start.X + f.Bays * BayWide, Displays - WallDeep, Displays));
    }

    private static bool Crosses(Vector3 a, Vector3 b, float x0, float x1, float z0, float z1)
    {
        var (from, to) = (0f, 1f);
        foreach (var (p, d, low, high) in new[] { (a.X, b.X - a.X, x0, x1), (a.Z, b.Z - a.Z, z0, z1) })
        {
            if (Math.Abs(d) < 1e-5f) { if (p <= low || p >= high) return false; continue; }
            var (s, e) = ((low - p) / d, (high - p) / d);
            (from, to) = (Math.Max(from, Math.Min(s, e)), Math.Min(to, Math.Max(s, e)));
        }
        return from < to;
    }

    /// <summary>The way from where somebody stands to a place before a side of a shelf: the corners, and at last the place itself. Nobody walks through a shelf.</summary>
    /// <param name="to">What <see cref="Before"/> gave.</param>
    public List<Vector3> Way(Vector3 from, Vector3 to)
    {
        const float near = 0.5f;
        var (way, at) = (new List<Vector3>(), from);
        var (back, cross) = (Back / 2 + 0.2f, IslandsTo + Cross / 2);
        void Go(float x, float z) { var v = new Vector3(x, 0, z); if (Vector3.Distance(at, v) > 0.05f) way.Add(v); at = v; }
        // Between the shelves, at the back wall, between the shelves and the displays, or before the displays.
        Where Of(Vector3 v) => v.Z > Displays - 0.4f ? Where.Entrance : v.Z > cross - near ? Where.Cross : v.Z > back + near ? Where.Aisle : Where.Back;
        // Past the displays, on the side that is nearer.
        void Pass(float z) { var (left, right) = Ends; var x = Math.Abs(at.X - left) + Math.Abs(to.X - left) < Math.Abs(at.X - right) + Math.Abs(to.X - right) ? left : right; Go(x, at.Z); Go(x, z); }
        var goal = Of(to);
        if (Of(from) == Where.Entrance && goal != Where.Entrance) Pass(cross);
        var here = Of(at);
        if (here != Where.Entrance)
        {
            var aim = goal == Where.Entrance ? Where.Cross : goal;
            if (here == Where.Aisle && aim == Where.Aisle)
            {
                // Around the shelves at the back or at the front, whichever is shorter.
                if (Math.Abs(at.X - to.X) > near) { var z = at.Z - back + to.Z - back < cross - at.Z + cross - to.Z ? back : cross; Go(at.X, z); Go(to.X, z); }
            }
            else if (here == Where.Aisle) Go(at.X, aim == Where.Back ? back : cross);
            else if (aim == Where.Aisle) Go(to.X, here == Where.Back ? back : cross);
            else if (here != aim) { var lane = Lane((at.X + to.X) / 2); Go(lane, at.Z); Go(lane, aim == Where.Back ? back : cross); }
            if (goal == Where.Entrance) Pass(Displays + 0.5f);
        }
        way.Add(to);
        return way;
    }
    private enum Where { Aisle, Back, Cross, Entrance }

    /// <summary>The middle of the aisle nearest to there.</summary>
    private float Lane(float x) => WallDeep + Aisle / 2 + Math.Clamp(MathF.Round((x - WallDeep - Aisle / 2) / (Aisle + Deep)), 0, Islands) * (Aisle + Deep);

    /// <summary>Where one gets past the displays before the entrance.</summary>
    private (float Left, float Right) Ends
    {
        get
        {
            var shown = Faces.Where(f => !f.Wall && f.Out.Z > 0).ToList();
            return shown.Count == 0 ? (Door.X, Door.X) : (Math.Max(0.6f, shown.Min(f => f.Start.X) - 0.8f), Math.Min(Wide - 0.6f, shown.Max(f => f.Start.X + f.Bays * BayWide) + 0.7f));
        }
    }

    /// <summary>Just inside of the door, where one comes in.</summary>
    public Vector3 Door => new((Wide - 2.2f) / 2, 0, Long - 0.7f);
}
