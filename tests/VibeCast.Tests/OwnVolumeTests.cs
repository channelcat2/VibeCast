using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class OwnVolumeTests
{
    [Theory]
    [InlineData(40, false, 1, 42, false)]
    [InlineData(41, false, 1, 42, false)]
    [InlineData(41, false, -1, 40, false)]
    [InlineData(100, false, 1, 100, false)]
    [InlineData(0, false, -1, 0, false)]
    [InlineData(40, false, 0, 40, true)]
    [InlineData(40, true, 0, 40, false)]
    [InlineData(40, true, 1, 42, false)]
    public void APressLeadsThere(int from, bool muted, int way, int to, bool silent) => Assert.Equal((to, silent), VolumeSteps.After(from, muted, way));

    [Theory]
    [InlineData(100, 100, -1, 95)]
    [InlineData(94, 100, 1, 95)]
    [InlineData(97, 100, 1, 100)]
    [InlineData(4, 100, -1, 0)]
    [InlineData(0, 60, -1, 0)]
    [InlineData(0, 60, 1, 60)] // Out of the silence, to where it was.
    [InlineData(100, 100, 1, 100)]
    public void TheSliderReachesBothEnds(int from, int last, int by, int to) => Assert.Equal(to, VolumeSteps.Slide(from, last, by));

    [Fact]
    public void FullIsUntouchedAndNoneIsSilence()
    {
        Assert.Equal(1f, VolumeSteps.Gain(100));
        Assert.Equal(0f, VolumeSteps.Gain(0));
        Assert.All(Enumerable.Range(0, 100), p => Assert.True(VolumeSteps.Gain(p) < VolumeSteps.Gain(p + 1)));
    }

    [Theory]
    [InlineData(OutputForm.Hdmi, true, true)]
    [InlineData(OutputForm.Spdif, true, true)]
    [InlineData(OutputForm.Headphones, true, false)]
    [InlineData(OutputForm.Headset, false, false)]
    [InlineData(OutputForm.Speakers, true, false)]
    [InlineData(OutputForm.Speakers, false, true)] // A receiver on a cable.
    [InlineData(OutputForm.Unknown, true, true)]
    public void TheReceiverIsTurnedOnlyWhileTheSoundGoesToIt(OutputForm form, bool digitalToo, bool receiver) => Assert.Equal(receiver, VolumeSteps.LeadsToReceiver(form, digitalToo));
}
