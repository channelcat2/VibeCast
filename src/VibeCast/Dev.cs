#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Debug builds only. Drives the real app from a script, without taking the keyboard, and records what it shows.
/// VIBECAST_WINDOW=1280x720, VIBECAST_SCRIPT="wait:2000;Down;Select;shot:detail.png;state;quit".
/// VIBECAST_HDR=700,1 stands in for a screen that takes 700 ms to switch HDR and ignores the first request to turn it off. VIBECAST_HDR=on for one that is always in HDR.
/// </summary>
internal static class Dev
{
    /// <summary>A Debug build never switches the real screen, which somebody is usually looking at. Only VIBECAST_HDR=real does.</summary>
    public static readonly FakeHdr? Hdr = Environment.GetEnvironmentVariable("VIBECAST_HDR") is not { Length: > 0 } hdr ? new FakeHdr(300, 0)
        : hdr == "real" ? null : hdr == "on" ? new FakeHdr(300, 0) { On = true } : hdr.Split(',') is var a ? new FakeHdr(int.Parse(a[0]), a.Length > 1 ? int.Parse(a[1]) : 0) : null;

    /// <summary>The same for the Atmos setting of the sound output: VIBECAST_ATMOS=300.</summary>
    public static readonly FakeHdr? Atmos = Environment.GetEnvironmentVariable("VIBECAST_ATMOS") is { } ms ? new FakeHdr(int.Parse(ms), 0) : null;

    /// <summary>The same for surround, which a Debug build never switches for real either: VIBECAST_SURROUND=300 or real.</summary>
    public static readonly FakeHdr? Surround = Environment.GetEnvironmentVariable("VIBECAST_SURROUND") is not { Length: > 0 } wide ? new FakeHdr(300, 0) : wide == "real" ? null : new FakeHdr(int.Parse(wide), 0);

    /// <summary>The same for the format of music, which a Debug build only switches with VIBECAST_MUSIC=real.</summary>
    public static readonly FakeHdr? Music = Environment.GetEnvironmentVariable("VIBECAST_MUSIC") == "real" ? null : new FakeHdr(300, 0);

    internal sealed class FakeHdr(int ms, int ignored)
    {
        public volatile bool On;
        public bool Set(bool on)
        {
            if (!on && ignored-- > 0) { Note("off ignored"); return false; }
            Note(on ? "asked on" : "asked off");
            Task.Delay(ms).ContinueWith(_ => { On = on; Note("changed"); });
            return true;
        }
    }

    /// <summary>Controllers are read although this is a check. See "plug".</summary>
    public static volatile bool Pads;

    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly Lock Noting = new();
    /// <summary>Writes down what happened and whether the stand-in screen was in HDR then.</summary>
    [Conditional("DEBUG")]
    public static void Note(string what) { if (Hdr is not null) lock (Noting) Out($"{Clock.ElapsedMilliseconds,6} {(Hdr.On ? "HDR" : "sdr")} {what}"); }

    /// <summary>VIBECAST_MOTION=1 shows the movement of the home page over remote desktop too, where Windows asks for none.</summary>
    public static readonly bool Motion = Environment.GetEnvironmentVariable("VIBECAST_MOTION") == "1";

    public static Size? Size => Environment.GetEnvironmentVariable("VIBECAST_WINDOW")?.Split('x') is [var w, var h]
        ? new Size(double.Parse(w), double.Parse(h)) : null;

    /// <summary>The steps of the script. The step "feed" goes on with the lines that are written into steps.txt in the data folder, until the step "quit".</summary>
    private static async IAsyncEnumerable<string> Steps(string script)
    {
        const StringSplitOptions all = StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;
        foreach (var step in script.Split(';', all))
        {
            if (step != "feed") { yield return step; continue; }
            var file = Path.Combine(Settings.Folder, "steps.txt");
            File.WriteAllText(file, "");
            Mark("feed");
            for (var done = 0; ; await Task.Delay(30))
            {
                string[] lines;
                try { lines = File.ReadAllLines(file); }
                catch (IOException) { continue; }
                for (; done < lines.Length; done++) foreach (var next in lines[done].Split(';', all)) { yield return next; Mark("did " + next); }
            }
        }
    }

    /// <summary>Notes what happened and when, in milliseconds that another VibeCast on this PC counts too.</summary>
    [Conditional("DEBUG")]
    public static void Mark(string what) { if (Environment.GetEnvironmentVariable("VIBECAST_SCRIPT") is not null) lock (Noting) Out($"@{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()} {what}"); }

    public static async void Run(MainWindow w)
    {
        // Loaded comes just before Windows shows the window, and it can only be moved after that.
        await w.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        var desktop = FirstDesktop.Settle(new WindowInteropHelper(w).Handle);
        if (Environment.GetEnvironmentVariable("VIBECAST_SCRIPT") is not { } script) return;
        // A run on somebody's own library never moves their places or watched marks. VIBECAST_WRITE=1 lets it.
        VibeCast.Core.PlexServer.ReadOnly = Environment.GetEnvironmentVariable("VIBECAST_SERVER") is null && Environment.GetEnvironmentVariable("VIBECAST_WRITE") != "1";
        Out(desktop);
        _main = new WindowInteropHelper(w).Handle;
        var started = Process.GetCurrentProcess().StartTime;
        Out($"window shown after {(DateTime.Now - started).TotalMilliseconds:0} ms");
        try
        {
            await foreach (var step in Steps(script)) if (!await Step(w, step)) return;
        }
        catch (Exception e) { Out(e.ToString()); Environment.Exit(1); }
    }

    private static string? Restarted; // What it would have been for.

    /// <returns>Whether the script goes on.</returns>
    private static async Task<bool> Step(MainWindow w, string step)
    {
        var (name, arg) = step.Split(':', 2) is [var a, var b] ? (a, b) : (step, "");
        switch (name)
        {
            case "expect": // expect:where~page=SearchScreen repeats that step until what it says matches, for at most 20 seconds. expect:where~!page=none until it does not.
                await Expect(w, arg);
                break;
            case "phone": File.WriteAllText(Path.Combine(Settings.Folder, "for-" + arg + ".txt"), "now"); break; // phone:film tells the phone of a journey to go on.
            case "castswitch": await w.Casting.Toggle(); break; // As in the settings.
            case "casting": Out(w.Casting.Describe()); break;
            case "castgate": Out(await Task.Run(() => CastGate.Describe(arg.Length > 0 ? arg : null))); break; // castgate:C:/a.exe is about that program. Only looks at the networks and the firewall of this PC.
            case "wait": await Task.Delay(int.Parse(arg)); break;
            case "file": // file:C:/there/code.txt waits until another copy has written that, for at most a minute.
                for (var waits = Stopwatch.StartNew(); !File.Exists(arg) || new FileInfo(arg).Length == 0; await Task.Delay(50))
                    if (waits.Elapsed.TotalSeconds > 60) throw new TimeoutException($"EXPECTED {arg}, and it never came.");
                break;
            case "shot": if (w.Page is FairScreen games) { await games.Still(true); Shot(w, arg); await games.Still(false); } else Shot(w, arg); break;
            case "draw":
                // draw:x.png lets WPF paint its own page once more, with everything where it is now. On the unseen desktop shot: shows moved things in old places.
                // Without films and web pages.
                var paint = new RenderTargetBitmap((int)(w.ActualWidth * VisualTreeHelper.GetDpi(w).DpiScaleX), (int)(w.ActualHeight * VisualTreeHelper.GetDpi(w).DpiScaleX), 96 * VisualTreeHelper.GetDpi(w).DpiScaleX, 96 * VisualTreeHelper.GetDpi(w).DpiScaleX, PixelFormats.Pbgra32);
                paint.Render((Visual)w.Content);
                // The first one of a run stayed empty on TinyPuter, each time. The page itself is never transparent, so its first point tells.
                var point = new byte[4];
                paint.CopyPixels(new Int32Rect(0, 0, 1, 1), point, 4, 0);
                if (point[3] == 0) paint.Render((Visual)w.Content);
                using (var painted = File.Create(Path.Combine(Settings.Folder, arg))) new PngBitmapEncoder { Frames = { BitmapFrame.Create(paint) } }.Save(painted);
                break;
            case "bar":
                // bar:Select,4000 presses a key and tells each place that the timeline of the film shows until then.
                var (pressed, shown, places) = (Stopwatch.StartNew(), "", new List<string>());
                w.Dispatch(Enum.Parse<Nav>(arg.Split(',')[0]));
                while (pressed.ElapsedMilliseconds < int.Parse(arg.Split(',')[1]))
                {
                    if (w.Playback.Shown != shown) places.Add($"{pressed.ElapsedMilliseconds,5} ms: {shown = w.Playback.Shown}");
                    await Task.Delay(15);
                }
                Out($"bar after {arg}\n  " + string.Join("\n  ", places));
                break;
            case "underline": w.Playback.Press(arg); break; // underline:page presses the button of that name under the timeline.
            case "saver": // saver:3000 lets the screensaver start after so many milliseconds, saver:0 never. saver says how it is.
                if (arg != "") Saver.Pretend = long.Parse(arg);
                Out(w.Saver.Describe());
                break;
            case "quiet": // What plugins are hosts, asked on another thread as they do.
                var hosts = w.Plugins.Running.Select(r => (r.Manifest.Id, r)).ToArray();
                Out("quiet: " + await Task.Run(() => string.Join(", ", hosts.Select(t => $"{t.Id} {((IPluginHost)t.r).Quiet}, nobody pressed anything for {((IPluginHost)t.r).Idle.TotalSeconds:0} s"))));
                break;
            case "resumed": w.Saver.Resumed(arg != "alone"); await Task.Delay(300); break; // As when the PC woke up.
            case "memory": if (arg is "rest" or "wake") { if (arg == "rest") Lean.Rest(); else Lean.Wake(); await Task.Delay(5000); } Out(Census.Take(arg == "tidy")); break; // What its own memory consists of. memory:tidy cleans up first.
            case "state": Out(w.Playback.Describe() + "\n" + w.Preview.Describe()); break;
            case "playing":
                // Waits for the film's first picture, for at most 20 seconds.
                var starting = Stopwatch.StartNew();
                while (!w.Playback.Pictured && starting.ElapsedMilliseconds < 20000) await Task.Delay(50);
                Out($"playing after {starting.ElapsedMilliseconds} ms");
                break;
            case "uncovered": while (w.Home.Covering) await Task.Delay(50); break; // Until then, buttons do nothing.
            case "realmouse":
                // realmouse:0.5,0.4 moves the real pointer, only when nobody is using the PC. It goes back at the end. realmouse alone says what Windows shows.
                if (arg != "")
                {
                    if (!FirstDesktop.InUse(new WindowInteropHelper(w).Handle)) { Out("realmouse skipped, on another desktop"); break; }
                    var touched = new LastInput { Size = 8 };
                    GetLastInputInfo(ref touched);
                    if (((uint)Environment.TickCount - touched.Time) / 1000 is < 180 and var s) { Out($"realmouse skipped, PC idle for {s} s"); break; }
                    if (_was is null && GetCursorPos(out var was)) { _was = was; w.Closed += (_, _) => SetCursorPos(was.X, was.Y); }
                    var to = w.PointAt(double.Parse(arg.Split(',')[0]) * w.ViewSize.Width, double.Parse(arg.Split(',')[1]) * w.ViewSize.Height);
                    var dots = VisualTreeHelper.GetDpi(w).DpiScaleX;
                    SetCursorPos((int)(to.X * dots), (int)(to.Y * dots));
                    await Task.Delay(250);
                }
                var info = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
                GetCursorInfo(ref info);
                var under = new System.Text.StringBuilder(80);
                GetClassNameW(WindowFromPoint(info.At), under, 80);
                Out($"real pointer {(info.Flags == 1 && info.Cursor != 0 ? "shows" : "hidden")} (flags {info.Flags}) over {under.ToString().Split('[')[0]}{(GetAncestor(WindowFromPoint(info.At), 3) == new WindowInteropHelper(w).Handle ? "" : ", NOT OURS")}");
                break;
            case "pointer": Out($"pointer {(Pointer.Hidden ? "hidden" : "shows")}, WPF {System.Windows.Input.Mouse.OverrideCursor?.ToString() ?? "own"}, page {(w.Web.Active ? await w.Web.Evaluate(PageCursor) : "-")}"); break;
            case "menu": Out(w.Escape.Describe()); break;
            case "into": w.Escape.Into(arg); await Task.Delay(300); break; // into:Filter opens the list behind that line of the menu.
            case "subs": w.Playback.ToggleSubtitles(); await Task.Delay(100); break;
            case "tracks": Out("subtitles " + string.Join(" | ", w.Playback.SubtitleChoices().Select(c => (c.Current ? "*" : "") + c.Label))); break;
            case "track": w.Playback.SubtitleChoices()[int.Parse(arg)].Pick(); break; // track:0 is off.
            case "about": w.Playback.OpenAbout(); await Task.Delay(100); break;
            case "details": w.Playback.OpenDetails(); await Task.Delay(100); break;
            case "down": // down:Escape goes through the window as that key of a real keyboard does, without pressing it.
                w.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(w)!, 0, Enum.Parse<System.Windows.Input.Key>(arg)) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
                await Task.Delay(120);
                break;
            case "focus": // Which window hears the keyboard, and what WPF makes of it. Only means something with tools/unseen.ps1.
                if (arg == "window" && FirstDesktop.Unseen) { SetActiveWindow(new WindowInteropHelper(w).Handle); await Task.Delay(300); }
                if (arg == "away" && FirstDesktop.Unseen) // Another window is in front, until focus:window.
                {
                    _other ??= new Window { Width = 200, Height = 100, ShowActivated = false };
                    _other.Show();
                    SetActiveWindow(new WindowInteropHelper(_other).Handle);
                    await Task.Delay(300);
                }
                if (arg == "watch") // Says so from now on whenever it changes.
                {
                    var (heard, began) = ("", Stopwatch.StartNew());
                    _watch = new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(15), System.Windows.Threading.DispatcherPriority.Send, (_, _) =>
                    {
                        if (Hears(w) is var now && now != heard) Out($"{began.ElapsedMilliseconds} ms: {heard = now}");
                    }, w.Dispatcher);
                }
                else Out(Hears(w));
                break;
            case "hit": // hit:27 is the key Right, given to whatever window hears the keyboard, as Windows does. hit:5D,800 holds it for so long.
                var (hitKey, hitFor) = (Convert.ToInt32(arg.Split(',')[0], 16), arg.Contains(',') ? int.Parse(arg.Split(',')[1]) : 0);
                MenuHold.Pretend = hitFor > 0 ? hitKey : 0;
                PostMessageW(GetFocus(), 0x100, hitKey, 1 | (1 << 24));
                await Task.Delay(hitFor);
                MenuHold.Pretend = 0;
                PostMessageW(GetFocus(), 0x101, hitKey, unchecked((nint)0xC1000001));
                await Task.Delay(150);
                break;
            case "write": // write:du goes in as the text that a real keyboard gives. "_" is a space.
                foreach (var c in arg)
                {
                    w.RaiseEvent(new System.Windows.Input.TextCompositionEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, new System.Windows.Input.TextComposition(System.Windows.Input.InputManager.Current, w, c == '_' ? " " : c.ToString())) { RoutedEvent = System.Windows.Input.TextCompositionManager.PreviewTextInputEvent });
                    await Task.Delay(60);
                }
                break;
            case "mode": w.ToggleFullscreen(); await Task.Delay(400); break;
            case "window": // window:900x600 gives it that size first.
                if (arg.Split('x') is [var newWidth, var newHeight]) { (w.Width, w.Height) = (int.Parse(newWidth), int.Parse(newHeight)); await Task.Delay(300); }
                Out($"full={w.Fullscreen} style={w.WindowStyle} at {w.Left:0},{w.Top:0} size {w.ActualWidth:0}x{w.ActualHeight:0} view {w.ViewSize.Width:0}x{w.ViewSize.Height:0} "
                    + $"escape={w.Escape.IsOpen} " + string.Join(" ", w.Playback.Overlays.Select(o => $"overlay {o.Left:0},{o.Top:0} {o.ActualWidth:0}x{o.ActualHeight:0}")));
                break;
            case "move": (w.Left, w.Top) = (w.Left + 40, w.Top + 30); await Task.Delay(200); break;
            case "scrub":
                foreach (var f in arg.Split(',')) { w.Playback.ShowHover(double.Parse(f)); w.Playback.Scrub(double.Parse(f)); await Task.Delay(40); }
                break;
            case "press": Out(w.Playback.PressTimeline(double.Parse(arg.Split(',')[0]), double.Parse(arg.Split(',')[1]))); break;
            case "release": w.Playback.EndScrub(); break;
            case "wheel": // wheel:-120,0.3,0.05 turns the wheel over that place, as Windows would tell it.
            {
                var turn = arg.Split(',');
                var below = w.Root.InputHitTest(new Point(double.Parse(turn[1]) * w.ViewSize.Width, double.Parse(turn[2]) * w.ViewSize.Height));
                foreach (var wheeled in new[] { UIElement.PreviewMouseWheelEvent, UIElement.MouseWheelEvent })
                    if (new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, int.Parse(turn[0])) { RoutedEvent = wheeled } is var e1) { below?.RaiseEvent(e1); if (e1.Handled) break; }
                Out($"wheel {arg} -> {below?.GetType().Name}");
                break;
            }
            case "sidewheel": PostMessageW(new WindowInteropHelper(w).Handle, 0x20E, int.Parse(arg) << 16, 0); await Task.Delay(100); break; // sidewheel:120 tilts the wheel to the right.
            case "mouse": MouseAt(w, arg); await Task.Delay(120); break;
            case "capture":
                // capture:0.3,0.4 gives what is there the mouse, so that the steps of mouse: reach it even while another program's window lies over VibeCast.
                var spot = arg.Split(',').Select(double.Parse).ToArray();
                var over = w.PointAt(spot[0] * w.ViewSize.Width, spot[1] * w.ViewSize.Height);
                var dpiHere = VisualTreeHelper.GetDpi(w).DpiScaleX;
                var small = w.Together.Corner.Frame;
                var mine = new Window[] { w.Together.Quick.Window, w.Together.Tab.Window, w.Together.Bar.Window, w.Together.Card.Window, w.Together.Polls.Window, w.Together.Note.Window };
                var root = (UIElement)(mine.FirstOrDefault(o => o.IsVisible && !w.Escape.Window.IsVisible && new Rect(o.Left, o.Top, o.Width, o.Height).Contains(over))?.Content ?? (w.Escape.Window.IsVisible ? w.Escape.Window.Content : small.IsVisible && new Rect(small.Left, small.Top, small.Width, small.Height).Contains(over) ? small.Content : w.Playback.Overlays.FirstOrDefault(o => new Rect(o.Left, o.Top, o.Width, o.Height).Contains(over))?.Content ?? w.Content));
                var on = root.InputHitTest(root.PointFromScreen(new Point(over.X * dpiHere, over.Y * dpiHere)));
                Out($"capture {arg} -> {on?.GetType().Name} {on?.CaptureMouse()}");
                break;
            case "app": w.SwitchTo(WebApp.All.FirstOrDefault(a => a.Id == arg)); await Task.Delay(300); break;
            case "choose": w.OpenApp(WebApp.All.FirstOrDefault(a => a.Id == arg), w.PageApps.FirstOrDefault(p => p.Id == arg)); await Task.Delay(300); break; // As from its card.
            case "partymode": w.Together.SetMode(arg); break;
            case "home": w.GoHome(); await Task.Delay(300); break;
            case "web": Out(w.Web.Describe()); break;
            case "crash": // crash:page ends the process of the page in front, crash:browser that of the whole browser.
                if (arg == "page") _ = w.Web.Call("Page.crash", new { }); else if (w.Web.View?.CoreWebView2 is { } dies) Process.GetProcessById((int)dies.BrowserProcessId).Kill();
                break;
            case "trouble": Out(w.Web.DescribeTrouble()); break; // The screen for an app that doesn't load.
            case "internet": Internet.Pretend = arg switch { "works" => InternetNow.Works, "gone" => InternetNow.Gone, "signin" => InternetNow.WantsSignIn, _ => null }; break;
            case "js": Out("js " + await w.Web.Evaluate(arg)); break;
            case "early": await w.Web.Call("Page.enable", new { }); await w.Web.Call("Page.addScriptToEvaluateOnNewDocument", new { source = File.ReadAllText(arg) }); break; // For later pages, before their own scripts.
            case "jsfile": Out("js " + await w.Web.Evaluate(File.ReadAllText(arg))); break;
            case "until":
                // Waits for the page to reach a state, for at most 20 seconds.
                var since = Stopwatch.StartNew();
                while (await w.Web.Evaluate($"!!({arg})") != "true" && since.ElapsedMilliseconds < 20000) await Task.Delay(100);
                Mark($"until {arg}: {since.ElapsedMilliseconds} ms");
                break;
            case "webpost":
                // A key message to the browser's own window: the path a real key takes, without needing the focus.
                // Gives the page the focus inside this program only. The window in use on the desktop keeps the keyboard.
                w.Web.View?.Focus();
                var child = nint.Zero;
                var seen = "";
                EnumChildWindows(new WindowInteropHelper(w).Handle, (h, _) =>
                {
                    var cls = new System.Text.StringBuilder(80);
                    GetClassNameW(h, cls, 80);
                    seen += $"{cls}{(IsWindowVisible(h) ? "+" : "-")} ";
                    if (cls.ToString() == "Chrome_WidgetWin_1" && IsWindowVisible(h)) child = h;
                    return true;
                }, 0);
                if (child == 0) Out("no page window in: " + seen);
                var code = Convert.ToInt32(arg, 16);
                PostMessageW(child, 0x100, code, 1 | (1 << 24));
                PostMessageW(child, 0x101, code, unchecked((nint)0xC1000001));
                await Task.Delay(300);
                break;
            case "webkey": w.Web.Press(arg, char.ToUpperInvariant(arg[0]), arg); await Task.Delay(100); break;
            case "webmouse":
                // webmouse:400,300 moves over the page, in page pixels. A third value clicks, or is "down", "drag" or "up" for a drag.
                var m = arg.Split(',');
                var (px, py) = (double.Parse(m[0]), double.Parse(m[1]));
                Pointer.Pretend = ((int)px, (int)py);
                await w.Web.Call("Input.dispatchMouseEvent", new { type = "mouseMoved", x = px, y = py, button = m.Length > 2 && m[2] is ("drag" or "up") ? "left" : "none", buttons = m.Length > 2 && m[2] is ("drag" or "up") ? 1 : 0 });
                if (m.Length > 2 && m[2] != "drag")
                    foreach (var type in m[2] == "down" ? ["mousePressed"] : m[2] == "up" ? ["mouseReleased"] : new[] { "mousePressed", "mouseReleased" })
                        await w.Web.Call("Input.dispatchMouseEvent", new { type, x = px, y = py, button = "left", clickCount = 1 });
                await Task.Delay(60);
                break;
            case "cornershot": if (w.Together.Corner.Web is { } small1) await small1.Shot(Path.Combine(Settings.Folder, arg)); break; // The page of the small picture, as far as it draws anything.
            case "webwheel": // webwheel:-120,0.5,0.5 turns the wheel over that place of a web page, as Windows tells its browser. webwheel:-120,0.5,0.5,3 does it three times, a moment apart.
            {
                var turn = arg.Split(',');
                nint browser = 0;
                EnumChildWindows(new WindowInteropHelper(w).Handle, (h, _) =>
                {
                    var name = new System.Text.StringBuilder(80);
                    GetClassNameW(h, name, 80);
                    if (name.ToString() == "Chrome_WidgetWin_1" && IsWindowVisible(h)) browser = h;
                    return true;
                }, 0);
                GetWindowRect(browser, out var pane);
                var (atX, atY) = ((int)(pane.L + double.Parse(turn[1]) * (pane.R - pane.L)), (int)(pane.T + double.Parse(turn[2]) * (pane.B - pane.T)));
                for (var i = turn.Length > 3 ? int.Parse(turn[3]) : 1; i > 0; i--) { PostMessageW(browser, 0x20A, (nint)(int.Parse(turn[0]) << 16), (atY << 16) | (atX & 0xFFFF)); await Task.Delay(30); }
                Out($"webwheel {arg} -> {(browser == 0 ? "no page" : $"{pane.R - pane.L}x{pane.B - pane.T}")}");
                await Task.Delay(400);
                break;
            }
            case "webshot": await w.Web.Shot(Path.Combine(Settings.Folder, arg)); break;
            case "version": Out($"version {Updates.Version}, {w.Updates.Status}"); break;
            case "update":
                // Looks for an update and says everything the settings show until that is over.
                var (looked, told) = (Stopwatch.StartNew(), "");
                void Say() { if (w.Updates.Status != told) Out($"{looked.ElapsedMilliseconds,6} ms {told = w.Updates.Status}, bar {w.Updates.Share:0.000}"); }
                w.Updates.Changed += Say;
                _ = w.Updates.Check(true);
                if (arg == "") while (w.Updates.Busy) await Task.Delay(50);
                w.Updates.Changed -= Say;
                break;
            case "discover" when arg == "bare": (w.Page as DiscoverScreen)?.Bare(); break; // Only the posters, for the picture of its card.
            case "discover": Out((w.Page as DiscoverScreen)?.Describe() ?? "discover: not open"); break;
            case "fair": Out(w.Page is FairScreen fair ? fair.Try(arg) : "fair: not open"); break; // fair:hub, fair:packs, fair:darts and so on go there at once.
            case "anime": Out(w.Page switch { AnimeScreen all => all.Describe(), AnimeTitleScreen one => one.Describe(), _ => "anime: not open" }); break;
            case "arcade":
                // arcade tells about the crane machines, arcade:row.png keeps what is seen, arcade:open opens them, arcade:setup,Classic one with films, arcade:hold,left and arcade:free,left steer,
                // arcade:point,0.1,-0.2 and arcade:click,0.1,-0.2 are the mouse, and with arcade:give something is won.
                var cranes = w.Page as CranePage;
                if (arg == "open") w.ChooseArcade();
                else if (arg.StartsWith("way,")) cranes?.Scene_?.Stands(float.Parse(arg[4..], System.Globalization.CultureInfo.InvariantCulture));
                else if (arg.StartsWith("setup"))
                {
                    // One machine as somebody else fills it, with invented films.
                    var won = Enumerable.Range(0, 12).Select(i => new CranePrize($"film{i}", $"The film number {i + 1}") { Rarity = (CraneRarity)(i % 5), About = "2026", Kind = i % 4 == 3 ? CraneKindOf.Series : CraneKindOf.Film, Year = 1980 + i * 4, Detail = "Drama · 1 h 48 min", Story = "Somebody finds a letter that has not been written yet, and sets out to meet the one who will send it." }).ToList();
                    w.Open(new CraneScreen(w, new(arg.Length > 6 ? Enum.Parse<CraneKind>(arg[6..]) : CraneKind.Bridge, won) { Tries = 2, Player = () => "Dana", Played = g => Out($"crane played: {g.Count}"), Won = p => Out($"crane won: {p.Id}"), Ended = () => Out("crane ended") }));
                }
                else if (arg.EndsWith(".png") && cranes?.Photo() is { } picture)
                {
                    var p0 = await picture;
                    using var file1 = File.Create(Path.Combine(Settings.Folder, arg));
                    new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(p0.Width, p0.Height, 96, 96, PixelFormats.Bgr32, null, p0.Pixels, p0.Width * 4)) } }.Save(file1);
                }
                else if (arg == "give") cranes?.Give();
                else if (arg.StartsWith("hold,") || arg.StartsWith("free,")) cranes?.Hold(arg[5..], arg[0] == 'h');
                else if (arg.StartsWith("point,") || arg.StartsWith("click,")) cranes?.Mouse(float.Parse(arg.Split(',')[1]), float.Parse(arg.Split(',')[2]), arg[0] == 'c');
                else Out(cranes?.Describe() ?? "cranes: not open");
                break;
            case "store":
                // store tells about the video store, store:shop.png keeps what its window shows, store:to,120 goes to a box, and store:click,0.1,-0.2 clicks there.
                var shop = w.Page as StoreScreen;
                if (arg.EndsWith(".png") && shop?.Photo() is { } photo)
                {
                    var (dots, wide0, high0) = await photo;
                    using var file0 = File.Create(Path.Combine(Settings.Folder, arg));
                    new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(wide0, high0, 96, 96, PixelFormats.Bgr32, null, dots, wide0 * 4)) } }.Save(file0);
                }
                else if (arg.StartsWith("to,")) shop?.GoTo(int.Parse(arg[3..]));
                else if (arg == "walk") shop?.Walk(); // The line Walk around of its menu.
                else if (arg.StartsWith("drag,")) shop?.Drag(float.Parse(arg.Split(',')[1]), float.Parse(arg.Split(',')[2])); // In parts of the height.
                else if (arg.EndsWith(".txt")) File.WriteAllText(Path.Combine(Settings.Folder, arg), shop?.Trace() ?? ""); // Each picture since the last time: when, for how long, where one stands and looks.
                else if (arg.StartsWith("click,")) shop?.Click(float.Parse(arg.Split(',')[1]), float.Parse(arg.Split(',')[2]));
                else Out(shop?.Describe() ?? "store: not open");
                break;
            case "fromstart": w.Tv.FromStart(); break;
            case "ads": Out(await w.Tv.Shoot(Path.Combine(Settings.Folder, arg)) ? "commercials: " + arg : "commercials: none"); break; // ads:a.png is the picture of the commercials, which a shot does not have.
            case "cable": Out($"{w.Tv.Describe()} | {(w.Page as CableScreen)?.Describe()}"); break;
            case "planes" when arg.EndsWith(".png"): // The same of Airplanes.
                using (var f = File.Create(Path.Combine(Settings.Folder, arg))) new PngBitmapEncoder { Frames = { BitmapFrame.Create(w.Flight!.Drawn()) } }.Save(f);
                break;
            case "planes": Out(w.Flight?.Describe() ?? "airplanes: not open"); break;
            case "look" when arg == "": Out($"look {Theming.Now.Id}: panel {Theming.Panel.Color}, accent {Theming.Accent.Color}"); break; // look alone tells the colours of this moment.
            case "look": // look:neon,8000 changes how the menus look while they are up, as slowly as that.
                if (arg.Contains(',')) Theming.ChangeMs = int.Parse(arg.Split(',')[1]);
                Theming.Take(MenuLooks.Of(HomeTheme.Of(arg.Split(',')[0]), DateTime.Now)); break;
            case "theme" when arg.EndsWith(".png"): // theme:a.png is the picture that the graphics card made last, which a shot does not always have.
                using (var f = File.Create(Path.Combine(Settings.Folder, arg))) new PngBitmapEncoder { Frames = { BitmapFrame.Create(w.Home.ThemeDrawn()) } }.Save(f);
                break;
            case "theme": if (arg == "") Out(w.Home.ThemeSays); else w.ChooseTheme(); await Task.Delay(100); break; // theme says how it is drawn, theme:choose opens the strip.
            case "settings": if (arg == "") w.ShowSettings(); else w.ShowSettings(arg); await Task.Delay(600); break;
            case "native": // native:2000 opens a page that draws in a window of its own, as a game does, after so long.
                w.OpenPlugin(new PluginApp("native", new Look("Native", "", Look.Rgb(0x2B1B5A), Look.Rgb(0x7E62C9), Look.Rgb(0xB9A7EE), []), () => new NativePage(int.Parse(arg))));
                break;
            case "places": // places:1860,980/60,980 is where a game would show the people of the party, oneself first. Native then counts as a running game.
            {
                NativePage.Played = true;
                var ids = new[] { w.Together.Me }.Concat(w.Together.Party?.Members.Where(m => m != w.Together.Me) ?? []).OfType<string>();
                w.Together.Places = ids.Zip(arg.Split('/'), (id, at) => (id, At: at.Split(','))).ToDictionary(p => p.id, p => new Point(double.Parse(p.At[0]), double.Parse(p.At[1])));
                break;
            }
            case "standing": (NativePage.Played, NativePage.Stood) = (arg != "", arg == "behind"); break; // standing:busy is a page in the middle of something, standing:behind one that stands behind the game of another program, and standing: neither.
            case "pressed": Out(NativePage.Heard); break; // The keys that page has got.
            case "tell": w.Upkeep.PretendUpdated(); break; // The card about what an update brought waits for its moment.
            case "notice": w.Upkeep.Card.Offer([new(News.Own, MenuIcons.Logo, Updates.Version, arg, ChangesPage.Own)]); break;
            case "changes": w.ShowChanges(arg == "" ? null : arg); break; // changes:Retro games begins with that plugin.
            case "changed": Out($"changes open {w.Upkeep.List.IsOpen}, {w.Upkeep.List.Said}"); break;
            case "noticed": Out($"notice open {w.Upkeep.Card.IsOpen}, restarted for {Restarted ?? "nothing"}, {w.Upkeep.Card.Said}"); break;
            case "ready": // ready:9.0.0 is as if that version waited for the restart. Without a version there is none. Restarts are only noted from here on.
                w.Upkeep.InsteadOfRestart = what => Out($"would restart for {Restarted = what}");
                if (arg != "") w.Updates.Pretend(arg);
                break;
            case "finds": // finds:9.0.0 is as if looking for an update found that version, finds:none and finds:failed as if it did not. Restarts are only noted.
                w.Upkeep.InsteadOfRestart = what => Out($"would restart for {Restarted = what}");
                w.Updates.Finds(arg);
                break;
            case "welcome": Out(w.Welcome); break; // Only with VIBECAST_WELCOME=1, and when it is due.
            case "lookup": w.LookForUpdate(); break;
            case "updating": Out($"updating {(w.Over.Page as UpdateScreen)?.Said ?? "closed"}, restarted for {Restarted ?? "nothing"}"); break; // The page with all updates.
            case "curtain": Out($"update screen {await Curtain.Show(new Rect(0, 0, 1280, 720), false, "", arg)}"); break; // For plugins, by the words for them.
            case "restart": w.RestartToUpdate(); if (w.Upkeep.InsteadOfRestart is null) return false; break;
            case "mem": Out($"render tier {RenderCapability.Tier >> 16}, remote session {SystemParameters.IsRemoteSession}, memory {Process.GetCurrentProcess().WorkingSet64 >> 20} MB, on the graphics card {CardMemory.Read()?[0]} MB, all programs {CardMemory.Read()?[2]} MB"); break;
            case "atmos":
                var sink = SpatialSound.Output();
                Out($"atmos {(sink is null ? "no output" : SpatialSound.Read(sink))} owed={w.Settings.AtmosToRestore is not null}");
                break;
            case "surround":
                Out($"surround {(SurroundOutput.Default() is { } speakers ? SurroundOutput.Read(speakers) : "no output")} owed={w.Settings.SurroundToRestore is not null}");
                break;
            case "display":
                // Writes back the state it read, which checks the call without changing the screen.
                var d = Displays.Choose(null);
                var hdr = Displays.GetHdr(d.Device);
                Out($"{d} hdr={hdr} {Displays.CurrentHz(d.Device)} Hz, same-state set ok={Displays.SetHdr(d.Device, hdr.On)}, after={Displays.GetHdr(d.Device)}");
                break;
            case "front":
                // Asks for the front with the right to it, as after somebody pressed something. A check must be refused.
                var refused = FirstDesktop.Refused;
                Program.LightScreen();
                w.Activate();
                await Task.Delay(500);
                Out($"front {GetForegroundWindow() == new WindowInteropHelper(w).Handle}, refused {FirstDesktop.Refused - refused}, {FirstDesktop.Refused} in all");
                break;
            case "appcommand": // appcommand:7,800 is the Home key held for so long, which Windows tells again and again.
                var (command, commandFor) = (int.Parse(arg.Split(',')[0]), arg.Contains(',') ? int.Parse(arg.Split(',')[1]) : 0);
                MenuHold.Pretend = commandFor > 0 && command == 7 ? 0xAC : 0;
                for (var left = commandFor; ; left -= 100)
                {
                    SendMessageW(new WindowInteropHelper(w).Handle, 0x319, 0, command << 16);
                    if (left <= 0) break;
                    await Task.Delay(Math.Min(left, 100));
                }
                MenuHold.Pretend = 0;
                await Task.Delay(60);
                break;
            case "key":
                // Real key presses go to whatever has the keyboard, so only when nobody is using the PC.
                var idle = new LastInput { Size = 8 };
                GetLastInputInfo(ref idle);
                var seconds = ((uint)Environment.TickCount - idle.Time) / 1000;
                if (!FirstDesktop.InUse(new WindowInteropHelper(w).Handle)) { Out($"key {arg} skipped, on another desktop"); break; }
                if (!w.IsActive && seconds > 180 && Environment.GetEnvironmentVariable("VIBECAST_DESKTOP") == "current") { FirstDesktop.MayActivate = true; w.Activate(); await Task.Delay(300); FirstDesktop.MayActivate = false; }
                if (GetForegroundWindow() != new WindowInteropHelper(w).Handle) { Out($"key {arg} skipped, PC idle for {seconds} s"); break; }
                var vk = Convert.ToByte(arg, 16);
                keybd_event(vk, 0, 1, 0);
                keybd_event(vk, 0, 3, 0);
                await Task.Delay(150);
                break;
            case "cec":
                // Button codes as the TV sends them, such as cec:01. A minus lets go: cec:-01.
                w.Cec.OnKey(Convert.ToInt32(arg.TrimStart('-'), 16), arg[0] == '-');
                await Task.Delay(60);
                break;
            case "remote": w.Remotes.Pretend(arg, 84, true); break;
            case "loose": // loose:C,209 is a button of a remote that isn't in the list, by page and usage.
                w.Remotes.PretendLoose(Convert.ToInt32(arg.Split(',')[0], 16), Convert.ToInt32(arg.Split(',')[1], 16), true);
                await Task.Delay(60);
                w.Remotes.PretendLoose(Convert.ToInt32(arg.Split(',')[0], 16), Convert.ToInt32(arg.Split(',')[1], 16), false);
                await Task.Delay(300);
                break;
            case "combo": // combo:CS,T is a key with Ctrl and Shift from a remote. A is Alt, W the Windows key.
                var (held, letter) = (arg.Split(',')[0], Enum.Parse<System.Windows.Input.Key>(arg.Split(',')[1]));
                var (ct, sh, al, wi) = (held.Contains('C'), held.Contains('S'), held.Contains('A'), held.Contains('W'));
                var keyCode = System.Windows.Input.KeyInterop.VirtualKeyFromKey(letter);
                if (w.OtherRemotes.Learning) w.OtherRemotes.LearnKey(letter, keyCode, ct, sh, al, wi);
                else Out($"combo {arg} {w.OtherRemotes.OnKey(keyCode, ct, sh, al, wi, false, false, true)}");
                await Task.Delay(300);
                break;
            case "bluetooth": w.Remotes.Start(new WindowInteropHelper(w).Handle); await Task.Delay(3000); Out(w.Remotes.Check()); break; // Looks at what is really paired.
            case "report": Out(w.Remotes.PretendReport()); await Task.Delay(1500); w.Remotes.Examine(false); Out(w.Remotes.Report()); break; // Of everything that is plugged in.
            case "helper": w.Remotes.PretendHelper(); break; // Started beside this with: VibeCast.RemoteHelper.exe play packets.txt 20000
            case "heard": Out(w.Remotes.Heard2 + "helper " + w.Remotes.Helper.Status); break;
            case "adapter": w.Remotes.Helper.AdapterArrived(); Out("helper " + w.Remotes.Helper.Status); break;
            case "helperon": w.Remotes.Helper.Pretend(true, arg == "restart"); break; // Only how it looks.
            case "helperneeded": w.Remotes.PretendSigns("Chromecast Remote", arg != "no"); break; // helperneeded:no is a remote whose arrows came by way of Windows.
            case "helperold": w.Remotes.Helper.PretendOld(int.Parse(arg)); break; // An installed helper of that version.
            case "helperrefuse": w.Remotes.Helper.Refuses = arg != "no"; break; // The answer to Windows' question, which a test never brings up.
            case "helperoff": await w.Remotes.Helper.TurnOff(); break;
            case "helperasks": Out("helper " + w.HelperOffer.Describe()); break;
            case "nearby": w.Remotes.PretendNearby(arg); break;
            case "section": w.ShowSettings(arg); await Task.Delay(500); break;
            case "script" when arg != "": // script:lines.txt keeps all of it.
                await File.WriteAllLinesAsync(Path.Combine(Settings.Folder, arg), (await w.Guide.Script()).Lines.Select(l => $"{l.At:h\\:mm\\:ss} {l.Text}"));
                break;
            case "script": // All that is said in what is on, and what was until now, as the assistant gets it.
                var ((allOfIt, script), heardNow) = (await w.Guide.Script(), await w.Guide.Story());
                Out($"script whole={allOfIt} {script.Count} lines, {(script.Count > 0 ? $"{script[0].At.TotalSeconds:0}s “{script[0].Text}” to {script[^1].At.TotalSeconds:0}s “{script[^1].Text}”" : "none")}, until now {heardNow.Lines.Count}{(heardNow.Whole ? " whole" : "")}");
                break;
            case "popups": // popups:3,9 begins some that come so many seconds from now.
                if (arg == "") { Out(w.Popups.Describe()); break; }
                await Expect(w, "where~playing=True|app=(?!none)");
                for (var tries = Stopwatch.StartNew(); ; await Task.Delay(100)) // An app is open some time before its film is there.
                {
                    if (await w.Popups.Begin("Test") is { } pops && await w.Guide.Now() is { } onNow)
                    {
                        pops.Add(arg.Split(',').Select((s, i) => new VibeCast.Core.Popup(onNow.At + TimeSpan.FromSeconds(double.Parse(s)), (VibeCast.Core.PopupKind)(i % 2), "🎬", $"Popup {i + 1}")));
                        break;
                    }
                    if (tries.ElapsedMilliseconds > Patience) throw new TimeoutException($"EXPECTED popups:{arg}, and there was no film for them.");
                }
                break;
            case "popupgame": // A game with rules, a count and what comes true at these seconds of the film: popupgame:5,20,90
                await Expect(w, "where~playing=True");
                if (await w.Popups.Begin("Drinking game") is { } game && await w.Guide.Now() is { } onNow2)
                {
                    game.Counts([new("Sips", "🍺")]);
                    game.Add([new(onNow2.At, VibeCast.Core.PopupKind.Rules, "🎲", "🚪 A door slams: take a sip\n👋 Somebody says hello: take two sips"),
                        .. arg.Split(',').Select((s, i) => new VibeCast.Core.Popup(TimeSpan.FromSeconds(double.Parse(s)), VibeCast.Core.PopupKind.Game, i % 2 == 0 ? "🚪" : "👋", i % 2 == 0 ? "A door slams" : "Somebody says hello") { Title = i % 2 == 0 ? "Take a sip" : "Take two sips", Tally = "Sips", By = 1 + i % 2 })]);
                    game.Change = words => Out($"change: {words}");
                    game.Menu = () => [new("Popup sounds", () => game.Quiet = !game.Quiet, Then.Stay) { Icon = MenuIcons.Sound, On = () => !game.Quiet }, new("End popups", game.End) { Icon = MenuIcons.Leave }];
                }
                break;
            case "popup": // popup:Game|🍺|Title|Text|Other|Name there|Name here shows that over what is on. "/" in the text begins a new line.
                if (arg.Split('|') is { Length: > 3 } said) w.Popups.Take((new VibeCast.Core.Popup(TimeSpan.Zero, Enum.Parse<VibeCast.Core.PopupKind>(said[0]), said[1], said[3].Replace('/', '\n')) { Title = said[2], Other = said.ElementAtOrDefault(4) ?? "", OtherName = said.ElementAtOrDefault(5) ?? "", HereName = said.ElementAtOrDefault(6) ?? "", X = said.Length > 8 ? double.Parse(said[7], System.Globalization.CultureInfo.InvariantCulture) : null, Y = said.Length > 8 ? double.Parse(said[8], System.Globalization.CultureInfo.InvariantCulture) : null }).Fitting()!, null);
                break;
            case "effect": // effect:fireworks,0.5,0.4,🎉 at that place.
            {
                var bits = arg.Split(',');
                double Of(int i, double or) => bits.Length > i ? double.Parse(bits[i], System.Globalization.CultureInfo.InvariantCulture) : or;
                w.Popups.Take(new VibeCast.Core.Popup(TimeSpan.Zero, VibeCast.Core.PopupKind.Effect, bits.ElementAtOrDefault(3) ?? "", "") { Effect = bits[0], X = Of(1, 0.5), Y = Of(2, 0.42) }.Fitting()!, null);
                break;
            }
            case "tally": // tally:Drinks,🍺,3 is what somebody else in the party would count.
                w.Popups.Take(new VibeCast.Core.Popup(TimeSpan.Zero, VibeCast.Core.PopupKind.Count, "", "") { Tally = arg.Split(',')[0], Counted = arg.Split(',')[1], Total = int.Parse(arg.Split(',')[2]) }, null);
                break;
            case "filmframe": // filmframe:12.5,name.jpg keeps the picture of the film at that second.
            {
                var asked = Environment.TickCount64;
                var got = await w.Playback.Frames([TimeSpan.FromSeconds(double.Parse(arg.Split(',')[0], System.Globalization.CultureInfo.InvariantCulture))], true, default);
                if (got.Count > 0) File.WriteAllBytes(Path.Combine(Settings.Folder, arg.Split(',')[1]), got[0].Jpeg);
                Out($"filmframe {got.Count} in {Environment.TickCount64 - asked} ms");
                break;
            }
            case "volume": Out($"{w.VolumeView.Describe()}, status {w.Receivers.Status}, level {w.Receivers.Volume.Level}, input {w.Receivers.Volume.Input}, sound {w.Receivers.Volume.Sound}"); break;
            case "ownvolume": Out(await w.OwnVolume.Describe()); break; // With VIBECAST_VOLUME=real it is the real sound of this PC.
            case "volkey": w.VolumeKeys.OnMessage(0x312, Convert.ToInt32(arg, 16), 0); await Task.Delay(100); break; // volkey:5601 is up, 5602 down, 5603 mute.
            case "volfilm":
                // volfilm:name,3000,5601@300,5603@900 presses those keys after so many milliseconds, keeps every picture of the volume and tells how evenly they came.
                var (reel, length) = (arg.Split(',')[0], int.Parse(arg.Split(',')[1]));
                var (rolling, reels, last0) = (Stopwatch.StartNew(), new List<(double At, double Took, RenderTargetBitmap? Picture, string Said)>(), TimeSpan.MinValue);
                void Roll(object? s, EventArgs e)
                {
                    if (((RenderingEventArgs)e).RenderingTime is var t && t == last0) return;
                    last0 = t;
                    var at = rolling.Elapsed.TotalMilliseconds;
                    var picture = w.VolumeView is { IsOpen: true, Window.ActualWidth: > 0 } && !reel.StartsWith('-') ? (RenderTargetBitmap)Capture(w.VolumeView.Window) : null; // -name only measures.
                    reels.Add((at, rolling.Elapsed.TotalMilliseconds - at, picture, w.VolumeView.Describe()));
                }
                CompositionTarget.Rendering += Roll;
                foreach (var tap in arg.Split(',').Skip(2).Select(k => k.Split('@')))
                {
                    await Task.Delay(Math.Max(0, int.Parse(tap[1]) - (int)rolling.ElapsedMilliseconds));
                    w.VolumeKeys.OnMessage(0x312, Convert.ToInt32(tap[0], 16), 0);
                }
                await Task.Delay(Math.Max(0, length - (int)rolling.ElapsedMilliseconds));
                CompositionTarget.Rendering -= Roll;
                foreach (var r in reels) Out($"{reel} {r.At:0.0} {r.Took:0.0} {r.Said}");
                foreach (var r in reels.Where(r => r.Picture is not null))
                {
                    var kept = new PngBitmapEncoder { Frames = { BitmapFrame.Create(r.Picture!) } };
                    using var f = File.Create(Path.Combine(Settings.Folder, $"{reel}{r.At:0000}.png"));
                    kept.Save(f);
                }
                Out($"{reel} at {w.VolumeView.Window.Left - w.Left:0} {w.VolumeView.Window.Top - w.Top:0}");
                break;
            case "text": w.Home.Sheet?.OnText(arg); break;
            case "signin" when arg == "phone": await AccountScreen.Walk(AccountScreen.PhoneLink!, true); break; // As a phone that scanned the code. Only with VIBECAST_LOGIN_STANDIN.
            case "signin" when arg == "number": await AccountScreen.Point(); break; // Then Select chooses the number on that phone.
            case "signin" when arg == "join": w.Open(new JoinScreen(w)); await Task.Delay(400); break;
            case "signin": w.Open(new AccountScreen(w.Link, VibeCast.Core.Logins.Of(arg)!, w.CloseScreen, w.CloseScreen)); await Task.Delay(400); break; // signin:google. Then Select uses the browser.
            case "rules": // rules:require, rules:group=Family, rules:allow=Family/party.start and rules:put=Family/Bo do that as an admin.
            {
                var c = w.Link.Client!;
                var (rule, named) = (arg.Split('=')[0], arg.Contains('=') ? arg.Split('=')[1].Split('/') : []);
                async Task<string> Group() => (await c.Admin()).Groups!.First(g => g.Name == named[0]).Id;
                if (rule == "require") await c.SetLogin(new(true));
                else if (rule == "group") await c.AddGroup(named[0]);
                else if (rule == "allow") await c.Allow(await Group(), named[1], true);
                else w.Link.Take(await c.SetGroups(w.Link.People.First(p => p.Name == named[1]).Id, [await Group()]));
                break;
            }
            case "social": // social:activity=Friends,presence=Busy sets that, social:friend=Bo, social:block=Bo and social:tip=Bo do that to Bo, and social alone says how it is.
            {
                foreach (var (sort, to) in arg.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(a => (a.Split('=')[0], a.Split('=')[1])))
                {
                    string Bo() => w.Link.People.First(p => p.Name == to).Id;
                    if (sort == "tip") { await w.Link.Client!.Recommend(new([Bo()], new("", "youtube", "aqz-KE-bpKQ", "A sample video", null, ""))); continue; }
                    var prefs = w.Link.State!.Social!;
                    var wrong = await w.Link.Ask(c => sort switch
                    {
                        "friend" => c.Befriend(Bo()), "block" => c.Block(Bo(), true), "unblock" => c.Block(Bo(), false),
                        "activity" => c.SetSocial(prefs with { Activity = Enum.Parse<VibeCast.Core.Audience>(to) }), "join" => c.SetSocial(prefs with { Join = Enum.Parse<VibeCast.Core.Audience>(to) }),
                        "messages" => c.SetSocial(prefs with { Messages = Enum.Parse<VibeCast.Core.Audience>(to) }), _ => c.SetSocial(prefs with { Presence = Enum.Parse<VibeCast.Core.Presence>(to) }),
                    });
                    if (wrong is not null) Out($"social {sort}: {wrong}");
                }
                if (arg == "") Out(w.Together.DescribeSocial());
                break;
            }
            case "link": Out(w.Link.Describe()); break;
            case "connecting": Out(w.Connecting.Describe()); break;
            case "pick": // pick:Plex and downloads chooses that line of the server settings, or of the page they lead to.
                var found = Lines?.IndexOf(arg) is >= 0 and var line && Lines.IsVisible;
                if (found) { Lines!.Focus(Lines.IndexOf(arg), moving: false); Lines.Selected!.Do(); }
                Out($"pick {found}");
                await Task.Delay(300);
                break;
            case "pretend": // pretend:file.json is a message of a server that is not there.
                w.Link.Pretend(System.Text.Json.JsonSerializer.Deserialize<VibeCast.Core.Live>(File.ReadAllText(Path.Combine(Settings.Folder, arg)), VibeCast.Core.ServerClient.Json)!); break;
            case "who": Out(w.Who.Describe() + $" now={w.Settings.Now?.Name ?? "nobody"} me={w.Link.Me?.Name ?? "nobody"}"); break;
            case "profile": // The page on which somebody chooses their character.
                w.Open(new ProfileScreen("Your profile", new("Michael", "fox", 1), "Save", _ => Task.FromResult<string?>(null))); await Task.Delay(300); break;
            case "avatars": Out($"avatars: {AvatarStudio.Pictures} pictures, {AvatarStudio.Ticks * 1000.0 / Stopwatch.Frequency / Math.Max(1, AvatarStudio.Pictures):0.00} ms each, {AvatarStudio.Trouble ?? "no trouble"}"); break;
            case "party": // party:invite,Bo or party:join does that at the server, with the name of a person. Without one it is the first invitation.
            {
                var (does, whom) = (arg.Split(',')[0], arg.Contains(',') ? arg.Split(',')[1] : null);
                var id = whom is not null ? w.Link.People.First(p => p.Name == whom).Id : w.Link.State?.Calls?.FirstOrDefault()?.Party;
                Out($"party {arg}: {await w.Link.Ask(c => c.Party(new VibeCast.Core.PartyAsk(does, id))) ?? "done"}");
                break;
            }
            case "allow": Out($"allow {arg}: {await w.Link.Ask(c => c.Party(new VibeCast.Core.PartyAsk(arg.Split(',')[0], On: !arg.EndsWith(",off")))) ?? "done"}"); break; // allow:open, allow:adds,off or allow:switches, as the host.
            case "late": w.Together.OpensLate = int.Parse(arg); break; // late:3000 lets what the party has on open so much later here, to do something meanwhile.
            case "polls": w.Together.OpenPolls(); await Task.Delay(400); break;
            case "poll": // poll:Who wins? Bo, Cy asks that, and pollvote:0, pollright:0, pollend and polldrop are about the last one.
                var (askQ, askO) = VibeCast.Core.Poll.Read(arg)!.Value; Out(await w.Link.Ask(c => c.Party(new VibeCast.Core.PartyAsk(VibeCast.Core.PartyDo.Poll) { Text = askQ, Options = askO })) ?? "asked"); break;
            case "pollvote" or "pollright" or "pollend" or "polldrop": Out(await w.Link.Ask(c => c.Party(new VibeCast.Core.PartyAsk(name, w.Together.Party?.Polls?.LastOrDefault()?.Id, At: arg.Length > 0 ? long.Parse(arg) : 0))) ?? name); break;
            case "vote": Out(await w.Link.Ask(c => c.Party(new VibeCast.Core.PartyAsk("vote", w.Together.Party?.Queue[int.Parse(arg.Split(',')[0])].Id, At: long.Parse(arg.Split(',')[1])))) ?? "voted"); break; // vote:2,1 is a thumb up for the third in the queue.
            case "follow": w.Together.Follow(arg != "off"); await Task.Delay(300); break;
            case "lock": w.Together.Lock(arg != "off"); await Task.Delay(300); break; // As the host.
            case "seen": // seen:x.png keeps the host's screen as it is shown here.
                if ((w.Page as FollowScreen)?.Seen is { } there) { using var into = File.Create(Path.Combine(Settings.Folder, arg)); var keep = new PngBitmapEncoder { Frames = { BitmapFrame.Create(there) } }; keep.Save(into); }
                Out($"seen {(w.Page as FollowScreen)?.Said ?? "not on the page"}");
                break;
            case "words": w.Together.Talk.OnText(arg); break; // Into the messages, when they are open.
            case "clip": // clip:aqz-KE-bpKQ opens that video of YouTube.
                w.SwitchTo(WebApp.All.First(a => a.Id == "youtube"), new VibeCast.Core.WebPlace("youtube", arg, arg, "", null, 0, 0, 0)); await Task.Delay(300); break;
            case "prize": // prize:youtube,aqz-KE-bpKQ plays that as if it had been chosen on the page in front.
                w.Watch(new VibeCast.Core.WebPlace(arg.Split(',')[0], arg.Split(',')[1], "Prize", "", null, 0, 0, 0)); await Task.Delay(300); break;
            case "react": w.React(); break;
            case "gun": w.Together.Send(VibeCast.Core.Reaction.Gun); break; // Into the air.
            case "emoji": w.Together.Send(arg); break;
            case "poke": // poke:slap,Bo does that to Bo.
                w.Together.Poke(VibeCast.Core.Pokes.Of(arg.Split(',')[0])!, w.Link.People.First(p => p.Name == arg.Split(',')[1]).Id); break;
            case "person": w.Together.OpenPerson(w.Link.People.First(p => p.Name == arg).Id); await Task.Delay(500); break;
            case "aim": w.Together.TakeAim(); break; // The crosshair. Then mouse:move,0.4,0.3 and mouse:click,0.4,0.3, or keys.
            case "laser": w.Together.TakeLaser(); break; // Then mouse:down,0.4,0.3, mouse:drag,0.6,0.4 and mouse:up,0.6,0.4, or aimkey:Enter and aimkey:-Enter.
            case "fire": w.Together.Aim.Fire(); break;
            case "shots": Out($"shots at {w.Together.Shots.Handle}, characters at {w.Together.Faces.Stage?.Handle}"); break; // Their windows, for a program that takes a picture of them.
            case "volley": // volley:3000 fires all over the screen for so long, as fast as it goes.
                _ = Volley(w, int.Parse(arg)); break;
            case "aimkey": w.Together.Aim.OnKey(Enum.Parse<System.Windows.Input.Key>(arg.TrimStart('-')), arg[0] != '-', false); break; // aimkey:Right holds it, aimkey:-Right lets go.
            case "frames": // frames:3000,name takes a picture as often as it can for so long, while the script goes on.
                Frames(w, int.Parse(arg.Split(',')[0]), arg.Split(',')[1]); break;
            case "undrawn": // As when Windows can't draw any more. The one that starts then goes on with VIBECAST_SCRIPT_AGAIN.
                _ = w.Dispatcher.BeginInvoke((Action)(() => throw new System.Runtime.InteropServices.COMException("UCEERR_RENDERTHREADFAILURE", unchecked((int)0x88980406))));
                await Task.Delay(8000); Out("still there"); break;
            case "needs": Out(w.Page switch { PartyStartScreen p => p.Describe(), PartySetupScreen p => p.Describe(), var p => $"no page about it, but {p?.GetType().Name}" } + $" note={w.Together.Note.Said}"); break; // What the pages about the needs of a party show.
            case "plexpage": // plexpage:People opens that part of the Plex server, plexpage:lists the playlists. Alone it says what is there.
                if (arg == "lists") w.Open(new PlexListsScreen(w)); else if (arg is { Length: > 0 }) w.Open(new PlexManageScreen(w, arg)); else Out((w.Page as PlexManageScreen)?.Describe() ?? $"plex page: none, {w.Page}");
                await Task.Delay(300); break;
            case "setup": if (arg == "start") w.Open(new PartyStartScreen(w)); else if (arg == "party") w.Together.OpenPanel(); else w.Together.OpenSetup(); await Task.Delay(300); break;
            case "signed": w.Pretends = [.. (arg ?? "").Split(',')]; break; // signed:netflix is as if somebody were signed in to Netflix and to nothing else.
            case "go": w.Together.Go(); await Task.Delay(300); break; // To what the party has on.
            case "rejoin": w.Together.Rejoin(); await Task.Delay(50); break; // Home held.
            case "quick": w.Together.Press(); await Task.Delay(300); break; // The button of the party.
            case "partyadd": // partyadd:aqz-KE-bpKQ,A name puts that video of YouTube into the queue. A third word is another app.
                Out(await w.Link.Ask(c => c.Party(new(VibeCast.Core.PartyDo.Add, Item: new("", arg.Split(',').ElementAtOrDefault(2) ?? "youtube", arg.Split(',')[0], arg.Split(',')[1], $"https://i.ytimg.com/vi/{arg.Split(',')[0]}/hq720.jpg", "")))) ?? "added"); break;
            case "offer": Out($"offer: {w.OpenOffer(arg, "A title") ?? "opens"}"); await Task.Delay(100); break; // offer:https://... opens that page as from the page of a title.
            case "put": w.Playback.Put(false, long.Parse(arg) * 1000); break; // put:50 goes to that second of the film.
            case "partyfilm": // partyfilm:3986 puts that title of the Plex server into the queue, and partynext starts the first of the queue.
                Out(await w.Link.Ask(async c => await c.Party(new(VibeCast.Core.PartyDo.Add, Item: w.Together.Of((await w.Server.GetItemAsync(arg))!)))) ?? "added"); break;
            case "partyon": // partyon:retro,key,Title puts that on for the party as its host, also a game that isn't running.
                Out($"partyon: {(arg.Split(',', 3) is [var ofApp, var ofKey, var called] ? await w.Link.Ask(c => c.Party(new(VibeCast.Core.PartyDo.Play, Item: new("", ofApp, ofKey, called, null, "")))) : "?") ?? "done"}"); break;
            case "phones": // phones:mine or phones:guests shows that code in the party's panel, and phones:guests,file.txt keeps its link too.
                if (!w.Together.Phones.On) w.Together.OpenPhones();
                w.Together.Phones.Show(arg.StartsWith("guests"));
                for (var i = 0; i < 50 && w.Together.Phones.Link is null; i++) await Task.Delay(100);
                if (arg.Contains(',')) File.WriteAllText(Path.Combine(Settings.Folder, arg.Split(',')[1]), w.Together.Phones.Link ?? "");
                Out($"phones: {(w.Together.Phones.Link is null ? w.Together.Phones.Wrong ?? "no code" : "a code")}"); break;
            case "partyplay": Out($"partyplay: {await w.Link.Ask(c => c.Party(new(VibeCast.Core.PartyDo.Play, w.Together.Party!.Queue[0].Id))) ?? "done"}"); break; // The first of the queue, as if somebody else had put it on.
            case "smalljs": w.Web.InSmall(arg); break; // In the page whose film went into the corner.
            case "partynext": w.Together.StartNext(); break;
            case "held": // held:PlayPause presses that just while the party holds the film for a moment, which nobody can see.
                w.Playback.Put(true, null, true); w.Playback.OnNav(Enum.Parse<Nav>(arg)); break;
            case "partysay": await w.Link.Client!.Say(new(null, arg)); break; // Something for the party.
            case "trace": // trace:60000 writes down four times a second for so long where the film and the party are, while the script goes on.
                _ = Trace(w, int.Parse(arg)); break;
            case "together": Out(w.Together.Describe() + "\n" + w.Together.Talk.Describe()); break;
            case "enter": // enter:code.txt,Cy,cat,3 joins the server of VIBECAST_LINK with that code, as somebody new.
            {
                var who = arg.Split(',');
                var (joins, hello) = (await w.Link.Find(default)).First();
                await w.Link.Join(joins, File.ReadAllText(who[0]).Trim().Replace(" ", "") is { Length: > 0 } sign ? sign : null, hello.Title, default);
                w.Link.Take(await joins.Add(new(who[1], who[2], int.Parse(who[3]))));
                break;
            }
            case "invite": File.WriteAllText(Path.Combine(Settings.Folder, "code.txt"), (await w.Link.Client!.Invite()).Code); break;
            case "remotes": w.ShowSettings("Remotes"); await Task.Delay(500); break;
            case "rc" or "rcw": // A press of the remote, such as rc:Up or rc:Ok,700. With rcw Windows knows the button too.
                var button = Enum.Parse<VibeCast.Core.RemoteButton>(arg.Split(',')[0]);
                w.Remotes.PretendPress(button, true, name == "rcw");
                await Task.Delay(arg.Contains(',') ? int.Parse(arg.Split(',')[1]) : 60);
                w.Remotes.PretendPress(button, false, name == "rcw");
                await Task.Delay(60);
                break;
            case "rcs": // Two buttons of the remote at once, such as rcs:Right,Down,500: the second one 200 ms after the first, both for so long.
            {
                var two = arg.Split(',');
                var (first, second) = (Enum.Parse<VibeCast.Core.RemoteButton>(two[0]), Enum.Parse<VibeCast.Core.RemoteButton>(two[1]));
                w.Remotes.PretendPress(first, true, false);
                await Task.Delay(200);
                w.Remotes.PretendSecond(second, true);
                await Task.Delay(int.Parse(two[2]));
                w.Remotes.PretendSecond(second, false);
                w.Remotes.PretendPress(first, false, false);
                break;
            }
            case "plug": // plug:054C,0CE6 connects a controller that only exists in here, and has it read as a real one. Not while a real one is connected.
                if (!Pads) { Pads = true; w.Pads.Start(); await Task.Delay(1500); }
                Out(Controllers.Plug(Convert.ToUInt16(arg.Split(',')[0], 16), Convert.ToUInt16(arg.Split(',')[1], 16)));
                await Task.Delay(700);
                Out(w.Pads.Describe());
                break;
            case "button": // button:0,60 holds that button of it so long, by SDL's numbers. stick:1,1,500 tilts an axis.
                // On another thread, as a thumb lets go also while the page is busy.
                await Task.Run(async () =>
                {
                    Controllers.Hold(int.Parse(arg.Split(',')[0]), true);
                    await Task.Delay(int.Parse(arg.Split(',')[1]));
                    Controllers.Hold(int.Parse(arg.Split(',')[0]), false);
                });
                await Task.Delay(150);
                break;
            case "winpad": // winpad:12,60 is a button, by SDL's numbers, of which only Windows knows, as when SDL hears nothing.
                await Task.Run(async () => { WindowsPads.Pretend = 1u << int.Parse(arg.Split(',')[0]); var asked = WindowsPads.Asked; await Task.Delay(int.Parse(arg.Split(',')[1])); for (var i = 0; i < 500 && WindowsPads.Asked - asked < 2; i++) await Task.Delay(10); WindowsPads.Pretend = 0; });
                await Task.Delay(250);
                break;
            case "padhold": Controllers.Hold(int.Parse(arg), true); await Task.Delay(150); break; // Until "padlet:0".
            case "padlet": Controllers.Hold(int.Parse(arg), false); await Task.Delay(150); break;
            case "inhand": Out($"in hand {InHand.With} {(InHand.With == VibeCast.Core.Hand.Controller ? InHand.Pad : "")}: ok={InHand.Name(Nav.Select)} back={InHand.Name(Nav.Back)} menu={InHand.Name(Nav.Menu)} apps={InHand.Name(Nav.Escape)}"); break;
            case "run": Process.Start(new ProcessStartInfo(arg.Split(',')[0], arg.Split(',')[1].Replace('|', ' ')) { UseShellExecute = false })?.Dispose(); break; // run:C:/x/steam.exe,500 on the same Windows desktop.
            case "front?": Out($"in front: {(GetForegroundWindow() == new WindowInteropHelper(w).Handle ? "VibeCast" : GetForegroundWindow() == 0 ? "nothing" : "something else")}, active {w.IsActive}, above all {(GetWindowLongW(new WindowInteropHelper(w).Handle, -20) & 8) != 0}, menu above all {w.Escape.IsOpen && (GetWindowLongW(new WindowInteropHelper(w.Escape.Window).Handle, -20) & 8) != 0}"); break;
            case "over": // over:show opens the menu as over a game, though there is none. over:meter also measures it, coming and going.
                if (arg != "") w.OverGame.Set(new("A game", 1, () => { }, () => { }));
                if (arg == "show") w.OverGame.Show();
                if (arg == "meter") Out("over: " + await Meter.Run(0, async () => { for (var i = 0; i < 3; i++) { w.OverGame.Show(); await Task.Delay(700); w.Escape.Close(); await Task.Delay(600); } }));
                Out(w.OverGame.Describe());
                break;
            case "lid": // lid:on lays a page over everything, as a plugin does when it answers, and lid:off takes it away.
                if (arg == "off") w.Over.Close(); else w.Over.Open(new MessageScreen("A page of a plugin", "It lies over whatever is on.", ("OK", w.Over.Close)), null);
                break;
            case "gamebar": // gamebar:front and gamebar:back are what happens when VibeCast comes to the front or not. Debug builds have a key of their own for it.
                if (arg != "") GameBar.Keep(w.Settings, arg == "front" && w.Settings.LogoAlone);
                Out($"game bar off={GameBar.IsOff} before={w.Settings.GameBarBefore?.ToString() ?? "none"} away={w.Settings.LogoAlone}");
                break;
            case "padreport": Out(w.Pads.Report()); break;
            case "stick":
                Controllers.Tilt(int.Parse(arg.Split(',')[0]), float.Parse(arg.Split(',')[1]));
                await Task.Delay(int.Parse(arg.Split(',')[2]));
                Controllers.Tilt(int.Parse(arg.Split(',')[0]), 0);
                await Task.Delay(150);
                break;
            case "keys": Out($"keys: {(w.Page as WriteScreen)?.Describe() ?? "none"}"); break; // Which key of the page that asks for text is lit, and what was written.
            case "webkeys": w.WebKeyboard.Open("A field", arg.Split(',')[0], arg.Split(',').ElementAtOrDefault(1)); await Task.Delay(300); break; // webkeys:email,somebody@example.com opens the keyboard for web pages, as for such a field.
            case "pad": // A press of a controller, such as pad:PlayStation5,South.
                w.OnPad(new(1, "Pretended", "pretended", Enum.Parse<VibeCast.Core.PadStyle>(arg.Split(',')[0])), Enum.Parse<VibeCast.Core.PadButton>(arg.Split(',')[1]));
                await Task.Delay(120);
                Out($"pad {arg}: {w.PadHints.Describe()}, page {w.Page?.GetType().Name ?? "none"}, menu {w.Escape.IsOpen}, typing {w.TypingInto ?? "no"}");
                break;
            case "say": // The sound of a 16 kHz mono wave file, as the remote would send it.
                var wave = File.ReadAllBytes(arg)[44..];
                w.Remotes.PretendVoice(MemoryMarshal.Cast<byte, short>(wave).ToArray());
                break;
            case "said":
                var thinking = Stopwatch.StartNew();
                w.Remotes.PretendVoiceEnd(VibeCast.Core.VoiceEnd.Finished);
                while (w.Voice.Describe().Contains("One moment") && thinking.ElapsedMilliseconds < 20000) await Task.Delay(10);
                Out($"understood after {thinking.ElapsedMilliseconds} ms");
                break;
            case "broke": w.Remotes.PretendBreak(arg == "back"); break; // The connection of the remote broke, or with broke:back is there again.
            case "silent": w.Remotes.PretendSilence(); break; // The microphone button came, and no sound.
            case "ask": await w.Voice.Follow(arg); break;
            case "voice": Out(w.Voice.Describe() + $", speech {w.Speech.Status}, trying={w.RemoteActions.Trying}"); break;
            case "where": Out($"app={w.Web.App?.Id ?? "none"} pages={w.PagesVisible} home={w.Home.IsVisible} playing={w.Playback.Active} paused={w.Playback.Paused} menu={w.Escape.IsOpen} typing={w.TypingInto ?? "no"} page={w.Page?.GetType().Name ?? "none"} sheet={w.Home.Sheet?.GetType().Name ?? "none"} arriving={w.Opening.Arriving} {w.Keys}"); break;
            case "cecstatus": w.Cec.Refresh(w.Settings.CecInput); await Task.Delay(1500); Out("cec " + w.CecStatus); break;
            case "sounds": Out("sounds " + string.Join(' ', Sounds.Played)); Sounds.Played.Clear(); break;
            case "wave": foreach (var c in Enum.GetValues<Cue>()) File.WriteAllBytes(Path.Combine(Settings.Folder, c + ".wav"), Sounds.Data(c)); break;
            case "jit": Out($"jit {System.Runtime.JitInfo.GetCompiledMethodCount()} methods in {System.Runtime.JitInfo.GetCompilationTime().TotalMilliseconds:0} ms, on the thread of the page {System.Runtime.JitInfo.GetCompiledMethodCount(true)} in {System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds:0} ms, {Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds:0} ms of the processor so far"); break; // What had to be translated while it ran.
            case "idle":
                // The processor time used while nothing is pressed.
                var before = Process.GetCurrentProcess().TotalProcessorTime;
                await Task.Delay(int.Parse(arg));
                Out($"idle: cpu {(Process.GetCurrentProcess().TotalProcessorTime - before).TotalMilliseconds / int.Parse(arg) * 100:0.0}% of one core");
                break;
            case "hold": await Hold(w, arg); break;
            case "peek":
                // Windows draws nothing of a window that others cover. This moves it out of the way, with a few pixels left in front at the corner.
                GetWindowRect(new WindowInteropHelper(w).Handle, out var now);
                SetWindowPos(new WindowInteropHelper(w).Handle, -1, 3 - (now.R - now.L), 3 - (now.B - now.T), 0, 0, 0x11);
                // Deaf to the mouse and the keyboard of whoever is using the PC.
                EnableWindow(new WindowInteropHelper(w).Handle, false);
                await Task.Delay(300);
                break;
            case "meter":
                // meter:still,8000 measures that long. meter:browse,200,Right,Right,Down,Left presses keys meanwhile, so many milliseconds apart.
                var (what, pause, keys) = (arg.Split(',')[0], int.Parse(arg.Split(',')[1]), arg.Split(',').Skip(2).Select(Enum.Parse<Nav>).ToList());
                Out($"{what}: " + await Meter.Run(keys.Count == 0 ? pause : 0, keys.Count == 0 ? null : async () => { foreach (var k in keys) { w.Dispatch(k); await Task.Delay(pause); } }));
                break;
            case "open":
                // open:youtube,100,300 chooses an app and takes pictures after so many milliseconds. open:youtube only measures.
                var parts = arg.Split(',');
                var (opened, last, gaps) = (Stopwatch.StartNew(), 0.0, new List<(double At, double Gap)>());
                void Frame(object? s, EventArgs e) { var t = opened.Elapsed.TotalMilliseconds; gaps.Add((t, t - last)); last = t; }
                CompositionTarget.Rendering += Frame;
                w.SwitchTo(WebApp.All.FirstOrDefault(a => a.Id == parts[0]));
                foreach (var at in parts.Skip(1).Select(int.Parse))
                {
                    await Task.Delay(Math.Max(0, at - (int)opened.ElapsedMilliseconds));
                    Out($"{arg} taken at {opened.ElapsedMilliseconds} ms");
                    Shot(w, $"open{at}.png");
                }
                while (w.Home.IsVisible && opened.ElapsedMilliseconds < 20000) await Task.Delay(10);
                CompositionTarget.Rendering -= Frame;
                Out($"{parts[0]} {w.Home.Timing}, uncovered at {opened.ElapsedMilliseconds} ms, {gaps.Count} frames, longest gaps "
                    + string.Join(", ", gaps.OrderByDescending(g => g.Gap).Take(4).Select(g => $"{g.Gap:0} ms at {g.At:0}")));
                break;
            case "threads":
            {
                // threads:4000 counts for so long what each thread took of the processor for one picture of the page. The one of WPF that draws has no name in .NET.
                static Dictionary<int, double> Used()
                {
                    using var self = Process.GetCurrentProcess();
                    var all = new Dictionary<int, double>();
                    foreach (ProcessThread t in self.Threads) try { all[t.Id] = t.TotalProcessorTime.TotalMilliseconds; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                    return all;
                }
                var (pictures, shownAt, garbage) = (0, TimeSpan.Zero, GC.GetTotalAllocatedBytes());
                void Each(object? s, EventArgs e) { if (((RenderingEventArgs)e).RenderingTime is var t && t != shownAt) { shownAt = t; pictures++; } }
                CompositionTarget.Rendering += Each;
                var at0 = Used();
                await Task.Delay(int.Parse(arg));
                var at1 = Used();
                CompositionTarget.Rendering -= Each;
                Out($"threads: {pictures} pictures, {(GC.GetTotalAllocatedBytes() - garbage) / 1024.0 / Math.Max(1, pictures):0.0} KB each; ms of the processor for each: "
                    + string.Join(", ", at1.Select(t => (Id: t.Key, Ms: (t.Value - at0.GetValueOrDefault(t.Key)) / Math.Max(1, pictures))).OrderByDescending(t => t.Ms).Take(6).Select(t => $"{(t.Id == Environment.CurrentManagedThreadId ? "page" : t.Id)} {t.Ms:0.00}")));
                break;
            }
            case "even":
                // even:3000 counts for so long how many pictures of the page showed nothing new, after which WPF loses step with the screen, and how far apart they were.
                var media = typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext")!;
                const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
                var context = media.GetMethod("From", Hidden, [typeof(System.Windows.Threading.Dispatcher)])!.Invoke(null, [w.Dispatcher])!;
                var (result, ways, apart, tick) = (media.GetField("_lastPresentationResults", Hidden)!, new Dictionary<string, int>(), new List<double>(), TimeSpan.Zero);
                void Tick(object? s, EventArgs e)
                {
                    var t = ((RenderingEventArgs)e).RenderingTime;
                    if (t == tick) return;
                    if (tick != TimeSpan.Zero) apart.Add((t - tick).TotalMilliseconds);
                    tick = t;
                    var way = result.GetValue(context)!.ToString()!; ways[way] = ways.GetValueOrDefault(way) + 1;
                }
                CompositionTarget.Rendering += Tick;
                await Task.Delay(int.Parse(arg));
                CompositionTarget.Rendering -= Tick;
                apart.Sort();
                Out($"even: {string.Join(", ", ways.Select(p => $"{p.Key} {p.Value}"))}; apart {apart.ElementAtOrDefault(apart.Count / 10):0.0}, {apart.ElementAtOrDefault(apart.Count / 2):0.0} and {apart.ElementAtOrDefault(apart.Count * 9 / 10):0.0} ms at 10, 50 and 90 %");
                break;
            case "busy": // busy:Right,2500 presses a key and tells what kept the thread of the page busy for 8 ms or more in that time, and how long .NET stood still.
            {
                var (press, whole) = (Enum.Parse<Nav>(arg.Split(',')[0]), int.Parse(arg.Split(',')[1]));
                var (watch, busyFor, sum, start) = (Stopwatch.StartNew(), new List<string>(), 0.0, 0.0);
                void Starts(object? s, System.Windows.Threading.DispatcherHookEventArgs e) => start = watch.Elapsed.TotalMilliseconds;
                void Ends(object? s, System.Windows.Threading.DispatcherHookEventArgs e)
                {
                    var took = watch.Elapsed.TotalMilliseconds - start;
                    sum += took;
                    if (took >= 8) busyFor.Add($"{took:0} ms at {start:0}: {WayHome.Name(e.Operation)}");
                }
                w.Dispatcher.Hooks.OperationStarted += Starts;
                w.Dispatcher.Hooks.OperationCompleted += Ends;
                var stood = GC.GetTotalPauseDuration();
                w.Dispatch(press);
                var byPress = watch.Elapsed.TotalMilliseconds;
                await Task.Delay(whole);
                w.Dispatcher.Hooks.OperationStarted -= Starts;
                w.Dispatcher.Hooks.OperationCompleted -= Ends;
                Out($"busy {arg}: the press {byPress:0} ms, all {sum:0} ms, .NET stood still {(GC.GetTotalPauseDuration() - stood).TotalMilliseconds:0} ms\n  " + string.Join("\n  ", busyFor));
                break;
            }
            case "pace":
                // pace:retro,4000 opens the app of a plugin from the home page and tells how evenly pictures came until it had been there for so long. pace:Select,4000 presses a key instead.
                var (act, during) = (arg.Split(',')[0], int.Parse(arg.Split(',')[1]));
                var (pacing, beats, drawn) = (Stopwatch.StartNew(), new List<double>(), TimeSpan.MinValue);
                void Beat(object? s, EventArgs e)
                {
                    if (((RenderingEventArgs)e).RenderingTime is var t && t == drawn) return;
                    drawn = t;
                    beats.Add(pacing.Elapsed.TotalMilliseconds);
                }
                CompositionTarget.Rendering += Beat;
                await Task.Delay(300);
                var chosen0 = pacing.Elapsed.TotalMilliseconds;
                if (Enum.TryParse<Nav>(act, out var nav)) w.Dispatch(nav); else if (act == PlanesScreen.AppId) w.OpenPlanes(); else w.OpenPlugin(w.PageApps.First(p => p.Id == act));
                Out($"pace {act}: the press took {pacing.Elapsed.TotalMilliseconds - chosen0:0} ms");
                await Task.Delay(during);
                CompositionTarget.Rendering -= Beat;
                var steps = beats.Zip(beats.Skip(1), (a, b) => (At: b - chosen0, Gap: b - a)).Where(g => g.At > 0).ToList();
                Out("  pictures in each 100 ms: " + string.Join(' ', Enumerable.Range(0, during / 100).Select(i => steps.Count(g => (int)(g.At / 100) == i))));
                Out("  longer than 25 ms: " + string.Join(", ", steps.Where(g => g.Gap > 25).Select(g => $"{g.Gap:0} at {g.At:0}")));
                break;
            case "film":
                // film:Select,900 presses a key and photographs the main window for so many milliseconds, from another thread so as not to disturb it.
                // film:ready,900 starts at the film's first picture instead.
                var (when, span) = (arg.Split(',')[0], int.Parse(arg.Split(',')[1]));
                if (when == "ready")
                {
                    var ready = new TaskCompletionSource();
                    w.Playback.PictureReady += () => ready.TrySetResult();
                    await ready.Task;
                }
                var filming = Film(new WindowInteropHelper(w).Handle, (int)(w.ViewSize.Width * VisualTreeHelper.GetDpi(w).DpiScaleX), (int)(w.ViewSize.Height * VisualTreeHelper.GetDpi(w).DpiScaleX), $"{arg.Split(',').ElementAtOrDefault(2)}{when}", span);
                if (when == "go") w.Together.Go(); // Back to the party.
                else if (when != "ready") w.Dispatch(Enum.Parse<Nav>(when));
                await filming;
                break;
            case "reel": // reel:12000 photographs the main window some ten times a second for so long, small, while the next steps go on. Without still pictures that lie over it.
                Mark("reel");
                Reel(w, int.Parse(arg));
                break;
            case "opening":
            case "closing":
                // closing:100,300 closes and takes pictures after so many milliseconds. opening: only takes them.
                if (name == "closing") w.Close();
                var clock = Stopwatch.StartNew();
                foreach (var at in arg.Split(',').Select(int.Parse))
                {
                    await Task.Delay(Math.Max(0, at - (int)clock.ElapsedMilliseconds));
                    Out($"{name} {clock.ElapsedMilliseconds} ms {w.Opening.Describe()}");
                    Shot(w, $"{name}{at:0000}.png");
                }
                break;
            case "watch": // watch:3986,600 plays that title of the Plex server from so many seconds on. Without a time, from its start.
                var title = (await w.Server.GetItemAsync(arg.Split(',')[0]))!;
                title.ViewOffset = 0;
                var begun = Stopwatch.StartNew();
                w.Play(title, true);
                while (!w.Playback.Pictured && !w.Escape.Window.IsVisible && begun.ElapsedMilliseconds < 30_000) await Task.Delay(5); // Or a party asks first.
                Out($"first picture after {begun.ElapsedMilliseconds} ms");
                if (arg.Contains(','))
                {
                    while (!w.Playback.Pictured) await Task.Delay(50);
                    w.Playback.Put(false, long.Parse(arg.Split(',')[1]) * 1000);
                }
                break;
            case "next": w.Playback.Jump(1); await Task.Delay(100); break;
            case "title": Details.Open(w, (await w.Server.GetItemAsync(arg))!); await Task.Delay(100); break; // title:3986 opens the page of that title of the Plex server.
            case "bars": // bars:3986,12 looks at so many places of that title of the Plex server for black bars.
                if (MediaChoice.Best((await w.Server.GetItemAsync(arg.Split(',')[0]))!) is { } film)
                {
                    var (many, looking) = (int.Parse(arg.Split(',')[1]), Stopwatch.StartNew());
                    var (lib, rows) = ((await w.Playback.Engine()).Lib, new System.Collections.Concurrent.ConcurrentBag<(int, int)>());
                    await Parallel.ForAsync(0, many, new ParallelOptions { MaxDegreeOfParallelism = int.Parse(arg.Split(',').ElementAtOrDefault(2) ?? "4") }, async (i, stop) =>
                    {
                        if (await FilmShapes.Look(lib, w.Server.FileUrl(film.Part.Key), film.Media.Height, (long)(film.Part.Duration * (i + 0.5) / many), stop) is not { } black) return;
                        rows.Add((black.Top, black.Bottom));
                        Note($"  {looking.ElapsedMilliseconds} ms: picture {i}, {black.Top} and {black.Bottom} black rows");
                    });
                    Out($"bars of {film.Media.Width}x{film.Media.Height}: {BlackBars.Judge(rows, film.Media.Height, (double)film.Media.Width / film.Media.Height)}, {looking.ElapsedMilliseconds} ms");
                }
                break;
            case "search": w.Open(new SearchScreen(w, true)); await Task.Delay(300); break;
            case "server": // server:/library/sections,name.json keeps what the Plex server answers. It only reads.
                await File.WriteAllBytesAsync(Path.Combine(Settings.Folder, arg.Split(',')[1]), await w.Server.GetImageAsync(arg.Split(',')[0], default));
                break;
            case "online": Out(await w.Online.RawAsync(arg)); break; // The JSON of Plex's catalog online, such as online:/library/metadata/5d77...
            case "type": // Letters typed on a real keyboard, to the page in front, such as type:dune. type:@code.txt types what is in a file.
                if (arg.StartsWith('@')) arg = File.ReadAllText(arg[1..]).Trim().Replace(" ", "");
                foreach (var c in arg)
                {
                    if (w.Page is { } page && !(char.IsAsciiLetter(c) ? Do(() => page.OnLetter(char.ToUpperInvariant(c))) : page.OnText(c.ToString()))) Out($"type: {c} not taken");
                    await Task.Delay(40);
                }
                break;
            // found:movie,603 is a title of the plugin that downloads by its TMDB number, found:movie,plex:5d77… one of Plex's catalog online.
            case "found": w.Open(arg.Split(',')[1] is var n && n.StartsWith("plex:") ? new FoundScreen(w, arg.Split(',')[0], 0, n[5..], null, false)
                : new FoundScreen(w, arg.Split(',')[0], int.Parse(n), null, null, false)); await Task.Delay(300); break;
            case "page": // page:dune part two,1 opens the page of the first title that JustWatch finds, or of another one, without any sign-in. page: tells where that page is.
                if (arg.Length > 0 && (await w.Catalog.SearchAsync(arg.Split(',')[0])).ElementAtOrDefault(int.Parse(arg.Split(',').ElementAtOrDefault(1) ?? "0")) is { } listed)
                {
                    w.Open(new FoundScreen(w, listed.Type == "show" ? "tv" : "movie", listed.TmdbId ?? 0, null, listed.ToItem(), false, listed));
                    await Task.Delay(300);
                }
                Out((w.Page as FoundScreen)?.Describe() ?? "page: none");
                break;
            case "plugins":
                Out($"new {string.Join(", ", w.Plugins.Updatable(w.Updates.Ready).Select(u => $"{u.Plugin.Id} {u.Release.Version}"))}; coming {string.Join(", ", w.Plugins.Store.States.Coming.Select(c => $"{c.Key} {c.Value.Version}"))}; plugins {string.Join(", ", w.Plugins.Installed.Select(m => $"{m.Id} {m.Version} {(w.Plugins.Runs(m.Id) ? "runs" : "stopped")} {w.Plugins.Problem(m.Id)}"))}; apps {string.Join(", ", w.Plugins.Apps.Select(p => p.Id))}; "
                    + $"filters {string.Join(", ", w.Plugins.Filters.Select(f => f.Id))}; downloads {w.Plugins.Downloads?.Name} ready={w.Downloads is not null}; list {w.Plugins.Registry?.Plugins.Count.ToString() ?? w.Plugins.ListProblem ?? "not read"}");
                break;
            case "plugin":
            {
                // plugin:add,steam adds one. plugin:serve,mine gets it from the server, and plugin:serve,mine,replace also in place of the public one. The others are on, off, remove, delete (with its data), open for its app, and look, which also fetches an included one.
                var (order, id) = (arg.Split(',')[0], arg.Split(',')[1]);
                if (order == "add") Out($"add {id}: {await w.Plugins.Add(id) ?? "done"}");
                else if (order == "serve") Out($"serve {id}: {await w.Plugins.AddServed(id, w.Link.Id ?? "", arg.EndsWith(",replace", StringComparison.Ordinal)) ?? "done"}; from {(w.Plugins.Store.States.Plugins.GetValueOrDefault(id) is { } at ? $"{at.Version} {(at.Server is null ? "public" : "server")}" : "nowhere")}; moved {w.Plugins.MovedToServer(id)?.Version ?? "none"}");
                else if (order == "look") { for (var i = 0; i < 200 && w.Undisturbed; i++) await Task.Delay(50); await w.Plugins.Look(); Out($"looked, {(w.Plugins.Store.Lacks(id) ? "still lacks" : w.Plugins.Store.States.Removed.Contains(id) ? "was told to leave out" : "has")} {id}"); } // What happens every quarter of an hour.
                else if (order is "remove" or "delete") w.Plugins.Remove(id, order == "delete");
                else if (order == "open") if (id == PlanesScreen.AppId) w.ChoosePlanes(); else w.OpenPlugin(w.PageApps.First(p => p.Id == id));
                else w.Plugins.Turn(id, order == "on");
                await Task.Delay(300);
                break;
            }
            case "output" when arg == "lost": await w.Playback.LoseOutput(); Out("output lost"); break;
            case "output": // output:usual chooses the device that Windows uses anyway, by its name. output:gone one that isn't there.
                w.Settings.AudioDevice = arg == "usual" ? SpatialSound.Output()?.Split('#').FirstOrDefault(part => part.StartsWith('{')) : "{0.0.0.00000000}.{00000000-0000-0000-0000-000000000000}";
                Out($"output {arg}: {w.Settings.AudioDevice ?? "none"}");
                break;
            case "music": Out(w.TellMusic()); break;
            case "soundlog": // How the sound of the last film went out, and how many films there were.
                var sounds = File.ReadAllLines(Path.Combine(Settings.Folder, "input.log")).Where(l => l.Contains("Sound of the film")).ToList();
                Out($"film {sounds.Count}: {sounds.LastOrDefault()}");
                break;
            case "light": // What VLC sends to the screen: 16 points along the middle of the film.
                Out($"light {await w.Playback.Light()}");
                break;
            case "filter": // filter:crt,trinitron
                w.Filtering.SetFilter(new() { Filter = arg.Split(',')[0] is { Length: > 0 } chosen ? chosen : null, Preset = arg.Split(',').ElementAtOrDefault(1) });
                Out($"filtered {w.Playback.Filtered}");
                break;
            case "filtered": Out($"filtered {w.Playback.Filtered}"); break; // What happens to the film's pictures, without choosing anything.
            case "sound": // sound:cinema,1,night for a mode, clearer voices and the night. sound: alone says what is on.
                if (arg.Length > 0) w.Playback.SetSound(new() { Mode = arg.Split(',')[0], Voices = int.Parse(arg.Split(',').ElementAtOrDefault(1) ?? "0"), Night = arg.EndsWith("night", StringComparison.Ordinal) });
                await Task.Delay(300);
                Out($"sound {w.Settings.FilmSound.Name}, {FilmSound.Now}, {w.Playback.SoundNow()}");
                break;
            case "subtitles": // subtitles:large,modern,yellow,soft,glass is a size, font, colour, edge and background.
                var look = arg.Split(',');
                w.SetSubtitles(new() { Size = look[0], Font = look[1], Colour = look[2], Edge = look[3], Back = look[4], Apps = look.Length < 6 });
                break;
            case "ways": Out((w.Page as ShowScreen)?.Ways ?? "ways: no series"); break; // The arrows of the page of a series.
            case "ratings": (w.Settings.Ratings, w.Settings.RatingSource) = (arg != "off", arg == "off" ? "imdb" : arg); w.SettingsChanged(); await Task.Delay(100); break; // ratings:imdb shows only those.
            case "titles": w.Settings.TitleTheme = arg; w.SettingsChanged(); await Task.Delay(100); break; // titles:manga is the theme of the pages of series and films.
            case "filterreach": // filterreach:series says for how much the filter of the film or video is. filterreach: alone tells it, and reset takes it away.
                if (arg == "reset") w.Filtering.ResetFilter(); else if (arg.Length > 0) w.Filtering.ReachFilter(Enum.Parse<FilterReach>(arg, true));
                Out($"filter reach {w.Filtering.FilterNow()}");
                break;
            case "webfilter": // webfilter:crt,trinitron is for all of these apps. A third word, such as video, sets it for what is playing.
                if (arg.Split(',').Length > 2) { await w.Filtering.LookFilter(); w.Filtering.SetFilter(new() { Filter = arg.Split(',')[0], Preset = arg.Split(',')[1] }); }
                else w.Filtering.SetWebFilters(new() { Filter = arg.Split(',')[0] is { Length: > 0 } wanted ? wanted : null, Preset = arg.Split(',').ElementAtOrDefault(1) });
                Out($"webfilter {arg}");
                break;
            case "trying": if (arg == "filters") { w.Filtering.TryFilters(); await Task.Delay(200); } Out(w.Trying.Describe()); break; // trying:filters opens the live preview of them.
            case "connect": if (w.Plugins.Downloads is { } source) w.Open(source.Connect()); await Task.Delay(300); break;
            case "digits": foreach (var c in arg.Replace("+", "")) { if (!w.Tv.OnText(c.ToString())) w.Page?.OnText(c.ToString()); await Task.Delay(40); } break;
            case "altf4": // Gives Alt+F4 to whatever has the keyboard, and tells which windows are still there after that. altf4:2 presses it twice. The last step.
                var target = GetFocus() is var hears && hears != 0 ? hears : new WindowInteropHelper(w).Handle;
                Out("altf4 into " + Hears(w));
                if (arg == "page") // The one inside the website, which is in the browser's process.
                {
                    w.Web.View?.Focus();
                    await Task.Delay(300);
                    EnumChildWindows(_main, (h, _) =>
                    {
                        var kind = new System.Text.StringBuilder(80);
                        GetClassNameW(h, kind, 80);
                        if (kind.ToString() == "Chrome_WidgetWin_1" && IsWindowVisible(h)) target = h;
                        return true;
                    }, 0);
                    Out($"altf4 into the page {target:X}, " + Hears(w));
                }
                var state = new byte[256];
                GetKeyboardState(state);
                state[0x12] = state[0xA4] = 0x80;
                SetKeyboardState(state);
                Gone();
                for (var i = 0; i < (int.TryParse(arg, out var times) ? times : 1); i++) PostMessageW(target, 0x104, 0x73, 0x203E0001);
                return false;
            case "altf4in": Out("altf4in"); _ = Task.Delay(int.Parse(arg)).ContinueWith(_ => { Gone(); PostMessageW(_main, 0x104, 0x73, 0x203E0001); }); break; // altf4in:300 presses it later, while the next steps go on.
            case "quit": _ends = true; _other?.Close(); w.Close(); return false;
            default: w.Dispatch(Enum.Parse<Nav>(name)); await Task.Delay(60); break;
        }
        return true;
    }

    private const int Patience = 20_000;
    /// <summary>The page with lines that was opened last, for "pick".</summary>
    internal static MenuList? Lines { get; set; }

    private static async Task Expect(MainWindow w, string arg)
    {
        var (ask, wanted) = arg.Split('~', 2) is [var a, var b] ? (a, b) : throw new FormatException($"expect:{arg} needs a step, ~ and what it has to say.");
        var (not, pattern) = wanted[0] == '!' ? (true, wanted[1..]) : (false, wanted);
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var said = Said.Value = new();
            try { await Step(w, ask); }
            finally { Said.Value = null; }
            if (System.Text.RegularExpressions.Regex.IsMatch(said.ToString(), pattern) != not) { Out($"expected {arg}: after {clock.ElapsedMilliseconds} ms"); return; }
            if (clock.ElapsedMilliseconds > Patience) throw new TimeoutException($"EXPECTED {arg}, and it never came. The last answer: {said}");
            await Task.Delay(50);
        }
    }
    /// <summary>Takes what a step says, instead of the file.</summary>
    private static readonly AsyncLocal<System.Text.StringBuilder?> Said = new();

    /// <summary>Repeats a key as a held button would, and measures how evenly frames arrive.</summary>
    private static async Task Hold(MainWindow w, string arg)
    {
        var parts = arg.Split(',');
        var key = Enum.Parse<Nav>(parts[0]);
        var frames = new List<double>();
        TimeSpan last = default;
        void Frame(object? s, EventArgs e)
        {
            var t = ((RenderingEventArgs)e).RenderingTime;
            if (t == last) return;
            if (last != default) frames.Add((t - last).TotalMilliseconds);
            last = t;
        }
        CompositionTarget.Rendering += Frame;
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < int.Parse(parts[1]); i++) { w.Dispatch(key); await Task.Delay(33); }
        await Task.Delay(300);
        CompositionTarget.Rendering -= Frame;
        frames.Sort();
        var used = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / clock.ElapsedMilliseconds * 100;
        Out($"hold {arg}: {frames.Count} frames in {clock.ElapsedMilliseconds} ms, median {frames[frames.Count / 2]:0.0} ms, 99% {frames[(int)(frames.Count * .99)]:0.0} ms, worst {frames[^1]:0.0} ms, {frames.Count(f => f > frames[frames.Count / 2] * 1.5)} dropped, cpu {used:0}% of one core");
    }

    /// <summary>What the pointer looks like over every part of a page, the service's own and VibeCast's.</summary>
    private const string PageCursor = """
        (() => { const seen = {}, look = r => { for (const e of r.querySelectorAll('*')) { const c = getComputedStyle(e).cursor; seen[c] = (seen[c] || 0) + 1; if (e.shadowRoot) look(e.shadowRoot); } };
        look(document); return JSON.stringify(seen); })()
        """;

    /// <summary>Delivers a click to whichever of our windows is really under that point. The pointer itself does not move.</summary>
    private static void MouseAt(MainWindow w, string arg)
    {
        var a = arg.Split(',');
        var dip = w.PointAt(double.Parse(a[1]) * w.ViewSize.Width, double.Parse(a[2]) * w.ViewSize.Height);
        var dpi = VisualTreeHelper.GetDpi(w).DpiScaleX;
        var p = new Pixel { X = (int)(dip.X * dpi), Y = (int)(dip.Y * dpi) };
        var h = w.Playback.Overlays.Concat(w.Escape.Window.IsVisible ? [w.Escape.Window] : []).Concat(new Window[] { w.Together.Quick.Window, w.Together.Talk.Window, w.Together.Corner.Frame, w.Together.Tab.Window, w.Together.Card.Window, w.Together.Polls.Window, w.Together.Note.Window }.Where(o => o.IsVisible)).Select(o => new WindowInteropHelper(o).Handle).Append(new WindowInteropHelper(w).Handle)
            .First(o => GetWindowRect(o, out var r) && p.X >= r.L && p.X < r.R && p.Y >= r.T && p.Y < r.B);
        if (w.Together.Aim.Touch is not 0 and var aims) h = aims; // It has the mouse, whatever is on.
        else if (w.Together.Touch.Has(p.X, p.Y) && w.Playback.Overlays.Append(w).Any(o => new WindowInteropHelper(o).Handle == h)) h = w.Together.Touch.Handle; // The film has nothing over them.
        // What lies over the page and the film, unless another window of these lies over it.
        else if (w.Escape.Around is not 0 and var around) h = FirstDesktop.Unseen && WindowFromPoint(p) is var real && Ours(real) ? real : Above(h, around) ? h : around; // Windows itself says it, unless another copy lies over this one.
        // Skips disabled and transparent children, as Windows does when it routes real clicks.
        for (var c = p; ; c = p)
        {
            ScreenToClient(h, ref c);
            var child = ChildWindowFromPointEx(h, c, 1 | 2 | 4);
            if (child == 0 || child == h) { p = c; break; }
            h = child;
        }
        var name = new System.Text.StringBuilder(80);
        GetClassNameW(h, name, 80);
        Out($"mouse {arg} -> {name.ToString().Split('[')[0]}");
        var at = (nint)((p.Y << 16) | (p.X & 0xFFFF));
        // "still" is what Windows reports when something slides under a pointer that nobody moved.
        if (a[0] != "still") Pointer.Pretend = ((int)(dip.X * dpi), (int)(dip.Y * dpi));
        foreach (var m in a[0] switch { "move" or "still" or "drag" => new[] { 0x200u }, "down" => [0x201], "up" => [0x202], "right" => [0x204, 0x205], "double" => [0x201, 0x202, 0x203, 0x202], _ => [0x201, 0x202] })
            PostMessageW(h, m, m switch { 0x201 or 0x203 => 1, 0x204 => 2, _ => a[0] == "drag" ? 1 : 0 }, at);
    }
    private static bool Ours(nint h)
    {
        GetWindowThreadProcessId(h, out var process);
        if (process == Environment.ProcessId) return true;
        Out($"another program's window is over it, {process}");
        return false;
    }
    /// <summary>The first window lies over the second.</summary>
    private static bool Above(nint one, nint other)
    {
        for (var h = GetWindow(other, 3); h != 0; h = GetWindow(h, 3)) if (h == one) return true;
        return false;
    }
    private delegate bool EachWindow(nint h, nint l);
    [DllImport("user32")] private static extern bool EnumChildWindows(nint h, EachWindow each, nint l);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint h);
    private struct Pixel { public int X, Y; }
    [DllImport("user32")] private static extern bool ClientToScreen(nint h, ref Pixel p);
    private static Pixel? _was;
    [DllImport("user32")] private static extern nint GetAncestor(nint h, uint what); // 3 is the owner of all.
    private struct CursorInfo { public int Size, Flags; public nint Cursor; public Pixel At; }
    [DllImport("user32")] private static extern bool GetCursorInfo(ref CursorInfo i);
    [DllImport("user32")] private static extern bool GetCursorPos(out Pixel p);
    [DllImport("user32")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32")] private static extern nint WindowFromPoint(Pixel p);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint h, out int process);
    private struct Box { public int L, T, R, B; }
    [DllImport("user32")] private static extern bool GetWindowRect(nint h, out Box r);
    [DllImport("user32")] private static extern bool ScreenToClient(nint h, ref Pixel p);
    [DllImport("user32")] private static extern nint ChildWindowFromPointEx(nint h, Pixel p, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint h, System.Text.StringBuilder s, int max);
    [DllImport("user32")] private static extern bool PostMessageW(nint h, uint m, nint w, nint l);

    /// <summary>How many windows lie in front of it, so that a picture has them in their true order.</summary>
    private static int Depth(Window win)
    {
        var n = 0;
        for (var h = new WindowInteropHelper(win).Handle; h != 0 && (h = GetWindow(h, 3)) != 0;) n++;
        return n;
    }
    [DllImport("user32")] private static extern nint GetWindow(nint h, uint which);

    private static bool Do(Action a) { a(); return true; }

    private static readonly Lock Writing = new();
    private static void Out(string s)
    {
        if (Said.Value is { } listens) { listens.AppendLine(s); return; }
        lock (Writing) File.AppendAllText(Path.Combine(Settings.Folder, "dev.txt"), s + "\n");
    }

    /// <summary>With the clock of the PC, so that the lines of two copies can be laid beside each other.</summary>
    private static bool _ends; // The player is closed with the window, and must not be asked any more.
    private static async Task Trace(MainWindow w, int ms)
    {
        for (var began = Stopwatch.StartNew(); !_ends && began.ElapsedMilliseconds < ms; await Task.Delay(250))
            Out($"trace {DateTime.Now:HH:mm:ss.fff} {w.Playback.Trace()} {w.Together.Trace()}");
    }

    private static async Task Volley(MainWindow w, int span)
    {
        var random = new Random(3);
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < span; await Task.Delay(100)) w.Together.Fire(new(random.Next(200, 1700), random.Next(100, 800)));
    }

    private static async void Frames(MainWindow w, int span, string name)
    {
        var clock = Stopwatch.StartNew();
        Mark($"frames {name} begin");
        var all = new List<(long At, BitmapSource Picture)>();
        while (clock.ElapsedMilliseconds < span)
        {
            var at = clock.ElapsedMilliseconds;
            all.Add((at, Whole(w)));
            await Task.Delay((int)Math.Max(12, 50 - (clock.ElapsedMilliseconds - at)));
        }
        await Task.Run(() =>
        {
            foreach (var (at, picture) in all)
            {
                var jpg = new JpegBitmapEncoder { QualityLevel = 93, Frames = { BitmapFrame.Create(picture) } };
                using var f = File.Create(Path.Combine(Settings.Folder, $"{name}{at:00000}.jpg"));
                jpg.Save(f);
            }
        });
        Out($"frames {name}: {all.Count}");
    }

    /// <summary>What WPF draws of a window, without films and web pages.</summary>
    internal static BitmapSource Drawn(Window win)
    {
        var dpi = VisualTreeHelper.GetDpi(win).DpiScaleX;
        var r = new RenderTargetBitmap((int)(win.ActualWidth * dpi), (int)(win.ActualHeight * dpi), 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
        r.Render(win);
        return r;
    }

    private static void Shot(MainWindow w, string file)
    {
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(Whole(w)) } };
        using var f = File.Create(Path.Combine(Settings.Folder, file));
        png.Save(f);
    }

    private static RenderTargetBitmap Whole(MainWindow w)
    {
        var all = new Window[] { w }.Concat(w.Playback.Overlays).Concat(w.Escape.Window.IsVisible ? [w.Escape.Window] : []).Concat(w.WebKeyboard.IsOpen ? [w.WebKeyboard.Window] : []).Concat(w.Voice.IsOpen ? [w.Voice.Window] : []).Concat(w.Popups.Windows).Concat(w.VolumeView.IsOpen ? [w.VolumeView.Window] : []).Concat(new[] { w.Together.Corner.Window, w.Together.Corner.Frame, w.Together.Faces.Window, w.Together.Across.Window, w.Together.Quick.Window, w.Together.Aim.Hint, w.Together.Tab.Window, w.Together.Bar.Window, w.Together.Card.Window, w.Together.Polls.Window }.Where(o => o.IsVisible)).Concat(w.Together.Talk.IsOpen ? [w.Together.Talk.Window] : []).Concat(w.Together.Note.IsOpen ? [w.Together.Note.Window] : []).Concat(w.Trying.IsOpen ? [w.Trying.Window] : []).Concat(w.Over is { IsOpen: true, Apart: true } ? [w.Over.Window] : []).Concat(w.PadHints.Window.IsVisible ? [w.PadHints.Window] : []).Concat(w.Saver.Window is { } saver ? [saver] : []).ToList();
        var dv = new DrawingVisual();
        var dpi = VisualTreeHelper.GetDpi(w).DpiScaleX;
        using (var dc = dv.RenderOpen())
        {
            var stage = w.Together.Faces.Stage;
            var order = all.OrderByDescending(Depth).ToList();
            // Behind the characters are all windows that lie deeper than theirs.
            var under = 0;
            for (var h = stage?.Handle ?? 0; h != 0 && (h = GetWindow(h, 3)) != 0;) under++;
            var below = order.LastOrDefault(o => Depth(o) > under) ?? w;
            foreach (var win in order)
            {
                // The window that darkens the page is not one of WPF's, so it is drawn here by hand.
                if (win == w.Escape.Window) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(w.Escape.Dim * 255), 0, 0, 0)), null, new Rect(0, 0, w.ActualWidth, w.ActualHeight));
                dc.DrawImage(Capture(win), new Rect(win.Left - w.Left, win.Top - w.Top, win.ActualWidth, win.ActualHeight));
                // Not one of WPF's either.
                if (win == below && stage?.Photo() is { } p)
                    dc.DrawImage(BitmapSource.Create(p.Width, p.Height, 96, 96, PixelFormats.Pbgra32, null, p.Bytes, p.Width * 4), new Rect(w.Frame.Left, w.ActualHeight - p.Height / dpi, p.Width / dpi, p.Height / dpi));
                if (win == w && !(w.Together.Aim.IsOn || w.Together.Quick.IsOpen)) w.Together.Shots.Paint(dc, 1 / dpi);
            }
            if (w.Together.Aim.IsOn || w.Together.Quick.IsOpen) w.Together.Shots.Paint(dc, 1 / dpi);
        }
        var bmp = new RenderTargetBitmap((int)(w.ActualWidth * dpi), (int)(w.ActualHeight * dpi), 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
        bmp.Render(dv);
        bmp.Freeze();
        return bmp;
    }

    private static Task Film(nint hwnd, int cx, int cy, string name, int span) => Task.Run(() =>
    {
        var clock = Stopwatch.StartNew();
        var shots = new List<(long At, nint Picture)>();
        var screen = GetDC(0);
        var dc = CreateCompatibleDC(screen);
        while (clock.ElapsedMilliseconds < span)
        {
            var bmp = CreateCompatibleBitmap(screen, cx, cy);
            var old = SelectObject(dc, bmp);
            PrintWindow(hwnd, dc, 3);
            SelectObject(dc, old);
            shots.Add((clock.ElapsedMilliseconds, bmp));
            Thread.Sleep(8);
        }
        DeleteDC(dc);
        ReleaseDC(0, screen);
        foreach (var (at, bmp) in shots)
        {
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())) } };
            using (var f = File.Create(Path.Combine(Settings.Folder, $"{name}{at}.png"))) png.Save(f);
            DeleteObject(bmp);
        }
        Out($"{name}: {shots.Count} pictures in {shots[^1].At} ms");
    });

    private static async void Reel(MainWindow w, int span)
    {
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < span; await Task.Delay(70))
        {
            var at = clock.ElapsedMilliseconds;
            var jpg = new JpegBitmapEncoder { Frames = { BitmapFrame.Create(new TransformedBitmap(Capture(w), new ScaleTransform(0.4, 0.4))) } };
            using var f = File.Create(Path.Combine(Settings.Folder, $"reel{at:00000}.jpg"));
            jpg.Save(f);
        }
    }

    // Asks the window to draw itself, video included, so nothing else on the desktop is captured.
    internal static BitmapSource Capture(Window win)
    {
        var dpi = VisualTreeHelper.GetDpi(win).DpiScaleX;
        var (cx, cy) = ((int)(win.ActualWidth * dpi), (int)(win.ActualHeight * dpi));
        if (win.AllowsTransparency || win is OverlayWindow { Glass: true } || Environment.GetEnvironmentVariable("VIBECAST_WPFSHOT") == "1") // The second while the screen sleeps, when Windows draws no window.
        {
            var r = new RenderTargetBitmap(cx, cy, 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
            r.Render(win);
            return r;
        }
        if (!FirstDesktop.Unseen) return Print(win, cx, cy);
        // Windows does not draw there what is WPF's own. So WPF draws that, and films, web pages and games come from Windows. Effects of the graphics card are missing.
        var both = new DrawingVisual();
        using (var dc = both.RenderOpen())
        {
            dc.DrawRectangle(new VisualBrush(win) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, win.ActualWidth, win.ActualHeight) }, null, new Rect(0, 0, win.ActualWidth, win.ActualHeight));
            var handle = new WindowInteropHelper(win).Handle;
            var corner = new Pixel();
            ClientToScreen(handle, ref corner);
            BitmapSource? all = null;
            var parts = new List<Int32Rect>(); // The uppermost first.
            for (var child = GetWindow(handle, 5); child != 0; child = GetWindow(child, 2))
                if (IsWindowVisible(child) && GetWindowRect(child, out var at))
                {
                    if (GetWindowRgnBox(child, out Box cut) > 1) (at.R, at.B, at.L, at.T) = (at.L + cut.R, at.T + cut.B, at.L + cut.L, at.T + cut.T); // Only this part of it shows, as of a film that is small.
                    var (l, t, right, b) = (Math.Max(0, at.L - corner.X), Math.Max(0, at.T - corner.Y), Math.Min(cx, at.R - corner.X), Math.Min(cy, at.B - corner.Y));
                    if (right - l > 1 && b - t > 1) parts.Add(new(l, t, right - l, b - t));
                }
            foreach (var part in Enumerable.Reverse(parts)) dc.DrawImage(new CroppedBitmap(all ??= Print(win, cx, cy), part), new Rect(part.X / dpi, part.Y / dpi, part.Width / dpi, part.Height / dpi));
        }
        var made = new RenderTargetBitmap(cx, cy, 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
        made.Render(both);
        return made;
    }

    [DllImport("user32")] private static extern int GetWindowRgnBox(nint h, out Box box);
    private static BitmapSource Print(Window win, int cx, int cy)
    {
        var screen = GetDC(0);
        var dc = CreateCompatibleDC(screen);
        var bmp = CreateCompatibleBitmap(screen, cx, cy);
        var old = SelectObject(dc, bmp);
        PrintWindow(new WindowInteropHelper(win).Handle, dc, 2);
        SelectObject(dc, old);
        var image = Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        DeleteObject(bmp);
        DeleteDC(dc);
        ReleaseDC(0, screen);
        return image;
    }

    [DllImport("user32")] private static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32")] private static extern bool EnableWindow(nint h, bool on);
    private struct LastInput { public uint Size, Time; }
    [DllImport("user32")] private static extern bool GetLastInputInfo(ref LastInput i);
    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern int GetWindowLongW(nint window, int which);
    [DllImport("user32")] private static extern nint GetFocus();
    private static System.Windows.Threading.DispatcherTimer? _watch;
    private static Window? _other;

    private sealed class NativePage : Screen
    {
        public static string Heard { get; private set; } = "";
        public NativePage(int after)
        {
            Heard = "page got:";
            var host = new VideoHost { Visibility = Visibility.Hidden };
            Children.Add(host);
            Loaded += async (_, _) => { await Task.Delay(after); host.Visibility = Visibility.Visible; };
        }
        internal static bool Played, Stood;
        public override bool Busy => Played;
        public override bool Behind => Stood;
        public override bool OnNav(Nav key) { Heard += $" {key}"; return key != Nav.Back; }
    }

    private static nint _main;
    /// <summary>Notes from now on, on a thread of its own, whenever other windows of VibeCast can be seen, until it ends.</summary>
    private static void Gone()
    {
        var desktop = GetThreadDesktop(GetCurrentThreadId());
        var clock = Stopwatch.StartNew();
        new Thread(() =>
        {
            SetThreadDesktop(desktop);
            for (var last = "?"; ; Thread.Sleep(1))
            {
                List<string> seen = [];
                EnumWindows((h, _) =>
                {
                    GetWindowThreadProcessId(h, out var of);
                    if (of != Environment.ProcessId || !IsWindowVisible(h)) return true;
                    var name = new System.Text.StringBuilder(80);
                    InternalGetWindowText(h, name, 80);
                    GetWindowRect(h, out var r);
                    seen.Add($"{name} {r.R - r.L}x{r.B - r.T}");
                    return true;
                }, 0);
                if (string.Join(", ", seen) is var now && now != last) lock (Noting) Out($"{clock.ElapsedMilliseconds} ms after Alt+F4: {((last = now) == "" ? "nothing to be seen" : now)}");
            }
        }) { IsBackground = true }.Start();
    }

    private static string Hears(MainWindow w)
    {
        var (window, name) = (GetFocus(), new System.Text.StringBuilder(80));
        GetClassNameW(window, name, 80);
        return $"focus {(window == new WindowInteropHelper(w).Handle ? "VibeCast" : $"{name} {(IsWindowVisible(window) ? "shown" : "HIDDEN")}")}, wpf {System.Windows.Input.Keyboard.FocusedElement?.GetType().Name ?? "none"}, web {w.Web.App?.Id ?? "none"}";
    }
    [DllImport("user32")] private static extern nint SetActiveWindow(nint h);
    [DllImport("user32")] private static extern bool EnumWindows(EachWindow each, nint with);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int InternalGetWindowText(nint h, System.Text.StringBuilder s, int max); // Does not wait for the window.
    [DllImport("user32")] private static extern bool GetKeyboardState(byte[] keys);
    [DllImport("user32")] private static extern bool SetKeyboardState(byte[] keys);
    [DllImport("user32")] private static extern nint GetThreadDesktop(uint thread);
    [DllImport("user32")] private static extern bool SetThreadDesktop(nint desktop);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    [DllImport("user32")] private static extern void keybd_event(byte vk, byte scan, uint flags, nint extra);
    [DllImport("user32")] private static extern nint SendMessageW(nint h, uint msg, nint w, nint l);
    [DllImport("user32")] private static extern nint GetDC(nint h);
    [DllImport("user32")] private static extern int ReleaseDC(nint h, nint dc);
    [DllImport("user32")] private static extern bool PrintWindow(nint h, nint dc, uint flags);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateCompatibleBitmap(nint dc, int w, int h);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint o);
    [DllImport("gdi32")] private static extern bool DeleteDC(nint dc);
}
#endif
