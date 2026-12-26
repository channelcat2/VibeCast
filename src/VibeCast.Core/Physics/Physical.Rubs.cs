using System.Numerics;

namespace VibeCast.Core.Physics;

public sealed partial class Physical
{
    /// <summary>What slips over something just now: both, the place, how fast in metres a second, and how hard they are pressed together in newtons.</summary>
    public void Rubs(Action<Solid, Solid, Part, Part, Vector3, float, float> tell)
    {
        for (var i = 0; i < _many; i++)
        {
            ref var p = ref _pairs[i];
            if (Still(p) || p.A.Away || p.B.Away) continue;
            for (var k = p.From; k < p.From + p.Many; k++)
            {
                ref var c = ref _points[k];
                if (c.Jn <= 0) continue;
                var v = p.B.Speed + Vector3.Cross(p.B.Spin, c.Rb) - p.A.Speed - Vector3.Cross(p.A.Spin, c.Ra);
                v -= p.N * Vector3.Dot(v, p.N);
                tell(p.A, p.B, p.Pa, p.Pb, p.A.At + c.Ra, v.Length(), c.Jn / H);
            }
        }
    }
}
