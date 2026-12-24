using System.Numerics;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class StoreTests
{
    private static readonly string[] Some = ["Action", "Comedy", "Drama", "Horror", "Science Fiction", "Family", "Romance", "Western", "Thriller", "Documentary"];
    private static PlexItem Film(int i, params string[] genres) => new() { RatingKey = i.ToString(), GuidUri = $"plex://movie/{i}", Type = "movie", Title = $"Film {i:0000}", OriginallyAvailableAt = $"{1960 + i % 60}-05-{1 + i % 28:00}", Genre = [.. genres.Select(g => new PlexTag { Tag = g })] };
    internal static StorePlan Store(int films, int series, int picks = 60, int going = 12)
    {
        var chance = new Random(films * 7 + series);
        var all = Enumerable.Range(0, films).Select(i => Film(i, Some[(int)(chance.NextDouble() * chance.NextDouble() * Some.Length)], "Drama")).ToList();
        var shows = Enumerable.Range(0, series).Select(i => { var f = Film(100_000 + i, Some[i % 4]); f.Type = "show"; return f; }).ToList();
        return new(StoreStock.Sort(all, shows, all.Take(picks), all.Skip(5).Take(going)));
    }

    public static TheoryData<int, int, int, int> Sizes => new() { { 1, 0, 0, 0 }, { 0, 3, 0, 1 }, { 30, 5, 10, 2 }, { 400, 60, 60, 12 }, { 2500, 300, 70, 35 }, { 9000, 1200, 70, 35 } };

    [Theory, MemberData(nameof(Sizes))]
    public void Everything_has_a_place_of_its_own(int films, int series, int picks, int going)
    {
        var plan = Store(films, series, picks, going);
        foreach (var (i, s) in plan.Sections.Index().Where(s => s.Item.Kind != StoreKind.New)) Assert.Equal(s.Titles.Count, plan.Places.Count(p => p.Section == i));
        Assert.Equal(plan.Places.Count, plan.Places.Select(p => (p.Face, p.Column, p.Level)).Distinct().Count());
        Assert.All(plan.Places, p =>
        {
            var at = plan.Middle(p);
            Assert.InRange(at.X, 0, plan.Wide);
            Assert.InRange(at.Z, 0, plan.Long);
        });
        for (var a = 0; a < plan.Faces.Count; a++)
            for (var b = a + 1; b < plan.Faces.Count; b++)
                Assert.False(plan.Faces[a].Start == plan.Faces[b].Start, $"sides {a} and {b} are in the same place");
    }

    [Fact]
    public void Right_goes_past_everything_and_left_comes_back()
    {
        var plan = Store(400, 60);
        var (at, seen) = (0, new HashSet<int> { 0 });
        while (plan.Step(at, 1, 0) is { } next) { Assert.True(seen.Add(next)); at = next; }
        Assert.Equal(plan.Faces.Count - 1 - plan.Faces.Reverse().TakeWhile((_, i) => plan.Places.All(p => p.Face != plan.Faces.Count - 1 - i)).Count(), plan.Places[at].Face);
        while (plan.Step(at, -1, 0) is { } next) at = next;
        Assert.Equal(0, plan.Places[at].Face);
        Assert.Equal(0, plan.Places[at].Column);
        Assert.Equal(1, plan.Places[plan.Step(0, 0, 1)!.Value].Level);
        Assert.Null(plan.Step(0, 0, -1));
    }

    [Theory, MemberData(nameof(Sizes))]
    public void Nobody_walks_through_a_shelf(int films, int series, int picks, int going)
    {
        var plan = Store(films, series, picks, going);
        // A place before each side, and the door.
        var stands = plan.Faces.SelectMany(f => new[] { 0, f.Columns / 2, f.Columns - 1 }.Select(c => f.At(c) + f.Out * StorePlan.Stand)).Append(plan.Door).ToList();
        foreach (var from in stands)
            foreach (var to in stands)
            {
                var at = from;
                var way = plan.Way(from, to);
                Assert.Equal(to, way[^1]);
                foreach (var next in way)
                {
                    for (var t = 0f; t <= 1; t += 0.05f)
                    {
                        var p = Vector3.Lerp(at, next, t);
                        Assert.False(Inside(plan, p), $"from {from} to {to} goes through a shelf at {p}, by {string.Join(" ", way)}");
                    }
                    at = next;
                }
            }
    }

    private static bool Inside(StorePlan plan, Vector3 p)
    {
        if (p.X < 0.2f || p.X > plan.Wide - 0.2f || p.Z < 0.2f || p.Z > plan.Long - 0.2f) return true;
        foreach (var f in plan.Faces)
        {
            var (along, deep) = (Vector3.Dot(p - f.Start, f.Along), -Vector3.Dot(p - f.Start, f.Out));
            if (along > 0 && along < f.Bays * StorePlan.BayWide && deep > -0.15f && deep < StorePlan.WallDeep) return true;
        }
        return false;
    }

    [Fact]
    public void A_title_stands_where_its_genre_says_most()
    {
        var films = Enumerable.Range(0, 20).Select(i => Film(i, "Drama", "Horror")).Concat(Enumerable.Range(20, 20).Select(i => Film(i, "Drama"))).Append(Film(99, "Western", "Drama")).Append(Film(98)).ToList();
        var all = StoreStock.Sort(films, [], [], []);
        Assert.Equal("New releases Horror Drama More films", string.Join(" ", all.Select(s => s.Name)));
        Assert.Contains(all.Single(s => s.Name == "Drama").Titles, t => t.Id == "99"); // One western needs no sign of its own.
        Assert.Equal("98", Assert.Single(all.Single(s => s.Name == "More films").Titles).Id);
    }

    [Fact]
    public void A_party_gets_the_same_store_without_what_the_host_is_watching()
    {
        var all = new List<StoreSection> { new("Continue watching", StoreKind.Going, [new("1", "One") { Key = "plex://movie/1" }]), new("Drama", StoreKind.Aisle, [new("2", "Two") { Key = "plex://show/2", About = "Ünïcode", Year = 1999, Series = true }]) };
        var share = StoreShare.Of("abc", all);
        var got = StoreShare.Unpack(share.Pack())!;
        Assert.Equal((share.Mark, "abc", "Drama"), (got.Mark, got.Server, Assert.Single(got.Sections).Name));
        Assert.Equal(all[1].Titles[0], got.Sections[0].Titles[0]);
        Assert.NotEqual(share.Mark, (share with { Server = "abd" }).Mark);
        Assert.Null(StoreShare.Unpack([1, 2, 3]));
        Assert.Null(StoreShare.Unpack(new StoreShare("abc", all).Pack())); // What somebody watches is never taken from others either.
        Assert.Equal([("12", true), ("7", false), null, null, null], [StoreShare.Read("12-l"), StoreShare.Read("7-s"), StoreShare.Read("-s"), StoreShare.Read("1x-s"), StoreShare.Read("12-x")]);
    }

    [Theory, InlineData(30, 5), InlineData(400, 60), InlineData(2500, 300)]
    public void The_others_stand_beside_their_boxes_and_never_walk_through_a_shelf(int films, int series)
    {
        var plan = Store(films, series);
        var chance = new Random(films);
        var at = Enumerable.Repeat(plan.Door, 6).ToArray();
        for (var round = 0; round < 60; round++)
        {
            // All of them before boxes of one side, as when somebody shows the others something.
            var together = plan.Places[chance.Next(plan.Places.Count)];
            var here = plan.Places.Where(p => p.Face == together.Face).ToList();
            var (mine, taken) = (plan.AlongOf(here[chance.Next(here.Count)]), new List<float>());
            var room = plan.Faces[together.Face].Bays * StorePlan.BayWide;
            for (var i = 0; i < at.Length; i++)
            {
                var spot = plan.SpotFor(here[chance.Next(here.Count)], plan.AlongOf(together.Face, at[i]), mine, taken);
                Assert.InRange(spot, 0, room);
                if (room > 7 && taken.Count < 3)
                {
                    Assert.True(Math.Abs(spot - mine) >= StorePlan.Clear - 0.001f, $"In the way at {spot}, before {mine}.");
                    Assert.All(taken, t => Assert.True(Math.Abs(t - spot) >= StorePlan.Elbows - 0.001f, "Two in one place."));
                }
                taken.Add(spot);
                var goal = plan.SpotAt(together.Face, spot);
                var from = at[i];
                foreach (var to in plan.Way(from, goal))
                {
                    Assert.False(plan.Hides(from, to), $"Through a shelf from {from} to {to}, on the way from {at[i]} to {goal}.");
                    Assert.InRange(to.X, 0, plan.Wide);
                    from = to;
                }
                at[i] = goal;
            }
        }
        Assert.True(plan.Hides(new(0.6f, 0, plan.IslandsFrom + 1), new(plan.Wide - 0.6f, 0, plan.IslandsFrom + 1)));
    }

    [Theory]
    [InlineData("plex://movie/5d776826880197001ec90a5c", true), InlineData("plex://show/5d9c081e", true), InlineData("com.plexapp.agents.imdb://tt0133093?lang=en", true), InlineData("com.plexapp.agents.thetvdb://81189?lang=en", true)]
    [InlineData("local://80002", false), InlineData("com.plexapp.agents.none://a1b2?lang=xn", false), InlineData("tv.plex.agents.none://a1", false), InlineData("com.plexapp.agents.localmedia://a1", false)]
    [InlineData("com.example.somebody://1", false), InlineData("plex", false), InlineData("", false), InlineData(null, false)]
    public void Only_published_titles_stand_in_the_store(string? key, bool there)
    {
        Assert.Equal(there, new StoreTitle("7", "Beach") { Key = key }.Known);
        // Wherever it would stand, and whatever kind it is.
        var one = Film(7, "Drama"); one.GuidUri = key;
        var show = Film(8, "Drama"); (show.GuidUri, show.Type) = (key, "show");
        Assert.Equal(there, StoreStock.Sort([one], [show], [one], [one]).Count > 0);
        // An older host still sends everything, and an own mistake must not send it either.
        var section = new StoreSection("New releases", StoreKind.New, [new("7", "Beach") { Key = key }, new("9", "One") { Key = "plex://movie/9" }]);
        var sent = StoreShare.Unpack(new StoreShare("abc", [section]).Pack())!;
        foreach (var share in new[] { sent, StoreShare.Of("abc", [section]) }) Assert.Equal(there ? ["7", "9"] : ["9"], share.Sections.SelectMany(s => s.Titles).Select(t => t.Id));
    }

    [Fact]
    public async Task Home_movies_of_a_real_looking_library_never_reach_the_party()
    {
        using var plex = new FakePlex(movies: 30) { HomeMovies = true };
        var server = new PlexServer(new HttpClient(), "client", plex.Url, "token");
        var libraries = await server.GetLibrariesAsync();
        Assert.Equal(["Family videos"], libraries.Where(l => !KnownTitles.Has(l)).Select(l => l.Title));
        // All that is on the server, as if the library of home movies had not been known as one.
        var all = (await Task.WhenAll(libraries.Select(l => server.GetLibraryPageAsync(l, 0, 400)))).SelectMany(p => p.Items).ToList();
        var going = (await server.GetHomeAsync()).Where(h => h.IsResume).SelectMany(h => h.Metadata!).ToList();
        static bool Home(string name) => name.StartsWith("Home movie");
        Assert.Equal(3, all.Count(i => Home(i.Title)));
        Assert.Single(going, i => Home(i.Title));
        Assert.Contains(await server.GetRecommendedAsync(60, 1), i => Home(i.Title)); // So they would have been staff picks too.
        var stock = StoreStock.Sort([.. all.Where(i => i.Type == "movie")], [.. all.Where(i => i.Type == "show")], await server.GetRecommendedAsync(60, 1), going);
        Assert.True(stock.SelectMany(s => s.Titles).Count() > 30);
        Assert.DoesNotContain(stock.SelectMany(s => s.Titles), t => Home(t.Name));
        Assert.DoesNotContain(StoreShare.Unpack(StoreShare.Of("abc", stock).Pack())!.Sections.SelectMany(s => s.Titles), t => Home(t.Name));
    }
}
