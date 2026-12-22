using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;

namespace VibeCast.RemoteHelper;

/// <summary>Puts the helper on this PC, and takes away everything it changed. Both need an administrator.</summary>
internal static class Setup
{
    public const string Service = "VibeCastRemote";
    private const string Own = @"SOFTWARE\VibeCast\RemoteHelper", Driver = @"SYSTEM\CurrentControlSet\Services\BthPort\Parameters", Missing = "missing";
    /// <summary>Let the driver say what is in a packet, and not only how long it is. It reads these when a Bluetooth adapter arrives.</summary>
    private static readonly (string Name, int Value)[] Values = { ("EtwLogSensitiveData", 1), ("MaxEtwBytes", 1024), ("EtwDropLargeEvents", 0) };

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VibeCast Remote Helper");
    private static string Program => Path.Combine(Folder, "VibeCast.RemoteHelper.exe");

    /// <param name="user">The only one who may talk to it.</param>
    /// <param name="anchor">A file that is there as long as VibeCast is.</param>
    public static void Install(string user, string anchor)
    {
        var sid = new SecurityIdentifier(user);
        EndService();
        Directory.CreateDirectory(Folder);
        // From here on it runs from a folder that only administrators can write to.
        File.Copy(Assembly.GetExecutingAssembly().Location, Program, true);
        using (var own = Registry.LocalMachine.CreateSubKey(Own))
        using (var driver = Registry.LocalMachine.CreateSubKey(Driver))
        {
            foreach (var (name, value) in Values)
            {
                // Remembered only the first time, or it would remember its own.
                if (own.GetValue("Was " + name) is null) own.SetValue("Was " + name, driver.GetValue(name) is int was ? was : Missing);
                driver.SetValue(name, value, RegistryValueKind.DWord);
            }
            own.SetValue("User", sid.Value);
            own.SetValue("Anchor", anchor);
        }
        using (var driver = Registry.LocalMachine.OpenSubKey(Driver))
            foreach (var (name, value) in Values)
                if (driver?.GetValue(name) as int? != value) throw new InvalidOperationException("Windows did not keep " + name);
        if (!Exists) Run("sc.exe", $"create {Service} binPath= \"\\\"{Program}\\\" service\" start= auto DisplayName= \"VibeCast remote helper\"");
        Run("sc.exe", $"description {Service} \"Passes the buttons of a Chromecast remote on to VibeCast. Turn it off in VibeCast under Settings, Devices, Remotes.\"");
        Run("sc.exe", $"failure {Service} reset= 86400 actions= restart/5000/restart/30000");
        using var service = new ServiceController(Service);
        service.Start();
        service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
    }

    /// <param name="inside">The service itself asks, so it cannot wait for its own end.</param>
    public static void Remove(bool inside)
    {
        if (!inside) EndService();
        var keep = new Keep(new Stored());
        foreach (var id in keep.Changed) Wake.Set(id, false);
        // The settings first: whatever fails after this, Windows hides the packets again.
        using (var own = Registry.LocalMachine.OpenSubKey(Own))
        using (var driver = Registry.LocalMachine.OpenSubKey(Driver, true))
            if (own is not null && driver is not null)
                foreach (var (name, _) in Values)
                    if (own.GetValue("Was " + name) is int was) driver.SetValue(name, was, RegistryValueKind.DWord);
                    else if (own.GetValue("Was " + name) is not null) driver.DeleteValue(name, false);
        Registry.LocalMachine.DeleteSubKeyTree(Own, false);
        using (var above = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\VibeCast"))
            if (above is { SubKeyCount: 0, ValueCount: 0 }) Registry.LocalMachine.DeleteSubKey(@"SOFTWARE\VibeCast", false);
        if (Exists) Run("sc.exe", $"delete {Service}");
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // This very program is running from there. Windows removes both at the next start.
            MoveFileExW(Program, null, 4);
            MoveFileExW(Folder, null, 4);
        }
    }

    public static SecurityIdentifier? User => Read("User") is { } sid ? new SecurityIdentifier(sid) : null;
    public static string? Anchor => Read("Anchor");
    private static string? Read(string name) { using var own = Registry.LocalMachine.OpenSubKey(Own); return own?.GetValue(name) as string; }

    /// <summary>In the registry, beside what Windows' settings were.</summary>
    public sealed class Stored : IStore
    {
        public string? Read(string name) => Setup.Read(name);
        public void Write(string name, string? value)
        {
            using var own = Registry.LocalMachine.OpenSubKey(Own, true);
            if (value is null) own?.DeleteValue(name, false); else own?.SetValue(name, value);
        }
        public IEnumerable<string> Names { get { using var own = Registry.LocalMachine.OpenSubKey(Own); return own?.GetValueNames() ?? new string[0]; } }
    }

    private static bool Exists { get { using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + Service); return key is not null; } }

    private static void EndService()
    {
        if (!Exists) return;
        using var service = new ServiceController(Service);
        if (service.Status == ServiceControllerStatus.Stopped) return;
        service.Stop();
        service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
    }

    private static void Run(string tool, string arguments)
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, tool), arguments) { UseShellExecute = false, CreateNoWindow = true })!;
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"{tool} {arguments.Split(' ')[0]}: {p.ExitCode}");
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool MoveFileExW(string from, string? to, uint flags);
}
