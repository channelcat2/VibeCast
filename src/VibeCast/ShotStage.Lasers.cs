using System.Windows;
using VibeCast.Core;

namespace VibeCast;

// Laser pointers: a beam from the hand of whoever holds one to the spot it shines at, for as long as they hold the button.
internal sealed unsafe partial class ShotStage
{
    private const double BeamGoes = 0.12;

    private sealed class Beam
    {
        public required Func<Point, Point?> From;
        public Point To, At;
        public long Until;
        public bool Own;
        public required Sprite Ray, Dot;
        /// <summary>How long it has shone, and how much of it is left once it goes out.</summary>
        public double Age, Left = 1;
    }

    private readonly Dictionary<string, Beam> _beams = [];

    /// <summary>Somebody's laser pointer shines there from now on. Has to be said again and again, or it goes out.</summary>
    /// <param name="from">Where the end of the pointer is when it shines at that place, or null when it can't be seen.</param>
    /// <param name="own">It follows the crosshair at once, and not what was said last.</param>
    public void Shine(string who, Func<Point, Point?> from, Point to, int colour, bool own)
    {
        if (_at.Scale > 0) Ready([$"beam/{colour}", $"dot/{colour}"], _at.Scale);
        lock (_lock)
        {
            var until = Environment.TickCount64 + Laser.LostMs;
            if (_beams.TryGetValue(who, out var b) && b.Left >= 1) { (b.From, b.To, b.Until) = (from, to, until); return; }
            if (b is not null) End(who, b);
            Sprite One(string art) => new() { Art = art, Layer = 1, X = to.X, Y = to.Y, Life = double.MaxValue, Look = static _ => (1, 0) };
            _beams[who] = b = new() { From = from, To = to, At = to, Until = until, Own = own, Ray = One($"beam/{colour}"), Dot = One($"dot/{colour}") };
            Add(b.Ray);
            Add(b.Dot);
        }
        _go.Set();
    }

    /// <summary>It goes out.</summary>
    public void Dark(string who) { lock (_lock) if (_beams.TryGetValue(who, out var b)) b.Until = 0; }

    private void End(string who, Beam b)
    {
        b.Ray.Age = b.Dot.Age = double.MaxValue;
        _beams.Remove(who);
    }

    /// <summary>Where one's own crosshair is now. Asked by the thread of this.</summary>
    public Func<Point>? Aimed { get; set; }

    private void Lasers(double gone, long now)
    {
        if (_beams.Count == 0) return;
        foreach (var (who, b) in _beams.ToList())
        {
            if (now > b.Until) b.Left -= gone / BeamGoes;
            if (b.Left <= 0) { End(who, b); continue; }
            b.Age += gone;
            // What the others do comes some 20 times a second, and is drawn as one movement.
            if (b.Own && Aimed is { } aimed) b.At = aimed();
            else b.At += (b.To - b.At) * (1 - Math.Exp(-16 * gone));
            var solid = b.Left * Math.Min(1, b.Age / 0.05);
            // It is never quite steady, as light is.
            var glows = 1 + 0.07 * Math.Sin(b.Age * 47) + 0.04 * Math.Sin(b.Age * 83);
            (b.Dot.X, b.Dot.Y, b.Dot.Look) = (b.At.X, b.At.Y, _ => (glows, solid));
            if (b.From(b.At) is not { } from || (b.At - from) is not { Length: > 1 } way) { b.Ray.Look = static _ => (1, 0); continue; }
            (b.Ray.X, b.Ray.Y) = ((from.X + b.At.X) / 2, (from.Y + b.At.Y) / 2);
            (b.Ray.Long, b.Ray.Angle, b.Ray.Look) = (way.Length / 100, Math.Atan2(way.Y, way.X) * 180 / Math.PI, _ => (1, 0.80 * solid * Math.Min(1, glows)));
        }
    }
}
