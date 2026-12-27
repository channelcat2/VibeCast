import re
f='src/VibeCast.Core/CabinMesh.cs'; t=open(f).read()
def r(a,b,n=1):
    global t
    assert t.count(a)==n,(t.count(a),a[:80]); t=t.replace(a,b)
t=re.sub(r'                    // Its belts\.\n.*\n','',t)
r("Sheet(16, 40, (i, j) => On(wide * (j * 2 - 1), tall * i), (i, j) => new((float)(wide * (j * 2 - 1)), (float)(tall * i))","Sheet(16, 40, (i, j) => On(wide * (j * 2 - 1), tall * (i * 1.18 - 0.18)), (i, j) => new((float)(wide * (j * 2 - 1)), (float)(tall * (i * 1.18 - 0.18)))")
r("            // Between the pilots: computers","""            // What else there is on it: clocks, lights and a row of switches below.
            foreach (var e in new[] { -1, 1 })
            {
                if (0.93 * K < wide - 0.05) Gauge(On(e * 0.905 * K, 0.10 * K), R(0.032 * K), U(0.032 * K), Dial.Small, 0.25);
                Plate(On(e * 0.62 * K, 0.365 * K) + new Vector3(-0.004f, 0, 0), R(0.20 * K), U(0.030 * K), Inside.Switches, 5);
                if (!modern && !classic && !business && e < 0) { Plate(On(-0.245 * K, 0.11 * K) + new Vector3(-0.004f, 0, 0), R(0.072 * K), U(0.036 * K), Inside.Switches, 3); Plate(On(-0.245 * K, 0.27 * K) + new Vector3(-0.004f, 0, 0), R(0.070 * K), U(0.085 * K), Inside.Switches, 5); }
            }
            // Between the pilots: computers""")
open(f,'w',newline='\n').write(t)
f='src/VibeCast/Themes/planes.hlsl'; t=open(f).read()
r("        d = max(d, -1) - soft1 * 0.4;","        // Right above the eye all directions are the same, and there the roof begins, unless all of it is glass.\n        if (round1 && small > 0.5 && b.y < F[0].z * 1.1) d = max(d, 0.40 - length(float2(p.z, eye - s)));\n        d = max(d, -1) - soft1 * 0.4;")
open(f,'w',newline='\n').write(t)
