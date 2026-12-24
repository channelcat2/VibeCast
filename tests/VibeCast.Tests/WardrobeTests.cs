using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class WardrobeTests
{
    /// <summary>Servers that are already out take small letters, digits and ".:-", and no more than 40 of them.</summary>
    [Fact]
    public void Servers_take_every_combination()
    {
        Assert.Equal(Wardrobe.All.Count, Wardrobe.All.DistinctBy(g => g.Id).Count());
        Assert.All(Wardrobe.All, g => Assert.Matches("^[a-z]{2,9}$", g.Id));
        Assert.All(Wardrobe.All, g => Assert.NotEmpty(g.Name));
        string Longest(WearOn on) => Wardrobe.For(on).MaxBy(g => g.Id.Length)!.Id;
        const string character = "controller"; // Longer than any there is.
        var most = Wardrobe.Dress(character, $"{Longest(WearOn.Head)}.{Longest(WearOn.Body)}.{Longest(WearOn.Face)}");
        Assert.Equal(3, most.Split('.').Length);
        Assert.True(most.Length <= 40, most);
    }

    [Theory]
    [InlineData("fox", "")]
    [InlineData(null, "")]
    [InlineData("fox:", "")]
    [InlineData("fox:wizard.robe.stache", "wizard.robe.stache")]
    [InlineData("fox:stache.robe.wizard", "wizard.robe.stache")] // Always in one order, so that the same clothes are the same text.
    [InlineData("fox:wizard.jetpack.stache", "wizard.stache")] // Something of a later version.
    [InlineData("fox:wizard.king", "wizard")]
    public void Clothes_are_read(string? avatar, string clothes) => Assert.Equal(clothes, Wardrobe.Clothes(avatar));

    [Fact]
    public void Things_are_put_on_and_taken_off()
    {
        Assert.Equal("fox:king", Wardrobe.With("fox", WearOn.Head, "king"));
        Assert.Equal("fox:king.bee", Wardrobe.With("fox:king", WearOn.Body, "bee"));
        Assert.Equal("fox:cake.bee", Wardrobe.With("fox:king.bee", WearOn.Head, "cake"));
        Assert.Equal("fox:bee", Wardrobe.With("fox:cake.bee", WearOn.Head, null));
        Assert.Equal("fox", Wardrobe.With("fox:bee", WearOn.Body, null));
        Assert.Equal("frog:cake.bee", Wardrobe.Dress("frog", "cake.bee"));
    }

    [Fact]
    public void A_surprise_is_always_a_new_hat_and_outfit()
    {
        var random = new Random(4);
        for (var (i, now) = (0, "fox"); i < 300; i++)
        {
            var next = Wardrobe.Surprise(now, random);
            Assert.StartsWith("fox:", next);
            Assert.NotNull(Wardrobe.On(next, WearOn.Head));
            Assert.NotNull(Wardrobe.On(next, WearOn.Body));
            Assert.NotEqual(Wardrobe.On(now, WearOn.Head), Wardrobe.On(next, WearOn.Head));
            Assert.NotEqual(Wardrobe.On(now, WearOn.Body), Wardrobe.On(next, WearOn.Body));
            now = next;
        }
    }
}
