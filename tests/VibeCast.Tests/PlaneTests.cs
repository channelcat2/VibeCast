using System.Text.Json;
using System.Text.RegularExpressions;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What Airplanes needs to draw each aircraft as what it is.</summary>
public class PlaneTests
{
    private static Plane Of(string? type, PlaneKind kind = PlaneKind.Airliner, string? callsign = null, bool military = false) => new("abc123", callsign, type, kind, 51, 0, 30000, 440, 90, 0, 0, military);

    [Theory]
    [InlineData("A320", PlaneForm.Narrow, 38)]
    [InlineData("B77W", PlaneForm.Wide, 74)]
    [InlineData("B744", PlaneForm.Jumbo, 71)]
    [InlineData("A388", PlaneForm.A380, 73)]
    [InlineData("C172", PlaneForm.Small, 8)]
    [InlineData("AT76", PlaneForm.Turboprop, 27)]
    [InlineData("C17", PlaneForm.Airlifter, 53)]
    public void A_type_is_drawn_as_what_it_is(string type, PlaneForm form, double length) => Assert.Equal((form, length), PlaneForms.Of(Of(type)) is var (f, l) ? (f, Math.Round(l)) : default);

    [Fact]
    public void Types_that_nobody_listed_are_guessed()
    {
        Assert.Equal(PlaneForm.Helicopter, PlaneForms.Of(Of("ZZZZ", PlaneKind.Helicopter)).Form);
        Assert.Equal(PlaneForm.Glider, PlaneForms.Of(Of("ZZZZ", PlaneKind.Glider)).Form);
        Assert.Equal(PlaneForm.Wide, PlaneForms.Of(Of("ZZZZ", PlaneKind.Large)).Form);
        Assert.Equal(PlaneForm.Narrow, PlaneForms.Of(Of("ZZZZ", callsign: "DLH400")).Form);
        Assert.Equal(PlaneForm.Business, PlaneForms.Of(Of("ZZZZ", callsign: "N123AB")).Form);
        Assert.Equal(PlaneForm.Narrow, PlaneForms.Of(Of(null)).Form);
    }

    [Fact]
    public void The_registration_is_read()
    {
        using var doc = JsonDocument.Parse("""{"ac":[{"hex":"a1","r":"N301DQ ","t":"A21N","alt_baro":33000,"gs":440,"lat":51.5,"lon":0.1},{"hex":"a2","alt_baro":33000,"gs":440,"lat":51.5,"lon":0.1}]}""");
        Assert.Equal(["N301DQ", null], Flights.Read(doc.RootElement).Select(p => p.Registration));
    }

    // The colours and the programs are in the app itself, which only runs on Windows with a screen, so its files are read here.
    private static string Source(string file)
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(at.FullName, "VibeCast.slnx")) && !Directory.Exists(Path.Combine(at.FullName, "src", "VibeCast"))) at = at.Parent!;
        return Path.Combine(at.FullName, "src", "VibeCast", "Themes", file);
    }

    [Fact]
    public void Every_airline_with_a_name_has_its_colours_and_none_twice()
    {
        var painted = Regex.Matches(File.ReadAllText(Source("Liveries.cs")), "new\\(\"([A-Z0-9,]+)\"").SelectMany(m => m.Groups[1].Value.Split(',')).ToList();
        Assert.Equal([], Flights.Airlines.Keys.Except(painted));
        Assert.Equal([], painted.Except(Flights.Airlines.Keys));
        Assert.Equal(painted.Count, painted.Distinct().Count());
    }

    /// <summary>After a change of planes.hlsl, holidays.hlsl, valley.hlsl or themes.hlsli they have to be made anew, or everybody waits for them. tools/ThemeShots says how.</summary>
    [Theory]
    [InlineData("planes", 21)]
    [InlineData("holidays", 3)]
    [InlineData("valley", 4)]
    public void The_programs_that_come_with_the_app_are_those_of_the_text(string theme, int count)
    {
        var text = (File.ReadAllText(Source("themes.hlsli")) + "\n" + File.ReadAllText(Source(theme + ".hlsl"))).Replace("\r", "");
        var name = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..16];
        var made = Directory.GetFiles(Source("made"), "*.cso").Select(f => Path.GetFileNameWithoutExtension(f).Split('-')).Where(m => m[0] == theme).ToList();
        Assert.Equal(count, made.Count);
        Assert.All(made, m => Assert.Equal(name, m[2]));
    }
}
