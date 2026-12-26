using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Where the prizes of Play for it come from, and what makes them rare.</summary>
public class FairSourceTests
{
    private static readonly string[] There = ["plex", "youtube", "netflix", "max", "retro"];
    private static readonly Atlas Map = Atlas.Shipped;
    private static PrizeWish Read(string said) => PrizeWish.Read(said, Map, _ => -1);

    [Fact]
    public void A_group_stands_alone_and_services_add_up()
    {
        Assert.Equal(["netflix"], PrizeSources.Toggle(["video"], "netflix"));
        Assert.Equal(["netflix", "retro"], PrizeSources.Toggle(["netflix"], "retro"));
        Assert.Equal(["retro"], PrizeSources.Toggle(["netflix", "retro"], "netflix"));
        Assert.Equal(["video"], PrizeSources.Toggle(["netflix"], "netflix"));
        Assert.Equal(["games"], PrizeSources.Toggle(["netflix", "youtube"], "games"));
    }

    [Fact]
    public void What_is_gone_does_no_harm()
    {
        Assert.Equal(["video"], PrizeSources.Of(null, There));
        Assert.Equal(["netflix"], PrizeSources.Of(["netflix", "hulu", "steam"], There));
        Assert.Equal(["video"], PrizeSources.Of(["steam"], There));
        Assert.Equal(["video"], PrizeSources.Of(["games"], ["plex", "youtube"]));
        Assert.Equal(["everything"], PrizeSources.Of(["netflix", "everything"], There));
    }

    [Fact]
    public void Each_choice_gives_its_kinds()
    {
        Assert.True(PrizeSources.Gives(["everything"], PrizeKind.Game) && PrizeSources.Gives(["everything"], PrizeKind.Video) && PrizeSources.Gives(["everything"], PrizeKind.Film));
        Assert.False(PrizeSources.Gives(["video"], PrizeKind.Game));
        Assert.False(PrizeSources.Gives(["games"], PrizeKind.Film) || PrizeSources.Gives(["games"], PrizeKind.Video));
        Assert.True(PrizeSources.Gives(["retro"], PrizeKind.Game) && !PrizeSources.Gives(["retro"], PrizeKind.Film));
        Assert.True(PrizeSources.Gives(["netflix"], PrizeKind.Film) && !PrizeSources.Gives(["netflix"], PrizeKind.Video) && !PrizeSources.Gives(["netflix"], PrizeKind.Game));
        Assert.True(PrizeSources.Gives(["youtube"], PrizeKind.Video) && !PrizeSources.Gives(["youtube"], PrizeKind.Film));
        Assert.Equal("A and B", PrizeSources.Says(["a", "b"], s => s.ToUpperInvariant()));
        Assert.Equal(["cmy", "hrr"], PrizeSources.Genres(new("x") { Genres = ["Comedy", "Horror"] }));
        Assert.Empty(PrizeSources.Genres(new("x") { Genres = ["Comedy", "Heist"] }));
    }

    [Theory]
    [InlineData("a pack of retro games", "", null, null, false), InlineData("snes games", "snes", null, null, false), InlineData("games from the nineties", "", 1990, 1999, false)]
    [InlineData("games we have never played", "", null, null, true), InlineData("give me some mario games", "mario", null, null, false)]
    public void Games_can_be_asked_for(string said, string words, int? from, int? to, bool fresh)
    {
        var w = Read(said);
        Assert.Equal((PrizeKind.Game, words, from, to, fresh), (w.Kind, w.Words, w.FromYear, w.ToYear, w.New));
    }

    [Theory, InlineData("the hunger games"), InlineData("movies about games"), InlineData("funny videos about video games")]
    public void Other_things_with_games_are_no_games(string said) => Assert.NotEqual(PrizeKind.Game, Read(said).Kind);

    [Fact]
    public void A_pack_made_from_words_keeps_its_name_and_look()
    {
        var pack = PackKind.Of(Read("old YouTube Poop videos"));
        Assert.Equal((pack.Id, pack.One, pack.Pattern), (PackKind.Of(Read("old YouTube Poop videos")).Id, PackKind.Of(Read("old YouTube Poop videos")).One, PackKind.Of(Read("old YouTube Poop videos")).Pattern));
        Assert.Contains("old YouTube Poop videos", pack.About);
        Assert.NotEqual(pack.Id, PackKind.Of(Read("racing games")).Id);
        Assert.Equal("Poop classics", PackKind.Of(Read("old YouTube Poop videos"), "Poop classics").Name);
        Assert.DoesNotContain(PackKind.All, k => k.Id == pack.Id);
    }

    [Fact]
    public void Only_what_is_on_a_service_is_chosen()
    {
        var pool = new PrizePool(Map, new Taste(Map));
        var on = Enumerable.Range(0, Map.Titles.Length).Where(i => i % 3 == 0).ToHashSet();
        var found = pool.Fill(new("Comedy") { Genres = ["Comedy"] }, 30, 1, on);
        Assert.Equal(30, found.Count);
        Assert.All(found, i => Assert.Contains(i, on));
        Assert.Empty(pool.Fill(new("Games") { Kind = PrizeKind.Game }, 30, 1));
    }

    [Fact]
    public void Each_rule_puts_something_else_on_top_and_says_why()
    {
        var pool = new PrizePool(Map, new Taste(Map));
        var some = pool.Fill(new("Films") { Kind = PrizeKind.Film }, 40, 3);
        int Top(PrizeRule r) => some.MaxBy(i => pool.Worth(i, r));
        Assert.Equal(some.Max(i => Map.Titles[i].Awards), Map.Titles[Top(PrizeRule.Awards)].Awards);
        Assert.Equal(some.Max(i => Map.Titles[i].Year), Map.Titles[Top(PrizeRule.Newest)].Year);
        Assert.Equal(some.Max(i => Map.Titles[i].Fame), Map.Titles[Top(PrizeRule.Famous)].Fame);
        Assert.Contains($"{Map.Titles[Top(PrizeRule.Newest)].Year}", pool.Why(Top(PrizeRule.Newest), PrizeRule.Newest));
        foreach (var (rule, _, _) in PrizeRules.All) Assert.All(some, i => Assert.True(pool.Why(i, rule).Length > 3));
    }

    [Fact]
    public void Luck_changes_what_comes_out()
    {
        Assert.Equal(1, PrizeOdds.Chance(PrizeLuck.High, Rarity.Epic) > PrizeOdds.Chance(PrizeLuck.Normal, Rarity.Epic) && PrizeOdds.Chance(PrizeLuck.Normal, Rarity.Epic) > PrizeOdds.Chance(PrizeLuck.Low, Rarity.Epic) ? 1 : 0);
        var all = PrizeOdds.Rate([.. Enumerable.Range(0, 40).Select(i => i / 40f)]);
        foreach (var (luck, _) in PrizeRules.Lucks)
        {
            var chance = new Random(4);
            const int packs = 6000;
            var with = Enumerable.Range(0, packs).Count(_ => PrizeOdds.Open(all, chance, null, luck).Any(i => all[i] == Rarity.Legendary));
            // What is shown to people is what happens.
            Assert.InRange(with / (float)packs, PrizeOdds.Chance(luck, Rarity.Legendary) - 0.025f, PrizeOdds.Chance(luck, Rarity.Legendary) + 0.025f);
        }
        Assert.Equal("In every pack", PrizeRules.Odds(PrizeLuck.Normal, Rarity.Common));
        Assert.Equal(PrizeRule.Best, PrizeRules.Rule("nonsense"));
        Assert.Equal(PrizeLuck.High, PrizeRules.Luck("High"));
    }
}
