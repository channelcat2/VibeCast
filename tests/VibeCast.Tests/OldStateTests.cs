using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class OldStateTests
{
    [Theory]
    [InlineData(1000, 1083, true)] // An answer that was overtaken by what the server pushed.
    [InlineData(1083, 1083, false)]
    [InlineData(1200, 1083, false)]
    [InlineData(0, 1083, false)] // A server that knows no parties has no clock.
    [InlineData(1000, 3_601_000, false)] // The server's clock was set back, which must not stop everything.
    public void Only_what_was_overtaken_is_old(long clock, long known, bool old) => Assert.Equal(old, ServerState.IsOld(clock, known));
}
