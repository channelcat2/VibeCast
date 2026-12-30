using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The lists a title offers before it plays: what to do with it, and its sound and subtitles.</summary>
public static class TitleMenus
{
    /// <summary>An area of a part of a page, in units of the window.</summary>
    public static Rect? InWindow(FrameworkElement e, Rect area) =>
        area.IsEmpty || !e.IsVisible || Window.GetWindow(e) is not MainWindow w || !w.Root.IsAncestorOf(e) ? null : e.TransformToAncestor(w.Root).TransformBounds(area);

    public static async void Open(IShell shell, PlexItem item, Point? at, Action changed)
    {
        if (item.Comes is not null) { shell.OpenMenu(); return; } // Nothing can be done with it yet.
        if (item.Found is not null) { Discover.Open(shell, item, false); return; } // Not in Plex: it has a page of its own.
        if (item.Catalog is { } c) { shell.Open(new FoundScreen(shell, c.Type == "show" ? "tv" : "movie", c.TmdbId ?? 0, null, c.ToItem(), false, c)); return; }
        PlexItem full;
        try { full = item.IsPlayable ? await shell.Titles.Get(item.RatingKey) ?? item : item; }
        catch (Exception e) when (Errors.IsNetwork(e)) { full = item; }
        shell.ShowMenu(at, Items, item.Type == "episode" ? "Episode" : item.Type == "movie" ? "Film" : "Series",
            shell.Card(item, item.Type == "episode" ? item.DisplaySubtitle : Showcase.Meta(full), item.Progress) with { Beside = high => { var one = new OneRating(20, high); one.Of(item); return one; } });

        IEnumerable<MenuItem> Items()
        {
            if (item.IsPlayable)
            {
                yield return new(item.ViewOffset > 0 ? $"Resume from {Ui.Time(item.ViewOffset)}" : "Play", () => shell.PlayNow(item), Then.Leave) { Icon = MenuIcons.Play };
                if (item.ViewOffset > 0) yield return new("Start over", () => shell.PlayNow(item, true), Then.Leave) { Icon = MenuIcons.Restart };
                if (MediaChoice.Best(full) is { } c)
                {
                    const string kept = "Plex remembers the choice for this title.";
                    if (c.Subtitles.Count > 0)
                        yield return new("Subtitles", () => { }) { Icon = MenuIcons.Subtitles, Value = () => Short(c.CurrentSubtitle?.Label ?? "Off"), Sub = () => SubtitleItems(shell, c, changed), Help = kept };
                    if (c.Audio.Count > 1)
                        yield return new("Audio", () => { }) { Icon = MenuIcons.Sound, Value = () => Short(c.CurrentAudio?.Label), Sub = () => AudioItems(shell, full, c, changed), Help = kept };
                }
            }
            foreach (var together in shell.Together.For(item.GuidUri is null ? full : item)) yield return together;
            foreach (var recommend in shell.Together.Recommend(item.GuidUri is null ? full : item)) yield return recommend;
            if (item.Type == "episode" && item.GrandparentRatingKey is { } show)
                yield return new("All episodes", () => shell.Open(new ShowScreen(shell, show, item.GrandparentTitle ?? "", item.ParentIndex)), Then.Leave) { Icon = MenuIcons.Episodes };
            else if (item.Type != "episode")
                yield return new(item.Type == "movie" ? "Details" : "Episodes", () => Details.Open(shell, item), Then.Leave) { Icon = item.Type == "movie" ? MenuIcons.About : MenuIcons.Episodes };
            yield return new("Watched", async () =>
            {
                try { await shell.Server.SetWatchedAsync(item, !item.IsWatched); }
                catch (Exception e) when (Errors.IsNetwork(e)) { return; }
                shell.Titles.Forget(item.RatingKey);
                changed();
            }) { Icon = MenuIcons.Check, On = () => item.IsWatched, Help = item.IsWatched ? "Turn off to mark as unwatched." : "Marks this as watched without playing it." };
            if (item.Progress > 0 && item.IsPlayable)
                yield return new("Remove from Continue Watching", async () =>
                {
                    try { await shell.Server.ForgetProgressAsync(item); }
                    catch (Exception e) when (Errors.IsNetwork(e)) { return; }
                    changed();
                }) { Icon = MenuIcons.Minus, Help = "Plex keeps your position. It reappears when you play it again." };
            if (shell is MainWindow { OwnsPlex: true })
                yield return new("Refresh metadata", async () =>
                {
                    try { await shell.Server.RefreshAsync(item); }
                    catch (Exception e) when (Errors.IsNetwork(e)) { shell.Together.Note.Show(null, "Couldn't refresh the metadata", "The Plex server isn't responding."); return; }
                    shell.Titles.Forget(item.RatingKey);
                    shell.Together.Note.Show(null, "Refreshing metadata", item.DisplayTitle);
                }) { Icon = MenuIcons.Reload, Help = "Downloads the description and pictures from the internet again." };
            yield return new("VibeCast menu", shell.OpenMenu, Then.Open) { Icon = MenuIcons.Logo, Help = "Other apps, settings and exit." };
        }
    }

    /// <summary>A title over a menu, which has room for more.</summary>
    public static string Called(string title) => title.Length > 80 ? title[..79].TrimEnd() + "…" : title;
    public static string Short(string? label) => label is null ? "" : label.Length > 22 ? label[..21].TrimEnd() + "…" : label;

    public static void Audio(IShell shell, PlexItem full, Point? at, Action changed)
    {
        if (MediaChoice.Best(full) is { } c) shell.ShowMenu(at, () => AudioItems(shell, full, c, changed), "Audio");
    }

    public static void Subtitles(IShell shell, PlexItem full, Point? at, Action changed)
    {
        if (MediaChoice.Best(full) is { } c) shell.ShowMenu(at, () => SubtitleItems(shell, c, changed), "Subtitles");
    }

    private static IEnumerable<MenuItem> AudioItems(IShell shell, PlexItem item, MediaChoice c, Action changed) =>
        c.Audio.Select(s => new MenuItem(s.Label, () => Pick(c.Audio, s.Id, shell.Server.SelectAudioAsync(item, c.Part, s), changed), Current: s == c.CurrentAudio) { Radio = true });

    private static IEnumerable<MenuItem> SubtitleItems(IShell shell, MediaChoice c, Action changed) =>
        c.Subtitles.Select(s => new MenuItem(s.Label, () => Pick(c.Subtitles, s.Id, shell.Server.SelectStreamAsync(c.Part, null, s.Id), changed), Current: s == c.CurrentSubtitle) { Radio = true })
            .Prepend(new("Off", () => Pick(c.Subtitles, "0", shell.Server.SelectStreamAsync(c.Part, null, "0"), changed), Current: c.CurrentSubtitle is null) { Radio = true });

    private static async void Pick(IReadOnlyList<PlexStream> tracks, string id, Task told, Action changed)
    {
        try { await told; }
        catch (Exception e) when (Errors.IsNetwork(e)) { return; }
        // The player reads the choice from Plex when the film starts. This copy is for the labels.
        foreach (var s in tracks) s.Selected = s.Id == id;
        changed();
    }

    /// <summary>Everything there is to read about a title.</summary>
    /// <param name="copies">How good the copies of a series are. A film says that of its file.</param>
    public static StackPanel About(IShell shell, PlexItem i, double width, string copies = "")
    {
        var meta = Ui.Label("", 21, Ui.Dim, maxWidth: width).Margin(0, 8, 0, 0);
        Showcase.Say(meta, i, shell);
        var s = Ui.Stack(Ui.Label(i.Type == "episode" ? i.Title : i.DisplayTitle, 40, bold: true, maxWidth: width), meta);
        if (!string.IsNullOrEmpty(i.Tagline)) s.Children.Add(Ui.Label(i.Tagline, 23, Ui.Accent, maxWidth: width).Margin(0, 20, 0, 0));
        s.Children.Add(Ui.Label(i.Summary is { Length: > 0 } t ? t : "Plex has no description for this title.", 24, maxWidth: width).Margin(0, 20, 0, 0));
        Line("Quality", copies);
        Line("Directed by", string.Join(", ", i.Director?.Select(d => d.Tag) ?? []));
        Line("With", string.Join("\n", i.Role?.Take(12).Select(r => string.IsNullOrEmpty(r.Role) ? r.Tag : $"{r.Tag} as {r.Role}") ?? []));
        if (MediaChoice.Best(i) is { } c)
        {
            Line("File", string.Join("  ·  ", c.Badges().Append($"{c.Media.Width}×{c.Media.Height}").Append(c.Media.VideoCodec?.ToUpperInvariant() ?? "").Where(x => x.Length > 0)));
            Line("Audio", string.Join("\n", c.Audio.Select(a => a.Label)));
            Line("Subtitles", string.Join("\n", c.Subtitles.Select(a => a.Label)));
        }
        return s;

        void Line(string head, string text)
        {
            if (text.Length == 0) return;
            s.Children.Add(Ui.Label(head, 19, Ui.Dim, true).Margin(0, 24, 0, 3));
            s.Children.Add(Ui.Label(text, 22, maxWidth: width));
        }
    }

    /// <summary>Up, Down and the page buttons move a text. False for any other key.</summary>
    public static bool Read(ScrollViewer text, Nav key)
    {
        if (key is not (Nav.Up or Nav.Down or Nav.PageUp or Nav.PageDown)) return false;
        text.ScrollToVerticalOffset(text.VerticalOffset + (key is Nav.Up or Nav.PageUp ? -1 : 1) * (key is Nav.Up or Nav.Down ? 140 : 800));
        return true;
    }
}

/// <summary>The whole description of a film or series.</summary>
public sealed class AboutScreen : Screen
{
    private readonly ScrollViewer _text;

    public AboutScreen(IShell shell, PlexItem item, string copies = "")
    {
        var back = new Showcase(shell, 0, false);
        Children.Add(back);
        Children.Add(_text = new ScrollViewer
        {
            Content = TitleMenus.About(shell, item, 1100, copies).Margin(70, 70, 70, 70), VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false,
        }.Smooth());
        Loaded += (_, _) => back.Show(item, null);
    }

    public override bool OnNav(Nav key) => TitleMenus.Read(_text, key);
}
