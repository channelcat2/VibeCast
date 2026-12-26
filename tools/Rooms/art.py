"""The artwork of the arcade: signs, sides, frames around screens, the glass of pinball machines, posters and the carpet. All invented and drawn here."""
import math
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

out = Path(sys.argv[1]); out.mkdir(parents=True, exist_ok=True)
def font(name, size): return ImageFont.truetype(subprocess.run(["fc-match", "-f", "%{file}", name], capture_output=True, text=True).stdout, size)
def rgb(c): return (c >> 16 & 255, c >> 8 & 255, c & 255)
def fade(w, h, *stops):
    y = np.linspace(0, 1, h); k = np.linspace(0, 1, len(stops)); a = np.stack([np.interp(y, k, [rgb(c)[i] for c in stops]) for i in range(3)], -1)
    return Image.fromarray(np.repeat(a[:, None], w, 1).astype(np.uint8))
def noise(w, h, s, seed=0):
    r = np.random.default_rng(seed); a = Image.fromarray((r.random((max(2, h // s), max(2, w // s))) * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC); return np.asarray(a) / 255.0
def glow(im, layer, r, k=1.0): b = layer.filter(ImageFilter.GaussianBlur(r)); return ImageChops.add(im, Image.eval(b, lambda v: int(v * k)))
def rays(im, at, n, c, much=0.35, turn=0.0):
    l = Image.new("L", im.size); d = ImageDraw.Draw(l); R = sum(im.size)
    for i in range(n): a = turn + 2 * math.pi * i / n; b = a + math.pi / n; d.polygon([at, (at[0] + R * math.cos(a), at[1] + R * math.sin(a)), (at[0] + R * math.cos(b), at[1] + R * math.sin(b))], fill=int(255 * much))
    im.paste(Image.new("RGB", im.size, rgb(c)), (0, 0), l); return im
def stars(im, n, seed=0):
    d, r = ImageDraw.Draw(im), np.random.default_rng(seed)
    for x, y, s in zip(r.random(n) * im.width, r.random(n) * im.height, r.random(n) ** 4 * im.height / 160 + 0.7): d.ellipse([x - s, y - s, x + s, y + s], fill=(255, 250, 240))

def title(im, text, at, size, face, top, low, edge=0x120820, far=0xFFFFFF, slant=0.0, wide=None):
    """Letters with a gradient, a bright line, a dark one around it and depth below."""
    f = font(face, size); S = 1; d0 = ImageDraw.Draw(im); x0, y0, x1, y1 = d0.textbbox((0, 0), text, font=f, stroke_width=0); w, h = x1 - x0, y1 - y0; p = size // 2
    m = Image.new("L", (w + 2 * p, h + 2 * p)); ImageDraw.Draw(m).text((p - x0, p - y0), text, font=f, fill=255)
    if slant: m = m.transform(m.size, Image.AFFINE, (1, slant, -slant * m.height / 2, 0, 1, 0), Image.BICUBIC)
    if wide: m = m.resize((int(m.width * wide / w), m.height), Image.LANCZOS)
    X, Y = int(at[0] - m.width / 2), int(at[1] - m.height / 2); e = max(3, size // 14) | 1
    fat = m.filter(ImageFilter.MaxFilter(e if e % 2 else e + 1)); fatter = fat.filter(ImageFilter.MaxFilter(e if e % 2 else e + 1))
    for i in range(size // 9, 0, -1): im.paste(Image.new("RGB", m.size, rgb(edge)), (X + i // 2, Y + i), fatter)
    im.paste(Image.new("RGB", m.size, rgb(edge)), (X, Y), fatter); im.paste(Image.new("RGB", m.size, rgb(far)), (X, Y), fat)
    g = fade(m.width, m.height, top, top, low, low); im.paste(g, (X, Y), m)
    hi = ImageChops.subtract(m, ImageChops.offset(m, 0, max(2, size // 30))); im.paste(Image.new("RGB", m.size, (255, 255, 255)), (X, Y), Image.eval(hi, lambda v: v // 2))

# ---- What is on them ----
def ship(d, x, y, s, a, c1, c2, c3):
    ca, sa = math.cos(a), math.sin(a); P = lambda pts: [(x + s * (u * ca - v * sa), y + s * (u * sa + v * ca)) for u, v in pts]
    d.polygon(P([(-.9, -.12), (-1.7, -.05), (-2.4, 0), (-1.7, .05), (-.9, .12)]), fill=rgb(0xFFD060)); d.polygon(P([(1.3, 0), (.2, -.24), (-.9, -.2), (-.9, .2), (.2, .24)]), fill=rgb(c1)); d.polygon(P([(.25, -.2), (-.55, -.95), (-1.0, -.95), (-.75, -.18)]), fill=rgb(c2)); d.polygon(P([(.25, .2), (-.55, .95), (-1.0, .95), (-.75, .18)]), fill=rgb(c3))
    d.polygon(P([(.72, -.02), (.3, -.13), (-.05, -.1), (.0, .02)]), fill=rgb(0x9FE8FF)); d.line(P([(1.2, 0), (-.85, 0)]), fill=rgb(0x202040), width=max(1, int(s * .03)))
def planet(im, x, y, r, a, b, ring=True):
    w = int(r * 2); g = np.mgrid[-1:1:w * 1j, -1:1:w * 1j]; z = np.sqrt(np.clip(1 - g[0] ** 2 - g[1] ** 2, 0, 1)); l = np.clip(-.5 * g[1] - .5 * g[0] + .75 * z, 0.04, 1); t = .5 + .5 * np.sin(g[0] * 9 + noise(w, w, w // 5, 3) * 5); c = (np.array(rgb(a)) * t[..., None] + np.array(rgb(b)) * (1 - t[..., None])) * l[..., None]
    im.paste(Image.fromarray(c.clip(0, 255).astype(np.uint8)), (int(x - r), int(y - r)), Image.fromarray(((g[0] ** 2 + g[1] ** 2 < 0.985) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1)))
def sun(im, x, y, r, top=0xFFE860, low=0xFF3070):
    m = Image.new("L", im.size); d = ImageDraw.Draw(m); d.ellipse([x - r, y - r, x + r, y + r], fill=255)
    for i in range(6): t = y + r * (.05 + .16 * i); d.rectangle([x - r, t, x + r, t + r * (.025 + .018 * i)], fill=0)
    g = Image.new("RGB", im.size); g.paste(fade(im.width, int(2 * r), top, low), (0, int(y - r))); im.paste(g, (0, 0), m)
def palm(d, x, y, h, c, lean=.2):
    pts = [(x + lean * h * (i / 12) ** 2, y - h * i / 12) for i in range(13)]; d.line(pts, fill=rgb(c), width=max(2, int(h * .045)), joint="curve"); X, Y = pts[-1]
    for k in range(9):
        a = -math.pi / 2 + (k - 4) * .42; q = [(X + h * .5 * u * math.cos(a), Y + h * .5 * u * math.sin(a) + h * .30 * u * u) for u in np.linspace(0, 1, 9)]
        for (u, v), (s, t) in zip(q, q[1:]): d.line([(u, v), (s, t)], fill=rgb(c), width=max(2, int(h * .02)))
        for j, (u, v) in enumerate(q[1:]): L = h * .13 * (1 - j / 10); d.polygon([(u, v), (u - L * .5, v + L), (u + L * .1, v + L * .25)], fill=rgb(c)); d.polygon([(u, v), (u + L * .5, v + L), (u - L * .1, v + L * .25)], fill=rgb(c))
def racer(d, x, y, s, c):
    P = lambda pts: [(x + s * u, y + s * v) for u, v in pts]
    d.polygon(P([(-1, .1), (-.92, -.18), (-.62, -.24), (-.42, -.56), (.42, -.56), (.62, -.24), (.92, -.18), (1, .1), (.96, .32), (-.96, .32)]), fill=rgb(c)); d.polygon(P([(-.52, -.25), (-.37, -.50), (.37, -.50), (.52, -.25)]), fill=rgb(0x182848))
    for k in (-1, 1): d.rectangle([x + s * (k * .72 - .2), y - s * .1, x + s * (k * .72 + .2), y + s * .05], fill=rgb(0xFFF0B0)); d.rectangle([x + s * (k * .78 - .17), y + s * .3, x + s * (k * .78 + .17), y + s * .5], fill=(10, 10, 14))
    d.rectangle([x - s * .4, y + s * .08, x + s * .4, y + s * .2], fill=(16, 16, 24))
def gem(d, x, y, r, c, sides=8):
    o = [(x + r * math.cos(2 * math.pi * (i + .5) / sides), y + r * math.sin(2 * math.pi * (i + .5) / sides)) for i in range(sides)]; q = [(x + (u - x) * .55, y + (v - y) * .55) for u, v in o]; k = np.array(rgb(c), float)
    for i in range(sides): j = (i + 1) % sides; b = .55 + .55 * max(0, -math.sin(2 * math.pi * (i + 1) / sides - .6)); d.polygon([o[i], o[j], q[j], q[i]], fill=tuple(int(min(255, v * b * 1.25)) for v in k))
    d.polygon(q, fill=tuple(int(min(255, v * 1.05 + 55)) for v in k))
def castle(d, x, y, s, c):
    for k, h, w in ((0, 1.5, .2), (-.42, 1.05, .15), (.42, 1.05, .15), (-.8, .72, .12), (.8, .72, .12)): X = x + s * k; d.rectangle([X - s * w, y - s * h, X + s * w, y], fill=rgb(c)); d.polygon([(X - s * w * 1.25, y - s * h), (X, y - s * (h + .5 * w / .2)), (X + s * w * 1.25, y - s * h)], fill=rgb(c)); d.rectangle([X - s * .035, y - s * h * .72, X + s * .035, y - s * h * .56], fill=rgb(0xFFC850))
    d.rectangle([x - s * .8, y - s * .45, x + s * .8, y], fill=rgb(c))
def serpent(d, x, y, s, c, c2):
    pts = [(x + s * (u * 2.2 - 1.1), y + s * (.42 * math.sin(u * 7.5) * (1 - .3 * u) - .5 * u)) for u in np.linspace(0, 1, 70)]
    for i, (u, v) in enumerate(pts): r = s * (.05 + .16 * math.sin(math.pi * min(1, .12 + i / 75))); d.ellipse([u - r, v - r, u + r, v + r], fill=rgb(c))
    for i in range(6, 62, 5): u, v = pts[i]; r = s * .20; d.polygon([(u - r * .3, v - r * .6), (u + r * .1, v - r * 1.5), (u + r * .4, v - r * .6)], fill=rgb(c2))
    u, v = pts[-1]; d.polygon([(u - s * .12, v - s * .18), (u + s * .42, v - s * .02), (u + s * .12, v + s * .06), (u + s * .36, v + s * .16), (u - s * .1, v + s * .15)], fill=rgb(c)); d.ellipse([u + s * .02, v - s * .10, u + s * .09, v - s * .03], fill=rgb(0xFFF060))
def wall(d, w, h, y0, rows, cols, seed=0):
    r = np.random.default_rng(seed); pal = [0xFF3B5C, 0xFF9A2E, 0xFFE14A, 0x3FD87A, 0x38B8FF, 0xA05CFF]
    for j in range(rows):
        for i in range(-1, cols + 1):
            if r.random() < .10 + .10 * j: continue
            bw, bh = w / cols, h * .5 / rows; x, y = (i + .5 * (j % 2)) * bw, y0 + j * bh; c = np.array(rgb(pal[j % 6]), float); d.rectangle([x + 3, y + 3, x + bw - 3, y + bh - 3], fill=tuple(int(v * .82) for v in c)); d.rectangle([x + 3, y + 3, x + bw - 3, y + 3 + bh * .18], fill=tuple(int(min(255, v * 1.2 + 30)) for v in c)); d.rectangle([x + 3, y + bh - 3 - bh * .16, x + bw - 3, y + bh - 3], fill=tuple(int(v * .5) for v in c))
def roofs(d, w, h, y, c, seed, light=None):
    r = np.random.default_rng(seed); x = -10
    while x < w: b = r.uniform(.06, .13) * w; t = y - r.uniform(.1, .5) * h; d.rectangle([x, t, x + b, h], fill=rgb(c)); x += b * r.uniform(.95, 1.1); [d.rectangle([x - b + 8 + i * b / 5, t + 10 + j * 22, x - b + 8 + i * b / 5 + b / 11, t + 20 + j * 22], fill=rgb(light)) for i in range(4) for j in range(int((h - t) / 22)) if light and r.random() < .4]
def runner(d, x, y, s, c):
    P = lambda *q: [(x + s * u, y + s * v) for u, v in q]; k = max(2, int(s * .15)); d.ellipse([x + s * .02, y - s * 1.12, x + s * .30, y - s * .84], fill=rgb(c)); d.line(P((.1, -.85), (-.05, -.38)), fill=rgb(c), width=int(k * 1.6)); d.line(P((-.05, -.38), (.32, -.22), (.26, .10)), fill=rgb(c), width=k, joint="curve"); d.line(P((-.05, -.38), (-.22, -.08), (-.60, .02)), fill=rgb(c), width=k, joint="curve"); d.line(P((.08, -.76), (.36, -.62), (.52, -.82)), fill=rgb(c), width=int(k * .8), joint="curve"); d.line(P((.08, -.76), (-.24, -.68), (-.38, -.42)), fill=rgb(c), width=int(k * .8), joint="curve"); d.polygon(P((.02, -.86), (-.62, -.98), (-.40, -.80), (-.70, -.70)), fill=rgb(0xFF3B5C))

THEMES = {  # the name, how it is set, its colours, and what is drawn
    "comet": ("COMET LANCE", "Fira Sans Black", .20, (0x060822, 0x1C1F7A, 0x7A2CC0), (0xFFF3A0, 0xFF8A1E)), "coast": ("SUNSET GP", "Anton", .22, (0x2A0A5E, 0xC92C86, 0xFF9A48), (0xFFFFFF, 0x38D0FF)),
    "bricks": ("WALL BUSTER", "Archivo Black", 0, (0x0A1436, 0x123C8C, 0x0A1436), (0xFFF060, 0xFF4A3A)), "jewels": ("JEWEL FALLS", "Montserrat", 0, (0x0A3038, 0x0E7C7A, 0x083038), (0xFFFFFF, 0xFF8AD8)),
    "roofs": ("ROOF DASH", "Fira Sans Black", .25, (0x0C1030, 0x3A2A78, 0xE0567A), (0xC8FFF4, 0x28C8B0)), "keep": ("EMBER KEEP", "Caladea", 0, (0x1E0608, 0x7A1C14, 0xF07A28), (0xFFF0B8, 0xF0901E)), "deep": ("ABYSS DIVER", "Archivo Black", 0, (0x0A6C90, 0x083C70, 0x041634), (0xE8FFFF, 0x46E0E8)),
}
def scene(kind, w, h, seed=0, tall=False):
    im = fade(w, h, *THEMES[kind][3]); s = min(w, h); d = ImageDraw.Draw(im)
    if kind == "comet":
        neb = noise(w, h, s // 3, 1) * noise(w, h, s // 9, 2); im = Image.fromarray((np.asarray(im) + neb[..., None] * np.array([190, 60, 210])).clip(0, 255).astype(np.uint8)); stars(im, 260, 2); planet(im, w * (.74 if tall else .86), h * (.20 if tall else .55), s * (.36 if tall else .50), 0xF0A060, 0xB04878); d = ImageDraw.Draw(im); q = [(w * .10, h * .62), (w * .62, h * .84), (w * .30, h * .92)] if tall else [(w * .09, h * .60), (w * .72, h * .22)]
        for i, (x, y) in enumerate(q): ship(d, x if not tall else w * (.52 - .16 * i), y if not tall else h * (.52 + .17 * i), s * (.36 - .09 * i), -.55, 0xE8ECF8, 0xE04050, 0xA82848)
    elif kind == "coast":
        sun(im, w * .5, h * (.40 if tall else .62), s * (.42 if tall else .62)); d = ImageDraw.Draw(im); y = h * (.58 if tall else .86); d.rectangle([0, y, w, h], fill=rgb(0x1A0A3A)); d.polygon([(w * .47, y), (w * .53, y), (w * (1.0 if tall else .8), h), (w * (.0 if tall else .2), h)], fill=rgb(0x2C2440))
        for i in range(6): a, b = (i / 6) ** 2, ((i + .5) / 6) ** 2; d.polygon([(w * .5 - 2 - 8 * a, y + (h - y) * a), (w * .5 + 2 + 8 * a, y + (h - y) * a), (w * .5 + 2 + 8 * b, y + (h - y) * b), (w * .5 - 2 - 8 * b, y + (h - y) * b)], fill=(255, 240, 180))
        palm(d, w * .10, y + 4, h * .5, 0x14062C); palm(d, w * .90, y + 4, h * .44, 0x14062C, -.2); racer(d, w * (.5 if tall else .84), h * (.80 if tall else .72), s * (.30 if tall else .24), 0xE8283C)
    elif kind == "bricks":
        rays(im, (w * .5, h * .8), 22, 0x2C7CE8, .30); d = ImageDraw.Draw(im); wall(d, w, h, 0, 6 if tall else 4, 6 if tall else 13, 4); x, y, r = w * .62, h * (.68 if tall else .70), s * .13
        for i in range(9): k = 1 - i / 10; d.ellipse([x - r * k - i * s * .075, y - r * k + i * s * .06, x + r * k - i * s * .075, y + r * k + i * s * .06], fill=tuple(int(v * (1 - i / 9) + 20) for v in (120, 220, 255)))
        d.ellipse([x - r, y - r, x + r, y + r], fill=(250, 252, 255)); d.ellipse([x - r * .6, y - r * .7, x, y - r * .2], fill=(255, 255, 255))
    elif kind == "jewels":
        rays(im, (w * .5, h * .3), 26, 0x6CE8D8, .25); d = ImageDraw.Draw(im); r = np.random.default_rng(5); pal = [0xFF4878, 0x48D0FF, 0xFFD048, 0x70F088, 0xC070FF, 0xFF8A3A]
        for i in range(46 if tall else 30): k = (i / 46) if tall else r.random(); gem(d, r.random() * w, (r.random() ** .8 if not tall else k) * h, s * r.uniform(.05, .13) * (1 + .5 * k), pal[i % 6], [4, 6, 8, 8][i % 4])
    elif kind == "roofs":
        d.ellipse([w * .66, h * .06, w * .66 + s * .42, h * .06 + s * .42], fill=rgb(0xFFF2D0)); roofs(d, w, h, h * .78, 0x2A2060, 3); roofs(d, w, h, h * 1.0, 0x140E34, 8, 0xFFC860); runner(d, w * (.42 if tall else .16), h * (.52 if tall else .62), s * (.42 if tall else .50), 0x08061A)
    elif kind == "keep":
        rays(im, (w * .5, h * .9), 18, 0xFFC050, .25); d = ImageDraw.Draw(im); castle(d, w * (.5 if tall else .86), h * (.62 if tall else .98), s * (.42 if tall else .42), 0x14060A); serpent(d, w * (.46 if tall else .14), h * (.84 if tall else .72), s * (.42 if tall else .46), 0x8C1A1A, 0xFFB040)
        r = np.random.default_rng(4); [d.ellipse([x, y, x + z, y + z], fill=rgb(0xFFD070)) for x, y, z in zip(r.random(90) * w, r.random(90) * h, r.random(90) ** 3 * s / 40 + 1)]
    else:
        rays(im, (w * .55, -h * .3), 16, 0xB8F8FF, .20, .1); d = ImageDraw.Draw(im); r = np.random.default_rng(7)
        for i in range(60): x, y, z = r.random() * w, r.random() * h, r.random() ** 3 * s * .035 + 2; d.ellipse([x - z, y - z, x + z, y + z], outline=(200, 245, 255), width=max(1, int(z / 5)))
        x, y, q = w * (.5 if tall else .13), h * (.52 if tall else .52), s * (.26 if tall else .30); d.rounded_rectangle([x - q * .9, y - q * .1, x + q * .9, y + q * 1.3], q * .4, fill=rgb(0xD8902C)); d.ellipse([x - q, y - q * 1.2, x + q, y + q * .7], fill=rgb(0xE8A840)); d.ellipse([x - q * .62, y - q * .82, x + q * .62, y + q * .36], fill=rgb(0x103050)); d.ellipse([x - q * .45, y - q * .68, x + q * .1, y - q * .2], fill=rgb(0x6CD0E8)); [d.ellipse([x + q * .93 * math.cos(a) - q * .06, y - q * .24 + q * .86 * math.sin(a) - q * .06, x + q * .93 * math.cos(a) + q * .06, y - q * .24 + q * .86 * math.sin(a) + q * .06], fill=rgb(0x7A4A14)) for a in np.linspace(0, 6.283, 9)[:-1]]
        for i in range(14): X = i * w / 13; d.line([(X + 14 * math.sin(j), h - j * h * .03) for j in range(int(4 + 5 * r.random()))], fill=rgb(0x0A2A3A), width=max(3, int(s * .03)), joint="curve")
    return im
for k, (name, face, slant, ground, letters) in THEMES.items():
    im = scene(k, 1536, 420); title(im, name, (768, 214), 235 if len(name) < 10 else 200, face, *letters, slant=slant, wide=1010 if len(name) > 9 else 900); im = im.filter(ImageFilter.GaussianBlur(.6)); im.save(out / f"sign-{k}.png")
    im = scene(k, 760, 1600, tall=True); q = Image.new("RGB", (1400, 300)); L = Image.new("RGB", (1500, 420), (0, 0, 0)); title(im, name.replace(" ", "\n").split("\n")[0], (380, 150), 170, face, *letters, slant=slant, wide=520); title(im, name.split(" ")[1], (380, 320), 170, face, *letters, slant=slant, wide=420); im.save(out / f"side-{k}.png")
    # The frame around the screen: dark, with its colours at the edges, and how to play in small letters.
    b = Image.eval(scene(k, 1024, 900), lambda v: int(v * .55)); d = ImageDraw.Draw(b); d.rounded_rectangle([92, 70, 932, 800], 40, fill=(6, 6, 8)); d.rounded_rectangle([84, 62, 940, 808], 46, outline=rgb(letters[1]), width=5); f = font("Fira Sans Medium", 21); [d.text((110 + 290 * i, 842), s, font=f, fill=(225, 225, 230)) for i, s in enumerate(("1 OR 2 PLAYERS", "INSERT COIN, PRESS START", "EXTRA LIFE AT 20000"))]; b.save(out / f"frame-{k}.png")
    c = Image.eval(scene(k, 1024, 420), lambda v: int(v * .60)); c.save(out / f"board-{k}.png")
# ---- Pinball: glass behind which lamps shine, and the field ----
for i, (k, n) in enumerate((("keep", "DRAGON'S HOARD"), ("deep", "TREASURE TIDE"), ("comet", "ORBIT KINGS"))):
    im = scene(k, 1000, 1000, tall=True); L = THEMES[k][4]; a, b = n.split(" "); title(im, a, (500, 150), 190, THEMES[k][1], *L, wide=760); title(im, b, (500, 340), 200, THEMES[k][1], *L, wide=620); d = ImageDraw.Draw(im); d.rectangle([0, 880, 1000, 1000], fill=(8, 6, 10)); f = font("DejaVu Sans Mono", 74); [d.text((40 + 500 * (j % 2), 893), s, font=f, fill=(255, 120, 20)) for j, s in enumerate((f"{1284650 + i * 77310:>9,}".replace(",", ""), "   00"))]; im.save(out / f"glass-{i}.png")
    p = scene(k, 640, 1300, tall=True); p = Image.eval(p, lambda v: int(v * .8)); d = ImageDraw.Draw(p); r = np.random.default_rng(i)
    for x, y in ((320, 260), (200, 380), (440, 390)): [d.ellipse([x - z, y - z, x + z, y + z], fill=rgb(c)) for z, c in ((62, 0xFFFFFF), (52, 0xE02840), (34, 0xFFF0C0), (16, 0xE02840))]
    for x in range(60, 620, 56): [d.ellipse([x - 12, y - 12, x + 12, y + 12], fill=rgb([0xFFE060, 0xFF6040, 0x60E0FF][j % 3])) for j, y in enumerate((560 + 60 * math.sin(x / 90), 700, 860))]
    d.polygon([(150, 1120), (290, 1180), (282, 1200), (145, 1150)], fill=rgb(0xFFF0D0)); d.polygon([(490, 1120), (350, 1180), (358, 1200), (495, 1150)], fill=rgb(0xFFF0D0)); p.save(out / f"field-{i}.png")
# ---- Posters ----
for i, k in enumerate(("coast", "keep", "roofs")): im = scene(k, 700, 1000, tall=True); title(im, THEMES[k][0].split(" ")[0], (350, 110), 150, THEMES[k][1], *THEMES[k][4], wide=540); d = ImageDraw.Draw(im); d.rectangle([0, 930, 700, 1000], fill=(240, 236, 224)); d.text((350, 965), "NOW PLAYING HERE", font=font("Archivo Black", 40), fill=(30, 20, 40), anchor="mm"); im.save(out / f"poster-{i}.png")
# ---- The carpet: a loop of two metres, dense, as under black light ----
S = 2048; im = Image.new("RGB", (S, S), rgb(0x0B0A26)); r = np.random.default_rng(11); pal = [0xFF2E9A, 0x19C8F0, 0xFFC21E, 0x8A3CFF, 0x35E07A, 0xFF6A1E]
def nine(draw):
    for dx in (-S, 0, S):
        for dy in (-S, 0, S): draw(dx, dy)
d = ImageDraw.Draw(im)
for i in range(1500): x, y, z, c = r.random() * S, r.random() * S, r.uniform(1, 3.4), rgb(pal[r.integers(6)]); nine(lambda a, b: d.ellipse([x + a - z, y + b - z, x + a + z, y + b + z], fill=tuple(int(v * .8) for v in c)))
spots = []
for i in range(4000):
    x, y, z = r.random() * S, r.random() * S, r.uniform(60, 165)
    if all(math.hypot(min(abs(x - u), S - abs(x - u)), min(abs(y - v), S - abs(y - v))) > (z + q) * .96 for u, v, q in spots): spots.append((x, y, z))
for i, (x, y, z) in enumerate(spots):
    c, c2, a, kind = rgb(pal[r.integers(6)]), rgb(pal[r.integers(6)]), r.random() * 6.28, i % 7; w = max(6, int(z * .13))
    def one(dx, dy):
        X, Y = x + dx, y + dy; R = lambda pts: [(X + z * (u * math.cos(a) - v * math.sin(a)), Y + z * (u * math.sin(a) + v * math.cos(a))) for u, v in pts]
        if kind == 0: d.ellipse([X - z * .5, Y - z * .5, X + z * .5, Y + z * .5], fill=c); d.line(R([(.95 * math.cos(t), .28 * math.sin(t)) for t in np.linspace(.35, 5.93, 40)]), fill=c2, width=w, joint="curve")
        elif kind == 1: d.line(R([(u, .26 * math.sin(u * 9)) for u in np.linspace(-.85, .85, 40)]), fill=c, width=w + 3, joint="curve")
        elif kind == 2: d.polygon(R([(-.2, -.9), (.42, -.9), (.10, -.18), (.52, -.18), (-.38, .95), (-.06, .06), (-.46, .06)]), fill=c)
        elif kind == 3: d.polygon(R([((.85 if j % 2 == 0 else .36) * math.sin(j * math.pi / 5), -(.85 if j % 2 == 0 else .36) * math.cos(j * math.pi / 5)) for j in range(10)]), fill=c)
        elif kind == 4: d.line(R([(u * .075 * math.cos(u), u * .075 * math.sin(u)) for u in np.linspace(.4, 11.4, 90)]), fill=c, width=w, joint="curve")
        elif kind == 5: q = R([(math.cos(t) * .72, math.sin(t) * .72) for t in (0, 2.09, 4.19)]); d.line(q + q[:2], fill=c, width=w + 2, joint="curve"); d.ellipse([X - z * .14, Y - z * .14, X + z * .14, Y + z * .14], fill=c2)
        else: [d.line(R([(-.7, v), (.7, v - .25)]), fill=q, width=w) for v, q in ((-.4, c), (.0, c2), (.4, c))]
    nine(one)
a = np.asarray(im, float); a *= (.74 + .52 * np.random.default_rng(2).random((S, S)))[..., None]; Image.fromarray(a.clip(0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(.8)).save(out / "carpet.png")
