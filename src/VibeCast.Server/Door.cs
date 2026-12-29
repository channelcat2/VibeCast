using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// Who is let in: only those with a code. The first one is the setup code, which makes its user the owner. It is in the log and in a file beside the
/// data, so only whoever runs the server knows it. All others come from somebody on the server. At home codes have six digits and are gone after a few
/// wrong tries. A server that is open to the internet takes only invitations, which are too long to be tried out.
/// </summary>
internal sealed class Door
{
    private const int Tries = 5, Most = 5, MostOfAll = 20, Waiting = 12;
    private static readonly TimeSpan Closed = TimeSpan.FromMinutes(15);
    private readonly Store _store;
    private readonly string _pin, _file, _first;
    private readonly Func<bool> _anywhere;
    private readonly Func<Task<IPAddress?>> _outside;
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _one = new(1); // Checking a code takes the processor a moment, so only one is checked at a time.
    private readonly SemaphoreSlim _making = new(1);
    private readonly List<Pass> _open = [];
    private readonly HashSet<string> _used = []; // Setup codes that count no more, though the file may still hold them.
    private readonly ConcurrentDictionary<IPAddress, (int Wrong, DateTime Until)> _from = [];
    private int _wrong, _waiting;
    private DateTime _until;

    /// <summary>Reached from anywhere.</summary>
    public bool Open => _anywhere();
    /// <summary>The file with the setup code, and how long a long one counts there that VibeCast gave the installer.</summary>
    public const string SetupFile = "setup-code.txt";
    private static readonly TimeSpan Handed = TimeSpan.FromMinutes(10), SetupLasts = TimeSpan.FromDays(30);

    internal sealed class Pass { public string Code { get; set; } = ""; public DateTime Until { get; set; } public int Left = Tries;
        public string Id { get; set; } = Store.NewId();
        public Level Level { get; set; } = Level.Member;
        /// <summary>Who made it. Null for the owner's, and those made on the server itself.</summary>
        public string? By { get; set; }
        /// <summary>Whose VibeCast comes with it. Null for somebody new.</summary>
        public string? For { get; set; }
        /// <summary>The groups somebody new is in from the start.</summary>
        public List<string> Groups { get; set; } = [];
        /// <summary>For the first person, who owns the server.</summary>
        public bool Setup { get; set; }
        /// <summary>Six digits can be tried out, an invitation can't.</summary>
        public bool Short => Code.Length != ServerInvite.Length;
    }

    /// <param name="outside">The address of the server on the internet.</param>
    public Door(Store store, string pin, string data, Func<bool> open, Func<Task<IPAddress?>> outside)
    {
        (_store, _pin, _file, _first, _anywhere, _outside) = (store, pin, Path.Combine(data, "invites.json"), Path.Combine(data, SetupFile), open, outside);
        // What it was called before.
        if (Path.Combine(data, "owner-invite.txt") is var old && File.Exists(old)) File.Move(old, _first, true);
        // They last a day, which a new version of the server must not end.
        try { if (File.Exists(_file)) _open = JsonSerializer.Deserialize<List<Pass>>(File.ReadAllText(_file)) ?? []; }
        catch (Exception e) when (e is IOException or JsonException) { }
    }

    /// <summary>The setup code, as long as nobody owns the server. A new one when the last was tried too often.</summary>
    /// <param name="again">Also when a VibeCast has used it, but nobody there has said who they are. That is how a server gets an owner after all.</param>
    public async Task<string?> First(bool again = false)
    {
        await _making.WaitAsync();
        try { return await FirstOf(again); }
        finally { _making.Release(); }
    }

    private async Task<string?> FirstOf(bool again)
    {
        if (_store.Owned)
        {
            lock (_gate) _open.RemoveAll(p => p.Setup);
            File.Delete(_first);
            return null;
        }
        var open = Open;
        lock (_gate)
        {
            Clean();
            if (_open.Find(p => p.Setup) is { } now) return now.Code;
            if (!again && _store.Devices.Count > 0) return null;
            if (Written(open) is { } kept) { _open.Add(kept); return kept.Code; }
        }
        var code = open ? ServerInvite.Make(await _outside()) : Digits();
        lock (_gate) { _open.RemoveAll(p => p.Setup); _open.Add(new() { Code = code, Until = DateTime.UtcNow + SetupLasts, Setup = true }); Keep(); }
        Store.WriteWhole(_first, System.Text.Encoding.ASCII.GetBytes(Show(code) + "\n"));
        return code;
    }

    /// <summary>What the file says, from before a restart or from the installer.</summary>
    private Pass? Written(bool open)
    {
        if (!File.Exists(_first)) return null;
        var text = File.ReadAllText(_first);
        var code = ServerInvite.Read(text) ?? (!open && new string([.. text.Where(char.IsAsciiDigit)]) is { Length: ServerCode.Length } digits ? digits : null);
        if (code is null || _used.Contains(code)) return null;
        var until = File.GetLastWriteTimeUtc(_first) + (code.Length == ServerInvite.Length && !open ? Handed : SetupLasts);
        return until > DateTime.UtcNow ? new() { Code = code, Until = until, Setup = true } : null;
    }

    private static string Digits() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("000000");
    /// <summary>In groups, for reading it.</summary>
    public static string Show(string code) => code.Length == ServerInvite.Length ? ServerInvite.Show(code) : $"{code[..3]} {code[3..]}";

    // Short ones last only minutes and are not kept over a restart.
    private void Keep() => Store.WriteWhole(_file, JsonSerializer.SerializeToUtf8Bytes(_open.Where(p => !p.Short && !p.Setup)));

    private void Clean()
    {
        foreach (var p in _open.Where(p => p.Setup && p.Left <= 0)) _used.Add(p.Code);
        _open.RemoveAll(p => p.Until < DateTime.UtcNow || p.Left <= 0 || p.Short && Open); // It may have been opened since.
    }

    /// <summary>Null when there are too many already.</summary>
    /// <param name="by">Who makes it.</param>
    /// <param name="whose">The person whose other VibeCast it is for, or null for somebody new.</param>
    public async Task<Invite?> Invite(string? by, Level level, string? whose, List<string>? groups = null)
    {
        var (code, lasts) = Open ? (ServerInvite.Make(await _outside()), ServerInvite.Lasts) : (Digits(), TimeSpan.FromSeconds(ServerCode.Seconds));
        Pass made;
        lock (_gate)
        {
            Clean();
            if (_open.Where(p => p.By == by && !p.Setup).ToList() is { Count: >= Most } old) _open.Remove(old[0]);
            if (_open.Count >= MostOfAll) return null;
            _open.Add(made = new() { Code = code, Until = DateTime.UtcNow + lasts, By = by, Level = level, For = whose, Groups = groups ?? [] });
            Keep();
        }
        return Show(made);
    }

    private static Invite Show(Pass p) => new(p.Code, (int)Math.Max(0, (p.Until - DateTime.UtcNow).TotalSeconds)) { Id = p.Id, Level = p.Level, By = p.By, For = p.For, Groups = p.Groups };

    /// <summary>Those that somebody may know: their own, and an admin also those for people below them. Whoever has one for somebody's own VibeCast could be them.</summary>
    public List<Invite> Seen(Store.PersonRow me)
    {
        lock (_gate) { Clean(); return [.. _open.Where(p => May(p, me)).Select(Show)]; }
    }
    private static bool May(Pass p, Store.PersonRow me) => p.By == me.Id || p.For is null && Levels.Over(me.Level, p.Level);

    public void TakeBack(string id, Store.PersonRow me) { lock (_gate) { _open.RemoveAll(p => p.Id == id && May(p, me)); Keep(); } }

    /// <summary>Somebody was removed or may do something else now, so what they gave out counts no more.</summary>
    public void Forget(string person) { lock (_gate) { _open.RemoveAll(p => p.By == person || p.For == person); Keep(); } }

    /// <summary>Whoever may invite nobody any more has invited nobody. A code for their own other device still counts.</summary>
    public void Check(Func<string, bool> may) { lock (_gate) if (_open.RemoveAll(p => p.By is { } by && p.For is null && !may(by)) > 0) Keep(); }

    public async Task<(JoinAnswer? Answer, string? Why)> Join(JoinAsk ask, IPAddress from)
    {
        var name = ServerText.Clean(ask.Device, 60) ?? "VibeCast";
        if (ask.Proof is null) return (null, _store.Owned ? "This server needs a code. Anyone already connected can create one in Settings > VibeCast > Server > Invite people." : $"This server needs its setup code. {Where}");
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
                lock (_gate) { if (!_open.Remove(p)) break; _wrong = 0; if (p.Setup) { _used.Add(p.Code); File.Delete(_first); } Keep(); token = _store.Admit(name, p.Level, p.For, p.Groups); }
                _from.TryRemove(from, out _);
                return token is null ? (null, "The server is full.") : (new(token, ServerCode.Proof(key, true)), null);
            }
            Miss(from, passes);
            return (null, _store.Owned ? "That code is incorrect or has expired. Ask for a new one." : $"That isn't the setup code. {Where}");
        }
        finally { _one.Release(); Interlocked.Decrement(ref _waiting); }
    }

    private const string Where = $"It's in the server's log, and in {SetupFile} in its data folder.";

    private void Miss(IPAddress from, List<Pass> passes)
    {
        if (_from.Count > 10_000) _from.Clear();
        _from.AddOrUpdate(from, (1, DateTime.UtcNow + Closed), (_, was) => (was.Until < DateTime.UtcNow ? 1 : was.Wrong + 1, DateTime.UtcNow + Closed));
        // Six digits can be tried out, so they are gone after a few. An invitation can't be, and strangers must not be able to end it.
        if (Open) return;
        lock (_gate)
        {
            foreach (var p in passes) if (p.Short) p.Left--;
            if (++_wrong >= 10) (_wrong, _until) = (0, DateTime.UtcNow + Closed);
        }
    }
}
