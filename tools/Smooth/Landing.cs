using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VibeCast;

/// <summary>
/// Smooth land <folder> <x,y,width,height>: the way of an app into its card, as pictures of what Windows makes of it. The folder has kept.png (the home page), app.png and
/// card.png, as a Debug build leaves them in its data folder. The last numbers are where the card is, in dots, as VIBECAST_LOG says after "home: into".
/// The times are those of Homeward.cs. Pages that move with their own window, such as games, can't be seen this way: Windows leaves those out of a hidden window.
/// </summary>
internal static class Landing
{
    public static void Run(string folder, Rect to, Func<HwndSource, bool> hide, Action<HwndSource> show)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        BitmapSource Load(string name) { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new(Path.GetFullPath(Path.Combine(folder, name))); b.EndInit(); b.Freeze(); return b; }
        var (home, shot, card) = (Load("kept.png"), Load("app.png"), Load("card.png"));
        var (w, h) = (shot.PixelWidth, shot.PixelHeight);
        using var source = new HwndSource(new HwndSourceParameters("Smooth") { WindowStyle = unchecked((int)0x82000000), ExtendedWindowStyle = 0x08000000 | 0x80 | 0x20, Width = w, Height = h });
        if (!hide(source)) { Console.WriteLine("Windows doesn't hide the window, so nothing is looked at."); return; }
        var dpi = source.CompositionTarget.TransformToDevice.M11;
        System.Windows.Controls.Image Fills(BitmapSource p) => new() { Source = p, Width = w / dpi, Height = h / dpi, Stretch = Stretch.Fill };
        source.RootVisual = Fills(home);
        show(source);
        var task = Move();
        var frame = new DispatcherFrame();
        task.ContinueWith(_ => frame.Continue = false);
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();

        async Task Move()
        {
            await Task.Delay(600);
            var all = new Rect(0, 0, w, h);
            var full = new Glide.Look(all, all, 0, 1);
            using var page = Still.Of(home)!;
            using var black = Still.Dark()!;
            using var still = Still.Of(shot)!;
            using var lid = await Dissolve.Ready(card, (int)to.Width, (int)to.Height, to.Size, false, new(1, 1));
            using var glide = Glide.Of(source.Handle, still, full)!;
            await Task.Delay(200);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var taking = Task.Run(() =>
            {
                var all = new List<(long At, byte[] Dots)>();
                while (clock.ElapsedMilliseconds < 1050) { var at = clock.ElapsedMilliseconds; all.Add((at, Take(source.Handle, w, h))); Thread.Sleep(5); }
                return all;
            });
            glide.Under(page, all.Size, 1.05, black, 0.45, 400);
            glide.Move(full, Glide.In(to, all.Size, 16.0 / 9, 24 * dpi), 400);
            await Task.Delay(420);
            glide.Lift(160);
            glide.Lay(lid!, to.TopLeft, false);
            await lid!.Run(false, 320, _ => new(1, 1));
            glide.Fade(1, 0, 90);
            var pictures = await taking;
            foreach (var (at, dots) in pictures)
            {
                var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, dots, w * 4);
                using var file = File.Create(Path.Combine(folder, $"land{at:0000}.jpg"));
                new JpegBitmapEncoder { QualityLevel = 88, Frames = { BitmapFrame.Create(new TransformedBitmap(b, new ScaleTransform(0.5, 0.5))) } }.Save(file);
            }
            Console.WriteLine($"{pictures.Count} pictures, {pictures.Count(p => p.Dots.Any(d => d > 12 && d < 255))} with something in them");
        }
    }

    private static unsafe byte[] Take(nint window, int w, int h)
    {
        var dc = CreateCompatibleDC(0);
        var head = new Header { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
        var bmp = CreateDIBSection(dc, ref head, 0, out var bits, 0, 0);
        var old = SelectObject(dc, bmp);
        PrintWindow(window, dc, 3);
        GdiFlush();
        var to = new byte[w * h * 4];
        Marshal.Copy(bits, to, 0, to.Length);
        SelectObject(dc, old);
        DeleteObject(bmp);
        DeleteDC(dc);
        return to;
    }

    private struct Header { public int Size, Width, Height; public short Planes, Bits; public int Compression, Image, X, Y, Used, Important; }
    [DllImport("user32")] private static extern bool PrintWindow(nint h, nint dc, uint flags);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateDIBSection(nint dc, ref Header head, uint use, out nint bits, nint section, uint offset);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint o);
    [DllImport("gdi32")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] private static extern bool GdiFlush();
}
