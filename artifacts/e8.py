f='src/VibeCast.Core/CabinMesh.cs'; t=open(f).read()
def r(a,b,n=1):
    global t
    assert t.count(a)==n,(t.count(a),a[:80]); t=t.replace(a,b)
r("z.Small ? 0.10 : 0.26 * z.K), z.High + 0.02, 0);","z.Small ? 0.30 : 0.56 * z.K), z.High + (z.Small ? 0.02 : 0.07), 0);")
i=t.index("        private void Seats("); j=t.index("        // ---- What each family has ----")
t=t[:i]+'''        /// <summary>Something round and soft, between a ball and a box.</summary>
        private void Pillow(Vector3 mid, Vector3 x, Vector3 y, Vector3 w, Inside stuff, double round = 0.45)
        {
            static double P(double v, double e) => Math.Sign(v) * Math.Pow(Math.Abs(v), e);
            var first = _corners.Count;
            Sheet(17, 33, (i, j) => { var (sa, ca) = Math.SinCos((i - 0.5) * Math.PI); var (sb, cb) = Math.SinCos(j * Math.Tau); return mid + x * (float)(P(ca, round) * P(cb, round)) + y * (float)P(sa, round) + w * (float)(P(ca, round) * P(sb, round)); }, (i, j) => new((float)j, (float)i), stuff, 0, mid);
            for (var i = first; i < _corners.Count; i++) { var c = _corners[i]; if (Vector3.Dot(c.N, c.P - mid) < 0) c.N = -c.N; _corners[i] = c; }
        }

        private void Seats(double s, double low, double w)
        {
            var k = (float)Math.Max(K, z.Small ? 0.8 : 0.72); var high = z.High - low + (z.Small ? 0.02 : 0.08);
            foreach (var side in new[] { -1, 1 })
            {
                Pillow(V(s - 0.13 * k, low - 0.05, side * w), new(0.26f * k, 0.02f, 0), new(-0.01f, 0.07f, 0), new(0, 0, 0.235f * k), Inside.Seat);
                Pillow(V(s + 0.20 * k, low + high * 0.40, side * w), new(0.055f * k, 0.012f, 0), new(-0.075f * k, (float)high * 0.42f, 0), new(0, 0, 0.225f * k), Inside.Seat, 0.40);
                Pillow(V(s + 0.27 * k, low + high * 0.93, side * w), new(0.045f * k, 0.01f, 0), new(-0.012f * k, 0.085f * k, 0), new(0, 0, 0.125f * k), Inside.Seat);
                foreach (var e in new[] { -1, 1 })
                {
                    if (!z.Small) Pillow(V(s - 0.04 * k, low + 0.21 * k, side * w + e * 0.27 * k), new(0.19f * k, 0.01f, 0), new(0, 0.026f * k, 0), new(0, 0, 0.034f * k), Inside.Grip);
                    // Its belts.
                    Tube([V(s + 0.12 * k, low + high * 0.78, side * w + e * 0.075 * k), V(s + 0.085 * k, low + high * 0.50, side * w + e * 0.080 * k), V(s + 0.02 * k, low + 0.06, side * w + e * 0.12 * k)], _ => 0.013 * k, Inside.Padded, 6);
                }
            }
        }

'''+t[j:]
r("Block(V(back - 0.05, y - 0.045 - strip * 0.55, 0), new Vector3(0.05f, 0, 0)","Block(V(back - 0.015, y - strip * 0.93, 0), new Vector3(0.05f, 0, 0)")
r("Plate(V(back + 0.0035, y - 0.045 - strip * 0.55, 0)","Plate(V(back + 0.0385, y - strip * 0.93, 0)")
r("Box(V(back - 0.03, y - 0.075, e * 0.66 * K), 0.03, 0.026, 0.075 * K, Inside.Grip, 1);","Box(V(back + 0.02, y - 0.026, e * 0.66 * K), 0.03, 0.024, 0.075 * K, Inside.Grip, 1);")
r("Plate(V(back + 0.002, y - 0.075, e * 0.66 * K)","Plate(V(back + 0.052, y - 0.026, e * 0.66 * K)")
open(f,'w',newline='\n').write(t)
f='artifacts/cabin.txt'; t=open(f).read()
r("room = (sky * 0.055 + sun * 0.030)","room = (sky * 0.20 + sun * 0.085)")
r("sky * open * 0.95 + room","sky * open * 1.5 + room")
open(f,'w',newline='\n').write(t)
