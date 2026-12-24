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
        public Layer? Scene;
        public readonly Layer[] Cloud = new Layer[2], Far = new Layer[2], Glow = new Layer[Glows];
        public int Turn, Frame;
        public Vector4 Before;
        public bool Known;

        public void FreePictures()
        {
            foreach (var l in Cloud.Concat(Far).Concat(Glow).Append(Scene)) l?.Free();
            (Scene, Known) = (null, false);
            Array.Clear(Cloud); Array.Clear(Far); Array.Clear(Glow);
        }
        public void Free()
        {
            FreePictures();
            foreach (var l in new[] { Shape, Land, Map, Air }) l?.Free();
            foreach (var p in new[] { Sky, Clouds, Down, Up, Finish, Numbers, Mix }) if (p != 0) Marshal.Release(p);
        }
    }
    private Steps? _steps;

    /// <summary>The parts of the program of such a theme, besides Show, Place and Thing.</summary>
    private static readonly (string Entry, string Profile)[] StepParts =
        [("MakeShape", "cs_5_0"), ("MakeLand", "cs_5_0"), ("MakeMap", "cs_5_0"), ("Sky", "ps_5_0"), ("Clouds", "ps_5_0"), ("Down", "ps_5_0"), ("Up", "ps_5_0"), ("Finish", "ps_5_0")];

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
            s.Numbers = Buffer(32);
            nint blend;
            var b = new BlendDesc { Enable = 1, From = 2, To = 2, How = 1, FromAlpha = 2, ToAlpha = 2, HowAlpha = 1, Mask = 15 }; // One added to the other.
            Check(((delegate* unmanaged<nint, BlendDesc*, nint*, int>)At(_device, 20))(_device, &b, &blend)); s.Mix = blend;
            s.Shape = Make(file, "MakeShape", ShapeSize, ShapeSize, ShapeSize, Bytes, 4);
            s.Map = Make(file, "MakeMap", MapSize, MapSize, 1, Bytes, 8);
            s.Land = Make(file, "MakeLand", LandSize, LandSize, 1, Wide, 8, s.Map);
            s.Air = Fresh(256, 128, Wide);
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
        s.FreePictures();
        s.Scene = Fresh(_width, _height, Wide);
        for (var i = 0; i < 2; i++) (s.Cloud[i], s.Far[i]) = (Fresh(w, h, Wide), Fresh(w, h, One));
        for (var i = 0; i < Glows; i++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2)) s.Glow[i] = Fresh(w, h, Small);
    }

    /// <summary>All steps but the last, which draws into the picture itself.</summary>
    private void DrawSteps(Steps s, in ThemeMoment now, int things)
    {
        FitSteps(s);
        // After a jump nothing of the clouds before is where it was.
        if (s.Known && (Math.Abs(now.Time.X - s.Before.X) > 1.5f || Math.Abs(now.Time.W - s.Before.Y) > 0.12f)) s.Known = false;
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
            var n = stackalloc float[] { a, b, c, d, e, f, 0, 0 };
            ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(_context, 48))(_context, s.Numbers, 0, 0, n, 0, 0);
        }
        void Fill(nint program, nint blend = 0)
        {
            ((delegate* unmanaged<nint, nint, float*, uint, void>)At(_context, 35))(_context, blend, null, uint.MaxValue);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(_context, 11))(_context, _vertex, 0, 0);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(_context, 9))(_context, program, 0, 0);
            ((delegate* unmanaged<nint, uint, uint, void>)At(_context, 13))(_context, 3, 0);
        }
        var numbers = s.Numbers;
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(_context, 16))(_context, 2, 1, &numbers);

        Into(s.Air); Read(none, none, none, none, none);
        Say(0, 0, 0, 0, 0, 0);
        Fill(s.Sky);

        for (var left = s.Known ? 1 : Ahead; left > 0; left--)
        {
            var (old, fresh) = (s.Turn, 1 - s.Turn);
            Into(s.Cloud[fresh], s.Far[fresh].Target); Read(s.Air.View, s.Cloud[old].View, s.Far[old].View, none, none);
            if (!s.Known) s.Before = new(now.Time.X, now.Time.W, 0, 0);
            s.Frame = (s.Frame + 1) & 1023;
            // The first ones count the same, and later each new one a little.
            var first = Ahead - left;
            Say(s.Before.X, s.Before.Y, s.Frame, s.Known ? 0.09f : 1f / (first + 1), s.Cloud[0].Width, s.Cloud[0].Height);
            Fill(s.Clouds);
            s.Turn = fresh;
        }
        (s.Before, s.Known) = (new(now.Time.X, now.Time.W, 0, 0), true);

        Into(s.Scene!); Read(s.Air.View, s.Cloud[s.Turn].View, s.Far[s.Turn].View, none, none);
        Fill(_pixel);
        if (_thingPixel != 0 && things > 0) DrawThings(things);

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
    }

    private struct SpaceDesc { public uint Width, Height, Depth, Mips, Format, Usage, Bind, Cpu, Misc; }
}
