using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Somebody who watches along: which character, what it wears, and its colour.</summary>
internal sealed record StoreGuest(string Key, string Look, int Colour);

/// <summary>A film on its way from the shelf into the player.</summary>
/// <param name="Place">The box.</param>
/// <param name="Late">How many seconds ago it began, for whoever hears of it later.</param>
/// <param name="Home">It is over, and all goes back into its box.</param>
/// <param name="Film">What is still seen of it then.</param>
internal sealed record StoreShowing(int Place, IReadOnlyList<StoreGuest> Guests, float Late = 0, bool Home = false, StoreFilm? Film = null);

/// <summary>What plays on the television: how much of its picture is there, how far the view has moved into it, and the shape of the film and of its part of the window.</summary>
internal readonly record struct StoreAir(float Seen, float Into, float Shape, float Wide);

/// <summary>
/// The viewing room behind the store: a television on its cabinet, a player for what the film came on, and a couch, or a chair for each character of the
/// party. It says where everything is at each moment, and <see cref="StorePainter"/> draws it. In metres, with the television at z = 0.
/// </summary>
internal sealed class StoreRoom
{
    public static readonly Vector3 Size = new(5.4f, 2.7f, 6.2f);
    private const float Mid = 2.7f, Top = 0.56f, Front = 0.62f; // The cabinet.
    private static readonly Vector3 Mouth = new(Mid, 0.40f, Front); // Where a cassette or a disc goes in.

    public StoreMesh Mesh { get; } = new();
    public List<StoreGlow> Glows { get; } = [];
    public List<(Vector3 Min, Vector3 Max)> Solid { get; } = [];
    public List<(Vector3 At, Vector3 Light)> Lamps { get; } = [];
    private readonly List<StoreCase> _books = [];

    // ---- What stands still ----

    public StoreRoom()
    {
        var (w, h, l) = (Size.X, Size.Y, Size.Z);
        Mesh.Quad(new(0, 0, l), new(w, 0, 0), new(0, 0, -l), StoreKindOf.Planks);
        Mesh.Quad(new(0.75f, 0.004f, 5.2f), new(w - 1.5f, 0, 0), new(0, 0, -3.5f), StoreKindOf.Rug);
        Mesh.Quad(new(0, h, 0), new(w, 0, 0), new(0, 0, l), StoreKindOf.Paint, StorePaint.Grey);
        Mesh.Quad(Vector3.Zero, new(w, 0, 0), new(0, h, 0), StoreKindOf.Wallpaper);
        Mesh.Quad(new(w, 0, l), new(-w, 0, 0), new(0, h, 0), StoreKindOf.Wallpaper);
        Mesh.Quad(new(0, 0, l), new(0, 0, -l), new(0, h, 0), StoreKindOf.Wallpaper);
        Mesh.Quad(new(w, 0, 0), new(0, 0, l), new(0, h, 0), StoreKindOf.Wallpaper);
        // Mouldings along the floor, above the panels and below the ceiling.
        foreach (var (y, high, deep) in new[] { (0f, 0.12f, 0.02f), (0.90f, 0.05f, 0.03f), (h - 0.09f, 0.09f, 0.06f) })
        {
            Mesh.Box(new(0, y, 0), new(w, y + high, deep), StoreKindOf.Wood, StorePaint.Brown, 0.9f, 1, "tbf");
            Mesh.Box(new(0, y, l - deep), new(w, y + high, l), StoreKindOf.Wood, StorePaint.Brown, 0.9f, 1, "tbk");
            Mesh.Box(new(0, y, 0), new(deep, y + high, l), StoreKindOf.Wood, StorePaint.Brown, 0.9f, 1, "tbr");
            Mesh.Box(new(w - deep, y, 0), new(w, y + high, l), StoreKindOf.Wood, StorePaint.Brown, 0.9f, 1, "tbl");
        }
        Cabinet();
        Name();
        var poster = 0;
        void Poster(Vector3 corner, Vector3 along, float wide)
        {
            var f = new StoreFrame(corner, along, Vector3.Cross(along, Vector3.UnitY));
            Mesh.Box(f, new(-0.035f, -0.035f, 0), new(wide + 0.035f, wide * 1.5f + 0.035f, 0.028f), StoreKindOf.Polished, StorePaint.Black, sides: "lrtbf");
            Mesh.Quad(f.At(0, 0, 0.0295f), along * wide, new(0, wide * 1.5f, 0), StoreKindOf.Poster, slice: poster++ % StoreBuilding.Posters);
        }
        foreach (var z in new[] { 1.1f, 2.5f, 3.9f }) { Poster(new(0, 1.15f, z + 0.8f), -Vector3.UnitZ, 0.78f); Poster(new(w, 1.15f, z), Vector3.UnitZ, 0.78f); }
        Poster(new(1.45f, 1.15f, l), -Vector3.UnitX, 0.78f);
        Poster(new(4.75f, 1.15f, l), -Vector3.UnitX, 0.78f);
        // The door they came through.
        Mesh.Box(new(2.10f, 0, l - 0.05f), new(3.30f, 2.12f, l), StoreKindOf.Wood, StorePaint.Brown, 0.9f, 1, "lrtk");
        Mesh.Quad(new(3.22f, 0.02f, l - 0.052f), new(-1.04f, 0, 0), new(0, 2.02f, 0), StoreKindOf.Paint, StorePaint.Teal, 0.8f, 1);
        Mesh.Soft(new(2.28f, 0.98f, l - 0.10f), new(2.33f, 1.03f, l - 0.05f), 0.02f, StoreKindOf.Polished, StorePaint.Gold);

        Lamp(new(0.55f, 0, 0.62f), 1.52f, 0.17f, 0.014f, new(1.0f, 0.62f, 0.30f));
        // A small table with another one.
        Mesh.Tube(new(4.85f, 0, 1.9f), new(4.85f, 0.52f, 1.9f), 0.03f, StoreKindOf.Wood, StorePaint.Brown);
        Mesh.Disc(new(4.85f, 0.55f, 1.9f), Vector3.UnitY, Vector3.UnitX, 0.26f, 0.02f, StoreKindOf.Wood, StorePaint.Brown);
        Lamp(new(4.85f, 0.57f, 1.9f), 0.36f, 0.14f, 0.030f, new(1.0f, 0.62f, 0.30f));
        Lamps.Add((new(Mid, 2.45f, 4.6f), new(3.4f, 2.5f, 1.6f))); // What comes in from the store, and from lamps that nobody sees.
        Lamps.Add((new(Mid, 2.35f, 0.5f), new(2.0f, 1.0f, 0.75f)));
        Lamps.Add((new(Mid - 0.5f, 2.0f, 2.1f), new(6.0f, 4.7f, 3.3f))); // On the player, and whoever stands before it.
        Shelf();
    }

    /// <summary>A lamp with a shade, on a foot of this height.</summary>
    private void Lamp(Vector3 foot, float high, float wide, float thick, Vector3 colour)
    {
        Mesh.Disc(foot + new Vector3(0, 0.02f, 0), Vector3.UnitY, Vector3.UnitX, wide * 0.8f, 0.02f, StoreKindOf.Polished, StorePaint.Gold);
        Mesh.Tube(foot, foot + new Vector3(0, high, 0), thick, StoreKindOf.Polished, StorePaint.Gold);
        var at = foot + new Vector3(0, high + 0.06f, 0);
        Mesh.Shade(at - new Vector3(0, 0.12f, 0), at + new Vector3(0, 0.14f, 0), wide, wide * 0.66f);
        Lamps.Add((at + new Vector3(0, 0.02f, 0), colour * 5.5f));
        Glows.Add(new(at, new(0.62f, 0, 0), new(0, 0.62f, 0), colour * 0.10f));
    }

    private void Cabinet()
    {
        const float left = Mid - 1.05f, right = Mid + 1.05f, back = 0.06f, low = 0.07f, inner = 0.42f;
        void Wood(float x0, float y0, float x1, float y1, float z1 = Front, float z0 = back) => Mesh.Box(new(x0, y0, z0), new(x1, y1, z1), StoreKindOf.Wood, StorePaint.Brown, 0.8f, 1);
        Wood(left - 0.02f, Top - 0.03f, right + 0.02f, Top, Front + 0.02f);
        Wood(left, low, right, low + 0.10f);
        Wood(left, low + 0.10f, Mid - inner, Top - 0.03f);
        Wood(Mid + inner, low + 0.10f, right, Top - 0.03f);
        Mesh.Quad(new(Mid - inner, low + 0.10f, back + 0.02f), new(2 * inner, 0, 0), new(0, Top - low - 0.13f, 0), StoreKindOf.Paint, StorePaint.Black, 0.2f, 0.3f);
        // Doors with round knobs at both sides.
        foreach (var x in new[] { left + 0.03f, Mid + inner + 0.03f })
        {
            Mesh.Soft(new(x, low + 0.03f, Front - 0.01f), new(x + 0.57f, Top - 0.06f, Front + 0.012f), 0.006f, StoreKindOf.Wood, StorePaint.Brown);
            var knob = x < Mid ? x + 0.51f : x + 0.06f;
            Mesh.Soft(new(knob - 0.015f, 0.30f, Front + 0.01f), new(knob + 0.015f, 0.33f, Front + 0.04f), 0.014f, StoreKindOf.Polished, StorePaint.Gold);
        }
        foreach (var x in new[] { left + 0.05f, right - 0.10f }) foreach (var z in new[] { back + 0.04f, Front - 0.08f }) Mesh.Box(new(x, 0, z), new(x + 0.05f, low, z + 0.05f), StoreKindOf.Paint, StorePaint.Black, 0.4f, 0.4f, "lrfk");
        Mesh.Quad(new(left - 0.05f, 0.002f, Front + 0.30f), new(right - left + 0.1f, 0, 0), new(0, 0, -0.30f), StoreKindOf.Planks, low: 1, high: 0.35f);
        Solid.Add((new(left, 0, back), new(right, Top, Front)));
    }

    /// <summary>The name of the store on the wall over the television.</summary>
    private void Name()
    {
        const float wide = 1.5f, y = 2.07f;
        Mesh.Box(new(Mid - wide / 2 - 0.02f, y - 0.02f, 0), new(Mid + wide / 2 + 0.02f, y + wide / 4 + 0.02f, 0.05f), StoreKindOf.Paint, StorePaint.Black);
        Mesh.Quad(new(Mid - wide / 2, y, 0.052f), new(wide, 0, 0), new(0, wide / 4, 0), StoreKindOf.Sign, slice: StoreBuilding.NameSign);
        Glows.Add(new(new(Mid, y + wide / 8, 0.06f), new(1.35f, 0, 0), new(0, 0.55f, 0), new(0.055f, 0.02f, 0.05f)));
    }

    /// <summary>A shelf with cassettes and discs beside the television, of which one sees the backs.</summary>
    private void Shelf()
    {
        const float left = 4.02f, right = 5.20f, deep = 0.30f;
        for (var i = 0; i < 4; i++) Mesh.Box(new(left, 0.06f + i * 0.30f, 0.02f), new(right, 0.085f + i * 0.30f, deep), StoreKindOf.Wood, StorePaint.Brown, 0.8f, 1);
        foreach (var x in new[] { left - 0.025f, right }) Mesh.Box(new(x, 0, 0.02f), new(x + 0.025f, 0.985f, deep), StoreKindOf.Wood, StorePaint.Brown, 0.8f, 1);
        Mesh.Quad(new(left, 0.06f, 0.03f), new(right - left, 0, 0), new(0, 0.92f, 0), StoreKindOf.Paint, StorePaint.Black, 0.25f, 0.35f);
        Solid.Add((new(left, 0, 0.02f), new(right, 0.98f, deep)));
        var any = new Random(11);
        for (var row = 0; row < 3; row++)
        {
            var x = left + 0.02f;
            var end = right - (row == 1 ? 0.25f : 0.06f);
            for (var i = 0; x < end; i++)
            {
                var f = StoreFormat.Of(new($"{row}/{i}", "") { Series = any.Next(9) == 0, Year = row == 0 ? 1985 : row == 1 ? 2002 : any.Next(2) == 0 ? 2010 : 2020 }, false);
                var hue = new Vector3(any.NextSingle(), any.NextSingle(), any.NextSingle());
                var box = new StoreCase { Slots = new(-1, -1, 0, 0), Tint = new(hue * hue * 0.30f + new Vector3(0.012f), 0) };
                box.Form(f, any.Next(250));
                // Its side with the name, which is at its left, looks into the room.
                box.Put(Matrix4x4.CreateRotationY(MathF.PI / 2) * Matrix4x4.CreateTranslation(x + f.Deep / 2, 0.086f + row * 0.30f + f.High / 2, deep - 0.02f - f.Wide / 2));
                _books.Add(box);
                x += f.Deep + 0.0015f;
            }
        }
    }

    // ---- What moves ----

    private StoreSolid _couch = null!, _tube = null!, _tubeScreen = null!, _flat = null!, _flatScreen = null!, _recorder = null!, _player = null!, _tray = null!, _display = null!, _cassette = null!, _disc = null!;
    private static readonly Vector3 TubeAt = new(Mid, Top + 0.42f, 0.60f), FlatAt = new(Mid, Top + 0.60f, 0.30f);
    private static readonly Vector2 TubeHalf = new(0.385f, 0.289f), FlatHalf = new(0.88f, 0.495f);

    /// <summary>Brings all of it to the graphics card.</summary>
    public void Fill(StorePainter painter, StoreLight light)
    {
        painter.Take(1, Mesh, light, new(100, 100, 0, 0));
        StoreSolid Made(Action<StoreMesh> make) { var m = new StoreMesh(); make(m); return painter.Solid(m); }
        _couch = Made(m =>
        {
            const float x0 = 1.35f, x1 = 3.65f, z0 = 3.75f, z1 = 4.65f;
            void Soft(float ax, float ay, float az, float bx, float by, float bz, float r) => m.Soft(new(ax, ay, az), new(bx, by, bz), r, StoreKindOf.Fabric, StorePaint.Coral);
            Soft(x0, 0.10f, z0 + 0.03f, x1, 0.34f, z1, 0.05f);
            for (var i = 0; i < 3; i++)
            {
                var (a, b) = (x0 + 0.20f + i * (x1 - x0 - 0.40f) / 3, x0 + 0.20f + (i + 1) * (x1 - x0 - 0.40f) / 3);
                Soft(a + 0.004f, 0.32f, z0, b - 0.004f, 0.48f, z1 - 0.18f, 0.06f);
                Soft(a + 0.004f, 0.45f, z1 - 0.34f, b - 0.004f, 0.88f, z1 - 0.10f, 0.08f);
            }
            Soft(x0, 0.12f, z1 - 0.16f, x1, 0.86f, z1, 0.07f);
            Soft(x0 - 0.02f, 0.10f, z0, x0 + 0.20f, 0.62f, z1, 0.09f);
            Soft(x1 - 0.20f, 0.10f, z0, x1 + 0.02f, 0.62f, z1, 0.09f);
        });
        _tube = Made(m =>
        {
            var (at, w, h) = (TubeAt, TubeHalf.X, TubeHalf.Y);
            void Dark(Vector3 a, Vector3 b, float r) => m.Soft(a, b, r, StoreKindOf.Polished, StorePaint.Black);
            Dark(new(at.X - w - 0.075f, Top + 0.012f, 0.14f), new(at.X + w + 0.075f, at.Y + h + 0.075f, at.Z - 0.02f), 0.03f);
            // The frame around the glass.
            Dark(new(at.X - w - 0.08f, at.Y + h, at.Z - 0.06f), new(at.X + w + 0.08f, at.Y + h + 0.08f, at.Z + 0.03f), 0.02f);
            Dark(new(at.X - w - 0.08f, Top + 0.008f, at.Z - 0.06f), new(at.X + w + 0.08f, at.Y - h, at.Z + 0.03f), 0.02f);
            Dark(new(at.X - w - 0.08f, Top + 0.008f, at.Z - 0.06f), new(at.X - w, at.Y + h + 0.08f, at.Z + 0.03f), 0.02f);
            Dark(new(at.X + w, Top + 0.008f, at.Z - 0.06f), new(at.X + w + 0.08f, at.Y + h + 0.08f, at.Z + 0.03f), 0.02f);
            for (var i = 0; i < 5; i++) m.Soft(new(at.X + 0.16f + i * 0.045f, Top + 0.045f, at.Z + 0.02f), new(at.X + 0.19f + i * 0.045f, Top + 0.062f, at.Z + 0.036f), 0.004f, StoreKindOf.Polished, StorePaint.Steel);
        });
        _tubeScreen = Made(m => m.Bulge(TubeAt, TubeHalf, 0.022f, StoreKindOf.Television));
        _flat = Made(m =>
        {
            var (at, w, h) = (FlatAt, FlatHalf.X, FlatHalf.Y);
            m.Soft(new(at.X - w - 0.014f, at.Y - h - 0.022f, at.Z - 0.045f), new(at.X + w + 0.014f, at.Y + h + 0.014f, at.Z - 0.002f), 0.006f, StoreKindOf.Polished, StorePaint.Black);
            m.Box(new(at.X - 0.06f, Top, at.Z - 0.05f), new(at.X + 0.06f, at.Y - h, at.Z - 0.02f), StoreKindOf.Polished, StorePaint.Black);
            m.Soft(new(at.X - 0.34f, Top, at.Z - 0.15f), new(at.X + 0.34f, Top + 0.014f, at.Z + 0.12f), 0.006f, StoreKindOf.Polished, StorePaint.Black);
        });
        _flatScreen = Made(m => m.Bulge(FlatAt, FlatHalf, 0, StoreKindOf.Television));
        _recorder = Made(m => Machine(m, 0.62f, 0.135f, 0.258f, 0.042f));
        _player = Made(m => Machine(m, 0.56f, 0.088f, 0.196f, 0.018f));
        _tray = Made(m =>
        {
            m.Soft(new(-0.094f, -0.006f, -0.20f), new(0.094f, 0.006f, 0), 0.003f, StoreKindOf.Polished, StorePaint.Black);
            m.Disc(new(0, 0.0068f, -0.095f), Vector3.UnitY, Vector3.UnitX, 0.081f, 0.0006f, StoreKindOf.Paint, StorePaint.Grey);
        });
        _display = Made(m => m.Quad(new(-0.075f, -0.011f, 0), new(0.15f, 0, 0), new(0, 0.022f, 0), StoreKindOf.Display));
        _cassette = Made(m =>
        {
            const float w = 0.1165f, h = 0.0645f, d = 0.0155f;
            m.Soft(new(-w, -h, -d), new(w, h, d), 0.0022f, StoreKindOf.Polished, StorePaint.Black);
            // Two windows with the reels behind them, and the label between.
            foreach (var x in new[] { -0.072f, 0.072f })
            {
                m.Quad(new(x - 0.028f, -0.030f, d + 0.0004f), new(0.056f, 0, 0), new(0, 0.050f, 0), StoreKindOf.Polished, StorePaint.Brown, 0.5f, 0.5f);
                m.Disc(new(x, -0.005f, d + 0.0008f), Vector3.UnitZ, Vector3.UnitX, 0.0155f, 0.0006f, StoreKindOf.Paint, StorePaint.White);
                m.Disc(new(x, -0.005f, d + 0.0012f), Vector3.UnitZ, Vector3.UnitX, 0.0075f, 0.0006f, StoreKindOf.Paint, StorePaint.Black);
            }
            m.Quad(new(-0.040f, -0.052f, d + 0.0005f), new(0.080f, 0, 0), new(0, 0.098f, 0), StoreKindOf.Label, slice: 1);
            m.Quad(new(-0.090f, -h - 0.0005f, -0.0095f), new(0.180f, 0, 0), new(0, 0, 0.0190f), StoreKindOf.Label, slice: 0);
            // The flap over the tape, and the rough strips to hold it at.
            m.Box(new(-w + 0.004f, h - 0.018f, -d - 0.0004f), new(w - 0.004f, h - 0.0165f, d + 0.0004f), StoreKindOf.Paint, StorePaint.Grey, 0.4f, 0.4f);
            for (var i = 0; i < 6; i++) foreach (var s in new[] { -1, 1 }) m.Box(new(s * 0.108f - 0.004f, -0.045f + i * 0.006f, d), new(s * 0.108f + 0.004f, -0.042f + i * 0.006f, d + 0.0008f), StoreKindOf.Paint, StorePaint.Black, 0.7f, 0.7f);
        });
        _disc = Made(m =>
        {
            m.Disc(new(0, 0, 0.0008f), Vector3.UnitZ, Vector3.UnitX, Radius, 0.0016f, StoreKindOf.Disc, StorePaint.White, 96);
        });
    }
    private const float Radius = 0.0775f;

    /// <summary>A player with an opening in its front, whose middle is at 0.</summary>
    private static void Machine(StoreMesh m, float wide, float high, float slotWide, float slotHigh)
    {
        const float deep = 0.42f;
        // The opening is above the middle of the front.
        var (w, low, up, s, t) = (wide / 2, -high * 0.62f, high * 0.38f, slotWide / 2, slotHigh / 2);
        void Part(float x0, float y0, float x1, float y1, float z1 = 0) => m.Soft(new(x0, y0, -deep), new(x1, y1, z1), 0.003f, StoreKindOf.Polished, StorePaint.Black);
        Part(-w, low, w, -t);
        Part(-w, t, w, up);
        Part(-w, -t - 0.004f, -s, t + 0.004f);
        Part(s, -t - 0.004f, w, t + 0.004f);
        m.Quad(new(-s, -t, -deep + 0.02f), new(slotWide, 0, 0), new(0, slotHigh, 0), StoreKindOf.Paint, StorePaint.Black, 0.1f, 0.1f);
        m.Box(new(-w + 0.012f, low + 0.010f, 0), new(w - 0.012f, low + 0.0125f, 0.0012f), StoreKindOf.Polished, StorePaint.Steel);
        foreach (var x in new[] { -w + 0.03f, -w + 0.055f, w - 0.055f, w - 0.03f }) m.Soft(new(x - 0.008f, low + 0.020f, -0.002f), new(x + 0.008f, low + 0.032f, 0.004f), 0.002f, StoreKindOf.Polished, StorePaint.Steel);
        foreach (var x in new[] { -w + 0.05f, w - 0.05f }) m.Box(new(x - 0.02f, low - 0.012f, -0.06f), new(x + 0.02f, low, -0.02f), StoreKindOf.Paint, StorePaint.Black);
    }

    // ---- A moment of it ----

    /// <summary>All that is seen at one moment.</summary>
    internal sealed class Moment
    {
        public Vector3 Eye, To;
        /// <summary>How much one looks straight at the wall. Then the television is an even rectangle, wherever one sits.</summary>
        public float Straight;
        public float Black, Lamps = 1, Words;
        public StoreTv Tv;
        public readonly List<StoreProp> Props = [];
        public readonly List<StoreCase> Cases = [];
        public readonly List<StoreGlow> Shades = [];
    }
    private readonly Moment _now = new();

    private static float Soft(float x, float from, float to) { x = Math.Clamp((x - from) / (to - from), 0, 1); return x * x * (3 - 2 * x); }
    /// <summary>Fast at first, and then a little too far and back.</summary>
    private static float Lands(float x, float from, float to) { x = Math.Clamp((x - from) / (to - from), 0, 1) - 1; return 1 + 2.1f * x * x * x + 1.1f * x * x; }
    private static Vector3 Mix(Vector3 a, Vector3 b, float k) => Vector3.Lerp(a, b, k);
    private static Matrix4x4 At(Vector3 at) => Matrix4x4.CreateTranslation(at);

    /// <param name="act">What happens, and for how long already.</param>
    /// <param name="box">The box as it stood in the shelf, with its colour and its pictures.</param>
    /// <param name="aspect">Of the picture, by which the television fills it at the end.</param>
    /// <param name="lens">Half of what is seen from top to bottom at a distance of 1.</param>
    /// <param name="tone">What the pictures of the film have most of.</param>
    /// <param name="art">There is a picture for the menu of the disc.</param>
    /// <param name="air">The film on the television.</param>
    public Moment See(StoreShow show, StoreAct act, float s, StoreCase box, StoreFormat format, float aspect, float lens, Vector3 tone, bool art, StoreAir air)
    {
        var m = _now;
        m.Props.Clear(); m.Cases.Clear(); m.Shades.Clear();
        (m.Black, m.Words, m.Straight) = (0, 0, 0);
        m.Cases.AddRange(_books);
        var party = show.People > 0;
        var tape = format.Tape;
        var (at, half) = tape ? (TubeAt, TubeHalf) : (FlatAt, FlatHalf);
        var insert = act == StoreAct.Insert ? s : act >= StoreAct.Watch ? 99 : -1;
        var watch = act == StoreAct.Watch ? s : -1;
        if (!party) m.Props.Add(new(_couch, Matrix4x4.Identity));

        // The camera. Alone one walks up to the television and sits down. With others one first sees all of them.
        var near = (Eye: new Vector3(Mid, 0.90f, 1.62f), To: new Vector3(Mid, 0.55f, 0.72f));
        switch (act)
        {
            case StoreAct.Sit when party:
                var turn = s / show.Sit;
                (m.Eye, m.To) = (Mix(new(4.55f, 1.62f, 1.15f), new(3.75f, 1.42f, 1.0f), Soft(turn, -0.4f, 1.3f)), Mix(new(2.55f, 0.72f, 3.9f), new(2.65f, 0.75f, 3.8f), turn));
                m.Black = 1 - Soft(s, 0, 0.35f) + Soft(s, show.Sit - 0.14f, show.Sit);
                break;
            case StoreAct.Sit:
            {
                var k = Soft(s, -0.5f, show.Sit + 0.5f);
                (m.Eye, m.To) = (Mix(Mix(new(4.75f, 1.60f, 5.0f), new(4.0f, 1.5f, 2.9f), k), Mix(new(4.0f, 1.5f, 2.9f), near.Eye + new Vector3(0, 0.12f, 0.30f), k), k), Mix(new(2.55f, 1.0f, 0.6f), near.To + new Vector3(0, 0.10f, 0), k));
                m.Black = 1 - Soft(s, 0, 0.35f);
                break;
            }
            case StoreAct.Insert:
            {
                // From where the walk ended, and on a little, as somebody who bends down.
                var from = party ? (near.Eye + new Vector3(0.10f, 0.20f, 0.45f), near.To + new Vector3(0, 0.16f, 0)) : Walked(show, near);
                var k = Soft(s, 0, 1.1f);
                var close = Soft(s, 1.2f, show.Insert - 0.3f);
                (m.Eye, m.To) = (Mix(Mix(from.Item1, near.Eye, k), near.Eye + new Vector3(0, -0.16f, -0.22f), close), Mix(Mix(from.Item2, near.To, k), Mouth + new Vector3(0, 0.05f, 0), close));
                if (party) m.Black = 1 - Soft(s, 0, 0.18f) + Soft(s, show.Insert - 0.14f, show.Insert);
                break;
            }
            case StoreAct.Over:
            {
                // Out of the television and back into the chair. Then one gets up, and takes it out.
                (m.Eye, m.To, m.Straight) = (Seat(party, tape, lens, aspect, air), at, 1);
                m.Black = Soft(air.Into, 0.80f, 1);
                if (party) { m.Black = Math.Max(m.Black, Soft(s, StoreShow.Over - 0.14f, StoreShow.Over)); break; }
                var up = Soft(s, StoreShow.Lands + 0.12f, StoreShow.Over);
                m.Straight = 1 - up;
                (m.Eye, m.To) = (Mix(m.Eye, near.Eye + new Vector3(0, -0.16f, -0.22f), up), Mix(m.To, Mouth + new Vector3(0, 0.05f, 0), up));
                break;
            }
            default:
            {
                // Sits back, sees the television go on and the film begin, and is then drawn into its picture.
                var back = party ? 1 : Soft(s, 0, 0.95f);
                m.Eye = Mix(near.Eye + new Vector3(0, -0.16f, -0.22f), Seat(party, tape, lens, aspect, air), back);
                (m.To, m.Straight) = (Mix(Mouth + new Vector3(0, 0.05f, 0), at, back), back);
                m.Black = Math.Max(party ? 1 - Soft(s, 0, 0.18f) : 0, Soft(air.Into, 0.80f, 1));
                break;
            }
        }
        if (act == StoreAct.Sit) m.Words = Soft(s, 0.25f, 0.6f) * (1 - Soft(s, show.Sit - 0.35f, show.Sit - 0.1f)); 

        // The television, and what it gives to the room.
        var on = watch < 0 ? -1 : watch - 0.45f;
        m.Lamps = 1 - 0.80f * Soft(watch, 0.55f, 1.7f);
        var strong = on < 0 ? 0 : Soft(on, 0, 0.2f) * (tape ? on < 0.85f ? 0.75f + 0.45f * Flicker(on) : 1 : Soft(on, 0.05f, 0.6f));
        var hue = tape ? on < 0.85f ? new Vector3(0.75f, 0.85f, 1.0f) : new(0.10f, 0.22f, 1.0f) : Vector3.Lerp(new(0.5f), tone / Math.Max(0.02f, Math.Max(tone.X, Math.Max(tone.Y, tone.Z))), 0.7f);
        if (act == StoreAct.Over) m.Lamps = 0.2f + 0.8f * Soft(s, StoreShow.Lands, StoreShow.Over);
        if (air.Seen > 0)
        {
            // The film lights the room, and what the television showed before is gone.
            hue = Vector3.Lerp(hue, Vector3.Lerp(new(0.5f), tone / Math.Max(0.02f, Math.Max(tone.X, Math.Max(tone.Y, tone.Z))), 0.5f), air.Seen);
            strong = strong * (1 - air.Seen) + (0.55f + 0.06f * Flicker(s * 0.09f)) * air.Seen;
            if (air.Seen >= 1) on = -1;
        }
        m.Tv = new(at + new Vector3(0, 0, 0.03f), half, hue * strong * 2.6f, m.Lamps);
        m.Props.Add(new(tape ? _tube : _flat, Matrix4x4.Identity));
        m.Props.Add(new(tape ? _tubeScreen : _flatScreen, Matrix4x4.Identity, new(tape ? 1 : 2, on, art ? 1 : 0, 0)));

        // The player, and its display: a clock that nobody has ever set, until something is in it.
        var machine = Mouth + new Vector3(0, tape ? 0 : 0.02f, -0.03f);
        m.Props.Add(new(tape ? _recorder : _player, At(machine)));
        var works = tape ? insert > (format.Medium == StoreMedium.Vhs ? 2.75f : 2.95f) : insert > 3.05f;
        m.Props.Add(new(_display, At(machine + (tape ? new Vector3(0.10f, -0.052f, 0.0045f) : new Vector3(0.12f, -0.036f, 0.0045f))), new(works ? 4 : 7, works ? 1 : 0, 0, 0)));

        if (insert < 0) { if (!tape) m.Props.Add(new(_tray, At(machine + new Vector3(0, 0, 0.001f)))); return m; }
        var ahead = Vector3.Normalize(near.To - near.Eye);
        var hold = near.Eye + ahead * 0.60f + new Vector3(0, 0.055f, 0);
        var tilt = MathF.Asin(-ahead.Y); // It looks into the eyes.
        var comes = Lands(insert, 0.05f, 0.75f);
        var flies = Mix(near.Eye + new Vector3(0.24f, -0.55f, -0.10f), hold, comes);
        var facing = Matrix4x4.CreateRotationZ(-0.5f * (1 - comes)) * Matrix4x4.CreateRotationY(1.5f * (1 - comes) - 0.10f) * Matrix4x4.CreateRotationX(-tilt * 0.9f);
        box.More = new(0, 0, 0, 1);
        box.Kind.W = 0.55f;
        if (format.Medium == StoreMedium.Vhs) Sleeve(); else Opens();
        return m;

        void Put(StoreCase what, in Matrix4x4 where) { what.Put(where); m.Cases.Add(what); }

        // Out of a sleeve it slides downwards, turns over, and is pushed in.
        void Sleeve()
        {
            var (slides, away) = (Soft(insert, 0.80f, 1.35f), Soft(insert, 1.10f, 1.70f));
            var frame = facing * At(flies);
            if (away < 1) Put(box, Matrix4x4.CreateRotationZ(0.5f * away) * At(new(-0.34f * away * away, 0.09f * slides + 0.62f * away * away, 0.05f * away)) * frame);
            Pushed(Matrix4x4.CreateRotationZ(MathF.PI / 2) * At(new(0, -0.17f * slides, -0.0008f)) * frame, 1.40f);
        }

        // In the player's mouth, from wherever it is held now.
        void Pushed(in Matrix4x4 held, float from)
        {
            var (turns, goes) = (Soft(insert, from, from + 0.70f), Pull(insert, from + 0.72f));
            if (goes >= 1) return;
            // Its longest side lies across, its label is at the top, and the edge with the name looks at whoever put it in.
            var flat = new Matrix4x4(1, 0, 0, 0, 0, 0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 1) * At(Mouth + new Vector3(0, 0, 0.075f - 0.03f + 0.085f * (1 - turns) - 0.28f * goes));
            m.Props.Add(new(_cassette, Between(held, flat, turns)));
        }
        // By hand most of the way, and then the motor takes it.
        static float Pull(float now, float from) => 0.34f * Soft(now, from, from + 0.28f) + 0.66f * Soft(now, from + 0.36f, from + 0.80f);

        // A case swings open, gives what is in it, and is put away.
        void Opens()
        {
            var (swing, away) = (Soft(insert, 0.70f, 1.20f), Soft(insert, 1.55f, 2.15f));
            var frame = facing * At(flies + new Vector3(0.055f * swing, 0, 0));
            var gone = Matrix4x4.CreateRotationZ(0.35f * away) * At(new(-0.45f * away * away, 0.60f * away * away, 0));
            if (away < 1)
            {
                var (lid, under) = (box, box);
                (lid.Half.Z, under.Half.Z) = (box.Half.Z / 2, box.Half.Z / 2);
                (lid.Kind.Y, under.Kind.Y) = (1, 2);
                (lid.Half.W, under.Half.W) = (Math.Min(box.Half.W, lid.Half.Z * 0.6f), Math.Min(box.Half.W, lid.Half.Z * 0.6f));
                var hinge = new Vector3(-box.Half.X, 0, 0);
                Put(under, At(new(0, 0, -box.Half.Z / 2)) * gone * frame);
                Put(lid, At(new Vector3(0, 0, box.Half.Z / 2) - hinge) * Matrix4x4.CreateRotationY(-2.55f * swing) * At(hinge) * gone * frame);
            }
            if (tape) { Pushed(Matrix4x4.CreateRotationZ(MathF.PI / 2) * At(new(0, 0, 0.004f + 0.10f * Soft(insert, 1.20f, 1.55f))) * frame, 1.60f); return; }
            if (swing > 0.02f) Plays(frame);
        }

        // A disc lifts off its hub, lies down on the tray, and is taken in.
        void Plays(in Matrix4x4 frame)
        {
            var @out = (Soft(insert, 0.95f, 1.55f) - Soft(insert, 2.45f, 3.05f)) * 0.185f;
            var tray = machine + new Vector3(0, 0, 0.002f + @out);
            m.Props.Add(new(_tray, At(tray)));
            var (lifts, lies) = (Soft(insert, 1.22f, 1.55f), Soft(insert, 1.55f, 2.28f));
            var held = At(new(0.002f, -0.006f, -0.001f + 0.075f * lifts)) * frame;
            var flat = new Matrix4x4(1, 0, 0, 0, 0, 0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 1) * At(tray + new Vector3(0, 0.0085f + 0.05f * MathF.Pow(1 - Math.Clamp((insert - 1.55f) / 0.73f, 0, 1), 2), -0.095f));
            if (@out > 0.004f || insert < 2.3f) m.Props.Add(new(_disc, Matrix4x4.CreateRotationZ(-1.4f * lies) * Between(held, flat, lies)));
        }
    }

    /// <summary>From where one sees the television: from the chair, and in the end from so near that the film fills the window.</summary>
    private static Vector3 Seat(bool party, bool tape, float lens, float aspect, StoreAir air)
    {
        var (at, half) = Television(tape);
        var from = party ? new Vector3(Mid, 1.86f, 5.75f) : new(Mid - 0.12f, at.Y + 0.05f, at.Z + half.Y / (0.32f * lens));
        if (air.Into <= 0) return from;
        // The film is as large as it fits on the television, and also in the window.
        var film = Math.Min(2 * half.X, 2 * half.Y * air.Shape);
        var end = film / (2 * lens * aspect * air.Wide);
        var far = from.Z - at.Z;
        // Each moment it grows by the same part of itself, so that it feels even.
        var now = far * MathF.Pow(end / far, air.Into);
        var left = (now - end) / (far - end);
        return new(at.X + (from.X - at.X) * left, at.Y + (from.Y - at.Y) * left, at.Z + now);
    }

    /// <summary>The middle of the picture of the television, and half of its size.</summary>
    public static (Vector3 At, Vector2 Half) Television(bool tape) => tape ? (TubeAt, TubeHalf) : (FlatAt, FlatHalf);

    private static (Vector3, Vector3) Walked(StoreShow show, (Vector3 Eye, Vector3 To) near)
    {
        var k = Soft(show.Sit, -0.5f, show.Sit + 0.5f);
        return (Mix(Mix(new(4.75f, 1.60f, 5.0f), new(4.0f, 1.5f, 2.9f), k), Mix(new(4.0f, 1.5f, 2.9f), near.Eye + new Vector3(0, 0.12f, 0.30f), k), k), Mix(new(2.55f, 1.0f, 0.6f), near.To + new Vector3(0, 0.10f, 0), k));
    }

    private static float Flicker(float s) => 0.5f + 0.5f * MathF.Sin(s * 61) * MathF.Sin(s * 37 + 1);

    private static Matrix4x4 Between(in Matrix4x4 a, in Matrix4x4 b, float k)
    {
        if (k <= 0) return a;
        Matrix4x4.Decompose(a, out _, out var ra, out var ta);
        Matrix4x4.Decompose(b, out _, out var rb, out var tb);
        // In a small curve towards whoever looks.
        return Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(ra, rb, k)) * At(Mix(ta, tb, k) + new Vector3(0, 0.02f, 0.05f) * MathF.Sin(k * MathF.PI));
    }

    // ---- Who watches ----

    private sealed record Sitter(StoreGuest Of, Avatar Who, AvatarFigure Figure);
    private readonly List<Sitter> _sitters = [];
    public List<StoreShown> Shown { get; } = [];
    public IEnumerable<Vector4> Feet { get; private set; } = [];

    public void Invite(IReadOnlyList<StoreGuest> all)
    {
        _sitters.Clear();
        foreach (var g in all)
        {
            var who = new Avatar(g.Look, g.Colour) { Seated = true, Act = AvatarAct.Idle };
            who.StandFor(g.Key);
            _ = AvatarPainter.Warm(g.Look);
            _sitters.Add(new(g, who, new()));
        }
    }

    /// <summary>One after the other drops into a chair, they look at each other, and then all at the television.</summary>
    /// <returns>How many have landed by now.</returns>
    public int Sit(double now, StoreAct act, float s)
    {
        Shown.Clear();
        const float size = 0.40f;
        var feet = new List<Vector4>();
        var landed = 0;
        for (var i = 0; i < _sitters.Count; i++)
        {
            var sit = _sitters[i];
            var (right, back) = StoreShow.Seat(i, _sitters.Count);
            var at = new Vector3(Mid + right, 0, 3.85f + back);
            var began = 0.12f + i * Math.Min(0.16f, 0.9f / _sitters.Count);
            var falls = act > StoreAct.Sit ? 1 : Math.Clamp((s - began) / 0.42f, 0, 1);
            if (falls >= 0.72f) landed++;
            // Down, and up again a little.
            var high = falls < 0.72f ? 0.75f * (1 - falls / 0.72f * (falls / 0.72f)) : 0.07f * MathF.Sin((falls - 0.72f) / 0.28f * MathF.PI);
            lock (sit.Who)
            {
                sit.Who.Act = act >= StoreAct.Insert ? AvatarAct.Watch : AvatarAct.Idle;
                // To whoever sits beside them, until the television is worth it.
                sit.Who.Screen = act == StoreAct.Sit && s < 1.9f ? new((i % 2 == 0 ? 0.6f : -0.6f) * (i == _sitters.Count - 1 && i % 2 == 0 ? -1 : 1), 0.1f) : new(0, 0.12f);
            }
            if (!sit.Figure.Take(sit.Who, now, true)) continue;
            var yaw = MathF.Atan2(Mid - at.X, 0.4f - at.Z);
            Shown.Add(new(sit.Figure, Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationY(yaw) * At(at + new Vector3(0, AvatarFigure.Soles * size + high, 0)), act > StoreAct.Sit ? 1 : Soft(falls, 0, 0.25f)));
            feet.Add(new(at.X, at.Z, 0.42f, 1));
        }
        Feet = feet;
        return landed;
    }

    /// <summary>All are glad when it begins.</summary>
    public void Cheer(string emoji) { foreach (var s in _sitters) lock (s.Who) s.Who.Feel(emoji); }
}
