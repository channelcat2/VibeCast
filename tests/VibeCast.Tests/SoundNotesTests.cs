using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class SoundNotesTests
{
    [Fact]
    public void TellsHowTheSoundWentOut()
    {
        var notes = new SoundNotes();
        notes.Hear("mmdevice", false, "using selected device {0.0.0.00000000}.{x}");
        notes.Begin();
        notes.Hear("main", false, "output 'spdi' 192000 Hz 3F2M/LFE frame=1 samples/4 bytes");
        Assert.Equal("sent undecoded, 'spdi' 192000 Hz 3F2M/LFE, on the chosen device", notes.Tell());
        notes.Begin(); // The next episode.
        Assert.Equal("no output was opened, on the chosen device", notes.Tell());
        notes.Hear("main", false, "output 'f32l' 48000 Hz Stereo frame=1 samples/8 bytes");
        Assert.Equal("decoded, 'f32l' 48000 Hz Stereo, on the chosen device", notes.Tell());
    }

    [Fact]
    public void KeepsComplaintsAboutTheSoundOnly()
    {
        var notes = new SoundNotes();
        notes.Hear("mmdevice", false, "using default device");
        notes.Hear("wasapi", true, "cannot initialize audio client (error 0x8889000A)");
        notes.Hear("wasapi", true, "cannot initialize audio client (error 0x8889000A)");
        notes.Hear("direct3d11", true, "SetThumbNailClip failed: 0x80004005");
        notes.Hear("main", true, "module not functional");
        notes.Hear(null, true, null);
        Assert.Equal("no output was opened, on Windows' usual device, VLC's complaints: cannot initialize audio client (error 0x8889000A); module not functional", notes.Tell());
    }
}
