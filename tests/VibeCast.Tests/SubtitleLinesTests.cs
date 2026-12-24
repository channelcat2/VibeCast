using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class SubtitleLinesTests
{
    private static string All(IEnumerable<SubtitleLine> lines) => string.Join('|', lines.Select(l => $"{l.At.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)} {l.Text}"));

    [Fact]
    public void Srt() => Assert.Equal("1.5 Hello there.|62 Two & lines", All(SubtitleLines.Read("\uFEFF1\r\n00:00:01,500 --> 00:00:03,000\r\n<i>Hello</i>\r\nthere.\r\n\r\n2\r\n00:01:02,000 --> 00:01:03,000\r\n{\\an8}Two &amp; lines\r\n")));

    [Fact]
    public void WebVtt() => Assert.Equal("61 First|3600 Later", All(SubtitleLines.Read("WEBVTT\n\nNOTE x\n\n01:00:00.000 --> 01:00:02.000\nLater\n\n01:01.000 --> 01:02.000 line:10%\n<c.yellow>First</c>")));

    [Fact]
    public void Ass() => Assert.Equal("2 Before, after all", All(SubtitleLines.Read("""
        [Events]
        Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
        Dialogue: 0,0:00:02.00,0:00:04.00,Main,,0,0,0,,{\i1}Before,\Nafter all
        Dialogue: 0,0:00:01.00,0:00:04.00,Sign,,0,0,0,,{\p1}m 0 0 l 10 10
        """)));

    [Fact]
    public void AnythingElseIsEmpty() => Assert.Empty(SubtitleLines.Read("<html>not found</html>"));

    [Fact]
    public void ShownLinesAreThereOnceAndNeverFromLater()
    {
        var s = new ShownLines();
        s.Add(TimeSpan.FromSeconds(10), "One");
        s.Add(TimeSpan.FromSeconds(11), "<b>One</b>"); // Drawn again, because its look was changed.
        s.Add(TimeSpan.FromSeconds(50), "Two");
        s.Add(TimeSpan.FromSeconds(30), "Between"); // Somebody went back.
        Assert.Equal("10 One|30 Between", All(s.Until(TimeSpan.FromSeconds(40))));
        s.Clear();
        Assert.Empty(s.Until(TimeSpan.FromHours(1)));
    }

    [Fact]
    public void ARecordingBecomesAWaveFile()
    {
        var file = RemoteVoice.Wave([0, 1000, -2000]);
        Assert.Equal(50, file.Length);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(file, 0, 4));
        Assert.Equal(16000, BitConverter.ToInt32(file, 24));
        Assert.Equal(-24000, BitConverter.ToInt16(file, 48)); // A faint voice is brought up, and never too far.
    }
}
