using System.ComponentModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Win32;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// The server as a program for Windows. Opened by somebody it installs itself, as a service that runs from the start of the PC on, whether or not
/// anybody signs in. The service has an account of its own with no rights but to its two folders: "app", where updates go in, and the data.
/// The copy beside "app" removes everything again. The service can't write there, because an administrator runs it.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class Setup
{
    public const string Service = "VibeCastServer";
    /// <summary>How it ended, for VibeCast, which installs it without a word.</summary>
    public const int Fine = 0, Failed = 1, PortTaken = 2;
    private const string Title = "VibeCast server", Listed = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + Service;

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VibeCast Server");
    private static string Remover => Path.Combine(Folder, "VibeCast.Server.exe");
    private static string App => Path.Combine(Folder, "app");
    private static string Program => Path.Combine(App, "VibeCast.Server.exe");
    private static string Data => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "VibeCast Server");

    /// <summary>The data of the service on this PC, for the program that manages it.</summary>
    public static string? Kept => string.Equals(Environment.ProcessPath, Remover, StringComparison.OrdinalIgnoreCase) ? Data : null;

    /// <summary>What it was started for, or null when it is to be the server.</summary>
    public static int? Asked(string[] args)
    {
        var quiet = args.Contains("--quiet");
        switch (args.FirstOrDefault())
        {
            case "install": return Do(quiet, () => Install(args.SkipWhile(a => a != "--code").Skip(1).FirstOrDefault(), quiet));
            case "uninstall": return Do(quiet, () => Uninstall(quiet));
            case null when Opened: return Welcome();
            default: return null;
        }
    }

    /// <summary>Somebody opened the file, as against "dotnet VibeCast.Server.dll" or settings that say how to run it.</summary>
    private static bool Opened => Path.GetFileNameWithoutExtension(Environment.ProcessPath) is not "dotnet" and not "testhost" && Environment.UserInteractive
        && !Environment.GetEnvironmentVariables().Keys.Cast<string>().Any(k => k.StartsWith("VIBECAST_SERVER_", StringComparison.OrdinalIgnoreCase));

    private static int Welcome()
    {
        var there = Exists;
        if (!Ask(there ? "The VibeCast server is already on this PC. Install it again?\n\nEverything on the server stays: profiles, saves and games."
            : "Install the VibeCast server on this PC?\n\nIt runs in the background and starts with Windows. VibeCast on your devices finds it on your home network. Keep this PC on, so that it can be reached.", MB_YESNO | MB_ICONQUESTION)) return Fine;
        return Elevated("install");
    }

    /// <summary>The same program with the rights of an administrator, which Windows asks for.</summary>
    private static int Elevated(string what)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, what) { UseShellExecute = true, Verb = "runas" })!;
            p.WaitForExit();
            return p.ExitCode;
        }
        catch (Win32Exception e)
        {
            Ask(e.NativeErrorCode == 1223 ? "This needs the permission of an administrator. Nothing was changed." : e.Message, MB_ICONWARNING);
            return Failed;
        }
    }

    private static int Do(bool quiet, Func<int> what)
    {
        using var me = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator))
        {
            if (!quiet) return Elevated(Environment.GetCommandLineArgs()[1]);
            Console.Error.WriteLine("This needs an administrator.");
            return Failed;
        }
        try { return what(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception or System.ServiceProcess.TimeoutException or IdentityNotMappedException)
        {
            Console.Error.WriteLine(e);
            if (!quiet) Ask($"Something went wrong: {e.Message}", MB_ICONWARNING);
            return Failed;
        }
    }

    // ---- Installing ----

    /// <param name="code">A setup code from VibeCast, which then connects without asking for one.</param>
    private static int Install(string? code, bool quiet)
    {
        Say("Installing the VibeCast server...");
        End();
        if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(l => l.Port == ServerClient.Port))
        {
            var why = $"Port {ServerClient.Port} is already in use on this PC, perhaps by another VibeCast server, such as one in Docker. Close that program first. Nothing was changed.";
            Console.Error.WriteLine(why);
            if (Exists) Begin();
            if (!quiet) Ask(why, MB_ICONWARNING);
            return PortTaken;
        }
        Directory.CreateDirectory(Folder);
        if (!string.Equals(Environment.ProcessPath, Remover, StringComparison.OrdinalIgnoreCase)) File.Copy(Environment.ProcessPath!, Remover, true);
        // The service could write there, so nothing that it left is trusted.
        if (Directory.Exists(App)) Directory.Delete(App, true);
        Directory.CreateDirectory(App);
        File.Copy(Remover, Program);

        var how = $"binPath= \"\\\"{Program}\\\" service\" start= auto obj= \"NT SERVICE\\{Service}\" DisplayName= \"{Title}\"";
        Run("sc.exe", $"{(Exists ? "config" : "create")} {Service} {how}");
        Run("sc.exe", $"description {Service} \"Profiles, parties and shared games for every VibeCast that is connected to it.\"");
        // It ends with an error after fetching a new version of itself, see Again.
        Run("sc.exe", $"failure {Service} reset= 3600 actions= restart/2000/restart/10000/restart/60000");
        Run("sc.exe", $"failureflag {Service} 1");

        var own = (SecurityIdentifier)new NTAccount("NT SERVICE", Service).Translate(typeof(SecurityIdentifier));
        var everyone = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        Allow(App, (own, FileSystemRights.Modify), (everyone, FileSystemRights.ReadAndExecute));
        Directory.CreateDirectory(Path.Combine(Data, "games"));
        // Codes and keys are in there, so nobody else on this PC may look. Games can be put in by anybody.
        Allow(Data, (own, FileSystemRights.Modify));
        Allow(Path.Combine(Data, "games"), (own, FileSystemRights.Modify), (everyone, FileSystemRights.Modify));
        if (code is not null && ServerInvite.Read(code) is { } good) File.WriteAllText(Path.Combine(Data, Door.SetupFile), good);

        Run("netsh.exe", $"advfirewall firewall delete rule name=\"{Title}\"", true);
        Run("netsh.exe", $"advfirewall firewall add rule name=\"{Title}\" dir=in action=allow protocol=TCP localport={ServerClient.Port} program=\"{Program}\" profile=any description=\"Lets VibeCast on other devices reach the server. It only answers the home network unless remote access is on.\"");
        using (var listed = Registry.LocalMachine.CreateSubKey(Listed))
        {
            foreach (var (name, value) in new[] { ("DisplayName", Title), ("Publisher", "VibeCast"), ("DisplayIcon", Remover), ("InstallLocation", Folder), ("UninstallString", $"\"{Remover}\" uninstall"), ("QuietUninstallString", $"\"{Remover}\" uninstall --quiet"), ("URLInfoAbout", "https://channelcat2.github.io/VibeCast/server.html") })
                listed.SetValue(name, value);
            listed.SetValue("EstimatedSize", (int)(new FileInfo(Remover).Length / 512), RegistryValueKind.DWord);
            listed.SetValue("NoModify", 1, RegistryValueKind.DWord);
            listed.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        Say("Starting it...");
        Begin();
        if (!Answers(out var hello)) throw new InvalidOperationException($"The server was installed, but it doesn't answer. The reason may be in {Path.Combine(Data, "server.log")}.");
        Say("The VibeCast server is running.");
        if (quiet) return Fine;
        var setup = hello!.Setup ? File.ReadAllText(Path.Combine(Data, Door.SetupFile)).Trim() : null;
        Ask(setup is null ? "The VibeCast server is running again, with everything that was on it."
            : $"The VibeCast server is running.\n\nTo become its owner, open Settings > VibeCast > Server > Connect to a server in VibeCast, and enter this setup code:\n\n{setup}", MB_ICONINFORMATION);
        return Fine;
    }

    private static bool Answers(out ServerHello? hello)
    {
        hello = null;
        for (var began = Environment.TickCount64; Environment.TickCount64 - began < 60_000; Thread.Sleep(500))
            try
            {
                using var c = new ServerClient($"127.0.0.1:{ServerClient.Port}");
                hello = c.Hello().GetAwaiter().GetResult();
                if (!hello.Setup || File.Exists(Path.Combine(Data, Door.SetupFile))) return true;
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { }
        return false;
    }

    /// <summary>Only these, the system and administrators.</summary>
    private static void Allow(string folder, params (SecurityIdentifier Who, FileSystemRights What)[] those)
    {
        var (system, admins) = (new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
        var s = new DirectorySecurity();
        s.SetOwner(admins);
        s.SetAccessRuleProtection(true, false);
        foreach (var (who, what) in those.Concat([(system, FileSystemRights.FullControl), (admins, FileSystemRights.FullControl)]))
            s.AddAccessRule(new(who, what, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(folder).SetAccessControl(s);
    }

    // ---- Removing ----

    private static int Uninstall(bool quiet)
    {
        if (!quiet && !Ask("Remove the VibeCast server from this PC?\n\nVibeCasts can no longer connect to it.", MB_YESNO | MB_ICONQUESTION)) return Fine;
        var all = !quiet && Directory.Exists(Data) && Ask($"Also delete everything on the server: profiles, saves, messages and games?\n\nThis can't be undone. Choose No to keep it in {Data}, for installing the server again later.", MB_YESNO | MB_ICONWARNING | MB_DEFBUTTON2);
        End();
        if (Exists) Run("sc.exe", $"delete {Service}");
        Run("netsh.exe", $"advfirewall firewall delete rule name=\"{Title}\"", true);
        Registry.LocalMachine.DeleteSubKeyTree(Listed, false);
        if (Directory.Exists(App)) Directory.Delete(App, true);
        if (all) Directory.Delete(Data, true);
        // This very program can only be deleted after it has ended. It gets another name, so that a new one can come in its place before that.
        if (Directory.Exists(Folder))
        {
            var gone = Path.Combine(Folder, $"removed-{Guid.NewGuid():N}.exe");
            if (File.Exists(Remover)) { File.Move(Remover, gone); MoveFileEx(gone, null, 4); }
            MoveFileEx(Folder, null, 4); // Only when nothing else is in it by then.
        }
        if (!quiet) Ask("The VibeCast server was removed.", MB_ICONINFORMATION);
        return Fine;
    }

    // ---- Being the service ----

    /// <summary>Before anything else, since a service has no window and gets no settings from anybody.</summary>
    public static void Settle()
    {
        void Else(string name, string value) { if (Environment.GetEnvironmentVariable(name) is not { Length: > 0 }) Environment.SetEnvironmentVariable(name, value); }
        Else("VIBECAST_SERVER_DATA", Data);
        Else("VIBECAST_SERVER_UPDATE", Path.GetDirectoryName(Environment.ProcessPath)!);
        var log = new FileInfo(Path.Combine(Data, "server.log"));
        try
        {
            if (log is { Exists: true, Length: > 1 << 20 }) log.MoveTo(log.FullName + ".old", true);
            var to = TextWriter.Synchronized(new Stamped(Path.Combine(Data, "server.log")));
            Console.SetOut(to);
            Console.SetError(to);
            File.Delete(Environment.ProcessPath + ".old"); // From before an update.
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // It works without.
    }

    private sealed class Stamped(string file) : StreamWriter(new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
    {
        public override void WriteLine(string? value) { base.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {value}"); Flush(); }
    }

    public static void Host(IServiceCollection services) => services.AddWindowsService(o => o.ServiceName = Service);

    /// <summary>Has Windows start the service again once it has ended, with whatever program is there by then.</summary>
    public static void Again(IServiceProvider services)
    {
        if (services.GetService<IHostLifetime>() is WindowsServiceLifetime life) life.ExitCode = 1;
    }

    private static bool Exists { get { using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + Service); return key is not null; } }

    private static void Begin()
    {
        using var s = new ServiceController(Service);
        s.Start();
        s.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(60));
    }

    private static void End()
    {
        if (!Exists) return;
        using var s = new ServiceController(Service);
        if (s.Status == ServiceControllerStatus.Stopped) return;
        var its = Process.GetProcessesByName("VibeCast.Server").Where(p => { try { return string.Equals(p.MainModule?.FileName, Program, StringComparison.OrdinalIgnoreCase); } catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return false; } }).ToList();
        s.Stop();
        s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(60));
        foreach (var p in its) using (p) p.WaitForExit(20_000); // Its file is in use until then.
    }

    private static void Run(string tool, string arguments, bool anyway = false)
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, tool), arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        var said = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0 && !anyway) throw new InvalidOperationException($"{tool} {arguments.Split(' ')[0]} ended with {p.ExitCode}. {said.Trim()}");
    }

    private static void Say(string what) => Console.WriteLine(what);

    private const uint MB_YESNO = 4, MB_ICONWARNING = 0x30, MB_ICONQUESTION = 0x20, MB_ICONINFORMATION = 0x40, MB_DEFBUTTON2 = 0x100, MB_SETFOREGROUND = 0x10000;
    /// <summary>True for Yes and OK.</summary>
    private static bool Ask(string text, uint how) => MessageBox(0, text, Title, how | MB_SETFOREGROUND) is 1 or 6;

    [LibraryImport("user32", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)] private static partial int MessageBox(nint owner, string text, string title, uint type);
    [LibraryImport("kernel32", EntryPoint = "MoveFileExW", StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool MoveFileEx(string from, string? to, uint flags);
}
