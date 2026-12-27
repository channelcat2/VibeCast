using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The planes of Airplanes. Each type is a model of triangles from <see cref="PlaneMesh"/>, a fine one for what is close and a light one for all others. They are
/// drawn with several samples for each pixel into a layer of their own, which then goes over the picture.
/// </summary>
internal sealed unsafe partial class ThemePainter
{
    /// <summary>A model on the graphics card.</summary>
    private sealed class Model
    {
        public nint Corners, CornersView, Triangles, Open, OpenView, OpenWrite, Frame;
        public int Count, Solid, All;
        /// <summary>Half of what a picture of its shadow has to show, in metres.</summary>
        public float Around;
        /// <summary>From how many directions it is already known what light reaches where.</summary>
        public int Known;
        public long Used;
        /// <summary>It is the inside of a cockpit, with light only from its windows.</summary>
        public bool Inside;
        public void Free() { foreach (var p in new[] { Corners, CornersView, Triangles, Open, OpenView, OpenWrite, Frame }) if (p != 0) Marshal.Release(p); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Craft { public Vector4 At, X, Y, Z, Key, How, Seat, Dials, Dials1; }

    private const int Directions = 56, ShadowSize = 2048, SkySize = 1024;
    private readonly Dictionary<(int, bool), Model> _models = [];
    private readonly ConcurrentDictionary<(int, bool), PlaneMesh?> _meshes = [];
    private nint _cabin, _cut, _body, _shade, _skylight, _paint, _lampAt, _lampLook, _gather, _card, _craft, _free, _depthOn, _depthLook;
    private Layer? _shadow, _shadowIn, _sky, _many, _manyDepth;
    private int _samples;
    private long _drawn;
    /// <summary>Models are made at once, and not beside the drawing. For single pictures.</summary>
    public bool Patient { get; set; }

    private nint Program(string entry, string profile)
    {
        nint p; var made = Code("planes.hlsl", entry, profile);
        var slot = profile[0] switch { 'v' => 12, 'p' => 15, _ => 18 };
        fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, slot))(_device, code, (nuint)made.Length, 0, &p));
        return p;
    }

    private void ReadyPlanes()
    {
        if (_depthLook != 0) return;
        if (_body == 0) _body = Program("Body", "vs_5_0");
        if (_shade == 0) _shade = Program("Shade", "vs_5_0");
        if (_skylight == 0) _skylight = Program("Skylight", "cs_5_0");
        if (_paint == 0) _paint = Program("Paint", "ps_5_0");
        if (_cut == 0) _cut = Program("Cut", "ps_5_0");
        if (_lampAt == 0) _lampAt = Program("Lamps", "vs_5_0");
        if (_lampLook == 0) _lampLook = Program("Beams", "ps_5_0");
        if (_gather == 0) _gather = Program("Gather", "ps_5_0");
        if (_craft == 0) _craft = Buffer(sizeof(Craft));
        _tails ??= Pictures(PlaneSkins.Small, PlaneSkins.SmallWidth, PlaneSkins.SmallHeight, 91, 4);
        _shadow ??= Depth(ShadowSize, ShadowSize, 1);
        _shadowIn ??= Depth(ShadowSize, ShadowSize, 1);
        _sky ??= Depth(SkySize, SkySize, 1);
        nint p;
        if (_free == 0)
        {
            var r = stackalloc int[] { 3, 1, 0, 0, 0, 0, 1, 0, 1, 0 }; // Both sides, and all samples.
            Check(((delegate* unmanaged<nint, void*, nint*, int>)At(_device, 22))(_device, r, &p)); _free = p;
        }
        nint Test(int write, int how)
        {
            nint q; var d = stackalloc int[] { 1, write, how, 0, 0, 1, 1, 1, 8, 1, 1, 1, 8 };
            Check(((delegate* unmanaged<nint, void*, nint*, int>)At(_device, 21))(_device, d, &q)); return q;
        }
        if (_depthOn == 0) _depthOn = Test(1, 5); // Nearer is larger.
        _depthLook = Test(0, 5);
    }

    private Layer Depth(int width, int height, int samples)
    {
        var l = new Layer { Width = width, Height = height };
        nint p;
        try
        {
            var d = new TextureDesc { Width = (uint)width, Height = (uint)height, Mips = 1, Array = 1, Format = 39, Samples = (uint)samples, Bind = samples > 1 ? 0x40u : 0x48 };
            Check(((delegate* unmanaged<nint, TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &p)); l.Texture = p;
            var t = stackalloc uint[] { 40, samples > 1 ? 5u : 3, 0, 0, 0, 0 };
            Check(((delegate* unmanaged<nint, nint, void*, nint*, int>)At(_device, 10))(_device, l.Texture, t, &p)); l.Target = p;
            if (samples > 1) return l;
            var v = stackalloc uint[] { 41, 4, 0, 1, 0, 0 };
            Check(((delegate* unmanaged<nint, nint, void*, nint*, int>)At(_device, 7))(_device, l.Texture, v, &p)); l.View = p;
            return l;
        }
        catch { l.Free(); throw; }
    }

    private void FitPlanes(int width, int height, int samples)
    {
        if (_many is { } had && (had.Width, had.Height, _samples) == (width, height, samples)) return;
        _many?.Free(); _manyDepth?.Free(); (_many, _manyDepth) = (null, null);
        var l = new Layer { Width = width, Height = height };
        nint p;
        var d = new TextureDesc { Width = (uint)width, Height = (uint)height, Mips = 1, Array = 1, Format = Wide, Samples = (uint)samples, Bind = 0x28 };
        Check(((delegate* unmanaged<nint, TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &p)); l.Texture = p;
        _many = l;
        Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, l.Texture, 0, &p)); l.View = p;
        Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 9))(_device, l.Texture, 0, &p)); l.Target = p;
        _manyDepth = Depth(width, height, samples);
        _samples = samples;
    }

    // ---- Models ----

    private int _loaded; // For this picture. More than a few at once would hold it up.
    private Model? Take(int frame, bool fine)
    {
        frame = Math.Clamp(frame, 0, Airframe.Every.Count - 1);
        var key = (frame, fine);
        if (!_models.TryGetValue(key, out var m))
        {
            if (Patient) _meshes[key] = PlaneMesh.Of(Airframe.Every[frame], fine ? 1 : 0.34f);
            else if (_meshes.TryAdd(key, null)) Task.Run(() => _meshes[key] = PlaneMesh.Of(Airframe.Every[frame], fine ? 1 : 0.34f));
            // Until the fine one is there the light one does.
            if (_meshes[key] is not { } made || !Patient && _loaded >= 2) return fine ? Take(frame, false) : null;
            _loaded++;
            _models[key] = m = Load(made, Airframe.Every[frame]);
            _meshes.TryRemove(key, out _);
            // Only some fine ones stay.
            if (fine && _models.Where(x => x.Key.Item2 && !x.Value.Inside).ToList() is { Count: > 6 } many) { var old = many.MinBy(x => x.Value == m ? long.MaxValue : x.Value.Used); old.Value.Free(); _models.Remove(old.Key); }
        }
        m.Used = ++_drawn;
        return m;
    }

    private const int Cabins = 10000;
    /// <summary>The cockpit of that type, as soon as it is made.</summary>
    private Model? TakeCabin(int frame)
    {
        var key = (Cabins + frame, true);
        if (!_models.TryGetValue(key, out var m))
        {
            if (Patient) _meshes[key] = CabinMesh.Of(Airframe.Every[frame]);
            else if (_meshes.TryAdd(key, null)) Task.Run(() => _meshes[key] = CabinMesh.Of(Airframe.Every[frame]));
            if (_meshes[key] is not { } made) return null;
            _models[key] = m = Load(made, Airframe.Every[frame]);
            (m.Inside, m.Around) = (true, 3.0f);
            _meshes.TryRemove(key, out _);
            if (_models.Where(x => x.Value.Inside && x.Value != m).ToList() is { Count: > 1 } many) { var old = many.MinBy(x => x.Value.Used); old.Value.Free(); _models.Remove(old.Key); }
        }
        m.Used = ++_drawn;
        return m;
    }

    private Task<nint>? _cabinComes;
    /// <summary>
    /// The program that draws cockpits. The card's driver takes up to two seconds to get it ready the first time, and the picture stood still meanwhile. So it is made
    /// beside the drawing, as soon as an aircraft is in focus.
    /// </summary>
    private bool CabinReady()
    {
        if (_cabin != 0) return true;
        if (Patient) { _cabin = Program("Cabin", "ps_5_0"); return true; }
        _cabinComes ??= Task.Run(() => Program("Cabin", "ps_5_0"));
        if (!_cabinComes.IsCompleted) return false;
        (_cabin, _cabinComes) = (_cabinComes.GetAwaiter().GetResult(), null);
        return true;
    }

    private Model? _warm; // This cockpit is ready.

    private Model Load(PlaneMesh made, Airframe a)
    {
        var m = new Model { Count = made.Corners.Length, Solid = made.Solid, All = made.Triangles.Length, Around = (float)Math.Max(a.Length, Math.Max(a.Span, a.Power == Power.Rotor ? a.Length : 0)) * 0.56f };
        nint Fill<T>(T[] what, uint bind, uint misc, uint stride) where T : unmanaged
        {
            nint p;
            fixed (T* bytes = what)
            {
                var f = new Filling { Data = (nint)bytes };
                var d = new BufferDesc { Size = (uint)(what.Length * sizeof(T)), Bind = bind, Misc = misc, Stride = stride };
                Check(((delegate* unmanaged<nint, BufferDesc*, Filling*, nint*, int>)At(_device, 3))(_device, &d, &f, &p));
            }
            return p;
        }
        nint q;
        try
        {
            m.Corners = Fill(made.Corners, 8, 0x40, (uint)sizeof(Corner));
            Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, m.Corners, 0, &q)); m.CornersView = q;
            m.Triangles = Fill(made.Triangles, 2, 0, 0);
            m.Open = Fill(new Vector2[m.Count], 0x88, 0x40, 8);
            Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, m.Open, 0, &q)); m.OpenView = q;
            Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 8))(_device, m.Open, 0, &q)); m.OpenWrite = q;
            m.Frame = Fill(made.Numbers, 4, 0, 0);
            return m;
        }
        catch { m.Free(); throw; }
    }

    private void Say(in Craft craft) { fixed (Craft* p = &craft) ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(_context, 48))(_context, _craft, 0, 0, p, 0, 0); }

    /// <summary>The model is what the next triangles come from.</summary>
    private void Use(Model m)
    {
        var c = _context;
        var views = stackalloc nint[] { m.CornersView, m.OpenView };
        nint frame = m.Frame;
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 25))(c, 10, 2, views);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 7))(c, 5, 1, &frame);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 16))(c, 5, 1, &frame);
        ((delegate* unmanaged<nint, nint, uint, uint, void>)At(c, 19))(c, m.Triangles, 42, 0);
    }
    private void Triangles(int from, int count) => ((delegate* unmanaged<nint, uint, uint, int, void>)At(_context, 12))(_context, (uint)count, (uint)from, 0);

    /// <summary>Its depth as seen from where the light comes from.</summary>
    private void Shadow(Model m, Layer into, Vector3 to)
    {
        var c = _context;
        nint none = 0;
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 12, 1, &none);
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 0, null, into.Target);
        ((delegate* unmanaged<nint, nint, uint, float, byte, void>)At(c, 53))(c, into.Target, 1, 0, 0);
        var port = stackalloc float[] { 0, 0, into.Width, into.Height, 0, 1 };
        ((delegate* unmanaged<nint, uint, float*, void>)At(c, 44))(c, 1, port);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _shade, 0, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, m.Inside ? _cut : 0, 0, 0);
        ((delegate* unmanaged<nint, nint, uint, void>)At(c, 36))(c, _depthOn, 0);
        Say(new() { Key = new(to, 0), How = new(0, 1, m.Around, 0) });
        Use(m);
        Triangles(0, m.Solid);
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 0, null, 0);
    }

    /// <summary>Learns for some more directions which parts of it see the sky there. It takes some pictures until all are known.</summary>
    private void Learn(Model m, int most)
    {
        var c = _context;
        var read = stackalloc nint[] { m.CornersView, 0, _sky!.View };
        var nothing = stackalloc nint[] { 0, 0, 0 };
        for (; most > 0 && m.Known < Directions; most--, m.Known++)
        {
            // Evenly over a ball. They come in an order that is fair from the start.
            var i = m.Known * 23 % Directions;
            var y = 1 - (i + 0.5f) * 2 / Directions; var r = MathF.Sqrt(1 - y * y); var (s, k) = MathF.SinCos(i * 2.399963f);
            var to = new Vector3(r * k, y, r * s);
            Shadow(m, _sky!, to);
            nint none = 0, write = m.OpenWrite, craft = _craft, frame = m.Frame;
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 25))(c, 11, 1, &none);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 67))(c, 10, 3, read);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 71))(c, 4, 1, &craft);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 71))(c, 5, 1, &frame);
            ((delegate* unmanaged<nint, uint, uint, nint*, uint*, void>)At(c, 68))(c, 0, 1, &write, null);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 69))(c, _skylight, 0, 0);
            ((delegate* unmanaged<nint, uint, uint, uint, void>)At(c, 41))(c, (uint)(m.Count + 63) / 64, 1, 1);
            ((delegate* unmanaged<nint, uint, uint, nint*, uint*, void>)At(c, 68))(c, 0, 1, &none, null);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 67))(c, 10, 3, nothing);
        }
    }

    // ---- What is painted on them ----

    private Layer? _tails, _tail, _words;
    private PlaneSkins.Skin? _worn;
    /// <summary>What is written on the one in focus, such as N123AB.</summary>
    public string? Number { get; set; }
    /// <summary>What the screens in its cockpit say: knots, feet, feet a minute, and the time of day in seconds.</summary>
    public Vector4 Dials { get; set; }
    private Layer? _glyphs;

    /// <summary>Several pictures of the same size, with smaller copies. They are blue, green, red and one more, as on a screen.</summary>
    private Layer Pictures(IReadOnlyList<byte[]> all, int width, int height, uint format, int each)
    {
        var l = Room(all.Count, width, height, format);
        for (var i = 0; i < all.Count; i++) Put(l, i, all[i], each, 0, height);
        Smaller(l);
        return l;
    }

    /// <summary>Lines of one of those pictures, from one to before another.</summary>
    private void Put(Layer l, int which, byte[] all, int each, int from, int to)
    {
        var mips = 1 + (int)Math.Log2(Math.Max(l.Width, l.Height));
        var box = stackalloc uint[] { 0, (uint)from, 0, (uint)l.Width, (uint)to, 1 };
        fixed (byte* bytes = all) ((delegate* unmanaged<nint, nint, uint, void*, void*, uint, uint, void>)At(_context, 48))(_context, l.Texture, (uint)(which * mips), box, bytes + from * l.Width * each, (uint)(l.Width * each), 0);
    }
    /// <summary>Makes the smaller copies.</summary>
    private void Smaller(Layer l) => ((delegate* unmanaged<nint, nint, void>)At(_context, 54))(_context, l.View);

    private Layer Room(int count, int width, int height, uint format)
    {
        var l = new Layer { Width = width, Height = height };
        nint p;
        try
        {
            var mips = 1 + (int)Math.Log2(Math.Max(width, height));
            var d = new TextureDesc { Width = (uint)width, Height = (uint)height, Mips = (uint)mips, Array = (uint)count, Format = format, Samples = 1, Bind = 0x28, Misc = 1 };
            Check(((delegate* unmanaged<nint, TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &p)); l.Texture = p;
            Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, l.Texture, 0, &p)); l.View = p;
            return l;
        }
        catch { l.Free(); throw; }
    }

    private PlaneSkins.Skin? _coming; // Its large pictures are on their way to the card, up to this line.
    private int _line;

    /// <summary>
    /// Whether the large pictures are of this one. They are 17 million bytes. All of them at once held up a picture for some 20 ms on a fast card, just when the
    /// camera begins to fly to the next aircraft, so they go there in parts.
    /// </summary>
    private bool Wear(int livery)
    {
        if (_worn is { } w && (w.Livery, w.Number) == (livery, Number)) return true;
        if (PlaneSkins.Of(livery, Number, Patient) is not { } skin) return false;
        if (skin != _coming) (_coming, _line, _worn) = (skin, 0, null);
        _words ??= Room(1, PlaneSkins.WordsWidth, PlaneSkins.WordsHeight, 61);
        if (skin.Tail is not null) _tail ??= Room(1, PlaneSkins.LargeWidth, PlaneSkins.LargeHeight, 91);
        do
        {
            if (skin.Tail is { } t && _line < _tail!.Height)
            {
                var to = Math.Min(_tail.Height, _line + 64);
                Put(_tail, 0, t, 4, _line, to);
                _line = to;
                if (to == _tail.Height) Smaller(_tail);
                continue;
            }
            Put(_words, 0, skin.Words, 1, 0, _words.Height);
            Smaller(_words);
            (_worn, _coming) = (skin, null);
            return true;
        }
        while (Patient);
        return false;
    }

    // ---- Drawing ----

    private static readonly Vector4 NoWhere = new(0, 0, 0, 1);

    /// <summary>Where its nose, its back and its right wing point.</summary>
    public static (Vector3 X, Vector3 Y, Vector3 Z) Axes(float heading, float climb, float bank)
    {
        var (sh, ch) = MathF.SinCos(heading); var (sp, cp) = MathF.SinCos(climb); var (sr, cr) = MathF.SinCos(bank);
        var x = new Vector3(sh * cp, sp, ch * cp); var z = new Vector3(ch, 0, -sh); var y = Vector3.Normalize(Vector3.UnitY - x * sp);
        return (x, y * cr + z * sr, z * cr - y * sr);
    }

    private void DrawPlanes(Layer scene, nint paints, Layer names, in ThemeMoment now, ReadOnlySpan<Vector4> things)
    {
        ReadyPlanes(); _loaded = 0;
        var c = _context;
        static Vector3 Three(Vector4 v) => new(v.X, v.Y, v.Z);
        var (eye, ahead) = (Three(now.Eye), Three(now.Ahead));
        // The light of the sun or of the moon, and always a little from the front, or all of them would be shadows. See lamp() in planes.hlsl.
        var sun = now.Sun.W > -8 ? Vector3.Normalize(Three(now.Sun) + new Vector3(0, 0.03f, 0)) : Vector3.Normalize(new(now.Moon.X, Math.Max(now.Moon.Y, 0.12f), now.Moon.Z));
        var key = Vector3.Normalize(sun + new Vector3(0, 0.22f, 0) - ahead * 0.38f);

        var all = new List<(Craft Craft, Model Model, float Far)>();
        var lines = new List<int>();
        (Craft Craft, Model Model)? cabin = null;
        var warms = false;
        Model? shaded = null;
        for (var i = 0; i < things.Length / Each; i++)
        {
            var (where, way, look, more) = (things[i * Each], things[i * Each + 1], things[i * Each + 2], things[i * Each + 3]);
            if (more.W > 0.5f) { lines.Add(i); continue; }
            var v = Three(where) - eye; var far = v.Length(); var size = where.W;
            if (Vector3.Dot(v, ahead) < -size * 1.6f || more.Y <= 0.002f) continue;
            var big = size * now.Eye.W / Math.Max(far, size * 0.5f); // Half of it, in parts of the height of the picture.
            var focus = look.Y > 0.5f;
            if (Take((int)(way.W + 0.5f), focus || big > 0.16f) is not { } m) continue;
            var (x, y, z) = Axes(way.X, way.Y, way.Z);
            var worn = focus && Wear((int)(look.X + 0.5f));
            // Close to its cockpit, and in it, both the room and what is to be seen of the aircraft from there are drawn from the seat. Look.Z is how clear its windows are.
            // The room is made as soon as somebody flies along with it, so that it is there when they get in.
            Vector4 seat = default;
            var open = look.Z > 0 ? Math.Max(look.Z, 0.001f) : 0;
            if ((focus && !Patient && now.Time.W > 0.5f || open > 0) && CabinReady() && TakeCabin((int)(way.W + 0.5f)) is { } room)
            {
                if (open > 0)
                {
                    var a = Airframe.Every[(int)(way.W + 0.5f)]; var scale = size / ((float)a.Length / 2); var o = CabinMesh.Seat(a);
                    var from = new Vector3(Vector3.Dot(-v, x), Vector3.Dot(-v, y), Vector3.Dot(-v, z)) / scale;
                    // Places in the world are not exact enough for a room, so in the seat it is that of the seat.
                    from = Vector3.Lerp(o, from, Math.Clamp((Vector3.Distance(from, o) - 0.002f) / 0.03f, 0, 1));
                    seat = new(from, 1);
                    // The numbers on its screens run up while these wake.
                    var up = Math.Clamp(look.W * 1.15f, 0, 1); up = 1 - (1 - up) * (1 - up) * (1 - up);
                    cabin = (new() { At = new(Three(where), scale), X = new(x, more.Y), Y = new(y, look.X), Z = new(z, more.Z), Key = new(Vector3.Dot(key, x), Vector3.Dot(key, y), Vector3.Dot(key, z), 0), How = new(0, 1, room.Around, 0), Seat = seat, Dials = new(way.Y, way.Z, way.X, Dials.X * up), Dials1 = new(Dials.Y * up, Dials.Z, Dials.W, look.W) }, room);
                }
                else if (_warm != room) { if (room.Known < Directions) Learn(room, 2); else { _warm = room; warms = true; } }
            }
            all.Add((new()
            {
                Seat = seat, Dials1 = new(0, 0, 0, seat.W > 0 ? open : 0),
                At = new(Three(where), size / ((float)Airframe.Every[Math.Clamp((int)(way.W + 0.5f), 0, Airframe.Every.Count - 1)].Length / 2)), X = new(x, more.Y), Y = new(y, look.X), Z = new(z, more.Z),
                Key = new(Vector3.Dot(key, x), Vector3.Dot(key, y), Vector3.Dot(key, z), 0), How = new(worn ? 1 : 0, 0, m.Around, worn && _worn!.Tail is not null ? 1 : 0),
            }, m, far));
        }
        if (all.Count == 0 && lines.Count == 0) return;
        all.Sort((a, b) => a.Far.CompareTo(b.Far));

        nint craft = _craft;
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 7))(c, 4, 1, &craft);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 16))(c, 4, 1, &craft);
        ((delegate* unmanaged<nint, nint, void>)At(c, 43))(c, _free);
        foreach (var (_, m, _) in all) if (m.Known < Directions) { Learn(m, Patient ? Directions : 4); if (!Patient) break; }
        if (cabin is { } r) { if (r.Model.Known < Directions) Learn(r.Model, Patient ? Directions : 8); Shadow(r.Model, _shadowIn!, Three(r.Craft.Key)); }
        // The nearest one casts shadows on itself, when it is large enough to see that.
        if (all.Count > 0 && all[0] is var first && first.Craft.At.W * first.Model.Around * now.Eye.W / first.Far > 0.05f)
        {
            Shadow(first.Model, _shadow!, Three(first.Craft.Key));
            var one = first.Craft; one.How.Y = 1; all[0] = (one, first.Model, first.Far);
            shaded = first.Model;
        }
        Mark("shadow");
        FitPlanes(scene.Width, scene.Height, scene.Height > 1700 ? 2 : 4);
        nint target = _many!.Target;
        var clear = Vector4.Zero;
        ((delegate* unmanaged<nint, nint, float*, void>)At(c, 50))(c, target, (float*)&clear);
        ((delegate* unmanaged<nint, nint, uint, float, byte, void>)At(c, 53))(c, _manyDepth!.Target, 1, 0, 0);
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 1, &target, _manyDepth.Target);
        var port = stackalloc float[] { 0, 0, scene.Width, scene.Height, 0, 1 };
        ((delegate* unmanaged<nint, uint, float*, void>)At(c, 44))(c, 1, port);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 16))(c, 3, 1, &paints);
        var views = stackalloc nint[] { names.View, 0, 0, shaded is null ? 0 : _shadow!.View, _tail?.View ?? 0, _words?.View ?? 0, 0, _tails!.View };
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 9, 8, views);
        ((delegate* unmanaged<nint, nint, float*, uint, void>)At(c, 35))(c, 0, null, uint.MaxValue);
        ((delegate* unmanaged<nint, nint, uint, void>)At(c, 36))(c, _depthOn, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _body, 0, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _paint, 0, 0);
        if (warms)
        {
            // Once ahead of time, for what the driver only does when something is really drawn. Nothing of it stays.
            Room(new() { At = new(eye + ahead, 0.01f), X = new(1, 0, 0, 1), Y = new(0, 1, 0, 0), Z = new(0, 0, 1, 0), Key = new(0, 1, 0, 0), How = new(0, 1, 3, 0), Seat = new(-3, 0, 0, 1) }, _warm!);
            ((delegate* unmanaged<nint, nint, float*, void>)At(c, 50))(c, target, (float*)&clear);
            ((delegate* unmanaged<nint, nint, uint, float, byte, void>)At(c, 53))(c, _manyDepth!.Target, 1, 0, 0);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _paint, 0, 0);
        }
        // What the clouds hide in part lets through what is behind it.
        foreach (var (one, m, _) in all) if (one.Seat.W == 0) { Say(one); Use(m); Triangles(0, m.Solid); }
        if (cabin is { } inside)
        {
            Room(inside.Craft, inside.Model);
            // The aircraft around it goes over that, as its windows are clear.
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _paint, 0, 0);
            ((delegate* unmanaged<nint, nint, float*, uint, void>)At(c, 35))(c, _blend, null, uint.MaxValue);
            foreach (var (one, m, _) in all) if (one.Seat.W > 0) { Say(one); Use(m); Triangles(0, m.Solid); }
        }
        void Room(in Craft craft, Model m)
        {
            _glyphs ??= Pictures([PlaneSkins.Glyphs], PlaneSkins.GlyphsWidth, PlaneSkins.GlyphsHeight, 61, 1);
            nint glyphs = _glyphs.View;
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 17, 1, &glyphs);
            nint dim = _shadowIn!.View, back = shaded is null ? 0 : _shadow!.View;
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 12, 1, &dim);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _cabin, 0, 0);
            Say(craft); Use(m); Triangles(0, m.Solid);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 12, 1, &back);
        }
        // Then what is not solid.
        ((delegate* unmanaged<nint, nint, uint, void>)At(c, 36))(c, _depthLook, 0);
        ((delegate* unmanaged<nint, nint, float*, uint, void>)At(c, 35))(c, _blend, null, uint.MaxValue);
        if (lines.Count > 0)
        {
            var packed = stackalloc Vector4[MostThings * Each];
            for (var i = 0; i < lines.Count; i++) things.Slice(lines[i] * Each, Each).CopyTo(new(packed + i * Each, Each));
            ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, _things, 0, 0, packed, 0, 0);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _thingVertex, 0, 0);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _thingPixel, 0, 0);
            ((delegate* unmanaged<nint, uint, uint, uint, uint, void>)At(c, 21))(c, 6, (uint)lines.Count, 0, 0);
        }
        for (var i = all.Count - 1; i >= 0; i--)
        {
            var (one, m, _) = all[i];
            Say(one); Use(m);
            if (m.All > m.Solid)
            {
                ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _body, 0, 0);
                ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _paint, 0, 0);
                Triangles(m.Solid, m.All - m.Solid);
            }
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _lampAt, 0, 0);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _lampLook, 0, 0);
            ((delegate* unmanaged<nint, uint, uint, uint, uint, void>)At(c, 21))(c, 6, 9, 0, 0);
        }
        Settle();
        // All of it goes over the picture.
        nint into = scene.Target;
        Over(into, _gather, _blend);
    }

    /// <summary>Everything as the other steps expect it.</summary>
    private void Settle()
    {
        var c = _context;
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 0, null, 0);
        ((delegate* unmanaged<nint, nint, void>)At(c, 43))(c, 0);
        ((delegate* unmanaged<nint, nint, uint, void>)At(c, 36))(c, 0, 0);
        var none = stackalloc nint[] { 0, 0, 0, 0, 0, 0, 0, 0 };
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 9, 8, none);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 25))(c, 10, 2, none);
    }

    private void Over(nint target, nint program, nint blend)
    {
        var c = _context;
        nint view = _many!.View, none = 0;
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 1, &target, 0);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 15, 1, &view);
        ((delegate* unmanaged<nint, nint, float*, uint, void>)At(c, 35))(c, blend, null, uint.MaxValue);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _vertex, 0, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, program, 0, 0);
        ((delegate* unmanaged<nint, uint, uint, void>)At(c, 13))(c, 3, 0);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 15, 1, &none);
    }

    // ---- One aircraft as a picture of its own ----

    private nint _cardPaints;
    private Layer? _cardNames;

    /// <summary>An aircraft from its side or from anywhere, on nothing. The bytes are blue, green, red and how solid, already multiplied.</summary>
    /// <param name="frame">Its <see cref="Airframe.Number"/>.</param>
    /// <param name="turn">Where one looks from: 0 is its nose, and a quarter of a turn (in radians) is its right side.</param>
    /// <param name="wide">Half of what is to be seen, where 1 is half of its length.</param>
    public byte[] Portrait(int frame, int livery, int width, int height, float turn, float up, float wide, float middle)
    {
        var c = _context;
        Patient = true;
        ReadyPlanes();
        if (_card == 0) _card = Program("Card", "ps_5_0");
        if (_cardNames is null) (_cardPaints, _cardNames) = TakePaints();
        Fit(width, height);
        var m = Take(frame, true)!;
        const float far = 14;
        var (sa, ca) = MathF.SinCos(turn); var (sb, cb) = MathF.SinCos(up);
        var back = new Vector3(sa * cb, sb, ca * cb);
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, -back)); var above = Vector3.Cross(-back, right);
        var now = new ThemeMoment { Size = new(width, height, 1f / width, 1f / height), Eye = new(back * far + above * middle, (float)width / height / 2 * far / wide), Ahead = new(-back, 0), Time = new(0.4f, 12, 0, 1), Sun = new(0, 1, 0, 40) };
        ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, _moment, 0, 0, &now, 0, 0);
        var key = Vector3.Normalize(back * 0.55f + right * 0.38f + Vector3.UnitY);
        ((delegate* unmanaged<nint, uint, void>)At(c, 24))(c, 4);
        nint craft = _craft, moment = _moment, noise = _noiseView;
        foreach (var slot in new[] { 7, 16 }) { ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, slot))(c, 0, 1, &moment); ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, slot))(c, 4, 1, &craft); }
        ((delegate* unmanaged<nint, nint, void>)At(c, 43))(c, _free);
        Learn(m, Directions);
        var to = new Vector3(key.Z, key.Y, key.X); // Its nose points to the north here.
        Shadow(m, _shadow!, to);
        FitPlanes(width, height, 4);
        nint target = _many!.Target, paints = _cardPaints;
        var clear = Vector4.Zero;
        ((delegate* unmanaged<nint, nint, float*, void>)At(c, 50))(c, target, (float*)&clear);
        ((delegate* unmanaged<nint, nint, uint, float, byte, void>)At(c, 53))(c, _manyDepth!.Target, 1, 0, 0);
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 1, &target, _manyDepth.Target);
        var port = stackalloc float[] { 0, 0, width, height, 0, 1 };
        ((delegate* unmanaged<nint, uint, float*, void>)At(c, 44))(c, 1, port);
        var samplers = stackalloc nint[] { _wrap, _clamp };
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 10))(c, 0, 2, samplers);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 16))(c, 3, 1, &paints);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 0, 1, &noise);
        var views = stackalloc nint[] { _cardNames.View, 0, 0, _shadow!.View, 0, 0, 0, _tails!.View };
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 9, 8, views);
        ((delegate* unmanaged<nint, nint, float*, uint, void>)At(c, 35))(c, 0, null, uint.MaxValue);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _body, 0, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _paint, 0, 0);
        Say(new() { At = new(0, 0, 0, 2 / (float)Airframe.Every[frame].Length), X = new(0, 0, 1, 1), Y = new(0, 1, 0, livery), Z = new(1, 0, 0, 0.3f), Key = new(to, 1), How = new(0, 1, m.Around, 0) });
        Use(m);
        Triangles(0, m.Solid);
        ((delegate* unmanaged<nint, nint, uint, void>)At(c, 36))(c, _depthLook, 0);
        ((delegate* unmanaged<nint, nint, float*, uint, void>)At(c, 35))(c, _blend, null, uint.MaxValue);
        Triangles(m.Solid, m.All - m.Solid);
        Settle();
        Over(_target, _card, 0);
        return Read();
    }

    private void SlimPlanes() { _many?.Free(); _manyDepth?.Free(); (_many, _manyDepth) = (null, null); }

    private void FreePlanes()
    {
        if (_cabinComes is { } comes) { try { _cabin = comes.GetAwaiter().GetResult(); } catch (COMException) { } _cabinComes = null; } // It needs the device until it is done.
        foreach (var m in _models.Values) m.Free();
        _models.Clear(); _warm = null;
        foreach (var l in new[] { _shadow, _shadowIn, _sky, _many, _manyDepth, _cardNames, _tails, _tail, _words, _glyphs }) l?.Free();
        _shadow = _shadowIn = _sky = _many = _manyDepth = _cardNames = _tails = _tail = _words = _glyphs = null;
        (_worn, _coming) = (null, null);
        foreach (var p in new[] { _cabin, _cut, _body, _shade, _skylight, _paint, _lampAt, _lampLook, _gather, _card, _craft, _free, _depthOn, _depthLook, _cardPaints }) if (p != 0) Marshal.Release(p);
        _cabin = _cut = _body = _shade = _skylight = _paint = _lampAt = _lampLook = _gather = _card = _craft = _free = _depthOn = _depthLook = _cardPaints = 0;
    }
}
