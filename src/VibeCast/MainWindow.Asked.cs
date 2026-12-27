using System.IO;
using System.Runtime.InteropServices;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What remotes, the voice and other programs ask for.</summary>
public sealed partial class MainWindow
{
    /// <summary>Another program has the screen: the window is minimized, or a page that belongs behind a game is behind it.</summary>
    internal bool Aside => WindowState == WindowState.Minimized || Page is { Behind: true } && !_playback.Active && !InFront;

    /// <summary>Brings the window to the front for a button press. False when another program has the screen and keeps it.</summary>
    public bool ComeForward(bool restore)
    {
        if (_closing || (Aside && !restore)) return false;
        if (restore) OverGame.Leave();
        if (_devSize is not null) return true;
        if (WindowState == WindowState.Minimized) WindowState = Fullscreen || !_wasMaximized ? WindowState.Normal : WindowState.Maximized;
        if (!IsActive) Activate();
        return true;
    }

    /// <summary>Pauses whatever plays.</summary>
    public void PauseAll()
    {
        if (_playback.Active) _playback.SetPaused(true);
        else if (_web.Active) _web.OnNav(Nav.Pause);
    }

    /// <summary>Pauses whatever plays, and gives back what makes it go on.</summary>
    public Action? HoldAll()
    {
        if (_escape is { IsOpen: true, Quick: false }) return null; // It has paused everything already. The quick menu has not.
        if (_playback.Active)
        {
            if (_playback.Paused) return null;
            _playback.SetPaused(true);
            return () => { if (_playback.Active) _playback.SetPaused(false); };
        }
        if (_web.App is not { } app) return null;
        _web.SetPaused(true);
        return () => { if (_web.App == app) _web.SetPaused(false); };
    }

    /// <summary>The kind of field the on-screen keyboard is open for, or null.</summary>
    public string? TypingInto => _keyboard.IsOpen ? _keyboard.Kind : null;
    /// <summary>The box somebody can type in now, which takes what is spoken. Null when there is none, and what is spoken is a search or a command.</summary>
    internal SpokenBox? TypingBox => _escape.IsOpen ? _escape.Box : _keyboard.IsOpen ? _keyboard.Box : _playback.Active ? null : SpokenBox.On(KeyPage ?? (_atHome ? _home.Sheet : null));

    /// <summary>Searches an app, or the one in use. From the home page that is Plex, or YouTube for somebody without Plex. Says what is wrong if it cannot.</summary>
    public async Task<string?> Search(string words, string? id)
    {
        id ??= _web.App?.Id ?? (_connected ? "plex" : "youtube");
        if (id != "plex")
        {
            var app = WebApp.All.First(a => a.Id == id);
            SwitchTo(app);
            for (var i = 0; i < 100 && _web.App != app; i++) await Task.Delay(50); // A film fades out first.
            await _web.Search(app, words);
            return null;
        }
        if (!_connected) return "VibeCast is not connected to Plex";
        if (await ToPages() is { } wrong) return wrong == Overtaken ? null : wrong; // Whoever opened something else needs no message.
        if (!_connected) return null;
        if (_atHome || _stack.Peek() is not SearchScreen) Open(new SearchScreen(this, false));
        ((SearchScreen)_stack.Peek()).Search(words);
        return null;
    }

    private const string Overtaken = "Something else was opened meanwhile";

    /// <summary>Leaves a film or an app for VibeCast's own pages, so that one of them can open. Says why that isn't possible, or null.</summary>
    internal async Task<string?> ToPages()
    {
        if (!Together.MayLeave()) return "The party is locked to the host";
        _escape.Close();
        _upkeep.Close();
        _welcome?.Close(true);
        _whoPage.Close(true);
        _keyboard.Close();
        var turn = ++_turn;
        if (_playback.Active) await _playback.Stop(!_atHome);
        if (_closing || turn != _turn || _stack.Count == 0) return Overtaken;
        if (_web.App is not null)
        {
            _atHome = false;
            _backToPage = false;
            FromUnder();
            ShowPlex();
        }
        return null;
    }

    /// <summary>The plugin whose app is open.</summary>
    private RunningPlugin? PluginHere() => _plugin is { } app ? Plugins.Running.FirstOrDefault(r => r.Apps.Contains(app)) : null;

    /// <summary>One page of the settings over the app that is open, for that app alone.</summary>
    private void OpenOver(string name)
    {
        if (name == "Profiles") Open(new AppSettingsScreen(name, new ProfilesScreen(this)));
        else if (name == "Accounts") Open(new AppSettingsScreen(name, OptionsPage.Accounts(this)));
        else if (PluginHere() is { } r && r.Manifest.Name == name) Open(new AppSettingsScreen($"{name} settings", SettingsScreen.OfPlugin(this, r)));
    }

    public void ShowSettings(string section)
    {
        // An app that asks for its own settings gets only those, so Back leads straight to it.
        if (!_atHome && PluginHere() is { } r && r.Manifest.Name == section && SettingsScreen.HasSection(r)) { OpenOver(section); return; }
        if (_atHome) _home.OpenSettings(section);
        else Open(new SettingsScreen(this).At(section));
    }

    public void ShowSettings() => OwnSettings();

    /// <summary>The settings, which everybody may open at any time, also while the party is locked to its host. What they follow goes on under them.</summary>
    private void OwnSettings(string? section = null)
    {
        if (Page is FollowScreen && !_web.Active && !_playback.Active) { Open(section is null ? new SettingsScreen(this) : new SettingsScreen(this).At(section)); return; }
        Together.Anyway(GoHome);
        if (section is null) _home.OpenSettings(); else _home.OpenSettings(section);
    }

    /// <summary>A page that is about whoever is here, and not about what there is to watch or play.</summary>
    private static bool IsOwn(Screen? s) => s is SettingsScreen or AppSettingsScreen or StepsScreen or WriteScreen or ChoicesScreen or ProfileScreen or ProfilesScreen or PartyStartScreen or PartySetupScreen
        or SignInScreen or PinScreen or MessageScreen or PluginsScreen or ControllersScreen or ReceiversScreen or RemotesScreen or ServerScreen or ThemePicker;

    /// <summary>The person here has something of their own open, such as the settings, or a menu. What comes from the party waits until it is closed.</summary>
    internal bool Occupied => _escape.IsOpen || Typing || Voice.IsOpen || !_playback.Active && !_web.Active && (_atHome ? _home.Sheet is not (null or PlanesScreen) : IsOwn(Page));

    /// <summary>The microphone button was pressed for the first time.</summary>
    public void OfferVoiceSearch()
    {
        if (_escape.IsOpen) _escape.Close();
        var resume = HoldAll();
        _escape.Open(null, () => resume?.Invoke(), () =>
        [
            new("Turn on voice search", () => { Settings.VoiceSearch = true; Settings.Save(); Speech.Fetch(); })
                { Icon = MenuIcons.Microphone, Help = "Downloads 190 MB once. Speech is processed on this PC and never sent anywhere. English only." },
            new("Not now", () => { }) { Icon = MenuIcons.Previous },
        ], "Voice search");
    }
}
