"""Which titles are alike, their mood, and a first place on the map. Takes a few minutes."""
import json,sys,re,math,time
import numpy as np
from collections import Counter,defaultdict
from pathlib import Path
from scipy.sparse import csr_matrix
from sklearn.decomposition import TruncatedSVD
from sklearn.preprocessing import normalize
from sklearn.manifold import TSNE
sys.stdout.reconfigure(encoding="utf8")
T=time.time()
base=json.load(open("atlas/base.json")); facts=defaultdict(lambda:defaultdict(set)); names={}
for g in sorted(Path("atlas").glob("p[0-9]*.json")):
    a,b=json.load(open(g)); names|=b
    for f,p,v in a: facts[f][p].add(v)
L=json.load(open("atlas/labels.json"))
# name, words in the label, light(+)/dark(-), intense(+)/calm(-)
G=[("Action",r"\baction|girls with guns|vigilante|swashbuckler",0,.9),("Adventure",r"adventure|treasure|swashbuckler|sword",.3,.4),("Animation",r"animat|cartoon",.5,-.1),("Anime",r"anime|mecha",.1,.3),
("Biography",r"biograph",-.2,-.4),("Comedy",r"comedy|sitcom|parody|satir|slapstick",1,-.2),("Crime",r"crime|gangster|heist|detective|police|mafia|prison|caper",-.6,.4),("Documentary",r"documentary|docu",0,-.7),
("Drama",r"drama|melodrama",-.4,-.4),("Family",r"family|children|fairy tale|youth",.9,-.4),("Fantasy",r"fantasy|fairy tale|magic",.3,.2),("History",r"histor|period|epic|sandal|medieval|peplum",-.3,0),
("Horror",r"horror|slasher|zombie|vampire|ghost|splatter|monster film|haunted|werewolf",-1,.9),("Martial arts",r"martial|kung fu|wuxia|samurai|ninja|karate",0,.8),("Music",r"music|concert|dance|opera(?!$)",.7,-.1),("Mystery",r"mystery|detective|whodunit|giallo",-.5,.2),
("Film noir",r"noir",-.8,.1),("Reality",r"reality|talk show|game show|variety|cooking|competition",.5,-.3),("Romance",r"roman[ct]|telenovela",.5,-.6),("Science fiction",r"science fiction|cyberpunk|space|dystop|post-apoc|time.travel|mecha|steampunk|alien",-.1,.5),
("Spy",r"spy|espionage",-.1,.6),("Sport",r"sport|boxing|football|racing|baseball|wrestling",.3,.3),("Superhero",r"superhero|tokusatsu",.2,.8),("Teen",r"teen|coming.of.age|high school|youth",.4,-.2),
("Thriller",r"thriller|suspense",-.7,.8),("War",r"\bwar\b|anti-war",-.8,.6),("Western",r"western",-.1,.3),("Disaster",r"disaster|survival",-.6,.9),("Heist",r"heist|caper",.1,.5),("LGBTQ",r"lgbt",0,-.3),
("Christmas",r"christmas",1,-.5),("Silent",r"silent",.1,-.3),("Telenovela and soap",r"telenovela|soap opera",0,-.2),("Dark comedy",r"black comedy|dark comedy|comedy horror|horror comedy",.1,.2),("Road trip",r"road movie",.3,-.1),("Time travel",r"time.travel",.2,.3),
("Courtroom",r"trial|legal|courtroom",-.4,-.1),("Medical",r"medical",-.3,-.1),("Erotic",r"erotic|sexploitation",-.1,0),("Art house",r"art film|experimental|surreal|new wave|avant",-.3,-.7)]
GR=[(n,re.compile(r,re.I),a,b) for n,r,a,b in G]; GI={n:i for i,(n,*_) in enumerate(G)}
bad=re.compile(r"pornograph|hentai|news program",re.I)
def lab(s): return [L[v] for v in s if v in L]
items=[]
seen=set()
for b in base:
    f=facts[b["id"]]; gl=lab(f["P136"]); kinds=lab(f["P31"])
    if b["id"] not in names or any(bad.search(x) for x in gl+kinds) or b["plex"] in seen: continue
    if any(x in("video album","album") for x in kinds): continue
    dates=sorted(x[:4] for x in f["P577"]|f["P580"] if re.match(r"\d{4}",x))
    if not dates: continue
    seen.add(b["plex"])
    text=gl+[k for k in kinds if re.search("animat|anime|telenovela|reality|silent|horror",k,re.I)]
    gs=[i for i,(n,r,_,_) in enumerate(GR) if any(r.search(x) for x in text)]
    if GI["Anime"] in gs and GI["Animation"] not in gs: gs.append(GI["Animation"])
    subj=set(lab(f["P921"]))
    for w,g in(("time travel","Time travel"),("World War","War"),("sea piracy","Adventure"),("organized crime","Crime"),("serial killer","Thriller")):
        if any(w in s for s in subj) and GI[g] not in gs: gs.append(GI[g])
    w=[(G[g][2],G[g][3]) for g in gs]; 
    light=float(np.mean([x for x,_ in w])) if w else 0; tense=float(np.mean([y for _,y in w])) if w else 0
    dark={"serial killer":-.5,"The Holocaust":-.8,"suicide":-.5,"revenge":-.2,"terrorism":-.3,"capital punishment":-.4,"friendship":.3,"dysfunctional family":-.1,"incest":-.4}
    light+=sum(v for k,v in dark.items() if k in subj)
    aw=len(f["P166"])
    mins=[float(x) for x in f["P2047"] if re.match(r"^\d+(\.\d+)?$",x)]
    fame=math.log(b["n"])+.10*min(aw,8)+.004*min(len(f["P161"]),60)
    items.append(dict(b,name=names[b["id"]],year=int(dates[0]),gs=sorted(gs),light=max(-1,min(1,light*1.25)),tense=max(-1,min(1,tense*1.25)),aw=aw,fame=fame,mins=int(min(mins)) if mins else 0,end=max([int(x[:4]) for x in f["P582"] if re.match(r"\d{4}",x)] or [0])))
print(len(items),time.time()-T)
W={"P136":1.0,"P921":1.3,"P57":1.2,"P58":.6,"P161":.5,"P179":2.2,"P8345":2.2,"P144":1.2,"P170":1.4,"P840":.45,"P2408":.6,"P495":.7,"P364":.4,"P86":.35,"P272":.35,"P344":.2,"P166":.2,"P449":.35}
df=Counter()
for it in items:
    for p in W:
        for v in facts[it["id"]].get(p,()): df[(p,v)]+=1
idx={}; R=[];C=[];D=[]
N=len(items)
def add(i,k,w): R.append(i);C.append(idx.setdefault(k,len(idx)));D.append(w)
for i,it in enumerate(items):
    f=facts[it["id"]]
    for p,w in W.items():
        vs=[v for v in f.get(p,()) if df[(p,v)]>1]
        if not vs: continue
        damp=1/math.sqrt(max(1,len(vs)/4))
        for v in vs: add(i,(p,v),w*damp*(math.log(N/df[(p,v)])/3)**.8)
    for g in it["gs"]: add(i,("g",g),.9/math.sqrt(len(it["gs"])/2))
    add(i,("tv",it["kind"]),.55)
    d=(it["year"]-1910)/10; a=int(d)
    add(i,("d",a),.75*(1-(d-a))); add(i,("d",a+1),.75*(d-a))
X=normalize(csr_matrix((D,(R,C)),shape=(N,len(idx))))
print(X.shape,time.time()-T)
# likeness, straight from the facts, a bit in favour of known titles
near=[]
fame=np.array([it["fame"] for it in items]); bonus=(fame-fame.min())/(fame.max()-fame.min())*.12
for k in range(0,N,2000):
    S=(X[k:k+2000]@X.T).toarray(); S*=1+bonus[None,:]*2; S[np.arange(S.shape[0]),np.arange(k,k+S.shape[0])]=-1
    top=np.argpartition(-S,16,1)[:,:16]; o=np.take_along_axis(S,top,1).argsort(1)[:,::-1]; near.append(np.take_along_axis(top,o,1))
near=np.vstack(near); print("near",time.time()-T)
for n in ("The Matrix","Spirited Away","Breaking Bad","Casablanca","Heat","The Bear","Paddington 2"):
    j=[i for i,it in enumerate(items) if it["name"]==n]
    if j: j=max(j,key=lambda j:fame[j]); print(n,items[j]["year"],"->",[items[q]["name"] for q in near[j][:10]])
import pickle; pickle.dump((items,X,near,G),open("atlas/items.pkl","wb"))
Z=TruncatedSVD(50,random_state=1).fit_transform(X); print("svd",time.time()-T)
P=TSNE(2,perplexity=35,init="pca",n_jobs=8,random_state=3,max_iter=750).fit_transform(Z); np.save("atlas/tsne.npy",P); print("tsne",time.time()-T)
