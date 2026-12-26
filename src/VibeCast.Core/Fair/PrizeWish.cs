using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>What kind of thing can be won.</summary>
public enum PrizeKind { Any, Film, Series, Video, Game }

/// <summary>
/// What somebody wants to play for: which films, series or videos go into the machines. It is chosen from a list, or said in one's own words, which
/// <see cref="Read"/> understands on this PC, without anybody else.
/// </summary>
/// <param name="Name">What it is called on the screen.</param>
public sealed partial record PrizeWish(string Name)
{
    public PrizeKind Kind { get; init; }
    /// <summary>Names of <see cref="Atlas.Genres"/>. One of them is enough.</summary>
    public IReadOnlyList<string> Genres { get; init; } = [];
    /// <summary>Genres that it must not have.</summary>
    public IReadOnlyList<string> Without { get; init; } = [];
    /// <summary>Each from -1 to 1, as in <see cref="MoodSlider"/>.</summary>
    public float Light { get; init; }
    public float Tense { get; init; }
    public float Think { get; init; }
    public float Hidden { get; init; }
    public int? FromYear { get; init; }
    public int? ToYear { get; init; }
    public int? MostMinutes { get; init; }
    /// <summary>Only what is in their own Plex library.</summary>
    public bool Mine { get; init; }
    /// <summary>Nothing they have watched.</summary>
    public bool New { get; init; }
    /// <summary>The number of somebody who plays in it or made it, or -1.</summary>
    public int Person { get; init; } = -1;
    /// <summary>The number of a title that it should be like, or -1.</summary>
    public int Like { get; init; } = -1;
    /// <summary>What to look for on YouTube, or among the games.</summary>
    public string Words { get; init; } = "";
    /// <summary>Something in the words said what it should be. Otherwise they are only words.</summary>
    public bool Clear { get; init; } = true;
    /// <summary>What was said, word for word, for somebody who understands more. Empty when it was chosen from a list.</summary>
    public string Asked { get; init; } = "";
    /// <summary>Of one that was chosen from a list.</summary>
    public string Id { get; init; } = "";

    /// <summary>The id of the usual selection.</summary>
    public const string Mix = "mix";

    private static readonly (string Words, string[] Genres)[] ByWord =
    [
        ("science fiction|sci fi|scifi|space|robots?|aliens?", ["Science fiction"]), ("horror|slashers?|ghosts?|zombies?|vampires?", ["Horror"]), ("scary|spooky|creepy|frightening|terrifying", ["Horror"]), ("thrillers?|suspense", ["Thriller"]),
        ("romcoms?|rom coms?|romantic comed(?:y|ies)", ["Romance"]), ("romances?|romantic|love stor(?:y|ies)|date night", ["Romance"]), ("comed(?:y|ies)|funny|hilarious|laughs?|silly|goofy", ["Comedy"]), ("dramas?", ["Drama"]), ("documentar(?:y|ies)|docs?", ["Documentary"]),
        ("animes?", ["Anime"]), ("animation|animated|cartoons?|pixar", ["Animation"]), ("famil(?:y|ies)|kids?|children", ["Family", "Animation"]), ("fantasy|wizards?|dragons?|magic", ["Fantasy"]), ("action|explosions?", ["Action"]), ("adventures?", ["Adventure"]),
        ("crimes?|gangsters?|mafia|mobsters?", ["Crime"]), ("detectives?|myster(?:y|ies)|whodunn?its?", ["Mystery"]), ("westerns?|cowboys?", ["Western"]), ("wars?|military", ["War"]), ("music|musicals?|concerts?", ["Music"]), ("histor(?:y|ical)|period pieces?", ["History"]),
        ("superhero(?:e?s)?|marvel|dc", ["Superhero"]), ("christmas|xmas|holidays?", ["Christmas"]), ("heists?", ["Heist"]), ("disasters?", ["Disaster"]), ("martial arts|kung fu|karate", ["Martial arts"]), ("film noir|noir", ["Film noir"]), ("biograph(?:y|ies)|biopics?|true stor(?:y|ies)", ["Biography"]),
        ("teen|high school|coming of age", ["Teen"]), ("reality", ["Reality"]), ("courtroom|lawyers?|legal", ["Courtroom"]), ("medical|doctors?|hospital", ["Medical"]), ("dark comed(?:y|ies)", ["Dark comedy"]), ("sports?", ["Sport"]), ("sp(?:y|ies)", ["Spy"]),
    ];

    private static readonly (string Words, Func<PrizeWish, PrizeWish> Do)[] ByMood =
    [
        ("scary|creepy|terrifying|frightening|intense|gripping|edge of (?:my|our|your) seats?|adrenaline|exciting", w => w with { Tense = 0.9f }), ("dark|gritty|grim|bleak", w => w with { Light = -0.9f }),
        ("cozy|cosy|comfort(?:ing)?|warm|heartwarming|feel good|uplifting|wholesome|light|happy|cheer(?:ful| me up| us up)", w => w with { Light = 0.9f, Tense = Math.Min(w.Tense, -0.3f) }), ("calm|relax(?:ing|ed)?|chill|quiet|gentle|slow|sleepy|soothing", w => w with { Tense = -0.9f }),
        ("smart|clever|thoughtful|thought provoking|deep|mind bending|mindbending|philosophical|serious", w => w with { Think = 0.9f }), ("fun|dumb|mindless|easy|popcorn|party", w => w with { Think = -0.8f }), ("sad|cry|tearjerkers?|emotional", w => w with { Light = -0.6f, Think = Math.Max(w.Think, 0.4f) }),
        ("hidden gems?|underrated|obscure|unknown|weird|cult|nobody knows|never heard of", w => w with { Hidden = 0.8f }), ("famous|popular|well known|blockbusters?|hits?|everybody knows|everyone knows|best", w => w with { Hidden = -0.8f }),
    ];

    private static readonly Dictionary<string, int> Numbers = new() { ["one"] = 60, ["an"] = 60, ["a"] = 60, ["two"] = 120, ["three"] = 180, ["1"] = 60, ["2"] = 120, ["3"] = 180 };

    /// <summary>Understands a sentence such as "scary movies from the eighties under two hours", "something like Heat" or "funny cat videos".</summary>
    /// <param name="named">Finds a title by its name, or -1.</param>
    public static PrizeWish Read(string said, Atlas atlas, Func<string, int> named)
    {
        var text = Plain(said);
        var wish = new PrizeWish(Shown(said)) { Asked = said.Trim() };
        var clear = false;
        bool Has(string words) => Regex.IsMatch(text, $@"\b(?:{words})\b", RegexOptions.CultureInvariant);

        // A title comes first, for its name can have any of the other words in it.
        if (Similar().Match(text) is { Success: true } m && named(m.Groups[1].Value.Trim()) is >= 0 and var like) { wish = wish with { Like = like }; clear = true; text = text[..m.Index]; }

        // "Retro" and "classic" say what kind of game, and not how old a film is.
        if (Has("(?:some|any|a|an|video|retro|console|arcade|computer|old|classic) games?|games|consoles?|something to play") && !Has("hunger games|videos|youtube|clips?|trailers?|movies?|films?|series|shows?"))
        {
            var rest = GameWord().Replace(text, " ");
            var at = Years(text);
            var unplayed = Has("never played|(?:have not|haven t|havent) played|unplayed|new to (?:me|us)");
            if (at is not null) rest = YearWord().Replace(rest, " ");
            if (unplayed) rest = PlayedWord().Replace(rest, " ");
            return wish with { Kind = PrizeKind.Game, FromYear = at?.From, ToYear = at?.To, New = unplayed, Words = Spaces().Replace(Fillers().Replace(rest, " "), " ").Trim() };
        }
        if (Has("videos?|youtube|clips?|vlogs?|trailers?")) { wish = wish with { Kind = PrizeKind.Video, Words = Typed(said) }; return wish; }
        if (Has("series|shows?|tv|binge|sitcoms?|seasons?")) { wish = wish with { Kind = PrizeKind.Series }; clear = true; }
        if (Has("movies?|films?|flicks?")) { wish = wish with { Kind = wish.Kind == PrizeKind.Series ? PrizeKind.Any : PrizeKind.Film }; clear = true; }

        var years = Years(text);
        if (years is { } y) { wish = wish with { FromYear = y.From, ToYear = y.To }; clear = true; }
        else if (Has("new|newest|recent|latest|this year|modern")) { wish = wish with { FromYear = DateTime.Today.Year - (Has("this year") ? 0 : Has("modern") ? 15 : 3) }; clear = true; }
        else if (Has("old|older|classics?|vintage|retro|old school|black and white")) { wish = wish with { ToYear = Has("black and white") ? 1965 : 1985 }; clear = true; }

        if (Under().Match(text) is { Success: true } u)
        {
            var number = u.Groups[1].Value;
            var minutes = u.Groups[2].Value.StartsWith("min", StringComparison.Ordinal) ? int.TryParse(number, out var n) ? n : 0 : Numbers.GetValueOrDefault(number) + (u.Groups[3].Success ? 30 : 0);
            if (minutes > 0) { wish = wish with { MostMinutes = minutes }; clear = true; }
        }
        else if (Has("short|quick")) { wish = wish with { MostMinutes = 95 }; clear = true; }
        if (Has("my (?:own )?(?:library|plex|collection|server)|our (?:library|plex|collection|server)|(?:i|we) (?:own|have)|plex")) { wish = wish with { Mine = true }; clear = true; }
        if (Has("(?:i|we) (?:have not|havent|haven t|didn t|didnt|never) (?:seen|watched|see|watch)|unseen|unwatched|new to (?:me|us)")) { wish = wish with { New = true, FromYear = years?.From }; clear = true; }

        List<string> genres = [], without = [];
        foreach (var (words, g) in ByWord)
        {
            var not = Has($"(?:no|not|without|nothing|not too|isn t|not a|not an) (?:{words})");
            if (!not && !Has(words)) continue;
            foreach (var one in g) if (atlas.Genre(one) >= 0) (not ? without : genres).Add(one);
        }
        if (genres.Count > 0 || without.Count > 0) { wish = wish with { Genres = [.. genres.Distinct()], Without = [.. without.Distinct()] }; clear = true; }
        foreach (var (words, then) in ByMood)
        {
            if (Has($"(?:no|not|not too|nothing|without|isn t|not so) (?:{words})")) { if (words.StartsWith("scary", StringComparison.Ordinal)) wish = wish with { Tense = -0.4f }; continue; }
            if (Has(words)) { wish = then(wish); clear = true; }
        }

        // A first name alone means nobody.
        var best = -1;
        for (var i = 0; i < atlas.People.Length; i++)
            if (atlas.People[i].Contains(' ') && Plain(atlas.People[i]) is { Length: > 5 } p && text.Contains(p, StringComparison.Ordinal) && Regex.IsMatch(text, $@"\b{Regex.Escape(p)}\b") && (best < 0 || p.Length > atlas.People[best].Length)) best = i;
        if (best >= 0) { wish = wish with { Person = best }; clear = true; }
        return wish with { Clear = clear, Words = clear ? "" : text };
    }

    /// <summary>
    /// What to look for in its place when nothing fits, the nearest first, each with a sentence that says so. The last fits always, if there is anything at all.
    /// </summary>
    public IEnumerable<(PrizeWish Wish, string Says)> Looser()
    {
        const string closest = "These come closest.";
        var plain = new PrizeWish(Name) { Kind = Kind, Mine = Mine };
        switch (Kind)
        {
            case PrizeKind.Game:
                if (Words.Length > 0 && (FromYear ?? ToYear) is not null) yield return (plain with { FromYear = FromYear, ToYear = ToYear }, "These are your games from those years.");
                yield return (plain, "These are some of your games.");
                break;
            case PrizeKind.Video:
                var few = Spaces().Replace(Chatter().Replace(Plain(Words), " "), " ").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (few.Length > 0 && string.Join(' ', few.Take(5)) is var short_ && !short_.Equals(Words, StringComparison.OrdinalIgnoreCase)) yield return (plain with { Words = short_ }, closest);
                break;
            default:
                if (Genres.Count > 0) yield return (plain with { Genres = Genres, Without = Without, Light = Light, Tense = Tense, Think = Think }, closest);
                if (Kind != PrizeKind.Any || Mine) yield return (plain with { Light = Light, Tense = Tense, Think = Think, Hidden = Hidden }, closest);
                break;
        }
        yield return (new(Name) { Id = Mix }, "Here is a mix of everything instead.");
    }

    private static (int? From, int? To)? Years(string text)
    {
        if (Regex.Match(text, @"\b(?:between|from) (\d{4}) (?:and|to|until|till) (\d{4})\b") is { Success: true } b) return (int.Parse(b.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(b.Groups[2].Value, CultureInfo.InvariantCulture));
        if (Regex.Match(text, @"\b(before|until|after|since) (?:the )?(\d{4})\b") is { Success: true } s)
        {
            var year = int.Parse(s.Groups[2].Value, CultureInfo.InvariantCulture);
            return s.Groups[1].Value switch { "before" => (null, year - 1), "until" => (null, year), "after" => (year + 1, null), _ => (year, null) };
        }
        string[] names = ["twenties", "thirties", "forties", "fifties", "sixties", "seventies", "eighties", "nineties"];
        List<int> found = [];
        foreach (Match d in Regex.Matches(text, @"\b((?:19|20)?\d0) ?s\b"))
        {
            var n = int.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture);
            found.Add(n > 100 ? n : n < 30 ? 2000 + n : 1900 + n);
        }
        for (var i = 0; i < names.Length; i++) if (Regex.IsMatch(text, $@"\b{names[i]}\b")) found.Add(1920 + i * 10);
        if (Regex.IsMatch(text, @"\b(?:two thousands|noughties|aughts)\b")) found.Add(2000);
        if (found.Count > 0) return (found.Min(), found.Max() + 9);
        return Regex.Match(text, @"\b(?:from|of|in) ((?:19|20)\d\d)\b") is { Success: true } one && int.Parse(one.Groups[1].Value, CultureInfo.InvariantCulture) is var only ? (only, only) : null;
    }

    /// <summary>
    /// What one would type into YouTube for it. The words stay as they are, for "YouTube Poop" or "Epic Rap Battles" mean something only together. Only what
    /// is said to whoever listens goes.
    /// </summary>
    private static string Typed(string said)
    {
        var s = Polite().Replace(Spaces().Replace(said, " ").Trim().TrimEnd('.', '!', '?', ','), "");
        s = OnYouTube().Replace(s, "").Trim();
        s = Regex.Replace(s, @"^play\s+(?:some\s+|me\s+)?(?=\S+\s+\S)", "", RegexOptions.IgnoreCase);
        return Regex.IsMatch(s, @"^(?:(?:good|great|best|fun|random|youtube)\s+)*(?:videos?|clips?|youtube)?$", RegexOptions.IgnoreCase) ? "best videos of the week" : s;
    }

    /// <summary>Small letters without signs and accents.</summary>
    internal static string Plain(string s)
    {
        var b = new StringBuilder(s.Length);
        foreach (var c in s.Normalize(NormalizationForm.FormD))
            if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c));
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(' ');
        return Spaces().Replace(b.ToString(), " ").Trim();
    }

    /// <summary>The words as a name on the screen: without what is only politeness, with a capital letter, and not too long.</summary>
    private static string Shown(string said)
    {
        var s = Spaces().Replace(said, " ").Trim().TrimEnd('.', '!', '?', ',');
        s = Polite().Replace(s, "").Trim();
        if (s.Length == 0) s = said.Trim();
        if (s.Length > 52) s = s[..50].TrimEnd() + "…";
        return s.Length == 0 ? "Your wish" : char.ToUpper(s[0], CultureInfo.CurrentCulture) + s[1..];
    }

    [GeneratedRegex(@"\b(?:like|similar to|in the style of|such as)\b (?!that\b|this\b|to\b)(.+)$")] private static partial Regex Similar();
    [GeneratedRegex(@"\b(?:under|less than|below|shorter than|at most|up to|within) (?:an? )?(\w+) (min\w*|hours?)( and a half)?\b")] private static partial Regex Under();
    [GeneratedRegex(@"\b(?:some|something|any|a|an|the|me|us|give|show|find|get|make|create|build|want|would|like|i|we|to|play|for|watch|please|can|you|videos?|youtube|clips?|on|from|let|lets|s|pack|tickets?|of|with)\b")] private static partial Regex Fillers();
    [GeneratedRegex(@"^(?:(?:hey|ok|okay|please|can you|could you|i want|i'd like|i would like|we want|we'd like|give me|give us|show me|show us|find me|find us|find|(?:make|create|build|print|open|put together)(?: me| us)?|get me|get us|let's play for|let's watch|play for|to watch|to see|some|(?:a |another |new |card )*(?:packs?|tickets?) (?:to|for|of|with|full of|about))\s+)+", RegexOptions.IgnoreCase)] private static partial Regex Polite();
    [GeneratedRegex(@"\b(?:(?:video|retro|console|computer|old|classic) )?games?\b|\bconsoles?\b|\bsomething to play\b|\b(?:good|best|fun|great|random)\b")] private static partial Regex GameWord();
    [GeneratedRegex(@"\b(?:between|before|until|till|after|since|from|and|early|late)\b|\b\d{2,4} ?s?\b|\b(?:seventies|eighties|nineties|noughties|aughts|two thousands)\b")] private static partial Regex YearWord();
    [GeneratedRegex(@"\b(?:that|which|have not|have|haven t|havent|never|played|unplayed|new)\b")] private static partial Regex PlayedWord();
    [GeneratedRegex(@"\s+(?:on|from|off) youtube$|\s+please$", RegexOptions.IgnoreCase)] private static partial Regex OnYouTube();
    /// <summary>What says nothing about a video when many words are too many.</summary>
    [GeneratedRegex(@"\b(?:some|something|any|a|an|the|me|us|give|show|find|get|make|create|want|would|like|i|we|it|to|for|watch|please|can|you|videos?|youtube|clips?|on|in|from|of|with|and|or|that|this|which|where|are|is|be|really|very|just|kind|stuff|things?|good|great|best|pack|tickets?)\b")] private static partial Regex Chatter();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
}
