using System.Text.RegularExpressions;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The real land below Airplanes.</summary>
public class TrueLandTests
{
    [Theory]
    [InlineData(20, 45, 70, -400, 0, true)] // Deep sea.
    [InlineData(70, 85, 80, -60, 0, true)] // Off a river, full of sand.
    [InlineData(25, 45, 60, 0, 0, true)] // Off the coast.
    [InlineData(70, 110, 60, -4, 0, false)] // A polder.
    [InlineData(190, 170, 140, -80, 0, false)] // Death Valley.
    [InlineData(15, 30, 50, 300, 0, true)] // A lake.
    [InlineData(15, 30, 50, 1800, 0.4, false)] // The shadow of a mountain.
    [InlineData(35, 60, 35, 200, 0, false)] // A wood.
    [InlineData(150, 145, 140, 60, 0, false)] // A city.
    public void Water_is_told_from_land(float r, float g, float b, double metres, double steep, bool water) => Assert.Equal(water, TrueLand.IsWater(r, g, b, metres, steep));

    private static (int R, int G, int B, bool Land)[] Read(byte[] s)
    {
        var (a, b, which) = (BitConverter.ToUInt16(s, 0), BitConverter.ToUInt16(s, 2), BitConverter.ToUInt32(s, 4));
        static (int R, int G, int B) Wide(int c) => ((c >> 11) * 255 / 31, (c >> 5 & 63) * 255 / 63, (c & 31) * 255 / 31);
        var (p, q) = (Wide(a), Wide(b));
        (int, int, int, bool) Mix(int m, int n) => ((p.R * m + q.R * n) / (m + n), (p.G * m + q.G * n) / (m + n), (p.B * m + q.B * n) / (m + n), true);
        var four = a > b ? new[] { Mix(1, 0), Mix(0, 1), Mix(2, 1), Mix(1, 2) } : [Mix(1, 0), Mix(0, 1), Mix(1, 1), (0, 0, 0, false)];
        return [.. Enumerable.Range(0, 16).Select(i => four[which >> (i * 2) & 3])];
    }

    /// <summary>Read as a graphics card reads them, the blocks still have their colours, and the coast is where it was.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(16)]
    public void Blocks_keep_colours_and_coast(int water)
    {
        var all = new byte[64];
        for (var i = 0; i < 16; i++) (all[i * 4], all[i * 4 + 1], all[i * 4 + 2], all[i * 4 + 3]) = ((byte)(40 + i * 6), (byte)(60 + i * 8), (byte)(90 + i * 9), (byte)(i < water ? 0 : 255));
        var to = new byte[8];
        TrueLand.Block(all, 4, 0, 0, to);
        var got = Read(to);
        for (var i = 0; i < 16; i++)
        {
            Assert.Equal(i >= water, got[i].Land);
            if (i >= water) Assert.True(Math.Abs(got[i].R - all[i * 4 + 2]) < 30 && Math.Abs(got[i].G - all[i * 4 + 1]) < 30 && Math.Abs(got[i].B - all[i * 4]) < 30, $"{i}: {got[i]}");
        }
    }

    /// <summary>The land is put together and drawn by two programs, which have to mean the same place.</summary>
    [Fact]
    public void The_picture_reads_the_land_where_it_was_put()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(at.FullName, "src", "VibeCast", "Themes", "planes.hlsl"))) at = at.Parent!;
        var m = Regex.Match(File.ReadAllText(Path.Combine(at.FullName, "src", "VibeCast", "Themes", "planes.hlsl")), @"Middle = ([\d.]+), Deep2 = ([\d.]+);");
        var (middle, deep) = (double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
        foreach (var p in new[] { -92, -30, -4, 0, 0.2, 11, 60, 92 })
        {
            Assert.Equal(Math.Sign(p) * Math.Log(1 + Math.Abs(p) / middle) / deep * 0.5 + 0.5, TrueLand.At(p), 0.0001);
            Assert.Equal(p, TrueLand.From(TrueLand.At(p)), 6);
        }
    }

    [Fact]
    public void Snow_stays_lower_the_farther_north_one_is()
    {
        Assert.InRange(TrueLand.SnowOf(47), 2800, 3400); // The Alps.
        Assert.InRange(TrueLand.SnowOf(-3), 5000, 5400); // Kilimanjaro.
        Assert.InRange(TrueLand.SnowOf(64), 1500, 2100);
    }
}
