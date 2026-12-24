"""Asks Wikidata, and waits when it says so."""
import json,sys,time,urllib.request,urllib.parse
def sparql(query):
    r=urllib.request.Request("https://query.wikidata.org/sparql",urllib.parse.urlencode({"query":query}).encode(),{"Accept":"application/sparql-results+json","User-Agent":"title-atlas-builder/1.0"})
    for k in range(4):
        try: d=json.load(urllib.request.urlopen(r,timeout=70)); return [{a:b["value"].replace("http://www.wikidata.org/entity/","") for a,b in x.items()} for x in d["results"]["bindings"]]
        except urllib.error.HTTPError as e:
            print("wait",e.code,file=sys.stderr); time.sleep(int(e.headers.get("Retry-After") or 5*(k+1))) if e.code in(429,503) else (_ for _ in ()).throw(e)
if __name__=="__main__":
    for q in sys.argv[1:]:
        t=time.time()
        try: r=sparql(q); print(len(r),round(time.time()-t,1),r[:4])
        except Exception as e: print("ERR",e,round(time.time()-t,1))
