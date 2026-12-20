using System.Windows;
using Velopack;

namespace VibeCast;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build().Run(); // First: the installer also starts the app, to set it up or remove it.
        using var single = new Mutex(true, "VibeCast.SingleInstance", out var first);
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
#if DEBUG
        if (Dev.Size is { } size)
        {
            var w = new MainWindow(size) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.CenterScreen };
            w.Loaded += (_, _) => Dev.Run(w);
            app.Run(w);
            return;
        }
#endif
        if (!first) return;
        app.Run(new MainWindow());
    }
}
