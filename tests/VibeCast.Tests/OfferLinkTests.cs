using Xunit;
using VibeCast.Core;

namespace VibeCast.Tests;

public class OfferLinkTests
{
    /// <summary>Links as JustWatch and AniList really give them, most of them seen on 2026-12-24, and other forms of the same services.</summary>
    [Theory]
    [InlineData("https://crunchyroll.pxf.io/xk92Nv?u=https%3A%2F%2Fwww.crunchyroll.com%2Fwatch%2FGE00320669PLPL&subId3=justappsvod", "crunchyroll", "https://www.crunchyroll.com/?vibecast=title#vibecast=title&id=GE00320669PLPL&title=A%20%26%20B")]
    [InlineData("https://www.crunchyroll.com/de/series/GDKHZEJ0K/solo-leveling", "crunchyroll", "https://www.crunchyroll.com/?vibecast=title#vibecast=title&id=GDKHZEJ0K&title=A%20%26%20B")]
    [InlineData("http://www.crunchyroll.com/naruto", "crunchyroll", null)]
    [InlineData("https://watch.amazon.com/detail?gti=amzn1.dv.gti.7a5c9fca-c62f-47aa-92a6-428daaea5e5b", "prime", "https://www.primevideo.com/detail?gti=amzn1.dv.gti.7a5c9fca-c62f-47aa-92a6-428daaea5e5b")]
    [InlineData("https://watch.amazon.de/detail?gti=amzn1.dv.gti.ada03a57", "prime", "https://www.primevideo.com/detail?gti=amzn1.dv.gti.ada03a57")]
    [InlineData("https://www.amazon.co.uk/gp/video/detail/B0ABCDEF12/ref=x", "prime", "https://www.primevideo.com/detail/B0ABCDEF12")]
    [InlineData("https://app.primevideo.com/detail?gti=amzn1.dv.gti.1", "prime", "https://www.primevideo.com/detail?gti=amzn1.dv.gti.1")]
    [InlineData("https://tv.apple.com/us/movie/solo-mio/umc.cmc.4gooy5?at=1000l3V2", "appletv", "https://tv.apple.com/us/movie/solo-mio/umc.cmc.4gooy5?at=1000l3V2")]
    [InlineData("https://tv.apple.com", "appletv", null)]
    [InlineData("https://www.disneyplus.com/browse/entity-791bc772-d930-40c9-83ec-5ef85923573e", "disney", "https://www.disneyplus.com/browse/entity-791bc772-d930-40c9-83ec-5ef85923573e")]
    [InlineData("https://www.hulu.com/watch/1652d3ee-0338-4afc-ae40-63b1b48fd59f", "hulu", "https://www.hulu.com/watch/1652d3ee-0338-4afc-ae40-63b1b48fd59f")]
    [InlineData("https://play.hbomax.com/show/e7dc7b3a-a494-4ef1-8107-f4308aa6bbf7?utm_source=x", "max", "https://play.hbomax.com/show/e7dc7b3a-a494-4ef1-8107-f4308aa6bbf7?utm_source=x")]
    [InlineData("https://www.max.com/movies/dune/e7dc7b3a-a494-4ef1-8107-f4308aa6bbf7", "max", "https://play.hbomax.com/movie/e7dc7b3a-a494-4ef1-8107-f4308aa6bbf7")]
    [InlineData("https://www.netflix.com/browse/genre/83", "netflix", null)]
    [InlineData("https://www.youtube.com/playlist?list=PL1", "youtube", "https://www.youtube.com/playlist?list=PL1")]
    public void A_link_of_a_service_with_an_app_opens_there(string link, string app, string? page) => Assert.Equal(new OfferLink(app, page), OfferLink.Of(link, null, "A & B"));

    [Theory]
    [InlineData("https://www.netflix.com/title/70205012", "netflix", "70205012")]
    [InlineData("https://www.netflix.com/de-en/title/81091393", "netflix", "81091393")]
    [InlineData("https://www.netflix.com/browse?jbv=81091393", "netflix", "81091393")]
    [InlineData("https://click.example/a?x=1&murl=https%3A%2F%2Fgo.example%2F%3Fu%3Dhttps%253A%252F%252Fwww.netflix.com%252Ftitle%252F5", "netflix", "5")]
    [InlineData("https://pdt.tradedoubler.com/click?a(1)url(https%3A%2F%2Fwww.netflix.com%2Ftitle%2F7)", "netflix", "7")]
    [InlineData("https://www.youtube.com/watch?v=gm3n3cCmrFk", "youtube", "gm3n3cCmrFk")]
    [InlineData("https://youtu.be/gm3n3cCmrFk?t=3", "youtube", "gm3n3cCmrFk")]
    public void Videos_and_Netflix_titles_play_at_once(string link, string app, string film) => Assert.Equal(new OfferLink(app, null, film), OfferLink.Of(link));

    /// <summary>The catalogue says which service it is, so its app looks for the title.</summary>
    [Theory]
    [InlineData("https://go.example/abc", "Crunchyroll", "crunchyroll")]
    [InlineData("", "Netflix Standard with Ads", "netflix")]
    [InlineData("https://watch.amcplus.com/video/1016182", "AMC Plus Apple TV channel", "appletv")]
    [InlineData("https://go.example/abc", "Crunchyroll Amazon Channel", "prime")]
    [InlineData("https://go.example/abc", "HBO Max", "max")]
    public void Otherwise_the_app_of_the_service_searches(string link, string service, string app) => Assert.Equal(new OfferLink(app, null), OfferLink.Of(link, service));

    [Theory]
    [InlineData("https://tv.youtube.com/browse/UCNLhAcLVvIBUsds4JF_eZVA", "YouTube TV")]
    [InlineData("https://disneynow.com/shows/bluey-compilations/season-1", "DisneyNOW")]
    [InlineData("https://tubitv.com/movies/1", "Tubi TV")]
    [InlineData("https://notnetflix.com/title/1", null)]
    [InlineData("https://www.amazon.com/dp/B0F151K8YL?tag=x", null)]
    [InlineData("https://watch.plex.tv/movie/x-2022-1?catalog=1", "Plex")]
    public void Only_a_service_without_an_app_goes_to_the_browser(string link, string? service) => Assert.Equal(new OfferLink(null, link), OfferLink.Of(link, service));

    [Theory, InlineData("javascript:alert(1)"), InlineData("https://a:b@www.netflix.com/title/1"), InlineData("file:///c:/x")]
    public void Odd_addresses_open_nothing(string link) => Assert.Equal(new OfferLink(null, null), OfferLink.Of(link));
}
