// Smooth plex <address of tools/DemoServer> [size=3840x2160] [cores=8]: how evenly pictures come while somebody goes from library to library of Plex.
// The window is the hidden one of Program.cs. The pages are shown as MainWindow.ShowTab does.
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast;
using VibeCast.Core;
using MenuItem = VibeCast.MenuItem;

internal static class PlexTabs
{
    public static void Run(string address, int[] size, Func<HwndSource, bool> hide, Action<HwndSource> show)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var how = new HwndSourceParameters("Smooth") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x08000000 | 0x80 | 0x20, Width = size[0], Height = size[1] };
        using var source = new HwndSource(how);
        if (!hide(source)) { Console.WriteLine("Windows doesn't hide the window, so nothing is measured."); return; }
        source.CompositionTarget!.BackgroundColor = Colors.Black;
        var scale = size[1] / 1080.0 / source.CompositionTarget.TransformToDevice.M11;
        var pages = new Grid { Margin = new Thickness(0, 112, 0, 0) };
        source.RootVisual = new Grid { Background = Ui.Background, LayoutTransform = new ScaleTransform(scale, scale), Children = { pages } };
        show(source);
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
            var shell = new Shell(new PlexServer(new System.Net.Http.HttpClient(), "smooth", address, "dev"));
            var libraries = await shell.Server.GetLibrariesAsync();
            var made = new Dictionary<int, BoardScreen>();
            BoardScreen Page(int i) => made.TryGetValue(i, out var p) ? p : made[i] = i == 0 ? new HomeScreen(shell) : new LibraryScreen(shell, libraries[i - 1]);
            var at = -1;
            void Tab(int to)
            {
                var (old, page, way) = (at < 0 ? null : Page(at), Page(to), to - at);
                if (old is not null) page.Follows(old);
                pages.Children.Clear();
                pages.Children.Add(page);
                page.SetActive(false);
                page.OnShown();
                if (old is not null) page.Enter(Math.Sign(way));
                at = to;
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => { foreach (var n in new[] { to + 1, to - 1 }) if (n >= 0 && n < 3) Page(n); });
            }
            Tab(0);
            await Task.Delay(3000);
            var (began, busy) = (0L, new List<(double At, double Ms, string What)>());
            var clock = new Stopwatch();
            var beats = new List<double>();
            var last = TimeSpan.Zero;
            Dispatcher.CurrentDispatcher.Hooks.OperationStarted += (_, _) => began = Stopwatch.GetTimestamp();
            Dispatcher.CurrentDispatcher.Hooks.OperationCompleted += (_, e) => { if (Stopwatch.GetElapsedTime(began).TotalMilliseconds is > 5 and var ms) busy.Add((clock.Elapsed.TotalMilliseconds - ms, ms, WayHome.Name(e.Operation))); };
            CompositionTarget.Rendering += (_, e) => { var t = ((RenderingEventArgs)e).RenderingTime; if (t == last) return; last = t; beats.Add(clock.Elapsed.TotalMilliseconds); };
            foreach (var (to, what) in new[] { (1, "films, first time"), (2, "series, first time"), (1, "films again"), (2, "series again"), (1, "films again"), (2, "series again") })
            {
                busy.Clear();
                beats.Clear();
                var stood = GC.GetTotalPauseDuration();
                clock.Restart();
                Tab(to);
                var press = clock.Elapsed.TotalMilliseconds;
                await Task.Delay(1800);
                var gaps = beats.Zip(beats.Skip(1), (a, b) => (At: a, Gap: b - a)).ToList();
                Console.WriteLine($"{what}: showing it {press:0} ms, {beats.Count(b => b < 1000)} pictures in the first second, first after {beats.FirstOrDefault():0} ms, longest pauses {string.Join(", ", gaps.OrderByDescending(g => g.Gap).Take(5).Select(g => $"{g.Gap:0} at {g.At:0}"))}, .NET stood still {(GC.GetTotalPauseDuration() - stood).TotalMilliseconds:0} ms");
                foreach (var b in busy) Console.WriteLine($"    {b.Ms:0} ms at {b.At:0}: {b.What}");
            }
        }
    }

    /// <summary>
    /// Smooth plexrest <address of DemoServer> [size=3840x2160] [rest=6] [turns=4] [video=<file>] [stop=as-is|later|none] [every=180]: the first movement on Plex's own home page after a rest.
    /// With a video, a small silent film plays over the title in focus during the rest, as Preview does it, and ends with the first press.
    /// </summary>
    public static void Rest(string address, int[] size, Func<string, string, string> of, Func<HwndSource, bool> hide, Action<HwndSource> show)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var how = new HwndSourceParameters("Smooth") { WindowStyle = unchecked((int)0x80000000) | 0x02000000, ExtendedWindowStyle = 0x08000000 | 0x80 | 0x20, Width = size[0], Height = size[1] };
        using var source = new HwndSource(how);
        if (!hide(source)) { Console.WriteLine("Windows doesn't hide the window, so nothing is measured."); return; }
        source.CompositionTarget!.BackgroundColor = Colors.Black;
        var scale = size[1] / 1080.0 / source.CompositionTarget.TransformToDevice.M11;
        var pages = new Grid { Margin = new Thickness(0, 112, 0, 0) };
        var host = new VideoHost { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Hidden };
        var scaled = new Grid { Background = Ui.Background, LayoutTransform = new ScaleTransform(scale, scale), Children = { pages } };
        for (var i = 0; i < int.Parse(of("layers", "0")); i++) // What a slower card would have to do.
            scaled.Children.Add(new System.Windows.Shapes.Rectangle { IsHitTestVisible = false, Fill = new LinearGradientBrush(Color.FromArgb(4, 10, 12, 15), Color.FromArgb(8, 30, 12, (byte)i), 90) });
        source.RootVisual = new Grid { Children = { scaled, host } };
        show(source);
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
            var shell = new Shell(new PlexServer(new System.Net.Http.HttpClient(), "smooth", address, "dev"));
            var home = new HomeScreen(shell);
            pages.Children.Add(home);
            home.OnShown();
            home.SetActive(true);
            await Task.Delay(3000);
            var (video, stopping) = (of("video", ""), of("stop", "as-is"));
            using var engine = video == "" ? null : new VlcEngine(shell.Settings);
            var (rest, every, turns) = (double.Parse(of("rest", "6"), System.Globalization.CultureInfo.InvariantCulture), int.Parse(of("every", "180")), int.Parse(of("turns", "4")));
            var clock = new Stopwatch();
            var (page, screen) = (new List<double>(), new List<double>());
            var busy = new List<string>();
            var motion = new VibeCast.Core.Motion();
            var (began, last, over) = (0L, TimeSpan.Zero, false);
            Dispatcher.CurrentDispatcher.Hooks.OperationStarted += (_, _) => began = Stopwatch.GetTimestamp();
            Dispatcher.CurrentDispatcher.Hooks.OperationCompleted += (_, e) => { if (Stopwatch.GetElapsedTime(began).TotalMilliseconds is > 8 and var ms) busy.Add($"{ms:0} ms at {clock.Elapsed.TotalMilliseconds - ms:0}: {WayHome.Name(e.Operation)}"); };
            CompositionTarget.Rendering += (_, e) => { var t = ((RenderingEventArgs)e).RenderingTime; if (t == last) return; last = t; page.Add(clock.Elapsed.TotalMilliseconds); motion.Add(clock.Elapsed.TotalMilliseconds, FirstMove.Moves); };
            var clocks = new List<(double At, int Mhz)>();
            new Thread(() => { while (!Volatile.Read(ref over)) { lock (screen) clocks.Add((clock.Elapsed.TotalMilliseconds, CardClock.Now)); Thread.Sleep(50); } }) { IsBackground = true }.Start();
            new Thread(() => { while (!Volatile.Read(ref over) && DwmFlush() >= 0) lock (screen) screen.Add(clock.Elapsed.TotalMilliseconds); }) { IsBackground = true }.Start();
            var keys = new[] { Nav.Right, Nav.Right, Nav.Right, Nav.Down, Nav.Right, Nav.Right, Nav.Down, Nav.Left, Nav.Up, Nav.Right, Nav.Up, Nav.Left, Nav.Left, Nav.Down, Nav.Up, Nav.Left };
            for (var turn = 0; turn <= turns * 2; turn++)
            {
                var rested = turn > 0 && turn % 2 == 1; // Each time after a rest, and then once more right away.
                if (rested && engine is not null)
                {
                    await Task.Delay(800);
                    using var media = new LibVLCSharp.Shared.Media(engine.Lib, new Uri(Path.GetFullPath(video)));
                    foreach (var o in new[] { ":no-audio", ":sub-track=999", ":input-fast-seek", ":network-caching=700", ":start-time=2" }) media.AddOption(o);
                    engine.Small.Hwnd = host.Handle;
                    engine.Small.CropGeometry = "16:9";
                    engine.Small.Play(media);
                    await Task.Delay(700);
                    (host.Width, host.Height, host.Margin) = (560 * scale, 315 * scale, new Thickness(70 * scale, 470 * scale, 0, 0));
                    host.Corner = (int)(10 * scale);
                    host.Visibility = Visibility.Visible;
                }
                await Task.Delay(TimeSpan.FromSeconds(rested ? rest : 0.6));
                var (stood, loaded, playing, mhz) = (GC.GetTotalPauseDuration(), ImageLoader.Loaded, engine?.Small.IsPlaying == true, CardClock.Now);
                page.Clear(); busy.Clear(); motion = new();
                clock.Restart();
                lock (screen) { screen.Clear(); clocks.Clear(); }
                if (playing)
                {
                    host.Visibility = Visibility.Hidden;
                    if (stopping == "as-is") _ = Task.Run(engine!.Small.Stop);
                    else if (stopping == "pause") engine!.Small.SetPause(true);
                }
                foreach (var k in keys) { home.OnNav(k); await Task.Delay(every); }
                string Of(List<double> all, double a, double b) { var part = all.Where(x => x >= a && x < b).ToList(); var gaps = part.Zip(part.Skip(1), (x, y) => y - x).Append(part.FirstOrDefault(b) - a).ToList(); return $"{part.Count,3} ({gaps.Count(g => g > 12.5),2} late, worst {gaps.Max(),3:0})"; }
                List<double> shown; lock (screen) shown = [.. screen];
                if (turn > 0) Console.WriteLine($"{(rested ? $"after {rest:0} s{(playing ? ", film ends" : "")}" : "right away")}: page {Of(page, 0, 1000)} then {Of(page, 1000, 2000)}; Windows {Of(shown, 0, 1000)} then {Of(shown, 1000, 2000)}; card {mhz} then {CardClock.Now} MHz, .NET {(GC.GetTotalPauseDuration() - stood).TotalMilliseconds:0} ms, {ImageLoader.Loaded - loaded} pictures");
                List<(double At, int Mhz)> speeds; lock (screen) speeds = [.. clocks];
                if (turn > 0) Console.WriteLine("    each 200 ms, pictures of the page at MHz: " + string.Join(", ", Enumerable.Range(0, 12).Select(i => $"{page.Count(x => x >= i * 200 && x < i * 200 + 200)} at {speeds.Where(x => x.At >= i * 200 && x.At < i * 200 + 200).Select(x => x.Mhz).DefaultIfEmpty().Min()}")));
                if (turn > 0) Console.WriteLine($"    {motion}");
                if (turn > 0) foreach (var b in busy) Console.WriteLine("    " + b);
                if (playing && stopping != "as-is") { await Task.Run(engine!.Small.Stop); }
            }
            over = true;
        }
    }
    [DllImport("dwmapi")] private static extern int DwmFlush();

    /// <summary>The home page itself, with what a server tells of.</summary>
    public static Launcher Home(string address) => new(new Shell(new PlexServer(new System.Net.Http.HttpClient(), "smooth", address, "dev")), _ => { }, new WebShelf(Path.Combine(Settings.Folder, "continue.json")), _ => { }, _ => { });

    private sealed class Shell(PlexServer server) : IShell
    {
        public Settings Settings { get; } = Settings.Load();
        public PlexServer Server { get; } = server;
        public ImageLoader Images { get; } = new(server, "smooth");
        public void Open(Screen screen) { }
        public void Play(PlexItem item, bool fromStart = false) { }
        public void FocusContent() { }
        public void SettingsChanged() { }
        public void SetSubtitles(SubtitleStyle style) { }
        public string CecStatus => throw new NotSupportedException();
        public Remotes Remotes => throw new NotSupportedException();
        public RemoteActions RemoteActions => throw new NotSupportedException();
        public OtherRemotes OtherRemotes => throw new NotSupportedException();
        public Controllers Controllers => throw new NotSupportedException();
        public void AskPad(PadInfo pad) { }
        public VoiceSearch Voice => throw new NotSupportedException();
        public Speech Speech => throw new NotSupportedException();
        public Receivers Receivers => throw new NotSupportedException();
        public void ShowSettings(string section) { }
        public Updates Updates => throw new NotSupportedException();
        public void RestartToUpdate() { }
        public void LookForUpdate() { }
        public void Restart() { }
        public void ShowChanges(string? at = null) { }
        public void ShowPluginNews() { }
        public void ArrangeHome() { }
        public void ChooseTheme() { }
        public void SignOut() { }
        public string? PlexAccountName => throw new NotSupportedException();
        public Task<Dictionary<string, SignInStatus>?> WebSignIns() => throw new NotSupportedException();
        public Task<bool> SignOut(WebApp app) => throw new NotSupportedException();
        public Titles Titles { get; } = new(server);
        public Preview Preview { get; } = new(null!, new VideoHost());
        public void LookAhead(PlexItem full) { }
        public void LookAhead(IEnumerable<PlexItem> titles) { }
        public void ShowMenu(Point? at, Func<IEnumerable<MenuItem>> items, string title, MenuCard? card = null) { }
        void IShell.ShowMenu(Func<IEnumerable<MenuItem>> items, string title, IReadOnlyList<News> news) { }
        public MenuCard Card(PlexItem item, string detail, double progress) => throw new NotSupportedException();
        public event Action? MenuClosed { add { } remove { } }
        public void OpenMenu() { }
        public List<(string Id, string Name)> AudioDevices() => throw new NotSupportedException();
        public PluginManager Plugins => throw new NotSupportedException();
        public ServerLink Link { get; } = new(Settings.Load(), () => Task.FromResult(new List<string>()));
        public Together Together => null!;
        public IDownloadSource? Downloads => null;
        public PlexOnline Online { get; } = new(new System.Net.Http.HttpClient(), "smooth", () => null, "http://127.0.0.1:9"); // Nothing is asked for outside this PC.
        public Upcoming Upcoming => throw new NotSupportedException();
        public WebShelf Shelf => throw new NotSupportedException();
        public void CloseScreen() { }
        public void PlayNow(PlexItem item, bool fromStart = false) { }
        public void Watch(WebPlace place) { }
        public void PlayNow(WebPlace place) { }
        public void OpenPage(WebPlace place) { }
        public string? OpenOffer(string url, string title, string? shows = null) => throw new NotSupportedException();
        public Catalog Catalog => throw new NotSupportedException();
        public TitleTalk Talk => throw new NotSupportedException();
    }
}
