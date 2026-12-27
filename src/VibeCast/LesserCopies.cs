using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Follows the films whose upgrade to 4K was started in this VibeCast. When no 4K copy is found but another one that is better than theirs, it asks whether
/// that will do, as soon as there is room for a question. Who answers it on the page of the title or in Discord isn't asked here any more.
/// </summary>
internal sealed class LesserCopies(MainWindow window)
{
    /// <summary>So long it is followed. The plugin itself stops telling of it after a month.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromDays(30);
#if DEBUG
    private static readonly TimeSpan Pace = Dev.Size is null ? TimeSpan.FromMinutes(1) : TimeSpan.FromSeconds(1); // A test copy need not wait.
#else
    private static readonly TimeSpan Pace = TimeSpan.FromMinutes(1);
#endif
    /// <summary>What has nothing to ask yet is looked at again after so long.</summary>
    private static readonly TimeSpan Again = 5 * Pace;

    private readonly DispatcherTimer _timer = new() { Interval = Pace };
    private readonly Dictionary<int, DateTime> _looked = [];
    private bool _looking;
    private Dictionary<int, DateTime> Awaited => window.Settings.Awaited4K;

    public void Begin()
    {
        _timer.Tick += (_, _) => Look();
        _timer.Start();
    }

    /// <summary>An option of the plugin was chosen.</summary>
    public void Ordered(string type, int id, string option)
    {
        if (type != "movie") return;
        if (option is "movie-4k" or "movie-ultra-quality") Awaited[id] = DateTime.UtcNow;
        else if (!(option is "instead" or "keep") || !Awaited.Remove(id)) return;
        _looked.Remove(id);
        window.Settings.Save();
    }

    private async void Look()
    {
        if (_looking || Awaited.Count == 0 || window.Downloads is not { } from || !window.Upkeep.Room) return;
        _looking = true;
        try
        {
            var all = Awaited;
            var on = (await from.ProgressAsync()).Items.Where(p => p.Type == "movie").ToLookup(p => p.Id);
            var now = DateTime.UtcNow;
            // What is no longer listed has come or was given up. One that was only just ordered may not be listed yet.
            var over = all.Where(a => now - a.Value > Longest || !on.Contains(a.Key) && now - a.Value > TimeSpan.FromMinutes(5)).Select(a => a.Key).ToList();
            foreach (var id in over) all.Remove(id);
            if (over.Count > 0) window.Settings.Save();
            foreach (var id in all.Keys.Where(id => on[id].Any(p => p.Stage == "stalled") && (!_looked.TryGetValue(id, out var last) || now - last > Again)).ToList())
            {
                _looked[id] = now;
                var title = await from.TitleAsync("movie", id);
                if (!OwnCopies.Asks(title.Options)) continue; // Not looked up yet, nothing else there, or answered elsewhere.
                if (!window.Upkeep.Room || all != Awaited || window.Downloads != from) { _looked.Remove(id); return; } // Somebody pressed something meanwhile, or somebody else watches now.
                Ask(from, title, OwnCopies.Instead(title.Options)!);
                return;
            }
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
        finally { _looking = false; }
    }

    private void Ask(IDownloadSource from, FoundTitle film, DownloadOption lesser)
    {
        Awaited.Remove(film.Id); // Asked once. The page of the title goes on offering it.
        window.Settings.Save();
        window.Preview.Stop(); // A video window would lie over the question.
        Sounds.Play(Cue.Home);
        var sought = OwnCopies.Sought(film.Options);
        window.Escape.Open(null, () => { }, () =>
        [
            new MenuItem(lesser.Label, () => Answer(from, film, lesser.Id)) { Icon = MenuIcons.Update, Help = $"It replaces the copy in Plex when its download finishes. The search for {sought} ends, and you can start it again at any time." },
            new MenuItem($"Keep looking for {sought}", () => Answer(from, film, "keep")) { Icon = MenuIcons.Clock, Help = $"{from.Name} downloads it as soon as there is a copy. Until then you keep the one you have." },
        ], $"No {sought} copy found", window.Card(film.ToItem(), "There is a better one than yours.", 0));
    }

    private async void Answer(IDownloadSource from, FoundTitle film, string option)
    {
        string? wrong;
        try { wrong = await from.ActAsync("movie", film.Id, option); }
        catch (Exception e) when (Errors.IsNetwork(e)) { wrong = from.Why(e); }
        window.Together.Note.Show(null, film.Title, wrong ?? (option == "keep" ? $"{from.Name} keeps looking" : "Looking for the better copy"), wrong is null ? MenuIcons.Check : MenuIcons.About);
    }
}
