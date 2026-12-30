using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// For films without HDR, which VLC has turned into HDR10: gives one its own colours back, for a filter, which is the opposite of what VLC did.
/// Or makes it brighter: every point gets the same times more light, so colours and contrast stay. See <see cref="FilmLight"/>.
/// </summary>
internal sealed class PlainFilm : IDisposable
{
    private static readonly string Source = $$"""
        Texture2D<float4> Film : register(t0);
        float4 Whole(uint id : SV_VertexID) : SV_Position { return float4(float2((id << 1) & 2, id & 2) * float2(2, -2) + float2(-1, 1), 0, 1); }
        static const float3x3 To709 = { 1.660491, -0.587641, -0.072850, -0.124550, 1.132900, -0.008349, -0.018151, -0.100579, 1.118730 };
        float4 Plain(float4 at : SV_Position) : SV_Target
        {
            float3 p = pow(saturate(Film.Load(int3(at.xy, 0)).rgb), 1 / 78.84375);
            float3 light = 10000.0 / {{FilmLight.WhiteNits}} * pow(max(p - 0.8359375, 0) / (18.8515625 - 18.6875 * p), 1 / 0.1593017578125);
            return float4(pow(saturate(mul(To709, light)), 0.45), 1);
        }
        cbuffer More : register(b0) { float4 Times; };
        float4 Brighter(float4 at : SV_Position) : SV_Target
        {
            float3 p = pow(saturate(Film.Load(int3(at.xy, 0)).rgb), 1 / 78.84375);
            float3 light = pow(max(p - 0.8359375, 0) / (18.8515625 - 18.6875 * p), 1 / 0.1593017578125);
            float3 l = pow(saturate(light * Times.x), 0.1593017578125);
            return float4(pow((0.8359375 + 18.8515625 * l) / (1 + 18.6875 * l), 78.84375), 1);
        }
        """;
    private static byte[]? s_vertex, s_pixel, s_brighter;

    private readonly ID3D11Device _device;
    private readonly ID3D11VertexShader _whole;
    private readonly ID3D11PixelShader _plain;
    private readonly ID3D11RasterizerState _solid;
    private ID3D11PixelShader? _brighter;
    private ID3D11Buffer? _more;
    private int _nits;
    private ID3D11Texture2D? _texture;
    private ID3D11RenderTargetView? _target;
    private ID3D11ShaderResourceView? _view;
    private (int, int) _size;

    public PlainFilm(nint device)
    {
        Marshal.AddRef(device);
        _device = new(device);
        _whole = _device.CreateVertexShader(s_vertex ??= Shaders.Made("plain", Source, "Whole", "vs_5_0", null));
        _plain = _device.CreatePixelShader(s_pixel ??= Shaders.Made("plain", Source, "Plain", "ps_5_0", null));
        _solid = _device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid));
    }

    /// <summary>The state of the context is not kept.</summary>
    /// <param name="film">ID3D11ShaderResourceView of the picture as VLC made it.</param>
    /// <returns>ID3D11ShaderResourceView of the plain one, good until the next call.</returns>
    public nint Make(nint context, nint film, int width, int height)
    {
        if (_size != (width, height))
        {
            Forget();
            _texture = _device.CreateTexture2D(new Texture2DDescription(Format.R10G10B10A2_UNorm, (uint)width, (uint)height, 1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource));
            _target = _device.CreateRenderTargetView(_texture);
            _view = _device.CreateShaderResourceView(_texture);
            _size = (width, height);
        }
        Marshal.AddRef(context);
        using var c = new ID3D11DeviceContext(context);
        Draw(c, film, _target!, _plain, width, height);
        return _view!.NativePointer;
    }

    /// <summary>The state of the context is not kept.</summary>
    /// <param name="film">ID3D11ShaderResourceView of the picture as VLC made it.</param>
    /// <param name="target">ID3D11RenderTargetView of the same size.</param>
    /// <param name="nits">How bright white becomes.</param>
    public void Brighten(nint context, nint film, nint target, int width, int height, int nits)
    {
        _brighter ??= _device.CreatePixelShader(s_brighter ??= Shaders.Made("plain", Source, "Brighter", "ps_5_0", null));
        if (_nits != nits || _more is null)
        {
            _more?.Dispose();
            _more = _device.CreateBuffer([new System.Numerics.Vector4((float)nits / FilmLight.WhiteNits)], BindFlags.ConstantBuffer);
            _nits = nits;
        }
        Marshal.AddRef(context);
        Marshal.AddRef(target);
        using var c = new ID3D11DeviceContext(context);
        using var to = new ID3D11RenderTargetView(target);
        c.PSSetConstantBuffer(0, _more);
        Draw(c, film, to, _brighter, width, height);
    }

    private void Draw(ID3D11DeviceContext c, nint film, ID3D11RenderTargetView target, ID3D11PixelShader pixel, int width, int height)
    {
        Marshal.AddRef(film);
        using var from = new ID3D11ShaderResourceView(film);
        c.OMSetRenderTargets(target);
        c.OMSetBlendState(null);
        c.OMSetDepthStencilState(null);
        c.RSSetState(_solid);
        c.RSSetViewport(0, 0, width, height);
        c.IASetInputLayout(null);
        c.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        c.VSSetShader(_whole);
        c.GSSetShader(null);
        c.PSSetShader(pixel);
        c.PSSetShaderResource(0, from);
        c.Draw(3, 0);
        c.OMSetRenderTargets((ID3D11RenderTargetView?)null!);
        c.PSUnsetShaderResource(0);
    }

    private void Forget()
    {
        _view?.Dispose();
        _target?.Dispose();
        _texture?.Dispose();
        (_view, _target, _texture, _size) = (null, null, null, default);
    }

    public void Dispose()
    {
        Forget();
        _more?.Dispose();
        _brighter?.Dispose();
        _solid.Dispose();
        _plain.Dispose();
        _whole.Dispose();
        _device.Dispose();
    }
}
