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
    void ShowRemotes();
    Updates Updates { get; }
    void RestartToUpdate();
    void ShowChanges();
    void SignOut();
    Titles Titles { get; }
    Preview Preview { get; }
    /// <summary>A list over the page: at the side, or at a point of the window.</summary>
    void ShowMenu(Point? at, Func<IEnumerable<MenuItem>> items, string title, MenuCard? card = null);
    /// <summary>A title with its picture, for the top of a menu.</summary>
    MenuCard Card(PlexItem item, string detail, double progress);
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
