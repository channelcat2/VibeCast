using System.Text.Json.Serialization;

namespace VibeCast.Core;

/// <summary>A way to spread sound over the loudspeakers of a room.</summary>
/// <param name="Id">What is saved.</param>
/// <param name="Help">A sentence for the menu.</param>
public sealed record SoundMode(string Id, string Name, string Help)
{
    internal SoundMix Mix { get; init; }

    public const string Off = "off";
    /// <summary>What having no mode is called. "Off" would sound as if there were no sound.</summary>
    public const string Standard = "Standard";

    public static IReadOnlyList<SoundMode> All { get; } =
    [
        new("cinema", "Cinema", "Dialogue from the centre, effects and ambience around you. Good for most films.")
            { Mix = new() { Centre = 1, Ambience = 1.15f, Take = 0.45f, Rears = 1, Trim = 1 } },
        new("concert", "Concert", "Music stays in front, with light reverb around you.")
            { Mix = new() { Centre = 0.25f, Ambience = 0.8f, Take = 0.15f, Rears = 1, Hall = 0.1f, HallTime = 1.1f, HallSize = 1, Trim = 1.1f } },
        new("game", "Game", "Wide surround for stereo and mono games.")
            { Mix = new() { Centre = 0.6f, Ambience = 1.3f, Take = 0.45f, Wide = 0.8f, Rears = 1, Hall = 0.3f, HallTime = 0.4f, HallSize = 0.45f, Trim = 1.12f } },
        new("hall", "Hall", "Strong reverb, as in a large hall.")
            { Mix = new() { Centre = 0.6f, Ambience = 1, Take = 0.3f, Rears = 1, Hall = 0.42f, HallTime = 2.1f, HallSize = 1.35f, Trim = 1.05f } },
        new("every", "All speakers", "The same sound from all speakers. Good for parties.")
            { Mix = new() { Centre = 0.6f, Every = 0.8f, Take = 0, Trim = 0.72f } },
    ];

    public static SoundMode? Of(string? id) => All.FirstOrDefault(m => m.Id == id);
}

/// <summary>What was chosen for the sound. As it comes, everything is off.</summary>
public sealed record SoundChoice
{
    /// <summary>The name of a <see cref="SoundMode"/>, or "off".</summary>
    public string Mode { get; init; } = SoundMode.Off;
    /// <summary>0 as they are, 1 clearer, 2 much clearer.</summary>
    public int Voices { get; init; }
    /// <summary>Loud parts quieter, quiet ones louder, and less bass.</summary>
    public bool Night { get; init; }
    /// <summary>How loud the speakers beside and behind are: -2 to 2.</summary>
    public int Behind { get; init; }

    /// <summary>Whether there is anything to do. If not, the sound is left alone altogether.</summary>
    [JsonIgnore] public bool Active => SoundMode.Of(Mode) is not null || Voices > 0 || Night;

    /// <summary>It needs more speakers than two.</summary>
    [JsonIgnore] public bool Surround => SoundMode.Of(Mode) is not null;

    [JsonIgnore] public string Name => string.Join(", ", new[] { SoundMode.Of(Mode)?.Name, Voices > 1 ? "Dialogue boost (high)" : Voices > 0 ? "Dialogue boost" : null, Night ? "Night mode" : null }.OfType<string>()) is { Length: > 0 } n ? n : SoundMode.Standard;

    internal SoundMix Mix
    {
        get
        {
            var on = SoundMode.Of(Mode);
            var voices = Math.Clamp(Voices, 0, 2);
            return (on?.Mix ?? new() { Trim = 1 }) with
            {
                Behind = on is null ? 1 : MathF.Pow(10, Math.Clamp(Behind, -2, 2) * 2.5f / 20),
                Voice = voices switch { 0 => 0, 1 => 4, _ => 7.5f }, Duck = voices switch { 0 => 0, 1 => 1.5f, _ => 3.5f }, Night = Night ? 1 : 0,
            };
        }
    }
}

/// <summary>Everything that a mode turns. Changes glide, so modes can be switched while something plays.</summary>
internal readonly record struct SoundMix
{
    /// <summary>How much of what is alike left and right goes to the middle speaker.</summary>
    public float Centre { get; init; }
    /// <summary>How loud the parts that differ left and right are around the listener.</summary>
    public float Ambience { get; init; }
    /// <summary>How much of those leaves the front.</summary>
    public float Take { get; init; }
    /// <summary>How far sounds at one side reach around.</summary>
    public float Wide { get; init; }
    /// <summary>How much of a 5.1 film's two rear channels is spread over four speakers.</summary>
    public float Rears { get; init; }
    public float Every { get; init; }
    public float Hall { get; init; }
    /// <summary>Seconds until its echo is gone.</summary>
    public float HallTime { get; init; }
    public float HallSize { get; init; }
    public float Behind { get; init; }
    /// <summary>In dB: voices up, the rest down.</summary>
    public float Voice { get; init; }
    public float Duck { get; init; }
    public float Night { get; init; }
    /// <summary>Makes the modes about as loud as no mode.</summary>
    public float Trim { get; init; }

    /// <summary>Leaves the sound as it is.</summary>
    public bool Nothing => this with { HallSize = 0, HallTime = 0 } == new SoundMix { Behind = 1, Trim = 1 };

    public static SoundMix Between(in SoundMix a, in SoundMix b, float t)
    {
        float To(float x, float y) => Math.Abs(y - x) < 1e-4f ? y : x + (y - x) * t;
        // Another hall waits until the last one is silent, for its walls can't move without a sound.
        var other = a.HallSize != b.HallSize && b.Hall > 0;
        var hall = To(a.Hall, other ? 0 : b.Hall);
        var moved = other && hall < 0.004f;
        return new()
        {
            Centre = To(a.Centre, b.Centre), Ambience = To(a.Ambience, b.Ambience), Take = To(a.Take, b.Take), Wide = To(a.Wide, b.Wide), Rears = To(a.Rears, b.Rears), Every = To(a.Every, b.Every),
            Hall = hall, HallSize = moved ? b.HallSize : a.HallSize, HallTime = moved || !other && b.Hall > 0 ? b.HallTime : a.HallTime,
            Behind = To(a.Behind, b.Behind), Voice = To(a.Voice, b.Voice), Duck = To(a.Duck, b.Duck), Night = To(a.Night, b.Night), Trim = To(a.Trim, b.Trim),
        };
    }
}
