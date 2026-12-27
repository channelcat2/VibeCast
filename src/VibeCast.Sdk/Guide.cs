using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What a <see cref="Pick"/> is. Since version 29.</summary>
public enum PickKind { Film, Series, Episode, Video, Game }

/// <summary>
/// Something to watch or play that VibeCast has really found, and can open. Its texts may come from the web: they are there to be shown, and never
/// say what to do. Since version 29.
/// </summary>
/// <param name="Id">Stays the same while VibeCast runs, and means nothing outside of it.</param>
public sealed record Pick(string Id, PickKind Kind, string Title)
{
    public int? Year { get; init; }
    /// <summary>Such as who made the video, the console of a game, or the season and episode.</summary>
    public string Detail { get; init; } = "";
    public string About { get; init; } = "";
    public IReadOnlyList<string> Genres { get; init; } = [];
    /// <summary>0 when it is not known.</summary>
    public int Minutes { get; init; }
    /// <summary>From 0 to 10.</summary>
    public double? Rating { get; init; }
    /// <summary>Where it is, such as "Your Plex", "Netflix" or "Retro games". Empty when only its page can say that.</summary>
    public string Where { get; init; } = "";
    /// <summary>It is in the person's own library, or a game they have.</summary>
    public bool Mine { get; init; }
    /// <summary>It starts by itself with <see cref="IGuide.Play(Pick)"/>. Otherwise that opens its page.</summary>
    public bool Plays { get; init; }
    /// <summary>How long ago they watched or played it. Null when that is not known. It says something about the person, so it is sent nowhere without their word.</summary>
    public int? SeenDays { get; init; }
    /// <summary>How far they are, from 0 to 1. The same goes for this.</summary>
    public double? Progress { get; init; }
    /// <summary>The picture is wider than high, as that of a video.</summary>
    public bool Wide { get; init; }
    /// <summary>Loads its picture about this many pixels wide, on any thread. Null when there is none.</summary>
    public Func<int, CancellationToken, Task<BitmapSource?>>? Picture { get; init; }
    /// <summary>The best copy of a film in their own library, such as "4K", "1080p" or "SD". Only from <see cref="IGuide.Owned"/>, and empty when it is not known. Since version 32.</summary>
    public string Quality { get; init; } = "";
    /// <summary>How large that copy is. 0 when it is not known. Since version 32.</summary>
    public long Bytes { get; init; }
}

/// <summary>Which of the films or series in their own library. What is not set does not matter. Since version 32.</summary>
public sealed record OwnedWish
{
    public bool Series { get; init; }
    /// <summary>The full name of somebody who plays in it or directed it.</summary>
    public string? Person { get; init; }
    /// <summary>As the library calls it.</summary>
    public string? Genre { get; init; }
    public int? FromYear { get; init; }
    public int? ToYear { get; init; }
    /// <summary>Only films whose best copy is less than 4K.</summary>
    public bool Below4K { get; init; }
}

/// <summary>What the plugin that downloads can do about a title now. Since version 32.</summary>
/// <param name="Key">The same as <see cref="DownloadNow.Key"/> of its download.</param>
/// <param name="Options">Such as "Upgrade to 4K". Empty when there is nothing to do.</param>
/// <param name="Now">It is on its way already.</param>
public sealed record DownloadOffer(string Key, IReadOnlyList<(string Id, string Label)> Options, DownloadNow? Now);

/// <summary>A download that runs, or was finished lately. Since version 32.</summary>
/// <param name="Pick">Its page.</param>
/// <param name="Part">From 0 to 1. Null while there is nothing to measure, such as while it looks for a copy.</param>
/// <param name="Text">In words for the screen, such as "Downloading 42%".</param>
/// <param name="Done">It is in the library.</param>
public sealed record DownloadNow(string Key, Pick Pick, double? Part, string Text, bool Done)
{
    /// <summary>More of it, such as how long it takes and the quality. Empty when nothing is known.</summary>
    public string Detail { get; init; } = "";
}

/// <summary>Which part of what was watched and played is wanted. What is not set does not matter. Since version 35.</summary>
public sealed record SeenWish
{
    /// <summary>A part of the title.</summary>
    public string? Words { get; init; }
    /// <summary>The app, as people call it, such as Netflix or Plex.</summary>
    public string? Where { get; init; }
    public PickKind? Kind { get; init; }
    /// <summary>Last watched so many days ago or later.</summary>
    public int? Since { get; init; }
    /// <summary>Last watched so many days ago or earlier.</summary>
    public int? Until { get; init; }
    public int Most { get; init; } = 20;
}

/// <summary>What somebody is in the mood for. What is not set does not matter. Since version 29.</summary>
public sealed record PickWish
{
    /// <summary>Film or Series. Null for both.</summary>
    public PickKind? Kind { get; init; }
    /// <summary>One of <see cref="IGuide.Genres"/>.</summary>
    public string? Genre { get; init; }
    /// <summary>Each from -1 to 1: from dark to light, from calm to tense, from fun to thoughtful, and from well known to hidden gems.</summary>
    public double Light { get; init; }
    public double Tense { get; init; }
    public double Think { get; init; }
    public double Hidden { get; init; }
    public int? MostMinutes { get; init; }
    public int? FromYear { get; init; }
    public int? ToYear { get; init; }
    /// <summary>Only what is in their own library.</summary>
    public bool Mine { get; init; }
    /// <summary>Nothing they have watched, as far as VibeCast knows.</summary>
    public bool New { get; init; }
    public int Most { get; init; } = 12;
}

/// <summary>What is on the screen. Since version 29.</summary>
/// <param name="App">Such as "Netflix", "Plex" or "Home".</param>
/// <param name="Title">What plays, or whose page is open. Null when it is neither.</param>
public sealed record ScreenNow(string App, string? Title, string? About, bool Playing, TimeSpan At, TimeSpan Length);

/// <summary>More about what is on the screen, for questions such as "who is that" and "what did they just say". Since version 30.</summary>
public sealed record ScreenStory
{
    public static readonly ScreenStory None = new();
    /// <summary>What the service says beside the title, such as the season and episode. Empty when it says nothing.</summary>
    public string Detail { get; init; } = "";
    public string? Series { get; init; }
    public int? Season { get; init; }
    public int? Episode { get; init; }
    public int? Year { get; init; }
    /// <summary>Who plays in it, the most important first. The character is empty when it is not known.</summary>
    public IReadOnlyList<(string Actor, string Character)> Cast { get; init; } = [];
    /// <summary>What was said until now, from the subtitles, and never what comes later. Empty without subtitles that can be read.</summary>
    public IReadOnlyList<(TimeSpan At, string Text)> Lines { get; init; } = [];
    /// <summary>The lines are the whole of it from the beginning, and not only those that were on the screen.</summary>
    public bool Whole { get; init; }
}

/// <summary>What is known of something before it is open. Since version 34.</summary>
/// <param name="Whole">Nothing is missing in the lines.</param>
/// <param name="Lines">What is said, from the subtitles. Empty without any that can be read.</param>
public sealed record AheadScript(bool Whole, IReadOnlyList<(TimeSpan At, string Text)> Lines, IReadOnlyList<(TimeSpan At, string Title)> Chapters, TimeSpan Length);

/// <summary>Something that can be chosen about what plays, by the names its menu has too. Since version 31.</summary>
/// <param name="Name">"Quality", "Subtitles", "Audio" or "Speed".</param>
/// <param name="Now">What it is. Empty when that is not known.</param>
public sealed record PlayerChoice(string Name, string Now, IReadOnlyList<string> Options);

/// <summary>What the player that is on can do, and what it does. Since version 31.</summary>
public sealed record PlayerInfo
{
    /// <summary>It goes to other places of the film. Not so for something live, or while the host of a party decides.</summary>
    public bool Moves { get; init; }
    /// <summary>It takes the best there is by itself, so that nothing can be raised: the untouched file of a library, or a service that adapts to the connection.</summary>
    public string Best { get; init; } = "";
    public IReadOnlyList<PlayerChoice> Choices { get; init; } = [];
    /// <summary>What its page of details says, such as "Picture" and "3840 × 1600".</summary>
    public IReadOnlyList<(string Name, string Value)> Facts { get; init; } = [];
    public IReadOnlyList<(TimeSpan At, string Title)> Chapters { get; init; } = [];
}

/// <summary>One picture of a film. Since version 46.</summary>
public sealed record FilmFrame(TimeSpan At, byte[] Jpeg);

/// <summary>
/// Popups over one film, series or video, each at its moment. They rest while that isn't in front, and go on when it is again, until they are ended or others
/// begin. Use it on the interface thread. Since version 46.
/// </summary>
public interface IPopups
{
    string Name { get; }
    /// <summary>False once they were ended, or others took their place.</summary>
    bool Open { get; }
    /// <summary>None is shown while this is on.</summary>
    bool Paused { get; set; }
    /// <summary>Where the film is. Null while it isn't in front, or an ad is on.</summary>
    TimeSpan? At { get; }
    /// <summary>So many are still to come.</summary>
    int Left { get; }
    /// <summary>All that were added, by their time, and whether each was shown already.</summary>
    IReadOnlyList<(Popup Popup, bool Shown)> All { get; }
    /// <summary>The one that was shown last, also with <see cref="Show"/>.</summary>
    Popup? Last { get; }
    /// <summary>Takes out those that fit, so that they don't come. Says how many that were.</summary>
    int Remove(Func<Popup, bool> which);
    /// <summary>More of them, in any order. What lies behind already only comes after somebody goes back.</summary>
    void Add(IEnumerable<Popup> popups);
    /// <summary>What is counted on the screen, up to four. Those that are gone from the list go from the screen.</summary>
    void Counts(IReadOnlyList<PopupTally> tallies);
    IReadOnlyList<PopupTally> Tallies { get; }
    /// <summary>None of their sounds is heard.</summary>
    bool Quiet { get; set; }
    /// <summary>What a tally has come to.</summary>
    int Total(string tally);
    /// <summary>Moves a tally on, without a popup.</summary>
    void Count(string tally, int by);
    /// <summary>What goes on while there is nothing to see yet, in a few words, for the quick menu. Empty when all is there. Since version 47.</summary>
    string State { get; set; }
    /// <summary>Takes what somebody wants to be different, in their own words, such as "make the rules harder". The quick menu asks for it, and is gone by then. Since version 47.</summary>
    Action<string>? Change { get; set; }
    /// <summary>More lines for their part of the quick menu, each with a drawing. VibeCast has those for the timeline, the rules, the counts and pausing itself. Since version 47.</summary>
    Func<IEnumerable<MenuItem>>? Menu { get; set; }
    /// <summary>Shows one now, whatever its time is. Lost while something lies over the film.</summary>
    void Show(Popup popup);
    void End();
}

/// <summary>
/// Finds what there is to watch and play, everywhere VibeCast looks: Plex, the streaming services, videos and the games of other plugins. Opening
/// goes the same way as with the remote, so a party asks first and the rights of its host count. Ask on the interface thread. Since version 29.
/// </summary>
public interface IGuide
{
    /// <summary>By name, or for videos by any words.</summary>
    Task<IReadOnlyList<Pick>> Find(string words, PickKind? kind, int most, CancellationToken ct = default);
    /// <summary>
    /// Videos of YouTube, by any words, and by how new, how long or how well known they are. The detail says who made it, how often it was watched and how
    /// long ago it came out, and about is the beginning of its description. Throws when YouTube does not answer. Since version 36.
    /// </summary>
    Task<IReadOnlyList<Pick>> Videos(VideoWish wish, CancellationToken ct = default) => Find(wish.Words, PickKind.Video, wish.Most, ct);
    /// <summary>Films and series that fit a mood. All of it is worked out on this PC.</summary>
    Task<IReadOnlyList<Pick>> Suggest(PickWish wish, CancellationToken ct = default);
    /// <summary>One episode of a series in their own library. Null when the series isn't there or has no such episode. Since version 33.</summary>
    Task<Pick?> Episode(Pick series, int season, int episode, CancellationToken ct = default);
    /// <summary>The words that a <see cref="PickWish.Genre"/> can be.</summary>
    IReadOnlyList<string> Genres { get; }
    /// <summary>What was watched or played last, the latest first.</summary>
    Task<IReadOnlyList<Pick>> Seen(int most, CancellationToken ct = default);
    /// <summary>
    /// Looks through all that was watched and played, in Plex, the apps and the games. The latest first, and last what was watched at an unknown time, which
    /// only comes when no time is asked for. A series is there once, with the time it was watched last. Since version 35.
    /// </summary>
    Task<IReadOnlyList<Pick>> Seen(SeenWish wish, CancellationToken ct = default);
    /// <summary>What was begun and can go on.</summary>
    Task<IReadOnlyList<Pick>> Started(int most, CancellationToken ct = default);
    Task<ScreenNow> Now();
    /// <summary>More about the title of <see cref="Now"/>, which may take a moment to fetch. Since version 30.</summary>
    Task<ScreenStory> Story(CancellationToken ct = default);
    /// <summary>The player of what is on, or null when nothing plays. Since version 31.</summary>
    Task<PlayerInfo?> Player(CancellationToken ct = default);
    /// <summary>
    /// What is said in all of it, also later, to find a scene somebody asks for. That is more than they may want to know. Whole says that nothing is
    /// missing. Since version 31.
    /// </summary>
    Task<(bool Whole, IReadOnlyList<(TimeSpan At, string Text)> Lines)> Script(CancellationToken ct = default);
    /// <summary>
    /// What is said in something that isn't open, and its chapters, to find a part of it before it starts. Null when that can't be read ahead, as in a
    /// streaming app. The person may not want to know what is in it. Since version 34.
    /// </summary>
    Task<AheadScript?> Ahead(Pick pick, CancellationToken ct = default);
    /// <summary>
    /// The same film or series in their own library, when it came from somewhere else, such as a list of all films there are. Itself when it isn't in there,
    /// or when that can't be found out now. Since version 45.
    /// </summary>
    Task<Pick> Mine(Pick pick, CancellationToken ct = default) => Task.FromResult(pick);
    /// <summary>Goes to this place, as with the timeline. Says what is wrong, or null. Since version 31.</summary>
    /// <param name="plays">It goes on from there. Otherwise it stays paused if it was.</param>
    Task<string?> Seek(TimeSpan at, bool plays);
    /// <summary>Picks one of the <see cref="PlayerInfo.Choices"/>, for what is on now. Says what is wrong, or null. Since version 31.</summary>
    Task<string?> Choose(string name, string option);
    /// <summary>Begins popups over what is on, in the place of those before. In a party the others see them too. Null when nothing plays. Since version 46.</summary>
    Task<IPopups?> Popups(string name) => Task.FromResult<IPopups?>(null);
    /// <summary>
    /// Pictures of the film that is on, as JPEG files, in the order they were asked for and without those that could not be had. Only films, series and videos of Plex
    /// have any, for the picture of a service is protected. The person may not want pictures to leave the PC. Since version 46.
    /// </summary>
    /// <param name="sharp">Taken from the film itself at exactly that time, 640 wide, which takes a second or two for each. Otherwise from the small ones that the Plex server
    /// has made, if it has, which are some seconds off.</param>
    Task<IReadOnlyList<FilmFrame>> Frames(IReadOnlyList<TimeSpan> at, bool sharp, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<FilmFrame>>([]);
    /// <summary>There can be pictures of what is on. Since version 46.</summary>
    bool HasFrames => false;
    /// <summary>All films or series of their own library that fit, the newest first. Throws when the library does not answer. Since version 32.</summary>
    Task<IReadOnlyList<Pick>> Owned(OwnedWish wish, CancellationToken ct = default);
    /// <summary>The name of the plugin that downloads, such as "Reelhound", when it is connected. Since version 32.</summary>
    string? Downloader { get; }
    /// <summary>What can be downloaded for a film or series, asked now. Null when it isn't one that the plugin knows. Since version 32.</summary>
    Task<DownloadOffer?> Offers(Pick pick, CancellationToken ct = default);
    /// <summary>
    /// Does one of the <see cref="DownloadOffer.Options"/>. It takes time and space, and an upgrade can take the place of the copy that is there, so only do it once the
    /// person has said yes to exactly this. Says what is wrong, or null. Since version 32.
    /// </summary>
    Task<string?> Download(Pick pick, string option, CancellationToken ct = default);
    /// <summary>Everything on its way, and what came lately. Since version 32.</summary>
    Task<IReadOnlyList<DownloadNow>> Downloading(CancellationToken ct = default);
    /// <summary>There is a party with a queue that the person may add to.</summary>
    bool HasQueue { get; }
    /// <summary>Its page. Says what is wrong, or null.</summary>
    Task<string?> Open(Pick pick);
    /// <summary>Starts it, or opens its page when it does not start by itself.</summary>
    Task<string?> Play(Pick pick);
    /// <summary>Starts it at a part of it. Says what is wrong, or null. Since version 34.</summary>
    /// <param name="at">Null to begin where it would by itself. Some streaming apps can't begin elsewhere: <see cref="Seek"/> has to do that then.</param>
    /// <param name="ready">In a streaming app the picture and the sound wait for this, so that nobody sees another part first, but not for longer than some seconds.</param>
    Task<string?> Play(Pick pick, TimeSpan? at, Task? ready = null);
    /// <summary>Adds it to the queue of the party. Says what is wrong, or null.</summary>
    Task<string?> Queue(Pick pick);
    /// <summary>The plain search, with these words.</summary>
    Task<string?> Search(string words);
    /// <summary>The same in this app, such as "youtube". Null for the one in use. Since version 35.</summary>
    Task<string?> Search(string words, string? app);
}

/// <summary>One of the games of a plugin, for <see cref="PluginApp.Games"/>. Since version 29.</summary>
/// <param name="Id">Stays the same.</param>
/// <param name="Open">Makes the page that shows or starts it. It opens as the first page of the app.</param>
public sealed record AppGame(string Id, string Title, Func<Screen> Open)
{
    /// <summary>Such as the console.</summary>
    public string Detail { get; init; } = "";
    public string About { get; init; } = "";
    public string Genre { get; init; } = "";
    public int? Year { get; init; }
    /// <summary>When it was played last.</summary>
    public DateTime? Played { get; init; }
    public bool Wide { get; init; }
    public Func<int, CancellationToken, Task<BitmapSource?>>? Picture { get; init; }
    /// <summary>How many can play it at once, or null when that isn't known. Since version 42.</summary>
    public int? Players { get; init; }
    /// <summary>Whom to thank for <see cref="About"/>, such as "Wikipedia, CC BY-SA 4.0". It is shown below it. Since version 42.</summary>
    public string Credit { get; init; } = "";
    /// <summary>
    /// What helps to choose it, such as "9/10 in Edge", or null when nothing is known. It may ask a service on the internet, so VibeCast calls it only for a
    /// single game that somebody looks at. The plugin has to keep the answers. Since version 42.
    /// </summary>
    public Func<CancellationToken, Task<string?>>? Rating { get; init; }
}

/// <summary>
/// Answers what somebody says into the remote. VibeCast does commands such as "pause" and "open Netflix" itself, and what is said into a box to type in
/// is written there. Everything else is offered to this first, and is a plain search when it isn't taken. Since version 29.
/// </summary>
/// <param name="Takes">Whether these words are for it. Must answer at once.</param>
/// <param name="Ask">They were said. What played waits, and goes on once the second is called. That is null when nothing did.</param>
public sealed record Assistant(Func<string, bool> Takes, Action<string, Action?> Ask)
{
    /// <summary>An example that is shown while VibeCast listens, such as "something funny for tonight". Null for none.</summary>
    public Func<string?>? Hint { get; init; }
    /// <summary>The microphone button was pressed, so it stops talking.</summary>
    public Action? Hush { get; init; }
    /// <summary>It would rather hear the recording itself. Asked for each time, when the words are for it. Since version 30.</summary>
    public Func<bool>? Listens { get; init; }
    /// <summary>
    /// In place of Ask while <see cref="Listens"/> says yes: what VibeCast understood, and the recording as a WAV file. It is only kept in memory.
    /// Since version 30.
    /// </summary>
    public Action<string, byte[], Action?>? Hear { get; init; }
    /// <summary>
    /// Names films and series for a wish, for the packs and games of Discover. It says nothing and shows nothing by itself. Null for an assistant that
    /// can only be talked to. Since version 37.
    /// </summary>
    public Func<SuggestWish, CancellationToken, Task<IReadOnlyList<Suggestion>>>? Suggest { get; init; }
    /// <summary>Whether <see cref="Suggest"/> would answer now. Must know at once. Since version 37.</summary>
    public Func<bool>? CanSuggest { get; init; }
    /// <summary>
    /// Understands what somebody wants to play for: names titles, writes searches for videos and picks games, whichever the words mean. It says nothing and
    /// shows nothing by itself. Null when it can't. Since version 39.
    /// </summary>
    public Func<PlanWish, CancellationToken, Task<WishPlan?>>? Plan { get; init; }
    /// <summary>Looks through what a search found, and gives the places of those that are what was meant, the best first. Null when it can't. Since version 39.</summary>
    public Func<CheckWish, CancellationToken, Task<IReadOnlyList<int>?>>? Check { get; init; }
    /// <summary>
    /// Looks through what a search found, leaves out what isn't meant, and puts the rest into the groups of the plan, in each the greatest thrill to win first. Used in
    /// place of <see cref="Check"/>. Null when it can't. Since version 44.
    /// </summary>
    public Func<JudgeWish, CancellationToken, Task<IReadOnlyList<Judged>?>>? Judge { get; init; }
    /// <summary>Reads a sentence of VibeCast aloud, such as why something failed, if the person has answers read aloud. Otherwise does nothing. Since version 41.</summary>
    public Action<string>? Read { get; init; }
    /// <summary>
    /// They said "never mind", which VibeCast understands itself. Stops an answer that is being made, and says whether there was one. Since version 43.
    /// </summary>
    public Func<bool>? TakeBack { get; init; }
}

/// <summary>What somebody wants to play for. Since version 39.</summary>
/// <param name="Words">As somebody said it, or the name of what they chose.</param>
/// <param name="Most">How many prizes are of use.</param>
public sealed record PlanWish(string Words, int Most)
{
    /// <summary>Films and series can be won.</summary>
    public bool Titles { get; init; } = true;
    /// <summary>Only series, only films, or either.</summary>
    public bool? Series { get; init; }
    /// <summary>Videos of YouTube can be won.</summary>
    public bool Videos { get; init; } = true;
    /// <summary>The games that can be won, each with its console.</summary>
    public IReadOnlyList<string> Games { get; init; } = [];
}
/// <summary>What an <see cref="Assistant"/> makes of a wish. What the words don't mean stays empty. Since version 39.</summary>
public sealed record WishPlan
{
    /// <summary>A short name for it, such as "YouTube Poop classics".</summary>
    public string Name { get; init; } = "";
    /// <summary>The parts that the wish has, such as mostly this and a little of that. Empty when it is all one. In each group, titles and games are the greatest thrill first. Since version 44.</summary>
    public IReadOnlyList<WishGroup> Groups { get; init; } = [];
    /// <summary>The place in <see cref="Groups"/> of each of <see cref="Games"/>, or empty. Since version 44.</summary>
    public IReadOnlyList<int> GameGroups { get; init; } = [];
    public IReadOnlyList<Suggestion> Titles { get; init; } = [];
    public IReadOnlyList<VideoWish> Searches { get; init; } = [];
    /// <summary>Places in <see cref="PlanWish.Games"/>.</summary>
    public IReadOnlyList<int> Games { get; init; } = [];
    /// <summary>Why there is nothing in it, in a sentence for the person that says what they can do. Null when it isn't known. Since version 41.</summary>
    public string? Wrong { get; init; }
    /// <summary>They took the wish back while they said it, so nothing is to be done. Since version 43.</summary>
    public bool TakenBack { get; init; }
}
/// <summary>What was found for a wish. Since version 39.</summary>
/// <param name="Found">Each with its title and channel.</param>
public sealed record CheckWish(string Words, IReadOnlyList<string> Found);
/// <summary>One part of a wish. Since version 44.</summary>
/// <param name="Name">A few words, such as "terrible videos".</param>
/// <param name="Share">Of what comes out of the packs, from 0 to 1.</param>
public sealed record WishGroup(string Name, double Share)
{
    /// <summary>How rare the commonest of it should be, from 0 for common to 4 for legendary.</summary>
    public int From { get; init; }
    /// <summary>How rare the rarest of it should be.</summary>
    public int To { get; init; } = 4;
}
/// <summary>What was found for a wish, to be judged. Since version 44.</summary>
/// <param name="Found">Each with its title, channel, length, views and age, and how its description begins.</param>
public sealed record JudgeWish(string Words, IReadOnlyList<string> Found)
{
    public IReadOnlyList<WishGroup> Groups { get; init; } = [];
}
/// <summary>One that is meant. Since version 44.</summary>
/// <param name="Place">In <see cref="JudgeWish.Found"/>.</param>
/// <param name="Group">In <see cref="JudgeWish.Groups"/>, or 0 without any.</param>
/// <param name="Why">What makes it great, only when that is known. Mostly empty.</param>
public sealed record Judged(int Place, int Group, string Why = "");

/// <summary>What titles are wanted for. Since version 37.</summary>
/// <param name="Words">As somebody said it, or the name of what they chose.</param>
/// <param name="Most">How many are of use.</param>
public sealed record SuggestWish(string Words, int Most)
{
    /// <summary>Only series, only films, or either.</summary>
    public bool? Series { get; init; }
}
/// <summary>A title that an assistant names. VibeCast looks it up, and leaves it out when there is no such title. Since version 37.</summary>
/// <param name="Why">A few words for whoever gets it.</param>
public sealed record Suggestion(string Title, int? Year, bool Series, string Why)
{
    /// <summary>The place in <see cref="WishPlan.Groups"/>. Since version 44.</summary>
    public int Group { get; init; }
}
