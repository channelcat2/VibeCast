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
        Assert.Equal(Cable.StartOf(number), day[0].Start);
        Assert.Equal(Cable.StartOf(number + 1), day[^1].Next);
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
    public void A_marathon_goes_on_the_next_day()
    {
        var show = Show(1, 300);
        var channel = Cable.Channels([], [show], Today).Single();
        Assert.Equal((301, "Show 01"), (channel.Number, channel.Name));
        var (one, two) = (Cable.Day(channel, Today, s => Episodes(s)), Cable.Day(channel, Today + 1, s => Episodes(s)));
        IsWhole(one, Today);
        int At(Airing a) => int.Parse(a.Item.RatingKey.Split('-')[1]);
        Assert.All(one.Zip(one.Skip(1)), p => Assert.Equal((At(p.First) + 1) % 300, At(p.Second)));
        Assert.InRange((At(two[0]) - At(one[^1]) + 300) % 300, 0, 2);
    }

    [Fact]
    public void Series_take_turns_in_pairs()
    {
        var channel = Cable.Channels([], [Show(1, 50), Show(2, 60), Show(3, 70)], Today).Single(c => c.Id == "series/comedy");
        var on = Cable.Day(channel, Today, s => Episodes(s));
        IsWhole(on, Today);
        var names = on.Take(8).Select(a => a.Item.GrandparentTitle).ToList();
        Assert.Equal(names[0], names[1]);
        Assert.Equal(3, names.Take(6).Distinct().Count());
        Assert.Equal(names[0], names[6]);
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
        Assert.Equal(["One"], (await server.GetEpisodesForCableAsync("5")).Select(e => e.Title));
        Assert.Equal(["A film", "A series"], (await server.GetLatelyWatchedAsync(9)).Select(i => i.Title).Order()); // What Discover suggests from.
        Assert.DoesNotContain("/library/sections/2/all", net.Asked);
        Assert.DoesNotContain("/library/sections/4/all", net.Asked);
    }
}
