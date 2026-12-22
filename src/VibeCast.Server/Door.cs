using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// Who is let in. At home that is the very first VibeCast, and after that those with six digits that somebody on the server asked for. A server
/// that is open to the internet lets in nobody without an invitation, not even the first: that one is written into a file beside its data.
/// </summary>
internal sealed class Door
{
    private const int Tries = 5, Most = 8, Waiting = 12;
    private static readonly TimeSpan Closed = TimeSpan.FromMinutes(15);
    private readonly Store _store;
    private readonly string _pin, _file, _first;
    private readonly Func<Task<IPAddress?>> _outside;
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _one = new(1); // Checking a code takes the processor a moment, so only one is checked at a time.
    private readonly List<Pass> _open = [];
    private readonly ConcurrentDictionary<IPAddress, (int Wrong, DateTime Until)> _from = [];
    private int _wrong, _waiting;
    private DateTime _until;

    /// <summary>Reached from anywhere.</summary>
    public bool Open { get; }

    internal sealed class Pass { public string Code { get; set; } = ""; public DateTime Until { get; set; } public int Left = Tries; }

    /// <param name="outside">The address of the server on the internet.</param>
    public Door(Store store, string pin, string data, bool open, Func<Task<IPAddress?>> outside)
    {
        (_store, _pin, _file, _first, Open, _outside) = (store, pin, Path.Combine(data, "invites.json"), Path.Combine(data, "owner-invite.txt"), open, outside);
        if (!open) return;
        // They last a day, which a new version of the server must not end.
        try { if (File.Exists(_file)) _open = JsonSerializer.Deserialize<List<Pass>>(File.ReadAllText(_file)) ?? []; }
        catch (Exception e) when (e is IOException or JsonException) { }
    }

    /// <summary>The invitation of the owner, as long as nobody has connected.</summary>
    public async Task<string?> First()
    {
        if (!Open || _store.Claimed) { File.Delete(_first); return null; }
        if (File.Exists(_first) && ServerInvite.Read(File.ReadAllText(_first)) is { } kept) lock (_gate) if (_open.Any(p => p.Code == kept && p.Until > DateTime.UtcNow.AddDays(1))) return kept;
        var code = ServerInvite.Make(await _outside());
        lock (_gate) { _open.Clear(); _open.Add(new() { Code = code, Until = DateTime.UtcNow.AddDays(30) }); Keep(); }
        Store.WriteWhole(_first, System.Text.Encoding.ASCII.GetBytes(ServerInvite.Show(code) + "\n"));
        return code;
    }

    private void Keep() { if (Open) Store.WriteWhole(_file, JsonSerializer.SerializeToUtf8Bytes(_open)); }

    private void Clean() => _open.RemoveAll(p => p.Until < DateTime.UtcNow || p.Left <= 0);

    public async Task<Invite> Invite()
    {
        var (code, lasts) = Open ? (ServerInvite.Make(await _outside()), ServerInvite.Lasts) : (RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("000000"), TimeSpan.FromSeconds(ServerCode.Seconds));
        lock (_gate)
        {
            Clean();
            if (_open.Count >= Most) _open.RemoveAt(0);
            _open.Add(new() { Code = code, Until = DateTime.UtcNow + lasts });
            Keep();
        }
        return new(code, (int)lasts.TotalSeconds);
    }

    public async Task<(JoinAnswer? Answer, string? Why)> Join(JoinAsk ask, IPAddress from)
    {
        var name = ServerText.Clean(ask.Device, 60) ?? "VibeCast";
        if (ask.Proof is null) return !Open && _store.Admit(name, true) is { } first ? (new(first, null), null) : (null, "This server needs a code. Somebody who is connected finds it under Settings > Server > Invite.");
        if (ask.Nonce is not { Length: 32 } || ask.Proof.Length != 64) return (null, "That was no proper request.");
        const string later = "Too many wrong codes. Try again in a quarter of an hour.";
        if (_from.TryGetValue(from, out var before) && before.Wrong >= 10 && before.Until > DateTime.UtcNow) return (null, later);
        // Somebody who only wants to keep the server busy gets no further than this.
        if (Interlocked.Increment(ref _waiting) > Waiting) { Interlocked.Decrement(ref _waiting); return (null, "The server is busy. Try again in a moment."); }
        await _one.WaitAsync();
        try
        {
            List<Pass> passes;
            lock (_gate)
            {
                if (_until > DateTime.UtcNow) return (null, later);
                Clean();
                passes = [.. _open];
            }
            foreach (var p in passes)
            {
                var key = ServerCode.Key(p.Code, _pin, ask.Nonce);
                if (!ServerCode.Same(ask.Proof, ServerCode.Proof(key, false))) continue;
                string? token;
                lock (_gate) { if (!_open.Remove(p)) break; _wrong = 0; Keep(); token = _store.Admit(name, false); }
                _from.TryRemove(from, out _);
                File.Delete(_first);
                return token is null ? (null, "The server is full.") : (new(token, ServerCode.Proof(key, true)), null);
            }
            Miss(from, passes);
            return (null, "That code is wrong or too old. Ask for a new one.");
        }
        finally { _one.Release(); Interlocked.Decrement(ref _waiting); }
    }

    private void Miss(IPAddress from, List<Pass> passes)
    {
        if (_from.Count > 10_000) _from.Clear();
        _from.AddOrUpdate(from, (1, DateTime.UtcNow + Closed), (_, was) => (was.Until < DateTime.UtcNow ? 1 : was.Wrong + 1, DateTime.UtcNow + Closed));
        // Six digits can be tried out, so they are gone after a few. An invitation can't be, and strangers must not be able to end it.
        if (Open) return;
        lock (_gate)
        {
            foreach (var p in passes) p.Left--;
            if (++_wrong >= 10) (_wrong, _until) = (0, DateTime.UtcNow + Closed);
        }
    }
}
