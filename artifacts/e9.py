import re
f='artifacts/cabin.txt'; t=open(f).read()
def r(a,b,n=1):
    global t
    assert t.count(a)==n,(t.count(a),a[:80]); t=t.replace(a,b)
r("room = (sky * 0.20 + sun * 0.085)","room = (sky * 0.36 + sun * 0.15)")
r("sky * open * 1.5 + room","sky * open * 2.4 + room")
r("else if (what == 20) { c = 0.006;","else if (what == 20 && aspect < 2.5) { c = 0.012; float h0 = frac(Dials.z / (2 * PI)) * 360, t = q.x * 50 + h0, i = round(t / 10); c = lerp(c, 0.8, max(rule((t - i * 10) / 50, 0.012, px2) * step(q.y, -0.05), number(float2(q.x + (i * 10 - h0) / -50, q.y), float2(-0.14, 0.18), 0.30, fmod(i + 72, 36), 2, 1, px2))); c = lerp(c, Amber, rule(q.x, 0.012, px2)); }\n            else if (what == 20) { c = 0.006;")
r("* step(3, aspect)","* step(4.5, aspect)")
open(f,'w',newline='\n').write(t)
f='src/VibeCast.Core/HullShape.cs'; t=open(f,encoding='utf-8-sig').read()
t=re.sub(r'Turn\(0, ([^,]+), ([^,]+), ([^,]+), ([^,]+), ([^,]+), 0, ',r'Turn(-20, \1, \2, \3, \4, \5, -20, ',t)
open(f,'w',newline='\n').write(t)
f='tools/ThemeShots/Program.cs'; t=open(f).read()
r("        cam.Into(ref m);\n","        painter.Dials = new(Key(\"knots\", 452), Key(\"feet\", 35020), Key(\"climb\", 0.04f) * 9000, 63840);\n        cam.Into(ref m);\n")
r('Key("climb", 0.04f)','Key("climb", 0.0f)',3)
open(f,'w',newline='\n').write(t)
