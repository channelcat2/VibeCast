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
    /// <summary>A new look for subtitles, for the film or app that is open too.</summary>
    void SetSubtitles(Core.SubtitleStyle style);
    string CecStatus { get; }
    Remotes Remotes { get; }
    RemoteActions RemoteActions { get; }
    OtherRemotes OtherRemotes { get; }
    Controllers Controllers { get; }
    /// <summary>Asks which controller it really is.</summary>
    void AskPad(PadInfo pad);
    VoiceSearch Voice { get; }
    Speech Speech { get; }
    Receivers Receivers { get; }
    /// <summary>The settings, at one of their sections.</summary>
    void ShowSettings(string section);
    Updates Updates { get; }
    /// <summary>Updates VibeCast and its plugins in one go, and restarts once.</summary>
    void RestartToUpdate();
    /// <summary>Looks for updates of VibeCast and of its plugins, and shows them.</summary>
    void LookForUpdate();
    /// <summary>Closes VibeCast and opens it again.</summary>
    void Restart();
    /// <summary>Every version of VibeCast and its plugins, beginning with one of them.</summary>
    void ShowChanges(string? at = null);
    /// <summary>What the updates of the plugins bring.</summary>
    void ShowPluginNews();
    /// <summary>The list to move, hide and bring back the apps and rows of the home page.</summary>
    void ArrangeHome();
    /// <summary>Phones at home can cast YouTube to it.</summary>
    void ToggleCasting();
    string CastingHelp { get; }
    /// <summary>It was turned on or off, which takes a moment.</summary>
    event Action? CastingChanged;
    /// <summary>The backgrounds of the home page, to choose from.</summary>
    void ChooseTheme();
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
    /// <summary>This title is in focus and may be played next. Gets it ready, so that it starts at once.</summary>
    void LookAhead(PlexItem full);
    /// <summary>The same for titles that are on the page, in this order, whenever there is nothing else to do.</summary>
    void LookAhead(IEnumerable<PlexItem> titles);
    /// <summary>A list over the page: at the side, or at a point of the window.</summary>
    void ShowMenu(Point? at, Func<IEnumerable<MenuItem>> items, string title, MenuCard? card = null);
    /// <summary>The same with release notes beside the lines.</summary>
    internal void ShowMenu(Func<IEnumerable<MenuItem>> items, string title, IReadOnlyList<News> news);
    /// <summary>A title with its picture, for the top of a menu.</summary>
    MenuCard Card(PlexItem item, string detail, double progress);
    /// <summary>A menu was closed. What it changed may show on the page under it.</summary>
    event Action? MenuClosed;
    /// <summary>The app's own menu.</summary>
    void OpenMenu();
    List<(string Id, string Name)> AudioDevices();
    PluginManager Plugins { get; }
    /// <summary>The VibeCast server, and everything that is only there with one.</summary>
    ServerLink Link { get; }
    /// <summary>Watching together with others on that server.</summary>
    Together Together { get; }
    /// <summary>The plugin that downloads titles, or null when there is none or it is not connected.</summary>
    IDownloadSource? Downloads { get; }
    /// <summary>One of its options was chosen here. When it finds no 4K copy of a film, the person is asked whether a lesser one will do.</summary>
    internal void Ordered(string type, int id, string option);
    /// <summary>Plex's catalog online, for Discover.</summary>
    PlexOnline Online { get; }
    /// <summary>The episodes of a series that are still to come.</summary>
    Upcoming Upcoming { get; }
    /// <summary>What was begun on YouTube and Netflix.</summary>
    WebShelf Shelf { get; }
    /// <summary>Closes the page in front, as Back does.</summary>
    void CloseScreen();
    /// <summary>Plays it without asking whether it goes into the queue of the party, where the person here had that choice already.</summary>
    void PlayNow(PlexItem item, bool fromStart = false);
    /// <summary>Plays a video of YouTube or a title of Netflix in that service.</summary>
    void Watch(WebPlace place);
    /// <summary>The same without asking about the queue of the party.</summary>
    void PlayNow(WebPlace place);
    /// <summary>Opens the page about it in that service. Only for one that has a <see cref="WebPlace.Page"/>.</summary>
    void OpenPage(WebPlace place);
    /// <summary>Opens a title on a service, from an address of the catalogue: in its page in VibeCast, or else in the web browser. Says what happened when that is not obvious.</summary>
    string? OpenOffer(string url, string title, string? service = null);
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
                    _status.Text = "Waiting for you to enter the code. This page continues automatically.";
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
