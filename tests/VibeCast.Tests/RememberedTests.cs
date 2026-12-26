using Xunit;
using VibeCast.Core;

namespace VibeCast.Tests;

public class RememberedTests
{
    [Fact]
    public void A_long_list_of_games_doesnt_push_out_a_video()
    {
        var all = new Remembered<string>(10);
        var video = "";
        all.Keep("video", id => { video = id; return "a video"; });
        for (var times = 0; times < 3; times++) for (var i = 0; i < 50; i++) all.Keep($"game:{i}", id => $"game {i}", good: true);
        Assert.True(all.TryGetValue(video, out var there));
        Assert.Equal("a video", there);
    }

    [Fact]
    public void The_one_that_was_not_seen_for_the_longest_time_goes_first()
    {
        var all = new Remembered<string>(3);
        Dictionary<string, string> ids = [];
        void Keep(string key) => all.Keep(key, id => { if (ids.TryGetValue(key, out var was)) Assert.Equal(was, id); ids[key] = id; return key; });
        Keep("a"); Keep("b"); Keep("c"); Keep("a"); Keep("d");
        Assert.False(all.TryGetValue(ids["b"], out _));
        Assert.All(new[] { "a", "c", "d" }, k => Assert.True(all.TryGetValue(ids[k], out _)));
    }
}
