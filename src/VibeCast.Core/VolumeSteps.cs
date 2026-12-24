namespace VibeCast.Core;

/// <summary>What Windows says a sound output is, as far as it matters here. The numbers are those of its EndpointFormFactor.</summary>
public enum OutputForm { Remote, Speakers, LineLevel, Headphones, Microphone, Headset, Handset, Digital, Spdif, Hdmi, Unknown }

/// <summary>VibeCast's own volume: how far a press goes, how loud that is, and when the receiver is turned instead.</summary>
public static class VolumeSteps
{
    private const int Step = 2;

    /// <summary>Where a press leads, in whole percent: up (1), down (-1) or Mute (0). Up and down also end the silence, as with a receiver.</summary>
    public static (int Percent, bool Muted) After(int percent, bool muted, int way) => way switch
    {
        0 => (percent, !muted),
        > 0 => (Math.Min(100, (percent / Step + 1) * Step), false),
        _ => (Math.Max(0, (percent + Step - 1) / Step * Step - Step), false),
    };

    /// <summary>Left (-1) and Right (1) on the slider in the menu, which shows nothing while muted: larger steps, and from there Right brings back what was before.</summary>
    public static int Slide(int percent, int last, int by) => percent == 0 && by > 0 ? last : Math.Clamp((by > 0 ? percent / 5 + 1 : (percent + 4) / 5 - 1) * 5, 0, 100);

    /// <summary>What Windows multiplies the sound with. Squared, so that each step sounds about as large as the others.</summary>
    public static float Gain(int percent) => Math.Clamp(percent, 0, 100) / 100f * (Math.Clamp(percent, 0, 100) / 100f);

    /// <summary>
    /// Whether an output leads to the receiver that somebody added. Headphones never do. Speakers may be a receiver on a cable or USB, but not when
    /// this PC also has a digital output, which is where the receiver is then.
    /// </summary>
    public static bool LeadsToReceiver(OutputForm form, bool digitalToo) => form switch
    {
        OutputForm.Headphones or OutputForm.Headset or OutputForm.Handset => false,
        OutputForm.Speakers or OutputForm.LineLevel => !digitalToo,
        _ => true,
    };

    public static bool IsDigital(OutputForm form) => form is OutputForm.Digital or OutputForm.Spdif or OutputForm.Hdmi;
}
