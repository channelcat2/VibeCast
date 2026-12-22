using System.Runtime.CompilerServices;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class ChangesTests
{
    private const string Text = "# New\r\nIntro\r\n- not a change\r\n\r\n## Next\r\n\r\n## 0.1.10\r\n- **Ten** `a`\r\n- Two\r\n\r\n## 0.1.9\r\n* Nine\r\n\r\n## 0.1.2\r\n- Old\r\n## Other\r\n- no\r\n";

    [Fact]
    public void Reads_versions_and_leaves_out_everything_else()
    {
        var all = Changes.Parse(Text);
        Assert.Equal(["0.1.10", "0.1.9", "0.1.2"], all.Select(v => v.Number!.ToString()));
        Assert.Equal(["Ten a", "Two"], all[0].Items);
        Assert.Empty(Changes.Parse(null));
    }

    [Fact]
    public void Someone_who_skipped_versions_sees_all_they_missed()
    {
        var missed = Changes.Between(Changes.Parse(Text), new(0, 1, 2), new(0, 1, 10));
        Assert.Equal(["0.1.10", "0.1.9"], missed.Select(v => v.Number!.ToString()));
        Assert.Empty(Changes.Between(Changes.Parse(Text), new(0, 1, 10), new(0, 1, 10)));
    }

    [Fact]
    public void The_notes_of_several_releases_become_one_list()
    {
        var all = Changes.Merge(["## 0.1.9\n- Nine\n## 0.1.8\n- Eight", null, "## Next\n- no\n## 0.1.10\n- Ten\n## 0.1.9\n- Nine"]);
        Assert.Equal(["0.1.10", "0.1.9", "0.1.8"], all.Select(v => v.Number!.ToString()));
    }

    [Fact]
    public void The_real_list_can_be_read_and_is_newest_first()
    {
        var all = Changes.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "CHANGES.md")));
        var numbers = all.Where(v => v.Number is not null).Select(v => v.Number!).ToList();
        Assert.NotEmpty(numbers);
        Assert.Equal(numbers.OrderDescending(), numbers);
        Assert.All(all.SelectMany(v => v.Items), i => Assert.InRange(i.Length, 5, 130)); // Longer ones do not fit the card.
    }

    private static string Here([CallerFilePath] string path = "") => path;
}
