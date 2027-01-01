using System.Text.Json;
using VibeCast;
using Xunit;

namespace VibeCast.Tests;

public class VideoFiltersTests
{
    private static readonly Watched One = new("plex", "s/1", "s/9"), Two = new("plex", "s/2", "s/9"), Film = new("plex", "s/3", null), Tube = new("youtube", "abc", "UC1");
    private static FilterChoice Of(string? filter, string? preset = null) => new() { Filter = filter, Preset = preset };
    private static string Has(VideoFilters f, params Watched[] all) => string.Join(' ', all.Select(w => f.Find(w) is var (reach, c) ? $"{reach}:{c.Filter ?? "off"}" : ""));

    /// <summary>Everybody has the filters now, so nothing may be chosen before somebody does that.</summary>
    [Fact]
    public void Nobody_has_a_filter_before_choosing_one()
    {
        var f = new VideoFilters();
        Assert.Equal("None:off None:off None:off None:off", Has(f, One, Two, Film, Tube));
        Assert.All(VideoFilters.Online.Append("plex"), app => Assert.False(f.Any(app)));
    }

    [Fact]
    public void A_filter_is_only_for_the_video_that_is_watched()
    {
        var f = new VideoFilters();
        f.Choose(One, Of("anime"));
        Assert.Equal("Video:anime None:off None:off None:off", Has(f, One, Two, Film, Tube));
        f.Choose(One, Of(null));
        Assert.Equal("None:off", Has(f, One));
        Assert.Empty(f.Videos);
    }

    [Fact]
    public void The_narrowest_choice_counts_and_off_is_one_too()
    {
        var f = new VideoFilters();
        f.Choose(Film, Of("grain"));
        f.Reach(Film, FilterReach.App);
        f.Choose(One, Of("anime"));
        f.Reach(One, FilterReach.Series);
        Assert.Equal("Series:anime Series:anime App:grain None:off", Has(f, One, Two, Film, Tube));
        Assert.Empty(f.Videos);
        f.Choose(Two, Of(null));
        Assert.Equal("Series:anime Video:off App:grain", Has(f, One, Two, Film));
        f.Reset(Two);
        Assert.Equal("Series:anime", Has(f, Two));
        f.Reset(Two);
        Assert.Equal("App:grain App:grain", Has(f, One, Two));
        Assert.Equal((FilterReach.None, (string?)null), (f.Wider(Two).Reach, f.Wider(Two).Choice.Filter));
        f.Reset(Two);
        f.Reset(Two);
        Assert.Equal("None:off None:off None:off", Has(f, One, Two, Film));
    }

    [Fact]
    public void Each_reach_says_what_is_set_for_exactly_that_much()
    {
        var f = new VideoFilters();
        Assert.Null(f.At(One, FilterReach.App));
        f.Choose(One, Of("anime"));
        f.Reach(One, FilterReach.Series);
        f.Choose(One, Of("crt"));
        Assert.Equal(("crt", "anime"), (f.At(One, FilterReach.Video)?.Filter, f.At(One, FilterReach.Series)?.Filter));
        Assert.Null(f.At(One, FilterReach.App));
        Assert.Null(f.At(Two, FilterReach.Video)); // It has the series' filter, but none of its own.
    }

    [Fact]
    public void A_filter_can_be_for_less_again()
    {
        var f = new VideoFilters();
        f.Choose(One, Of("crt"));
        f.Reach(One, FilterReach.App);
        Assert.Equal("App:crt App:crt App:crt", Has(f, One, Two, Film));
        f.Reach(One, FilterReach.Series);
        Assert.Equal("Series:crt Series:crt None:off", Has(f, One, Two, Film));
        f.Reach(One, FilterReach.Video);
        Assert.Equal("Video:crt None:off None:off", Has(f, One, Two, Film));
        // Its series had another one, which gives way when somebody says that this one is for everything.
        f.Choose(Two, Of("anime"));
        f.Reach(Two, FilterReach.Series);
        f.Reach(One, FilterReach.App);
        Assert.Equal("App:crt App:crt App:crt", Has(f, One, Two, Film));
    }

    [Fact]
    public void Off_for_a_series_stays_off_where_the_app_has_one()
    {
        var f = new VideoFilters();
        f.Choose(new("plex", null, null), Of("crt")); // Nothing plays, so it is for the app.
        f.Choose(One, Of(null));
        f.Reach(One, FilterReach.Series);
        Assert.Equal("Series:off Series:off App:crt", Has(f, One, Two, Film));
        Assert.True(f.Any("plex"));
        Assert.False(f.Any("youtube"));
        f.Reach(One, FilterReach.App);
        Assert.Equal("None:off None:off None:off", Has(f, One, Two, Film));
        Assert.False(f.Any("plex"));
    }

    [Fact]
    public void Changing_what_was_handed_out_changes_nothing_that_is_kept()
    {
        var f = new VideoFilters();
        var mine = new FilterChoice { Filter = "crt", Values = new() { ["glow"] = 1 } };
        f.Choose(One, mine);
        f.Reach(One, FilterReach.App);
        mine.Values["glow"] = 2;
        Assert.Equal(1, f.Find(Two).Choice.Values["glow"]);
    }

    [Fact]
    public void The_oldest_choices_go_first()
    {
        var f = new VideoFilters();
        for (var i = 0; i < VideoFilters.Most + 5; i++) f.Choose(new("youtube", "v" + i, null), Of("crt"));
        Assert.Equal(VideoFilters.Most, f.Videos.Count);
        Assert.Equal("None:off Video:crt", Has(f, new("youtube", "v4", null), new("youtube", "v5", null)));
        Assert.Equal(f.Videos.Count, JsonSerializer.Deserialize<VideoFilters>(JsonSerializer.Serialize(f))!.Videos.Count);
    }

    [Theory, InlineData("abc-_1", "abc-_1"), InlineData("a b", null), InlineData("<x>", null), InlineData("", null), InlineData("a\n", null)]
    public void A_page_can_only_say_plain_names(string said, string? kept) => Assert.Equal(kept, Watched.FromPage("youtube", said, null).Video);

    /// <summary>Until now there was one filter for all films and one for all online videos. Nobody loses theirs.</summary>
    [Fact]
    public void The_filter_for_everything_becomes_the_one_of_each_app()
    {
        var f = new VideoFilters();
        f.TakeOver(Of("crt", "vivid"), Of("anime"));
        Assert.Equal("vivid", f.Find(Film).Choice.Preset);
        Assert.Equal("App:crt App:anime App:anime App:anime", Has(f, Film, Tube, new("twitch", "x", null), new("instagram", null, null)));
        f.Reset(Film);
        f.TakeOver(new(), Of("grain"));
        Assert.Equal("None:off App:anime", Has(f, Film, Tube));
    }
}
