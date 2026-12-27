using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class CableTests
{
    private static readonly int Today = Cable.DayOf(new(2026, 12, 24, 20, 0, 0, DateTimeKind.Utc));
    private static readonly long Long = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();

    private static PlexItem Film(int i, string genre = "Drama") => new()
    {
        RatingKey = $"{i}", GuidUri = $"plex://movie/{i}", Type = "movie", Title = $"Film {i}", Year = 1970 + i % 50, AddedAt = Long,
        Duration = (80 + i * 37 % 75) * 60_000L + i * 7919 % 60_000, Genre = [new() { Tag = genre }],
    };
    private static PlexItem Show(int i, int episodes, string genre = "Comedy") =>
        new() { RatingKey = $"s{i}", GuidUri = $"plex://show/{i}", Type = "show", Title = $"Show {i:00}", LeafCount = episodes, AddedAt = Long, Genre = [new() { Tag = genre }] };
    private static IReadOnlyList<PlexItem> Episodes(PlexItem show, int minutes = 22) => [.. Enumerable.Range(0, show.LeafCount!.Value).Select(e => new PlexItem
    {
        RatingKey = $"{show.RatingKey}-{e}", Type = "episode", Title = $"Part {e}", GrandparentTitle = show.Title, ParentIndex = 1 + e / 10, Index = 1 + e % 10, AddedAt = Long, Duration = minutes * 60_000L - e * 311 % 50_000,
    })];
    private static string Line(IEnumerable<Airing> day) => string.Join(" ", day.Select(a => $"{a.Start:HHmmss}:{a.Item.RatingKey}"));

    private static void IsWhole(IReadOnlyList<Airing> day, int number)
    {
        Assert.Equal(TimeSpan.FromTicks((Cable.StartOf(number + 1) - Cable.StartOf(number)).Ticks), day[^1].Next - day[0].Start);
        Assert.InRange(day[0].Start - Cable.StartOf(number), TimeSpan.Zero, TimeSpan.FromHours(1));
        for (var i = 0; i < day.Count; i++)
        {
            Assert.True(day[i].End <= day[i].Next);
            if (i > 0) Assert.Equal(day[i - 1].Next, day[i].Start);
        }
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(13)] [InlineData(40)] [InlineData(900)]
    public void Films_fill_the_day(int count)
    {
        var all = Cable.Channels([.. Enumerable.Range(1, count).Select(i => Film(i))], [], Today)[0];
        for (var day = Today; day < Today + 30; day++)
        {
            var on = Cable.Day(all, day);
            IsWhole(on, day);
            if (count >= 40) Assert.Equal(on.Count, on.DistinctBy(a => a.Item).Count());
            if (count > 1) Assert.All(on.Zip(on.Skip(1)), p => Assert.NotSame(p.First.Item, p.Second.Item));
            if (count >= 40) Assert.All(on, a => Assert.True(a.Next - a.End < TimeSpan.FromMinutes(3), $"{a.Next - a.End}"));
        }
    }

    [Fact]
    public void The_order_of_the_library_changes_nothing()
    {
        var films = Enumerable.Range(1, 200).Select(i => Film(i)).ToList();
        var other = Enumerable.Range(1, 200).Reverse().Select(i => Film(i)).ToList();
        Assert.Equal(Line(Cable.Day(Cable.Channels(films, [], Today)[0], Today)), Line(Cable.Day(Cable.Channels(other, [], Today)[0], Today)));
    }

    [Fact]
    public void What_came_today_is_on_from_tomorrow()
    {
        var films = Enumerable.Range(1, 200).Select(i => Film(i)).ToList();
        var before = Line(Cable.Day(Cable.Channels(films, [], Today)[0], Today));
        var added = Film(500);
        added.AddedAt = new DateTimeOffset(Cable.StartOf(Today).AddHours(3)).ToUnixTimeSeconds();
        films.Add(added);
        Assert.Equal(before, Line(Cable.Day(Cable.Channels(films, [], Today)[0], Today)));
        Assert.Contains(added, Cable.Channels(films, [], Today + 1)[0].Titles);
    }

    [Fact]
    public void Each_day_has_other_films()
    {
        var all = Cable.Channels([.. Enumerable.Range(1, 300).Select(i => Film(i))], [], Today)[0];
        var (one, two) = (Cable.Day(all, Today).Select(a => a.Item), Cable.Day(all, Today + 1).Select(a => a.Item));
        Assert.True(one.Intersect(two).Count() <= 3);
    }

    [Fact]
    public void A_whole_series_goes_on_without_a_gap()
    {
        var channel = Cable.Channels([], [Show(1, 300)], Today).Single();
        Assert.Equal((301, "Show 01"), (channel.Number, channel.Name));
        foreach (var breaks in Enum.GetValues<CableBreaks>())
        {
            var on = Enumerable.Range(Today - 9, 12).SelectMany(d => Cable.Day(channel, d, s => Episodes(s), breaks)).DistinctBy(a => a.Start).ToList();
            Assert.All(on.Zip(on.Skip(1)), p => { Assert.Equal((Part(p.First) + 1) % 300, Part(p.Second)); Assert.Equal(p.First.Next, p.Second.Start); });
        }
    }
    private static int Part(Airing a) => int.Parse(a.Item.RatingKey.Split('-')[1]);

    [Fact]
    public void Series_take_turns_and_go_on_the_next_day()
    {
        var channel = Cable.Channels([], [Show(1, 500), Show(2, 600), Show(3, 700)], Today).Single(c => c.Id == "series/comedy");
        // Two weekdays of one season, so with the same series at the same times.
        var monday = Enumerable.Range(Today, 7).First(d => Cable.StartOf(d).ToLocalTime().DayOfWeek == DayOfWeek.Monday);
        var (one, two) = (Cable.Day(channel, monday, s => Episodes(s)), Cable.Day(channel, monday + 1, s => Episodes(s)));
        IsWhole(one, monday);
        IsWhole(two, monday + 1);
        Assert.Equal(3, one.Take(6).Select(a => a.Item.GrandparentTitle).Distinct().Count());
        foreach (var show in one.GroupBy(a => a.Item.GrandparentTitle))
        {
            var after = two.First(a => a.Item.GrandparentTitle == show.Key);
            Assert.InRange((Part(after) - Part(show.Last()) + 1000) % 100, 0, 3);
        }
    }

    private static PlexItem Named(string title, int year, string studio, string rated, params string[] genres) => new()
    {
        RatingKey = "n" + title, GuidUri = "plex://show/" + title, Type = "show", Title = title, Year = year, Studio = studio, ContentRating = rated, LeafCount = 60, AddedAt = Long, Genre = [.. genres.Select(g => new PlexTag { Tag = g })],
    };
    private static (List<PlexItem> Films, List<PlexItem> Shows) Library()
    {
        string[] genres = ["Action", "Comedy", "Drama", "Horror", "Western", "Science Fiction", "Family", "Thriller"];
        var films = Enumerable.Range(1, 400).Select(i => Film(i, genres[i % genres.Length])).ToList();
        for (var i = 0; i < films.Count; i++) (films[i].Year, films[i].ContentRating, films[i].AudienceRating) = (1945 + i * 7 % 80, i % 8 == 5 ? "G" : i % 3 == 0 ? "R" : "PG", i * 13 % 100 / 10.0);
        return (films,
        [
            Named("Rugrats", 1991, "Nickelodeon", "TV-Y", "Animation", "Children"), Named("Doug", 1991, "Nickelodeon", "TV-Y", "Animation"), Named("Hey Arnold!", 1996, "", "TV-Y7", "Animation"),
            Named("I Love Lucy", 1951, "CBS", "TV-G", "Comedy"), Named("The Dick Van Dyke Show", 1961, "CBS", "TV-G", "Comedy"),
            Named("Seinfeld", 1989, "NBC", "TV-PG", "Comedy"), Named("Friends", 1994, "NBC", "TV-14", "Comedy"), Named("ER", 1994, "NBC", "TV-14", "Drama"), Named("The X-Files", 1993, "FOX", "TV-14", "Science Fiction", "Drama"), Named("The Simpsons", 1989, "FOX", "TV-PG", "Animation", "Comedy"),
            Named("The Office (US)", 2005, "NBC", "TV-14", "Comedy"), Named("The Sopranos", 1999, "HBO", "TV-MA", "Crime", "Drama"), Named("Breaking Bad", 2008, "AMC", "TV-MA", "Crime", "Drama"),
            Named("Dallas", 1978, "CBS", "TV-PG", "Drama"), Named("Cheers", 1982, "NBC", "TV-PG", "Comedy"),
        ]);
    }
    private static IReadOnlyList<PlexItem> Lengths(PlexItem show) => Episodes(show, show.Genres.Contains("Drama") ? 44 : 22);

    [Fact]
    public void Each_provider_has_whole_days_with_every_kind_of_commercials()
    {
        var (films, shows) = Library();
        foreach (var provider in CableProvider.All)
        {
            var channels = Cable.Channels(films, shows, Today, provider.Id);
            Assert.True(channels.Count >= 6, $"{provider.Id} has {channels.Count}");
            Assert.Equal(channels.Count, channels.DistinctBy(c => c.Number).Count());
            Assert.Equal(channels.OrderBy(c => c.Number), channels);
            foreach (var channel in channels)
                foreach (var breaks in Enum.GetValues<CableBreaks>())
                    for (var day = Today; day < Today + 7; day++)
                    {
                        var on = Cable.Day(channel, day, Lengths, breaks);
                        Assert.True(on.Count > 5, $"{channel.Id} {day}");
                        if (!channel.InOrder) IsWhole(on, day);
                        Assert.All(on, a =>
                        {
                            Assert.True(a.Next - a.End < TimeSpan.FromMinutes(breaks == CableBreaks.Off ? 3 : 35), $"{channel.Id} {breaks} {a.Item.Title}: {a.Next - a.End}");
                            if (breaks == CableBreaks.Off || channel.Whole) Assert.Empty(a.Breaks);
                        });
                    }
        }
    }

    [Fact]
    public void Channels_seldom_begin_something_at_the_same_moment()
    {
        var (films, shows) = Library();
        foreach (var provider in CableProvider.All)
        {
            var channels = Cable.Channels(films, shows, Today, provider.Id);
            var begins = channels.Select(c => Cable.Day(c, Today, Lengths).Select(a => a.Start).Where(t => t > Cable.StartOf(Today).AddHours(3)).ToHashSet()).ToList();
            var all = begins.SelectMany(b => b).ToList();
            Assert.True(all.Distinct().Count() > all.Count * 0.85, $"{provider.Id}: {all.Distinct().Count()} of {all.Count}");
            // Like real TV many begin on the half hour, but never most channels at once.
            var real = channels.Select(c => Cable.Day(c, Today, Lengths, CableBreaks.Real).Select(a => a.Start).ToHashSet()).ToList();
            var most = Enumerable.Range(1, 23).SelectMany(h => new[] { h * 60, h * 60 + 30 }).Where(m => m is not (0 or 840)).Average(m => real.Count(b => b.Contains(Cable.StartOf(Today).AddMinutes(m))) / (double)real.Count);
            Assert.True(most < 0.5, $"{provider.Id}: {most:P0} begin at once");
        }
    }

    [Fact]
    public void Nickelodeon_of_the_90s_has_cartoons_by_day_and_old_sitcoms_at_night()
    {
        var (films, shows) = Library();
        var nick = Cable.Channels(films, shows, Today, "nineties").Single(c => c.Name == "Nickelodeon");
        Assert.Equal((CableCrowd.Kids, (1990, 1999)), (nick.Crowd, nick.Era!.Value));
        foreach (var a in Cable.Day(nick, Today, Lengths, CableBreaks.Real))
        {
            var hour = (a.Start - Cable.StartOf(Today)).TotalHours + 6;
            Assert.Contains(a.Item.GrandparentTitle, hour < 20.5 ? ["Rugrats", "Doug", "Hey Arnold!"] : new[] { "I Love Lucy", "The Dick Van Dyke Show" });
            Assert.Equal(0, (a.Start - Cable.StartOf(Today)).TotalMinutes % 30);
        }
        Assert.DoesNotContain(Cable.Channels(films, shows, Today, "nineties").SelectMany(c => c.Titles), t => t.Year > 1999);
        Assert.Contains(Cable.Channels(films, shows, Today, "satellite").Single(c => c.Name == "NBC").Titles, t => t.Title.StartsWith("The Office"));
    }

    [Fact]
    public void A_break_holds_the_programme()
    {
        var film = Film(1);
        film.Duration = 60 * 60_000;
        var t = new DateTime(2026, 12, 24, 20, 0, 0, DateTimeKind.Utc);
        var on = new Airing(film, t, t.AddMinutes(75)) { Breaks = [new(20 * 60_000, 180_000), new(40 * 60_000, 180_000)] };
        Assert.Equal(t.AddMinutes(66), on.End);
        Assert.Equal(20 * 60_000, on.At(t.AddMinutes(22)));
        Assert.Equal(20 * 60_000, on.At(t.AddMinutes(23)));
        Assert.Equal(21 * 60_000, on.At(t.AddMinutes(24)));
        Assert.Equal(t.AddMinutes(23), on.Resumes(t.AddMinutes(20)));
        Assert.Equal(t.AddMinutes(23), on.Resumes(t.AddMinutes(23)));
        Assert.Equal(t.AddMinutes(19), on.Resumes(t.AddMinutes(19)));
        Assert.Equal(t.AddMinutes(46), on.Resumes(t.AddMinutes(44)));
        Assert.Equal(t, on.Resumes(t.AddMinutes(-5)));
        foreach (var m in new[] { 0, 5, 19, 25, 42, 50, 65 }) Assert.Equal(t.AddMinutes(m), on.When(on.At(t.AddMinutes(m))));
        var fitted = on.Fitted([0, 11 * 60_000, 18 * 60_000, 30 * 60_000, 44 * 60_000, 59 * 60_000]);
        Assert.Equal([18 * 60_000L, 44 * 60_000L], fitted.Breaks.Select(b => b.At));
        Assert.Equal(on.End, fitted.End);
    }

    [Fact]
    public void A_half_hour_has_its_commercials_like_real_TV()
    {
        var channel = Cable.Channels([], [Named("Seinfeld", 1989, "NBC", "TV-PG", "Comedy"), Named("Frasier", 1993, "NBC", "TV-PG", "Comedy")], Today, "nineties").Single(c => c.Name == "NBC");
        var on = Cable.Day(channel, Today, s => Episodes(s), CableBreaks.Real)[3];
        Assert.Equal(TimeSpan.FromMinutes(30), on.Next - on.Start);
        Assert.Equal(2, on.Breaks.Count);
        Assert.InRange((on.Next - on.End).TotalMinutes, 2, 4);
    }

    [Fact]
    public void Channels_need_enough_titles_and_keep_their_numbers()
    {
        List<PlexItem> films = [.. Enumerable.Range(1, 5).Select(i => Film(i, "Western")), .. Enumerable.Range(20, 4).Select(i => Film(i, "Horror"))];
        var channels = Cable.Channels(films, [], Today);
        Assert.Equal(["films/all", "films/western"], channels.Where(c => c.Group == CableGroup.Films).Select(c => c.Id));
        Assert.Equal(117, channels.Single(c => c.Id == "films/western").Number);
        Assert.Equal(channels.OrderBy(c => c.Number).Select(c => c.Id), channels.Select(c => c.Id));
        Assert.Empty(Cable.Channels([], [], Today));
        // A large library asks for more, or it would have dozens of thin ones.
        films.AddRange(Enumerable.Range(100, 150).Select(i => Film(i, "Drama")));
        Assert.Equal(["films/all", "films/drama"], Cable.Channels(films, [], Today).Where(c => c.Group == CableGroup.Films).Select(c => c.Id));
    }

    [Fact]
    public void A_title_without_a_length_is_left_out()
    {
        var odd = Film(3);
        odd.Duration = 0;
        Assert.Empty(Cable.Channels([odd], [], Today));
        Assert.Empty(Cable.Day(new("show/x", 301, "X", CableGroup.Marathons, [Show(1, 9)]), Today, _ => []));
    }

    [Fact]
    public async Task Reads_a_server()
    {
        using var plex = new FakePlex(movies: 2500);
        using var http = new HttpClient();
        var guide = new CableGuide(new PlexServer(http, "client", plex.Url, "token"));
        var now = new DateTime(2026, 12, 24, 20, 0, 30, DateTimeKind.Utc);
        var channels = await guide.Channels(now);
        Assert.Contains(channels, c => c.Id == "films/comedy");
        foreach (var c in channels)
        {
            var on = await guide.On(c, now);
            Assert.True(on!.IsOn(now));
            var hours = await guide.Between(c, now, now.AddHours(20)); // Into the next day.
            Assert.True(hours[0].IsOn(now) && hours[^1].IsOn(now.AddHours(20).AddTicks(-1)));
        }
        Assert.DoesNotContain(plex.Requests, r => r.Contains("timeline") || r.Contains("scrobble"));
    }

    [Fact]
    public void A_title_with_an_impossible_length_is_left_out()
    {
        var (damaged, epic) = (Film(1), Film(2));
        (damaged.Duration, epic.Duration) = (887 * 60_000L, 263 * 60_000L);
        List<PlexItem> films = [damaged, epic, .. Enumerable.Range(3, 20).Select(i => Film(i))];
        foreach (var channel in Cable.Channels(films, [], Today))
        {
            Assert.DoesNotContain(damaged, channel.Titles);
            for (var day = Today; day < Today + 5; day++) Assert.DoesNotContain(Cable.Day(channel, day), a => a.Item == damaged);
        }
        Assert.Contains(epic, Cable.Channels(films, [], Today)[0].Titles);

        var show = Show(1, 12);
        var episodes = Episodes(show);
        episodes[3].Duration = 887 * 60_000L;
        var marathon = Cable.Channels([], [show], Today).Single(c => c.Group == CableGroup.Marathons);
        for (var day = Today; day < Today + 5; day++) Assert.DoesNotContain(Cable.Day(marathon, day, _ => episodes), a => a.Item == episodes[3]);
    }

    /// <summary>A server with a library of films, where one video has no match, and one of home movies.</summary>
    private sealed class Mixed : HttpMessageHandler
    {
        public readonly List<string> Asked = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            lock (Asked) Asked.Add(path);
            var json = path switch
            {
                "/library/sections" => """{"Directory":[{"key":"1","type":"movie","title":"Films","agent":"tv.plex.agents.movie"},{"key":"2","type":"movie","title":"Home movies","agent":"tv.plex.agents.none"},{"key":"3","type":"show","title":"TV","agent":"tv.plex.agents.series"},{"key":"4","type":"movie","title":"Unknown"}]}""",
                "/library/sections/1/all" => """{"totalSize":2,"Metadata":[{"ratingKey":"1","type":"movie","title":"A film","lastViewedAt":5,"guid":"plex://movie/1","duration":6000000},{"ratingKey":"2","type":"movie","title":"Birthday","lastViewedAt":9,"guid":"local://2","duration":600000}]}""",
                "/library/sections/3/all" => """{"totalSize":2,"Metadata":[{"ratingKey":"5","type":"show","title":"A series","lastViewedAt":4,"guid":"plex://show/5","leafCount":9},{"ratingKey":"6","type":"show","title":"Holidays","lastViewedAt":8,"guid":"local://6","leafCount":9}]}""",
                "/library/metadata/5/allLeaves" => """{"Metadata":[{"ratingKey":"51","type":"episode","title":"One","guid":"plex://episode/51"},{"ratingKey":"52","type":"episode","title":"Our garden","guid":"local://52"}]}""",
                _ => """{"totalSize":1,"Metadata":[{"ratingKey":"9","type":"movie","title":"Beach","lastViewedAt":7,"guid":"plex://movie/9","duration":600000}]}""",
            };
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent($$"""{"MediaContainer":{{json}}}""", System.Text.Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task Home_movies_are_never_on_a_channel()
    {
        var net = new Mixed();
        using var http = new HttpClient(net);
        var server = new PlexServer(http, "client", new("http://127.0.0.1:1"), "token");
        var (films, shows) = await server.GetWholeLibraryAsync();
        Assert.Equal(["A film"], films.Select(f => f.Title));
        Assert.Equal(["A series"], shows.Select(s => s.Title));
        Assert.Equal(2, (await server.GetWholeLibraryAsync(unmatched: true)).Films.Count); // Only for somebody who says its name, and still nothing of the libraries of home movies.
        Assert.Equal(["One"], (await server.GetEpisodesForCableAsync("5")).Select(e => e.Title));
        Assert.Equal(["A film", "A series"], (await server.GetLatelyWatchedAsync(9)).Select(i => i.Title).Order()); // What Discover suggests from.
        Assert.DoesNotContain("/library/sections/2/all", net.Asked);
        Assert.DoesNotContain("/library/sections/4/all", net.Asked);
    }
}
