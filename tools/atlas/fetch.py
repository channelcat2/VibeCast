"""The titles that Plex, TMDB and many Wikipedias know, and the facts about them."""
import json,time,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from wikidata import sparql
out=Path("atlas"); f=out/"base.json"
if not f.exists():
    rows={}
    for prop,kind,least in (("P4947","movie",18),("P4983","tv",12)):
        for r in sparql(f"SELECT ?f ?k ?n ?t WHERE {{ ?f wdt:P11460 ?k; wdt:{prop} ?t; wikibase:sitelinks ?n FILTER(?n>={least}) }}"):
            rows.setdefault(r["f"],dict(id=r["f"],plex=r["k"],n=int(r["n"]),tmdb=r["t"],kind=kind))
    f.write_text(json.dumps(list(rows.values())))
base=json.loads(f.read_text()); print(len(base),sum(b["kind"]=="tv" for b in base))
P=["P136","P57","P58","P161","P921","P495","P364","P577","P580","P179","P144","P86","P840","P2408","P166","P272","P1476","P2047","P1113","P162","P31","P8345","P170","P344","P462","P2437","P449"]
def batch(k):
    g=out/f"p{k}.json"
    if g.exists(): return
    ids=" ".join("wd:"+b["id"] for b in base[k:k+400])
    ps=" ".join("wdt:"+p for p in P)
    r=sparql(f"SELECT ?f ?p ?v WHERE {{ VALUES ?f {{ {ids} }} VALUES ?p {{ {ps} }} ?f ?p ?v }}")
    l=sparql(f'SELECT ?f ?l WHERE {{ VALUES ?f {{ {ids} }} ?f rdfs:label ?l FILTER(lang(?l) IN ("en","mul")) }}')
    g.write_text(json.dumps([[(x["f"],x["p"].split("/")[-1],x["v"]) for x in r],{x["f"]:x["l"] for x in l}]))
t=time.time()
def safe(k):
    if time.time()-t>600: return
    try: batch(k)
    except Exception as e: print(k,e)
with ThreadPoolExecutor(3) as p: list(p.map(safe,range(0,len(base),400)))
print(len(list(out.glob("p*.json"))),"of",(len(base)+399)//400,time.time()-t)
