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

    /// <summary>Only for films and online videos. Plugins with games never see it in <see cref="IPluginHost.Filters"/>. Since version 39.</summary>
    public virtual bool VideosOnly => false;

    /// <param name="device">An ID3D11Device of feature level 11.0 or higher. The filter adds its own reference if it keeps it.</param>
    public abstract IFilterPass Create(nint device);

    /// <summary>
    /// The same filter for a video on a website, which the page draws itself with WebGL. The frame has all sizes and colours, but no Direct3D objects.
    /// Asked for again with each new size and each change of the values. Null when the filter only works on films and games. Since version 38.
    /// </summary>
    public virtual WebFilter? ForWeb(in FilterFrame frame, IReadOnlyDictionary<string, double> values) => null;

    /// <summary>The value of every setting: the filter's own, then the preset's, then what the person changed or saved.</summary>
    public Dictionary<string, double> Values(FilterChoice choice)
    {
        var values = Settings.ToDictionary(s => s.Id, s => s.Default);
        if (Presets.FirstOrDefault(p => p.Id == choice.Preset) is { } preset) foreach (var (id, v) in preset.Values) values[id] = v;
        // A preset of their own is looked up, so that everything that uses it follows when it is changed.
        var theirs = !choice.Adjusted && OwnPresets.Of(choice) is { } own ? own.Values : choice.Values;
        foreach (var s in Settings) if (theirs.TryGetValue(s.Id, out var v)) values[s.Id] = Math.Clamp(v, s.Least, s.Most);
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

/// <summary>
/// A filter as steps that a website's page carries out for each picture of its video. Since version 38. Each shader is a WebGL 2 fragment shader, with the
/// coordinates v_Uv from 0 to 1, a uniform block Frame that gets the constants, and Flip: the height of the screen in the last step, else 0, as the page
/// counts its lines from below. It reads the video as Src and layers as A and B, each with _at for smooth reading and _of for single texels.
/// </summary>
/// <param name="Turns">The steps of one picture. With two lists, pictures take turns between them.</param>
/// <param name="TimeAt">Where in the constants the page writes the seconds, a float.</param>
/// <param name="NumberAt">Where it writes the number of the picture, an unsigned integer.</param>
public sealed record WebFilter(IReadOnlyDictionary<string, string> Shaders, IReadOnlyList<WebLayer> Layers, IReadOnlyList<IReadOnlyList<WebStep>> Turns, int TimeAt, int NumberAt);
/// <summary>A texture between two steps, of half floats or full ones. Since version 38.</summary>
public sealed record WebLayer(int Width, int Height, bool Full)
{
    /// <summary>Up to four textures that a step writes at once. A shader reads the others as A1, A2, A3 and B1, B2, B3. Since version 39.</summary>
    public int Sheets { get; init; } = 1;
}
/// <summary>One shader over the whole of a layer, or over a part of the screen (x, y, width, height), with black around it. Layers go by their place in the list. Since version 38.</summary>
public sealed record WebStep(string Shader, int To, int Source, int A, int B, float[]? Part, byte[] Constants)
{
    public const int Screen = -1, Video = -1, Nothing = -2;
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
    /// <summary>
    /// The size a film was made in, as far as it is shown, when the source has it enlarged or shrunk for the screen already. Without subtitles, which come in the size
    /// of the source. 0 when the source is as it was made. Since version 39.
    /// </summary>
    public int MadeWidth, MadeHeight;
    /// <summary>For a website: how often the filter was too slow for this video. One that can take less time then should, a little more each time. Since version 39.</summary>
    public int TooSlow;
}

/// <summary>What a person chose: a filter, one of its presets, and what they changed about that. Saved as it is.</summary>
public sealed class FilterChoice
{
    /// <summary>Null for no filter.</summary>
    public string? Filter { get; set; }
    public string? Preset { get; set; }
    /// <summary>With a preset of their own, this is all of its values, so that the picture stays the same once that preset is removed.</summary>
    public Dictionary<string, double> Values { get; set; } = [];
    /// <summary>The preset of their own, see <see cref="OwnPresets"/>. Preset is the built-in one it was made from. Since version 14.</summary>
    public string? Own { get; set; }
    /// <summary>Something was changed since the preset of their own was chosen. Says nothing about built-in ones. Since version 14.</summary>
    public bool Adjusted { get; set; }
    public FilterChoice Copy() => new() { Filter = Filter, Preset = Preset, Values = new(Values), Own = Own, Adjusted = Adjusted };

    /// <summary>It is not as its preset any more.</summary>
    internal bool Changed => OwnPresets.Of(this) is null ? Values.Count > 0 : Adjusted;
    /// <summary>The name of its preset. Null when it has none, or one that is not there any more.</summary>
    internal string? NameOf(VideoFilter f) => OwnPresets.Of(this)?.Name ?? f.Presets.FirstOrDefault(p => p.Id == Preset)?.Name;
}

/// <summary>A preset somebody saved. From is the built-in one it was made from, and the values are all the filter had then.</summary>
public sealed record OwnPreset(string Id, string Filter, string? From, string Name, Dictionary<string, double> Values);

/// <summary>
/// The presets people saved, for films and every plugin with moving pictures. VibeCast keeps them in its settings, and FilterMenu makes, changes
/// and removes them. Those that come with a filter are never touched. May be read on any thread.
/// </summary>
public static class OwnPresets
{
    public const int LongestName = 30;
    private static volatile IReadOnlyList<OwnPreset> _all = [];
    private static Action<List<OwnPreset>>? _save;

    public static IReadOnlyList<OwnPreset> All => _all;
    /// <summary>The one that was chosen, or null when it is a built-in one or was removed.</summary>
    public static OwnPreset? Of(FilterChoice choice) => choice.Own is { } id ? _all.FirstOrDefault(p => p.Id == id && p.Filter == choice.Filter) : null;

    internal static void Start(IEnumerable<OwnPreset>? all, Action<List<OwnPreset>>? save) =>
        (_all, _save) = ((all ?? []).Where(p => p is { Id: not null, Filter: not null, Name: not null, Values: not null }).ToList(), save);

    internal static IEnumerable<OwnPreset> For(VideoFilter f) => _all.Where(p => p.Filter == f.Id);
    internal static FilterChoice Choose(OwnPreset p) => new() { Filter = p.Filter, Preset = p.From, Own = p.Id, Values = new(p.Values) };

    /// <summary>What is wrong with a name, or null.</summary>
    /// <param name="but">The one that gets the name, which may keep its own.</param>
    internal static string? Wrong(VideoFilter f, string name, OwnPreset? but = null) =>
        f.Presets.Any(p => Same(p.Name, name)) ? $"“{name.Trim()}” is a built-in preset. Choose another name."
        : For(f).Any(p => p.Id != but?.Id && Same(p.Name, name)) ? $"A preset named “{name.Trim()}” already exists. Choose another name." : null;

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.CurrentCultureIgnoreCase);

    /// <summary>A name nobody has yet, such as "Arcade 2".</summary>
    internal static string Suggest(VideoFilter f, FilterChoice choice)
    {
        var name = choice.NameOf(f) ?? f.Name;
        if (name.LastIndexOf(' ') is > 0 and var cut && int.TryParse(name[(cut + 1)..], out _)) name = name[..cut];
        if (name.Length > LongestName - 4) name = name[..(LongestName - 4)].TrimEnd();
        var n = 2;
        while (Wrong(f, $"{name} {n}") is not null) n++;
        return $"{name} {n}";
    }

    /// <summary>Saves what is chosen as a new one.</summary>
    internal static OwnPreset Add(VideoFilter f, FilterChoice choice, string name)
    {
        var p = new OwnPreset(Guid.NewGuid().ToString("N"), f.Id, choice.Preset, name.Trim(), f.Values(choice));
        Keep([.. _all, p]);
        return p;
    }

    /// <summary>Puts it in the place of the one with its id.</summary>
    internal static void Change(OwnPreset p) => Keep([.. _all.Select(o => o.Id == p.Id ? p : o)]);
    internal static void Remove(OwnPreset p) => Keep([.. _all.Where(o => o.Id != p.Id)]);
    private static void Keep(List<OwnPreset> all) { _all = all; _save?.Invoke([.. all]); }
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
    /// <summary>The presets of the filter, then those people saved.</summary>
    public int PresetCount => Now is { } f && Presets(f).Count is var n && (n > 1 || f.Presets.Count > 0) ? n : 0;
    public int PresetAt => Now is { } f ? Place(f) : 0;
    public string PresetName => PresetCount > 0 ? Presets(Now!)[PresetAt].Name + (get().Changed ? ", adjusted" : "") : "";

    /// <summary>What a filter without presets of its own is called as it comes, beside those people saved.</summary>
    internal const string Plain = "Standard";

    internal static List<(string Name, string Help, FilterChoice Choice)> Presets(VideoFilter f) =>
    [
        .. f.Presets.Count == 0 ? [(Plain, "The default settings.", new FilterChoice { Filter = f.Id })] : f.Presets.Select(p => (p.Name, p.Help, new FilterChoice { Filter = f.Id, Preset = p.Id })),
        .. OwnPresets.For(f).Select(p => (p.Name, f.Presets.FirstOrDefault(b => b.Id == p.From) is { } from ? $"Custom preset based on {from.Name}." : "Custom preset.", OwnPresets.Choose(p))),
    ];

    private int Place(VideoFilter f)
    {
        var (now, own) = (get(), OwnPresets.Of(get())?.Id);
        return Math.Max(0, Presets(f).FindIndex(p => p.Choice.Own == own && (own is not null || p.Choice.Preset == now.Preset)));
    }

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
        if (PresetCount is > 0 and var n) set(Presets(Now!)[(PresetAt + way + n) % n].Choice);
    }

    /// <summary>Back to what was chosen at the start.</summary>
    public void Undo() => set(_before.Copy());
}
