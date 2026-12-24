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

    [Fact]
    public void A_type_that_is_not_known_is_said_to_be_so()
    {
        Assert.True(Airframe.Of("A320", PlaneForm.Narrow).Known);
        Assert.False(Airframe.Of("ZZZZ", PlaneForm.Narrow).Known);
        Assert.False(Airframe.Of(null, PlaneForm.Narrow).Known);
    }
}
