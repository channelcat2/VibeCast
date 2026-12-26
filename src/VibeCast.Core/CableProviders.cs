namespace VibeCast.Core;

/// <summary>For whom a channel is. Its commercials go by that.</summary>
public enum CableCrowd { Everybody, Kids, Teens, Late }

/// <summary>Whether channels have commercials. Without them the programmes follow each other closely.</summary>
public enum CableBreaks { Off, Short, Real }

/// <summary>The days of a line in the schedule.</summary>
[Flags] public enum CableDays { Weekdays = 1, Saturday = 2, Sunday = 4, Weekend = 6, All = 7 }

/// <summary>A company one gets cable TV from. Each has channels, a schedule and a look of its own, all from the same library.</summary>
/// <param name="Era">The years it is from, or null when it is of today.</param>
/// <param name="Colors">Of its guide: films, series, and what stands out, as 0xRRGGBB.</param>
public sealed record CableProvider(string Id, string Name, string Years, string About, (int From, int To)? Era, (uint Films, uint Series, uint Accent) Colors)
{
    public const string Usual = "mix";

    public static readonly IReadOnlyList<CableProvider> All =
    [
        new(Usual, "Everything Cable", "Today", "Channels by genre and decade, and one for each long series. A bit of everything from your library.", null, (0x1C2838, 0x1D2C2C, 0xF2B233)),
        new("nineties", "Evergreen Cable", "The 90s", "The networks of the 90s with the series they had, films in the evening, and cartoons in the morning.", (1990, 1999), (0x1B2F6B, 0x17457A, 0xFFD84A)),
        new("satellite", "Orbit Satellite", "The 2000s", "The digital dish of the 2000s: more networks, more film channels, and late night animation.", (2000, 2009), (0x2A2350, 0x1F3A5C, 0x5FD0F5)),
        new("antenna", "Rooftop Antenna", "The 70s and 80s", "A few channels, as an antenna got them: game shows and reruns by day, big series and films at night.", (1970, 1989), (0x4A2C1C, 0x3C3A1E, 0xFF9A3C)),
        new("boxset", "Box Set", "Whole series", "Every series has its own channel and runs from the first episode to the last, in order, day and night.", null, (0x24303A, 0x1C3A36, 0x6FE0A8)),
        new("cinema", "Silver Screen", "Films only", "Film channels by genre and decade. Films are never interrupted.", null, (0x3A1E2A, 0x2A2038, 0xE8C27A)),
    ];

    public static CableProvider Of(string? id) => All.FirstOrDefault(p => p.Id == id) ?? All[0];
}

/// <summary>A line in the schedule of a station: from this hour on it has these titles, until the next line begins.</summary>
/// <param name="From">The hour of the clock. A day goes from 6 to 30, which is 6 in the morning again.</param>
internal sealed record CableLine(double From, Func<PlexItem, bool> Pick, CableDays Days = CableDays.All)
{
    /// <summary>Another series each day of the week, as the big networks have it in the evening.</summary>
    public bool Weekly { get; init; }
    /// <summary>Only the better half, by what people think of them.</summary>
    public bool Best { get; init; }
}

/// <summary>A station as a provider has it, before anybody knows whether the library has something for it.</summary>
/// <param name="Main">What it is about. Without enough of that it does not exist, and it fills every line that has nothing.</param>
internal sealed record CableStation(string Id, int Number, string Name, uint Color, CableCrowd Crowd, Func<PlexItem, bool> Main, params CableLine[] Lines)
{
    /// <summary>What it is called in the titles of recorded commercials. Null when it never existed.</summary>
    public string? Says { get; init; }
    /// <summary>With commercials like real TV, programmes begin at these minutes, counted from Shift.</summary>
    public int Grid { get; init; } = 30;
    public int Shift { get; init; }
    /// <summary>Nothing interrupts a programme. Breaks come only between two.</summary>
    public bool Whole { get; init; }
}

/// <summary>The stations of the providers that are like TV once was. The names of networks only say what they had, and each has only what is in the library.</summary>
internal static class CableStations
{
    private const StringComparison Same = StringComparison.OrdinalIgnoreCase;
    private static HashSet<string> Set(string names) => new(names.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Plain), StringComparer.Ordinal);

    /// <summary>Titles are compared without case, signs, a leading "The" and a year in brackets.</summary>
    internal static string Plain(string title)
    {
        var end = title.LastIndexOf(" (", StringComparison.Ordinal);
        if (end > 0 && title.EndsWith(')')) title = title[..end];
        var s = new string([.. title.Replace("&", "and").Normalize(System.Text.NormalizationForm.FormD).Where(c => char.IsAsciiLetterOrDigit(c) || c == ' ')]).ToLowerInvariant().Trim();
        return s.StartsWith("the ") ? s[4..] : s;
    }

    private static bool IsShow(PlexItem i) => i.Type == "show";
    private static bool In(PlexItem i, int from, int to) => i.Year is { } y && y >= from && y <= to;
    private static bool Has(PlexItem i, string[] genres) => genres.Length == 0 || i.Genres.Any(g => genres.Any(w => g.Contains(w, Same)));
    private static bool ForGrown(PlexItem i) => i.ContentRating is "R" or "NC-17" or "TV-MA" or "X" or "Unrated" or "NR";
    private static bool ForKids(PlexItem i) => i.ContentRating is "G" or "PG" or "TV-Y" or "TV-Y7" or "TV-Y7-FV" or "TV-G" or "TV-PG" && Has(i, ["children", "kids", "family", "animation"]);

    /// <summary>The series a network had, by the network Plex knows and by their names.</summary>
    private static Func<PlexItem, bool> Own(int from, int to, string networks, string titles)
    {
        var (nets, names) = (Set(networks), Set(titles));
        return i => IsShow(i) && In(i, from, to) && (i.Studio is { } s && nets.Contains(Plain(s)) || names.Contains(Plain(i.Title)));
    }
    private static Func<PlexItem, bool> Series(int from, int to, params string[] genres) => i => IsShow(i) && In(i, from, to) && Has(i, genres);
    private static Func<PlexItem, bool> Films(int from, int to, params string[] genres) => i => !IsShow(i) && In(i, from, to) && Has(i, genres);
    private static Func<PlexItem, bool> Mild(Func<PlexItem, bool> of) => i => of(i) && !ForGrown(i);
    private static Func<PlexItem, bool> Kids(Func<PlexItem, bool> of) => i => of(i) && ForKids(i);
    private static Func<PlexItem, bool> Or(params Func<PlexItem, bool>[] of) => i => of.Any(f => f(i));

    private const string Sitcoms = "I Love Lucy|The Dick Van Dyke Show|Bewitched|I Dream of Jeannie|The Andy Griffith Show|Leave It to Beaver|Get Smart|Gilligan's Island|The Brady Bunch|The Munsters|The Addams Family|The Beverly Hillbillies|Green Acres|Mister Ed|Hogan's Heroes|The Monkees|The Partridge Family|The Mary Tyler Moore Show|The Bob Newhart Show|Happy Days|Laverne & Shirley|Taxi|Welcome Back, Kotter|The Odd Couple|All in the Family|Sanford and Son|Good Times|The Jeffersons|Maude|Three's Company|WKRP in Cincinnati|Mork & Mindy|Barney Miller|One Day at a Time|M*A*S*H",
        Nbc = "Seinfeld|Friends|Frasier|Cheers|ER|Law & Order|The Fresh Prince of Bel-Air|Saved by the Bell|Mad About You|3rd Rock from the Sun|NewsRadio|Wings|Will & Grace|Just Shoot Me!|Homicide: Life on the Street|The West Wing|Quantum Leap|The Golden Girls|Blossom|The Pretender|Freaks and Geeks|Caroline in the City|Empty Nest|Night Court|Matlock|Unsolved Mysteries|Saturday Night Live|Late Night with Conan O'Brien",
        Abc = "Home Improvement|Full House|Family Matters|Roseanne|Step by Step|Boy Meets World|Twin Peaks|NYPD Blue|The Wonder Years|Dinosaurs|Ellen|The Drew Carey Show|Spin City|Dharma & Greg|Lois & Clark: The New Adventures of Superman|My So-Called Life|Sabrina the Teenage Witch|America's Funniest Home Videos|MacGyver|Doogie Howser, M.D.|Perfect Strangers|Sports Night|The Practice|Coach|Hangin' with Mr. Cooper|Grace Under Fire|Who Wants to Be a Millionaire",
        Cbs = "Everybody Loves Raymond|Murphy Brown|The Nanny|Walker, Texas Ranger|Touched by an Angel|Chicago Hope|Northern Exposure|Murder, She Wrote|JAG|Dr. Quinn, Medicine Woman|Cybill|Picket Fences|Diagnosis Murder|Becker|The King of Queens|Designing Women|Nash Bridges|Martial Law|Early Edition|Cosby|Rescue 911",
        Fox = "The Simpsons|The X-Files|Married... with Children|Beverly Hills, 90210|Melrose Place|Futurama|Family Guy|King of the Hill|That '70s Show|Ally McBeal|Party of Five|In Living Color|Martin|Living Single|MADtv|Millennium|Sliders|The Adventures of Brisco County, Jr.|21 Jump Street|New York Undercover|Cops|America's Most Wanted|Space: Above and Beyond",
        FoxKids = "X-Men|X-Men: The Animated Series|Spider-Man|Spider-Man: The Animated Series|Batman: The Animated Series|Mighty Morphin Power Rangers|Power Rangers|Tiny Toon Adventures|Animaniacs|The Tick|Eerie, Indiana|Goosebumps|Bobby's World|Digimon|Digimon: Digital Monsters|Beetlejuice|Taz-Mania|Eek! the Cat|Life with Louie|Where on Earth Is Carmen Sandiego?",
        Wb = "Buffy the Vampire Slayer|Angel|Dawson's Creek|Charmed|7th Heaven|Felicity|Roswell|Gilmore Girls|Smallville|The Wayans Bros.|The Steve Harvey Show|The Jamie Foxx Show|Sister, Sister|Popular|Everwood|One Tree Hill|Supernatural|What I Like About You|Reba",
        KidsWb = "Animaniacs|Pinky and the Brain|Batman Beyond|Superman: The Animated Series|The New Batman Adventures|Pokémon|Pokemon|Yu-Gi-Oh!|Freakazoid!|Histeria!|Cardcaptors|Static Shock|The Sylvester & Tweety Mysteries|Men in Black: The Series|Road Rovers|Earthworm Jim|Jackie Chan Adventures|X-Men: Evolution|Tiny Toon Adventures",
        Upn = "Star Trek: Voyager|Star Trek: Enterprise|Moesha|Girlfriends|The Parkers|Malcolm & Eddie|In the House|Dilbert|Nowhere Man|Seven Days|The Sentinel|Veronica Mars|Everybody Hates Chris|Buffy the Vampire Slayer|Star Trek: The Next Generation|Star Trek: Deep Space Nine|Xena: Warrior Princess|Hercules: The Legendary Journeys",
        Nick = "Rugrats|Doug|The Ren & Stimpy Show|Rocko's Modern Life|Hey Arnold!|Aaahh!!! Real Monsters|The Angry Beavers|CatDog|KaBlam!|SpongeBob SquarePants|The Wild Thornberrys|Rocket Power|Clarissa Explains It All|Are You Afraid of the Dark?|All That|Kenan & Kel|The Secret World of Alex Mack|The Adventures of Pete & Pete|Salute Your Shorts|Hey Dude|Legends of the Hidden Temple|Double Dare|GUTS|Figure It Out|Blue's Clues|Allegra's Window|Gullah Gullah Island|Eureeka's Castle|Space Cases|You Can't Do That on Television|The Amanda Show|As Told by Ginger|The Mystery Files of Shelby Woo",
        Nick2 = "SpongeBob SquarePants|The Fairly OddParents|Invader Zim|Avatar: The Last Airbender|Danny Phantom|The Adventures of Jimmy Neutron, Boy Genius|Jimmy Neutron|Drake & Josh|Zoey 101|iCarly|Ned's Declassified School Survival Guide|All Grown Up!|My Life as a Teenage Robot|ChalkZone|Dora the Explorer|Go, Diego, Go!|The Backyardigans|Unfabulous|Romeo!|Rocket Power|The Wild Thornberrys|As Told by Ginger|Rugrats|Hey Arnold!|CatDog|The Amanda Show|Kenan & Kel|All That|El Tigre: The Adventures of Manny Rivera|The Penguins of Madagascar",
        Toons = "Dexter's Laboratory|The Powerpuff Girls|Johnny Bravo|Cow and Chicken|Ed, Edd n Eddy|Courage the Cowardly Dog|I Am Weasel|Space Ghost Coast to Coast|The Flintstones|The Jetsons|Scooby-Doo, Where Are You!|Tom and Jerry|The Tom and Jerry Show|Looney Tunes|The Bugs Bunny Show|Top Cat|Jonny Quest|The Real Adventures of Jonny Quest|Yogi Bear|The Yogi Bear Show|Wacky Races|The Smurfs|SWAT Kats: The Radical Squadron|2 Stupid Dogs|Thundercats|Popeye the Sailor|Captain Planet and the Planeteers|Dragon Ball|Dragon Ball Z|Sailor Moon|ReBoot|Voltron|Beetlejuice",
        Toons2 = "Samurai Jack|Codename: Kids Next Door|The Grim Adventures of Billy & Mandy|Foster's Home for Imaginary Friends|Teen Titans|Justice League|Justice League Unlimited|Camp Lazlo|Ben 10|My Gym Partner's a Monkey|Star Wars: Clone Wars|Star Wars: The Clone Wars|Chowder|The Marvelous Misadventures of Flapjack|Mike, Lu & Og|Sheep in the Big City|Time Squad|Whatever Happened to... Robot Jones?|Megas XLR|Hi Hi Puffy AmiYumi|Naruto|Total Drama|Gundam Wing|Yu Yu Hakusho|" + Toons,
        AdultSwim = "Aqua Teen Hunger Force|Sealab 2021|Harvey Birdman, Attorney at Law|The Brak Show|Space Ghost Coast to Coast|Robot Chicken|The Venture Bros.|Metalocalypse|Squidbillies|Cowboy Bebop|Fullmetal Alchemist|Ghost in the Shell: Stand Alone Complex|InuYasha|FLCL|Trigun|Samurai Champloo|Bleach|Futurama|Family Guy|The Boondocks|Home Movies|Tim and Eric Awesome Show, Great Job!|Moral Orel|Death Note|Big O|Code Geass|Code Geass: Lelouch of the Rebellion",
        Disney = "DuckTales|Chip 'n' Dale Rescue Rangers|Darkwing Duck|TaleSpin|Goof Troop|Gargoyles|Adventures of the Gummi Bears|The New Adventures of Winnie the Pooh|Aladdin|The Little Mermaid|Timon & Pumbaa|Bonkers|Quack Pack|Recess|Pepper Ann|Doug|Brand Spanking New! Doug|Even Stevens|The Famous Jett Jackson|So Weird|Smart Guy|Flash Forward|Boy Meets World|Bill Nye the Science Guy|Mighty Ducks|101 Dalmatians: The Series|Hercules|House of Mouse|Bear in the Big Blue House",
        Disney2 = "Lizzie McGuire|That's So Raven|Kim Possible|Even Stevens|Phil of the Future|The Suite Life of Zack & Cody|Hannah Montana|Wizards of Waverly Place|Phineas and Ferb|Lilo & Stitch: The Series|The Proud Family|American Dragon: Jake Long|Brandy & Mr. Whiskers|The Emperor's New School|The Replacements|Cory in the House|Sonny with a Chance|Jonas|Fillmore!|Recess|The Weekenders|Teacher's Pet|Buzz Lightyear of Star Command|Mickey Mouse Clubhouse|Boy Meets World",
        Mtv = "Beavis and Butt-Head|Daria|Celebrity Deathmatch|Æon Flux|The State|Liquid Television|The Real World|Jackass|Clone High|The Head|The Maxx|Undergrads|Punk'd|Road Rules|Wonder Showzen|The Osbournes|Pimp My Ride|MTV Cribs|Jersey Shore|Laguna Beach: The Real Orange County|The Hills|Viva La Bam|Human Giant|The Tom Green Show",
        Comedy = "South Park|Mystery Science Theater 3000|Dr. Katz, Professional Therapist|The Kids in the Hall|Absolutely Fabulous|Strangers with Candy|Upright Citizens Brigade|Win Ben Stein's Money|The Daily Show|The Critic|Duckman|Politically Incorrect|Monty Python's Flying Circus|Saturday Night Live|MADtv|Soap",
        Comedy2 = "South Park|Chappelle's Show|Reno 911!|The Colbert Report|The Daily Show|Drawn Together|Crank Yankers|Strangers with Candy|The Sarah Silverman Program|Futurama|Scrubs|Upright Citizens Brigade|Stella|The Man Show|MADtv|Mystery Science Theater 3000|Comedy Central Roasts|Important Things with Demetri Martin|Tosh.0",
        SciFi = "Star Trek|Star Trek: The Next Generation|The Twilight Zone|The Outer Limits|Battlestar Galactica|Doctor Who|Quantum Leap|Farscape|Stargate SG-1|Babylon 5|Lost in Space|Sliders|Mystery Science Theater 3000|Dark Shadows|The Six Million Dollar Man|The Incredible Hulk|Alien Nation|Lexx|SeaQuest DSV|Forever Knight|Highlander|Red Dwarf|The Prisoner|Earth 2|Knight Rider|Space: 1999|Buck Rogers in the 25th Century",
        SciFi2 = "Stargate Atlantis|Eureka|Firefly|The Dresden Files|Sanctuary|Warehouse 13|The Invisible Man|First Wave|Andromeda|The 4400|Dark Angel|Taken|Tremors|Caprica|Stargate Universe|" + SciFi;

    private static readonly CableStation[] Nineties = Of90s(), Satellite = Of2000s(), Antenna = Of80s();

    internal static IReadOnlyList<CableStation> Of(string provider) => provider switch { "nineties" => Nineties, "satellite" => Satellite, "antenna" => Antenna, _ => [] };

    private static CableStation[] Of90s()
    {
        const int from = 1950, to = 1999;
        var old = Own(1950, 1984, "", Sitcoms);
        var nick = Own(1979, to, "Nickelodeon|Nick Jr.", Nick);
        var cartoons = Kids(Series(1960, to, "animation", "children"));
        var foxKids = Own(1985, to, "Fox Kids", FoxKids);
        var kidsWb = Own(1985, to, "Kids' WB|The Kids' WB", KidsWb);
        return
        [
            new("cbs", 2, "CBS", 0x3A66C8, CableCrowd.Everybody, Own(1984, to, "CBS", Cbs),
                new(6, Mild(Series(1960, to, "talk", "news", "game show", "documentary"))), new(12, Mild(Series(1970, to, "drama"))), new(17, old), new(20, Own(1984, to, "CBS", Cbs)) { Weekly = true }, new(24, Series(1970, to, "crime", "mystery")),
                new(6, cartoons, CableDays.Saturday), new(12, Mild(Films(1960, to)), CableDays.Weekend), new(20, Films(1980, to, "drama", "romance", "thriller"), CableDays.Sunday) { Best = true }) { Says = "CBS" },
            new("nbc", 4, "NBC", 0xE0A030, CableCrowd.Everybody, Own(1982, to, "NBC", Nbc),
                new(6, Mild(Series(1960, to, "talk", "news", "game show", "comedy"))), new(12, Mild(Series(1970, to, "drama"))), new(17, Mild(Own(1982, to, "NBC", Nbc))), new(20, Own(1982, to, "NBC", Nbc)) { Weekly = true }, new(24, Series(1975, to, "comedy", "talk")),
                new(6, cartoons, CableDays.Saturday), new(12, Mild(Films(1960, to)), CableDays.Weekend), new(21, Films(1980, to, "action", "comedy", "thriller"), CableDays.Sunday) { Best = true }) { Says = "NBC" },
            new("fox", 5, "FOX", 0xD8443C, CableCrowd.Everybody, Own(1986, to, "FOX|Fox", Fox),
                new(6, foxKids), new(10, Mild(Films(1970, to, "comedy", "adventure", "action"))), new(15, foxKids), new(17.5, Mild(Own(1986, to, "FOX", Fox))), new(20, Own(1986, to, "FOX", Fox)) { Weekly = true }, new(24, Films(1980, to, "action", "horror", "science fiction")),
                new(12, Films(1975, to, "action", "comedy", "science fiction"), CableDays.Weekend)) { Says = "Fox" },
            new("abc", 7, "ABC", 0x8C8C9A, CableCrowd.Everybody, Own(1984, to, "ABC", Abc),
                new(6, Mild(Series(1960, to, "talk", "news", "game show", "family"))), new(12, Mild(Series(1970, to, "drama", "soap"))), new(16, Kids(Own(1980, to, "ABC", Abc))), new(18, Mild(Own(1984, to, "ABC", Abc))), new(20, Own(1984, to, "ABC", Abc)) { Weekly = true }, new(24, Films(1970, to, "drama", "crime", "thriller")),
                new(6, Kids(Own(1985, to, "ABC", Disney)), CableDays.Saturday), new(12, Mild(Films(1960, to, "family", "adventure", "comedy")), CableDays.Weekend)) { Says = "ABC" },
            new("upn", 9, "UPN", 0x4FA0A8, CableCrowd.Teens, Own(1987, to, "UPN|Syndication|First-run syndication", Upn),
                new(6, cartoons), new(10, old), new(14, Mild(Films(1960, to, "action", "adventure", "science fiction"))), new(18, Own(1987, to, "UPN|Syndication", Upn)), new(24, Films(1970, to, "horror", "science fiction", "action"))) { Says = "UPN" },
            new("wb", 11, "The WB", 0x4C78E0, CableCrowd.Teens, Own(1993, to, "The WB|WB", Wb),
                new(6, kidsWb), new(9, Mild(Films(1975, to, "comedy", "family"))), new(15, kidsWb), new(17, Mild(Series(1985, to, "comedy"))), new(20, Own(1993, to, "The WB", Wb)) { Weekly = true }, new(23, Series(1985, to, "comedy", "fantasy")),
                new(6, kidsWb, CableDays.Saturday), new(12, Mild(Films(1980, to, "comedy", "romance", "action")), CableDays.Weekend)) { Says = "WB" },
            new("tbs", 17, "TBS", 0x5A8ED0, CableCrowd.Everybody, Or(Mild(Films(1955, to, "comedy", "action", "adventure", "western")), old),
                new(6, old), new(10, Mild(Films(1955, to))), new(16, old), new(20, Films(1975, to, "comedy", "action", "adventure")) { Best = true }, new(26, Films(1950, 1985)),
                new(8, Mild(Films(1955, to)), CableDays.Weekend)) { Says = "TBS", Shift = 5 },
            new("tnt", 20, "TNT", 0xC04848, CableCrowd.Everybody, Films(1935, to, "drama", "action", "western", "crime", "war"),
                new(6, Films(1935, 1975, "western", "war", "adventure")), new(13, Series(1960, to, "drama", "crime")), new(17, Mild(Films(1960, to, "action", "drama", "crime"))), new(20, Films(1975, to, "action", "drama", "crime", "thriller")) { Best = true }, new(25, Films(1950, 1990, "horror", "thriller", "science fiction"))) { Says = "TNT", Grid = 15 },
            new("usa", 22, "USA Network", 0xB0503A, CableCrowd.Everybody, Or(Own(1975, to, "USA Network|USA", "La Femme Nikita|Silk Stalkings|Duckman|Weird Science|Monk|Pacific Blue|Murder, She Wrote|Walker, Texas Ranger|Highlander|Renegade|Baywatch|MacGyver|Miami Vice|Knight Rider|The A-Team"), Films(1975, to, "action", "thriller", "crime")),
                new(6, Kids(Series(1975, to, "animation"))), new(9, Mild(Series(1970, to, "crime", "mystery", "action"))), new(18, Series(1975, to, "crime", "action", "thriller")), new(21, Films(1975, to, "action", "thriller", "crime")), new(25, Films(1970, to, "horror", "science fiction", "comedy"))) { Says = "USA Network" },
            new("nick", 25, "Nickelodeon", 0xF47B20, CableCrowd.Kids, nick, new(6, nick), new(20.5, old)) { Says = "Nickelodeon" },
            new("toons", 26, "Cartoon Network", 0xE8E8E8, CableCrowd.Kids, Own(1940, to, "Cartoon Network", Toons),
                new(6, Own(1940, to, "Cartoon Network", Toons)), new(17, Or(Own(1994, to, "Cartoon Network", "Dexter's Laboratory|The Powerpuff Girls|Johnny Bravo|Cow and Chicken|Ed, Edd n Eddy"), Own(1984, to, "", "Dragon Ball Z|Sailor Moon|ReBoot|Voltron|Thundercats|Beetlejuice"))), new(21, Own(1940, 1990, "", Toons)),
                new(12, Kids(Films(1960, to, "animation")), CableDays.Sunday)) { Says = "Cartoon Network", Grid = 15 },
            new("disney", 27, "Disney Channel", 0x3F8FE8, CableCrowd.Kids, Or(Own(1983, to, "Disney Channel|The Disney Channel|Disney", Disney), Kids(Films(1937, to, "family", "animation"))),
                new(6, Own(1983, to, "Disney Channel|The Disney Channel|Disney", Disney)), new(19, Kids(Films(1937, to, "family", "animation", "adventure"))), new(23, Mild(Films(1940, 1980, "family", "adventure", "musical")))) { Says = "Disney Channel", Grid = 5, Shift = 0, Whole = true },
            new("mtv", 30, "MTV", 0xE8D830, CableCrowd.Teens, Own(1985, to, "MTV", Mtv), new(6, Own(1985, to, "MTV", Mtv)), new(21, Own(1985, to, "MTV", "Beavis and Butt-Head|Daria|Celebrity Deathmatch|Æon Flux|The Maxx|The State"))) { Says = "MTV", Shift = 10 },
            new("comedy", 32, "Comedy Central", 0xF0B840, CableCrowd.Teens, Or(Own(1965, to, "Comedy Central", Comedy), Films(1970, to, "comedy")),
                new(6, Mild(Films(1970, to, "comedy"))), new(12, Own(1965, to, "Comedy Central", Comedy)), new(16, Films(1975, to, "comedy")), new(20, Own(1965, to, "Comedy Central", Comedy)), new(25, Films(1970, to, "comedy"))) { Says = "Comedy Central" },
            new("scifi", 35, "Sci-Fi Channel", 0x6A5AD8, CableCrowd.Teens, Or(Own(from, to, "Sci-Fi|Sci Fi Channel|Syfy|SciFi", SciFi), Films(from, to, "science fiction", "sci-fi")),
                new(6, Own(from, 1985, "", SciFi)), new(12, Own(from, to, "Sci-Fi|Syfy", SciFi)), new(21, Films(1970, to, "science fiction", "sci-fi")) { Best = true }, new(25, Films(from, 1990, "science fiction", "horror", "sci-fi"))) { Says = "Sci-Fi Channel" },
            new("discovery", 37, "Discovery Channel", 0x3FA878, CableCrowd.Everybody, Or(Own(1970, to, "Discovery|Discovery Channel|Animal Planet|TLC", "MythBusters|Wings|Cosmos|Planet Earth|Beyond 2000"), Series(1970, to, "documentary", "nature")), []) { Says = "Discovery Channel" },
            new("history", 38, "The History Channel", 0xB89048, CableCrowd.Everybody, Or(Own(1970, to, "History", "The World at War|Modern Marvels|The Civil War"), Films(1940, to, "war", "history")),
                new(6, Or(Own(1970, to, "History", "The World at War|Modern Marvels|The Civil War"), Series(1970, to, "history", "war"))), new(20, Films(1940, to, "war", "history"))) { Says = "History Channel" },
            new("ae", 40, "A&E", 0x7888A0, CableCrowd.Everybody, Series(1960, to, "crime", "mystery"), new(6, Mild(Series(1960, to, "mystery", "crime"))), new(21, Series(1970, to, "crime", "mystery", "documentary"))) { Says = "A&E" },
            new("amc", 45, "American Movie Classics", 0xC8A050, CableCrowd.Everybody, Films(1930, 1975), new(6, Films(1930, 1960)), new(20, Films(1940, 1975)) { Best = true }) { Says = "AMC", Grid = 5, Shift = 10, Whole = true },
            new("hbo", 50, "HBO", 0xB8C0D0, CableCrowd.Late, Films(1980, to), new(6, Mild(Films(1980, to, "family", "comedy", "adventure"))), new(14, Mild(Films(1980, to))), new(20, Films(1985, to)) { Best = true }, new(23, Or(Own(1985, to, "HBO", "The Sopranos|Oz|Tales from the Crypt|The Larry Sanders Show|Dream On|Mr. Show with Bob and David|Sex and the City|Spawn|Todd McFarlane's Spawn|Real Time"), Films(1980, to, "horror", "thriller", "crime")))) { Says = "HBO", Grid = 15, Whole = true },
            new("cinemax", 52, "Cinemax", 0xD0A038, CableCrowd.Late, Films(1975, to, "action", "thriller", "horror", "crime"), []) { Says = "Cinemax", Grid = 5, Shift = 20, Whole = true },
            new("showtime", 54, "Showtime", 0xC83C3C, CableCrowd.Late, Films(1975, to, "drama", "comedy", "romance"), []) { Says = "Showtime", Grid = 5, Shift = 35, Whole = true },
        ];
    }

    private static CableStation[] Of2000s()
    {
        const int to = 2009;
        var cartoons = Kids(Series(1985, to, "animation", "children"));
        var prime = Series(1995, to, "drama", "comedy", "crime");
        var movies = Films(1985, to);
        return
        [
            new("cbs", 202, "CBS", 0x3A66C8, CableCrowd.Everybody, Own(1996, to, "CBS", "CSI: Crime Scene Investigation|CSI: Miami|CSI: NY|NCIS|Survivor|Two and a Half Men|How I Met Your Mother|The Big Bang Theory|Cold Case|Without a Trace|Criminal Minds|The Amazing Race|Everybody Loves Raymond|The King of Queens|Jericho|The Mentalist|Numb3rs|Ghost Whisperer"),
                new(6, Mild(Series(1990, to, "talk", "news", "game show", "reality"))), new(12, Mild(Series(1990, to, "drama"))), new(17, Mild(Series(1990, to, "comedy"))), new(20, Own(1996, to, "CBS", "CSI: Crime Scene Investigation|NCIS|Two and a Half Men|How I Met Your Mother|The Big Bang Theory")) { Weekly = true }, new(24, Series(1990, to, "crime"))) { Says = "CBS" },
            new("nbc", 204, "NBC", 0xE0A030, CableCrowd.Everybody, Own(1993, to, "NBC", Nbc + "|The Office|30 Rock|Scrubs|My Name Is Earl|Heroes|Law & Order: Special Victims Unit|Las Vegas|Parks and Recreation|Community|Friday Night Lights|Chuck|Fear Factor|The Apprentice|Joey"),
                new(6, Mild(Series(1990, to, "talk", "news", "reality"))), new(12, Mild(Series(1990, to, "drama"))), new(17, Mild(Series(1990, to, "comedy"))), new(20, Own(1998, to, "NBC", "The Office|30 Rock|Scrubs|ER|Law & Order: Special Victims Unit|Heroes")) { Weekly = true }, new(24, Series(1990, to, "comedy", "talk")), new(13, Mild(movies), CableDays.Weekend)) { Says = "NBC" },
            new("fox", 205, "FOX", 0xD8443C, CableCrowd.Everybody, Own(1989, to, "FOX", Fox + "|24|House|Arrested Development|Malcolm in the Middle|The O.C.|Prison Break|Bones|American Dad!|The Bernie Mac Show|Firefly|Fringe|Glee|Kitchen Nightmares|Hell's Kitchen|American Idol"),
                new(6, cartoons), new(10, Mild(movies)), new(17, Mild(Series(1989, to, "comedy", "animation"))), new(20, Own(1995, to, "FOX", "The Simpsons|24|House|Family Guy|Malcolm in the Middle|Prison Break|Bones")) { Weekly = true }, new(24, Series(1989, to, "comedy", "science fiction")), new(13, Films(1985, to, "action", "comedy"), CableDays.Weekend)) { Says = "Fox" },
            new("abc", 207, "ABC", 0x8C8C9A, CableCrowd.Everybody, Own(1996, to, "ABC", "Lost|Desperate Housewives|Grey's Anatomy|Alias|Scrubs|Ugly Betty|Boston Legal|According to Jim|My Wife and Kids|George Lopez|8 Simple Rules|Extreme Makeover: Home Edition|Pushing Daisies|Castle|Modern Family|Whose Line Is It Anyway?|Private Practice|Wife Swap"),
                new(6, Mild(Series(1990, to, "talk", "news", "family"))), new(12, Mild(Series(1990, to, "drama"))), new(17, Mild(Series(1990, to, "comedy"))), new(20, Own(1996, to, "ABC", "Lost|Desperate Housewives|Grey's Anatomy|Alias|Boston Legal")) { Weekly = true }, new(24, prime), new(6, Kids(Own(1994, to, "ABC", Disney2 + "|" + Disney)), CableDays.Saturday)) { Says = "ABC" },
            new("cw", 211, "The WB and The CW", 0x4CA868, CableCrowd.Teens, Own(1997, to, "The WB|The CW", Wb + "|Gossip Girl|The Vampire Diaries|Everybody Hates Chris|America's Next Top Model|Veronica Mars|90210"),
                new(6, Own(1992, to, "Kids' WB", KidsWb)), new(10, Mild(Films(1985, to, "comedy", "romance"))), new(17, Mild(Series(1990, to, "comedy"))), new(20, Own(1997, to, "The WB|The CW", Wb)) { Weekly = true }, new(24, Series(1990, to, "fantasy", "comedy"))) { Says = "WB" },
            new("usa", 242, "USA Network", 0x4878B8, CableCrowd.Everybody, Or(Own(1989, to, "USA Network|USA", "Monk|Psych|Burn Notice|The 4400|The Dead Zone|White Collar|Royal Pains|Law & Order: Special Victims Unit|Law & Order: Criminal Intent|House|NCIS"), Films(1985, to, "action", "thriller")),
                new(6, Series(1985, to, "crime", "mystery")), new(20, Own(1995, to, "USA Network|USA", "Monk|Psych|Burn Notice|Law & Order: Special Victims Unit")), new(23, Films(1985, to, "action", "thriller", "crime")), new(12, Films(1985, to, "action", "comedy", "adventure"), CableDays.Weekend)) { Says = "USA Network" },
            new("tnt", 245, "TNT", 0xC04848, CableCrowd.Everybody, Or(Own(1989, to, "TNT", "Law & Order|ER|Charmed|Angel|The Closer|Without a Trace|Leverage|Las Vegas|Cold Case"), Films(1980, to, "drama", "action", "crime")),
                new(6, Series(1989, to, "drama", "crime", "fantasy")), new(20, Films(1985, to, "drama", "action", "crime")) { Best = true }) { Says = "TNT", Grid = 15 },
            new("tbs", 247, "TBS", 0x5A8ED0, CableCrowd.Everybody, Or(Own(1989, to, "TBS", "Seinfeld|Friends|Everybody Loves Raymond|The King of Queens|Family Guy|Sex and the City|The Office|Home Improvement|The Fresh Prince of Bel-Air|Saved by the Bell"), Films(1985, to, "comedy")),
                new(6, Mild(Series(1985, to, "comedy"))), new(20, Films(1990, to, "comedy", "romance")), new(24, Series(1989, to, "comedy")), new(10, Films(1985, to, "comedy", "adventure"), CableDays.Weekend)) { Says = "TBS", Shift = 5 },
            new("fx", 248, "FX", 0xB83838, CableCrowd.Late, Or(Own(1992, to, "FX", "The Shield|Nip/Tuck|Rescue Me|It's Always Sunny in Philadelphia|Sons of Anarchy|Damages|Archer|Justified|Buffy the Vampire Slayer|The X-Files|That '70s Show|King of the Hill|Married... with Children"), Films(1985, to, "action", "crime", "horror")),
                new(6, Series(1989, to, "comedy", "fantasy")), new(14, Films(1985, to, "action", "adventure")), new(20, Films(1990, to, "action", "crime", "thriller")) { Best = true }, new(23, Own(1997, to, "FX", "The Shield|Nip/Tuck|It's Always Sunny in Philadelphia|Sons of Anarchy"))) { Says = "FX" },
            new("spike", 254, "Spike TV", 0xD07828, CableCrowd.Late, Films(1970, to, "action", "war", "western", "science fiction"),
                new(6, Series(1985, to, "action", "science fiction", "reality")), new(18, Series(1987, to, "crime", "science fiction")), new(21, Films(1975, to, "action", "war", "science fiction"))) { Says = "Spike TV" },
            new("comedy", 249, "Comedy Central", 0xF0B840, CableCrowd.Teens, Or(Own(1985, to, "Comedy Central", Comedy2), Films(1980, to, "comedy")),
                new(6, Films(1980, to, "comedy")), new(16, Own(1985, to, "Comedy Central", Comedy2)), new(12, Films(1985, to, "comedy"), CableDays.Weekend), new(21, Own(1997, to, "Comedy Central", Comedy2), CableDays.Weekend)) { Says = "Comedy Central" },
            new("mtv", 331, "MTV", 0xE8D830, CableCrowd.Teens, Own(1990, to, "MTV|MTV2", Mtv), []) { Says = "MTV", Shift = 10 },
            new("scifi", 244, "Sci Fi Channel", 0x6A5AD8, CableCrowd.Teens, Or(Own(1959, to, "Sci-Fi|Sci Fi Channel|Syfy|SciFi", SciFi2), Films(1970, to, "science fiction", "sci-fi")),
                new(6, Own(1959, to, "Sci-Fi|Syfy", SciFi2)), new(21, Films(1980, to, "science fiction", "sci-fi")), new(25, Own(1959, to, "Sci-Fi|Syfy", SciFi2)), new(12, Films(1970, to, "science fiction", "horror", "sci-fi"), CableDays.Weekend)) { Says = "Sci Fi Channel" },
            new("amc", 256, "AMC", 0xC8A050, CableCrowd.Everybody, Films(1950, 2000), new(6, Films(1950, 1980)), new(20, Films(1970, 2000)) { Best = true }) { Says = "AMC", Grid = 15 },
            new("discovery", 278, "Discovery Channel", 0x3FA878, CableCrowd.Everybody, Or(Own(1985, to, "Discovery|Discovery Channel|Animal Planet|TLC|National Geographic", "MythBusters|Dirty Jobs|Deadliest Catch|How It's Made|Planet Earth|Man vs. Wild|American Chopper|Survivorman"), Series(1985, to, "documentary", "nature")), []) { Says = "Discovery Channel", Grid = 30 },
            new("food", 231, "Food Network", 0xD86040, CableCrowd.Everybody, Or(Own(1990, to, "Food Network", "Good Eats|Iron Chef America|Iron Chef|Diners, Drive-Ins and Dives|Chopped|Unwrapped"), Series(1990, to, "food")), []) { Says = "Food Network" },
            new("disney", 290, "Disney Channel", 0x3F8FE8, CableCrowd.Kids, Or(Own(1990, to, "Disney Channel|Toon Disney", Disney2), Kids(Films(1950, to, "family", "animation"))),
                new(6, Kids(Own(1985, to, "Disney Channel|Playhouse Disney|Toon Disney", Disney2 + "|" + Disney))), new(15, Own(1997, to, "Disney Channel", Disney2)), new(20, Kids(Films(1985, to, "family", "animation", "comedy"))), new(22, Own(1993, to, "Disney Channel", Disney2 + "|" + Disney))) { Says = "Disney Channel", Whole = true, Grid = 5 },
            new("nick", 299, "Nickelodeon", 0xF47B20, CableCrowd.Kids, Own(1991, to, "Nickelodeon|Nick Jr.|Nicktoons|TeenNick", Nick2), new(6, Own(1991, to, "Nickelodeon|Nick Jr.|Nicktoons|TeenNick", Nick2)), new(21, Mild(Or(Own(1982, 2002, "", "Full House|The Fresh Prince of Bel-Air|Home Improvement|Roseanne|Cheers|The Cosby Show|Family Matters|George Lopez|The Nanny"), Own(1950, 1984, "", Sitcoms))))) { Says = "Nickelodeon" },
            new("toons", 296, "Cartoon Network", 0xE8E8E8, CableCrowd.Kids, Own(1940, to, "Cartoon Network", Toons2), new(6, Own(1940, to, "Cartoon Network", Toons2)), new(17, Own(1995, to, "Cartoon Network", Toons2)), new(23, Own(1994, to, "Adult Swim", AdultSwim))) { Says = "Cartoon Network", Grid = 15 },
            new("history", 269, "The History Channel", 0xB89048, CableCrowd.Everybody, Or(Own(1985, to, "History", "Modern Marvels|Ice Road Truckers|Pawn Stars|The Universe"), Films(1950, to, "war", "history")), []) { Says = "History Channel" },
            new("hbo", 501, "HBO", 0xB8C0D0, CableCrowd.Late, Or(Own(1990, to, "HBO", "The Sopranos|The Wire|Six Feet Under|Sex and the City|Curb Your Enthusiasm|Deadwood|Entourage|Rome|Oz|True Blood|Band of Brothers|Carnivàle|Big Love|Flight of the Conchords|Generation Kill"), Films(1995, to)),
                new(6, Mild(Films(1990, to))), new(20, Films(1997, to)) { Best = true }, new(22, Own(1990, to, "HBO", "The Sopranos|The Wire|Six Feet Under|Sex and the City|Curb Your Enthusiasm|Deadwood|Entourage|Rome|Oz")), new(24, Films(1990, to))) { Says = "HBO", Grid = 15, Whole = true },
            new("cinemax", 512, "Cinemax", 0xD0A038, CableCrowd.Late, Films(1985, to, "action", "thriller", "horror", "crime"), []) { Says = "Cinemax", Grid = 5, Shift = 20, Whole = true },
            new("starz", 520, "Starz", 0x9048A8, CableCrowd.Everybody, Films(1990, to, "comedy", "drama", "adventure", "family"), []) { Says = "Starz", Grid = 5, Shift = 40, Whole = true },
            new("encore", 526, "Encore Westerns", 0xA87848, CableCrowd.Everybody, Films(1930, to, "western"), []) { Grid = 5, Shift = 50, Whole = true },
        ];
    }

    private static CableStation[] Of80s()
    {
        const int to = 1989;
        var cartoons = Or(Own(1940, to, "", Toons + "|" + Disney + "|He-Man and the Masters of the Universe|The Transformers|Transformers|G.I. Joe: A Real American Hero|G.I. Joe|Teenage Mutant Ninja Turtles|Inspector Gadget|She-Ra: Princess of Power|The Real Ghostbusters|Alvin and the Chipmunks|Muppet Babies|Garfield and Friends|Super Friends|Fat Albert and the Cosby Kids|Care Bears|Jem|DuckTales|M.A.S.K.|Voltron|Robotech"), Kids(Series(1955, to, "animation", "children")));
        var reruns = Or(Own(1950, 1980, "", Sitcoms), Mild(Series(1950, 1980, "comedy")));
        var movies = Films(1935, to);
        CableLine[] Network(Func<PlexItem, bool> own, params CableLine[] more) =>
        [
            new(6, Mild(Series(1950, to, "talk", "news", "game show", "comedy"))), new(12, Mild(Series(1960, to, "drama", "soap", "romance"))), new(17, reruns), new(20, own) { Weekly = true }, new(23.5, Or(Series(1960, to, "talk", "comedy"), Series(1960, to, "crime", "mystery"))),
            new(6, cartoons, CableDays.Saturday), new(12, Mild(movies), CableDays.Weekend), .. more,
        ];
        var cbs = Own(1950, to, "CBS", "Dallas|M*A*S*H|Magnum, P.I.|The Dukes of Hazzard|Murder, She Wrote|All in the Family|The Jeffersons|Newhart|The Incredible Hulk|Cagney & Lacey|Hawaii Five-O|Kojak|The Waltons|Gunsmoke|The Twilight Zone|Airwolf|The Equalizer|Simon & Simon|Falcon Crest|Knots Landing|The Mary Tyler Moore Show|Beauty and the Beast|Designing Women|Murphy Brown|Alice|The Carol Burnett Show|60 Minutes");
        var nbc = Own(1955, to, "NBC", "The A-Team|Knight Rider|Miami Vice|Cheers|The Cosby Show|Family Ties|The Golden Girls|Hill Street Blues|St. Elsewhere|ALF|Night Court|The Facts of Life|Diff'rent Strokes|CHiPs|Little House on the Prairie|Columbo|The Rockford Files|Sanford and Son|Star Trek|Bonanza|Remington Steele|Highway to Heaven|Punky Brewster|Matlock|Quincy, M.E.|Emergency!|Gimme a Break!|227|Amen|Buck Rogers in the 25th Century|Voyagers!|Seinfeld");
        var abc = Own(1955, to, "ABC", "Happy Days|Three's Company|Laverne & Shirley|Charlie's Angels|The Love Boat|Fantasy Island|Taxi|Mork & Mindy|Dynasty|MacGyver|Moonlighting|Who's the Boss?|Growing Pains|Perfect Strangers|Full House|The Wonder Years|Roseanne|The Six Million Dollar Man|The Bionic Woman|Starsky & Hutch|Barney Miller|Welcome Back, Kotter|The Fall Guy|Hart to Hart|T.J. Hooker|Battlestar Galactica|thirtysomething|Spenser: For Hire|Mr. Belvedere|Webster|Benson|Soap|Max Headroom|The Greatest American Hero|Batman|Family Matters|Coach");
        return
        [
            new("cbs", 2, "CBS", 0x3A66C8, CableCrowd.Everybody, cbs, Network(cbs)) { Says = "CBS" },
            new("nbc", 4, "NBC", 0xE0A030, CableCrowd.Everybody, nbc, Network(nbc, new CableLine(21, Films(1955, to, "action", "drama", "comedy"), CableDays.Sunday) { Best = true })) { Says = "NBC" },
            new("late", 5, "Channel 5", 0xC05038, CableCrowd.Everybody, Films(1950, to, "action", "crime", "thriller", "science fiction"), new(6, cartoons), new(9, reruns), new(12, Mild(movies)), new(15, cartoons), new(17, reruns), new(20, Films(1960, to, "action", "crime", "thriller", "science fiction")), new(23, Films(1930, to, "horror", "science fiction", "thriller"))) { Shift = 0 },
            new("abc", 7, "ABC", 0x8C8C9A, CableCrowd.Everybody, abc, Network(abc, new CableLine(21, Films(1950, to), CableDays.Sunday) { Best = true })) { Says = "ABC" },
            new("million", 9, "The Million Dollar Movie", 0xD8B048, CableCrowd.Everybody, movies, new(6, Films(1930, 1965)), new(20, Films(1955, to)) { Best = true }, new(24, Films(1930, 1975))) { Shift = 0, Grid = 15 },
            new("reruns", 11, "Channel 11", 0x5A8ED0, CableCrowd.Everybody, reruns, new(6, cartoons), new(9, reruns), new(15, cartoons), new(17, reruns), new(20, Films(1950, to, "comedy", "family", "adventure")), new(22, reruns), new(10, Films(1935, 1975, "comedy", "adventure", "western"), CableDays.Weekend)) { },
            new("pbs", 13, "Public Television", 0x48A078, CableCrowd.Everybody, Or(Own(1965, to, "PBS|BBC|BBC One|BBC Two|BBC1|BBC2", "Sesame Street|Mister Rogers' Neighborhood|Cosmos|Monty Python's Flying Circus|Doctor Who|Fawlty Towers|The Joy of Painting|Reading Rainbow|Are You Being Served?|Blackadder"), Series(1965, to, "documentary")), []) { Says = "PBS", Whole = true },
            new("creature", 20, "Creature Features", 0x58A048, CableCrowd.Late, Films(1920, to, "horror", "science fiction", "sci-fi"), []) { Grid = 15, Shift = 10 },
            new("west", 26, "Frontier Theater", 0xA87848, CableCrowd.Everybody, Or(Films(1930, to, "western"), Series(1950, to, "western")), []) { Grid = 15, Shift = 5 },
        ];
    }
}
