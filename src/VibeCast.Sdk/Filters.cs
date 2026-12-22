using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>One thing about a filter that can be turned, from Least to Most. With names it is a choice, and the value is the place in the list.</summary>
public sealed record FilterSetting(string Id, string Name, string Help, double Default, double Least, double Most, double Step)
{
    public string[]? Names { get; init; }
    /// <summary>How the value is written, such as "0%" or "0.0".</summary>
    public string Format { get; init; } = "0%";
    public string Show(double value) => Names is { } n ? n[Math.Clamp((int)Math.Round(value), 0, n.Length - 1)] : value.ToString(Format, System.Globalization.CultureInfo.CurrentCulture);
}

/// <summary>A set of values with a name.</summary>
public sealed record FilterPreset(string Id, string Name, string Help, IReadOnlyDictionary<string, double> Values);

/// <summary>Changes how moving pictures look. One object stands for the filter; Create makes the part that draws, for one graphics device.</summary>
public abstract class VideoFilter
{
    /// <summary>Such as "crt". Kept in the settings, so it never changes.</summary>
    public abstract string Id { get; }
    public abstract string Name { get; }
    public abstract string Help { get; }
    public virtual IReadOnlyList<FilterSetting> Settings => [];
    public virtual IReadOnlyList<FilterPreset> Presets => [];
    /// <summary>Whether it changes with time, so that a paused picture goes on being drawn.</summary>
    public virtual bool Moves => false;

    /// <param name="device">An ID3D11Device of feature level 11.0 or higher. The filter adds its own reference if it keeps it.</param>
    public abstract IFilterPass Create(nint device);

    /// <summary>The value of every setting: the filter's own, then the preset's, then what the person changed.</summary>
    public Dictionary<string, double> Values(FilterChoice choice)
    {
        var values = Settings.ToDictionary(s => s.Id, s => s.Default);
        if (Presets.FirstOrDefault(p => p.Id == choice.Preset) is { } preset) foreach (var (id, v) in preset.Values) values[id] = v;
        foreach (var s in Settings) if (choice.Values.TryGetValue(s.Id, out var v)) values[s.Id] = Math.Clamp(v, s.Least, s.Most);
        return values;
    }
}

/// <summary>Draws one filter on one device. Made, used and disposed on one thread, which may not be the interface's.</summary>
public interface IFilterPass : IDisposable
{
    /// <summary>
    /// Draws the picture in Source, changed, onto Target. Everything outside Picture on the target becomes black. May leave the state of the context as it likes:
    /// whoever calls puts it back.
    /// </summary>
    void Draw(in FilterFrame frame, IReadOnlyDictionary<string, double> values);
}

public enum FrameColour
{
    /// <summary>Ordinary colours, as an 8-bit screen takes them.</summary>
    Sdr,
    /// <summary>HDR10: the PQ curve, in the colours of BT.2020.</summary>
    Pq,
    /// <summary>scRGB: straight light, where 1.0 is 80 nits.</summary>
    Linear,
}

/// <summary>One picture for a filter. Lengths are in pixels. The numbers for Direct3D objects are pointers that are only good during the call.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct FilterFrame
{
    /// <summary>ID3D11DeviceContext.</summary>
    public nint Context;
    /// <summary>ID3D11ShaderResourceView of the picture, and the size of its texture.</summary>
    public nint Source;
    public int SourceWidth, SourceHeight;
    /// <summary>The part of the source with the picture, without black bars.</summary>
    public float SourceX, SourceY, SourceW, SourceH;
    /// <summary>ID3D11RenderTargetView, and the size of its texture.</summary>
    public nint Target;
    public int TargetWidth, TargetHeight;
    /// <summary>Where on the target the picture goes.</summary>
    public float X, Y, W, H;
    /// <summary>The colours of the source, and those the target wants.</summary>
    public FrameColour From, To;
    /// <summary>How bright white is on an HDR target, and the most the screen can do, in nits.</summary>
    public float WhiteNits, PeakNits;
    /// <summary>The lines and columns the picture was made with, such as 224 by 256 for a SNES game. 0 for a film.</summary>
    public int Lines, Columns;
    /// <summary>Seconds since the start, for what moves, and how many pictures came before.</summary>
    public double Time;
    public long Number;
}

/// <summary>What a person chose: a filter, one of its presets, and what they changed about that. Saved as it is.</summary>
public sealed class FilterChoice
{
    /// <summary>Null for no filter.</summary>
    public string? Filter { get; set; }
    public string? Preset { get; set; }
    public Dictionary<string, double> Values { get; set; } = [];
    public FilterChoice Copy() => new() { Filter = Filter, Preset = Preset, Values = new(Values) };
}

/// <summary>Goes through filters and their presets one by one. Each filter keeps the preset and the changes it had when it comes up again.</summary>
/// <param name="get">What is chosen now.</param>
/// <param name="set">Takes each new choice, so that the picture follows.</param>
/// <param name="off">What having no filter is called.</param>
public sealed class FilterSteps(IReadOnlyList<VideoFilter> all, Func<FilterChoice> get, Action<FilterChoice> set, string off = "Off")
{
    private readonly FilterChoice _before = get().Copy();
    private readonly Dictionary<string, FilterChoice> _had = [];

    /// <summary>Null while there is none.</summary>
    public VideoFilter? Now => all.FirstOrDefault(f => f.Id == get().Filter);
    public string Name => Now?.Name ?? off;
    /// <summary>The place in the list. The first is to have none.</summary>
    public int At => Now is { } f ? all.ToList().IndexOf(f) + 1 : 0;
    public int Count => all.Count + 1;
    public int PresetCount => Now?.Presets.Count ?? 0;
    public int PresetAt => Now is { } f ? Math.Max(0, f.Presets.ToList().FindIndex(p => p.Id == get().Preset)) : 0;
    public string PresetName => Now is { Presets.Count: > 0 } f ? f.Presets[PresetAt].Name + (get().Values.Count > 0 ? ", adjusted" : "") : "";

    public void Filter(int way)
    {
        if (Now is { } old) _had[old.Id] = get().Copy();
        var to = (At + way + Count) % Count;
        if (to == 0) { set(new()); return; }
        var f = all[to - 1];
        set(_had.TryGetValue(f.Id, out var had) ? had.Copy() : new() { Filter = f.Id, Preset = f.Presets.FirstOrDefault()?.Id });
    }

    public void Preset(int way)
    {
        if (Now is { Presets.Count: > 0 } f) set(new() { Filter = f.Id, Preset = f.Presets[(PresetAt + way + f.Presets.Count) % f.Presets.Count].Id });
    }

    /// <summary>Back to what was chosen at the start.</summary>
    public void Undo() => set(_before.Copy());
}

/// <summary>The lines of a menu that choose a filter, its preset and its settings.</summary>
public static class FilterMenu
{
    public const string Icon = "M4 5H20M7 12H17M10.5 19H13.5";

    public static string Describe(IReadOnlyList<VideoFilter> all, FilterChoice choice) =>
        all.FirstOrDefault(f => f.Id == choice.Filter) is not { } f ? "Off" : f.Presets.FirstOrDefault(p => p.Id == choice.Preset) is { } p ? $"{f.Name}, {p.Name}" : f.Name;

    /// <param name="get">What is chosen now.</param>
    /// <param name="set">Takes the new choice. Called for each step, so that the picture follows.</param>
    /// <param name="off">What having no filter is called.</param>
    public static IEnumerable<MenuItem> Build(IReadOnlyList<VideoFilter> all, Func<FilterChoice> get, Action<FilterChoice> set, string off = "Off")
    {
        yield return new(off, () => set(new()), Then.Stay, get().Filter is null) { Radio = true, Pictured = true, Help = "The picture as it is." };
        foreach (var f in all)
            yield return new(f.Name, () => set(new() { Filter = f.Id, Preset = f.Presets.FirstOrDefault()?.Id }), Then.Stay, get().Filter == f.Id) { Radio = true, Help = f.Help };
        if (all.FirstOrDefault(f => f.Id == get().Filter) is null && all.All(f => f.Presets.Count + f.Settings.Count == 0)) yield break;
        yield return MenuItem.Heading("The chosen filter");
        VideoFilter? Now() => all.FirstOrDefault(f => f.Id == get().Filter);
        yield return new("Preset", () => { }, Then.Stay)
        {
            Icon = MenuIcons.Rows, Value = () => Now() is not { } f ? "–" : f.Presets.FirstOrDefault(p => p.Id == get().Preset)?.Name ?? (f.Presets.Count == 0 ? "–" : "Own"),
            Adjust = way =>
            {
                if (Now() is not { Presets.Count: > 0 } f) return;
                var at = f.Presets.ToList().FindIndex(p => p.Id == get().Preset);
                set(new() { Filter = f.Id, Preset = f.Presets[(Math.Max(at, 0) + way + f.Presets.Count) % f.Presets.Count].Id });
            },
            Help = "Left and Right try each one. It starts from the preset's own values again.",
        };
        yield return new("Adjust", () => { })
        {
            Icon = MenuIcons.Settings, Help = "Every part of the filter by itself.",
            Sub = () => Now() is not { } f ? [MenuItem.Heading("Choose a filter first")] : f.Settings.Select(s => new MenuItem(s.Name, () => { }, Then.Stay)
            {
                Value = () => s.Show(f.Values(get())[s.Id]), Help = s.Help,
                Adjust = way =>
                {
                    var next = get().Copy();
                    var v = f.Values(next)[s.Id] + way * s.Step;
                    next.Values[s.Id] = s.Names is { } n ? (v + n.Length) % n.Length : Math.Clamp(Math.Round(v / s.Step) * s.Step, s.Least, s.Most);
                    set(next);
                },
            }).Append(new MenuItem("Back to the preset", () => set(new() { Filter = f.Id, Preset = get().Preset }), Then.Stay) { Icon = MenuIcons.Restart, Help = "Forgets every change made here." }),
        };
    }
}
