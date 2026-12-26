using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What VibeCast makes of a page of a streaming app that didn't load.</summary>
public class PageTroubleTests
{
    [Theory]
    [InlineData("Timeout", 0, InternetNow.Works, false, PageTrouble.NoAnswer)]
    [InlineData("CannotConnect", 0, InternetNow.Works, false, PageTrouble.NoAnswer)]
    [InlineData("Unknown", 0, InternetNow.Works, false, PageTrouble.NoAnswer)]
    [InlineData("Timeout", 0, InternetNow.Gone, false, PageTrouble.NoInternet)]
    [InlineData("HostNameNotResolved", 0, InternetNow.Gone, false, PageTrouble.NoInternet)]
    [InlineData("Disconnected", 0, InternetNow.Works, false, PageTrouble.NoInternet)]
    [InlineData("HostNameNotResolved", 0, InternetNow.Works, false, PageTrouble.NoAddress)]
    [InlineData("CertificateExpired", 0, InternetNow.Works, false, PageTrouble.Certificate)]
    [InlineData("CertificateIsInvalid", 0, InternetNow.WantsSignIn, false, PageTrouble.NetworkSignIn)]
    [InlineData("Timeout", 0, InternetNow.Works, true, PageTrouble.SignInPage)]
    [InlineData("ErrorHttpInvalidServerResponse", 503, InternetNow.Works, false, PageTrouble.ServiceDown)]
    [InlineData("ErrorHttpInvalidServerResponse", 503, InternetNow.Gone, false, PageTrouble.ServiceDown)] // It answered, so the look at the internet was wrong.
    [InlineData("Unknown", 429, InternetNow.Works, false, PageTrouble.Refused)]
    public void TellsTheServiceFromTheInternet(string error, int status, InternetNow internet, bool signIn, PageTrouble what) =>
        Assert.Equal(what, PageTroubles.Of(error, status, internet, signIn));

    [Theory]
    [InlineData(200, false, true, null)]
    [InlineData(0, false, false, null)]
    [InlineData(404, false, false, null)] // Some services answer so and work all the same.
    [InlineData(500, false, true, PageTrouble.ServiceDown)]
    [InlineData(503, true, true, null)] // A page on which one proves to be a person.
    [InlineData(403, true, false, null)]
    [InlineData(403, false, true, null)]
    [InlineData(403, false, false, PageTrouble.Refused)]
    [InlineData(429, false, false, PageTrouble.Refused)]
    public void APageWithSomethingToAnswerStays(int status, bool asks, bool usable, PageTrouble? what) => Assert.Equal(what, PageTroubles.OfPage(status, asks, usable));

    [Theory]
    [InlineData("https://accounts.google.com/v3/signin/identifier", true)]
    [InlineData("https://www.netflix.com/login", true)]
    [InlineData("https://sso.crunchyroll.com/authorize", true)]
    [InlineData("https://www.netflix.com/browse", false)]
    [InlineData("https://www.primevideo.com/detail/The-Author", false)]
    [InlineData(null, false)]
    public void KnowsASignInPage(string? url, bool so) => Assert.Equal(so, PageTroubles.IsSignIn(url));

    [Fact]
    public void AsksMoreAndMoreSeldomAndNeverWithinHalfAMinute()
    {
        foreach (var what in Enum.GetValues<PageTrouble>())
        {
            var all = Enumerable.Range(0, 12).Select(n => PageTroubles.Pause(what, n)).ToList();
            Assert.All(all, p => Assert.True(p >= TimeSpan.FromSeconds(30)));
            Assert.Equal(all.Order(), all);
            Assert.Equal(TimeSpan.FromMinutes(15), all[^1]);
        }
        Assert.True(PageTroubles.Pause(PageTrouble.Refused, 0) >= TimeSpan.FromMinutes(5));
    }

    [Fact]
    public void HasWordsForEverything()
    {
        foreach (var what in Enum.GetValues<PageTrouble>())
        {
            var (title, text) = PageTroubles.Words(what, "Netflix");
            Assert.NotEmpty(title);
            Assert.EndsWith(".", text);
            Assert.Contains("Netflix", what is PageTrouble.NetworkSignIn or PageTrouble.Refused or PageTrouble.Crashed or PageTrouble.Stuck ? title + "Netflix" : title + text);
        }
        Assert.Equal("30 s", PageTroubles.Left(TimeSpan.FromSeconds(29.4)));
        Assert.Equal("1 s", PageTroubles.Left(TimeSpan.FromSeconds(-3)));
        Assert.Equal("4:05 min", PageTroubles.Left(TimeSpan.FromSeconds(245)));
    }
}
