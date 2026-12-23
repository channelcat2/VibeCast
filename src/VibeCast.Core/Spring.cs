namespace VibeCast.Core;

/// <summary>
/// A value that follows its goal. When the goal changes on the way it goes on from the speed it has, so quick presses become one even movement
/// instead of many short ones. Each step is worked out exactly, so it moves the same at 60 and at 120 pictures a second.
/// </summary>
/// <param name="pull">How fast it follows. It is as good as there after about 6 / pull seconds.</param>
/// <param name="damping">1 stops without swinging over. Less than 1 swings.</param>
public sealed class Spring(double pull, double damping = 1, double rest = 0.001)
{
    public double Value { get; private set; }
    public double Speed { get; private set; }
    public double Goal { get; set; }
    public double Pull { get; set; } = pull;
    public bool Resting => Value == Goal && Speed == 0;

    /// <summary>Is there at once.</summary>
    public void Jump(double to) => (Value, Goal, Speed) = (to, to, 0);
    /// <summary>A push, in units a second.</summary>
    public void Push(double speed) => Speed += speed;

    public void Step(double seconds)
    {
        if (Resting || seconds <= 0) return;
        var (x, w) = (Value - Goal, Pull);
        if (damping < 1)
        {
            var turn = w * Math.Sqrt(1 - damping * damping);
            var (fade, cos, sin) = (Math.Exp(-damping * w * seconds), Math.Cos(turn * seconds), Math.Sin(turn * seconds));
            var side = (Speed + damping * w * x) / turn;
            var at = fade * (x * cos + side * sin);
            Speed = fade * ((side * turn - damping * w * x) * cos - (x * turn + damping * w * side) * sin);
            Value = Goal + at;
        }
        else
        {
            var (fade, b) = (Math.Exp(-w * seconds), Speed + w * x);
            Value = Goal + (x + b * seconds) * fade;
            Speed = (b - w * (x + b * seconds)) * fade;
        }
        if (Math.Abs(Value - Goal) < rest && Math.Abs(Speed) < rest * w) (Value, Speed) = (Goal, 0);
    }
}
