namespace VibeCast;

/// <summary>The lines of a menu that choose a filter, its preset and its settings, and keep presets of one's own.</summary>
public static class FilterMenu
{
    public const string Icon = "M4 5H20M7 12H17M10.5 19H13.5";
    private const string None = "–", First = "Choose a filter first";

    public static string Describe(IReadOnlyList<VideoFilter> all, FilterChoice choice) =>
        all.FirstOrDefault(f => f.Id == choice.Filter) is not { } f ? "Off" : choice.NameOf(f) is { } p ? $"{f.Name}, {p}" : f.Name;

    /// <summary>Few lines, so that adjusting is close: the filter and its preset change with Left and Right, and OK opens the whole list of each.</summary>
    /// <param name="get">What is chosen now.</param>
    /// <param name="set">Takes the new choice. Called for each step, so that the picture follows.</param>
    /// <param name="off">What having no filter is called.</param>
    public static IEnumerable<MenuItem> Build(IReadOnlyList<VideoFilter> all, Func<FilterChoice> get, Action<FilterChoice> set, string off = "Off")
    {
        var steps = new FilterSteps(all, get, set, off);
        VideoFilter? Now() => steps.Now;

        yield return new("Filter", () => { }, Then.Stay)
        {
            Icon = Icon, Pictured = true, Value = () => steps.Name, Adjust = steps.Filter, Help = "Left and Right try each one. OK shows them all.",
            Sub = () => all.Select(f => new MenuItem(f.Name, () => set(new() { Filter = f.Id, Preset = f.Presets.FirstOrDefault()?.Id }), Then.Stay, Now() == f) { Radio = true, Help = f.Help })
                .Prepend(new(off, () => set(new()), Then.Stay, Now() is null) { Radio = true, Help = "The picture as it is." }),
        };
        if (all.All(f => f.Presets.Count + f.Settings.Count == 0)) yield break;
        yield return new("Preset", () => { }, Then.Stay)
        {
            Icon = MenuIcons.Rows, Value = () => steps.PresetCount > 0 ? steps.PresetName : None, Adjust = steps.Preset,
            Help = "Left and Right try each one, with its own values again. OK shows them all.",
            Sub = () => Now() is not { } f ? [MenuItem.Heading(First)]
                : FilterSteps.Presets(f).Select((p, i) => new MenuItem(p.Name, () => set(p.Choice.Copy()), Then.Stay, i == steps.PresetAt) { Radio = true, Help = p.Help, Value = p.Choice.Own is null ? null : () => "Yours" }),
        };
        yield return new("Adjust", () => { })
        {
            Icon = MenuIcons.Settings, Help = "Every part of the filter by itself.",
            Sub = () => Now() is not { } f ? [MenuItem.Heading(First)] : Parts(f, get, set),
        };
        yield return SaveNew(Now, get, set);
        if (OwnPresets.All.Any(p => all.Any(f => f.Id == p.Filter)))
            yield return new("Your presets", () => { }) { Icon = MenuIcons.Person, Value = () => OwnPresets.All.Count(p => all.Any(f => f.Id == p.Filter)).ToString(), Help = "Rename or remove the ones you saved.", Sub = () => Yours(all, get, set) };
    }

    private static IEnumerable<MenuItem> Parts(VideoFilter f, Func<FilterChoice> get, Action<FilterChoice> set)
    {
        foreach (var s in f.Settings)
            yield return new(s.Name, () => { }, Then.Stay)
            {
                Value = () => s.Show(f.Values(get())[s.Id]), Help = s.Help,
                Adjust = way =>
                {
                    var (next, now) = (get().Copy(), f.Values(get()));
                    if (OwnPresets.Of(next) is not null) (next.Values, next.Adjusted) = (new(now), true);
                    var v = now[s.Id] + way * s.Step;
                    next.Values[s.Id] = s.Names is { } n ? (v + n.Length) % n.Length : Math.Clamp(Math.Round(v / s.Step) * s.Step, s.Least, s.Most);
                    set(next);
                },
            };
        yield return MenuItem.Heading("What you changed");
        if (OwnPresets.Of(get()) is { } own) yield return Into(f, own, get, set);
        yield return SaveNew(() => f, get, set);
        yield return new("Back to the preset", () => set(OwnPresets.Of(get()) is { } p ? OwnPresets.Choose(p) : new() { Filter = f.Id, Preset = get().Preset }), Then.Stay)
            { Icon = MenuIcons.Restart, Help = "Forgets every change since the preset was chosen." };
    }

    private static MenuItem SaveNew(Func<VideoFilter?> now, Func<FilterChoice> get, Action<FilterChoice> set) => new("Save as a new preset", () => { }, Then.Stay)
    {
        Icon = MenuIcons.Plus, Value = () => now() is null ? First : "", Help = "Keeps the picture as it is now, for films and games. The preset it came from stays as it was.",
        Write = () => now() is not { } f ? null : new("Yours will be in the list of presets of this filter, for films and games.", OwnPresets.Suggest(f, get()), name =>
        {
            if (OwnPresets.Wrong(f, name) is { } wrong) return wrong;
            set(OwnPresets.Choose(OwnPresets.Add(f, get(), name)));
            return null;
        }),
    };

    /// <summary>Puts the changes into the preset of their own that is chosen.</summary>
    private static MenuItem Into(VideoFilter f, OwnPreset p, Func<FilterChoice> get, Action<FilterChoice> set) => new($"Save in “{p.Name}”", () =>
    {
        if (OwnPresets.Of(get()) is not { } now || now.Id != p.Id || !get().Changed) return;
        now = now with { Values = f.Values(get()) };
        OwnPresets.Change(now);
        set(OwnPresets.Choose(now));
    }, Then.Stay)
    { Icon = MenuIcons.Check, Value = () => OwnPresets.Of(get())?.Id == p.Id && get().Changed ? "" : "Saved", Help = "Changes your preset, wherever it is used." };

    private static IEnumerable<MenuItem> Yours(IReadOnlyList<VideoFilter> all, Func<FilterChoice> get, Action<FilterChoice> set) =>
        from p in OwnPresets.All
        let f = all.FirstOrDefault(f => f.Id == p.Filter)
        where f is not null
        select new MenuItem(p.Name, () => { }, Current: OwnPresets.Of(get()) == p) { Value = () => f.Name, Sub = () => One(all, f, p, get, set) };

    private static IEnumerable<MenuItem> One(IReadOnlyList<VideoFilter> all, VideoFilter f, OwnPreset p, Func<FilterChoice> get, Action<FilterChoice> set)
    {
        p = OwnPresets.All.FirstOrDefault(o => o.Id == p.Id) ?? p;
        yield return new("Use it", () => set(OwnPresets.Choose(p)), Then.Stay) { Icon = MenuIcons.Play, Value = () => OwnPresets.Of(get())?.Id == p.Id && !get().Changed ? "It is on" : "", Help = $"Shows the picture with {f.Name} and this preset." };
        if (OwnPresets.Of(get())?.Id == p.Id && get().Changed) yield return Into(f, p, get, set);
        yield return new("Rename", () => { }, Then.Stay)
        {
            Icon = MenuIcons.Rows,
            Write = () => new("Whatever uses this preset goes on using it.", p.Name, name =>
            {
                if (OwnPresets.Wrong(f, name, p) is { } wrong) return wrong;
                OwnPresets.Change((OwnPresets.All.FirstOrDefault(o => o.Id == p.Id) ?? p) with { Name = name.Trim() });
                return null;
            }) { Backs = 2 }, // This list has the old name over it.
        };
        yield return new("Remove", () => { })
        {
            Icon = MenuIcons.Trash, Help = "Films and games that use it keep their picture.",
            Sub = () =>
            [
                new("Keep it", () => { }, Then.Stay) { Icon = MenuIcons.Previous, Backs = () => 1 },
                // The list of them goes too with the last one.
                new($"Remove “{p.Name}”", () => OwnPresets.Remove(p), Then.Stay) { Icon = MenuIcons.Trash, Help = "This can't be undone. Films and games that use it keep their picture.", Backs = () => OwnPresets.All.Any(o => all.Any(x => x.Id == o.Filter)) ? 2 : 3 },
            ],
        };
    }
}
