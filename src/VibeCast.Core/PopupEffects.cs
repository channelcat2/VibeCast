namespace VibeCast.Core;

/// <summary>What a <see cref="Popup"/> can let happen on the screen, by name. Since version 46.</summary>
public static class PopupEffects
{
    /// <summary>Each with what it looks like. Those that begin at a place take that of the popup, and the others fill the screen for a moment.</summary>
    public static IReadOnlyDictionary<string, string> All { get; } = new Dictionary<string, string>
    {
        ["confetti"] = "paper shoots up from both lower corners and flutters down",
        ["fireworks"] = "several rockets burst in the upper half, for a big win",
        ["burst"] = "the emoji flies out of the place in all directions",
        ["emoji_rain"] = "the emoji rains down over the whole screen",
        ["emoji_big"] = "the emoji lands large at the place with a thump, like a stamp",
        ["sparkles"] = "small stars glitter around the place",
        ["stars"] = "golden stars fly out of the place",
        ["hearts"] = "hearts rise from the place",
        ["bubbles"] = "bubbles rise from below over the whole screen",
        ["balloons"] = "balloons rise from below",
        ["money"] = "bills rain down",
        ["petals"] = "rose petals drift down",
        ["snow"] = "snow falls for a while",
        ["feathers"] = "feathers drift down",
        ["roses"] = "roses are thrown in from below, as for a great performance",
        ["tomatoes"] = "tomatoes hit the screen, for something awful",
        ["ducks"] = "rubber ducks drop in and bounce",
        ["notes"] = "music notes float up from the place",
        ["smoke"] = "a puff of smoke at the place",
        ["explosion"] = "a cartoon blast at the place",
        ["shockwave"] = "a ring of light runs out from the place",
        ["spotlight"] = "slow rays of light turn behind the place, for somebody's entrance",
        ["circle"] = "a drawn ring around the place for some seconds, to point something out",
        ["arrow"] = "an arrow that bobs beside the place and points at it",
        ["flight"] = "the emoji flies across the whole screen, past the place",
    };
}

/// <summary>What a <see cref="Popup"/> can let be heard, by name. Since version 46.</summary>
public static class PopupSounds
{
    public static IReadOnlyDictionary<string, string> All { get; } = new Dictionary<string, string>
    {
        ["pop"] = "small and quick", ["ding"] = "one bright bell", ["chime"] = "a few soft notes", ["tick"] = "hardly there", ["correct"] = "right answer", ["wrong"] = "wrong answer, a buzzer",
        ["coin"] = "a point won", ["kaching"] = "a till", ["level_up"] = "quick steps upward", ["fanfare"] = "trumpets", ["big_win"] = "a large, shining fanfare", ["win"] = "a short one",
        ["drumroll"] = "tension before something", ["rimshot"] = "after a joke", ["sad_trombone"] = "a failure", ["aww"] = "a small failure", ["applause"] = "a crowd claps", ["crickets"] = "nobody laughs",
        ["gong"] = "something important begins", ["bell"] = "a bell at a fair", ["heartbeat"] = "fear", ["suspense"] = "swells darkly", ["magic"] = "a harp and small bells, for a spell", ["whoosh"] = "something flies by",
        ["boom"] = "an explosion", ["thud"] = "something heavy lands", ["glass"] = "it shatters", ["splat"] = "something wet lands", ["airhorn"] = "loud and silly", ["guitar"] = "a rock riff",
        ["cheers"] = "glasses touch", ["gulp"] = "somebody drinks", ["cork"] = "a bottle is opened", ["burp"] = "silly", ["quack"] = "a duck", ["kiss"] = "a kiss", ["pistol"] = "a shot",
    };
}
