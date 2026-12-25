using System.Windows.Media.Imaging;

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
    /// <summary>It starts by itself with <see cref="IGuide.Play"/>. Otherwise that opens its page.</summary>
    public bool Plays { get; init; }
    /// <summary>How long ago they watched or played it. Null when that is not known. It says something about the person, so it is sent nowhere without their word.</summary>
    public int? SeenDays { get; init; }
    /// <summary>How far they are, from 0 to 1. The same goes for this.</summary>
    public double? Progress { get; init; }
    /// <summary>The picture is wider than high, as that of a video.</summary>
    public bool Wide { get; init; }
    /// <summary>Loads its picture about this many pixels wide, on any thread. Null when there is none.</summary>
    public Func<int, CancellationToken, Task<BitmapSource?>>? Picture { get; init; }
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

/// <summary>
/// Finds what there is to watch and play, everywhere VibeCast looks: Plex, the streaming services, videos and the games of other plugins. Opening
/// goes the same way as with the remote, so a party asks first and the rights of its host count. Ask on the interface thread. Since version 29.
/// </summary>
public interface IGuide
{
    /// <summary>By name, or for videos by any words.</summary>
    Task<IReadOnlyList<Pick>> Find(string words, PickKind? kind, int most, CancellationToken ct = default);
    /// <summary>Films and series that fit a mood. All of it is worked out on this PC.</summary>
    Task<IReadOnlyList<Pick>> Suggest(PickWish wish, CancellationToken ct = default);
    /// <summary>The words that a <see cref="PickWish.Genre"/> can be.</summary>
    IReadOnlyList<string> Genres { get; }
    /// <summary>What was watched or played last, the latest first.</summary>
    Task<IReadOnlyList<Pick>> Seen(int most, CancellationToken ct = default);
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
    /// <summary>Goes to this place, as with the timeline. Says what is wrong, or null. Since version 31.</summary>
    /// <param name="plays">It goes on from there. Otherwise it stays paused if it was.</param>
    Task<string?> Seek(TimeSpan at, bool plays);
    /// <summary>Picks one of the <see cref="PlayerInfo.Choices"/>, for what is on now. Says what is wrong, or null. Since version 31.</summary>
    Task<string?> Choose(string name, string option);
    /// <summary>There is a party with a queue that the person may add to.</summary>
    bool HasQueue { get; }
    /// <summary>Its page. Says what is wrong, or null.</summary>
    Task<string?> Open(Pick pick);
    /// <summary>Starts it, or opens its page when it does not start by itself.</summary>
    Task<string?> Play(Pick pick);
    /// <summary>Adds it to the queue of the party. Says what is wrong, or null.</summary>
    Task<string?> Queue(Pick pick);
    /// <summary>The plain search, with these words.</summary>
    Task<string?> Search(string words);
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
}

/// <summary>
/// Answers what somebody says into the remote when it is more than a title or a command. VibeCast understands commands and searches itself, and only
/// asks this for the rest. Since version 29.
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
}
