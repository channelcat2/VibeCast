using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class EmotivaTests
{
    // As a real XMC-2 sent them.
    private const string Found = """
        <?xml version="1.0"?>
        <emotivaTransponder>
          <model>XMC-2</model>
          <dataRevision>1.0</dataRevision>
          <name>Cinema</name>
          <control><version>3.0</version><controlPort>7002</controlPort><notifyPort>7003</notifyPort><keepAlive>7500</keepAlive></control>
        </emotivaTransponder>

        """;
    private static string Update(string volume, string power = "On") => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <emotivaUpdate protocol="3.0">
          <power value="{power}" visible="true" status="ack"/>
          <volume value="{volume}" visible="true" status="ack"/>
          <mute status="nak"/>
        </emotivaUpdate>
        """;

    private static ReceiverVolume At(string volume, string power = "On")
    {
        var v = new ReceiverVolume();
        v.Read(Emotiva.ReadState(Update(volume, power))!.Value, 0);
        return v;
    }

    [Fact]
    public void Reads_who_answered() => Assert.Equal(new ReceiverInfo("XMC-2", "Cinema", "10.0.0.9", 7002), Emotiva.ReadFound(Found + "\0", "10.0.0.9"));

    [Theory]
    [InlineData("-55.0", -55.0, false)]
    [InlineData("+ 1.5", 1.5, false)]
    [InlineData("-40 dB", -40.0, false)]
    [InlineData("Mute", null, true)]
    public void Reads_the_volume(string sent, double? db, bool muted) => Assert.Equal(new ReceiverState(db, muted, true), Emotiva.ReadState(Update(sent)));

    [Fact]
    public void Tells_what_comes_in()
    {
        Assert.Equal("power On, source HDMI 1, audio bitstream PCM 2.0, audio bits nothing", Emotiva.ReadSignal("""
            <?xml version="1.0"?><emotivaUpdate protocol="3.0"><power value="On " status="ack"/><property name="source" value="HDMI 1" status="ack"/>
            <audio_bitstream value="PCM 2.0" status="ack"/><audio_bits value="" status="ack"/></emotivaUpdate>
            """));
        Assert.Null(Emotiva.ReadSignal(Update("-30.0"))); // The usual answer about the volume.
        Assert.Null(Emotiva.ReadSignal("no xml"));
    }

    [Fact]
    public void Reads_the_other_form_of_an_answer() =>
        Assert.Equal(new ReceiverState(-20, false, null), Emotiva.ReadState("<emotivaUpdate><property name=\"volume\" value=\"-20.0\" status=\"ack\"/></emotivaUpdate>"));

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("<emotivaAck><volume status=\"ack\"/></emotivaAck>")]
    [InlineData("<!DOCTYPE a [<!ENTITY b \"c\">]><emotivaUpdate/>")]
    public void Ignores_anything_else(string message)
    {
        Assert.Null(Emotiva.ReadState(message));
        Assert.Null(Emotiva.ReadFound(message, "10.0.0.9"));
    }

    [Fact]
    public void A_press_is_sent_as_a_step()
    {
        var v = At("-55.0");
        Assert.Contains("<volume value=\"0.5\"", Assert.Single(v.Turn(1, 0.5, 0, 1000)));
        Assert.Contains("<volume value=\"-2\"", Assert.Single(v.Turn(-1, 2, 0, 1100)));
        Assert.Equal(-56.5, v.Level);
    }

    [Fact]
    public void Goes_up_to_the_limit_and_no_further()
    {
        var v = At("-1.0");
        Assert.Contains("value=\"1\"", Assert.Single(v.Turn(1, 2, 0, 1000)));
        Assert.Empty(v.Turn(1, 2, 0, 1100));
        Assert.True(v.AtLimit);
        Assert.Equal(0, v.Level);
    }

    [Fact]
    public void Above_the_limit_already_a_press_up_does_not_turn_it_down()
    {
        var v = At("5.0");
        Assert.Empty(v.Turn(1, 1, 0, 1000));
        Assert.Equal(5, v.Level);
        Assert.Single(v.Turn(-1, 1, 0, 1100));
    }

    [Fact]
    public void Nothing_goes_up_before_the_volume_is_known()
    {
        Assert.Empty(new ReceiverVolume().Turn(1, 1, 0, 1000));
        var muted = At("Mute");
        Assert.Contains("mute_off", Assert.Single(muted.Turn(1, 1, 0, 1000))); // Only the mute ends.
    }

    [Fact]
    public void Volume_ends_the_mute_and_goes_on_from_before()
    {
        var v = At("-30.0");
        Assert.Contains("mute_on", Assert.Single(v.ToggleMute(1000)));
        Assert.True(v.Read(Emotiva.ReadState(Update("Mute", "Off"))!.Value, 2000)); // Off as well now.
        v.Read(Emotiva.ReadState(Update("Mute"))!.Value, 3000);
        Assert.Equal(-30, v.Level);
        Assert.Equal(2, v.Turn(-1, 1, 0, 4000).Count);
        Assert.False(v.Muted);
        Assert.Equal(-31, v.Level);
    }

    [Fact]
    public void An_answer_from_before_the_press_does_not_count()
    {
        var v = At("-30.0");
        v.Turn(1, 1, 0, 1000);
        Assert.False(v.Read(Emotiva.ReadState(Update("-30.0"))!.Value, 1100));
        Assert.Equal(-29, v.Level);
        Assert.True(v.Read(Emotiva.ReadState(Update("-30.0"))!.Value, 1000 + ReceiverVolume.SettleMs)); // The press was lost.
        Assert.Equal(-30, v.Level);
    }

    [Fact]
    public void Nothing_is_sent_to_one_that_is_off()
    {
        var v = At("-30.0", "Off");
        Assert.Empty(v.Turn(1, 1, 0, 1000));
        Assert.Empty(v.ToggleMute(1000));
    }
}
