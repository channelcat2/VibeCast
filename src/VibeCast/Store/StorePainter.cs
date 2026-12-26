using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using VibeCast.Core;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace VibeCast;

/// <summary>One box as the graphics card wants it, see Case in store.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct StoreCase
{
    public Vector4 X, Y, Z;
    /// <summary>The places of its sharp and its small picture, or -1, and how far each has come in.</summary>
    public Vector4 Slots;
    /// <summary>The colour while there is no picture, and how far the large picture of the held one has come in.</summary>
    public Vector4 Tint;
    /// <summary>One that is free, whether it stands in a shelf, how much it is picked, and whether it is in the hand.</summary>
    public Vector4 More;
    /// <summary>Half of its size, and how round its edges are.</summary>
    public Vector4 Half;
    /// <summary>What kind of box it is, which part of an open one (1 its lid, 2 what lies under it), a number of its own, and how much of the light for reading is on it while it is held.</summary>
    public Vector4 Kind;

    /// <summary>A whole box of this kind.</summary>
    public void Form(StoreFormat f, float own) => (Half, Kind) = (new(f.Wide / 2, f.High / 2, f.Deep / 2, f.Round), new((int)f.Medium, 0, own, 0));

    public void Put(in Matrix4x4 m)
    {
        X = new(m.M11, m.M21, m.M31, m.M41);
        Y = new(m.M12, m.M22, m.M32, m.M42);
        Z = new(m.M13, m.M23, m.M33, m.M43);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct StoreFrameValues { public Matrix4x4 ViewProj; public Vector4 Eye, Size, VolMin, VolInv, Room, Lamps, Mood, Spot, TvAt, TvHalf, TvLight; public fixed float Feet[8 * 4]; }

/// <summary>Something in the picture that moves as a whole: which one, where it is, and what its surfaces are told, see Own in store.hlsl.</summary>
internal readonly record struct StoreProp(StoreSolid Solid, Matrix4x4 At, Vector4 Own = default);

/// <summary>The screen of a television, and the light that comes from it: its middle, half its size, and its colour. How bright all other lamps are.</summary>
internal readonly record struct StoreTv(Vector3 At, Vector2 Half, Vector3 Light, float Lamps = 1);

/// <summary>Surfaces that are on the graphics card.</summary>
internal sealed record StoreSolid(ID3D11Buffer Points, ID3D11Buffer Corners, int Count) : IDisposable { public void Dispose() { Points.Dispose(); Corners.Dispose(); } }

/// <summary>One of the places that can be drawn: the store itself, or the room where films are watched.</summary>
internal sealed record StorePlaceDrawn(StoreSolid Solid, ID3D11ShaderResourceView[] Light, Vector3 Size, Vector4 Lamps) : IDisposable { public void Dispose() { Solid.Dispose(); foreach (var l in Light) l.Dispose(); } }

/// <summary>Draws the video store on a window of its own. Belongs to one thread.</summary>
internal sealed unsafe class StorePainter : IDisposable
{
    public const int NearWide = 256, NearHigh = 384, NearSlots = 512, NearLevels = 7, FarWide = 64, FarHigh = 96, FarSlots = 2048, FarLevels = 5;
    public const int SignWide = 1024, SignHigh = 256, SignLevels = 7, PosterWide = 512, PosterHigh = 768, PosterLevels = 8, Most = 8192;
    private const int Samples = 4;

    private readonly nint _window;
    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDXGISwapChain3 _chain;
    private readonly nint _free;
    private readonly ID3D11VertexShader _placeWall, _placeCase, _placeGlow, _placeWhole, _placePanel;
    private readonly ID3D11PixelShader _showWall, _showCase, _showGlow, _showShade, _showWhole, _showPanel;
    private readonly ID3D11InputLayout _layout;
    private readonly ID3D11Buffer _frame, _draw, _panel, _cases;
    private readonly ID3D11ShaderResourceView _casesView;
    private readonly ID3D11SamplerState _smooth, _fine;
    private readonly ID3D11RasterizerState _solid, _flat;
    private readonly ID3D11DepthStencilState _deep, _see, _no;
    private readonly ID3D11BlendState _add, _over, _less;
    private readonly ID3D11Texture2D _near, _far, _posters;
    private ID3D11Texture2D? _signs;
    private readonly ID3D11ShaderResourceView _nearView, _farView, _postersView;
    private ID3D11ShaderResourceView? _signsView;
    private readonly StorePlaceDrawn?[] _places = new StorePlaceDrawn?[2];
    private readonly StoreSolid _case, _caseFine;
    private readonly List<StoreSolid> _solids = [];
    private StoreSheet? _marks, _backdrop;
    private readonly StoreSheet?[] _held = new StoreSheet?[3];
    private StoreFrameValues _values;
    private StoreFigures? _figures;
    private Task<(byte[] Place, byte[] Show)>? _figureCode;

    private (int W, int H) _size, _sceneSize;
    private ID3D11RenderTargetView? _target, _sceneTarget;
    private ID3D11Texture2D? _many, _depth, _scene;
    private ID3D11DepthStencilView? _depthView;
    private ID3D11ShaderResourceView? _sceneView;

    private readonly (ID3D11Query Whole, ID3D11Query From, ID3D11Query To, bool Asked)[] _clocks = new (ID3D11Query, ID3D11Query, ID3D11Query, bool)[4];
    private int _clock;
    /// <summary>What the graphics card took for a picture, some pictures ago, in ms.</summary>
    public double Took { get; private set; }
    public (int W, int H) Size => _size;

    public StorePainter(nint window)
    {
        _window = window;
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0], out _device!, out _context!).CheckError();
        using var dxgi = _device.QueryInterface<IDXGIDevice1>();
        using var adapter = dxgi.GetAdapter();
        using var factory = adapter.GetParent<IDXGIFactory2>();
        _size = Client();
        using var chain = factory.CreateSwapChainForHwnd(_device, window, new SwapChainDescription1
        {
            Width = (uint)_size.W, Height = (uint)_size.H, Format = Format.B8G8R8A8_UNorm, BufferCount = 3, BufferUsage = Usage.RenderTargetOutput, SampleDescription = new(1, 0),
            SwapEffect = SwapEffect.FlipDiscard, Scaling = Scaling.Stretch, AlphaMode = AlphaMode.Ignore, Flags = SwapChainFlags.FrameLatencyWaitableObject,
        });
        factory.MakeWindowAssociation(window, WindowAssociationFlags.IgnoreAll);
        _chain = chain.QueryInterface<IDXGISwapChain3>();
        _chain.MaximumFrameLatency = 2; // One more picture may wait, which hides small delays.
        _free = _chain.FrameLatencyWaitableObject;

        var wall = Code("PlaceWall", "vs_5_0");
        _placeWall = _device.CreateVertexShader(wall);
        _placeCase = _device.CreateVertexShader(Code("PlaceCase", "vs_5_0"));
        _placeGlow = _device.CreateVertexShader(Code("PlaceGlow", "vs_5_0"));
        _placeWhole = _device.CreateVertexShader(Code("PlaceWhole", "vs_5_0"));
        _placePanel = _device.CreateVertexShader(Code("PlacePanel", "vs_5_0"));
        _showWall = _device.CreatePixelShader(Code("ShowWall", "ps_5_0"));
        _showCase = _device.CreatePixelShader(Code("ShowCase", "ps_5_0"));
        _showGlow = _device.CreatePixelShader(Code("ShowGlow", "ps_5_0"));
        _showShade = _device.CreatePixelShader(Code("ShowShade", "ps_5_0"));
        _showWhole = _device.CreatePixelShader(Code("ShowWhole", "ps_5_0"));
        _showPanel = _device.CreatePixelShader(Code("ShowPanel", "ps_5_0"));
        _layout = _device.CreateInputLayout([
            new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0), new InputElementDescription("NORMAL", 0, Format.R32G32B32_Float, 12, 0),
            new InputElementDescription("TEXCOORD", 0, Format.R32G32_Float, 24, 0), new InputElementDescription("TEXCOORD", 1, Format.R8G8B8A8_UInt, 32, 0)], wall);
        ID3D11Buffer Constants(int size) => _device.CreateBuffer(new BufferDescription((uint)size, BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write));
        (_frame, _draw, _panel) = (Constants(sizeof(StoreFrameValues)), Constants(sizeof(DrawValues)), Constants(sizeof(StorePanelValues)));
        _cases = _device.CreateBuffer(new BufferDescription((uint)(Most * sizeof(StoreCase)), BindFlags.ShaderResource, ResourceUsage.Dynamic, CpuAccessFlags.Write, ResourceOptionFlags.BufferStructured, (uint)sizeof(StoreCase)));
        _casesView = _device.CreateShaderResourceView(_cases);
        _smooth = _device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp));
        _fine = _device.CreateSamplerState(new SamplerDescription(Filter.Anisotropic, TextureAddressMode.Clamp, 0, 8));
        _solid = _device.CreateRasterizerState(new RasterizerDescription(CullMode.Back, FillMode.Solid) { FrontCounterClockwise = true, MultisampleEnable = true, DepthClipEnable = true });
        _flat = _device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { MultisampleEnable = true, DepthClipEnable = true });
        _deep = _device.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.All, ComparisonFunction.GreaterEqual));
        _see = _device.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.GreaterEqual));
        _no = _device.CreateDepthStencilState(DepthStencilDescription.None);
        _add = _device.CreateBlendState(new BlendDescription(Blend.One, Blend.One));
        _over = _device.CreateBlendState(new BlendDescription(Blend.One, Blend.InverseSourceAlpha));
        _less = _device.CreateBlendState(new BlendDescription(Blend.Zero, Blend.InverseSourceAlpha));
        ID3D11Texture2D Array(int w, int h, int count, int levels) => _device.CreateTexture2D(new Texture2DDescription(Format.BC1_UNorm_SRgb, (uint)w, (uint)h, (uint)count, (uint)levels, BindFlags.ShaderResource));
        (_near, _far, _posters) = (Array(NearWide, NearHigh, NearSlots, NearLevels), Array(FarWide, FarHigh, FarSlots, FarLevels), Array(PosterWide, PosterHigh, StoreBuilding.Posters, PosterLevels));
        (_nearView, _farView, _postersView) = (_device.CreateShaderResourceView(_near), _device.CreateShaderResourceView(_far), _device.CreateShaderResourceView(_posters));
        (_case, _caseFine) = (Bring(StoreBuilding.Case(1)), Bring(StoreBuilding.Case(5)));
        for (var i = 0; i < _clocks.Length; i++) _clocks[i] = (_device.CreateQuery(QueryType.TimestampDisjoint), _device.CreateQuery(QueryType.Timestamp), _device.CreateQuery(QueryType.Timestamp), false);
    }

    private ID3D11Buffer Fixed<T>(Span<T> data, BindFlags kind) where T : unmanaged
    {
        fixed (T* p = data) return _device.CreateBuffer(new BufferDescription((uint)(data.Length * sizeof(T)), kind, ResourceUsage.Immutable), new SubresourceData((nint)p));
    }

    private void Write<T>(ID3D11Buffer to, ReadOnlySpan<T> data) where T : unmanaged
    {
        var map = _context.Map(to, MapMode.WriteDiscard);
        data.CopyTo(new Span<T>((void*)map.DataPointer, data.Length));
        _context.Unmap(to);
    }

    // ---- What is in the store ----

    private StoreSolid Bring(StoreMesh m) => new(Fixed(CollectionsMarshal.AsSpan(m.Points), BindFlags.VertexBuffer), Fixed(CollectionsMarshal.AsSpan(m.Corners), BindFlags.IndexBuffer), m.Corners.Count);
    /// <summary>Something that is drawn as a <see cref="StoreProp"/>. It stays for as long as this painter.</summary>
    public StoreSolid Solid(StoreMesh m) { var s = Bring(m); _solids.Add(s); return s; }

    /// <summary>Room for so many signs.</summary>
    public void Signs(int many)
    {
        _signsView?.Dispose(); _signs?.Dispose();
        _signs = _device.CreateTexture2D(new Texture2DDescription(Format.BC1_UNorm_SRgb, SignWide, SignHigh, (uint)Math.Max(2, many), SignLevels, BindFlags.ShaderResource));
        _signsView = _device.CreateShaderResourceView(_signs);
    }

    /// <summary>What can be drawn: 0 is the store, 1 the room where films are watched.</summary>
    public void Take(int which, StoreMesh mesh, StoreLight light, Vector4 lamps)
    {
        _places[which]?.Dispose();
        var views = new ID3D11ShaderResourceView[3];
        for (var i = 0; i < 3; i++)
        {
            var (x, y, z) = light.Count;
            fixed (Half* p = light.Light[i])
            {
                using var t = _device.CreateTexture3D(new Texture3DDescription(Format.R16G16B16A16_Float, (uint)x, (uint)y, (uint)z, 1, BindFlags.ShaderResource, ResourceUsage.Immutable), [new SubresourceData((nint)p, (uint)x * 8, (uint)(x * y * 8))]);
                views[i] = _device.CreateShaderResourceView(t);
            }
        }
        _places[which] = new(Bring(mesh), views, light.Size, lamps);
    }

    private void Blocks(ID3D11Texture2D to, int slot, byte[][] sizes, int width, int levels)
    {
        for (var i = 0; i < sizes.Length; i++) fixed (byte* p = sizes[i]) _context.UpdateSubresource(to, (uint)(slot * levels + i), null, (nint)p, (uint)((Math.Max(1, width >> i) + 3) / 4 * 8), 0);
    }
    public void Near(int slot, byte[][] sizes) => Blocks(_near, slot, sizes, NearWide, NearLevels);
    public void Far(int slot, byte[][] sizes) => Blocks(_far, slot, sizes, FarWide, FarLevels);
    public void Sign(int slot, byte[][] sizes) { if (_signs is not null) Blocks(_signs, slot, sizes, SignWide, SignLevels); }
    public void Poster(int slot, byte[][] sizes) => Blocks(_posters, slot, sizes, PosterWide, PosterLevels);

    /// <summary>What the boxes say about their kind, and the picture behind the menu of a disc.</summary>
    public void Marks(StoreSheet sheet) { _marks?.Dispose(); _marks = sheet; }
    public void Backdrop(StoreSheet? sheet) { _backdrop?.Dispose(); _backdrop = sheet; }

    /// <summary>The large pictures of the box in the hand: 0 its front, 1 its back, 2 its side.</summary>
    public void Held(int which, StoreSheet? sheet) { _held[which]?.Dispose(); _held[which] = sheet; }

    /// <param name="sizes">With smaller sizes, for something that is seen from the side or from far away.</param>
    public StoreSheet Sheet(byte[] pixels, int width, int height, bool sizes = false)
    {
        var t = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm_SRgb, (uint)width, (uint)height, 1, sizes ? 0u : 1u, BindFlags.ShaderResource | (sizes ? BindFlags.RenderTarget : 0), miscFlags: sizes ? ResourceOptionFlags.GenerateMips : 0));
        var view = _device.CreateShaderResourceView(t);
        fixed (byte* p = pixels) _context.UpdateSubresource(t, 0, null, (nint)p, (uint)width * 4, 0);
        if (sizes) _context.GenerateMips(view);
        return new(t, view, width, height);
    }

    // ---- A picture ----

    private (int W, int H) Client() { GetClientRect(_window, out var r); return (Math.Max(8, r.R), Math.Max(8, r.B)); }

    /// <summary>Waits until the screen has room for another picture.</summary>
    public void Wait() { if (!_has) WaitForSingleObjectEx(_free, 100, false); _has = true; }
    private bool _has; // Each picture takes one turn, or they would stand in line for good.

    /// <summary>Makes everything as large as the window is now. False when the graphics card is gone.</summary>
    public bool Fit(float scale)
    {
        var size = Client();
        if (_target is null || size != _size)
        {
            _target?.Dispose();
            _target = null;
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
        var inside = (W: Math.Max(8, (int)(size.W * scale)), H: Math.Max(8, (int)(size.H * scale)));
        if (_many is not null && inside == _sceneSize) return true;
        Let();
        _sceneSize = inside;
        var (w, h) = ((uint)inside.W, (uint)inside.H);
        _many = _device.CreateTexture2D(new Texture2DDescription(Format.R8G8B8A8_UNorm_SRgb, w, h, 1, 1, BindFlags.RenderTarget, sampleCount: Samples));
        _sceneTarget = _device.CreateRenderTargetView(_many);
        _depth = _device.CreateTexture2D(new Texture2DDescription(Format.D32_Float, w, h, 1, 1, BindFlags.DepthStencil, sampleCount: Samples));
        _depthView = _device.CreateDepthStencilView(_depth);
        _scene = _device.CreateTexture2D(new Texture2DDescription(Format.R8G8B8A8_UNorm_SRgb, w, h, 1, 1, BindFlags.ShaderResource));
        _sceneView = _device.CreateShaderResourceView(_scene);
        return true;
    }

    /// <summary>Gives back what only a picture that is being drawn needs. In 4K that is most of the memory.</summary>
    public void Let()
    {
        _sceneTarget?.Dispose(); _many?.Dispose(); _depthView?.Dispose(); _depth?.Dispose(); _sceneView?.Dispose(); _scene?.Dispose();
        (_sceneTarget, _many, _depthView, _depth, _sceneView, _scene) = (null, null, null, null, null, null);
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

    /// <summary>The characters in the next picture, and where they stand.</summary>
    public void People(IReadOnlyList<StoreShown> all, IEnumerable<Vector4> feet)
    {
        _people = all;
        fixed (float* f = _values.Feet)
        {
            var to = new Span<Vector4>(f, 8);
            to.Clear();
            var i = 0;
            foreach (var one in feet.Take(8)) to[i++] = one;
        }
        if (all.Count == 0 || _figures is not null) return;
        _figureCode ??= Task.Run(() => (Code("PlaceFigure", "vs_5_0", true), Code("ShowFigure", "ps_5_0", true)));
        if (_figureCode.IsCompleted) { var (place, show) = _figureCode.GetAwaiter().GetResult(); _figures = new(_device, _context, place, show); }
    }
    private IReadOnlyList<StoreShown> _people = [];

    [StructLayout(LayoutKind.Sequential)] private struct DrawValues { public uint First, A, B, C; public Vector4 X, Y, Z, Own; }
    private void Aim(uint first, in Matrix4x4 m, Vector4 own = default) =>
        Write<DrawValues>(_draw, [new() { First = first, X = new(m.M11, m.M21, m.M31, m.M41), Y = new(m.M12, m.M22, m.M32, m.M42), Z = new(m.M13, m.M23, m.M33, m.M43), Own = own }]);

    /// <param name="Cases">All boxes that can be seen, and how many at the end are seen from near.</param>
    /// <param name="Mood">See Mood in store.hlsl.</param>
    /// <param name="Place">0 for the store, 1 for the room.</param>
    internal readonly ref struct Picture
    {
        public required Matrix4x4 ViewProj { get; init; }
        public required Vector3 Eye { get; init; }
        public required float Time { get; init; }
        public required Vector4 Mood { get; init; }
        public required ReadOnlySpan<StoreCase> Cases { get; init; }
        public required IReadOnlyList<StorePanel> Panels { get; init; }
        public Vector4 Spot { get; init; }
        /// <summary>How many of the boxes, at the end, are seen from near.</summary>
        public int Fine { get; init; }
        /// <summary>0 for the store, and 1 for the room where films are watched.</summary>
        public int Place { get; init; }
        public IReadOnlyList<StoreGlow> Glows { get; init; }
        public IReadOnlyList<StoreGlow> Shades { get; init; }
        public IReadOnlyList<StoreProp> Props { get; init; }
        public StoreTv? Tv { get; init; }
    }

    public void Draw(in Picture p)
    {
        if (_places[p.Place] is not { } place || _sceneTarget is null || _target is null) return;
        var (glows, shades, props, panels) = (p.Glows ?? [], p.Shades ?? [], p.Props ?? [], p.Panels);
        var cases = p.Cases;
        ref var clock = ref _clocks[_clock];
        if (clock.Asked && _context.GetData(clock.Whole, AsyncGetDataFlags.None, out QueryDataTimestampDisjoint d) && _context.GetData(clock.From, AsyncGetDataFlags.None, out ulong from) && _context.GetData(clock.To, AsyncGetDataFlags.None, out ulong to) && !d.Disjoint)
            Took = (to - from) * 1000.0 / d.Frequency;
        _context.Begin(clock.Whole);
        _context.End(clock.From);

        _values.ViewProj = Matrix4x4.Transpose(p.ViewProj);
        (_values.Eye, _values.Mood, _values.Spot) = (new(p.Eye, p.Time), p.Mood, p.Spot);
        (_values.VolMin, _values.VolInv, _values.Room, _values.Lamps) = (Vector4.Zero, new(Vector3.One / place.Size, 0), new(place.Size, 0), place.Lamps);
        var tv = p.Tv ?? new(default, default, default);
        (_values.TvAt, _values.TvHalf, _values.TvLight) = (new(tv.At, 0), new(tv.Half, 0, tv.Lamps), new(tv.Light, 0));
        _values.Size = new(_size.W, _size.H, 1f / _size.W, 1f / _size.H);
        fixed (StoreFrameValues* v = &_values) Write(_frame, new ReadOnlySpan<StoreFrameValues>(v, 1));
        var many = Math.Min(cases.Length, Most - glows.Count - shades.Count);
        var fine = Math.Min(many, p.Fine);
        var map = _context.Map(_cases, MapMode.WriteDiscard);
        var all = new Span<StoreCase>((void*)map.DataPointer, Most);
        cases[^many..].CopyTo(all);
        var next = many;
        foreach (var list in new[] { glows, shades }) foreach (var g in list) all[next++] = new() { X = new(g.At, 0), Y = new(g.Right, 0), Z = new(g.Up, 0), Tint = new(g.Colour, 0) };
        _context.Unmap(_cases);

        _context.ClearDepthStencilView(_depthView!, DepthStencilClearFlags.Depth, 0, 0);
        _context.ClearRenderTargetView(_sceneTarget, new Color4(0, 0, 0, 1));
        _context.OMSetRenderTargets(_sceneTarget, _depthView);
        _context.RSSetViewport(0, 0, _sceneSize.W, _sceneSize.H);
        _context.RSSetState(_solid);
        _context.OMSetDepthStencilState(_deep);
        _context.OMSetBlendState(null);
        _context.IASetInputLayout(_layout);
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _context.VSSetConstantBuffers(0, [_frame, _draw, _panel]);
        _context.PSSetConstantBuffers(0, [_frame, _draw, _panel]);
        _context.VSSetShaderResource(0, _casesView);
        _context.PSSetShaderResources(0, [_casesView, place.Light[0], place.Light[1], place.Light[2], _nearView, _farView, _signsView!, _postersView, _held[0]?.View!, _held[1]?.View!, _held[2]?.View!]);
        _context.PSSetShaderResource(13, _marks?.View!);
        _context.PSSetShaderResource(14, _backdrop?.View!);
        _context.PSSetSamplers(0, [_smooth, _fine]);

        void Use(StoreSolid solid)
        {
            _context.IASetVertexBuffer(0, solid.Points, (uint)sizeof(StoreVertex));
            _context.IASetIndexBuffer(solid.Corners, Format.R32_UInt, 0);
        }
        // The boxes first: they cover much of what is behind them.
        _context.VSSetShader(_placeCase);
        _context.PSSetShader(_showCase);
        foreach (var (solid, begin, count) in new[] { (_caseFine, many - fine, fine), (_case, 0, many - fine) })
        {
            if (count == 0) continue;
            Aim((uint)begin, Matrix4x4.Identity);
            Use(solid);
            _context.DrawIndexedInstanced((uint)solid.Count, (uint)count, 0, 0, 0);
        }
        _context.VSSetShader(_placeWall);
        _context.PSSetShader(_showWall);
        foreach (var o in props)
        {
            Aim(0, o.At, o.Own);
            Use(o.Solid);
            _context.DrawIndexed((uint)o.Solid.Count, 0, 0);
        }
        Aim(0, Matrix4x4.Identity);
        Use(place.Solid);
        _context.DrawIndexed((uint)place.Solid.Count, 0, 0);
        if (_people.Count > 0) _figures?.Draw(_people);

        _context.IASetInputLayout(null);
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
        _context.RSSetState(_flat);
        _context.OMSetDepthStencilState(_see);
        _context.VSSetShader(_placeGlow);
        if (shades.Count > 0)
        {
            Aim((uint)(many + glows.Count), Matrix4x4.Identity);
            _context.OMSetBlendState(_less);
            _context.PSSetShader(_showShade);
            _context.DrawInstanced(4, (uint)shades.Count, 0, 0);
        }
        Aim((uint)many, Matrix4x4.Identity);
        _context.OMSetBlendState(_add);
        _context.PSSetShader(_showGlow);
        if (glows.Count > 0) _context.DrawInstanced(4, (uint)glows.Count, 0, 0);

        _context.ResolveSubresource(_scene!, 0, _many!, 0, Format.R8G8B8A8_UNorm_SRgb);
        _context.OMSetDepthStencilState(_no);
        _context.OMSetBlendState(null);
        _context.OMSetRenderTargets(_target);
        _context.RSSetViewport(0, 0, _size.W, _size.H);
        _context.PSSetShaderResource(12, _sceneView!);
        _context.VSSetShader(_placeWhole);
        _context.PSSetShader(_showWhole);
        _context.Draw(3, 0);
        _context.OMSetBlendState(_over);
        _context.VSSetShader(_placePanel);
        _context.PSSetShader(_showPanel);
        foreach (var one in panels)
        {
            if (one.Seen <= 0.002f || one.Shape == 0 && one.Sheet is null) continue;
            Write<StorePanelValues>(_panel, [new() { Where = one.Where, From = new(0, 0, 1, 1), Tint = new(one.Colour, one.Seen), Shape = new(one.Shape, one.Round, 0, 0) }]);
            if (one.Sheet is { } sheet) _context.PSSetShaderResource(11, sheet.View);
            _context.Draw(4, 0);
        }
        _context.PSUnsetShaderResource(12);

        _context.End(clock.To);
        _context.End(clock.Whole);
        clock.Asked = true;
        _clock = (_clock + 1) % _clocks.Length;
    }

    public bool Present() { _has = false; return _chain.Present(1, PresentFlags.None).Success; }

    /// <summary>What is on the window, for checks. Before it is presented.</summary>
    public (byte[] Pixels, int Width, int Height) Photo()
    {
        using var back = _chain.GetBuffer<ID3D11Texture2D>(0);
        using var copy = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)_size.W, (uint)_size.H, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        _context.CopyResource(copy, back);
        var map = _context.Map(copy, 0, MapMode.Read);
        var all = new byte[_size.W * _size.H * 4];
        for (var y = 0; y < _size.H; y++) new Span<byte>((byte*)map.DataPointer + y * map.RowPitch, _size.W * 4).CopyTo(all.AsSpan(y * _size.W * 4));
        _context.Unmap(copy, 0);
        return (all, _size.W, _size.H);
    }

    // ---- Its programs ----

    /// <summary>Made on the first visit, and kept for the next.</summary>
    /// <param name="figure">With what the characters need: the drawing of their faces is that of the pages.</param>
    private static byte[] Code(string entry, string profile, bool figure = false)
    {
        static string Read(string name) { using var s = typeof(StorePainter).Assembly.GetManifestResourceStream(name)!; return new StreamReader(s).ReadToEnd(); }
        var source = Read("store.hlsl");
        if (figure)
        {
            var face = AvatarFigure.Source;
            source += StoreFigures.Values + face[face.IndexOf("float hash(", StringComparison.Ordinal)..face.IndexOf("float4 Show(", StringComparison.Ordinal)] + Read("store-figure.hlsl");
        }
        return Shaders.Made("store", source, entry, profile, ThemePainter.Kept);
    }

    public void Dispose()
    {
        Let();
        foreach (var h in _held) h?.Dispose();
        _figures?.Dispose();
        foreach (var c in _clocks) { c.Whole.Dispose(); c.From.Dispose(); c.To.Dispose(); }
        foreach (var o in new IDisposable?[] { _places[0], _places[1], _marks, _backdrop, _case, _caseFine, _signsView, _signs, _nearView, _farView, _postersView, _near, _far, _posters, _casesView, _cases, _frame, _draw, _panel, _smooth, _fine,
            _solid, _flat, _deep, _see, _no, _add, _over, _less, _layout, _placeWall, _placeCase, _placeGlow, _placeWhole, _placePanel, _showWall, _showCase, _showGlow, _showShade, _showWhole, _showPanel, _target }.Concat(_solids)) o?.Dispose();
        _context.ClearState();
        _context.Flush();
        CloseHandle(_free);
        _chain.Dispose();
        _context.Dispose();
        _device.Dispose();
    }

    private struct Box { public int L, T, R, B; }
    [DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Box r);
    [DllImport("kernel32")] private static extern uint WaitForSingleObjectEx(nint handle, uint ms, bool alertable);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint handle);
}
