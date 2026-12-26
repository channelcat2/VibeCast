using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>A piece of a recording of commercials, and when it is on, in Unix milliseconds. In a party everybody gets the same one.</summary>
public sealed partial record CableSpot(string Video, int From, long Start, long End)
{
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Video}@{From}@{Start}@{End}");

    public static CableSpot? Parse(string? text)
    {
        if (text is not { Length: < 80 } || !Form().IsMatch(text)) return null;
        var p = text.Split('@');
        var s = new CableSpot(p[0], int.Parse(p[1], CultureInfo.InvariantCulture), long.Parse(p[2], CultureInfo.InvariantCulture), long.Parse(p[3], CultureInfo.InvariantCulture));
        return s.End > s.Start && s.End - s.Start < 3_600_000 ? s : null;
    }

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{11}@[0-9]{1,6}@[0-9]{13}@[0-9]{13}\z")] private static partial Regex Form();
}

/// <summary>Which commercials belong to a channel: of its network, of its years, and for those who watch it.</summary>
public sealed record CableAdWish(string? Says, int From, int To, CableCrowd Crowd, bool Trailers);

/// <summary>What was found so far, and when to leave YouTube alone. Kept on this PC, so that hardly anything has to be looked for again.</summary>
public sealed class CableAdNotes
{
    public sealed record Video(string Id, string Title, double Length);
    public sealed class Search { public DateTime At { get; set; } public int Tried { get; set; } public List<Video> Videos { get; set; } = []; }

    public Dictionary<string, Search> Found { get; set; } = [];
    public HashSet<string> Bad { get; set; } = [];
    /// <summary>When it was asked, during the last day.</summary>
    public List<DateTime> Asked { get; set; } = [];
    /// <summary>Nothing is asked or played before this, because YouTube refused.</summary>
    public DateTime Until { get; set; }
}

/// <summary>
/// Finds recordings of old commercials on YouTube that fit a channel, and gives each break a piece of one. It asks as little as it can: one search at a time,
/// only when a break is near, a few in a day, and what it finds stays for months. At the first refusal it stops for a day.
/// </summary>
/// <param name="file">Where the notes are kept, or null to keep nothing.</param>
public sealed partial class CableAds(Func<VideoWish, Task<List<WebPlace>>>? search = null, string? file = null, Func<DateTime>? clock = null)
{
    public const int MostInADay = 10;
    private const int Plenty = 6, Strikes = 3;
    private static readonly TimeSpan Keep = TimeSpan.FromDays(90), Apart = TimeSpan.FromSeconds(30), Rest = TimeSpan.FromDays(1), Offline = TimeSpan.FromMinutes(10);
    private readonly Func<VideoWish, Task<List<WebPlace>>> _search = search ?? (w => VideoSearch.SearchAsync(w));
    private readonly Func<DateTime> _now = clock ?? (() => DateTime.UtcNow);
    private readonly Dictionary<string, int> _place = []; // Where the next break goes on in each of them.
    private CableAdNotes? _notes;
    private bool _asking;
    private int _failed;
    private string? _last;

    private CableAdNotes Notes => _notes ??= Read();

    /// <summary>What a channel wants during this programme.</summary>
    public static CableAdWish WishOf(CableChannel channel, PlexItem? item, DateTime now)
    {
        var (from, to) = channel.Era ?? (item?.Year is { } y ? Math.Clamp(y, 1950, now.Year) / 10 * 10 : now.Year / 10 * 10) switch { var d => (d, d + 9) };
        return new(channel.Says, from, Math.Min(to, now.Year), channel.Crowd, channel.Whole);
    }

    /// <summary>What to look for, the closest first.</summary>
    /// <param name="turn">Any number. Another one gives another year.</param>
    public static IReadOnlyList<string> Words(CableAdWish w, int turn)
    {
        var year = w.From + (int)((uint)turn % (uint)Math.Max(1, w.To - w.From + 1));
        var decade = w.From / 10 * 10 is var d && d < 2000 ? $"{d % 100}s" : $"{d}s";
        if (w.Trailers) return [$"{decade} movie trailers compilation", $"{year} movie trailers tv spots"];
        string[] all = w.Crowd switch
        {
            CableCrowd.Kids => [$"{decade} kids commercials compilation", $"{decade} toy commercials compilation", $"{decade} saturday morning cartoon commercials"],
            CableCrowd.Teens => [$"{decade} commercials compilation", $"{decade} video game and snack commercials"],
            CableCrowd.Late => [$"{year} late night commercials", $"{decade} commercials compilation"],
            _ => [$"{year} tv commercials", $"{decade} commercials compilation"],
        };
        return w.Says is { } says ? [$"{says} commercials {year}", $"{says} commercial breaks {year}", .. all] : all;
    }

    /// <summary>Whether a video is a recording of what is wanted, by its title: commercials, of those years, and nothing for grown-ups on a channel for kids.</summary>
    public static bool Fits(CableAdWish w, string title, double seconds)
    {
        if (seconds is < 150 or > 6 * 3600) return false;
        if (!(w.Trailers ? Trailer() : Commercial()).IsMatch(title) || Talk().IsMatch(title)) return false;
        if (w.Crowd == CableCrowd.Kids && !w.Trailers && (Grown().IsMatch(title) || !Young().IsMatch(title) && !(w.Says is { } s && title.Contains(s, StringComparison.OrdinalIgnoreCase)))) return false;
        if (w.Crowd == CableCrowd.Kids && Grown().IsMatch(title)) return false;
        var years = Years().Matches(title).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        var decades = Decades().Matches(title).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).Select(d => d >= 100 ? d : d < 30 ? 2000 + d : 1900 + d).ToList();
        // A year says it best. "80s and 90s" is good enough for either.
        return years.Count > 0 ? years.TrueForAll(y => y >= w.From - 1 && y <= w.To + 1) || decades.Exists(In) && years.Exists(y => y >= w.From && y <= w.To) : decades.Exists(In);
        bool In(int d) => d <= w.To && d + 9 >= w.From;
    }

    /// <summary>Those that fit, with one more search at the most.</summary>
    private async Task<List<CableAdNotes.Video>> Ready(CableAdWish wish)
    {
        var (now, key) = (_now(), $"{wish.Says}|{wish.From}|{wish.To}|{wish.Crowd}|{wish.Trailers}");
        if (!Notes.Found.TryGetValue(key, out var known) || now - known.At > Keep) known = new();
        // Too few of them wait a day for the next words.
        if (known.Tried == 0 || known.Videos.Count < Plenty && now - known.At > Rest)
        {
            var words = Words(wish, Random.Shared.Next(1000));
            if (known.Tried < words.Count && MayAsk(now)) await Ask(words[known.Tried]);
        }
        List<CableAdNotes.Video> good = [.. known.Videos.Where(v => !Notes.Bad.Contains(v.Id))];
        // Those of other channels do as well when they are of the same kind.
        return good.Count > 0 ? good : [.. Notes.Found.Values.SelectMany(f => f.Videos).Where(v => !Notes.Bad.Contains(v.Id) && Fits(wish, v.Title, v.Length)).DistinctBy(v => v.Id)];

        async Task Ask(string words)
        {
            _asking = true;
            Notes.Asked.Add(now);
            Save(); // Also when VibeCast ends before the answer.
            try
            {
                var all = await _search(new VideoWish(words));
                known.Videos = [.. known.Videos.Concat(all.Where(v => Fits(wish, v.Title, v.Length)).Select(v => new CableAdNotes.Video(v.Id, v.Title, v.Length))).DistinctBy(v => v.Id)];
                (known.At, known.Tried) = (now, known.Tried + 1);
                Notes.Found[key] = known;
            }
            // An answer that is no answer is a refusal. Without any the internet is away.
            catch (HttpRequestException e) { Notes.Until = now + (e.StatusCode is null ? Offline : Rest); }
            catch (TaskCanceledException) { Notes.Until = now + Offline; }
            catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException) { Notes.Until = now + Rest; }
            finally { _asking = false; Save(); }
        }
    }

    private bool MayAsk(DateTime now)
    {
        Notes.Asked.RemoveAll(t => now - t > Rest || t > now);
        return !_asking && Notes.Asked.Count < MostInADay && Notes.Asked.TrueForAll(t => now - t >= Apart);
    }

    /// <summary>A piece for a break, or null when there is none.</summary>
    public async Task<CableSpot?> Pick(CableAdWish wish, DateTime start, DateTime end)
    {
        if (_now() < Notes.Until) return null;
        var all = await Ready(wish);
        var length = (int)Math.Ceiling((end - start).TotalSeconds);
        var good = all.Where(v => v.Length > length + 10).ToList();
        if (good.Count == 0) return null;
        if (good.Count > 1) good.RemoveAll(v => v.Id == _last);
        var video = good[Random.Shared.Next(good.Count)];
        var room = (int)video.Length - length - 5;
        var from = _place.TryGetValue(video.Id, out var place) && place < room ? place : Random.Shared.Next(Math.Max(1, room));
        _place[video.Id] = from + length;
        _last = video.Id;
        return new(video.Id, from, new DateTimeOffset(start).ToUnixTimeMilliseconds(), new DateTimeOffset(end).ToUnixTimeMilliseconds());
    }

    /// <summary>It plays, so YouTube has nothing against it.</summary>
    public void Good() => _failed = 0;

    /// <summary>This one can't be played here. After a few in a row it is not the video, and YouTube is left alone for a day.</summary>
    /// <param name="said">The player said so. Without that nothing came at all, and the video itself may be fine.</param>
    public void Bad(string video, bool said = true)
    {
        if (said) Notes.Bad.Add(video);
        _failed += said ? 1 : 2;
        if (_failed >= Strikes) (_failed, Notes.Until) = (0, _now() + Rest);
        Save();
    }

    private CableAdNotes Read()
    {
        try { return file is not null && File.Exists(file) ? JsonSerializer.Deserialize<CableAdNotes>(File.ReadAllText(file)) ?? new() : new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    private void Save()
    {
        if (file is null) return;
        try
        {
            File.WriteAllText(file + ".new", JsonSerializer.Serialize(Notes));
            File.Move(file + ".new", file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    [GeneratedRegex(@"\b(commercials?|adverts?|advertisements?|ads|ad breaks?)\b", RegexOptions.IgnoreCase)] private static partial Regex Commercial();
    [GeneratedRegex(@"\b(trailers?|tv spots?|previews|coming attractions)\b", RegexOptions.IgnoreCase)] private static partial Regex Trailer();
    [GeneratedRegex(@"\b(reacts?|reaction|reacting|reviews?|ranking|ranked|top \d+|worst|funniest|weird(est)?|creepy|cursed|scary|disturbing|banned|uncensored|sexy|sexist|racist|parody|parodies|explained|history of|documentary|behind the scenes|lost media|podcast|ai|remix|ytp|fake|how to|why)\b", RegexOptions.IgnoreCase)] private static partial Regex Talk();
    [GeneratedRegex(@"\b(beer|alcohol|liquor|cigarettes?|tobacco|smoking|adults?|late night|horror|18\+|dating|phone sex|chat ?lines?|hbo|cinemax|political)\b", RegexOptions.IgnoreCase)] private static partial Regex Grown();
    [GeneratedRegex(@"\b(kids?'?s?|children'?s?|toys?|cartoons?|nick(toons|elodeon)?|disney|saturday morning|cereals?|snacks?|barbie|hasbro|mattel|nerf)\b", RegexOptions.IgnoreCase)] private static partial Regex Young();
    [GeneratedRegex(@"\b((?:19[4-9]|20[0-4])\d)\b")] private static partial Regex Years();
    [GeneratedRegex(@"\b((?:19|20)?\d0)['’]?s\b", RegexOptions.IgnoreCase)] private static partial Regex Decades();
}
