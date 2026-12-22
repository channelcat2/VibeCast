using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class ResumingTests
{
    private static PlexItem Film(string key) => new() { RatingKey = key, Type = "movie" };
    private static PlexItem Episode(string key, string series) => new() { RatingKey = key, Type = "episode", GrandparentRatingKey = series };
    private static string Line(IEnumerable<PlexItem>? list) => list is null ? "none" : string.Join(" ", list.Select(i => i.RatingKey));

    [Fact]
    public void The_film_comes_first_at_its_new_place()
    {
        var after = Resuming.After([Film("a"), Film("b"), Film("c")], Film("b"), 90_000)!;
        Assert.Equal("b a c", Line(after));
        Assert.Equal(90_000, after[0].ViewOffset);
    }

    [Fact]
    public void An_episode_takes_the_place_of_the_one_before_it() =>
        Assert.Equal("e2 a f1", Line(Resuming.After([Film("a"), Episode("e1", "e"), Episode("f1", "f")], Episode("e2", "e"), 1)));

    [Fact]
    public void A_film_that_is_not_in_the_list_waits_for_the_server() =>
        Assert.Equal("none", Line(Resuming.After([Film("a"), Episode("e1", "e")], Film("b"), 1)));
}
