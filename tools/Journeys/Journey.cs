/// <summary>What a journey left behind.</summary>
internal sealed record Trip(string Folder, string Said, string Log);

/// <summary>One way through the app, with what has to be true on the way. The steps are those of src/VibeCast/Dev.cs: "expect:where~page=..." waits for it, and fails when it never comes.</summary>
internal sealed record Journey(string Name, params string[] Steps)
{
    public Dictionary<string, object?> Settings { get; init; } = [];
    public Dictionary<string, string> More { get; init; } = [];
    /// <summary>The films of Plex have no HDR.</summary>
    public bool Sdr { get; init; }
    /// <summary>The subtitles of its films are pictures, as on a Blu-ray.</summary>
    public bool Pictures { get; init; }
    public Action<string>? Prepare { get; init; }
    public Action<Trip>? Check { get; init; }
    /// <summary>
    /// The steps of a second copy, on what is another PC to VibeCast. Then there is a VibeCast server too. In the steps of both, HOST is the data folder of the first copy and
    /// CODE the file with the server's setup code.
    /// </summary>
    public string[]? Guest { get; init; }
    /// <summary>The server offers signing in, with a stand-in for the services.</summary>
    public bool Logins { get; init; }
    /// <summary>The first copy owns a Plex server of its own, and the second signs in as somebody who has none. Both may share there, which is a stand-in.</summary>
    public bool Shares { get; init; }
    /// <summary>The first copy is closed after its steps, and opened again with the same data once the second has written that file. Each is the file and then the steps.</summary>
    public string[][] Later { get; init; } = [];
    /// <summary>The second has a Plex server of their own as well.</summary>
    public bool Own { get; init; }
    public Action<Trip, Trip>? Both { get; init; }
    /// <summary>What somebody does with a phone meanwhile, that casts here through a stand-in for YouTube. "file:DATA/phone.txt" waits until that is over.</summary>
    public Func<Phones, Task>? Phone { get; init; }
    /// <summary>Complaints in a log that only mean that the invented sites cannot answer everything.</summary>
    public string[] Allowed { get; init; } = [];
    /// <summary>Roughly how long it takes, in ms: what it waits for at least, and something for every other step.</summary>
    public int About => Steps.Sum(s => s.StartsWith("wait:") ? int.Parse(s[5..]) : 250) + (Guest is null ? 0 : 15_000);
    public bool Allows(string line) => Allowed.Any(line.Contains);

    private const string Home = "expect:where~home=True playing=False .*menu=False .*page=none", Begin = "expect:where~arriving=False .*rows=Continue watching";

    private static Journey FilmLit(string name, Dictionary<string, object?> settings, int nits) =>
        new(name, Begin, "Down", "Select", "playing", "wait:1500", $"expect:light~format 24, .*lit True, white {nits}", "light", "quit")
        {
            Sdr = true, Settings = settings, More = { ["VIBECAST_HDR"] = "on" },
            Check = t =>
            {
                var said = t.Said.Split('\n').Last(l => l.StartsWith("light format"));
                // Of red, green and blue together, as an eye sees it. At the edge of something white that moves, blue alone can be a third brighter.
                var brightest = System.Text.RegularExpressions.Regex.Matches(said, @"(\d+),(\d+),(\d+)").Max(m =>
                    0.2627 * Light(m.Groups[1].Value) + 0.6780 * Light(m.Groups[2].Value) + 0.0593 * Light(m.Groups[3].Value));
                static double Light(string code) => VibeCast.Core.FilmLight.Nits(int.Parse(code) / 1023.0);
                // The film is a JPEG, whose white VLC makes some 16% too bright. The next choice in the settings is at least 40% away.
                if (brightest < nits * 0.6 || brightest > nits * 1.3) throw new InvalidOperationException($"The brightest point of a film without HDR has {brightest:0} nits, and white is {nits}. {said}");
            },
        };

    private static void Kept(Trip t, string setting)
    {
        if (!File.ReadAllText(Path.Combine(t.Folder, "settings.json")).Contains(setting)) throw new InvalidOperationException($"The settings don't have {setting}.");
    }

    private static IEnumerable<string> App(string id) =>
    [
        $"choose:{id}", $"expect:where~app={id} pages=False home=False", "wait:400",
        // The controller of somebody on the sofa: the focus is in the website, which is another program for Windows.
        "button:12,60", "button:14,60", "wait:200", $"expect:where~app={id}",
        "Escape", "expect:where~menu=True", "Escape", "expect:where~menu=False", $"expect:where~app={id}", "home", Home,
    ];

    private static readonly string Installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"VibeCast\plugins");

    /// <summary>
    /// The plugins as people have them now, in the app as it will be: the app must not leave them behind. Copied from the installed VibeCast of this PC, only the
    /// version in use of each. Whoever has none goes without this journey.
    /// </summary>
    private static IEnumerable<Journey> Plugins()
    {
        var list = Path.Combine(Installed, "plugins.json");
        if (!File.Exists(list)) return [];
        var all = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(list))!["plugins"]!.AsObject().Where(p => (bool)p.Value!["enabled"]!)
            .Select(p => (Id: p.Key, Version: (string)p.Value!["version"]!)).Where(p => Directory.Exists(Path.Combine(Installed, p.Id, p.Version))).ToList();
        string[] open = all.Any(p => p.Id == "retro") ? ["plugin:open,retro", "expect:where~page=(?!none|HomeScreen)", "wait:3000", "Right", "Left", "Escape", "wait:500", "home", Home] : [];
        // Drawn by the processor, as a filter with a fault in it can take the graphics card of the whole PC down.
        string[] filters = ["Down", "Select", "playing", "wait:500", "filter:crt", "expect:filterreach:~Video", "trying:filters", "expect:trying~trying=True", "Right", "Back", "expect:trying~trying=False", "expect:where~playing=True", "Back", Home];
        return [.. all.Count == 0 ? [] : new[] { One("plugins", all, open, []) }, .. all.Where(p => p.Id == "filters").Select(p => One("filters", [p], filters, new() { ["VIBECAST_SOFTWARE"] = "1" }))];
    }

    /// <summary>What Michael saw on 2026-12-26: the host's film leapt back whenever the guest had been slower. And they have to be in step, playing and paused.</summary>
    private static void Together(Trip host, Trip guest)
    {
        // A film of the PC says its place at once, and an app's page as often as it is asked.
        var web = host.Said.Contains(" runs goal=");
        List<(DateTime When, long At, bool Paused)> Places(Trip t) => [.. System.Text.RegularExpressions.Regex.Matches(t.Said, web ? @"trace (\d\d:\d\d:\d\d\.\d+) .*web=(\d+) (\w+)" : @"trace (\d\d:\d\d:\d\d\.\d+) at=(\d+) .*?paused=(\w+)")
            .Select(m => (DateTime.ParseExact(m.Groups[1].Value, "HH:mm:ss.fff", null), long.Parse(m.Groups[2].Value), m.Groups[3].Value is "True" or "paused"))];
        var (h, g) = (Places(host), Places(guest));
        foreach (var (a, b) in h.Zip(h.Skip(1))) if (b.At < a.At - 300) throw new InvalidOperationException($"The host's film went back from {a.At} to {b.At} ms.");
        // The skip, or the logo, needs a moment, and after that they are together.
        var apart = g.Where(x => x.At > (web ? 5_000 : 38_000)).Select(x => Math.Abs(x.At - h.MinBy(y => (y.When - x.When).Duration()).At)).ToList();
        // PartyHere counts up to a second as together, and the clock of a film moves in steps of some 300 ms.
        if (apart.Count < 10) throw new InvalidOperationException("The guest did not come along.");
        if (apart.Order().ElementAt(apart.Count / 2) > (web ? 1500 : 1300)) throw new InvalidOperationException($"Host and guest were {apart.Order().ElementAt(apart.Count / 2)} ms apart.");
        if (!web && (!g[^1].Paused || Math.Abs(g[^1].At - h[^1].At) > 1500)) throw new InvalidOperationException($"The host paused at {h[^1].At} ms, and the guest was at {g[^1].At}, {(g[^1].Paused ? "paused" : "playing")}.");
    }

    /// <summary>
    /// The player for Spotify, with a stand-in that plays invented songs without a sound. From the folder of its repository beside this one, once it is built there.
    /// Media buttons work the music on every page, and anything else with a sound makes it pause, with the sound output put back first.
    /// </summary>
    private static IEnumerable<Journey> Music()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "VibeCast.slnx"))) root = Path.GetDirectoryName(root);
        var built = Path.Combine(root ?? "", @"..\VibeCast-plugin-spotify\src\bin\Release\net10.0-windows10.0.19041.0");
        if (!File.Exists(Path.Combine(built, "plugin.json"))) yield break;
        const string page = "expect:where~page=PlayerScreen", on = "expect:music~playing=True format=True", off = "expect:music~playing=False";
        Dictionary<string, string> As(string how) => new() { ["VIBECAST_PLUGIN_DEV"] = built, ["VIBECAST_SPOTIFY"] = how };
        Action<Trip> Asked(params string[] all) => t =>
        {
            var said = File.ReadAllLines(Path.Combine(t.Folder, @"plugin-data\spotify\asked.txt"));
            var told = said.Select(l => l.StartsWith("seek ") ? "seek" : l).ToList();
            told = [.. told.Where((l, i) => l != "seek" || i == 0 || told[i - 1] != "seek")]; // Two quick presses are one jump, unless the PC took its time between them.
            if (!told.SequenceEqual(all)) throw new InvalidOperationException($"Spotify was asked: {string.Join(", ", said)}");
        };
        yield return new("music", Begin, "plugin:open,spotify", page, "uncovered", "expect:music~playing=False format=True", "wait:900", "shot:player.png", "Select", on, "expect:music~infront=True", "Right", "Select", "wait:1100", "draw:next.png", "Up", "Right", "Right", "wait:900", "draw:seek.png",
            "Down", "Right", "Select", "wait:300", "pad:PlayStation5,West", off, "pad:PlayStation5,West", on, "home", Home, "expect:music~playing=True format=True .*infront=False", "Next", "PlayPause", off, "PlayPause", on, "Escape", "expect:where~menu=True", "expect:menu~at=music card=\\[Pause, Next song, Previous song", "wait:700", "shot:menu.png", "Select", off, "PlayPause", on, "Escape", "expect:where~menu=False",
            "plugin:open,discover", "expect:where~page=(?!none)", "wait:500", "expect:music~playing=True", "home", Home, "quit") { More = As("stand-in"), Check = Asked("play", "next", "seek", "repeat All", "pause", "play", "next", "pause", "play", "pause", "play") };
        yield return new("music rests", Begin, "plugin:open,spotify", page, "uncovered", "Select", on, "home", Home, "Down", "expect:where~area=Rows", "Select", "expect:music~playing=False format=False owed=False", "playing", "expect:where~playing=True paused=False", "PlayPause", "expect:where~paused=True", "Back", Home, off,
            "plugin:open,spotify", page, "uncovered", "Select", on, "home", Home, "choose:netflix", "expect:where~app=netflix pages=False home=False", "expect:music~playing=False format=False owed=False", "home", Home, "quit") { More = As("stand-in"), Check = Asked("play", "pause", "play", "pause"), Allowed = ["Netflix answered 404"] };
        yield return new("music idle", Begin, "plugin:open,spotify", page, "uncovered", "wait:900", "shot:idle.png", "Select", "wait:200", "Back", Home, "quit") { More = As("idle"), Check = Asked("show") };
        yield return new("music closed", Begin, "plugin:open,spotify", page, "uncovered", "wait:900", "shot:closed.png", "Select", "wait:1500", "shot:started.png", "PlayPause", on, "Back", Home, "quit") { More = As("closed"), Check = Asked("start", "play") };
        yield return new("music missing", Begin, "plugin:open,spotify", page, "uncovered", "wait:900", "shot:missing.png", "Select", "Back", Home, "quit") { More = As("missing") };
    }

    /// <summary>
    /// The filters that everybody gets without asking, from a list on the disk that has the ones of this PC. The steps "plugin:look,filters" do what happens every quarter of an hour.
    /// </summary>
    private static IEnumerable<Journey> Included()
    {
        var from = Path.Combine(Installed, "filters");
        if (!Directory.Exists(from) || Directory.GetDirectories(from).Where(d => File.Exists(Path.Combine(d, "plugin.json"))).MaxBy(d => Version.TryParse(Path.GetFileName(d), out var v) ? v : new()) is not { } newest) yield break;
        var version = Path.GetFileName(newest);
        string[] film = ["Down", "expect:where~area=Rows", "Select", "playing", "expect:state~state=Playing", "wait:1000", "filtered", "home", Home, "Up"];
        string[] here = ["plugin:look,filters", $"expect:plugins~filters {version.Replace(".", "\\.")} runs .*filters crt"];
        const string none = "expect:plugins~plugins . apps";
        // kept: what plugins.json says before. late: the list only appears once the app has written this picture, and until then there is no internet.
        Journey Of(string name, string[] steps, string? kept = null, Action<string>? before = null, string? late = null, Action<Trip>? check = null) => new(name, [.. steps, "quit"])
        {
            More = { ["VIBECAST_PLUGINS"] = @"DATA\list.json", ["VIBECAST_WELCOME"] = name.Contains("new PC") ? "1" : "" }, Check = check,
            Prepare = data =>
            {
                var file = Path.Combine(data, "filters.zip");
                System.IO.Compression.ZipFile.CreateFromDirectory(newest, file);
                var whole = File.ReadAllBytes(file);
                var api = (int)System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(newest, "plugin.json")))!["api"]!;
                var list = System.Text.Json.JsonSerializer.Serialize(new { plugins = new[] { (Id: "filters", Name: "Video filters"), (Id: "games", Name: "Old games") }.Select(p => new { id = p.Id, name = p.Name, description = "Invented", repo = "https://github.com/nobody/nothing",
                    versions = new[] { new { version, api, url = file, sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(whole)), size = whole.Length, requires = new { } } } }) });
                before?.Invoke(data);
                if (kept is not null)
                {
                    Directory.CreateDirectory(Path.Combine(data, "plugins"));
                    File.WriteAllText(Path.Combine(data, @"plugins\plugins.json"), kept);
                }
                if (late is null) File.WriteAllText(Path.Combine(data, "list.json"), list);
                else _ = Task.Run(async () =>
                {
                    for (var i = 0; i < 1200 && !File.Exists(Path.Combine(data, late)); i++) await Task.Delay(100);
                    File.WriteAllText(Path.Combine(data, "list.tmp"), list);
                    File.Move(Path.Combine(data, "list.tmp"), Path.Combine(data, "list.json"));
                });
            },
        };
        // The same film without the plugin and with it, and no filter chosen: VibeCast does not step in between VLC and the screen, and nothing is drawn.
        yield return Of("included filters", [Begin, none, .. film, .. here, .. film, "plugin:remove,filters", "plugin:look,filters", none, "plugin:add,filters", "expect:plugins~filters .* runs", "plugin:off,filters", "plugin:look,filters", "expect:plugins~filters [\\d.]+ stopped"], check: t =>
        {
            var said = t.Said.Split('\n').Where(l => l.StartsWith("filtered ")).ToList();
            if (said.Count != 2 || said.Any(l => !l.StartsWith("filtered nothing in place, 0 pictures"))) throw new InvalidOperationException($"Without a filter a film is not to be touched: {string.Join(" / ", said)}");
        });
        yield return Of("included filters offline", [Begin, "plugin:look,filters", "expect:plugins~plugins . apps.*list Can't reach", "shot:offline.png", "file:DATA/list.json", .. here], late: "offline.png");
        // Removed or turned off in a version that did not remember that, and the same with its data deleted, which only the log still tells.
        yield return Of("included filters removed before", [Begin, "plugin:look,filters", none, "plugin:look,filters", none], """{ "plugins": {} }""", d => Directory.CreateDirectory(Path.Combine(d, @"plugin-data\filters")));
        yield return Of("included filters deleted before", [Begin, "plugin:look,filters", none], """{ "plugins": {} }""", d => File.WriteAllText(Path.Combine(d, "plugins.log"), "2026-12-26 19:13:39 filters: 1.4.0 started in 11 ms\n"));
        // While somebody new chooses, nothing is fetched, and the filters are not among the choices. Then they come without a look.
        yield return Of("included filters new PC", ["expect:welcome~open=True Choosing .*buttons Continue, games \"", "plugin:look,filters", none, "wait:1000" /* Presses right at the start are for the opening. */, "shot:welcome.png", "Down", "expect:welcome~on button Continue", "Select", "expect:welcome~open=False", "expect:plugins~plugins filters [\\d.]+ runs"],
            before: d => File.Delete(Path.Combine(d, "settings.json")));
    }

    private static Journey One(string name, List<(string Id, string Version)> all, string[] open, Dictionary<string, string> more) =>
        new(name, [Begin, .. all.Select(p => $"expect:plugins~{p.Id} {p.Version.Replace(".", "\\.")} runs"), .. open, "quit"])
        {
            More = more,
            Prepare = data =>
            {
                foreach (var p in all)
                    foreach (var f in Directory.EnumerateFiles(Path.Combine(Installed, p.Id, p.Version), "*", SearchOption.AllDirectories))
                    {
                        var to = Path.Combine(data, "plugins", Path.GetRelativePath(Installed, f));
                        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                        File.Copy(f, to);
                    }
                Directory.CreateDirectory(Path.Combine(data, "plugins"));
                File.WriteAllText(Path.Combine(data, @"plugins\plugins.json"), System.Text.Json.JsonSerializer.Serialize(new { plugins = all.ToDictionary(p => p.Id, p => new { version = p.Version, enabled = true, dependency = false }), coming = new { } }));
            },
        };

    /// <summary>
    /// Updates of invented plugins, which are nothing but a manifest: an old version is there, and a list on the disk has a new one. One of them only runs in a VibeCast
    /// that is newer still, and has to come along with that.
    /// </summary>
    /// <param name="damaged">This one's download is not what the list says.</param>
    private static Journey Updating(string name, string? damaged, params string[] steps) => new(name, [Begin, .. steps, "quit"])
    {
        More = { ["VIBECAST_PLUGINS"] = @"DATA\list.json" },
        Allowed = ["InvalidDataException"],
        Prepare = data =>
        {
            var all = new[]
            {
                (Id: "games", Name: "Old games", Icon: "M6 8H18A4 4 0 0 1 22 12V14A4 4 0 0 1 15 16H9A4 4 0 0 1 2 14V12A4 4 0 0 1 6 8M7 10.5V14.5M5 12.5H9", Api: 1, Old: "1.4.0", New: "1.6.0"),
                (Id: "colours", Name: "Colours", Icon: "M12 3A9 9 0 1 0 12 21A9 9 0 1 0 12 3M12 3V21", Api: 1, Old: "2.0.0", New: "2.0.1"),
                (Id: "helper", Name: "Helper", Icon: "M4 5H20V16H11L6 20V16H4Z", Api: 999, Old: "0.9.0", New: "1.0.0"),
            };
            string Manifest(string id, string title, string icon, int api, string version) => System.Text.Json.JsonSerializer.Serialize(new { id, name = title, description = "Invented", version, api, assembly = "None.dll", requires = new { }, icon });
            object Release(string id, string title, string icon, int api, string version)
            {
                var file = Path.Combine(data, $"{id}-{version}.zip");
                using (var zip = System.IO.Compression.ZipFile.Open(file, System.IO.Compression.ZipArchiveMode.Create))
                    foreach (var (path, text) in new[] { ("plugin.json", Manifest(id, title, icon, api, version)), ("None.dll", version) })
                        using (var to = new StreamWriter(zip.CreateEntry(path).Open())) to.Write(text);
                var whole = File.ReadAllBytes(file);
                return new { version, api, url = file, sha256 = id == damaged ? new string('0', 64) : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(whole)), size = whole.Length, requires = new { }, changes = new[] { $"The first thing that {version} brings, in a line that is long enough to need a second one", "Another one", "And a third" } };
            }
            foreach (var p in all)
            {
                var folder = Directory.CreateDirectory(Path.Combine(data, "plugins", p.Id, p.Old)).FullName;
                File.WriteAllText(Path.Combine(folder, "plugin.json"), Manifest(p.Id, p.Name, p.Icon, 1, p.Old));
                File.WriteAllText(Path.Combine(folder, "None.dll"), p.Old);
            }
            File.WriteAllText(Path.Combine(data, @"plugins\plugins.json"), System.Text.Json.JsonSerializer.Serialize(new { plugins = all.ToDictionary(p => p.Id, p => new { version = p.Old, enabled = false, dependency = false }), coming = new { } }));
            File.WriteAllText(Path.Combine(data, "list.json"), System.Text.Json.JsonSerializer.Serialize(new { plugins = all.Select(p => new { id = p.Id, name = p.Name, description = "Invented", repo = "https://github.com/nobody/nothing", icon = p.Icon, versions = new[] { Release(p.Id, p.Name, p.Icon, p.Api, p.New) } }) }));
        },
    };

    public static readonly Journey[] All =
    [
        new("films", Begin, "Down", "expect:where~area=Rows", "Select", "playing", "expect:where~playing=True paused=False", "expect:state~state=Playing", "wait:700",
            "Select", "expect:where~paused=True", "Select", "expect:where~paused=False", "Right", "wait:400", "Escape", "expect:where~menu=True", "Escape", "expect:where~menu=False",
            "expect:state~ bar=False", "Back", Home, "Select", "playing", "expect:state~ bar=False", "Back", Home, "quit"), // And once more: the second film uses the player again.
        // Space is for the film, whatever has the highlight: nothing, a button, a line of the quick menu, over Plex and over a website. Without a film it is OK.
        new("space", Begin, "Down", "expect:where~area=Rows", "down:Space", "playing", "expect:where~playing=True paused=False", "expect:state~state=Playing", "down:Space", "expect:where~paused=True", "Down", "Right", "Right", "down:Space", "expect:where~paused=False menu=False", "expect:state~ bar=True",
            "Escape", "expect:where~menu=True", "Right", "Down", "down:Space", "expect:where~paused=True menu=True", "down:Space", "expect:where~paused=False menu=True", "Escape", "expect:where~menu=False", "Back", "home", Home,
            "choose:netflix", "expect:where~app=netflix pages=False home=False", "expect:js:document.readyState === 'complete' && !!window.__vibecastTv~js true", "js:location.href = 'https://www.netflix.com/watch/81000001'", "expect:js:document.querySelector('video')?.paused~js false",
            "Escape", "expect:where~menu=True", "expect:menu~card=\\[Pause", "Down", "down:Space", "expect:js:document.querySelector('video')?.paused~js true", "expect:where~menu=True", "down:Space", "expect:js:document.querySelector('video')?.paused~js false", "Escape", "expect:where~menu=False", "home", Home, "quit") { Allowed = ["Netflix answered 404"] },
        // Popups of a plugin: they come at their time, make way for the menu, stay away once the film is left, and go on with it.
        // YouTube on a phone: a video over the home page, everything the phone can do with it, the next ones of its queue, and back home. Then over a film of Plex, which is there again afterwards.
        new("cast", Begin, "phone:home", "file:DATA/cast.txt", "expect:casting~video phones=1 plays=True", "expect:where~app=youtube pages=False home=False", "wait:1200", "shot:cast.png", "file:DATA/stopped.txt", Home,
            "Down", "expect:where~area=Rows", "Select", "playing", "expect:state~state=Playing", "phone:film", "file:DATA/over.txt", "expect:where~app=youtube .*playing=False", "phone:seen", "file:DATA/phone.txt", "playing", "expect:where~app=none .*playing=True", "home", Home,
            "castswitch", "expect:casting~off found=False on=False", "castswitch", "expect:casting~closed .*found=True on=True", "quit")
        {
            Allowed = ["YouTube answered 404"], Settings = { ["Casting"] = true },
            Phone = async p =>
            {
                await p.Reach("home");
                await p.Choose();
                p.Lounge.Tell("setPlaylist", new { videoId = "aaaaaaaaaaa", videoIds = "aaaaaaaaaaa,sbbbbbbbbbb,ccccccccccc", currentIndex = "0", currentTime = "42", listId = "RQ1" });
                await p.State("1", 42, 60);
                p.Say("cast");
                p.Lounge.Tell("pause");
                await p.State("2", 42, 80);
                p.Lounge.Tell("seekTo", new { newTime = "300" });
                await p.State("2", 299, 301);
                p.Lounge.Tell("play");
                await p.State("1", 300, 320);
                p.Lounge.Tell("setVolume", new { volume = "40", muted = "false" });
                p.Lounge.Tell("getVolume");
                await p.Lounge.Wait("onVolumeChanged", w => (w["volume"], w["muted"]) == ("40", "false"));
                p.Lounge.Tell("next");
                await p.Lounge.Wait("onStateChange", w => w["state"] == "1" && w["duration"] == "8");
                await p.Lounge.Wait("nowPlaying", w => w["videoId"] == "ccccccccccc"); // By itself, once the short one is over.
                await p.State("1", 0, 30);
                p.Lounge.Leave("p1", true);
                await p.Lounge.Wait("nowPlaying", w => w["videoId"] == "");
                p.Say("stopped");
                await p.Reach("film");
                p.Lounge.Join("p1", "Pixel 9");
                p.Lounge.Tell("setPlaylist", new { videoId = "ddddddddddd", videoIds = "ddddddddddd" });
                await p.State("1", 0, 30);
                p.Say("over");
                await p.Reach("seen");
                p.Lounge.Tell("stopVideo");
                await p.Lounge.Wait("nowPlaying", w => w["videoId"] == "");
            },
        },
        // Over a page of Plex, which is there again afterwards. A phone that is lost leaves the video on, and one paused under the screensaver goes on when the phone says so.
        new("cast pages", Begin, "title:3", "expect:where~page=(?!HomeScreen|none)", "phone:page", "file:DATA/cast.txt", "expect:where~app=youtube", "phone:seen", "file:DATA/back.txt", "expect:where~app=none pages=True home=False .*page=(?!HomeScreen|none)",
            "phone:again", "file:DATA/lost.txt", "wait:1500", "expect:where~app=youtube", "saver:1500", "expect:saver~on=True covers=True", "saver:0", "phone:sleeps", "file:DATA/phone.txt", "expect:saver~on=False", "home", Home, "native:0", "wait:800", "places:0,0", "phone:game", "file:DATA/refused.txt", "expect:where~app=none", "quit")
        {
            Allowed = ["YouTube answered 404"], Settings = { ["Casting"] = true },
            Phone = async p =>
            {
                await p.Reach("page");
                await p.Choose();
                p.Lounge.Tell("setPlaylist", new { videoId = "aaaaaaaaaaa", videoIds = "aaaaaaaaaaa" });
                await p.State("1", 0, 30);
                p.Say("cast");
                await p.Reach("seen");
                p.Lounge.Tell("stopVideo");
                await p.Lounge.Wait("nowPlaying", w => w["videoId"] == "");
                p.Say("back");
                await p.Reach("again");
                p.Lounge.Tell("setPlaylist", new { videoId = "bbbbbbbbbbb", videoIds = "bbbbbbbbbbb" });
                await p.State("1", 0, 30);
                p.Lounge.Tell("pause");
                await p.State("2", 0, 40);
                p.Lounge.Leave("p1", false);
                p.Say("lost");
                await p.Reach("sleeps");
                p.Lounge.Join("p1", "Pixel 9");
                await p.Lounge.Wait("nowPlaying", w => w["videoId"] == "bbbbbbbbbbb");
                await p.State("2", 0, 40);
                p.Lounge.Tell("play");
                await p.State("1", 0, 60);
                p.Say("phone");
                await p.Reach("game");
                p.Lounge.Tell("setPlaylist", new { videoId = "ccccccccccc", videoIds = "ccccccccccc" });
                await p.Lounge.Wait("nowPlaying", w => w["videoId"] == "ccccccccccc"); // A game is not left for it.
                await p.Lounge.Wait("nowPlaying", w => w["videoId"] == "");
                p.Say("refused");
            },
        },
        // The guest of a party may not choose what plays, and neither may their phone. The film of the party stays.
        new("cast party", Begin, "enter:CODE,Ana,cat,3", "expect:link~online=True me=Ana", "invite", @"expect:link~Bo\+", "party:invite,Bo", "expect:together~party=2", "allow:switches,off", "partyon:netflix,81000001,Sample", "expect:where~app=netflix", "file:HOST/../cast-party-guest/phone.txt", "wait:1000", "party:end", "wait:500", "quit")
        {
            Guest = [Begin, "file:HOST/code.txt", "enter:HOST/code.txt,Bo,fox,1", "expect:link~online=True me=Bo", "expect:together~calls=1", "party:join", "expect:together~party=2", "expect:where~app=netflix", "wait:3000", "phone:party", "file:DATA/phone.txt", "expect:where~app=netflix", "shot:refused.png", "quit"],
            Allowed = ["Netflix answered 404"], Settings = { ["Casting"] = true },
            Phone = async p =>
            {
                await p.Reach("party");
                await p.Choose();
                await p.Lounge.Wait("onVolumeChanged");
                p.Lounge.Tell("setPlaylist", new { videoId = "aaaaaaaaaaa", videoIds = "aaaaaaaaaaa" });
                await p.Lounge.Wait("nowPlaying", w => w["videoId"] == "aaaaaaaaaaa"); // It tries,
                await p.Lounge.Wait("nowPlaying", w => w["videoId"] == ""); // and hears that it may not.
            },
        },
        new("popups", Begin, "Down", "expect:where~area=Rows", "Select", "playing", "expect:state~state=Playing", "popups:2", "expect:popups~open=True Fact .*Popup 1", "wait:1000", "shot:fact.png", "Escape", "expect:where~menu=True", "expect:popups~open=False", "Escape",
            "popup:Game|🍺|Somebody says a name|Take a sip.", "wait:900", "shot:game1.png", "wait:900", "shot:game2.png", "popup:Difference|📖|The letter|He reads it alone in the kitchen.|His uncle tears it up before he can read it.|In the film|In the series", "wait:1200", "shot:difference.png",
            "popup:Rules|🎲|Drinking game|🧙 Somebody casts a spell: one sip/🦉 An owl: two sips/🏆 Points for a house: cheers", "wait:1200", "shot:rules.png", "popup:Moment|🎉||", "wait:1000", "shot:moment.png",
            "put:5", "popups:200,2", "expect:popups~open=True Game .*Popup 2", "popups", "Back", Home, "expect:popups~at=away .*open=False", "quit"),
        // Their part of the quick menu: from one moment to the next, what comes says no more than its kind, and going there, removing, counting and ending.
        new("popup menu", Begin, "Down", "expect:where~area=Rows", "Select", "playing", "expect:state~state=Playing", "put:30", "popupgame:5,12,20,40,45,50", "expect:popups~at=3. .*counts=Sips=4", "Escape", "expect:menu~popups", "Right", "expect:menu~at=popups card=\\[Timeline 3 of 6 at 0:20 🚪 Take a sip · A door slams · Sips \\+1 / All moments, Rules, Show popups, Reveal upcoming, Counts, Change, Popup sounds, End popups",
            "wait:700", "shot:card.png", "Up", "Up", "expect:menu~on=Timeline", "wait:300", "shot:line.png", "Right", "expect:menu~Timeline 4 of 6 at 0:40  A rule comes true · Sips \\+2", "Down", "into:Reveal upcoming", "expect:menu~Timeline 4 of 6 at 0:40 👋 Take two sips", "wait:300", "shot:reveal.png",
            "into:Timeline", "expect:menu~Go to this moment, Remove", "wait:500", "shot:one.png", "into:Remove", "expect:menu~of 5 at", "into:All moments", "wait:500", "shot:list.png", "Back", "into:Change", "wait:500", "shot:change.png", "Back", "into:Timeline", "into:Go to this moment", "expect:where~menu=False", "expect:popups~at=1[5-9] .*counts=Sips=3",
            "Escape", "into:Rules", "expect:popups~open=True Rules", "Escape", "into:End popups", "expect:popups~popups none", "Escape", "expect:menu~bar (?!.*popups)", "Escape", "Back", Home, "quit"),
        // Subtitles that are pictures are read by Windows, once for the film. The recognition has to know English, which every Windows here does.
        new("picture subtitles", Begin, "Down", "expect:where~area=Rows", "Select", "playing", "expect:script~whole=True 5 lines, 1s “What are you doing in my garden\\?” to 25s “I'll go first, and you follow me\\.”", "script", "home", Home, "expect:where~area=Rows", "Select", "playing", "expect:script~whole=True 5 lines, 1s “What are you doing in my garden\\?” to 25s “I'll go first, and you follow me\\.”", "home", Home, "quit") { Pictures = true },
        // What the assistant reads before it writes popups: all that is said, while the subtitles of the services are off. Each file is asked for once, and Netflix's own choice stays.
        new("subtitles off", [Begin, .. new[] { ("netflix", "https://www.netflix.com/watch/81000001"), ("hulu", "https://www.hulu.com/watch/one"), ("prime", "https://www.primevideo.com/detail/ONE"), ("max", "https://play.hbomax.com/video/watch/one"), ("disney", "https://www.disneyplus.com/play/one") }
            .SelectMany(a => new[] { $"choose:{a.Item1}", $"expect:where~app={a.Item1}", "expect:js:document.readyState === 'complete' && !!window.__vibecastTv~js true", $"js:location.href = '{a.Item2}'", $"expect:script~whole=True 36 lines, 2s “Line 2” to 3502s “Line 3502”, until now 1 whole", "script",
                $"expect:js:performance.getEntriesByType('resource').filter(e => /subs/.test(e.name)).length~js {(a.Item1 is "max" or "disney" or "prime" ? 2 : 1)}\\b", "js:window.chosen?.join()", "home", Home }), "quit"])
        {
            Check = t => { if (!t.Said.Contains("off,en,off")) throw new InvalidOperationException("Netflix's subtitles were not chosen for a moment and put back."); }, Allowed = ["Netflix answered 404", "Failed to fetch"], // Its home page is left while it still loads.
        },
        // Tallies, places and effects of popups. Those of others in a party come the same way.
        new("fanfare", Begin, "Down", "expect:where~area=Rows", "Select", "playing", "expect:state~state=Playing", "tally:Sips,🍺,3", "tally:Spells,🪄,12", "expect:popups~counts=Sips=3, Spells=12", "wait:600", "tally:Sips,🍺,4", "wait:150", "shot:tally.png",
            "popup:Fact|🦉|Look there|This owl was in three films.||||0.8|0.4", "effect:circle,0.8,0.4", "wait:900", "shot:place.png", "popup:Game|🍺|Take a sip|Somebody says a name.||||0.2|0.5", "effect:confetti", "wait:900", "shot:confetti.png", "Escape", "expect:popups~counts=none", "Escape", "expect:popups~counts=Sips=4",
            "filmframe:5,frame.jpg", "Back", Home, "expect:popups~counts=none", "quit"),
        new("plex pages", Begin, "Select", "expect:where~page=HomeScreen", "Back", Home, "title:3", "expect:where~page=(?!HomeScreen|none)", "Back", Home, "search", "expect:where~page=SearchScreen", "type:sample", "wait:500", "Back", "Back", "home", Home, "quit"),
        // Episodes that are not out yet are in their places, and neither OK, Play nor Menu does anything with them.
        new("upcoming", Begin, "title:5000", "expect:ways~on S2 · E2 .*coming S3 E11 .*S3 E13 .*S4 E1 .*S4 E2 ", "Up", "Right", "Right", "expect:ways~^2 episodes coming .*of 30 watched.*on S4 · E1 ", "Down", "Select", "expect:where~playing=False .*page=ShowScreen",
            "Play", "expect:where~playing=False .*page=ShowScreen", "Menu", "expect:where~menu=True", "Escape", "expect:where~menu=False", "Left", "expect:ways~3 more coming.*on S3 · E13", "Left", "Left", "Left", "expect:ways~on S3 · E10", "Select", "playing", "expect:where~playing=True paused=False", "expect:state~state=Playing", "expect:state~ bar=False",
            "Back", "expect:where~playing=False .*page=ShowScreen", "expect:ways~on S3 · E10", "quit"),
        new("menus", [Begin, "Escape", "expect:where~menu=True", "Right", "Right", "Left", "Escape", "expect:where~menu=False",
            .. new[] { "Playback", "Sound", "Picture", "Subtitles", "Remotes", "Controllers", "Plugins", "VibeCast" }.SelectMany(s => new[] { $"settings:{s}", "expect:where~sheet=Settings|page=Settings", "Down", "Down", "wait:200" }),
            "home", Home, "changes", "wait:400", "Back", Home, "quit"]),
        new("own pages", [Begin, .. new[] { "planes", "cable", "discover" }.SelectMany(p => new[] { $"plugin:open,{p}", "expect:where~sheet=(?!none)|page=(?!none)", "wait:1500", "Right", "Down", "Escape", "expect:where~menu=True", "Escape", "expect:where~menu=False", "home", Home }), "quit"]) { Settings = { ["Place"] = new { Name = "Harbour City", Latitude = 45, Longitude = -120 } } },
        .. Plugins(),
        .. Included(),
        // Friends: a request answered from its note, what a friend watches, a recommendation, and a party joined without an invitation. Then somebody is blocked.
        new("friends", Begin, "enter:CODE,Ana,cat,3", "expect:link~online=True me=Ana", "invite", @"expect:link~Bo\+", "social:friend=Bo", "expect:social~Bo: .* Friend", "wait:400", "shot:friends.png", "Down", "expect:where~area=Rows", "Menu", "expect:where~menu=True", "wait:500", "into:Recommend", "wait:300", "shot:title.png", "Back", "Back", "expect:where~menu=False", "expect:where~area=Rows", "Select", "playing", "wait:500",
            "expect:social~shares=nothing", "social:activity=Friends,join=Friends", "expect:social~shares=Watching", "social:tip=Bo", "partyfilm:20", "expect:together~party=2", "wait:500", "shot:joined.png", "expect:social~Bo: Offline", "wait:500", "quit")
        {
            Guest = [Begin, "file:HOST/code.txt", "enter:HOST/code.txt,Bo,fox,1", "expect:link~online=True me=Bo", "expect:social~note=Ana wants to be friends", "wait:400", "shot:asked.png", "social:friend=Ana", "expect:social~Ana: Watching .* Friend", "expect:social~tips=A sample video from Ana",
                "expect:social~Ana: .* Friend Open", "wait:400", "shot:tip.png", "section:Server", "wait:600", "shot:server.png", "home", "person:Ana", "wait:400", "shot:person.png", "into:Join party", "expect:together~party=2", "expect:where~playing=True", "playing", "shot:inside.png",
                // The party in the quick menu, for a guest: its lowest row, where Up leads, and a list and back. Only once the film is there: before that it begins with the way back to the party.
                "setup:party", @"expect:menu~at=party card=\[.*Send .*, More emojis, Aim and fire, People, Messages, More, Leave\] over=0 on=\(bar\)", "wait:500", "shot:card.png", "Up", "expect:menu~ on=Send ", "into:More", "expect:menu~level=2 title=More ", "wait:400", "shot:more.png",
                "Back", "expect:menu~level=1 .* on=More ", "wait:400", "shot:back.png", "into:People", "expect:menu~card=.*Ana.*over=1", "wait:400", "shot:people.png", "Back", "Back", "expect:where~menu=False",
                "party:leave", "expect:together~!party=2", "social:block=Ana", "expect:social~Ana: Blocked", "section:Server", "wait:500", "shot:blocked.png", "quit"],
        },
        // Signing in: the owner in the browser, and after that everybody has to, a guest with the phone. Then the guest gets a group.
        new("sign in", Begin, "enter:CODE,Ana,cat,3", "expect:link~online=True me=Ana", "signin:google", "expect:where~page=AccountScreen", "wait:900", "shot:signin.png", "Select", "expect:link~login=google", "expect:where~page=none", "rules:require", "rules:group=Family", "rules:allow=Family/party.start",
            "section:Server", "wait:900", "shot:owner.png", "invite", "expect:link~Bo.*Member", "wait:300", "rules:put=Family/Bo", "home", "section:Server", "wait:900", "shot:people.png", "Down", "Down", "Down", "Down", "Down", "Down", "Down", "Select", "wait:500", "shot:groups.png", "into:Family", "wait:300", "shot:group.png", "Back", "Back", "Up", "Up", "Select", "wait:500", "into:Groups", "wait:300", "shot:belongs.png", "wait:1500", "quit")
        {
            Logins = true,
            Guest = [Begin, "file:HOST/code.txt", "enter:HOST/code.txt,Bo,fox,1", "expect:link~closed=This server needs you to sign in.* online=True", "setup:party", @"expect:menu~at=party card=\[Sign in\] over=0 on=Sign in ", "wait:500", "shot:party.png", "Escape", "expect:where~menu=False", "section:Server", "wait:900", "shot:closed.png", "home", "signin:join", "wait:600", "shot:services.png", "Down", "Select", "expect:where~page=JoinScreen", "wait:1500", "shot:phone.png", "signin:phone", "signin:number", "shot:number.png", "Select",
                "expect:link~closed=no login=discord", "expect:where~page=none", "quit"],
        },
        // The owner shares Plex with members. Somebody who is on the server already is asked once, and then it connects by itself. Then the owner takes it back.
        new("server plex", Begin, "enter:CODE,Ana,cat,3", "expect:link~online=True me=Ana", "section:Server", "wait:900", "expect:pick:Sharing~True", "expect:where~page=SharedScreen", "wait:700", "draw:off.png",
            "expect:pick:Share Plex~True", "expect:pick:Who can use Plex~True", "expect:menu~open=True", "into:Members", "wait:600", "shot:groups.png", "Escape", "expect:where~menu=False", "expect:pick:Libraries~True", "wait:500", "shot:libraries.png", "Escape", "expect:where~menu=False", "invite", @"expect:link~Bo.*Member", "file:HOST/../server-plex-guest/there.png",
            "expect:connecting~work=0", "expect:pick:Bo~True", "expect:menu~open=True", "wait:400", "shot:remove.png", "Escape", "expect:where~menu=False", "wait:400", "draw:owner.png", "expect:pick:Bo~True", "into:Remove access", "wait:500", "expect:connecting~work=0", "draw:removed.png", "file:HOST/../server-plex-guest/gone.png", "quit")
        {
            Shares = true,
            Guest = [Home, "file:HOST/code.txt", "signin:join", "wait:3000", "Select", "wait:900", "type:@HOST/code.txt", "wait:2500", "write:Bo", "wait:300", "Down", "Down", "Down", "Right", "Right", "Right", "Right", "wait:300", "Select", "wait:900", "Down", "Down", "Down", "Down", "Down", "wait:300", "draw:profile.png", "Select", "expect:link~online=True me=Bo", "expect:where~page=JoinScreen", "expect:connecting~news=plex", "wait:1200", "draw:asked.png", "Select", "expect:connecting~plex:given:Connected .*plex=machine1 up=True",
                "expect:where~page=HomeScreen", "wait:600", "draw:there.png", "expect:connecting~connect  work=0", "wait:300", "shot:gone.png", "quit"],
        },
        // The owner's VibeCast is closed when somebody connects, and when they disconnect. Each is done by itself the next time it opens.
        new("server plex closed", Begin, "enter:CODE,Ana,cat,3", "expect:link~online=True me=Ana", "section:Server", "wait:900", "expect:pick:Sharing~True", "expect:where~page=SharedScreen", "wait:700", "expect:pick:Share Plex~True", "expect:pick:Who can use Plex~True", "expect:menu~open=True", "into:Members", "wait:600", "Escape", "expect:where~menu=False", "invite", @"expect:link~Bo.*Member", "draw:left.png", "quit")
        {
            Shares = true,
            Later = [["waits.png", Begin, "expect:link~online=True me=Ana", "expect:connecting~work=0", "file:HOST/../server-plex-closed-guest/there.png", "quit"], ["ended.png", Begin, "expect:link~online=True me=Ana", "expect:connecting~work=0", "quit"]],
            Guest = [Home, "file:HOST/code.txt", "enter:HOST/code.txt,Bo,fox,1", "expect:link~online=True me=Bo", "expect:where~page=ConnectScreen", "file:HOST/left.png", @"expect:link~Ana(?!\+)", "wait:1200", "Select", "expect:where~page=(?!ConnectScreen)", "expect:connecting~plex:waits:Connecting", "wait:600", "draw:waits.png",
                "expect:connecting~plex:given:Connected .*plex=machine1 up=True", "draw:there.png", @"expect:link~Ana(?!\+)", "section:Server", "wait:900", "expect:pick:Sharing~True", "expect:where~page=SharedScreen", "expect:pick:Alex's server~True", "expect:menu~open=True", "into:Disconnect", "expect:connecting~plex:offered:Not-connected", "draw:ended.png", "quit"],
        },
        // Somebody with a Plex server of their own keeps it. The owner's comes beside it, and they change between them.
        new("server plex own", Begin, "enter:CODE,Ana,cat,3", "expect:link~online=True me=Ana", "section:Server", "wait:900", "expect:pick:Sharing~True", "expect:where~page=SharedScreen", "wait:700", "expect:pick:Share Plex~True", "expect:pick:Who can use Plex~True", "expect:menu~open=True", "into:Members", "wait:600", "Escape", "expect:where~menu=False", "invite", @"expect:link~Bo.*Member", "file:HOST/../server-plex-own-guest/back.png", "expect:pick:Bo~True", "into:Remove access", "expect:connecting~work=0", "draw:removed.png", "quit")
        {
            Shares = true, Own = true,
            Guest = [Home, "expect:connecting~plex=machine-2 up=True", "file:HOST/code.txt", "enter:HOST/code.txt,Bo,fox,1", "expect:link~online=True me=Bo", "expect:where~page=ConnectScreen", "wait:1200", "Select", "expect:connecting~plex:given:Ready .*plex=machine-2 up=True", "wait:600", "draw:ready.png",
                "section:Server", "wait:900", "expect:pick:Sharing~True", "expect:where~page=SharedScreen", "expect:pick:Alex's server~True", "expect:menu~open=True", "into:Use Alex's server", "expect:connecting~plex=machine1 up=True", "draw:theirs.png",
                "section:Server", "wait:900", "expect:pick:Sharing~True", "expect:where~page=SharedScreen", "expect:pick:Alex's server~True", "expect:menu~open=True", "into:Use your own Plex server", "expect:connecting~plex=machine-2 up=True", "draw:back.png", "expect:connecting~connect  work=0 .*plex=machine-2 up=True", "file:HOST/removed.png", "quit"],
        },
        .. Music(),
        // Two at once. The guest comes in when the film runs already, the host skips and pauses, and the host's own film is never moved by the party.
        new("party", Begin, "enter:CODE,Ana,cat,3", "expect:link~online=True me=Ana", "invite", @"expect:link~Bo\+", "party:invite,Bo", "expect:together~party=2", "partyfilm:20", "partynext", "playing", "trace:24000",
            "expect:where~playing=True paused=False", "wait:1000", "popups:3", "expect:popups~open=True Fact .*Popup 1", "wait:500", "put:35", "wait:8000", "held:Select", "expect:where~paused=True", "wait:3000", "party:end", "wait:500", "quit")
        {
            Guest = [Begin, "file:HOST/code.txt", "enter:HOST/code.txt,Bo,fox,1", "expect:link~online=True me=Bo", "expect:together~calls=1", "party:join", "expect:together~party=2", "expect:where~playing=True", "playing", "trace:24000", "expect:popups~open=True Fact .*Popup 1", "wait:12000", "quit"],
            Both = Together,
        },
        // As on 2026-12-31: a guest opens the quick menu just before the party's film comes, which once closed it. It stays, with its highlight, and the film or website comes under it.
        new("party menu", Begin, "enter:CODE,Ana,cat,3", "expect:link~online=True me=Ana", "invite", @"expect:link~Bo\+", "partyfilm:20", "partynext", "playing", "party:invite,Bo", "expect:together~party=2", "file:HOST/../party-menu-guest/film.png",
            "partyon:netflix,81000001,Sample", "expect:where~app=netflix", "file:HOST/../party-menu-guest/web.png", "wait:500", "quit")
        {
            Guest = [Begin, "file:HOST/code.txt", "enter:HOST/code.txt,Bo,fox,1", "expect:link~online=True me=Bo", "expect:together~calls=1", "late:3000", "party:join", "expect:together~opens=True", "setup:party", "expect:menu~ on=Return to party ", "Down", "expect:menu~ on=People ",
                "expect:where~playing=True", "playing", @"expect:menu~at=party card=\[(?!.*Return to party).* on=People ", "wait:500", "shot:film.png", "Escape", "expect:where~menu=False",
                "expect:together~opens=True", "setup:party", "into:More", "expect:menu~level=2 title=More ", "expect:where~app=netflix", "expect:js:!!document.querySelector('video')~js true", "wait:1500", "expect:menu~level=2 title=More ", "shot:web.png", "Escape", "expect:where~menu=False", "quit"],
            Allowed = ["Netflix answered 404"],
        },
        // As on 2026-12-26 with Netflix: the guest gets a longer logo. The host's film may wait, but never goes back.
        new("party netflix", Begin, "enter:CODE,Ana,cat,3", "expect:link~online=True me=Ana", "invite", @"expect:link~Bo\+", "party:invite,Bo", "expect:together~party=2", "partyon:netflix,81000001,Sample",
            "expect:where~app=netflix", "expect:js:!!document.querySelector('video')~js true", "trace:22000", "wait:8000", "popups:3", "expect:popups~open=True Fact .*Popup 1", "wait:9000", "party:end", "wait:500", "quit")
        {
            Guest = [Begin, "file:HOST/code.txt", "enter:HOST/code.txt,Bo,fox,1", "expect:link~online=True me=Bo", "expect:together~calls=1", "party:join", "expect:together~party=2", "expect:where~app=netflix", "expect:js:!!document.querySelector('video')~js true", "trace:22000", "wait:22000", "quit"],
            Both = Together,
            Allowed = ["Netflix answered 404"],
        },
        // The guest's film loads for a while, so the host's stands still for that. Pause, pressed just then, once made it go on.
        new("party netflix held", Begin, "enter:CODE,Ana,cat,3", "expect:link~online=True me=Ana", "invite", @"expect:link~Bo\+", "party:invite,Bo", "expect:together~party=2", "partyon:netflix,81000001,Sample",
            "expect:where~app=netflix", "file:HOST/../party-netflix-held-guest/over.png", "expect:js:document.querySelector('video')?.paused~js false", "expect:js:document.querySelector('video')?.paused~js true", "Select", "wait:9000", "expect:js:document.querySelector('video')?.paused~js true", "party:end", "wait:500", "quit")
        {
            Guest = [Begin, "file:HOST/code.txt", "enter:HOST/code.txt,Bo,fox,1", "expect:link~online=True me=Bo", "expect:together~calls=1", "party:join", "expect:together~party=2", "expect:where~app=netflix",
                // Its logo is over, and so is the beginning, when a press means that it goes on. The picture tells the host.
                "expect:js:document.querySelector('video')?.currentTime > 4~js true", "wait:3000", "shot:over.png", "wait:3000",
                "js:Object.defineProperty(document.querySelector('video'), 'readyState', { configurable: true, get: () => 1 }).tagName", "wait:5000",
                "js:Object.defineProperty(document.querySelector('video'), 'readyState', { configurable: true, get: () => 4 }).tagName", "wait:2500", "expect:js:document.querySelector('video')?.paused~js true", "quit"],
            Allowed = ["Netflix answered 404"],
        },
        // As on 2026-12-26: a film without HDR on a screen that stays in HDR. Its white has to be as bright as in the settings: 593 of 1023 for the usual 200 nits, 520 for 100. The screen itself is only pretended.
        FilmLit("film light", [], VibeCast.Core.FilmLight.UsualNits),
        FilmLit("film light original", new() { ["FilmNits"] = VibeCast.Core.FilmLight.WhiteNits }, VibeCast.Core.FilmLight.WhiteNits),
        // As on 2026-12-27: a file that begins in Italian. Its second track, is the English one, and VLC counts from 1.
        new("language", Begin, $"watch:{VibeCast.Tests.FakePlex.Dubbed}", "expect:state~audio=2 ", "quit"),
        // VLC loses the chosen output while one episode plays. The next one follows without a stop, and has to go to the chosen one again. The tracks are silence, so nobody hears it.
        new("sound output", "output:usual", Begin, "watch:6102,600", "expect:soundlog~film 1: .*on the chosen device.*It plays", "output:lost", "next",
            "expect:soundlog~film 2: .*on the chosen device.*It plays", "quit")
        {
            More = { ["VIBECAST_SILENT"] = "0" },
        },
        // The page that stands behind the game of another program has buttons like any other. A page in the middle of something else hears nothing of a controller.
        new("behind a game", Begin, "native:0", "expect:where~page=NativePage", "standing:busy", "pad:PlayStation5,Left", "expect:pressed~page got:\\s*$", "standing:behind", "pad:PlayStation5,Right", "expect:pressed~page got: Right\\s*$",
            "pad:PlayStation5,South", "expect:pressed~page got: Right Select\\s*$", "pad:PlayStation5,East", "standing:", "home", Home, "quit"),
        new("updates", Begin, "tell", "expect:noticed~open True", "Back", "expect:noticed~open False", "changes", "expect:changed~open True", "Down", "Back", "expect:changed~open False",
            "ready:9.9.9", "expect:noticed~open True", "Back", "expect:noticed~open False", "Escape", "expect:where~menu=True", "Escape", "expect:where~menu=False", "restart", @"expect:noticed~restarted for VibeCast 9\.9\.9", "quit"),
        // A remote whose buttons Windows throws away. One question, one prompt of Windows, which a test only counts, and what to do next. Turned off later, nobody is asked again.
        new("remote helper", Begin, "helperneeded", "expect:noticed~open True.*Some remote buttons don't work", "expect:helperasks~asked=0 .*prompts=0 ", "wait:1200", "shot:note.png", "Select", "expect:helperasks~asked=4 .*prompts=1 ",
            "expect:noticed~open True.*Restart your PC to finish", "wait:1200", "shot:after.png", "Back", "expect:helperasks~next=None asked=4 helper=Action needed prompts=1 waiting=False result=none", "helperoff", "expect:helperasks~next=None asked=4 helper=Off", "quit")
        { Check = t => Kept(t, "\"HelperAsked\": 4") },
        // No to the question, and no to Windows. Neither comes again.
        new("remote helper refused", Begin, "helperneeded", "expect:noticed~open True", "Back", "expect:noticed~open False", "expect:helperasks~next=None asked=4 helper=Off prompts=0 waiting=False", "quit") { Check = t => Kept(t, "\"HelperAsked\": 4") },
        new("remote helper without permission", Begin, "helperrefuse", "helperneeded", "expect:noticed~open True", "wait:1200", "Select", "expect:noticed~open True.*Couldn't turn on the helper: Administrator permission is required", "wait:1200", "Select",
            "expect:helperasks~next=None asked=4 helper=Off prompts=1 waiting=False result=none", "quit"),
        // It waits for a game and a film to end, and comes again when something else took it away. An arrow that arrives after all takes it back.
        new("remote helper after a game", Begin, "native:0", "expect:where~page=NativePage", "helperneeded", "wait:4500", "expect:noticed~open False", "expect:helperasks~next=Install asked=0 .*waiting=True", "home", "expect:noticed~open True", "quit"),
        // Needed only once the film plays. On a slow PC the card was there before the film was chosen, and took the presses.
        new("remote helper after a film", Begin, "Down", "Select", "playing", "helperneeded", "wait:4500", "expect:noticed~open False", "expect:helperasks~next=Install asked=0 .*waiting=True", "home", Home, "expect:noticed~open True", "choose:netflix", "expect:noticed~open False",
            "home", Home, "expect:noticed~open True", "expect:helperasks~asked=0 .*prompts=0 ", "helperneeded:no", "expect:noticed~open False", "expect:helperasks~next=None asked=0 .*waiting=False", "quit"),
        new("remote helper in a party", Begin, "enter:CODE,Ana,cat,3", "expect:link~online=True me=Ana", "invite", @"expect:link~Bo\+", "party:invite,Bo", "expect:together~party=2", "expect:where~home=True", "helperneeded", "wait:5000", "expect:noticed~open False",
            "expect:helperasks~next=Install asked=0 .*waiting=True", "party:end", "expect:noticed~open True", "quit")
        {
            Guest = [Begin, "file:HOST/code.txt", "enter:HOST/code.txt,Bo,fox,1", "expect:link~online=True me=Bo", "expect:together~calls=1", "party:join", "expect:together~party=2", "expect:together~!party=2", "quit"],
        },
        new("remote helper update", Begin, "helperold:3", "expect:noticed~open True.*Update the remote helper", "wait:1200", "shot:update.png", "Select", "expect:noticed~open True.*Helper updated", "wait:1200", "Select", "expect:helperasks~next=None asked=4 helper=On prompts=1 ", "quit"),
        // One press for VibeCast and every plugin, and one restart.
        Updating("updates together", null, "finds:9.0.0", "restart", "expect:updating~Going: .*VibeCast .* 9\\.0\\.0", @"expect:updating~(Ready|Leaving): .*Colours .* Ready, Helper .* 1\.0\.0 Ready, Old games 1\.4\.0 .* 1\.6\.0 Ready",
            @"expect:updating~restarted for VibeCast 9\.0\.0", @"expect:plugins~coming helper 1\.0\.0. plugins .*games 1\.6\.0"),
        // Looking first: the lines, what they bring, and back. Then cancelled in the middle, and nothing restarts.
        Updating("updates looked at", null, "finds:9.0.0", "lookup", "expect:updating~Offer: 4 updates available .*buttons Update all/Later at Buttons", "Up", "expect:updating~at Lines 3", "Up", "Up", "Up", "expect:updating~at Lines 0", "Right", "expect:updating~at Notes",
            "Back", "expect:updating~at Lines", "Back", "expect:updating~at Buttons", "Select", "expect:updating~Going", "Back", "expect:updating~closed, restarted for nothing", "wait:1500", "expect:updating~closed, restarted for nothing"),
        // Without a new VibeCast, a plugin that needs one stays as it is.
        Updating("updates of plugins", null, "finds:none", "restart", @"expect:updating~(Ready|Leaving): .*\[Colours .* Ready, Old games .* Ready\]", "expect:updating~restarted for plugins", "lid:off", "lookup", "expect:updating~Nothing: Everything is up to date", "Select", "expect:updating~closed"),
        Updating("updates damaged", "colours", "finds:9.0.0", "restart", "expect:updating~Failed: Some updates .*Install the 3 that are ready/Later", "Right", "Select", @"expect:updating~restarted for VibeCast 9\.0\.0"),
        // From the menu over a film. The film waits under the page, and plays on when the update is cancelled.
        Updating("updates over a film", null, "Down", "Select", "playing", "finds:9.0.0", "Escape", "expect:where~menu=True", "restart", "expect:updating~Going", "expect:where~paused=True menu=False", "Back", "expect:updating~closed, restarted for nothing", "expect:where~playing=True paused=False menu=False"),
        Updating("updates offline", null, "finds:failed", "lookup", "expect:updating~Offer: 2 updates available", "Back", "expect:updating~closed", "Escape", "expect:where~menu=True", "Escape", "expect:where~menu=False"),
        new("arcade", Begin, "arcade:open", "expect:where~page=ArcadeScreen", "wait:2000", "Left", "Back", Home, "quit"),
        .. Sites.All.Select(s => s.App).Chunk(3).Select((some, i) => new Journey($"apps {string.Join(' ', some)}", ["plug:045E,0B12", Begin, .. some.SelectMany(App), "quit"]) { Allowed = ["Disconnection error", "Netflix answered 404"] }),
        new("controller", "plug:045E,0B12", Begin, "expect:where~area=Apps", "button:12,60", "expect:where~area=Rows", "button:11,60", "expect:where~area=Apps", "button:0,60", "expect:where~page=HomeScreen", "button:1,60", Home,
            "button:6,60", "expect:where~menu=True", "button:1,60", "expect:where~menu=False", "quit"),
        new("controller unheard", "plug:045E,0B12", Begin, "expect:where~area=Apps", "winpad:12,60", "expect:where~area=Rows", "winpad:11,60", "expect:where~area=Apps", "winpad:0,60", "expect:where~page=HomeScreen", "button:1,60", Home, "winpad:12,60", "expect:where~area=Rows", "quit")
        {
            Allowed = ["HEARD ONLY BY WINDOWS"], // As on 2026-12-26: Windows knows of the presses, and SDL is told nothing.
            Check = t => { if (t.Log.Split("HEARD ONLY BY WINDOWS").Length != 3 || !t.Log.Contains("SDL hears them again")) throw new InvalidOperationException("input.log does not say how the presses were heard."); },
        },
        .. new[] { "home", "film", "page", "app" }.Select(from => new Journey($"alt f4 {from}", [Begin, .. from switch
            {
                "film" => new[] { "Down", "Select", "playing" }, "page" => ["Select", "expect:where~page=HomeScreen"], "app" => ["choose:youtube", "expect:where~app=youtube pages=False home=False"], _ => [],
            }, "altf4"])
            {
                Check = t =>
                {
                    // Michael, 2026-12-26: it has to be gone at once. What is to be saved is saved after that.
                    var gone = System.Text.RegularExpressions.Regex.Match(t.Said, @"(\d+) ms after Alt\+F4: nothing to be seen");
                    if (!gone.Success) throw new InvalidOperationException("Something stayed on the screen after Alt+F4.");
                    if (int.Parse(gone.Groups[1].Value) > 1500) throw new InvalidOperationException($"It was on the screen for {gone.Groups[1].Value} ms after Alt+F4.");
                },
            }),
        new("themes", [Begin, "theme:choose", "expect:where~sheet=ThemePicker", .. Enumerable.Range(0, 13).SelectMany(_ => new[] { "Right", "wait:900", "theme" }), "Back", Home, "quit"]) { Settings = { ["Place"] = new { Name = "Harbour City", Latitude = 45, Longitude = -120 } } },
    ];
}
