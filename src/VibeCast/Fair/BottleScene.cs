using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.CollisionDetection;
using BepuPhysics.Constraints;
using BepuUtilities;
using BepuUtilities.Memory;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Three stacks of bottles and a few balls. Whoever knocks down a whole stack gets what hangs above it.</summary>
internal sealed class BottleScene : AimScene, IDisposable
{
    public const int Stacks = 3, Balls = 5;
    private const float BottleR = 0.112f, BottleHalf = 0.205f, BallR = 0.105f, StandTop = -0.42f, Back = -0.55f;
    private readonly Prize[] _prizes;
    private readonly BufferPool _pool = new();
    private readonly Simulation _world;
    private readonly List<(BodyHandle Body, int Stack, bool Down, Vector3 Speed)> _bottles = [];
    private readonly List<(BodyHandle Body, float Since, Vector3 Speed)> _balls = [];
    private readonly bool[] _cleared = new bool[Stacks];
    private readonly TypedIndex _ball;
    private readonly BodyInertia _ballInertia;
    private int _left = Balls;
    private float _wait, _owed, _quiet;

    public BottleScene(IReadOnlyList<Prize> prizes)
    {
        var sorted = prizes.OrderBy(p => p.Rarity).Take(Stacks).ToList();
        while (sorted.Count < Stacks) sorted.Add(sorted[^1]);
        _prizes = [sorted[0], sorted[2], sorted[1]]; // The best one hangs in the middle.
        _world = Simulation.Create(_pool, new Touch(), new Fall(), new SolveDescription(8, 4));
        _world.Statics.Add(new(new Vector3(0, -2.1f, 0), _world.Shapes.Add(new Box(40, 1, 40))));
        _world.Statics.Add(new(new Vector3(0, 0.5f, -1.65f), _world.Shapes.Add(new Box(12, 8, 0.4f))));
        foreach (var s in new[] { -1, 1 }) _world.Statics.Add(new(new Vector3(s * 3.3f, 0.5f, 0), _world.Shapes.Add(new Box(0.4f, 8, 5))));
        var bottle = new Cylinder(BottleR, BottleHalf * 2);
        var shape = _world.Shapes.Add(bottle);
        for (var stack = 0; stack < Stacks; stack++)
        {
            var x = X(stack);
            _world.Statics.Add(new(new Vector3(x, StandTop - 0.06f, Back), _world.Shapes.Add(new Box(0.92f, 0.12f, 0.36f))));
            for (var row = 0; row < 3; row++)
                for (var i = 0; i < 3 - row; i++)
                {
                    // Behind the rare ones, those at the bottom are heavier.
                    var weight = row == 0 ? 0.32f + 0.14f * (int)_prizes[stack].Rarity : 0.26f;
                    var at = new Vector3(x + (i - (2 - row) / 2f) * 0.245f, StandTop + BottleHalf + row * (BottleHalf * 2 + 0.001f) + 0.001f, Back);
                    _bottles.Add((_world.Bodies.Add(BodyDescription.CreateDynamic(at, bottle.ComputeInertia(weight), new(shape, 0.05f), 0.01f)), stack, false, default));
                }
        }
        var ball = new Sphere(BallR);
        (_ball, _ballInertia) = (_world.Shapes.Add(ball), ball.ComputeInertia(0.75f));
        (Far, Middle, Plane, Sway) = (new(2.6f, 0.95f), new(0, 0.2f), Back, 0.07f);
        Start(new(0, -0.05f));
        (Frame.Low, Frame.High) = (new(0.010f, 0.016f, 0.024f), new(0.030f, 0.075f, 0.085f));
    }
    private static float X(int stack) => (stack - 1) * 1.62f;
    public override (int Left, int Of)? Tries => (_left, Balls);
    public override IEnumerable<(Nav Key, string Does)> Hints => Over || _left == 0 ? [] : [(Nav.Right, "Aim"), (Nav.Select, _left == 1 ? "Throw the last ball" : $"Throw, {_left} left")];

    public override bool OnNav(Nav key)
    {
        if (Over) return key is not (Nav.Back or Nav.Menu);
        if (Steer(key)) return true;
        if (key != Nav.Select) return false;
        if (_left == 0 || _wait > 0) return true;
        _left--;
        (_wait, _quiet) = (0.45f, 0);
        // Thrown so that it comes to where one aims, although it falls on its way.
        Vector3 from = Frame.Eye + new Vector3(0.35f, -0.62f, -1.0f), to = Aim;
        const float speed = 11.5f;
        var time = Vector3.Distance(from, to) / speed;
        var v = (to - from) / time + new Vector3(0, 9.81f * time / 2, 0);
        _balls.Add((_world.Bodies.Add(BodyDescription.CreateDynamic(new RigidPose(from), new BodyVelocity(v, new(-14, 3, 0)), _ballInertia, new(_ball, 0.1f, ContinuousDetection.Continuous(1e-3f, 1e-2f)), 0.01f)), 0, v));
        Sound("fair-throw", 0.1f, 1, 0.85f);
        Shake(0.12f, 60);
        Turn();
        return true;
    }

    protected override void Play(float dt)
    {
        var f = Frame;
        Look(new(Mouse.X * 0.10f, 0.46f, 5.1f), new(0, 0.20f, -0.4f), dt);
        Stall(2.95f, -1.60f, 1.92f, -1.25f, FairFrame.Rgb(0x1E8C7A));
        f.Box(new(0, -1.18f, 1.5f), new(3.1f, 0.10f, 0.32f), Pine, FairStuff.Wood, 0.03f);
        Aiming(dt);
        _wait -= dt;
        _owed = Math.Min(0.1f, _owed + dt);
        while (_owed >= 1 / 120f) { _owed -= 1 / 120f; _world.Timestep(1 / 120f); Hear(1 / 120f); }

        var moves = false;
        for (var i = 0; i < _bottles.Count; i++)
        {
            var (body, stack, down, _) = _bottles[i];
            var b = _world.Bodies[body];
            var up = Vector3.Transform(Vector3.UnitY, b.Pose.Orientation).Y;
            moves |= b.Velocity.Linear.Length() > 0.12f && b.Pose.Position.Y > -1.4f;
            if (!down && (up < 0.55f || b.Pose.Position.Y < StandTop)) _bottles[i] = _bottles[i] with { Down = true };
            f.Add(FairShape.Bottle, Matrix4x4.CreateFromQuaternion(b.Pose.Orientation) * Matrix4x4.CreateTranslation(b.Pose.Position), new(BottleR, BottleHalf, BottleR), FairFrame.Rgb(stack switch { 0 => 0xD62839, 1 => 0xE0A21B, _ => 0x2464C9 }), FairStuff.Bottle, extra: new(i * 3.1f, 0, 0, 0));
        }
        for (var i = 0; i < _balls.Count; i++)
        {
            _balls[i] = _balls[i] with { Since = _balls[i].Since + dt };
            var p = _world.Bodies[_balls[i].Body].Pose;
            var m = Matrix4x4.CreateFromQuaternion(p.Orientation) * Matrix4x4.CreateTranslation(p.Position);
            f.Add(FairShape.Ball, m, new(BallR), Cream, FairStuff.Paint);
            f.Add(FairShape.Ring, m, new(BallR * 0.93f, BallR * 0.93f, BallR * 0.7f), Red, FairStuff.Paint);
        }
        for (var stack = 0; stack < Stacks; stack++)
        {
            var x = X(stack);
            f.Box(new(x, StandTop - 0.06f, Back), new(0.46f, 0.06f, 0.18f), Pine, FairStuff.Wood, 0.02f);
            f.Add(FairShape.Tube, Matrix4x4.CreateTranslation(x, StandTop - 0.62f, Back), new(0.07f, 0.52f, 0.07f), Gold, FairStuff.Metal, extra: new(0.3f, 0, 0, 0));
            var count = _bottles.Count(b => b.Stack == stack && b.Down);
            for (var i = 0; i < 6; i++)
            {
                Vector3 lamp = new(x + (i - 2.5f) * 0.13f, StandTop - 0.06f, Back + 0.19f), c = i < count ? new(0.25f, 1, 0.4f) : new(0.5f, 0.12f, 0.08f);
                f.Add(FairShape.Ball, Matrix4x4.CreateTranslation(lamp), new(0.024f), c, FairStuff.Lamp, glow: i < count ? 4 : 0.2f, casts: false);
            }
            Vector3 hangs = new(x, 1.12f, Back - 0.1f);
            if (_cleared[stack]) continue;
            var pose = Pose3.Of(hangs + new Vector3(0, 0.12f, 0), 0.18f * MathF.Sin(Time * 0.9f + stack), 0, 0.02f * MathF.Sin(Time * 1.3f + stack), 0.60f);
            f.Card(_prizes[stack], pose);
            Halo(_prizes[stack], pose, 0.35f);
            foreach (var s in new[] { -1, 1 }) f.Add(FairShape.Tube, Matrix4x4.CreateTranslation(x + s * 0.18f, 1.82f, Back - 0.1f), new(0.006f, 0.26f, 0.006f), Gold, FairStuff.Metal, casts: false);
            if (count < 6) continue;
            _cleared[stack] = true;
            Sound("fair-win", x / 3);
            Shake(0.5f);
            Confetti(new(x, 0.1f, Back + 0.4f), 90, 4.5f);
            Win(_prizes[stack], pose);
        }
        for (var i = 0; i < _left; i++) f.Add(FairShape.Ball, Matrix4x4.CreateTranslation(1.0f + i * 0.25f, -0.97f, 1.45f), new(BallR), i % 2 == 0 ? Cream : Red, FairStuff.Paint);

        if (!Over && _left > 0) Sight(0.17f);
        if (Over || !(_left == 0 || _cleared.All(c => c))) return;
        // The last ball may still knock something over.
        _quiet = moves || _balls.Count > 0 && _balls[^1].Since < 1.3f ? 0 : _quiet + dt;
        if (_quiet < 0.5f && !(_balls.Count > 0 && _balls[^1].Since > 6)) return;
        if (Won == 0)
        {
            Say("So close. This one is on the house");
            var most = Enumerable.Range(0, Stacks).OrderByDescending(s => _bottles.Count(b => b.Stack == s && b.Down)).ThenBy(s => _prizes[s].Rarity).First();
            _cleared[most] = true;
            Win(_prizes[most], Pose3.Of(new(X(most), 1.12f, Back - 0.1f), 0, 0, 0, 0.6f));
        }
        Finish();
        Turn();
    }

    /// <summary>What changed its speed all of a sudden has hit something.</summary>
    private void Hear(float h)
    {
        var loud = 0f;
        Vector3 where = default;
        for (var i = 0; i < _bottles.Count; i++)
        {
            var b = _world.Bodies[_bottles[i].Body];
            var hit = (b.Velocity.Linear - _bottles[i].Speed).Length();
            _bottles[i] = _bottles[i] with { Speed = b.Velocity.Linear };
            if (hit > loud) (loud, where) = (hit, b.Pose.Position);
        }
        for (var i = 0; i < _balls.Count; i++)
        {
            var b = _world.Bodies[_balls[i].Body];
            var hit = (b.Velocity.Linear - _balls[i].Speed).Length();
            _balls[i] = _balls[i] with { Speed = b.Velocity.Linear };
            if (hit > 2.5f && Time - _thud > 0.05f) { _thud = Time; Sound("fair-thud", Side(b.Pose.Position), Math.Min(1.2f, hit / 7)); if (b.Pose.Position.Z < 0.2f) { Shake(Math.Min(0.6f, hit / 14), 90); Glitter(b.Pose.Position, 12, 2, new(1, 0.85f, 0.6f), 0.03f, 0.05f, 0.35f); } }
        }
        if (loud < 0.7f || Time - _clank < 0.028f) return;
        _clank = Time;
        Sound(loud > 2.4f ? "fair-clank" : "fair-clink", Side(where), Math.Min(1.1f, 0.25f + loud / 5), 0.88f + Chance.NextSingle() * 0.3f);
    }
    private float _thud, _clank;

    public void Dispose() { _world.Dispose(); _pool.Clear(); }

    private struct Fall : IPoseIntegratorCallbacks
    {
        private Vector3Wide _by;
        private Vector<float> _calm;
        public readonly AngularIntegrationMode AngularIntegrationMode => AngularIntegrationMode.Nonconserving;
        public readonly bool AllowSubstepsForUnconstrainedBodies => false;
        public readonly bool IntegrateVelocityForKinematics => false;
        public readonly void Initialize(Simulation simulation) { }
        public void PrepareForIntegration(float dt) { _by = Vector3Wide.Broadcast(new Vector3(0, -9.81f, 0) * dt); _calm = new(MathF.Pow(0.92f, dt)); }
        public readonly void IntegrateVelocity(Vector<int> bodyIndices, Vector3Wide position, QuaternionWide orientation, BodyInertiaWide localInertia, Vector<int> integrationMask, int workerIndex, Vector<float> dt, ref BodyVelocityWide velocity)
        {
            velocity.Linear = (velocity.Linear + _by) * _calm;
            velocity.Angular *= _calm;
        }
    }

    private struct Touch : INarrowPhaseCallbacks
    {
        public readonly void Initialize(Simulation simulation) { }
        public readonly bool AllowContactGeneration(int workerIndex, CollidableReference a, CollidableReference b, ref float speculativeMargin) => a.Mobility == CollidableMobility.Dynamic || b.Mobility == CollidableMobility.Dynamic;
        public readonly bool AllowContactGeneration(int workerIndex, CollidablePair pair, int childIndexA, int childIndexB) => true;
        public readonly bool ConfigureContactManifold<T>(int workerIndex, CollidablePair pair, ref T manifold, out PairMaterialProperties material) where T : unmanaged, IContactManifold<T>
        {
            material = new() { FrictionCoefficient = 0.45f, MaximumRecoveryVelocity = 2.2f, SpringSettings = new(50, 0.6f) };
            return true;
        }
        public readonly bool ConfigureContactManifold(int workerIndex, CollidablePair pair, int childIndexA, int childIndexB, ref ConvexContactManifold manifold) => true;
        public readonly void Dispose() { }
    }
}
