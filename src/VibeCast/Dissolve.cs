using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>
/// A picture that dissolves from the middle out, or comes back from the edges in to the middle, with a soft and slightly cloudy edge.
/// What it is laid over shows through, so a film underneath is not touched. The graphics card draws it, on a thread of its own.
/// Windows shows it as part of a <see cref="Glide"/>.
/// </summary>
public sealed unsafe class Dissolve : IDisposable
{
    /// <summary>How the picture lies in the area: its enlargement, for a slow movement that goes on, and its brightness.</summary>
    public readonly record struct Lie(double Scale, double Light);

    private nint _device, _context, _chain, _target, _numbers, _picture, _view, _sampler, _vertex, _pixel;
    private int _width, _height;
    private Size _box;
    private double _shape;
    private Thread? _thread;
    private volatile bool _stop;
    private static byte[]? _vertexCode, _pixelCode;

    internal nint Content => _chain;

    private Dissolve() { }

    /// <summary>Gets everything ready away from the screen. Null when the graphics card cannot do it.</summary>
    /// <param name="box">The part in the middle that the picture fills. The rest is black.</param>
    /// <param name="shown">Whether the first look is the whole picture, or nothing of it.</param>
    public static Task<Dissolve?> Ready(ImageSource image, int width, int height, Size box, bool shown, Lie lie)
    {
        if (image is not BitmapSource picture || width < 1 || height < 1) return Task.FromResult<Dissolve?>(null);
        if (!picture.IsFrozen) picture = (BitmapSource)picture.GetAsFrozen();
        return Task.Run(() =>
        {
            var d = new Dissolve { _width = width, _height = height, _box = box };
            try
            {
                d.Open(picture);
                d.Draw(shown ? 0 : 1, lie);
                return d;
            }
            catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException or NotSupportedException or OutOfMemoryException)
            {
                VlcEngine.Log("dissolve: " + e.Message);
                d.Dispose();
                return null;
            }
        });
    }

    /// <param name="away">The picture goes, from the middle out. Otherwise it comes, from the edges in.</param>
    public Task Run(bool away, int ms, Func<double, Lie> lie)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _thread = new Thread(() =>
        {
            try
            {
                var clock = Stopwatch.StartNew();
                var (count, before, longest) = (0, 0.0, 0.0);
                for (var over = false; !over && !_stop; count++)
                {
                    var at = clock.Elapsed.TotalMilliseconds;
                    longest = Math.Max(longest, at - before);
                    before = at;
                    var t = Math.Min(1, at / ms);
                    over = t >= 1;
                    t = 0.5 - Math.Cos(Math.PI * t) / 2;
                    Draw(away ? t : 1 - t, lie(at)); // Waits for the screen.
                }
                VlcEngine.Log($"dissolve: {count} pictures in {clock.ElapsedMilliseconds} ms, {longest:0} ms at most between two");
            }
            catch (COMException e) { VlcEngine.Log("dissolve: " + e.Message); }
            finally { done.TrySetResult(); }
        }) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "Dissolve" };
        _thread.Start();
        return done.Task;
    }

    private void Open(BitmapSource image)
    {
        nint p, c;
        Check(D3D11CreateDevice(0, 1, 0, 0x20, null, 0, 7, &p, null, &c)); // Colours in the order Windows likes.
        (_device, _context) = (p, c);

        nint dxgi = 0, adapter = 0, factory = 0;
        try
        {
            dxgi = As(_device, "77db970f-6276-48ba-ba28-070143b4392c"); // IDXGIDevice1
            Check(((delegate* unmanaged<nint, uint, int>)At(dxgi, 12))(dxgi, 1)); // Never more than one picture ahead.
            Check(((delegate* unmanaged<nint, nint*, int>)At(dxgi, 7))(dxgi, &p)); adapter = p;
            var two = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0"); // IDXGIFactory2
            Check(((delegate* unmanaged<nint, Guid*, nint*, int>)At(adapter, 6))(adapter, &two, &p)); factory = p;
            var chain = new ChainDesc { Width = (uint)_width, Height = (uint)_height, Format = Bgra, Samples = 1, Usage = 0x20, Buffers = 2, Effect = 3, Alpha = 1 };
            Check(((delegate* unmanaged<nint, nint, ChainDesc*, nint, nint*, int>)At(factory, 24))(factory, _device, &chain, 0, &p)); _chain = p;
        }
        finally { foreach (var x in new[] { dxgi, adapter, factory }) if (x != 0) Marshal.Release(x); }

        var texture = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); // ID3D11Texture2D
        Check(((delegate* unmanaged<nint, uint, Guid*, nint*, int>)At(_chain, 9))(_chain, 0, &texture, &p));
        var back = p;
        try { Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 9))(_device, back, 0, &p)); _target = p; }
        finally { Marshal.Release(back); }

        BitmapSource plain = image.Format == PixelFormats.Pbgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        var (w, h) = (plain.PixelWidth, plain.PixelHeight);
        _shape = (double)w / h;
        var bytes = new byte[w * h * 4];
        plain.CopyPixels(bytes, w * 4, 0);
        fixed (byte* b = bytes)
        {
            var first = new Filling { Data = (nint)b, Line = (uint)w * 4 };
            var desc = new TextureDesc { Width = (uint)w, Height = (uint)h, Mips = 1, Array = 1, Format = Bgra, Samples = 1, Bind = 8 };
            Check(((delegate* unmanaged<nint, TextureDesc*, Filling*, nint*, int>)At(_device, 5))(_device, &desc, &first, &p)); _picture = p;
        }
        Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, _picture, 0, &p)); _view = p;

        var buffer = new BufferDesc { Size = (uint)sizeof(Numbers), Bind = 4 };
        Check(((delegate* unmanaged<nint, BufferDesc*, nint, nint*, int>)At(_device, 3))(_device, &buffer, 0, &p)); _numbers = p;
        var smooth = new SamplerDesc { Filter = 0x15, U = 3, V = 3, W = 3, Compare = 1, Max = float.MaxValue };
        Check(((delegate* unmanaged<nint, SamplerDesc*, nint*, int>)At(_device, 23))(_device, &smooth, &p)); _sampler = p;
        fixed (byte* code = _vertexCode ??= Compile("Corner", "vs_4_0"))
            Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 12))(_device, code, (nuint)_vertexCode.Length, 0, &p)); _vertex = p;
        fixed (byte* code = _pixelCode ??= Compile("Colour", "ps_4_0"))
            Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 15))(_device, code, (nuint)_pixelCode.Length, 0, &p)); _pixel = p;
    }

    private void Draw(double gone, Lie lie)
    {
        // The picture fills its box, whatever its own shape is.
        var shape = _box.Width / _box.Height;
        var n = new Numbers
        {
            Gone = (float)gone, Light = (float)lie.Light, Shape = (float)_width / _height,
            Across = (float)Math.Min(1, shape / _shape), Down = (float)Math.Min(1, _shape / shape),
            BoxAcross = (float)(_width / _box.Width / lie.Scale), BoxDown = (float)(_height / _box.Height / lie.Scale),
        };
        ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(_context, 48))(_context, _numbers, 0, 0, &n, 0, 0);
        nint target = _target, numbers = _numbers, view = _view, sampler = _sampler;
        ((delegate* unmanaged<nint, uint, nint*, nint, void>)At(_context, 33))(_context, 1, &target, 0); // Presenting takes it off each time.
        var port = stackalloc float[] { 0, 0, _width, _height, 0, 1 };
        ((delegate* unmanaged<nint, uint, float*, void>)At(_context, 44))(_context, 1, port);
        ((delegate* unmanaged<nint, uint, void>)At(_context, 24))(_context, 4);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(_context, 11))(_context, _vertex, 0, 0);
        ((delegate* unmanaged<nint, nint, nint, uint, void>)At(_context, 9))(_context, _pixel, 0, 0);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(_context, 16))(_context, 0, 1, &numbers);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(_context, 8))(_context, 0, 1, &view);
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(_context, 10))(_context, 0, 1, &sampler);
        ((delegate* unmanaged<nint, uint, uint, void>)At(_context, 13))(_context, 3, 0);
        Check(((delegate* unmanaged<nint, uint, uint, int>)At(_chain, 8))(_chain, 1, 0));
    }

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(500);
        foreach (var p in new[] { _target, _view, _picture, _numbers, _sampler, _vertex, _pixel, _chain, _context, _device }) if (p != 0) Marshal.Release(p);
        _target = _view = _picture = _numbers = _sampler = _vertex = _pixel = _chain = _context = _device = 0;
    }

    private const string Source = """
        cbuffer Numbers { float gone, light, shape, across, down, boxAcross, boxDown, rest; };
        Texture2D picture; SamplerState smooth;
        struct Point { float4 at : SV_Position; float2 uv : TEXCOORD; };

        Point Corner(uint i : SV_VertexID)
        {
            Point p;
            p.uv = float2((i << 1) & 2, i & 2);
            p.at = float4(p.uv * float2(2, -2) + float2(-1, 1), 0, 1);
            return p;
        }

        float grain(float2 p) { return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715)))); }
        float hash(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
        float cloud(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * f * (f * (f * 6 - 15) + 10);
            return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
        }

        float4 Colour(Point p) : SV_Target
        {
            float2 c = (p.uv - 0.5) * float2(shape, 1);
            float far = length(c) / length(float2(shape, 1) * 0.5);
            float2 q = c * 5 + 17;
            const float2x2 turn = { 0.8, 0.6, -0.6, 0.8 }; // Each finer cloud lies askew, or their grid would show.
            float2 r = mul(turn, q), s = mul(turn, r);
            float n = cloud(q) * 0.6 + cloud(r * 2.1 + 9) * 0.28 + cloud(s * 4.3 + 3) * 0.12;
            const float soft = 0.24, wild = 0.3;
            float edge = lerp(-soft - wild / 2, 1 + soft + wild / 2, gone);
            float there = smoothstep(edge - soft, edge + soft, far + (n - 0.5) * wild);
            // Where it is going, the picture lights up a little.
            float rim = there * (1 - there) * 4;
            float2 inBox = (p.uv - 0.5) * float2(boxAcross, boxDown);
            float3 colour = picture.Sample(smooth, inBox * float2(across, down) + 0.5).rgb * light * (1 + 0.35 * rim);
            if (any(abs(inBox) > 0.5)) colour = 0;
            float4 result = float4(saturate(colour), 1) * there;
            return there <= 0 ? 0 : saturate(result + (grain(p.at.xy) - 0.5) / 255 * rim); // No steps in the soft edge.
        }
        """;

    private static byte[] Compile(string entry, string profile)
    {
        var text = Encoding.ASCII.GetBytes(Source);
        nint code = 0, errors = 0;
        try
        {
            var hr = D3DCompile(text, (nuint)text.Length, null, 0, 0, entry, profile, 1 << 15, 0, &code, &errors);
            if (hr < 0 && errors != 0) VlcEngine.Log("dissolve: " + Marshal.PtrToStringAnsi(Blob(errors, out _)));
            Check(hr);
            var from = Blob(code, out var size);
            var bytes = new byte[size];
            Marshal.Copy(from, bytes, 0, size);
            return bytes;
        }
        finally
        {
            if (code != 0) Marshal.Release(code);
            if (errors != 0) Marshal.Release(errors);
        }
    }
    private static nint Blob(nint blob, out int size)
    {
        size = (int)((delegate* unmanaged<nint, nuint>)At(blob, 4))(blob);
        return ((delegate* unmanaged<nint, nint>)At(blob, 3))(blob);
    }

    private static nint As(nint p, string id)
    {
        var guid = new Guid(id);
        Check(Marshal.QueryInterface(p, in guid, out var other));
        return other;
    }
    private static nint At(nint p, int slot) => (*(nint**)p)[slot];
    private static void Check(int hr) { if (hr < 0) throw new COMException($"Direct3D 0x{hr:X8}", hr); }

    private const uint Bgra = 87;
    private struct Numbers { public float Gone, Light, Shape, Across, Down, BoxAcross, BoxDown, Rest; }
    private struct ChainDesc { public uint Width, Height, Format; public int Stereo; public uint Samples, Quality, Usage, Buffers, Scaling, Effect, Alpha, Flags; }
    private struct TextureDesc { public uint Width, Height, Mips, Array, Format, Samples, Quality, Usage, Bind, Cpu, Misc; }
    private struct BufferDesc { public uint Size, Usage, Bind, Cpu, Misc, Stride; }
    private struct Filling { public nint Data; public uint Line, Slice; }
    private struct SamplerDesc { public uint Filter, U, V, W; public float Bias; public uint Anisotropy, Compare; public float R, G, B, A, Min, Max; }
    [DllImport("d3d11")] private static extern int D3D11CreateDevice(nint adapter, int driver, nint software, uint flags, uint* levels, uint count, uint sdk, nint* device, uint* level, nint* context);
    [DllImport("d3dcompiler_47", CharSet = CharSet.Ansi)] private static extern int D3DCompile(byte[] source, nuint size, string? name, nint defines, nint include, string entry, string profile, uint flags, uint more, nint* code, nint* errors);
}
