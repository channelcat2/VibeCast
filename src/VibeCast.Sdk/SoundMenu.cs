using VibeCast.Core;

namespace VibeCast;

/// <summary>The menu for the sound modes, for films and for plugins that play sound. Since version 3.</summary>
public static class SoundMenu
{
    public const string Icon = MenuIcons.Surround;
    private static readonly string[] Behind = ["Very low", "Low", "Normal", "High", "Very high"], Voices = ["Off", "Medium", "High"];

    public static string VoicesName(SoundChoice c) => Voices[Math.Clamp(c.Voices, 0, 2)];

    /// <param name="get">What is chosen now.</param>
    /// <param name="set">Takes the new choice. Called for each step, so that the sound follows.</param>
    /// <param name="off">What it means to have no mode.</param>
    public static IEnumerable<MenuItem> Build(Func<SoundChoice> get, Action<SoundChoice> set, string off = "Plays the original sound.")
    {
        yield return new(SoundMode.Standard, () => set(get() with { Mode = SoundMode.Off }), Then.Stay, SoundMode.Of(get().Mode) is null) { Radio = true, Help = off };
        foreach (var m in SoundMode.All) yield return new(m.Name, () => set(get() with { Mode = m.Id }), Then.Stay, get().Mode == m.Id) { Radio = true, Help = m.Help };
        yield return MenuItem.Heading("Enhancements");
        foreach (var item in Extras(get, set)) yield return item;
    }

    /// <summary>The same in few lines, where Left and Right go through the modes.</summary>
    public static IEnumerable<MenuItem> Short(Func<SoundChoice> get, Action<SoundChoice> set)
    {
        var ids = SoundMode.All.Select(m => m.Id).Prepend(SoundMode.Off).ToList();
        void Step(int way) => set(get() with { Mode = ids[(Math.Max(0, ids.IndexOf(get().Mode)) + way + ids.Count) % ids.Count] });
        return Extras(get, set).Prepend(new("Mode", () => Step(1), Then.Stay) { Value = () => SoundMode.Of(get().Mode)?.Name ?? SoundMode.Standard, Adjust = Step });
    }

    private static IEnumerable<MenuItem> Extras(Func<SoundChoice> get, Action<SoundChoice> set)
    {
        void Voice(int way) => set(get() with { Voices = (get().Voices + way + 3) % 3 });
        void Around(int way) => set(get() with { Behind = Math.Clamp(get().Behind + way, -2, 2) });
        yield return new("Dialogue boost", () => Voice(1), Then.Stay) { Value = () => VoicesName(get()), Adjust = Voice, Help = "Makes speech louder than music and effects." };
        yield return new("Night mode", () => set(get() with { Night = !get().Night }), Then.Stay) { On = () => get().Night, Adjust = _ => set(get() with { Night = !get().Night }), Help = "Evens out loud and quiet scenes and reduces bass." };
        yield return new("Surround level", () => { }, Then.Stay) { Value = () => SoundMode.Of(get().Mode) is null ? "–" : Behind[Math.Clamp(get().Behind, -2, 2) + 2], Adjust = Around, Help = "The volume of the side and rear speakers when a sound mode is on." };
    }
}
