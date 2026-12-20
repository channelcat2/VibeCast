using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class UpdateProgressTests
{
    private readonly Dictionary<string, long> _files = [];
    private UpdateProgress Of(long full, long changes) => new(full, changes, f => _files.GetValueOrDefault(f));

    [Fact]
    public void Putting_the_new_version_together_keeps_moving()
    {
        var p = Of(171_000_000, 600_000);
        Assert.Equal(("Starting the download…", 0), p.Read());
        p.StartChanges("a", 400_000, "new");
        p.StartChanges("b", 200_000, "new");
        _files["a"] = 300_000;
        Assert.Equal("Downloading 0.3 of 0.6 MB", p.Read().Text);
        p.Finished("a");
        p.Finished("b");
        var last = p.Read();
        Assert.Equal(("Preparing, 15%", 0.15), last);
        for (long size = 19_000_000; size <= 171_000_000; size += 19_000_000)
        {
            _files["new"] = size;
            var now = p.Read();
            Assert.True(now.Share > last.Share);
            last = now;
        }
        Assert.Equal("Preparing, 99%", last.Text); // Not 100 until it can be used.
    }

    [Fact]
    public void One_download_of_several_is_not_the_end()
    {
        var p = Of(171_000_000, 600_000);
        p.StartChanges("a", 400_000, "new");
        p.Finished("a");
        Assert.Equal("Downloading 0.4 of 0.6 MB", p.Read().Text);
    }

    [Fact]
    public void The_whole_version_takes_over_when_the_changes_do_not_fit()
    {
        var p = Of(171_000_000, 600_000);
        p.StartChanges("a", 600_000, "new");
        p.Finished("a");
        p.StartWhole("new");
        _files["new"] = 85_500_000;
        Assert.Equal("Downloading 86 of 171 MB", p.Read().Text);
        _files["new"] = 999_000_000; // Larger than it said.
        Assert.Equal("Downloading 171 of 171 MB", p.Read().Text);
        p.Finished("new");
        Assert.Equal("Checking the download…", p.Read().Text);
    }
}
