using System.Windows;

namespace VibeCast;

public static class Program
{
    [STAThread]
    public static void Main()
    {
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
