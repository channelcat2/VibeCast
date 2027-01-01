using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Velopack;

namespace VibeCast;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        try { if (Watching.Begin(Environment.GetCommandLineArgs())) return; }
        catch (Exception) { /* Then it opens without anybody watching. */ }
        Run();
    }

    private static void Run()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Crashed(e.ExceptionObject);
#if DEBUG
        if (TestCopy.Elsewhere()) return;
#endif
        VelopackApp.Build().SetAutoApplyOnStartup(false).OnBeforeUninstallFastCallback(_ => { GameBar.Leave(); RemoteHelper.Leave(); }).Run(); // First: the installer also starts the app, to set it up or remove it.
        Rescue.TakeOver(Environment.GetCommandLineArgs());
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
#if DEBUG
        if (Dev.Size is { } size)
        {
            if (Updates.ApplyAtStart(() => MainWindow.StartArea(Settings.Load(), size), false)) return;
            GameBar.Keep(Settings.Load(), false);
            var w = new MainWindow(size) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.CenterScreen };
            w.SourceInitialized += (_, _) => FirstDesktop.Prepare(new WindowInteropHelper(w).Handle);
            w.Loaded += (_, _) => Dev.Run(w);
            _window = w;
            app.DispatcherUnhandledException += (_, e) => { if (Rescue.Is(e.Exception)) Crashed(e.Exception); };
            app.Run(w);
            return;
        }
#endif
        var single = new Mutex(true, Names.Of("VibeCast.SingleInstance"), out var first);
        if (FromRemote) LightScreen();
        if (!first && !GoodBye.WaitFor(single, 40_000)) { ShowOther(); return; }
        var settings = Settings.Load();
        GameBar.Keep(settings, false); // It is still kept away if VibeCast was cut off the last time.
        if (Updates.ApplyAtStart(() => MainWindow.StartArea(settings, null), settings.Fullscreen)) return;
        var window = _window = new MainWindow();
        // An error in the code of a plugin ends that plugin, and not VibeCast. When nothing can be drawn any more, that is nobody's fault.
        app.DispatcherUnhandledException += (_, e) => { if (Rescue.Is(e.Exception)) Crashed(e.Exception); else e.Handled = window.Plugins.Blame(e.Exception); };
        app.Run(window);
        single.Dispose();
        if (StartAgain && Environment.ProcessPath is { } self) Process.Start(self);
    }

    /// <summary>The Home button of a remote started this, by way of the helper.</summary>
    public static bool FromRemote { get; } = Environment.GetCommandLineArgs().Contains("--from-remote");

    /// <summary>Counts as somebody using the PC. That lights a dark screen, keeps a PC that just woke from going back to sleep, and lets this program come to the front.</summary>
    public static void LightScreen()
    {
        mouse_event(1, 1, 0, 0, 0);
        mouse_event(1, -1, 0, 0, 0);
        SetThreadExecutionState(3);
    }

    /// <summary>Open again after closing.</summary>
    public static bool StartAgain { get; set; }

    /// <summary>Started twice: brings the one that is already open to the front. Only one from the same folder, as the names of both are the same then.</summary>
    private static void ShowOther()
    {
        foreach (var p in Names.From(AppContext.BaseDirectory, "VibeCast", unknown: !Names.Apart))
        {
            if (p.Id == Environment.ProcessId || p.MainWindowHandle == 0) continue;
            if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9);
            SetForegroundWindow(p.MainWindowHandle);
        }
    }

    private static MainWindow? _window;

    /// <summary>Says why VibeCast stopped instead of just disappearing. Uses no WPF, which may be what failed.</summary>
    private static void Crashed(object error)
    {
        var watched = Watching.Watched;
        if (!watched) Curtain.Leave(); // It would cover the message.
        GameBar.Leave();
        var file = "";
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            file = Path.Combine(Settings.Folder, "crash.txt");
            File.WriteAllText(file, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} VibeCast {Updates.Version}, {Environment.OSVersion}\n{error}\n");
        }
        catch (Exception) { file = ""; }
        if (Rescue.Is(error) && _window is { } w) Rescue.Go(w.WasOn, w.SaveAll);
        Rescue.HideAll(); // They would stay as they are, and may lie over the message.
        if (watched) { Process.GetCurrentProcess().Kill(); return; } // It is opened again at once, and whoever does that says what there is to say.
#if DEBUG
        if (Dev.Size is not null) return; // Nobody is there to close the message.
#endif
        MessageBoxW(0, $"{(error as Exception)?.Message}\n\n{(file == "" ? "" : "Details are in " + file)}", "VibeCast stopped working", 0x50010);
    }

    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(nint owner, string text, string title, uint type);
    [DllImport("user32")] private static extern void mouse_event(uint flags, int x, int y, uint data, nint extra);
    [DllImport("kernel32")] private static extern uint SetThreadExecutionState(uint flags);
    [DllImport("user32")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32")] private static extern bool ShowWindow(nint hwnd, int how);
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint hwnd);
}
