using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The road of Neon drive: everything on it has a model, and there is never more than the graphics card is given room for.</summary>
public class RoadTripTests
{
    private static HashSet<string> Models([CallerFilePath] string here = "")
    {
        using var f = new BinaryReader(new GZipStream(File.OpenRead(Path.Combine(Path.GetDirectoryName(here)!, "../../src/VibeCast/Themes/neon-road.bin")), CompressionMode.Decompress));
        Assert.Equal("ROAD", Encoding.ASCII.GetString(f.ReadBytes(4)));
        var many = f.ReadInt32(); f.ReadInt64();
        return [.. Enumerable.Range(0, many).Select(_ => Encoding.ASCII.GetString(f.ReadBytes(56), 0, 16).TrimEnd('\0'))];
    }

    [Fact]
    public void Everything_has_a_model_and_there_is_room_for_it()
    {
        var models = Models();
        for (var t = 0.0; t < 260; t += 0.7)
        {
            var s = RoadTrip.At(t);
            Assert.All(s.Placed.Keys, m => Assert.Contains(m, models));
            Assert.InRange(s.Placed.Values.Sum(l => l.Count), 20, 768);
            Assert.InRange(s.Lights.Count, 4, 40);
            Assert.InRange(s.Cars.Count, 1, 8);
            Assert.Equal(4, s.Placed["tyre"].Count);
            Assert.InRange(s.Car.X, 0.95f, 2.75f); // It keeps to its lane.
        }
    }

    [Fact]
    public void Nothing_jumps_where_the_road_begins_anew()
    {
        // Between two pictures all that stands beside the road comes nearer by as much as the car drives.
        var end = RoadTrip.Loop / RoadTrip.Speed; const float step = 1 / 60f;
        foreach (var t in new[] { 10.0, end - step / 2 })
        {
            var (a, b) = (RoadTrip.At(t), RoadTrip.At(t + step));
            foreach (var kind in new[] { "lampost", "rail", "motel" })
                foreach (var one in a.Placed[kind].Where(p => p.Z.W > 5))
                    Assert.Contains(b.Placed[kind], p => Math.Abs(p.X.W - one.X.W) < 0.001f && Math.Abs(one.Z.W - p.Z.W - RoadTrip.Speed * step) < 0.01f);
        }
    }
}
