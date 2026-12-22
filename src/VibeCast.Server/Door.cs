using System.Security.Cryptography;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>Who is let in: the very first VibeCast, and after that those with a code that somebody on the server asked for.</summary>
internal sealed class Door(Store store, string pin)
{
    private const int Tries = 5, Most = 8;
    private static readonly TimeSpan Closed = TimeSpan.FromMinutes(15);
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _one = new(1); // Checking a code takes the processor a moment, so only one is checked at a time.
    private readonly List<Pass> _open = [];
    private int _wrong;
    private DateTime _until;

    private sealed class Pass { public required string Code; public DateTime Until; public int Left = Tries; }

    public Invite Invite()
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("000000");
        lock (_gate)
        {
            _open.RemoveAll(p => p.Until < DateTime.UtcNow || p.Left <= 0);
            if (_open.Count >= Most) _open.RemoveAt(0);
            _open.Add(new() { Code = code, Until = DateTime.UtcNow.AddSeconds(ServerCode.Seconds) });
        }
        return new(code, ServerCode.Seconds);
    }

    public async Task<(JoinAnswer? Answer, string? Why)> Join(JoinAsk ask)
    {
        var name = ServerText.Clean(ask.Device, 60) ?? "VibeCast";
        if (ask.Proof is null) return store.Admit(name, true) is { } first ? (new(first, null), null) : (null, "This server needs a code. Somebody who is connected finds it under Settings > Server > Invite.");
        if (ask.Nonce is not { Length: 32 }) return (null, "That was no proper request.");
        await _one.WaitAsync();
        try
        {
            List<Pass> passes;
            lock (_gate)
            {
                if (_until > DateTime.UtcNow) return (null, "Too many wrong codes. Try again in a quarter of an hour.");
                _open.RemoveAll(p => p.Until < DateTime.UtcNow || p.Left <= 0);
                passes = [.. _open];
            }
            foreach (var p in passes)
            {
                var key = ServerCode.Key(p.Code, pin, ask.Nonce);
                if (!ServerCode.Same(ask.Proof, ServerCode.Proof(key, false))) continue;
                lock (_gate) { _open.Remove(p); _wrong = 0; }
                return (new(store.Admit(name, false)!, ServerCode.Proof(key, true)), null);
            }
            lock (_gate)
            {
                foreach (var p in passes) p.Left--;
                if (++_wrong >= 10) (_wrong, _until) = (0, DateTime.UtcNow + Closed);
            }
            return (null, "That code is wrong or too old. Ask for a new one.");
        }
        finally { _one.Release(); }
    }
}
