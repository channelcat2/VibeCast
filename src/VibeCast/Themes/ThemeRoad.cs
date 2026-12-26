using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace VibeCast;

/// <summary>
/// Neon drive. What stands and drives there are models from tools/Rooms/road.py, most of them with the light of the evening already in a picture. First they are
/// drawn upside down and half as large, which is what the wet road shows of them; then the sky and the ground, and the models before those; then a glow
/// around what is bright. <see cref="RoadTrip"/> says where all of it is.
/// </summary>
internal sealed unsafe partial class ThemePainter
{
    internal const string RoadFile = "neon-road.bin";
    internal readonly record struct RoadModel(string Name, uint Corner, uint Corners, uint First, uint Count, Vector3 Low, Vector3 High);

    private sealed class RoadWorks
    {
        public nint Place, Paint, Gather, Down, Up, Finish, Numbers, Each, Slanted, Mix, Corners, CornersView, Triangles, Placed, PlacedView, Free, DepthOn;
        public readonly Dictionary<string, RoadModel> Models = [];
        public Layer? Mirror, MirrorDepth, Scene;
        public readonly Layer[] Glow = new Layer[RoadGlows];
        public void FreePictures()
        {
            Mirror?.Free(); MirrorDepth?.Free(); Scene?.Free(); (Mirror, MirrorDepth, Scene) = (null, null, null);
            for (var i = 0; i < RoadGlows; i++) { Glow[i]?.Free(); Glow[i] = null!; }
        }
        public void FreeAll()
        {
            FreePictures();
            foreach (var p in new[] { Place, Paint, Gather, Down, Up, Finish, Numbers, Each, Slanted, Mix, CornersView, Corners, Triangles, PlacedView, Placed, Free, DepthOn }) if (p != 0) Marshal.Release(p);
        }
    }
    private RoadWorks? _road;
    private const int RoadGlows = 6, MostPlaced = 768, RoadLights = 40;
    internal static readonly (string Entry, string Profile)[] RoadParts = [("Stand", "vs_5_0"), ("Look", "ps_5_0"), ("Gather", "ps_5_0"), ("Down", "ps_5_0"), ("Up", "ps_5_0"), ("Finish", "ps_5_0")];

    [StructLayout(LayoutKind.Sequential)]
    private struct RoadNumbers
    {
        public Vector4 Car, Eye, Way, Count;
        public fixed float Lights[RoadLights * 8];
        public fixed float Cars[8 * 4];
    }

    /// <summary>The models as they are in the file: a list of them, their corners, and which three make a triangle each.</summary>
    internal static (RoadModel[] Models, byte[] Corners, byte[] Triangles) ReadRoad()
    {
        using var s = new GZipStream(Picture(RoadFile), CompressionMode.Decompress);
        using var r = new BinaryReader(s);
        if (r.ReadUInt32() != 0x44414F52) throw new InvalidDataException(RoadFile);
        var (many, corners, count) = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
        var all = new RoadModel[many];
        for (var i = 0; i < many; i++)
        {
            var name = Encoding.ASCII.GetString(r.ReadBytes(16)).TrimEnd('\0');
            var n = (r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32());
            all[i] = new(name, n.Item1, n.Item2, n.Item3, n.Item4, new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
        }
        byte[] c = new byte[corners * 28], t = new byte[count * 4];
        s.ReadExactly(c); s.ReadExactly(t);
        return (all, c, t);
    }

    private void TakeRoad(string name)
    {
        _road?.FreeAll(); _road = null;
        if (name != "neon") return;
        var s = new RoadWorks();
        try
        {
            nint p;
            nint Made(string entry, string profile) { nint q; var made = Code("neon.hlsl", entry, profile); fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, profile[0] == 'v' ? 12 : 15))(_device, code, (nuint)made.Length, 0, &q)); return q; }
            if (Kept is not null)
                try { Parallel.ForEach(RoadParts, x => Code("neon.hlsl", x.Entry, x.Profile)); }
                catch (AggregateException e) when (e.InnerException is COMException or DllNotFoundException or FileNotFoundException) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e.InnerException); }
            s.Place = Made("Stand", "vs_5_0"); s.Paint = Made("Look", "ps_5_0"); s.Gather = Made("Gather", "ps_5_0"); s.Down = Made("Down", "ps_5_0"); s.Up = Made("Up", "ps_5_0"); s.Finish = Made("Finish", "ps_5_0");
            s.Numbers = Buffer(sizeof(RoadNumbers)); s.Each = Buffer(32);
            var slanted = new SamplerDesc { Filter = 0x55, U = 3, V = 3, W = 3, Anisotropy = 8, Compare = 1, Max = float.MaxValue };
            Check(((delegate* unmanaged<nint, SamplerDesc*, nint*, int>)At(_device, 23))(_device, &slanted, &p)); s.Slanted = p;
            var b = new BlendDesc { Enable = 1, From = 2, To = 2, How = 1, FromAlpha = 2, ToAlpha = 2, HowAlpha = 1, Mask = 15 }; // One added to the other.
            Check(((delegate* unmanaged<nint, BlendDesc*, nint*, int>)At(_device, 20))(_device, &b, &p)); s.Mix = p;
            var raster = stackalloc int[] { 3, 1, 0, 0, 0, 0, 1, 0, 1, 0 }; // Both sides, and all samples.
            Check(((delegate* unmanaged<nint, void*, nint*, int>)At(_device, 22))(_device, raster, &p)); s.Free = p;
            var d = stackalloc int[] { 1, 1, 5, 0, 0, 1, 1, 1, 8, 1, 1, 1, 8 }; // Nearer is larger.
            Check(((delegate* unmanaged<nint, void*, nint*, int>)At(_device, 21))(_device, d, &p)); s.DepthOn = p;

            var (models, corners, triangles) = ReadRoad();
            foreach (var m in models) s.Models[m.Name] = m;
            nint Fill(byte[]? what, int size, uint bind, uint misc, uint stride)
            {
                nint q; var desc = new BufferDesc { Size = (uint)size, Bind = bind, Misc = misc, Stride = stride };
                fixed (byte* bytes = what) { var f = new Filling { Data = (nint)bytes }; Check(((delegate* unmanaged<nint, BufferDesc*, Filling*, nint*, int>)At(_device, 3))(_device, &desc, what is null ? null : &f, &q)); }
                return q;
            }
            nint View(nint of) { nint q; Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, of, 0, &q)); return q; }
            s.Corners = Fill(corners, corners.Length, 8, 0x40, 28); s.CornersView = View(s.Corners);
            s.Triangles = Fill(triangles, triangles.Length, 2, 0, 0);
            s.Placed = Fill(null, MostPlaced * sizeof(RoadTrip.Placed), 8, 0x40, (uint)sizeof(RoadTrip.Placed)); s.PlacedView = View(s.Placed);
            _road = s;
        }
        catch { s.FreeAll(); throw; }
    }

    private void FitRoad(RoadWorks s)
    {
        if (s.Scene is { } had && (had.Width, had.Height) == (_width, _height)) return;
        s.FreePictures();
        var (w, h) = ((_width + 1) / 2, (_height + 1) / 2);
        s.Scene = Fresh(_width, _height, Wide);
        s.Mirror = Fresh(w, h, Wide, sizes: true);
        s.MirrorDepth = Depth(w, h, 1);
        for (var i = 0; i < RoadGlows; i++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2)) s.Glow[i] = Fresh(w, h, Small);
    }

    private void DrawRoad(RoadWorks s, ThemeMoment now)
    {
        var c = _context;
        FitRoad(s);
        var low = now.Holiday.Z > 0.5f;
        FitPlanes(_width, _height, low || _height > 1700 ? 2 : 4);
        var trip = RoadTrip.At(now.Time.X, low ? 300 : 420);

        // Everything goes over at once, one kind after the other.
        var packed = stackalloc RoadTrip.Placed[MostPlaced];
        var groups = new List<(RoadModel Model, int First, int Count, int Near)>();
        var n = 0;
        foreach (var (name, all) in trip.Placed)
        {
            if (!s.Models.TryGetValue(name, out var m)) continue;
            var (first, near) = (n, 0);
            foreach (var one in all) { if (n >= MostPlaced) break; packed[n++] = one; if (one.Z.W < 170) near++; } // The nearest come first.
            if (n > first) groups.Add((m, first, n - first, near));
        }
        ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, s.Placed, 0, 0, packed, 0, 0);
        RoadNumbers r = default;
        (r.Car, r.Eye, r.Way, r.Count) = (trip.Car, trip.Eye, trip.Way, new(Math.Min(trip.Lights.Count, RoadLights), trip.Cars.Count, low ? 1 : 0, 0));
        for (var i = 0; i < Math.Min(trip.Lights.Count, RoadLights); i++) { ((Vector4*)r.Lights)[i * 2] = trip.Lights[i].At; ((Vector4*)r.Lights)[i * 2 + 1] = trip.Lights[i].Colour; }
        for (var i = 0; i < trip.Cars.Count; i++) ((Vector4*)r.Cars)[i] = trip.Cars[i];
        ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, s.Numbers, 0, 0, &r, 0, 0);

        nint none = 0, slanted = s.Slanted;
        var numbers = stackalloc nint[] { s.Numbers, s.Each };
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 7))(c, 2, 2, numbers);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 16))(c, 2, 2, numbers);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 10))(c, 2, 1, &slanted);
        var models = stackalloc nint[] { s.CornersView, s.PlacedView };
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 25))(c, 10, 2, models);
        ((delegate* unmanaged<nint, nint, uint, uint, void>)At(c, 19))(c, s.Triangles, 42, 0);

        void Read(uint slot, nint view) => ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(_context, 8))(_context, slot, 1, &view);
        void Into(Layer l, nint depth = 0)
        {
            nint target = l.Target; var port = stackalloc float[] { 0, 0, l.Width, l.Height, 0, 1 };
            ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(_context, 33))(_context, 1, &target, depth);
            ((delegate* unmanaged<nint, uint, float*, void>)At(_context, 44))(_context, 1, port);
        }
        void Say(uint corner, uint first, float mirror, float a = 0, float b = 0)
        {
            var w = stackalloc uint[8]; (w[0], w[1]) = (corner, first); var f = (float*)w; (f[2], f[4], f[5]) = (mirror, a, b);
            ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(_context, 48))(_context, s.Each, 0, 0, w, 0, 0);
        }
        void Fill(nint program, nint blend = 0)
        {
            ((delegate* unmanaged<nint, nint, float*, uint, void>)At(_context, 35))(_context, blend, null, uint.MaxValue);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(_context, 11))(_context, _vertex, 0, 0);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(_context, 9))(_context, program, 0, 0);
            ((delegate* unmanaged<nint, uint, uint, void>)At(_context, 13))(_context, 3, 0);
        }
        void Stand(bool mirror)
        {
            ((delegate* unmanaged<nint, nint, float*, uint, void>)At(_context, 35))(_context, _blend, null, uint.MaxValue);
            ((delegate* unmanaged<nint, nint, uint, void>)At(_context, 36))(_context, s.DepthOn, 0);
            ((delegate* unmanaged<nint, nint, void>)At(_context, 43))(_context, s.Free);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(_context, 11))(_context, s.Place, 0, 0);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(_context, 9))(_context, s.Paint, 0, 0);
            foreach (var (m, first, count, near) in groups)
            {
                var many = mirror ? near : count; if (many == 0) continue;
                Say(m.Corner, (uint)first, mirror ? 1 : 0);
                ((delegate* unmanaged<nint, uint, uint, uint, int, uint, void>)At(_context, 20))(_context, m.Count, (uint)many, m.First, 0, 0);
            }
            ((delegate* unmanaged<nint, nint, uint, void>)At(_context, 36))(_context, 0, 0);
            ((delegate* unmanaged<nint, nint, void>)At(_context, 43))(_context, 0);
        }
        void Clear(Layer l, Layer depth)
        {
            var zero = Vector4.Zero;
            ((delegate* unmanaged<nint, nint, float*, void>)At(_context, 50))(_context, l.Target, (float*)&zero);
            ((delegate* unmanaged<nint, nint, uint, float, byte, void>)At(_context, 53))(_context, depth.Target, 1, 0, 0);
        }

        Mark("");
        for (uint i = 3; i < 6; i++) Read(i, none);
        Clear(s.Mirror!, s.MirrorDepth!); Into(s.Mirror!, s.MirrorDepth!.Target);
        Stand(true);
        Into(s.Scene!); ((delegate* unmanaged<nint, nint, void>)At(c, 54))(c, s.Mirror!.View);
        Mark("mirror");
        Clear(_many!, _manyDepth!); Into(_many!); Read(3, s.Mirror.View);
        Say(0, 0, 0);
        Fill(_pixel);
        Mark("ground");
        Into(_many!, _manyDepth!.Target);
        Stand(false);
        Mark("models");
        Into(s.Scene!); Read(4, _many!.View);
        Say(0, 0, 0, _samples);
        Fill(s.Gather);
        Read(4, none);
        for (var i = 0; i < RoadGlows; i++)
        {
            var from = i == 0 ? s.Scene! : s.Glow[i - 1];
            Read(5, none); Into(s.Glow[i]); Read(5, from.View);
            Say(0, 0, i, 1f / from.Width, 1f / from.Height);
            Fill(s.Down);
        }
        for (var i = RoadGlows - 1; i > 0; i--)
        {
            Read(5, none); Into(s.Glow[i - 1]); Read(5, s.Glow[i].View);
            Say(0, 0, i, 1f / s.Glow[i].Width, 1f / s.Glow[i].Height);
            Fill(s.Up, s.Mix);
        }
        Read(5, none);
        Into(new Layer { Target = _target, Width = _width, Height = _height }); Read(4, s.Scene!.View); Read(5, s.Glow[0].View);
        Fill(s.Finish);
        for (uint i = 3; i < 6; i++) Read(i, none);
        Mark("finish");
        Count();
    }
}
