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
