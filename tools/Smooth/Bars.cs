// Smooth bar [layered] [ahead] [look=quest] [size=3840x2160] [times=6]: how evenly the pictures come while the quick menu opens, moves and closes, in a window that Windows itself
// puts together, or with layered in one as before, which is copied from the graphics card and back for each picture. Both are hidden, see Program.cs.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using VibeCast;
using MenuItem = VibeCast.MenuItem;

internal static class Bars
{
    public static void Run(int[] size, bool layered, int times, Func<HwndSource, bool> hide, Action<HwndSource> show)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var s = size[1] / 1080.0;
        HwndSource Make(double w, double h, FrameworkElement inside)
        {
            var source = new HwndSource(new HwndSourceParameters("Smooth") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x08000000 | 0x80 | 0x20, Width = (int)w, Height = (int)h, UsesPerPixelOpacity = layered });
            if (!hide(source)) throw new InvalidOperationException("Windows doesn't hide the window, so nothing is measured.");
            if (!layered) Glasslike.Make(source);
            var scale = s / source.CompositionTarget!.TransformToDevice.M11;
            source.RootVisual = new Grid { LayoutTransform = new ScaleTransform(scale, scale), Children = { inside } };
            show(source);
            return source;
        }
        _ = Go();
        app.Run();

        async Task Go()
        {
            try { await Measure(); }
            catch (Exception e) { Console.WriteLine(e); }
            app.Shutdown();
        }

        async Task Measure()
        {
            // Now all of it is one window, as in PopupMenu.
            var dark = new Border { Height = 800, VerticalAlignment = VerticalAlignment.Bottom, Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0xE0, 0, 0, 0), 90), Opacity = 0 };
            var box = new Border();
            using var bar = Make(size[0], 900 * s, new Grid { Children = { dark, box } });
            if (Environment.GetCommandLineArgs().FirstOrDefault(x => x.StartsWith("look=")) is { } look) Theming.Take(MenuLooks.Of(HomeTheme.Of(look[5..]), DateTime.Now), false);
            if (Environment.GetCommandLineArgs().Contains("ahead")) Compiled.Ahead([typeof(QuickBar), typeof(BarMoves), typeof(Plate), typeof(Gleam), typeof(Theming), typeof(LookShape), typeof(LookBorder), typeof(LookPaint), typeof(MenuLook), typeof(SliderLine), typeof(NowHero), typeof(BarCard), typeof(BarSpot), typeof(BarSection)]); // As VibeCast does after its start.
            await Task.Delay(1500);
            for (var i = 0; i < times; i++)
            {
                QuickBar menu = null!;
                await Watch($"open {i + 1}", 600, () =>
                {
                    box.Child = menu = new QuickBar(Sections, "settings", _ => { });
                    Ui.Animate(dark, UIElement.OpacityProperty, 1, 220, 0);
                    menu.Arrive();
                });
                await Watch($"move {i + 1}", 500, () => menu.OnNav(Nav.Left));
                await Watch($"up {i + 1}", 400, () => menu.OnNav(Nav.Up));
                if (i == 0) Clear(bar.Handle, size[0], (int)(900 * s));
                await Watch($"close {i + 1}", 300, () => { menu.Depart(); Ui.Animate(dark, UIElement.OpacityProperty, 0, 180); });
                await Task.Delay(300);
            }
        }
    }

    /// <summary>How clear Windows has the window: not at all at its upper edge, half in the shade beside the bar and nearly full on the bar.</summary>
    private static void Clear(nint window, int w, int h)
    {
        var screen = GetDC(0);
        var dc = CreateCompatibleDC(screen);
        var info = new Info { Size = 40, W = w, H = -h, Planes = 1, Bits = 32 };
        var picture = CreateDIBSection(screen, ref info, 0, out var dots, 0, 0);
        var old = SelectObject(dc, picture);
        var own = GetDC(window);
        BitBlt(dc, 0, 0, w, h, own, 0, 0, 0xCC0020);
        ReleaseDC(window, own);
        string At(double x, double y) => $"{Marshal.ReadInt32(dots, ((int)(y * h) * w + (int)(x * w)) * 4):X8}";
        Console.WriteLine($"clear: top {At(0.02, 0.01)}, shade {At(0.02, 0.6)}, lower {At(0.02, 0.98)}, bar {At(0.5, 0.955)}");
        SelectObject(dc, old);
        DeleteObject(picture);
        DeleteDC(dc);
        ReleaseDC(0, screen);
    }
    private struct Info { public int Size, W, H; public short Planes, Bits; public int Kind, Bytes, X, Y, Used, Important; }
    [DllImport("user32")] private static extern nint GetDC(nint w);
    [DllImport("user32")] private static extern int ReleaseDC(nint w, nint dc);
    [DllImport("gdi32")] private static extern bool BitBlt(nint to, int x, int y, int w, int h, nint from, int fx, int fy, uint how);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateDIBSection(nint dc, ref Info i, uint use, out nint dots, nint section, uint offset);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint what);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint what);
    [DllImport("gdi32")] private static extern bool DeleteDC(nint dc);

    private static async Task Watch(string what, int ms, Action act)
    {
        var (clock, gaps, last, at) = (Stopwatch.StartNew(), new List<double>(), 0.0, TimeSpan.Zero);
        void Drawn(object? s, EventArgs e)
        {
            if (((RenderingEventArgs)e).RenderingTime == at) return;
            at = ((RenderingEventArgs)e).RenderingTime;
            gaps.Add(clock.Elapsed.TotalMilliseconds - last);
            last = clock.Elapsed.TotalMilliseconds;
        }
        CompositionTarget.Rendering += Drawn;
        act();
        var made = clock.Elapsed.TotalMilliseconds;
        await Task.Delay(ms);
        CompositionTarget.Rendering -= Drawn;
        Console.WriteLine(FormattableString.Invariant($"{what}: made in {made:0} ms, {gaps.Count * 1000 / last:0} pictures a second, first after {gaps.FirstOrDefault():0}, longest pause then {gaps.Skip(1).DefaultIfEmpty().Max():0} ms"));
    }

    private static IReadOnlyList<BarSection> Sections()
    {
        MenuItem Item(string name, string icon) => new(name, () => { }, Then.Stay) { Icon = icon, Value = () => "Today" };
        IReadOnlyList<BarSpot> Row(params string[] names) => [.. names.Select(n => new BarSpot(Item(n, MenuIcons.Settings)))];
        BarSection One(string id, string name, string icon) => new(id, name, icon, () => new(name, "A few words about it", Row("One", "Second one", "Another", "Volume", "More"), Row("All settings", "Theme", "Exit")));
        return [One("home", "Home", MenuIcons.Home), One("party", "Party", MenuIcons.People), One("now", "Film", MenuIcons.Film), One("search", "Search", MenuIcons.Sound), One("settings", "Settings", MenuIcons.Settings)];
    }
}
