using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class HomeOrderTests
{
    private static string Line(IEnumerable<string>? ids) => ids is null ? "none" : string.Join(" ", ids);
    private static string Sort(string now, string saved, bool newAtEnd) => Line(HomeOrder.Sort(Split(now), i => i, Split(saved), newAtEnd));
    private static string Move(string all, string seen, string id, int by) => Line(HomeOrder.Move(Split(all), Split(seen), id, by));
    private static string[] Split(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void Nothing_saved_is_the_usual_order() => Assert.Equal("a b c", Sort("a b c", "", true));

    [Fact]
    public void A_new_app_comes_last() => Assert.Equal("c a b new", Sort("a new b c", "c a b", true));

    [Fact]
    public void A_new_row_comes_after_the_one_it_follows_by_default()
    {
        Assert.Equal("c a new b", Sort("a new b c", "c a b", false));
        Assert.Equal("new c a b", Sort("new a b c", "c a b", false));
    }

    [Fact]
    public void What_was_away_comes_back_to_its_place()
    {
        Assert.Equal("c a", Sort("a c", "c gone a", true));
        Assert.Equal("c gone a", Sort("a c gone", "c gone a", true));
    }

    [Fact]
    public void Moves_one_step_and_stops_at_the_ends()
    {
        Assert.Equal("b a c", Move("a b c", "a b c", "a", 1));
        Assert.Equal("a c b", Move("a b c", "a b c", "c", -1));
        Assert.Equal("none", Move("a b c", "a b c", "a", -1));
        Assert.Equal("none", Move("a b c", "a b c", "c", 1));
        Assert.Equal("none", Move("a b c", "a b c", "other", 1));
    }

    [Fact]
    public void Steps_over_what_is_hidden_or_away()
    {
        Assert.Equal("h b a c", Move("a h b c", "a b c", "a", 1));
        Assert.Equal("a h c b", Move("a h b c", "a b c", "c", -1));
    }
}
