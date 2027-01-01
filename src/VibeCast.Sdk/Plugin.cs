using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The version of everything in this library that a plugin may use. A plugin names the one it was built against as "api" in its plugin.json.</summary>
public static class PluginApi
{
    /// <summary>Goes up when something is added.</summary>
    public const int Version = 53;
    /// <summary>Goes up when something is changed or taken away, which leaves older plugins behind.</summary>
    public const int Oldest = 1;
}

/// <summary>
/// A plugin. Its file has one public class with this, and a constructor without parameters. Everything here is called on the interface
/// thread. Start should only say what the plugin adds, because the home page waits for it; anything slow comes later or on another thread.
/// </summary>
public interface IPlugin
{
    void Start(IPluginHost host);
    /// <summary>It was turned off, or VibeCast is closing. What was added through the host goes by itself; threads, timers and devices do not.</summary>
    void Stop();
}

/// <summary>What VibeCast offers a plugin. Each has one of its own.</summary>
public interface IPluginHost
{
    PluginManifest Manifest { get; }
    /// <summary>Where the plugin's files are. Goes away with an update, so nothing is written here.</summary>
    string Folder { get; }
    /// <summary>Where the plugin keeps what it saves. Stays through updates, and until the plugin is removed.</summary>
    string Data { get; }

    /// <summary>
    /// Who uses VibeCast, by an id that stays theirs. Null for the first profile, and while there are none: everything a plugin saved before there
    /// were profiles belongs to them. Since version 21.
    /// </summary>
    string? Profile { get; }
    /// <summary>What the one who uses VibeCast is called. Null while there are no profiles. Since version 21.</summary>
    string? ProfileName { get; }
    /// <summary>Where the plugin keeps what belongs to them alone, such as their settings. For the first profile it is Data itself. Since version 21.</summary>
    string ProfileData { get; }
    /// <summary>Somebody else uses VibeCast now. No page of the plugin is open then. Since version 21.</summary>
    event Action? ProfileChanged;

    // ---- What a plugin adds ----

    /// <summary>An app on the home page and in the line of apps of the menu.</summary>
    void AddApp(PluginApp app);
    /// <summary>A section of its own in the settings. Asked for each time the settings open.</summary>
    void AddSettings(Func<IEnumerable<Option>> options);
    /// <summary>A whole page as its section in the settings, instead of a list.</summary>
    void AddSettingsPage(Func<Screen> page);
    /// <summary>Filters for the picture of films, and for any plugin that shows moving pictures.</summary>
    void AddFilters(IEnumerable<VideoFilter> filters);
    /// <summary>Finds and downloads titles for Discover and the pages of films and series.</summary>
    void AddDownloads(IDownloadSource source);
    /// <summary>Answers what is said into the remote when it is more than a title or a command. The last one added counts. Since version 29.</summary>
    void AddAssistant(Assistant assistant);
    /// <summary>Offers something of its own to the plugins that need this one. Both sides must know the type, so it comes from an assembly of this plugin.</summary>
    void Provide<T>(T service) where T : class;
    /// <summary>
    /// What admins of a VibeCast server can allow or forbid each group there, beside the server's own permissions. It reaches the server with the VibeCast of
    /// an admin who has this plugin. Until then, and on an older server, everybody may do all of it. Ask with <see cref="IServer.Can"/>. Since version 52.
    /// </summary>
    void AddPermissions(PluginPermissions permissions);
    /// <summary>Something that the owner of a VibeCast server can share with the people on it, under Settings > VibeCast > Server > Sharing. Since version 53.</summary>
    void AddAccess(IServerAccess access);
    /// <summary>What a plugin this one requires has provided, or null.</summary>
    T? Get<T>() where T : class;

    // ---- What a plugin may use ----

    /// <summary>Every filter there is, of every plugin.</summary>
    IReadOnlyList<VideoFilter> Filters { get; }
    /// <summary>Filters came or went.</summary>
    event Action? FiltersChanged;

    /// <summary>Finds what there is to watch and play, says what is on, and opens it. Since version 29.</summary>
    IGuide Guide { get; }
    /// <summary>
    /// Lays a page over whatever is on, also over a film or a streaming app, which stays as it is. It gets every button until it closes. It must be
    /// transparent where the rest should be seen, and is laid out for 1080 lines. Over a video keep moving parts small, for Windows has to put
    /// them together. Back closes it unless the page uses it. Null closes it. Since version 29.
    /// </summary>
    void ShowOver(Screen? page, Action? closed = null);
    /// <summary>Pauses the video that is on, and gives back what makes it go on. Null when nothing plays. Since version 29.</summary>
    Action? Hold();
    /// <summary>Opens a page over the one in front.</summary>
    void Open(Screen screen);
    /// <summary>Closes the page in front, as Back does.</summary>
    void CloseScreen();
    void GoHome();
    /// <summary>The settings, at the section with this name.</summary>
    void ShowSettings(string section);
    /// <summary>A list over the page: at the side, or at a point of the window. It can lie over a native window too.</summary>
    void ShowMenu(Func<IEnumerable<MenuItem>> items, string title, MenuCard? card = null, Action? closed = null);
    /// <summary>
    /// A page to write a line on, with the remote, a controller or the keyboard. <paramref name="done"/> gets it, and says what is wrong with it,
    /// or null, which closes the page. Since version 9.
    /// </summary>
    void Write(string title, string help, string start, int most, Func<string, Task<string?>> done);
    /// <summary>A few words at the top right for a moment, over whatever is on. For something that is over while people do other things. Since version 9.</summary>
    /// <param name="icon">One of MenuIcons.</param>
    void Tell(string title, string text, string icon);
    /// <summary>Lines near the top of VibeCast's menu, wherever it is opened. For what goes on in the background. Asked for each time. Since version 9.</summary>
    void AddMenu(Func<IEnumerable<MenuItem>> items);
    /// <summary>A film, a streaming app or a game is on, which something in the background should not disturb. Since version 9.</summary>
    bool Playing { get; }
    /// <summary>
    /// Nothing runs that work in the background, such as large downloads, could disturb: the home page or a page of this plugin is on, or the screensaver. False
    /// beside a video, a game, a streaming app, the pages of others and the full view of Airplanes. On any thread. Since version 28.
    /// </summary>
    bool Quiet { get; }
    /// <summary>How long nobody has pressed anything. With Quiet it tells when to begin something large. On any thread. Since version 28.</summary>
    TimeSpan Idle { get; }
    /// <summary>Whether a menu lies over the page.</summary>
    bool MenuOpen { get; }
    /// <summary>
    /// A small strip over the page in front, which keeps running: Up and Down try each filter, Left and Right its presets. Until it closes it gets
    /// every button that comes as Nav. Since version 2.
    /// </summary>
    void TryFilters(FilterSteps steps, Action? closed = null);
    /// <summary>
    /// Does what a button of the remote does. For devices that a plugin reads itself, such as a game controller. VibeCast reads controllers too: a
    /// plugin that has called this has them for itself on its own pages, and on all others VibeCast takes them and ignores this.
    /// </summary>
    void Press(Nav key);
    /// <summary>
    /// For a page of the plugin that follows how long a button of a remote is held, such as a game with a pointer. While it is in front with nothing over
    /// it, <paramref name="takes"/> gets each button first: true when it goes down, and false when it is let go. What it answers when it goes down says
    /// whether it has it. Then the page gets no Nav for it, and always hears that it was let go, also when something lies over it by then. Home, Menu and
    /// the volume never come here, and neither do remotes that only tell of presses: their buttons come as Nav. Null ends it. Since version 26.
    /// </summary>
    void HoldRemote(Func<Nav, bool, bool>? takes);
    /// <summary>
    /// VibeCast asks for something with the controller for a moment, such as a reaction for the party, while a game goes on. A plugin that reads
    /// controllers itself takes nothing from them then. May be asked from any thread. Since version 9.
    /// </summary>
    bool ButtonsTaken { get; }
    /// <summary>
    /// The page in front shows people of the party itself, with the middle of each face here on a page of 1920 by 1080. Their reactions and messages
    /// come out of there then, and nobody is shown twice. Null when it no longer does. Since version 11.
    /// </summary>
    void PlacePeople(IReadOnlyDictionary<string, Point>? places);
    /// <summary>
    /// Somebody of the party was clicked on a page that shows them: opens the party with what there is to do with them. Those of
    /// <see cref="PlacePeople"/> over a game that runs answer to the mouse without this. Since version 19.
    /// </summary>
    void OpenPerson(string id);
    /// <summary>
    /// The game of another program that the plugin has started has the screen, or null when it has ended. The logo button of a controller opens
    /// VibeCast's menu over it then, and neither the Game Bar nor Steam. Say it again when its window is another one. Since version 15.
    /// </summary>
    void UnderGame(GameUnder? game);
    /// <summary>Darkens the whole screen, swaps what is on it, and lets it be seen. For the change between VibeCast and another program. Since version 15.</summary>
    void Curtain(Action swap);
    /// <summary>VibeCast is in front, so that a device it reads itself is meant for it.</summary>
    bool InFront { get; }
    Window Window { get; }
    /// <summary>The size of a page, which is 16:9 in the middle of a wider screen, and how much a page laid out for 1080 lines is enlarged in it.</summary>
    Size ViewSize { get; }
    double UiScale { get; }
    /// <summary>A picture from the web, kept on the disk for the next time. Null when there is none. Only for https addresses.</summary>
    Task<BitmapSource?> Picture(string url, int width, CancellationToken ct = default);

    /// <summary>The screen can show HDR, and whether it does now.</summary>
    (bool Supported, bool On) Hdr { get; }
    /// <summary>Switches Windows to HDR, or back to how it was. VibeCast puts it back by itself when the app of the plugin is left.</summary>
    Task UseHdr(bool on);
    /// <summary>
    /// Has Windows send surround to the TV or receiver while a sound of the plugin needs it, and puts it back after that. Without it everything is mixed
    /// down to stereo on most of them. Wait for it before the sound starts. Does nothing where only stereo is possible, or the person does not want it. Since version 22.
    /// </summary>
    Task UseSurround(bool on);

    /// <summary>
    /// Music that goes on while people look around in VibeCast. The media buttons work it on every page that has no video, and it is asked to rest before
    /// anything else with a sound opens. Since version 51.
    /// </summary>
    void AddMusic(IMusic music);
    /// <summary>
    /// Sets Windows to the 44.1 kHz and 24 bits that music is made with, where the output takes that, and puts it back after that. Otherwise Windows
    /// converts it to what the output is set to, mostly 48 kHz. What plays at that moment stops for a blink, so ask for it before the music starts.
    /// It is put back by itself before anything else with a sound opens. Does nothing beside a video or with Atmos in Windows. Since version 51.
    /// </summary>
    Task UseMusicFormat(bool on);

    /// <summary>Where the Plex server answers, such as https://192-168-1-20.abc.plex.direct:32400. Null without one.</summary>
    string? PlexAddress { get; }
    /// <summary>Every address the person's Plex servers have, at home and outside.</summary>
    Task<List<string>> PlexAddresses();

    /// <summary>The VibeCast server this VibeCast is connected to, for what people share there. Always there, also without one. Since version 7.</summary>
    IServer Server { get; }

    /// <summary>Encrypts a secret for this Windows user, so that a file with it is useless elsewhere.</summary>
    string Protect(string secret);
    string? Unprotect(string? secret);
    /// <summary>Runs something on the interface thread.</summary>
    void Later(Action action);
    /// <summary>Writes down a problem in plugins.log, in VibeCast's folder.</summary>
    void Log(string line);
}

/// <summary>
/// The VibeCast server. What it offers a plugin is asked for by its path, so that both can grow without this library. Anything but asking comes
/// on the interface thread. Asking throws a ServerRefused with a reason for the screen, or what a connection throws when it breaks.
/// </summary>
public interface IServer
{
    /// <summary>This VibeCast belongs to a server, whether or not that answers now.</summary>
    bool Joined { get; }
    bool Online { get; }
    /// <summary>Tells servers apart. Null without one.</summary>
    string? Id { get; }
    string Title { get; }
    /// <summary>Whoever uses this VibeCast.</summary>
    Person? Me { get; }
    IReadOnlyList<Person> People { get; }
    /// <summary>The people they watch and play together with. Null without a party, and while the server is away. Since version 8. Who is which player is in it since version 20.</summary>
    Party? Party { get; }
    /// <summary>
    /// Whether the groups of whoever uses this VibeCast allow something on the server. For a permission that the plugin added, its id is "plugin.permission",
    /// such as "retro.library". True without a server, on an older one, and for what the server has not heard of. Since version 52.
    /// </summary>
    bool Can(string permission);
    /// <summary>Anything of the above is another one now.</summary>
    event Action? Changed;
    /// <summary>The server or somebody on it sent a message.</summary>
    event Action<Live>? Heard;
    /// <summary>Sends a message without waiting. Lost when the server is away.</summary>
    void Say(Live message);
    /// <summary>
    /// What is in focus on the page of the plugin, for those in the party who follow along. App is the id of the plugin's app. Say it as often as it
    /// changes; it goes out a few times a second at most, and stops counting when the app is left. Since version 17.
    /// </summary>
    void Browses(Browsing? now);
    /// <summary>What somebody in the party looks at, when they have said it. Since version 17.</summary>
    Browsing? BrowsingOf(string person);
    /// <summary>The person with this id looks at something else. Since version 17.</summary>
    event Action<string>? BrowsingChanged;

    Task<T> Ask<T>(System.Net.Http.HttpMethod how, string path, object? body = null, CancellationToken ct = default);
    /// <summary>A file, or a part of it, as it arrives.</summary>
    Task<System.IO.Stream> Read(string path, long from = 0, long? count = null, CancellationToken ct = default);
    /// <summary>Sends a file whose length is known.</summary>
    Task Write(string path, System.IO.Stream from, CancellationToken ct = default);
    /// <summary>A connection of its own, for what never stops.</summary>
    Task<System.Net.WebSockets.WebSocket> Open(string path, CancellationToken ct = default);
}

/// <summary>Music that a plugin plays in the background. All of it is asked for on the interface thread. Since version 51.</summary>
public interface IMusic
{
    bool Playing { get; }
    /// <summary>A media button that nothing else has a use for: PlayPause, Play, Pause, Stop, Next or Previous. True when it did something.</summary>
    bool Press(Nav key);
    /// <summary>Something else with a sound opens. Pauses the music, and is done when it can't be heard any more, or after a second or two. It does not go on by itself.</summary>
    Task Rest();
}

/// <summary>A game of another program, which VibeCast's menu can lie over.</summary>
/// <param name="Window">Its window.</param>
/// <param name="Return">Gives it the screen and the keyboard, with VibeCast right behind it.</param>
/// <param name="Close">Asks it to end.</param>
public sealed record GameUnder(string Title, nint Window, Action Return, Action Close)
{
    /// <summary>For the top of the menu.</summary>
    public string? Detail { get; init; }
    public Task<BitmapSource?>? Picture { get; init; }
}

/// <summary>An app that a plugin adds. Open makes its first page, each time it is chosen.</summary>
public sealed record PluginApp(string Id, Look Look, Func<Screen> Open)
{
    /// <summary>
    /// Makes the page for what somebody else in the party runs in this app, when the item of the party has its id. Since version 8. An app that
    /// shows the others what the host has gets items of the queue here too, which the host chose to open. Since version 12.
    /// </summary>
    public Func<PartyItem, Screen>? Join { get; init; }
    /// <summary>The page of this app that is in front goes on to that item by itself, so that no other one has to be opened. False when it can't. Since version 12.</summary>
    public Func<Screen, PartyItem, bool>? Takes { get; init; }
    /// <summary>What somebody else runs is on in this app right now, for one where the same page shows other things too. Since version 12.</summary>
    public Func<bool>? With { get; init; }
    /// <summary>
    /// Shows on the page in front what somebody else looks at, whom the person here follows. False when that page can't, such as when it lacks the
    /// item: then its title is shown over the page. It must do nothing when it shows that already. Since version 17.
    /// </summary>
    public Func<Screen, Browsing, bool>? Follow { get; init; }
    /// <summary>The games it has, for those who look for something to play in the whole of VibeCast. Asked for on the interface thread. Since version 29.</summary>
    public Func<IReadOnlyList<AppGame>>? Games { get; init; }
    /// <summary>What the host of a party chooses about this app, beside the other things about the party. Asked for each time. Since version 13.</summary>
    public Func<IEnumerable<MenuItem>>? Party { get; init; }
}

/// <summary>Finds films and series and downloads them into Plex. VibeCast shows its rows on the home page, and its choices on the page of each title.</summary>
public interface IDownloadSource
{
    /// <summary>Such as "Reelhound".</summary>
    string Name { get; }
    /// <summary>It is connected. Until then only a way to connect is shown.</summary>
    bool Ready { get; }
    /// <summary>Ready changed.</summary>
    event Action? Changed;
    /// <summary>What it is and what connecting brings, for the tile on the home page.</summary>
    string About { get; }
    /// <summary>The page that connects it.</summary>
    Screen Connect();

    Task<FoundHome> HomeAsync(CancellationToken ct = default);
    /// <summary>Titles like the ones that were watched.</summary>
    Task<List<FoundTitle>> RecommendAsync(List<Seed> watched, CancellationToken ct = default);
    /// <summary>What it is downloading, and what came lately.</summary>
    Task<ProgressList> ProgressAsync(CancellationToken ct = default);
    /// <summary>One title with what can be done for it. Type is "movie" or "tv", the number is TMDB's.</summary>
    Task<FoundTitle> TitleAsync(string type, int id, CancellationToken ct = default);
    /// <summary>Does one of the title's options. Says why not, or null when it was done.</summary>
    Task<string?> ActAsync(string type, int id, string option, CancellationToken ct = default);
    /// <summary>What went wrong, in words for the screen.</summary>
    string Why(Exception e);
}

/// <summary>Something a plugin does for the owner of a VibeCast server, which they can share with the people on it. Since version 53.</summary>
/// <param name="Id">For the plugin alone, of small letters, digits and "-". It has to stay the same.</param>
/// <param name="Name">What it is, in one or two words, such as "Recordings".</param>
/// <param name="Help">Tells the owner what people can do with it.</param>
/// <param name="Ask">Tells somebody on the server what they get, before they connect to it.</param>
public sealed record AccessOffer(string Id, string Name, string Help, string Ask);

/// <summary>
/// Lets the people of a VibeCast server use what its owner has connected this plugin to, each with a connection of their own that can be taken back. VibeCast
/// asks for it and the server says who may have it, so the plugin only makes and uses the credentials. The same plugin is at work on both sides.
/// Everything here is called on the interface thread. Since version 53.
/// </summary>
public interface IServerAccess
{
    AccessOffer Offer { get; }

    /// <summary>Why this VibeCast can't let others in, in words for the screen, or null when it can.</summary>
    Task<string?> WhyNotAsync(CancellationToken ct = default);
    /// <summary>
    /// Makes a credential that lets one device of one person in, once and only for some minutes. VibeCast doesn't read it, and only that device can. 4 KB at
    /// most, and nothing may write it down.
    /// </summary>
    Task<string> LetAsync(string person, string device, string name, CancellationToken ct = default);
    /// <summary>Takes back what one device of a person was given, or all of theirs. It is no error when there is nothing.</summary>
    Task TakeBackAsync(string person, string? device, CancellationToken ct = default);

    /// <summary>The id of the server that the person here was let in by, or null. Somebody's own connection stays in use beside it.</summary>
    string? From { get; }
    /// <summary>Connected by the person here, without a server.</summary>
    bool Own { get; }
    /// <summary>Connects with a credential from that server. Gives why it didn't work, or null.</summary>
    Task<string?> UseAsync(string credential, string server, string serverName, CancellationToken ct = default);
    /// <summary>Forgets what the server gave. Somebody's own connection stays.</summary>
    void Drop();
}
