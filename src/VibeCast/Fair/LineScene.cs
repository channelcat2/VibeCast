using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What was won lies side by side, and one of it is chosen.</summary>
internal sealed class LineScene : FairScene
{
    private readonly bool _told; // One of them has a description, which needs room below.
    private readonly List<(Prize Prize, Follow3 At)> _cards;
    private float[] _hot;
    private int _on;
    private Vector2 _mouse;
    private float _since;

    /// <summary>Another card is in front now.</summary>
    public event Action<Prize>? Picked;
    /// <summary>This is the one.</summary>
    public event Action<Prize>? Chosen;
    /// <summary>What OK does with it.</summary>
    public string Does { get => field ?? (On is { Video.Kind: PickKind.Game } ? "Play" : "Watch"); init; }
    public Prize? On => _cards.Count > 0 ? _cards[_on].Prize : null;

    public LineScene(IReadOnlyList<(Prize Prize, Pose3 Seen)> won)
    {
        _told = won.Any(w => w.Prize.Story.Length > 0);
        Matrix4x4.Invert(Matrix4x4.CreateLookAt(Eye, At, Vector3.UnitY), out var back);
        Matrix4x4.Decompose(back, out _, out var turn, out _);
        _cards = [.. won.Select(w => (w.Prize, new Follow3(new(Vector3.Transform(w.Seen.At, back), Quaternion.Normalize(turn * w.Seen.Turn), w.Seen.Size))))];
        _hot = new float[_cards.Count];
        _on = Enumerable.Range(0, _cards.Count).OrderByDescending(i => _cards[i].Prize.Rarity).ThenByDescending(i => i).FirstOrDefault();
    }
    private static readonly Vector3 Eye = new(0, 0.05f, 6), At = new(0, -0.18f, 0);
    public override IEnumerable<(Nav Key, string Does)> Hints => _cards.Count > 1 ? [(Nav.Right, "Choose"), (Nav.Select, Does)] : _cards.Count == 1 ? [(Nav.Select, Does)] : [];

    public void Start() => Tell(() => { if (On is { } p) Picked?.Invoke(p); });

    private void Go(int to)
    {
        if (to < 0 || to >= _cards.Count || to == _on) return;
        _on = to;
        Sound("fair-slide", Place(to).X / 3, 0.8f);
        var p = _cards[to].Prize;
        Turn();
        Tell(() => Picked?.Invoke(p));
    }

    public override bool OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Left: Go(_on - 1); return true;
            case Nav.Right: Go(_on + 1); return true;
            case Nav.Select when _cards.Count > 0:
                if (_since < 0.35f) return true; // A press that was meant for the game before.
                Sound("fair-pick", Place(_on).X / 3);
                _cards[_on].At.Push(new(0, 0.8f, 2.4f));
                Glitter(_cards[_on].At.Now.At, 40, 2.4f, FairFrame.Rare[(int)_cards[_on].Prize.Rarity], 0.04f, 0.4f);
                var p = _cards[_on].Prize;
                Tell(() => Chosen?.Invoke(p));
                return true;
        }
        return false;
    }

    private int Under(Vector2 at)
    {
        var (from, way) = Frame.Line(at, Aspect);
        var best = -1;
        for (var i = 0; i < _cards.Count; i++)
        {
            var c = _cards[i].At.Now;
            var p = from + way * ((c.At.Z - from.Z) / way.Z) - c.At;
            if (Math.Abs(p.X) < FairFrame.CardHalf.X * c.Size && Math.Abs(p.Y) < FairFrame.CardHalf.Y * c.Size && (best < 0 || c.At.Z > _cards[best].At.Now.At.Z)) best = i;
        }
        return best;
    }
    public override void Point(Vector2 at) { _mouse = at; if (Under(at) is >= 0 and var i) Go(i); }
    public override void Click(Vector2 at) { if (Under(at) is >= 0 and var i) { if (i == _on) OnNav(Nav.Select); else Go(i); } }

    private Vector3 Place(int i)
    {
        var n = _cards.Count;
        var gap = Math.Min(1.34f, 4.9f / Math.Max(1, n - 1));
        var x = (i - (n - 1) / 2f) * gap;
        return new(x, (_told ? 0.36f : n == 1 ? 0.02f : 0.20f) - x * x * 0.012f, -Math.Abs(x) * 0.10f); // One alone stands below the heading.
    }

    protected override void Move(float dt)
    {
        _since += dt;
        Look(Eye + new Vector3(_mouse.X * 0.10f, _mouse.Y * 0.06f, 0), At, dt);
        for (var i = 0; i < _cards.Count; i++)
        {
            var (p, at) = _cards[i];
            var on = i == _on;
            _hot[i] += ((on ? 1 : 0) - _hot[i]) * (1 - MathF.Exp(-dt * 9));
            var x = Place(i);
            var wave = MathF.Sin(Time * 1.3f + i * 0.9f);
            // The one in front looks around a little, so that its foil plays.
            var to = on ? Pose3.Of(x + new Vector3(0, 0.06f + wave * 0.02f, 0.75f), MathF.Sin(Time * 0.9f) * 0.20f, MathF.Cos(Time * 0.7f) * 0.08f, 0, _told ? 0.96f : 1.10f)
                : Pose3.Of(x + new Vector3(0, wave * 0.018f, 0), -x.X * 0.055f, 0, -x.X * 0.010f, _told ? 0.84f : 0.92f);
            at.Go(to, dt, 1.7f, 0.74f);
            _cards[i] = (p, at);
            Halo(p, at.Now, 0.35f + 0.65f * _hot[i]);
            Frame.Card(p, at.Now, 0, 1, 0.42f * (1 - _hot[i]));
        }
        Frame.Box(new(0, -1.22f, 4), new(30, 0.1f, 14), FairFrame.Rgb(0x241C38), FairStuff.Floor, casts: false);
        if (On is { } now) Frame.TintA = new(Vector3.Lerp(new(0.9f, 0.25f, 0.55f), FairFrame.Rare[(int)now.Rarity], 0.6f), 1.6f);
    }
}
