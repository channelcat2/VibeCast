using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace VibeCast.Mirror;

/// <summary>
/// Sees what windows of this program show, with what the graphics card draws in them, and lays them over each other as they are on the screen. Only
/// the windows it was given are ever looked at, so nothing of another program or of Windows can get into it. Used by one thread.
/// </summary>
internal sealed class WindowEye : IDisposable
{
    /// <summary>One window. The light is how much of what lies below can be seen through black that covers everything, before this one is laid over it.</summary>
    internal readonly record struct Pane(nint Window, float Dark = 0);

    private const int MostWide = 1920, MostHigh = 1080;

    private sealed class Seen(nint window) : IDisposable
    {
        public readonly nint Window = window;
        public GraphicsCaptureItem? Item;
        public Direct3D11CaptureFramePool? Pool;
        public GraphicsCaptureSession? Session;
        public Windows.Graphics.SizeInt32 Size;
        public ID3D11Texture2D? Last;
        public ID3D11ShaderResourceView? View;
        public void Dispose()
        {
            Session?.Dispose();
            Pool?.Dispose();
            View?.Dispose();
            Last?.Dispose();
        }
    }

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDirect3DDevice _windows;
    private readonly bool _hdr;
    private readonly float _white;
    private readonly ID3D11VertexShader _vertex;
    private readonly ID3D11PixelShader _pixel;
    private readonly ID3D11Buffer _numbers;
    private readonly ID3D11SamplerState _smooth;
    private readonly ID3D11BlendState _over;
    private readonly ID3D11RasterizerState _both;
    private readonly Dictionary<nint, Seen> _seen = [];
    private ID3D11Texture2D? _whole, _ready;
    private ID3D11RenderTargetView? _target;

    /// <summary>Something in a window is another now. On any thread.</summary>
    public event Action? Changed;
    public int Width { get; private set; }
    public int Height { get; private set; }

    public static bool Can => Environment.OSVersion.Version.Build >= 19041 && GraphicsCaptureSession.IsSupported();

    /// <param name="hdr">The screen is in HDR, and ordinary white has this many nits there.</param>
    public WindowEye(bool hdr, float white)
    {
        (_hdr, _white) = (hdr, Math.Max(80, white));
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0], out _device!, out _context!).CheckError();
        using (var many = _device.QueryInterface<ID3D11Multithread>()) many.SetMultithreadProtected(true); // Windows fills its pictures from a thread of its own.
        using (var dxgi = _device.QueryInterface<IDXGIDevice>())
        {
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out var made));
            try { _windows = WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(made); } finally { Marshal.Release(made); }
        }
        _vertex = _device.CreateVertexShader(Compile("Corner", "vs_4_0"));
        _pixel = _device.CreatePixelShader(Compile("Colour", "ps_4_0"));
        _numbers = _device.CreateBuffer(new BufferDescription(32, BindFlags.ConstantBuffer));
        _smooth = _device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp, TextureAddressMode.Clamp, TextureAddressMode.Clamp));
        _over = _device.CreateBlendState(new BlendDescription(Blend.One, Blend.InverseSourceAlpha));
        _both = _device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid));
    }

    private Seen Watch(nint window)
    {
        if (_seen.TryGetValue(window, out var there)) return there;
        var s = new Seen(window);
        _seen[window] = s;
#if DEBUG
        if (FirstDesktop.Unseen) return s;
#endif
        s.Item = ItemOf(window);
        s.Size = s.Item.Size;
        if (s.Size.Width <= 0 || s.Size.Height <= 0) { Place(window, out var r); s.Size = new(Math.Max(1, r.W), Math.Max(1, r.H)); } // It isn't on the screen yet.
        s.Pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_windows, _hdr ? DirectXPixelFormat.R16G16B16A16Float : DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, s.Size);
        s.Pool.FrameArrived += (_, _) => Changed?.Invoke();
        s.Session = s.Pool.CreateCaptureSession(s.Item);
        Bare(s.Session);
        s.Session.StartCapture();
        return s;
    }

    /// <summary>Windows 11 draws a yellow frame around a window that is looked at, unless it is asked not to. Earlier ones can't leave it out.</summary>
    private static void Bare(GraphicsCaptureSession session)
    {
        var id = new Guid("f2cdd966-22ae-5ea1-9596-3a289344c3be"); // IGraphicsCaptureSession3
        var all = WinRT.MarshalInspectable<GraphicsCaptureSession>.FromManaged(session);
        try
        {
            if (Marshal.QueryInterface(all, in id, out var three) < 0) return;
            unsafe { ((delegate* unmanaged<nint, byte, int>)(*(nint**)three)[7])(three, 0); }
            Marshal.Release(three);
        }
        finally { Marshal.Release(all); }
    }

    /// <summary>The newest picture of a window, if there is another one.</summary>
    private void Fetch(Seen s)
    {
#if DEBUG
        if (FirstDesktop.Unseen) { Print(s); return; }
#endif
        Direct3D11CaptureFrame? newest = null;
        while (s.Pool!.TryGetNextFrame() is { } f) { newest?.Dispose(); newest = f; }
        if (newest is null) return;
        using (newest)
        {
            using var from = TextureOf(newest.Surface);
            var d = from.Description;
            if (s.Last is null || s.Last.Description.Width != d.Width || s.Last.Description.Height != d.Height)
            {
                s.View?.Dispose();
                s.Last?.Dispose();
                s.Last = _device.CreateTexture2D(new Texture2DDescription(d.Format, d.Width, d.Height, 1, 1, BindFlags.ShaderResource));
                s.View = _device.CreateShaderResourceView(s.Last);
            }
            _context.CopyResource(s.Last, from);
            if (newest.ContentSize != s.Size) { s.Size = newest.ContentSize; s.Pool.Recreate(_windows, _hdr ? DirectXPixelFormat.R16G16B16A16Float : DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, s.Size); }
        }
    }

    /// <summary>Another number when a window was moved, shown or hidden, or something is darker. Windows says nothing about those.</summary>
    public int Lie(IReadOnlyList<Pane> panes)
    {
        var all = new HashCode();
#if DEBUG
        if (FirstDesktop.Unseen) all.Add(Environment.TickCount64 / 100);
#endif
        foreach (var p in panes) { Place(p.Window, out var r); all.Add(p); all.Add(r); all.Add(IsWindowVisible(p.Window)); }
        return all.ToHashCode();
    }

#if DEBUG
    /// <summary>Windows looks at no window on a desktop that is never shown, so there it draws itself, slower.</summary>
    private void Print(Seen s)
    {
        if (!Place(s.Window, out var r) || r.W <= 0 || r.H <= 0) return;
        using var picture = new System.Drawing.Bitmap(r.W, r.H, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = System.Drawing.Graphics.FromImage(picture))
        {
            var dc = g.GetHdc();
            try { PrintWindow(s.Window, dc, 2); } finally { g.ReleaseHdc(dc); }
        }
        if (s.Last is null || s.Last.Description.Width != r.W || s.Last.Description.Height != r.H)
        {
            s.View?.Dispose();
            s.Last?.Dispose();
            s.Last = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)r.W, (uint)r.H, 1, 1, BindFlags.ShaderResource));
            s.View = _device.CreateShaderResourceView(s.Last);
        }
        var bits = picture.LockBits(new(0, 0, r.W, r.H), System.Drawing.Imaging.ImageLockMode.ReadOnly, picture.PixelFormat);
        try { unsafe { _context.UpdateSubresource(new ReadOnlySpan<byte>((void*)bits.Scan0, bits.Stride * r.H), s.Last, 0, (uint)bits.Stride); } }
        finally { picture.UnlockBits(bits); }
    }
    [DllImport("user32")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
#endif

    /// <summary>
    /// The picture of all of them, the first one at the bottom and as large as the picture. Null while there is nothing to see of that one yet. The
    /// points are blue, green, red and one that doesn't count, and belong to the next one too.
    /// </summary>
    public byte[]? Look(IReadOnlyList<Pane> panes)
    {
        foreach (var gone in _seen.Keys.Where(w => panes.All(p => p.Window != w)).ToList()) { _seen[gone].Dispose(); _seen.Remove(gone); }
        if (panes.Count == 0) return null;
        foreach (var p in panes) if (IsWindow(p.Window)) Fetch(Watch(p.Window));
        if (_seen.GetValueOrDefault(panes[0].Window) is not { View: not null } first || !Place(first.Window, out var all) || all.W <= 0 || all.H <= 0) return null;
        Fit(all.W, all.H);
        _context.OMSetRenderTargets(_target!);
        _context.RSSetViewport(0, 0, Width, Height);
        _context.RSSetState(_both);
        _context.OMSetBlendState(_over);
        _context.IASetInputLayout(null);
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
        _context.VSSetShader(_vertex);
        _context.PSSetShader(_pixel);
        _context.PSSetSampler(0, _smooth);
        _context.VSSetConstantBuffer(0, _numbers);
        _context.PSSetConstantBuffer(0, _numbers);
        _context.ClearRenderTargetView(_target!, new Vortice.Mathematics.Color4(0, 0, 0, 1));
        foreach (var p in panes)
        {
            if (p.Dark > 0) Draw(null, 0, 0, 1, 1, p.Dark);
            if (_seen.GetValueOrDefault(p.Window) is not { View: { } view } || !IsWindowVisible(p.Window) || !Place(p.Window, out var r)) continue;
            Draw(view, (float)(r.X - all.X) / all.W, (float)(r.Y - all.Y) / all.H, (float)r.W / all.W, (float)r.H / all.H, 1);
        }
        _context.CopyResource(_ready!, _whole!);
        var bytes = Buffer;
        var map = _context.Map(_ready!, 0, MapMode.Read);
        try { for (var y = 0; y < Height; y++) Marshal.Copy(map.DataPointer + (nint)(y * map.RowPitch), bytes, y * Width * 4, Width * 4); }
        finally { _context.Unmap(_ready!, 0); }
        return bytes;
    }
    private byte[] Buffer { get { if (field.Length != Width * Height * 4) field = new byte[Width * Height * 4]; return field; } } = [];

    private unsafe void Draw(ID3D11ShaderResourceView? view, float x, float y, float w, float h, float strength)
    {
        var n = stackalloc float[] { x, y, w, h, strength, view is null ? 1 : 0, _hdr ? 80 / _white : 0, 0 };
        _context.UpdateSubresource(new ReadOnlySpan<float>(n, 8), _numbers);
        if (view is not null) _context.PSSetShaderResource(0, view);
        _context.Draw(4, 0);
    }

    private void Fit(int w, int h)
    {
        var part = Math.Min(1, Math.Min((double)MostWide / w, (double)MostHigh / h));
        var (wide, high) = ((int)Math.Round(w * part) & ~1, (int)Math.Round(h * part) & ~1);
        if (_whole is not null && (wide, high) == (Width, Height)) return;
        (Width, Height) = (Math.Max(64, wide), Math.Max(64, high));
        _target?.Dispose();
        _whole?.Dispose();
        _ready?.Dispose();
        _whole = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)Width, (uint)Height, 1, 1, BindFlags.RenderTarget));
        _target = _device.CreateRenderTargetView(_whole);
        _ready = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)Width, (uint)Height, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
    }

    public void Dispose()
    {
        foreach (var s in _seen.Values) s.Dispose();
        _seen.Clear();
        foreach (var o in new IDisposable?[] { _target, _whole, _ready, _both, _over, _smooth, _numbers, _pixel, _vertex, _windows, _context, _device }) o?.Dispose();
    }

    // ---- Windows' own ----

    private static unsafe GraphicsCaptureItem ItemOf(nint window)
    {
        const string name = "Windows.Graphics.Capture.GraphicsCaptureItem";
        Marshal.ThrowExceptionForHR(WindowsCreateString(name, name.Length, out var text));
        nint factory = 0, made = 0;
        try
        {
            var interop = new Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356");
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(text, in interop, out factory));
            var item = new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
            Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, nint, Guid*, nint*, int>)(*(nint**)factory)[3])(factory, window, &item, &made));
            return GraphicsCaptureItem.FromAbi(made);
        }
        finally
        {
            if (made != 0) Marshal.Release(made);
            if (factory != 0) Marshal.Release(factory);
            WindowsDeleteString(text);
        }
    }

    private static unsafe ID3D11Texture2D TextureOf(IDirect3DSurface surface)
    {
        var all = WinRT.MarshalInterface<IDirect3DSurface>.FromManaged(surface);
        nint access = 0;
        try
        {
            var id = new Guid("a9b3d012-3df2-4ee3-b8d1-8695f457d3c1"); // IDirect3DDxgiInterfaceAccess
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(all, in id, out access));
            var texture = typeof(ID3D11Texture2D).GUID;
            nint made;
            Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, Guid*, nint*, int>)(*(nint**)access)[3])(access, &texture, &made));
            return new ID3D11Texture2D(made);
        }
        finally { if (access != 0) Marshal.Release(access); Marshal.Release(all); }
    }

    /// <summary>Where a window is, as Windows looks at it: without the shadow around it.</summary>
    private static bool Place(nint window, out (int X, int Y, int W, int H) at)
    {
        at = default;
        if (DwmGetWindowAttribute(window, 9, out var r, 16) != 0 && !GetWindowRect(window, out r)) return false;
        at = (r.L, r.T, r.R - r.L, r.B - r.T);
        return true;
    }

    private const string Source = """
        cbuffer Numbers { float4 place; float strength, plain, light, rest; };
        Texture2D picture; SamplerState smooth;
        struct Point { float4 at : SV_Position; float2 uv : TEXCOORD; };
        Point Corner(uint i : SV_VertexID)
        {
            Point p;
            p.uv = float2(i & 1, i >> 1);
            float2 at = place.xy + p.uv * place.zw;
            p.at = float4(at.x * 2 - 1, 1 - at.y * 2, 0, 1);
            return p;
        }
        float4 Colour(Point p) : SV_Target
        {
            if (plain > 0) return float4(0, 0, 0, strength);
            float4 c = picture.Sample(smooth, p.uv);
            if (light > 0)
            {
                // From light to the colours of an ordinary screen. What is brighter than white there comes close to it, and keeps its colour.
                float3 l = max(c.rgb, 0) * light;
                float most = max(l.r, max(l.g, l.b));
                if (most > 0.8) l *= (0.8 + 0.2 * (1 - exp((0.8 - most) / 0.2))) / most;
                c.rgb = l <= 0.0031308 ? l * 12.92 : 1.055 * pow(l, 1 / 2.4) - 0.055;
            }
            return saturate(c);
        }
        """;

    private static unsafe byte[] Compile(string entry, string profile)
    {
        var text = System.Text.Encoding.ASCII.GetBytes(Source);
        nint code = 0, errors = 0;
        try
        {
            Marshal.ThrowExceptionForHR(D3DCompile(text, (nuint)text.Length, null, 0, 0, entry, profile, 1 << 15, 0, &code, &errors));
            var bytes = new byte[(int)((delegate* unmanaged<nint, nuint>)(*(nint**)code)[4])(code)];
            Marshal.Copy(((delegate* unmanaged<nint, nint>)(*(nint**)code)[3])(code), bytes, 0, bytes.Length);
            return bytes;
        }
        finally { if (code != 0) Marshal.Release(code); if (errors != 0) Marshal.Release(errors); }
    }

    private struct Box { public int L, T, R, B; }
    [DllImport("d3d11")] private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, out nint made);
    [DllImport("d3dcompiler_47", CharSet = CharSet.Ansi)] private static extern unsafe int D3DCompile(byte[] source, nuint size, string? name, nint defines, nint include, string entry, string profile, uint flags, uint more, nint* code, nint* errors);
    [DllImport("combase")] private static extern int RoGetActivationFactory(nint name, in Guid id, out nint factory);
    [DllImport("combase", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string text, int length, out nint made);
    [DllImport("combase")] private static extern int WindowsDeleteString(nint text);
    [DllImport("dwmapi")] private static extern int DwmGetWindowAttribute(nint window, int what, out Box r, int size);
    [DllImport("user32")] private static extern bool GetWindowRect(nint window, out Box r);
    [DllImport("user32")] private static extern bool IsWindow(nint window);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint window);
}
