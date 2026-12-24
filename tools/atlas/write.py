"""Writes atlas/raw.bin, as Atlas.cs reads it."""
import pickle,numpy as np,sys,struct,re,json,io,unicodedata,subprocess
from collections import Counter,defaultdict
from wikidata import sparql
from colours import main as mainof,H
sys.stdout.reconfigure(encoding="utf8")
items,X,near,G=pickle.load(open("atlas/items.pkl","rb")); g=np.load("atlas/grid.npz"); big,small,top,tok=pickle.load(open("atlas/more.pkl","rb"))
L=json.load(open("atlas/labels.json"))|json.load(open("atlas/names.json"))
from pathlib import Path
F=defaultdict(lambda:defaultdict(set))
for f in Path("atlas").glob("p[0-9]*.json"):
    for a,p,v in json.load(open(f))[0]:
        if p=="P921": F[a][p].add(v)
odd=[it for it in items if any(ord(c)>0x24f and unicodedata.category(c)[0]=="L" for c in it["name"])]
r={x["f"]:x["l"] for x in sparql('SELECT ?f ?l WHERE { VALUES ?f { %s } ?f rdfs:label ?l FILTER(lang(?l)="en") }'%" ".join("wd:"+o["id"] for o in odd))}
for o in odd: o["name"]=r.get(o["id"],o["name"])
print("odd",len(odd),"left",sum(any(ord(c)>0x24f for c in o["name"]) for o in odd))
people=[];pi={};subj=[];si={}
def P(v):
    if v not in pi: pi[v]=len(people); people.append(L[v])
    return pi[v]
def S(v):
    if v not in si: si[v]=len(subj); subj.append(L[v])
    return si[v]
sc=Counter(v for it in items for v in F[it["id"]]["P921"])
o=io.BytesIO(); w=lambda f,*a:o.write(struct.pack("<"+f,*a))
def s(t): b=t.encode("utf8")[:255]; w("B",len(b)); o.write(b)
rows=[]
for i,it in enumerate(items):
    made=[P(v) for v in top[i][0]]; cast=[P(v) for v in top[i][1] if v in L]
    subs=[S(v) for v in sorted(F[it["id"]]["P921"],key=lambda v:-sc[v]) if v in L and len(L[v])<30][:5]
    rows.append((made,cast,subs))
o.write(b"VATLAS1\0"); w("IHH",len(items),int(g["cols"]),int(g["rows"]))
for t in (people,subj): w("H",len(t)); [s(x) for x in t]
w("B",len(G)); [s(x[0]) for x in G]
NAMES={"lgbt-related series":"LGBTQ+ series","lgbtq-related":"LGBTQ+","lgbt-related":"","lgbtq":"","lgbtq series":"","family series":"Family series","comedy drama series":"Comedy-drama series","comedy drama":"Comedy-drama","world war ii":"World War II","children's":"For children","biographical":"True stories","biography":"","animation series":"Animated series","historical":"","reality":"","teen":"Coming of age","coming-of-age":"","telenovela":"Telenovelas","telenovela series":"","silent":"Silent films","tokusatsu series":"Tokusatsu","music":"Music and musicals","musical":"Musicals","sitcom":"","sitcom series":"Sitcoms","slasher":"Slashers","serial killer":"Serial killers","drama series":"Drama series","mystery":"Mystery and crime"}
big,small=[[(NAMES.get(r[0].lower(),r[0]),*r[1:]) for r in k if NAMES.get(r[0].lower(),r[0])] for k in (big,small)]
print([r[0] for r in big+small])
for k in (big,small):
    w("H",len(k))
    for n,x,y,m in k: s(n[:1].upper()+n[1:]); w("ffH",x,y,m)
f=np.array([it["fame"] for it in items]); rank=f.argsort().argsort()/len(f)
col=lambda a,t:o.write(np.asarray(a,t).tobytes())
# Column by column, which packs much better.
for it in items: o.write(bytes.fromhex(it["plex"]))
col([int(it["tmdb"]) for it in items],"<u4"); col([it["kind"]=="tv" for it in items],"u1"); col([it["year"] for it in items],"<u2"); col([it["end"] for it in items],"<u2"); col([min(999,it["mins"]) for it in items],"<u2")
col([sum(1<<k for k in it["gs"]) for it in items],"<u8"); col([next((k for k in range(len(G)) if G[k][0]==mainof(it,G)),255) for it in items],"u1")
col([round(it["light"]*100) for it in items],"i1"); col([round(it["tense"]*100) for it in items],"i1"); col((rank*65535).astype(int),"<u2"); col([min(255,it["aw"]) for it in items],"u1")
col(g["px"],"<u2"); col(g["py"],"<u2"); col(near[:,:14].T,"<u2")
for k in range(3):
    col([len(r[k]) for r in rows],"u1"); col([x for r in rows for x in r[k]],"<u2")
for it in items: s(it["name"])
raw=o.getvalue(); open("atlas/raw.bin","wb").write(raw); print(len(raw),len(people),len(subj))
