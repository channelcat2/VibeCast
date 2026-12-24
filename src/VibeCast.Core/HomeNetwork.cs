using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace VibeCast.Core;

/// <summary>Finds what runs on the home network, so that nobody has to type an address.</summary>
public static class HomeNetwork
{
    /// <summary>Every computer beside this one that has the port open, on the networks of this PC and those of the hints. At most 4096 are asked.</summary>
    public static async Task<List<string>> Scan(int port, IEnumerable<string> hints, CancellationToken ct = default)
    {
        var hosts = await Task.Run(() => Near(hints).SelectMany(n => Enumerable.Range(1, 254).Select(i => ToAddress(n + (uint)i))).Distinct().Take(4096).ToList(), ct).ConfigureAwait(false);
        using var gate = new SemaphoreSlim(256);
        var open = await Task.WhenAll(hosts.Select(async h =>
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                using var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
                wait.CancelAfter(1000);
                await s.ConnectAsync(h, port, wait.Token).ConfigureAwait(false);
                return $"{h}:{port}";
            }
            catch (Exception e) when (e is SocketException || e is OperationCanceledException && !ct.IsCancellationRequested) { return null; }
            finally { gate.Release(); }
        })).ConfigureAwait(false);
        return [.. open.OfType<string>()];
    }

    /// <summary>The networks of 254 computers that this PC and the hints are in.</summary>
    private static HashSet<uint> Near(IEnumerable<string> hints)
    {
        var nets = new HashSet<uint>();
        foreach (var h in hints) if (IPAddress.TryParse(h.Split(':')[0], out var ip) && IsHome(ip)) nets.Add(Number(ip) & 0xFFFFFF00);
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            foreach (var a in n.GetIPProperties().UnicastAddresses) if (a.Address.AddressFamily == AddressFamily.InterNetwork && IsHome(a.Address)) nets.Add(Number(a.Address) & 0xFFFFFF00);
        }
        return nets;
    }

    /// <summary>Where others at home find this computer: its address on the network that leads to the router.</summary>
    public static IPAddress? Mine() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).Select(n => n.GetIPProperties())
        .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
        .SelectMany(p => p.UnicastAddresses).Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && IsHome(a));

    /// <summary>An address that only exists inside a home, on this computer, or in a private network such as Tailscale.</summary>
    public static bool IsHome(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (IPAddress.IsLoopback(a)) return true;
        if (a.AddressFamily == AddressFamily.InterNetworkV6) return a.IsIPv6LinkLocal || a.IsIPv6UniqueLocal;
        return a.GetAddressBytes() switch
        {
            [10, ..] or [192, 168, ..] => true,
            [172, var s, ..] => s is >= 16 and < 32,
            [100, var s, ..] => s is >= 64 and < 128,
            _ => false,
        };
    }

    /// <summary>"host", "host:port" or "https://host:port/" as "host:port", or null when it is something else.</summary>
    public static string? Address(string? typed, int port)
    {
        var t = (typed ?? "").Trim();
        if (!t.Contains("://")) t = "https://" + t;
        if (!Uri.TryCreate(t, UriKind.Absolute, out var u) || u.Scheme != "https" || u.Host.Length == 0 || u.AbsolutePath != "/" || u.UserInfo.Length > 0 || u.Query.Length > 0) return null;
        return $"{u.Host}:{(t[8..].TrimEnd('/').Split(']')[^1].Contains(':') ? u.Port : port)}";
    }

    private static uint Number(IPAddress a) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(a.GetAddressBytes());
    private static IPAddress ToAddress(uint n)
    {
        var b = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(b, n);
        return new IPAddress(b);
    }
}
