using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What the pages may ask the window to do.</summary>
public interface IShell
{
    Settings Settings { get; }
    PlexServer Server { get; }
    ImageLoader Images { get; }
    void Open(Screen screen);
    void Play(PlexItem item, bool fromStart = false);
    void FocusContent();
    void SettingsChanged();
    string CecStatus { get; }
    Updates Updates { get; }
    void RestartToUpdate();
    void ShowChanges();
    void SignOut();
    Titles Titles { get; }
    Preview Preview { get; }
    /// <summary>A list over the page: in the middle, or at a point of the window.</summary>
    void ShowMenu(Point? at, IEnumerable<MenuItem> items, string title);
    /// <summary>The app's own menu.</summary>
    void OpenMenu();
    List<(string Id, string Name)> AudioDevices();
}

public static class Errors
{
    public static bool IsNetwork(Exception e) =>
        e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or System.IO.IOException;
}

public sealed class MessageScreen : Screen
{
    private readonly ChipRow _chips = new() { Margin = new Thickness(0, 36, 0, 0), Active = true, HorizontalAlignment = HorizontalAlignment.Center };

    public MessageScreen(string title, string? detail = null, params (string Label, Action Do)[] actions)
    {
        var t = Ui.Label(title, 42, bold: true, maxWidth: 1100);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        var s = Ui.Stack(t);
        if (detail is not null)
        {
            var d = Ui.Label(detail, 24, Ui.Dim, maxWidth: 1000).Margin(0, 14, 0, 0);
            d.HorizontalAlignment = HorizontalAlignment.Center;
            d.TextAlignment = TextAlignment.Center;
            s.Children.Add(d);
        }
        foreach (var (label, act) in actions) _chips.Add(label, act);
        s.Children.Add(_chips);
        s.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(s);
    }

    public override bool OnNav(Nav key) => _chips.OnNav(key);
}

public sealed class SignInScreen : Screen
{
    private readonly TextBlock _code = Ui.Label("····", 130, Ui.Accent, true);
    private readonly TextBlock _status = Ui.Label("Getting a code…", 24, Ui.Dim, maxWidth: 1000);
    private readonly PlexAccount _account;
    private readonly Action<string> _signedIn;
    private readonly CancellationTokenSource _cts = new();

    public SignInScreen(PlexAccount account, Action<string> signedIn)
    {
        (_account, _signedIn) = (account, signedIn);
        var s = Ui.Stack(
            Ui.Label("Sign in to Plex", 46, bold: true),
            Ui.Label("On your phone or computer, open plex.tv/link and enter this code.", 28, Ui.Dim).Margin(0, 12, 0, 20),
            _code, _status);
        s.HorizontalAlignment = HorizontalAlignment.Center;
        s.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(s);
        Run();
    }

    private async void Run()
    {
        try
        {
            while (true)
            {
                try
                {
                    var pin = await _account.CreatePinAsync(_cts.Token);
                    _code.Text = pin.Code;
                    _status.Text = "Waiting for you to enter the code. This page continues by itself.";
                    if (await _account.WaitForTokenAsync(pin, TimeSpan.FromSeconds(2), _cts.Token) is { } token)
                    {
                        _signedIn(token);
                        return;
                    }
                }
                catch (Exception e) when (Errors.IsNetwork(e) && !_cts.IsCancellationRequested)
                {
                    _status.Text = "Can't reach plex.tv. Check the internet connection. Trying again…";
                    await Task.Delay(4000, _cts.Token);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    public override void Close() => _cts.Cancel();
    public override bool OnNav(Nav key) => false;
}

public sealed class SettingsScreen : Screen
{
    /// <summary>Change gets -1 or 1. A setting with no value is a plain action, and so is a button, whose value only informs.</summary>
    private sealed record Option(string Name, string Help, Func<string>? Value, Action<int> Change, bool Button = false, Func<string>? LiveHelp = null);

    private readonly List<Option> _options;
    private readonly List<(Border Box, TextBlock Name, TextBlock Value)> _rows = [];
    private readonly TextBlock _help = Ui.Label("", 22, Ui.Dim, maxWidth: 1180).Margin(70, 14, 0, 0);
    private int _index;
    private readonly IShell _shell;
    private bool _active;

    public SettingsScreen(IShell shell)
    {
        _shell = shell;
        var s = shell.Settings;
        Action<int> Set(Action<int> change) => by => { change(by); s.Save(); shell.SettingsChanged(); };
        static T Step<T>(List<T> all, T now, int by) => all[(Math.Max(0, all.IndexOf(now)) + by + all.Count) % all.Count];
        static string OnOff(bool b) => b ? "On" : "Off";

        var devices = shell.AudioDevices();
        devices.Insert(0, ("", "Windows default"));
        var displays = Displays.All();
        var display = Displays.Choose(s.Display);

        _options =
        [
            new("Dolby Atmos and surround", "Sends Dolby and DTS sound untouched to a TV, soundbar or receiver over HDMI. Turn this on for Atmos. "
                + "Leave it off for headphones, a DAC or PC speakers. While it is on, set the volume on the receiver.",
                () => s.Passthrough ? "Send to receiver" : "Decode on this PC", Set(_ => s.Passthrough = !s.Passthrough)),
            new("Sound output", "Where the sound goes. For Atmos, choose the HDMI output your TV or receiver is on.",
                () => devices.FirstOrDefault(d => d.Id == (s.AudioDevice ?? "")).Name ?? "Not connected",
                Set(by => s.AudioDevice = Step(devices.Select(d => d.Id).ToList(), s.AudioDevice ?? "", by) is { Length: > 0 } id ? id : null)),
            new("Automatic HDR", "Turns Windows HDR on for HDR films and off again afterwards. "
                + (Displays.GetHdr(display.Device).Supported ? "This display supports HDR."
                    : "This display does not report HDR support, so HDR films are converted to normal colour."),
                () => OnOff(s.AutoHdr), Set(_ => s.AutoHdr = !s.AutoHdr)),
            new("HDR in YouTube and Netflix", "Turns Windows HDR on while YouTube or Netflix is open, because they only offer HDR films when it is already on. "
                + "The whole screen changes to HDR, so menus and ordinary videos can look a little different.",
                () => OnOff(s.StreamingHdr), Set(_ => s.StreamingHdr = !s.StreamingHdr)),
            new("Simple YouTube", "Shows YouTube as rows of large pictures, with a preview of the highlighted video. Off shows YouTube's own website.",
                () => OnOff(s.SimpleYouTube), Set(_ => s.SimpleYouTube = !s.SimpleYouTube)),
            new("Simple Netflix", "Shows Netflix as rows of large pictures, with a description of the highlighted title. Off shows Netflix's own website.",
                () => OnOff(s.SimpleNetflix), Set(_ => s.SimpleNetflix = !s.SimpleNetflix)),
            new("Simple Crunchyroll", "Shows Crunchyroll as rows of large pictures, with a description of the highlighted series. Off shows Crunchyroll's own website.",
                () => OnOff(s.SimpleCrunchyroll), Set(_ => s.SimpleCrunchyroll = !s.SimpleCrunchyroll)),
            new("Simple Twitch", "Shows Twitch as rows of large pictures, with a preview of the highlighted stream. Off shows Twitch's own website.",
                () => OnOff(s.SimpleTwitch), Set(_ => s.SimpleTwitch = !s.SimpleTwitch)),
            new("Sign-in email", "The address you last signed in with, offered as one button when you sign in to another service. It stays on this PC, encrypted. Passwords are never kept. Choose it to forget the address.",
                () => Settings.Unprotect(s.ProtectedEmail) ?? "None yet", Set(_ => s.ProtectedEmail = null)),
            new("Match refresh rate", $"Switches the screen to a rate that shows each film frame evenly. It is at {Displays.CurrentHz(display.Device)} Hz now. "
                + "The screen may go black for a moment when a film starts and ends.",
                () => OnOff(s.MatchRefreshRate), Set(_ => s.MatchRefreshRate = !s.MatchRefreshRate)),
            new("Previews", "Plays a little of the highlighted film or episode in Plex, without sound. It reads the original file, so turn it off if the connection to your server is slow.",
                () => OnOff(s.Previews), Set(_ => s.Previews = !s.Previews)),
            new("Hardware decoding", "Uses the graphics card to decode video. Turn it off only if a film shows picture errors.",
                () => OnOff(s.HardwareDecoding), Set(_ => s.HardwareDecoding = !s.HardwareDecoding)),
            new("Network buffer", "A larger buffer starts a little slower but rides out a weak Wi-Fi connection.",
                () => s.BufferMs switch { <= 1500 => "Normal", <= 4000 => "Large", _ => "Very large" },
                Set(by => s.BufferMs = Step([1500, 4000, 10000], s.BufferMs, by))),
            new("Skip length", "How far Left and Right jump during playback.",
                () => $"{s.SkipSeconds} seconds", Set(by => s.SkipSeconds = Step([5, 10, 15, 30], s.SkipSeconds, by))),
            new("Play next episode", "Starts the next episode when one ends.",
                () => OnOff(s.AutoplayNext), Set(_ => s.AutoplayNext = !s.AutoplayNext)),
            new("Menu sounds", "Plays quiet sounds as you move around the menus, through the sound output Windows uses. Films and websites are not affected.",
                () => OnOff(s.Sounds), Set(_ => s.Sounds = !s.Sounds)),
            new("Screen", "Which display VibeCast uses. Takes effect the next time VibeCast starts.",
                () => Displays.Choose(s.Display) is var d ? $"{d.Name} ({d.Width}×{d.Height})" : "",
                Set(by => s.Display = Step(displays.Select(d => d.Device).ToList(), Displays.Choose(s.Display).Device, by))),
            new("TV remote (HDMI-CEC)", "Uses the TV's own remote. If the adapter is on a different TV input than the picture, choose the input that shows VibeCast. "
                + shell.CecStatus,
                () => s.CecInput switch { < 0 => "Off", 0 => "Automatic", var n => $"HDMI {n}" },
                Set(by => s.CecInput = Step([Cec.Off, Cec.Automatic, 1, 2, 3, 4], s.CecInput, by))),
            new("Automatic updates", "Fetches new versions of VibeCast when nothing is playing, and puts them in when you exit.",
                () => OnOff(s.AutoUpdate), Set(_ => s.AutoUpdate = !s.AutoUpdate)),
            new("Version", "", () => shell.Updates.Status,
                _ => { if (shell.Updates.Ready) shell.RestartToUpdate(); else shell.Updates.Check(); }, true, () => shell.Updates.Help),
            new("What's new", "Shows what each version of VibeCast brought.", null, _ => shell.ShowChanges()),
            new("Sign out", "Removes your Plex sign-in from this PC.", null, _ => shell.SignOut()),
        ];

        var list = new StackPanel { Margin = new Thickness(70, 20, 70, 0), Width = 1180, HorizontalAlignment = HorizontalAlignment.Left };
        for (var i = 0; i < _options.Count; i++)
        {
            var index = i;
            var name = Ui.Label(_options[i].Name, 25, bold: true);
            var value = Ui.Label("", 25, maxWidth: 700);
            value.HorizontalAlignment = HorizontalAlignment.Right;
            value.TextWrapping = TextWrapping.NoWrap;
            var box = new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(26, 14, 26, 16), Margin = new Thickness(0, 0, 0, 8),
                Child = new Grid { Children = { name, value } },
            };
            box.MouseLeftButtonUp += (_, _) => { shell.FocusContent(); _index = index; OnNav(Nav.Select); };
            list.Children.Add(box);
            _rows.Add((box, name, value));
        }
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(120) });
        Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false });
        SetRow(_help, 1);
        Children.Add(_help);
        Paint();
        shell.Updates.Changed += Paint;
    }

    public override void Close() => _shell.Updates.Changed -= Paint;

    private void Paint()
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            var on = _active && i == _index;
            var (box, name, value) = _rows[i];
            box.Background = on ? Ui.Accent : Ui.Panel;
            name.Foreground = on ? Ui.OnAccent : Ui.Text;
            value.Foreground = on ? Ui.OnAccent : Ui.Dim;
            var v = _options[i].Value?.Invoke();
            value.Text = on && v is not null && !_options[i].Button ? $"‹  {v}  ›" : v ?? "";
        }
        _help.Text = _options[_index].LiveHelp?.Invoke() ?? _options[_index].Help;
        _rows[_index].Box.BringIntoView();
    }

    public override void SetActive(bool active) { _active = active; Paint(); }

    public override bool OnNav(Nav key)
    {
        var o = _options[_index];
        switch (key)
        {
            case Nav.Up when _index > 0: _index--; Sounds.Play(Cue.Move); break;
            case Nav.Down when _index < _options.Count - 1: _index++; Sounds.Play(Cue.Move); break;
            case Nav.Left or Nav.Right when o.Value is null || o.Button: return true;
            case Nav.Left: o.Change(-1); Sounds.Play(Cue.Move); break;
            case Nav.Right or Nav.Select: o.Change(1); break;
            default: return false;
        }
        Paint();
        return true;
    }
}
