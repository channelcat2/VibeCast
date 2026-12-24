"""Fills the video store for its pictures on the site: store.py <folder> <how many films> <a film.mkv>.

Makes invented films with drawn posters, for tools/DemoServer. Then a test copy at 1600x900 (see CLAUDE.md) with this script gives both pictures:
wait:3000;plugin:open,store;wait:1600;store:store.png;wait:3000;PageDown;wait:3000;Right;Right;Right;Down;Down;wait:900;Select;wait:1800;store:store-box.png;quit
"""
import json, math, random, shutil, sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter
out, many, film = sys.argv[1], int(sys.argv[2]), sys.argv[3]
r = random.Random(4)
A = "Midnight Silent Crimson Hollow Golden Paper Winter Electric Broken Distant Velvet Iron Lonely Burning Glass Northern Secret Second Wild Savage Quiet Last Neon Copper Drowned Borrowed Falling Painted Hidden Restless".split()
B = "Harbor Orchard Signal Kingdom Highway Garden Engine Summer River Station Empire Letter Shadow Carnival Lighthouse Mirror Voyage Hunter Orchestra Canyon Machine Planet Valley Circus Detective Island Parade Ghost Horizon Moon".split()
G = [["Action","Thriller"],["Adventure"],["Science Fiction"],["Fantasy","Adventure"],["Horror"],["Thriller"],["Crime","Drama"],["Comedy"],["Romance","Comedy"],["Drama"],["Animation","Family"],["Western"],["Documentary"]]
P = [((20,24,60),(230,90,60)),((8,40,50),(240,180,70)),((60,10,30),(250,120,110)),((15,15,20),(180,30,40)),((230,215,180),(40,60,90)),((30,70,60),(240,230,190)),((90,40,110),(250,170,60)),((10,30,80),(120,220,230)),((200,70,40),(255,225,160)),((40,40,45),(220,220,215))]
F = ["ariblk.ttf","impact.ttf","georgiab.ttf","segoeuib.ttf","BOOKOS.TTF","timesbd.ttf","trebucbd.ttf"]
def font(n, s):
    try: return ImageFont.truetype("C:/Windows/Fonts/"+n, s)
    except OSError: return ImageFont.truetype("C:/Windows/Fonts/arialbd.ttf", s)
films, used = [], set()
while len(films) < many + 1:
    t = r.choice(["The {a} {b}","{a} {b}","{b} of the {a}","The {b}","{a} {b} II"]).format(a=r.choice(A), b=r.choice(B))
    if t in used and len(used) < 900: continue
    used.add(t); i = len(films); g = r.choice(G)
    films.append(dict(title=t, year=r.randint(1974,2026), genres=g, tagline="Every road ends at the water.", summary="A quiet harbour town wakes to find every clock stopped at the same minute. Two sisters set out along the coast to learn why, and who else noticed. What they find in the old lighthouse was meant to stay there.", imdb=round(r.uniform(5,9),1), tomatoes=round(r.uniform(4,9.8),1), rated=r.choice(["PG","PG-13","R"])))
    if i >= many + 1: break
    bg, fg = r.choice(P)
    if r.random() < .3: bg, fg = fg, bg
    w, h = 800, 1200
    im = Image.new("RGB", (w, h))
    d = ImageDraw.Draw(im)
    for y in range(h):
        k = y / h; d.line([(0,y),(w,y)], fill=tuple(int(a*(1-k*.6)+b*k*.35) for a,b in zip(bg,fg)))
    kind = i % 6
    cx, cy = r.randint(250,550), r.randint(420,650)
    if kind == 0:
        d.ellipse([cx-210,cy-210,cx+210,cy+210], fill=fg); d.polygon([(0,1200),(0,820),(260,640),(430,790),(600,600),(800,760),(800,1200)], fill=tuple(c//3 for c in bg))
    elif kind == 1:
        for k in range(14): d.polygon([(400,560),(400+900*math.cos(k*math.tau/14),560+900*math.sin(k*math.tau/14)),(400+900*math.cos((k+.5)*math.tau/14),560+900*math.sin((k+.5)*math.tau/14))], fill=tuple((a+b)//2 for a,b in zip(bg,fg)))
        d.ellipse([290,330,510,590], fill=(20,16,20)); d.pieslice([180,560,620,1160], 180, 360, fill=(20,16,20))
    elif kind == 2:
        for k in range(26):
            x = r.randint(0,760); hh = r.randint(200,640); d.rectangle([x,1200-hh,x+r.randint(40,110),1200], fill=tuple(int(c*r.uniform(.2,.6)) for c in bg))
            for q in range(10): d.rectangle([x+10,1200-hh+20+q*50,x+22,1200-hh+36+q*50], fill=fg)
    elif kind == 3:
        for k in range(9): d.arc([cx-60*k-40,cy-60*k-40,cx+60*k+40,cy+60*k+40], r.randint(0,180), r.randint(200,360), fill=fg, width=16)
    elif kind == 4:
        d.rectangle([0,560,800,1200], fill=tuple(c//2 for c in fg)); d.polygon([(360,560),(440,560),(760,1200),(40,1200)], fill=(25,25,28)); d.ellipse([cx-90,300,cx+90,480], fill=fg)
    else:
        for k in range(7): d.rounded_rectangle([90+k*18,300+k*60,710-k*18,360+k*60], 28, fill=fg if k%2 else tuple((a+2*b)//3 for a,b in zip(bg,fg)))
    f = r.choice(F); words = t.upper().split(); lines = [" ".join(words[:2]), " ".join(words[2:])] if len(words) > 2 else words
    y = 70 if r.random() < .5 else 900
    for l in [l for l in lines if l]:
        s = 150
        while font(f, s).getlength(l) > 700: s -= 6
        d.text((400,y), l, font=font(f, s), fill=(250,245,235) if sum(bg) < 380 else (25,20,30), anchor="ma"); y += int(s*1.1)
    im.save(f"{out}/poster{i}.jpg", quality=88)
    im.crop((0,300,800,750)).resize((960,540)).save(f"{out}/wide{i}.jpg", quality=80)
json.dump(films, open(out+"/films.json","w"))
shutil.copy(film, out+"/film.mkv")
