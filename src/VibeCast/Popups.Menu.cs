using VibeCast.Core;

namespace VibeCast;

// Their part of the quick menu: when something happens in the film, and what can be done about it.
internal sealed partial class Popups
{
    internal const string MenuId = "popups";
    private const int InList = 40;
    private static readonly TimeSpan Ahead = TimeSpan.FromSeconds(4);
    private Popup? _picked;
    private (Track Track, bool On)? _reveals;

    /// <summary>What is coming is only told when somebody wants to know, for it could give the film away.</summary>
    private bool Reveals(Track track) => _reveals is { On: true } r && r.Track == track;

    /// <summary>Null while none are running here.</summary>
    internal BarSection? Section() => _track is { } track && (track.At is not null || track.State.Length > 0) ? new(MenuId, "Popups", MenuIcons.Bell, () => Card(track)) : null;

    private BarCard Card(Track track)
    {
        var there = Moments(track);
        var counts = string.Join(" · ", track.Tallies.Select(t => $"{t.Name} {track.Total(t.Name)}"));
        var about = track.State.Length > 0 && there.Count == 0 ? track.State : counts.Length > 0 ? counts : there.Count > 0 ? $"{there.Count(p => !Behind(track, p))} still to come" : "Nothing yet";
        return new(track.Name, about, there.Count > 0 ? [Timeline(track, there)] : [], BarCard.Tiles(() => Items(track)));
    }

    /// <summary>Those that somebody notices. The rules have a button of their own.</summary>
    private static List<Popup> Moments(Track track) => [.. track.Items.All.Select(a => a.Popup).Where(p => p.Kind is not (PopupKind.Rules or PopupKind.Effect) || p.Tally.Length > 0)];
    private static bool Behind(Track track, Popup p) => p.At <= Here(track);
    private static TimeSpan Here(Track track) => track.At ?? track.Items.Place;

    /// <summary>The one that was chosen, or the last one until now.</summary>
    private int Picked(Track track, List<Popup> all) => _picked is { } p && all.IndexOf(p) is >= 0 and var i ? i : Math.Max(0, all.FindLastIndex(m => Behind(track, m)));

    private BarSpot Timeline(Track track, List<Popup> all)
    {
        var on = all[Picked(track, all)];
        return new(new MenuItem("Timeline", () => { }, Then.Stay)
        {
            Help = "Left and Right go from one moment to the next. OK shows what you can do with it.",
            Adjust = by => { if (Moments(track) is { Count: > 0 } now) _picked = now[Math.Clamp(Picked(track, now) + by, 0, now.Count - 1)]; },
            Slide = to => { if (Moments(track) is { Count: > 0 } now) _picked = now.MinBy(p => Math.Abs(p.At.TotalMilliseconds - to * Length(now))); },
            Sub = () => Acts(track, on),
        }, SpotKind.Moments) { Lands = true, Moments = () => Now(track) };
    }

    private double Length(List<Popup> all) => Math.Max(1, Math.Max(window.Playback.Active ? window.Playback.Time.Length : _length, all.Count > 0 ? all[^1].At.TotalMilliseconds * 1.02 : 0));

    private MomentsNow Now(Track track)
    {
        var all = Moments(track);
        if (all.Count == 0) return new([], 0, 0, "", "", "");
        var (length, i) = (Length(all), Picked(track, all));
        var (emoji, text) = Says(track, all[i]);
        return new([.. all.Select(p => (p.At.TotalMilliseconds / length, Behind(track, p), p.Kind != PopupKind.Count))], Here(track).TotalMilliseconds / length, i, Ui.Time((long)all[i].At.TotalMilliseconds), emoji, text);
    }

    /// <summary>What a moment is called. What is still to come only says of what kind it is.</summary>
    private (string Emoji, string Text) Says(Track track, Popup p)
    {
        var tally = track.Of(p.Tally);
        var counted = tally is null ? "" : $"{tally.Name} {p.By:+0;-0}";
        if (!Behind(track, p) && !Reveals(track))
            return ("", string.Join(" · ", new[] { p.Kind switch { PopupKind.Game => "A rule comes true", PopupKind.Difference => "Something different", PopupKind.Fact => "A fact", PopupKind.Moment => "A reaction", _ => "" }, counted }.Where(t => t.Length > 0)));
        var text = string.Join(" · ", new[] { p.Title, p.Text.Replace('\n', ' '), counted }.Where(t => t.Length > 0));
        return (p.Emoji.Length > 0 ? p.Emoji : tally?.Emoji ?? "", text.Length > 0 ? text : "A reaction");
    }

    private IEnumerable<MenuItem> Acts(Track track, Popup p)
    {
        if (!track.Open || !Moments(track).Contains(p)) yield break;
        yield return new("Go to this moment", () => Go(p.At)) { Icon = MenuIcons.Play, Value = () => Ui.Time((long)p.At.TotalMilliseconds), Help = "The film goes there, a few seconds before." };
        yield return new("Remove", () => { track.Remove(x => x == p); _picked = null; ShowCounts(track); }, Then.Stay) { Icon = MenuIcons.Trash, Relists = true, Backs = () => 1, Help = p.Tally.Length > 0 ? "It doesn't come, and isn't counted." : "It doesn't come." };
    }

    private async void Go(TimeSpan at)
    {
        if (await window.Guide.Seek(at > Ahead ? at - Ahead : TimeSpan.Zero, true) is { } no) window.Together.Note.Show(null, "Popups", no, MenuIcons.About);
    }

    private IEnumerable<MenuItem> Items(Track track)
    {
        if (!track.Open) yield break;
        if (Moments(track).Count > 0) yield return new("All moments", () => { }) { Icon = MenuIcons.Episodes, Sub = () => List(track), Help = "Every moment with its time. Go to one, or remove it." };
        if (track.Items.All.Any(a => a.Popup.Kind == PopupKind.Rules)) yield return new("Rules", () => Rules(track)) { Icon = MenuIcons.About, Help = "Shows the rules again." };
        yield return new("Show popups", () => { track.Paused = !track.Paused; ShowCounts(track); }, Then.Stay) { Icon = MenuIcons.Screen, On = () => !track.Paused, Help = "Turn this off to hide them for a while." };
        if (Moments(track).Exists(p => !Behind(track, p))) yield return new("Reveal upcoming", () => _reveals = (track, !Reveals(track)), Then.Stay) { Icon = MenuIcons.Next, On = () => Reveals(track), Help = "Shows what the moments ahead are about. This can give away what happens." };
        if (track.Tallies.Count > 0) yield return new("Counts", () => { }) { Icon = MenuIcons.Plus, Sub = () => Counted(track), Help = "Correct a count with Left and Right." };
        if (track.Change is not null)
            yield return new("Change", () => { }) { Icon = Pen, Write = () => new("Such as: make it harder, or count every door", "", Asked) { Empty = "What should be different?", Enter = "Send", Most = 200 }, Help = "Say what should be different, and the assistant changes it." };
        foreach (var item in track.Menu?.Invoke() ?? []) yield return item;

        string? Asked(string words)
        {
            if (words.Trim() is not { Length: > 0 } wish) return "Write something first.";
            window.Dispatcher.BeginInvoke(() => { window.Escape.Close(); track.Change?.Invoke(wish); });
            return null;
        }
    }
    private const string Pen = "M4 20L5 15.500 16 4.500 19.500 8 8.500 19ZM13.500 7L17 10.500";

    private IEnumerable<MenuItem> List(Track track)
    {
        var all = Moments(track);
        var next = all.FindIndex(p => !Behind(track, p));
        if (next < 0) next = all.Count;
        var (past, coming) = (all[Math.Max(0, next - InList)..next], all[next..Math.Min(all.Count, next + InList)]);
        if (past.Count > 0) yield return MenuItem.Heading("Until now");
        foreach (var p in past) yield return Line(p, p == past[^1]);
        if (coming.Count > 0) yield return MenuItem.Heading("Coming up");
        foreach (var p in coming) yield return Line(p, false);

        MenuItem Line(Popup p, bool last) => new(TitleMenus.Short(p.Text.Length > 0 && (Behind(track, p) || Reveals(track)) ? p.Text : Says(track, p).Text), () => { }, Current: last) { Value = () => Ui.Time((long)p.At.TotalMilliseconds), Sub = () => Acts(track, p) };
    }

    private IEnumerable<MenuItem> Counted(Track track) => track.Tallies.Select(t => new MenuItem(t.Name, () => { }, Then.Stay)
    {
        Icon = MenuIcons.Plus, Value = () => $"{track.Total(t.Name)}", Help = "Left takes one away, Right adds one.",
        Adjust = by => { if (track.Total(t.Name) + by >= 0) track.Count(t.Name, by); },
    });

    /// <summary>Once the menu is gone, for nothing is shown under it.</summary>
    private async void Rules(Track track)
    {
        if (track.Items.All.Select(a => a.Popup).LastOrDefault(p => p.Kind == PopupKind.Rules) is not { } rules) return;
        track.Paused = false;
        for (var until = Environment.TickCount64 + 5000; !Free(true) && Environment.TickCount64 < until;) await Task.Delay(50);
        track.Show(rules);
    }
}
