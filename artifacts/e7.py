import re
t=open('artifacts/cabin.txt').read()
def code(m):
    w=m.group(1); v=[0,0]
    for i,ch in enumerate(w): v[i//5]|=(ord(ch)-32)<<(6*(i%5))
    assert all(32<=ord(c)<96 for c in w) and len(w)<=10,w
    return 'uint2(0x%x, 0x%x) /* %s */'%(v[0],v[1],w)
t=re.sub(r'T"([^"]+)"',code,t)
t=re.sub(r'float slope3.*\n','',t).replace("float px2 = wide / (fwidth(b.p.y) + 1e-9) * 0; px2 = length","float px2 = length").replace('int n = clamp((int)(F[14].y > 0 ? 4 : 2), 2, 4); ','')
f='src/VibeCast/Themes/planes.hlsl'; p=open(f,encoding='utf-8-sig').read()
if '#include "cabin.hlsli"\n\n' in p: p=p.replace('#include "cabin.hlsli"\n\n','//CABIN<\n'+t+'//CABIN>\n')
else:
    a,b=p.index('//CABIN<\n'),p.index('//CABIN>\n'); p=p[:a]+'//CABIN<\n'+t+p[b:]
open(f,'w',newline='\n').write(p)
