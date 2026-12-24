using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class BlackBarsTests
{
    [Theory]
    [InlineData("https://192-168-1-5.0123abcd.plex.direct:32400", true)]
    [InlineData("http://192.168.1.5:32400", true)]
    [InlineData("http://127.0.0.1:8123", true)]
    [InlineData("http://localhost:8123/", true)]
    [InlineData("https://81-2-69-142.0123abcd.plex.direct:32400", false)]
    [InlineData("https://81.2.69.142:32400", false)]
    [InlineData("http://100.101.102.103:32400", false)]
    [InlineData("https://plex.example.com", false)]
    [InlineData("https://2001-db8--1.0123abcd.plex.direct:32400", false)]
    [InlineData("https://fd00--1.0123abcd.plex.direct:32400", true)]
    public void FilmsAreLookedAtAheadOnlyInTheSameHome(string address, bool near) => Assert.Equal(near, PlexServer.Nearby(address));

    private const int W = 240, H = 1080;

    /// <summary>A picture with so many black rows above and below, where black has a little noise in it.</summary>
    private static byte[] Picture(int top, int bottom, byte light = 90)
    {
        var all = new byte[W * H];
        for (var i = 0; i < all.Length; i++) all[i] = i / W >= top && i / W < H - bottom ? (byte)(light + i % 7) : (byte)(16 + i % 3);
        return all;
    }

    [Theory]
    [InlineData(140, 140)]
    [InlineData(0, 0)]
    [InlineData(138, 141)]
    public void Black_rows_are_counted(int top, int bottom) => Assert.Equal((top, bottom), BlackBars.Of(Picture(top, bottom), W, H));

    [Fact]
    public void One_bright_speck_is_noise_and_two_are_picture()
    {
        var p = Picture(140, 140);
        p[50 * W + 10] = 200;
        Assert.Equal((140, 140), BlackBars.Of(p, W, H));
        p[50 * W + 90] = 200;
        Assert.Equal((50, 140), BlackBars.Of(p, W, H));
    }

    [Fact]
    public void An_undecoded_picture_says_nothing()
    {
        var grey = new byte[W * H];
        Array.Fill(grey, (byte)128);
        Assert.Null(BlackBars.Of(grey, W, H));
    }

    private static FilmPicture? Judge(params (int, int)[] seen) => BlackBars.Judge(seen, H, 16.0 / 9);

    [Fact]
    public void Bars_are_left_out_but_for_two_rows()
    {
        var found = Judge((140, 140), (140, 140), (140, 140), (140, 140))!.Value;
        Assert.Equal(138.0 / H, found.Top, 6);
        Assert.Equal(138.0 / H, found.Bottom, 6);
    }

    [Fact]
    public void Dark_scenes_change_nothing() => Assert.Equal(Judge((140, 140), (140, 140), (140, 140)), Judge((140, 140), (400, 330), (140, 140), (140, 420), (1080, 0), (140, 140)));

    [Fact]
    public void Dark_scenes_alone_are_not_taken_for_bars()
    {
        Assert.Null(Judge((400, 330), (210, 300), (180, 260)));
        Assert.Null(Judge((1080, 0), (1080, 0)));
        Assert.Null(Judge((140, 140), (140, 140))); // Too few to be sure.
        Assert.Null(Judge((60, 300), (60, 300), (60, 300))); // A dark floor.
    }

    [Fact]
    public void One_tall_scene_keeps_the_whole_picture() => Assert.True(Judge((140, 140), (140, 140), (0, 0), (140, 140), (140, 140))!.Value.Whole);

    [Fact]
    public void Between_two_shapes_the_taller_one_counts()
    {
        var found = Judge((138, 138), (34, 34), (138, 138), (34, 34), (34, 34))!.Value;
        Assert.Equal(32.0 / H, found.Top, 6);
    }

    [Fact]
    public void The_picture_reaches_into_the_bars_only_when_much_of_a_row_is_lit()
    {
        var row = new byte[1000];
        Assert.False(BlackBars.Reaches(row));
        for (var i = 400; i < 600; i++) row[i] = 235; // A subtitle.
        Assert.False(BlackBars.Reaches(row));
        for (var i = 0; i < 700; i++) row[i] = (byte)(30 + i % 90);
        Assert.True(BlackBars.Reaches(row));
        Array.Fill(row, (byte)128); // Not decoded, or a flash.
        Assert.False(BlackBars.Reaches(row));
        Assert.False(BlackBars.Reaches([]));
    }

    [Theory]
    [InlineData(16.0 / 9, 1.78, false)]
    [InlineData(1.89, 1.78, false)] // With a title bar.
    [InlineData(21.0 / 9, 1.78, true)]
    [InlineData(32.0 / 9, 1.78, true)]
    [InlineData(21.0 / 9, 2.4, false)] // The width is already used up.
    public void Only_wide_windows_need_it(double window, double video, bool helps) => Assert.Equal(helps, BlackBars.Helps(window, video));

    [Fact]
    public void The_rest_of_the_film_comes_first_and_every_part_is_looked_at()
    {
        var places = BlackBars.Places(300_000, 600_000, 45_000).ToList();
        Assert.Equal(300_000, places[0]);
        Assert.All(places.Zip(places.Skip(1)), p => Assert.True(p.Second > p.First || p.Second == 22_500));
        Assert.All(places, p => Assert.InRange(p, 0, 598_000));
        Assert.Equal(14, places.Count);
    }
}
