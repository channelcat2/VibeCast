using System.Text.Json;
using System.Text.Json.Nodes;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class ViewerTests
{
    private sealed class Sample
    {
        public string? Screen { get; set; } = "big";
        [Personal] public string? Token { get; set; }
        [Personal] public bool Sounds { get; set; } = true;
        [Personal] public List<string> Rows { get; set; } = [];
        [Personal] public int? Skip { get; set; } = 10;
    }

    [Fact]
    public void Each_one_gets_back_what_was_theirs()
    {
        var s = new Sample { Screen = "small", Token = "a", Sounds = false, Rows = ["x", "y"], Skip = null };
        // As it is kept in the file.
        var kept = JsonSerializer.Deserialize<JsonObject>(Personal.Take(s).ToJsonString())!;
        Assert.False(kept.ContainsKey(nameof(Sample.Screen)));
        Personal.Put(s, null);
        Assert.Equal((null, true, 0, 10, "small"), (s.Token, s.Sounds, s.Rows.Count, s.Skip, s.Screen));
        s.Rows.Add("z");
        Personal.Put(s, kept);
        Assert.Equal(("a", false, "x,y", (int?)null, "small"), (s.Token, s.Sounds, string.Join(',', s.Rows), s.Skip, s.Screen));
    }

    /// <summary>In the file the first one's are always where they were before there were profiles.</summary>
    [Fact]
    public void A_file_has_the_first_ones_in_their_old_places()
    {
        const string text = """{"Screen":"big","Token":"b","Sounds":false,"Viewers":[{"Id":"main","Kept":{"Token":"a","Rows":["x"]}},{"Id":"b1","Kept":null}]}""";
        var whole = JsonNode.Parse(text)!.AsObject();
        Personal.Turn<Sample>(whole, "b1", Viewer.First);
        Assert.Equal("""{"Screen":"big","Viewers":[{"Id":"main","Kept":null},{"Id":"b1","Kept":{"Token":"b","Sounds":false}}],"Token":"a","Rows":["x"]}""", whole.ToJsonString());
        Personal.Turn<Sample>(whole, Viewer.First, "b1");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(text), whole));
        Personal.Turn<Sample>(whole, "b1", "gone");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(text), whole));
    }

    [Fact]
    public void What_cannot_be_read_starts_anew()
    {
        var s = new Sample { Token = "of somebody else", Sounds = false };
        Personal.Put(s, new JsonObject { ["Sounds"] = "loud", ["Rows"] = null, ["Token"] = "b" });
        Assert.Equal(("b", true, 0), (s.Token, s.Sounds, s.Rows.Count));
    }

    [Fact]
    public void Only_a_sign_in_of_their_own_has_a_browser_of_its_own()
    {
        Assert.Null(new Viewer { Id = Viewer.First, Own = ["netflix"] }.Browser("netflix"));
        var b = new Viewer { Id = "b1", Own = ["netflix"] };
        Assert.Equal(("viewer-b1", null), (b.Browser("netflix"), b.Browser("youtube")));
    }

    private static readonly Viewer Ann = new() { Id = Viewer.First, Person = "ann", PersonOn = "S" }, Ben = new() { Id = "b", Person = "ben", PersonOn = "S" }, New = new() { Id = "c" }, Before = new() { Id = Viewer.First };
    private static ServerState State(string? me, params string[] mine) =>
        JsonSerializer.Deserialize<ServerState>(JsonSerializer.Serialize(new { Me = me, Mine = mine, People = new[] { new { Id = "ann", Name = "Ann", Avatar = "fox", Colour = 0 }, new { Id = "ben", Name = "Ben", Avatar = "fox", Colour = 0 } } }))!;

    [Fact]
    public void The_server_has_whoever_watches()
    {
        PersonStep Next(Viewer now, string? me, bool chosen = false, string server = "S", params string[] mine) => Persons.Next(now, [Ann, Ben, New], State(me, mine), server, chosen);
        Assert.Equal(PersonStep.None, Next(Ann, "ann", mine: ["ann", "ben"]));
        Assert.Equal(PersonStep.Use, Next(Ben, "ann", mine: ["ann", "ben"]));
        Assert.Equal(PersonStep.Nobody, Next(New, "ann", mine: ["ann"])); // First nobody is here, and then they are added.
        Assert.Equal(PersonStep.Add, Next(New, null, mine: ["ann"]));
        Assert.Equal(PersonStep.Nobody, Next(Ben, "ann", mine: ["ann"])); // Taken off the server.
        Assert.Equal(PersonStep.None, Next(Ben, null, mine: ["ann"]));
        Assert.Equal(PersonStep.Bind, Next(New, "ann", chosen: true, mine: ["ann"]));
        Assert.Equal(PersonStep.Bind, Persons.Next(Before, [Before, New], State("ann", "ann"), "S", false)); // Whoever was here before.
        Assert.Equal(PersonStep.Nobody, Persons.Next(Before, [Before, Ben], State("ben", "ben"), "S", false));
        Assert.Equal(PersonStep.Add, Next(Ben, null, server: "T", mine: []));
    }
}
