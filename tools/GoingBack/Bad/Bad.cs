using System.IO;
using VibeCast;
namespace BadPlugin;

/// <summary>A plugin that goes wrong in the way that mode.txt beside it says, but only in the version of VibeCast that stands after it. For cases.ps1.</summary>
public sealed class Bad : IPlugin
{
    public void Start(IPluginHost host)
    {
        var said = File.ReadAllText(Path.Combine(host.Folder, "mode.txt")).Trim().Split(' ');
        if (said.Length < 2 || !File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "sq.version")).Contains($"<version>{said[1]}<")) return;
        if (said[0] == "ends") Environment.Exit(1);
        if (said[0] == "hangs") Thread.Sleep(-1);
        if (said[0] == "later") new Thread(() => { Thread.Sleep(50); throw new InvalidOperationException("the plugin, on purpose"); }).Start();
        if (said[0] == "quiet") new Thread(() => { Thread.Sleep(50); System.Diagnostics.Process.GetCurrentProcess().Kill(); }).Start();
        if (said[0] == "throws") throw new InvalidOperationException("the plugin, on purpose");
    }
    public void Stop() { }
}
