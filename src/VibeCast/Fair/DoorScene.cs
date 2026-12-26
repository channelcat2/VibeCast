#if DEBUG
using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The picture of the card on the home page: tickets, balloons and what one throws at them, with a calm left third. The step
/// fair:door x.jpg saves it, to become tiles/fair-door.jpg. It needs nothing of WPF, so it works too while nobody is signed in.
/// </summary>
internal sealed class DoorScene : FairScene
{
    private static readonly (uint One, uint Two)[] Packs = [(0x0B7FD0, 0x3BE0D0), (0xC2185B, 0xFF8A5C), (0x5B2BE0, 0xFF5CB8), (0xE06A00, 0xFFD84A), (0x0E8A5A, 0xA8F04A)];
    private readonly FairPicture[] _fronts = [.. Packs.Select((p, i) => new FairPicture(_ => Task.FromResult<byte[]?>(Art(p.One, p.Two, i))))];

    /// <summary>Rays and one large sign. The words of the real tickets would be too small to read on the card.</summary>
    private static byte[] Art(uint one, uint two, int sign)
    {
        const int W = FairPainter.Wide, H = FairPainter.High;
        static Vector3 C(uint c) => new(c >> 16 & 255, c >> 8 & 255, c & 255);
        var (a, b) = (C(one), C(two));
        var pixels = new byte[W * H * 4];
        for (var y = 0; y < H; y++)
            for (var x = 0; x < W; x++)
            {
                var p = new Vector2(x - W / 2f, H * 0.48f - y) / (W * 0.33f);
                var far = p.Length();
                var angle = MathF.Atan2(p.Y, p.X);
                var ray = Ease(MathF.Sin(angle * 12 + 0.4f), -0.06f, 0.06f);
                var c = Vector3.Lerp(Vector3.Lerp(b, a, Math.Clamp(far * 0.62f, 0, 1)), a * 0.62f, ray * 0.55f * Ease(far, 0.2f, 1.2f));
                var d = Sign(p, sign);
                c = Vector3.Lerp(c, new(255, 250, 225), 0.55f * MathF.Exp(-Math.Max(0, d) * 5)); // Its glow.
                c = Vector3.Lerp(c, a * 0.35f, Ease(0.07f - d, -0.01f, 0.01f)); // A dark rim.
                c = Vector3.Lerp(c, Vector3.Lerp(new(255, 190, 50), new(255, 248, 200), Math.Clamp(p.Y * 0.6f + 0.5f, 0, 1)), Ease(-d, -0.01f, 0.01f));
                var i = (y * W + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = ((byte)Math.Clamp(c.Z, 0, 255), (byte)Math.Clamp(c.Y, 0, 255), (byte)Math.Clamp(c.X, 0, 255), 255);
            }
        return pixels;
    }

    /// <returns>How far it is to the edge of the sign, less than 0 inside.</returns>
    private static float Sign(Vector2 p, int sign)
    {
        float Star(int points, float inner)
        {
            var step = MathF.PI / points;
            var a = MathF.Abs((MathF.Atan2(p.X, p.Y) % (2 * step) + 3 * step) % (2 * step) - step); // 0 in a notch, "step" at a point.
            var (q, tip, notch) = (new Vector2(MathF.Cos(step - a), MathF.Sin(step - a)) * p.Length(), new Vector2(0.86f, 0), new Vector2(MathF.Cos(step), MathF.Sin(step)) * inner);
            var along = Vector2.Normalize(notch - tip);
            return Vector2.Dot(q - tip, new(along.Y, -along.X));
        }
        switch (sign)
        {
            case 0: return Math.Max((p - new Vector2(-0.08f, 0)).Length() - 0.74f, 0.62f - (p - new Vector2(0.30f, 0.16f)).Length()); // A moon.
            case 1: // A heart.
                var h = new Vector2(MathF.Abs(p.X), p.Y + 0.66f) / 1.25f;
                return 1.25f * (h.X + h.Y > 1 ? (h - new Vector2(0.25f, 0.75f)).Length() - 0.35355f
                    : MathF.Sqrt(Math.Min((h - new Vector2(0, 1)).LengthSquared(), (h - new Vector2(0.5f * Math.Max(h.X + h.Y, 0))).LengthSquared())) * Math.Sign(h.X - h.Y));
            case 2: p = -p; return Star(5, 0.40f);
            case 3: return Star(12, 0.58f); // A sun.
            default: return Math.Max(MathF.Abs(p.X) * 0.82f + MathF.Abs(p.Y) * 0.60f - 0.50f, MathF.Abs(p.Y) - 0.80f); // A gem.
        }
    }

    public DoorScene() => (Frame.Low, Frame.High) = (new(0.020f, 0.006f, 0.040f), new(0.200f, 0.050f, 0.150f));
    public override bool OnNav(Nav key) => false;

    public static Task Save(string file) => Task.Run(() =>
    {
        using var painter = new FairPainter();
        using var shelf = new FairShelf();
        painter.Fit(2400, 920);
        var scene = new DoorScene();
        for (var i = 0; i < 90; i++) // The pictures of the packs come meanwhile.
        {
            shelf.Step(painter, 0.016f);
            scene.Frame.Slot = shelf.Of;
            scene.Step(0.016f, 2400 / 920f);
            painter.Draw(scene.Frame);
            Thread.Sleep(16);
        }
        var whole = BitmapSource.Create(2400, 920, 96, 96, PixelFormats.Bgr32, null, painter.Photo(), 2400 * 4);
        using var to = System.IO.File.Create(file);
        new JpegBitmapEncoder { QualityLevel = 90, Frames = { BitmapFrame.Create(new TransformedBitmap(whole, new ScaleTransform(0.5, 0.5))) } }.Save(to);
    });

    protected override void Move(float dt)
    {
        var f = Frame;
        Look(new(0, 0.25f, 6.2f), new(0, -0.02f, 0), dt);
        f.Box(new(0, -1.62f, 0), new(30, 0.1f, 20), FairFrame.Rgb(0x2A1440), FairStuff.Floor, casts: false);
        // A fan of tickets.
        for (var i = 0; i < 5; i++)
        {
            var (one, two) = Packs[i];
            var a = i - 2;
            var at = Pose3.Of(new(1.75f + a * 0.66f, -0.10f - a * a * 0.07f, 0.55f - Math.Abs(a) * 0.30f), -a * 0.10f, 0.02f, -a * 0.15f, a == 0 ? 1.18f : 1.02f);
            f.Spark(at.At + new Vector3(0, 0, -0.4f), new(1.3f, 1.6f), FairFrame.Rgb(two), 0.20f);
            f.Add(FairShape.Card, Matrix4x4.CreateRotationZ(-MathF.PI / 2) * at.Matrix, new(0.95f, 0.63f, 0.014f), Vector3.Lerp(FairFrame.Rgb(one), FairFrame.Rgb(two), 0.35f), FairStuff.Ticket, picture: _fronts[i]);
        }
        (float X, float Y, float Z, float R, int Tint)[] balloons = [(4.15f, 0.72f, -0.5f, 0.50f, 0), (4.66f, 0.10f, -0.3f, 0.42f, 3), (-0.55f, 0.85f, -1.1f, 0.42f, 1), (-0.95f, 0.10f, -1.7f, 0.38f, 4), (4.95f, 1.15f, -1.5f, 0.46f, 2)];
        foreach (var b in balloons) f.Add(FairShape.Balloon, Matrix4x4.CreateRotationZ(b.X * 0.05f) * Matrix4x4.CreateTranslation(b.X, b.Y, b.Z), new(b.R, b.R * 1.12f, b.R), Festive(b.Tint), FairStuff.Balloon);
        f.Add(FairShape.Bottle, Matrix4x4.CreateRotationZ(-0.12f) * Matrix4x4.CreateTranslation(3.95f, -0.98f, 0.9f), new(0.24f, 0.55f, 0.24f), FairFrame.Rgb(0xD62839), FairStuff.Bottle);
        f.Add(FairShape.Ball, Matrix4x4.CreateRotationZ(0.5f) * Matrix4x4.CreateTranslation(-0.35f, -1.22f, 0.9f), new(0.30f), FairFrame.Rgb(0xFFE9C8), FairStuff.Paint);
        f.Add(FairShape.Dart, Matrix4x4.CreateRotationY(-0.9f) * Matrix4x4.CreateRotationX(0.25f) * Matrix4x4.CreateTranslation(3.55f, 0.55f, 1.2f), new(0.62f), Festive(0), FairStuff.Paint);
        if (Time < 0.7f) Confetti(new(1.8f, 0.5f, -0.5f), 8, 3.2f, way: new(0, 0.9f, -0.2f));
    }
}
#endif
