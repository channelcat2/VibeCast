using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public sealed class WatchHistoryTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"vibecast-{Guid.NewGuid():N}", "history.json");
    public void Dispose() { if (Directory.Exists(Path.GetDirectoryName(_file))) Directory.Delete(Path.GetDirectoryName(_file)!, true); }

    private static void Take(WatchHistory h, string app, string json, long now) { using var d = JsonDocument.Parse(json); h.Take(app, d.RootElement, now); }
    private const long Now = 10_000_000;

    [Fact]
    public void Keeps_what_was_finished_once_for_each_series()
    {
        var h = new WatchHistory(_file);
        Take(h, "netflix", """{"vibecast":"place","id":"1","title":"Heat","at":9000,"length":9100,"done":true}""", Now);
        Take(h, "netflix", """{"vibecast":"place","id":"21","title":"Dark","at":900,"length":3000,"series":true}""", Now + 10);
        Take(h, "netflix", """{"vibecast":"place","id":"22","title":"Dark","at":900,"length":3000,"series":true}""", Now + 20);
        var kept = new WatchHistory(_file).Titles;
        Assert.Equal(["Dark", "Heat"], kept.Select(t => t.Title));
        Assert.Equal(Now + 20, kept[0].When);
        Assert.All(kept, t => Assert.False(t.Estimated));
    }

    private static ReadPlace? Place(WatchHistory h, string json, long now = Now, string app = "netflix") { using var d = JsonDocument.Parse(json); return h.Place(app, d.RootElement, now); }

    [Fact]
    public void Remembers_how_far_it_read_for_each_profile()
    {
        var h = new WatchHistory(_file);
        Assert.Equal(new ReadPlace(), Place(h, """{"vibecast":"seenat","whose":"A","old":null}"""));
        Assert.Null(h.ReadingWords("netflix", "Netflix", Now));
        Place(h, """{"vibecast":"seenkeep","whose":"A","place":{"last":900,"next":25,"asked":950,"tried":940,"read":1250,"total":4970}}""");
        h = new WatchHistory(_file);
        Assert.Equal(new ReadPlace(900, 25, Asked: 950, Tried: 940, Read: 1250, Total: 4970), Place(h, """{"vibecast":"seenat","whose":"A"}"""));
        Assert.Equal(new ReadPlace(), Place(h, """{"vibecast":"seenat","whose":"B"}"""));
        Assert.Equal("Reading your Netflix watch history: 1,250 of 4,970. It continues while Netflix is open.", h.ReadingWords("netflix", "Netflix", Now));
        Assert.Null(h.Reading("crunchyroll"));
        Assert.Null(Place(h, """{"vibecast":"seenat","whose":"A"}""", app: "youtube"));
        // Without the history it is read again, but a service that wanted its rest still gets it.
        Place(h, """{"vibecast":"seenkeep","whose":"A","place":{"last":900,"next":0,"fails":2,"rest":99000000}}""");
        h.Forget("netflix");
        Assert.Equal(new ReadPlace(Fails: 2, Rest: 99000000), Place(new WatchHistory(_file), """{"vibecast":"seenat","whose":"A"}"""));
    }

    [Fact]
    public void Takes_over_what_older_versions_read()
    {
        var h = new WatchHistory(_file);
        const string old = """{"vibecast":"seenat","whose":"A","old":{"whole":5000,"last":5000,"tried":5000}}""";
        // Its titles are not here, so it does not count.
        Assert.Equal(new ReadPlace(Rest: Now + 2 * 86400000L), Place(h, old));
        Take(h, "netflix", """{"vibecast":"seen","list":[{"id":"1","title":"Heat","when":400}]}""", Now);
        Assert.Equal(new ReadPlace(5000, Tried: 5000, Rest: Now + 2 * 86400000L), Place(h, old.Replace("\"A\"", "\"B\"")));
        Assert.Equal(new ReadPlace(5000, 3, 0, Tried: 5000, Rest: 7000), Place(h, """{"vibecast":"seenat","whose":"C","old":{"last":5000,"back":{"next":3,"until":0},"tried":5000,"fails":0,"rest":7000}}"""));
        Assert.Equal("Heat", new WatchHistory(_file).Titles.Single().Title);
    }

    [Fact]
    public void A_real_time_is_better_than_an_estimated_one()
    {
        var h = new WatchHistory(_file);
        Take(h, "crunchyroll", """{"vibecast":"seen","list":[{"id":"GA","title":"A","series":true},{"id":"GB","title":"B","series":true,"year":2019,"when":500}]}""", Now);
        Assert.Equal((true, false), (h.Titles.Single(t => t.Id == "GA").Estimated, h.Titles.Single(t => t.Id == "GB").Estimated));
        Take(h, "crunchyroll", """{"vibecast":"seen","list":[{"id":"GB","title":"B","series":true},{"id":"GA","title":"A","series":true,"when":400}]}""", Now + 99);
        Assert.Equal(new WatchedTitle("crunchyroll", "GB", "B", 2019, true, 500, false), h.Titles[0]);
        Assert.Equal(new WatchedTitle("crunchyroll", "GA", "A", null, true, 400, false), h.Titles[1]);
    }

    [Theory]
    [InlineData("youtube", """{"vibecast":"place","id":"aaaaaaaaaaa","title":"x","at":100}""")]
    [InlineData("netflix", """{"vibecast":"place","id":"../evil","title":"x","at":100}""")]
    [InlineData("netflix", """{"vibecast":"place","id":"1","title":" ","at":100}""")]
    [InlineData("netflix", """{"vibecast":"place","id":"1","title":"Only opened","at":5}""")]
    [InlineData("netflix", """{"vibecast":"place","id":"1","title":"Found again","at":100,"quiet":true}""")]
    [InlineData("netflix", """{"vibecast":"seen","list":[3,null,"x"]}""")]
    [InlineData("netflix", """{"vibecast":"seen","list":7}""")]
    [InlineData("netflix", """{"vibecast":3}""")]
    [InlineData("netflix", "[]")]
    public void Refuses_what_was_not_watched(string app, string json)
    {
        var h = new WatchHistory(_file);
        Take(h, app, json, Now);
        Assert.Empty(h.Titles);
    }

    [Fact]
    public void Each_profile_has_its_own_and_signing_out_forgets_one_service()
    {
        var h = new WatchHistory(_file);
        var said = 0;
        h.Changed += () => said++;
        h.Add([new("netflix", "1", "Heat", 1995, false, 5, false), new("crunchyroll", "G1", "Bleach", null, true, 6, false)]);
        h.Add(new WatchedTitle("netflix", "1", "Heat", 1995, false, 5, false));
        Assert.Equal(1, said);
        h.Open(Path.Combine(Path.GetDirectoryName(_file)!, "other", "history.json"));
        Assert.Empty(h.Titles);
        h.Open(_file);
        h.Forget("netflix");
        Assert.Equal("Bleach", Assert.Single(h.Titles).Title);
    }

    [Fact]
    public void A_damaged_file_is_an_empty_history()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        File.WriteAllText(_file, """[null,{"App":"netflix"},{"App":"netflix","Id":"1","Title":"Heat","When":5}]""");
        Assert.Equal("Heat", Assert.Single(new WatchHistory(_file).Titles).Title);
        File.WriteAllText(_file, "{");
        Assert.Empty(new WatchHistory(_file).Titles);
    }
}
