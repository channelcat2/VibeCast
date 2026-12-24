using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>
/// What a window shows at this moment, video and web pages included, as a picture that a <see cref="Glide"/> can move. It never goes through WPF, so it
/// is there within a few frames, and what it was taken of can go at once. Windows makes it, so HDR comes out in ordinary colours.
/// </summary>
internal sealed unsafe class Still : IDisposable
{
    private static nint _device, _context, _factory; // Kept, because getting hold of the graphics card takes longer than all the rest.
    private static readonly Lock Card = new();
    private nint _chain;

    public nint Content => _chain;
    public int Width { get; private init; }
    public int Height { get; private init; }
    /// <summary>There is nothing to see in it, such as in a protected film.</summary>
    public bool Black { get; private set; }

    /// <summary>Gets hold of the graphics card ahead of time.</summary>
    public static Task Prepare() => Task.Run(() =>
    {
        lock (Card)
        {
            try { Open(); }
            catch (Exception e) when (Expected(e)) { Forget(e); }
        }
    });

    /// <summary>Null when Windows or the graphics card cannot do it.</summary>
    /// <param name="half">Half as wide and as high, for one that is kept. It takes a quarter of the memory.</param>
    public static Still? Take(nint window, bool half = false)
    {
        if (!GetClientRect(window, out var r) || r.R <= 0 || r.B <= 0) return null;
        var clock = Stopwatch.StartNew();
        var still = half ? new Still { Width = r.R / 2, Height = r.B / 2 } : new Still { Width = r.R, Height = r.B };
        var dc = CreateCompatibleDC(0);
        nint bmp = 0, old = 0;
        try
        {
            var head = new Header { Size = 40, Width = r.R, Height = -r.B, Planes = 1, Bits = 32 };
            bmp = CreateDIBSection(dc, &head, 0, out var bits, 0, 0);
            if (bmp == 0) return null;
            old = SelectObject(dc, bmp);
            if (!PrintWindow(window, dc, 3)) { still.Dispose(); return null; } // Only its inside, and also what the graphics card draws.
            GdiFlush();
            still.Black = IsBlack((byte*)bits, r.R, r.B);
            if (half) Halve((uint*)bits, r.R, still.Width, still.Height);
            var seen = clock.ElapsedMilliseconds;
            lock (Card) still.Show(bits);
            VlcEngine.Log($"still: {r.R} x {r.B} in {clock.ElapsedMilliseconds} ms, {seen} of them for Windows");
            return still;
        }
        catch (Exception e) when (Expected(e))
        {
            still.Dispose();
            lock (Card) Forget(e);
            return null;
        }
        finally
        {
            if (old != 0) SelectObject(dc, old);
            if (bmp != 0) DeleteObject(bmp);
            DeleteDC(dc);
        }
    }

    /// <summary>Makes one dot of four, in place.</summary>
    private static void Halve(uint* bits, int from, int width, int height)
    {
        const uint low = 0x3F3F3F3F;
        for (var y = 0; y < height; y++)
        {
            uint* to = bits + (long)y * width, a = bits + (long)y * 2 * from, b = a + from;
            for (var x = 0; x < width; x++, a += 2, b += 2) to[x] = (a[0] >> 2 & low) + (a[1] >> 2 & low) + (b[0] >> 2 & low) + (b[1] >> 2 & low);
        }
    }

    /// <summary>One black dot, to darken something with.</summary>
    public static Still? Dark()
    {
        var dot = System.Windows.Media.Imaging.BitmapSource.Create(1, 1, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null, new byte[] { 0, 0, 0, 255 }, 4);
        return Of(dot);
    }

    /// <summary>A picture that was drawn, with what can be seen through it. Null when the graphics card cannot do it.</summary>
    public static Still? Of(System.Windows.Media.Imaging.BitmapSource picture)
    {
        var still = new Still { Width = picture.PixelWidth, Height = picture.PixelHeight };
        var bits = new byte[still.Width * still.Height * 4];
        picture.CopyPixels(bits, still.Width * 4, 0);
        try
        {
            fixed (byte* b = bits) lock (Card) still.Show((nint)b, true);
            return still;
        }
        catch (Exception e) when (Expected(e))
        {
            still.Dispose();
            lock (Card) Forget(e);
            return null;
        }
    }

    private void Show(nint bits, bool clear = false)
    {
        Open();
        nint p;
        // What was taken of a window has no transparency, whatever Windows wrote there.
        var desc = new ChainDesc { Width = (uint)Width, Height = (uint)Height, Format = 87, Samples = 1, Usage = 0x20, Buffers = 2, Effect = 3, Alpha = clear ? 1u : 3 };
        Check(((delegate* unmanaged<nint, nint, ChainDesc*, nint, nint*, int>)At(_factory, 24))(_factory, _device, &desc, 0, &p)); _chain = p;
        var texture = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); // ID3D11Texture2D
        Check(((delegate* unmanaged<nint, uint, Guid*, nint*, int>)At(_chain, 9))(_chain, 0, &texture, &p));
        ((delegate* unmanaged<nint, nint, uint, nint, nint, uint, uint, void>)At(_context, 48))(_context, p, 0, 0, bits, (uint)Width * 4, 0);
        Marshal.Release(p);
        Check(((delegate* unmanaged<nint, uint, uint, int>)At(_chain, 8))(_chain, 0, 0));
    }

    private static void Open()
    {
        if (_factory != 0) return;
        nint p, c, dxgi = 0, adapter = 0;
        Check(D3D11CreateDevice(0, 1, 0, 0x20, null, 0, 7, &p, null, &c)); // Colours in the order Windows likes.
        (_device, _context) = (p, c);
        try
        {
            var id = new Guid("77db970f-6276-48ba-ba28-070143b4392c"); // IDXGIDevice1
            Check(Marshal.QueryInterface(_device, in id, out dxgi));
            Check(((delegate* unmanaged<nint, nint*, int>)At(dxgi, 7))(dxgi, &p)); adapter = p;
            id = new("50c83a1c-e072-4c48-87b0-3630fa36a6d0"); // IDXGIFactory2
            Check(((delegate* unmanaged<nint, Guid*, nint*, int>)At(adapter, 6))(adapter, &id, &p)); _factory = p;
        }
        finally { foreach (var x in new[] { dxgi, adapter }) if (x != 0) Marshal.Release(x); }
    }

    /// <summary>The graphics card may have been reset. The next one starts anew.</summary>
    private static void Forget(Exception e)
    {
        VlcEngine.Log("still: " + e.Message);
        foreach (var p in new[] { _factory, _context, _device }) if (p != 0) Marshal.Release(p);
        _factory = _context = _device = 0;
    }

    private static bool Expected(Exception e) => e is COMException or DllNotFoundException or EntryPointNotFoundException;

    private static bool IsBlack(byte* bits, int width, int height)
    {
        for (var i = 1; i < 16; i++) // A few lines are enough.
        {
            var line = bits + (long)(height * i / 16) * width * 4;
            for (var x = 0; x < width * 4; x++) if (x % 4 != 3 && line[x] > 12) return false;
        }
        return true;
    }

    /// <summary>What shows it has to be gone.</summary>
    public void Dispose()
    {
        if (_chain == 0) return;
        lock (Card)
        {
            Marshal.Release(_chain);
            _chain = 0;
            if (_context == 0) return;
            ((delegate* unmanaged<nint, void>)At(_context, 110))(_context); // ClearState and Flush: the graphics card gives its memory back now, not with the next picture.
            ((delegate* unmanaged<nint, void>)At(_context, 111))(_context);
        }
    }

    private static nint At(nint p, int slot) => (*(nint**)p)[slot];
    private static void Check(int hr) { if (hr < 0) throw new COMException($"Direct3D 0x{hr:X8}", hr); }

    private struct Box { public int L, T, R, B; }
    private struct Header { public int Size, Width, Height; public short Planes, Bits; public int Compression, Image, X, Y, Used, Important; }
    private struct ChainDesc { public uint Width, Height, Format; public int Stereo; public uint Samples, Quality, Usage, Buffers, Scaling, Effect, Alpha, Flags; }
    [DllImport("d3d11")] private static extern int D3D11CreateDevice(nint adapter, int driver, nint software, uint flags, uint* levels, uint count, uint sdk, nint* device, uint* level, nint* context);
    [DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Box r);
    [DllImport("user32")] private static extern bool PrintWindow(nint h, nint dc, uint flags);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateDIBSection(nint dc, Header* head, uint use, out nint bits, nint section, uint offset);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint o);
    [DllImport("gdi32")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] private static extern bool GdiFlush();
}
