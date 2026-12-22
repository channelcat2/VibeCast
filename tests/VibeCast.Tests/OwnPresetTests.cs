using System.Text.Json;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Presets of filters that people save. Every test sets them up anew, and tests of one class never run at the same time.</summary>
public sealed class OwnPresetTests : IDisposable
{
    private sealed class Tube(string id, params FilterPreset[] presets) : VideoFilter
    {
        public override string Id => id;
        public override string Name => "Picture tube";
        public override string Help => "";
        public override IReadOnlyList<FilterSetting> Settings { get; } = [new("glow", "Glow", "", 0.2, 0, 1, 0.1), new("bend", "Bend", "", 0, 0, 1, 0.1)];
        public override IReadOnlyList<FilterPreset> Presets => presets;
        public override IFilterPass Create(nint device) => throw new NotSupportedException();
    }

    private static readonly Tube Crt = new("crt", new("tv", "Living room", "", new Dictionary<string, double> { ["glow"] = 0.5 }), new("arcade", "Arcade", "", new Dictionary<string, double> { ["bend"] = 0.3 }));
    private static readonly Tube Bare = new("bare");
    private List<OwnPreset>? _saved;
    private FilterChoice _now = new() { Filter = "crt", Preset = "tv" };

    public OwnPresetTests() => OwnPresets.Start(null, all => _saved = all);
    public void Dispose() => OwnPresets.Start(null, null);

    private FilterSteps Steps() => new([Crt, Bare], () => _now, c => _now = c);

    [Fact]
    public void KeepsThePictureAsItIs()
    {
        _now.Values["bend"] = 0.7;
        var p = OwnPresets.Add(Crt, _now, " Evening ");
        Assert.Equal(("Evening", "tv", 0.5, 0.7), (p.Name, p.From, p.Values["glow"], p.Values["bend"]));
        Assert.Equal(p, Assert.Single(_saved!));
        _now = OwnPresets.Choose(p);
        Assert.Equal((0.5, 0.7), (Crt.Values(_now)["glow"], Crt.Values(_now)["bend"]));
        Assert.Equal("Evening", Steps().PresetName);
        Assert.Equal(0.5, Crt.Presets[0].Values["glow"]); // The built-in one is as before.
        Assert.False(Crt.Presets[0].Values.ContainsKey("bend"));
    }

    [Fact]
    public void WhatUsesItFollowsAChangeAndKeepsItsPictureAfterwards()
    {
        var p = OwnPresets.Add(Crt, _now, "Mine");
        var game = OwnPresets.Choose(p);
        var adjusted = game.Copy();
        (adjusted.Adjusted, adjusted.Values["glow"]) = (true, 0.9);
        OwnPresets.Change(p with { Name = "Ours", Values = new() { ["glow"] = 0.1, ["bend"] = 0 } });
        Assert.Equal((0.1, "Ours"), (Crt.Values(game)["glow"], game.NameOf(Crt)));
        Assert.Equal(0.9, Crt.Values(adjusted)["glow"]);
        OwnPresets.Remove(p);
        Assert.Empty(_saved!);
        Assert.Equal((0.5, "Living room", true), (Crt.Values(game)["glow"], game.NameOf(Crt), game.Changed));
        Assert.Equal(0.9, Crt.Values(adjusted)["glow"]);
    }

    [Fact]
    public void GoesThroughBuiltInOnesThenTheirs()
    {
        OwnPresets.Add(Crt, _now, "Mine");
        var s = Steps();
        Assert.Equal(3, s.PresetCount);
        s.Preset(1);
        Assert.Equal(("Arcade", 1), (s.PresetName, s.PresetAt));
        s.Preset(1);
        Assert.Equal(("Mine", 2), (s.PresetName, s.PresetAt));
        (_now.Adjusted, _now.Values["bend"]) = (true, 1);
        Assert.Equal("Mine, adjusted", s.PresetName);
        s.Preset(1);
        Assert.Equal(("Living room", 0, null), (s.PresetName, s.PresetAt, _now.Own));
        s.Preset(-1);
        Assert.Equal(("Mine", 0.0), (s.PresetName, Crt.Values(_now)["bend"]));
    }

    [Fact]
    public void AFilterWithoutPresetsCanHaveTheirs()
    {
        _now = new() { Filter = "bare" };
        var s = Steps();
        Assert.Equal((0, ""), (s.PresetCount, s.PresetName));
        s.Preset(1);
        _now.Values["glow"] = 1;
        OwnPresets.Add(Bare, _now, "Mine");
        Assert.Equal((2, "Standard, adjusted"), (s.PresetCount, s.PresetName));
        s.Preset(1);
        Assert.Equal(("Mine", 1.0), (s.PresetName, Bare.Values(_now)["glow"]));
        s.Preset(1);
        Assert.Equal(("Standard", 0.2), (s.PresetName, Bare.Values(_now)["glow"]));
    }

    [Fact]
    public void NamesAreTheirOwn()
    {
        Assert.NotNull(OwnPresets.Wrong(Crt, "living ROOM "));
        Assert.Equal("Living room 2", OwnPresets.Suggest(Crt, _now));
        var p = OwnPresets.Add(Crt, _now, "Living room 2");
        Assert.NotNull(OwnPresets.Wrong(Crt, "living room 2"));
        Assert.Null(OwnPresets.Wrong(Crt, "LIVING room 2", p)); // Only written another way.
        Assert.Null(OwnPresets.Wrong(Bare, "Living room 2"));
        Assert.Equal("Living room 3", OwnPresets.Suggest(Crt, OwnPresets.Choose(p)));
        var long1 = OwnPresets.Add(Crt, _now, new string('m', OwnPresets.LongestName));
        Assert.InRange(OwnPresets.Suggest(Crt, OwnPresets.Choose(long1)).Length, 1, OwnPresets.LongestName);
    }

    [Fact]
    public void SurvivesTheSettingsFile()
    {
        var p = OwnPresets.Add(Crt, _now, "Mine");
        var file = JsonSerializer.Serialize(_saved);
        var choice = JsonSerializer.Deserialize<FilterChoice>(JsonSerializer.Serialize(OwnPresets.Choose(p)))!;
        OwnPresets.Start(JsonSerializer.Deserialize<List<OwnPreset>>(file), null);
        Assert.Equal("Mine", choice.NameOf(Crt));
        Assert.Equal(0.5, Crt.Values(choice)["glow"]);
        OwnPresets.Start(JsonSerializer.Deserialize<List<OwnPreset>>("""[{ "Name": "broken" }, null]""")!, null);
        Assert.Empty(OwnPresets.All);
        // From before there were any.
        Assert.False(JsonSerializer.Deserialize<FilterChoice>("""{ "Filter": "crt", "Preset": "tv", "Values": {} }""")!.Changed);
    }
}
