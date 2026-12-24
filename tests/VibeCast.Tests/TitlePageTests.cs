using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What the page of a title is made of: its colours, its mood and the services it is on.</summary>
public class TitlePageTests
{
    private static byte[] Picture(params (Rgb Colour, int Points)[] parts) =>
        parts.SelectMany(p => Enumerable.Repeat(new[] { p.Colour.B, p.Colour.G, p.Colour.R, (byte)255 }, p.Points)).SelectMany(b => b).ToArray();

    private static double Apart(double a, double b) => Math.Abs((a - b + 540) % 360 - 180);

    [Theory]
    [InlineData(0xC02020)]
    [InlineData(0xE07A18)]
    [InlineData(0xF0E020)]
    [InlineData(0x20A040)]
    [InlineData(0x10A0B0)]
    [InlineData(0x1830C0)]
    [InlineData(0x8020C0)]
    [InlineData(0xD02890)]
    [InlineData(0x0A1450)]
    public void TheColoursAreThoseOfThePictureAndAlwaysReadable(uint colour)
    {
        var p = TitlePalette.From(Picture((Rgb.Of(colour), 400), (Rgb.Of(0x101010), 900), (Rgb.Of(0xB0B0B0), 300)));
        Assert.True(Apart(p.Accent.Hsl().Hue, Rgb.Of(colour).Hsl().Hue) < 14, $"{p}");
        Assert.True(Rgb.Contrast(p.Accent, p.Deep) >= 7, $"{p}");
        Assert.True(Rgb.Contrast(p.Accent, p.Ink) >= 4.5, $"{p}");
        Assert.True(Rgb.Contrast(Rgb.Of(0xF2F3F5), p.Deep) >= 12, $"{p}");
    }

    [Fact]
    public void APictureWithoutColourKeepsThoseOfVibeCast()
    {
        Assert.Same(TitlePalette.Plain, TitlePalette.From(Picture((Rgb.Of(0x202020), 500), (Rgb.Of(0xC8C8C8), 500))));
        Assert.Same(TitlePalette.Plain, TitlePalette.From([]));
    }

    [Fact]
    public void ABrightDetailCountsMoreThanADullWall() =>
        Assert.True(Apart(TitlePalette.From(Picture((Rgb.Of(0x5A5048), 2000), (Rgb.Of(0x2060F0), 220))).Accent.Hsl().Hue, 222) < 14);

    [Theory]
    [InlineData(TitleMood.Stars, "Action & Adventure", "Drama", "Science-Fiction")]
    [InlineData(TitleMood.Stars, "Science Fiction")]
    [InlineData(TitleMood.Embers, "Horror", "Comedy")]
    [InlineData(TitleMood.Petals, "Romance", "Comedy")]
    [InlineData(TitleMood.Bubbles, "Kids & Family", "Comedy")]
    [InlineData(TitleMood.Rain, "Mystery & Thriller", "Drama")]
    [InlineData(TitleMood.Dust, "Documentary", "Music")]
    [InlineData(TitleMood.Snow, "Drama")]
    [InlineData(TitleMood.Snow)]
    public void TheMostTellingGenreSaysWhatMoves(TitleMood mood, params string[] genres) => Assert.Equal(mood, TitleMoods.Of(genres));

    [Theory]
    [InlineData("Netflix", "netflix", "Netflix", null)]
    [InlineData("Netflix Standard with Ads", "netflix", "Netflix Standard with Ads", null)]
    [InlineData("Amazon Prime Video", "prime", "Prime Video", null)]
    [InlineData("Amazon Video", "prime", "Prime Video", null)]
    [InlineData("Disney Plus", "disney", "Disney+", null)]
    [InlineData("Apple TV Store", "appletv", "Apple TV Store", null)]
    [InlineData("Paramount Plus Premium", "paramount", "Paramount+ Premium", null)]
    [InlineData("Paramount+ Amazon Channel", "paramount", "Paramount+", "Prime Video")]
    [InlineData("AMC Plus Apple TV channel", null, "AMC Plus", "Apple TV")]
    [InlineData("YouTube TV", "youtubetv", "YouTube TV", null)]
    [InlineData("YouTube Free", "youtube", "YouTube Free", null)]
    [InlineData("Peacock Premium", null, "Peacock Premium", null)]
    [InlineData("The Roku Channel", "roku", "The Roku Channel", null)]
    public void AServiceIsKnownByItsName(string service, string? id, string name, string? within) => Assert.Equal(new ServiceName(id, name, within), ServiceName.Of(service));

    /// <summary>A held button sends the page on every 33 ms. It must not show in the movement: no picture may change the speed abruptly.</summary>
    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    public void AHeldButtonIsOneEvenMovement(int pictures)
    {
        var s = new Spring(11, rest: 0.05);
        double before = 0, speed = 0, worst = 0, next = 0;
        for (var i = 0; i < pictures * 3; i++)
        {
            var now = i / (double)pictures;
            if (now < 1.5 && now >= next) { s.Goal += 60; next += 1 / 30.0; }
            s.Step(1.0 / pictures);
            var v = (s.Value - before) * pictures;
            if (i > 0) worst = Math.Max(worst, Math.Abs(v - speed));
            Assert.True(s.Value >= before - 1e-9 && s.Value <= s.Goal + 1e-9); // Never back, never past its goal.
            (before, speed) = (s.Value, v);
        }
        Assert.True(s.Resting);
        // Its full speed is some 1,800 units a second. A step of a page that jumps would change it by all of that at once.
        Assert.True(worst < 1800 * 0.12, $"{worst:0}");
    }

    [Fact]
    public void AServiceSaysEachWayToWatchItThereWithItsLowestPrice()
    {
        CatalogOffer Offer(string kind, string quality, double? price) => new("Shop", "shop", kind, quality, price is null ? null : $"${price}", price, "https://shop.example/1");
        var p = Assert.Single(Catalog.Summarize([Offer("buy", "4K", 14.5), Offer("rent", "HD", 5.5), Offer("rent", "SD", 3.5), Offer("ads", "HD", null)]));
        Assert.Equal([("ads", null), ("rent", "$3.5"), ("buy", "$14.5")], p.Ways);
        Assert.Equal("4K", p.Quality);
    }
}
