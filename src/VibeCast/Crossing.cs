using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// From the video of one app to that of another. A still picture of the old one lies over the window while the apps change under it. It melts into the
/// picture and the name of the next one, and those melt into the video once it plays. The home page is never seen on the way.
/// </summary>
public partial class MainWindow
{
    /// <summary>The turn in which a film ends only to make way for another app.</summary>
    private int _crossing;
    /// <summary>The turn in which the party opened something here. Nobody has to go back to it while it loads.</summary>
    private int _partys;

    /// <summary>An app or a film is in front, and not the home page. A film that was opened from there still counts the home page as its own.</summary>
    private bool InApp => !_atHome || _playback.Active;

    /// <summary>What the window shows now stays over it, whatever comes under it. Null when there is no picture: then the next thing simply comes.</summary>
    private Homeward? Hold()
    {
        var way = LeaveBehind();
        _owed = false; // Whatever comes sets the screen and the sound for itself.
        return way;
    }

    /// <summary>The film ends, if one is on.</summary>
    /// <param name="crosses">Another app comes right after it, or the home page, and a still picture lies over everything until then.</param>
    /// <param name="home">It is the home page. The screen changes only once that is there.</param>
    private async Task StopFor(bool crosses, int turn, bool home = false)
    {
        if (!crosses) { await _playback.Stop(!_atHome); return; }
        _crossing = turn;
        try { await _playback.Stop(true, true, home); }
        finally { if (_crossing == turn) _crossing = 0; }
    }

    private void LetGo(Homeward? way) { if (way is not null && _homeward == way) EndHomeward(); }

    /// <summary>The still picture melts into what has come under it.</summary>
    /// <param name="after">What is under it needs so long to be there.</param>
    private async Task Unveil(Homeward? way, int after = 0, int ms = 260)
    {
        if (way is null) return;
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        await Drawn();
        if (after > 0) await Task.Delay(after);
        if (_homeward != way) return;
        try
        {
            way.Glide.Fade(1, 0, ms);
            await Task.Delay(ms + 30);
        }
        catch (COMException e) { VlcEngine.Log("crossing: " + e.Message); }
        LetGo(way);
    }

    private static async Task<ImageSource?> Art(ImageLoader from, string key) => await from.LoadAsync(key, 1920, CancellationToken.None);

    /// <summary>From an app straight to a film of Plex. Afterwards everything is as if it had been opened from the home page.</summary>
    /// <param name="still">Whether it is still wanted.</param>
    private async Task CrossTo(PlexItem item, bool fromStart, Func<bool> still)
    {
        while (_starting || _playback.Ending) await Task.Delay(15); // The one before may just be on its way, when somebody chooses quickly.
        if (_closing || !still()) return;
        if (_playback.Active) { await _playback.GoOnWith(item, fromStart); return; }
        _starting = true;
        try
        {
            _partys = ++_turn;
            _backToPage = false;
            _escape.Close();
            Together.Panel.Close();
            _keyboard.Close();
            Together.Picked(Together.Of(item), fromStart ? 0 : item.ViewOffset);
            var way = Hold();
            _atHome = true;
            LeavePlugin(screen: false);
            _homeDepth = 0;
            _web.Leave();
            SoundBack(); // The film waits for that, so it begins now. The screen is set once it is known what the film needs.
            Preview.Stop();
            Uncover();
            StandStill();
            _zoom.Clear();
            _ui.Visibility = Visibility.Collapsed;
            // The bar of the player says its name.
            _home.Next(null, "", (item.Art ?? item.Thumb) is { } art ? Art(Images, PlexServer.ImagePath(art, 1920, 1080)) : null);
            TakeKeys(); // Back must work while it loads.
            _ = Unveil(way);
            _leftAt = null;
            Sounds.Stop();
        }
        finally { _starting = false; }
        await _playback.Play(Server, item, fromStart);
    }
}
