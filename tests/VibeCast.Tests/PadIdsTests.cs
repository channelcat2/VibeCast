using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class PadIdsTests
{
    [Theory]
    [InlineData("FF0013DB4C050000E60C000000007601", 0x054C, 0x0CE6)] // A PS5 controller.
    [InlineData("0300ABCDC82D00000631000014010000", 0x2DC8, 0x3106)]
    [InlineData("05000000506C6179657200436F6E7400", 0, 0)] // A name instead of numbers.
    [InlineData("", 0, 0)]
    [InlineData("zz", 0, 0)]
    public void Reads_the_numbers_of_the_maker_and_product(string kind, int vendor, int product) => Assert.Equal((vendor, product), PadIds.Of(kind));

    [Theory]
    [InlineData("0300ABCDC82D00000631000014010000", true)]
    [InlineData("0300ABCDC82D00000531000014010000", true)]
    [InlineData("0300ABCDC82D00000160000014010000", false)] // Another controller of 8BitDo.
    [InlineData("FF0013DB5E040000120B000000007601", false)]
    public void Knows_the_adapters_that_hide_a_controller(string kind, bool adapter) => Assert.Equal(adapter, PadIds.MayBeAdapter(kind));
}
