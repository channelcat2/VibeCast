using System.Net;
using System.Net.Sockets;
using VibeCast.Tests;

/// <summary>Somebody with a phone that casts YouTube. It finds VibeCast as real ones do, but only on this PC.</summary>
internal sealed class Phones(string data) : IDisposable
{
    public FakeLounge Lounge { get; } = new();
    public int Port { get; } = Free();
    private static int Free() { using var s = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)); return ((IPEndPoint)s.Client.LocalEndPoint!).Port; }

    public async Task Run(Func<Phones, Task> what)
    {
        try { await what(this); }
        finally { Say("phone"); }
    }

    /// <summary>The app can go on, see "file:DATA/..." in its steps.</summary>
    public void Say(string name) => File.WriteAllText(Path.Combine(data, name + ".txt"), "done");
    /// <summary>Waits for "phone:..." in the steps of the app.</summary>
    public async Task Reach(string name)
    {
        for (var i = 0; i < 1600 && !File.Exists(Path.Combine(data, $"for-{name}.txt")); i++) await Task.Delay(50);
        if (!File.Exists(Path.Combine(data, $"for-{name}.txt"))) throw new TimeoutException($"The app never came to {name}.");
    }

    public async Task Choose()
    {
        var phone = new FakePhone(new(IPAddress.Loopback, Port));
        if (!await phone.Find()) throw new TimeoutException("VibeCast is not in the list.");
        if (!phone.Name.StartsWith("VibeCast (")) throw new InvalidOperationException($"It is called {phone.Name}.");
        if (await phone.Launch("code") is var got and not (HttpStatusCode.Created or HttpStatusCode.OK)) throw new InvalidOperationException($"It answered {got}.");
        Lounge.Join("p1", "Pixel 9");
    }

    /// <summary>Until the phone hears this, with a place in between, in seconds.</summary>
    public Task State(string state, double from, double to) => Lounge.Wait("onStateChange", w => w["state"] == state && double.TryParse(w["currentTime"], System.Globalization.CultureInfo.InvariantCulture, out var at) && at >= from && at <= to, 30);

    public void Dispose() => Lounge.Dispose();
}
