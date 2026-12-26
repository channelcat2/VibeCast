using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class KeyLayoutTests
{
    [Theory]
    [InlineData("nora", "@gmail.com", "nora@gmail.com")]
    [InlineData("nora@", "@gmail.com", "nora@gmail.com")]
    [InlineData("nora@gm", "@gmail.com", "nora@gmail.com")]
    [InlineData("nora@yahoo.com", "@icloud.com", "nora@icloud.com")]
    [InlineData("example", ".com", "example.com")]
    [InlineData("192.168.1.", "192.168.0.", "192.168.0.")]
    [InlineData("nas", ".local", "nas.local")]
    public void An_ending_completes_an_address(string text, string key, string made) => Assert.Equal(made, KeyLayout.Add(text, key));

    [Fact]
    public void An_ending_loses_its_sign_once_there_is_one()
    {
        Assert.Equal("@gmail.com", KeyLayout.Label("nora", "@gmail.com"));
        Assert.Equal("gmail.com", KeyLayout.Label("nora@", "@gmail.com"));
    }

    [Fact]
    public void Everything_has_the_keys_it_needs()
    {
        static string Keys(KeyField f) => string.Concat(KeyLayout.Of(f).Lines);
        Assert.All("@._-", c => Assert.Contains(c, Keys(KeyField.Email)));
        Assert.All("/:.-", c => Assert.Contains(c, Keys(KeyField.Web)));
        Assert.All("0123456789.:", c => Assert.Contains(c, Keys(KeyField.Host)));
        Assert.All("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-", c => Assert.Contains(c, Keys(KeyField.Code)));
        Assert.All(Enum.GetValues<KeyField>(), f => Assert.All(KeyLayout.Of(f).Lines, l => Assert.InRange(l.Length, 1, 10)));
    }

    [Fact]
    public void Passwords_get_no_suggestions() => Assert.Empty(KeyLayout.Of(KeyField.Password).Quick);

    [Fact]
    public void Titles_that_begin_with_the_words_come_first()
    {
        string[] titles = ["The Long Signal", "Signal Hill", "signal hill", "Red Mesa", "Sig"];
        Assert.Equal(["Signal Hill", "The Long Signal"], KeyLayout.Suggest("sig", titles, 3));
        Assert.Empty(KeyLayout.Suggest("s", titles, 3));
    }
}
