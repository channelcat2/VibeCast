using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Whether phones at home may reach VibeCast: which networks of this PC are at home, and what the firewall of Windows says.</summary>
internal static class CastGate
{
    public enum Firewall { Open, Closed, Blocked }

    private const int In = 1, Allow = 1, Private = 2;
    private const string Rule = "VibeCast (cast from phones)";
    private static string Program => Environment.ProcessPath ?? "";

    /// <summary>The networks that Windows calls private. Never one of a hotel or a café, which it calls public.</summary>
    public static List<DialPlace> Places()
    {
        var home = new HashSet<Guid>();
        try
        {
            dynamic manager = Make(Type.GetTypeFromCLSID(new("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
            foreach (var c in manager.GetNetworkConnections())
                if ((int)c.GetNetwork().GetCategory() is 1 or 2) home.Add(((IConnection)c).GetAdapterId()); // 2 is that of a company.
        }
        catch (Exception e) when (IsCom(e)) { WebLog.Say("Casting", $"can't read the networks: {e.Message}"); return []; }
        try
        {
            return [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp) && Guid.TryParse(n.Id, out var id) && home.Contains(id))
            .Select(n => n.GetIPProperties()).Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork)) // Not the networks of virtual machines.
            .SelectMany(p => p.UnicastAddresses).Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && a.PrefixLength is > 0 and < 32)
            .Select(a => new DialPlace(a.Address, a.PrefixLength))];
        }
        catch (NetworkInformationException) { return []; } // One of them went at this moment. It is looked at again once they have changed.
    }

    /// <summary>What the firewall does with devices at home that ask for VibeCast. It takes a moment.</summary>
    public static Firewall Now(string? of = null)
    {
        try
        {
            dynamic policy = Make(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));
            if (!(bool)policy.FirewallEnabled[Private]) return Firewall.Open;
            if ((bool)policy.BlockAllInboundTraffic[Private]) return Firewall.Blocked;
            var open = false;
            foreach (var rule in policy.Rules)
            {
                if (rule.ApplicationName is not string program || !Path.GetFileName(program).Equals(Path.GetFileName(of ?? Program), StringComparison.OrdinalIgnoreCase)) continue;
                if (!Environment.ExpandEnvironmentVariables(program).Equals(of ?? Program, StringComparison.OrdinalIgnoreCase)) continue;
                if (!(bool)rule.Enabled || (int)rule.Direction != In || ((int)rule.Profiles & Private) == 0) continue;
                if ((int)rule.Action != Allow) return Firewall.Blocked; // It wins over every other.
                if ((int)rule.Protocol == 256) open = true; // Anything. Casting needs both TCP and UDP.
            }
            return open ? Firewall.Open : Firewall.Closed;
        }
        catch (Exception e) when (IsCom(e)) { WebLog.Say("Casting", $"can't read the firewall: {e.Message}"); return Firewall.Closed; }
    }

    /// <summary>Lets devices of the same private network reach VibeCast. Windows asks the person first. False when they said no.</summary>
    public static async Task<bool> Open()
    {
        var netsh = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"))
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            Arguments = $"advfirewall firewall add rule name=\"{Rule}\" dir=in action=allow program=\"{Program}\" profile=private remoteip=localsubnet",
        };
        try
        {
            using var p = Process.Start(netsh);
            if (p is not null) await p.WaitForExitAsync();
            return await Task.Run(() => Now()) == Firewall.Open;
        }
        catch (Win32Exception) { return false; }
    }

    /// <summary>For checks.</summary>
    public static string Describe(string? of = null) => $"places={Places().Count} firewall={Now(of)}";

    /// <summary>INetworkConnection of Windows, as far as it is needed. An id can't be asked for by name.</summary>
    [ComImport, Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IConnection
    {
        [return: MarshalAs(UnmanagedType.IDispatch)] object GetNetwork();
        [return: MarshalAs(UnmanagedType.VariantBool)] bool IsConnectedToInternet();
        [return: MarshalAs(UnmanagedType.VariantBool)] bool IsConnected();
        int GetConnectivity();
        Guid GetConnectionId();
        Guid GetAdapterId();
    }

    private static object Make(Type? type) => Activator.CreateInstance(type ?? throw new COMException("It isn't there.")) ?? throw new COMException("It isn't there.");
    private static bool IsCom(Exception e) => e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException or UnauthorizedAccessException or ArgumentException or FormatException;
}
