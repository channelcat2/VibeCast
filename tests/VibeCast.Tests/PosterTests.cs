using System.Net;
using System.Text;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>How Discover asks Plex's catalog for the posters of what is on the screen.</summary>
public class PosterTests
{
    /// <summary>A catalog that knows every title except those beginning with x.</summary>
    /// <param name="several">Whether it answers for several titles at once.</param>
    private sealed class Catalog(bool several) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        public bool Down { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var ids = request.RequestUri!.AbsolutePath["/library/metadata/".Length..].Split(',');
            lock (Asked) Asked.Add($"{string.Join(',', ids)} {request.Headers.GetValues("X-Plex-Token").Single()}");
            if (Down) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            var known = ids.Where(i => i[0] != 'x').ToList();
            if (known.Count == 0 || ids.Length > 1 && !several) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            var items = known.Select(i => $$"""{"type":"movie","ratingKey":"{{i}}","guid":"plex://movie/{{i}}","title":"{{i}}","thumb":"https://metadata-static.plex.tv/p/{{i}}.jpg"}""");
            var json = """{"MediaContainer":{"Metadata":[""" + string.Join(',', items) + "]}}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    private static (PlexOnline Online, Catalog Catalog) Make(bool several)
    {
        var c = new Catalog(several);
        return (new PlexOnline(new HttpClient(c), "test", () => "account-token", "https://catalog.test"), c);
    }

    [Fact]
    public async Task Several_are_asked_for_at_once_with_the_sign_in_of_the_person()
    {
        var (online, catalog) = Make(true);
        var found = await online.PostersAsync(["a1", "a2", "a3"]);
        Assert.Equal("https://metadata-static.plex.tv/p/a2.jpg", found["a2"]);
        Assert.Equal(3, found.Count);
        Assert.Equal(["a1,a2,a3 account-token"], catalog.Asked);
    }

    [Fact]
    public async Task One_by_one_when_several_are_refused()
    {
        var (online, catalog) = Make(false);
        Assert.Equal(["a1", "a2"], (await online.PostersAsync(["a1", "a2"])).Keys.Order());
        catalog.Asked.Clear();
        Assert.Equal(["a3", "a4"], (await online.PostersAsync(["a3", "a4"])).Keys.Order());
        Assert.Equal(["a3 account-token", "a4 account-token"], catalog.Asked.Order()); // It remembers.
    }

    [Fact]
    public async Task What_the_catalog_does_not_have_is_known_to_have_no_poster()
    {
        var (online, _) = Make(false);
        var found = await online.PostersAsync(["a1", "x1"]);
        Assert.NotNull(found["a1"]);
        Assert.True(found.TryGetValue("x1", out var none));
        Assert.Null(none);
    }

    [Fact]
    public async Task A_catalog_that_is_down_is_asked_only_a_few_times()
    {
        var (online, catalog) = Make(false);
        await online.PostersAsync(["a1", "a2"]); // Now it knows that they go one by one.
        catalog.Asked.Clear();
        catalog.Down = true;
        Assert.Empty(await online.PostersAsync([.. Enumerable.Range(0, 24).Select(i => $"b{i}")]));
        Assert.InRange(catalog.Asked.Count, 1, 6);
    }

    [Fact]
    public void What_does_not_answer_is_left_alone_for_longer_and_longer()
    {
        long now = 1000;
        var p = new Pauses(() => now);
        p.Say(false); p.Say(false);
        Assert.False(p.Now); // That happens.
        p.Say(false);
        Assert.True(p.Now);
        p.Say(false); // Was on its way already.
        now += 30_000;
        Assert.False(p.Now);
        p.Say(false);
        now += 59_999;
        Assert.True(p.Now);
        now += 1;
        Assert.False(p.Now);
        p.Say(true);
        p.Say(false); p.Say(false);
        Assert.False(p.Now); // From the beginning again.
        for (var i = 0; i < 40; i++) { p.Say(false); now += 900_000; Assert.False(p.Now); }
    }

    [Fact]
    public async Task Nothing_is_remembered_while_the_catalog_is_down()
    {
        var (online, catalog) = Make(false);
        catalog.Down = true;
        Assert.Empty(await online.PostersAsync(["a1"]));
        catalog.Down = false;
        Assert.NotNull((await online.PostersAsync(["a1"]))["a1"]);
    }
}
