using System.Diagnostics;

/// <summary>The real VibeCast server, for this PC alone and with an empty data folder.</summary>
internal sealed class Server : IDisposable
{
    private readonly Process _process;
    public string Address { get; }
    /// <summary>The file with the code that lets the owner in.</summary>
    public string Code { get; }

    private Server(Process process, string address, string code) => (_process, Address, Code) = (process, address, code);

    public static async Task<Server> Start(string data, string? logins = null, string? program = null)
    {
        for (var tries = 0; ; tries++)
        {
            var port = Random.Shared.Next(10_000, 30_000); // Windows gives out those from 49152 on.
            var info = new ProcessStartInfo("dotnet", [program ?? Path.Combine(AppContext.BaseDirectory, "VibeCast.Server.dll")]) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            foreach (var (k, v) in new Dictionary<string, string> { ["DATA"] = data, ["PORT"] = $"{port}", ["NAME"] = "Test home", ["LOCAL"] = "1", ["ADDRESS"] = "127.0.0.1" }) info.Environment["VIBECAST_SERVER_" + k] = v;
            if (logins is null) info.Environment.Remove("VIBECAST_LOGIN_STANDIN"); else info.Environment["VIBECAST_LOGIN_STANDIN"] = logins;
            var p = Process.Start(info)!;
            var line = await p.StandardOutput.ReadLineAsync();
            if (line?.Contains("is ready") == true)
            {
                _ = p.StandardOutput.ReadToEndAsync(); // Or it stands still once nobody reads what it says.
                return new(p, $"127.0.0.1:{port}", Path.Combine(data, "setup-code.txt"));
            }
            var rest = await p.StandardOutput.ReadToEndAsync();
            p.Dispose();
            if (tries == 5 || !rest.Contains("in use") && line?.Contains("in use") != true) throw new IOException($"The server did not start: {line}\n{rest}");
        }
    }

    public void Dispose()
    {
        try { _process.Kill(true); } catch (InvalidOperationException) { }
        _process.Dispose();
    }
}
