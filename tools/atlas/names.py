"""The names of those people."""
import json
from concurrent.futures import ThreadPoolExecutor
from wikidata import sparql
n=json.load(open("atlas/people.json"))
def g(k): return {x["f"]:x["l"] for x in sparql('SELECT ?f ?l WHERE { VALUES ?f { %s } ?f rdfs:label ?l FILTER(lang(?l) IN ("en","mul")) }'%" ".join("wd:"+q for q in n[k:k+700]))}
r={}
with ThreadPoolExecutor(3) as p:
    for d in p.map(g,range(0,len(n),700)): r|=d
json.dump(r,open("atlas/names.json","w")); print(len(n),len(r))
