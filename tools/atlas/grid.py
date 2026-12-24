"""Gives every title a place of its own on the map, and draws atlas/map.png to look at."""
import pickle,numpy as np,sys,time
from numba import njit
sys.stdout.reconfigure(encoding="utf8")
items,X,near,G=pickle.load(open("atlas/items.pkl","rb")); P=np.load("atlas/tsne.npy"); N=len(items)
P=P-P.mean(0); P/=np.percentile(np.abs(P),99.5,axis=0)
R=np.hypot(*P.T); 
# hex-ish rows; cells 2:3, so that the map is about 1.9 : 1 in posters' units
fill=.80; cells=int(N/fill); rows=int(np.sqrt(cells*1.0/(1.9*1.5))*1.0); rows=int(np.sqrt(cells/(1.9*1.5))) ; cols=int(np.ceil(cells/rows)); print("cols",cols,"rows",rows)
fame=np.array([it["fame"] for it in items])
x=(np.clip(P[:,0],-1.08,1.08)/2.16+.5)*(cols-1); y=(np.clip(P[:,1],-1.08,1.08)/2.16+.5)*(rows-1)
@njit
def place(x,y,order,cols,rows):
    g=-np.ones((rows,cols),np.int32); px=np.zeros(len(x),np.int32); py=np.zeros(len(x),np.int32)
    for i in order:
        cx,cy=x[i],y[i]; best=1e18; bx=by=-1; r=0
        ix,iy=int(round(cx)),int(round(cy))
        while True:
            for yy in range(max(0,iy-r),min(rows,iy+r+1)):
                for xx in range(max(0,ix-r),min(cols,ix+r+1)):
                    if max(abs(yy-iy),abs(xx-ix))!=r or g[yy,xx]>=0: continue
                    d=((xx-cx)/1.5)**2+(yy-cy)**2
                    if d<best: best=d; bx,by=xx,yy
            if bx>=0 and (r/1.5)**2>best+1: break
            r+=1
            if r>cols: break
        g[by,bx]=i; px[i]=bx; py[i]=by
    return g,px,py
@njit
def settle(g,px,py,x,y,rounds,seed):
    np.random.seed(seed); rows,cols=g.shape
    def c(i,xx,yy): return ((xx-x[i])/1.5)**2+(yy-y[i])**2 if i>=0 else 0.0
    for k in range(rounds):
        ax=np.random.randint(cols); ay=np.random.randint(rows); s=6 if k%3 else 2
        bx=min(cols-1,max(0,ax+np.random.randint(-s,s+1))); by=min(rows-1,max(0,ay+np.random.randint(-s,s+1)))
        a=g[ay,ax]; b=g[by,bx]
        if c(a,bx,by)+c(b,ax,ay)<c(a,ax,ay)+c(b,bx,by):
            g[ay,ax]=b; g[by,bx]=a
            if a>=0: px[a]=bx; py[a]=by
            if b>=0: px[b]=ax; py[b]=ay
# evens the crowd out first, so that nobody is pushed far away
@njit
def spread(x,y,cols,rows,n):
    for k in range(n):
        d=np.zeros((rows,cols)); 
        for i in range(len(x)): d[min(rows-1,max(0,int(y[i]))),min(cols-1,max(0,int(x[i])))]+=1
        s=np.zeros_like(d)
        for a in range(rows):
            for b in range(cols):
                t=0.;m=0
                for u in range(max(0,a-3),min(rows,a+4)):
                    for v in range(max(0,b-4),min(cols,b+5)): t+=d[u,v]; m+=1
                s[a,b]=t/m
        for i in range(len(x)):
            a=min(rows-2,max(1,int(y[i]))); b=min(cols-2,max(1,int(x[i])))
            gx=s[a,b+1]-s[a,b-1]; gy=s[a+1,b]-s[a-1,b]; h=s[a,b]
            if h>.7: x[i]=min(cols-1.,max(0.,x[i]-1.1*gx)); y[i]=min(rows-1.,max(0.,y[i]-1.1*gy))
t=time.time(); spread(x,y,cols,rows,220)
g,px,py=place(x,y,np.argsort(-fame),cols,rows); settle(g,px,py,x,y,6_000_000,1)
print("moved",np.mean(np.hypot((px-x)/1.5,py-y)),"time",time.time()-t)
same=np.mean([np.mean((np.abs(px[near[i][:8]]-px[i])<=6)&(np.abs(py[near[i][:8]]-py[i])<=5)) for i in range(0,N,7)]); print("near ones close by",same)
np.savez("atlas/grid.npz",px=px,py=py,cols=cols,rows=rows)
from PIL import Image,ImageDraw,ImageFont
from colours import color
s=14; im=Image.new("RGB",(cols*s,int(rows*s*1.5)),(10,8,20)); d=ImageDraw.Draw(im)
for i,it in enumerate(items):
    a,b=px[i]*s,py[i]*s*1.5; d.rectangle((a+1,b+1,a+s-2,b+s*1.5-2),fill=color(it,G,fame[i]))
f=ImageFont.truetype("arial.ttf",13); used=[]
for i in np.argsort(-fame)[:700]:
    a,b=px[i]*s,py[i]*s*1.5
    if any(abs(a-u)<115 and abs(b-v)<16 for u,v in used): continue
    used.append((a,b)); d.text((a,b),items[i]["name"][:17],fill=(255,255,255),font=f,stroke_width=2,stroke_fill=(0,0,0))
im.save("atlas/map.png"); print(im.size)
