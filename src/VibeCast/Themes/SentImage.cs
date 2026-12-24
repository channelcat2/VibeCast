using System.Runtime.CompilerServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>A picture of the graphics card in a page, that says whether WPF has sent it to the screen.</summary>
internal sealed class SentImage : D3DImage
{
    /// <summary>
    /// The last picture has not left for the screen yet. WPF sends it with the next picture of the page, which often waits for the screen itself. Whoever
    /// locks it before that calls it back, and nothing says so: everything is drawn in time, and nobody ever sees it. So nobody may lock it until then.
    /// </summary>
    public bool Waits => Waiting(this);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_isWaitingForPresent")] private static extern ref bool Waiting(D3DImage image);

    public BitmapSource Copy() => CopyBackBuffer();
}
