using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>Everybody on the server and every VibeCast that was let in, in one file. Each change is written before it is answered.</summary>
internal sealed class Store
{
    public sealed record PersonRow(string Id, string Name, string Face, int Colour, bool Owner, Level Level = Level.None, string? Avatar = null);
    /// <summary>Only the hash of the token is kept, so the file lets nobody in.</summary>
    public sealed record DeviceRow(string Id, string Name, string Token, string? Person)
    {
        /// <summary>The people who use it. It can be nobody else, or everybody could be the owner.</summary>
        public List<string> Mine { get; init; } = Person is null ? [] : [Person];
        /// <summary>What the first person on it gets, from its invitation.</summary>
        public Level Level { get; init; } = Level.Member;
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
        Save();
    }

    public (string? Title, bool MembersInvite, bool MembersAddGames) Options { get { lock (Gate) return (_all.Title, _all.MembersInvite, _all.MembersAddGames); } }
    public void Set(ServerOptions o) { lock (Gate) { (_all.Title, _all.MembersInvite, _all.MembersAddGames) = (o.Title, o.MembersInvite, o.MembersAddGames); Save(); } }

    public PersonRow? Owner => People.Find(p => p.Owner);
    public List<DeviceRow> Devices { get { lock (Gate) return [.. _all.Devices]; } }
    /// <summary>Whoever uses this VibeCast right now.</summary>
    public PersonRow? User(string device) { lock (Gate) return _all.Devices.Find(d => d.Id == device)?.Person is { } id ? _all.People.Find(p => p.Id == id) : null; }

    public Rights May(string device)
    {
        lock (Gate)
        {
            var (level, row) = (User(device)?.Level ?? Level.None, _all.Devices.Find(d => d.Id == device));
            var (member, admin) = (level >= Level.Member, level >= Level.Admin);
            // A guest is one person, so that somebody who was let in as one can't bring others along.
            return new(admin || member && _all.MembersInvite, admin || member && _all.MembersAddGames, member, member, admin, row is { Mine.Count: 0 } || row is not null && Highest(row) >= Level.Member);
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
    public string? Admit(string name, Level level = Level.Member, string? person = null)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        lock (Gate)
        {
            if (person is not null && _all.People.All(p => p.Id != person)) return null;
            if (_all.Devices.Count >= MostDevices && !_all.Devices.Remove(_all.Devices.Find(d => Highest(d) < Level.Admin)!)) return null;
            _all.Devices.Add(new(NewId(), name, Hash(token), person) { Level = level });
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
            var p = new PersonRow(NewId(), who.Name, who.Face, who.Colour, level == Level.Owner, level, who.Avatar);
            _all.People.Add(p);
            _all.Devices[at] = d with { Person = p.Id, Mine = [.. d.Mine, p.Id] };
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
            var gone = _all.Devices.Where(d => d.Mine is [var only] && only == id).Select(d => d.Id).ToList();
            _all.Devices.RemoveAll(d => gone.Contains(d.Id));
            _all.Devices = [.. _all.Devices.Select(d => d.Mine.Contains(id) ? d with { Mine = [.. d.Mine.Where(m => m != id)], Person = d.Person == id ? null : d.Person } : d)];
            Save();
            return gone;
        }
    }

    private void Save() => WriteWhole(_path, JsonSerializer.SerializeToUtf8Bytes(_all));

    /// <summary>The old file stays until the new one is complete.</summary>
    public static void WriteWhole(string path, byte[] bytes)
    {
        var next = path + ".new";
        using (var f = File.Create(next)) { f.Write(bytes); f.Flush(true); }
        File.Move(next, path, true);
    }
}
