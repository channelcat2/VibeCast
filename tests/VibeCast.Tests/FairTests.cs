using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What goes into the packs and games of Discover, and what comes out.</summary>
public class FairTests(Xunit.Abstractions.ITestOutputHelper told)
{
    private static readonly Atlas Map = Atlas.Shipped;

    [Fact]
    public void Every_sound_can_be_heard_and_none_is_too_loud()
    {
        foreach (var (name, (loud, make)) in ToySounds.Fair)
        {
            var wave = make();
            Assert.True(wave.Length > 200 && wave.All(float.IsFinite), name);
            var most = wave.Max(Math.Abs) * loud;
            Assert.True(most is > 0.02f and < 0.9f, $"{name} {most}");
        }
    }
    private static readonly PrizePool Pool = new(Map, new Taste(Map));
    private static readonly AtlasSearch Names = new(Map);
    private static PrizeWish Read(string s) => PrizeWish.Read(s, Map, n => Names.Find(n, 1) is [var i, ..] ? i : -1);
    private static bool Is(int title, string genre) => (Map.Titles[title].Genres & 1ul << Map.Genre(genre)) != 0;

    private void Tell(string of, IEnumerable<int> titles) => told.WriteLine($"{of}: {string.Join(", ", titles.Select(i => $"{Map.Titles[i].Name} ({Map.Titles[i].Year})"))}");

    [Theory]
    [InlineData("Can you make a pack of funny cat videos", "funny cat videos")]
    [InlineData("Make me a card pack with YouTube Poop videos", "YouTube Poop videos")]
    [InlineData("create a ticket for street food clips", "street food clips")]
    public void What_is_said_about_the_ticket_is_not_searched_for(string said, string words) => Assert.Equal(words, Read(said).Words);

    [Theory]
    [InlineData("shows with Tom Hanks from the twenties under one hour")]
    [InlineData("retro games that my grandmother would have loved to play on a rainy afternoon in 1987")]
    [InlineData("videos of that really funny thing where somebody builds a boat out of ice")]
    [InlineData("purple submarine nonsense")]
    public void When_nothing_fits_there_is_something_nearer_and_at_last_everything(string said)
    {
        var looser = Read(said).Looser().ToList();
        Assert.Equal(PrizeWish.Mix, looser[^1].Wish.Id);
        Assert.All(looser, l => { Assert.EndsWith(".", l.Says); Assert.Empty(l.Wish.Asked); Assert.NotEqual(Read(said).Words, l.Wish.Words.Length > 0 ? l.Wish.Words : "-"); });
        if (Read(said).Kind != PrizeKind.Any) Assert.Equal(Read(said).Kind, looser[0].Wish.Kind);
    }

    [Fact]
    public void A_sentence_becomes_a_wish()
    {
        var scary = Read("Give me some scary movies from the eighties under two hours");
        Assert.Equal((PrizeKind.Film, 1980, 1989, 120), (scary.Kind, scary.FromYear, scary.ToYear, scary.MostMinutes));
        Assert.Contains("Horror", scary.Genres);
        Assert.Equal("Scary movies from the eighties under two hours", scary.Name);

        Assert.Equal((1990, 2009), (Read("90s and 2000s comedies").FromYear, Read("90s and 2000s comedies").ToYear));
        Assert.Equal((null, 1969), (Read("westerns before 1970").FromYear, Read("westerns before 1970").ToYear));
        Assert.Equal(["Horror"], Read("something funny but no horror").Without);
        Assert.DoesNotContain("Horror", Read("something funny but no horror").Genres);
        Assert.Equal(90, Read("a film under an hour and a half").MostMinutes);
        Assert.True(Read("something from my library").Mine);
        Assert.True(Read("shows we haven't seen").New);
        Assert.Equal(PrizeKind.Series, Read("shows we haven't seen").Kind);
        Assert.Equal("Heat", Map.Titles[Read("something like Heat").Like].Name);
        Assert.Contains("Hanks", Map.People[Read("Tom Hanks movies").Person]);
        Assert.False(Read("purple submarine nonsense").Clear);
    }

    [Theory, InlineData("funny cat videos", "funny cat videos"), InlineData("old YouTube Poop videos", "old YouTube Poop videos"), InlineData("play some lofi music on youtube", "lofi music"), InlineData("videos", "best videos of the week")]
    public void Videos_are_looked_for_by_their_words(string said, string words)
    {
        var wish = Read(said);
        Assert.Equal((PrizeKind.Video, words), (wish.Kind, wish.Words));
    }

    [Fact]
    public void Titles_fit_the_wish()
    {
        var wish = Read("scary movies from the eighties under two hours");
        var found = Pool.Fill(wish, 24, 0);
        Tell(wish.Name, found);
        Assert.Equal(24, found.Distinct().Count());
        Assert.All(found, i => { var t = Map.Titles[i]; Assert.True(!t.Series && t.Year is >= 1980 and <= 1989 && t.Minutes is > 0 and <= 120 && Is(i, "Horror")); });
        Assert.NotEqual(found, Pool.Fill(wish, 24, 1));

        var both = Pool.Fill(Read("scary comedies"), 12, 0);
        Tell("scary comedies", both);
        Assert.All(both, i => Assert.True(Is(i, "Horror") && Is(i, "Comedy")));

        var hanks = Read("Tom Hanks movies");
        Assert.All(Pool.Fill(hanks, 20, 3), i => Assert.True(Map.Titles[i].Cast.Contains(hanks.Person) || Map.Titles[i].Makers.Contains(hanks.Person)));

        var like = Pool.Fill(Read("something like Heat"), 24, 0);
        Tell("like Heat", like);
        Assert.True(like.Count >= 16);

        var mine = Enumerable.Range(0, 400).Select(i => i * 7).ToHashSet();
        Assert.All(Pool.Fill(new("Mine") { Mine = true }, 24, 0, mine), i => Assert.Contains(i, mine));
    }

    [Fact]
    public void Every_pack_can_be_filled()
    {
        foreach (var kind in PackKind.All.Where(k => k.Wish.Kind is not (PrizeKind.Video or PrizeKind.Game)))
        {
            var found = Pool.Fill(kind.Wish, 40, 2);
            Tell(kind.Name, found.Take(12));
            Assert.True(found.Count == 40, $"{kind.Name} has {found.Count}");
        }
        Assert.Equal(PackKind.All.Count, PackKind.All.Select(k => k.Id).Distinct().Count());
    }

    [Fact]
    public void The_best_are_the_rarest()
    {
        var titles = Pool.Fill(new("Films") { Kind = PrizeKind.Film }, 40, 0);
        var rated = Pool.Rate(titles);
        foreach (var g in rated.GroupBy(r => r.Value).OrderBy(g => g.Key)) Tell(g.Key.ToString(), g.Select(r => r.Key));
        Assert.Equal(5, rated.Values.Distinct().Count());
        Assert.True(rated.Where(r => r.Value == Rarity.Legendary).Min(r => Pool.Worth(r.Key)) >= rated.Where(r => r.Value == Rarity.Epic).Max(r => Pool.Worth(r.Key)));
        Assert.Equal([Rarity.Legendary], PrizeOdds.Rate([0.1f]));
        Assert.Empty(PrizeOdds.Rate([]));
    }

    [Fact]
    public void Packs_end_with_something_good()
    {
        var rarity = PrizeOdds.Rate([.. Enumerable.Range(0, 40).Select(i => i / 40f)]);
        var chance = new Random(5);
        var last = new int[5];
        for (var k = 0; k < 4000; k++)
        {
            var pack = PrizeOdds.Open(rarity, chance);
            Assert.Equal(PrizeOdds.PackSize, pack.Distinct().Count());
            Assert.Equal(pack.Select(i => rarity[i]).Order(), pack.Select(i => rarity[i]));
            last[(int)rarity[pack[^1]]]++;
        }
        told.WriteLine(string.Join(" ", last));
        Assert.Equal(0, last[0] + last[1]);
        Assert.InRange(last[4] / 4000f, 0.08f, 0.2f);
        Assert.True(last[2] > last[3] && last[3] > last[4]);

        // With few titles, and when all came out before.
        Assert.Equal(3, PrizeOdds.Open([Rarity.Common, Rarity.Rare, Rarity.Legendary], chance).Distinct().Count());
        Assert.Equal(5, PrizeOdds.Open(rarity, chance, Enumerable.Range(0, 40).ToHashSet()).Distinct().Count());
        var before = PrizeOdds.Open(rarity, chance).ToHashSet();
        Assert.Empty(PrizeOdds.Open(rarity, chance, before).Intersect(before));
    }

    [Fact]
    public void A_game_gets_some_of_everything()
    {
        var rarity = PrizeOdds.Rate([.. Enumerable.Range(0, 40).Select(i => i / 40f)]);
        var some = PrizeOdds.Some(rarity, 12, new Random(1));
        Assert.Equal(12, some.Distinct().Count());
        Assert.Equal(5, some.Select(i => rarity[i]).Distinct().Count());
        Assert.Equal(6, PrizeOdds.Some(PrizeOdds.Rate([1, 2, 3, 4, 5, 6]), 12, new Random(1)).Count);
    }
}
