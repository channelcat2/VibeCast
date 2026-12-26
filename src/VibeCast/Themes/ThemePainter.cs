using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace VibeCast;

/// <summary>What a theme knows about the moment it shows. The same layout as in themes.hlsli.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ThemeMoment
{
    /// <summary>Width and height in pixels, and what one pixel is of those.</summary>
    public Vector4 Size;
    /// <summary>Seconds that went by, the hour from 0 to 24, the season from 0 to 4 (0 is the first day of spring, 3 of winter), and how much of the page is out of the way.</summary>
    public Vector4 Time;
    /// <summary>Where the sun is as seen here, x from left to right, y up, z ahead. And its height in degrees.</summary>
    public Vector4 Sun;
    /// <summary>The same for the moon, and its phase: 0 is new, 0.5 is full.</summary>
    public Vector4 Moon;
    /// <summary>The colours of what is highlighted.</summary>
    public Vector4 Bright, Second, Deep;
    /// <summary>From 0 to 1: clouds, rain, snow and fog.</summary>
    public Vector4 Weather;
    /// <summary>Wind to the right, how near a thunderstorm is, how far windmills have turned, and how hard it blows.</summary>
    public Vector4 Wind;
    /// <summary>Which holiday it is, see <see cref="Core.Holiday"/>. Then whether there is snow outside, whether the graphics card is slow, and how much ice there is high in the sky, for Airplanes.</summary>
    public Vector4 Holiday;
    /// <summary>For themes with a camera that moves: where it is, and how near its lens brings everything. See <see cref="PlaneCamera"/>.</summary>
    public Vector4 Eye;
    /// <summary>Where that camera looks, as a direction of length one, and how far it leans, in radians.</summary>
    public Vector4 Ahead;
    /// <summary>For Airplanes: how far clouds have gone, to the east and to the north, and where waves run to.</summary>
    public Vector4 Drift;
    /// <summary>Where rain and snow go as seen from the camera, as far as the next drop in metres, and how many of those have come past.</summary>
    public Vector4 Rush;
}

/// <summary>
/// Draws a theme with Direct3D 11 into a picture that belongs to it. A theme is a pixel shader that fills the picture, and some also draw a number of small
/// things over it. One thread uses it.
/// </summary>
internal sealed unsafe partial class ThemePainter : IDisposable
{
    private const uint Bgra = 87;
    private nint _device, _context, _vertex, _pixel, _thingVertex, _thingPixel, _moment, _things, _noise, _noiseView, _wrap, _clamp, _query, _blend;
    private nint _texture, _target, _stage, _lent, _otherTexture, _otherTarget;
    private int _width, _height;

    public nint Device => _device;
    public nint Context => _context;
    /// <summary>For another device, see <see cref="ThemeView"/>.</summary>
    public nint Shared { get; private set; }
    public (int Width, int Height) Size => (_width, _height);
    /// <summary>The most things a theme can draw, and how many numbers of four each has.</summary>
    public const int MostThings = 128, Each = 4;

    /// <summary>There are two pictures to draw into, in turns, so that a finished one can wait while the next is drawn.</summary>
    public bool Double { get; init; }
    private readonly int _goes;

    /// <param name="behind">It is for something that has time, so everything else on the graphics card goes first.</param>
    public ThemePainter(bool behind = false)
    {
        _goes = behind ? -7 : -3;
        nint d, c;
        Check(D3D11CreateDevice(0, 1, 0, 0x20, null, 0, 7, &d, null, &c));
        (_device, _context) = (d, c);
        try { Open(); } catch { Dispose(); throw; }
    }

    private void Open()
    {
        nint p, dxgi;
        var one = new Guid("77db970f-6276-48ba-ba28-070143b4392c"); // IDXGIDevice1
        if (Marshal.QueryInterface(_device, in one, out dxgi) >= 0)
        {
            ((delegate* unmanaged<nint, int, int>)At(dxgi, 10))(dxgi, _goes); // The page itself goes first.
            Marshal.Release(dxgi);
        }
        _moment = Buffer(sizeof(ThemeMoment));
        _things = Buffer(MostThings * Each * 16);
        foreach (var wrap in new[] { true, false })
        {
            var mode = wrap ? 1u : 3u;
            var s = new SamplerDesc { Filter = 0x15, U = mode, V = mode, W = mode, Compare = 1, Max = float.MaxValue };
            Check(((delegate* unmanaged<nint, SamplerDesc*, nint*, int>)At(_device, 23))(_device, &s, &p));
            if (wrap) _wrap = p; else _clamp = p;
        }
        var q = stackalloc uint[] { 0, 0 }; // An event.
        Check(((delegate* unmanaged<nint, uint*, nint*, int>)At(_device, 24))(_device, q, &p)); _query = p;
        // Colours that are already multiplied by how solid they are.
        var b = new BlendDesc { Enable = 1, From = 2, To = 6, How = 1, FromAlpha = 2, ToAlpha = 6, HowAlpha = 1, Mask = 15 };
        Check(((delegate* unmanaged<nint, BlendDesc*, nint*, int>)At(_device, 20))(_device, &b, &p)); _blend = p;

        // Chance, 256 by 256. Its second half is the first one moved, so that one look gives two layers of a noise in space.
        const int n = 256;
        var first = ThemeChance.All;
        var both = new ushort[n * n * 2];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                both[(y * n + x) * 2] = first[y * n + x];
                both[(y * n + x) * 2 + 1] = first[((y + 17) & 255) * n + ((x + 37) & 255)];
            }
        fixed (ushort* bytes = both)
        {
            var f = new Filling { Data = (nint)bytes, Line = n * 4 };
            var t = new TextureDesc { Width = n, Height = n, Mips = 1, Array = 1, Format = 35, Samples = 1, Bind = 8 };
            Check(((delegate* unmanaged<nint, TextureDesc*, Filling*, nint*, int>)At(_device, 5))(_device, &t, &f, &p)); _noise = p;
        }
        Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, _noise, 0, &p)); _noiseView = p;
        { var made = Code("themes.hlsli", "Corner", "vs_5_0"); fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 12))(_device, code, (nuint)made.Length, 0, &p)); _vertex = p; }
    }

    private nint Buffer(int size)
    {
        nint p;
        var d = new BufferDesc { Size = (uint)size, Bind = 4 };
        Check(((delegate* unmanaged<nint, BufferDesc*, nint, nint*, int>)At(_device, 3))(_device, &d, 0, &p));
        return p;
    }

    /// <summary>Takes another theme. The first time on a PC that takes a moment, because its program is made then.</summary>
    /// <param name="name">Its file, without the ending. A theme that draws things has a Place and a Thing in it too.</param>
    /// <param name="steps">It is drawn in several steps, see ThemeSteps.cs.</param>
    public void Take(string name, bool things, bool steps = false)
    {
        var many = steps ? TakeSteps(name + ".hlsl") : null;
        _steps?.Free();
        _steps = many;
        nint pixel, vertex = 0, thing = 0;
        { var made = Code(name + ".hlsl", "Show", "ps_5_0"); fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 15))(_device, code, (nuint)made.Length, 0, &pixel)); }
        if (things)
        {
            { var made = Code(name + ".hlsl", "Place", "vs_5_0"); fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 12))(_device, code, (nuint)made.Length, 0, &vertex)); }
            { var made = Code(name + ".hlsl", "Thing", "ps_5_0"); fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 15))(_device, code, (nuint)made.Length, 0, &thing)); }
        }
        Release(ref _pixel, ref _thingVertex, ref _thingPixel);
        (_pixel, _thingVertex, _thingPixel) = (pixel, vertex, thing);
        TakeLaid(name);
        TakeTown(name);
        TakeValley(name);
        TakeRoad(name);
    }

    // ---- What a theme works out once ----

    /// <summary>Themes with a function Lay: what it says about their land, once, in a picture they read at t1.</summary>
    private static readonly string[] Lays = ["weather"];
    private Layer? _laid;
    private nint _lay; // Its program, until it was drawn.

    private void TakeLaid(string name)
    {
        nint none = 0, p = 0;
        Release(ref _lay, ref none, ref none);
        _laid?.Free(); _laid = null;
        if (!Lays.Contains(name)) return;
        var made = Code(name + ".hlsl", "Lay", "ps_5_0");
        fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 15))(_device, code, (nuint)made.Length, 0, &p));
        _lay = p;
    }
    private void Lay(ThemeMoment now)
    {
        var c = _context;
        if (_lay != 0)
        {
            const int size = 2048;
            nint none = 0;
            _laid = Fresh(size, size, 16); // Two numbers of 32 bits.
            nint target = _laid.Target;
            var port = stackalloc float[] { 0, 0, size, size, 0, 1 };
            ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 1, 1, &none);
            ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 1, &target, 0);
            ((delegate* unmanaged<nint, uint, float*, void>)At(c, 44))(c, 1, port);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _vertex, 0, 0);
            ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _lay, 0, 0);
            ((delegate* unmanaged<nint, uint, uint, void>)At(c, 13))(c, 3, 0);
            Release(ref _lay, ref none, ref none);
            Begin(now);
        }
        if (_laid is { } l) { nint view = l.View; ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 1, 1, &view); }
    }

    /// <summary>A picture of another size. The one before is gone then.</summary>
    public void Fit(int width, int height)
    {
        if ((_width, _height) == (width, height) && _texture != 0) return;
        Release(ref _target, ref _texture, ref _stage);
        Release(ref _lent, ref _otherTexture, ref _otherTarget);
        nint p;
        var d = new TextureDesc { Width = (uint)width, Height = (uint)height, Mips = 1, Array = 1, Format = Bgra, Samples = 1, Bind = 0x28 };
        Check(((delegate* unmanaged<nint, TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &p)); _texture = p;
        d.Misc = 2; // Shared.
        Check(((delegate* unmanaged<nint, TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &p)); _lent = p;
        Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 9))(_device, _texture, 0, &p)); _target = p;
        if (Double)
        {
            d.Misc = 0;
            Check(((delegate* unmanaged<nint, TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &p)); _otherTexture = p;
            Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 9))(_device, _otherTexture, 0, &p)); _otherTarget = p;
        }
        var resource = new Guid("035f3ab4-482e-4e50-b41f-8a7f8bd8960b"); // IDXGIResource
        Check(Marshal.QueryInterface(_lent, in resource, out var shared));
        try { Check(((delegate* unmanaged<nint, nint*, int>)At(shared, 8))(shared, &p)); Shared = p; }
        finally { Marshal.Release(shared); }
        (_width, _height) = (width, height);
    }

    /// <summary>Nobody looks for a while: gives back all that has the size of the picture, but not the last one that was given.</summary>
    public void Slim()
    {
        Release(ref _target, ref _texture, ref _stage);
        Release(ref _otherTarget, ref _otherTexture, ref _stage);
        _steps?.FreePictures();
        SlimPlanes();
        _road?.FreePictures();
        (_width, _height) = (0, 0);
    }

    /// <summary>Copies the finished picture to where another device reads it, and comes back when that is done. The next one can be drawn while this one is shown.</summary>
    /// <param name="before">Not the last one, but the one before it.</param>
    public void Give(bool before = false)
    {
        ((delegate* unmanaged<nint, nint, nint, void>)At(_context, 47))(_context, _lent, before ? _otherTexture : _texture);
        Finish();
    }

    /// <summary>Draws the picture, and comes back when the graphics card has finished it.</summary>
    public void Draw(ThemeMoment now, ReadOnlySpan<Vector4> things, int count)
    {
        var c = _context;
        if (Double) (_texture, _target, _otherTexture, _otherTarget) = (_otherTexture, _otherTarget, _texture, _target);
        Clock();
        now = Begin(now);
        count = Math.Min(count, MostThings);
        things = things[..Math.Min(things.Length, count * Each)];
        if (_thingPixel != 0 && count > 0)
        {
            var all = stackalloc Vector4[MostThings * Each];
            things.CopyTo(new Span<Vector4>(all, MostThings * Each));
            ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, _things, 0, 0, all, 0, 0);
        }
        if (_steps is not null) DrawSteps(_steps, now, things);
        else
        {
            Dress(now);
            if (_road is { } road) DrawRoad(road, now);
            else
            {
                Lay(now);
                ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _vertex, 0, 0);
                ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _pixel, 0, 0);
                ((delegate* unmanaged<nint, uint, uint, void>)At(c, 13))(c, 3, 0);
                if (_thingPixel != 0 && count > 0) DrawThings(count);
                DrawValley(now);
            }
        }
        if (_clocks is { } q) { ((delegate* unmanaged<nint, nint, void>)At(c, 28))(c, q.End); ((delegate* unmanaged<nint, nint, void>)At(c, 28))(c, q.Both); }
        Finish();
        Clocked();
    }

    // ---- What the graphics card itself needs, for the log ----

    /// <summary>Whether the next picture is measured.</summary>
    public bool Timed { get; set; }
    /// <summary>How long the card drew the last one, in milliseconds, when that was measured.</summary>
    public double? Card { get; private set; }
    private (nint Both, nint Start, nint End)? _clocks;

    private void Clock()
    {
        Card = null;
        if (!Timed || Costs is not null) return;
        var (c, q) = (_context, (Both: Ask(3), Start: Ask(2), End: Ask(2)));
        ((delegate* unmanaged<nint, nint, void>)At(c, 27))(c, q.Both);
        ((delegate* unmanaged<nint, nint, void>)At(c, 28))(c, q.Start);
        _clocks = q;
    }
    private void Clocked()
    {
        if (_clocks is not { } q) return;
        _clocks = null;
        var how = stackalloc ulong[2]; ulong a = 0, b = 0; // How many ticks a second, and whether they went evenly.
        // The picture is finished, so these are there or come at once. If not, there is no number this time.
        bool Got(nint query, void* into, uint size) { for (var i = 0; i < 50; i++) { if (((delegate* unmanaged<nint, nint, void*, uint, uint, int>)At(_context, 29))(_context, query, into, size, 0) == 0) return true; Thread.Yield(); } return false; }
        if (Got(q.Both, how, 16) && Got(q.Start, &a, 8) && Got(q.End, &b, 8) && (int)how[1] == 0 && how[0] > 0 && b > a) Card = (b - a) * 1000.0 / how[0];
        foreach (var p in new[] { q.Both, q.Start, q.End }) Marshal.Release(p);
    }

    /// <summary>Everything that is the same for each picture, before something is drawn into it.</summary>
    internal ThemeMoment Begin(ThemeMoment now)
    {
        var c = _context;
        now.Size = new(_width, _height, 1f / _width, 1f / _height);
        ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(c, 48))(c, _moment, 0, 0, &now, 0, 0);
        nint target = _target, view = _noiseView;
        var numbers = stackalloc nint[] { _moment, _things };
        var samplers = stackalloc nint[] { _wrap, _clamp };
        var port = stackalloc float[] { 0, 0, _width, _height, 0, 1 };
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(c, 33))(c, 1, &target, 0);
        ((delegate* unmanaged<nint, uint, float*, void>)At(c, 44))(c, 1, port);
        ((delegate* unmanaged<nint, uint, void>)At(c, 24))(c, 4);
        ((delegate* unmanaged<nint, nint, float*, uint, void>)At(c, 35))(c, 0, null, uint.MaxValue);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 7))(c, 0, 2, numbers);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 16))(c, 0, 2, numbers);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 8))(c, 0, 1, &view);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(c, 10))(c, 0, 2, samplers);
        return now;
    }

    /// <summary>Waits until the graphics card is done. Whoever shows the picture reads it with another device, which knows nothing of what is still being drawn.</summary>
    internal void Finish()
    {
        var c = _context;
        ((delegate* unmanaged<nint, nint, void>)At(c, 28))(c, _query);
        ((delegate* unmanaged<nint, void>)At(c, 111))(c);
        for (var i = 0; ; i++)
        {
            int done;
            var hr = ((delegate* unmanaged<nint, nint, void*, uint, uint, int>)At(c, 29))(c, _query, &done, 4, 0);
            Check(hr);
            if (hr == 0) return;
            if (i < 4) Thread.Yield(); else Rest(0.3);
        }
    }

    private void DrawThings(int count)
    {
        var c = _context;
        ((delegate* unmanaged<nint, nint, float*, uint, void>)At(c, 35))(c, _blend, null, uint.MaxValue);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 11))(c, _thingVertex, 0, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(c, 9))(c, _thingPixel, 0, 0);
        ((delegate* unmanaged<nint, uint, uint, uint, uint, void>)At(c, 21))(c, 6, (uint)count, 0, 0);
    }

    private readonly nint _timer = CreateWaitableTimerExW(0, null, 2, 0x1F0003);
    /// <summary>Waits so many milliseconds. Sleep would take up to 16 of them.</summary>
    public void Rest(double ms)
    {
        var due = -(long)(ms * 10000);
        if (_timer == 0 || !SetWaitableTimer(_timer, &due, 0, 0, 0, false) || WaitForSingleObject(_timer, 1000) != 0) Thread.Sleep(1);
    }

    /// <summary>The picture as bytes, for checks.</summary>
    public byte[] Read()
    {
        var c = _context;
        nint p;
        if (_stage == 0)
        {
            var d = new TextureDesc { Width = (uint)_width, Height = (uint)_height, Mips = 1, Array = 1, Format = Bgra, Samples = 1, Usage = 3, Cpu = 0x20000 };
            Check(((delegate* unmanaged<nint, TextureDesc*, nint, nint*, int>)At(_device, 5))(_device, &d, 0, &p)); _stage = p;
        }
        ((delegate* unmanaged<nint, nint, nint, void>)At(c, 47))(c, _stage, _texture);
        Mapped map;
        Check(((delegate* unmanaged<nint, nint, uint, uint, uint, Mapped*, int>)At(c, 14))(c, _stage, 0, 1, 0, &map));
        var bytes = new byte[_width * _height * 4];
        for (var y = 0; y < _height; y++) Marshal.Copy(map.Data + (nint)(y * map.Row), bytes, y * _width * 4, _width * 4);
        ((delegate* unmanaged<nint, nint, uint, void>)At(c, 15))(c, _stage, 0);
        return bytes;
    }

    public void Dispose()
    {
        _steps?.Free();
        _steps = null;
        _town?.Free();
        _town = null;
        _laid?.Free(); _laid = null;
        if (_lay != 0) Marshal.Release(_lay);
        _lay = 0;
        FreePlanes();
        FreeValley();
        _road?.FreeAll();
        _road = null;
        foreach (var p in new[] { _stage, _lent, _otherTarget, _otherTexture, _target, _texture, _blend, _query, _clamp, _wrap, _noiseView, _noise, _things, _moment, _thingPixel, _thingVertex, _pixel, _vertex, _context, _device }) if (p != 0) Marshal.Release(p);
        if (_timer != 0) CloseHandle(_timer);
        _stage = _lent = _otherTarget = _otherTexture = _target = _texture = _blend = _query = _clamp = _wrap = _noiseView = _noise = _things = _moment = _thingPixel = _thingVertex = _pixel = _vertex = _context = _device = 0;
    }

    private static void Release(ref nint a, ref nint b, ref nint c)
    {
        if (a != 0) Marshal.Release(a);
        a = 0;
        if (b != 0) Marshal.Release(b);
        b = 0;
        if (c != 0) Marshal.Release(c);
        c = 0;
    }

    // ---- The programs of the themes ----

    /// <summary>Where made programs are kept for the next time. Null keeps none.</summary>
    public static string? Kept { get; set; }

    /// <summary>Makes the programs of these themes ahead of time, so that they show at once when somebody comes to them.</summary>
    public static void Prepare(IEnumerable<HomeTheme> themes)
    {
        if (Kept is null || Interlocked.Exchange(ref _preparing, 1) != 0) return;
        new Thread(() =>
        {
            try
            {
                foreach (var t in themes)
                {
                    Code(t.Id + ".hlsl", "Show", "ps_5_0");
                    if (t.Steps) foreach (var (entry, profile) in StepParts) Code(t.Id + ".hlsl", entry, profile);
                    if (t.Id == "neon") foreach (var (entry, profile) in RoadParts) Code(t.Id + ".hlsl", entry, profile);
                    if (Lays.Contains(t.Id)) Code(t.Id + ".hlsl", "Lay", "ps_5_0");
                    if (t.Id == "valley") foreach (var (entry, profile) in ValleyParts) Code("valley.hlsl", entry, profile);
                    if (!t.Things) continue;
                    Code(t.Id + ".hlsl", "Place", "vs_5_0");
                    Code(t.Id + ".hlsl", "Thing", "ps_5_0");
                }
            }
            catch (Exception e) when (e is COMException or DllNotFoundException or FileNotFoundException) { System.Diagnostics.Debug.WriteLine(e); } // Said when somebody comes to it.
        }) { IsBackground = true, Name = "Themes ahead", Priority = ThreadPriority.Lowest }.Start();
    }
    private static int _preparing;

    /// <summary>The text of a file of the themes, with what it includes in its place.</summary>
    public static Func<string, string> Text { get; set; } = name =>
    {
        using var s = typeof(ThemePainter).Assembly.GetManifestResourceStream("themes/" + name) ?? throw new FileNotFoundException(name);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    };

    /// <summary>What the made program is called: it changes with every change of its text, but not with how lines end in it.</summary>
    internal static string Name(string file, string entry)
    {
        var text = (file == "themes.hlsli" ? "" : Text("themes.hlsli") + "\n") + Text(file);
        return $"{Path.GetFileNameWithoutExtension(file)}-{entry}-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Replace("\r", ""))))[..16]}.cso";
    }

    /// <summary>Airplanes would take up to half a minute to make on a new PC, and Paper valley and Holiday town a good part of that, so their programs come with VibeCast. tools/ThemeShots makes them.</summary>
    internal static byte[]? Shipped(string name)
    {
        using var s = typeof(ThemePainter).Assembly.GetManifestResourceStream("made/" + name);
        if (s is null) return null;
        var made = new byte[s.Length];
        s.ReadExactly(made);
        return made;
    }
    /// <summary>All that come with it, for whoever makes them.</summary>
    internal static IEnumerable<(string File, string Entry, string Profile)> Come => StepParts.Concat([("Show", "ps_5_0"), ("Place", "vs_5_0"), ("Thing", "ps_5_0")]).Select(p => ("planes.hlsl", p.Item1, p.Item2))
        .Concat(new[] { ("Show", "ps_5_0"), ("Place", "vs_5_0"), ("Thing", "ps_5_0") }.Select(p => ("holidays.hlsl", p.Item1, p.Item2)))
        .Concat(ValleyParts.Append(("Show", "ps_5_0")).Select(p => ("valley.hlsl", p.Item1, p.Item2)));

    internal static byte[] Code(string file, string entry, string profile)
    {
        var text = Text(file);
        if (file != "themes.hlsli") text = Text("themes.hlsli") + "\n#line 1\n" + text;
        var bytes = Encoding.UTF8.GetBytes(text);
        var name = Name(file, entry);
        if (Shipped(name) is { } ready) return ready;
        var kept = Kept is null ? null : Path.Combine(Kept, name);
        try { if (kept is not null && File.Exists(kept) && File.ReadAllBytes(kept) is { Length: > 64 } made && made.AsSpan(0, 4).SequenceEqual("DXBC"u8)) return made; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        nint code = 0, errors = 0;
        try
        {
            var hr = D3DCompile(bytes, (nuint)bytes.Length, file, 0, 0, entry, profile, 1 << 15, 0, &code, &errors);
            if (hr < 0) throw new COMException($"{file}: " + (errors == 0 ? "" : Marshal.PtrToStringAnsi(((delegate* unmanaged<nint, nint>)At(errors, 3))(errors))), hr);
            var result = new byte[(int)((delegate* unmanaged<nint, nuint>)At(code, 4))(code)];
            Marshal.Copy(((delegate* unmanaged<nint, nint>)At(code, 3))(code), result, 0, result.Length);
            if (kept is not null)
                try
                {
                    Directory.CreateDirectory(Kept!);
                    foreach (var old in Directory.GetFiles(Kept!, $"{Path.GetFileNameWithoutExtension(file)}-{entry}-*.cso")) File.Delete(old);
                    var part = kept + Environment.CurrentManagedThreadId; // Two may be at it at the same time.
                    File.WriteAllBytes(part, result);
                    File.Move(part, kept, true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return result;
        }
        finally { if (code != 0) Marshal.Release(code); if (errors != 0) Marshal.Release(errors); }
    }

    internal static nint At(nint p, int slot) => (*(nint**)p)[slot];
    internal static void Check(int hr) { if (hr < 0) throw new COMException($"Direct3D 0x{hr:X8}", hr); }

    internal struct TextureDesc { public uint Width, Height, Mips, Array, Format, Samples, Quality, Usage, Bind, Cpu, Misc; }
    internal struct BufferDesc { public uint Size, Usage, Bind, Cpu, Misc, Stride; }
    internal struct Filling { public nint Data; public uint Line, Slice; }
    internal struct Mapped { public nint Data; public uint Row, Depth; }
    internal struct SamplerDesc { public uint Filter, U, V, W; public float Bias; public uint Anisotropy, Compare; public float R, G, B, A, Min, Max; }
    internal struct BlendDesc { public int Cover, Each, Enable; public uint From, To, How, FromAlpha, ToAlpha, HowAlpha; public byte Mask; private fixed byte _rest[3 + 7 * 32]; }
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint CreateWaitableTimerExW(nint security, string? name, uint flags, uint access);
    [DllImport("kernel32")] private static extern bool SetWaitableTimer(nint timer, long* due, int again, nint done, nint with, bool resume);
    [DllImport("kernel32")] private static extern uint WaitForSingleObject(nint what, uint ms);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint what);
    [DllImport("d3d11")] private static extern int D3D11CreateDevice(nint adapter, int driver, nint software, uint flags, uint* levels, uint count, uint sdk, nint* device, uint* level, nint* context);
    [DllImport("d3dcompiler_47", CharSet = CharSet.Ansi)] private static extern int D3DCompile(byte[] source, nuint size, string? name, nint defines, nint include, string entry, string profile, uint flags, uint more, nint* code, nint* errors);
}
