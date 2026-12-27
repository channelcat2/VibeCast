using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Gives a film without HDR, which VLC has turned into HDR10, its own colours back, for a filter. The opposite of what VLC did. See <see cref="FilmLight"/>.</summary>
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
        """;
    private static byte[]? s_vertex, s_pixel;

    private readonly ID3D11Device _device;
    private readonly ID3D11VertexShader _whole;
    private readonly ID3D11PixelShader _plain;
    private readonly ID3D11RasterizerState _solid;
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
        Marshal.AddRef(film);
        using var c = new ID3D11DeviceContext(context);
        using var from = new ID3D11ShaderResourceView(film);
        c.OMSetRenderTargets(_target!);
        c.OMSetBlendState(null);
        c.OMSetDepthStencilState(null);
        c.RSSetState(_solid);
        c.RSSetViewport(0, 0, width, height);
        c.IASetInputLayout(null);
        c.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        c.VSSetShader(_whole);
        c.GSSetShader(null);
        c.PSSetShader(_plain);
        c.PSSetShaderResource(0, from);
        c.Draw(3, 0);
        c.OMSetRenderTargets((ID3D11RenderTargetView?)null!);
        c.PSUnsetShaderResource(0);
        return _view!.NativePointer;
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
        _solid.Dispose();
        _plain.Dispose();
        _whole.Dispose();
        _device.Dispose();
    }
}
