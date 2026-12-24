using VibeCast.Core;

namespace VibeCast;

/// <summary>One of the two answers to a question about the mood, and what it changes.</summary>
internal sealed record MoodAnswer(string Name, Func<MoodWish, MoodWish> Then);

/// <summary>A question about the mood, with two answers to choose from.</summary>
internal sealed record MoodStep(string Asks, MoodAnswer Left, MoodAnswer Right, Func<MoodWish, Taste, bool> Fits, Func<MoodWish, MoodWish, MoodWish> Undo)
{
    /// <summary>How far an answer moves its slider. There is room to go further by hand.</summary>
    private const float Far = 0.75f;

    private static MoodStep Of(MoodSlider s, string asks, string left, string right, bool turned = false, float far = Far, Func<MoodWish, bool>? fits = null)
    {
        var to = turned ? -far : far;
        return new(asks, new(left, w => w.With(s, -to)), new(right, w => w.With(s, to)), (w, _) => fits?.Invoke(w) ?? true, (now, was) => now.With(s, was[s]));
    }

    private static MoodStep Of(string asks, (string, SeenWhen) left, (string, SeenWhen) right, Func<MoodWish, Taste, bool> fits) =>
        new(asks, new(left.Item1, w => w.With(left.Item2)), new(right.Item1, w => w.With(right.Item2)), fits, (now, was) => now.With(was.Seen));

    /// <summary>What tells the most comes first, because one can stop after any of them.</summary>
    public static readonly MoodStep[] All =
    [
        Of(MoodSlider.Think, "What are you in the mood for?", "Fun", "Thought-provoking"),
        Of(MoodSlider.Light, "Which tone?", "Light", "Dark", turned: true),
        Of(MoodSlider.Tense, "How much excitement?", "Calm", "Intense"),
        Of("New to you, or seen before?", ("New to you", SeenWhen.New), ("Seen before", SeenWhen.Before), (_, t) => t.Any),
        Of("When did you see it?", ("Recently", SeenWhen.Recently), ("It's been a while", SeenWhen.Long), (w, t) => t.Any && w.Seen is SeenWhen.Before or SeenWhen.Recently or SeenWhen.Long),
        Of(MoodSlider.Series, "Film or series?", "Film", "Series", far: 1),
        Of(MoodSlider.Length, "How long?", "Short", "Long", fits: w => w[MoodSlider.Series] <= 0),
        Of(MoodSlider.Hidden, "How well known?", "Well known", "Hidden gem"),
        Of(MoodSlider.Age, "Classic or new?", "Classic", "New"),
    ];
}
