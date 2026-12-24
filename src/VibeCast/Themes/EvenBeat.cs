using System.Windows;
using System.Windows.Media;

namespace VibeCast;

/// <summary>
/// Keeps the page in step with the screen. When a picture of the page shows nothing new, WPF waits for the next one with an ordinary timer of Windows, which
/// rings some 16 ms later and not when the screen is ready. A theme with a new picture for every second one of a fast screen then came after 8 and 16 ms in
/// turns, and that jerks. So one dot, too faint to be seen, changes in each picture. Nothing else is drawn again for it.
/// </summary>
internal sealed class EvenBeat : DrawingVisual
{
    private readonly SolidColorBrush _dot = new(Color.FromArgb(1, 0, 0, 0));

    public EvenBeat()
    {
        using var d = RenderOpen();
        d.DrawRectangle(_dot, null, new Rect(0, 0, 1, 1));
    }

    /// <summary>For the picture of the page that is made now.</summary>
    public void Next() => _dot.Color = Color.FromArgb((byte)(_dot.Color.A == 1 ? 2 : 1), 0, 0, 0);
}
