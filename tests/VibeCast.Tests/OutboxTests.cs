using VibeCast.Server;
using Xunit;

namespace VibeCast.Tests;

public sealed class OutboxTests
{
    private static byte[] Whole(byte n) => [Relay.Whole, n];
    private static byte[] Part(byte n) => [Relay.Part, n];
    private static byte[] Sound(byte n) => [3, n];

    private static async Task<List<byte[]>> All(Outbox o)
    {
        var all = new List<byte[]>();
        o.Put([4, 99]);
        while (await o.Take(CancellationToken.None) is { } m && m[1] != 99) all.Add(m);
        return all;
    }

    [Fact]
    public async Task What_comes_in_goes_out_in_order()
    {
        var o = new Outbox();
        foreach (var m in new[] { Whole(0), Sound(1), Part(2), Part(3) }) Assert.False(o.Put(m));
        Assert.Equal([0, 1, 2, 3], (await All(o)).Select(m => (int)m[1]));
    }

    [Fact]
    public async Task A_slow_line_leaves_pictures_out_but_no_sound()
    {
        var o = new Outbox();
        o.Put(Whole(0));
        for (var i = 1; i < Outbox.Pictures; i++) Assert.False(o.Put(Part((byte)i)));
        o.Put(Sound(50));
        Assert.True(o.Put(Part(60))); // Too many wait, so all of them go.
        Assert.True(o.Put(Part(61)));
        Assert.False(o.Put(Whole(70)));
        Assert.False(o.Put(Part(71)));
        Assert.Equal([50, 70, 71], (await All(o)).Select(m => (int)m[1]));
    }

    [Fact]
    public async Task Who_joins_starts_with_a_whole_picture()
    {
        var o = new Outbox(waits: true);
        Assert.True(o.Put(Part(1)));
        Assert.False(o.Put(Whole(2)));
        Assert.Equal([2], (await All(o)).Select(m => (int)m[1]));
    }

    /// <summary>What a watcher sends begins with their number, and the second and third look like pictures by that.</summary>
    [Fact]
    public async Task What_watchers_send_is_never_left_out()
    {
        var o = new Outbox();
        for (var i = 0; i < 40; i++) { o.Pass([Relay.Part, (byte)i]); o.Pass([Relay.Whole, (byte)(i + 40)]); }
        Assert.Equal(80, (await All(o)).Count);
    }
}
