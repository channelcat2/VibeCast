"""The cabin of Fireside: a room of logs and stone, built from numbers, and the light in it, one group of lights at a time.
python cabin.py <work> [width] [samples] [group ...]"""
import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.spatial import Voronoi

from kit import *

work = Path(sys.argv[1]); work.mkdir(parents=True, exist_ok=True)
wide = int(sys.argv[2]) if len(sys.argv) > 2 else 960
samples = int(sys.argv[3]) if len(sys.argv) > 3 else 32
only = sys.argv[4:]
R = np.random.default_rng(5)
begin()

# ---- Pictures that lie on things ----
def rug():
    S = 1600; y, x = np.mgrid[-1:1:S * 1j, -1:1:S * 1j]; r = np.hypot(x, y); a = np.arctan2(y, x)
    ring = r * 26; n = np.floor(ring); f = ring - n
    dye = [0xE6D6B4, 0xA8322A, 0xE0CB9E, 0x35584E, 0xE6D6B4, 0x8E2A24, 0xD8B878, 0x2E4A4A]
    band = (np.array([0, 0, 1, 1, 2, 3, 3, 4, 5, 5, 5, 2, 3, 3, 4, 5, 5, 6, 7, 7, 5, 5, 4, 3, 3, 3, 5])[np.clip(n, 0, 26).astype(int)]).astype(int)
    c = np.array([[v >> 16 & 255, v >> 8 & 255, v & 255] for v in dye], float)[band]
    many = np.maximum(6, np.round(n * 7)) ; twist = np.sin(a * many + f * 5 + n * 2.1)
    high = np.sqrt(np.clip(1 - (2 * f - 1) ** 2, 0, 1)) * (0.75 + 0.25 * twist)
    rr = np.random.default_rng(2).random((S, S)); fleck = np.random.default_rng(3).random((28, 500))[np.clip(n, 0, 27).astype(int), ((a + math.pi) / 6.284 * np.clip(many, 1, 499)).astype(int) % 500]
    c = c * (0.62 + 0.45 * high + 0.16 * (rr - .5) + 0.20 * (fleck - .5))[..., None]
    Image.fromarray(c.clip(0, 255).astype(np.uint8)).save(work / "rug.png"); Image.fromarray((high * 255).astype(np.uint8)).save(work / "rug-high.png")
def canvas():
    W, H = 900, 640; y, x = np.mgrid[0:1:H * 1j, 0:1:W * 1j]; r = np.random.default_rng(12)
    def n(s, seed): return np.asarray(Image.fromarray((np.random.default_rng(seed).random((s, int(s * 1.5))) * 255).astype(np.uint8)).resize((W, H), Image.BICUBIC)) / 255.
    k = lambda v: np.array([v >> 16 & 255, v >> 8 & 255, v & 255], float)
    c = k(0x4A5A8E) + (k(0xF4B27A) - k(0x4A5A8E)) * np.clip(y / .62, 0, 1)[..., None] ** 1.1; c += (n(7, 1) - .5)[..., None] * 34 * k(0xFFD0A0) / 255
    d = np.hypot((x - .66) * 1.4, y - .40); c += np.exp(-d * 9)[..., None] * k(0xFFE8B0) * .6; c = np.where((d < .045)[..., None], k(0xFFF2CC), c)
    for i, (h, col) in enumerate(((.36, 0x7C6C9C), (.48, 0x4C5684), (.62, 0x2C4656), (.76, 0x1C3034))):
        edge = h + .26 * (np.interp(x[0], np.linspace(0, 1, 9 + 4 * i), np.random.default_rng(20 + i).random(9 + 4 * i)) - .6) + .03 * (np.interp(x[0], np.linspace(0, 1, 70), np.random.default_rng(40 + i).random(70)) - .5)
        m = y > edge[None]; c = np.where(m[..., None], k(col) * (.80 + .4 * n(24, i + 9))[..., None] + (k(0xF4B27A) * .16 * np.exp(-(y - edge) * 9)[..., None]), c)
    c += (np.random.default_rng(1).random((H, W, 1)) - .5) * 16; Image.fromarray(c.clip(0, 255).astype(np.uint8)).filter(ImageFilter.ModeFilter(7)).save(work / "canvas.png")
def plaid():
    S = 512; y, x = np.mgrid[0:S, 0:S] / S; bands = lambda u: (np.abs((u * 2) % 1 - .5) < .17) * .5 + (np.abs((u * 2 + .5) % 1 - .5) < .035) * 1.0
    a, b = bands(x), bands(y); red, dark, cream = np.array([150, 38, 30.]), np.array([52, 22, 24.]), np.array([228, 200, 152.])
    c = red[None, None] * np.ones((S, S, 1)); w = lambda v: np.clip(v, 0, 1)[..., None]
    for v in (a, b): c = c + (dark - c) * w((v > .3) * .45) ; c = c + (cream - c) * w((v > .8) * .5)
    c *= (0.90 + .12 * np.sin((x + y) * S * .8))[..., None]; Image.fromarray(c.clip(0, 255).astype(np.uint8)).save(work / "plaid.png")
def knit():
    S = 512; y, x = np.mgrid[0:S, 0:S] / S; u, v = x * 24, y * 30; z = np.abs(np.sin(u * math.pi)) * (.6 + .4 * np.sin(v * 2 * math.pi + np.abs((u % 1) - .5) * 5)); Image.fromarray((z * 255).astype(np.uint8)).save(work / "knit.png")
rug(); canvas(); plaid(); knit()

# ---- What things are made of ----
pine = [mat(f"pine{i}", c, .55, veins=v, grain=2.2, stretch=(.55, 7, 7), bump=.25) for i, (c, v) in enumerate(((0x7A4A28, 0xB57C48), (0x6C3F22, 0xA66E3E), (0x845230, 0xBE8850), (0x643A20, 0x9C6638)))]
boards = [mat(f"board{i}", c, .34, veins=v, grain=2.6, stretch=(9, .6, 9), bump=.12, coat=.25) for i, (c, v) in enumerate(((0x53301A, 0x8A5A34), (0x482A17, 0x7A4C2A), (0x5E3820, 0x976640), (0x422614, 0x6E4426), (0x57341D, 0x845632)))]
beam = mat("beam", 0x3E2414, .6, veins=0x6E4526, grain=2.5, stretch=(.5, 8, 8), bump=.35)
oak = mat("oak", 0x5A3319, .38, veins=0x8E5A30, grain=3, stretch=(.6, 8, 8), bump=.12, coat=.3)
oakup = mat("oakup", 0x4E2C16, .42, veins=0x7E4E2A, grain=3, stretch=(8, 8, .6), bump=.12, coat=.2)
paint = mat("paint", 0xD8C8A8, .5, veins=0xC4B08C, grain=3, stretch=(3, 3, 3), bump=.15)
stones = [mat(f"stone{i}", c, .82, veins=v, grain=7, stretch=(1, 1, 1.6), bump=1.0) for i, (c, v) in enumerate(((0x7E7468, 0xA39888), (0x6A625A, 0x8E8478), (0x8C7A66, 0xB09A80), (0x5C5650, 0x7C746C), (0x94826C, 0x74685C), (0x786050, 0xA08468)))]
mortar = mat("mortar", 0x4A443C, .95, bump=1, grain=60)
soot = mat("soot", 0x241A16, .95, veins=0x4A3026, grain=5, bump=.6)
brick = [mat(f"brick{i}", c, .9, veins=0x241814, grain=7, bump=.9) for i, c in enumerate((0x5E3224, 0x4E2A20, 0x6A3A28))]
iron = mat("iron", 0x17161A, .42, .8, bump=.2)
brass = mat("brass", 0xB08A48, .28, 1.0)
bark = mat("bark", 0x2E1C12, .95, veins=0x5E3E28, grain=9, stretch=(1, 4, 4), bump=1)
barkup = mat("barkup", 0x3A2618, .95, veins=0x74543A, grain=9, stretch=(3, 3, 1), bump=1)
cut = mat("cut", 0xC49860, .7, veins=0xDDB882, grain=6, bump=.3)
char = mat("char", 0x120C0A, .95, veins=0x33231B, grain=10, stretch=(1, 3, 3), bump=1)
wax = mat("wax", 0xF2E4C6, .5)
linen = mat("linen", 0xE4D6BA, .95, sheen=.4, bump=.5, grain=260)
cloth = {c: mat(f"cloth{c:x}", c, .95, sheen=.5, bump=.6, grain=300) for c in (0x3E655C, 0xC79A4E, 0x9C362C, 0x2F4A60, 0xDCCBA8)}
leather = mat("leather", 0x5E2F1A, .42, veins=0x7C4326, grain=5, bump=.25, coat=.15)
clay = mat("clay", 0xA8603C, .8, bump=.3)
leaf = mat("leaf", 0x2E5A2C, .5, veins=0x4E7E3C, grain=20)
fir = [mat(f"fir{i}", c, .6) for i, c in enumerate((0x1E3E22, 0x2C5430, 0x16301C))]
glass = mat("glass", 0xFFFFFF, .02, through=1)
pages = mat("pages", 0xE8DCC0, .9)
china = mat("china", 0xEFE6D4, .25, coat=.5)
ember = mat("ember", 0x1A0E0A, .95, glow=0xFF6A1C, bright=0, group="none")
GROUPS.pop("none")

W, D, H = 3.15, 4.2, 2.86  # Half the width, the depth and the height of the room.
WX, WZ, WW, WH = 1.42, 1.56, 0.80, 0.60  # The window: its middle, and half its size.
CX, CW, CD = -1.12, 0.96, 0.44  # The chimney: its middle, half its width, and how far it stands out.

# ---- Walls of logs, floor, ceiling ----
def logs(x0, x1, y, at=None, gaps=()):
    each, k = 0.205, 0
    z = 0.06
    while z < H + .1:
        spans = [(x0, x1)]
        for a, b, lo, hi in gaps:
            if lo - .06 < z < hi + .06: spans = [s for u, v in spans for s in ((u, min(v, a)), (max(u, b), v)) if s[1] - s[0] > .02]
        for u, v in spans:
            n, m = 40, 14; X = np.linspace(u, v, n); A = np.linspace(-.35, math.pi + .35, m); r = np.random.default_rng(int(k * 97 + u * 10 + 500)); wob = np.interp(X, np.linspace(x0, x1, 9), np.random.default_rng(k).random(9) - .5) * .014; V = []
            for i, x in enumerate(X):
                for a in A: q = each * .53 * (1 + wob[i] * 2); V.append((x, y - q * math.sin(a) * .72, z + wob[i] - q * math.cos(a)))
            F = [(i * m + j, i * m + j + 1, (i + 1) * m + j + 1, (i + 1) * m + j) for i in range(n - 1) for j in range(m - 1)]
            put(V, F, pine[(k * 7 + 1) % 4], smooth=True, at=at)
        z += each; k += 1
logs(-W, W, 0.05, gaps=((CX - CW + .1, CX + CW - .1, 0, 9), (WX - WW - .02, WX + WW + .02, WZ - WH - .02, WZ + WH + .02)))
put([(-W, .02, 0), (WX - WW, .02, 0), (WX - WW, .02, H + .1), (-W, .02, H + .1)], [(0, 1, 2, 3)], mortar); put([(WX + WW, .02, 0), (W, .02, 0), (W, .02, H + .1), (WX + WW, .02, H + .1)], [(0, 1, 2, 3)], mortar)
put([(WX - WW, .02, 0), (WX + WW, .02, 0), (WX + WW, .02, WZ - WH), (WX - WW, .02, WZ - WH)], [(0, 1, 2, 3)], mortar); put([(WX - WW, .02, WZ + WH), (WX + WW, .02, WZ + WH), (WX + WW, .02, H + .1), (WX - WW, .02, H + .1)], [(0, 1, 2, 3)], mortar)
for s in (-1, 1):
    logs(-D - 1.4, 0, 0, at=Matrix.Translation((s * W, 0, 0)) @ Matrix.Rotation(-s * math.pi / 2, 4, "Z") @ Matrix.Scale(1, 4) if s > 0 else Matrix.Translation((s * W, -D - 1.4, 0)) @ Matrix.Rotation(math.pi / 2, 4, "Z"))
box((-W - .3, -D - 1.6, -.2), (W + .3, .3, -.03), mortar)
x, i = -W, 0
while x < W:
    w = R.uniform(.13, .19); y = .1 - R.uniform(0, 1.6)
    ends = [.1] + list(np.arange(y, -D - 1.5, -R.uniform(1.6, 2.4))) + [-D - 1.5]
    for a, b in zip(ends, ends[1:]):
        o = box((x + .0018, b + .0015, -.03), (x + w - .0018, a - .0015, R.uniform(-.0008, .0008)), boards[R.integers(5)], bevel=.0022); i += 1
    x += w
box((-W, -D - 1.5, H + .02), (W, .1, H + .1), pine[3])
for y in (-.62, -2.1): box((-W, y - .10, H - .20), (W, y + .10, H + .05), beam, bevel=.018)

# ---- The chimney of field stones ----
def arch(x, z, grow=0.0):
    """Inside the mouth of the fireplace: negative."""
    a, h, top = .50 + grow, .56, .20 + grow
    if z < h: return abs(x) - a
    return (math.hypot(x / a, (z - h) / top) - 1) * top
def face(x0, x1, z0, z1, each, at, hole=False, seed=1, skip=None):
    r = np.random.default_rng(seed); P = []
    for _ in range(9000):
        p = (r.uniform(x0 - .1, x1 + .1), r.uniform(z0 - .1, z1 + .1)); far = each * r.uniform(.72, 1.25)
        if all((p[0] - q[0]) ** 2 + ((p[1] - q[1]) * 1.25) ** 2 > ((far + q[2]) * .5) ** 2 for q in P): P.append((*p, far))
    P = np.array(P)[:, :2]; v = Voronoi(P)
    for i, reg in enumerate(v.point_region):
        g = v.regions[reg]
        if -1 in g or len(g) < 3: continue
        q = v.vertices[g]; c = q.mean(0)
        q = np.clip(q, (x0, z0), (x1, z1)); 
        if np.ptp(q[:, 0]) < .025 or np.ptp(q[:, 1]) < .025: continue
        c = q.mean(0)
        if hole:
            # Stones at the mouth end at the ring around it.
            for _ in range(14):
                for j in range(len(q)):
                    if arch(q[j, 0], q[j, 1], .125) < 0: q[j] += (c - q[j]) * .12
            if arch(*c, .135) < 0: continue
        q = q + (c - q) * .0; l = np.linalg.norm(q - c, axis=1, keepdims=True); q = c + (q - c) * np.clip(1 - .0085 / np.maximum(l, .01), .2, 1)
        # Rounder than cut: each corner is taken off twice.
        for _ in range(2): n_ = np.roll(q, -1, 0); q = np.stack([q * .78 + n_ * .22, q * .22 + n_ * .78], 1).reshape(-1, 2)
        deep, n = r.uniform(.022, .058), len(q); lay = []
        for k, (s, d) in enumerate(((1, 0), (1, .5), (.95, .78), (.84, .95), (.55, 1.0), (.2, 1.0))):
            e = c + (q - c) * s; bumps = np.array([math.sin(u * 31 + i) * math.cos(w * 27 + i * 2) for u, w in e]) * .006
            lay += [(e[j, 0], -(deep * d + (bumps[j] if k > 1 else 0)), e[j, 1]) for j in range(n)]
        f = [(k * n + j, k * n + (j + 1) % n, (k + 1) * n + (j + 1) % n, (k + 1) * n + j) for k in range(5) for j in range(n)] + [tuple(5 * n + j for j in range(n))]
        o = put(lay, f, stones[r.integers(6)], smooth=True, at=at)
M = Matrix.Translation((CX, -CD, 0))
face(-CW, CW, .075, H, .185, M, True, 3)
for s in (-1, 1): face(0, CD, .075, H, .17, Matrix.Translation((CX + s * CW, 0 if s > 0 else -CD, 0)) @ Matrix.Rotation(math.pi / 2 if s > 0 else -math.pi / 2, 4, "Z") @ Matrix.Translation((-CD if s > 0 else -CD, 0, 0)) if s > 0 else Matrix.Translation((CX - CW, 0, 0)) @ Matrix.Rotation(-math.pi / 2, 4, "Z"), seed=8 + s)
# The mortar behind them, with the mouth cut out.
seg = 40; rim = [(-.60, 0.0)] + [(-.60, .56)] + [(-.60 * math.cos(a), .56 + .30 * math.sin(a)) for a in np.linspace(0, math.pi, seg)] + [(.60, .56), (.60, 0.0)]
out = [(-CW, 0), (-CW, .56)] + [(-CW + 2 * CW * k / (seg - 1), H) for k in range(seg)] + [(CW, .56), (CW, 0)]
put([(x, 0, z) for x, z in rim] + [(x, 0, z) for x, z in out], [(i, i + 1, i + 1 + len(rim), i + len(rim)) for i in range(len(rim) - 1)], mortar, at=M)
for s in (-1, 1): put([(CX + s * CW, -CD, 0), (CX + s * CW, .1, 0), (CX + s * CW, .1, H), (CX + s * CW, -CD, H)], [(0, 1, 2, 3)], mortar)
# A ring of cut stones around it.
for k in range(15):
    a0, a1 = [math.pi * (k + e) / 15 for e in (.035, .965)]; w = R.uniform(-.012, .012); v = []
    for y in (-.052 - abs(w), .30):
        for a, g in ((a0, 0), (a1, 0), (a1, 1), (a0, 1)): v.append(((.50 + .125 * g + (w if g else 0)) * -math.cos(a), y, .56 + (.20 + .125 * g + (w if g else 0)) * math.sin(a) * 1.0))
    put(v, [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], stones[[0, 2, 4, 5][k % 4]], at=M, bevel=.011)
for s in (-1, 1):
    z = .075
    while z < .555: h = min(R.uniform(.13, .19), .558 - z); box((CX + s * .5625 - .0625, -CD - .052, z + .004), (CX + s * .5625 + .0625, -CD + .3, z + h - .004), stones[R.integers(6)], bevel=.011); z += h
# Inside, bricks blackened by smoke.
def bricks(a, b, zlo, zhi, at):
    z, row = zlo, 0
    while z < zhi:
        x = a - (.11 if row % 2 else 0)
        while x < b: box((max(x, a) + .004, -.02, z + .004), (min(x + .21, b) - .004, .03, z + .061), brick[R.integers(3)], at=at, bevel=.005); x += .21
        z += .066; row += 1
box((CX - .62, -.02, 0), (CX + .62, .04, 1.2), soot); bricks(-.52, .52, .07, 1.05, Matrix.Translation((CX, -.03, 0)))
for s in (-1, 1): box((CX + s * .56 - .04, -CD + .01, 0), (CX + s * .56 + .04, 0, 1.2), soot); bricks(0, .40, .07, 1.05, Matrix.Translation((CX + s * .515, -.42 if s < 0 else -.02, 0)) @ Matrix.Rotation(s * -math.pi / 2, 4, "Z") if s > 0 else Matrix.Translation((CX - .515, -.42, 0)) @ Matrix.Rotation(math.pi / 2, 4, "Z"))
box((CX - .6, -CD + .05, 1.0), (CX + .6, 0, 1.1), soot)
# The hearth, and the mantel with what carries it.
box((CX - 1.10, -CD - .46, -.01), (CX + 1.10, .02, .075), stones[3], bevel=.016)
for k in range(5): box((CX - 1.12 + .448 * k + .004, -CD - .48, .052), (CX - 1.12 + .448 * (k + 1) - .004, -CD + .02, .084), stones[[1, 3, 0, 3, 1][k]], bevel=.009)
MZ = 1.235
box((CX - 1.10, -CD - .235, MZ), (CX + 1.10, .02, MZ + .105), beam, bevel=.014)
for s in (-1, 1): slab([(0, 0), (.10, .04), (.17, .16), (0, .16)], -.055, .055, beam, at=Matrix.Translation((CX + s * .84, -CD - .02, MZ - .16)) @ Matrix.Scale(-1, 4, (0, 1, 0)), bevel=.008, uv=False)

# ---- The fire: logs just where fire.c has them ----
FX, FY, FZ = CX - .36, -CD + .075, .155
def sim(x, y, z): return Vector((FX + x * .005, FY + y * .005, FZ + z * .005))
def log(a, b, r, m, ends=cut, rough=.10, seed=0):
    a, b = Vector(a), Vector(b); n, k = 26, 30; ax = (b - a); L = ax.length; q = ax.to_track_quat("Z", "Y").to_matrix().to_4x4(); g = np.random.default_rng(seed); ph = g.random(6) * 6.28
    V = []
    for i in range(k):
        for j in range(n): t = 2 * math.pi * j / n; s = r * (1 + rough * (.5 * math.sin(3 * t + ph[0] + i * .09) + .35 * math.sin(7 * t + ph[1] - i * .16) + .30 * math.sin(i * .7 + ph[2] + t)) ); V.append((s * math.cos(t), s * math.sin(t), L * i / (k - 1)))
    at = Matrix.Translation(a) @ q
    put(V, [(i * n + j, i * n + (j + 1) % n, (i + 1) * n + (j + 1) % n, (i + 1) * n + j) for i in range(k - 1) for j in range(n)], m, smooth=True, at=at)
    put(V[:n], [tuple(range(n - 1, -1, -1))], ends, at=at); put(V[-n:], [tuple(range(n))], ends, at=at)
for i, (a, b, r) in enumerate((((12, 21, 12), (128, 17, 10), 8), ((16, 42, 11), (130, 45, 12), 9), ((24, 42, 27), (118, 22, 31), 7.5))): log(sim(*a), sim(*b), r * .005, char, char, seed=i)
for x in np.linspace(-.30, .30, 7): tube([(CX + x, FY - .03, .150), (CX + x, FY + .28, .150)], .008, iron)
for s in (-1, 1):
    tube([(CX + s * .33, FY - .05, .150), (CX + s * .33, FY + .30, .150)], .011, iron); [tube([(CX + s * .33, y, .150), (CX + s * .35, y, .08)], .011, iron) for y in (FY - .03, FY + .28)]
    tube([(CX + s * .37, FY - .10, .08), (CX + s * .37, FY - .10, .40)], .012, iron); ball((CX + s * .37, FY - .10, .425), .028, brass); tube([(CX + s * .37, FY - .10, .16), (CX + s * .37, FY + .2, .16)], .010, iron)
for _ in range(150): x, y = R.normal(0, .16), R.uniform(-.02, .28); ball((CX + np.clip(x, -.33, .33), FY + y, .095 + R.uniform(0, .035)), R.uniform(.012, .028), char, (1, .8, .7), tuple(R.random(3) * 3), 1)
for x, w in ((-.2, 13), (0, 19), (.2, 13)): lamp("fire", "POINT", (CX + x, FY + .06, .42 + .10 * (x == 0)), (1.0, .60, .30), w * 1.25, .11)
lamp("fire", "AREA", (CX, -CD - .12, .50), (1.0, .52, .20), 26, .85, to=(CX + .35, -3, .45), high=.5)
lamp("fire", "AREA", (CX, FY + .12, .125), (1.0, .36, .08), 3.0, .55, to=(CX, FY + .12, 1), high=.2)

# ---- On the mantel ----
top = MZ + .105; spots = {}
for k, (x, h, r) in enumerate(((-.92, .20, .032), (-.80, .13, .030), (.78, .155, .030), (.92, .235, .032))):
    lathe([(r * 1.7, top + .0), (r * 1.75, top + .008), (r * 1.2, top + .012)], brass, Matrix.Translation((CX + x, -CD - .11, 0))); lathe([(r, top + .012), (r, top + h - .006), (r * .92, top + h), (r * .55, top + h - .006)], wax, Matrix.Translation((CX + x, -CD - .11, 0)))
    tube([(CX + x, -CD - .11, top + h - .006), (CX + x, -CD - .11, top + h + .010)], .0016, iron); spots[f"candle{k}"] = (CX + x, -CD - .11, top + h + .008); lamp("lamps", "POINT", (CX + x, -CD - .11, top + h + .035), (1.0, .62, .30), .55, .012)
# A clock, a small fir in a pot, and old books.
at = Matrix.Translation((CX + .30, -CD - .09, top)); slab([(-.045, 0), (.045, 0), (.045, .02), (.035, .02), (.035, .20), (.0, .235), (-.035, .20), (-.035, .02), (-.045, .02)], -.085, .085, oak, at=at, bevel=.004, uv=False)
lathe([(.062, 0), (.062, .008), (.055, .010), (.054, .004)], brass, at @ Matrix.Translation((0, -.035, .125)) @ Matrix.Rotation(math.pi / 2, 4, "X")); lathe([(.054, 0), (.054, .005)], china, at @ Matrix.Translation((0, -.036, .125)) @ Matrix.Rotation(math.pi / 2, 4, "X"))
for a, l in ((-1.05, .030), (.55, .044)): tube([(CX + .30, -CD - .134, top + .125), (CX + .30 + l * math.sin(a), -CD - .134, top + .125 + l * math.cos(a))], .0018, iron)
def fir_tree(at, high, many=900, r=.32):
    V, F, k = [], [[], [], []], 0
    for i in range(many):
        t = R.random() ** .75; z = high * (.12 + .88 * t); a = R.random() * 6.283; tier = .75 + .25 * math.cos(t * 6 * 6.283); far = high * r * (1 - t) * tier; b = np.array([math.cos(a), math.sin(a), -.35 + R.uniform(-.1, .15)])
        for j in range(5):
            s = R.uniform(.45, 1.0) * far; c = b * s + (0, 0, z); d = R.normal(size=3); d /= np.linalg.norm(d); l = high * .055; e = d * l * .10; V += [c - e, c + e, c + b * l * .6 + d * l]; F[i % 3].append((k, k + 1, k + 2)); k += 3
    for q in range(3): put(V, F[q], fir[q], at=at)
lathe([(.032, 0), (.045, .06), (.047, .06), (.042, .058)], clay, Matrix.Translation((CX - .36, -CD - .09, top))); fir_tree(Matrix.Translation((CX - .36, -CD - .09, top + .035)), .26, 700)
for i, (c, h) in enumerate(((0x2F4A60, .16), (0x9C362C, .145), (0x3E655C, .165))): o = box((CX + .47 + i * .034, -CD - .15, top), (CX + .47 + i * .034 + .031, -CD - .035, top + h), cloth[c], bevel=.003)
# The painting above, in its frame.
pz, pw, ph = 1.93, .40, .285; y = -CD - .075
quad([(CX - pw, y, pz - ph), (CX + pw, y, pz - ph), (CX + pw, y, pz + ph), (CX - pw, y, pz + ph)], mat("canvas", picture=work / "canvas.png", rough=.6, bump=.4, grain=200))
gilt = mat("gilt", 0x9A7236, .38, .75, veins=0x5E4420, grain=14, bump=.3)
for a, b, turned in (((0, ph + .035), pw + .07, 0), ((0, -ph - .035), pw + .07, 0), ((pw + .035, 0), ph + .07, 1), ((-pw - .035, 0), ph + .07, 1)):
    s = [(-.035, 0), (.035, 0), (.035, .028), (.018, .040), (-.010, .026), (-.022, .032), (-.035, .020)]; at = Matrix.Translation((CX + a[0], y + .02, pz + a[1])) @ (Matrix.Rotation(math.pi / 2, 4, "Y") if turned else Matrix.Identity(4)) @ Matrix.Rotation(math.pi / 2, 4, "X"); slab(s, -b, b, gilt, at=at, bevel=.003, uv=False)
lamp('lamps', 'AREA', (CX, y - .30, pz + ph + .22), (1.0, .74, .46), 2.2, .5, to=(CX, y, pz - .05), high=.05)
# The garland below the mantel, of real needles, with small lights.
line = []; n = 260
for i in range(n + 1): x = -1.04 + 2.08 * i / n; f = (x + 1.04) / .693 % 1; line.append((CX + x, -CD - .245 - .012 * math.sin(i * .31), MZ + .045 - .115 * (1 - (2 * f - 1) ** 2)))
V, F, k = [], [[], [], []], 0
for i in range(15000):
    t = R.random() * (n - 1); p = np.array(line[int(t)]) + (np.array(line[int(t) + 1]) - line[int(t)]) * (t % 1); d = R.normal(size=3); d[0] *= .8; d /= np.linalg.norm(d); l = R.uniform(.030, .058); side = np.cross(d, R.normal(size=3)); side /= np.linalg.norm(side); s = p + d * .004
    V += [s - side * .0013, s + side * .0013, s + d * l + side * .0007, s + d * l - side * .0007]; F[i % 3].append((k, k + 1, k + 2, k + 3)); k += 4
for q in range(3): put(V, F[q], fir[q])
bulb = mat("bulb", 0xFFE0B0, .4, glow=(1.0, .80, .52), bright=26, group="bulbs")
berry = mat("berry", 0xA81C18, .25, coat=.6); cone = mat("cone", 0x5A3A22, .8, bump=.8, grain=40)
def shine(p, r=.0075): ball(p, r, bulb, (1, 1, 1.3), n=2); lamp("bulbs", "POINT", (p[0], p[1] - .012, p[2]), (1.0, .70, .38), .085, .012)
for i in range(4, n, 13): p = np.array(line[i]) + (0, -.030, R.uniform(-.018, .012)); shine(p)
for i in range(0, 31): c = np.array(line[int(R.integers(0, n))]) + (0, -.028, R.uniform(-.02, .02)); [ball(c + R.normal(0, .009, 3), .0072, berry, n=2) for _ in range(3)]
for x in (-1.04, -.347, .347, 1.04): [ball((CX + x + s * .028, -CD - .272, MZ + .02), .023, cone, (.8, .8, 1.35), n=2) for s in (-1, 1)]

# ---- The window ----
pane = mat("pane", 0, 1, glow=0xFFFFFF, bright=1, group="pane")
o = quad([(WX - 2, .9, WZ - 1.6), (WX + 2, .9, WZ - 1.6), (WX + 2, .9, WZ + 1.6), (WX - 2, .9, WZ + 1.6)], pane); o.visible_diffuse = o.visible_glossy = o.visible_transmission = o.visible_shadow = False
for s in (-1, 1): box((WX + s * (WW + .045) - .055, -.105, WZ - WH - .10), (WX + s * (WW + .045) + .055, .20, WZ + WH + .10), paint, bevel=.007)
box((WX - WW - .10, -.105, WZ + WH - .01), (WX + WW + .10, .20, WZ + WH + .10), paint, bevel=.007); box((WX - WW - .15, -.17, WZ - WH - .075), (WX + WW + .15, .20, WZ - WH - .0), paint, bevel=.010)
for s in (-1, 1):
    # Two wings with six panes each.
    a, b = (WX - WW, WX - .004) if s < 0 else (WX + .004, WX + WW)
    for u, v, z0, z1 in ((a, a + .045, 0, 1), (b - .045, b, 0, 1)): box((u, .0, WZ - WH), (v, .045, WZ + WH), paint, bevel=.006)
    for z0, z1 in ((WZ - WH, WZ - WH + .055), (WZ + WH - .05, WZ + WH)): box((a, .0, z0), (b, .045, z1), paint, bevel=.006)
    c = (a + b) / 2; box((c - .011, .006, WZ - WH), (c + .011, .038, WZ + WH), paint, bevel=.004)
    for z in (WZ - .19, WZ + .20): box((a, .006, z - .011), (b, .038, z + .011), paint, bevel=.004)
ball((WX + .035, -.012, WZ - .1), .014, brass); tube([(WX + .035, -.02, WZ - .1), (WX + .035, -.02, WZ - .165)], .006, brass)
lamp("day", "AREA", (WX, .30, WZ + .05), (1, 1, 1), 60, 2 * WW, to=(WX - .15, -3, WZ - 1.2), high=2 * WH)
# Curtains of plaid wool, gathered at the side.
tartan2 = mat('tartan2', picture=work / 'plaid.png', tile=(6, 4), rough=.95, sheen=.5, bump=.4, grain=300)
tartan = mat("tartan", picture=work / "plaid.png", tile=(1.15, 1), rough=.95, sheen=.5, bump=.4, grain=300)
for s in (-1, 1):
    n, m = 150, 60; V, T = [], []; z0, z1 = WZ - WH - .42, WZ + WH + .17
    for j in range(m):
        z = z0 + (z1 - z0) * j / (m - 1); q = (z - (WZ - .22)) ; pull = math.exp(-(q / .26) ** 2); half = .185 - .085 * pull + .015 * (q < 0) * min(1, -q * 3)
        for i in range(n): u = i / (n - 1) * 2 - 1; fold = math.sin(u * 23 + .8 * math.sin(z * 2.3) + s) * .036 * (1 - .35 * pull) + .013 * math.sin(u * 51 + z * 3); V.append((WX + s * (WW + .115 + .065 * pull - .0 + (.0)) - s * .02 + u * half, -.165 - fold - .02 * pull, z)); T.append((u * .48, (z - z0) * .95))
    f = [(j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i) for j in range(m - 1) for i in range(n - 1)]
    put(V, f, tartan, uv=[T[q] for g in f for q in g], smooth=True)
    tie = [(WX + s * (WW + .16) + .118 * math.cos(a), -.165 + .062 * math.sin(a), WZ - .22 + .035 * math.cos(a) * -s) for a in np.linspace(0, 6.283, 40)]; tube(tie, .013, linen, closed=True)
tube([(WX - WW - .34, -.165, WZ + WH + .19), (WX + WW + .34, -.165, WZ + WH + .19)], .013, iron); [ball((WX + s * (WW + .36), -.165, WZ + WH + .19), .026, iron) for s in (-1, 1)]
for s in (-1, 1):
    for q in np.linspace(-.16, .16, 7): lathe([(.019, -.004), (.022, 0), (.019, .004)], iron, Matrix.Translation((WX + s * (WW + .095) + q, -.165, WZ + WH + .19)) @ Matrix.Rotation(math.pi / 2, 4, "Y"))

# ---- The seat below it ----
SX0, SX1, SY, SZ = WX - 1.06, W - .02, -.58, .44
box((SX0, SY, .07), (SX1, .0, SZ - .035), oak, bevel=.006); box((SX0 - .025, SY - .03, SZ - .035), (SX1, .0, SZ), oak, bevel=.009); box((SX0 - .01, SY - .012, 0), (SX1, 0, .085), oak, bevel=.006)
for k in range(3):
    a = SX0 + .05 + k * (SX1 - SX0 - .05) / 3; b = a + (SX1 - SX0 - .05) / 3 - .05
    for lo, hi in (((a, .11), (b, .155)), ((a, .34), (b, .385)), ((a, .155), (a + .05, .34)), ((b - .05, .155), (b, .34))): box((lo[0], SY - .016, lo[1]), (hi[0], SY + .01, hi[1]), oak, bevel=.005)
    ball(((a + b) / 2, SY - .035, .362), .013, iron)
def soft(at, size, m, puff=.35, seed=0, n=5, uvs=None):
    """A pillow: a cube, made round, with creases."""
    bpy.ops.mesh.primitive_cube_add(size=2); o = bpy.context.object; me = o.data
    s = o.modifiers.new("s", "SUBSURF"); s.subdivision_type, s.levels, s.render_levels = "SIMPLE", n, n; bpy.ops.object.modifier_apply(modifier="s")
    v = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", v); v = v.reshape(-1, 3); r = np.random.default_rng(seed); ph = r.random(8) * 6.28
    x, y, z = v.T; e = np.maximum(np.abs(x), np.abs(y)); fat = (1 - e ** 5 * (1 - puff * .15)) ; corner = np.abs(x * y) ** 3
    x2, y2 = x * (1 - .10 * (1 - y * y)), y * (1 - .10 * (1 - x * x)); z2 = z * np.clip(fat, .06, 1) ** .55 + .07 * np.sin(x * 4 + ph[0]) * np.sin(y * 3.4 + ph[1]) * (1 - e ** 3) + .05 * corner * np.sin(ph[2])
    z2 += .035 * np.sin(np.arctan2(y, x) * 9 + ph[3]) * e ** 3 * np.sign(z)
    q = np.stack([x2 * size[0], y2 * size[1], z2 * size[2]], -1); me.vertices.foreach_set("co", q.astype(np.float32).ravel()); me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), bool)); me.materials.append(m); o.matrix_world = at; me.update(); return o
def cushion(lo, hi, m, r=.03, puffy=.0):
    o = box(lo, hi, m, bevel=r); o.modifiers["b"].segments = 6; return o
cushion((SX0 + .01, SY - .015, SZ), (SX1 - .01, -.02, SZ + .085), cloth[0x3E655C], .036)
for z in (SZ + .012, SZ + .074): tube([(SX0 + .02, SY - .016, z), (SX1 - .02, SY - .016, z)], .0045, cloth[0x3E655C])
SC = SZ + .085
soft(place(SX0 + .24, -.24, SC + .185, .16, 1.22, .06), (.215, .205, .075), cloth[0xC79A4E], seed=1)
soft(place(SX0 + .50, -.30, SC + .150, -.12, 1.12, -.05), (.180, .170, .070), tartan2, seed=2)
soft(place(SX1 - .30, -.20, SC + .185, -.2, 1.22, .05), (.210, .200, .078), cloth[0xDCCBA8], seed=3)
# Books that somebody left, and a cup.
bx, by = 1.98, -.40; z = SC
for i, (c, w, d, h, t) in enumerate(((0x2F4A60, .125, .088, .030, .10), (0x9C362C, .115, .080, .024, -.12), (0xC79A4E, .105, .076, .021, .05))):
    at = place(bx, by, z, t); box((-w, -d, 0), (w, d, .0035), cloth[c], at=at); box((-w, -d, h - .0035), (w, d, h), cloth[c], at=at); box((-w - .001, d - .004, 0), (w, d + .001, h), cloth[c], at=at); box((-w + .005, -d + .005, .0035), (w - .005, d - .004, h - .0035), pages, at=at); z += h + .0005
at = place(bx - .01, by - .01, z); lathe([(.026, 0), (.036, .004), (.040, .03), (.0405, .088), (.0380, .088), (.036, .03), (.0, .012)], china, at); lathe([(.0, .072), (.0375, .073)], mat("cocoa", 0x3A1E10, .2), at); tube([(.038, 0, .070), (.060, 0, .068), (.069, 0, .046), (.058, 0, .024), (.037, 0, .020)], .0055, china, at=at @ Matrix.Rotation(-.5, 4, "Z")); spots["cup"] = (bx - .01, by - .01, z + .085)
# A blanket over the edge.
n, m = 50, 70; V, T = [], []
for j in range(m):
    for i in range(n):
        u, t = i / (n - 1), j / (m - 1) * .80; x = 2.42 + .38 * u; k = .010 * math.sin(u * 17 + t * 4) + .006 * math.sin(u * 41)
        if t < .40: p = (x, -.12 - t, SC + .010 + k * .5)
        else: q = t - .40; p = (x + .02 * q, -.52 - .105 * min(1, q / .05) - k * 1.4 - .010, SC + .010 - max(0, q - .03))
        V.append(p); T.append((u * 3, t * 7))
f = [(j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i) for j in range(m - 1) for i in range(n - 1)]
o = put(V, f, mat("throw", 0xDCCBA8, .95, sheen=.6, veins=0xB9A47C, grain=40, bump=.6, relief=None), uv=[T[q] for g in f for q in g], smooth=True); o.modifiers.new("t", "SOLIDIFY").thickness = .008
for i in range(34): x = 2.425 + .37 * i / 33; tube([(x, -.655, SC - .355), (x + R.uniform(-.004, .004), -.657, SC - .41)], .0028, cloth[0xDCCBA8])

# ---- The cat, asleep ----
def cat(at):
    b = bpy.data.metaballs.new("cat"); b.resolution = b.render_resolution = .008; b.threshold = .32; o = bpy.data.objects.new("cat", b); bpy.context.collection.objects.link(o)
    def e(x, y, z, r, s=1.0): q = b.elements.new(); q.co, q.radius, q.stiffness = (x, y, z), r, 2.0 * s
    # A body curled around, from the rump past the back to the shoulders, and the head on the tail.
    for a, r, h in ((-.9, .125, .078), (-.45, .135, .084), (.0, .138, .088), (.5, .138, .090), (1.0, .135, .090), (1.5, .130, .088), (2.0, .122, .084), (2.5, .112, .080), (2.95, .100, .076)): e(.128 * math.cos(a), .098 * math.sin(a), h, r)
    e(.0, .02, .060, .120); e(-.118, -.062, .088, .088, 1.2); e(-.150, -.092, .076, .050, 1.1); e(-.100, -.095, .080, .070)
    for i, a in enumerate(np.linspace(-.75, -2.35, 13)): e(.175 * math.cos(a) + .005, .152 * math.sin(a) - .006, .030, .047 - .0009 * i, 1.4)
    e(-.045, -.125, .028, .045, 1.2); e(-.02, -.105, .032, .045, 1.2)
    bpy.context.view_layer.update(); me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get())); bpy.data.objects.remove(o)
    k = bpy.data.objects.new("cat", me); bpy.context.collection.objects.link(k); k.matrix_world = at; me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), bool))
    co = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3); x, y, z = co.T; say("cat", len(co), co.min(0), co.max(0))
    a = np.arctan2(y / .098, x / .128); tab = np.sin(a * 11 + 1.6 * np.sin(z * 60) + .8 * np.sin(a * 5)); st = np.clip((tab - .15) * 2.6, 0, 1) * np.clip((z - .035) * 26, 0, 1)
    head = np.exp(-(((x + .122) / .055) ** 2 + ((y + .068) / .055) ** 2)); st = st * (1 - head) + head * np.clip((np.sin(x * 260) - .3) * 2, 0, 1) * (y > -.075) * .8
    tail = (np.hypot(x / .175, y / .152) > .82) & (z < .062) & (y < -.05); st = np.where(tail, np.clip(np.sin(a * 17) * 2, 0, 1), st)
    base, dark, white = np.array(light(0xC9803E)), np.array(light(0x7A3A14)), np.array(light(0xF2E4CE)); c = base + (dark - base) * st[:, None]
    muz = np.exp(-(((x + .160) / .026) ** 2 + ((y + .112) / .030) ** 2 + ((z - .062) / .024) ** 2)); belly = np.clip((.030 - z) * 40, 0, 1) * .5; c = c + (white - c) * np.clip(muz * 1.3 + belly, 0, 1)[:, None]
    t = me.color_attributes.new("coat", "FLOAT_COLOR", "POINT"); t.data.foreach_set("color", np.concatenate([c, np.ones((len(c), 1))], 1).astype(np.float32).ravel())
    fur = mat("fur", 0xC9803E, .7, sheen=.3); nn = fur.node_tree.nodes; q = nn.new("ShaderNodeVertexColor"); q.layer_name = "coat"; fur.node_tree.links.new(q.outputs[0], nn["Principled BSDF"].inputs["Base Color"]); me.materials.clear(); me.materials.append(fur)
    # Hairs that lie along the body, each a thin leaf.
    me.calc_loop_triangles(); no = np.empty(len(co) * 3, np.float32); me.vertices.foreach_get("normal", no); no = no.reshape(-1, 3); r = np.random.default_rng(1); N = 90000; i = r.integers(0, len(co), N); p = co[i] + r.normal(0, .0016, (N, 3)); m = no[i]
    along = np.stack([-np.sin(a), np.cos(a) * .77, np.zeros_like(a)], -1)[i]; along -= m * (along * m).sum(1, keepdims=True); d = m * .42 - along * .9 + r.normal(0, .22, (N, 3)); d /= np.linalg.norm(d, axis=1, keepdims=True); l = r.uniform(.008, .016, (N, 1)); l = np.where(head[i][:, None] > .3, l * .55, l)
    s = np.cross(d, m); s /= np.linalg.norm(s, axis=1, keepdims=True) + 1e-6; w = .00042; V = np.stack([p - s * w - m * .001, p + s * w - m * .001, p + d * l], 1).reshape(-1, 3); h = put(V, np.arange(N * 3).reshape(-1, 3), fur, at=at)
    t = h.data.color_attributes.new("coat", "FLOAT_COLOR", "POINT"); t.data.foreach_set("color", np.repeat(np.concatenate([c[i] * r.uniform(.8, 1.25, (N, 1)), np.ones((N, 1))], 1), 3, 0).astype(np.float32).ravel())
    # Ears, a nose, eyes that are shut, and whiskers.
    face = at @ Matrix.Translation((-.128, -.072, .090)) @ Matrix.Rotation(-.55, 4, "Z") @ Matrix.Rotation(.10, 4, "Y"); ear = mat("ear", 0xB06A34, .8, sheen=.4); skin = mat("skin", 0xD89A86, .7); dark = mat("lid", 0x2A140A, .6)
    for s in (-1, 1):
        q = face @ Matrix.Translation((s * .030, .012, .034)) @ Matrix.Rotation(s * .34, 4, "Y") @ Matrix.Rotation(-.12, 4, "X")
        V = [(.021 * u, .0075 * (1 - u * u) * (1 - v) - .002, .040 * v) if v < 1 else (0, 0, .040) for v in (0, .35, .7, 1) for u in np.linspace(-1, 1, 9) * (1 - v * .96)]; F = [(j * 9 + i, j * 9 + i + 1, (j + 1) * 9 + i + 1, (j + 1) * 9 + i) for j in range(3) for i in range(8)]; o = put(V, F, ear, smooth=True, at=q); o.modifiers.new("t", "SOLIDIFY").thickness = .003
        put([(x * .7, y - .0045, z * .78) for x, y, z in V], F, skin, smooth=True, at=q)
        tube([(s * (.012 + .013 * k), -.0445 + .010 * k * k, .0100 - .0055 * math.sin(k * math.pi)) for k in np.linspace(0, 1, 9)], .0011, dark, at=face)
        for k in range(3): tube([(s * .010, -.056, -.006 - .002 * k), (s * .050, -.060, -.006 + .004 * (1 - k)), (s * .078, -.050, -.010 + .007 * (1 - k))], .00028, linen, at=face)
    ball(face @ Vector((0, -.0595, .0025)), .0045, skin, (1.2, .8, .8))
CATX = 1.40; cat(place(CATX, -.30, SC - .012, .62)); spots["cat"] = (CATX, -.33, SC + .06)

# ---- Books at the left, a chair at the right with a lamp behind it, a rug, and wood ----
BX0, BX1, BY = -W + .10, CX - CW - .10, -.36
for x in (BX0, BX1 - .028): box((x, BY, 0), (x + .028, .0, 2.12), oakup, bevel=.003)
box((BX0, -.03, 0), (BX1, .0, 2.1), oakup); shelves = [.05, .47, .85, 1.23, 1.61, 2.09]
for z in shelves: box((BX0, BY, z), (BX1, 0, z + .026), oak, bevel=.003)
dyes = [mat(f"book{i}", c, .62, bump=.3, grain=200) for i, c in enumerate((0x7A2A24, 0x2C4660, 0x3C5A40, 0xB08C4A, 0xCDBB96, 0x54406A, 0x9A5428, 0x26303C, 0x6E1E2C, 0x8A7A5C))]; gold = mat("gold", 0xE0B864, .3, .9)
for k, z in enumerate(shelves[:-1]):
    x = BX0 + .035; z += .026
    while x < BX1 - .07:
        w, h, d = R.uniform(.018, .048), R.uniform(.20, .315), R.uniform(.15, .22); 
        if x + w > BX1 - .03: break
        if R.random() < .10: x += R.uniform(.03, .09); continue
        lean = .10 if R.random() < .07 else 0; at = place(x + w / 2, BY + .035 + R.uniform(0, .02), z, 0, 0, lean); m = dyes[R.integers(10)]
        box((-w / 2, 0, 0), (w / 2, d, h), m, at=at, bevel=min(.006, w * .3))
        if R.random() < .7: [box((-w / 2 - .0003, -.0006, h * q), (w / 2 + .0003, .004, h * q + .004), gold, at=at) for q in ((.80, .86) if R.random() < .5 else (.15, .72, .85))]
        x += w + .0015 + lean * .2
lathe([(.050, 0), (.066, .10), (.070, .10), (.060, .095)], clay, place(BX0 + .20, -.17, 2.116))
for i in range(34):
    a, l, up = R.random() * 6.28, R.uniform(.16, .36), R.uniform(.3, 1.5); V = []
    for q in range(9): t = q / 8; w = .013 * math.sin(math.pi * min(1, t * .9 + .1)) + .0004; r = l * t * math.cos(up * (1 - t * 1.1)); z = l * (math.sin(up) * t - .75 * t * t * (1.6 - up * .7)); V += [(r * math.cos(a) - w * math.sin(a), r * math.sin(a) + w * math.cos(a), .09 + z), (r * math.cos(a) + w * math.sin(a), r * math.sin(a) - w * math.cos(a), .09 + z)]
    put(V, [(2 * q, 2 * q + 1, 2 * q + 3, 2 * q + 2) for q in range(8)], leaf, smooth=True, at=place(BX0 + .20, -.17, 2.116))
# The chair, of leather, that has stood here for long.
at = place(2.12, -1.75, 0, -.95)
def part(lo, hi, r, m=leather, tip=0.0, by=(0, 0, 0)):
    q = at @ Matrix.Translation(by) @ Matrix.Rotation(tip, 4, "X"); o = box(lo, hi, m, at=q); o.modifiers.clear(); b = o.modifiers.new("b", "BEVEL"); b.width, b.segments = r, 7; o.data.polygons.foreach_set("use_smooth", np.ones(6, bool)); s = o.modifiers.new("s", "SUBSURF"); s.levels = s.render_levels = 1; t = bpy.data.textures.new("t", "CLOUDS"); t.noise_scale = .16; k = o.modifiers.new("d", "DISPLACE"); k.texture, k.strength = t, .014; return o
part((-.30, -.36, .27), (.30, .22, .44), .065)                        # The seat,
part((-.335, -.10, 0), (.335, .10, .66), .085, tip=-.20, by=(0, .30, .30))   # its back,
for s in (-1, 1): part((s * .385 - .095, -.37, .14), (s * .385 + .095, .36, .60), .080); part((s * .335 - .075, -.16, .0), (s * .335 + .075, .02, .33), .070, tip=-.20, by=(0, .27, .60)); [lathe([(.014, 0), (.024, .15)], oakup, at @ Matrix.Translation((s * .38, y, 0))) for y in (-.30, .30)]
part((-.40, -.345, .13), (.40, .32, .30), .03)
for s in (-1, 1): [ball(at @ Vector((s * .385 + .070 * math.cos(a), -.372, .52 + .070 * math.sin(a))), .0065, brass, n=1) for a in np.linspace(0, math.pi, 9)]
soft(at @ place(.04, .10, .585, .15, 1.15, .1), (.19, .18, .070), tartan2, seed=6)
n, m = 40, 60; V = []
for j in range(m):
    for i in range(n): u, t = i / (n - 1), j / (m - 1); a = -math.pi * .5 + t * math.pi * 2.0; k = .006 * math.sin(u * 23 + t * 5); 
    for i in range(n):
        u, t = i / (n - 1), j / (m - 1) * .78 - .39; y = -.26 + .34 * u; k = .007 * math.sin(u * 23 + t * 5) + .004 * math.sin(u * 47); q = abs(t) - .085; x = (min(abs(t), .085) + (.022 if q > 0 else .022 * abs(t) / .085)) * (1 if t > 0 else -1); V.append((-.385 + x + k * (1 if t > 0 else -1), y, .612 - max(0, q) + k * .6 - .02 * (abs(t) / .085 if q < 0 else 1)))
throw = mat("throw2", 0x9C362C, .95, sheen=.6, veins=0x7A2A22, grain=40, bump=.5); wool = put(V, [(j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i) for j in range(m - 1) for i in range(n - 1)], throw, smooth=True, at=at); wool.modifiers.new("t", "SOLIDIFY").thickness = .009
# A lamp that stands, with a shade of linen that the light comes through.
LX, LY = 2.86, -1.02
lathe([(.135, 0), (.140, .012), (.10, .026), (.018, .036)], brass, place(LX, LY)); tube([(LX, LY, .03), (LX, LY, 1.52)], .010, brass)
shade_ = mat("shade", 0xE8D2A4, .9, bump=.4, grain=240); nn, ll = shade_.node_tree.nodes, shade_.node_tree.links; tr = nn.new("ShaderNodeBsdfTranslucent"); tr.inputs[0].default_value = (*light(0xF2D29A), 1); mx = nn.new("ShaderNodeMixShader"); mx.inputs[0].default_value = .55; ll.new(nn["Principled BSDF"].outputs[0], mx.inputs[1]); ll.new(tr.outputs[0], mx.inputs[2]); ll.new(mx.outputs[0], nn["Material Output"].inputs[0])
r = 56; V = [((.205 - .085 * q + .0025 * math.cos(j * 6.283 / 2 * 1)) * math.cos(6.283 * j / r), (.205 - .085 * q) * math.sin(6.283 * j / r), 1.36 + .27 * q) for q in (0, 1) for j in range(r)]; put(V, [(j, (j + 1) % r, r + (j + 1) % r, r + j) for j in range(r)], shade_, smooth=True, at=place(LX, LY))
for q, rr in ((1.36, .205), (1.63, .120)): tube([(LX + rr * math.cos(a), LY + rr * math.sin(a), q) for a in np.linspace(0, 6.283, 50)], .0045, linen, closed=True)
lamp("lamps", "POINT", (LX, LY, 1.49), (1.0, .72, .42), 34, .035)
# The rug, thick and braided.
o = lathe([(1.02, 0), (1.03, .008), (1.02, .016), (.0001, .017)], mat("rug", picture=work / "rug.png", rough=1, sheen=.5, bump=.8, grain=220), Matrix.Translation((CX + .42, -2.05, 0)), 120)
me = o.data; uv = me.uv_layers.new(); idx = np.empty(len(me.loops), np.int32); me.loops.foreach_get("vertex_index", idx); co = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)[idx]; uv.data.foreach_set("uv", (co[:, :2] / 1.03 * .5 + .5).astype(np.float32).ravel())
me.materials.clear(); me.materials.append(mat("rug2", picture=work / "rug.png", rough=1, sheen=.5, bump=.8, grain=220, relief=work / "rug-high.png"))
# A basket with wood on the hearth's right, and a stack beside it.
at = place(.33, -.42); 
for k in range(9):
    z = .02 + k * .030; r0 = .155 + .010 * k * .6; pts = [((r0 + .009 * (1 if (i + k) % 2 else -1)) * 1.25 * math.cos(6.283 * i / 34), (r0 + .009 * (1 if (i + k) % 2 else -1)) * math.sin(6.283 * i / 34), z) for i in range(34)]; tube(pts, .0155, mat(f"cane{k}", 0x8A5E34, .7, veins=0xB9874E, grain=30, bump=.4), at=at, closed=True)
for s in (-1, 1): tube([(s * (.262 + .0), .05 * math.cos(a), .27 + .075 * math.sin(a)) for a in np.linspace(0, math.pi, 14)], .011, mat("handle", 0x5A3A20, .6), at=at)
for i, (x, y, z, r, tip) in enumerate(((-.12, .0, .10, .050, .05), (-.02, .03, .10, .056, -.03), (.10, .0, .10, .052, .04), (-.07, -.03, .19, .050, -.05), (.05, .02, .20, .054, .03), (-.01, -.05, .24, .040, .02), (.13, -.04, .19, .040, -.04))): log(at @ Vector((x, y - .22, z + .10 + .10 * (y - .2) * 0)), at @ Vector((x + tip, y + .20, z + .12)), r, bark, cut, .07, seed=20 + i)

# ---- Lamps on a string, along the beam and across the wall ----
for k, (y, hang, x0, many) in enumerate(((-.74, .17, -W, 5), (-.50, .24, -W - .5, 4))):
    pts = []; L = 2 * W + 1.0
    for i in range(500): x = x0 + L * i / 499; f = (x - x0) / (L / many) % 1; pts.append((x, y, H - .205 - hang * (1 - (2 * f - 1) ** 2)))
    tube(pts, .0032, iron)
    for i in range(8, 499, 14): p = pts[i]; lathe([(.0065, -.004), (.0065, .013), (.003, .016)], iron, Matrix.Translation((p[0], p[1], p[2] - .016)), 10); shine((p[0], p[1], p[2] - .033), .0125)

# ---- What is seen ----
cam = camera((.02, -5.45, 1.50), (.02, 0, 1.13), .635, (wide, wide * 9 // 16))
for n_ in spots: spots[n_] = [round(q, 5) for q in seen(spots[n_])]
a, b = seen(sim(0, 30, 0)), seen(sim(144, 30, 192)); spots["fire"] = [round(q, 5) for q in (a[0], b[1], b[0], a[1])]
a, b = seen((WX - WW, .1, WZ - WH)), seen((WX + WW, .1, WZ + WH)); spots["pane"] = [round(q, 5) for q in (a[0], b[1], b[0], a[1])]
import json; (work / "spots.json").write_text(json.dumps(spots, indent=1)); say(spots)
import os
if os.environ.get("PART"):
    q = [float(v) for v in os.environ["PART"].split(",")]; r = bpy.context.scene.render; r.use_border = r.use_crop_to_border = True; r.border_min_x, r.border_max_x, r.border_min_y, r.border_max_y = q
if not only: only = ["fire", "lamps", "bulbs", "day"]
for g in only: on(g); render(work, g, samples)
if "pane" in only or len(sys.argv) < 5: on("pane"); render(work, "pane", 24); far = distances(work, (wide // 4, wide * 9 // 64)); np.save(work / "far.npy", far)
