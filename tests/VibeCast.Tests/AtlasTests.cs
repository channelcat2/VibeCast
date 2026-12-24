using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The map of titles that comes with VibeCast.</summary>
public class AtlasTests
{
    private static readonly Atlas Map = Atlas.Shipped;
    private static AtlasTitle Of(string name, int year, bool series = false) => Map.Titles[Map.OfName(name, year, series)];

    [Fact]
    public void Every_title_is_whole_and_has_a_place_of_its_own()
    {
        Assert.InRange(Map.Titles.Length, 10_000, ushort.MaxValue);
        Assert.Equal(Map.Titles.Length, Map.Places.Count(p => p >= 0));
        Assert.All(Map.Titles, t =>
        {
            Assert.Equal(t.Index, Map.At(t.Column, t.Row));
            Assert.Equal(24, t.PlexId.Length);
            Assert.NotEqual("", t.Name);
            Assert.InRange(t.Year, 1870, 2120);
            Assert.InRange(t.Fame, 0, 1);
            Assert.InRange(t.Light, -1, 1);
            Assert.InRange(t.Tense, -1, 1);
            Assert.True(t.Main == 255 || t.Main < Map.Genres.Length);
            Assert.Equal(Atlas.Likes, t.Like.Distinct().Count());
            Assert.DoesNotContain(t.Index, t.Like);
            Assert.All(t.Like, l => Assert.InRange(l, 0, Map.Titles.Length - 1));
            Assert.All(t.Makers.Concat(t.Cast), p => Assert.InRange(p, 0, Map.People.Length - 1));
            Assert.All(t.About, a => Assert.InRange(a, 0, Map.Subjects.Length - 1));
        });
    }

    [Fact]
    public void Regions_have_names_and_lie_on_the_map()
    {
        Assert.Contains(Map.Regions, r => r.Large);
        Assert.Contains(Map.Regions, r => !r.Large);
        Assert.All(Map.Regions, r =>
        {
            Assert.NotEqual("", r.Name);
            Assert.InRange(r.X, 0, Map.Columns);
            Assert.InRange(r.Y, 0, Map.Rows);
        });
    }

    [Fact]
    public void A_title_is_found_by_its_name_and_numbers()
    {
        var heat = Of("Heat", 1995);
        Assert.Equal(1995, heat.Year);
        Assert.Equal(heat.Index, Map.OfPlex(heat.PlexId));
        Assert.Equal(heat.Index, Map.OfTmdb(false, 949));
        Assert.Equal(heat.Index, Map.OfName("HEAT!", 1996, null)); // Another country, another year.
        Assert.Equal(Of("Amélie", 2001).Index, Map.OfName("amelie", 2001, false));
        Assert.Equal(-1, Map.OfName("Heat", 1995, true));
        Assert.Equal(-1, Map.OfName("There is no film of this name", null, null));
        Assert.Equal(-1, Map.OfPlex(null));
    }

    [Fact]
    public void What_is_alike_has_something_in_common()
    {
        var spirited = Of("Spirited Away", 2001);
        Assert.Contains(spirited.Like, l => Map.Common(spirited, Map.Titles[l]) == "Also by Hayao Miyazaki");
        Assert.True(Of("The Shining", 1980).Light < Of("Paddington", 2014).Light);
    }

    [Fact]
    public void Outside_the_map_is_nothing()
    {
        Assert.Equal(-1, Map.At(-1, 0));
        Assert.Equal(-1, Map.At(0, Map.Rows));
        Assert.Equal(-1, Map.At(Map.Columns, 0));
    }
}

/// <summary>Finding a title in Discover by what was typed or spoken.</summary>
public class AtlasSearchTests
{
    private static readonly Atlas Map = Atlas.Shipped;
    private static readonly AtlasSearch Search = new(Map);
    private static string First(string words) => Search.Find(words) is [var i, ..] ? $"{Map.Titles[i].Name} {Map.Titles[i].Year}" : "nothing";

    [Theory]
    [InlineData("the matrix", "The Matrix 1999")]
    [InlineData("matrix", "The Matrix 1999")]
    [InlineData("matr", "The Matrix 1999")]
    [InlineData("amelie", "Amélie 2001")]
    [InlineData("Fast and Furious", null)]
    [InlineData("godfather part 2", "The Godfather Part II 1974")]
    [InlineData("rings fellowship", "The Lord of the Rings: The Fellowship of the Ring 2001")]
    [InlineData("dune 1984", "Dune 1984")]
    [InlineData("dune 2021", "Dune 2021")]
    [InlineData("spiderman", null)]
    [InlineData("breking bad", "Breaking Bad 2008")]
    [InlineData("intersteller", "Interstellar 2014")]
    [InlineData("1917", "1917 2019")]
    [InlineData("se7en", null)]
    public void Finds(string words, string? title)
    {
        if (title is null) Assert.NotEqual("nothing", First(words)); else Assert.Equal(title, First(words));
    }

    [Fact]
    public void Finds_nothing_where_there_is_nothing()
    {
        Assert.Empty(Search.Find(""));
        Assert.Empty(Search.Find(" - "));
        Assert.Empty(Search.Find("qwxzqwxz"));
        Assert.Equal(14, Search.Find("a").Count);
    }
}

/// <summary>Through the years in Discover.</summary>
public class PeriodsTests(Xunit.Abstractions.ITestOutputHelper told)
{
    private static readonly Atlas Map = Atlas.Shipped;

    [Fact]
    public void Every_kind_goes_forward_and_has_each_title_once()
    {
        foreach (var kind in new[] { Periods.Years(Map, 21, t => t.Fame), Periods.Decades(Map, 36, t => t.Fame), Periods.Eras(Map, 36, t => t.Fame) })
        {
            Assert.All(kind, k => Assert.All(k.Best, t => Assert.InRange(t.Year, k.Period.From, k.Period.To)));
            Assert.Equal(kind.Sum(k => k.Best.Count), kind.SelectMany(k => k.Best).DistinctBy(t => t.Index).Count());
        }
        Assert.Contains(Periods.Decades(Map, 36, t => t.Fame), d => d.Period is { Name: "1990s", Span: "1990–1999" } && d.Best.Any(t => t.Name == "Pulp Fiction"));
        var eras = Periods.Eras(Map, 36, t => t.Fame);
        foreach (var e in eras) told.WriteLine($"{e.Period.Name} {e.Period.Span} {e.Best.Count}: {string.Join(", ", e.Best.Take(12).Select(t => t.Name))}");
        Assert.Equal(13, eras.Count);
        Assert.All(eras, e => Assert.Equal(36, e.Best.Count));
        Assert.Contains(eras.First(e => e.Period.Name == "New Hollywood").Best, t => t.Name == "Taxi Driver");
        Assert.Contains(eras.First(e => e.Period.Name == "Silent film").Best, t => t.Name == "Metropolis");
    }
}
