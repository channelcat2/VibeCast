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
        PlexItem full;
        try { full = item.IsPlayable ? await shell.Titles.Get(item.RatingKey) ?? item : item; }
        catch (Exception e) when (Errors.IsNetwork(e)) { full = item; }
        var items = new List<MenuItem>();
        if (item.IsPlayable)
        {
            items.Add(new(item.ViewOffset > 0 ? $"Resume from {Ui.Time(item.ViewOffset)}" : "Play", () => shell.Play(item), Then.Leave));
            if (item.ViewOffset > 0) items.Add(new("Play from the start", () => shell.Play(item, true), Then.Leave));
            if (MediaChoice.Best(full) is { } c)
            {
                if (c.Subtitles.Count > 0) items.Add(new($"Subtitles: {Short(c.CurrentSubtitle?.Label ?? "Off")}  ›", () => Subtitles(shell, full, at, changed), Then.Open));
                if (c.Audio.Count > 1) items.Add(new($"Audio: {Short(c.CurrentAudio?.Label)}  ›", () => Audio(shell, full, at, changed), Then.Open));
            }
        }
        if (item.Type == "episode" && item.GrandparentRatingKey is { } show)
            items.Add(new("All episodes", () => shell.Open(new ShowScreen(shell, show, item.GrandparentTitle ?? "", item.ParentIndex)), Then.Leave));
        else if (item.Type != "episode") items.Add(new(item.Type == "movie" ? "Details" : "Episodes", () => Details.Open(shell, item), Then.Leave));
        items.Add(new(item.IsWatched ? "Mark unwatched" : "Mark watched", async () =>
        {
            try { await shell.Server.SetWatchedAsync(item, !item.IsWatched); }
            catch (Exception e) when (Errors.IsNetwork(e)) { return; }
            shell.Titles.Forget(item.RatingKey);
            changed();
        }));
        items.Add(new("VibeCast menu", shell.OpenMenu, Then.Open));
        shell.ShowMenu(at, items, item.Type == "episode" ? item.Title : item.DisplayTitle);
    }

    public static string Short(string? label) => label is null ? "" : label.Length > 22 ? label[..21].TrimEnd() + "…" : label;

    public static void Audio(IShell shell, PlexItem full, Point? at, Action changed)
    {
        if (MediaChoice.Best(full) is not { } c) return;
        shell.ShowMenu(at, c.Audio.Select(s => new MenuItem(s.Label, () => Pick(shell, c, s.Id, null, changed), Current: s == c.CurrentAudio)), "Audio");
    }

    public static void Subtitles(IShell shell, PlexItem full, Point? at, Action changed)
    {
        if (MediaChoice.Best(full) is not { } c) return;
        shell.ShowMenu(at, c.Subtitles.Select(s => new MenuItem(s.Label, () => Pick(shell, c, null, s.Id, changed), Current: s == c.CurrentSubtitle))
            .Prepend(new("Off", () => Pick(shell, c, null, "0", changed), Current: c.CurrentSubtitle is null)), "Subtitles");
    }

    private static async void Pick(IShell shell, MediaChoice c, string? audio, string? subtitle, Action changed)
    {
        try { await shell.Server.SelectStreamAsync(c.Part, audio, subtitle); }
        catch (Exception e) when (Errors.IsNetwork(e)) { return; }
        // The player reads the choice from Plex when the film starts. This copy is for the labels.
        foreach (var s in audio is not null ? c.Audio : c.Subtitles) s.Selected = s.Id == (audio ?? subtitle);
        changed();
    }

    /// <summary>Everything there is to read about a title.</summary>
    public static StackPanel About(PlexItem i, double width)
    {
        var s = Ui.Stack(Ui.Label(i.Type == "episode" ? i.Title : i.DisplayTitle, 40, bold: true, maxWidth: width), Ui.Label(Showcase.Meta(i), 21, Ui.Dim, maxWidth: width).Margin(0, 8, 0, 0));
        if (!string.IsNullOrEmpty(i.Tagline)) s.Children.Add(Ui.Label(i.Tagline, 23, Ui.Accent, maxWidth: width).Margin(0, 20, 0, 0));
        s.Children.Add(Ui.Label(i.Summary is { Length: > 0 } t ? t : "Plex has no description for this title.", 24, maxWidth: width).Margin(0, 20, 0, 0));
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

    public AboutScreen(IShell shell, PlexItem item)
    {
        var back = new Showcase(shell, 0, false);
        Children.Add(back);
        Children.Add(_text = new ScrollViewer
        {
            Content = TitleMenus.About(item, 1100).Margin(70, 70, 70, 70), VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false,
        });
        Loaded += (_, _) => back.Show(item, null);
    }

    public override bool OnNav(Nav key) => TitleMenus.Read(_text, key);
}
