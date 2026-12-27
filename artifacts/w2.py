exec(open('artifacts/w1.py',encoding='utf-8').read().split("C='src")[0])
C='src/VibeCast.Core/'; T='src/VibeCast/Themes/'
sub(C+'WeatherNow.cs',[('''    public static List<RoughPlace> Places(''','''    /// <summary>The city that a time zone is named after. There are many of the same name, so it is the one with that very zone.</summary>
    public static async Task<RoughPlace?> CityOf(string name, string zone, CancellationToken ct = default)
    {
        using var doc = JsonDocument.Parse(await Http.GetStringAsync($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(name)}&count=20&language=en", ct).ConfigureAwait(false));
        return Within(doc.RootElement, zone);
    }

    public static RoughPlace? Within(JsonElement answer, string zone)
    {
        if (!answer.TryGetProperty("results", out var all)) return null;
        foreach (var r in all.EnumerateArray())
            if (r.TryGetProperty("timezone", out var z) && z.GetString() == zone) return RoughPlace.Of(r.GetProperty("name").GetString()!, r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble());
        return null;
    }

    public static List<RoughPlace> Places(''')])
sub(T+'Whereabouts.cs',[('return (await OpenMeteo.Find(city, zone))?.WithoutRegion();','return await OpenMeteo.CityOf(city, zone);')])
sub('src/VibeCast/Settings.cs',[('''    /// <summary>Where the themes look at the weather and the flights. Only a rough place, and only when somebody chose it.</summary>
    [Personal] public Core.RoughPlace? Place { get; set; }
''','''    /// <summary>Where the themes look at the weather and the flights, when somebody chose a city. Otherwise see <see cref="Whereabouts"/>.</summary>
    [Personal] public Core.RoughPlace? Place { get; set; }
    /// <summary>The themes know no place at all, and show weather and flights that are made up.</summary>
    [Personal] public bool PlaceOff { get; set; }
''')])
sub(T+'Airspace.cs',[
('''    public RoughPlace? Place => _settings.Place;
    public string City => Place?.Name.Split(',')[0] ?? "";
''','''    public RoughPlace? Place => _settings.PlaceOff ? null : _settings.Place ?? Whereabouts.Place;
    /// <summary>Nobody chose a city, so VibeCast finds out by itself.</summary>
    private bool Finds => _settings.Place is null && !_settings.PlaceOff;
    /// <summary>It is about to know where it is.</summary>
    public bool Searching => Finds && Place is null && !Whereabouts.Tried;
    /// <summary>What to call the place within a sentence.</summary>
    public string City => Place?.Name.Split(',')[0] is { } name ? name == Whereabouts.Here ? "your location" : name : "";
'''),
('''    private void Tick()
    {
''','''    private void Tick()
    {
        if (Finds) _ = Whereabouts.Look();
'''),
('else if (_flights && _planes.Count == 0) Invent();','else if (_flights && _planes.Count == 0 && !Searching) Invent();'),
('place {(Place is null ? "none" : "chosen")}','place {(Place is null ? "none" : Finds ? Whereabouts.Exact ? "found" : "time zone" : "chosen")}'),
])
sub(T+'OutsideView.cs',[
('("", "No location set", "Settings > Apps > Location", "");','("", Air.Searching ? "Finding your location…" : "No location set", Air.Searching ? "" : "Settings > Apps > Location", "");'),
])
sub('src/VibeCast/LauncherThemes.cs',[('            if (theme.Outside && Kept.Place is null) _shell.Open(new PlaceScreen(_shell));\n','')])
sub('src/VibeCast/SettingsScreen.cs',[('() => "Used by the Weather and Airplanes themes. Only the area, to about 10 km, is sent to Open-Meteo and adsb.lol.")','() => "Used by the Weather and Airplanes themes. Found automatically, or choose a city. Only the area, to about 10 km, is sent to Open-Meteo and adsb.lol.")'),
('''Value = () => s.Place?.Name.Split(',')[0] ?? "Not set", Do = () => shell.Open(new PlaceScreen(shell))''','''Value = () => PlaceScreen.Says(s), Do = () => shell.Open(new PlaceScreen(shell))''')])
sub(T+'PlaceScreen.cs',[
('/// <summary>Asks for a city, for the themes that show what is outside. Nothing is sent before somebody has typed one.</summary>','/// <summary>Where the themes that show what is outside look: found automatically, in a city that somebody types, or nowhere.</summary>'),
('''        if (shell.Settings.Place is null) Write(null); else Now();
    }

    private void Now() => Show(new ChoicesScreen(_shell.Settings.Place!.Name, Why + "\\n\\n" + Credits)
        .Add("Change location", Icon, () => Write(Now))
        .Add("Remove location", MenuIcons.Trash, () => Take(null)));
''','''        Now();
    }

    /// <summary>What the settings call it.</summary>
    internal static string Says(Settings s) => s.PlaceOff ? "Off" : s.Place?.Name.Split(',')[0] ?? "Automatic";

    private void Now()
    {
        var s = _shell.Settings;
        var how = s.PlaceOff ? "Location is off. The themes show made-up weather and flights."
            : s.Place is { } p ? $"Location: {p.Name}."
            : Whereabouts.Place is not { } found ? "Your location is found automatically."
            : Whereabouts.Exact ? "Your location comes from Windows."
            : $"Your location is approximate: {found.Name}, the city of your time zone. For a closer one, choose a city, or turn on location services in Windows under Privacy & security.";
        Show(new ChoicesScreen("Location", how + "\\n\\n" + Why + "\\n\\n" + Credits)
            .Add("Automatic", Icon, Find)
            .Add("Choose a city", MenuIcons.Search, () => Write(Now))
            .Add("Turn off", MenuIcons.Stop, () => Take(null, true)));
    }

    /// <summary>Somebody has asked for it, so Windows may ask back.</summary>
    private void Find()
    {
        Take(null);
        _ = Whereabouts.Look(ask: true);
    }
'''),
('''    private void Take(RoughPlace? place)
    {
        _shell.Settings.Place = place;''','''    private void Take(RoughPlace? place, bool off = false)
    {
        (_shell.Settings.Place, _shell.Settings.PlaceOff) = (place, off);'''),
])
sub('src/VibeCast/Planes/PlanesScreen.cs',[
('''        _city.Text = _air.Place is null ? "Airplanes" : _air.City;
        var weather = _air.Weather is { } w ? $"{w.Degrees(RegionInfo.CurrentRegion.IsMetric)}  ·  {w.Words}" : "";
        _sky.Text = _air.Place is null ? "Demo flights. Set your location to see the real ones." : weather;
''','''        // The weather and the time are those below the aircraft, as the picture shows them.
        var with = _air.Place is null ? null : Chosen;
        var there = with is null ? _air.Weather : _air.WeatherAt(with);
        var home = _air.City;
        _city.Text = _air.Place is null ? "Airplanes" : with is not null && there is not null ? "Below the aircraft" : home.Length > 0 ? char.ToUpper(home[0], CultureInfo.CurrentCulture) + home[1..] : home;
        _sky.Text = _air.Searching ? "Finding your location…" : _air.Place is null ? "Demo flights. Set your location to see the real ones." : Weather(there ?? _air.Weather);
'''),
('''    private void About(Aircraft s)
    {''','''    private static string Weather(WeatherNow? w) => w is null ? "" : $"{w.Degrees(RegionInfo.CurrentRegion.IsMetric)}  ·  {w.Words}" + (w.Clocks is { } c ? $"  ·  {ThemeView.Now.ToOffset(c):t}" : "");

    private void About(Aircraft s)
    {'''),
('''        Fact(4, "Type", PlaneLook.Kind(s.Form));
''','''        // Not every aircraft says what it is, and not every type has a shape of its own here.
        Fact(4, s.Sure ? "Type" : "Shown as", s.Sure ? PlaneLook.Kind(s.Form) : p.Type is null ? "Type not reported" : "Similar type");
'''),
('Fact(5, "Length", RegionInfo','Fact(5, s.Sure ? "Length" : "Length, estimated", RegionInfo'),
('else (_head.Text, _under.Text) = ("Airplanes", _air.Flights','else (_head.Text, _under.Text) = ("Airplanes", _air.Flights') ,
('if (_air.Place is null) (_head.Text, _under.Text) = ("Airplanes", "Press OK to set your location.");','if (_air.Place is null) (_head.Text, _under.Text) = ("Airplanes", _air.Searching ? "Finding your location…" : "Press OK to set your location.");'),
('Value = () => _air.Place?.Name ?? "Not set"','Value = () => PlaceScreen.Says(_host.Settings)'),
])
