using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class PrizeStoryTests
{
    /// <summary>"90% terrible videos and 10% critically acclaimed shorts", as Michael asked for it.</summary>
    private static readonly PrizeGroup[] Wish = [new("Terrible videos", 0.9f, Rarity.Common, Rarity.Uncommon), new("Acclaimed shorts", 0.1f, Rarity.Epic, Rarity.Legendary)];
    private static List<(int, float)> Finds(params int[] many) => [.. many.SelectMany((n, g) => Enumerable.Range(0, n).Select(i => (g, 1 - i / (float)n)))];

    [Theory]
    [InlineData(26, 9)]
    [InlineData(8, 25)] // However many were found of each.
    [InlineData(30, 1)]
    public void TheShortsAreTheGreatCards(int terrible, int shorts)
    {
        var rare = PrizeStory.Rate(Wish, Finds(terrible, shorts));
        Assert.All(rare.Take(terrible), r => Assert.InRange(r, Rarity.Common, Rarity.Rare));
        Assert.All(rare.Skip(terrible), r => Assert.InRange(r, Rarity.Epic, Rarity.Legendary));
        Assert.Equal(Rarity.Legendary, rare[terrible]);
        Assert.Equal(Rarity.Rare, rare[0]); // The best of the terrible ones is still something.
        Assert.Equal(Rarity.Common, rare[terrible - 1]);
    }

    [Fact]
    public void SharesHoldOverManyPacksAndOneIsNeverTwice()
    {
        var finds = Finds(26, 9);
        var (rare, chance) = (PrizeStory.Rate(Wish, finds), new Random(5));
        var dealer = new PackDealer([.. finds.Select(f => f.Item1)], [0.9f, 0.1f], chance);
        var (shorts, legends) = (0, 0);
        for (var n = 0; n < 1000; n++)
        {
            var pack = dealer.Open(rare, chance);
            Assert.Equal(5, pack.Distinct().Count());
            Assert.InRange(pack.Count(i => i >= 26), 0, 1);
            Assert.True(rare[pack[4]] >= Rarity.Rare); // As every pack promises.
            Assert.Equal(pack.OrderBy(i => rare[i]).Select(i => rare[i]), pack.Select(i => rare[i]));
            shorts += pack.Count(i => i >= 26);
            legends += pack.Count(i => rare[i] == Rarity.Legendary);
        }
        Assert.InRange(shorts, 495, 505);
        Assert.InRange(legends, 60, 250);
    }

    [Fact]
    public void InOneGroupTheMostGloriousIsLegendary()
    {
        var rare = PrizeStory.Rate([new("Terrible videos", 1, Rarity.Common, Rarity.Uncommon)], Finds(30));
        Assert.Equal(Rarity.Legendary, rare[0]);
        Assert.InRange(rare.Count(r => r == Rarity.Legendary), 1, 2);
        Assert.InRange(rare.Count(r => r == Rarity.Common), 9, 12);
    }

    [Fact]
    public void HalfAPackIsNotAllGreat()
    {
        var finds = Finds(20, 20);
        var rare = PrizeStory.Rate([new("a", 0.5f, Rarity.Common, Rarity.Uncommon), new("b", 0.5f, Rarity.Epic, Rarity.Legendary)], finds);
        Assert.InRange(rare.Count(r => r >= Rarity.Epic), 5, 8);
        var chance = new Random(2);
        var dealer = new PackDealer([.. finds.Select(f => f.Item1)], [0.5f, 0.5f], chance);
        for (var n = 0; n < 200; n++) Assert.InRange(dealer.Open(rare, chance).Count(i => rare[i] >= Rarity.Epic), 0, 1);
    }

    [Fact]
    public void AGroupOfWhichNothingWasFoundTakesNoPart()
    {
        var finds = Finds(12, 0);
        Assert.Equal([1, 0], PrizeStory.Shares(Wish, finds.Select(f => f.Item1)));
        Assert.Contains(Rarity.Legendary, PrizeStory.Rate(Wish, finds));
        Assert.Empty(PrizeStory.Rate(Wish, []));
    }

    [Fact]
    public void AGameHasSomeOfEach()
    {
        var finds = Finds(26, 9);
        var rare = PrizeStory.Rate(Wish, finds);
        var dealer = new PackDealer([.. finds.Select(f => f.Item1)], [0.9f, 0.1f], new(1));
        var some = dealer.Some(rare, 12, new(1));
        Assert.Equal(12, some.Distinct().Count());
        Assert.InRange(some.Count(i => i >= 26), 1, 2);
        Assert.Equal(35, dealer.Some(rare, 60, new(1)).Count);
    }

    [Fact]
    public void SmallSelectionsDeal()
    {
        var finds = Finds(2, 1);
        var dealer = new PackDealer([.. finds.Select(f => f.Item1)], [0.9f, 0.1f], new(1));
        for (var n = 0; n < 20; n++) Assert.Equal(3, dealer.Open(PrizeStory.Rate(Wish, finds), new(n), new HashSet<int> { 0, 1, 2 }).Distinct().Count());
    }
}
