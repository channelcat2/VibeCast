using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The microphone button: listens, shows that it does, and then does what was asked. While a box to type in is open, what was said goes into it.
/// Everything else goes to the assistant when there is one. Without it, VibeCast searches in the app that is in use, unless another one is named.
/// </summary>
public sealed class VoiceSearch
{
    private const double Wide = 1080, High = 150;
    private readonly MainWindow _window;
    private readonly Remotes _remotes;
    private readonly RemoteActions _actions;
    private readonly Speech _speech;
    private readonly OverlayWindow _overlay;
    private readonly TextBlock _title = Ui.Label("", 34, bold: true), _detail = Ui.Label("", 26, Theming.Dim);
    private readonly ScaleTransform _pulse = new(1, 1);
    private readonly DispatcherTimer _leave = new();
    private readonly List<short> _sound = [];
    private Action? _resume;
    private bool _listening, _following, _message;
    private int _turn;

    /// <summary>It is listening, thinking or saying something.</summary>
    public bool IsOpen { get; private set; }
    /// <summary>What plays waits for it. Not for a message to the party, which everybody would have to wait for.</summary>
    public bool Holds => IsOpen && !_message;
    internal Window Window => _overlay;
    /// <summary>How loud it is, from 0 to 1, for the page that tries the buttons.</summary>
    public event Action<double>? Level;

    public VoiceSearch(MainWindow window, Remotes remotes, RemoteActions actions, Speech speech)
    {
        (_window, _remotes, _actions, _speech) = (window, remotes, actions, speech);
        var light = new LookBorder { Width = 92, Height = 92, CornerRadius = new CornerRadius(46), Background = Theming.Accent, Opacity = 0.35, RenderTransform = _pulse, RenderTransformOrigin = new Point(0.5, 0.5) };
        var icon = MenuIcons.Draw(MenuIcons.Microphone, 42, Theming.OnAccent);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var mark = new Grid { Width = 120, Children = { light, new LookBorder { Width = 76, Height = 76, CornerRadius = new CornerRadius(38), Background = Theming.Accent, Child = icon } } };
        var words = Ui.Stack(_title, _detail.Margin(0, 4, 0, 0)).Margin(20, 0, 10, 4);
        words.VerticalAlignment = VerticalAlignment.Center;
        _title.TextWrapping = TextWrapping.NoWrap;
        var row = new DockPanel { Children = { mark, words } };
        _overlay = new OverlayWindow(window, new LookBorder
        {
            Background = Theming.Ground, BorderBrush = Theming.Frame, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(75), Padding = new Thickness(14, 10, 34, 10), Width = Wide, Height = High, Child = row,
        });
        _leave.Tick += (_, _) => Close();
        remotes.VoiceStarted += Start;
        remotes.Heard += Hear;
        remotes.VoiceEnded += end => _ = End(end);
        remotes.VoiceSilent += () => { if (!_actions.Trying && !IsOpen && _window.Settings.VoiceSearch) Fail("Can't hear the remote", "VibeCast is reconnecting to its microphone. Try again in a few seconds"); };
    }

    // ---- Listening ----

    private void Start()
    {
        _actions.Light(RemoteButton.Voice, true);
        _turn++;
        if (_actions.Trying) return; // The page shows how loud it is.
        _window.ComeForward(true);
        if (!_window.Settings.VoiceSearch)
        {
            _remotes.StopListening(false);
            _window.OfferVoiceSearch();
            return;
        }
        if (!_speech.Ready)
        {
            _remotes.StopListening(false);
            _speech.Fetch();
            Fail("Voice search isn't ready yet", _speech.Fetching ? $"{_speech.Status}. Try again when it's done" : _speech.Status);
            return;
        }
        Helper?.Hush?.Invoke();
        if (Helper is not null && !Messages) _window.Playback.ReadAhead();
        var box = Messages ? null : _window.TypingBox;
        if (box is { Field: SpokenField.Secret }) { _remotes.StopListening(false); Refuse(); return; } // Nobody should say a password aloud.
        _sound.Clear();
        _listening = true;
        _message = Messages;
        if (!_message) _resume ??= _window.HoldAll();
        _speech.Warm();
        if (_message) Say("Listening…", _window.Together.Quick.IsOpen ? "Say your message. It's sent when you're done" : "Say your message. You can read it before it's sent");
        else if (box is not null && !(box.Searches && Hint() is not null)) Say("Listening…", box.Says ?? "Say what to type");
        else Say("Listening…", Hint() is { Length: > 0 } hint ? $"Say a title, “pause”, or “{hint}”" : "Say a title, or “open Netflix”, “pause”, “cats on YouTube”");
    }

    /// <summary>The plugin that answers what is no command.</summary>
    private Assistant? Helper => _window.Plugins.Running.LastOrDefault(r => r.Helper is not null)?.Helper;
    private string? Hint()
    {
        try { return Helper?.Hint?.Invoke(); }
        catch (Exception e) when (_window.Plugins.Blame(e)) { return null; }
    }

    /// <summary>Gives it to that plugin, if it is something for it, with what was paused to listen.</summary>
    private bool Asks(string heard, short[]? sound)
    {
        if (Helper is not { } helper) return false;
        try
        {
            if (!helper.Takes(heard)) { Went("to the search, as the assistant left it"); return false; } // Why is in the log of the plugins.
            Went("to the assistant");
            var resume = _resume;
            _resume = null;
            Close();
            if (sound is { Length: > 0 } && helper is { Hear: { } hear, Listens: { } listens } && listens()) hear(heard, RemoteVoice.Wave(sound), resume);
            else helper.Ask(heard, resume);
            return true;
        }
        catch (Exception e) when (_window.Plugins.Blame(e)) { Went("to the search, as the assistant stopped over an error"); _lost = true; return false; }
    }
    private bool _lost;
    /// <summary>For the log: which way it went, and never what was said.</summary>
    private static void Went(string way) => InputLog.Note($"Voice: it went {way}");

    /// <summary>Somebody is about to write to the party.</summary>
    private bool Messages => _window.Together is { Talk.IsOpen: true } or { Quick.IsOpen: true };
    private void Refuse() => Fail("Voice input isn't available here", "Use the on-screen keyboard");

    private void Hear(short[] part)
    {
        var level = Math.Clamp(Math.Log10(Math.Max(1, RemoteVoice.Level(part)) / 30) / 2, 0, 1);
        Level?.Invoke(level);
        if (!_listening) return;
        _sound.AddRange(part);
        Ui.Animate(_pulse, ScaleTransform.ScaleXProperty, 0.85 + level * 0.6, 120);
        Ui.Animate(_pulse, ScaleTransform.ScaleYProperty, 0.85 + level * 0.6, 120);
    }

    private async Task End(VoiceEnd how)
    {
        _actions.Light(RemoteButton.Voice, false);
        Level?.Invoke(0);
        if (how == VoiceEnd.Refused && !_actions.Trying && !IsOpen) { Fail("Hold the button while you speak", "Release it when you're done"); return; }
        if (!_listening) return;
        _listening = false;
        InputLog.Note($"Voice: {how}, {_sound.Count / (double)RemoteVoice.Rate:0.0} s of sound"); // Never what was said.
        var turn = ++_turn;
        if (how == VoiceEnd.Cancelled) { Close(); return; }
        if (how == VoiceEnd.Refused || _sound.Count < RemoteVoice.Rate * 3 / 10) { Fail("Hold the button while you speak", "Release it when you're done"); return; }
        Say("Processing…", "");
        short[] sound = [.. _sound];
        _sound.Clear();
        var since = Environment.TickCount64;
        var heard = await _speech.Read(sound);
        InputLog.Note($"Voice: {(heard is null ? "not understood" : heard.Trim().Length == 0 ? "nothing in it" : "understood")} after {Environment.TickCount64 - since} ms, on {_speech.Threads} threads");
        if (turn != _turn || !IsOpen) return;
        if (heard is null) { Fail("Your voice couldn't be processed", "Try again. If the problem continues, restart VibeCast"); return; }
        await Follow(heard, sound);
    }

    // ---- Doing what was asked ----

    /// <param name="sound">The recording, for a plugin that would rather hear it. Nothing else gets it.</param>
    internal async Task Follow(string heard, short[]? sound = null)
    {
        var asked = SpokenRequest.Read(heard);
        if (asked.Kind == SpokenKind.Nothing) { Fail("Didn't hear anything", "Hold the button and speak into the top of the remote"); return; }
        // Titles such as "Nevermind" can still be asked for, so what is not sure goes to the assistant, who hears the whole sentence.
        var back = SpokenChange.Read(heard);
        if (back == TakenBack.Yes || asked.Kind == SpokenKind.Stop && Underway()) { NeverMind(); return; }
        var last = SpokenChange.Last(heard);
        if (last != heard && SpokenRequest.Read(last) is { Kind: not SpokenKind.Nothing } meant) asked = meant;
        // While somebody is about to write to the party, it is a message.
        if (Messages)
        {
            Went("into a message");
            if (_window.Together.Quick.IsOpen) _window.Together.Quick.Dictate(heard.Trim()); else _window.Together.Talk.Dictate(heard.Trim());
            Close();
            return;
        }
        if (_message) { Fail("Your message wasn't sent", "The party's messages were closed. Open them and say it again"); return; } // What it was for has gone, and a message is no search.
        if (_window.TypingBox is { } box && !(box.Commands && asked.Kind != SpokenKind.Search))
        {
            if (box.Field == SpokenField.Secret) { Refuse(); return; }
            if (box.Searches && asked.Kind == SpokenKind.Search && Asks(heard.Trim(), sound)) return;
            if (back == TakenBack.Perhaps && !(box.Commands && Helper?.CanSuggest?.Invoke() == true)) { NeverMind(); return; }
            Went(box.Searches ? "into the search box" : "into a text box");
            var typed = SpokenText.Type(box.Commands ? heard : last, box.Field);
            if (typed.Length == 0) { Fail("That can't be typed here", box.Field == SpokenField.Code ? "Say only letters and numbers, or use the on-screen keyboard" : "Try again, or use the on-screen keyboard"); return; }
            box.Fill(typed);
            Close();
            return;
        }
        _lost = false;
        if (asked.Kind != SpokenKind.Search) Went($"to VibeCast, as the command {asked.Kind}");
        else if (Helper is null) Went("to the search, as there is no assistant");
        else if (Asks(heard.Trim(), sound)) return;
        if (back == TakenBack.Perhaps) { NeverMind(); return; }
        if (asked.Kind is SpokenKind.Search or SpokenKind.Open or SpokenKind.Home or SpokenKind.Settings) _window.Over.Close();
        // Somebody has the assistant, and gets a plain search: it is said why.
        var alone = asked.Kind != SpokenKind.Search ? null : _lost ? "The Assistant stopped over an error, so this is a search" : Helper is { CanSuggest: { } can } && !can() ? "The Assistant isn't set up, so this is a search. Set it up in Settings > Plugins" : null;
        Say(asked.Kind == SpokenKind.Search ? $"“{asked.Words}”" : heard.Trim(), alone ?? (asked.App is { } app ? AppLook.All.First(l => (l.App?.Id ?? "plex") == app).Name : ""), alone is null ? 1800 : 4500);
        var resume = _resume;
        _resume = null;
        if (asked.Kind == SpokenKind.Search)
        {
            if (await _window.Search(asked.Words, asked.App) is { } wrong) { _resume = resume; Fail("Search isn't available right now", wrong); }
            return;
        }
        // A film that was paused to listen only goes on if nobody asked for something else.
        if (asked.Kind is not (SpokenKind.Pause or SpokenKind.Stop or SpokenKind.Open or SpokenKind.Home or SpokenKind.Settings) || !_window.Playback.Active) resume?.Invoke();
        if (asked.Kind is (SpokenKind.Play or SpokenKind.Pause or SpokenKind.Stop or SpokenKind.Next or SpokenKind.Previous or SpokenKind.Forward or SpokenKind.Rewind) && _window.AtHome && !_window.Playback.Active && !_window.Together.Corner.IsOpen)
        {
            if (asked.Kind == SpokenKind.Stop) { NeverMind(); return; }
            Fail("Nothing is playing", $"“{heard.Trim()}” works while something plays");
            return;
        }
        switch (asked.Kind)
        {
            case SpokenKind.Open: _window.OpenApp(WebApp.All.FirstOrDefault(a => a.Id == asked.App), null); break;
            case SpokenKind.Home: _window.GoHome(); break;
            case SpokenKind.Settings: _window.ShowSettings(); break;
            default:
                _following = true; // This comes from here, so it does not close the message.
                _window.Dispatch(asked.Kind switch
                {
                    SpokenKind.Menu => Nav.Escape, SpokenKind.Back => Nav.Back, SpokenKind.Play => Nav.Play, SpokenKind.Pause => Nav.Pause, SpokenKind.Stop => Nav.Stop, SpokenKind.Next => Nav.Next,
                    SpokenKind.Previous => Nav.Previous, SpokenKind.Forward => Nav.Forward, _ => Nav.Rewind,
                });
                _following = false;
                break;
        }
    }

    /// <summary>Stops the ticket or the answer that is being made. False when there is none.</summary>
    private bool Underway()
    {
        var ticket = _window.Page is FairScreen fair && fair.TakeBack();
        try { return Helper?.TakeBack?.Invoke() == true || ticket; }
        catch (Exception e) when (_window.Plugins.Blame(e)) { return ticket; }
    }

    /// <summary>They changed their mind: nothing is done, and what was paused to listen goes on at once.</summary>
    private void NeverMind()
    {
        Went("nowhere, as it was taken back");
        Underway();
        var resume = _resume;
        _resume = null;
        Say("Okay, never mind", _message ? "Your message wasn't sent" : "", 1800);
        resume?.Invoke();
    }

    // ---- What it shows ----

    /// <summary>What went wrong and what to do, long enough to read it from the sofa. It is read aloud too for whoever has that for answers.</summary>
    private void Fail(string title, string detail)
    {
        InputLog.Note($"Voice: said “{title}”");
        Say(title, detail, Math.Max(4500, 1500 + 60 * (title.Length + detail.Length)));
        try { Helper?.Read?.Invoke($"{title}. {detail}."); }
        catch (Exception e) when (_window.Plugins.Blame(e)) { }
    }

    private void Say(string title, string detail, int ms = 0)
    {
        (_title.Text, _detail.Text) = (title, detail);
        _detail.Visibility = detail.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        IsOpen = true;
        Reposition();
        _leave.Stop();
        if (ms == 0) return;
        _leave.Interval = TimeSpan.FromMilliseconds(ms);
        _leave.Start();
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.ViewSize);
        var (w, h) = (Wide * s, High * s);
        _overlay.ShowAt(_window.PointAt((view.Width - w) / 2, Math.Max(0, view.Height - h - 60 * s)), w, h, s);
        _overlay.Raise();
    }

    /// <summary>True when the button was meant for this: Back forgets what was said, and OK ends the listening.</summary>
    public bool OnNav(Nav key)
    {
        if (!IsOpen || _following) return false;
        if (_listening && key == Nav.Select) { _remotes.StopListening(true); return true; }
        var busy = _listening || !_leave.IsEnabled;
        Cancel();
        return busy && key is Nav.Back or Nav.Escape or Nav.Select; // A message makes way for whatever was pressed.
    }

    public void Cancel()
    {
        _turn++;
        if (_listening) { _listening = false; _remotes.StopListening(false); }
        Close();
    }

    private void Close()
    {
        _leave.Stop();
        if (!IsOpen) return;
        (IsOpen, _message) = (false, false);
        _overlay.Hide();
        var resume = _resume;
        _resume = null;
        resume?.Invoke();
    }

    internal string Describe() => $"voice open={IsOpen} listening={_listening} says={_title.Text} / {_detail.Text}";
}
