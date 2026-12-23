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
    private const int Tries = 5, Most = 5, MostOfAll = 20, Waiting = 12;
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

    internal sealed class Pass { public string Code { get; set; } = ""; public DateTime Until { get; set; } public int Left = Tries;
        public string Id { get; set; } = Store.NewId();
        public Level Level { get; set; } = Level.Member;
        /// <summary>Who made it. Null for the owner's, and those made on the server itself.</summary>
        public string? By { get; set; }
        /// <summary>Whose VibeCast comes with it. Null for somebody new.</summary>
        public string? For { get; set; }
    }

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

    /// <summary>Null when there are too many already.</summary>
    /// <param name="by">Who makes it.</param>
    /// <param name="whose">The person whose other VibeCast it is for, or null for somebody new.</param>
    public async Task<Invite?> Invite(string? by, Level level, string? whose)
    {
        var (code, lasts) = Open ? (ServerInvite.Make(await _outside()), ServerInvite.Lasts) : (RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("000000"), TimeSpan.FromSeconds(ServerCode.Seconds));
        Pass made;
        lock (_gate)
        {
            Clean();
            if (_open.Where(p => p.By == by).ToList() is { Count: >= Most } old) _open.Remove(old[0]);
            if (_open.Count >= MostOfAll) return null;
            _open.Add(made = new() { Code = code, Until = DateTime.UtcNow + lasts, By = by, Level = level, For = whose });
            Keep();
        }
        return Show(made);
    }

    private static Invite Show(Pass p) => new(p.Code, (int)Math.Max(0, (p.Until - DateTime.UtcNow).TotalSeconds)) { Id = p.Id, Level = p.Level, By = p.By, For = p.For };

    /// <summary>Those that somebody may know: their own, and an admin also those for people below them. Whoever has one for somebody's own VibeCast could be them.</summary>
    public List<Invite> Seen(Store.PersonRow me)
    {
        lock (_gate) { Clean(); return [.. _open.Where(p => May(p, me)).Select(Show)]; }
    }
    private static bool May(Pass p, Store.PersonRow me) => p.By == me.Id || p.For is null && Levels.Over(me.Level, p.Level);

    public void TakeBack(string id, Store.PersonRow me) { lock (_gate) { _open.RemoveAll(p => p.Id == id && May(p, me)); Keep(); } }

    /// <summary>Somebody was removed or may do something else now, so what they gave out counts no more.</summary>
    public void Forget(string person) { lock (_gate) { _open.RemoveAll(p => p.By == person || p.For == person); Keep(); } }

    public async Task<(JoinAnswer? Answer, string? Why)> Join(JoinAsk ask, IPAddress from)
    {
        var name = ServerText.Clean(ask.Device, 60) ?? "VibeCast";
        if (ask.Proof is null) return !Open && _store.Admit(name, true) is { } first ? (new(first, null), null) : (null, "This server needs a code. Anyone already connected can create one in Settings > VibeCast > Server > Invite people.");
        if (ask.Nonce is not { Length: 32 } || ask.Proof.Length != 64) return (null, "That request isn't valid.");
        const string later = "Too many wrong codes. Try again in 15 minutes.";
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
                lock (_gate) { if (!_open.Remove(p)) break; _wrong = 0; Keep(); token = _store.Admit(name, false, p.Level, p.For); }
                _from.TryRemove(from, out _);
                File.Delete(_first);
                return token is null ? (null, "The server is full.") : (new(token, ServerCode.Proof(key, true)), null);
            }
            Miss(from, passes);
            return (null, "That code is incorrect or has expired. Ask for a new one.");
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
