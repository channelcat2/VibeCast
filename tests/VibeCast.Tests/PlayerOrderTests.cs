using System.IO;
using VibeCast.Core;
using VibeCast.Server;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Who is which player in a party, from one game to the next.</summary>
public sealed class PlayerOrderTests : IDisposable
{
    private readonly string _data = Directory.CreateTempSubdirectory("order").FullName;
    private Parties _parties;
    public PlayerOrderTests() => _parties = new(_data);
    public void Dispose() => Directory.Delete(_data, true);

    private void Do(string who, string what, string? id = null, long at = 0, bool on = false, PartyItem? item = null) => Assert.Null(_parties.Do(who, new(what, id, item, at, on), _ => true, true));
    private void Join(string who)
    {
        Do("ann", PartyDo.Invite, who);
        Do(who, PartyDo.Join, Party.Id);
    }
    private void Game(string by = "ann") => Do(by, PartyDo.Play, item: new("", PartyItem.Game, "g", "A game", null, ""));
    private void Film(string by = "ann") => Do(by, PartyDo.Play, item: new("", "youtube", "f", "A film", null, ""));
    private Party Party => _parties.For("ann").Mine ?? _parties.For("ben").Mine!;
    /// <summary>Such as "ann ben cat/1 -dan", with a dot for a place that is free and a minus for who only watches.</summary>
    private string Order()
    {
        var all = Party.Players!;
        var line = Enumerable.Range(0, all.Max(s => s.Player) + 1).Select(i => all.Find(s => s.Player == i) is { } s ? PartySeat.Id(s.Person, s.Index) : ".");
        return string.Join(' ', line.Concat(all.Where(s => s.Player < 0).Select(s => "-" + PartySeat.Id(s.Person, s.Index))));
    }

    private void Three() { Game(); Join("ben"); Join("cat"); }

    [Fact]
    public void It_stays_from_game_to_game_and_with_another_host()
    {
        Three();
        Assert.Equal("ann ben cat", Order());
        Assert.Equal((1, (int?)null), (Party.PlayerOf("ben"), Party.PlayerOf("dan")));
        Film();
        Game();
        Do("ann", PartyDo.Host, "cat");
        Game("cat");
        Assert.Equal("ann ben cat", Order());
    }

    [Fact]
    public void Only_the_host_moves_somebody_and_the_others_move_along()
    {
        Three();
        Do("ann", PartyDo.Seat, "cat", 0);
        Assert.Equal("cat ann ben", Order());
        Do("ann", PartyDo.Seat, "ann", -1);
        Assert.Equal("cat ben -ann", Order());
        Game();
        Assert.Equal("cat ben -ann", Order());
        Do("ann", PartyDo.Seat, "ann", 99);
        Assert.Equal("cat ben ann", Order());
        Assert.Equal(403, _parties.Do("ben", new(PartyDo.Seat, "ben", At: 0), _ => true, true)!.Value.Status);
        Assert.Equal(404, _parties.Do("ann", new(PartyDo.Seat, "dan", At: 0), _ => true, true)!.Value.Status);
        Assert.Equal(404, _parties.Do("ann", new(PartyDo.Seat, "ben/99", At: 0), _ => true, true)!.Value.Status);
    }

    [Fact]
    public void A_place_closes_up_only_when_the_next_game_begins_and_whoever_returns_has_it_again()
    {
        Three();
        Do("ben", PartyDo.Leave);
        Assert.Equal("ann . cat", Order());
        Film();
        Assert.Equal("ann . cat", Order());
        Join("ben"); // Still the same game or film.
        Assert.Equal("ann ben cat", Order());
        Do("ben", PartyDo.Leave);
        Game();
        Assert.Equal("ann cat", Order());
        Join("dan");
        Join("ben");
        Assert.Equal("ann cat dan ben", Order()); // Nobody's number changes in the middle of a game.
        Game();
        Assert.Equal("ann ben cat dan", Order());
    }

    [Fact]
    public void Somebody_who_only_lost_the_connection_keeps_the_place()
    {
        Three();
        var now = DateTime.UtcNow;
        _parties.Look(p => p != "ben", _ => true, now);
        Game();
        Assert.Equal("ann ben cat", Order());
        _parties.Look(p => p != "ben", _ => true, now.AddMinutes(3));
        Game();
        Assert.Equal("ann cat", Order());
    }

    [Fact]
    public void Whoever_has_the_game_tells_of_the_controllers_also_with_another_host()
    {
        Three();
        Do("ann", PartyDo.Host, "ben");
        Do("ann", PartyDo.Pad, "cat/1", on: true);
        Assert.Equal("ann ben cat cat/1", Order());
        Do("ann", PartyDo.Seat, "cat/1", 0);
        Do("ben", PartyDo.Seat, "ben", 0);
        Assert.Equal("ben cat/1 ann cat", Order());
        Assert.Equal(403, _parties.Do("cat", new(PartyDo.Pad, "cat/1"), _ => true, true)!.Value.Status);
        Assert.Equal(403, _parties.Do("cat", new(PartyDo.Seat, "cat", At: 0), _ => true, true)!.Value.Status);
        Assert.Equal(404, _parties.Do("ann", new(PartyDo.Pad, "dan/1", On: true), _ => true, true)!.Value.Status);
        // Only for as long as it is on, and only for that.
        Assert.Equal(403, _parties.Do("ann", new(PartyDo.Lock, On: true), _ => true, true)!.Value.Status);
        Film("ben");
        Assert.Equal(403, _parties.Do("ann", new(PartyDo.Pad, "ann/1", On: true), _ => true, true)!.Value.Status);
    }

    [Fact]
    public void Another_controller_has_a_place_of_its_own_and_keeps_it_while_it_is_off()
    {
        Three();
        Do("ann", PartyDo.Pad, "ann/1", on: true);
        Do("ann", PartyDo.Pad, "ann/1", on: true);
        Assert.Equal("ann ben cat ann/1", Order());
        Do("ann", PartyDo.Seat, "ann/1", 1);
        Do("ann", PartyDo.Pad, "ann/1");
        Assert.Equal("ann ann/1 ben cat", Order());
        Do("ann", PartyDo.Pad, "ann/1", on: true);
        Game();
        Assert.Equal("ann ann/1 ben cat", Order());
        Do("ann", PartyDo.Pad, "ann/1");
        Game();
        Assert.Equal("ann ben cat", Order());
        Do("ann", PartyDo.Pad, "ann/1", on: true);
        Game();
        Assert.Equal("ann ann/1 ben cat", Order());
        Do("ann", PartyDo.Pad, "ann"); // The first one is the person, controller or not.
        Game();
        Assert.Equal("ann ann/1 ben cat", Order());
    }

    [Fact]
    public void A_party_goes_on_when_the_server_starts_again_soon()
    {
        Three();
        Do("ann", PartyDo.Seat, "cat", 0);
        Do("ann", PartyDo.Add, item: new("", "youtube", "f", "A film", null, ""));
        Do("ann", PartyDo.Invite, "dan");
        Do("ann", PartyDo.Lock, on: true);
        Do("ann", PartyDo.Adds, on: false);
        Do("ann", PartyDo.Switches, on: true);
        _parties.Say("ann", new(null, "a secret"), _ => true);
        var before = Party;
        _parties.Save();
        var file = Path.Combine(_data, "parties.json");
        Assert.DoesNotContain("a secret", File.ReadAllText(file));
        _parties = new(_data);
        Assert.Equal("cat ann ben", Order());
        Assert.Equal((before.Id, before.Host, before.Now!.Item, before.Queue[0], true), (Party.Id, Party.Host, Party.Now!.Item, Party.Queue[0], Party.Locked));
        Assert.Equal((false, true), (Party.Adds, Party.Switches));
        Assert.Equal(["g"], _parties.Games);
        Do("dan", PartyDo.Join, before.Id);
        // Whoever doesn't come back is out after a while.
        var now = DateTime.UtcNow;
        _parties.Look(p => p == "ann", _ => true, now);
        _parties.Look(p => p == "ann", _ => true, now.AddMinutes(3));
        Assert.Equal(["ann"], Party.Members);
        // Later, nobody expects it any more.
        _parties.Save();
        File.SetLastWriteTimeUtc(file, now - Parties.Keeps - TimeSpan.FromMinutes(1));
        Assert.False(new Parties(_data).Any);
        Assert.False(File.Exists(file));
        // Nor is a damaged file a reason not to start.
        File.WriteAllText(file, "{");
        Assert.False(new Parties(_data).Any);
    }
}

/// <summary>In which order the people are shown.</summary>
public sealed class CrowdTests
{
    private static Party Of(IEnumerable<string> members, Func<string, int>? player) => new("p", "a", [.. members], [], [], null, false) { Players = player is null ? null : [.. members.Select(m => new PartySeat(m, 0, player(m)))] };
    private static readonly List<string> Few = ["a", "b", "me"], Many = [.. "abcdefghij".Select(c => c.ToString()), "me"];

    [Fact]
    public void An_older_server_knows_no_order_so_this_one_is_first() => Assert.Equal(["me", "a", "b"], Of(Few, null).Shown("me", null, 8));

    [Fact]
    public void Everybody_sees_the_order_of_the_players_and_those_who_watch_are_last() =>
        Assert.Equal(["b", "me", "a"], Of(Few, m => m == "a" ? -1 : m == "b" ? 0 : 1).Shown("me", null, 8));

    [Fact]
    public void With_too_many_to_be_shown_this_one_and_who_has_to_be_seen_are_among_them()
    {
        var all = Of(Many, m => Many.IndexOf(m)).Shown("me", "j", 8);
        Assert.Equal(["a", "b", "c", "d", "e", "f", "j", "me"], all.Take(8));
        Assert.Equal(Many.Order(), all.Order());
    }
}
