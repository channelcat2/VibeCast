using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// The saves of games: a set for everybody, and one for each person that follows them to any VibeCast. Whoever saves says which version they
/// had before. When somebody else saved meanwhile, it is refused and nothing is lost. The version before the last one is kept as a file.
/// </summary>
internal sealed class Saves(string data)
{
    private const long Most = 512 << 20, Spare = 2L << 30;
    private const int MostItems = 64;
    private sealed record Item(SharedSave Save, string? Before);
    private readonly string _folder = Path.Combine(data, "saves");
    private readonly SemaphoreSlim _one = new(1);

    private static bool Fine(string text, int most) => text.Length > 0 && text.Length <= most && text.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-') && text[0] is not ('.' or '-');

    /// <summary>Null when the names can't be those of a game.</summary>
    private string? Place(string owner, string game) => Fine(game, 40) ? Path.Combine(_folder, owner, game) : null;

    private static List<Item> Items(string place)
    {
        var file = Path.Combine(place, "index.json");
        return File.Exists(file) ? JsonSerializer.Deserialize<List<Item>>(File.ReadAllBytes(file)) ?? [] : [];
    }

    private static string Blob(string place, string name, string rev) => Path.Combine(place, $"{name}_{rev}");

    public List<SharedSave>? List(string owner, string game) => Place(owner, game) is { } place ? [.. Items(place).Select(i => i.Save)] : null;

    /// <summary>The file with this version of it. Null when there is another one by now.</summary>
    public string? Find(string owner, string game, string name, string rev) =>
        Place(owner, game) is { } place && Items(place).Any(i => i.Save.Name == name && i.Save.Rev == rev) && Blob(place, name, rev) is var file && File.Exists(file) ? file : null;

    /// <summary>Says what is wrong, or null when it is kept.</summary>
    /// <param name="had">The version that whoever saves knew. Empty for none.</param>
    public async Task<(int Status, string Why)?> Keep(string owner, string game, SharedSave save, string had, Stream from, CancellationToken ct)
    {
        if (Place(owner, game) is not { } place || !Fine(save.Name, 40) || !Fine(save.Rev, 64) || save.Note?.Length > 400) return (400, "That can't be saved.");
        if (save.Size is <= 0 or > Most) return (413, "This save is too large.");
        Directory.CreateDirectory(place);
        if (new DriveInfo(place).AvailableFreeSpace < save.Size + Spare) return (507, "The server is out of storage space.");
        var part = Path.Combine(place, $".{Guid.NewGuid():N}.part");
        try
        {
            await using (var f = File.Create(part))
            {
                await from.CopyToAsync(f, ct);
                if (f.Length != save.Size) return (400, "The upload is incomplete.");
            }
            await _one.WaitAsync(ct);
            try
            {
                var all = Items(place);
                var was = all.Find(i => i.Save.Name == save.Name);
                if (was?.Save.Rev == save.Rev) return null;
                if ((was?.Save.Rev ?? "") != had) return (409, "Someone else saved here in the meantime.");
                if (was is null && all.Count >= MostItems) return (409, "There are too many saves of this game.");
                File.Move(part, Blob(place, save.Name, save.Rev), true);
                if (was is not null) all.Remove(was);
                all.Add(new(save, was?.Save.Rev));
                Store.WriteWhole(Path.Combine(place, "index.json"), JsonSerializer.SerializeToUtf8Bytes(all));
                if (was?.Before is { } old && old != save.Rev) File.Delete(Blob(place, save.Name, old));
            }
            finally { _one.Release(); }
            return null;
        }
        finally { File.Delete(part); }
    }

    public async Task<(int Status, string Why)?> Remove(string owner, string game, string name, string had)
    {
        if (Place(owner, game) is not { } place) return (400, "That can't be removed.");
        await _one.WaitAsync();
        try
        {
            var all = Items(place);
            if (all.Find(i => i.Save.Name == name) is not { } was) return null;
            if (was.Save.Rev != had) return (409, "Someone else saved here in the meantime.");
            all.Remove(was);
            Store.WriteWhole(Path.Combine(place, "index.json"), JsonSerializer.SerializeToUtf8Bytes(all));
            foreach (var rev in new[] { was.Save.Rev, was.Before }.OfType<string>()) File.Delete(Blob(place, name, rev));
            return null;
        }
        finally { _one.Release(); }
    }
}
