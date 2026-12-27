/// <summary>What a journey left behind.</summary>
internal sealed record Trip(string Folder, string Said, string Log);

/// <summary>One way through the app, with what has to be true on the way. The steps are those of src/VibeCast/Dev.cs: "expect:where~page=..." waits for it, and fails when it never comes.</summary>
internal sealed record Journey(string Name, params string[] Steps)
{
    public Dictionary<string, object?> Settings { get; init; } = [];
    public Dictionary<string, string> More { get; init; } = [];
    public Action<string>? Prepare { get; init; }
    public Action<Trip>? Check { get; init; }
    /// <summary>Complaints in a log that only mean that the invented sites cannot answer everything.</summary>
    public string[] Allowed { get; init; } = [];
    public bool Allows(string line) => Allowed.Any(line.Contains);

    private const string Home = "expect:where~home=True playing=False .*menu=False .*page=none", Begin = "expect:where~arriving=False .*rows=Continue watching";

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

    public static readonly Journey[] All =
    [
        new("films", Begin, "Down", "expect:where~area=Rows", "Select", "playing", "expect:where~playing=True paused=False", "expect:state~state=Playing", "wait:700",
            "Select", "expect:where~paused=True", "Select", "expect:where~paused=False", "Right", "wait:400", "Escape", "expect:where~menu=True", "Escape", "expect:where~menu=False",
            "expect:state~ bar=False", "Back", Home, "Select", "playing", "expect:state~ bar=False", "Back", Home, "quit"), // And once more: the second film uses the player again.
        new("plex pages", Begin, "Select", "expect:where~page=HomeScreen", "Back", Home, "title:3", "expect:where~page=(?!HomeScreen|none)", "Back", Home, "search", "expect:where~page=SearchScreen", "type:sample", "wait:500", "Back", "Back", "home", Home, "quit"),
        new("menus", [Begin, "Escape", "expect:where~menu=True", "Right", "Right", "Left", "Escape", "expect:where~menu=False",
            .. new[] { "Playback", "Sound", "Picture", "Subtitles", "Remotes", "Controllers", "Plugins", "VibeCast" }.SelectMany(s => new[] { $"settings:{s}", "expect:where~sheet=Settings|page=Settings", "Down", "Down", "wait:200" }),
            "home", Home, "changes", "wait:400", "Back", Home, "quit"]),
        new("own pages", [Begin, .. new[] { "planes", "cable", "discover" }.SelectMany(p => new[] { $"plugin:open,{p}", "expect:where~sheet=(?!none)|page=(?!none)", "wait:1500", "Right", "Down", "Escape", "expect:where~menu=True", "Escape", "expect:where~menu=False", "home", Home }), "quit"]) { Settings = { ["Place"] = new { Name = "Harbour City", Latitude = 45, Longitude = -120 } } },
        .. Plugins(),
        new("updates", Begin, "tell", "expect:noticed~open True", "Back", "expect:noticed~open False", "changes", "expect:changed~open True", "Down", "Back", "expect:changed~open False",
            "ready:9.9.9", "expect:noticed~open True", "Back", "expect:noticed~open False", "Escape", "expect:where~menu=True", "Escape", "expect:where~menu=False", "restart", @"expect:noticed~restarted for VibeCast 9\.9\.9", "quit"),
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
