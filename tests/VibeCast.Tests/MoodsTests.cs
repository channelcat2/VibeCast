using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Browsing by mood in Discover.</summary>
public class MoodsTests(Xunit.Abstractions.ITestOutputHelper told)
{
    private static readonly Atlas Map = Atlas.Shipped;
    private static readonly Moods Plain = new(Map, new Taste(Map));
    private static int Of(string name, int year, bool series = false) => Map.OfName(name, year, series);

    [Fact]
    public void Fun_and_thought_provoking_are_told_apart()
    {
        int[] fun = [Of("The Hangover", 2009), Of("Paddington", 2014), Of("Guardians of the Galaxy", 2014), Of("Pirates of the Caribbean: The Curse of the Black Pearl", 2003), Of("Friends", 1994, true)];
        int[] deep = [Of("Schindler's List", 1993), Of("Persona", 1966), Of("12 Angry Men", 1957), Of("Chernobyl", 2019, true), Of("Parasite", 2019)];
        foreach (var i in fun.Concat(deep)) told.WriteLine($"{Map.Titles[i].Name} {Plain.Think(i):0.00}");
        Assert.True(fun.Max(Plain.Think) < deep.Min(Plain.Think));
        foreach (var way in new[] { -1f, 1 }) told.WriteLine(string.Join(", ", Plain.Find(new MoodWish().With(MoodSlider.Think, way), 33).Select(i => Map.Titles[i].Name)));
        Assert.True(Plain.Find(new MoodWish().With(MoodSlider.Think, 0.75f), 33).Average(Plain.Think) > 0.4f + Plain.Find(new MoodWish().With(MoodSlider.Think, -0.75f), 33).Average(Plain.Think));
    }

    [Fact]
    public void Answers_at_once()
    {
        // Every press asks for this a few times.
        var wish = new MoodWish().With(MoodSlider.Think, -0.75f).With(MoodSlider.Light, 0.75f);
        for (var i = 0; i < 20; i++) Plain.Find(wish, 33, i);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 40; i++) Plain.Find(wish, 33, i);
        told.WriteLine($"{clock.Elapsed.TotalMilliseconds / 40:0.0} ms");
        Assert.True(clock.Elapsed.TotalSeconds < 4);
    }

    [Fact]
    public void Steps_add_up()
    {
        var wish = new MoodWish();
        Assert.True(wish.Open);
        var next = wish.With(MoodSlider.Light, -0.75f).With(MoodSlider.Series, 1).With(SeenWhen.New);
        Assert.True(wish.Open);
        Assert.Equal((-0.75f, 1, SeenWhen.New), (next[MoodSlider.Light], next[MoodSlider.Series], next.Seen));
        var found = Plain.Find(next, 33);
        Assert.Equal(33, found.Count);
        Assert.All(found, i => Assert.True(Map.Titles[i].Series));
        Assert.True(found.Average(i => Map.Titles[i].Light) < -0.2f);
    }

    [Fact]
    public void More_adds_to_what_is_there_and_every_mix_is_another()
    {
        var wish = new MoodWish().With(MoodSlider.Tense, 0.75f);
        var first = Plain.Find(wish, 33);
        Assert.Equal(first, Plain.Find(wish, 66).Take(33));
        Assert.Equal(66, Plain.Find(wish, 66).Distinct().Count());
        var (one, two) = (Plain.Find(wish, 33, 1), Plain.Find(wish, 33, 2));
        Assert.Equal(one, Plain.Find(wish, 33, 1));
        Assert.True(one.Except(first).Count() > 8);
        Assert.True(one.Except(two).Count() > 8);
        Assert.True(one.Average(i => Map.Titles[i].Tense) > 0.4f); // Still the mood.
        Assert.Empty(Plain.Find(wish, 33, 0, first.ToHashSet()).Intersect(first));
    }

    [Fact]
    public void Finds_by_when_it_was_seen()
    {
        var taste = new Taste(Map);
        var (heat, dune, alien) = (Of("Heat", 1995), Of("Dune", 2021), Of("Alien", 1979));
        var now = DateTime.Now;
        taste.Take([(dune, now.AddDays(-10)), (heat, now.AddDays(-800)), (alien, null)]);
        var moods = new Moods(Map, taste);
        List<int> By(SeenWhen seen) => moods.Find(new MoodWish().With(seen), 33);
        Assert.Equal([dune], By(SeenWhen.Recently));
        Assert.Equal([heat], By(SeenWhen.Long));
        Assert.Equal(new[] { heat, dune, alien }.Order(), By(SeenWhen.Before).Order());
        Assert.Empty(By(SeenWhen.New).Intersect([heat, dune, alien]));
        Assert.Equal(("Watched 10 days ago", "Watched 2 years ago", "Watched"), (taste.Ago(dune), taste.Ago(heat), taste.Ago(alien)));
    }

    [Fact]
    public void What_stays_keeps_its_place()
    {
        Assert.Equal([5, 2, 7, 4], Moods.Settle([1, 2, 3, 4], [4, 5, 2, 7]));
        Assert.Equal([3, 9], Moods.Settle([1, 2, 3], [3, 9]));
        Assert.Equal([1, 2, 3], Moods.Settle([1], [1, 2, 3]));
        Assert.Empty(Moods.Settle([1], []));
    }
}
