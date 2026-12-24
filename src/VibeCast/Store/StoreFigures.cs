using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace VibeCast;

/// <summary>Draws the characters among the shelves, in the light of the store. Belongs to a <see cref="StorePainter"/>, and is only made when somebody comes.</summary>
internal sealed unsafe class StoreFigures : IDisposable
{
    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly ID3D11VertexShader _place;
    private readonly ID3D11PixelShader _show;
    private readonly ID3D11InputLayout _layout;
    private readonly ID3D11Buffer _piece, _figure;
    private sealed record Made(ID3D11Buffer Points, ID3D11Buffer Order, int Count);
    /// <summary>Each piece comes to the graphics card once, on another thread, so that no picture waits for it.</summary>
    private readonly ConcurrentDictionary<AvatarPiece, Lazy<Task<Made>>> _made = [];

    /// <summary>What store.hlsl, the face and store-figure.hlsl have in common, see there.</summary>
    public const string Values = """

        cbuffer Figure : register(b4)
        {
            float4 PutX, PutY, PutZ;    // From the world of the character to the store.
            float4 Turned;              // y: how much of it is there.
            float4 eyes, gaze, brows, mouth;
            float4 faceEyes, faceMouth;
            float4 inkEyes, irisMouth;
            float4 bones[48 * 3];
        };
        static const float4 eye = float4(0, 0, 0, Eye.w); // For what runs down a face.

        """;

    [StructLayout(LayoutKind.Sequential)]
    private struct FigureValues { public Vector4 X, Y, Z, Turned; public fixed float Face[8 * 4]; public fixed float Bones[AvatarFigure.BoneCount * 3 * 4]; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PieceValues { public Vector4 A, B, C, D, E, Skin; }

    public StoreFigures(ID3D11Device device, ID3D11DeviceContext context, byte[] place, byte[] show)
    {
        (_device, _context) = (device, context);
        (_place, _show) = (device.CreateVertexShader(place), device.CreatePixelShader(show));
        _layout = device.CreateInputLayout([
            new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0), new InputElementDescription("NORMAL", 0, Format.R32G32B32_Float, 12, 0),
            new InputElementDescription("BONES", 0, Format.R8G8B8A8_UInt, 24, 0), new InputElementDescription("PAINT", 0, Format.R32G32B32A32_Float, 28, 0)], place);
        ID3D11Buffer Constants(int size) => device.CreateBuffer(new BufferDescription((uint)size, BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write));
        (_piece, _figure) = (Constants(sizeof(PieceValues)), Constants(sizeof(FigureValues)));
    }

    private Made Bring(AvatarPiece p)
    {
        fixed (byte* a = p.Points) fixed (int* b = p.Order)
            return new(_device.CreateBuffer(new BufferDescription((uint)p.Points.Length, BindFlags.VertexBuffer, ResourceUsage.Immutable), new SubresourceData((nint)a)),
                _device.CreateBuffer(new BufferDescription((uint)p.Order.Length * 4, BindFlags.IndexBuffer, ResourceUsage.Immutable), new SubresourceData((nint)b)), p.Order.Length);
    }

    private void Write(ID3D11Buffer to, void* from, int size)
    {
        var map = _context.Map(to, MapMode.WriteDiscard);
        Buffer.MemoryCopy(from, (void*)map.DataPointer, size, size);
        _context.Unmap(to);
    }

    /// <summary>Into the picture as it is set up now. Somebody of whom a piece is not on the graphics card yet comes later, and whole.</summary>
    public void Draw(IReadOnlyList<StoreShown> all)
    {
        _context.IASetInputLayout(_layout);
        _context.VSSetShader(_place);
        _context.PSSetShader(_show);
        _context.VSSetConstantBuffers(4, [_figure, _piece]);
        _context.PSSetConstantBuffers(4, [_figure, _piece]);
        foreach (var s in all)
        {
            var pieces = s.Figure.Pieces.Where(p => !StorePeople.IsPad(p.Piece)).Select(p => (p.Piece, p.Glow, Is: _made.GetOrAdd(p.Piece, q => new(() => Task.Run(() => Bring(q)))).Value)).ToList();
            if (s.Seen <= 0 || !pieces.TrueForAll(p => p.Is.IsCompletedSuccessfully)) continue;
            FigureValues v = default;
            var m = s.At;
            (v.X, v.Y, v.Z, v.Turned) = (new(m.M11, m.M21, m.M31, m.M41), new(m.M12, m.M22, m.M32, m.M42), new(m.M13, m.M23, m.M33, m.M43), new(1, s.Seen, 0, 0));
            s.Figure.Face.CopyTo(new Span<Vector4>(v.Face, 8));
            s.Figure.Bones.CopyTo(new Span<Vector4>(v.Bones, AvatarFigure.BoneCount * 3));
            Write(_figure, &v, sizeof(FigureValues));
            foreach (var (p, glow, made) in pieces)
            {
                Vector4 C(int k) => new(p.Coat(k, s.Figure.Tone), 0);
                var values = new PieceValues { A = C(0), B = C(1), C = C(2), D = C(3), E = C(4), Skin = new(p.Gloss, p.Face ? 1 : 0, glow, 0) };
                Write(_piece, &values, sizeof(PieceValues));
                _context.IASetVertexBuffer(0, made.Result.Points, AvatarPiece.Stride);
                _context.IASetIndexBuffer(made.Result.Order, Format.R32_UInt, 0);
                _context.DrawIndexed((uint)made.Result.Count, 0, 0);
            }
        }
    }

    public void Dispose()
    {
        foreach (var m in _made.Values)
        {
            if (!m.IsValueCreated) continue;
            try { var made = m.Value.GetAwaiter().GetResult(); made.Points.Dispose(); made.Order.Dispose(); } catch (SharpGen.Runtime.SharpGenException) { } // The graphics card was gone.
        }
        foreach (var d in new IDisposable[] { _place, _show, _layout, _piece, _figure }) d.Dispose();
    }
}
