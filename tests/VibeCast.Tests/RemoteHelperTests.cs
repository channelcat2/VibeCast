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
        Assert.Equal(["found 010", "button 010 03", "button 010 00"], _said);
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
        Assert.Equal(["found 010", "lost 010"], _said);
    }

    [Fact]
    public void Says_once_that_Windows_hides_the_presses()
    {
        Greet();
        Got(3, Press.TrimEnd('-'));
        Got(3, Press.TrimEnd('-'));
        Got(3, Press + "07");
        Assert.Equal(["found 010", "hidden 010", "button 010 07"], _said);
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
