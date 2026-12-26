using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>One thing as the graphics card wants it, see Thing in crane.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CraneShape
{
    public Vector4 X, Y, Z, Half, Colour, More;

    public static CraneShape Of(Vector3 at, Quaternion turn, Vector3 half, float round, Vector3 colour, int paint, float cover = -1, float shine = 0)
    {
        var m = Matrix4x4.CreateFromQuaternion(turn);
        return new() { X = new(m.M11, m.M21, m.M31, at.X), Y = new(m.M12, m.M22, m.M32, at.Y), Z = new(m.M13, m.M23, m.M33, at.Z), Half = new(half, round), Colour = new(colour, paint), More = new(cover, shine, 0, 0) };
    }
    /// <summary>From one place to another. The mesh of a rod lies along Y.</summary>
    public static CraneShape Rod(Vector3 a, Vector3 b, float radius, Vector3 colour, int paint, float shine = 0)
    {
        var l = Vector3.Distance(a, b);
        var turn = Quaternion.Identity;
        if (l > 1e-6f)
        {
            var d = (b - a) / l;
            turn = d.Y < -0.9999f ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI) : Quaternion.Normalize(new(Vector3.Cross(Vector3.UnitY, d), 1 + d.Y));
        }
        return Of((a + b) / 2, turn, new(0, l / 2, 0), radius, colour, paint, -1, shine);
    }
    /// <summary>A colour as it is written, for the graphics card.</summary>
    public static Vector3 Lin(uint c) => new(MathF.Pow((c >> 16 & 255) / 255f, 2.2f), MathF.Pow((c >> 8 & 255) / 255f, 2.2f), MathF.Pow((c & 255) / 255f, 2.2f));
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct CraneFrameValues
{
    public Matrix4x4 ViewProj;
    public Vector4 Eye, Inside, GlowA, GlowB, Body, Aim, Shade, Fur, Place, RayX, RayY, RayZ, Claw;
    public fixed uint Marks[4];
    public fixed float RoomAt[32];
    public fixed float RoomGlow[32];
}

[StructLayout(LayoutKind.Sequential)]
internal struct CranePanelValues { public Vector4 Where, From, Tint, Shape, Screen; }

/// <summary>From where a picture was made that lies before the machines, in their room, and how much of it is still seen.</summary>
/// <param name="Lens">Half of what it shows at a distance of 1, from the middle to the top.</param>
/// <param name="Whole">The same of the picture of the distances, which is always 16 by 9.</param>
/// <param name="Scale">How large a metre of it is here.</param>
/// <param name="Middle">From here it gives way, as far as <paramref name="Reach"/>.</param>
/// <param name="Stays">How much of what is beside the machines is never taken away.</param>
/// <param name="Soft">How far out of focus it is, in parts of its height.</param>
internal readonly record struct CraneBackdrop(Vector3 Eye, Vector3 To, float Lens, float Whole, float Scale, Vector3 Middle, float Reach, float Seen, float Stays, float Soft)
{
    public const float Near = 2;
}

/// <summary>What there is to draw, sorted by its mesh.</summary>
internal sealed class CraneShapes
{
    public readonly List<CraneShape> Blocks = [], Rods = [], Plates = [], Cups = [], Domes = [], Panes = [], Sparks = [];
    /// <summary>How toys are bent and pressed in, see Bend in crane.hlsl. A toy says in More.Z where its part begins, or -1 for one that is as it was sewn.</summary>
    public readonly List<Vector4> Bends = [];
    public readonly List<CraneShape>[] Toys = [.. ToyModel.All.Select(_ => new List<CraneShape>())], Dolls = [.. ToyModel.All.Select(_ => new List<CraneShape>())];
    public void Clear() { foreach (var l in new[] { Blocks, Rods, Plates, Cups, Domes, Panes, Sparks }.Concat(Toys).Concat(Dolls)) l.Clear(); Bends.Clear(); }
}

/// <summary>Draws crane machines, on a window of its own or into a picture. Belongs to one thread.</summary>
internal sealed unsafe class CranePainter : IDisposable
{
    public const int CoverWide = 512, CoverHigh = 768, CoverLevels = 8, Covers = 48, SignWide = 1024, SignHigh = 256, SignLevels = 7, Signs = 9;
    /// <summary>The back of a case and its spine beside it, and the words that say what kind of case it is.</summary>
    public const int WrapWide = 640, WrapBack = 512, WrapHigh = 768, WrapLevels = 6, KindsSize = 1024, KindsLevels = 8;
    private const int Most = 6144, MostBends = 16384, Samples = 4, Glows = 5, Above = 1536;
    /// <summary>Where the programs are read from, and kept when they are made.</summary>
    public static Func<string> Source { get; set; } = () => { using var s = typeof(CranePainter).Assembly.GetManifestResourceStream("crane.hlsl")!; return new StreamReader(s).ReadToEnd(); };
    public static string? Kept { get; set; }

    private sealed record Mesh(ID3D11Buffer Points, ID3D11Buffer Corners, int Count) : IDisposable { public void Dispose() { Points.Dispose(); Corners.Dispose(); } }
    /// <summary>The triangles of all toys, sharp and coarse. They take a moment, and never change.</summary>
    private static readonly Lazy<Task<(CraneMesh Fine, CraneMesh Rough)[]>> ToyMeshes = new(() => Task.Run(() => ToyModel.All.AsParallel().AsOrdered().Select(t => (CraneMesh.Toy(t, 44), CraneMesh.Toy(t, 26))).ToArray()));
    public static void Prepare() => _ = ToyMeshes.Value;
    private static readonly string[] Places = ["PlaceThing", "PlaceAbove", "PlaceToy", "PlaceSpark", "PlaceWhole", "PlacePanel"];
    private static readonly string[] Shows = ["ShowThing", "ShowToy", "ShowCup", "ShowDome", "ShowSpark", "ShowRoom", "ShowOnce", "ShowBright", "ShowHalf", "ShowTwice", "ShowFinish", "ShowPanel", "ShowStill"];
    /// <summary>The programs, compiled or as they were kept.</summary>
    private static readonly object Compiling = new();
    private static Dictionary<string, byte[]> Codes()
    {
        lock (Compiling)
        {
            var source = Source();
            return Places.Select(n => (Name: n, Kind: "vs_5_0")).Concat(Shows.Select(n => (Name: n, Kind: "ps_5_0"))).AsParallel().ToDictionary(e => e.Name, e => Shaders.Made("crane", source, e.Name, e.Kind, Kept));
        }
    }
    /// <summary>Compiles them ahead, which takes a second or two after each new version, so that nobody waits for it later.</summary>
    public static void Compile() { if (Kept is not null) Codes(); }

    private readonly nint _window;
    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDXGISwapChain3? _chain;
    private readonly nint _free;
    private readonly Dictionary<string, ID3D11VertexShader> _place = [];
    private readonly Dictionary<string, ID3D11PixelShader> _show = [];
    private readonly ID3D11InputLayout _layout;
    private readonly ID3D11Buffer _frame, _draw, _panel, _things, _bends;
    private readonly ID3D11ShaderResourceView _thingsView, _bendsView, _aboveView, _coversView, _signsView, _wrapsView, _kindsView;
    private readonly ID3D11SamplerState _smooth, _fine, _under;
    private readonly ID3D11RasterizerState _solid, _flat, _over;
    private readonly ID3D11DepthStencilState _deep, _see, _no, _down;
    private readonly ID3D11BlendState _add, _mix, _hair;
    private readonly ID3D11Texture2D _above, _covers, _signs, _wraps, _kinds;
    private readonly ID3D11DepthStencilView _aboveTarget;
    private readonly Mesh _block, _rod, _plate;
    private readonly (Mesh Fine, Mesh Rough)[] _toys;

    private (int W, int H) _size, _sceneSize;
    private ID3D11Texture2D? _many, _depth, _scene, _own;
    private ID3D11RenderTargetView? _target, _sceneTarget, _onceTarget;
    private ID3D11DepthStencilView? _depthView;
    private ID3D11ShaderResourceView? _sceneView, _manyView;
    private readonly (ID3D11Texture2D Texture, ID3D11RenderTargetView Target, ID3D11ShaderResourceView View, int W, int H)[] _glow = new (ID3D11Texture2D, ID3D11RenderTargetView, ID3D11ShaderResourceView, int, int)[Glows];

    private readonly (ID3D11Query Whole, ID3D11Query From, ID3D11Query To, bool Asked)[] _clocks = new (ID3D11Query, ID3D11Query, ID3D11Query, bool)[4];
    private int _clock;
    /// <summary>What the graphics card took for a picture, some pictures ago, in ms.</summary>
    public double Took { get; private set; }
    public (int W, int H) Size => _size;

    /// <param name="window">Where to draw, or 0 for a picture that is only kept.</param>
    public CranePainter(nint window, int width = 1280, int height = 720)
    {
        _window = window;
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0], out _device!, out _context!).CheckError();
        _size = window == 0 ? (width, height) : Client();
        if (window != 0)
        {
            using var dxgi = _device.QueryInterface<IDXGIDevice1>();
            using var adapter = dxgi.GetAdapter();
            using var factory = adapter.GetParent<IDXGIFactory2>();
            using var chain = factory.CreateSwapChainForHwnd(_device, window, new SwapChainDescription1
            {
                Width = (uint)_size.W, Height = (uint)_size.H, Format = Format.B8G8R8A8_UNorm, BufferCount = 3, BufferUsage = Usage.RenderTargetOutput, SampleDescription = new(1, 0),
                SwapEffect = SwapEffect.FlipDiscard, Scaling = Scaling.Stretch, AlphaMode = AlphaMode.Ignore, Flags = SwapChainFlags.FrameLatencyWaitableObject,
            });
            factory.MakeWindowAssociation(window, WindowAssociationFlags.IgnoreAll);
            _chain = chain.QueryInterface<IDXGISwapChain3>();
            _chain.MaximumFrameLatency = 1; // One steers, so what is seen has to be what is now.
            _free = _chain.FrameLatencyWaitableObject;
        }

        // The programs are made beside each other, which only the very first visit notices.
        var codes = Codes();
        foreach (var n in Places) _place[n] = _device.CreateVertexShader(codes[n]);
        foreach (var n in Shows) _show[n] = _device.CreatePixelShader(codes[n]);
        _layout = _device.CreateInputLayout([new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0), new InputElementDescription("NORMAL", 0, Format.R32G32B32_Float, 12, 0), new InputElementDescription("COLOR", 0, Format.R32_UInt, 24, 0), new InputElementDescription("BLENDINDICES", 0, Format.R32_UInt, 28, 0)], codes["PlaceToy"]);
        ID3D11Buffer Constants(int size) => _device.CreateBuffer(new BufferDescription((uint)size, BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write));
        (_frame, _draw, _panel) = (Constants(sizeof(CraneFrameValues)), Constants(32), Constants(sizeof(CranePanelValues)));
        _things = _device.CreateBuffer(new BufferDescription((uint)(Most * sizeof(CraneShape)), BindFlags.ShaderResource, ResourceUsage.Dynamic, CpuAccessFlags.Write, ResourceOptionFlags.BufferStructured, (uint)sizeof(CraneShape)));
        _thingsView = _device.CreateShaderResourceView(_things);
        _bends = _device.CreateBuffer(new BufferDescription(MostBends * 16, BindFlags.ShaderResource, ResourceUsage.Dynamic, CpuAccessFlags.Write, ResourceOptionFlags.BufferStructured, 16));
        _bendsView = _device.CreateShaderResourceView(_bends);
        _smooth = _device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp));
        _fine = _device.CreateSamplerState(new SamplerDescription(Filter.Anisotropic, TextureAddressMode.Clamp, 0, 8));
        _under = _device.CreateSamplerState(new SamplerDescription(Filter.ComparisonMinMagMipLinear, TextureAddressMode.Clamp, 0, 1, ComparisonFunction.LessEqual));
        _solid = _device.CreateRasterizerState(new RasterizerDescription(CullMode.Back, FillMode.Solid) { FrontCounterClockwise = true, MultisampleEnable = true, DepthClipEnable = true });
        _flat = _device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { FrontCounterClockwise = true, MultisampleEnable = true, DepthClipEnable = true });
        _over = _device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { DepthClipEnable = false, DepthBias = 40, SlopeScaledDepthBias = 1.5f });
        _deep = _device.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.All, ComparisonFunction.GreaterEqual));
        _see = _device.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.GreaterEqual));
        _down = _device.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.All, ComparisonFunction.LessEqual));
        _no = _device.CreateDepthStencilState(DepthStencilDescription.None);
        _add = _device.CreateBlendState(new BlendDescription(Blend.One, Blend.One));
        _mix = _device.CreateBlendState(new BlendDescription(Blend.One, Blend.InverseSourceAlpha));
        _hair = _device.CreateBlendState(new BlendDescription(Blend.One, Blend.Zero) { AlphaToCoverageEnable = true });
        _above = _device.CreateTexture2D(new Texture2DDescription(Format.R16_Typeless, Above, Above, 1, 1, BindFlags.DepthStencil | BindFlags.ShaderResource));
        _aboveTarget = _device.CreateDepthStencilView(_above, new DepthStencilViewDescription(_above, DepthStencilViewDimension.Texture2D, Format.D16_UNorm));
        _aboveView = _device.CreateShaderResourceView(_above, new ShaderResourceViewDescription(_above, ShaderResourceViewDimension.Texture2D, Format.R16_UNorm));
        ID3D11Texture2D Array(int w, int h, int count, int levels) => _device.CreateTexture2D(new Texture2DDescription(Format.BC1_UNorm_SRgb, (uint)w, (uint)h, (uint)count, (uint)levels, BindFlags.ShaderResource));
        (_covers, _signs) = (Array(CoverWide, CoverHigh, Covers, CoverLevels), Array(SignWide, SignHigh, Signs, SignLevels));
        (_coversView, _signsView) = (_device.CreateShaderResourceView(_covers), _device.CreateShaderResourceView(_signs));
        (_wraps, _kinds) = (Array(WrapWide, WrapHigh, Covers, WrapLevels), Array(KindsSize, KindsSize, 1, KindsLevels));
        (_wrapsView, _kindsView) = (_device.CreateShaderResourceView(_wraps), _device.CreateShaderResourceView(_kinds));
        Mesh Made(CraneMesh m) => new(Fixed(m.Points, BindFlags.VertexBuffer), Fixed(m.Corners, BindFlags.IndexBuffer), m.Corners.Length);
        (_block, _rod, _plate) = (Made(CraneMesh.Block()), Made(CraneMesh.Rod()), Made(CraneMesh.Plate()));
        _toys = [.. ToyMeshes.Value.GetAwaiter().GetResult().Select(t => (Made(t.Fine), Made(t.Rough)))];
        for (var i = 0; i < _clocks.Length; i++) _clocks[i] = (_device.CreateQuery(QueryType.TimestampDisjoint), _device.CreateQuery(QueryType.Timestamp), _device.CreateQuery(QueryType.Timestamp), false);
    }

    private ID3D11Buffer Fixed<T>(T[] data, BindFlags kind) where T : unmanaged
    {
        fixed (T* p = data) return _device.CreateBuffer(new BufferDescription((uint)(data.Length * sizeof(T)), kind, ResourceUsage.Immutable), new SubresourceData((nint)p));
    }
    private void Write<T>(ID3D11Buffer to, in T data) where T : unmanaged
    {
        var map = _context.Map(to, MapMode.WriteDiscard);
        *(T*)map.DataPointer = data;
        _context.Unmap(to);
    }

    // ---- Pictures ----

    private void Blocks(ID3D11Texture2D to, int slot, byte[][] sizes, int width, int levels)
    {
        for (var i = 0; i < sizes.Length; i++) fixed (byte* p = sizes[i]) _context.UpdateSubresource(to, (uint)(slot * levels + i), null, (nint)p, (uint)((Math.Max(1, width >> i) + 3) / 4 * 8), 0);
    }
    /// <summary>The front of a prize, packed by <see cref="StoreBlocks"/>.</summary>
    public void Cover(int slot, byte[][] sizes) => Blocks(_covers, slot, sizes, CoverWide, CoverLevels);
    /// <summary>The back and the spine of the same prize, see <see cref="CraneWords.Wrap"/>.</summary>
    public void Wrap(int slot, byte[][] sizes) => Blocks(_wraps, slot, sizes, WrapWide, WrapLevels);
    public void Kinds(byte[][] sizes) => Blocks(_kinds, 0, sizes, KindsSize, KindsLevels);
    public void Sign(int slot, byte[][] sizes) => Blocks(_signs, slot, sizes, SignWide, SignLevels);

    public StoreSheet Sheet(StorePainting of)
    {
        var t = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm_SRgb, (uint)of.Width, (uint)of.Height, 1, 1, BindFlags.ShaderResource));
        fixed (byte* p = of.Pixels) _context.UpdateSubresource(t, 0, null, (nint)p, (uint)of.Width * 4, 0);
        return new(t, _device.CreateShaderResourceView(t), of.Width, of.Height);
    }

    // ---- A picture ----

    private (int W, int H) Client() { GetClientRect(_window, out var r); return (Math.Max(8, r.R), Math.Max(8, r.B)); }

    /// <summary>Waits until the screen has room for another picture.</summary>
    public void Wait() { if (!_has && _free != 0) WaitForSingleObjectEx(_free, 100, false); _has = true; }
    private bool _has; // Each picture takes one turn, or they would stand in line for good.

    /// <summary>Makes everything as large as the window is now. False when the graphics card is gone.</summary>
    public bool Fit(float scale)
    {
        var size = _window == 0 ? _size : Client();
        if (_target is null || size != _size)
        {
            _target?.Dispose();
            _target = null;
            if (_chain is null)
            {
                _own?.Dispose();
                _own = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_Typeless, (uint)size.W, (uint)size.H, 1, 1, BindFlags.RenderTarget));
                _target = _device.CreateRenderTargetView(_own, new RenderTargetViewDescription(_own, RenderTargetViewDimension.Texture2D, Format.B8G8R8A8_UNorm_SRgb));
            }
            else
            {
                if (size != _size)
                {
                    _context.ClearState();
                    _context.Flush();
                    if (_chain.ResizeBuffers(0, (uint)size.W, (uint)size.H, Format.Unknown, SwapChainFlags.FrameLatencyWaitableObject).Failure) return false;
                    _size = size;
                }
                using var back = _chain.GetBuffer<ID3D11Texture2D>(0);
                _target = _device.CreateRenderTargetView(back, new RenderTargetViewDescription(back, RenderTargetViewDimension.Texture2D, Format.B8G8R8A8_UNorm_SRgb));
            }
        }
        var inside = (W: Math.Max(64, (int)(size.W * scale)), H: Math.Max(64, (int)(size.H * scale)));
        if (_many is not null && inside == _sceneSize) return true;
        Let();
        _sceneSize = inside;
        var (w, h) = ((uint)inside.W, (uint)inside.H);
        _many = _device.CreateTexture2D(new Texture2DDescription(Format.R11G11B10_Float, w, h, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource, sampleCount: Samples));
        _sceneTarget = _device.CreateRenderTargetView(_many);
        _depth = _device.CreateTexture2D(new Texture2DDescription(Format.D32_Float, w, h, 1, 1, BindFlags.DepthStencil, sampleCount: Samples));
        _depthView = _device.CreateDepthStencilView(_depth);
        _manyView = _device.CreateShaderResourceView(_many);
        _scene = _device.CreateTexture2D(new Texture2DDescription(Format.R11G11B10_Float, w, h, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource));
        _onceTarget = _device.CreateRenderTargetView(_scene);
        _sceneView = _device.CreateShaderResourceView(_scene);
        for (var i = 0; i < Glows; i++)
        {
            (w, h) = (Math.Max(1, w / 2), Math.Max(1, h / 2));
            var t = _device.CreateTexture2D(new Texture2DDescription(Format.R11G11B10_Float, w, h, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource));
            _glow[i] = (t, _device.CreateRenderTargetView(t), _device.CreateShaderResourceView(t), (int)w, (int)h);
        }
        return true;
    }

    /// <summary>Gives back what only a picture that is being drawn needs. In 4K that is most of the memory.</summary>
    public void Let()
    {
        _manyView?.Dispose(); _onceTarget?.Dispose(); (_manyView, _onceTarget) = (null, null);
        _sceneTarget?.Dispose(); _many?.Dispose(); _depthView?.Dispose(); _depth?.Dispose(); _sceneView?.Dispose(); _scene?.Dispose();
        (_sceneTarget, _many, _depthView, _depth, _sceneView, _scene) = (null, null, null, null, null, null);
        foreach (var g in _glow) { g.View?.Dispose(); g.Target?.Dispose(); g.Texture?.Dispose(); }
        Array.Clear(_glow);
    }

    /// <summary>The driver gives back what it only kept for the next time.</summary>
    public void Rest()
    {
        Let();
        _context.ClearState();
        _context.Flush();
        using var dxgi = _device.QueryInterfaceOrNull<IDXGIDevice3>();
        dxgi?.Trim();
    }

    private void Bind()
    {
        _context.IASetInputLayout(_layout);
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _context.VSSetConstantBuffers(0, [_frame, _draw, _panel]);
        _context.PSSetConstantBuffers(0, [_frame, _draw, _panel]);
        _context.VSSetShaderResource(0, _thingsView);
        _context.VSSetShaderResource(7, _bendsView);
        _context.PSSetShaderResources(0, [_thingsView, _aboveView, _coversView, _signsView]);
        _context.PSSetShaderResources(8, [_wrapsView, _kindsView]);
        _context.PSSetSamplers(0, [_smooth, _fine, _under]);
        _context.OMSetRenderTargets(_sceneTarget!, _depthView);
        _context.RSSetViewport(0, 0, _sceneSize.W, _sceneSize.H);
    }

    /// <summary>A new picture, with the room in it.</summary>
    /// <param name="frame">Of any of the machines: only the room and the eye count.</param>
    /// <param name="plain">Nothing but this colour, instead of the room.</param>
    public void Begin(in CraneFrameValues frame, Vector3? plain = null)
    {
        ref var clock = ref _clocks[_clock];
        if (clock.Asked && _context.GetData(clock.Whole, AsyncGetDataFlags.None, out QueryDataTimestampDisjoint d) && _context.GetData(clock.From, AsyncGetDataFlags.None, out ulong from) && _context.GetData(clock.To, AsyncGetDataFlags.None, out ulong to) && !d.Disjoint)
            Took = (to - from) * 1000.0 / d.Frequency;
        _context.Begin(clock.Whole);
        _context.End(clock.From);
        _context.ClearDepthStencilView(_depthView!, DepthStencilClearFlags.Depth, 0, 0);
        Write(_frame, frame);
        Bind();
        if (plain is { } c) _context.ClearRenderTargetView(_sceneTarget!, new Color4(c.X, c.Y, c.Z, 1)); else Whole("ShowRoom");
    }

    private void Whole(string show, ID3D11BlendState? blend = null)
    {
        _context.IASetInputLayout(null);
        _context.RSSetState(_flat);
        _context.OMSetDepthStencilState(_no);
        _context.OMSetBlendState(blend);
        _context.VSSetShader(_place["PlaceWhole"]);
        _context.PSSetShader(_show[show]);
        _context.Draw(3, 0);
        _context.IASetInputLayout(_layout);
    }

    private CraneShape* _to;
    private int _used;
    private (int First, int Count) Put(List<CraneShape> all)
    {
        var n = Math.Min(all.Count, Most - _used);
        CollectionsMarshal.AsSpan(all)[..n].CopyTo(new Span<CraneShape>(_to + _used, n));
        _used += n;
        return (_used - n, n);
    }

    private void Draw(Mesh mesh, (int First, int Count) what, int reach, int layers = 0, bool free = false, int bends = 0)
    {
        if (what.Count == 0) return;
        Write(_draw, ((uint)what.First, (uint)layers, (float)reach, free ? 1u : 0u, new Vector4(bends, 0, 0, 0)));
        _context.IASetVertexBuffer(0, mesh.Points, (uint)sizeof(CraneVertex));
        _context.IASetIndexBuffer(mesh.Corners, Format.R32_UInt, 0);
        _context.DrawIndexedInstanced((uint)mesh.Count, (uint)(what.Count * Math.Max(1, layers == 99 ? 1 : layers)), 0, 0, 0);
    }

    /// <summary>One machine.</summary>
    /// <param name="inside">What lies under its lamps and throws shadows.</param>
    /// <param name="outside">The machine itself, and what hangs before it.</param>
    /// <param name="layers">Of the fur of its toys.</param>
    public void Machine(in CraneFrameValues frame, CraneShapes inside, CraneShapes outside, int layers)
    {
        Write(_frame, frame);
        var map = _context.Map(_things, MapMode.WriteDiscard);
        _to = (CraneShape*)map.DataPointer;
        _used = 0;
        var sets = new[] { inside, outside }.Select(s => (Blocks: Put(s.Blocks), Rods: Put(s.Rods), Plates: Put(s.Plates), Cups: Put(s.Cups), Domes: Put(s.Domes), Panes: Put(s.Panes), Sparks: Put(s.Sparks), Toys: s.Toys.Select(Put).ToArray(), Dolls: s.Dolls.Select(Put).ToArray())).ToArray();
        _context.Unmap(_things);
        var bent = Math.Min(inside.Bends.Count, MostBends);
        if (inside.Bends.Count + outside.Bends.Count > 0)
        {
            var more = _context.Map(_bends, MapMode.WriteDiscard);
            CollectionsMarshal.AsSpan(inside.Bends)[..bent].CopyTo(new Span<Vector4>((Vector4*)more.DataPointer, bent));
            var rest = Math.Min(outside.Bends.Count, MostBends - bent);
            CollectionsMarshal.AsSpan(outside.Bends)[..rest].CopyTo(new Span<Vector4>((Vector4*)more.DataPointer + bent, rest));
            _context.Unmap(_bends);
        }
        var ins = sets[0];

        // From above.
        _context.PSUnsetShaderResource(1);
        _context.OMSetRenderTargets([], _aboveTarget);
        _context.ClearDepthStencilView(_aboveTarget, DepthStencilClearFlags.Depth, 1, 0);
        _context.RSSetViewport(0, 0, Above, Above);
        _context.RSSetState(_over);
        _context.OMSetDepthStencilState(_down);
        _context.OMSetBlendState(null);
        _context.VSSetShader(_place["PlaceAbove"]);
        _context.PSSetShader(null);
        Draw(_block, ins.Blocks, 0);
        Draw(_rod, ins.Rods, 1);
        Draw(_plate, ins.Plates, 2);
        Draw(_rod, ins.Cups, 1, 99);
        for (var i = 0; i < _toys.Length; i++) { Draw(_toys[i].Rough, ins.Toys[i], 3); Draw(_toys[i].Rough, ins.Dolls[i], 3); }

        Bind();
        _context.OMSetDepthStencilState(_deep);
        for (var k = 0; k < 2; k++)
        {
            var (s, free, from) = (sets[k], k == 1, k == 1 ? bent : 0);
            _context.RSSetState(_solid);
            _context.VSSetShader(_place["PlaceThing"]);
            _context.PSSetShader(_show["ShowThing"]);
            Draw(_block, s.Blocks, 0, free: free);
            Draw(_rod, s.Rods, 1, free: free);
            _context.RSSetState(_flat);
            Draw(_plate, s.Plates, 2, free: free);
            _context.PSSetShader(_show["ShowCup"]);
            Draw(_rod, s.Cups, 1, free: free);
            _context.RSSetState(_solid);
            _context.VSSetShader(_place["PlaceToy"]);
            _context.PSSetShader(_show["ShowToy"]);
            for (var i = 0; i < _toys.Length; i++) { Draw(_toys[i].Fine, s.Toys[i], 3, free: free, bends: from); Draw(_toys[i].Rough, s.Dolls[i], 3, free: free); }
            if (layers == 0) continue;
            _context.OMSetBlendState(_hair);
            for (var i = 0; i < _toys.Length; i++) Draw(_toys[i].Rough, s.Toys[i], 3, layers, free, from);
            _context.OMSetBlendState(null);
        }

        // What one looks through, and lights.
        _context.OMSetDepthStencilState(_see);
        for (var k = 0; k < 2; k++)
        {
            var (s, free) = (sets[k], k == 1);
            _context.RSSetState(_solid);
            _context.OMSetBlendState(_mix);
            _context.VSSetShader(_place["PlaceThing"]);
            _context.PSSetShader(_show["ShowDome"]);
            Draw(_rod, s.Domes, 1, free: free);
            Draw(_block, s.Panes, 0, free: free);
            if (s.Sparks.Count == 0) continue;
            Write(_draw, ((uint)s.Sparks.First, 0u, 0f, 0u, default(Vector4)));
            _context.RSSetState(_flat);
            _context.OMSetBlendState(_add);
            _context.IASetInputLayout(null);
            _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
            _context.VSSetShader(_place["PlaceSpark"]);
            _context.PSSetShader(_show["ShowSpark"]);
            _context.DrawInstanced(4, (uint)s.Sparks.Count, 0, 0);
            _context.IASetInputLayout(_layout);
            _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        }
    }

    /// <param name="seen">0 is dark.</param>
    /// <param name="bare">Without the shine, and the same everywhere.</param>
    private StoreSheet? _still;
    private ID3D11Texture2D? _far;
    private ID3D11ShaderResourceView? _farView;
    /// <summary>What was on the screen before the machines, and how near all in it is: red is <see cref="CraneBackdrop.Near"/> through the distance.</summary>
    public void Still(StorePainting? picture, StorePainting? near)
    {
        _still?.Dispose(); _farView?.Dispose(); _far?.Dispose();
        (_still, _far, _farView) = (null, null, null);
        if (picture is null || near is null) return;
        _still = Sheet(picture);
        _far = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)near.Width, (uint)near.Height, 1, 1, BindFlags.ShaderResource));
        fixed (byte* p = near.Pixels) _context.UpdateSubresource(_far, 0, null, (nint)p, (uint)near.Width * 4, 0);
        _farView = _device.CreateShaderResourceView(_far);
    }

    public void End(IReadOnlyList<StorePanel> panels, float seen, bool bare = false, CraneBackdrop? before = null)
    {
        _context.OMSetRenderTargets(_onceTarget!);
        _context.PSSetShaderResource(6, _manyView!);
        Whole("ShowOnce");
        _context.PSUnsetShaderResource(6);
        // What is very bright shines over what is beside it.
        void Pass(string show, ID3D11ShaderResourceView from, (int W, int H) of, ID3D11RenderTargetView to, (int W, int H) size)
        {
            _context.PSUnsetShaderResource(4);
            _context.OMSetRenderTargets(to);
            _context.RSSetViewport(0, 0, size.W, size.H);
            _context.PSSetShaderResource(4, from);
            Write(_panel, new CranePanelValues { Screen = new(0, 0, 1f / of.W, 1f / of.H) });
            Whole(show);
        }
        Pass("ShowBright", _sceneView!, _sceneSize, _glow[0].Target, (_glow[0].W, _glow[0].H));
        for (var i = 1; i < Glows; i++) Pass("ShowHalf", _glow[i - 1].View, (_glow[i - 1].W, _glow[i - 1].H), _glow[i].Target, (_glow[i].W, _glow[i].H));
        for (var i = Glows - 1; i > 0; i--)
        {
            _context.PSUnsetShaderResource(4);
            _context.OMSetRenderTargets(_glow[i - 1].Target);
            _context.RSSetViewport(0, 0, _glow[i - 1].W, _glow[i - 1].H);
            _context.PSSetShaderResource(4, _glow[i].View);
            Write(_panel, new CranePanelValues { Screen = new(0, 0, 1f / _glow[i].W, 1f / _glow[i].H) });
            _context.IASetInputLayout(null);
            _context.OMSetBlendState(_add);
            _context.VSSetShader(_place["PlaceWhole"]);
            _context.PSSetShader(_show["ShowTwice"]);
            _context.Draw(3, 0);
        }
        _context.PSUnsetShaderResource(4);
        _context.OMSetRenderTargets(_target!);
        _context.RSSetViewport(0, 0, _size.W, _size.H);
        _context.PSSetShaderResource(4, _sceneView!);
        _context.PSSetShaderResource(5, _glow[0].View);
        Write(_panel, new CranePanelValues { Tint = new(bare ? 1 : 0, 0, 0, seen), Screen = new(0, 0, 1f / _size.W, 1f / _size.H) });
        Whole("ShowFinish");
        _context.PSUnsetShaderResource(5);
        if (before is { } b && _still is not null)
        {
            _context.PSSetShaderResource(4, _still.View);
            _context.PSSetShaderResource(10, _farView!);
            Write(_panel, new CranePanelValues { Where = new(b.Eye, b.Lens), From = new(b.To, b.Reach), Tint = new(b.Middle, b.Seen), Shape = new((float)_size.W / _size.H, 0, CraneBackdrop.Near * b.Scale, b.Lens / b.Whole), Screen = new(b.Stays, b.Soft, 0, 0) });
            Whole("ShowStill", _mix);
        }

        _context.IASetInputLayout(null);
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
        _context.OMSetBlendState(_mix);
        _context.VSSetShader(_place["PlacePanel"]);
        _context.PSSetShader(_show["ShowPanel"]);
        foreach (var p in panels)
        {
            if (p.Seen <= 0.002f || p.Shape == 0 && p.Sheet is null) continue;
            Write(_panel, new CranePanelValues { Where = p.Where, Tint = new(p.Colour, p.Seen), Shape = new(p.Shape, p.Round, 0, 0), Screen = new(0, 0, 1f / _size.W, 1f / _size.H) });
            if (p.Sheet is { } sheet) _context.PSSetShaderResource(4, sheet.View);
            _context.Draw(4, 0);
        }
        _context.PSUnsetShaderResource(4);
        ref var clock = ref _clocks[_clock];
        _context.End(clock.To);
        _context.End(clock.Whole);
        clock.Asked = true;
        _clock = (_clock + 1) % _clocks.Length;
    }

    public bool Present() { _has = false; if (_chain is null) { _context.Flush(); return true; } return _chain.Present(1, PresentFlags.None).Success; }

    /// <summary>What was drawn, before it is presented.</summary>
    public StorePainting Photo()
    {
        using var back = _chain?.GetBuffer<ID3D11Texture2D>(0);
        using var copy = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)_size.W, (uint)_size.H, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        _context.CopyResource(copy, back ?? _own!);
        var map = _context.Map(copy, 0, MapMode.Read);
        var all = new byte[_size.W * _size.H * 4];
        for (var y = 0; y < _size.H; y++) new Span<byte>((byte*)map.DataPointer + y * map.RowPitch, _size.W * 4).CopyTo(all.AsSpan(y * _size.W * 4));
        _context.Unmap(copy, 0);
        return new(all, _size.W, _size.H);
    }

    public void Dispose()
    {
        Let();
        foreach (var c in _clocks) { c.Whole.Dispose(); c.From.Dispose(); c.To.Dispose(); }
        foreach (var t in _toys) { t.Fine.Dispose(); t.Rough.Dispose(); }
        foreach (var o in new IDisposable?[] { _block, _rod, _plate, _thingsView, _things, _bendsView, _bends, _frame, _draw, _panel, _aboveView, _aboveTarget, _above, _coversView, _covers, _signsView, _signs, _wrapsView, _wraps, _kindsView, _kinds, _smooth, _fine, _under, _solid, _flat, _over, _deep, _see, _no, _down, _add, _mix, _hair, _layout, _target, _own }.Concat(_place.Values).Concat(_show.Values)) o?.Dispose();
        _context.ClearState();
        _context.Flush();
        if (_free != 0) CloseHandle(_free);
        _chain?.Dispose();
        _context.Dispose();
        _device.Dispose();
    }

    private struct Box { public int L, T, R, B; }
    [DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Box r);
    [DllImport("kernel32")] private static extern uint WaitForSingleObjectEx(nint handle, uint ms, bool alertable);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint handle);
}
