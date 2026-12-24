// Smooth <seconds> [full|home] [cores=8] [busy=2] [heavy=8] [size=3840x2160]: how evenly the pictures of Airplanes come and how evenly it moves in them.
// Its window is hidden by Windows (cloaked) from before it is shown until it is gone, takes no keys and no mouse and is in no list. Keep runs short: it
// draws as fast as the screen. VIBECAST_DATA is its folder, VIBECAST_OUTSIDE where the invented flights are.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast;

if (Environment.GetEnvironmentVariable("VIBECAST_DATA") is not { Length: > 0 }) { Console.WriteLine("Set VIBECAST_DATA to a scratch folder first."); return 2; }
var tabs = args[0] == "plex" ? args[1] : null; // See PlexTabs.cs.
var seconds = tabs is not null ? 0 : double.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);
string Of(string key, string or) => args.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.Ordinal))?[(key.Length + 1)..] ?? or;
var full = !args.Contains("home");
var size = Of("size", "3840x2160").Split('x').Select(int.Parse).ToArray();
var stop = false;
var lazy = new HashSet<int>();
// Only so many threads of the processor, for that and for what keeps them busy.
if (int.Parse(Of("cores", "0")) is > 0 and var cores) Process.GetCurrentProcess().ProcessorAffinity = (nint)((1L << cores) - 1) << 8;
for (var i = 0; i < int.Parse(Of("busy", "0")); i++) new Thread(() => { lock (lazy) lazy.Add(GetCurrentThreadId()); while (!Volatile.Read(ref stop)) Thread.SpinWait(200); }) { IsBackground = true }.Start();
ThemePainter.Heavy = int.Parse(Of("heavy", "0")); // The land so many times more for each picture, as on a slower card.
var page = new Thread(tabs is null ? Run : () => PlexTabs.Run(tabs, size, w => { var on = 1; return DwmSetWindowAttribute(w.Handle, 13, ref on, 4) == 0 && Cloaked(w.Handle); }, w => { SetWindowPos(w.Handle, 1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x40); if (!Cloaked(w.Handle)) ShowWindow(w.Handle, 0); }));
page.SetApartmentState(ApartmentState.STA);
page.Start();
page.Join();
Volatile.Write(ref stop, true);
return 0;

void Run()
{
    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
    // Not visible at first, no way to activate it, beside the taskbar and open to the mouse.
    var how = new HwndSourceParameters("Smooth") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x08000000 | 0x80 | 0x20, PositionX = 0, PositionY = 0, Width = size[0], Height = size[1], UsesPerPixelOpacity = false };
    using var source = new HwndSource(how);
    var on = 1;
    if (DwmSetWindowAttribute(source.Handle, 13, ref on, 4) != 0 || !Cloaked(source.Handle)) { Console.WriteLine("Windows doesn't hide the window, so nothing is measured."); return; }
    source.CompositionTarget!.BackgroundColor = Colors.Black;
    var scale = size[1] / 1080.0 / source.CompositionTarget.TransformToDevice.M11;
    var air = new Airspace(Settings.Load());
    var outside = new OutsideView(air);
    var view = new ThemeView(outside);
    var root = new Grid { LayoutTransform = new ScaleTransform(scale, scale), Children = { view, outside.Names, outside.Card } };
    view.Take(HomeTheme.Of("planes"));
    view.IsVisibleChanged += (_, _) => { if (view.IsVisible) { view.Moves = true; outside.Look(view.Theme, true, true); } };
    if (full)
    {
        // The home page gives way to it after some seconds, as in Launcher.OpenPlanes.
        var after = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        after.Tick += (_, _) =>
        {
            after.Stop();
            (view.Fluent, view.FreeTakes, view.Free) = (true, 1.3, 1);
            outside.Look(view.Theme, true, false);
            var screen = new PlanesScreen(new(air, () => true, () => size[1] / 1080.0, () => { }, view, outside.Lend, () => { }));
            root.Children.Add(screen);
            screen.Enter();
            screen.OnShown();
        };
        after.Start();
    }
    source.RootVisual = root;
    SetWindowPos(source.Handle, 1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x40); // Behind all others and without activating it.
    if (!Cloaked(source.Handle)) { ShowWindow(source.Handle, 0); Console.WriteLine("Windows showed the window, so nothing is measured."); return; }

    // The program itself runs behind others, but the threads that draw go with everybody's, as they do in VibeCast.
    var lifted = 0;
    var lift = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    lift.Tick += (_, _) =>
    {
        if (lifted++ > 2) lift.Stop();
        foreach (ProcessThread one in Process.GetCurrentProcess().Threads)
            try { if (one.PriorityLevel is ThreadPriorityLevel.Normal or ThreadPriorityLevel.AboveNormal && !lazy.Contains(one.Id)) one.PriorityLevel = ThreadPriorityLevel.Highest; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    };
    lift.Start();
    var began = Stopwatch.StartNew();
    var all = new List<(double At, double Content)>();
    var beats = new List<double>();
    view.Traced = (at, content) => all.Add((at.TotalMilliseconds, content * 1000));
    var last = TimeSpan.Zero;
    CompositionTarget.Rendering += (_, e) => { var t = ((RenderingEventArgs)e).RenderingTime; if (t != last) { last = t; beats.Add(t.TotalMilliseconds); } };
    // What keeps the thread of the page busy for long.
    var (started, long1) = (0L, new List<string>());
    var name = typeof(DispatcherOperation).GetProperty("Name", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    Dispatcher.CurrentDispatcher.Hooks.OperationStarted += (_, _) => started = Stopwatch.GetTimestamp();
    Dispatcher.CurrentDispatcher.Hooks.OperationCompleted += (_, e) =>
    {
        if (Stopwatch.GetElapsedTime(started).TotalMilliseconds is > 4 and var ms && began.Elapsed.TotalSeconds > 4) long1.Add($"{began.Elapsed.TotalSeconds:0.00}: {name?.GetValue(e.Operation)} {ms:0.0} ms");
    };
    var (lates, cleared) = (new List<string>(), GC.GetTotalPauseDuration());
    var before = 0.0;
    CompositionTarget.Rendering += (_, e) =>
    {
        var t = ((RenderingEventArgs)e).RenderingTime.TotalMilliseconds;
        var pause = GC.GetTotalPauseDuration();
        if (t - before > 12 && before > 0 && began.Elapsed.TotalSeconds > 4) lates.Add($"{began.Elapsed.TotalSeconds:0.00}: {t - before:0} ms (memory {(pause - cleared).TotalMilliseconds:0.0})");
        (before, cleared) = (t, pause);
    };
    var end = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
    end.Tick += (_, _) => { end.Stop(); Say(); ShowWindow(source.Handle, 0); app.Shutdown(); };
    end.Start();
    app.Run();

    void Say()
    {
        var from = beats[0];
        Console.WriteLine($"still hidden: {Cloaked(source.Handle)}");
        var gaps = beats.Zip(beats.Skip(1), (a, b) => b - a).Order().ToList();
        var beat = gaps[gaps.Count / 2];
        Console.WriteLine($"page: {beats.Count} pictures, usually {beat:0.00} ms apart, {gaps.Count(g => g > beat * 1.5)} late, the worst {gaps[^1]:0}");
        // Every 2.5 seconds: how many, after how many pictures of the page, and how much further each shows things than it should for the time that has passed.
        for (var t = 0.0; t < seconds * 1000; t += 2500)
        {
            var part = all.Where(p => p.At - from >= t && p.At - from < t + 2500).ToList();
            if (part.Count < 3) { Console.WriteLine($"{t / 1000,5:0.0} s: {part.Count}"); continue; }
            var steps = part.Zip(part.Skip(1), (a, b) => (Gap: b.At - a.At, Moved: b.Content - a.Content)).ToList();
            var after = steps.GroupBy(s => (int)Math.Round(s.Gap / beat)).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}");
            var off = steps.Select(s => Math.Abs(s.Moved - s.Gap)).ToList();
            Console.WriteLine($"{t / 1000,5:0.0} s: {part.Count,3} pictures, after beats {string.Join(' ', after),-22} moved wrongly by over 2 ms {off.Count(o => o > 2),3} times, the worst {off.Max():0.0} ms");
        }
        Console.WriteLine(view.Says);
        Console.WriteLine("late: " + string.Join("; ", lates));
        Console.WriteLine("long: " + string.Join("; ", long1));
    }
}

static bool Cloaked(nint window) => DwmGetWindowAttribute(window, 14, out var how, 4) == 0 && how != 0;
[DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint window, int what, ref int value, int size);
[DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint window, int what, out int value, int size);
[DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint how);
[DllImport("user32")] static extern bool ShowWindow(nint window, int how);
[DllImport("kernel32")] static extern int GetCurrentThreadId();
