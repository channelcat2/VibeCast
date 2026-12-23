using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class OtherButtonTests
{
    [Theory] // As Microsoft lists them for Windows Media Center.
    [InlineData('P', true, RemoteButton.Play)] [InlineData('P', false, RemoteButton.Pause)] [InlineData('S', false, RemoteButton.Stop)] [InlineData('F', false, RemoteButton.Next)]
    [InlineData('B', false, RemoteButton.Previous)] [InlineData('F', true, RemoteButton.Forward)] [InlineData('B', true, RemoteButton.Rewind)]
    public void Shortcuts_of_media_center_are_known(char key, bool shift, RemoteButton button) => Assert.Equal(button, OtherButtons.Shortcut(key, true, shift, false, false));

    [Fact]
    public void The_same_keys_alone_are_only_keys()
    {
        foreach (var c in "PSFB") Assert.Null(OtherButtons.Shortcut(c, false, false, false, false));
        Assert.True(OtherButtons.IsStart(0x0D, false, false, true, true));
        Assert.False(OtherButtons.IsStart(0x0D, false, false, true, false)); // Alt+Enter is full screen.
    }

    [Theory]
    [InlineData(0x0C, 0x41, RemoteButton.Ok)] [InlineData(0x0C, 0x42, RemoteButton.Up)] [InlineData(0x0C, 0x46, RemoteButton.Back)] [InlineData(0x0C, 0x209, RemoteButton.Menu)] [InlineData(0xFFBC, 0x24, RemoteButton.Menu)]
    public void Buttons_windows_ignores_are_known(int page, int usage, RemoteButton button) => Assert.Equal(button, OtherButtons.Silent(page, usage));

    [Theory] // They come again as a key or a command.
    [InlineData(0xE9)] [InlineData(0xEA)] [InlineData(0xE2)] [InlineData(0xCD)] [InlineData(0xB0)] [InlineData(0xB3)] [InlineData(0xB5)] [InlineData(0x223)] [InlineData(0x224)] [InlineData(0x9C)]
    public void What_windows_passes_on_does_not_count_twice(int usage) => Assert.Null(OtherButtons.Silent(0x0C, usage));

    [Fact]
    public void Of_several_messages_the_key_counts() => Assert.Equal("key:C+54", OtherButtons.Best(["hid:C:1", "app:17", "key:C+54"]));

    [Fact]
    public void Letters_stay_letters_while_writing()
    {
        Assert.True(OtherButtons.Writes('A', false, false, false));
        Assert.False(OtherButtons.Writes('A', true, false, false));
        Assert.False(OtherButtons.Writes(0x74, false, false, false)); // F5.
    }

    [Theory]
    [InlineData("hid:FFBC:4A", "Videos button")] [InlineData("app:17", "App button 1")] [InlineData("hid:C:123", "Button 123")] [InlineData("key:C+S+54", "Ctrl+Shift+T")] [InlineData("nonsense", "Button")] [InlineData("key:", "Button")]
    public void Buttons_have_names(string id, string name) => Assert.Equal(name, OtherButtons.Name(id, c => ((char)c).ToString()));

    [Fact]
    public void Written_down_as_read()
    {
        Assert.Equal("key:C+S+54", OtherButtons.Key(0x54, true, true, false, false));
        Assert.Equal("hid:FFBC:46", OtherButtons.Hid(0xFFBC, 0x46));
    }
}
