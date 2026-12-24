namespace VibeCast.Core;

/// <summary>
/// Turns a display's HDR on for a while and off again. Also used for the Atmos setting of a sound output, which behaves the same. One change at a time, and each is checked: Windows can refuse one,
/// and a screen needs a moment. Whatever draws video has to wait for that, because it looks at the screen only when it opens.
/// </summary>
/// <param name="read">Whether a display can do HDR, and whether it is on.</param>
/// <param name="write">Asks for a change. False when it was refused.</param>
/// <param name="owed">The display to turn off again, kept between runs.</param>
/// <param name="owe">Keeps it.</param>
public sealed class HdrSwitch(Func<string, (bool Supported, bool On)> read, Func<string, bool, bool> write, Func<string?> owed, Action<string?> owe)
{
    public int PollMs { get; init; } = 100;
    /// <summary>How long to wait for a change, and how often to ask again meanwhile.</summary>
    public int GiveUpMs { get; init; } = 6000;
    public int AskAgainMs { get; init; } = 2000;
    /// <summary>The screen goes on adjusting for a moment after Windows reports the change.</summary>
    public int SettleMs { get; init; } = 600;

    /// <summary>Hears of each change that was made, with how long the screen took.</summary>
    public Action<bool, long>? Changed { get; init; }

    private readonly SemaphoreSlim _one = new(1, 1);
    private int _wish;

    /// <summary>Turns HDR on, unless it is on already. Done when the screen is ready.</summary>
    public Task On(string device) => Change(async () =>
    {
        if (owed() is { } other && other != device && await Set(other, false)) owe(null);
        if (await Read(device) is not { Supported: true, On: false }) return;
        owe(device); // First, so a crash does not leave it on for good.
        if (!await Set(device, true) && !(await Read(device)).On) owe(null);
    });

    /// <summary>While a screen changes over, even asking about it can take Windows a second or more. Nobody's page is to stand still for that.</summary>
    private Task<(bool Supported, bool On)> Read(string device) => Task.Run(() => read(device));

    /// <summary>Turns HDR off if it was turned on here. Stays owed until it really is off, so the next call tries again.</summary>
    public Task Off() => Change(async () =>
    {
        if (owed() is { } device && await Set(device, false)) owe(null);
    });

    /// <summary>Done when no change is going on.</summary>
    public async Task Settled()
    {
        await _one.WaitAsync();
        _one.Release();
    }

    private async Task Change(Func<Task> change)
    {
        var wish = ++_wish;
        await _one.WaitAsync();
        try { if (wish == _wish) await change(); } // Otherwise something newer is waiting, and that one decides.
        finally { _one.Release(); }
    }

    private async Task<bool> Set(string device, bool on)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var now = await Read(device);
        if (!now.Supported) return false; // Not connected at the moment.
        if (now.On == on) return true;
        for (var waited = 0; waited < GiveUpMs; waited += PollMs)
        {
            if (waited % AskAgainMs == 0) await Task.Run(() => write(device, on)); // Windows can take a while to answer.
            if ((await Read(device)).On == on)
            {
                Changed?.Invoke(on, clock.ElapsedMilliseconds);
                await Task.Delay(SettleMs);
                return true;
            }
            await Task.Delay(PollMs);
        }
        return false;
    }
}
