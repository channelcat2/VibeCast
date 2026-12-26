namespace VibeCast.Core;

/// <summary>Small things that several of the sounds are made of.</summary>
public static partial class ToySounds
{
    private static double Pitch(double note) => 440 * Math.Pow(2, (note - 69) / 12);

    private static float[] Click(double pitch, double fades, double loud)
    {
        var noise = Noise((int)pitch);
        return Make(Math.Max(0.03, fades * 7), t => loud * Math.Exp(-t / fades) * (Math.Sin(2 * Math.PI * pitch * t) + 0.45 * noise() * Math.Exp(-t / 0.0015)), 0.0004);
    }

    private static float[] Ding(double seconds, double pitch, double fades) => Make(seconds, t => 0.4 * Math.Exp(-t / fades) * (Math.Sin(2 * Math.PI * pitch * t) + 0.5 * Math.Sin(2 * Math.PI * pitch * 1.507 * t) * Math.Exp(-t / 0.05)), 0.0006, 0.05);

    private static float[] Thud(double pitch, double fades, double hiss)
    {
        var (noise, low, turn) = (Noise(31), 0.0, 0.0);
        return Make(0.20, t =>
        {
            low += (noise() - low) * 0.09;
            turn += 2 * Math.PI * pitch * (0.55 + 0.45 * Math.Exp(-t / 0.02)) / Rate;
            return 0.8 * Math.Sin(turn) * Math.Exp(-t / fades) + (2.2 * low + hiss * noise()) * Math.Exp(-t / (fades * 0.6)) * 0.7;
        }, 0.0015);
    }

    private static float[] Servo(double seconds, double from, double to)
    {
        var turn = 0.0;
        return Make(seconds, t =>
        {
            turn += (from + (to - from) * t / seconds) / Rate;
            var x = turn % 1;
            return 0.16 * (x < 0.5 ? 1 : -1) + 0.12 * Math.Sin(2 * Math.PI * turn * 2) + 0.10 * Math.Sin(2 * Math.PI * turn * 5);
        }, 0.008, 0.02);
    }
}
