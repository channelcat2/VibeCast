using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public sealed class SignInTests
{
    private static SignInSites Of(string app) => SignInSites.Of(app)!;

    [Fact]
    public void Each_service_owns_only_its_own_sites()
    {
        Assert.True(Of("netflix").Owns(".netflix.com"));
        Assert.True(Of("netflix").Owns("www.netflix.com"));
        Assert.False(Of("netflix").Owns(".notnetflix.com"));
        Assert.False(Of("netflix").Owns(".youtube.com"));
        Assert.True(Of("youtube").Owns("accounts.google.com"));
        Assert.True(Of("crunchyroll").Owns("sso.crunchyroll.com"));
        Assert.False(Of("twitch").Owns(".crunchyroll.com"));
        // No two services claim the same site, so signing out of one never touches another.
        foreach (var a in SignInSites.All)
            foreach (var b in SignInSites.All.Where(b => b != a))
                Assert.DoesNotContain(a.Domains, d => b.Owns(d));
    }

    [Fact]
    public void Reads_the_state_from_the_cookies()
    {
        (string, string, string)[] cookies =
        [
            (".netflix.com", "NetflixId", "v%3D3"), (".netflix.com", "nfvdid", "x"),
            (".twitch.tv", "auth-token", "abc"), (".twitch.tv", "login", "some%20one"),
            (".crunchyroll.com", "_ga", "1"), (".youtube.com", "PREF", "f=1"),
        ];
        Assert.Equal(new SignInStatus(SignInState.SignedIn), Of("netflix").Read(cookies));
        Assert.Equal(new SignInStatus(SignInState.SignedIn, "some one"), Of("twitch").Read(cookies));
        Assert.Equal(SignInState.SignedOut, Of("crunchyroll").Read(cookies).State);
        Assert.Equal(SignInState.SignedOut, Of("youtube").Read(cookies).State);
        Assert.Equal(SignInState.SignedOut, Of("disney").Read(cookies).State);
        Assert.Equal(SignInState.Unknown, Of("disney").Read([.. cookies, (".disneyplus.com", "x", "1")]).State);
        Assert.Equal(SignInState.SignedOut, Of("netflix").Read([(".netflix.com", "NetflixId", "")]).State);
    }

    [Fact]
    public void Clears_the_pages_of_the_service()
    {
        var youtube = Of("youtube").Origins("https://www.youtube.com/").ToList();
        Assert.Contains("https://www.youtube.com", youtube);
        Assert.Contains("https://accounts.google.com", youtube);
        Assert.Equal(youtube.Count, youtube.Distinct().Count());
        Assert.Contains("https://play.hbomax.com", Of("max").Origins("https://play.hbomax.com/"));
        Assert.All(WebAppIds, id => Assert.NotNull(SignInSites.Of(id)));
    }

    private static readonly string[] WebAppIds = ["youtube", "netflix", "crunchyroll", "twitch", "disney", "hulu", "max", "prime", "appletv", "instagram"];

    [Fact]
    public void Forgets_what_was_begun_on_a_service_signed_out_of()
    {
        var file = Path.Combine(Path.GetTempPath(), $"vibecast-{Guid.NewGuid():N}", "continue.json");
        try
        {
            var s = new WebShelf(file);
            using (var d = System.Text.Json.JsonDocument.Parse("""{"vibecast":"place","id":"aaaaaaaaaaa","title":"T","detail":"C","at":5,"length":60}""")) s.Take("youtube", d.RootElement, 1000);
            using (var d = System.Text.Json.JsonDocument.Parse("""{"vibecast":"place","id":"123","title":"N","detail":"C","at":5,"length":60}""")) s.Take("netflix", d.RootElement, 2000);
            s.Forget("netflix");
            Assert.Equal(["youtube"], new WebShelf(file).Places.Select(p => p.App));
        }
        finally { if (Directory.Exists(Path.GetDirectoryName(file))) Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }
}
