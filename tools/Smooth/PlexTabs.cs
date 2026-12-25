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
