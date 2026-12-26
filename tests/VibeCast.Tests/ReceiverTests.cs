using System.Net;
using System.Text.Json;
using DemoReceivers;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Against pretended receivers on this PC. Nothing here reaches the network.</summary>
public class ReceiverTests
{
    private static readonly IPAddress Here = IPAddress.Loopback;

    /// <summary>As the app does it: hears, and sends what a press gives.</summary>
    private sealed class Talk : IDisposable
    {
        private readonly ReceiverLink _link;
        public ReceiverVolume Volume { get; }
        public Talk(string kind, int port, string page = "")
        {
            var k = ReceiverKind.Of(kind)!;
            Volume = new(k);
            _link = ReceiverLink.Open(new("", "", "127.0.0.1", port, "", kind, page), k, m => { lock (Volume) if (k.Read(m) is { } s) Volume.Read(s, Environment.TickCount64); });
        }
        public bool Busy => _link.Busy;
        public void Ask() => _link.Ask(Volume.Kind.Ask);
        public void Turn(int way, double step, double limit) { lock (Volume) _link.Send(Volume.Turn(way, step, limit, Environment.TickCount64)); }
        public void Mute() { lock (Volume) _link.Send(Volume.ToggleMute(Environment.TickCount64)); }
        public void Send(string? m) => _link.Send([m!]);
        /// <summary>Asks until it is so. The limit only matters when it never is.</summary>
        public async Task Until(Func<bool> so)
        {
            for (var end = Environment.TickCount64 + 60000; ; await Task.Delay(20))
            {
                lock (Volume) if (so()) return;
                Assert.True(Environment.TickCount64 < end, "It never came.");
                Ask();
            }
        }
        public void Dispose() => _link.Dispose();
    }

    [Theory]
    [InlineData("MV80", 0.0)]
    [InlineData("MV98", 18.0)]
    [InlineData("MV805", 0.5)]
    [InlineData("MV795", -0.5)]
    [InlineData("MV005", -79.5)]
    [InlineData("MV00", -80.0)]
    public void Reads_the_volume_of_a_Denon(string sent, double db) => Assert.Equal(db, new DenonKind().Read(sent)!.Value.Level);

    [Theory]
    [InlineData("MVMAX 98")]
    [InlineData("CVFL 50")]
    [InlineData("MV")]
    [InlineData("")]
    public void Ignores_what_is_not_the_volume_of_a_Denon(string sent) => Assert.Null(new DenonKind().Read(sent));

    [Theory]
    [InlineData("VOL161", 0.0)]
    [InlineData("VOL185", 12.0)]
    [InlineData("VOL061", -50.0)]
    [InlineData("VOL000", -80.0)]
    public void Reads_the_volume_of_a_Pioneer(string sent, double db) => Assert.Equal(db, new PioneerKind().Read(sent)!.Value.Level);

    [Fact]
    public void With_a_Pioneer_zero_is_on()
    {
        Assert.True(new PioneerKind().Read("PWR0")!.Value.On);
        Assert.False(new PioneerKind().Read("PWR1")!.Value.On);
        Assert.True(new PioneerKind().Read("MUT0")!.Value.Muted);
        Assert.Null(new PioneerKind().Read("E04"));
    }

    [Fact]
    public void Reads_the_volume_of_an_Onkyo()
    {
        Assert.Equal(50, new OnkyoKind().Read("MVL32")!.Value.Level);
        Assert.Null(new OnkyoKind().Read("MVLN/A"));
    }

    [Fact]
    public async Task Turns_a_Denon()
    {
        using var it = new FakeDenon(Here);
        using var t = new Talk("denon", it.Port);
        await t.Until(() => t.Volume.Level == -30 && t.Volume.Input == "BD" && t.Volume.On == true);
        t.Turn(1, 1, 0);
        await t.Until(() => it.Volume == 102 && !t.Busy);
        Assert.Equal(-29, t.Volume.Level);
        t.Mute();
        await t.Until(() => it.Muted && !t.Busy);
        t.Turn(-1, 0.5, 0);
        await t.Until(() => !it.Muted && it.Volume == 101 && !t.Busy);
        it.Knob(60); // Somebody turned it by hand.
        await t.Until(() => t.Volume.Level == -50);
        t.Send(t.Volume.Kind.Input("SAT/CBL"));
        t.Send(t.Volume.Kind.Sound("PURE DIRECT"));
        await t.Until(() => t.Volume is { Input: "SAT/CBL", Sound: "PURE DIRECT" });
        t.Send(t.Volume.Kind.Power(false));
        await t.Until(() => t.Volume.On == false);
        // Never told a number, and never faster than the document allows.
        Assert.DoesNotContain(it.Texts, m => m.StartsWith("MV") && m is not ("MV?" or "MVUP" or "MVDOWN"));
        Assert.True(it.Heard[^1].At - it.Heard[0].At >= 45 * (it.Heard.Count - 1), "Too fast.");
    }

    [Fact]
    public async Task Connects_again_and_forgets_old_presses()
    {
        using var it = new FakeDenon(Here);
        using var t = new Talk("denon", it.Port);
        await t.Until(() => t.Volume.Level == -30);
        it.Drop();
        it.Volume = 120;
        await t.Until(() => t.Volume.Level == -20);
        Assert.DoesNotContain("MVUP", it.Texts);
    }

    [Fact]
    public async Task Turns_an_Onkyo_and_stops_at_the_limit_even_with_larger_steps()
    {
        using var it = new FakeOnkyo(Here) { Step = 2 };
        using var t = new Talk("onkyo", it.Port);
        await t.Until(() => t.Volume.Level == 40 && t.Volume.On == true);
        for (var i = 0; i < 40; i++)
        {
            t.Turn(1, 1, 50);
            await t.Until(() => !t.Busy);
            var now = it.Volume;
            await t.Until(() => t.Volume.Level >= now);
        }
        Assert.InRange(it.Volume, 48, 51);
        t.Send(t.Volume.Kind.Power(false));
        await t.Until(() => t.Volume.On == false);
    }

    [Fact]
    public async Task Turns_an_older_Pioneer_after_waking_it()
    {
        using var it = new FakePioneer(Here);
        using var t = new Talk("pioneer", it.Port);
        await t.Until(() => t.Volume.Level == -40 && t.Volume.Input == "19");
        Assert.Equal("", it.Texts[0]);
        t.Turn(-1, 1, 0);
        await t.Until(() => it.Volume == 79);
        t.Send(t.Volume.Kind.Input("25"));
        await t.Until(() => t.Volume.Input == "25");
    }

    /// <summary>Somebody asks in the very moment in which it connects. The message that only wakes it up still goes first.</summary>
    [Fact]
    public async Task Wakes_an_older_Pioneer_before_any_question()
    {
        for (var i = 0; i < 40; i++)
        {
            using var it = new FakePioneer(Here);
            using var t = new Talk("pioneer", it.Port);
            for (var end = Environment.TickCount64 + 60000; it.Texts.Length == 0; t.Ask()) Assert.True(Environment.TickCount64 < end, "It never came.");
            Assert.Equal("", it.Texts[0]);
            await Task.Yield();
        }
    }

    [Theory]
    [InlineData("1.17", true)]
    [InlineData("2.05", true)]
    [InlineData("1.9", false)]
    [InlineData("1.0", false)]
    public async Task Turns_a_Yamaha(string version, bool steps)
    {
        using var it = new FakeYamaha(Here) { Version = version };
        using var t = new Talk("yamaha", it.Port);
        await t.Until(() => t.Volume.Level == 60 && t.Volume.Kind.Inputs.Count == 4);
        Assert.Equal("37%", t.Volume.Words);
        Assert.Equal("HDMI 1", t.Volume.Kind.Inputs[0].Name);
        it.Volume = 20; // By hand, and VibeCast hasn't heard of it yet.
        t.Turn(1, 3, 128);
        await t.Until(() => !t.Busy && it.Volume != 20);
        Assert.Equal(23, it.Volume);
        Assert.Equal(steps, it.Texts.Any(m => m == "main/setVolume?volume=up&step=3"));
        t.Mute();
        t.Send(t.Volume.Kind.Sound("sci-fi"));
        await t.Until(() => it.Muted && t.Volume.Sound == "sci-fi");
    }

    [Fact]
    public void A_level_above_what_was_thought_counts_at_once()
    {
        var v = new ReceiverVolume(new OnkyoKind());
        v.Read(new(40, false, true), 0);
        v.Turn(1, 1, 50, 1000);
        v.Read(new(44, null, null), 1010);
        Assert.Equal(44, v.Level);
        v.Turn(-1, 1, 50, 1100);
        v.Read(new(44, null, null), 1110); // From before the press down.
        Assert.Equal(43, v.Level);
    }

    [Fact]
    public void A_press_only_goes_as_far_as_whole_steps_fit()
    {
        var v = new ReceiverVolume(new DenonKind());
        v.Read(new(-0.5, false, true), 0);
        Assert.Equal(["MVUP"], v.Turn(1, 2, 0, 1000));
        Assert.Empty(v.Turn(1, 2, 0, 2000));
        Assert.True(v.AtLimit);
    }

    // ---- Finding them ----

    [Theory]
    [InlineData("Denon", "*AVR-X2100W", "Denon AVR-X2100W", "denon")]
    [InlineData("Marantz", "Marantz SR6010", "Marantz SR6010", "denon")]
    [InlineData("PIONEER CORPORATION", "VSX-1120", "Pioneer VSX-1120", "pioneer")]
    public void Reads_the_page_of_a_receiver(string maker, string model, string title, string kind)
    {
        var r = ReceiverSearch.ReadPage($"<root xmlns=\"urn:schemas-upnp-org:device-1-0\"><device><manufacturer>{maker}</manufacturer><modelName>{model}</modelName></device></root>", "10.0.0.9")!;
        Assert.Equal((title, kind), (r.Title, r.Kind));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>")]
    [InlineData("<!DOCTYPE a [<!ENTITY b \"c\">]><root/>")]
    [InlineData("<root><device><manufacturer>Denon</manufacturer></device></root>")]
    public void Reads_nothing_from_other_pages(string page) => Assert.Null(ReceiverSearch.ReadPage(page, "10.0.0.9"));

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // Only the standard.
    public async Task Turns_a_speaker(bool steps)
    {
        using var it = new FakeSpeaker(Here, "Sonos, Inc.", "Sonos Beam", "Cinema", steps) { Highest = 50 };
        using var t = new Talk("upnp", it.Port, it.Path);
        await t.Until(() => t.Volume.Level == 30 && t.Volume.Highest == 50);
        Assert.Equal("60%", t.Volume.Words);
        it.Volume = 20; // By hand, and VibeCast hasn't heard of it yet.
        t.Turn(1, 3, 40);
        await t.Until(() => !t.Busy);
        Assert.Equal(23, it.Volume);
        Assert.Contains(steps ? "SetRelativeVolume 3" : "SetVolume 23", it.Texts);
        t.Mute();
        await t.Until(() => it.Muted);
    }

    [Theory]
    [InlineData("LG Electronics", "LG")] [InlineData("Sony Corporation", "Sony")] [InlineData("Samsung Electronics", "Samsung")] [InlineData("Bose Corporation", "Bose")] [InlineData("Bluesound", "Bluesound")]
    public void Brands_are_named_as_people_know_them(string maker, string brand) => Assert.Equal(brand, ReceiverSearch.ReadOther(About(maker, "/c", "/d"), new("http://10.0.0.9:80/p.xml"))!.Brand);

    [Theory]
    [InlineData("http://10.0.0.8/c", "/d")] [InlineData("/c", "http://10.0.0.8/d")] [InlineData("https://10.0.0.9/c", "/d")]
    public void Nothing_is_sent_to_another_address(string control, string about) => Assert.Null(ReceiverSearch.ReadOther(About("Sly", control, about), new("http://10.0.0.9:80/p.xml")));

    private static string About(string maker, string control, string about) => $"<root><device><manufacturer>{maker}</manufacturer><modelName>One</modelName><friendlyName>Den</friendlyName><serviceList><service><serviceType>urn:schemas-upnp-org:service:RenderingControl:1</serviceType><controlURL>{control}</controlURL><SCPDURL>{about}</SCPDURL></service></serviceList></device></root>";

    [Fact]
    public void Packets_are_found_wherever_they_begin()
    {
        var framing = new Packets();
        byte[] all = [.. "xISC"u8, .. Packets.Pack("!1MVL32\x1a\r\n"), .. Packets.Pack("!1PWR01\x1a")];
        for (var cut = 0; cut <= all.Length; cut++)
        {
            var (got, rest) = (new List<string>(), Array.Empty<byte>());
            foreach (var part in new[] { all[..cut], all[cut..] })
            {
                rest = [.. rest, .. part];
                while (rest.Length > 0 && framing.Next(rest) is { Bytes: > 0 } next) { if (next.Message is { } m) got.Add(m); rest = rest[next.Bytes..]; }
            }
            Assert.Equal(["MVL32", "PWR01"], got);
        }
    }

    /// <summary>What was saved before there were others.</summary>
    [Fact]
    public void An_Emotiva_from_before_stays_one()
    {
        var r = JsonSerializer.Deserialize<ReceiverInfo>("""{"Model":"XMC-2","Name":"Cinema","Address":"10.0.0.9","Port":7002,"Title":"Emotiva XMC-2"}""")!;
        Assert.Equal(new ReceiverInfo("XMC-2", "Cinema", "10.0.0.9", 7002), r);
        Assert.Equal("Emotiva XMC-2", r.Title);
    }
}

/// <summary>Finding them, in a class of its own so that it runs beside the others.</summary>
public class ReceiverSearchTests
{
    /// <summary>Windows asks the person about the firewall when a test listens on the network.</summary>
    [Fact]
    public void Only_this_PC_is_heard_when_all_are_pretended_on_it()
    {
        static IPAddress At(params IPAddress[] to) { using var s = UdpLink.Bind(0, to); return ((IPEndPoint)s.LocalEndPoint!).Address; }
        Assert.Equal(Here, At(Here, IPAddress.Parse("127.0.0.21")));
        Assert.Equal(Here, At());
        Assert.Equal(IPAddress.Any, At(Here, IPAddress.Parse("10.0.0.9")));
    }

    private static readonly IPAddress Here = IPAddress.Loopback;
    private static async Task<IReadOnlyList<ReceiverInfo>> Find(int upnp = 9, int onkyo = 9) => (await ReceiverSearch.Find(_ => { }, [Here], upnp, onkyo)).Found;

    [Fact]
    public async Task Finds_an_Onkyo_by_its_model()
    {
        using var it = new FakeOnkyo(Here);
        Assert.Equal(new ReceiverInfo("TX-NR609", "", "127.0.0.1", it.Port, "Onkyo", "onkyo"), Assert.Single(await Find(onkyo: it.AskPort)));
    }

    [Fact]
    public async Task Finds_an_Integra_and_a_newer_Pioneer()
    {
        using (var it = new FakeOnkyo(Here, model: "DTR-40.5")) Assert.Equal("Integra DTR-40.5", Assert.Single(await Find(onkyo: it.AskPort)).Title);
        using (var it = new FakeOnkyo(Here, model: "VSX-932", hears: 'p')) Assert.Equal("Pioneer VSX-932", Assert.Single(await Find(onkyo: it.AskPort)).Title);
    }

    [Fact]
    public async Task Finds_a_Yamaha_with_its_port()
    {
        using var it = new FakeUpnp(Here, "Yamaha Corporation", "RX-V479", "Den", FakeUpnp.Yamaha(Here, 8012));
        Assert.Equal(new ReceiverInfo("RX-V479", "Den", "127.0.0.1", 8012, "Yamaha", "yamaha"), Assert.Single(await Find(it.Port)));
    }

    [Fact]
    public async Task Leaves_out_other_devices_and_pages_elsewhere()
    {
        // Beside each other, for a search that finds nothing takes its whole time.
        using var tv = new FakeUpnp(Here, "Samsung", "QN90", "TV");
        using var sly = new FakeUpnp(Here, "Yamaha Corporation", "RX-V479", "Den", FakeUpnp.Yamaha(Here, 80), elsewhere: "http://127.0.0.9:1/desc.xml");
        Assert.All(await Task.WhenAll(Find(tv.Port), Find(sly.Port)), Assert.Empty);
    }

    [Fact]
    public async Task Finds_speakers_that_have_a_volume()
    {
        using var it = new FakeSpeaker(Here, "Sonos, Inc.", "Sonos Beam", "Cinema", true);
        using var u = new FakeUpnp(Here, "", "", "", elsewhere: it.Page);
        using var without = new FakeSpeaker(Here, "Sonos, Inc.", "Sonos Beam", "Cinema", true) { HasVolume = false };
        using var u2 = new FakeUpnp(Here, "", "", "", elsewhere: without.Page);
        var nothing = Find(u2.Port); // Beside the other, for it takes its whole time.
        var r = Assert.Single(await Find(u.Port));
        Assert.Equal(new ReceiverInfo("Sonos Beam", "Cinema", "127.0.0.1", it.Port, "Sonos", "upnp", it.Path), r);
        Assert.Equal("Sonos Beam", r.Title);
        Assert.Empty(await nothing);
    }

    [Fact]
    public async Task Finds_two_speakers_at_once()
    {
        var (one, two) = (IPAddress.Parse("127.0.0.21"), IPAddress.Parse("127.0.0.22"));
        using var beam = new FakeSpeaker(one, "Sonos, Inc.", "Sonos Beam", "Cinema", true);
        using var bar = new FakeSpeaker(two, "Sony Corporation", "HT-A7000", "", false);
        using var a = new FakeUpnp(one, "", "", "", elsewhere: beam.Page);
        using var b = new FakeUpnp(two, "", "", "", port: a.Port, elsewhere: bar.Page);
        var told = new List<string>();
        var all = await ReceiverSearch.Find(r => told.Add(r.Model), [one, two], a.Port, 9);
        Assert.Equal(["HT-A7000", "Sonos Beam"], all.Found.Select(r => r.Model).Order());
        Assert.Equal(2, told.Count);
    }
}
