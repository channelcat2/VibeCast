using Xunit;
using VibeCast.RemoteHelper;

namespace VibeCast.Tests;

/// <summary>The packets are what Windows reported for a real Chromecast remote, firmware 26.8.</summary>
public class RemoteHelperTests
{
    private const string Caps = "10-20-11-00-0D-00-04-00-1B-2F-00-0B-01-00-02-03-00-A0-01-00-1A", Press = "10-20-08-00-04-00-04-00-1B-46-00-";
    private readonly List<string> _said = [];
    private readonly Packets _packets;
    public RemoteHelperTests() => _packets = new Packets(_said.Add);

    private void Got(byte kind, string hex, long now = 1000) => _packets.Read(kind, Convert.FromHexString(hex.Replace("-", "")), now);
    private void Greet() { _packets.Expect(0x3B, 0x48, 900); Got(3, Caps); }

    [Fact]
    public void Passes_on_the_buttons_of_a_remote_that_answered()
    {
        Greet();
        Got(3, Press + "03");
        Got(3, Press + "00");
        Assert.Equal(["found 010 1", "button 010 03", "button 010 00"], _said);
    }

    [Fact]
    public void Says_nothing_about_a_device_that_did_not_answer()
    {
        Got(3, Press + "03"); // Nobody was greeted.
        Got(3, Caps);
        _packets.Expect(0x3B, 0x48, 900);
        Got(3, Press + "03");
        Got(3, Caps, 900 + 5001); // Too late to be the answer.
        Got(3, Press + "03", 6000);
        Assert.Empty(_said);
    }

    [Fact]
    public void Another_device_stays_private_while_a_remote_is_followed()
    {
        Greet();
        _said.Clear();
        Got(3, "11-20-08-00-04-00-04-00-1B-46-00-03"); // Another connection.
        Got(3, "10-20-08-00-04-00-04-00-1B-2C-00-03"); // Sound, or the battery.
        Got(3, "10-20-0F-00-0B-00-04-00-1B-46-00-02-00-04-00-00-00-00-00"); // What a keyboard sends for a capital A.
        Assert.Empty(_said);
    }

    [Theory]
    [InlineData("05-04-00-10-00-08")] // Ended.
    [InlineData("3E-13-01-00-10-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00")] // The number now belongs to a new one.
    public void Forgets_a_connection_that_is_over(string happened)
    {
        Greet();
        Got(2, happened);
        Got(3, Press + "03");
        Assert.Equal(["found 010 1", "lost 010"], _said);
    }

    [Fact]
    public void Says_once_that_Windows_hides_the_presses()
    {
        Greet();
        Got(3, Press.TrimEnd('-'));
        Got(3, Press.TrimEnd('-'));
        Got(3, Press + "07");
        Assert.Equal(["found 010 1", "hidden 010", "button 010 07"], _said);
    }

    [Fact]
    public void Tells_the_next_VibeCast_which_remotes_it_follows()
    {
        Got(2, Begun("10-00", "01-02-03-04-05-06"));
        Assert.Empty(_packets.Followed());
        _packets.Expect(0x3B, 0x48, 900, "0a0b");
        Got(3, Caps);
        Assert.Equal(["found 010 1 0a0b"], _packets.Followed());
        Got(2, Ended, 2000);
        Assert.Empty(_packets.Followed());
        Got(2, Begun("11-00", "01-02-03-04-05-06"), 3000);
        Assert.Equal(["found 011 1 0a0b"], _packets.Followed());
        _packets.Forget();
        Assert.Empty(_packets.Followed());
    }

    [Fact]
    public void Greeting_a_remote_that_is_followed_keeps_its_number()
    {
        Greet();
        Greet();
        Assert.Equal(["found 010 1"], _packets.Followed());
        Assert.Equal(["found 010 1", "found 010 1"], _said);
    }

    [Fact]
    public void A_remote_it_remembers_is_followed_from_its_first_press_after_a_restart()
    {
        var keep = new Keep(new Stored());
        var before = new Packets(_ => { }, keep.Add);
        void Told(byte kind, string hex, long now) => before.Read(kind, Convert.FromHexString(hex.Replace("-", "")), now);
        Told(2, Begun("10-00", "01-02-03-04-05-06"), 800);
        before.Expect(0x3B, 0x48, 900, "0a0b0c0d0e0f");
        Told(3, Caps, 1000);

        foreach (var r in keep.Remotes) _packets.Remember(r);
        Got(2, Begun("11-00", "01-02-03-04-05-06"));
        Got(3, Press.Replace("10-20", "11-20") + "0A");
        Assert.Equal(["found 011 1 0a0b0c0d0e0f", "button 011 0A"], _said);
        Assert.True(Packets.IsHome(_said[1]));

        _said.Clear();
        keep.Forget("0a0b0c0d0e0f");
        _packets.Drop("0a0b0c0d0e0f");
        Got(3, Press.Replace("10-20", "11-20") + "0A");
        Got(2, Begun("11-00", "01-02-03-04-05-06"));
        Got(3, Press.Replace("10-20", "11-20") + "0A");
        Assert.Empty(keep.Remotes);
        Assert.Equal(["lost 011"], _said);
    }

    [Fact]
    public void Learns_a_remote_that_was_connected_before_it_listened()
    {
        var keep = new Keep(new Stored());
        var packets = new Packets(_said.Add, keep.Add);
        void Told(byte kind, string hex) => packets.Read(kind, Convert.FromHexString(hex.Replace("-", "")), 1000);
        packets.Expect(0x3B, 0x48, 900, "060504030201");
        Told(3, Caps);
        Assert.Equal("060504030201", Assert.Single(keep.Remotes).Address);
        Told(2, Ended);
        Told(2, Begun("11-00", "01-02-03-04-05-06"));
        Told(3, Press.Replace("10-20", "11-20") + "0A");
        Assert.Equal("button 011 0A", _said[^1]);
    }

    [Theory]
    [InlineData("button 010 0A", true)]
    [InlineData("button 010 0A00000000000000", true)]
    [InlineData("button 010 2302", true)]
    [InlineData("button 010 00", false)]
    [InlineData("button 010 0B", false)]
    [InlineData("button 010 2402", false)]
    [InlineData("found 00A 1", false)]
    public void Knows_the_Home_button(string line, bool home) => Assert.Equal(home, Packets.IsHome(line));

    [Fact]
    public void Remembers_only_a_whole_address()
    {
        var keep = new Keep(new Stored());
        keep.Add(new KnownRemote { Address = "00-01", First = 1, Last = 2, Label = "0" }); // Would let every device wake the PC.
        Assert.Empty(keep.Remotes);
        keep.AddChanged(@"USB\ROOT_HUB30\5&1");
        Assert.Equal([@"USB\ROOT_HUB30\5&1"], keep.Changed);
        Assert.False(keep.Starts);
        keep.Starts = true;
        Assert.True(keep.Starts);
    }

    private sealed class Stored : IStore
    {
        private readonly Dictionary<string, string> _all = [];
        public string? Read(string name) => _all.GetValueOrDefault(name);
        public void Write(string name, string? value) { if (value is null) _all.Remove(name); else _all[name] = value; }
        public IEnumerable<string> Names => [.. _all.Keys];
    }

    private const string Ended = "05-04-00-10-00-08";
    private static string Begun(string connection, string address) => $"3E-13-01-00-{connection}-00-00-{address}-18-00-00-00-48-00-00";

    [Fact]
    public void Follows_a_remote_that_comes_back_from_its_first_press_on()
    {
        Got(2, Begun("10-00", "01-02-03-04-05-06"));
        Greet();
        Got(2, Ended, 60000);
        Got(2, Begun("11-00", "01-02-03-04-05-06"), 90000);
        Got(3, Press.Replace("10-20", "11-20") + "04", 90050); // Long before it could be greeted.
        Got(2, Begun("12-00", "01-02-03-04-05-07"), 90100); // Somebody else.
        Got(3, Press.Replace("10-20", "12-20") + "05", 90150);
        Assert.Equal(["found 010 1", "lost 010", "found 011 1", "button 011 04"], _said);
    }

    [Fact]
    public void Keeps_the_press_that_came_before_the_answer()
    {
        _packets.Expect(0x3B, 0x48, 100);
        Got(3, Press + "03", 1000); // Too long ago.
        Got(3, "11-20-08-00-04-00-04-00-1B-46-00-05", 3900); // Another connection, which never answers.
        Got(3, Press + "04", 4000);
        Got(3, Press + "00", 4100);
        _packets.Expect(0x3B, 0x48, 4200);
        Got(3, Caps, 4300);
        Assert.Equal(["found 010 1", "button 010 04", "button 010 00"], _said);
    }

    [Fact]
    public void A_connection_that_failed_changes_nothing()
    {
        Greet();
        Got(2, Begun("10-00", "01-02-03-04-05-06").Replace("3E-13-01-00", "3E-13-01-02"));
        Got(3, Press + "03");
        Assert.Equal(["found 010 1", "button 010 03"], _said);
    }

    [Theory]
    [InlineData("")]
    [InlineData("10")]
    [InlineData("10-20-08-00-00-00-04-00-1B-46-00-03")]
    [InlineData("10-10-08-00-04-00-04-00-1B-46-00-03")] // The rest of a longer message.
    [InlineData("10-20-08-00-04-00-05-00-1B-46-00-03")] // Not about attributes.
    public void Skips_what_is_no_press(string hex)
    {
        Greet();
        _said.Clear();
        Got(3, hex);
        Got(2, hex);
        Assert.Empty(_said);
    }
}
