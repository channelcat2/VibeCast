using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// Who has what of the things that the owner shares, see <see cref="Connects"/>. It compares what people should have with what they were given, and the
/// difference is work for the owner's VibeCast. So whatever takes a right away, such as a group, a block or being removed, takes this back too.
/// A file of its own keeps it, so that an older version of the server doesn't forget what was given.
/// </summary>
internal sealed class Connections
{
    /// <summary>One person's share of Plex, or one device of theirs at a plugin.</summary>
    internal sealed class Row
    {
        public string Id { get; set; } = Store.NewId();
        public string Kind { get; set; } = "";
        public string Person { get; set; } = "";
        /// <summary>Kept for when the person is gone.</summary>
        public string Name { get; set; } = "";
        public string? Account { get; set; }
        public string? Device { get; set; }
        /// <summary>What the credential for this device is closed with.</summary>
        public string? Seal { get; set; }
        /// <summary>The Plex server it was given on.</summary>
        public string? Key { get; set; }
        /// <summary>They asked for it.</summary>
        public bool Want { get; set; }
        /// <summary>It was given from here, or may have been.</summary>
        public bool Given { get; set; }
        /// <summary>It is there, just as it should be.</summary>
        public bool Done { get; set; }
        /// <summary>It was there before anybody asked here, so it is neither changed nor taken back.</summary>
        public bool Before { get; set; }
        public string? Why { get; set; }
        // Nothing of this has to outlast the server.
        internal long Next, Until;
        internal string? By;
        internal bool Giving;
        /// <summary>What it should be changed while somebody was at it, so it is done once more.</summary>
        internal bool Again;
        internal SealedPass? Pass;
        internal long PassUntil;
    }
    private sealed class File_
    {
        public PlexOffer? Plex { get; set; }
        public List<AccessOn> Offers { get; set; } = [];
        public List<Row> Rows { get; set; } = [];
        /// <summary>Whom the owner took something from alone, as "kind person".</summary>
        public List<string> Denied { get; set; } = [];
    }

    private const int LeaseMs = 90_000, AgainMs = 5 * 60_000, PassMs = 4 * 60_000;
    private readonly Lock _gate = new();
    private readonly string _path;
    private readonly File_ _all;
    private readonly Store _store;
    private readonly Func<string, bool> _here;
    private readonly Func<long> _now;

    public Connections(string folder, Store store, Func<string, bool> here, Func<long>? now = null)
    {
        (_path, _store, _here, _now) = (Path.Combine(folder, "connect.json"), store, here, now ?? (() => Environment.TickCount64));
        // One that can't be read stops the server: beginning anew would forget what has to be taken back.
        _all = File.Exists(_path) ? JsonSerializer.Deserialize<File_>(File.ReadAllBytes(_path)) ?? throw new InvalidDataException($"{_path} is empty") : new();
        Offered = Of(_all.Offers);
    }

    /// <summary>The permissions of what plugins offer. Never changed but replaced, because the store asks for them while it holds its own lock.</summary>
    public IReadOnlyList<ServerPermission> Offered { get; private set; }
    private static List<ServerPermission> Of(List<AccessOn> all) => [.. all.Select(o => new ServerPermission(Connects.Permission(o.Kind), o.Share.Name,
        (o.Share.Help is { } help ? help + " " : "") + "Only works while the owner shares it. Only the owner can change this.", false, false) { Of = "From the owner" })];

    private void Save() => Store.WriteWhole(_path, JsonSerializer.SerializeToUtf8Bytes(_all));

    // ---- What should be ----

    private bool On(string kind) => kind == Connects.Plex ? _all.Plex is { On: true } : _all.Offers.Exists(o => o.Kind == kind && o.Share.On);
    private bool May(string person, string kind) => On(kind) && !_all.Denied.Contains($"{kind} {person}") && _store.Gets(person, Connects.Permission(kind));
    private bool Should(Row r) => r.Want && May(r.Person, r.Kind) && (r.Kind == Connects.Plex ? !r.Given || r.Key == _all.Plex!.Key : _store.Device(r.Device!)?.Mine.Contains(r.Person) == true);
    /// <summary>Whether somebody may have anything of this plugin right now, so that they may have the plugin for it too.</summary>
    public bool Gives(string person, string plugin) { lock (_gate) return _all.Offers.Exists(o => Connects.PluginOf(o.Kind) == plugin && May(person, o.Kind)); }
    private static bool Same(Row a, Row b) => a != b && a.Kind == Connects.Plex && b.Kind == Connects.Plex && string.Equals(a.Account, b.Account, StringComparison.OrdinalIgnoreCase);

    /// <summary>Everything that changes without the owner's VibeCast. True when something did.</summary>
    private bool Settle()
    {
        var changed = false;
        foreach (var r in _all.Rows.ToList())
        {
            if (Should(r))
            {
                // Nobody came for the pass, so another one is made when they are there.
                if (r is { Pass: not null } && _now() > r.PassUntil) { (r.Pass, r.Done) = (null, false); changed = true; }
                continue;
            }
            if (r.Pass is not null) r.Pass = null;
            if (r.Given)
            {
                // Two people can watch with one account at Plex. It keeps its access as long as one of them may have it.
                if (_all.Rows.Find(o => Same(o, r) && Should(o) && (!o.Given || o.Key == r.Key) && r.Key == _all.Plex?.Key) is not { } other) { if (r.Done) { r.Done = false; changed = true; } continue; }
                if (!other.Given) (other.Given, other.Before, other.Key) = (true, false, r.Key);
                r.Given = false;
                changed = true;
            }
            if (r.Done || r.Before || r.Why is not null) { (r.Done, r.Before, r.Why) = (false, false, null); changed = true; }
            if (!r.Want || _store.People.TrueForAll(p => p.Id != r.Person) || r.Device is { } d && _store.Device(d) is null) { _all.Rows.Remove(r); changed = true; }
        }
        if (_all.Denied.RemoveAll(d => _store.People.TrueForAll(p => p.Id != d.Split(' ')[1])) > 0) changed = true;
        if (changed) Save();
        return changed;
    }

    /// <summary>What is still to be done, whoever can do it. Something is taken before it is given to somebody else with the same account.</summary>
    private IEnumerable<(Row Row, bool Give)> Open()
    {
        var now = _now();
        foreach (var r in _all.Rows.Where(r => r.Next <= now && r.Until <= now))
            if (Should(r)) { if (!r.Done && (r.Kind == Connects.Plex ? !_all.Rows.Exists(o => Same(o, r) && o.Given && !Should(o)) : _here(r.Device!))) yield return (r, true); }
            else if (r.Given) yield return (r, false);
    }

    /// <summary>Something can be done by now that couldn't before, such as what has to be tried again. Asked for every few seconds.</summary>
    public bool Due()
    {
        lock (_gate)
        {
            var (changed, open) = (Settle(), Open().Count());
            var more = open > _open;
            _open = open;
            return changed || more;
        }
    }
    private int _open;

    // ---- For whoever gets it ----

    public ConnectState For(string device)
    {
        lock (_gate)
        {
            if (_store.User(device) is not { } me) return new([], 0);
            Settle();
            List<ConnectLine> mine = [];
            if (!me.Owner && May(me.Id, Connects.Plex)) mine.Add(new(Connects.Plex, Is(Wanted(me.Id, Connects.Plex, null))) { Name = _all.Plex!.Name, Key = _all.Plex.Key, From = _all.Plex.From, Why = Wanted(me.Id, Connects.Plex, null)?.Why });
            foreach (var o in _all.Offers.Where(o => May(me.Id, o.Kind))) mine.Add(new(o.Kind, Is(Wanted(me.Id, o.Kind, device))) { Name = o.Share.Name, Ask = o.Share.Ask, Why = Wanted(me.Id, o.Kind, device)?.Why });
            return new(mine, me.Owner ? Open().Count() : 0);
        }
    }

    private Row? Wanted(string person, string kind, string? device) => _all.Rows.Find(r => r.Want && r.Kind == kind && r.Person == person && r.Device == device);
    private static string Is(Row? r) => r switch { null => Connects.Offered, { Pass: not null } => Connects.Pass, { Done: true } => Connects.Given, { Why: not null } => Connects.Failed, _ => Connects.Waits };

    public (int Status, string Why)? Ask(string device, string kind, string? account, string? seal = null)
    {
        lock (_gate)
        {
            if (_store.User(device) is not { } me || !May(me.Id, kind) || kind == Connects.Plex && me.Owner) return (403, "The owner of this server doesn't share this with you.");
            var on = kind == Connects.Plex ? null : device;
            var row = Wanted(me.Id, kind, on);
            if (row is not null && kind == Connects.Plex && !string.Equals(row.Account, account, StringComparison.OrdinalIgnoreCase)) { row.Want = false; row = null; } // They have another account now.
            if (row is null)
            {
                // One that is about to be taken back is the same one again.
                row = _all.Rows.Find(r => r.Kind == kind && r.Person == me.Id && r.Device == on && string.Equals(r.Account, account, StringComparison.OrdinalIgnoreCase));
                if (row is null) _all.Rows.Add(row = new() { Kind = kind, Person = me.Id, Account = account, Device = on });
                row.Want = true;
            }
            // A VibeCast that asks a plugin again has lost what it had, or the key to it.
            if (kind != Connects.Plex) (row.Seal, row.Pass, row.Done, row.Again) = (seal, null, false, true);
            (row.Name, row.Why, row.Next) = (me.Name, null, 0);
            Save();
            return null;
        }
    }

    public void GiveUp(string device, string kind)
    {
        lock (_gate)
        {
            if (_store.User(device) is not { } me) return;
            foreach (var r in _all.Rows.Where(r => r.Kind == kind && r.Person == me.Id && (kind == Connects.Plex || r.Device == device))) r.Want = false;
            Save();
        }
    }

    public SealedPass? Take(string device, string kind)
    {
        lock (_gate)
        {
            if (_store.User(device) is not { } me || Wanted(me.Id, kind, device) is not { Pass: { } pass } row || !Should(row) || _now() > row.PassUntil) return null;
            row.Pass = null;
            return pass;
        }
    }

    // ---- For the owner ----

    public ConnectAdmin Admin()
    {
        lock (_gate)
        {
            Settle();
            var names = _store.People.ToDictionary(p => p.Id, p => p.Name);
            var people = _all.Rows.GroupBy(r => (r.Kind, r.Person)).Select(g =>
            {
                var r = g.OrderByDescending(r => r.Want).ThenByDescending(r => r.Done).First();
                return new ConnectPerson(g.Key.Kind, g.Key.Person, names.GetValueOrDefault(g.Key.Person) ?? r.Name, r.Account, Should(r) ? r.Pass is null ? Is(r) : Connects.Waits : r.Given ? Connects.Leaving : Connects.Offered,
                    _all.Denied.Contains($"{g.Key.Kind} {g.Key.Person}"), r.Before, r.Why);
            }).ToList();
            foreach (var d in _all.Denied.Select(d => d.Split(' ')).Where(d => !people.Exists(p => p.Kind == d[0] && p.Person == d[1]) && names.ContainsKey(d[1])))
                people.Add(new(d[0], d[1], names[d[1]], null, Connects.Offered, true, false, null));
            return new(_all.Plex, [.. _all.Offers], people);
        }
    }

    public (int Status, string Why)? Share(PlexOffer o)
    {
        lock (_gate)
        {
            if (!PartyNeed.IsServer(o.Key) || ServerText.Clean(o.Name, 100) is not { } name || o.Libraries is not { Count: <= 200 } all) return (400, "That Plex server can't be shared.");
            if (o.On && all.Count == 0) return (400, "Choose at least one library to share.");
            var before = _all.Plex;
            _all.Plex = o with { Name = name, From = ServerText.Clean(o.From, 100), Libraries = [.. all.Distinct().Order()] };
            // What was given from here follows. What somebody had before stays as it is.
            if (before is not null && !before.Libraries.SequenceEqual(_all.Plex.Libraries)) foreach (var r in _all.Rows.Where(r => r is { Kind: Connects.Plex, Given: true })) (r.Done, r.Next, r.Again) = (false, 0, true);
            // On another server it has to be looked at anew.
            if (before?.Key != o.Key) foreach (var r in _all.Rows.Where(r => r.Before)) (r.Done, r.Before, r.Next) = (false, false, 0);
            Save();
            return null;
        }
    }
    public (int Status, string Why)? Share(string kind, AccessShare said)
    {
        lock (_gate)
        {
            if (!Connects.OfPlugin(kind) || ServerText.Clean(said.Name, 40) is not { } name) return (400, "That can't be shared.");
            // What is off and was never used makes room. With the others, what was given still has to be taken back.
            if (_all.Offers.Count >= Connects.MostOffers) _all.Offers.RemoveAll(o => !o.Share.On && o.Kind != kind && !_all.Rows.Exists(r => r.Kind == o.Kind));
            var at = _all.Offers.FindIndex(o => o.Kind == kind);
            if (at < 0 && _all.Offers.Count >= Connects.MostOffers) return (409, "Too much is shared already.");
            var now = new AccessOn(kind, new(said.On, name, ServerText.Clean(said.Help, 240), ServerText.Clean(said.Ask, 240)));
            if (at < 0) _all.Offers.Add(now); else _all.Offers[at] = now;
            Offered = Of(_all.Offers);
            Save();
            return null;
        }
    }

    public (int Status, string Why)? Let(string person, string kind, bool on)
    {
        lock (_gate)
        {
            if (kind != Connects.Plex && !_all.Offers.Exists(o => o.Kind == kind) || _store.People.TrueForAll(p => p.Id != person)) return (404, "That person is no longer on the server.");
            var mark = $"{kind} {person}";
            _all.Denied.Remove(mark);
            if (!on) _all.Denied.Add(mark);
            foreach (var r in _all.Rows.Where(r => r.Kind == kind && r.Person == person)) r.Next = 0;
            Save();
            return null;
        }
    }

    /// <summary>What this VibeCast of the owner can do now. Nobody else gets the same for a while.</summary>
    public List<ConnectJob> Work(string device, WorkAsk can)
    {
        lock (_gate)
        {
            Settle();
            List<ConnectJob> jobs = [];
            foreach (var (r, give) in Open().ToList())
            {
                var key = give ? _all.Plex?.Key : r.Key;
                if (r.Kind == Connects.Plex ? can.Plex?.Contains(key ?? "") != true : can.Plugins?.Contains(r.Kind) != true) continue;
                (r.By, r.Until, r.Giving, r.Again) = (device, _now() + LeaseMs, give, false);
                var plex = r.Kind == Connects.Plex;
                jobs.Add(new(r.Id, r.Kind, give, r.Person, r.Name, r.Account, r.Device, plex ? key : null, plex && give ? _all.Plex!.Libraries : null, r.Given || _all.Rows.Exists(o => Same(o, r) && o.Given)) { Seal = give ? r.Seal : null });
            }
            return jobs;
        }
    }

    /// <summary>Gives whether it is still wanted like that.</summary>
    public bool Worked(string device, string id, ConnectDone how)
    {
        lock (_gate)
        {
            if (_all.Rows.Find(r => r.Id == id) is not { } r || r.By != device) return false;
            var still = Should(r) == r.Giving;
            switch (how.Is)
            {
                case ConnectDone.Making:
                    if (!still || !r.Giving) return false;
                    (r.Given, r.Key, r.Until) = (true, r.Kind == Connects.Plex ? _all.Plex!.Key : null, _now() + LeaseMs);
                    Save();
                    return true;
                case ConnectDone.Before when r is { Giving: true, Given: false }: (r.Before, r.Done, r.Why) = (true, true, null); break;
                case ConnectDone.Done when r.Giving:
                    if (r.Kind != Connects.Plex && how.Pass is not { Key.Length: <= Seals.MostKey, Data.Length: <= Seals.MostData }) return false;
                    (r.Given, r.Done, r.Why, r.Pass, r.PassUntil) = (true, !r.Again, null, r.Kind != Connects.Plex && still && !r.Again ? how.Pass : null, _now() + PassMs);
                    break;
                case ConnectDone.Done: (r.Given, r.Done, r.Why) = (false, false, null); break;
                default:
                    (r.Why, r.Next) = (ServerText.Clean(how.Why, 200) ?? "It didn't work.", _now() + AgainMs);
                    if (how.Nothing && r.Giving) r.Given = false;
                    break;
            }
            (r.By, r.Until) = (null, 0);
            Settle();
            Save();
            return still;
        }
    }
}
