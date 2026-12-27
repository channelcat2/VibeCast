using System.Numerics;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The shapes of the aircraft in Airplanes, which are worked out from their measures.</summary>
public class AirframeTests
{
    private static void Whole(string id, PlaneMesh m)
    {
        Assert.True(m.Triangles.Length > 300 && m.Triangles.Length % 3 == 0, id);
        Assert.True(m.Triangles.All(t => t < m.Corners.Length), id);
        Assert.True(m.Corners.All(c => float.IsFinite(c.P.LengthSquared()) && float.IsFinite(c.N.LengthSquared()) && float.IsFinite(c.T.LengthSquared())), id);
        Assert.True(m.Numbers.Length <= PlaneMesh.NumbersLong && m.Numbers.All(n => float.IsFinite(n.LengthSquared())), id);
    }

    [Fact]
    public void Every_type_is_as_long_as_the_real_one()
    {
        Assert.All(Airframe.Every, a =>
        {
            var m = PlaneMesh.Of(a, 0.5f);
            Whole(a.Id, m);
            // The rotor of a helicopter reaches beyond it.
            if (a.Form == PlaneForm.Helicopter) return;
            // Along the way it flies, whichever axis that is.
            var (low, high) = (m.Corners.Aggregate(new Vector3(1e9f), (v, c) => Vector3.Min(v, c.P)), m.Corners.Aggregate(new Vector3(-1e9f), (v, c) => Vector3.Max(v, c.P)));
            var size = high - low;
            Assert.True(new[] { size.X, size.Y, size.Z }.Any(s => Math.Abs(s - a.Overall) < a.Overall * 0.02), $"{a.Id} is {size} and not {a.Overall} long");
        });
    }

    [Fact]
    public void Every_type_has_a_cockpit_to_sit_in()
    {
        Assert.All(Airframe.Every, a =>
        {
            Whole(a.Id, CabinMesh.Of(a));
            Assert.True(CabinMesh.Seat(a).Length() < a.Length, a.Id);
        });
    }

    /// <summary>What the makers say: how long it is without its rotor, how wide the rotor is, and how many blades that has.</summary>
    [Theory]
    [InlineData("R44", 9.0, 10.06, 2)]
    [InlineData("R22", 7.2, 7.67, 2)]
    [InlineData("AS50", 10.9, 10.69, 3)]
    [InlineData("EC30", 10.7, 10.69, 3)]
    [InlineData("EC35", 10.2, 10.2, 4)]
    [InlineData("EC45", 10.2, 11.0, 4)]
    [InlineData("H145", 11.7, 10.8, 5)]
    [InlineData("B06", 9.5, 10.16, 2)]
    [InlineData("B407", 10.6, 10.67, 4)]
    [InlineData("A109", 11.4, 11.0, 4)]
    [InlineData("A139", 13.8, 13.8, 5)]
    [InlineData("S76", 13.2, 13.41, 4)]
    [InlineData("H60", 15.4, 16.36, 4)]
    [InlineData("H47", 15.5, 18.29, 3)]
    public void Helicopters_have_the_measures_of_the_real_ones(string type, double long1, double rotor, int blades)
    {
        var (a, known) = Airframe.Of(type, PlaneForm.Helicopter);
        Assert.True(known);
        Assert.InRange(a.Length, long1 * 0.95, long1 * 1.05);
        Assert.Equal((rotor, blades), (a.PropWide, a.Blades));
    }

    [Fact]
    public void Each_helicopter_has_a_shape_of_its_own()
    {
        var all = Airframe.Every.Where(a => a.Form == PlaneForm.Helicopter).ToList();
        Assert.True(all.Count >= 28, $"{all.Count}");
        Assert.All(all, a => Assert.True(a.Own is not null && new HullShape(a).Panes.Length is > 1 and <= 6, a.Id));
        Assert.True(all.Select(a => (a.Length, a.Wide, a.Own!.Flats, a.Own.Rotor)).Distinct().Count() >= all.Count - 5);
    }

    /// <summary>Counted on photos, for some on one side only: how many windows the cabin of each business jet has on its left and on its right side.</summary>
    [Theory]
    [InlineData("C510", 3, 3)]
    [InlineData("C525", 4, 4)]
    [InlineData("C25A", 6, 6)]
    [InlineData("C25B", 7, 7)]
    [InlineData("C25C", 5, 6)]
    [InlineData("C500", 4, 4)]
    [InlineData("C550", 6, 6)]
    [InlineData("C560", 7, 7)]
    [InlineData("C56X", 5, 5)]
    [InlineData("C680", 6, 8)]
    [InlineData("C68A", 5, 5)]
    [InlineData("C700", 7, 7)]
    [InlineData("C750", 6, 7)]
    [InlineData("C650", 5, 6)]
    [InlineData("HDJT", 3, 3)]
    [InlineData("LJ45", 8, 8)]
    [InlineData("LJ60", 5, 6)]
    [InlineData("LJ31", 5, 6)]
    [InlineData("LJ35", 5, 6)]
    [InlineData("E55P", 5, 6)]
    [InlineData("E50P", 4, 4)]
    [InlineData("CL30", 6, 6)]
    [InlineData("CL60", 7, 8)]
    [InlineData("G280", 9, 10)]
    [InlineData("GALX", 7, 7)]
    [InlineData("G150", 5, 5)]
    [InlineData("E550", 7, 7)]
    [InlineData("GLF6", 8, 8)]
    [InlineData("GLF5", 7, 7)]
    [InlineData("GLF4", 6, 6)]
    [InlineData("GA6C", 7, 7)]
    [InlineData("GLEX", 13, 13)]
    [InlineData("GL5T", 11, 11)]
    [InlineData("F2TH", 9, 9)]
    [InlineData("F900", 12, 12)]
    [InlineData("FA7X", 14, 14)]
    [InlineData("FA50", 7, 7)]
    [InlineData("H25B", 6, 6)]
    [InlineData("BE40", 6, 5)]
    [InlineData("PC24", 6, 6)]
    [InlineData("E545", 5, 5)]
    [InlineData("EA50", 2, 3)]
    [InlineData("SF50", 3, 3)]
    public void Business_jets_have_as_many_windows_as_the_real_ones(string type, int left, int right)
    {
        var (a, known) = Airframe.Of(type, PlaneForm.Business);
        Assert.True(known);
        Assert.Equal((left, right), (System.Numerics.BitOperations.PopCount((uint)a.Bits(0)), System.Numerics.BitOperations.PopCount((uint)a.Bits(1))));
        // All of them lie in the row that is drawn.
        Assert.All(a.Row.Split(' '), r => Assert.Equal(r.Length, (int)Math.Round((a.PaneTo - a.PaneFrom) / a.Pitch)));
    }

    [Fact]
    public void A_type_that_is_not_known_is_said_to_be_so()
    {
        Assert.True(Airframe.Of("A320", PlaneForm.Narrow).Known);
        Assert.False(Airframe.Of("ZZZZ", PlaneForm.Narrow).Known);
        Assert.False(Airframe.Of(null, PlaneForm.Narrow).Known);
    }

    [Fact]
    public void The_white_lamp_at_the_back_is_never_in_the_opening_of_the_small_engine()
    {
        foreach (var a in Airframe.Every.Where(a => a.Own is null && a.Nose is not (NoseShape.Fighter or NoseShape.Sail)))
        {
            var hull = new HullShape(a); var (n12, n13) = (PlaneMesh.Of(a, 0.5f).Numbers[12], PlaneMesh.Of(a, 0.5f).Numbers[13]);
            var (up, low) = (hull.Top(a.Length), hull.Bottom(a.Length));
            // Far out on the wings, or above or below that opening.
            Assert.True(n12.Z > a.Wide || n12.Y < low + 0.03 || n12.Y > up, $"{a.Id}: {n12} between {low} and {up}");
            if (n13.X != 0) Assert.True(n12.W < low + 0.03, $"{a.Id} flashes at {n12.W}, over {low}");
        }
    }
}
