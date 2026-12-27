using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>
/// Themes that are drawn in several steps, such as Airplanes: noise and a land that are made once, then for each picture the sky, clouds at half the size that
/// gather over time, everything else in the light it really has, a glow around what is bright, and at last what a screen can show of it.
/// </summary>
internal sealed unsafe partial class ThemePainter
{
    /// <summary>Something that is drawn into and read again.</summary>
    private sealed class Layer
    {
        public nint Texture, View, Target, Write;
        public int Width, Height;
        public void Free() { foreach (var p in new[] { View, Target, Write, Texture }) if (p != 0) Marshal.Release(p); Texture = View = Target = Write = 0; }
    }

    private const uint Wide = 10, Small = 26, Bytes = 28, One = 54; // Sixteen bits for each colour, eleven for each, eight for each, and one number of sixteen.
    private const int ShapeSize = 96, LandSize = 2048, MapSize = 512, Glows = 6;
    /// <summary>How many of the first pictures of clouds are drawn at once, so that they are smooth from the start.</summary>
    private const int Ahead = 14;

    private sealed class Steps
    {
        public nint Sky, Clouds, Down, Up, Finish, Numbers, Mix;
        public Layer Shape = null!, Land = null!, Map = null!, Air = null!;
        public Layer? Made; // The land that is made up, while the true one is there.
        public nint Looks, LooksView, Slanted; // What the true one looks like, and how it is read.
        public TrueLand? Truth;
        public float Mist;
        public Layer? Scene;
        public readonly Layer[] Cloud = new Layer[2], Far = new Layer[2], Glow = new Layer[Glows];
        public int Turn, Frame;
        public ThemeMoment Before;
        public nint Paints; // How the airlines paint their aircraft.
        public Layer Names = null!;
        public int Gathered; // How many looks at the clouds are in what is known of them, up to Ahead.
        public float Pause; // Between two pictures, in seconds, as it is most of the time.
        public bool Begun; // It has been complete once in this size.

        public void FreePictures()
        {
            foreach (var l in Cloud.Concat(Far).Concat(Glow).Append(Scene)) l?.Free();
            (Scene, Gathered, Begun) = (null, 0, false);
            Array.Clear(Cloud); Array.Clear(Far); Array.Clear(Glow);
        }
        public void Free()
        {
            FreePictures();
            foreach (var l in new[] { Shape, Land, Made, Map, Air, Names }) l?.Free();
            foreach (var p in new[] { LooksView, Looks, Slanted, Sky, Clouds, Down, Up, Finish, Numbers, Mix, Paints }) if (p != 0) Marshal.Release(p);
        }
    }
    private Steps? _steps;
#if DEBUG
    /// <summary>For tools/Smooth: how often the land is drawn once more, to be as slow as another card.</summary>
    internal static int Heavy = 0;
#endif

    /// <summary>The parts of the program of such a theme, besides Show, Place and Thing.</summary>
    private static readonly (string Entry, string Profile)[] StepParts =
        [("MakeShape", "cs_5_0"), ("MakeLand", "cs_5_0"), ("MakeMap", "cs_5_0"), ("Sky", "ps_5_0"), ("Clouds", "ps_5_0"), ("Down", "ps_5_0"), ("Up", "ps_5_0"), ("Finish", "ps_5_0"),
         ("Body", "vs_5_0"), ("Shade", "vs_5_0"), ("Skylight", "cs_5_0"), ("Paint", "ps_5_0"), ("Lamps", "vs_5_0"), ("Beams", "ps_5_0"), ("Gather", "ps_5_0"), ("Cut", "ps_5_0"), ("Cabin", "ps_5_0"), ("Card", "ps_5_0")];

    private Steps TakeSteps(string file)
    {
        // All at once, as one after the other they take some seconds the first time.
        if (Kept is not null)
            try { Parallel.ForEach(StepParts.Concat([("Show", "ps_5_0"), ("Place", "vs_5_0"), ("Thing", "ps_5_0")]), p => Code(file, p.Item1, p.Item2)); }
            catch (AggregateException e) when (e.InnerException is COMException or DllNotFoundException or FileNotFoundException) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e.InnerException); }
        var s = new Steps();
        try
        {
            nint Made(string entry)
            {
                nint p;
                var made = Code(file, entry, "ps_5_0");
                fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 15))(_device, code, (nuint)made.Length, 0, &p));
                return p;
            }
            (s.Sky, s.Clouds, s.Down, s.Up, s.Finish) = (Made("Sky"), Made("Clouds"), Made("Down"), Made("Up"), Made("Finish"));
            s.Numbers = Buffer(96);
            (s.Paints, s.Names) = TakePaints();
            nint blend;
            var b = new BlendDesc { Enable = 1, From = 2, To = 2, How = 1, FromAlpha = 2, ToAlpha = 2, HowAlpha = 1, Mask = 15 }; // One added to the other.
            Check(((delegate* unmanaged<nint, BlendDesc*, nint*, int>)At(_device, 20))(_device, &b, &blend)); s.Mix = blend;
            var slanted = new SamplerDesc { Filter = 0x55, U = 3, V = 3, W = 3, Anisotropy = 8, Compare = 1, Max = float.MaxValue };
            Check(((delegate* unmanaged<nint, SamplerDesc*, nint*, int>)At(_device, 23))(_device, &slanted, &blend)); s.Slanted = blend;
            s.Shape = Make(file, "MakeShape", ShapeSize, ShapeSize, ShapeSize, Bytes, 4);
            s.Map = Make(file, "MakeMap", MapSize, MapSize, 1, Bytes, 8);
            s.Land = Make(file, "MakeLand", LandSize, LandSize, 1, Wide, 8, s.Map);
            s.Air = Fresh(384, 128, Wide);
            return s;
        }
        catch { s.Free(); throw; }
    }

    private Layer Fresh(int width, int height, uint format, int deep = 1, bool write = false, bool sizes = false)
    {
        var l = new Layer { Width = width, Height = height };
        nint p;
        try
        {
            var bind = 0x28u | (write ? 0x80u : 0);
            if (deep > 1)
            {
                var d = new SpaceDesc { Width = (uint)width, Height = (uint)height, Depth = (uint)deep, Mips = sizes ? 0u : 1, Format = format, Bind = bind, Misc = sizes ? 1u : 0 };
                Check(((delegate* unmanaged<nint, SpaceDesc*, nint, nint*, int>)At(_device, 6))(_device, &d, 0, &p));
            }
            else
            {
                var d = new TextureDesc { Width = (uint)width, Height = (uint)height, Mips = sizes ? 0u : 1, Array = 1, Format = format, Samples = 1, Bind = bind, Misc = sizes ? 1u : 0 };
                Check(((delegate* unmanaged<nint, TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &p));
            }
            l.Texture = p;
            Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, l.Texture, 0, &p)); l.View = p;
            if (write) { Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 8))(_device, l.Texture, 0, &p)); l.Write = p; }
            else { Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 9))(_device, l.Texture, 0, &p)); l.Target = p; }
            return l;
        }
        catch { l.Free(); throw; }
    }

    /// <summary>Fills something once, with a program that goes over all of it in groups of so many.</summary>
    private Layer Make(string file, string entry, int width, int height, int deep, uint format, int group, Layer? map = null)
    {
        nint program, none = 0;
        var made = Code(file, entry, "cs_5_0");
        fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 18))(_device, code, (nuint)made.Length, 0, &program));
        Layer? l = null;
        try
        {
            l = Fresh(width, height, format, deep, true, true);
            var c = _context;
            nint write = l.Write, wrap = _wrap;
            var read = stackalloc nint[] { _noiseView, 0, 0, map?.View ?? 0 };
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 67))(c, 0, 4, read);
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 70))(c, 0, 1, &wrap);
            ((delegate* unmanaged<nint, uint, uint, nint*, uint*, void>)At(c, 68))(c, 0, 1, &write, null);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 69))(c, program, 0, 0);
            ((delegate* unmanaged<nint, uint, uint, uint, void>)At(c, 41))(c, (uint)(width / group), (uint)(height / group), (uint)Math.Max(1, deep / group));
            ((delegate* unmanaged<nint, uint, uint, nint*, uint*, void>)At(c, 68))(c, 0, 1, &none, null);
            ((delegate* unmanaged<nint, nint, void>)At(c, 54))(c, l.View);
            return l;
        }
        catch { l?.Free(); throw; }
        finally { Marshal.Release(program); }
    }

    /// <summary>The layers that have the size of the picture.</summary>
    private void FitSteps(Steps s)
    {
        var (w, h) = ((_width + 1) / 2, (_height + 1) / 2);
        if (s.Scene is { } had && (had.Width, had.Height) == (_width, _height)) return;
        // The clouds there are go on in the new size, or all of them would have to gather again at once.
        var (gathered, begun, cloud, far) = (s.Gathered, s.Begun, s.Cloud[s.Turn], s.Far[s.Turn]); var known = gathered > 0;
        if (known) s.Cloud[s.Turn] = s.Far[s.Turn] = null!;
        s.FreePictures();
        s.Scene = Fresh(_width, _height, Wide);
        for (var i = 0; i < 2; i++) (s.Cloud[i], s.Far[i]) = known && i == s.Turn ? (cloud, far) : (Fresh(w, h, Wide), Fresh(w, h, One));
        (s.Gathered, s.Begun) = (gathered, begun);
        for (var i = 0; i < Glows; i++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2)) s.Glow[i] = Fresh(w, h, Small);
    }

    // ---- How long each step takes on the card, for ThemeShots ----

    /// <summary>Set to learn it. What it takes is in milliseconds.</summary>
    public Dictionary<string, double>? Costs { get; set; }
    private readonly List<(string Step, nint Query)> _marks = [];
    private nint _marking;

    private nint Ask(int what)
    {
        nint p; var d = stackalloc int[] { what, 0 };
        Check(((delegate* unmanaged<nint, void*, nint*, int>)At(_device, 24))(_device, d, &p));
        return p;
    }
    private void Mark(string step)
    {
        if (Costs is null) return;
        if (_marking == 0) { _marking = Ask(3); ((delegate* unmanaged<nint, nint, void>)At(_context, 27))(_context, _marking); }
        var q = Ask(2);
        ((delegate* unmanaged<nint, nint, void>)At(_context, 28))(_context, q);
        _marks.Add((step, q));
    }
    private void Count()
    {
        if (_marking == 0) return;
        ((delegate* unmanaged<nint, nint, void>)At(_context, 28))(_context, _marking);
        var all = stackalloc ulong[2];
        while (((delegate* unmanaged<nint, nint, void*, uint, uint, int>)At(_context, 29))(_context, _marking, all, 16, 0) != 0) Thread.Yield();
        ulong before = 0;
        foreach (var (step, q) in _marks)
        {
            ulong at;
            while (((delegate* unmanaged<nint, nint, void*, uint, uint, int>)At(_context, 29))(_context, q, &at, 8, 0) != 0) Thread.Yield();
            if (before != 0 && all[0] > 0) Costs![step] = Costs.GetValueOrDefault(step) + (at - before) * 1000.0 / all[0];
            before = at;
            Marshal.Release(q);
        }
        _marks.Clear();
        Marshal.Release(_marking);
        _marking = 0;
    }

    // ---- The true land ----

    /// <summary>The land there is around the place, or null for one that is made up.</summary>
    public TrueLand? Land { get; set; }
    /// <summary>The land of the place is still to come. Until then haze lies over the made-up one, whose sea would be wrong there.</summary>
    public bool LandComes { get; set; }
    /// <summary>Kilometres in one measure of the picture.</summary>
    public float Unit { get; set; } = 1;

    /// <summary>When another land came, mist rises, hides how one becomes the other, and goes away again. Says how the picture fits to the land there is.</summary>
    private Vector4 Turn(Steps s, ThemeMoment now)
    {
        var first = !s.Begun || Patient;
        var gone = first ? 9 : Math.Clamp(now.Time.X - s.Before.Time.X, 0, 0.1f);
        if (s.Truth != Land)
        {
            s.Mist = Math.Min(1, s.Mist + gone / 1.2f);
            if (s.Mist >= 1) { Change(s, Land); if (first) s.Mist = 0; }
        }
        else if (LandComes && Land is null) s.Mist = first ? 1 : Math.Min(1, s.Mist + gone / 1.2f);
        else s.Mist = Math.Max(0, s.Mist - gone / 1.8f);
        if (s.Truth is not { } t) return new(0, s.Mist * s.Mist * (3 - 2 * s.Mist), 0, 0);
        return new(Unit / t.Unit, s.Mist * s.Mist * (3 - 2 * s.Mist), (t.Snow - t.Floor) / 1000 * t.HighUp, 1.5f * t.HighUp);
    }

    private void Change(Steps s, TrueLand? to)
    {
        var cards = to?.Take();
        s.Truth = to; // Also when its file is broken: then it stays with the one that is made up.
        if (s.Made is not null) { s.Land.Free(); (s.Land, s.Made) = (s.Made, null); }
        foreach (var p in new[] { s.LooksView, s.Looks }) if (p != 0) Marshal.Release(p);
        s.Looks = s.LooksView = 0;
        if (cards is null) { s.Truth = null; if (to is not null) Land = null; return; }
        Layer? land = null;
        try
        {
            land = Fresh(TrueLand.Highs, TrueLand.Highs, Wide, sizes: true);
            fixed (Half* all = cards.Highs) ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(_context, 48))(_context, land.Texture, 0, 0, all, TrueLand.Highs * 8, 0);
            ((delegate* unmanaged<nint, nint, void>)At(_context, 54))(_context, land.View);
            var parts = stackalloc Filling[TrueLand.Levels];
            nint p;
            fixed (byte* all = cards.Looks)
            {
                nint at = 0;
                for (int i = 0, w = TrueLand.Looks; i < TrueLand.Levels; i++, w /= 2) { parts[i] = new() { Data = (nint)all + at, Line = (uint)(w * 2) }; at += w * w / 2; }
                var d = new TextureDesc { Width = TrueLand.Looks, Height = TrueLand.Looks, Mips = TrueLand.Levels, Array = 1, Format = 72, Samples = 1, Usage = 1, Bind = 8 }; // Blocks of colours as screens have them (BC1), never changed.
                Check(((delegate* unmanaged<nint, TextureDesc*, Filling*, nint*, int>)At(_device, 5))(_device, &d, parts, &p));
            }
            s.Looks = p;
            Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, s.Looks, 0, &p)); s.LooksView = p;
        }
        catch { land?.Free(); throw; }
        (s.Made, s.Land) = (s.Land, land);
    }

    /// <summary>All steps but the last, which draws into the picture itself.</summary>
    private void DrawSteps(Steps s, ThemeMoment now, ReadOnlySpan<Vector4> things)
    {
        var moment = now;
        FitSteps(s);
        var truth = Turn(s, now);
        // After a jump nothing of the clouds before is where it was.
        static Vector3 Three(Vector4 v) => new(v.X, v.Y, v.Z);
        if (s.Gathered > 0 && (Math.Abs(now.Time.X - s.Before.Time.X) > 1.5f || Vector3.Distance(Three(now.Eye), Three(s.Before.Eye)) > 1.4f || Vector3.Dot(Three(now.Ahead), Three(s.Before.Ahead)) < 0.93f)) s.Gathered = 0;
        nint none = 0;
        void Read(nint a, nint cloud, nint far, nint scene, nint glow)
        {
            var all = stackalloc nint[] { _noiseView, s.Shape.View, s.Land.View, s.Map.View, a, cloud, far, scene, glow };
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(_context, 8))(_context, 0, 9, all);
        }
        void Into(Layer l, nint second = 0)
        {
            var two = stackalloc nint[] { l.Target, second };
            var port = stackalloc float[] { 0, 0, l.Width, l.Height, 0, 1 };
            ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(_context, 33))(_context, second == 0 ? 1u : 2, two, 0);
            ((delegate* unmanaged<nint, uint, float*, void>)At(_context, 44))(_context, 1, port);
        }
        void Say(float a, float b, float c, float d, float e, float f)
        {
            var n = stackalloc Vector4[] { new(a, b, c, d), new(e, f, 0, 0), s.Before.Eye, s.Before.Ahead, s.Before.Drift, truth };
            ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(_context, 48))(_context, s.Numbers, 0, 0, n, 0, 0);
        }
        void Fill(nint program, nint blend = 0)
        {
            ((delegate* unmanaged<nint, nint, float*, uint, void>)At(_context, 35))(_context, blend, null, uint.MaxValue);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(_context, 11))(_context, _vertex, 0, 0);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(_context, 9))(_context, program, 0, 0);
            ((delegate* unmanaged<nint, uint, uint, void>)At(_context, 13))(_context, 3, 0);
        }
        var numbers = s.Numbers; var (looks, slanted) = (s.LooksView, s.Slanted);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(_context, 10))(_context, 2, 1, &slanted);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(_context, 8))(_context, 18, 1, &looks);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(_context, 16))(_context, 2, 1, &numbers);

        Mark("");
        Into(s.Air); Read(none, none, none, none, none);
        Say(0, 0, 0, 0, 0, 0);
        Fill(s.Sky);
        Mark("sky");

        // The first time all of them are gathered before anybody sees it. When the camera jumps later, that would hold the picture up for some 50 ms, so a few do
        // for the first look at the new place, and the others come with the next pictures. When only few pictures come anyway, those would be too long in coming.
        if (s.Begun) s.Pause += (Math.Clamp(now.Time.X - s.Before.Time.X, 0, 0.2f) - s.Pause) * 0.1f;
        var (jumped, whole) = (s.Gathered == 0, !s.Begun || Patient || s.Pause > 0.045f);
        var many = s.Gathered >= Ahead ? 1 : whole ? Ahead - s.Gathered : jumped ? 3 : 2;
        for (var look = 0; look < many; look++)
        {
            var (old, fresh) = (s.Turn, 1 - s.Turn);
            if (s.Cloud[fresh].Width != s.Cloud[old].Width && s.Cloud[fresh].Width != (_width + 1) / 2)
            {
                var (cw, ch) = ((_width + 1) / 2, (_height + 1) / 2);
                s.Cloud[fresh].Free(); s.Far[fresh].Free();
                (s.Cloud[fresh], s.Far[fresh]) = (Fresh(cw, ch, Wide), Fresh(cw, ch, One));
            }
            Into(s.Cloud[fresh], s.Far[fresh].Target); Read(s.Air.View, s.Cloud[old].View, s.Far[old].View, none, none);
            if (jumped || look > 0) s.Before = moment;
            s.Frame = (s.Frame + 1) & 1023;
            // The first ones count the same, and later each new one a little.
            Say(s.Before.Time.X, s.Before.Time.W, s.Frame, s.Gathered >= Ahead ? 0.09f : 1f / (s.Gathered + 1), s.Cloud[fresh].Width, s.Cloud[fresh].Height);
            Fill(s.Clouds);
            s.Turn = fresh;
            if (s.Gathered < Ahead) s.Gathered++;
            if (whole && look < many - 1 && Costs is null) { Finish(); Rest(1.5); } // Fourteen at once would hold up the page, which may be moving into place.
        }
        (s.Before, s.Begun) = (moment, true);
        Mark("clouds");

        Into(s.Scene!); Read(s.Air.View, s.Cloud[s.Turn].View, s.Far[s.Turn].View, none, none);
        Fill(_pixel);
#if DEBUG
        for (var i = 0; i < Heavy; i++) Fill(_pixel);
#endif
        Mark("land");
        if (_thingPixel != 0 && things.Length > 0) DrawPlanes(s.Scene!, s.Paints, s.Names, now, things);
        Mark("planes");

        for (var i = 0; i < Glows; i++)
        {
            Into(s.Glow[i]); Read(s.Air.View, none, none, i == 0 ? s.Scene!.View : s.Glow[i - 1].View, none);
            var from = i == 0 ? s.Scene! : s.Glow[i - 1];
            Say(i, 0, 0, 0, 1f / from.Width, 1f / from.Height);
            Fill(s.Down);
        }
        for (var i = Glows - 1; i > 0; i--)
        {
            Into(s.Glow[i - 1]); Read(s.Air.View, none, none, s.Glow[i].View, none);
            Say(i, 0, 0, 0, 1f / s.Glow[i].Width, 1f / s.Glow[i].Height);
            Fill(s.Up, s.Mix);
        }
        Into(new Layer { Target = _target, Width = _width, Height = _height }); Read(s.Air.View, s.Cloud[s.Turn].View, s.Far[s.Turn].View, s.Scene!.View, s.Glow[0].View);
        Fill(s.Finish);
        Mark("finish");
        Count();
    }

    /// <summary>What <see cref="Liveries"/> has, for the graphics card: the colours, and the names as one picture.</summary>
    private (nint Paints, Layer Names) TakePaints()
    {
        nint paints = Buffer(Liveries.Most * Liveries.Each * 16);
        Layer? names = null;
        try
        {
            fixed (Vector4* all = Liveries.Numbers) ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(_context, 48))(_context, paints, 0, 0, all, 0, 0);
            names = Fresh(Liveries.NameWidth, Liveries.NameHeight * Liveries.Most, 61, sizes: true); // One number of eight bits.
            fixed (byte* bytes = Liveries.Names) ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(_context, 48))(_context, names.Texture, 0, 0, bytes, Liveries.NameWidth, 0);
            ((delegate* unmanaged<nint, nint, void>)At(_context, 54))(_context, names.View);
            return (paints, names);
        }
        catch { Marshal.Release(paints); names?.Free(); throw; }
    }

    private struct SpaceDesc { public uint Width, Height, Depth, Mips, Format, Usage, Bind, Cpu, Misc; }
}
