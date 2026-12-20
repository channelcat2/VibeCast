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
    Remotes Remotes { get; }
    RemoteActions RemoteActions { get; }
    VoiceSearch Voice { get; }
    Speech Speech { get; }
    Receivers Receivers { get; }
    /// <summary>The settings, at one of their sections.</summary>
    void ShowSettings(string section);
    Updates Updates { get; }
    void RestartToUpdate();
    void ShowChanges();
    /// <summary>Removes the Plex sign-in. Plex asks for a code again the next time it is opened.</summary>
    void SignOut();
    /// <summary>The name of the Plex account, empty while it is not known yet, or null when Plex is not signed in.</summary>
    string? PlexAccountName { get; }
    /// <summary>Whether each streaming service is signed in, or null when the browser could not start.</summary>
    Task<Dictionary<string, SignInStatus>?> WebSignIns();
    /// <summary>Signs out of one streaming service only. Says whether it worked.</summary>
    Task<bool> SignOut(WebApp app);
    Titles Titles { get; }
    Preview Preview { get; }
    /// <summary>A list over the page: at the side, or at a point of the window.</summary>
    void ShowMenu(Point? at, Func<IEnumerable<MenuItem>> items, string title, MenuCard? card = null);
    /// <summary>A title with its picture, for the top of a menu.</summary>
    MenuCard Card(PlexItem item, string detail, double progress);
    /// <summary>The app's own menu.</summary>
    void OpenMenu();
    List<(string Id, string Name)> AudioDevices();
    /// <summary>Reelhound, the Discord bot for Overseerr, or null when VibeCast is not connected to one.</summary>
    Downloads? Downloads { get; }
    /// <summary>Where the Plex server says it can be reached, at home and outside, as plain addresses: Reelhound often runs beside it.</summary>
    Task<List<string>> PlexAddressesAsync();
    /// <summary>Plex's catalog online, for Discover.</summary>
    PlexOnline Online { get; }
    /// <summary>Connects to a bot that was paired with this token, or disconnects with null.</summary>
    void UseDownloads(Downloads? downloads, string? token = null);
    /// <summary>What was begun on YouTube and Netflix.</summary>
    WebShelf Shelf { get; }
    /// <summary>Closes the page in front, as Back does.</summary>
    void CloseScreen();
    /// <summary>Plays a video of YouTube or a title of Netflix in that service.</summary>
    void Watch(WebPlace place);
    /// <summary>Opens a title on a service, from an address of the catalogue: in its page in VibeCast, or else in the web browser. Says what happened when that is not obvious.</summary>
    string? OpenOffer(string url, string title);
    /// <summary>Films and series of every service, and where to watch them.</summary>
    Catalog Catalog { get; }
    /// <summary>What people say about titles online.</summary>
    TitleTalk Talk { get; }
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

/// <summary>Four digits, with the arrows or with number buttons.</summary>
public sealed class PinScreen : Screen
{
    private readonly int _length;
    private readonly TextBlock _dots = Ui.Label("", 90, Ui.Accent, true), _status = Ui.Label("", 24, Ui.Dim);
    private readonly ChipRow _keys = new() { Margin = new Thickness(0, 24, 0, 18), Active = true, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Func<string, Task<string?>> _enter;
    private string _pin = "";
    private bool _asking;

    /// <summary>"enter" answers with what was wrong, or null when this page is done.</summary>
    public PinScreen(string title, Func<string, Task<string?>> enter, int length = 4, string? help = null)
    {
        (_enter, _length) = (enter, length);
        var heading = Ui.Label(title, 42, bold: true);
        if (help is not null) _status.Text = help;
        foreach (var t in new[] { heading, _dots, _status }) t.HorizontalAlignment = HorizontalAlignment.Center;
        for (var i = 1; i <= 10; i++)
        {
            var digit = (i % 10).ToString();
            _keys.Add(digit, () => OnText(digit), 28);
        }
        _keys.Add("Delete", () => { if (!_asking && _pin.Length > 0) { _pin = _pin[..^1]; Paint(); } }, 28);
        var s = Ui.Stack(heading, _dots, _keys, _status);
        s.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(s);
        Paint();
    }

    public override bool OnText(string text) { Type(text); return true; }

    private async void Type(string text)
    {
        if (_asking || text.Length != 1 || !char.IsAsciiDigit(text[0])) return;
        _pin += text;
        _status.Text = "";
        Paint();
        if (_pin.Length < _length) return;
        _asking = true;
        _status.Text = "Checking…";
        _status.Text = await _enter(_pin) ?? "";
        (_pin, _asking) = ("", false);
        Paint();
    }

    private void Paint()
    {
        _dots.Inlines.Clear();
        for (var i = 0; i < _length; i++) _dots.Inlines.Add(new System.Windows.Documents.Run("● ") { Foreground = i < _pin.Length ? Ui.Accent : Ui.PanelHigh });
    }
    public override bool OnNav(Nav key) => _keys.OnNav(key);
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
