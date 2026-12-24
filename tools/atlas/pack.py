"""Names the parts of the map, and chooses whom to name for each title."""
import pickle,numpy as np,sys,struct,re,math,json,io
from collections import Counter,defaultdict
from sklearn.cluster import KMeans
from pathlib import Path
sys.stdout.reconfigure(encoding="utf8")
items,X,near,G=pickle.load(open("atlas/items.pkl","rb")); g=np.load("atlas/grid.npz"); px,py=g["px"],g["py"]; N=len(items)
L=json.load(open("atlas/labels.json")); need=set(L)|set()
facts=defaultdict(lambda:defaultdict(set))
for f in sorted(Path("atlas").glob("p[0-9]*.json")):
    for a,p,v in json.load(open(f))[0]: facts[a][p].add(v)
CO={"Q30":"American","Q145":"British","Q142":"French","Q183":"German","Q38":"Italian","Q17":"Japanese","Q29":"Spanish","Q668":"Indian","Q884":"Korean","Q148":"Chinese","Q8646":"Hong Kong","Q43":"Turkish","Q155":"Brazilian","Q96":"Mexican","Q159":"Russian","Q15180":"Soviet","Q34":"Swedish","Q35":"Danish","Q20":"Norwegian","Q36":"Polish","Q408":"Australian","Q16":"Canadian","Q414":"Argentine","Q794":"Iranian","Q33":"Finnish","Q213":"Czech","Q33946":"Czechoslovak"}
def clean(s): 
    s=re.sub(r"\b(film|films|television series|television|series|anime and manga|movie)\b","",s,flags=re.I); return re.sub(r"\s+"," ",s).strip(" -/")
skip={"drama","comedy","action","","drama animated"}
tok=[]
for it in items:
    f=facts[it["id"]]; t=set()
    for v in f["P136"]:
        c=clean(L.get(v,"")).lower()
        if c: t.add(c)
    for v in f["P921"]:
        if v in L and len(L[v])<24: t.add(L[v].lower())
    for i in it["gs"]: t.add(G[i][0].lower())
    if "Anime" in [G[i][0] for i in it["gs"]]: t.add("anime")
    for v in list(f["P495"])[:2]:
        if v in CO and v!="Q30": t.add(CO[v].lower()+(" series" if it["kind"]=="tv" else " films"))
    if it["kind"]=="tv": t|={x+" series" for x in list(t) if not x.endswith("s")}
    d=it["year"]//10*10; t.add(f"{d}s "+("series" if it["kind"]=="tv" else "films")) if d<1980 else None
    tok.append(t)
df=Counter(x for t in tok for x in t)
def regions(k,least,used):
    C=KMeans(k,n_init=2,random_state=2).fit(np.c_[px,py*1.5]); out=[]
    for c in np.argsort(-np.bincount(C.labels_)):
        m=np.where(C.labels_==c)[0]; n=Counter(x for i in m for x in tok[i]); 
        best=sorted(((v/len(m))**1.0*math.log((v/len(m))/(df[x]/N)),x,v/len(m)) for x,v in n.items() if v/len(m)>.22 and x not in skip)[::-1]
        w=next((b for b in best if b[1] not in used),None)
        if not w: continue
        used.add(w[1]); mm=[i for i in m if w[1] in tok[i]]
        out.append((w[1][0].upper()+w[1][1:],float(np.median(px[mm])),float(np.median(py[mm])),len(m)))
    return out
big=regions(26,.3,set()); small=regions(120,.25,{r[0].lower() for r in big})
print(len(big),[r[0] for r in big]); print(len(small),[r[0] for r in small])
# people: who made it, and whom one knows from it
nm=defaultdict(int); P=[];Pi={}
occ=Counter(v for it in items for p in("P161",) for v in facts[it["id"]][p]); w=defaultdict(float)
for it in items:
    for v in facts[it["id"]]["P161"]: w[v]+=it["fame"]-2
KN=json.load(open("atlas/known.json"))
top=[]
for it in items:
    f=facts[it["id"]]; made=sorted(f["P57"] if it["kind"]=="movie" else (f["P170"] or f["P57"]),key=lambda v:-df.get(v,0))
    top.append(([v for v in made if v in L][:2],[v for v in sorted(f["P161"],key=lambda v:-math.log(3+KN.get(v,0))*math.log(1+min(occ[v],14))) if occ[v]>=2][:5]))
miss=sorted({v for a,b in top for v in b}-need); print("people to name",len(miss)); json.dump(miss,open("atlas/people.json","w"))
pickle.dump((big,small,top,tok),open("atlas/more.pkl","wb"))
