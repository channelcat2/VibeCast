using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// Whether other houses reach this server. Only somebody outside can really tell, so ifconfig.co is asked to knock at the port, once an admin wants to
/// know. It learns nothing but the address and the port. When it can't be asked, the server tries to find itself by its own address.
/// </summary>
/// <param name="outer">The port as the internet sees it.</param>
/// <param name="meets">Whether this very server answers at an address, tried from here.</param>
internal sealed class Reach(Func<Task<IPAddress?>> outside, Func<string?> address, Func<int> outer, Func<string, int, CancellationToken, Task<bool>> meets, HttpMessageHandler? net = null)
{
    public static readonly TimeSpan Keeps = TimeSpan.FromMinutes(1); // More often is not wanted there.
    private readonly HttpClient _http = new(net ?? new SocketsHttpHandler { ConnectCallback = Four }) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 10_000 };
    private readonly SemaphoreSlim _one = new(1);
    private (DateTime At, string Is) _last;

    public async Task<ServerReach> Look(string? home, CancellationToken stop)
    {
        await _one.WaitAsync(stop);
        try
        {
            if (DateTime.UtcNow - _last.At > Keeps) _last = (DateTime.UtcNow, await Find(stop));
            return new(_last.Is, address(), home, outer());
        }
        finally { _one.Release(); }
    }

    /// <summary>The router was changed, so what was known counts no more.</summary>
    public void Forget() => _last = default;

    private async Task<string> Find(CancellationToken stop)
    {
        if (await outside() is not { } ip) return ServerReach.Offline;
        try
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, $"https://ifconfig.co/port/{outer()}") { Headers = { { "Accept", "application/json" }, { "User-Agent", "VibeCast-Server/1.0" } } };
            using var answer = await _http.SendAsync(ask, stop);
            if (answer.IsSuccessStatusCode)
            {
                using var said = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(stop));
                // It only knocks where the question came from. That is somewhere else when a name was set that leads to another router.
                if (IPAddress.TryParse(said.RootElement.GetProperty("ip").GetString(), out var asked) && asked.Equals(ip)) return said.RootElement.GetProperty("reachable").GetBoolean() ? ServerReach.Yes : ServerReach.No;
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException || e is OperationCanceledException && !stop.IsCancellationRequested) { }
        return await meets(ip.ToString(), outer(), stop) ? ServerReach.Yes : ServerReach.Unknown;
    }

    // Invitations hold an IPv4 address, so the question has to go out by that too.
    private static async ValueTask<Stream> Four(SocketsHttpConnectionContext c, CancellationToken stop)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try { await s.ConnectAsync(c.DnsEndPoint, stop); return new NetworkStream(s, true); }
        catch { s.Dispose(); throw; }
    }
}
