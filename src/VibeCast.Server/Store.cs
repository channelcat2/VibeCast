using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>Everybody on the server and every VibeCast that was let in, in one file. Each change is written before it is answered.</summary>
internal sealed partial class Store
{
    public sealed record PersonRow(string Id, string Name, string Face, int Colour, bool Owner, Level Level = Level.None, string? Avatar = null)
    {
        /// <summary>Those an admin put them in, beside the one of their role.</summary>
        public List<string> Groups { get; init; } = [];
        public List<AccountRow> Accounts { get; init; } = [];
        /// <summary>Null until they decide something.</summary>
        public SocialPrefs? Social { get; init; }
        /// <summary>Both have each other in here.</summary>
        public List<string> Friends { get; init; } = [];
        /// <summary>Those who would like to be friends.</summary>
        public List<string> Wishes { get; init; } = [];
        public List<string> Blocked { get; init; } = [];
    }
    /// <summary>An account somebody signed in with. The key only tells whether it is the same one: neither who it is nor whether another server knows it.</summary>
    public sealed record AccountRow(string Service, string Key, long Since)
    {
        /// <summary>A phone connected it. Anybody who sees the screen can scan its code, so this could be the account of somebody else.</summary>
        public bool Phone { get; init; }
    }
    /// <summary>What an admin decided about a group. All else is as the permission itself says.</summary>
    public sealed record GroupRow(string Id, string Name) { public Dictionary<string, bool> May { get; init; } = []; }
    public sealed record AddedRow(string Plugin, ServerPermission Permission, List<string> Covers);
    /// <summary>Only the hash of the token is kept, so the file lets nobody in.</summary>
    public sealed record DeviceRow(string Id, string Name, string Token, string? Person)
    {
        /// <summary>The people who use it. It can be nobody else, or everybody could be the owner.</summary>
        public List<string> Mine { get; init; } = Person is null ? [] : [Person];
        /// <summary>What the first person on it gets, from its invitation.</summary>
        public Level Level { get; init; } = Level.Member;
        /// <summary>The same for groups.</summary>
        public List<string> Groups { get; init; } = [];
        /// <summary>Signed in with before there was a profile. The first one on it gets it.</summary>
        public AccountRow? Account { get; init; }
    }
    private sealed class File_
    {
        public string Id { get; set; } = NewId();
        public List<PersonRow> People { get; set; } = [];
        public List<DeviceRow> Devices { get; set; } = [];
        /// <summary>Null until an admin gives it another name than it was started with.</summary>
        public string? Title { get; set; }
        public bool MembersInvite { get; set; }
        /// <summary>Null until the owner decides, then it counts more than what the server was started with.</summary>
        public bool? Remote { get; set; }
        public bool MembersAddGames { get; set; } = true;
        /// <summary>Null in a file from before there were groups. The two of the roles always come first.</summary>
        public List<GroupRow>? Groups { get; set; }
        /// <summary>The permissions that plugins added.</summary>
        public List<AddedRow> Added { get; set; } = [];
        public bool PartyGuests { get; set; } = true;
        public bool LoginRequired { get; set; }
        public List<string> LoginsOff { get; set; } = [];
    }

    public const int MostPeople = 50, MostDevices = 200;
    private readonly string _path;
    private readonly File_ _all;
    public readonly Lock Gate = new();

    public Store(string folder)
    {
        _path = Path.Combine(folder, "server.json");
        // A file that can't be read stops the server. Beginning anew would let in the next one who asks as the owner.
        _all = File.Exists(_path) ? JsonSerializer.Deserialize<File_>(File.ReadAllBytes(_path)) ?? throw new InvalidDataException($"{_path} is empty") : new();
        // From before there were levels.
        for (var i = 0; i < _all.People.Count; i++)
            if (_all.People[i] is { Level: Level.None } p) _all.People[i] = p with { Level = p.Owner ? Level.Owner : Level.Member };
        // From before there were groups: what members could do then, they still can.
        if (_all.Groups is null)
        {
            _all.Groups = [new(Permissions.Guests, "Guests"), new(Permissions.Members, "Members")];
            Mind(Members, Permissions.Invite, _all.MembersInvite);
            Mind(Members, Permissions.AddGames, _all.MembersAddGames);
        }
        Save();
    }

    public (string? Title, bool MembersInvite, bool MembersAddGames) Options { get { lock (Gate) return (_all.Title, May(Members, Known(Permissions.Invite)!), May(Members, Known(Permissions.AddGames)!)); } }
    public void Set(ServerOptions o) { lock (Gate) { _all.Title = o.Title; Mind(Members, Permissions.Invite, o.MembersInvite); Mind(Members, Permissions.AddGames, o.MembersAddGames); Save(); } }

    public PersonRow? Owner => People.Find(p => p.Owner);
    public List<DeviceRow> Devices { get { lock (Gate) return [.. _all.Devices]; } }
    /// <summary>Whoever uses this VibeCast right now.</summary>
    public PersonRow? User(string device) { lock (Gate) return _all.Devices.Find(d => d.Id == device)?.Person is { } id ? _all.People.Find(p => p.Id == id) : null; }

    public Rights May(string device)
    {
        lock (Gate)
        {
            var row = _all.Devices.Find(d => d.Id == device);
            var all = Granted(device);
            // A guest is one person, so that somebody who was let in as one can't bring others along.
            return new(all.Contains(Permissions.Invite), all.Contains(Permissions.AddGames), all.Contains(Permissions.ShareSaves), all.Contains(Permissions.Party),
                User(device)?.Level >= Level.Admin, row is { Mine.Count: 0 } || row is not null && Highest(row) >= Level.Member) { All = [.. all], Known = [.. _all.Added.Select(a => a.Permission.Id)] };
        }
    }

    // ---- Groups and permissions ----

    private GroupRow Members => _all.Groups!.First(g => g.Id == Permissions.Members);
    private IEnumerable<ServerPermission> Every => Permissions.Own.Concat(_all.Added.Select(a => a.Permission)).Concat(Offered());
    private ServerPermission? Known(string id) => Every.FirstOrDefault(p => p.Id == id);
    /// <summary>One for each plugin that the server offers itself.</summary>
    public Func<IEnumerable<ServerPermission>> Offered { private get; set; } = () => [];

    private static bool May(GroupRow g, ServerPermission p) => g.May.TryGetValue(p.Id, out var on) ? on : g.Id switch { Permissions.Guests => p.Guests, Permissions.Members => p.Members, _ => false };
    /// <summary>Only what is different from how it would be anyway is kept.</summary>
    private static void Mind(GroupRow g, string id, bool on, ServerPermission? p = null)
    {
        g.May.Remove(id);
        if (May(g, p ?? Permissions.Own.First(o => o.Id == id)) != on) g.May[id] = on;
    }

    /// <summary>What whoever uses this VibeCast may do. Before somebody says who they are, it is what they will be.</summary>
    private HashSet<string> Granted(string device)
    {
        if (_all.Devices.Find(d => d.Id == device) is not { } row) return [];
        var who = User(device);
        var level = who?.Level ?? (row.Mine.Count > 0 ? Highest(row) : _all.People.Count == 0 ? Level.Owner : row.Level);
        if (who is not null) return Granted(who);
        if (level >= Level.Admin) return [Permissions.Use];
        var all = Granted(level, row.Groups);
        // Nobody starts anything as nobody.
        all.ExceptWith([Permissions.Invite, Permissions.AddGames, Permissions.ShareSaves, Permissions.Party, Permissions.PartyGuests, Permissions.Messages, Permissions.Friends, Permissions.Activity]);
        return all;
    }
    private HashSet<string> Granted(PersonRow who) => Granted(who.Level, who.Groups);
    private HashSet<string> Granted(Level level, List<string> more)
    {
        if (level >= Level.Admin) return [.. Every.Select(p => p.Id)];
        List<string> of = [level == Level.Guest ? Permissions.Guests : Permissions.Members, .. more];
        var groups = _all.Groups!.Where(g => of.Contains(g.Id)).ToList();
        return Every.Where(p => groups.Exists(g => May(g, p))).Select(p => p.Id).ToHashSet();
    }

    /// <summary>Whether whoever uses this VibeCast has this permission.</summary>
    public bool Has(string device, string permission) { lock (Gate) return Granted(device).Contains(permission); }

    /// <summary>
    /// Whoever uses this VibeCast, when they may have a plugin that is not for everybody, and whether their group has it. What the plugin itself adds to the groups
    /// doesn't count, as every admin can change that. Null for guests, who never get it, and for somebody without a profile.
    /// </summary>
    public (string Person, bool Has)? ForRestricted(string device, string plugin)
    {
        lock (Gate) return User(device) is { Level: >= Level.Member } who ? (who.Id, Granted(who).Contains(Permissions.Offered(plugin))) : null;
    }

    /// <summary>A part of the server is closed to them because of what a plugin added. Gives the name of the permission that lacks.</summary>
    public string? Lacks(string device, string area)
    {
        lock (Gate)
        {
            if (!_all.Added.Exists(a => a.Covers.Contains(area))) return null;
            var all = Granted(device);
            return _all.Added.Find(a => a.Covers.Contains(area) && !all.Contains(a.Permission.Id))?.Permission.Name;
        }
    }

    public const string NoUse = "Your group can't use this server right now. Ask an admin.", NoLogin = "This server needs you to sign in first. Open Settings > VibeCast > Server.";
    /// <summary>Why whoever uses this VibeCast can do nothing here right now, or null. Never the owner, so that nobody can lock everybody out.</summary>
    public string? Closed(string device)
    {
        lock (Gate)
        {
            if (_all.People.Count == 0 || User(device) is { Owner: true }) return null;
            return !Granted(device).Contains(Permissions.Use) ? NoUse : Needs(device) ? NoLogin : null;
        }
    }
    private bool Needs(string device) => _all.LoginRequired && (User(device) is { } who ? !who.Owner && who.Accounts.Count == 0 : _all.Devices.Find(d => d.Id == device)?.Account is null);

    public bool PartyGuests { get { lock (Gate) return _all.PartyGuests; } set { lock (Gate) { _all.PartyGuests = value; Save(); } } }

    public (List<ServerGroup> Groups, List<ServerPermission> Permissions) Groups()
    {
        lock (Gate)
        {
            var every = Every.ToList();
            return ([.. _all.Groups!.Select(g => new ServerGroup(g.Id, g.Name, [.. every.Where(p => May(g, p)).Select(p => p.Id)]) { Fixed = Fixed(g.Id), Changed = g.May.Count > 0 })], every);
        }
    }
    private static bool Fixed(string id) => id is Permissions.Guests or Permissions.Members;

    private const string OwnersOnly = "Only the server owner can change this.";

    /// <summary>These say what is wrong, or give null when it is done.</summary>
    /// <param name="owner">The owner of the server asks for it.</param>
    public (int Status, string Why)? Allow(string group, string permission, bool on, bool owner)
    {
        lock (Gate)
        {
            if (_all.Groups!.Find(g => g.Id == group) is not { } g) return (404, NoGroup);
            if (Permissions.OwnersOnly(permission) && !owner) return (403, OwnersOnly);
            if (Known(permission) is not { } p) return (404, "The server no longer knows this permission.");
            if (p.Owners && !owner) return (403, OwnersOnly);
            Mind(g, permission, on, p);
            Save();
            return null;
        }
    }
    private const string NoGroup = "This group no longer exists.";
    /// <param name="owner">Anybody else leaves alone what only the owner decides.</param>
    public (int Status, string Why)? Reset(string group, bool owner)
    {
        lock (Gate)
        {
            if (_all.Groups!.Find(g => g.Id == group) is not { } g) return (404, NoGroup);
            foreach (var id in g.May.Keys.Where(k => owner || !(Permissions.OwnersOnly(k) || Known(k) is { Owners: true })).ToList()) g.May.Remove(id);
            Save();
            return null;
        }
    }
    public (int Status, string Why)? Name(string? group, string? name)
    {
        lock (Gate)
        {
            if (ServerText.Clean(name, Permissions.NameLength) is not { } good) return (400, "That name can't be used.");
            if (_all.Groups!.Exists(g => g.Id != group && string.Equals(g.Name, good, StringComparison.OrdinalIgnoreCase)) || good.ToLowerInvariant() is "admins" or "owner") return (409, "There is already a group with that name.");
            var at = _all.Groups.FindIndex(g => g.Id == group);
            if (group is null)
            {
                if (_all.Groups.Count >= Permissions.MostGroups) return (409, "There are too many groups. Delete one first.");
                _all.Groups.Add(new(NewId(), good));
            }
            else if (at < 0) return (404, NoGroup);
            else if (Fixed(group)) return (403, "This group can't be renamed.");
            else _all.Groups[at] = _all.Groups[at] with { Name = good };
            Save();
            return null;
        }
    }
    public (int Status, string Why)? Delete(string group)
    {
        lock (Gate)
        {
            if (Fixed(group)) return (403, "This group can't be deleted.");
            _all.Groups!.RemoveAll(g => g.Id == group);
            _all.People = [.. _all.People.Select(p => p.Groups.Contains(group) ? p with { Groups = [.. p.Groups.Where(g => g != group)] } : p)];
            _all.Devices = [.. _all.Devices.Select(d => d.Groups.Contains(group) ? d with { Groups = [.. d.Groups.Where(g => g != group)] } : d)];
            Save();
            return null;
        }
    }
    /// <summary>Those of them that somebody can be put in.</summary>
    public List<string> Custom(List<string>? groups) { lock (Gate) return [.. (groups ?? []).Distinct().Where(i => !Fixed(i) && _all.Groups!.Exists(g => g.Id == i))]; }
    public void Put(string person, List<string>? groups)
    {
        lock (Gate)
        {
            var at = _all.People.FindIndex(p => p.Id == person);
            if (at < 0) return;
            _all.People[at] = _all.People[at] with { Groups = Custom(groups) };
            Save();
        }
    }

    /// <summary>What a plugin adds takes the place of what it added before. What admins decided about those that stay is kept.</summary>
    public (int Status, string Why)? Add(string plugin, PluginPermissions? said)
    {
        lock (Gate)
        {
            if (Permissions.Read(plugin, said) is not { } all) return (400, "The permissions of this plugin aren't valid.");
            if (all.Count > 0 && _all.Added.Select(a => a.Plugin).Append(plugin).Distinct().Count() > Permissions.MostPlugins) return (409, "There are too many plugins with permissions.");
            _all.Added.RemoveAll(a => a.Plugin == plugin);
            _all.Added.AddRange(all.Select(a => new AddedRow(plugin, a.Permission, a.Covers)));
            Save();
            return null;
        }
    }

    // ---- Accounts that people signed in with ----

    public bool LoginRequired { get { lock (Gate) return _all.LoginRequired; } }
    public List<string> LoginsOff { get { lock (Gate) return [.. _all.LoginsOff]; } }
    /// <summary>The services one can sign in with here.</summary>
    public List<string> Logins { get { lock (Gate) return [.. Core.Logins.All.Where(s => s.App.Length > 0 && !_all.LoginsOff.Contains(s.Id)).Select(s => s.Id)]; } }

    public (int Status, string Why)? Set(string device, LoginRules rules)
    {
        lock (Gate)
        {
            var off = rules.Off is { } o ? [.. Core.Logins.All.Select(s => s.Id).Where(o.Contains)] : _all.LoginsOff;
            var required = rules.Required ?? _all.LoginRequired;
            if (required && !Core.Logins.All.Any(s => s.App.Length > 0 && !off.Contains(s.Id))) return (409, "Leave at least one service on while signing in is required.");
            // Whoever turns it on must not be the first to be locked out.
            if (required && !_all.LoginRequired && User(device) is not { Accounts.Count: > 0 }) return (409, "Sign in with your own account first, so you know that it works.");
            (_all.LoginRequired, _all.LoginsOff) = (required, off);
            Save();
            return null;
        }
    }

    public ServerLogin LoginOf(string device)
    {
        lock (Gate)
        {
            var mine = User(device)?.Accounts ?? (_all.Devices.Find(d => d.Id == device)?.Account is { } a ? [a] : []);
            return new(_all.LoginRequired, Logins, [.. mine.Select(m => new LoginAccount(m.Service, m.Since))], _all.People.Count > 0 && Needs(device));
        }
    }

    /// <summary>
    /// Whoever uses this VibeCast has shown that an account is theirs. When it belongs to somebody on the server, this VibeCast is theirs from now on.
    /// Else it is connected to the profile in use, or waits for the first one.
    /// </summary>
    /// <param name="phone">
    /// It came from a phone. A stranger could have been talked into that, or could have scanned the code first with an account of their own. So neither
    /// an account that comes from a phone now, nor one that a phone connected, opens the profile of an admin on another device.
    /// </param>
    public (int Status, string Why)? SignedIn(string device, string service, string key, bool phone)
    {
        lock (Gate)
        {
            var at = _all.Devices.FindIndex(d => d.Id == device);
            if (at < 0) return (404, "This VibeCast is not connected to the server.");
            var d = _all.Devices[at];
            var row = new AccountRow(service, key, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) { Phone = phone };
            if (_all.People.Find(p => p.Accounts.Exists(a => ServerCode.Same(a.Key, key))) is { } known)
            {
                var kept = known.Accounts.Find(a => ServerCode.Same(a.Key, key))!;
                if (known.Level >= Level.Admin && !d.Mine.Contains(known.Id))
                {
                    if (phone) return (403, "This account belongs to an admin. To connect it here, sign in with the browser on this PC, or use Invite people > Your other device.");
                    if (kept.Phone) return (403, "This account belongs to an admin, who connected it with a phone. Sign in with the browser on a PC where you already use that profile first, or use Invite people > Your other device.");
                }
                // Now it is shown in the browser of a VibeCast that is theirs.
                if (kept.Phone && !phone && d.Mine.Contains(known.Id)) Put(known with { Accounts = [.. known.Accounts.Select(a => a == kept ? a with { Phone = false } : a)] });
                _all.Devices[at] = d with { Person = known.Id, Mine = d.Mine.Contains(known.Id) ? d.Mine : [.. d.Mine, known.Id], Account = null };
            }
            else if (_all.People.FindIndex(p => p.Id == d.Person) is >= 0 and var me)
                _all.People[me] = _all.People[me] with { Accounts = [.. _all.People[me].Accounts.Where(a => a.Service != service), row] };
            else _all.Devices[at] = d with { Account = row };
            Save();
            return null;
        }
    }

    public (int Status, string Why)? SignOut(string device, string service)
    {
        lock (Gate)
        {
            if (User(device) is not { } me) return (403, "Choose a profile first.");
            List<AccountRow> left = [.. me.Accounts.Where(a => a.Service != service)];
            if (left.Count == 0 && me.Accounts.Count > 0 && _all.LoginRequired && !me.Owner) return (409, "This server needs you to be signed in. Connect another account first.");
            _all.People[_all.People.FindIndex(p => p.Id == me.Id)] = me with { Accounts = left };
            Save();
            return null;
        }
    }

    private Level Highest(DeviceRow d) => _all.People.Where(p => d.Mine.Contains(p.Id)).Select(p => p.Level).DefaultIfEmpty(Level.None).Max();

    public string Id => _all.Id;
    /// <summary>The first person owns it, and can't be removed.</summary>
    public bool Owned { get { lock (Gate) return _all.People.Count > 0; } }
    /// <summary>Whether it answers other houses, once the owner has said so.</summary>
    public bool? Remote { get { lock (Gate) return _all.Remote; } set { lock (Gate) { _all.Remote = value; Save(); } } }
    public List<PersonRow> People { get { lock (Gate) return [.. _all.People]; } }

    public static string NewId() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public DeviceRow? Of(string token) { var h = Hash(token); lock (Gate) return _all.Devices.FirstOrDefault(d => ServerCode.Same(d.Token, h)); }
    public DeviceRow? Device(string id) { lock (Gate) return _all.Devices.FirstOrDefault(d => d.Id == id); }

    /// <summary>Lets a VibeCast in, and gives its token. Null when there is no room, or the person is gone.</summary>
    /// <param name="person">Whose VibeCast it is, or null for somebody new, who gets the level.</param>
    public string? Admit(string name, Level level = Level.Member, string? person = null, List<string>? groups = null)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        lock (Gate)
        {
            if (person is not null && _all.People.All(p => p.Id != person)) return null;
            // Whoever has the most makes room, so that nobody can push out those of others with more and more of their own.
            if (_all.Devices.Count >= MostDevices && !_all.Devices.Remove(_all.Devices.Where(d => Highest(d) < Level.Admin).GroupBy(d => d.Mine.FirstOrDefault()).MaxBy(g => g.Count())?.First()!)) return null;
            _all.Devices.Add(new(NewId(), name, Hash(token), person) { Level = level, Groups = Custom(groups) });
            Save();
        }
        return token;
    }

    public void Forget(string device) { lock (Gate) { _all.Devices.RemoveAll(d => d.Id == device); Save(); } }

    public bool Use(string device, string? person)
    {
        lock (Gate)
        {
            var at = _all.Devices.FindIndex(d => d.Id == device);
            if (at < 0 || person is not null && !_all.Devices[at].Mine.Contains(person)) return false;
            _all.Devices[at] = _all.Devices[at] with { Person = person };
            Save();
            return true;
        }
    }

    /// <summary>Adds a person, who then uses this VibeCast. The first of all is the owner. Others after the first on the same VibeCast are members.</summary>
    public PersonRow? Add(string device, Profile who)
    {
        lock (Gate)
        {
            if (_all.People.Count >= MostPeople) return null;
            var at = _all.Devices.FindIndex(d => d.Id == device);
            if (at < 0) return null;
            var d = _all.Devices[at];
            var level = _all.People.Count == 0 ? Level.Owner : d.Mine.Count == 0 && d.Level is Level.Guest or Level.Admin ? d.Level : Level.Member;
            var p = new PersonRow(NewId(), who.Name, who.Face, who.Colour, level == Level.Owner, level, who.Avatar) { Groups = d.Mine.Count == 0 ? Custom(d.Groups) : [], Accounts = d.Account is { } a ? [a] : [] };
            _all.People.Add(p);
            _all.Devices[at] = d with { Person = p.Id, Mine = [.. d.Mine, p.Id], Account = null };
            Save();
            return p;
        }
    }

    public bool Change(string id, Profile who)
    {
        lock (Gate)
        {
            var at = _all.People.FindIndex(p => p.Id == id);
            if (at < 0) return false;
            _all.People[at] = _all.People[at] with { Name = who.Name, Face = who.Face, Colour = who.Colour, Avatar = who.Avatar ?? _all.People[at].Avatar };
            Save();
            return true;
        }
    }

    public void SetLevel(string id, Level level)
    {
        lock (Gate)
        {
            var at = _all.People.FindIndex(p => p.Id == id);
            if (at < 0) return;
            _all.People[at] = _all.People[at] with { Level = level };
            Save();
        }
    }

    /// <summary>Removes a person, and lets the VibeCasts that only they use in no more. Gives the ids of those.</summary>
    public List<string> Remove(string id)
    {
        lock (Gate)
        {
            _all.People.RemoveAll(p => p.Id == id);
            ForgetIn(id);
            var gone = _all.Devices.Where(d => d.Mine is [var only] && only == id).Select(d => d.Id).ToList();
            _all.Devices.RemoveAll(d => gone.Contains(d.Id));
            _all.Devices = [.. _all.Devices.Select(d => d.Mine.Contains(id) ? d with { Mine = [.. d.Mine.Where(m => m != id)], Person = d.Person == id ? null : d.Person } : d)];
            Save();
            return gone;
        }
    }

    private void Save()
    {
        // An older version of the server still finds what it knows.
        (_all.MembersInvite, _all.MembersAddGames) = (May(Members, Known(Permissions.Invite)!), May(Members, Known(Permissions.AddGames)!));
        Write();
    }
    private void Write() => WriteWhole(_path, JsonSerializer.SerializeToUtf8Bytes(_all));

    /// <summary>The old file stays until the new one is complete.</summary>
    public static void WriteWhole(string path, byte[] bytes)
    {
        var next = path + ".new";
        using (var f = File.Create(next)) { f.Write(bytes); f.Flush(true); }
        File.Move(next, path, true);
    }
}
