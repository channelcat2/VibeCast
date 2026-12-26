using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast;

/// <summary>
/// Smooth ticks: what CompositionTarget.Rendering counts on a page that stands still, on one where something small moves, on one that moves for 190 ms after each
/// press, and on one that is drawn anew all over, with the speed of the card and how finely Windows' clock ticks. Two seconds each, several times.
/// </summary>
internal static class Ticks
{
    public static void Run(int[] size, int times, Func<HwndSource, bool> hide, Action<HwndSource> show)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var how = new HwndSourceParameters("Smooth") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x08000000 | 0x80 | 0x20, Width = size[0], Height = size[1] };
        using var source = new HwndSource(how);
        if (!hide(source)) { Console.WriteLine("Windows doesn't hide the window, so nothing is measured."); return; }
        source.CompositionTarget!.BackgroundColor = Colors.Black;
        var (small, all) = (new Border { Width = 600, Height = 80, CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(3), BorderBrush = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top },
            new Rectangle { Fill = new LinearGradientBrush(Color.FromRgb(20, 30, 60), Color.FromRgb(60, 20, 40), 90) });
        var move = new TranslateTransform();
        small.RenderTransform = move;
        source.RootVisual = new Grid { Children = { all, small } };
        show(source);
        _ = Go();
        app.Run();

        async Task Go()
        {
            try
            {
                await Task.Delay(2000);
                for (var i = 0; i < times; i++)
                    foreach (var what in new[] { "still", "press", "small", "all" })
                    {
                        await Task.Delay(1500);
                        var (clock, last, parts, motion, speeds) = (Stopwatch.StartNew(), TimeSpan.Zero, new int[8], new VibeCast.Core.Motion(), new List<string>());
                        void Tick(object? s, EventArgs e)
                        {
                            var at = ((RenderingEventArgs)e).RenderingTime;
                            if (at == last) return;
                            last = at;
                            var ms = clock.Elapsed.TotalMilliseconds;
                            if (ms < 2000) parts[(int)ms / 250]++;
                            motion.Add(ms, FirstMove.Moves);
                            if (what == "all") all.Opacity = 0.9 + ms % 100 / 1000;
                        }
                        CompositionTarget.Rendering += Tick;
                        if (what == "small") move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 900, TimeSpan.FromSeconds(2)));
                        for (var q = 0; q < 4; q++)
                        {
                            if (what == "press") move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(q * 100, q * 100 + 100, TimeSpan.FromMilliseconds(190)));
                            speeds.Add($"{CardClock.Now}/{CardClock.Memory}");
                            await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1, (q + 1) * 500 - clock.Elapsed.TotalMilliseconds)));
                        }
                        CompositionTarget.Rendering -= Tick;
                        move.BeginAnimation(TranslateTransform.YProperty, null);
                        NtQueryTimerResolution(out _, out _, out var fine);
                        Console.WriteLine($"{what,-5}: {parts.Sum(),3} in 2 s, each quarter second {string.Join(" ", parts)} ({motion}); card {string.Join(" ", speeds)} MHz, clock ticks every {fine / 10000.0:0.0} ms");
                    }
            }
            catch (Exception e) { Console.WriteLine(e); }
            app.Shutdown();
        }
    }
    [DllImport("ntdll")] private static extern int NtQueryTimerResolution(out uint least, out uint most, out uint now);
}
