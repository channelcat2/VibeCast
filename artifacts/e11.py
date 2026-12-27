f='tools/ThemeShots/Program.cs'; t=open(f).read()
def r(a,b,n=1):
    global t
    assert t.count(a)==n,(t.count(a),a[:80]); t=t.replace(a,b)
r('Key("climb", 0.0f), inside);\n','Key("climb", 0.0f), inside);\n        // Then it may look a bit aside, at a part of it.\n        if (keys.ContainsKey("ax") || keys.ContainsKey("ay")) new PlaneCamera(cam.Eye, cam.Ahead + cam.Right * Key("ax", 0) + cam.Up * Key("ay", 0), cam.Lean, cam.Lens).Into(ref m);\n')
open(f,'w',newline='\n').write(t)
f='src/VibeCast/Themes/planes.hlsl'; t=open(f).read()
r('''float3 rim = small ? 0.30 : lum > 0.12 ? float3(0.055, 0.058, 0.062) : 0.05;
        lay(k, rim, 0.45, eyes.y); lay(k, float3(0.010, 0.012, 0.015), 0.03, eyes.x);''','''float3 rim = small ? 0.30 : lum > 0.12 ? float3(0.20, 0.21, 0.22) : 0.10; float edge = saturate(eyes.y - eyes.x);
        // A frame of metal with bolts, then a dark seal, and behind the glass a hint of the panel and the seats.
        lay(k, rim, 0.40, eyes.y); k.metal = edge * 0.5; float2 in2 = lookout(p, s, max(px, 0.02)); float deep = saturate((p.y - F[45].z) * 1.2 + 0.5);
        lay(k, lerp(float3(0.030, 0.028, 0.026), float3(0.007, 0.009, 0.012), deep) * (0.6 + 0.8 * noise(float2(s * 3, b.t.y * 26))), 0.02, eyes.x); k.metal = lerp(k.metal, 0.10, eyes.x);''')
open(f,'w',newline='\n').write(t)
