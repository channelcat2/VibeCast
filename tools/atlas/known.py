"""How well known the people of the cast are."""
import json,time
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from wikidata import sparql
c=Counter(v for f in Path("atlas").glob("p[0-9]*.json") for a,p,v in json.load(open(f))[0] if p=="P161"); ids=[v for v,n in c.items() if n>=2 and v.startswith("Q")]
o=Path("atlas/known.json"); r=json.loads(o.read_text()) if o.exists() else {}; ids=[i for i in ids if i not in r]; t=time.time()
def g(k):
    if time.time()-t>45: return {}
    return {x["f"]:int(x["n"]) for x in sparql("SELECT ?f ?n WHERE { VALUES ?f { %s } ?f wikibase:sitelinks ?n }"%" ".join("wd:"+q for q in ids[k:k+1000]))}
with ThreadPoolExecutor(3) as p:
    for d in p.map(g,range(0,len(ids),1000)): r|=d
o.write_text(json.dumps(r)); print(len(ids),len(r),time.time()-t)
