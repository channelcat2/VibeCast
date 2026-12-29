using VibeCast.Core;

namespace VibeCast;

/// <summary>Music of a plugin that goes on in the background, see <see cref="IMusic"/>. It makes way for everything else that can be heard.</summary>
public sealed partial class MainWindow
{
    private const int MusicRestMs = 2500;

    /// <summary>The format of the sound output while music plays. Never at the same time as surround or Atmos.</summary>
    internal HdrSwitch MusicOut { get; }

    private IEnumerable<IMusic> Musics => Plugins.Running.Select(p => p.Music).OfType<IMusic>();
    private Task _musicRests = Task.CompletedTask;
    private IMusic? _paused; // By the last button that was pressed, so the same button makes it go on.

    /// <summary>Something else with a sound begins. Done when no music can be heard and the output is as it was, or after a few seconds. At once without any music.</summary>
    internal Task MusicRests()
    {
        if (!_musicRests.IsCompleted) return _musicRests;
        var all = Plugins is null ? [] : Musics.ToList(); // It is asked before there are plugins, too.
        return _musicRests = all.Count == 0 && Settings.MusicToRestore is null ? Task.CompletedTask : Rest(all);
    }

    private async Task Rest(List<IMusic> all)
    {
        _paused = null;
        await Task.WhenAny(Task.WhenAll(all.Select(Quiet)), Task.Delay(MusicRestMs));
        await Task.WhenAny(MusicOut.Off(), Task.Delay(SurroundOut.PatienceMs));

        static async Task Quiet(IMusic music)
        {
            try { await music.Rest(); }
            catch (Exception e) { PluginManager.Log("music", $"it could not rest: {e.Message}"); }
        }
    }

    /// <summary>For <see cref="IPluginHost.UseMusicFormat"/>.</summary>
    internal async Task UseMusicFormat(bool on)
    {
        if (!on) { await MusicOut.Off(); return; }
        await _musicRests;
        if (_closing || Undisturbed || InGame || SurroundOut.Needed || Settings.AtmosToRestore is not null) return;
        await SurroundOut.End(); // It may only be lingering.
        if (!_closing && !Undisturbed && SurroundOutput.Default() is { } output) await Task.WhenAny(MusicOut.On(output), Task.Delay(SurroundOut.PatienceMs));
    }

    /// <summary>Its pages make no sound of their own.</summary>
    private bool MusicStaysIn(PluginApp app) => app.Id == DiscoverScreen.AppId || Plugins.Running.Any(p => p.Music is not null && p.Apps.Contains(app));

    /// <summary>A media button while music plays is meant for it, whatever page is on. Not the X of a controller, which has other uses there.</summary>
    private bool MusicTakes(Nav key)
    {
        if (key is not (Nav.PlayPause or Nav.Play or Nav.Pause or Nav.Stop or Nav.Next or Nav.Previous)) { _paused = null; return false; }
        if (_fromPad || Undisturbed || InGame) return false;
        return (Musics.FirstOrDefault(m => m.Playing) ?? _paused) is { } music && MusicPress(music, key);
    }

    /// <summary>The page has no use for a media button.</summary>
    private bool MusicPlays(Nav key) => key is Nav.PlayPause or Nav.Play or Nav.Pause or Nav.Stop or Nav.Next or Nav.Previous && !Undisturbed && !InGame
        && (Musics.FirstOrDefault(m => m.Playing) ?? _paused ?? Musics.FirstOrDefault()) is { } music && MusicPress(music, key);

    private bool MusicPress(IMusic music, Nav key)
    {
        var played = music.Playing;
        if (!music.Press(key)) return false;
        _paused = played && key is Nav.PlayPause or Nav.Pause ? music : null;
        return true;
    }

    /// <summary>The page of the music that plays is what people see, which then stays on as a film does.</summary>
    internal bool MusicInFront => !_atHome && !_playback.Active && !_web.Active && Page is { } page && Plugins.Running.Any(p => p.Music is { Playing: true } && p.Made(page));

    private bool _awakeForMusic;
    internal void AwakeForMusic()
    {
        if (MusicInFront == _awakeForMusic) return;
        _awakeForMusic = !_awakeForMusic;
        if (!_playback.Active) Displays.KeepAwake(_awakeForMusic);
    }

    /// <summary>What plays in the background, in the quick menu: the lines that its plugin has there. Not beside a video or a game, which has the sound.</summary>
    private BarSection? MusicSection(Func<MenuItem, MenuItem> wrap)
    {
        IEnumerable<MenuItem> Lines() => Plugins.Running.Where(p => p.Music is not null).SelectMany(p => p.Lines?.Invoke() ?? []).Select(wrap);
        if (_playback.Active || _web.App is not null || InGame || !Lines().Any()) return null;
        return new(MusicName, "Music", MusicIcon, () => new("Music", Lines().FirstOrDefault()?.Value?.Invoke() ?? "", BarCard.Tiles(() => Lines().Select(l => l with { Value = null }), [.. Lines().Select(l => l.Label)])), Lines().First()) { Tint = Green };
    }
    /// <summary>One press of Menu and one of OK pause it, for remotes without a button for that.</summary>
    private bool MusicFirst => Together.Party is null && Together.Invited is null && !Together.Waiting().Any() && Musics.Any(m => m.Playing) && MusicSection(i => i) is not null;
    private const string MusicName = "music";
    private const string MusicIcon = "M9 18A3 3 0 1 1 9 17.900V5L20 3V15.900A3 3 0 1 1 20 15.800M9 9L20 7";

    /// <summary>For checks.</summary>
    internal string TellMusic() => $"music playing={Musics.Any(m => m.Playing)} format={(SurroundOutput.Default() is { } output ? SurroundOutput.ReadMusic(output).On : "no output")} owed={Settings.MusicToRestore is not null} infront={MusicInFront}";
}
