using System.Net;
using System.Net.Sockets;

namespace VibeCast.Server;

/// <summary>The address by which the internet reaches this server: as it was set, or as it is seen from outside, since most homes get another one now and then.</summary>
internal sealed class Outside(string? set, int port, Action changed)
{
    private static readonly string[] Asked = ["https://api.ipify.org", "https://checkip.amazonaws.com"];
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 1000 };
    private IPAddress? _now;

    /// <summary>For the VibeCasts, such as 203.0.113.7:30053. A name that was set stays one, since it follows a new address by itself.</summary>
    public string? Text => set is not null ? set.Contains(':') ? set : $"{set}:{port}" : _now is { } a ? $"{a}:{port}" : null;

    public IPAddress? Now => _now;

    public async Task<IPAddress?> Look()
    {
        var before = _now;
        try
        {
            if (set is not null) _now = (await Dns.GetHostAddressesAsync(set.Split(':')[0], AddressFamily.InterNetwork)).FirstOrDefault() ?? _now;
            else
                foreach (var url in Asked)
                    try { if (IPAddress.TryParse((await _http.GetStringAsync(url)).Trim(), out var ip) && ip.AddressFamily == AddressFamily.InterNetwork) { _now = ip; break; } }
                    catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { }
        }
        catch (SocketException) { }
        if (!Equals(before, _now)) changed();
        return _now;
    }

    public async Task Run(CancellationToken stop)
    {
        try { while (true) { await Look(); await Task.Delay(TimeSpan.FromMinutes(10), stop); } }
        catch (OperationCanceledException) { }
    }
}
