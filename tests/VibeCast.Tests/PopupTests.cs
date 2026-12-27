using VibeCast.Core;
using Xunit;

public class PopupTests
{
    private static TimeSpan S(double s) => TimeSpan.FromSeconds(s);
    private static Popup P(double at, string text = "", PopupKind kind = PopupKind.Fact) => new(S(at), kind, "🎬", text.Length > 0 ? text : $"At {at}");
    private static List<string> Run(PopupTrack t, double from, double to, bool free = true)
    {
        var all = new List<string>();
        for (var at = from; at <= to; at += 0.25) if (t.Due(S(at), free) is { } p) all.Add(p.Text);
        return all;
    }

    [Fact]
    public void Each_comes_once_at_its_time()
    {
        var t = new PopupTrack();
        t.Add([P(30), P(10), P(20)]);
        Assert.Equal(["At 10", "At 20"], Run(t, 0, 25));
        Assert.Equal(1, t.Left);
        Assert.Equal(["At 30"], Run(t, 25.25, 60));
    }

    [Fact]
    public void What_was_leapt_over_stays_away_and_comes_again_after_a_leap_back()
    {
        var t = new PopupTrack();
        t.Add([P(10), P(50), P(100)]);
        Assert.Equal(["At 10"], Run(t, 0, 20));
        Assert.Equal(["At 100"], Run(t, 90, 110));
        Assert.Equal(["At 10", "At 50"], Run(t, 5, 60));
    }

    [Fact]
    public void One_that_waits_comes_a_little_late_or_not_at_all()
    {
        var t = new PopupTrack();
        t.Add([P(10), P(30)]);
        Assert.Empty(Run(t, 0, 15, free: false));
        Assert.Equal(["At 10"], Run(t, 15.25, 20));
        Assert.Empty(Run(t, 20.25, 45, free: false));
        Assert.Empty(Run(t, 45.25, 60));
    }

    [Fact]
    public void Those_that_come_while_it_plays_fit_in_and_those_of_a_game_are_counted()
    {
        var t = new PopupTrack();
        Assert.Empty(Run(t, 0, 100));
        t.Add([P(50, "late"), P(105, "a", PopupKind.Game), P(120, "b", PopupKind.Game), P(121, "b", PopupKind.Game)]);
        Assert.Equal(1, t.Due(S(105), true)!.Number);
        for (var at = 105.25; at < 120; at += 0.25) Assert.Null(t.Due(S(at), true));
        Assert.Equal(2, t.Due(S(120), true)!.Number);
        Assert.Empty(Run(t, 120.25, 130)); // The same was only added once.
    }

    [Fact]
    public void It_has_to_fit_on_the_screen()
    {
        Assert.Null((P(1) with { Text = "\n " }).Fitting());
        Assert.Null((P(1, "Here", PopupKind.Difference)).Fitting());
        Assert.NotNull((P(1, "Here", PopupKind.Difference) with { Other = "There" }).Fitting());
        Assert.NotNull((P(1, "x", PopupKind.Moment) with { Text = "" }).Fitting());
        var many = (P(1, string.Join('\n', Enumerable.Range(0, 20)), PopupKind.Rules) with { Emoji = "👩‍🚀🚀" }).Fitting()!;
        Assert.Equal((6, "👩‍🚀"), (many.Text.Split('\n').Length, many.Emoji));
        Assert.Equal("", (P(1) with { Emoji = "x" }).Fitting()!.Emoji);
        Assert.InRange(P(1, string.Concat(Enumerable.Repeat("🎲", 500))).Fitting()!.Text.Length, 100, 175);
        Assert.InRange(P(1, new string('a', 500)).Fitting()!.Stays.TotalSeconds, 5, 15);
    }

    [Fact]
    public void Counts_move_on_with_popups_and_by_themselves()
    {
        var t = new PopupTrack();
        t.Add([P(10, "a", PopupKind.Game) with { Tally = "Sips", By = 2 }, new(S(12), PopupKind.Count, "", "") { Tally = "Sips" }]);
        for (var at = 0.0; at < 20; at += 0.25) t.Due(S(at), true);
        Assert.Equal(3, t.Total("Sips"));
        t.MoveOn("Sips", 1);
        Assert.Equal(4, t.Total("sips"));
        Assert.Equal(0, t.Left);
    }

    [Fact]
    public void A_count_is_right_wherever_somebody_goes()
    {
        var t = new PopupTrack();
        Assert.Equal(0, t.Total("Sips"));
        t.Add([.. Enumerable.Range(1, 9).Select(i => P(i * 100, $"n{i}", PopupKind.Game) with { Tally = "Sips" }), new(S(450), PopupKind.Count, "", "") { Tally = "Sips", By = 5 }]);
        // Straight into the middle, on, far ahead, back, and to the beginning.
        foreach (var (at, sips) in new[] { (350, 3), (351, 3), (850, 13), (420, 4), (451, 9), (5, 0) }) { t.Due(S(at), true); Assert.Equal(sips, t.Total("Sips")); }
        // One by hand belongs to its place too, and the number on a card is the one it has in the film.
        t.Due(S(299), true);
        t.MoveOn("Sips", 1);
        t.MoveOn("Sips", 1);
        Assert.Equal(4, t.Total("Sips"));
        Assert.Equal(3, t.Due(S(300), true)!.Number);
        t.Due(S(200), true);
        Assert.Equal(2, t.Total("Sips"));
        t.Due(S(999), true);
        Assert.Equal(16, t.Total("Sips"));
        Assert.Equal(9, t.Games);
    }

    [Fact]
    public void One_that_was_shown_for_a_line_counts_once()
    {
        var t = new PopupTrack();
        t.Due(S(60), true);
        for (var i = 0; i < 2; i++) t.Showed(P(59.5, "Owl", PopupKind.Game) with { Tally = "Sips" });
        Assert.Null(t.Due(S(60.2), true));
        Assert.Equal(1, t.Total("Sips"));
        t.Due(S(30), true);
        Assert.Equal(0, t.Total("Sips"));
        for (var at = 30.0; at < 59.5; at += 0.5) Assert.Null(t.Due(S(at), true));
        Assert.Equal("Owl", t.Due(S(59.6), true)!.Text);
        Assert.Equal(1, t.Total("Sips"));
    }

    [Theory]
    [InlineData(9, 10, true)]
    [InlineData(8, 12, true)]
    [InlineData(10, 11, false)]
    [InlineData(19, 20, true)]
    [InlineData(11, 9, false)]
    public void A_goal_is_reached_each_time(int before, int now, bool reached) => Assert.Equal(reached, new PopupTally("Sips", "🍺") { Goal = 10 }.Reached(before, now));

    [Fact]
    public void A_place_is_on_the_picture_and_names_are_known()
    {
        var p = (P(1) with { X = 3, Y = -1, Effect = "no such", Sound = "no such" }).Fitting()!;
        Assert.InRange(p.X!.Value, 0, 1);
        Assert.InRange(p.Y!.Value, 0, 1);
        Assert.Equal(("", ""), (p.Effect, p.Sound));
        Assert.Null(new Popup(S(1), PopupKind.Effect, "", "").Fitting());
        // The stage draws every one of them.
        var stage = File.ReadAllText(Path.Combine(Root(), "src", "VibeCast", "ShotStage.Fanfare.cs"));
        Assert.All(PopupEffects.All.Keys, e => Assert.Contains($"\"{e}\"", stage));
        Assert.All(PopupEffects.All.Keys, e => Assert.Equal(2, stage.Split($"\"{e}\"").Length > 2 ? 2 : 1));
        static string Root() { var d = AppContext.BaseDirectory; while (!File.Exists(Path.Combine(d, "CLAUDE.md"))) d = Path.GetDirectoryName(d)!; return d; }
    }

    [Fact]
    public void Every_sound_can_be_heard_and_none_is_long()
    {
        Assert.Equal(PopupSounds.All.Keys.Order(), ToySounds.Popups.Keys.Order());
        Parallel.ForEach(ToySounds.Popups, s =>
        {
            var made = s.Value.Make();
            Assert.InRange(made.Length / (double)ToySounds.Rate, 0.03, 5);
            Assert.All(made, v => Assert.InRange(v, -1.0001f, 1.0001f));
            Assert.InRange(made.Max(Math.Abs) * s.Value.Loud, 0.03, 0.75);
        });
    }

    [Fact]
    public void It_reaches_the_party_as_it_was()
    {
        var p = new PartyPopup("a", (P(61, "Here", PopupKind.Difference) with { Other = "There", OtherName = "In the film", Title = "The hat" }).Fitting()!);
        Assert.Equal(p, PartyPopup.Read(System.Text.Json.JsonSerializer.SerializeToElement(p, ServerClient.Json)));
        foreach (var bad in new[] { "{}", "3", "{\"popup\":{\"kind\":99,\"text\":\"x\"}}", "{\"from\":\"a\",\"popup\":{\"kind\":0}}" }) Assert.Null(PartyPopup.Read(System.Text.Json.JsonDocument.Parse(bad).RootElement));
    }
}
