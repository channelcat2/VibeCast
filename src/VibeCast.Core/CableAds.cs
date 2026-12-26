using System.Globalization;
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

/// <summary>Finds recordings of old commercials on YouTube that fit a channel, and gives each break a piece of one. Only their addresses are used, and nothing is kept.</summary>
public sealed partial class CableAds(Func<VideoWish, Task<List<WebPlace>>>? search = null)
{
    private readonly Func<VideoWish, Task<List<WebPlace>>> _search = search ?? (w => VideoSearch.SearchAsync(w));
    private readonly Dictionary<CableAdWish, Task<List<WebPlace>>> _found = [];
    private readonly Dictionary<string, int> _place = []; // Where the next break goes on in each of them.
    private readonly HashSet<string> _bad = [];
    private string? _last;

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

    /// <summary>Looks for them ahead of time.</summary>
    public Task<List<WebPlace>> Ready(CableAdWish wish)
    {
        if (_found.TryGetValue(wish, out var known) && !known.IsFaulted && !(known.IsCompletedSuccessfully && known.Result.Count == 0)) return known;
        return _found[wish] = Look();

        async Task<List<WebPlace>> Look()
        {
            var (all, turn) = (new List<WebPlace>(), Random.Shared.Next(1000));
            Exception? wrong = null;
            foreach (var words in Words(wish, turn))
            {
                try { all.AddRange((await _search(new VideoWish(words))).Where(v => Fits(wish, v.Title, v.Length))); }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { wrong = e; }
                if (all.Count >= 6) break;
            }
            if (all.Count == 0 && wrong is not null) throw new HttpRequestException("Nothing could be looked for.", wrong);
            return [.. all.DistinctBy(v => v.Id)];
        }
    }

    /// <summary>A piece for a break, or null when there is none.</summary>
    public async Task<CableSpot?> Pick(CableAdWish wish, DateTime start, DateTime end)
    {
        List<WebPlace> all;
        try { all = await Ready(wish); }
        catch (HttpRequestException) { return null; }
        var length = (int)Math.Ceiling((end - start).TotalSeconds);
        var good = all.Where(v => !_bad.Contains(v.Id) && v.Length > length + 10).ToList();
        if (good.Count == 0) return null;
        if (good.Count > 1) good.RemoveAll(v => v.Id == _last);
        var video = good[Random.Shared.Next(good.Count)];
        var room = (int)video.Length - length - 5;
        var from = _place.TryGetValue(video.Id, out var place) && place < room ? place : Random.Shared.Next(Math.Max(1, room));
        _place[video.Id] = from + length;
        _last = video.Id;
        return new(video.Id, from, new DateTimeOffset(start).ToUnixTimeMilliseconds(), new DateTimeOffset(end).ToUnixTimeMilliseconds());
    }

    /// <summary>This one can't be played here.</summary>
    public void Bad(string video) => _bad.Add(video);

    [GeneratedRegex(@"\b(commercials?|adverts?|advertisements?|ads|ad breaks?)\b", RegexOptions.IgnoreCase)] private static partial Regex Commercial();
    [GeneratedRegex(@"\b(trailers?|tv spots?|previews|coming attractions)\b", RegexOptions.IgnoreCase)] private static partial Regex Trailer();
    [GeneratedRegex(@"\b(reacts?|reaction|reacting|reviews?|ranking|ranked|top \d+|worst|funniest|weird(est)?|creepy|cursed|scary|disturbing|banned|uncensored|sexy|sexist|racist|parody|parodies|explained|history of|documentary|behind the scenes|lost media|podcast|ai|remix|ytp|fake|how to|why)\b", RegexOptions.IgnoreCase)] private static partial Regex Talk();
    [GeneratedRegex(@"\b(beer|alcohol|liquor|cigarettes?|tobacco|smoking|adults?|late night|horror|18\+|dating|phone sex|chat ?lines?|hbo|cinemax|political)\b", RegexOptions.IgnoreCase)] private static partial Regex Grown();
    [GeneratedRegex(@"\b(kids?'?s?|children'?s?|toys?|cartoons?|nick(toons|elodeon)?|disney|saturday morning|cereals?|snacks?|barbie|hasbro|mattel|nerf)\b", RegexOptions.IgnoreCase)] private static partial Regex Young();
    [GeneratedRegex(@"\b((?:19[4-9]|20[0-4])\d)\b")] private static partial Regex Years();
    [GeneratedRegex(@"\b((?:19|20)?\d0)['’]?s\b", RegexOptions.IgnoreCase)] private static partial Regex Decades();
}
