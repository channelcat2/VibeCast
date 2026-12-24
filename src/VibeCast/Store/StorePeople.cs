using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Somebody else in the store.</summary>
/// <param name="Look">Which character, and what it wears.</param>
/// <param name="Place">The box they stand before.</param>
/// <param name="Held">They have taken it.</param>
/// <param name="Title">What it is called.</param>
/// <param name="Pose">Where they walk freely, and null while they stand before that box.</param>
internal sealed record StorePerson(string Key, string Look, int Colour, string Name, int Place, bool Held, string Title, StorePose? Pose);

/// <summary>A character as it is in this picture, from its own world to the store.</summary>
internal readonly record struct StoreShown(AvatarFigure Figure, Matrix4x4 At, float Seen);

/// <summary>The characters of the others in the party. They walk to the box that their person looks at, and hold it when that was taken. Belongs to the thread that draws.</summary>
internal sealed class StorePeople(StorePlan plan, StoreFloor floor)
{
    /// <summary>One of their own units in metres. They are small, so that they hide little of the shelves. Before a shelf they stand on a step, where their faces and what they hold can be seen.</summary>
    public const float Size = 0.25f, StepHigh = 0.70f;
    /// <summary>The same for whoever walks freely, on the floor and with nothing to stand on. They still hide only the lower boards.</summary>
    public const float Tall = 0.42f;

    private sealed class Walker(StorePerson of)
    {
        public StorePerson Of = of;
        public readonly Avatar Who = new(of.Look, of.Colour) { Seated = false, Standing = true, Act = AvatarAct.Browse };
        public readonly AvatarFigure Figure = new();
        public Vector3 At, Goal;
        public List<Vector3> Way = [];
        public float High, Speed, Yaw = MathF.PI, Seen, Hand, Side = 1;
        public float Tall = Size, Close = 1;
        public int Bound = -1;
        public bool There, Leaves, Roams;
        public StoreSheet? Name;
        public StorePainting? Words;
    }

    private readonly List<Walker> _all = [];
    private double _alive;
    private static readonly HashSet<AvatarPart> PadParts = [];

    public bool Any => _all.Count > 0;
    public List<StoreShown> Shown { get; } = [];
    /// <summary>The box that somebody has in their hands: its place, and where it is.</summary>
    public IEnumerable<(int Place, Matrix4x4 At)> Boxes => _all.Where(w => w.Hand > 0.02f && w.Bound >= 0 && w.Seen > 0.5f).Select(w => (w.Bound, BoxOf(w)));
    /// <summary>The steps, as boxes: from the case of a film to where one stands.</summary>
    public IEnumerable<Matrix4x4> Steps => _all.Where(w => w.High > 0.02f && w.Bound >= 0 && w.Seen > 0.3f).Select(w =>
        Matrix4x4.CreateScale(0.36f / StorePlan.BoxWide, w.High / StorePlan.BoxHigh, 0.34f / StoreBuilding.CaseDeep) * Matrix4x4.CreateRotationY(MathF.Atan2(plan.Faces[plan.Places[w.Bound].Face].Out.X, plan.Faces[plan.Places[w.Bound].Face].Out.Z)) * Matrix4x4.CreateTranslation(w.At + new Vector3(0, w.High / 2, 0)));
    /// <summary>What they stand on, for their shadows: x, z, how large, and how strong.</summary>
    public IEnumerable<Vector4> Feet => _all.Where(w => w.There).Select(w => new Vector4(w.At.X, w.At.Z, 0.30f * w.Tall / Size, w.Seen * w.Close));

    public void Invite(IReadOnlyList<StorePerson> all, Action<StorePerson, StorePainting> named)
    {
        foreach (var w in _all) w.Leaves = !all.Any(p => p.Key == w.Of.Key && p.Look == w.Of.Look);
        foreach (var p in all)
        {
            if (_all.Find(w => w.Of.Key == p.Key && !w.Leaves) is { } old) { if ((old.Of.Name, old.Of.Held, old.Of.Title) != (p.Name, p.Held, p.Title) && (old.Of.Held || p.Held || old.Of.Name != p.Name)) Tag(p); old.Of = p; lock (old.Who) old.Who.Colour = p.Colour; continue; }
            var made = new Walker(p);
            made.Who.StandFor(p.Key);
            _ = AvatarPainter.Warm(p.Look);
            _all.Add(made);
            Tag(p);
        }
        void Tag(StorePerson p) => _ = StoreWords.NameTag(p.Name, p.Held ? p.Title : null).ContinueWith(t => { if (t.IsCompletedSuccessfully) named(p, t.Result); }, TaskScheduler.Default);
    }

    public void Name(StorePerson of, StorePainting words) { foreach (var w in _all) if (w.Of.Key == of.Key && w.Of.Held == of.Held && (!of.Held || w.Of.Title == of.Title)) { w.Words = words; w.Name?.Dispose(); w.Name = null; } }

    /// <summary>The graphics card is a new one.</summary>
    public void Forget() { foreach (var w in _all) { w.Name?.Dispose(); w.Name = null; } }

    /// <summary>On to the next picture.</summary>
    /// <param name="mine">The box that whoever looks stands before, so that nobody stands in front of it.</param>
    /// <param name="eye">From where one looks. Whoever stands right there would only be a wall of fur.</param>
    public void Step(float t, int mine, Vector3 eye)
    {
        _alive += t;
        Shown.Clear();
        for (var i = _all.Count - 1; i >= 0; i--)
        {
            var w = _all[i];
            w.Seen = Math.Clamp(w.Seen + (w.Leaves ? -t : t) / 0.5f, 0, 1);
            if (w.Leaves && w.Seen <= 0) { w.Name?.Dispose(); _all.RemoveAt(i); }
        }
        foreach (var w in _all)
        {
            Aim(w, mine);
            Walk(w, t);
            w.Tall += ((w.Roams ? Tall : Size) - w.Tall) * (1 - MathF.Exp(-4 * t));
            var far = Vector2.Distance(new(w.At.X, w.At.Z), new(eye.X, eye.Z));
            w.Close += ((w.Roams && far < 0.75f ? 0 : 1) - w.Close) * (1 - MathF.Exp(-9 * t));
            w.Hand += ((w.Of.Held && w.Way.Count == 0 ? 1 : 0) - w.Hand) * (1 - MathF.Exp(-9 * t));
            Turn(w, t);
            // Up onto the step at the end of the way.
            w.High += ((w.Way.Count == 0 && w.Bound >= 0 ? StepHigh : 0) - w.High) * (1 - MathF.Exp((w.Way.Count == 0 ? -7 : -16) * t));
            if (!w.Figure.Take(w.Who, _alive)) { w.Seen = 0; continue; }
            Shown.Add(new(w.Figure, Matrix4x4.CreateScale(w.Tall) * Matrix4x4.CreateRotationY(w.Yaw) * Matrix4x4.CreateTranslation(w.At + new Vector3(0, w.High + AvatarFigure.Soles * w.Tall, 0)), Soft(w.Seen * w.Close)));
        }
    }

    private static float Soft(float x) => x * x * (3 - 2 * x);

    /// <summary>Which piece belongs to a controller. They hold a box the same way, and it is drawn instead.</summary>
    public static bool IsPad(AvatarPiece p)
    {
        lock (PadParts) { if (PadParts.Count == 0 && AvatarPad.Plain.Ready) foreach (var o in AvatarPad.Plain.Parts) PadParts.Add(o); return PadParts.Contains(p.Part); }
    }

    // ---- Where to ----

    private void Aim(Walker w, int mine)
    {
        if (w.Of.Pose is { } pose)
        {
            var to = pose.At with { Y = 0 };
            if (!w.There) (w.There, w.At) = (true, plan.Door);
            else if (w.Roams && w.Goal == to) return;
            (w.Way, w.Goal, w.Bound, w.Roams) = (Vector3.Distance(w.At, to) < 0.01f ? [] : floor.Route(w.At, to), to, -1, true);
            return;
        }
        if (w.Of.Place < 0 || w.Of.Place >= plan.Places.Count) return;
        var p = plan.Places[w.Of.Place];
        // Only when they go to another box, or when they are in the way. Nobody steps aside at each small step of others.
        float? before = mine >= 0 && plan.Places[mine].Face == p.Face ? plan.AlongOf(plan.Places[mine]) : null;
        if (w.Bound == w.Of.Place && !(before is { } b && Math.Abs(plan.AlongOf(p.Face, w.Goal) - b) < StorePlan.Clear - 0.18f)) return;
        var others = _all.Where(o => o != w && o.Bound >= 0 && plan.Places[o.Bound].Face == p.Face).Select(o => plan.AlongOf(p.Face, o.Goal)).ToList();
        // Whoever comes in is seen coming through the door.
        if (!w.There) (w.There, w.At) = (true, plan.Door);
        var (box, from) = (plan.AlongOf(p), plan.AlongOf(p.Face, w.At));
        var spot = plan.SpotFor(p, from, before, others);
        w.Side = spot < box ? -1 : 1;
        var goal = plan.SpotAt(p.Face, spot);
        // Along the same shelf straight there, and else around the others.
        var f = plan.Faces[p.Face];
        var same = w.Bound >= 0 && plan.Places[w.Bound].Face == p.Face && Math.Abs(Vector3.Dot(w.At - f.Start, f.Out) - StorePlan.Near) < 0.1f;
        w.Way = same ? [goal] : w.Roams ? floor.Route(w.At, goal) : plan.Way(w.At, goal);
        (w.Goal, w.Bound, w.Roams) = (goal, w.Of.Place, false);
    }

    private static void Walk(Walker w, float t)
    {
        if (w.Way.Count == 0) { w.Speed = 0; return; }
        var left = Vector3.Distance(w.At, w.Way[0]);
        for (var i = 1; i < w.Way.Count; i++) left += Vector3.Distance(w.Way[i - 1], w.Way[i]);
        // Whoever walks freely is seen where they are, and not some way behind.
        var most = w.Roams ? Math.Clamp(left * 3.5f, 0.5f, 7f) : Math.Clamp(left / 1.6f, 1.1f, 6f);
        w.Speed += (Math.Min(most, 0.15f + left * 4) - w.Speed) * (1 - MathF.Exp(-7 * t));
        var (go, gone) = (w.Speed * t, 0f);
        while (go > 0 && w.Way.Count > 0)
        {
            var d = Vector3.Distance(w.At, w.Way[0]);
            if (d <= go + 0.004f) { (w.At, go, gone) = (w.Way[0], go - d, gone + d); w.Way.RemoveAt(0); continue; }
            w.At += (w.Way[0] - w.At) / d * go;
            gone += go;
            break;
        }
        lock (w.Who) w.Who.Walk(gone / w.Tall);
    }

    /// <summary>To where it walks, or half to its box, so that its face is seen. Its head goes the rest of the way.</summary>
    private void Turn(Walker w, float t)
    {
        if (w.Of.Pose is { } pose && w.Roams)
        {
            // They look where their person looks, unless they still come from far away.
            var far = w.Way.Count > 0 && Vector3.Distance(w.At, w.Goal) > 2.5f;
            var yaw = far ? MathF.Atan2(w.Way[0].X - w.At.X, w.Way[0].Z - w.At.Z) : pose.Yaw;
            w.Yaw = Round(w.Yaw + Round(yaw - w.Yaw) * (1 - MathF.Exp(-9 * t)));
            lock (w.Who) (w.Who.Act, w.Who.Screen) = (AvatarAct.Browse, new(0, far ? 0 : Math.Clamp(pose.Pitch / 0.6f, -1, 1)));
            return;
        }
        if (w.Bound < 0) return;
        var p = plan.Places[w.Bound];
        var f = plan.Faces[p.Face];
        var to = w.Way.Count > 0 && Vector3.Distance(w.At, w.Way[0]) > 0.02f ? w.Way[0] - w.At : -f.Along * w.Side + f.Out * (w.Hand > 0.4f ? 1.3f : 0.75f);
        w.Yaw = Round(w.Yaw + Round(MathF.Atan2(to.X, to.Z) - w.Yaw) * (1 - MathF.Exp(-10 * t)));
        var box = plan.Middle(p) - (w.At + new Vector3(0, w.High + (AvatarFigure.Soles + 1.45f) * w.Tall, 0));
        lock (w.Who)
        {
            w.Who.Act = w.Hand > 0.4f ? AvatarAct.Play : AvatarAct.Browse;
            w.Who.Screen = w.Hand > 0.4f ? new(0, -0.55f) : w.Way.Count > 0 ? default
                : new(Math.Clamp(Round(MathF.Atan2(box.X, box.Z) - w.Yaw) / 0.75f, -0.45f, 0.45f), Math.Clamp(MathF.Atan2(box.Y, new Vector2(box.X, box.Z).Length()) / 0.6f, -1, 1));
        }
        static float Round(float a) => MathF.IEEERemainder(a, MathF.Tau);
    }

    /// <summary>From its board into the hands. Its front looks away from them, so that the others see what it is.</summary>
    private Matrix4x4 BoxOf(Walker w)
    {
        var p = plan.Places[w.Bound];
        var f = plan.Faces[p.Face];
        var held = Matrix4x4.CreateRotationX(-0.22f) * Matrix4x4.CreateTranslation(0, w.High + (AvatarFigure.Soles + 0.55f) * w.Tall, 0.74f * w.Tall) * Matrix4x4.CreateRotationY(w.Yaw) * Matrix4x4.CreateTranslation(w.At);
        Matrix4x4.Decompose(held, out _, out var r1, out var at1);
        var r0 = Quaternion.CreateFromRotationMatrix(new(f.Along.X, f.Along.Y, f.Along.Z, 0, 0, 1, 0, 0, f.Out.X, f.Out.Y, f.Out.Z, 0, 0, 0, 0, 1));
        var k = Soft(Math.Clamp(w.Hand, 0, 1));
        return Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(r0, r1, k)) * Matrix4x4.CreateTranslation(Vector3.Lerp(plan.Middle(p) + f.Out * 0.05f, at1, k));
    }

    // ---- What is seen of them ----

    /// <summary>The names over their heads, and whether anybody is in the picture. A shelf between hides the name.</summary>
    /// <param name="unit">A dot of a page that is 1080 high.</param>
    public bool Names(StorePainter painter, List<StorePanel> to, in Matrix4x4 view, Vector3 eye, int wide, int high, float unit, float seen)
    {
        var any = false;
        foreach (var w in _all)
        {
            if (!w.There || w.Seen <= 0) continue;
            var middle = Vector4.Transform(new Vector4(w.At.X, 0.7f, w.At.Z, 1), view);
            if (middle.W < 0.05f || Math.Abs(middle.X) > middle.W + 0.6f) continue;
            any = true;
            if (w.Name is null && w.Words is { } words) w.Name = painter.Sheet(words.Pixels, words.Width, words.Height, true);
            if (w.Name is not { } name || plan.Hides(eye, w.At)) continue;
            var top = Vector4.Transform(new Vector4(w.At.X, w.High + (AvatarFigure.Soles + AvatarFigure.Crown + 0.62f) * w.Tall, w.At.Z, 1), view);
            var scale = Math.Clamp(2.4f / top.W, 0.42f, 1f) * unit * 0.5f; // It was painted twice as large.
            var (x, y) = ((top.X / top.W * 0.5f + 0.5f) * wide, (0.5f - top.Y / top.W * 0.5f) * high);
            to.Add(new(name, new(x - name.Width * scale / 2, Math.Max(12 * unit, y - name.Height * scale), name.Width * scale, name.Height * scale), Soft(w.Seen * w.Close) * seen));
        }
        return any;
    }

    public string Describe() => string.Join("; ", _all.Select(w => $"{w.Of.Name} at {w.At.X:0.0},{w.At.Z:0.0} {(w.Roams ? "roams" : $"box {w.Bound}")}{(w.Of.Held ? " held" : "")}{(w.Way.Count > 0 ? " walking" : "")} seen {w.Seen:0.0}"));
}
