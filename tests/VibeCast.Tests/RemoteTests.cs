using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class RemoteTests
{
    [Theory]
    [InlineData(false, false, RemotePairingAction.Pair)]
    [InlineData(true, false, RemotePairingAction.Repair)]
    [InlineData(true, true, RemotePairingAction.Ignore)]
    public void An_old_disconnected_pairing_is_offered_for_repair(bool paired, bool connected, RemotePairingAction action) =>
        Assert.Equal(action, RemotePairing.For(paired, connected));

    [Theory]
    [InlineData(RemotePairingAction.Repair, true, -30, false)]
    [InlineData(RemotePairingAction.Ignore, true, -30, false)]
    [InlineData(RemotePairingAction.Pair, true, -30, true)]
    [InlineData(RemotePairingAction.Pair, true, -75, false)]
    [InlineData(RemotePairingAction.Pair, false, -30, false)]
    public void Only_a_new_nearby_known_remote_pairs_automatically(RemotePairingAction action, bool known, int signal, bool automatic) =>
        Assert.Equal(automatic, RemotePairing.Automatic(action, known, signal));

    [Fact]
    public void The_buttons_end_where_the_next_service_begins()
    {
        Guid hid = new("00001812-0000-1000-8000-00805f9b34fb"), battery = new("0000180f-0000-1000-8000-00805f9b34fb"), voice = new("ab5e0001-5a21-4f05-bc7d-af01f617b664");
        Assert.Equal((0x3B, 0x48), RemoteButtons.Place([(voice, 0x49), (battery, 0x30), (hid, 0x3B), (Guid.Empty, 0x60)]));
        Assert.Equal((0x3B, 0xFFFF), RemoteButtons.Place([(battery, 0x30), (hid, 0x3B)]));
        Assert.Equal((0, 0), RemoteButtons.Place([(battery, 0x30)]));
    }

    [Theory]
    [InlineData("03", RemoteButton.Up)] [InlineData("0300", RemoteButton.Up)] [InlineData("0300000000000000", RemoteButton.Up)] [InlineData("4200", RemoteButton.Up)] [InlineData("420000", RemoteButton.Up)]
    [InlineData("07", RemoteButton.Ok)] [InlineData("4100", RemoteButton.Ok)] [InlineData("0B", RemoteButton.Back)] [InlineData("2402", RemoteButton.Back)]
    [InlineData("0A00", RemoteButton.Home)] [InlineData("2302", RemoteButton.Home)] [InlineData("01", RemoteButton.Power)] [InlineData("9E01", RemoteButton.Power)]
    [InlineData("0E", RemoteButton.YouTube)] [InlineData("7700", RemoteButton.YouTube)] [InlineData("0F", RemoteButton.Netflix)] [InlineData("7800", RemoteButton.Netflix)]
    [InlineData("11", RemoteButton.Input)] [InlineData("BB01", RemoteButton.Input)] [InlineData("08", RemoteButton.Mute)] [InlineData("E900", RemoteButton.VolumeUp)] [InlineData("0D", RemoteButton.VolumeDown)]
    public void Every_version_of_the_remote_is_understood(string report, RemoteButton button)
    {
        Assert.True(RemoteButtons.TryRead(Convert.FromHexString(report), out var b));
        Assert.Equal(button, b);
    }

    [Theory]
    [InlineData("0607", RemoteButton.Ok)] [InlineData("0406000000000000", RemoteButton.Right)]
    [InlineData("0600", null)] [InlineData("06", null)] [InlineData("4500", null)] [InlineData("2402", null)] [InlineData("0606", null)] [InlineData("0000", null)]
    public void A_second_button_is_only_in_a_list(string report, RemoteButton? second) => Assert.Equal(second, RemoteButtons.Second(Convert.FromHexString(report)));

    [Theory]
    [InlineData("00")] [InlineData("0000")] [InlineData("000000")] [InlineData("0000000000000000")]
    public void Zeros_mean_let_go(string report)
    {
        Assert.True(RemoteButtons.TryRead(Convert.FromHexString(report), out var b));
        Assert.Null(b);
    }

    [Theory]
    [InlineData("")] [InlineData("10")] [InlineData("FF")] [InlineData("FFFF")] [InlineData("03000100")] [InlineData("0300000000000001")]
    public void Anything_else_is_left_alone(string report) => Assert.False(RemoteButtons.TryRead(Convert.FromHexString(report), out _));

    [Theory]
    [InlineData("000018", RemoteButton.VolumeUp)]
    [InlineData("000019", RemoteButton.VolumeDown)]
    [InlineData("00001A", RemoteButton.Power)]
    [InlineData("0000A4", RemoteButton.Mute)]
    [InlineData("0000B2", RemoteButton.Input)]
    [InlineData("010018", null)]
    public void Buttons_for_a_tv_come_from_the_key_service(string message, RemoteButton? expected)
    {
        Assert.True(RemoteButtons.TryReadTvKey(Convert.FromHexString(message), out var b));
        Assert.Equal(expected, b);
    }

    [Theory]
    [InlineData("000000")]
    [InlineData("020018")]
    [InlineData("000118")]
    [InlineData("18")]
    public void Other_messages_of_the_key_service_are_left_alone(string message) => Assert.False(RemoteButtons.TryReadTvKey(Convert.FromHexString(message), out _));
}

public class RemoteVoiceTests
{
    private readonly List<string> _sent = [];
    private readonly List<short> _sound = [];
    private readonly List<VoiceEnd> _ends = [];
    private int _starts;
    private readonly RemoteVoice _v;

    public RemoteVoiceTests()
    {
        _v = new(b => _sent.Add(Convert.ToHexString(b)));
        _v.Started += () => _starts++;
        _v.Sound += _sound.AddRange;
        _v.Ended += _ends.Add;
    }

    private void Control(string hex, long now) => _v.OnControl(Convert.FromHexString(hex), now);
    private void Modern() { _v.Hello(); Control("0B0100020300A00100", 0); _sent.Clear(); }

    /// <summary>The other half of the decoder, to have something real to unpack.</summary>
    private static byte[] Pack(IReadOnlyList<short> sound)
    {
        var all = new byte[sound.Count / 2];
        var probe = new List<int>();
        for (var i = 0; i < all.Length * 2; i++)
        {
            var (best, off) = (0, int.MaxValue);
            for (var code = 0; code < 16; code++)
            {
                var a = new Adpcm();
                // Replays from the start, which is slow and simple.
                var codes = probe.Append(code).ToList();
                if (codes.Count % 2 == 1) codes.Add(0);
                var got = a.Decode(codes.Chunk(2).Select(c => (byte)(c[0] << 4 | c[1])).ToArray())[i];
                if (Math.Abs(got - sound[i]) < off) (best, off) = (code, Math.Abs(got - sound[i]));
            }
            probe.Add(best);
        }
        for (var i = 0; i < all.Length; i++) all[i] = (byte)(probe[2 * i] << 4 | probe[2 * i + 1]);
        return all;
    }

    private static short[] Tone(int count, double loud = 8000) => [.. Enumerable.Range(0, count).Select(i => (short)(loud * Math.Sin(i * 2 * Math.PI * 300 / 16000)))];

    [Fact]
    public void Sound_survives_packing()
    {
        var tone = Tone(400);
        var back = new Adpcm().Decode(Pack(tone));
        Assert.True(back.Skip(80).Zip(tone.Skip(80), (a, b) => Math.Abs(a - b)).Average() < 500);
    }

    [Fact]
    public void Holding_the_button_records_until_it_is_let_go()
    {
        Modern();
        Control("04030214", 1000);
        Assert.Equal(1, _starts);
        _v.OnSound(Pack(Tone(320)), 1100);
        Control("0002", 3000);
        Assert.Equal([VoiceEnd.Finished], _ends);
        Assert.Equal(320, _sound.Count);
        Assert.Empty(_sent); // The remote has stopped by itself.
    }

    [Fact]
    public void A_short_press_listens_until_the_talking_stops()
    {
        Modern();
        Control("04030214", 1000);
        Control("0002", 1200);
        Assert.Equal(["0C00"], _sent);
        Control("04000200", 1300);
        Assert.Equal(1, _starts); // Still the same request.
        long t = 1300;
        for (; t < 2000; t += 20) { _v.OnSound(Pack(Tone(16, 20)), t); _v.Tick(t); }
        for (; t < 3500; t += 20) { _v.OnSound(Pack(Tone(40)), t); _v.Tick(t); }
        Assert.Empty(_ends);
        for (; _ends.Count == 0 && t < 9000; t += 20) { _v.OnSound(new byte[8], t); _v.Tick(t); }
        Assert.InRange(t, 4500, 5500);
        Assert.Equal("0D00", _sent[^1]);
        Assert.Equal([VoiceEnd.Finished], _ends);
    }

    [Fact]
    public void A_remote_that_cannot_listen_after_a_short_press_says_so()
    {
        Modern();
        Control("04030214", 1000);
        Control("0002", 1200);
        Control("0C0FFF", 1300);
        Assert.Equal([VoiceEnd.Refused], _ends);
        Assert.False(_v.Waiting);
    }

    [Fact]
    public void An_older_remote_is_asked_for_sound_and_stopped_by_a_second_press()
    {
        _v.Hello();
        Control("0B000400010086", 0);
        _sent.Clear();
        Control("08", 1000);
        Assert.Equal(["0C0001"], _sent);
        Control("04", 1100);
        Assert.Equal(1, _starts);
        _v.OnSound([0, 1, 0, 0, 0, 0, .. new byte[128]], 1200);
        Assert.Equal(512, _sound.Count); // 256 at 8 kHz.
        Control("08", 2000);
        Assert.Equal("0D", _sent[^1]);
        Assert.Equal([VoiceEnd.Finished], _ends);
    }

    [Fact]
    public void Silence_on_the_air_ends_it_and_so_does_no_answer()
    {
        Modern();
        Control("08", 0);
        _v.Tick(1000);
        Assert.Empty(_ends);
        _v.Tick(3000);
        Assert.Equal([VoiceEnd.Refused], _ends);
        Control("04030215", 4000);
        _v.Tick(7000);
        Assert.Equal(VoiceEnd.Finished, _ends[^1]);
        Assert.Equal("0D15", _sent[^1]);
    }

    [Fact]
    public void A_long_request_is_kept_open()
    {
        Modern();
        Control("04030214", 0);
        for (var t = 0; t < 8000; t += 500) { _v.OnSound(new byte[8], t); _v.Tick(t); }
        Assert.Equal(["0E14"], _sent);
        Assert.True(_v.Active);
    }

    [Fact]
    public void A_position_sent_before_the_sound_counts()
    {
        Modern();
        Control("0A02000003E80A", 0);
        Control("04030214", 10);
        _v.OnSound([0x08], 20);
        Assert.InRange(_sound[0], 990, 1010);
    }

    [Fact]
    public void Losing_the_remote_forgets_what_was_said()
    {
        Modern();
        Control("04030214", 0);
        _v.Lost();
        Assert.Equal([VoiceEnd.Cancelled], _ends);
    }
}

public class SpokenRequestTests
{
    [Theory]
    [InlineData("Open YouTube.", "youtube")] [InlineData("netflix", "netflix")] [InlineData("Go to Plex", "plex")] [InlineData("Start Crunchy Roll, please.", "crunchyroll")]
    [InlineData("Open Disney Plus", "disney")] [InlineData("Disney+", "disney")] [InlineData("Hulu.", "hulu")] [InlineData("Open Instagram.", "instagram")] [InlineData("Insta gram", "instagram")] [InlineData("Open HBO Max", "max")] [InlineData("Amazon Prime Video", "prime")] [InlineData("prime video", "prime")] [InlineData("Open Apple TV", "appletv")] [InlineData("Apple TV+", "appletv")] [InlineData("apple tv plus", "appletv")]
    public void Apps_open(string heard, string app) => Assert.Equal(new(SpokenKind.Open, "", app), SpokenRequest.Read(heard));

    [Theory]
    [InlineData("Go home.", SpokenKind.Home)] [InlineData(" Pause.", SpokenKind.Pause)] [InlineData("Next episode!", SpokenKind.Next)] [InlineData("[BLANK_AUDIO]", SpokenKind.Nothing)]
    [InlineData("(music playing)", SpokenKind.Nothing)] [InlineData("", SpokenKind.Nothing)] [InlineData(null, SpokenKind.Nothing)] [InlineData("...", SpokenKind.Nothing)]
    public void Commands_are_whole_sentences(string? heard, SpokenKind kind) => Assert.Equal(kind, SpokenRequest.Read(heard).Kind);

    [Theory]
    [InlineData("The Matrix.", "The Matrix", null)] [InlineData("Search for cooking videos on YouTube.", "cooking videos", "youtube")] [InlineData("Search YouTube for lo-fi beats", "lo-fi beats", "youtube")]
    [InlineData("Home Alone", "Home Alone", null)] [InlineData("Play Misty for Me", "Play Misty for Me", null)] [InlineData("Find Nemo in Plex", "Nemo", "plex")] [InlineData("Lost in Space", "Lost in Space", null)]
    [InlineData("Dune, please.", "Dune", null)] [InlineData("Mad Max", "Mad Max", null)] [InlineData("The Mandalorian on Disney Plus", "The Mandalorian", "disney")]
    public void Everything_else_is_a_search(string heard, string words, string? app) => Assert.Equal(new(SpokenKind.Search, words, app), SpokenRequest.Read(heard));
}

public class SpokenTextTests
{
    [Theory]
    [InlineData("The Matrix.", "The Matrix")] [InlineData("Pause.", "Pause")] [InlineData("Cats on YouTube.", "Cats on YouTube")] [InlineData("Who's that?", "Who's that?")]
    [InlineData(" [BLANK_AUDIO] ", "")] [InlineData("...", "")] [InlineData(null, "")]
    public void Words_are_typed_as_they_were_said(string? heard, string typed) => Assert.Equal(typed, SpokenText.Type(heard, SpokenField.Words));

    [Theory]
    [InlineData("Jane dot Doe at example dot com.", "jane.doe@example.com")] [InlineData("jane.doe@example.com", "jane.doe@example.com")] [InlineData("192 dot 168 dot 1 dot 20", "192.168.1.20")]
    [InlineData("192.168.1.20.", "192.168.1.20")] [InlineData("Living dash room", "living-room")] [InlineData("Matt at example.com", "matt@example.com")]
    public void Addresses_have_no_spaces(string heard, string typed) => Assert.Equal(typed, SpokenText.Type(heard, SpokenField.Address));

    [Theory]
    [InlineData("1, 2, 3, 4, 5, 6.", "123456")] [InlineData("One two three four", "1234")] [InlineData("a b c d e - 1 2 3 4 5", "ABCDE12345")]
    public void Codes_are_letters_and_digits(string heard, string typed) => Assert.Equal(typed, SpokenText.Type(heard, SpokenField.Code));

    [Fact]
    public void Nothing_is_spoken_into_a_password() => Assert.Equal("", SpokenText.Type("open sesame", SpokenField.Secret));
}
