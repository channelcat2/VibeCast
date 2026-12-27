using System.Net;
using System.Text;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class SpokenLanguageTests
{
    private static PlexStream Sound(string? language, bool usual = false, bool on = false, string? title = null) =>
        new() { Id = language + title, StreamType = 2, LanguageTag = language, Default = usual, Selected = on, Title = title };

    private static async Task<string?> Heard(string? made, string? chosen, params PlexStream[] tracks)
    {
        for (var i = 0; i < tracks.Length; i++) tracks[i].Index = i + 1;
        var item = new PlexItem { Type = "movie", RatingKey = "1", Media = [new() { Part = [new() { Key = "/x.mkv", Stream = [.. tracks] }] }] };
        await SpokenLanguage.Settle(item, "en", chosen, () => Task.FromResult(made));
        return MediaChoice.Best(item)!.Audio.SingleOrDefault(s => s.Selected)?.Id;
    }

    [Theory]
    [InlineData("United States of America", null, "en")] // Harry Potter, which began in Italian.
    [InlineData("France", null, "en")] // Dubbed either way.
    [InlineData("Italy", null, "it")]
    [InlineData(null, null, "it")] // Not known, so it stays as Plex has it.
    [InlineData("United States of America", "it", "it")] // They wanted it so.
    [InlineData("Italy", "en", "en")]
    public async Task ADubbedVersionMakesWay(string? made, string? chosen, string heard) =>
        Assert.Equal(heard, await Heard(made, chosen, Sound("it", on: true), Sound("en")));

    [Fact]
    public async Task OnlyWhatNobodyChoseIsChanged()
    {
        const string us = "United States of America";
        Assert.Equal("en", await Heard(us, null, Sound("it", usual: true), Sound("en"))); // Nothing is on yet.
        Assert.Equal("en", await Heard(us, null, Sound("en"), Sound("it", usual: true, on: true)));
        Assert.Equal("it", await Heard(us, null, Sound("en", usual: true), Sound("it", on: true))); // Chosen in Plex.
        Assert.Equal("ja", await Heard("Japan", null, Sound("ja", usual: true, on: true), Sound("en")));
        Assert.Equal("it", await Heard(us, null, Sound("it", on: true), Sound("en", title: "Commentary by the director")));
        Assert.Equal("enSurround", await Heard(us, null, Sound("it", on: true), Sound("en", title: "Audio description"), Sound("en", title: "Surround")));
        Assert.Equal("it", await Heard(us, null, Sound("it", on: true), Sound("fr")));
        Assert.Equal("", await Heard(us, null, Sound(null, on: true), Sound("en"))); // Of a language the file doesn't tell.
    }

    [Theory]
    [InlineData("it-IT", null, "it")]
    [InlineData(null, "ita", "it")]
    [InlineData(null, "ger", "de")]
    [InlineData(null, "eng", "en")]
    [InlineData(null, "und", null)]
    [InlineData(null, null, null)]
    public void LanguagesAreRead(string? tag, string? code, string? language) => Assert.Equal(language, SpokenLanguage.Of(new() { LanguageTag = tag, LanguageCode = code }));

    /// <summary>A Plex server with one series, whose files begin in Italian and mark no track as the usual one.</summary>
    private sealed class Series : HttpMessageHandler
    {
        public readonly List<string> Asked = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.PathAndQuery;
            Asked.Add(request.Method + " " + path);
            var json = path.StartsWith("/library/metadata/100", StringComparison.Ordinal)
                ? """{"MediaContainer":{"Metadata":[{"ratingKey":"100","type":"show","title":"S","Country":[{"tag":"United States of America"}]}]}}"""
                : """
                  {"MediaContainer":{"Metadata":[{"ratingKey":"7","type":"episode","title":"E","grandparentRatingKey":"100","Media":[{"width":3840,"Part":[{"id":5,"key":"/x.mkv","Stream":[
                  {"id":1,"streamType":2,"index":1,"language":"Italiano","languageTag":"it","languageCode":"ita","selected":true},
                  {"id":2,"streamType":2,"index":2,"language":"English","languageTag":"en","languageCode":"eng"},
                  {"id":3,"streamType":3,"index":3,"languageTag":"it","forced":true,"selected":true}]}]}]}]}}
                  """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task ASeriesKeepsTheLanguageOfOneEpisode()
    {
        var plex = new Series();
        var kept = new Dictionary<string, string>();
        var server = new PlexServer(new HttpClient(plex), "client", "http://plex.test", "token") { ChosenLanguage = t => kept.GetValueOrDefault(t), LanguageChosen = (t, l) => kept[t] = l };
        System.Globalization.CultureInfo.CurrentUICulture = new("en-US"); // Only in this test.

        var one = (await server.GetItemAsync("7"))!;
        var c = MediaChoice.Best(one)!;
        Assert.Equal("2", c.CurrentAudio!.Id);
        Assert.Null(c.CurrentSubtitle); // The Italian lines for what isn't in Italian.
        await server.GetItemAsync("8");
        Assert.Single(plex.Asked, a => a.Contains("/metadata/100", StringComparison.Ordinal)); // The country is asked once.
        Assert.DoesNotContain(plex.Asked, a => a.StartsWith("PUT", StringComparison.Ordinal));

        await server.SelectAudioAsync(one, c.Part, c.Audio[0]);
        Assert.Contains("PUT /library/parts/5?audioStreamID=1", plex.Asked);
        Assert.Equal("it", kept["100"]);
        Assert.Equal("1", MediaChoice.Best((await server.GetItemAsync("8"))!)!.CurrentAudio!.Id);
    }
}
