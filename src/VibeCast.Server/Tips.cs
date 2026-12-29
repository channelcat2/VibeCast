using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>What people recommend to each other, until whoever it is for takes it away.</summary>
internal sealed class Tips
{
    private sealed record Row(string To, Recommendation What);
    private readonly Lock _gate = new();
    private readonly string _file;
    private readonly List<Row> _all;

    public Tips(string data)
    {
        _file = Path.Combine(data, "recommendations.json");
        try { _all = File.Exists(_file) ? JsonSerializer.Deserialize<List<Row>>(File.ReadAllBytes(_file)) ?? [] : []; }
        catch (JsonException) { File.Move(_file, _file + ".bad", true); _all = []; }
    }

    private void Save() => Store.WriteWhole(_file, JsonSerializer.SerializeToUtf8Bytes(_all));

    /// <summary>The same title of the same person again takes the place of the one before, so nobody can be flooded with it.</summary>
    public Recommendation Add(string from, string to, PartyItem item, string? note)
    {
        lock (_gate)
        {
            var it = new Recommendation(Store.NewId(), from, item, note, Parties.Clock);
            _all.RemoveAll(r => r.To == to && r.What.From == from && r.What.Item.App == item.App && r.What.Item.Key == item.Key);
            _all.Add(new(to, it));
            // Whoever sent the most makes room, so that nobody can push out what others recommended.
            while (_all.Where(r => r.To == to).ToList() is { Count: > Recommendation.Most } all) _all.Remove(all.GroupBy(r => r.What.From).MaxBy(g => g.Count())!.First());
            Save();
            return it;
        }
    }

    public List<Recommendation> For(string person) { lock (_gate) return [.. _all.Where(r => r.To == person).Select(r => r.What).Reverse()]; }
    public int Count(string person) { lock (_gate) return _all.Count(r => r.To == person); }
    public void Drop(string person, string id) => Drop(r => r.To == person && r.What.Id == id);
    /// <summary>One wants nothing more from the other.</summary>
    public void Part(string person, string from) => Drop(r => r.To == person && r.What.From == from);
    public void Forget(string person) => Drop(r => r.To == person || r.What.From == person);
    private void Drop(Predicate<Row> which) { lock (_gate) if (_all.RemoveAll(which) > 0) Save(); }
}
