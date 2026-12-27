// Smooth film <folder> [type=B738] ...: the way of the camera of Airplanes from one view to another, see Film.cs.
// Smooth ticks [times=3]: what WPF counts on a page that stands still and on one that moves, see Ticks.cs.
// Smooth <seconds> [full|home] [theme=planes] [away=10] [menu=4] [cores=8] [busy=2] [heavy=8] [layers=20] [size=3840x2160] [page=<address of tools/DemoServer> [anew] [moves=1 [rest=20]] [shot=a.png]]: how evenly the pictures of Airplanes or another theme come
// and how evenly it moves in them, and how many of them Windows really has to show. With away the page leaves for so many seconds again and again.
// With page it is the whole home page that is measured, and anew draws all of it for each picture of the theme.
// With rest somebody goes through it for 4 seconds and then leaves it alone for so many, again and again: how the first second is, and how those after it.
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
var tabs = args[0] is "plex" or "plexrest" ? args[1] : null; // See PlexTabs.cs.
var bars = args[0] == "bar"; // See Bars.cs.
var land = args[0] == "land"; // See Landing.cs.
var ticks = args[0] == "ticks"; // See Ticks.cs.
var film = args[0] == "film"; // See Film.cs.
var seconds = tabs is not null || bars || land || ticks || film ? 0 : double.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);
string Of(string key, string or) => args.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.Ordinal))?[(key.Length + 1)..] ?? or;
var full = !args.Contains("home");
var size = Of("size", "3840x2160").Split('x').Select(int.Parse).ToArray();
var stop = false;
var lazy = new HashSet<int>();
// Only so many threads of the processor, for that and for what keeps them busy.
if (int.Parse(Of("cores", "0")) is > 0 and var cores) Process.GetCurrentProcess().ProcessorAffinity = (nint)((1L << cores) - 1) << 8;
for (var i = 0; i < int.Parse(Of("busy", "0")); i++) new Thread(() => { lock (lazy) lazy.Add(GetCurrentThreadId()); while (!Volatile.Read(ref stop)) Thread.SpinWait(200); }) { IsBackground = true }.Start();
ThemePainter.Heavy = int.Parse(Of("heavy", "0")); // The land so many times more for each picture, as on a slower card.
bool Hide(HwndSource w) { var on = 1; return DwmSetWindowAttribute(w.Handle, 13, ref on, 4) == 0 && Cloaked(w.Handle); }
void Show(HwndSource w) { SetWindowPos(w.Handle, 1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x40); if (!Cloaked(w.Handle)) ShowWindow(w.Handle, 0); }
var page = new Thread(film ? () => Film.Run(args[1], [.. args.Skip(2).Where(a => a.Contains('='))], size) : ticks ? () => Ticks.Run(size, int.Parse(Of("times", "3")), Hide, Show) : land ? () => Landing.Run(args[1], Rect.Parse(args[2]), Hide, Show) : bars ? () => Bars.Run(size, args.Contains("layered"), int.Parse(Of("times", "6")), Hide, Show) : tabs is null ? Run : args[0] == "plexrest" ? () => PlexTabs.Rest(tabs, size, Of, Hide, Show) : () => PlexTabs.Run(tabs, size, Hide, Show));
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
    WayHome.WatchStalls(Dispatcher.CurrentDispatcher);
    var air = new Airspace(Settings.Load());
    var outside = new OutsideView(air);
    var view = new ThemeView(outside);
    var root = new Grid { LayoutTransform = new ScaleTransform(scale, scale), Children = { view, outside.Names, outside.Card } };
    // So many layers over all of it, as the shades and cards of a home page that a slower card has to put together each time.
    for (var i = 0; i < int.Parse(Of("layers", "0")); i++)
        root.Children.Add(new System.Windows.Shapes.Rectangle { IsHitTestVisible = false, Fill = new LinearGradientBrush(Color.FromArgb(4, 10, 12, 15), Color.FromArgb(8, 30, 12, (byte)i), 90) });
    view.Take(HomeTheme.Of(Of("theme", "planes")));
    view.IsVisibleChanged += (_, _) => { if (view.IsVisible) { view.Wake(); view.Moves = true; outside.Look(view.Theme, true, true); } else view.Leave(); };
    // A menu opens over it and closes again, for so many seconds each. It stands still under one, and has to move again afterwards.
    if (int.Parse(Of("menu", "0")) is > 0 and var menu)
    {
        var (open, turns) = (false, new DispatcherTimer { Interval = TimeSpan.FromSeconds(menu) });
        turns.Tick += (_, _) => ThemeView.Menu(open = !open);
        turns.Start();
    }
    var backs = new List<long>();
    var (starts, came) = (new List<long>(), new List<long>()); // When somebody began to go through the page after a rest, and each picture of the page.
    // The page goes out of sight and comes back again and again, as with an app opened from it. After more than 8 seconds the theme has let go of its pictures.
    if (int.Parse(Of("away", "0")) is > 0 and var away)
    {
        var turns = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        turns.Tick += (_, _) =>
        {
            var hides = view.IsVisible;
            view.Visibility = hides ? Visibility.Hidden : Visibility.Visible;
            if (!hides) backs.Add(Stopwatch.GetTimestamp());
            turns.Interval = TimeSpan.FromSeconds(hides ? away : 4);
        };
        turns.Start();
    }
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
    // The whole home page as it is, with a theme of its own in place of the one above.
    if (Of("page", "") is { Length: > 0 } address)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        Launcher.Anew = args.Contains("anew");
        var home = PlexTabs.Home(address);
        root.Children.Clear();
        (home.LayoutTransform, root.LayoutTransform) = (root.LayoutTransform, Transform.Identity); // As in the window of VibeCast.
        root.Children.Add(home);
        view.Leave();
        view = home.ThemeOn;
        home.PlexConnected();
        home.Enter();
        // Somebody goes through it all the time.
        if (Of("moves", "") != "")
        {
            var (step, steps) = (0, new[] { Nav.Right, Nav.Right, Nav.Down, Nav.Right, Nav.Down, Nav.Up, Nav.Left, Nav.Up, Nav.Left, Nav.Left });
            var goes = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(int.Parse(Of("every", "450"))) };
            var (rest, turn) = (double.Parse(Of("rest", "0"), System.Globalization.CultureInfo.InvariantCulture), Stopwatch.StartNew());
            goes.Tick += (_, _) =>
            {
                if (rest > 0 && turn.Elapsed.TotalSeconds is > 4 and var t) { if (t < 4 + rest) return; turn.Restart(); }
                if (rest > 0 && (starts.Count == 0 || turn.ElapsedMilliseconds < 5 && Stopwatch.GetElapsedTime(starts[^1]).TotalSeconds > 1)) starts.Add(Stopwatch.GetTimestamp());
                home.OnNav(steps[step++ % steps.Length]);
            };
            goes.Start();
        }
    }
    var began = Stopwatch.StartNew();
    var all = new List<(double At, double Content)>();
    var beats = new List<double>();
    var looks = new List<(double At, uint Sum, long Clock)>();
    view.Traced = (at, content) => all.Add((at.TotalMilliseconds, content * 1000));
    var last = TimeSpan.Zero;
    CompositionTarget.Rendering += (_, e) => { var t = ((RenderingEventArgs)e).RenderingTime; if (t != last) { last = t; beats.Add(t.TotalMilliseconds); came.Add(Stopwatch.GetTimestamp()); } };
    // What keeps the thread of the page busy for long.
    var busies = new List<(long At, double Ms, string What)>();
    var (started, long1) = (0L, new List<string>());
    var name = typeof(DispatcherOperation).GetProperty("Name", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    Dispatcher.CurrentDispatcher.Hooks.OperationStarted += (_, _) => started = Stopwatch.GetTimestamp();
    Dispatcher.CurrentDispatcher.Hooks.OperationCompleted += (_, e) =>
    {
        if (Stopwatch.GetElapsedTime(started).TotalMilliseconds is > 8 and var took) busies.Add((started, took, WayHome.Name(e.Operation)));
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
    // What each thread takes from the processor once everything is there. The one of WPF that draws has no name.
    static Dictionary<int, double> Threads() { var all = new Dictionary<int, double>(); foreach (ProcessThread t in Process.GetCurrentProcess().Threads) if (OpenThread(0x800, 0, t.Id) is var h and not 0) { if (QueryThreadCycleTime(h, out var cycles) != 0) all[t.Id] = cycles / 1e6; CloseHandle(h); } return all; }
    var (used, since, own) = (new Dictionary<int, double>(), 0.0, GetCurrentThreadId());
    var settled = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
    settled.Tick += (_, _) => { settled.Stop(); (used, since) = (Threads(), began.Elapsed.TotalSeconds); };
    settled.Start();
    var end = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
    end.Tick += (_, _) => { end.Stop(); Say(); ShowWindow(source.Handle, 0); app.Shutdown(); };
    end.Start();
    // What Windows has of the window, which is what it would show: how many times a second that is another picture.
    var hwnd = source.Handle;
    new Thread(() =>
    {
        while (!Volatile.Read(ref stop))
        {
            looks.Add((began.Elapsed.TotalSeconds, WindowLooks.At(hwnd), Stopwatch.GetTimestamp()));
            Thread.Sleep(1);
        }
    }) { IsBackground = true, Name = "Looks" }.Start();
    app.Run();

    void Say()
    {
        var from = beats[0];
        foreach (var b in backs)
        {
            var part = looks.ToArray().Where(l => l.Clock > b && Stopwatch.GetElapsedTime(b, l.Clock).TotalSeconds < 2).Select(l => (Ms: Stopwatch.GetElapsedTime(b, l.Clock).TotalMilliseconds, l.Sum)).ToList();
            Console.WriteLine($"back: something to see after {part.FirstOrDefault(l => l.Sum != 0).Ms:0} ms, then black again at {string.Join(", ", part.SkipWhile(l => l.Sum == 0).Where(l => l.Sum == 0).Select(l => $"{l.Ms:0}"))}");
        }
        foreach (var s in starts)
        {
            string Part(double a, double b)
            {
                var c = came.Select(x => Stopwatch.GetElapsedTime(s, x).TotalMilliseconds).Where(x => x >= a && x < b).ToList();
                var seen = looks.ToArray().Select(l => (Ms: Stopwatch.GetElapsedTime(s, l.Clock).TotalMilliseconds, l.Sum)).Where(l => l.Ms >= a && l.Ms < b).ToList();
                var other = seen.Zip(seen.Skip(1), (x, y) => (y.Ms, New: x.Sum != y.Sum)).Where(x => x.New).Select(x => x.Ms).ToList();
                static string Of(List<double> l) { var g = l.Zip(l.Skip(1), (x, y) => y - x).ToList(); return $"{l.Count} (over 20 ms {g.Count(x => x > 20)}, worst {g.DefaultIfEmpty().Max():0})"; }
                return $"page {Of(c)}, seen {Of(other)}";
            }
            Console.WriteLine($"after a rest: first second {Part(0, 1000)}; second {Part(1000, 2000)}; third {Part(2000, 3000)}");
            foreach (var b in busies.Where(b => Stopwatch.GetElapsedTime(s, b.At).TotalMilliseconds is > -50 and < 1000)) Console.WriteLine($"    {b.Ms:0} ms at {Stopwatch.GetElapsedTime(s, b.At).TotalMilliseconds:0}: {b.What}");
        }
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
        Volatile.Write(ref stop, true);
        for (var t = 0.0; t < seconds; t++)
        {
            var part = looks.ToArray().Where(l => l.At >= t && l.At < t + 1).ToList();
            Console.WriteLine($"{t,5:0} s: looked {part.Count} times, {part.Zip(part.Skip(1), (a, b) => a.Sum != b.Sum).Count(o => o)} other pictures{(part.Count > 0 && part.Any(p => p.Sum == 0) ? $", black {part.Count(p => p.Sum == 0)} times" : "")}");
        }
        if (since > 0) Console.WriteLine("processor, millions of steps for each 60th of a second: " + string.Join(", ", Threads().Select(t => (t.Key, Ms: (t.Value - used.GetValueOrDefault(t.Key)) / (began.Elapsed.TotalSeconds - since) / 60)).OrderByDescending(t => t.Ms).Take(5).Select(t => FormattableString.Invariant($"{t.Ms:0.00}{(t.Key == own ? " the page" : " " + Named(t.Key))}"))));
        Console.WriteLine(view.Says);
        if (Of("shot", "") is { Length: > 0 } shot)
        {
            var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(size[0], size[1], 96 * source.CompositionTarget!.TransformToDevice.M11, 96 * source.CompositionTarget.TransformToDevice.M22, PixelFormats.Pbgra32);
            picture.Render(root);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(picture) } };
            using var file = System.IO.File.Create(shot);
            png.Save(file);
        }
        Console.WriteLine("late: " + string.Join("; ", lates.Take(20)));
        Console.WriteLine("long: " + string.Join("; ", long1.Take(20)));
    }
}

static bool Cloaked(nint window) => DwmGetWindowAttribute(window, 14, out var how, 4) == 0 && how != 0;
[DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint window, int what, ref int value, int size);
[DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint window, int what, out int value, int size);
[DllImport("user32")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint how);
[DllImport("user32")] static extern bool ShowWindow(nint window, int how);
[DllImport("kernel32")] static extern int GetCurrentThreadId();
static string Named(int id)
{
    var thread = OpenThread(0x800, 0, id);
    if (thread == 0) return "?";
    var name = GetThreadDescription(thread, out var text) >= 0 && Marshal.PtrToStringUni(text) is { Length: > 0 } said ? said : "no name";
    CloseHandle(thread);
    return name;
}
[DllImport("kernel32")] static extern nint OpenThread(int access, int inherit, int id);
[DllImport("kernel32")] static extern int GetThreadDescription(nint thread, out nint text);
[DllImport("kernel32")] static extern int CloseHandle(nint handle);
[DllImport("kernel32")] static extern int QueryThreadCycleTime(nint thread, out ulong cycles);
