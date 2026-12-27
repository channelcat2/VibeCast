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

/// <summary>What the buttons of a controller do.</summary>
public sealed partial class MainWindow
{
    /// <summary>Asked on the thread that reads controllers.</summary>
    private bool _padsOn => TakesDevices && (Settings.PadsMove || _pads.Shown);
    private bool _fromPad;
    private object? _padBy; // Who gave the last press, and when it was done.
    private long _padAt;
    private PadInfo? _lastPad;
    internal PadHints PadHints => _padHints;
    internal Controllers Pads => _pads;

    /// <summary>The plugin that reads controllers itself, while the page in front is its own. It steers there, for only it knows what a game or its pages need.</summary>
    private RunningPlugin? PadPlugin => Together.Steers || _playback.Active || _web.Active || _home.Covering || Page is not { } page ? null : Plugins.Running.FirstOrDefault(r => r.ReadsPads && r.Made(page));

    /// <summary>What the buttons would be for now, for the line that says so.</summary>
    internal PadHints.Place PadPlace => _closing || _escape.IsOpen || Trying.IsOpen || Over.IsOpen || Carded || Typing || _home.Covering || _home.Moving || _home.Telling || _opening.Arriving || _playback.Ending || Voice.IsOpen ? PadHints.Place.None
        : _playback.Active ? _playback.TracksOpen ? PadHints.Place.None : PadHints.Place.Film : _web.Active ? PadHints.Place.Web
        : PadPlugin is not null || Page is { Busy: true } or PinScreen or WriteScreen or SearchScreen or DiscoverScreen or StoreScreen or CranePage || Flight is not null ? PadHints.Place.None : PadHints.Place.Page;

    /// <summary>
    /// Runs a press, unless it is not this one's turn. The plugin and VibeCast see the same press at nearly the same time. When it opens or closes a
    /// page of the plugin, the turn changes in between, and the other one would press again on the new page.
    /// </summary>
    private void Pad(object by, Action press)
    {
        if (PadPlugin is { } p ? by != p : by is RunningPlugin) return;
        if (_padBy is not null && _padBy != by && Environment.TickCount64 - _padAt < 150) return;
        _fromPad = true;
        try { press(); }
        finally { (_fromPad, _padBy, _padAt) = (false, by, Environment.TickCount64); }
    }

    internal void OnPluginPad(RunningPlugin plugin, Nav key)
    {
        if (InHand.With != Hand.Controller) InHand.Take(Hand.Controller, (_lastPad ?? _pads.All.FirstOrDefault())?.Style ?? PadStyle.Other);
        if (key == Nav.Escape && _escape.IsOpen && _escape.OpenedAgo < 300) return; // The press that has just opened it, heard a second time.
        // Until this very moment VibeCast did not know that the plugin reads them, but it has read them itself all along.
        if (Settings.PadsMove || PadPlugin == plugin) Pad(plugin, () => Dispatch(key));
        else { _fromPad = true; try { Dispatch(key); } finally { _fromPad = false; } }
    }

    internal void OnPad(PadInfo pad, PadButton b)
    {
        if (_closing || _pads.Trying || Saver.On && RemoteActions.Wake()) return;
        if (!Settings.PadsMove) return; // Only shown in the settings.
        if (b == PadButton.South && !InGame) _steam.Chosen();
        if (b == PadButton.Guide && !(pad.Unsure && PadPlace == PadHints.Place.Page))
        {
            _lastPad = pad;
            InHand.Take(Hand.Controller, pad.Style);
            OnLogo();
            return;
        }
        _lastPad = pad;
        InHand.Take(Hand.Controller, pad.Style);
        if (Reacts(b)) return;
        if (b == PadButton.View && PadPlugin is not null && !InGame && !_escape.IsOpen) { View(); return; } // The pages of a plugin have no use for it.
        if (PadPlugin is null && Page is { Busy: true } && KeyPage is not null) return; // It is in the middle of something and has not said what controllers are to it.
        Pad(this, () =>
        {
            if (RemoteActions.Wake()) return;
            if (pad.Unsure && PadPlace == PadHints.Place.Page) { AskPad(pad, true); return; }
            Do(b);
            // The first time it makes a window, which held up the very movement that was asked for. So it waits until that is through.
            Dispatcher.BeginInvoke(_padHints.Look, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        });
    }

    /// <summary>
    /// The button with the logo: the menu of a game while one is played, and the home page from everywhere else. A plugin may hear the same press, and
    /// a game usually opens its menu by itself, but not every controller tells it. So this only does what has not happened by then.
    /// </summary>
    private async void OnLogo()
    {
        if (RemoteActions.Wake() || _opening.Arriving) { _opening.Skip(); return; }
        if (RemoteActions.Trying) { Dispatch(Nav.Back); return; }
        var aimed = Together.Aim.IsOn; // Then the button only puts that away.
        Together.Aim.Stop();
        if (OverGame.Press()) return;
        if (!InGame) { (_padBy, _padAt) = (this, Environment.TickCount64); PressHome(isDown: () => _pads.LogoHeld, there: !aimed); return; }
        await GameMenu();
        // It is there already, and goes again when the button is held.
        if (Together.Party is not null && InGame) MenuHold.Down(() => { }, ms: 400, isDown: () => _pads.LogoHeld, held: BackToParty);
    }

    private async Task GameMenu()
    {
        if (_escape.OpenedAgo < 300 || _padBy is RunningPlugin && Environment.TickCount64 - _padAt < 150) return;
        if (!_escape.IsOpen)
        {
            var page = Page;
            await Task.Delay(200);
            if (_escape.IsOpen || _closing || page != Page || !InGame) return;
        }
        (_fromPad, _padBy, _padAt) = (true, this, Environment.TickCount64);
        // Over the game lies a page of its own, such as the one of its saves. Behind that is the menu.
        try { Dispatch(Page is { Busy: true } || _escape.IsOpen ? Nav.Escape : Nav.Back); }
        finally { _fromPad = false; }
    }

    /// <summary>A film or a game is what lies under the menu.</summary>
    internal bool PictureUnder => _playback.Active || InGame;
    /// <summary>The same for the video of an app that can have a filter.</summary>
    internal bool VideoUnder => PictureUnder || _web.App is { } app && WebHost.CanFilter(app);
    /// <summary>A game is played, and nothing but a page or menu of its own lies over it.</summary>
    internal bool InGame => !_atHome && !_playback.Active && !_web.Active && _stack.Any(p => p.Busy);

    /// <summary>
    /// Asks which controller it really is. The adapter can't report which controller is paired, so somebody has to, once. Closing the question the first time
    /// leaves it at what it says, and it is not asked again.
    /// </summary>
    internal void AskPad(PadInfo pad, bool first)
    {
        PadStyle[] all = [PadStyle.PlayStation5, PadStyle.PlayStation4, PadStyle.PlayStation3, PadStyle.Xbox, PadStyle.Xbox360, PadStyle.Switch, PadStyle.Other];
        void Say(PadStyle? s)
        {
            if (s is { } style) Settings.PadLooks[pad.Kind] = style;
            else Settings.PadLooks.Remove(pad.Kind);
            Settings.Save();
            PadLooks.Set(Settings.PadLooks);
        }
        if (first) Say(pad.Own);
        _escape.Open(null, () => { }, () =>
        [
            .. all.Select(s => new MenuItem(s == PadStyle.Other ? "Other controller" : PadPicture.NameOf(s), () => Say(s), Current: PadLooks.Chosen(pad.Kind) && !first && pad.Style == s) { Radio = true }),
            new("Detect automatically", () => Say(null), Current: !PadLooks.Chosen(pad.Kind)) { Radio = true, Value = () => PadPicture.NameOf(pad.Own) },
        ], "Select controller type", new MenuCard("Select controller type", first ? "The adapter can't report which controller is paired" : pad.Name,
            Mark: size => MenuIcons.Draw(MenuIcons.Pad, size, System.Windows.Media.Brushes.White), Fill: Ui.PanelHigh));
    }

    /// <summary>Somebody else is in the party, and nothing lies over what is on.</summary>
    internal bool MayReact => Together.CanReact && !Typing && Free;
    /// <summary>The same buttons lead to the party in a game while nobody else is there.</summary>
    internal bool MayGather => InGame && Together.There && !Together.CanReact && !Typing && Free;
    private bool Free => !_closing && !_escape.IsOpen && !Trying.IsOpen && !Over.IsOpen && !Carded && !_home.Covering && !_opening.Arriving && !_playback.Ending && !Voice.IsOpen;
    /// <summary>The characters can be clicked: nothing lies over them.</summary>
    /// <summary>What is on. When that changes, nobody aims at it any more.</summary>
    internal (bool, bool, object?, object?, bool) Scene => (_atHome, _playback.Active, _web.App, _plugin, InGame);
    internal bool MayAim => Together.CanReact && Free && !Typing && WindowState != WindowState.Minimized;
    internal bool MayTouch => !Together.Aim.IsOn && Together.CanReact && Free && !Together.Quick.IsOpen && !Together.Talk.IsOpen && WindowState != WindowState.Minimized;

    /// <summary>What became of a reaction or a message, never what it was, for when it is said that they don't work.</summary>
    internal void PartyLog(string what) => _keyLog.Say("Party: " + what);

    private System.Windows.Threading.DispatcherTimer? _reacts;
    /// <summary>
    /// Brings up the emojis for the party, or closes them. Whoever asks for them gets them or is told why not: what is just opening is waited for, and
    /// a menu makes way.
    /// </summary>
    internal void React()
    {
        if (!Together.There || _closing) return;
        _lastInput = Environment.TickCount64;
        _reacts?.Stop();
        if (Together.Aim.IsOn) { Together.Aim.Stop(); return; }
        if (Together.Quick.IsOpen) { Together.Quick.Close(); return; }
        if (!Together.CanReact)
        {
            if (InGame && _escape is { IsOpen: true, Asks: false }) _escape.Close();
            if (MayGather) Together.Press(); else Together.Alone();
            return;
        }
        if (_escape is { IsOpen: true, Asks: false }) _escape.Close();
        if (Together.Talk.IsOpen) Together.Talk.Close();
        if (MayReact) { if (!Together.Answer()) Together.OpenQuick(); return; }
        PartyLog($"reactions have to wait for {Taker}");
        var until = Environment.TickCount64 + 5000;
        _reacts = new(TimeSpan.FromMilliseconds(100), System.Windows.Threading.DispatcherPriority.Background, (_, _) =>
        {
            if (!MayReact && Environment.TickCount64 < until) return;
            _reacts!.Stop();
            if (MayReact) Together.OpenQuick(); else PartyLog($"reactions didn't open because of {Taker}");
        }, Dispatcher);
    }

    /// <summary>What a press of the Menu button and holding it have in common.</summary>
    internal MenuHold MenuHold { get; }

    /// <summary>
    /// The Menu button is held: the emojis come up over whatever is on, and a menu makes way for them. False without anybody to see them, and then it is
    /// the same as a press.
    /// </summary>
    private bool HoldMenu()
    {
        if (!Together.CanReact || !MakeWay()) return false;
        React();
        return true;
    }

    /// <summary>Whatever lies over the page or the film goes, for the party. False while something does that has to stay.</summary>
    private bool MakeWay()
    {
        if (_closing || Aside || RemoteActions.Trying || OverGame.Open || OverGame.HasScreen || OverGame.Moving || _escape is { IsOpen: true, Asks: true } || _keyboard.IsOpen
            || Trying.IsOpen || Over.IsOpen || Carded || _home.Covering || _opening.Arriving || _playback.Ending || Voice.IsOpen) return false;
        _lastInput = Environment.TickCount64;
        Pointer.Hide();
        Preview.Stop();
        _home.PutDown();
        Together.Aim.Stop();
        if (_escape.IsOpen) _escape.Close();
        return true;
    }

    private long _stickAt;
    private PadButton _stick;
    /// <summary>
    /// A stick that is pressed in brings up the emojis, and in a game, which may use each of them, both together. From then on the buttons choose one,
    /// also over a game, which leaves them alone until that is over.
    /// </summary>
    private bool Reacts(PadButton b)
    {
        if (Together.Aim.IsOn) { _lastInput = Environment.TickCount64; Together.Aim.OnPad(b); return true; }
        if (b is (PadButton.LeftStick or PadButton.RightStick) && (Together.Quick.IsOpen || MayReact || MayGather || Together.Party is not null && Free && !Typing))
        {
            var (now, both) = (Environment.TickCount64, _stick != b && Environment.TickCount64 - _stickAt < 250);
            (_stick, _stickAt) = (b, both ? 0 : now);
            if (!InGame && b == PadButton.LeftStick || InGame && both || Together.Quick.IsOpen && !both) React(); // Both at once are one press, not one to open it and one to close it.
            return !InGame && b == PadButton.LeftStick;
        }
        if (Together.Quick.IsOpen && b == PadButton.View) { Together.OpenPanel(); return true; }
        // The plugin that reads controllers leaves them alone while the messages lie over its game, so they are taken here, also for a menu over them.
        if (InGame && Together.Talk.IsOpen && !_escape.IsOpen && !Voice.IsOpen && Together.Talk.OnPad(b)) { _lastInput = Environment.TickCount64; return true; }
        if (InGame && Together.Talk.IsOpen)
        {
            if (b switch
                {
                    PadButton.Up => Nav.Up, PadButton.Down => Nav.Down, PadButton.Left => Nav.Left, PadButton.Right => Nav.Right, PadButton.South => Nav.Select, PadButton.East => Nav.Back, PadButton.West => Nav.PlayPause, PadButton.Menu => Nav.Escape,
                    _ => (Nav?)null,
                } is { } way) Dispatch(way);
            return true;
        }
        if (!Together.Quick.IsOpen) return false;
        _lastInput = Environment.TickCount64;
        if (b switch
            {
                PadButton.Up => Nav.Up, PadButton.Down => Nav.Down, PadButton.Left => Nav.Left, PadButton.Right => Nav.Right, PadButton.South => Nav.Select,
                PadButton.East or PadButton.Menu or PadButton.View => Nav.Back, _ => (Nav?)null,
            } is { } nav) Together.Quick.OnNav(nav);
        return true;
    }

    /// <summary>What a note offers, and else the same as the Menu button beside it.</summary>
    private void View()
    {
        _lastInput = Environment.TickCount64;
        if (!_escape.IsOpen && Together.Note is { IsOpen: true } note && note.Use()) return;
        Dispatch(Nav.Escape);
    }

    /// <summary>Held, the Menu button of a controller brings up the emojis, as on a remote.</summary>
    private void HoldStart() => MenuHold.Down(() => { _fromPad = true; try { Dispatch(Nav.Escape); } finally { _fromPad = false; } }, isDown: () => Pads.Holding);

    private void Do(PadButton b)
    {
        // A menu, a notice or the like lies over everything and only knows the plain moves.
        var over = _escape.IsOpen || Trying.IsOpen || Over.IsOpen || Carded || _home.Covering || _opening.Arriving || _playback.Ending || Voice.IsOpen;
        if (_escape.OnPad(b)) { _lastInput = Environment.TickCount64; return; }
        if (!over && Together.Talk.IsOpen && Together.Talk.OnPad(b)) { _lastInput = Environment.TickCount64; return; }
        if (!over && _keyboard.IsOpen && _keyboard.OnPad(b)) { _lastInput = Environment.TickCount64; return; }
        if (!over && (KeyPage switch { SearchScreen s => s.OnPad(b), StepsScreen j => j.OnPad(b), ProfileScreen p => p.OnPad(b), WriteScreen t => t.OnPad(b), DiscoverScreen d => d.OnPad(b), _ => !Typing && Flight?.OnPad(b) == true })) { _lastInput = Environment.TickCount64; return; }
        var film = !over && _playback.Active && !_playback.TracksOpen && !Typing;
        if (!over && _web.Active && !Typing && b is PadButton.LeftShoulder or PadButton.RightShoulder)
        {
            _lastInput = Environment.TickCount64;
            _web.OnShoulder(b == PadButton.RightShoulder);
            return;
        }
        if (!InGame && b == PadButton.View && (_escape.IsOpen || !over && !Typing)) { View(); return; }
        if (!InGame && b == PadButton.Menu && !over && !Typing && Together.CanReact) { HoldStart(); return; }
        if (!over && b is PadButton.LeftTrigger or PadButton.RightTrigger && TabsShown) { _lastInput = Environment.TickCount64; StepTab(b == PadButton.LeftTrigger ? -1 : 1); return; }
        Nav? nav = b switch
        {
            PadButton.Up => Nav.Up, PadButton.Down => Nav.Down, PadButton.Left => Nav.Left, PadButton.Right => Nav.Right,
            PadButton.South => Nav.Select, PadButton.East => Nav.Back, PadButton.North => Nav.Menu, PadButton.West => Nav.PlayPause, PadButton.Menu => Nav.Escape,
            PadButton.LeftShoulder => film ? Nav.Rewind : Nav.PageUp, PadButton.RightShoulder => film ? Nav.Forward : Nav.PageDown,
            // In a film these go five minutes.
            PadButton.LeftTrigger when film => Nav.PageDown, PadButton.RightTrigger when film => Nav.PageUp,
            _ => null,
        };
        if (nav is { } n) Dispatch(n);
    }
}
