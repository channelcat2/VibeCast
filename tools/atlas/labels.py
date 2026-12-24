"""The words for genres, subjects, makers and places."""
import json,sys
from collections import Counter,defaultdict
from pathlib import Path
sys.stdout.reconfigure(encoding="utf8")
base=json.load(open("atlas/base.json")); facts=defaultdict(lambda:defaultdict(set)); names={}
for g in Path("atlas").glob("p[0-9]*.json"):
    a,b=json.load(open(g)); names|=b
    for f,p,v in a: facts[f][p].add(v)
C={p:Counter(v for f in facts.values() for v in f.get(p,())) for p in ["P136","P57","P58","P161","P921","P495","P179","P144","P86","P840","P2408","P166","P272","P31","P8345","P170","P449"]}
for p,c in C.items(): print(p,len(c))
need=set()
for p,m in {"P136":1,"P57":1,"P170":1,"P921":2,"P179":2,"P8345":2,"P495":1,"P144":2,"P840":2,"P2408":2,"P166":5,"P31":3}.items(): need|={v for v,n in C[p].items() if n>=m and v.startswith("Q")}
print("labels",len(need),"unnamed titles",sum(b["id"] not in names for b in base))
json.dump(sorted(need),open("atlas/need.json","w"))

from concurrent.futures import ThreadPoolExecutor
from wikidata import sparql
n=json.load(open("atlas/need.json"))
def g(k): return {x["f"]:x["l"] for x in sparql('SELECT ?f ?l WHERE { VALUES ?f { %s } ?f rdfs:label ?l FILTER(lang(?l) IN ("en","mul")) }'%" ".join("wd:"+q for q in n[k:k+700]))}
r={}
with ThreadPoolExecutor(3) as p:
    for d in p.map(g,range(0,len(n),700)): r|=d
json.dump(r,open("atlas/labels.json","w")); print(len(n),len(r))
