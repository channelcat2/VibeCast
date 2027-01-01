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

/// <summary>Where a press goes, of the remote, the keyboard and the mouse.</summary>
public sealed partial class MainWindow
{
    internal void Dispatch(Nav key)
    {
        if (Saver.Wake()) return;
        if (!_fromPad && InHand.With == Hand.Controller) InHand.Take(Settings.RemoteLast ? Hand.Remote : Hand.Keyboard, holds: Settings.RemoteHolds); // From somewhere that doesn't say what it is.
        _lastInput = Environment.TickCount64;
        MenuHold.Up(); // Pressed just before this one.
        if (_closing || OverGame.Moving) return;
        _upkeep.Uncard();
        _keyLog.Took(Taker);
        OverGame.Pressed();
        Pointer.Hide();
        if (_opening.Arriving) { _opening.Skip(); return; }
        if (Voice.OnNav(key)) return;
        if (Together.Aim.IsOn && Together.Aim.OnNav(key)) return;
        if (key is Nav.Back or Nav.Escape) Together.Note.Close(); // Besides what it does otherwise.
        if (Together.Quick.IsOpen)
        {
            if (key == Nav.Menu) Together.OpenPanel(); // For a remote, which has no button for the party.
            else Together.Quick.OnNav(key);
            return;
        }
        if (key == Nav.Escape && RemoteActions.Trying) key = Nav.Back; // Ends the trying, and opens no menu.
        _hurry?.TrySetResult();
        (Page as CranePage)?.Rush();
        if (_webLeaves) EndHomeward(); // Keys must not go to a website that is on its way out.
        if (_playback.Ending)
        {
            _cut?.TrySetResult();
            if (!_left && !_filmLeft) return; // Nothing is on the screen that a key could be meant for.
        }
        else _cut?.TrySetResult();
        var inMenu = _escape.IsOpen || Typing || (!_web.Active && !_home.Covering);
        if (inMenu && key == Nav.Select) Sounds.Play(Cue.Select);
        else if (key == Nav.Escape || (inMenu && key == Nav.Back)) Sounds.Play(Cue.Back);
        if (key == Nav.Escape && !_escape.IsOpen && (Trying.OnNav(key) || Over.OnNav(key))) return;
        if (key == Nav.Escape)
        {
            Preview.Stop();
            _home.PutDown();
            if (_escape.IsOpen) _escape.Close();
            else if (_upkeep.List.IsOpen) _upkeep.List.Close();
            else if (_upkeep.Card.IsOpen) _upkeep.Card.Dismiss();
            else if (_welcome is { IsOpen: true }) _welcome.OnNav(key);
            else if (_whoPage.IsOpen) _whoPage.OnNav(key);
            else if (Together.Talk.IsOpen) Together.Talk.Close();
            else if (_keyboard.IsOpen) _keyboard.Close();
            else if (_playback.TracksOpen) _playback.OnNav(Nav.Back);
            else if (_web.Active || _playback.Active || Page?.OnEscape() != true) OpenEscape();
            return;
        }
        if (_escape.IsOpen) { _escape.OnNav(key); return; }
        if (Trying.OnNav(key) || Over.OnNav(key)) return;
        if (_upkeep.List.IsOpen) { _upkeep.List.OnNav(key); return; }
        if (_upkeep.Card.IsOpen) { _upkeep.Card.OnNav(key); return; }
        if (_welcome is { IsOpen: true }) { _welcome.OnNav(key); return; }
        if (_whoPage.IsOpen) { _whoPage.OnNav(key); return; }
        if (Together.Talk.IsOpen) { Together.Talk.OnNav(key); return; }
        if (_keyboard.IsOpen) { _keyboard.OnNav(key); return; }
        if (_home.Covering)
        {
            if (key != Nav.Back) return;
            if (_backToPage) BackToPage(); else GoHome(); // Changed their mind while it was loading.
            return;
        }
        if (_web.Active)
        {
            if (key == Nav.Menu) OfferTitleOrMenu();
            else _web.OnNav(key, _fromPad ? () => Pads.Holding : null);
            return;
        }
        // While it is on the television in the video store, there is nothing to do but to go on or back.
        if (_playback.Active && _stage is { } room && key != Nav.Back) { room.OnNav(key); return; }
        if (_playback.Active) { _playback.OnNav(key); return; }
        if (Together.TakesNav(key)) return;
        if (MusicTakes(key)) return;
        if (_atHome)
        {
            if (_home.OnNav(key) || !_fromPad && MusicPlays(key)) return;
            if (key == Nav.Back && Together.Corner.IsOpen) Together.Go(); // One step back is the film that was left.
            else if (key is Nav.Back or Nav.Menu) OpenEscape();
            return;
        }
        if (_barFocused)
        {
            if (key is Nav.PageUp or Nav.PageDown) { StepTab(key == Nav.PageUp ? -1 : 1); return; }
            var was = _bar.Index;
            if (_bar.OnNav(key)) { if (_bar.Index != was && _barFocused) FollowTab(); return; }
            if (key == Nav.Down) { SettleTab(); FocusBar(false); }
            else if (key == Nav.Back) GoHome();
            else if (key == Nav.Menu) OpenEscape();
            return;
        }
        if (_stack.Count == 0 || _stack.Peek().OnNav(key) || !_fromPad && MusicPlays(key)) return;
        if (key == Nav.Back) Back();
        else if (key == Nav.Menu) OpenEscape();
        else if (key == Nav.Up) FocusBar(true);
    }

    /// <summary>Tells the page in front that a button of a remote went down, if it wants to know how long that is held and nothing lies over it.</summary>
    /// <returns>What to do once it is let go. Null when the button goes its usual way.</returns>
    internal Action? GiveHeld(Nav key)
    {
        if (Together.Aim.Hold(key) is { } shines) { _lastInput = Environment.TickCount64; return shines; }
        if (RemoteActions.Trying || KeyPage is not { } page || Taker != page.GetType().Name || _playback.Ending || OverGame.Moving) return null;
        var plugin = page is StoreScreen store ? store.OnHeld : page is CranePage cranes ? cranes.OnHeld : Plugins.Running.FirstOrDefault(r => r.Held is not null && r.Made(page))?.Held;
        if (plugin is not { } takes || !takes(key, true)) return null;
        _lastInput = Environment.TickCount64;
        MenuHold.Up();
        _upkeep.Uncard();
        _keyLog.Took(Taker);
        Together.Note.Close();
        return () => { _lastInput = Environment.TickCount64; takes(key, false); };
    }

    /// <summary>Back, as Windows tells of it. When it comes from a remote that says itself how long it is held, a page may have it from there, now or in a moment.</summary>
    private async void BackByWindows()
    {
        if (Plugins.Running.Any(r => r.Held is not null))
        {
            await Task.Delay(40);
            if (_closing || RemoteActions.GaveBack) return;
        }
        Dispatch(Nav.Back);
    }

    /// <summary>
    /// Esc on a keyboard goes back one step, as Back does. Only on the home page, where nothing is left to go back from, does it bring up the menu.
    /// Unlike Backspace it never deletes what was typed.
    /// </summary>
    internal void OnEscapeKey()
    {
        if (_closing) return;
        Together.Note.Close();
        if (_opening.Arriving || _playback.Ending || Voice.IsOpen || RemoteActions.Trying) { Dispatch(Nav.Back); return; }
        if (Typing && !_escape.IsOpen && !Trying.IsOpen && !Over.IsOpen && !Carded) { Dispatch(Nav.Escape); return; } // Closes it.
        _escape.OnEscape();
        if (KeyPage?.OnEscape() == true)
        {
            // A game shows a menu of its own.
            _lastInput = Environment.TickCount64;
            Pointer.Hide();
            Sounds.Play(Cue.Back);
            return;
        }
        if (!_web.Active || _home.Covering || _escape.IsOpen) { Dispatch(Nav.Back); return; }
        Keyboard.Focus(this); // Until the key is up. The browser would take its release as leaving full screen.
        _lastInput = Environment.TickCount64;
        Pointer.Hide();
        _web.OnEscape();
        _web.FocusPage();
    }

    /// <summary>Starts a search with what was typed on a page that has no other use for letters.</summary>
    internal void TypeToSearch(string text)
    {
        if (Page is SearchScreen open) { open.OnText(text); return; }
        var search = new SearchScreen(this, true);
        Open(search);
        search.OnText(text);
    }

#if DEBUG
    /// <summary>For checks: where the focus is.</summary>
    internal string Keys => $"bar={_barFocused} pages={_stack.Count} writing={Writing} " + (_atHome ? _home.Where : KeyPage is BoardScreen b ? b.Where : "");
#endif

    /// <summary>A key for a menu, which means something else when it is held.</summary>
    private void HoldKey(Key key, Nav press)
    {
        if (_web.Active) Keyboard.Focus(this); // The browser would open a menu of its own when the key is let go.
        MenuHold.Down(() => Dispatch(press), KeyInterop.VirtualKeyFromKey(key));
    }

    /// <summary>Whether somebody is writing on a real keyboard, so that Space is a space and not OK.</summary>
    private bool Writing => _escape.IsOpen ? _escape.Writing : (Together.Talk.IsOpen ? Together.Talk.Writing : _keyboard.IsOpen ? _keyboard.Real : (KeyPage ?? (_atHome ? _home.Sheet : null)) is { Writing: true });

    /// <summary>The home page itself, with nothing over it.</summary>
    internal bool HomeInFront => _atHome && !_home.Moving && _home.Sheet is null && !_playback.Active && !_playback.Ending && !_web.Active && !_home.Covering && !_opening.Arriving && !_closing
        && !_escape.IsOpen && !Trying.IsOpen && !Over.IsOpen && !Carded && !Typing && !Voice.IsOpen;

    /// <summary>Keys that only a keyboard has. True when it was one that means something here.</summary>
    private bool Shortcut(Key key, bool repeat)
    {
        var mods = Keyboard.Modifiers;
        if (key == Key.F10 && mods == ModifierKeys.None) { if (!repeat) HoldKey(key, Nav.Escape); return true; }
        if (mods == ModifierKeys.Alt && key == Key.Left) { if (!repeat) Dispatch(Nav.Back); return true; }
        if (mods == ModifierKeys.Alt && key == Key.Home) { if (!repeat) PressHome(KeyInterop.VirtualKeyFromKey(key)); return true; }
        if (_web.Active && !_home.Covering && !_escape.IsOpen && !Typing)
        {
            if (key != Key.F5 || mods != ModifierKeys.None) return false; // The rest is the page's own.
            if (!repeat) _web.Reload();
            return true;
        }
        if (mods == ModifierKeys.Control && key == Key.F && (HomeInFront || (KeyPage is not null && _connected && _plugin is null)))
        {
            if (!repeat) { Pointer.Hide(); TypeToSearch(""); }
            return true;
        }
        if (key == Key.Tab && (mods is ModifierKeys.None or ModifierKeys.Shift))
        {
            // Along the line, and in a film down to its buttons. Windows would move a focus that nobody sees.
            var (on, back) = _playback.Active && !_escape.IsOpen ? (Nav.Down, Nav.Up) : (Nav.Right, Nav.Left);
            Dispatch(mods == ModifierKeys.Shift ? back : on);
            return true;
        }
        if (mods == ModifierKeys.None && key is Key.Home or Key.End)
        {
            if (HomeInFront) _home.ToEnd(key == Key.End);
            else if (KeyPage is BoardScreen page && !_barFocused) page.ToEnd(key == Key.End);
            else return false;
            _lastInput = Environment.TickCount64;
            Pointer.Hide();
            return true;
        }
        return false;
    }

    /// <summary>Keys to write on lie over the page.</summary>
    internal bool Typing => _keyboard.IsOpen || Together.Talk.IsOpen;
    internal long LastInput => _lastInput;
    /// <summary>Somebody does something with a page that comes as no press, such as walking with a stick.</summary>
    internal void Used() => _lastInput = Environment.TickCount64;
    /// <summary>Whether a point of the screen is in this window, while that is in front.</summary>
    internal bool HasPointer((int X, int Y) at)
    {
#if DEBUG
        if (Pointer.Pretend is null && !InFront) return false;
#else
        if (!InFront) return false;
#endif
        return GetWindowRect(new WindowInteropHelper(this).Handle, out var r) && at.X >= r.L && at.X < r.R && at.Y >= r.T && at.Y < r.B;
    }
    /// <summary>Something is on that has no button for the menu.</summary>
    internal bool WantsTab => !_closing && WindowState != WindowState.Minimized && !Typing && !Together.Aim.IsOn && !Together.Quick.IsOpen && !_escape.IsOpen && !Trying.IsOpen && !Over.IsOpen && !Carded && !Together.Card.IsOpen && !_home.Covering && !_opening.Arriving && !_playback.Ending && !Voice.IsOpen
        && (_playback.Active || _web.Active || !_atHome && _barBox.Visibility != Visibility.Visible);

    /// <summary>A page that reads the keyboard itself, such as a game, while nothing lies over it.</summary>
    internal Screen? KeyPage => Over is { IsOpen: true, Page: var over } && !_closing && !_escape.IsOpen && !Carded && !Typing ? over : Together.Steers || _playback.Active || _web.Active || _closing || _home.Covering || _escape.IsOpen || Trying.IsOpen || Over.IsOpen || Carded || Typing ? null : Page;

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (Together.Aim.IsOn && Together.Aim.OnKey(e.Key, false, false)) { e.Handled = true; return; }
        if (Page?.OnKey(e.Key == Key.System ? e.SystemKey : e.Key, false, false) == true) e.Handled = true;
    }

    /// <summary>Media keys are on keyboards and on remotes, and say nothing.</summary>
    private static bool Everywhere(Key k) => k is Key.None or Key.Sleep or (>= Key.BrowserBack and <= Key.LaunchApplication2);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var (by, before) = (Taker, _keyLog.Count);
        TakeKey(e);
        if (e.Handled && _keyLog.Count == before) _keyLog.Took(by);
    }

    private void TakeKey(KeyEventArgs e)
    {
        if (IsAltF4(e)) { e.Handled = true; Vanish("Alt+F4 in a page"); return; }
        if (Saver.Wake() || OtherRemotes.Learn(e)) { e.Handled = true; return; }
        if (!Everywhere(e.Key == Key.System ? e.SystemKey : e.Key)) InHand.Take(Hand.Keyboard);
        _upkeep.Uncard();
        if (e.Key == Key.F2 && Keyboard.Modifiers == ModifierKeys.None && Together.There)
        {
            e.Handled = true;
            if (!e.IsRepeat) React();
            return;
        }
        if (e.Key == Key.F3 && Keyboard.Modifiers == ModifierKeys.None && Together.There && !Typing && (!_escape.IsOpen || Together.Shown) && !_home.Covering && !_opening.Arriving && !_playback.Ending && !Carded)
        {
            e.Handled = true;
            if (!e.IsRepeat) Together.Press();
            return;
        }
        if (Together.Aim.IsOn && Together.Aim.OnKey(e.Key == Key.System ? e.SystemKey : e.Key, true, e.IsRepeat)) { e.Handled = true; _lastInput = Environment.TickCount64; Pointer.Hide(); return; }
        if (Together.Quick.IsOpen && (Together.Quick.Writing && e.Key == Key.Space || e.Key is (>= Key.D0 and <= Key.Z) or (>= Key.NumPad0 and <= Key.Divide) or (>= Key.Oem1 and <= Key.OemBackslash))) return; // They arrive as text.
        if (Together.Quick.IsOpen && e.Key is (Key.Up or Key.Down or Key.Left or Key.Right or Key.Enter or Key.Space or Key.Back or Key.Escape))
        {
            e.Handled = true;
            if (!e.IsRepeat || e.Key is not (Key.Enter or Key.Space or Key.Escape)) Dispatch(e.Key switch { Key.Escape => Nav.Escape, Key.Up => Nav.Up, Key.Down => Nav.Down, Key.Left => Nav.Left, Key.Right => Nav.Right, Key.Enter or Key.Space => Nav.Select, _ => Nav.Back });
            return;
        }
        if (KeyPage?.OnKey(e.Key == Key.System ? e.SystemKey : e.Key, true, e.IsRepeat) == true) { e.Handled = true; return; }
        if (OtherRemotes.OnKey(e, Typing || Writing || _escape.Asks || Together.Quick.IsOpen || _web is { Active: true, InTrouble: false }, (_playback.Active || _web.Active) && !Typing)) { e.Handled = true; return; }
        if (_escape.Asks || Together.Talk.IsOpen && !_escape.IsOpen)
        {
            if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; if (_escape.Asks) _escape.Paste(); else Together.Talk.Paste(); return; }
            if (e.Key is (>= Key.D0 and <= Key.Z) or (>= Key.NumPad0 and <= Key.Divide) or (>= Key.Oem1 and <= Key.OemBackslash)) return; // They arrive as text.
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is >= Key.D0 and <= Key.D9 && (e.Key - Key.D2) < WebApp.All.Length)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (e.Key == Key.D0) PressHome(KeyInterop.VirtualKeyFromKey(e.Key));
            else OpenApp(e.Key == Key.D1 ? null : WebApp.All[e.Key - Key.D2], null);
            return;
        }
        if (Shortcut(e.Key == Key.System ? e.SystemKey : e.Key, e.IsRepeat)) { e.Handled = true; return; }
        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (_escape.IsOpen || Typing || Carded || Trying.IsOpen || Over.IsOpen || Voice.IsOpen || _opening.Arriving) { OnEscapeKey(); return; }
            if (_web.Active) Keyboard.Focus(this); // Until the key is up. The browser would take its release as leaving full screen.
            MenuHold.Down(OnEscapeKey, KeyInterop.VirtualKeyFromKey(Key.Escape), held: () => { OpenQuickMenu(); return true; });
            return;
        }
        if (e.Key == Key.Space && Writing) return; // It arrives as text.
        if (e.Key == Key.Space && !e.IsRepeat && SpacePlays()) { e.Handled = true; return; }
        // Arrows take the same path from a keyboard as from a remote, and never move the focus out of the page.
        if (_web.Active && !_escape.IsOpen && !Typing && Keyboard.Modifiers == ModifierKeys.None
            && e.Key is Key.Up or Key.Down or Key.Left or Key.Right or Key.PageUp or Key.PageDown)
        {
            e.Handled = true;
            Dispatch(e.Key switch
            {
                Key.Up => Nav.Up, Key.Down => Nav.Down, Key.Left => Nav.Left, Key.Right => Nav.Right, Key.PageUp => Nav.PageUp, _ => Nav.PageDown,
            });
            return;
        }
        // The page handles its other keys. Its script turns arrows, OK and Back into moves.
        if (_web is { Active: true, InTrouble: false } && !_home.Covering && !_escape.IsOpen && !Typing && e.Key is not (Key.Apps or Key.F1 or Key.F11)
            && !(e.Key == Key.System && e.SystemKey == Key.Enter)) return;
        Nav? nav = e.Key switch
        {
            Key.Up => Nav.Up, Key.Down => Nav.Down, Key.Left => Nav.Left, Key.Right => Nav.Right,
            Key.Enter or Key.Space => Nav.Select,
            Key.Back => Nav.Back,
            Key.PageUp => Nav.PageUp, Key.PageDown => Nav.PageDown,
            Key.Apps or Key.F1 => Nav.Menu,
            _ => null,
        };
        if (nav is { } n)
        {
            e.Handled = true;
            if (n == Nav.Menu) { if (!e.IsRepeat) Dispatch(n); }
            else if (e.Key == Key.Enter && !_escape.IsOpen && !Typing && !Writing) { if (!e.IsRepeat) MenuHold.Down(() => Dispatch(n), KeyInterop.VirtualKeyFromKey(e.Key), held: () => { Dispatch(Nav.Menu); return true; }); } // Held, it has the options, as OK on a remote.
            else if (!e.IsRepeat || n is not (Nav.Select or Nav.Back)) Dispatch(n);
        }
        else if (e.Key == Key.F11 || (e.Key == Key.System && e.SystemKey == Key.Enter) || (e.Key == Key.F && _playback.Active))
        {
            e.Handled = true;
            if (!e.IsRepeat) ToggleFullscreen();
        }
        else if (_playback.Active && !_escape.IsOpen && e.Key is Key.S or Key.C or Key.I)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (e.Key == Key.I) _playback.OpenAbout();
            else _playback.ToggleSubtitles();
        }
        else if (e.Key is >= Key.A and <= Key.Z && Keyboard.Modifiers == ModifierKeys.None && !_playback.Active && !_web.Active && !_atHome && !_escape.IsOpen && !Carded && _stack.Count > 0)
        {
            e.Handled = true;
            Pointer.Hide();
            if (_barFocused && _stack.Peek() is BoardScreen) FocusBar(false);
            _stack.Peek().OnLetter((char)('A' + (e.Key - Key.A)));
        }
    }

    /// <summary>
    /// Space plays and pauses what is on the screen, whatever has the highlight: a button of the film, or a line of a menu over it. Everywhere else it is OK.
    /// In a website the page gets the key itself, see remote.js.
    /// </summary>
    /// <returns>False when there is nothing to play or pause.</returns>
    private bool SpacePlays()
    {
        if (Keyboard.Modifiers != ModifierKeys.None || _closing || _opening.Arriving || Voice.IsOpen || Over.IsOpen || Carded || _playback.Ending || Typing) return false;
        if (!_escape.IsOpen)
        {
            if (!_playback.Active || _home.Covering) return false;
            Dispatch(Nav.PlayPause);
            return true;
        }
        if (_escape.Asks || !(_playback.Active || _web.Active && _escape.Quick)) return false;
        if (!PlayPause(Nav.PlayPause))
        {
            if (_playback.Active) return false;
            Ask(); // The website may have a video since the menu opened.
        }
        _lastInput = Environment.TickCount64;
        Pointer.Hide();
        return true;

        async void Ask()
        {
            await LookUnder();
            if (_escape.Quick && !PlayPause(Nav.PlayPause)) Dispatch(Nav.Select);
        }
    }

    /// <summary>Typing on a real keyboard while the on-screen one is open goes to the page too.</summary>
    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        var by = Taker;
        TakeText(e);
        if (e.Handled) _keyLog.Took(by);
    }

    private void TakeText(TextCompositionEventArgs e)
    {
        if (e.Text.Length == 0 || char.IsControl(e.Text[0])) return;
        if (_escape.Asks) { e.Handled = true; _escape.OnText(e.Text); return; }
        if (_escape.Quick) { e.Handled = true; if (char.IsAsciiDigit(e.Text[0])) _escape.OnDigit(e.Text[0] - '0'); return; }
        if (Together.Quick.IsOpen && !_escape.IsOpen) { e.Handled = true; Together.Quick.OnText(e.Text); return; }
        if (_playback.Active && !_escape.IsOpen && !Together.Talk.IsOpen && !Typing && Tv.OnText(e.Text)) { e.Handled = true; return; }
        if (!_escape.IsOpen && !Together.Talk.IsOpen && !_playback.Active && (_atHome ? _home.Sheet : PagesVisible && _stack.Count > 0 ? _stack.Peek() : null)?.OnText(e.Text) == true) { e.Handled = true; return; }
        if (HomeInFront && char.IsLetterOrDigit(e.Text[0])) { e.Handled = true; Pointer.Hide(); TypeToSearch(e.Text); return; }
        if (Together.Talk.IsOpen && !_escape.IsOpen) { e.Handled = true; Together.Talk.OnText(e.Text); return; }
        if (!_keyboard.IsOpen) return;
        e.Handled = true;
        _keyboard.OnText(e.Text);
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_escape.IsOpen) return;
        _escape.Close(); // A click beside the menu closes it and does nothing else.
        e.Handled = true;
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if ((p - _mouse).Length <= 4) return;
        _lastInput = Environment.TickCount64;
        _mouse = p;
    }
    private Point _mouse;

    private nint Hook(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (_opening.KeepStyle(msg, w, l)) { handled = true; return 0; }
#if DEBUG
        if (msg == 0x24 && FirstDesktop.Unseen) { Marshal.WriteInt32(l, 32, 8000); Marshal.WriteInt32(l, 36, 8000); handled = true; return 0; } // A check may use a larger window than this screen, such as 3840x2160.
#endif
        if (msg == 0x112 && ((int)w & 0xFFF0) == 0xF060) { handled = true; Vanish("Close of the window"); return 0; } // Its cross, the taskbar, or Alt+F4 that a page had no use for.
        if (msg == 0x20E && HomeInFront) { Pointer.Show(); _home.Wheel((short)(w >> 16), true); handled = true; return 0; } // A wheel that is tilted, which WPF doesn't tell.
        if (msg == 0x20E && Wheels is IWheeled wide) { Pointer.Show(); _pageWheel.Across(wide, (short)(w >> 16), false); handled = true; return 0; }
        if (msg == 0x7E) Dispatcher.BeginInvoke(() => { if (Fullscreen) ApplyMode(true); }); // The display changed size, for example after a refresh rate switch.
        // A device came or went, or the PC woke up: the CEC adapter may have too.
        if (msg == 0xFF) { _remotes.OnInput(l); return 0; }
        if (msg == 0x219) _remotes.DevicesChanged();
        if (msg == 0x219 || (msg == 0x218 && w == 0x12)) { if (_devSize is null && !_closing) _cec.Refresh(Settings.CecInput, 2000); }
        if (msg == 0x218 && w is 7 or 0x12) Saver.Resumed(w == 7);
        if (msg == 0x218 && w == 0x8013 && Marshal.ReadInt32(l, 16) == 4) ScreenOff = Marshal.ReadInt32(l, 20) == 0;
        if (msg == 0x312 && OtherRemotes.Learning && w is 0x5601 or 0x5602 or 0x5603) { OtherRemotes.Refuse(); handled = true; return 1; }
        if (msg == 0x319 && !RemoteActions.Trying && OtherRemotes.OnApp((int)(l >> 16) & 0xFFF)) { handled = true; return 1; }
        if (_volumeKeys.OnMessage(msg, w, l)) { handled = true; return 1; }
        if (msg != 0x319) return 0;
        // Media and TV remote buttons, whatever device they come from.
        if (RemoteActions.Trying) { handled = true; return 1; }
        if (((int)(l >> 16) & 0xFFF) == 5 && _remotes.All.Count > 0) { handled = true; return 1; } // The microphone button. Windows would open a search of its own.
        if (((int)(l >> 16) & 0xFFF) == 7) { handled = true; PressHome(0xAC); return 1; } // The key of a remote or keyboard behind it, which says how long.
        Nav? nav = ((int)(l >> 16) & 0xFFF) switch
        {
            1 => Nav.Back, 11 => Nav.Next, 12 => Nav.Previous, 13 => Nav.Stop, 14 => Nav.PlayPause,
            46 => Nav.Play, 47 => Nav.Pause, 49 => Nav.Forward, 50 => Nav.Rewind, 51 => Nav.PageUp, 52 => Nav.PageDown,
            _ => null,
        };
        if (nav is not { } n) return 0;
        handled = true;
        if (InHand.With != Hand.Remote && n is (Nav.Play or Nav.Pause or Nav.Forward or Nav.Rewind or Nav.PageUp or Nav.PageDown)) InHand.Take(Hand.Remote); // Keyboards don't have these.
        if (n == Nav.Back) BackByWindows(); else Dispatch(n);
        return 1;
    }

    /// <summary>Windows has turned the display off, or it never came on after the PC woke.</summary>
    public bool ScreenOff { get; private set; }
    [DllImport("user32")] private static extern nint RegisterPowerSettingNotification(nint window, ref Guid setting, uint flags);

    [DllImport("user32")] private static extern nint GetFocus();
    [DllImport("user32")] private static extern nint SetFocus(nint window);

    private struct Box { public int L, T, R, B; }
    [DllImport("user32")] private static extern bool GetWindowRect(nint hwnd, out Box r);
    [DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
}
