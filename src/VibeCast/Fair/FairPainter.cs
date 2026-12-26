using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace VibeCast;

/// <summary>The surfaces of fair.hlsl.</summary>
internal enum FairStuff { Paint, Wood, Metal, Card, Foil, Lamp, Cloth, Balloon, Picture, Bottle, Slice, Floor, Ticket }

/// <summary>One thing as the graphics card wants it, see Thing in fair.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FairThing
{
    public Vector4 X, Y, Z, Tint, Size, More, Extra;
    public void Put(in Matrix4x4 m) { X = new(m.M11, m.M21, m.M31, m.M41); Y = new(m.M12, m.M22, m.M32, m.M42); Z = new(m.M13, m.M23, m.M33, m.M43); }
}

[StructLayout(LayoutKind.Sequential)]
internal struct FairValues { public Matrix4x4 See, Lit; public Vector4 Eye, Screen, Key, KeyTint, LampA, TintA, LampB, TintB, Low, High, Show; }

/// <summary>Draws a <see cref="FairFrame"/> into a picture that WPF can show. Belongs to one thread.</summary>
internal sealed unsafe class FairPainter : IDisposable
{
    public const int Wide = 480, High = 720, Slots = 48, MostThings = 4096;
    private const int Samples = 4, ShadowSize = 2048, Levels = 5, Mips = 5;

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly ID3D11VertexShader _place, _cast, _placeSpark, _placeWhole;
    private readonly ID3D11PixelShader _paint, _paintSpark, _behind, _smaller, _larger, _finish;
    private readonly ID3D11InputLayout _layout;
    private readonly ID3D11Buffer _points, _corners, _frame, _draw, _things;
    private readonly ID3D11ShaderResourceView _thingsView, _picturesView, _shadowView;
    private readonly ID3D11Texture2D _pictures, _shadow;
    private readonly ID3D11DepthStencilView _shadowDepth;
    private readonly ID3D11SamplerState _smooth, _fine, _dark;
    private readonly ID3D11RasterizerState _solid, _flat, _shade;
    private readonly ID3D11DepthStencilState _deep, _look, _no;
    private readonly ID3D11BlendState _add;
    private readonly ID3D11Query _done;
    private readonly FairMesh _mesh = new();
    private FairThing[] _all = new FairThing[MostThings];

    private ID3D11Texture2D? _many, _depth, _scene, _out;
    private ID3D11RenderTargetView? _manyTarget, _outTarget;
    private ID3D11DepthStencilView? _depthView;
    private ID3D11ShaderResourceView? _sceneView;
    private readonly (ID3D11Texture2D T, ID3D11RenderTargetView To, ID3D11ShaderResourceView From, int W, int H)[] _soft = new (ID3D11Texture2D, ID3D11RenderTargetView, ID3D11ShaderResourceView, int, int)[Levels];

    public (int Width, int Height) Size { get; private set; }
    /// <summary>The picture for WPF, as something that another device can open.</summary>
    public nint Shared { get; private set; }

    public FairPainter()
    {
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out _device!, out _context!).CheckError();
        var place = Code("Place", "vs_5_0");
        _place = _device.CreateVertexShader(place);
        _cast = _device.CreateVertexShader(Code("Cast", "vs_5_0"));
        _placeSpark = _device.CreateVertexShader(Code("PlaceSpark", "vs_5_0"));
        _placeWhole = _device.CreateVertexShader(Code("PlaceWhole", "vs_5_0"));
        ID3D11PixelShader Pixel(string entry) => _device.CreatePixelShader(Code(entry, "ps_5_0"));
        (_paint, _paintSpark, _behind, _smaller, _larger, _finish) = (Pixel("Paint"), Pixel("PaintSpark"), Pixel("Behind"), Pixel("Smaller"), Pixel("Larger"), Pixel("Finish"));
        _layout = _device.CreateInputLayout([new("POSITION", 0, Format.R32G32B32_Float, 0, 0), new("NORMAL", 0, Format.R32G32B32_Float, 12, 0), new("TEXCOORD", 0, Format.R32G32B32A32_Float, 24, 0)], place);
        (_points, _corners) = (Fixed(CollectionsMarshal.AsSpan(_mesh.Points), BindFlags.VertexBuffer), Fixed(CollectionsMarshal.AsSpan(_mesh.Corners), BindFlags.IndexBuffer));
        ID3D11Buffer Constants(int size) => _device.CreateBuffer(new BufferDescription((uint)size, BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write));
        (_frame, _draw) = (Constants(sizeof(FairValues)), Constants(16));
        _things = _device.CreateBuffer(new BufferDescription((uint)(MostThings * sizeof(FairThing)), BindFlags.ShaderResource, ResourceUsage.Dynamic, CpuAccessFlags.Write, ResourceOptionFlags.BufferStructured, (uint)sizeof(FairThing)));
        _thingsView = _device.CreateShaderResourceView(_things);
        _pictures = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm_SRgb, Wide, High, Slots, Mips, BindFlags.ShaderResource | BindFlags.RenderTarget, miscFlags: ResourceOptionFlags.GenerateMips));
        _picturesView = _device.CreateShaderResourceView(_pictures);
        _shadow = _device.CreateTexture2D(new Texture2DDescription(Format.R32_Typeless, ShadowSize, ShadowSize, 1, 1, BindFlags.DepthStencil | BindFlags.ShaderResource));
        _shadowDepth = _device.CreateDepthStencilView(_shadow, new DepthStencilViewDescription(DepthStencilViewDimension.Texture2D, Format.D32_Float));
        _shadowView = _device.CreateShaderResourceView(_shadow, new ShaderResourceViewDescription(_shadow, ShaderResourceViewDimension.Texture2D, Format.R32_Float));
        _smooth = _device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp));
        _fine = _device.CreateSamplerState(new SamplerDescription(Filter.Anisotropic, TextureAddressMode.Clamp, -0.3f, 8));
        _dark = _device.CreateSamplerState(new SamplerDescription(Filter.ComparisonMinMagLinearMipPoint, TextureAddressMode.Clamp, 0, 1, ComparisonFunction.LessEqual));
        _solid = _device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { FrontCounterClockwise = true, MultisampleEnable = true, DepthClipEnable = true });
        _flat = _device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { MultisampleEnable = true, DepthClipEnable = true });
        _shade = _device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { DepthBias = 600, SlopeScaledDepthBias = 1.6f, DepthClipEnable = false });
        _deep = _device.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.All, ComparisonFunction.LessEqual));
        _look = _device.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.LessEqual));
        _no = _device.CreateDepthStencilState(DepthStencilDescription.None);
        _add = _device.CreateBlendState(new BlendDescription(Blend.One, Blend.One));
        _done = _device.CreateQuery(QueryType.Event);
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

    /// <param name="pixels">Blue, green, red and how much it covers, <see cref="Wide"/> by <see cref="High"/>.</param>
    public void Put(int slot, byte[] pixels)
    {
        fixed (byte* p = pixels) _context.UpdateSubresource(_pictures, (uint)(slot * Mips), null, (nint)p, Wide * 4, 0);
        using var one = _device.CreateShaderResourceView(_pictures, new ShaderResourceViewDescription(_pictures, ShaderResourceViewDimension.Texture2DArray, Format.B8G8R8A8_UNorm_SRgb, 0, Mips, (uint)slot, 1));
        _context.GenerateMips(one);
    }

    public void Fit(int width, int height)
    {
        Let();
        var (w, h) = ((uint)width, (uint)height);
        const Format light = Format.R11G11B10_Float;
        _many = _device.CreateTexture2D(new Texture2DDescription(light, w, h, 1, 1, BindFlags.RenderTarget, sampleCount: Samples));
        _manyTarget = _device.CreateRenderTargetView(_many);
        _depth = _device.CreateTexture2D(new Texture2DDescription(Format.D32_Float, w, h, 1, 1, BindFlags.DepthStencil, sampleCount: Samples));
        _depthView = _device.CreateDepthStencilView(_depth);
        _scene = _device.CreateTexture2D(new Texture2DDescription(light, w, h, 1, 1, BindFlags.ShaderResource));
        _sceneView = _device.CreateShaderResourceView(_scene);
        for (var i = 0; i < Levels; i++)
        {
            var (a, b) = (Math.Max(2, width >> i + 1), Math.Max(2, height >> i + 1));
            var t = _device.CreateTexture2D(new Texture2DDescription(light, (uint)a, (uint)b, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource));
            _soft[i] = (t, _device.CreateRenderTargetView(t), _device.CreateShaderResourceView(t), a, b);
        }
        _out = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, w, h, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource, miscFlags: ResourceOptionFlags.Shared));
        _outTarget = _device.CreateRenderTargetView(_out);
        using (var r = _out.QueryInterface<IDXGIResource>()) Shared = r.SharedHandle;
        Size = (width, height);
    }

    private void Let()
    {
        foreach (var s in _soft) { s.From?.Dispose(); s.To?.Dispose(); s.T?.Dispose(); }
        Array.Clear(_soft);
        foreach (var o in new IDisposable?[] { _manyTarget, _many, _depthView, _depth, _sceneView, _scene, _outTarget, _out }) o?.Dispose();
        (_manyTarget, _many, _depthView, _depth, _sceneView, _scene, _outTarget, _out) = (null, null, null, null, null, null, null, null);
    }

    private void Of(int from, float x = 0, float y = 0, int step = 0) => Write<float>(_draw, [BitConverter.Int32BitsToSingle(from), BitConverter.Int32BitsToSingle(step), x, y]);

    /// <summary>Draws the picture, and comes back when the graphics card has finished it.</summary>
    public void Draw(FairFrame f)
    {
        if (_outTarget is null) return;
        var (w, h) = Size;
        var v = f.Values(w, h);
        Write<FairValues>(_frame, [v]);

        // All things of one shape stand together, then what glows.
        Span<(int From, int Count, int Cast)> parts = stackalloc (int, int, int)[f.Things.Length];
        var at = 0;
        for (var i = 0; i < parts.Length; i++)
        {
            // Those without a shadow come last.
            var from = at;
            foreach (var one in f.Things[i]) if (one.Casts && at < MostThings) _all[at++] = one.Thing;
            var cast = at - from;
            foreach (var one in f.Things[i]) if (!one.Casts && at < MostThings) _all[at++] = one.Thing;
            parts[i] = (from, at - from, cast);
        }
        var sparks = Math.Min(f.Sparks.Count, MostThings - at);
        for (var i = 0; i < sparks; i++) _all[at + i] = f.Sparks[i];
        Write<FairThing>(_things, _all.AsSpan(0, at + sparks));

        _context.VSSetConstantBuffers(0, [_frame, _draw]);
        _context.PSSetConstantBuffers(0, [_frame, _draw]);
        _context.VSSetShaderResource(0, _thingsView);
        _context.PSSetSamplers(0, [_smooth, _fine, _dark]);
        _context.PSUnsetShaderResource(2);
        _context.PSUnsetShaderResource(3);
        _context.PSUnsetShaderResource(4);
        _context.OMSetBlendState(null);
        _context.IASetInputLayout(_layout);
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _context.IASetVertexBuffer(0, _points, (uint)sizeof(FairCorner));
        _context.IASetIndexBuffer(_corners, Format.R32_UInt, 0);

        void All(Span<(int From, int Count, int Cast)> parts, bool cast)
        {
            for (var i = 0; i < parts.Length; i++)
            {
                var count = cast ? parts[i].Cast : parts[i].Count;
                if (count == 0) continue;
                Of(parts[i].From);
                _context.DrawIndexedInstanced((uint)_mesh.Parts[i].Count, (uint)count, (uint)_mesh.Parts[i].From, 0, 0);
            }
        }

        _context.OMSetRenderTargets((ID3D11RenderTargetView?)null!, _shadowDepth);
        _context.ClearDepthStencilView(_shadowDepth, DepthStencilClearFlags.Depth, 1, 0);
        _context.RSSetViewport(0, 0, ShadowSize, ShadowSize);
        _context.RSSetState(_shade);
        _context.OMSetDepthStencilState(_deep);
        _context.VSSetShader(_cast);
        _context.PSSetShader(null);
        All(parts, true);

        _context.OMSetRenderTargets(_manyTarget!, _depthView);
        _context.ClearDepthStencilView(_depthView!, DepthStencilClearFlags.Depth, 1, 0);
        _context.RSSetViewport(0, 0, w, h);
        _context.RSSetState(_solid);
        _context.PSSetShaderResources(0, [_thingsView, _picturesView, _shadowView]);
        _context.VSSetShader(_place);
        _context.PSSetShader(_paint);
        All(parts, false);

        _context.IASetInputLayout(null);
        _context.RSSetState(_flat);
        _context.OMSetDepthStencilState(_look);
        _context.VSSetShader(_placeWhole);
        _context.PSSetShader(_behind);
        _context.Draw(3, 0);
        if (sparks > 0)
        {
            Of(at);
            _context.OMSetBlendState(_add);
            _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
            _context.VSSetShader(_placeSpark);
            _context.PSSetShader(_paintSpark);
            _context.DrawInstanced(4, (uint)sparks, 0, 0);
            _context.OMSetBlendState(null);
            _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        }
        _context.ResolveSubresource(_scene!, 0, _many!, 0, Format.R11G11B10_Float);

        // Bright things light up what is around them: smaller and smaller, and back again.
        _context.OMSetDepthStencilState(_no);
        _context.VSSetShader(_placeWhole);
        _context.PSSetShader(_smaller);
        for (var i = 0; i < Levels; i++)
        {
            _context.PSUnsetShaderResource(4);
            _context.OMSetRenderTargets(_soft[i].To);
            _context.PSSetShaderResource(4, i == 0 ? _sceneView! : _soft[i - 1].From);
            _context.RSSetViewport(0, 0, _soft[i].W, _soft[i].H);
            Of(0, i == 0 ? 1f / w : 1f / _soft[i - 1].W, i == 0 ? 1f / h : 1f / _soft[i - 1].H, i);
            _context.Draw(3, 0);
        }
        _context.PSSetShader(_larger);
        _context.OMSetBlendState(_add);
        for (var i = Levels - 2; i >= 0; i--)
        {
            _context.PSUnsetShaderResource(4);
            _context.OMSetRenderTargets(_soft[i].To);
            _context.PSSetShaderResource(4, _soft[i + 1].From);
            _context.RSSetViewport(0, 0, _soft[i].W, _soft[i].H);
            Of(0, 1f / _soft[i + 1].W, 1f / _soft[i + 1].H);
            _context.Draw(3, 0);
        }
        _context.OMSetBlendState(null);
        _context.PSUnsetShaderResource(4);
        _context.OMSetRenderTargets(_outTarget);
        _context.PSSetShaderResource(3, _sceneView!);
        _context.PSSetShaderResource(4, _soft[0].From);
        _context.RSSetViewport(0, 0, w, h);
        _context.PSSetShader(_finish);
        _context.Draw(3, 0);
        _context.OMSetRenderTargets((ID3D11RenderTargetView?)null!);

        _context.End(_done);
        _context.Flush();
        while (!_context.IsDataAvailable(_done, AsyncGetDataFlags.None)) Thread.Sleep(0);
    }

    /// <summary>What was drawn last, for checks.</summary>
    public byte[] Photo()
    {
        var (w, h) = Size;
        using var copy = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        _context.CopyResource(copy, _out!);
        var map = _context.Map(copy, 0, MapMode.Read);
        var all = new byte[w * h * 4];
        for (var y = 0; y < h; y++) new Span<byte>((byte*)map.DataPointer + y * map.RowPitch, w * 4).CopyTo(all.AsSpan(y * w * 4));
        _context.Unmap(copy, 0);
        return all;
    }

    /// <summary>Made on the first visit, and kept for the next.</summary>
    private static byte[] Code(string entry, string profile)
    {
        using var s = typeof(FairPainter).Assembly.GetManifestResourceStream("fair.hlsl")!;
        var text = Encoding.UTF8.GetBytes(new StreamReader(s).ReadToEnd().Replace("\r", ""));
        var kept = ThemePainter.Kept is { } folder ? Path.Combine(folder, $"fair-{entry}-{Convert.ToHexString(SHA256.HashData(text))[..16]}.cso") : null;
        try { if (kept is not null && File.Exists(kept) && File.ReadAllBytes(kept) is { Length: > 64 } made && made.AsSpan(0, 4).SequenceEqual("DXBC"u8)) return made; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        nint code = 0, errors = 0;
        try
        {
            var hr = D3DCompile(text, (nuint)text.Length, "fair.hlsl", 0, 0, entry, profile, 1 << 15, 0, &code, &errors);
            if (hr < 0) throw new COMException($"fair.hlsl {entry}: " + (errors == 0 ? "" : Marshal.PtrToStringAnsi(((delegate* unmanaged<nint, nint>)(*(void***)errors)[3])(errors))), hr);
            var result = new byte[(int)((delegate* unmanaged<nint, nuint>)(*(void***)code)[4])(code)];
            Marshal.Copy(((delegate* unmanaged<nint, nint>)(*(void***)code)[3])(code), result, 0, result.Length);
            try
            {
                if (kept is not null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
                    foreach (var old in Directory.GetFiles(Path.GetDirectoryName(kept)!, $"fair-{entry}-*.cso")) File.Delete(old);
                    File.WriteAllBytes(kept, result);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return result;
        }
        finally { if (code != 0) Marshal.Release(code); if (errors != 0) Marshal.Release(errors); }
    }

    public void Dispose()
    {
        Let();
        _context.ClearState();
        _context.Flush();
        foreach (var o in new IDisposable[] { _done, _add, _no, _look, _deep, _shade, _flat, _solid, _dark, _fine, _smooth, _shadowView, _shadowDepth, _shadow, _picturesView, _pictures, _thingsView, _things, _draw, _frame, _corners, _points, _layout,
            _finish, _larger, _smaller, _behind, _paintSpark, _paint, _placeWhole, _placeSpark, _cast, _place }) o.Dispose();
        _context.Dispose();
        _device.Dispose();
    }

    [DllImport("d3dcompiler_47", CharSet = CharSet.Ansi)] private static extern int D3DCompile(byte[] source, nuint size, string? name, nint defines, nint include, string entry, string profile, uint flags, uint more, nint* code, nint* errors);
}
