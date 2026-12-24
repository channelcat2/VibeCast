using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace VibeCast;

/// <summary>How much of a character is seen.</summary>
public enum AvatarFrame { /// <summary>All of it, in its chair.</summary>
    Whole, /// <summary>Nearer, without the foot of its chair, for one that plays.</summary>
    Bust, /// <summary>Little more than its head.</summary>
    Head }

/// <summary>A character and the piece of the picture it goes to, in pixels.</summary>
/// <param name="Turn">From where it is seen, in radians: more than 0 from its left, so that it looks to the left of the picture.</param>
/// <param name="Glow">How bright the screen is that it looks at, from 0 to 1.</param>
/// <param name="Behind">In which row it is, from 0 to 3, where pieces lie over each other. Those with less are in front.</param>
public readonly record struct AvatarShot(Avatar Who, int X, int Y, int W, int H, AvatarFrame Frame = AvatarFrame.Whole, float Turn = 0, float Glow = 0, int Behind = 0)
{
    /// <summary>How far around its piece it may be seen, in pixels, such as with a gun in its hand. Without this as far as it needs. Since version 24.</summary>
    public int? Around { get; init; }
}

/// <summary>A small picture to lie over the characters, 4 bytes for each pixel, with colours already multiplied by how solid they are.</summary>
internal sealed record AvatarTag(byte[] Pixels, int W, int H);

/// <summary>
/// Draws characters into a picture of its own with somebody's Direct3D 11 device, clear where nobody is, and with colours already multiplied by
/// how solid they are. For the thread that owns the context. What is set on the context is cleared. Since version 16.
/// </summary>
public sealed unsafe class AvatarPainter : IDisposable
{
    private const int Samples = 4;
    private nint _device, _context, _vertex, _pixel, _layout, _scene, _piece, _raster, _colour, _colourTarget, _depth, _depthTarget, _flat, _view, _stage;
    private nint _across, _before, _front, _less, _flatTarget, _name, _over, _spot;
    private int _width, _height, _samples = Samples;
    private readonly Dictionary<AvatarMesh, (nint Points, nint Order, int Count)> _meshes = [];

    /// <summary>The last picture, as an ID3D11ShaderResourceView. It belongs to this, and is another one after the size has changed.</summary>
    public nint Picture => _view;

    /// <param name="device">An ID3D11Device.</param>
    /// <param name="context">Its ID3D11DeviceContext.</param>
    public AvatarPainter(nint device, nint context)
    {
        (_device, _context) = (device, context);
        Marshal.AddRef(device);
        Marshal.AddRef(context);
        try { Open(); } catch { Dispose(); throw; }
    }

    /// <summary>Makes a character ready away from the interface, which takes a moment the first time in each run.</summary>
    public static Task Warm(string id, AvatarPad? pad = null) => Task.Run(() => { if (id.Split(':')[0] is var who && AvatarCast.Knows(who)) AvatarCast.Of(who); AvatarCloset.Make(VibeCast.Core.Wardrobe.Clothes(id)); _ = AvatarCast.Props.Value; _ = AvatarCast.Gun.Value; _ = AvatarCast.Laser.Value; _ = (pad ?? AvatarPad.Plain).Parts; });

    /// <summary>It can be drawn right away.</summary>
    public static bool Made(Avatar a) => AvatarCast.Ready(a.Id) && a.DressReady && AvatarCast.Props.IsValueCreated && AvatarCast.Gun.IsValueCreated && AvatarCast.Laser.IsValueCreated && (a.Pad ?? AvatarPad.Plain).Ready;

    private readonly HashSet<string> _asked = [];
    private bool Ready(Avatar a)
    {
        var pad = a.Pad ?? AvatarPad.Plain;
        if (Made(a)) return true;
        if (_asked.Add($"{a.Id} {pad.GetHashCode()}")) _ = Warm(a.Id, pad);
        return false;
    }

    /// <summary>Draws them all as they are at this moment, in seconds of any clock. False when some are not made yet, which comes by itself.</summary>
    public bool Draw(IReadOnlyList<AvatarShot> shots, int width, int height, double now)
    {
        Fit(width, height);
        var c = _context;
        nint target = _colourTarget;
        var clear = stackalloc float[4];
        ((delegate* unmanaged<nint, nint, float*, void>)At(c, 50))(c, _colourTarget, clear);
        ((delegate* unmanaged<nint, nint, uint, float, byte, void>)At(c, 53))(c, _depthTarget, 1, 1, 0);
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 1, &target, _depthTarget);
        ((delegate* unmanaged<nint, nint, void>)At(c, 17))(c, _layout);
        ((delegate* unmanaged<nint, uint, void>)At(c, 24))(c, 4);
        ((delegate* unmanaged<nint, nint, void>)At(c, 43))(c, _raster);
        ((delegate* unmanaged<nint, nint, uint, void>)At(c, 36))(c, 0, 0);
        ((delegate* unmanaged<nint, nint, float*, uint, void>)At(c, 35))(c, 0, null, uint.MaxValue);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _vertex, 0, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _pixel, 0, 0);
        var both = stackalloc nint[2] { _scene, _piece };
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 7))(c, 0, 2, both);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 16))(c, 0, 2, both);
        var all = true;
        foreach (var s in shots)
        {
            if (s.W < 4 || s.H < 4) continue;
            if (!Ready(s.Who)) { all = false; continue; }
            lock (s.Who) { s.Who.Looked = s.Turn; s.Who.Step(now); One(s); }
        }
        ((delegate* unmanaged<nint, nint, uint, nint, uint, uint, void>)At(c, 57))(c, _flat, 0, _colour, 0, Bgra);
        ((delegate* unmanaged<nint, void>)At(c, 110))(c);
        return all;
    }

    /// <summary>How far from above they are looked at.</summary>
    internal const float Down = 0.20f;

    /// <summary>From where somebody is looked at.</summary>
    private static (Matrix4x4 View, Vector3 Eye) Camera(in AvatarShot s)
    {
        var body = AvatarCast.Of(s.Who.Id);
        var aspect = (float)s.W / s.H;
        var top = AvatarCast.NeckY + AvatarCast.HeadY + Math.Max(1.25f, Math.Max(body.Top, s.Who.Tall + 0.02f));
        var (low, high, wide) = s.Frame switch { AvatarFrame.Whole => (-0.62f, top + 0.10f, 2.6f), AvatarFrame.Bust => (-0.24f, top + 0.04f, 2.2f), _ => (0.62f, top + 0.05f, 2.1f) };
        var tall = Math.Max(high - low, wide / aspect);
        var middle = new Vector3(0, low + (high - low) / 2, 0.1f);
        const float angle = 0.34f, down = Down;
        var far = tall / 2 / MathF.Tan(angle / 2) + 0.4f;
        var eye = middle + new Vector3(MathF.Sin(s.Turn) * MathF.Cos(down), MathF.Sin(down), MathF.Cos(s.Turn) * MathF.Cos(down)) * far;
        var view = Matrix4x4.CreateLookAt(eye, middle, Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(angle, aspect, far - 3.5f, far + 3.5f);
        return (view, eye);
    }

    /// <summary>Where the end of its gun or laser pointer is in the picture, in pixels. For whoever has the lock on it.</summary>
    internal static Vector2 Muzzle(in AvatarShot s) => Seen(s, Vector3.Transform(s.Who.BarrelEnd, s.Who.Bones[Bone.Pad]));

    /// <summary>Which way its gun points in the picture, as an angle of the screen: more than 0 is down.</summary>
    internal static double Points(in AvatarShot s) { var way = Muzzle(s) - Seen(s, Vector3.Transform(s.Who.BarrelStart, s.Who.Bones[Bone.Pad])); return Math.Atan2(way.Y, way.X); }

    /// <summary>
    /// Where a cable leaves the controller in its hands, in pixels of the picture, and which way it goes from there, 1 long. Null while it holds none,
    /// such as with something else in its hands. As it was drawn last. Since version 27.
    /// </summary>
    public static (Vector2 At, Vector2 Way)? Cord(in AvatarShot s)
    {
        if (!Made(s.Who)) return null;
        lock (s.Who)
        {
            if (!s.Who.HoldsPad) return null;
            var (tail, pad) = ((s.Who.Pad ?? AvatarPad.Plain).Tail, s.Who.Bones[Bone.Pad]);
            var at = Seen(s, Vector3.Transform(new Vector3(tail, 0), pad));
            var way = Seen(s, Vector3.Transform(new Vector3(tail + new Vector2(0, 0.1f), 0), pad)) - at;
            return (at, way.LengthSquared() > 1e-6f ? Vector2.Normalize(way) : Vector2.UnitY);
        }
    }

    /// <summary>Where something beside it is in the picture, in pixels.</summary>
    internal static Vector2 Seen(in AvatarShot s, Vector3 at)
    {
        var p = Vector4.Transform(new Vector4(at, 1), Camera(s).View);
        return new(s.X + (p.X / p.W + 1) / 2 * s.W, s.Y + (1 - p.Y / p.W) / 2 * s.H);
    }

    private void One(in AvatarShot s)
    {
        var (who, c) = (s.Who, _context);
        var body = AvatarCast.Of(who.Id);
        var face = body.Face;
        var head = who.Bones[Bone.Head];

        var (view, eye) = Camera(s);
        // What sticks out of its piece of the picture is there too: a larger piece around the same middle, and all in it as large as before.
        var around = s.Around ?? (who.HasGun || who.Thing is not null || who.Poking ? Math.Max(s.W, s.H) / 2 : 0);
        view *= Matrix4x4.CreateScale(s.W / (float)(s.W + 2 * around), s.H / (float)(s.H + 2 * around), 1);
        var n = new Scene { View = view, Eye = new(eye, (float)(Environment.TickCount64 % 100_000 / 1000.0)) };
        var at = new Vector3(who.Screen.X * 0.9f, 0.25f + who.Screen.Y * 0.5f, 1);
        // The light of a film is never still.
        var t = Environment.TickCount64 % 1_000_000 / 1000.0;
        var flicker = 0.72f + 0.16f * (float)(Math.Sin(t * 1.7) * Math.Sin(t * 0.61)) + 0.12f * (float)Math.Sin(t * 0.23);
        n.Lamp = new(at, s.Glow * flicker);
        n.LampColour = new(0.42f + 0.12f * (float)Math.Sin(t * 0.37), 0.62f, 1.0f - 0.10f * (float)Math.Sin(t * 0.37), 0);
        n.HeadAt = new(Vector3.Transform(Vector3.Zero, head), 0.72f);
        (n.Eyes, n.Gaze, n.Brows, n.Mouth) = (who.Face.Eyes, who.Face.Gaze, who.Face.Brows, who.Face.Mouth);
        n.FaceEyes = new(face.EyeX, face.EyeY, face.EyeW, face.EyeH);
        n.FaceMouth = new(face.MouthY, face.MouthW, face.CheekX, face.CheekY);
        n.InkEyes = new(Linear(face.Ink), (int)face.Eyes switch { 0 => 0, 1 => 1, 2 => 2, 3 => 3, _ => 4 });
        n.IrisMouth = new(Linear(face.Iris), (int)face.Mouth switch { 0 => 0, 1 => 1, 2 => 2, _ => 3 });
        var b = (Vector4*)n.Bones;
        for (var i = 0; i < Bone.Count; i++)
        {
            var m = who.Bones[i];
            (b[i * 3], b[i * 3 + 1], b[i * 3 + 2]) = (new(m.M11, m.M21, m.M31, m.M41), new(m.M12, m.M22, m.M32, m.M42), new(m.M13, m.M23, m.M33, m.M43));
        }
        ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, _scene, 0, 0, &n, 0, 0);
        var port = stackalloc float[] { s.X - around, s.Y - around, s.W + 2 * around, s.H + 2 * around, Math.Clamp(s.Behind, 0, 3) / 4f, (Math.Clamp(s.Behind, 0, 3) + 1) / 4f };
        ((delegate* unmanaged<nint, uint, float*, void>)At(c, 44))(c, 1, port);

        var tone = Faces.Tone(who.Colour);
        var own = Linear((uint)(tone.R << 16 | tone.G << 8 | tone.B));
        who.Pieces(body, true, (p, glow) => Part(p, own, glow));
    }

    private void Part(AvatarPart p, Vector3 tone, float glow = 0)
    {
        var c = _context;
        if (!_meshes.TryGetValue(p.Mesh, out var m)) _meshes[p.Mesh] = m = Take(p.Mesh);
        var n = new Piece { Surface = new(p.Gloss, p.Face ? 1 : 0, Math.Max(p.Glow, glow), 1) };
        var coats = (Vector4*)n.Coats;
        for (var i = 0; i < 5; i++)
        {
            var colour = p.Coats[Math.Min(i, p.Coats.Length - 1)];
            coats[i] = new(colour switch { AvatarPart.Tone => tone, AvatarPart.ToneDark => tone * 0.42f, AvatarPart.ToneLight => Vector3.Lerp(tone, Vector3.One, 0.55f), _ => Linear(colour) }, 1);
        }
        ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, _piece, 0, 0, &n, 0, 0);
        var (points, stride, from) = (m.Points, (uint)AvatarPoint.Size, 0u);
        ((delegate* unmanaged<nint, uint, uint, nint*, uint*, uint*, void>)At(c, 18))(c, 0, 1, &points, &stride, &from);
        ((delegate* unmanaged<nint, nint, uint, uint, void>)At(c, 19))(c, m.Order, 42, 0);
        ((delegate* unmanaged<nint, uint, uint, int, void>)At(c, 12))(c, (uint)m.Count, 0, 0);
    }

    private (nint, nint, int) Take(AvatarMesh m)
    {
        nint points, order;
        fixed (void* p = m.Points) points = Buffer(p, m.Points.Length * AvatarPoint.Size, 1);
        fixed (void* p = m.Order) order = Buffer(p, m.Order.Length * 4, 2);
        return (points, order, m.Order.Length);
    }

    /// <summary>The last picture as bytes, for a page. Waits for the graphics card, so it is meant for a thread of its own.</summary>
    internal bool Read(byte[] into)
    {
        var c = _context;
        nint p;
        if (_stage == 0)
        {
            var d = new TextureDesc { Width = (uint)_width, Height = (uint)_height, Mips = 1, Array = 1, Format = Bgra, Samples = 1, Usage = 3, Cpu = 0x20000 };
            Check(((delegate* unmanaged<nint, TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &p)); _stage = p;
        }
        ((delegate* unmanaged<nint, nint, nint, void>)At(c, 47))(c, _stage, _flat);
        Mapped map;
        if (((delegate* unmanaged<nint, nint, uint, uint, uint, Mapped*, int>)At(c, 14))(c, _stage, 0, 1, 0, &map) < 0) return false;
        for (var y = 0; y < _height; y++) Marshal.Copy(map.Data + (nint)(y * map.Row), into, y * _width * 4, _width * 4);
        ((delegate* unmanaged<nint, nint, uint, void>)At(c, 15))(c, _stage, 0);
        return true;
    }

    private void Fit(int width, int height)
    {
        if (_width == width && _height == height && _flat != 0) return;
        (_width, _height) = (width, height);
        if (_flatTarget != 0) { Marshal.Release(_flatTarget); _flatTarget = 0; }
        Free(ref _colourTarget, ref _colour, ref _depthTarget, ref _depth, ref _view, ref _flat, ref _stage);
        nint p;
        var d = new TextureDesc { Width = (uint)width, Height = (uint)height, Mips = 1, Array = 1, Format = Bgra, Samples = (uint)_samples, Bind = 0x20 };
        Check(((delegate* unmanaged<nint, TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &p)); _colour = p;
        Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 9))(_device, _colour, 0, &p)); _colourTarget = p;
        (d.Format, d.Bind) = (40, 0x40); // 32 bits of depth.
        Check(((delegate* unmanaged<nint, TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &p)); _depth = p;
        Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 10))(_device, _depth, 0, &p)); _depthTarget = p;
        (d.Format, d.Bind, d.Samples) = (Bgra, 0x28, 1);
        Check(((delegate* unmanaged<nint, TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &p)); _flat = p;
        Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, _flat, 0, &p)); _view = p;
    }

    internal nint Flat => _flat;

    /// <summary>Takes away from the last picture what lies in front of it.</summary>
    /// <param name="shapes">The place and size in pixels, and the radius of the corners.</param>
    /// <param name="there">From 0 to 1, how far those are there already.</param>
    /// <param name="light">How bright the rest is, and how solid.</param>
    internal void Cut(IReadOnlyList<(float X, float Y, float W, float H, float Round)> shapes, float there, float light, float solid)
    {
        nint p;
        var c = _context;
        if (_before == 0)
        {
            var (across, before) = CutCodes.Value;
            if (_across == 0) fixed (byte* code = across) { Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 12))(_device, code, (nuint)across.Length, 0, &p)); _across = p; }
            fixed (byte* code = before) { Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 15))(_device, code, (nuint)before.Length, 0, &p)); _before = p; }
            _front = Buffer(null, sizeof(Front), 4);
            var less = new BlendDesc(); // What is there, less what the shader says, for the colour and for how solid it is.
            (less.On, less.From, less.To, less.How, less.FromSolid, less.ToSolid, less.HowSolid, less.Mask) = (1, 1, 4, 1, 1, 6, 1, 15);
            Check(((delegate* unmanaged<nint, BlendDesc*, nint*, int>)At(_device, 20))(_device, &less, &p)); _less = p;
        }
        if (_flatTarget == 0) { Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 9))(_device, _flat, 0, &p)); _flatTarget = p; }
        var n = new Front { Count = Math.Min(shapes.Count, 32), There = there, Light = light, Solid = solid };
        for (var i = 0; i < (int)n.Count; i++)
        {
            var s = shapes[i];
            (n.Shapes[i * 8], n.Shapes[i * 8 + 1], n.Shapes[i * 8 + 2], n.Shapes[i * 8 + 3]) = (s.X + s.W / 2, s.Y + s.H / 2, s.W / 2, s.H / 2);
            n.Shapes[i * 8 + 4] = Math.Min(s.Round, Math.Min(s.W, s.H) / 2);
        }
        ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, _front, 0, 0, &n, 0, 0);
        var (target, front) = (_flatTarget, _front);
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 1, &target, 0);
        var port = stackalloc float[] { 0, 0, _width, _height, 0, 1 };
        ((delegate* unmanaged<nint, uint, float*, void>)At(c, 44))(c, 1, port);
        ((delegate* unmanaged<nint, nint, void>)At(c, 17))(c, 0);
        ((delegate* unmanaged<nint, uint, void>)At(c, 24))(c, 4);
        ((delegate* unmanaged<nint, nint, void>)At(c, 43))(c, 0);
        ((delegate* unmanaged<nint, nint, float*, uint, void>)At(c, 35))(c, _less, null, uint.MaxValue);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _across, 0, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _before, 0, 0);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 16))(c, 2, 1, &front);
        ((delegate* unmanaged<nint, uint, uint, void>)At(c, 13))(c, 3, 0);
        target = 0;
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 1, &target, 0); // It is copied from next.
    }

    private readonly Dictionary<AvatarTag, nint> _tags = [];

    /// <summary>Lays small pictures over the last picture. Those that are not there any more are forgotten.</summary>
    internal void Lay(IReadOnlyList<(AvatarTag Tag, int X, int Y, float Solid)> tags)
    {
        nint p;
        var c = _context;
        foreach (var old in _tags.Keys.Where(t => tags.All(n => n.Tag != t)).ToList()) { Marshal.Release(_tags[old]); _tags.Remove(old); }
        if (tags.Count == 0) return;
        if (_name == 0)
        {
            var (across, name) = NameCodes.Value;
            if (_across == 0) fixed (byte* code = across) { Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 12))(_device, code, (nuint)across.Length, 0, &p)); _across = p; }
            var over = new BlendDesc();
            (over.On, over.From, over.To, over.How, over.FromSolid, over.ToSolid, over.HowSolid, over.Mask) = (1, 2, 6, 1, 2, 6, 1, 15);
            if (_over == 0) { Check(((delegate* unmanaged<nint, BlendDesc*, nint*, int>)At(_device, 20))(_device, &over, &p)); _over = p; }
            if (_spot == 0) _spot = Buffer(null, sizeof(Vector4), 4);
            fixed (byte* code = name) { Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 15))(_device, code, (nuint)name.Length, 0, &p)); _name = p; }
        }
        if (_flatTarget == 0) { Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 9))(_device, _flat, 0, &p)); _flatTarget = p; }
        var (target, spot) = (_flatTarget, _spot);
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 1, &target, 0);
        ((delegate* unmanaged<nint, nint, void>)At(c, 17))(c, 0);
        ((delegate* unmanaged<nint, uint, void>)At(c, 24))(c, 4);
        ((delegate* unmanaged<nint, nint, void>)At(c, 43))(c, 0);
        ((delegate* unmanaged<nint, nint, float*, uint, void>)At(c, 35))(c, _over, null, uint.MaxValue);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _across, 0, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _name, 0, 0);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 16))(c, 3, 1, &spot);
        var port = stackalloc float[6];
        foreach (var (tag, x, y, solid) in tags)
        {
            if (!_tags.TryGetValue(tag, out var view)) _tags[tag] = view = Take(tag);
            var at = new Vector4(x, y, solid, 0);
            ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, _spot, 0, 0, &at, 0, 0);
            (port[0], port[1], port[2], port[3], port[4], port[5]) = (x, y, tag.W, tag.H, 0, 1);
            ((delegate* unmanaged<nint, uint, float*, void>)At(c, 44))(c, 1, port);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 0, 1, &view);
            ((delegate* unmanaged<nint, uint, uint, void>)At(c, 13))(c, 3, 0);
        }
        target = 0;
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 0, 1, &target);
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 1, &target, 0); // It is copied from next.
    }

    private nint Take(AvatarTag t)
    {
        nint picture, view;
        var d = new TextureDesc { Width = (uint)t.W, Height = (uint)t.H, Mips = 1, Array = 1, Format = Bgra, Samples = 1, Usage = 1, Bind = 8 };
        fixed (byte* bytes = t.Pixels)
        {
            var f = new Filling { Data = (nint)bytes, Line = (uint)t.W * 4 };
            Check(((delegate* unmanaged<nint, TextureDesc*, Filling*, nint*, int>)At(_device, 5))(_device, &d, &f, &picture));
        }
        var hr = ((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, picture, 0, &view);
        Marshal.Release(picture);
        Check(hr);
        return view;
    }

    private void Open()
    {
        nint p;
        var (vertex, pixel) = Codes.Value;
        fixed (byte* code = vertex)
        {
            Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 12))(_device, code, (nuint)vertex.Length, 0, &p)); _vertex = p;
            fixed (byte* position = "POSITION\0"u8, normal = "NORMAL\0"u8, bones = "BONES\0"u8, paint = "PAINT\0"u8)
            {
                var layout = stackalloc Element[] { new(position, 6, 0), new(normal, 6, 12), new(bones, 30, 24), new(paint, 2, 28) };
                Check(((delegate* unmanaged<nint, Element*, uint, byte*, nuint, nint*, int>)At(_device, 11))(_device, layout, 4, code, (nuint)vertex.Length, &p)); _layout = p;
            }
        }
        fixed (byte* code = pixel) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 15))(_device, code, (nuint)pixel.Length, 0, &p)); _pixel = p;
        _scene = Buffer(null, sizeof(Scene), 4);
        _piece = Buffer(null, sizeof(Piece), 4);
        var r = new RasterDesc { Fill = 3, Cull = 3, FrontCounter = 1, DepthClip = 1, Multisample = 1 };
        Check(((delegate* unmanaged<nint, RasterDesc*, nint*, int>)At(_device, 22))(_device, &r, &p)); _raster = p;
        uint quality = 0;
        if (((delegate* unmanaged<nint, uint, uint, uint*, int>)At(_device, 30))(_device, Bgra, Samples, &quality) < 0 || quality == 0) _samples = 1;
    }

    private nint Buffer(void* what, int size, uint bind)
    {
        nint p;
        var d = new BufferDesc { Size = (uint)size, Usage = what is null ? 0u : 1u, Bind = bind };
        var f = new Filling { Data = (nint)what };
        Check(((delegate* unmanaged<nint, BufferDesc*, Filling*, nint*, int>)At(_device, 3))(_device, &d, what is null ? null : &f, &p));
        return p;
    }

    /// <summary>A device of one's own, for whoever has none. Null when the graphics card can't do it.</summary>
#if DEBUG
    // For a test that has to leave the graphics card alone.
    private static readonly int[] Drivers = Environment.GetEnvironmentVariable("VIBECAST_SOFTWARE") == "1" ? [5] : [1, 5];
#else
    private static readonly int[] Drivers = [1, 5];
#endif
    internal static (nint Device, nint Context)? OwnDevice()
    {
        nint d, c;
        foreach (var driver in Drivers) // The graphics card, or the processor in its place.
            if (D3D11CreateDevice(0, driver, 0, 0x20, null, 0, 7, &d, null, &c) >= 0) return (d, c);
        return null;
    }

    public void Dispose()
    {
        foreach (var (points, order, _) in _meshes.Values) { Marshal.Release(points); Marshal.Release(order); }
        _meshes.Clear();
        foreach (var view in _tags.Values) Marshal.Release(view);
        _tags.Clear();
        Free(ref _colourTarget, ref _colour, ref _depthTarget, ref _depth, ref _view, ref _flat, ref _stage);
        foreach (var p in new[] { _across, _before, _front, _less, _flatTarget, _name, _over, _spot }) if (p != 0) Marshal.Release(p);
        _across = _before = _front = _less = _flatTarget = _name = _over = _spot = 0;
        foreach (var p in new[] { _raster, _piece, _scene, _layout, _pixel, _vertex, _context, _device }) if (p != 0) Marshal.Release(p);
        _raster = _piece = _scene = _layout = _pixel = _vertex = _context = _device = 0;
    }

    private static void Free(ref nint a, ref nint b, ref nint c, ref nint d, ref nint e, ref nint f, ref nint g)
    {
        foreach (var p in new[] { a, b, c, d, e, f, g }) if (p != 0) Marshal.Release(p);
        a = b = c = d = e = f = g = 0;
    }

    internal static Vector3 Linear(uint c)
    {
        static float One(uint v) => MathF.Pow((v & 255) / 255f, 2.2f);
        return new(One(c >> 16), One(c >> 8), One(c));
    }

    // ---- Direct3D ----

    private static readonly Lazy<(byte[] Vertex, byte[] Pixel)> Codes = new(() => Both("Place", "Show")), CutCodes = new(() => Both("Across", "Before")), NameCodes = new(() => Both("Across", "Name"));
    private static (byte[], byte[]) Both(string vertex, string pixel)
    {
        using var s = typeof(AvatarPainter).Assembly.GetManifestResourceStream("avatar.hlsl")!;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return (Compile(m.ToArray(), vertex, "vs_4_0"), Compile(m.ToArray(), pixel, "ps_4_0"));
    }

    private static byte[] Compile(byte[] text, string entry, string profile)
    {
        nint code = 0, errors = 0;
        try
        {
            var hr = D3DCompile(text, (nuint)text.Length, null, 0, 0, entry, profile, 1 << 15, 0, &code, &errors);
            if (hr < 0) throw new COMException("The characters can't be drawn: " + (errors == 0 ? "" : Marshal.PtrToStringAnsi(((delegate* unmanaged<nint, nint>)At(errors, 3))(errors))), hr);
            var bytes = new byte[(int)((delegate* unmanaged<nint, nuint>)At(code, 4))(code)];
            Marshal.Copy(((delegate* unmanaged<nint, nint>)At(code, 3))(code), bytes, 0, bytes.Length);
            return bytes;
        }
        finally { if (code != 0) Marshal.Release(code); if (errors != 0) Marshal.Release(errors); }
    }

    internal static nint At(nint p, int slot) => (*(nint**)p)[slot];
    internal static void Check(int hr) { if (hr < 0) throw new COMException($"Direct3D 0x{hr:X8}", hr); }

    private const uint Bgra = 87;
    private struct Scene { public Matrix4x4 View; public Vector4 Eye, Lamp, LampColour, HeadAt, Eyes, Gaze, Brows, Mouth, FaceEyes, FaceMouth, InkEyes, IrisMouth; public fixed float Bones[Bone.Count * 12]; }
    private struct Piece { public fixed float Coats[20]; public Vector4 Surface; }
    private struct Front { public fixed float Shapes[256]; public float Count, There, Light, Solid; }
    [StructLayout(LayoutKind.Sequential, Size = 264)] private struct BlendDesc { public int Coverage, Each, On, From, To, How, FromSolid, ToSolid, HowSolid; public byte Mask; }
    private struct TextureDesc { public uint Width, Height, Mips, Array, Format, Samples, Quality, Usage, Bind, Cpu, Misc; }
    private struct BufferDesc { public uint Size, Usage, Bind, Cpu, Misc, Stride; }
    private struct Filling { public nint Data; public uint Line, Slice; }
    private struct Mapped { public nint Data; public uint Row, Depth; }
    private struct Element(byte* name, uint format, uint offset) { public byte* Name = name; public uint Index = 0, Format = format, Slot = 0, Offset = offset, Class = 0, Step = 0; }
    private struct RasterDesc { public int Fill, Cull, FrontCounter, DepthBias; public float BiasClamp, SlopeBias; public int DepthClip, Scissor, Multisample, Lines; }
    [DllImport("d3d11")] private static extern int D3D11CreateDevice(nint adapter, int driver, nint software, uint flags, uint* levels, uint count, uint sdk, nint* device, uint* level, nint* context);
    [DllImport("d3dcompiler_47", CharSet = CharSet.Ansi)] private static extern int D3DCompile(byte[] source, nuint size, string? name, nint defines, nint include, string entry, string profile, uint flags, uint more, nint* code, nint* errors);
}
