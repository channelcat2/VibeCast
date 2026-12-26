using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;

namespace VibeCast;

[StructLayout(LayoutKind.Sequential)]
internal struct StorePanelValues { public Vector4 Where, From, Tint, Shape; }

/// <summary>Something flat over the picture, in dots: painted words, or without them a pane (Shape 1 dark from below, 2 with round corners).</summary>
internal readonly record struct StorePanel(StoreSheet? Sheet, Vector4 Where, float Seen, int Shape = 0, float Round = 0, Vector3 Colour = default);

/// <summary>Painted words on the graphics card.</summary>
internal sealed class StoreSheet(ID3D11Texture2D texture, ID3D11ShaderResourceView view, int width, int height) : IDisposable
{
    public ID3D11ShaderResourceView View => view;
    public int Width => width;
    public int Height => height;
    public void Dispose() { view.Dispose(); texture.Dispose(); }
}
