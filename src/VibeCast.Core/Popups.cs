using System.Text.Json;

namespace VibeCast.Core;

/// <summary>What a <see cref="Popup"/> looks like. Since version 46.</summary>
public enum PopupKind
{
    /// <summary>Something to know about this moment.</summary>
    Fact,
    /// <summary>A rule of a game that has just come true.</summary>
    Game,
    /// <summary>How this moment is told elsewhere, such as in the film of the same book.</summary>
    Difference,
    /// <summary>Only an emoji, with others that fly out of it.</summary>
    Moment,
    /// <summary>What the popups are about, such as all rules of a game. Each line of the text is one, and may begin with an emoji. Stays longer.</summary>
    Rules,
    /// <summary>Nothing to read: only its effect and sound. It waits for no other popup.</summary>
    Effect,
    /// <summary>The same, and it is there to move a tally on.</summary>
    Count,
}

/// <summary>Something that is counted on the screen while a film plays. Since version 46.</summary>
/// <param name="Name">One to three words. <see cref="Popup.Tally"/> names it.</param>
public sealed record PopupTally(string Name, string Emoji)
{
    public int Start { get; init; }
    /// <summary>Whenever it gets to so many, or twice as many and so on, that is celebrated. 0 for never.</summary>
    public int Goal { get; init; }

    /// <summary>As it fits on the screen, or null when it has no name.</summary>
    public PopupTally? Fitting() => ServerText.Clean(Name, 200)?.Trim() is { Length: > 0 } n ? this with { Name = n.Length > 20 ? n[..(char.IsHighSurrogate(n[18]) ? 18 : 19)].TrimEnd() + "…" : n, Emoji = Popup.OneEmoji(Emoji), Start = Math.Clamp(Start, -9999, 99_999), Goal = Math.Clamp(Goal, 0, 9999) } : null;
    /// <summary>It has just come to its goal, or to the next one of the same size.</summary>
    public bool Reached(int before, int now) => Goal > 0 && now > before && now > 0 && now / Goal > Math.Max(0, before) / Goal;
}

/// <summary>A few words over a film at one moment of it. Since version 46.</summary>
/// <param name="Emoji">One emoji.</param>
/// <param name="Text">What it says. May be empty for <see cref="PopupKind.Moment"/>.</param>
public sealed record Popup(TimeSpan At, PopupKind Kind, string Emoji, string Text)
{
    /// <summary>A few words over the text.</summary>
    public string Title { get; init; } = "";
    /// <summary>For <see cref="PopupKind.Difference"/>: how it is elsewhere. The text then says how it is here.</summary>
    public string Other { get; init; } = "";
    /// <summary>What elsewhere is, such as "In the film", and what here is, such as "In the series".</summary>
    public string OtherName { get; init; } = "";
    public string HereName { get; init; } = "";
    /// <summary>Which one of a game it is, counted while they are shown. 0 for all others.</summary>
    public int Number { get; init; }
    /// <summary>Where on the picture of the film: from 0 at the left to 1 at the right, and from 0 at the top to 1 at the bottom. The upper left corner when it is not said, which is best for most.</summary>
    public double? X { get; init; }
    public double? Y { get; init; }
    /// <summary>One of <see cref="PopupEffects.All"/>. Empty for none.</summary>
    public string Effect { get; init; } = "";
    /// <summary>One of <see cref="PopupSounds.All"/>. Empty for none.</summary>
    public string Sound { get; init; } = "";
    /// <summary>The <see cref="PopupTally"/> that it moves on, and by how many.</summary>
    public string Tally { get; init; } = "";
    public int By { get; init; } = 1;
    /// <summary>What that has come to, once it is shown. VibeCast fills it in.</summary>
    public int? Total { get; init; }
    /// <summary>The emoji of the tally, for others in the party. VibeCast fills it in too.</summary>
    public string Counted { get; init; } = "";

    /// <summary>It has no card, so that it can come at the same time as another.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Silent => Kind is PopupKind.Effect or PopupKind.Count;

    /// <summary>Whoever wrote it, it has to fit on the screen. Null when there is nothing in it.</summary>
    public Popup? Fitting()
    {
        static string Line(string? s, int most) => ServerText.Clean(s, 2000)?.Trim() is { } t ? t.Length > most ? t[..Cut(t, most - 1)].TrimEnd() + "…" : t : "";
        // Not through the middle of an emoji.
        static int Cut(string t, int at) => char.IsLowSurrogate(t[at]) ? at - 1 : at;
        var emoji = OneEmoji(Emoji);
        var lines = (Text ?? "").Split('\n').Select(l => Line(l, Kind == PopupKind.Rules ? 90 : 170)).Where(l => l.Length > 0).Take(Kind == PopupKind.Rules ? 6 : 1).ToList();
        var (effect, sound, tally) = (Effect is not null && PopupEffects.All.ContainsKey(Effect) ? Effect : "", Sound is not null && PopupSounds.All.ContainsKey(Sound) ? Sound : "", Line(Tally, 20));
        if (Kind switch { PopupKind.Effect => effect.Length + sound.Length == 0, PopupKind.Count => tally.Length == 0, PopupKind.Moment => lines.Count == 0 && emoji.Length == 0, _ => lines.Count == 0 }) return null;
        static double? Within(double? v) => v is { } n && double.IsFinite(n) ? Math.Clamp(n, 0, 1) : null;
        if (!Enum.IsDefined(Kind) || Kind == PopupKind.Difference && Line(Other, 150).Length == 0) return null;
        return this with
        {
            Emoji = emoji, Text = string.Join('\n', lines), Title = Line(Title, 44), Other = Line(Other, 150), OtherName = Line(OtherName, 24), HereName = Line(HereName, 24), Number = Math.Clamp(Number, 0, 999),
            X = Within(X) is { } x && Within(Y) is not null ? x : null, Y = Within(X) is not null ? Within(Y) : null, Effect = effect, Sound = sound, Tally = tally, Counted = OneEmoji(Counted), By = Math.Clamp(By, -99, 99), Total = Total is { } t ? Math.Clamp(t, -9999, 99_999) : null,
        };
    }

    /// <summary>The first emoji of that, or nothing.</summary>
    internal static string OneEmoji(string? s)
    {
        s = (s ?? "").Trim();
        if (s.Length > 0) s = System.Globalization.StringInfo.GetNextTextElement(s);
        return s.Length > 24 || s.Length > 0 && !System.Text.Rune.TryGetRuneAt(s, 0, out _) || s.Length == 1 && char.IsAsciiLetterOrDigit(s[0]) ? "" : s;
    }

    /// <summary>So long it takes to read it from the sofa.</summary>
    public TimeSpan Stays => TimeSpan.FromSeconds(Kind switch
    {
        PopupKind.Moment => 3.2,
        PopupKind.Rules => Math.Clamp(6 + Text.Length / 16.0, 9, 18),
        _ => Math.Clamp(3.5 + (Text.Length + Other.Length + Title.Length) / 15.0, 5, 15),
    });
}

/// <summary>A popup that somebody in a party has, for the others. The server says who it was.</summary>
public sealed record PartyPopup(string From, Popup Popup)
{
    /// <summary>The kind of the message that carries it, in both directions. Whoever doesn't know it leaves it alone.</summary>
    public const string Kind = "popup";
    /// <summary>So many at once, and then one in so many milliseconds.</summary>
    public const int Most = 5, EveryMs = 4000;

    /// <summary>What somebody sent, or null when it is none.</summary>
    public static PartyPopup? Read(JsonElement data)
    {
        try { return JsonSerializer.Deserialize<PartyPopup>(data, ServerClient.Json) is { Popup: { } p } one && p.Fitting() is { } fits ? new(one.From ?? "", fits) : null; }
        catch (JsonException) { return null; }
    }
}

/// <summary>
/// The popups of one film, and which of them is due. It is told again and again where the film is. What was leapt over is left out, and what lies ahead
/// again after a leap back comes again.
/// </summary>
public sealed class PopupTrack
{
    /// <summary>So late one may still come, such as when it waited for another one to go.</summary>
    public static readonly TimeSpan Late = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan Leap = TimeSpan.FromSeconds(6), Back = TimeSpan.FromSeconds(2);
    private readonly List<(Popup Popup, bool Shown, bool Passed)> _all = [];
    private TimeSpan? _at;
    private TimeSpan _from;

    public int Count => _all.Count;
    /// <summary>Where the film was when it was last told.</summary>
    public TimeSpan Place => _at ?? TimeSpan.Zero;
    /// <summary>All of them by their time, and whether each was shown already.</summary>
    public IReadOnlyList<(Popup Popup, bool Shown)> All => [.. _all.Select(a => (a.Popup, a.Shown))];
    /// <summary>Takes out what fits. Says how many that were.</summary>
    public int Remove(Func<Popup, bool> which) => _all.RemoveAll(a => which(a.Popup));
    /// <summary>So many are still to come.</summary>
    public int Left => _all.Count(a => !a.Shown && a.Popup.At >= (_at ?? TimeSpan.Zero) - Late);
    /// <summary>What a tally has come to where the film is: all until there, also what was leapt over. So it is the same however somebody got there.</summary>
    public int Total(string tally) => _at is { } at ? _all.Where(a => a.Popup.At <= at && string.Equals(a.Popup.Tally, tally, StringComparison.OrdinalIgnoreCase)).Sum(a => a.Popup.By) : 0;
    /// <summary>Moves a tally on where the film is, beside the popups, such as when somebody says so. Each time counts.</summary>
    public void MoveOn(string tally, int by) => Put(new(_at ?? TimeSpan.Zero, PopupKind.Count, "", "") { Tally = tally, By = by });
    /// <summary>One that is shown right now, such as for a line that has just been said. After a leap back it comes again at its time.</summary>
    public void Showed(Popup popup) { if (!_all.Any(a => Same(a.Popup, popup))) Put(popup); }
    private void Put(Popup popup)
    {
        _all.Add((popup, true, true));
        _all.Sort((a, b) => a.Popup.At.CompareTo(b.Popup.At));
    }
    /// <summary>Those without a card that the film has just come by, for whoever asked <see cref="Due"/>.</summary>
    public IReadOnlyList<Popup> Passing { get; private set; } = [];

    /// <summary>So many of a game there were until here.</summary>
    public int Games => _at is { } at ? _all.Count(a => a.Popup.Kind == PopupKind.Game && a.Popup.At <= at) : 0;

    /// <summary>What says the same at the same time is there once.</summary>
    public void Add(IEnumerable<Popup> popups)
    {
        foreach (var p in popups)
            if (p.Fitting() is { } fits && !_all.Any(a => Same(a.Popup, fits))) _all.Add((fits, false, false));
        _all.Sort((a, b) => a.Popup.At.CompareTo(b.Popup.At));
    }
    private static bool Same(Popup a, Popup b) => a.Kind == b.Kind && a.Text == b.Text && a.Emoji == b.Emoji && a.Tally == b.Tally && a.Effect == b.Effect && (a.At - b.At).Duration() < TimeSpan.FromSeconds(b.Silent ? 0.3 : 5);

    /// <summary>It was not where one goes on from the last time.</summary>
    public bool Leaps(TimeSpan at) => _at is { } last && (at < last - Back || at > last + Leap);

    /// <param name="free">One can be shown now.</param>
    /// <returns>The one to show, or null.</returns>
    public Popup? Due(TimeSpan at, bool free)
    {
        if (_at is null || Leaps(at))
        {
            _from = at - TimeSpan.FromSeconds(1.5);
            for (var i = 0; i < _all.Count; i++) if (_all[i].Popup.At >= _from) _all[i] = (_all[i].Popup, false, false);
        }
        _at = at;
        List<Popup>? passing = null;
        for (var i = 0; i < _all.Count && _all[i].Popup.At <= at; i++)
            if (!_all[i].Passed && _all[i].Popup is var p && p.At >= _from && p.At > at - Late) { _all[i] = (p, _all[i].Shown || p.Silent, true); if (p.Silent) (passing ??= []).Add(p); }
        Passing = passing ?? [];
        if (!free) return null;
        var next = _all.FindIndex(a => !a.Shown && a.Popup.At <= at && a.Popup.At >= _from && a.Popup.At > at - Late);
        if (next < 0) return null;
        var due = _all[next].Popup;
        _all[next] = (due, true, true);
        return due.Kind == PopupKind.Game ? due with { Number = _all.Take(next + 1).Count(a => a.Popup.Kind == PopupKind.Game) } : due;
    }
}
