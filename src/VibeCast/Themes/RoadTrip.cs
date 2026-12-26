using System.Numerics;

namespace VibeCast;

/// <summary>
/// The way Neon drive goes: what stands where along it, who else drives there, and how the car lies on the road. After <see cref="Loop"/> metres it begins anew.
/// x goes to the right from the middle of the road, y up and z along it. Everything follows from the time alone, so a picture can be drawn for any moment.
/// </summary>
internal static class RoadTrip
{
    public const float Loop = 2048, Speed = 17, Lane = 1.85f, Ahead = 5.9f, Wide = 0.36f, Base = 1.37f; // The car is so far ahead of the camera.
    /// <summary>The road winds in two long waves, one within the other: the same numbers as in neon.hlsl.</summary>
    private static readonly Vector2 Winds = new(0.115f, 0.205f), Sways = new(0.088f, 0.028f);
    public const float GalleryFrom = 1260, GalleryTo = 1440;

    /// <param name="Turn">Around its upright axis, in radians.</param>
    /// <param name="Flip">Mirrored, for the other side of the road.</param>
    internal readonly record struct Thing(string Model, float X, float At, float Turn = 0, bool Flip = false, float Size = 1, float Y = 0, uint Paint = 0);
    /// <summary>What gives light to the road and to the cars.</summary>
    internal readonly record struct Shine(Vector3 At, Vector3 Colour);

    /// <summary>One of the things there, as the graphics card gets it: three rows that say where each corner goes, then how much of it shows, how fast it turns, and its paint.</summary>
    internal struct Placed { public Vector4 X, Y, Z, More; }

    private static readonly Vector3 Cool = new(0.12f, 0.72f, 1.0f), Rosy = new(1.0f, 0.16f, 0.52f);
    private static readonly (Thing[] Things, Shine[] Shines) Way = Build();
    public static IReadOnlyList<Thing> Things => Way.Things;
    public static IReadOnlyList<Shine> Shines => Way.Shines;

    private static (Thing[], Shine[]) Build()
    {
        var all = new List<Thing>(); var lights = new List<Shine>();
        var r = new Random(85);
        float Any(float a, float b) => a + (float)r.NextDouble() * (b - a);
        void Put(string m, float x, float at, float turn = 0, bool flip = false, float size = 1, float y = 0, uint paint = 0) => all.Add(new(m, x, at, turn, flip, size, y, paint));
        void Light(float x, float y, float at, float red, float green, float blue, float much) => lights.Add(new(new(x, y, at), new Vector3(red, green, blue) * much));
        void House(string m, float x, float at, float half, Vector3 colour, float much)
        {
            Put(m, x, at);
            Light(x + 2.4f, 2.6f, at - half * 0.5f, colour.X, colour.Y, colour.Z, much); Light(x + 2.4f, 2.6f, at + half * 0.5f, colour.X, colour.Y, colour.Z, much);
        }
        Vector3 warm = new(1, 0.62f, 0.36f), pink = new(1, 0.22f, 0.50f), cyan = new(0.20f, 0.75f, 1), white = new(0.9f, 0.95f, 1);
        uint[] paints = [0xB8C0C8, 0x24304A, 0xA82A34, 0x2A6A62, 0xD8C8A8, 0x5A2A6A, 0x18181C];
        void Parked(float x, float at) => Put(new[] { "sedan", "van", "coupe" }[r.Next(3)], x, at, r.Next(4) == 0 ? MathF.PI : 0, false, 1, 0, paints[r.Next(paints.Length)]);

        // The strip: low houses behind a place to park.
        const float back = -13.2f, near = -8.4f;
        Put("motelsign", -8.6f, 20); Light(-8.6f, 4, 18.5f, 1, 0.3f, 0.6f, 9);
        House("motel", back, 46, 13, pink, 8); Parked(-9.6f, 40); Parked(-9.4f, 47.5f); Parked(-9.6f, 56);
        House("diner", back + 1, 80, 8, warm, 11); Parked(-9.4f, 78);
        House("shops", back + 1.5f, 112, 12, new(1, 0.5f, 0.5f), 10); Parked(-9.0f, 106); Parked(-9.1f, 118);
        Put("gas", -8.4f, 150); Light(-12, 4.6f, 145, 0.9f, 0.95f, 1, 16); Light(-12, 4.6f, 155, 0.9f, 0.95f, 1, 16); Parked(-9.9f, 150);
        House("hotel0", near - 1, 182, 7, cyan, 9); House("hotel1", near - 1, 200, 6, pink, 9);
        Put("billboard", -13, 232); Light(-13, 5, 229, 1, 0.8f, 0.7f, 5);
        House("diner", back + 1, 268, 8, warm, 11); Parked(-9.4f, 262);
        House("motel", back, 304, 13, pink, 8); Parked(-9.6f, 298); Parked(-9.4f, 312);
        Put("motelsign", -8.4f, 284); Light(-8.4f, 4, 282.5f, 1, 0.3f, 0.6f, 9);
        House("shops", back + 1.5f, 340, 12, new(1, 0.5f, 0.5f), 10); Parked(-9.1f, 334); Parked(-9.0f, 346);
        for (var at = 30f; at < 380; at += 46) Put(r.Next(2) == 0 ? "tower0" : "tower1", Any(-52, -36), at + Any(-8, 8));
        Put("gantry", 0, 392);

        // The old town: tall houses right at the pavement.
        var (street, k) = (418f, 0);
        while (street < 900)
        {
            var (m, half, light) = (k++ % 5) switch { 0 => ("hotel1", 6f, pink), 1 => ("shops", 12f, new Vector3(1, 0.5f, 0.5f)), 2 => ("hotel0", 7f, cyan), 3 => ("tower1", 7.5f, warm), _ => ("diner", 8.5f, warm) };
            House(m, near, street + half, half, light, m == "tower1" ? 3 : 10);
            Put(k % 2 == 0 ? "tower0" : "tower1", Any(-42, -30), street + half);
            if (k % 3 == 0) Put("motelsign", -7.0f, street - 1.5f, 0, false, 0.8f);
            street += half * 2 + 1.2f;
        }
        for (var at = 430f; at < 880; at += 78) { Put("stop", -6.6f, at); Light(-6.2f, 2.2f, at, 1, 0.85f, 0.75f, 2.5f); Put("phone", -6.9f, at + 38); Light(-6.5f, 2, at + 38, 1, 0.85f, 0.7f, 1.6f); }
        Put("gantry", 0, 930);

        // The bay: hills of sand, and signs that stand alone.
        for (var at = 960f; at < GalleryFrom - 20; at += 21) { Put($"palm{r.Next(3)}", Any(-11, -7.5f), at + Any(-5, 5), Any(0, 6.28f), r.Next(2) == 0, Any(0.85f, 1.15f)); if (r.Next(2) == 0) Put($"palm{r.Next(3)}", Any(-30, -14), at + Any(-9, 9), Any(0, 6.28f), false, Any(0.8f, 1.2f)); }
        Put("billboard", -14, 1010); Light(-14, 5, 1007, 1, 0.8f, 0.7f, 5); Put("billboard", -15, 1170); Light(-15, 5, 1167, 1, 0.8f, 0.7f, 5);
        House("gas", -9.4f, 1090, 5, white, 12); Parked(-11, 1090);
        for (var at = 966f; at < GalleryFrom - 5; at += 12) Put("steelrail", 5.3f, at, 0, true);

        Put("cliff", 0, (GalleryFrom + GalleryTo) / 2);
        for (var at = GalleryFrom + 5; at < GalleryTo; at += 10) { Put("gallery", 0, at); Light(-3.2f, 5.3f, at, 0.12f, 0.72f, 1, 7.5f); Light(3.2f, 5.3f, at, 1, 0.16f, 0.52f, 7.5f); }

        // The marina, and an avenue that leads back into the town.
        for (var at = 1470f; at < 1720; at += 17) Put("boat", Any(14.5f, 17), at, Any(-0.12f, 0.12f) + MathF.PI / 2, false, Any(0.8f, 1.15f), -1.2f);
        for (var at = 1476f; at < 1720; at += 25) Put("boat", Any(27, 40), at, Any(-0.5f, 0.5f), false, Any(0.9f, 1.4f), -1.2f);
        House("shops", back + 1.5f, 1490, 12, new(1, 0.5f, 0.5f), 10); House("hotel0", back + 2, 1518, 7, cyan, 9); House("motel", back, 1552, 13, pink, 8); Parked(-9.5f, 1546); Parked(-9.5f, 1560);
        Put("motelsign", -8.6f, 1533); Light(-8.6f, 4, 1531.5f, 1, 0.3f, 0.6f, 9);
        House("diner", back + 1, 1590, 8, warm, 11); Parked(-9.4f, 1586); Put("billboard", -13, 1625); Light(-13, 5, 1622, 1, 0.8f, 0.7f, 5);
        Put("gantry", 0, 1712);
        for (var at = 1650f; at < 2030; at += 8.2f) Put("hedge", -7.8f, at);
        for (var at = 1670f; at < 2040; at += 41) Put(r.Next(2) == 0 ? "tower0" : "tower1", Any(-44, -26), at);
        House("hotel1", -14, 1820, 6, pink, 9); House("hotel0", -14, 1900, 7, cyan, 9); House("shops", -13, 1960, 12, new(1, 0.5f, 0.5f), 10);

        // Lamps, palms and the balustrade by the sea go with the road, but not into the gallery.
        for (var i = 0; i < Loop / 32; i++)
        {
            var at = i * 32f + 8;
            if (at > GalleryFrom - 12 && at < GalleryTo + 8) continue;
            var bay = at > 945 && at < GalleryFrom;
            if (!bay || i % 2 == 0) { Put("lampost", -5.15f, at, 0, false, 1, 0, 0x60D8FF); Light(-2.6f, 7.2f, at, Cool.X, Cool.Y, Cool.Z, 20); }
            Put("lampost", 5.15f, at + 16, 0, true, 1, 0, 0xFF70B8); Light(2.6f, 7.2f, at + 16, Rosy.X, Rosy.Y, Rosy.Z, 20);
            if (!bay && (at < 392 || at > 1640)) Put($"palm{r.Next(3)}", -6.6f, at + 13 + Any(-2, 2), Any(0, 6.28f), r.Next(2) == 0, Any(0.85f, 1.1f));
            else if (!bay && at < 900 && i % 2 == 0) Put($"palm{r.Next(3)}", -5.9f, at + 13, Any(0, 6.28f), false, Any(0.8f, 0.95f));
            if (at < 1450 || at > 1700) { Put($"palm{r.Next(3)}", Any(8.6f, 10.5f), at + 2 + Any(-3, 3), Any(0, 6.28f), r.Next(2) == 0, Any(0.85f, 1.15f)); if (i % 3 != 0) Put($"palm{r.Next(3)}", Any(12, 19), at + 20 + Any(-5, 5), Any(0, 6.28f), r.Next(2) == 0, Any(0.75f, 1.1f)); }
        }
        for (var at = 6f; at < Loop; at += 12) if (at < 950 || at > GalleryTo + 8) Put("rail", 7.75f, at, 0, true);
        foreach (var at in new[] { 90f, 330, 610, 800, 1060, 1790, 1950 }) Put("hut", 25, at, 0, true, 1.1f);
        foreach (var at in new[] { 700f, 1990 }) { Put("pier", 92, at, 0, false, 1); Put("wheel", 109, at, 0, false, 1, 24); for (var i = 0; i < 12; i++) Put("cabin", 109, at, i * MathF.PI / 6, false, 1, 24); }
        for (var i = 0; i < 9; i++) Put("boat", Any(55, 130), Any(0, Loop), Any(0, 6.28f), false, Any(1, 1.6f), -1.2f);
        return ([.. all], [.. lights]);
    }

    /// <summary>What there is in one moment.</summary>
    internal sealed class Scene
    {
        /// <summary>By model, the nearest first.</summary>
        public readonly Dictionary<string, List<Placed>> Placed = [];
        /// <summary>Two for each light: where it is, and its colour.</summary>
        public readonly List<(Vector4 At, Vector4 Colour)> Lights = [];
        /// <summary>Cars that keep the light from the road: the middle, and half as wide and long as they are.</summary>
        public readonly List<Vector4> Cars = [];
        public Vector4 Car, Eye, Way; // The car: x, how much it brakes, how far it turns, and what covers it. Eye: x, height. Way: how far along, how far in this round, and from where to where the gallery goes.
    }

    /// <summary>How much the road turns to the right here, in parts of what it does at most.</summary>
    public static float Curve(double t) => (float)-(Sways.X * Winds.X * Math.Sin(Winds.X * t) + Sways.Y * Winds.Y * Math.Sin(Winds.Y * t + 2)) / 0.0158f;
    private static float Bent(double t, float z)
    {
        var a = Winds.X * t; var b = Winds.Y * t + 2; var (wa, wb) = (Winds.X / Speed, Winds.Y / Speed);
        return (float)(Sways.X / wa * (Math.Sin(a + wa * z) - Math.Sin(a) - Math.Cos(a) * wa * z) + Sways.Y / wb * (Math.Sin(b + wb * z) - Math.Sin(b) - Math.Cos(b) * wb * z));
    }
    private static float Along(double t, float z) { var a = Winds.X * t; var b = Winds.Y * t + 2; return (float)(Sways.X * (Math.Cos(a + Winds.X / Speed * z) - Math.Cos(a)) + Sways.Y * (Math.Cos(b + Winds.Y / Speed * z) - Math.Cos(b))); }

    /// <summary>Everything as it is at that time, in seconds.</summary>
    /// <param name="far">How far one sees.</param>
    public static Scene At(double t, float far = 420)
    {
        var s = new Scene();
        var gone = t * Speed; var round = (float)(gone % Loop);
        // The camera hangs a little behind in what the car does.
        var eye = -0.40f + 0.45f * (float)Math.Sin(t * 0.043) + 0.25f * Curve(t - 0.7);
        s.Eye = new(eye, 1.50f + 0.05f * (float)Math.Sin(t * 0.11), 0, 0);

        void Add(string model, Matrix4x4 m, float fade, float spin = 0, uint paint = 0)
        {
            if (!s.Placed.TryGetValue(model, out var l)) s.Placed[model] = l = [];
            l.Add(new() { X = new(m.M11, m.M21, m.M31, m.M41), Y = new(m.M12, m.M22, m.M32, m.M42), Z = new(m.M13, m.M23, m.M33, m.M43), More = new(fade, spin, paint, 0) });
        }
        // In the files z is up and y goes along the road.
        var stands = new Matrix4x4(1, 0, 0, 0, 0, 0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 1);
        float Ways(float at, float behind) { var z = at - round; if (z < -behind) z += Loop; return z; }

        var turned = (float)(t * 0.055 % (Math.PI * 2));
        var here = new List<(float Z, Thing T)>();
        foreach (var g in Way.Things) { var z = Ways(g.At, g.Model is "cliff" ? 130 : g.Model is "pier" or "wheel" or "cabin" ? 60 : 24); if (z < far) here.Add((z, g)); }
        here.Sort((a, b) => a.Z.CompareTo(b.Z));
        foreach (var (z, g) in here)
        {
            var m = Matrix4x4.CreateScale(g.Flip ? -g.Size : g.Size, g.Size, g.Size);
            var (x, y) = (g.X, g.Y);
            if (g.Model == "wheel") m *= Matrix4x4.CreateRotationY(turned);
            else if (g.Model == "cabin") { var (sin, cos) = MathF.SinCos(g.Turn - turned); (x, y) = (x + 17 * cos, y + 17 * sin); }
            else if (g.Turn != 0) m *= Matrix4x4.CreateRotationZ(g.Turn);
            if (g.Model == "boat") m *= Matrix4x4.CreateRotationY(0.035f * (float)Math.Sin(t * 0.7 + g.At)) * Matrix4x4.CreateTranslation(0, 0, 0.06f * (float)Math.Sin(t * 0.9 + g.At * 3));
            m *= stands * Matrix4x4.CreateTranslation(x, y, z);
            Add(g.Model, m, Math.Clamp((far - z) / 60, 0, 1), 0, g.Paint);
            if (g.Model is "sedan" or "van" or "coupe") Shadow(x, z, 0.9f, 2.2f);
        }
        void Shadow(float x, float z, float wide, float len) { if (s.Cars.Count < 8 && z is > -6 and < 90) s.Cars.Add(new(x, z, wide, len)); }

        // The car itself. It leans out of a curve, turns its wheels into it and sinks a little on its springs.
        var c = Curve(t + Ahead / Speed);
        var wander = 0.20f * (float)Math.Sin(t * 0.16) + 0.07f * (float)Math.Sin(t * 0.41 + 1);
        var aside = 0.20f * 0.16f * (float)Math.Cos(t * 0.16) + 0.07f * 0.41f * (float)Math.Cos(t * 0.41 + 1); // So fast it goes sideways.
        var carX = Lane + wander - 0.16f * c;
        float Bump(double at) => (float)(0.55 * Math.Sin(at * 1.31) * Math.Sin(at * 0.23) + 0.30 * Math.Sin(at * 2.9 + 1) + 0.15 * Math.Sin(at * 5.3 + 2) * Math.Sin(at * 0.37));
        var front = Bump(gone + Ahead + Base) * 0.0065f; var rear = Bump(gone + Ahead - Base) * 0.0065f; // The same places of the road, first in front, then behind.
        var side = Bump(gone * 0.83 + 50) * 0.0030f;
        var slope = Along(t, Ahead);
        var yaw = slope + 0.040f * c + aside / Speed * 5;
        var steer = 0.085f * c + aside / Speed * 9;
        var brake = Math.Clamp((Math.Abs(c) - 0.62f) * 3, 0, 1) * Math.Clamp((float)Math.Sin(t * 0.9) * 2 + 0.6f, 0, 1);
        var at0 = Matrix4x4.CreateRotationZ(-yaw) * stands * Matrix4x4.CreateTranslation(carX, 0, Ahead);
        var lean = Matrix4x4.CreateRotationY(-0.030f * c - side * 1.6f) * Matrix4x4.CreateRotationX((front - rear) / (2 * Base) * 1.5f - 0.004f - 0.008f * brake) * Matrix4x4.CreateTranslation(0, 0, (front + rear) / 2 - 0.004f);
        Add("car", lean * at0, 1);
        var spin = (float)(gone / 0.340 % (Math.PI * 2));
        foreach (var right in new[] { false, true })
            foreach (var ahead in new[] { false, true })
            {
                // Outside of a wheel is to the left in its file. The two at the right are turned around, so they roll the other way there.
                var m = Matrix4x4.CreateScale(ahead ? 0.94f : 1.02f, ahead ? 0.965f : 1, ahead ? 0.965f : 1) * Matrix4x4.CreateRotationX(right ? spin : -spin);
                if (right) m *= Matrix4x4.CreateRotationZ(MathF.PI);
                if (ahead) m *= Matrix4x4.CreateRotationZ(-steer);
                m *= Matrix4x4.CreateTranslation((right ? 1 : -1) * (ahead ? 0.772f : 0.838f), ahead ? 1.38f : -1.36f, (ahead ? 0.328f : 0.340f) + (ahead ? front : rear) * 0.1f);
                Add("tyre", m * at0, 1); Add("rim", m * at0, 1, right ? spin : -spin);
            }
        s.Cars.Insert(0, new(carX, Ahead, 0.92f, 2.12f));
        if (s.Cars.Count > 8) s.Cars.RemoveAt(8);

        // The others. Those who come towards us are twice as fast from here.
        string[] kinds = ["sedan", "coupe", "van"];
        uint[] paints = [0xB8C0C8, 0xA82A34, 0x3A7A8A, 0x24304A, 0xD8C8A8];
        for (var i = 0; i < 4; i++)
        {
            double span = 760; var way = i * 190 + 60 * Math.Sin(i * 2.4) - t * (Speed + 13.5); var n = Math.Floor(way / span); var z = (float)(way - n * span) - 30;
            var pick = (int)Math.Abs((n * 7 + i * 3) % 15);
            if (z > far - 10 || pick % 5 == 4) continue; // Now and then nobody comes.
            var x = -Lane - 0.12f + 0.12f * (float)Math.Sin(t * 0.3 + i);
            Add(kinds[pick % 3], Matrix4x4.CreateRotationZ(MathF.PI - Along(t, z)) * stands * Matrix4x4.CreateTranslation(x, 0, z), Math.Clamp((far - 10 - z) / 80, 0, 1), 1, paints[pick % 5]);
            Shadow(x, z, 0.86f, 2.2f);
            if (z is > 0 and < 130) s.Lights.Add((new(x, 0.65f, z - 5.5f, 0), new(new Vector3(1, 0.9f, 0.78f) * 5.5f * Math.Clamp((130 - z) / 40, 0, 1), 0)));
        }
        for (var i = 0; i < 2; i++)
        {
            var z = i == 0 ? 58 + 24 * (float)Math.Sin(t * 0.047) : 135 + 38 * (float)Math.Sin(t * 0.031 + 1); var x = Lane + 0.15f * (float)Math.Sin(t * 0.2 + i * 2);
            Add(i == 0 ? "coupe" : "van", Matrix4x4.CreateRotationZ(-Along(t, z)) * stands * Matrix4x4.CreateTranslation(x, 0, z), 1, 1, i == 0 ? 0x2A6A8Au : 0xB8C0C8);
            Shadow(x, z, 0.86f, 2.2f);
            s.Lights.Add((new(x, 0.7f, z - 3.0f, 0), new(1.4f, 0.10f, 0.08f, 0)));
        }
        foreach (var (z, g) in Way.Shines.Select(g => (Ways(g.At.Z, 12), g)).Where(x => x.Item1 < 150).OrderBy(x => x.Item1).Take(40 - s.Lights.Count))
            s.Lights.Add((new(g.At.X, g.At.Y, z, 0), new(g.Colour * Math.Clamp((150 - z) / 40, 0, 1), 0)));
        var (from, to) = (Ways(GalleryFrom, 0), Ways(GalleryTo, 0)); if (to < from) from = -400; // In it already.
        var inside = Math.Clamp((Ahead - from) / 8, 0, 1) * Math.Clamp((to - Ahead) / 8, 0, 1);
        s.Car = new(carX, brake, yaw, inside);
        s.Way = new((float)(gone % 36864), round, from, to);
        return s;
    }
}
