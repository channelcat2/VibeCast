using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class KnownTitlesTests
{
    [Theory]
    [InlineData("plex://movie/5d776825880197001ec90a41", true)] [InlineData("plex://show/5d9c086c46115600200aa2fe", true)] [InlineData("plex://episode/5d9c1276", true)]
    [InlineData("com.plexapp.agents.imdb://tt0298148?lang=en", true)] [InlineData("com.plexapp.agents.thetvdb://121361/1/2?lang=en", true)]
    [InlineData("local://4711", false)] [InlineData("com.plexapp.agents.none://4711?lang=xn", false)] [InlineData("tv.plex.agents.none://4711", false)]
    [InlineData("com.plexapp.agents.", false)] [InlineData("plex://", false)] [InlineData("", false)] [InlineData(null, false)]
    public void Only_a_title_of_a_catalogue_is_known(string? guid, bool known) => Assert.Equal(known, KnownTitles.Is(new() { GuidUri = guid }));

    [Theory]
    [InlineData("tv.plex.agents.movie", true)] [InlineData("tv.plex.agents.series", true)] [InlineData("com.plexapp.agents.themoviedb", true)]
    [InlineData("tv.plex.agents.none", false)] [InlineData("com.plexapp.agents.none", false)] [InlineData("com.example.agents.own", false)] [InlineData(null, false)]
    public void Personal_libraries_stay_out(string? agent, bool has) =>
        Assert.Equal(has, KnownTitles.Has(JsonSerializer.Deserialize<PlexDirectory>(JsonSerializer.Serialize(new { agent }), new JsonSerializerOptions(JsonSerializerDefaults.Web))!));
}
