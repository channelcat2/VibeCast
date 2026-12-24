using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// The saves that people share by name. Each time somebody has played one, it is kept beside the ones before, with who that was and when. Whoever
/// sends one says which version they went on from. When that is no longer the newest, it is refused, and VibeCast makes a save of its own out of it.
/// </summary>
internal sealed class NamedStore(string data)
{
    /// <summary>For all together, for the older versions of one save, and what always stays free on the disk.</summary>
    private const long MostOfAll = 20L << 30, MostOlder = 512 << 20, Spare = 2L << 30;
    private const int Older = 10, MostPlays = 200, MostPicture = 4 << 20;
    private readonly string _folder = Clean(Path.Combine(data, "shared-saves"));
    private readonly SemaphoreSlim _one = new(1);
    private readonly ConcurrentDictionary<string, (string Game, string Id, string Person)> _now = []; // By device.

    /// <summary>Uploads that were cut off when the server stopped.</summary>
    private static string Clean(string folder)
    {
        if (Directory.Exists(folder)) foreach (var f in Directory.GetFiles(folder, "*.part", SearchOption.AllDirectories)) File.Delete(f);
        return folder;
    }

    private static bool Fine(string text, int most) => text.Length > 0 && text.Length <= most && text.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-') && text[0] != '-';
    private string Place(string game, string id) => Path.Combine(_folder, game, id);
    private static string Blob(string place, string rev) => Path.Combine(place, rev + ".zip");
    private static string Info(string place) => Path.Combine(place, "save.json");

    private static NamedSave? Load(string place)
    {
        try { return File.Exists(Info(place)) ? JsonSerializer.Deserialize<NamedSave>(File.ReadAllBytes(Info(place))) : null; }
        catch (JsonException e) { Console.WriteLine($"{Info(place)} can't be read: {e.Message}"); return null; }
    }
    private static void Keep(string place, NamedSave s) => Store.WriteWhole(Info(place), JsonSerializer.SerializeToUtf8Bytes(s));

    private List<NamedSave> All(string game) => Path.Combine(_folder, game) is var f && Directory.Exists(f)
        ? [.. Directory.GetDirectories(f).Select(Load).OfType<NamedSave>()] : [];

    /// <summary>Whoever shared it may change it, and the owner of the server.</summary>
    public static bool May(NamedSave s, Store.PersonRow who) => who.Owner || s.By == who.Id;

    /// <summary>The saves of a game, the one that was played last first. Null when there can't be such a game.</summary>
    /// <param name="here">Whether a VibeCast is connected right now.</param>
    public async Task<List<NamedSave>?> List(string game, Store.PersonRow who, IReadOnlyList<Store.PersonRow> people, Func<string, bool> here)
    {
        if (!Fine(game, 40)) return null;
        await _one.WaitAsync();
        try { Import(game, people); return [.. All(game).Select(s => s with { Now = Playing(game, s.Id, here), May = May(s, who) }).OrderByDescending(s => s.Plays[^1].Time)]; }
        finally { _one.Release(); }
    }

    /// <summary>The package of one of its versions. Null when it is gone.</summary>
    public string? Find(string game, string id, string rev) =>
        Fine(game, 40) && Fine(id, 40) && Fine(rev, 64) && Blob(Place(game, id), rev) is var file && File.Exists(file) ? file : null;

    /// <summary>The picture of one of its versions. Null when there is none.</summary>
    public byte[]? Picture(string game, string id, string rev)
    {
        if (Find(game, id, rev) is not { } file) return null;
        try
        {
            using var zip = ZipFile.OpenRead(file);
            if (zip.GetEntry(NamedSaves.Picture) is not { Length: <= MostPicture } e) return null;
            using var from = e.Open();
            var all = new byte[e.Length];
            from.ReadExactly(all);
            return all;
        }
        catch (Exception e) when (e is IOException or InvalidDataException) { return null; }
    }

    /// <summary>Says what is wrong, or null when it is kept.</summary>
    /// <param name="had">The version that it goes on from. Empty for a new save, which also needs a name.</param>
    public async Task<(int Status, string Why)?> Put(string game, string id, string? name, NamedPlay play, string had, Store.PersonRow who, Stream from, CancellationToken ct)
    {
        if (!Fine(game, 40) || !Fine(id, 40) || !Fine(play.Rev, 64) || play.Core is { } core && !Fine(core, 64)) return (400, "This save can't be shared.");
        if (play.Size is <= 0 or > NamedSaves.Most) return (413, "This save is too large to share.");
        var place = Place(game, id);
        Directory.CreateDirectory(_folder);
        if (new DriveInfo(_folder).AvailableFreeSpace < play.Size + Spare || Used() + play.Size > MostOfAll) return (507, "The server has no more space for shared saves.");
        // Beside the others, so that one that never arrives whole is seen by nobody.
        var part = Path.Combine(_folder, $"{Guid.NewGuid():N}.part");
        try
        {
            await using (var f = File.Create(part))
            {
                await from.CopyToAsync(f, ct);
                if (f.Length != play.Size) return (400, "The upload is incomplete.");
                f.Flush(true);
            }
            if (Wrong(part, play.State) is { } wrong) return (400, wrong);
            await _one.WaitAsync(ct);
            try
            {
                var was = Load(place);
                if (was?.Plays[^1].Rev == play.Rev) return null; // It had arrived, but nobody heard the answer.
                if (was is null && had != "") return (410, "This save was deleted from the server.");
                if (was is not null && was.Plays[^1].Rev != had) return (409, "Someone else played this save in the meantime.");
                if (was is null && (ServerText.Clean(name, NamedSaves.MostName) is not { } good || (name = good) is null)) return (400, "That name can't be used.");
                if (was is null && All(game).Count >= NamedSaves.MostOfGame) return (409, $"A game can have {NamedSaves.MostOfGame} shared saves. Delete one first.");
                Directory.CreateDirectory(place);
                File.Move(part, Blob(place, play.Rev), true);
                var now = was ?? new NamedSave(id, name!, who.Id, who.Name, play.Time, []);
                Settle(place, now with { Plays = [.. now.Plays, play] });
            }
            finally { _one.Release(); }
            return null;
        }
        finally { File.Delete(part); }
    }

    /// <summary>Writes it down, and lets go of versions that are too old.</summary>
    private static void Settle(string place, NamedSave s)
    {
        var (stay, size, last) = (new HashSet<string>(), 0L, s.Plays[^1].Rev);
        foreach (var p in s.Plays.AsEnumerable().Reverse())
        {
            if (stay.Contains(p.Rev) || !File.Exists(Blob(place, p.Rev))) continue;
            if (p.Rev != last) size += p.Size;
            // The one before the newest stays however large it is.
            if (stay.Count > 1 && (stay.Count > Older || size > MostOlder)) break;
            stay.Add(p.Rev);
        }
        // Who shared it, and the latest of the others.
        var plays = s.Plays.Count > MostPlays ? [s.Plays[0], .. s.Plays.Skip(s.Plays.Count - MostPlays + 1)] : s.Plays;
        Keep(place, s with { Plays = [.. plays.Select(p => p with { Kept = stay.Contains(p.Rev) })], Now = [], May = false });
        foreach (var f in Directory.GetFiles(place, "*.zip")) if (!stay.Contains(Path.GetFileNameWithoutExtension(f))) File.Delete(f);
    }

    /// <summary>Only what belongs to a save may be in the package.</summary>
    private static string? Wrong(string file, bool state)
    {
        const string wrong = "This save can't be read.";
        try
        {
            using var zip = ZipFile.OpenRead(file);
            var names = zip.Entries.Select(e => e.FullName).ToList();
            if (names.Count is 0 or > 3 || names.Distinct().Count() != names.Count || names.Except([NamedSaves.State, NamedSaves.Picture, NamedSaves.Memory]).Any()) return wrong;
            if (state != names.Contains(NamedSaves.State) || !state && !names.Contains(NamedSaves.Memory)) return wrong;
            return zip.GetEntry(NamedSaves.Picture) is { Length: > MostPicture } ? "The picture of this save is too large." : null;
        }
        catch (Exception e) when (e is InvalidDataException or IOException) { return wrong; }
    }

    private long Used() => Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories).Sum(f => { try { return new FileInfo(f).Length; } catch (IOException) { return 0; } });

    private async Task<(int Status, string Why)?> Change(string game, string id, Func<string, NamedSave, (int, string)?> how)
    {
        if (!Fine(game, 40) || !Fine(id, 40)) return (400, "There is no such save.");
        await _one.WaitAsync();
        try { return Load(Place(game, id)) is { } s ? how(Place(game, id), s) : (410, "This save was deleted from the server."); }
        finally { _one.Release(); }
    }

    private const string Others = "Only the person who shared this save or the server owner can do that.";

    public Task<(int Status, string Why)?> Rename(string game, string id, string name, Store.PersonRow who) => Change(game, id, (place, s) =>
    {
        if (!May(s, who)) return (403, Others);
        if (ServerText.Clean(name, NamedSaves.MostName) is not { } good) return (400, "That name can't be used.");
        Keep(place, s with { Name = good });
        return null;
    });

    public Task<(int Status, string Why)?> Delete(string game, string id, Store.PersonRow who) => Change(game, id, (place, s) =>
    {
        if (!May(s, who)) return (403, Others);
        // Without this file it is gone. What can't be removed right now takes up space, but is seen by nobody.
        File.Delete(Info(place));
        try { Directory.Delete(place, true); } catch (IOException e) { Console.WriteLine($"{place} can't be removed: {e.Message}"); }
        return null;
    });

    /// <summary>An older version is the newest from now on. What was played since is still there, so everybody who may play it may do this.</summary>
    public Task<(int Status, string Why)?> Restore(string game, string id, string rev, Store.PersonRow who) => Change(game, id, (place, s) =>
    {
        if (s.Plays.FindLast(p => p.Rev == rev) is not { } old || !File.Exists(Blob(place, rev))) return (410, "This version is no longer on the server.");
        if (s.Plays[^1].Rev != rev) Settle(place, s with { Plays = [.. s.Plays, old with { Time = DateTime.UtcNow.Ticks, Seconds = 0, People = [who.Id], Names = [who.Name] }] });
        return null;
    });

    // ---- Who plays it now ----

    /// <summary>A VibeCast plays only one thing at a time, so the last one it said counts. True when that is news.</summary>
    public bool Plays(string device, string person, string game, string id, bool on)
    {
        if (on) { var was = _now.GetValueOrDefault(device); _now[device] = (game, id, person); return was != (game, id, person); }
        return _now.TryGetValue(device, out var now) && (now.Game, now.Id) == (game, id) && _now.TryRemove(device, out _);
    }

    private List<string> Playing(string game, string id, Func<string, bool> here) => [.. _now.Where(n => (n.Value.Game, n.Value.Id) == (game, id) && here(n.Key)).Select(n => n.Value.Person).Distinct()];

    // ---- From before saves had names ----

    /// <summary>
    /// Until 0.1.157 everybody shared one set of saves for each game. Each of them becomes a save with a name, and the set stays as it was for older
    /// VibeCasts. What one of those saves there later is brought over too.
    /// </summary>
    private void Import(string game, IReadOnlyList<Store.PersonRow> people)
    {
        var old = new Saves(data);
        if (old.List(SaveSets.All, game) is not { Count: > 0 } set) return;
        var noted = Path.Combine(_folder, game, "imported.json");
        var known = File.Exists(noted) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllBytes(noted)) ?? [] : [];
        var changed = false;
        foreach (var s in set.Where(s => s.Name.EndsWith(".state") && known.GetValueOrDefault(s.Name) != s.Rev))
        {
            var slot = s.Name[..^6];
            string? File_(string name) => set.Find(o => o.Name == name) is { } o ? old.Find(SaveSets.All, game, name, o.Rev) : null;
            if (!Fine(slot, 10) || old.Find(SaveSets.All, game, s.Name, s.Rev) is not { } state) continue;
            // Somebody may have gone on with it here. Then this is another one.
            var id = "set-" + slot;
            if (Load(Place(game, id)) is { } was ? was.Plays[^1].Rev != known.GetValueOrDefault(s.Name) : known.ContainsKey(s.Name)) id += "-" + s.Rev[..Math.Min(8, s.Rev.Length)];
            var place = Place(game, id);
            Directory.CreateDirectory(place);
            var part = Path.Combine(place, "new.part");
            using (var zip = new ZipArchive(File.Create(part), ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(state, NamedSaves.State, CompressionLevel.NoCompression);
                if (File_(slot + ".png") is { } picture && new FileInfo(picture).Length <= MostPicture) zip.CreateEntryFromFile(picture, NamedSaves.Picture, CompressionLevel.NoCompression);
                if (File_("memory.zip") is { } memory) zip.CreateEntryFromFile(memory, NamedSaves.Memory, CompressionLevel.NoCompression);
            }
            File.Move(part, Blob(place, s.Rev), true);
            var by = people.FirstOrDefault(p => p.Name == s.By);
            var play = new NamedPlay(s.Rev, s.Time, 0, by is null ? [] : [by.Id], [s.By], new FileInfo(Blob(place, s.Rev)).Length) { State = true, Disc = int.TryParse(s.Note, out var disc) ? disc : 0 };
            var now = Load(place) ?? new NamedSave(id, slot == "auto" ? "Shared save" : $"Shared save, slot {slot}", by?.Id, s.By, s.Time, []);
            Settle(place, now with { Plays = [.. now.Plays, play] });
            known[s.Name] = s.Rev;
            changed = true;
        }
        if (changed) Store.WriteWhole(noted, JsonSerializer.SerializeToUtf8Bytes(known));
    }
}
