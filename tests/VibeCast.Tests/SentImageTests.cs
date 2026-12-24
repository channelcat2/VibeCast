using Xunit;

namespace VibeCast.Tests;

public class SentImageTests
{
    /// <summary>It asks a part of WPF that a new version could rename. Then the themes would have no picture at all.</summary>
    [Fact]
    public void KnowsWhetherAPictureStillWaits()
    {
        Exception? wrong = null;
        var waits = true;
        var page = new Thread(() => { try { waits = new SentImage().Waits; } catch (Exception e) { wrong = e; } });
        page.SetApartmentState(ApartmentState.STA);
        page.Start();
        page.Join();
        Assert.Null(wrong);
        Assert.False(waits);
    }
}
