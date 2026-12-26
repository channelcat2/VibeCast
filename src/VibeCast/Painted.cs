using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>Something painted: blue, green, red and how much of it there is, already multiplied by that.</summary>
internal sealed record StorePainting(byte[] Pixels, int Width, int Height);

/// <summary>Paints words and signs for pictures that the graphics card draws, on a thread of its own.</summary>
internal static class Painted
{
    private static readonly BlockingCollection<Action> Jobs = [];
    private static readonly Lazy<Thread> Painter = new(() =>
    {
        var t = new Thread(() => { foreach (var j in Jobs.GetConsumingEnumerable()) j(); }) { IsBackground = true, Name = "Painted words", Priority = ThreadPriority.BelowNormal };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return t;
    });

    public static Task<StorePainting> Paint(int width, int height, Action<DrawingContext> draw)
    {
        _ = Painter.Value;
        var done = new TaskCompletionSource<StorePainting>(TaskCreationOptions.RunContinuationsAsynchronously);
        Jobs.Add(() =>
        {
            try
            {
                var v = new DrawingVisual();
                using (var d = v.RenderOpen()) draw(d);
                done.SetResult(Of(v, width, height));
            }
            catch (Exception e) { done.SetException(e); }
        });
        return done.Task;
    }

    internal static StorePainting Of(Visual v, int width, int height)
    {
        var b = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        var all = new byte[width * height * 4];
        b.CopyPixels(all, width * 4, 0);
        return new(all, width, height);
    }
}
