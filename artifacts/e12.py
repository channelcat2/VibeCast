f='src/VibeCast/Themes/planes.hlsl'; t=open(f).read()
def r(a,b,n=1):
    global t
    assert t.count(a)==n,(t.count(a),a[:80]); t=t.replace(a,b)
r("        d = max(d, -1) - soft1 * 0.4;","        if (round1 && small > 0.5 && b.y >= F[0].z * 1.1) d = max(d, s - eye - 0.95);\n        d = max(d, -1) - soft1 * 0.4;")
r("        // Rows of rivets beside them.","""        // No two of them have quite the same white, or the same shine.
        float own1 = hash(float2(floor(s / each1 + 0.87) * 3.1 + floor(turn1 * 7 + 0.5) * 17.3, p.z > 0 ? 5 : 2)); k.c *= 0.975 + 0.035 * own1; k.rough *= 0.80 + 0.55 * own1;
        // Rows of rivets beside them.""")
open(f,'w',newline='\n').write(t)
