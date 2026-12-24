using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Pictures of aircraft in their colours, for the page Airplanes. They are drawn on a thread of their own by the same program that draws them in the sky,
/// and kept while the page is open. The first ones take a moment on a new PC, so whoever asks gets them later.
/// </summary>
internal sealed class PlanePortraits : IDisposable
{
    private readonly record struct Key(int Frame, int Livery, int Width);
    private readonly Dictionary<Key, List<Action<ImageSource>>> _waiting = [];
    private readonly Dictionary<Key, ImageSource> _made = [];
    private readonly BlockingCollection<Key> _wanted = [];
    private readonly System.Windows.Threading.Dispatcher _page = System.Windows.Threading.Dispatcher.CurrentDispatcher;
    private volatile bool _closed;

    /// <summary>How wide a picture is for its height.</summary>
    public const double Shape = 2.7;

    public PlanePortraits() => new Thread(Work) { IsBackground = true, Name = "Portraits of aircraft", Priority = ThreadPriority.BelowNormal }.Start();

    /// <summary>Gives the picture to this at once, or when it is there.</summary>
    public void Get(int frame, int livery, int width, Action<ImageSource> take)
    {
        if (_closed) return;
        var key = new Key(frame, livery, (width + 7) / 8 * 8);
        if (_made.TryGetValue(key, out var made)) { take(made); return; }
        if (_waiting.TryGetValue(key, out var others)) { others.Add(take); return; }
        _waiting[key] = [take];
        _wanted.Add(key);
    }

    /// <summary>After so many milliseconds without anything to draw, it lets go of what it needs for that.</summary>
    private const int Idle = 12_000;

    private void Work()
    {
        ThemePainter? painter = null;
        try
        {
            while (true)
            {
                if (!_wanted.TryTake(out var key, painter is null ? Timeout.Infinite : Idle))
                {
                    if (_wanted.IsCompleted) break;
                    // It has all of a device of the graphics card to itself, which is hundreds of megabytes.
                    painter?.Dispose();
                    painter = null;
                    continue;
                }
                if (_closed) break;
                painter ??= new(behind: true);
                var high = (int)(key.Width / Shape / 8) * 8;
                var bytes = painter.Portrait(key.Frame, key.Livery, key.Width, high, MathF.PI / 2, 0.06f, 1.08f, 0.09f);
                var picture = BitmapSource.Create(key.Width, high, 96, 96, PixelFormats.Pbgra32, null, bytes, key.Width * 4);
                picture.Freeze();
                _page.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
                {
                    if (_closed) return;
                    _made[key] = picture;
                    if (_waiting.Remove(key, out var all)) foreach (var a in all) a(picture);
                });
            }
        }
        catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException or FileNotFoundException) { VlcEngine.Log("portraits: " + e.Message); } // The page goes without them.
        finally { painter?.Dispose(); }
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        _wanted.CompleteAdding();
        _made.Clear();
        _waiting.Clear();
    }
}
