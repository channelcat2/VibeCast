using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>Everybody on the server and every VibeCast that was let in, in one file. Each change is written before it is answered.</summary>
internal sealed class Store
{
    public sealed record PersonRow(string Id, string Name, string Face, int Colour, bool Owner);
    /// <summary>Only the hash of the token is kept, so the file lets nobody in.</summary>
    public sealed record DeviceRow(string Id, string Name, string Token, string? Person);
    private sealed class File_
    {
        public string Id { get; set; } = NewId();
        public List<PersonRow> People { get; set; } = [];
        public List<DeviceRow> Devices { get; set; } = [];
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
        Save();
    }

    public string Id => _all.Id;
    public bool Claimed { get { lock (Gate) return _all.Devices.Count > 0 || _all.People.Count > 0; } }
    public List<PersonRow> People { get { lock (Gate) return [.. _all.People]; } }

    public static string NewId() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public DeviceRow? Of(string token) { var h = Hash(token); lock (Gate) return _all.Devices.FirstOrDefault(d => ServerCode.Same(d.Token, h)); }
    public DeviceRow? Device(string id) { lock (Gate) return _all.Devices.FirstOrDefault(d => d.Id == id); }

    /// <summary>Lets a VibeCast in, and gives its token. Null when it is meant to be the first and is not.</summary>
    public string? Admit(string name, bool first)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        lock (Gate)
        {
            if (first && (_all.Devices.Count > 0 || _all.People.Count > 0)) return null;
            if (_all.Devices.Count >= MostDevices) _all.Devices.RemoveAt(0);
            _all.Devices.Add(new(NewId(), name, Hash(token), null));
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
            if (at < 0 || person is not null && _all.People.All(p => p.Id != person)) return false;
            _all.Devices[at] = _all.Devices[at] with { Person = person };
            Save();
            return true;
        }
    }

    /// <summary>The first person is the owner.</summary>
    public PersonRow? Add(Profile who)
    {
        lock (Gate)
        {
            if (_all.People.Count >= MostPeople) return null;
            var p = new PersonRow(NewId(), who.Name, who.Face, who.Colour, _all.People.All(o => !o.Owner));
            _all.People.Add(p);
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
            _all.People[at] = _all.People[at] with { Name = who.Name, Face = who.Face, Colour = who.Colour };
            Save();
            return true;
        }
    }

    /// <summary>Removes a person and lets their VibeCasts in no more. Gives the ids of those.</summary>
    public List<string> Remove(string id)
    {
        lock (Gate)
        {
            _all.People.RemoveAll(p => p.Id == id);
            var gone = _all.Devices.Where(d => d.Person == id).Select(d => d.Id).ToList();
            _all.Devices.RemoveAll(d => d.Person == id);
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
