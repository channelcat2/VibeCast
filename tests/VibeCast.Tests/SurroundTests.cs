using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class SurroundTests
{
    private readonly HashSet<string> _on = [];
    private readonly List<string> _asked = [];
    private string? _owed;
    private bool _allowed = true;

    private SurroundSwitch Make(string? device = "tv", int linger = 1) => new(new HdrSwitch(d => (d != "stereo", _on.Contains(d)), (d, on) =>
    {
        lock (_asked) _asked.Add($"{d} {on}");
        return on ? _on.Add(d) : _on.Remove(d);
    }, () => _owed, d => _owed = d) { PollMs = 1, SettleMs = 1, GiveUpMs = 50 }, () => device, () => _allowed) { LingerMs = linger };

    [Fact]
    public async Task SurroundIsThereBeforeTheSoundAndGoesAfterIt()
    {
        var s = Make();
        await s.Use("retro", true);
        Assert.Contains("tv", _on);
        Assert.Equal("tv", _owed);
        await s.Use("retro", false);
        Assert.Empty(_on);
        Assert.Null(_owed);
    }

    [Fact]
    public async Task ItStaysWhileAnythingElseNeedsIt()
    {
        var s = Make();
        await s.Use("film", true);
        await s.Use("retro", true);
        await s.Use("film", false);
        Assert.Contains("tv", _on);
        await s.Use("retro", false);
        Assert.Empty(_on);
    }

    [Fact]
    public async Task TheNextEpisodeKeepsIt()
    {
        var s = Make(linger: 60_000);
        await s.Use("film", true);
        _ = s.Use("film", false);
        await s.Use("film", true);
        Assert.Equal(["tv True"], _asked);
        await s.End(); // Closing doesn't wait.
        Assert.Empty(_on);
    }

    [Fact]
    public async Task WhatBeginsInStereoDoesNotWait()
    {
        var s = Make(linger: 60_000);
        await s.Use("film", true);
        _ = s.Use("film", false);
        await s.Use("retro", false);
        Assert.Empty(_on);
    }

    [Fact]
    public async Task AnOutputThatIsSurroundAlreadyIsLeftAlone()
    {
        _on.Add("tv");
        var s = Make();
        await s.Use("film", true);
        await s.Use("film", false);
        Assert.Empty(_asked);
        Assert.Contains("tv", _on);
    }

    [Fact]
    public async Task NothingHappensWithoutLeaveOrSurroundOrOutput()
    {
        await Make("stereo").Use("film", true);
        await Make(null).Use("film", true);
        _allowed = false;
        await Make().Use("film", true);
        Assert.Empty(_asked);
        Assert.Null(_owed);
    }

    [Fact]
    public async Task ACrashIsPutRightTheNextTime()
    {
        await Make().Use("film", true);
        await Make().End(); // Another run, with the same settings.
        Assert.Empty(_on);
        Assert.Null(_owed);
    }

    [Fact]
    public void FormatsKeepTheRateAndStartWithTheBest()
    {
        // Stereo, 16 bits at 48 kHz, as Windows has it for a TV.
        var stereo = Convert.FromHexString("FEFF020080BB000000EE0200040010001600100003000000" + "0100000000001000800000AA00389B71");
        var all = SoundFormat.Surround(stereo).ToList();
        Assert.Equal("FEFF080080BB000000B80B00100010001600100" + "03F060000" + "0100000000001000800000AA00389B71", Convert.ToHexString(all[0]));
        Assert.All(all, f => Assert.Equal((48000, 40), (SoundFormat.Rate(f), f.Length)));
        Assert.Equal([8, 6], all.Select(f => SoundFormat.Channels(f)).Distinct());
        Assert.Equal(all.Count, all.Select(Convert.ToHexString).Distinct().Count());
        Assert.Equal("FEFF020080BB000000DC0500080020001600200003000000" + "0300000000001000800000AA00389B71", Convert.ToHexString(SoundFormat.Mix(stereo)));
        Assert.True(SoundFormat.Same(all[0], all[0]));
        Assert.All(all.Skip(1).Append(stereo), f => Assert.False(SoundFormat.Same(all[0], f)));
        // An old kind without speakers in it.
        Assert.Equal(48000, SoundFormat.Rate(SoundFormat.Surround(Convert.FromHexString("0100020080BB000000EE0200040010000000")).First()));
    }

    [Theory]
    [InlineData("eac3", true)]
    [InlineData("dca-ma", true)]
    [InlineData("dts", true)]
    [InlineData("aac", false)]
    [InlineData("flac", false)]
    [InlineData(null, false)]
    public void KnowsWhatAReceiverDecodes(string? codec, bool can) => Assert.Equal(can, new PlexStream { Codec = codec }.IsBitstream);
}
