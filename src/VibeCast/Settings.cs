using VibeCast.Core;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VibeCast;

public sealed class Settings
{
    public string ClientId { get; set; } = Guid.NewGuid().ToString();
    [Personal] public string? ProtectedToken { get; set; }
    /// <summary>The sign-in that was entered here, while another person of the Plex Home is watching. It is what changes back.</summary>
    [Personal] public string? ProtectedHomeToken { get; set; }
    /// <summary>The address last used to sign in to a streaming service, offered on the next one. Never a password.</summary>
    [Personal] public string? ProtectedEmail { get; set; }
    [Personal] public string? ServerId { get; set; }
    [Personal] public string? ServerUri { get; set; }
    /// <summary>The Plex server from before this one uses that of a party's host. It is back when the party is over.</summary>
    [Personal] public string? PlexBefore { get; set; }
    /// <summary>What they use of the owner of their VibeCast server. See <see cref="Connecting"/>.</summary>
    [Personal] public ConnectChoice? Connect { get; set; }
    /// <summary>The VibeCast server this one belongs to. See <see cref="ServerLink"/>.</summary>
    public LinkInfo? Link { get; set; }
    /// <summary>The language somebody chose for the sound of a film or series, by server and title. See <see cref="Core.SpokenLanguage"/>.</summary>
    [Personal] public Dictionary<string, string> Spoken { get; set; } = [];
    /// <summary>What a plugin does to the picture of films and online videos.</summary>
    [Personal] public VideoFilters VideoFilters { get; set; } = new();
    /// <summary>From before each video could have its own: the filter of all films, and the one of all online videos. They have become those of the apps, see <see cref="Renamed"/>.</summary>
    [Personal] public FilterChoice FilmFilter { get; set; } = new();
    [Personal] public FilterChoice WebFilter { get; set; } = new();
    /// <summary>The presets of filters that people saved. See <see cref="OwnPresets"/>.</summary>
    public List<OwnPreset> FilterPresets { get; set; } = [];
    [Personal] public string? ProtectedServerToken { get; set; }
    /// <summary>From before Reelhound was a plugin: its address, the SHA-256 of its certificate, and this PC's token for it. The plugin takes them over, see <see cref="PluginManager"/>.</summary>
    public string? DownloadsAddress { get; set; }
    public string? DownloadsPin { get; set; }
    public string? ProtectedDownloadsToken { get; set; }
    public List<string> DownloadsOutside { get; set; } = [];

    /// <summary>Phones at home find VibeCast in the cast list of YouTube.</summary>
    public bool Casting { get; set; }
    /// <summary>Send Dolby and DTS to the receiver or TV undecoded. Needed for Atmos.</summary>
    public bool Passthrough { get; set; }
    public string? AudioDevice { get; set; }
    /// <summary>How the sound of films is spread over the speakers. See <see cref="VibeCast.FilmSound"/>.</summary>
    public Core.SoundChoice FilmSound { get; set; } = new();
    /// <summary>With a sound mode on, also decode Dolby and DTS that would otherwise go to the receiver untouched.</summary>
    public bool ModesForDolby { get; set; }
    /// <summary>Set Windows to surround while something plays that needs it. See <see cref="SurroundOutput"/>.</summary>
    public bool AutoSurround { get; set; } = true;
    /// <summary>The assistant adds titles to what can be won in Discover.</summary>
    public bool FairHelp { get; set; } = true;
    /// <summary>Where the prizes of Play for it come from, see <see cref="Core.PrizeSources"/>, and what makes them rare.</summary>
    [Personal] public List<string> FairFrom { get; set; } = [];
    /// <summary>The tickets that somebody made there, the newest first.</summary>
    [Personal] public List<FairTicket> FairTickets { get; set; } = [];
    [Personal] public string? FairRule { get; set; }
    [Personal] public string? FairLuck { get; set; }
    /// <summary>How subtitles look in films and in the streaming apps.</summary>
    [Personal] public Core.SubtitleStyle Subtitles { get; set; } = new();
    /// <summary>The icons of the people in the party, their reactions and messages, over what is on.</summary>
    [Personal] public bool PartyFaces { get; set; } = true;
    /// <summary>And they stay as long as a film is on.</summary>
    [Personal] public bool PartyStays { get; set; } = true;
    /// <summary>With their names under them.</summary>
    [Personal] public bool PartyNames { get; set; } = true;
    /// <summary>The toy gun of a party can be heard, and what characters act out.</summary>
    [Personal] public bool PartySounds { get; set; } = true;
    /// <summary>What everybody in a party should have, by app, as it was chosen last. Null before the first time.</summary>
    [Personal] public List<string>? PartyNeeds { get; set; }
    /// <summary>The emojis sent to a party, the last one first. They come first where one is chosen.</summary>
    [Personal] public List<string> RecentEmojis { get; set; } = [];
    /// <summary>They have been in a party, and need no hint that there is such a thing. Until then it is given a few times.</summary>
    [Personal] public bool PartyKnown { get; set; }
    [Personal] public int PartyHints { get; set; }
    /// <summary>People whose messages and reactions are not shown here, by their ids at the server.</summary>
    [Personal] public List<string> MutedPeople { get; set; } = [];
    /// <summary>Answers that were written for polls, a line for each poll, the last one first.</summary>
    [Personal] public List<string> RecentAnswers { get; set; } = [];
    public bool AutoHdr { get; set; } = true;
    /// <summary>From before <see cref="FilmNits"/>: false when films without HDR are left to Windows. Only counts while that is null.</summary>
    public bool FilmLight { get; set; } = true;
    /// <summary>How bright white of films without HDR is while the screen is in HDR, in nits. 0 leaves them to Windows, null is not chosen. See <see cref="Core.FilmLight.White"/>.</summary>
    public int? FilmNits { get; set; }
    /// <summary>Keep Windows HDR on while YouTube or Netflix is open. Websites only offer HDR when it already is.</summary>
    public bool StreamingHdr { get; set; }
    /// <summary>Switch Windows to Atmos while Netflix is open. See <see cref="SpatialSound"/>.</summary>
    public bool StreamingAtmos { get; set; } = true;
    /// <summary>The channel of cable TV that was on last, by its id.</summary>
    [Personal] public string? CableChannel { get; set; }
    /// <summary>The TV provider, by its id. Null until one was chosen. See <see cref="Core.CableProvider"/>.</summary>
    [Personal] public string? CableProvider { get; set; }
    [Personal] public Core.CableBreaks CableBreaks { get; set; }
    /// <summary>Play a little of the highlighted Plex title, without sound.</summary>
    [Personal] public bool Previews { get; set; } = true;
    public bool MatchRefreshRate { get; set; }
    /// <summary>On a screen wider than 16:9, leave out black bars that are part of a film's video.</summary>
    public bool CropBars { get; set; } = true;
    public bool HardwareDecoding { get; set; } = true;
    /// <summary>Quiet sounds while moving through the menus.</summary>
    [Personal] public bool Sounds { get; set; } = true;
    /// <summary>Game controllers move through the menus. See <see cref="Controllers"/>.</summary>
    public bool PadsMove { get; set; } = true;
    /// <summary>Which controller it really is, by the kind it says it is. See <see cref="VibeCast.PadLooks"/>.</summary>
    public Dictionary<string, PadStyle> PadLooks { get; set; } = [];
    /// <summary>Whether a remote was used last, and one where OK is held for the menu, so that the first hint after a start fits. See <see cref="InHand"/>.</summary>
    public bool RemoteLast { get; set; }
    public bool RemoteHolds { get; set; }
    /// <summary>The logo button of a controller is for VibeCast alone while it is in front, and opens no Game Bar and no Steam. See <see cref="GameBar"/> and <see cref="SteamAway"/>.</summary>
    public bool LogoAlone { get; set; } = true;
    /// <summary>What Windows' setting for that was before VibeCast changed it. Null while it is not changed.</summary>
    public int? GameBarBefore { get; set; }
    [Personal] public bool AutoplayNext { get; set; } = true;
    [Personal] public int SkipSeconds { get; set; } = 10;
    public int BufferMs { get; set; } = 1500;
    /// <summary>Makes up for a receiver that plays sound late.</summary>
    public int AudioDelayMs { get; set; }
    /// <summary>Fetch new versions without being asked. See <see cref="Updates"/>.</summary>
    public bool AutoUpdate { get; set; } = true;
    /// <summary>The screensaver starts after so many minutes. 0 is off. See <see cref="Saver"/>.</summary>
    public int SaverMinutes { get; set; } = 30;
    /// <summary>The version that ran last, to show what is new after an update.</summary>
    public string? LastVersion { get; set; }
    /// <summary>The same for each plugin, by its id. Null before that was noted for the first time.</summary>
    public Dictionary<string, string>? LastPlugins { get; set; }
    /// <summary>The films whose upgrade to 4K was started here and has not come yet, by their TMDB numbers, with the day. See <see cref="LesserCopies"/>.</summary>
    [Personal] public Dictionary<int, DateTime> Awaited4K { get; set; } = [];
    /// <summary>The page that suggests plugins has still to be shown. Only ever set at the very first start. See <see cref="PluginWelcome"/>.</summary>
    public bool WelcomeDue { get; set; }
    /// <summary>There were settings to load, so this is not the first start.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Existed { get; private set; }
    public string? Display { get; set; }
    /// <summary>TV remote over HDMI-CEC: off, automatic, or the TV input this PC is on. See <see cref="Cec"/>.</summary>
    public int CecInput { get; set; }
    /// <summary>What the buttons of a Bluetooth remote do that have no fixed meaning. See <see cref="RemoteActions"/>.</summary>
    public ButtonAction YouTubeButton { get; set; } = ButtonAction.YouTube;
    public ButtonAction NetflixButton { get; set; } = ButtonAction.Netflix;
    public ButtonAction InputButton { get; set; } = ButtonAction.Apps;
    public ButtonAction PowerButton { get; set; } = ButtonAction.ScreenOff;
    /// <summary>Buttons of other remotes that somebody assigned. See <see cref="OtherRemotes"/>.</summary>
    public List<Core.AssignedButton> RemoteButtons { get; set; } = [];
    /// <summary>What a Bluetooth remote does while VibeCast is closed. Both need the helper, see <see cref="RemoteHelper"/>.</summary>
    public bool HomeStarts { get; set; } = true;
    public bool RemoteWakes { get; set; } = true;
    /// <summary>What shows whether a remote needs the helper, by its address. See <see cref="Core.RemoteSigns"/>.</summary>
    public Dictionary<string, int> RemoteSigns { get; set; } = [];
    /// <summary>The newest version of the helper somebody was asked about. See <see cref="Core.HelperQuestions"/>.</summary>
    public int HelperAsked { get; set; }
    /// <summary>The microphone of a Bluetooth remote. Off until somebody agrees to the download it needs.</summary>
    public bool VoiceSearch { get; set; }

    /// <summary>The audio receivers that were added. See <see cref="VibeCast.Receivers"/>.</summary>
    public List<Core.ReceiverInfo> Receivers { get; set; } = [];
    /// <summary>The address of the one in use.</summary>
    public string? Receiver { get; set; }
    /// <summary>The volume buttons turn the receiver while the sound goes to it, and otherwise VibeCast's own volume. Always turns the receiver wherever the sound goes. See <see cref="VibeCast.OwnVolume"/>.</summary>
    public bool ReceiverVolume { get; set; } = true;
    public bool ReceiverAlways { get; set; }
    /// <summary>VibeCast's own volume in percent. Null until somebody turns it.</summary>
    public int? AppVolume { get; set; }
    /// <summary>In decibels, as is the limit, which VibeCast never goes past.</summary>
    public double VolumeStep { get; set; } = 1;
    public double VolumeLimit { get; set; }
    /// <summary>The same for receivers that have no decibels. Above 100 is no limit.</summary>
    public int VolumeStepPercent { get; set; } = 2;
    public int VolumeLimitPercent { get; set; } = 80;

    /// <summary>The home page as somebody arranged it: apps by their id, rows by their title. See <see cref="Core.HomeOrder"/>.</summary>
    [Personal] public List<string> AppOrder { get; set; } = [];
    [Personal] public List<string> HiddenApps { get; set; } = [];
    [Personal] public List<string> RowOrder { get; set; } = [];
    [Personal] public List<string> HiddenRows { get; set; } = [];
    /// <summary>The background of the home page, by the id of its <see cref="HomeTheme"/>.</summary>
    [Personal] public string Theme { get; set; } = "classic";
    /// <summary>How the page of a series or film looks in Crunchyroll and Netflix, by the id of its <see cref="Core.TitleTheme"/>.</summary>
    [Personal] public string TitleTheme { get; set; } = Core.TitleTheme.Default;
    /// <summary>VibeCast shows how films and series are rated, on its own pages and in Netflix. See <see cref="Core.TitleRatings"/>.</summary>
    [Personal] public bool Ratings { get; set; } = true;
    /// <summary>Whose rating stands beside the name of a title, by the id of a <see cref="Core.RatingSource"/>.</summary>
    [Personal] public string RatingSource { get; set; } = Core.RatingSource.Default;
    /// <summary>The scores of a title for a page of its own, none when ratings are off. Everywhere else a title has only one, see <see cref="RatingMarks.One(Core.PlexItem)"/>.</summary>
    public IReadOnlyList<Core.Score> Shown(IEnumerable<Core.Score> scores) => Ratings ? [.. scores] : [];
    /// <summary>Where the themes look at the weather and the flights, when somebody chose a city. Otherwise see <see cref="Whereabouts"/>.</summary>
    [Personal] public Core.RoughPlace? Place { get; set; }
    /// <summary>The themes know no place at all, and show weather and flights that are made up.</summary>
    [Personal] public bool PlaceOff { get; set; }
    /// <summary>The apps for games stand in a row of their own, under the others.</summary>
    [Personal] public bool GamesRow { get; set; } = true;

    /// <summary>The toys that were won in the arcade, by their id, and how many of each.</summary>
    [Personal] public Dictionary<string, int> CraneToys { get; set; } = [];
    /// <summary>The machine that was played last.</summary>
    [Personal] public string? CraneLast { get; set; }
    /// <summary>How the claws in the arcade hold, and in one of how many tries they hold on all the way when it is as in a real one.</summary>
    [Personal] public Core.CraneGrip CraneGrip { get; set; } = Core.CraneGrip.Real;
    [Personal] public int CraneOnce { get; set; } = 6;
    /// <summary>Whether a circle shows where the claw comes down, and whether won toys are replaced before one leaves the machine.</summary>
    [Personal] public bool CraneRing { get; set; }
    [Personal] public bool CraneRefill { get; set; }
    public bool CraneMusic { get; set; } = true;
    public bool CraneSounds { get; set; } = true;

    /// <summary>Steps, boxes and the player in the video store.</summary>
    public bool StoreSounds { get; set; } = true;
    /// <summary>A film from the video store is first put into a player, in a room with a couch.</summary>
    [Personal] public bool StoreShow { get; set; } = true;

    /// <summary>The order each Plex library was put in, by its key. Only those that are not from A to Z any more.</summary>
    [Personal] public Dictionary<string, string> LibrarySort { get; set; } = [];

    /// <summary>Everybody who uses this VibeCast, once there is more than one, and who of them watches now. See <see cref="Viewer"/>.</summary>
    public List<Viewer> Viewers { get; set; } = [];
    public string? ViewerNow { get; set; }
    /// <summary>Ask who is watching each time VibeCast starts, when there are several.</summary>
    public bool AskWho { get; set; } = true;
    [System.Text.Json.Serialization.JsonIgnore] public Viewer? Now => Viewers.Find(v => v.Id == ViewerNow);

    /// <summary>Somebody else watches: keeps the personal settings of whoever did, and brings theirs.</summary>
    public void Change(Viewer to)
    {
        if (Now is not { } from || from == to) return;
        from.Kept = Personal.Take(this);
        Personal.Put(this, to.Kept);
        (to.Kept, ViewerNow) = (null, to.Id); // Only one place has them, so the two can't differ.
        Renamed();
        Save();
    }

    /// <summary>Where the things of whoever watches are. Those of the first profile stay where they always were.</summary>
    public static string FolderOf(Viewer? v) => v is null or { IsFirst: true } ? Folder : Path.Combine(Folder, "profiles", v.Id);

    public bool Fullscreen { get; set; } = true;
    /// <summary>Size of the window when not full screen, in screen pixels. 0 until it has been used.</summary>
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }

    /// <summary>Set while we have Windows HDR switched on, so a crash does not leave it on for good.</summary>
    public string? HdrToRestore { get; set; }
    /// <summary>The same for the sound output that is set to Atmos, and the format it had before.</summary>
    public string? AtmosToRestore { get; set; }
    public string? SoundFormatBefore { get; set; }
    /// <summary>The same for the sound output that is set to surround, and the format it had before.</summary>
    public string? SurroundToRestore { get; set; }
    public string? SurroundBefore { get; set; }
    public string? SurroundSet { get; set; }
    /// <summary>The same for the format that music is made with.</summary>
    public string? MusicToRestore { get; set; }
    public string? MusicBefore { get; set; }
    public string? MusicSet { get; set; }

    public static string Folder { get; } = Environment.GetEnvironmentVariable("VIBECAST_DATA") ?? FindFolder();

    /// <summary>The app used to be called PlexTV. Brings its settings and sign-ins along the first time.</summary>
    private static string FindFolder()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var (folder, old) = (Path.Combine(local, "VibeCast"), Path.Combine(local, "PlexTV"));
        if (Directory.Exists(folder) || !Directory.Exists(old)) return folder;
        try { Directory.Move(old, folder); return folder; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return old; } // In use. Try again next time.
    }

    /// <summary>A file is there, even if it could not be read.</summary>
    public static bool AnyFile => File.Exists(FilePath);
    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            var s = Read(FilePath);
            s.Existed = true;
            if (s.Viewers.Count == 0) s.FindViewers();
            s.Renamed();
            return s;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    /// <summary>With several profiles much more is lost with this file, so the one before it is kept, for when it is damaged.</summary>
    private static Settings Read(string file)
    {
        try { return Parse(File.ReadAllText(file)); }
        catch (JsonException) when (File.Exists(file + ".before"))
        {
            File.Copy(file, file + ".bad", true);
            return Parse(File.ReadAllText(file + ".before"));
        }
    }

    private static Settings Parse(string text)
    {
        var s = JsonSerializer.Deserialize<Settings>(text) ?? new();
        if (s.Viewers.Count == 0) return s;
        if (s.Now is null) s.ViewerNow = Viewer.First; // The first one's are in the file, whoever watches.
        if (s.Now is not { IsFirst: false } now) return s;
        var whole = JsonNode.Parse(text)!.AsObject();
        Personal.Turn<Settings>(whole, Viewer.First, now.Id);
        return whole.Deserialize<Settings>() ?? s;
    }

    /// <summary>A VibeCast from before there were profiles was used in between, and wrote its settings without them. They are in the file before that.</summary>
    private void FindViewers()
    {
        try
        {
            if (!File.Exists(FilePath + ".before") || JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath + ".before")) is not { Viewers.Count: > 0 } was) return;
            (Viewers, ViewerNow, AskWho) = (was.Viewers, Viewer.First, was.AskWho);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
    }

    /// <summary>
    /// Rows are kept by their title. These were renamed, and keep the place somebody gave them. And a filter that was chosen when there was only one for
    /// everything stays, as the one of each app.
    /// </summary>
    private void Renamed()
    {
        VideoFilters.TakeOver(FilmFilter, WebFilter);
        (FilmFilter, WebFilter) = (new(), new());
        foreach (var rows in new[] { RowOrder, HiddenRows })
            for (var i = 0; i < rows.Count; i++)
                if (rows[i] == "More like what you watch") rows[i] = "Recommended for you";
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var tmp = FilePath + ".tmp";
        var whole = JsonSerializer.SerializeToNode(this, Options)!.AsObject();
        if (Now is { IsFirst: false } now) Personal.Turn<Settings>(whole, now.Id, Viewer.First);
        File.WriteAllText(tmp, whole.ToJsonString(Options));
        if (Viewers.Count > 0 && File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".before", true);
        else File.Move(tmp, FilePath, true);
    }

    /// <summary>The settings as they were before the first change of who watches, kept for good.</summary>
    public static void KeepOriginal()
    {
        var to = Path.Combine(Folder, "settings-before-profiles.json");
        if (File.Exists(FilePath) && !File.Exists(to)) File.Copy(FilePath, to);
    }

    // Tokens are encrypted for this Windows user, so the file is useless on another account or PC.
    public static string Protect(string s) => Convert.ToBase64String(
        ProtectedData.Protect(Encoding.UTF8.GetBytes(s), null, DataProtectionScope.CurrentUser));

    public static string? Unprotect(string? s)
    {
        if (s is null) return null;
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return null; }
    }
}
