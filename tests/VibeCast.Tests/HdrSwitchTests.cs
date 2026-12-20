using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class HdrSwitchTests
{
    private bool _on, _connected = true;
    private int _refuse, _delay;
    private string? _owed;
    private readonly List<string> _asked = [];

    private HdrSwitch Make() => new(
        _ => (_connected, _connected && _on),
        (d, on) =>
        {
            _asked.Add($"{d} {on}");
            if (_refuse-- > 0) return false;
            if (_delay == 0) _on = on;
            else Task.Delay(_delay).ContinueWith(_ => _on = on);
            return true;
        },
        () => _owed, d => _owed = d) { PollMs = 10, AskAgainMs = 200, GiveUpMs = 600, SettleMs = 10 };

    [Fact]
    public async Task Waits_until_the_screen_has_changed()
    {
        _delay = 60;
        var hdr = Make();
        await hdr.On("A");
        Assert.True(_on);
        Assert.Equal("A", _owed);
        var off = hdr.Off();
        await hdr.Settled();
        Assert.False(_on);
        await off;
        Assert.Null(_owed);
        Assert.Equal(["A True", "A False"], _asked);
    }

    [Fact]
    public async Task Asks_again_when_windows_refuses()
    {
        (_on, _owed, _refuse) = (true, "A", 1);
        await Make().Off();
        Assert.False(_on);
        Assert.Null(_owed);
    }

    [Fact]
    public async Task Stays_owed_until_it_is_off()
    {
        (_on, _owed, _refuse) = (true, "A", 100);
        var hdr = Make();
        await hdr.Off();
        Assert.Equal("A", _owed);
        _connected = false;
        await hdr.Off();
        Assert.Equal("A", _owed);
        (_connected, _refuse) = (true, 0);
        await hdr.Off();
        Assert.False(_on);
        Assert.Null(_owed);
    }

    [Fact]
    public async Task Leaves_hdr_alone_that_was_already_on()
    {
        _on = true;
        var hdr = Make();
        await hdr.On("A");
        await hdr.Off();
        Assert.True(_on);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task The_last_wish_wins()
    {
        _delay = 40;
        var hdr = Make();
        await Task.WhenAll(hdr.On("A"), hdr.Off(), hdr.On("A"));
        Assert.True(_on);
        Assert.Equal("A", _owed);
        Assert.Equal(["A True"], _asked);
        await Task.WhenAll(hdr.Off(), hdr.On("A"), hdr.Off());
        Assert.False(_on);
        Assert.Null(_owed);
    }

    [Fact]
    public async Task Moving_to_another_screen_turns_the_first_one_off()
    {
        var on = new HashSet<string> { "A" };
        _owed = "A";
        await new HdrSwitch(d => (true, on.Contains(d)), (d, v) => v ? on.Add(d) : on.Remove(d), () => _owed, d => _owed = d) { PollMs = 5, SettleMs = 1 }.On("B");
        Assert.Equal(["B"], on);
        Assert.Equal("B", _owed);
    }
}
