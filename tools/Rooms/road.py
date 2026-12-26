"""Everything that stands and drives along the road of Neon drive, as models with the light of the evening already on them.
blender -b --factory-startup -P road.py -- <work> [names]      without names all of them; then: python roadpack.py <work> ../../src/VibeCast/Themes
A model is made here from numbers, its light is followed with Cycles, and what of it can never be seen from the road is left out.
x goes to the right, y along the road and z up. What stands beside the road has its front at x = 0 and looks to the right, as at the left of the road; at the right it is mirrored."""
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
import numpy as np
from mathutils.bvhtree import BVHTree

import kit
from kit import *

args = sys.argv[sys.argv.index("--") + 1:]
work, only = Path(args[0]), args[1:]
work.mkdir(parents=True, exist_ok=True)
FONTS = Path("C:/Windows/Fonts")
BLACK, IMPACT, SCRIPT, PLAIN = (str(FONTS / f) for f in ("ariblk.ttf", "impact.ttf", "segoescb.ttf", "bahnschrift.ttf"))
T, RX, RZ = Matrix.Translation, (lambda a: Matrix.Rotation(a, 4, "X")), (lambda a: Matrix.Rotation(a, 4, "Z"))
MODELS = {}


def model(size=None, sees="side", samples=384, light=1.0):
    """size: how large the picture of its light is; None has the light in its corners. sees: from where it is looked at."""
    def keep_(f):
        MODELS[f.__name__] = (f, size, sees, samples, light)
        return f
    return keep_


# ---- Materials: light that shines by itself, and what the graphics card lights ----

def G(colour, bright):
    name = f"glow{colour}{bright}"
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = mat(name, 0, .5, glow=colour, bright=bright, group="still")
    m["k"], m["c"] = 1, [float(v) * bright for v in light(colour)]
    return m


def P(name, colour, rough, metal=0.0, special=0):
    m = mat(name, colour, rough, metal)
    m["k"], m["c"], m["r"], m["m"], m["s"] = 3, [float(v) for v in light(colour)], rough, metal, special
    return m


PINK, CYAN, GOLD, MINT, WHITE, RED, VIOLET, WARM = (1, .30, .66), (.25, .84, 1), (1, .74, .28), (.35, 1, .76), (1, .93, .88), (1, .16, .14), (.62, .36, 1), (1, .72, .42)
M = {}


def m_(name, *a, **k):
    if name not in bpy.data.materials:
        mat(name, *a, **k)
    return bpy.data.materials[name]


# ---- Walls: u along the wall, o out of it, v up ----

FRONT = RZ(math.pi / 2)
END = lambda y: T((0, y, 0))


def B(f, u0, u1, v0, v1, o0, o1, m, bevel=0.0):
    return box((min(u0, u1), -o1, v0), (max(u0, u1), -o0, v1), m, at=f, bevel=bevel)


def neon(f, pts, o, m, r=.022):
    return tube([(u, -o, v) for u, v in pts], r, m, at=f)


def outline(W, D, H, colour, bright=5, r=.035, out=.06, floors=()):
    """The edges of a house as tubes of light: its front, and the end that those see who come."""
    g, a, b = G(colour, bright), -W / 2 - out, W / 2 + out
    tube([(-D, a, H), (out, a, H), (out, b, H)], r, g)
    for x, y in ((out, a), (out, b), (-D, a)):
        tube([(x, y, 0), (x, y, H)], r, g)
    for v in floors:
        tube([(-D, a, v), (out, a, v), (out, b, v)], r * .55, g)


def text(f, s, font, size, m, u, v, o, line=None, deep=0.0):
    w = words(s, font, size, m, f @ T((u, -o, v)) @ RX(math.pi / 2), deep=deep, line=line)
    w.data.resolution_u = 5
    if line:
        w.data.bevel_resolution = 1
    return w


def window(f, u, v, w, h, r, lit=None, deep=.16, frame=None, sill=True):
    """A window with somebody at home behind it, or nobody."""
    fr = frame or m_("frame", 0xB8B4BE, .5)
    lit = r.random() < .55 if lit is None else lit
    if lit:
        k = r.integers(5)
        c, b = [(WARM, 2.6), (WARM, 1.6), ((1, .82, .6), 3.0), ((.55, .7, 1), 1.3), ((1, .55, .62), 1.7)][k]
        pane = m_(f"lit{k}", 0x201810, .5, glow=c, bright=b, group="still")
        B(f, u - w / 2, u + w / 2, v, v + h, -deep - .5, -deep - .45, pane)
        cur = m_(f"curtain{k % 3}", (0x8A5A50, 0xA08468, 0x5A5A78)[k % 3], .9)
        a, b_ = r.uniform(.1, .42, 2)
        for s0, s1 in ((0, a), (1 - b_, 1)):
            n = max(2, int((s1 - s0) * w / .07))
            for i in range(n):
                q = u - w / 2 + w * (s0 + (s1 - s0) * (i + .5) / n)
                B(f, q - .03, q + .03, v, v + h, -deep - .30 + .03 * (i % 2), -deep - .26 + .03 * (i % 2), cur)
        if r.random() < .3:
            B(f, u - w * .12, u + w * .1, v, v + h * .55, -deep - .4, -deep - .36, m_("who", 0x060508, .9), bevel=.02)
    else:
        B(f, u - w / 2, u + w / 2, v, v + h, -deep - .10, -deep - .05, m_("darkpane", 0x0A0A14, .1, coat=1))
    for a, b_, c_, d in ((-w / 2, -w / 2 + .05, 0, h), (w / 2 - .05, w / 2, 0, h), (-w / 2, w / 2, 0, .05), (-w / 2, w / 2, h - .05, h), (-.02, .02, 0, h), (-w / 2, w / 2, h * .62, h * .62 + .035)):
        B(f, u + a, u + b_, v + c_, v + d, -deep, -deep + .06, fr)
    if sill:
        B(f, u - w / 2 - .08, u + w / 2 + .08, v - .10, v - .01, -.02, .09, fr, bevel=.01)


def wall(f, u0, u1, v0, v1, holes, m, thick=.17):
    """A wall with openings (u, v, w, h): u is the middle of it."""
    us = sorted({u0, u1, *[u - w / 2 for u, v, w, h in holes], *[u + w / 2 for u, v, w, h in holes]})
    vs = sorted({v0, v1, *[v for u, v, w, h in holes], *[v + h for u, v, w, h in holes]})
    V, F = [], []
    for a, b in zip(us, us[1:]):
        for c, d in zip(vs, vs[1:]):
            q, s = (a + b) / 2, (c + d) / 2
            if any(abs(q - u) < w / 2 and v < s < v + h for u, v, w, h in holes):
                continue
            k = len(V)
            V += [(a, 0, c), (b, 0, c), (b, 0, d), (a, 0, d)]
            F.append((k, k + 1, k + 2, k + 3))
    for u, v, w, h in holes:
        a, b, c, d = u - w / 2, u + w / 2, v, v + h
        for p, q in (((a, c), (b, c)), ((b, c), (b, d)), ((b, d), (a, d)), ((a, d), (a, c))):
            k = len(V)
            V += [(p[0], 0, p[1]), (q[0], 0, q[1]), (q[0], thick, q[1]), (p[0], thick, p[1])]
            F.append((k, k + 1, k + 2, k + 3))
    return put(V, F, m, at=f)


def shop(f, u0, u1, v1, kind, r, deep=3.2):
    """A room one looks into, with goods in it."""
    wl, fl, ce = m_("shopwall", 0xC8B8A8, .8), m_("shopfloor", 0x4A3A3A, .5), m_("shoplight", 0xFFFFFF, .5, glow=(1, .86, .70), bright=7, group="still")
    a, b = u0, u1
    for lo, hi, m in (((a, deep, 0), (b, deep + .1, v1), wl), ((a - .1, 0, 0), (a, deep, v1), wl), ((b, 0, 0), (b + .1, deep, v1), wl), ((a, 0, -.02), (b, deep, .02), fl), ((a, 0, v1), (b, deep, v1 + .1), wl)):
        box(lo, hi, m, at=f)
    for i in range(int((b - a) / 1.5)):
        q = a + (i + .5) * (b - a) / int((b - a) / 1.5)
        box((q - .5, 1.2, v1 - .06), (q + .5, 1.35, v1 - .02), ce, at=f)
    tones = [m_(f"goods{i}", c, .5) for i, c in enumerate((0xD03A4A, 0x2A7AC8, 0xE8B030, 0x38A878, 0xE8E0E8, 0x8038B0, 0x202028, 0xE87038))]
    if kind == "arcade":
        for i in range(int((b - a) / .95)):
            q, c = a + .5 + i * .95, r.integers(5)
            box((q - .34, 1.9, 0), (q + .34, 2.7, 1.85), tones[6], at=f, bevel=.03)
            box((q - .28, 1.86, 1.0), (q + .28, 1.9, 1.45), G((CYAN, PINK, MINT, GOLD, VIOLET)[c], 3.0), at=f)
            box((q - .32, 1.80, 1.62), (q + .32, 1.88, 1.83), G((PINK, GOLD, CYAN, WHITE, MINT)[c], 4.0), at=f)
            box((q - .33, 1.6, .80), (q + .33, 1.95, .90), tones[r.integers(6)], at=f)
    elif kind == "diner":
        for i in range(int((b - a) / 1.0)):
            q = a + .6 + i * 1.0
            lathe([(.05, 0), (.05, .7), (.19, .72), (.19, .80)], tones[0], f @ T((q, 2.0, 0)), 14)
            if i % 3 == 1:
                ball((q, 2.0, 1.42), .13, tones[6], n=2).matrix_world = f @ T((q, 2.0, 1.40)) @ Matrix.Scale(.12, 4)
                box((q - .2, 1.9, .82), (q + .2, 2.12, 1.28), tones[r.integers(6)], at=f, bevel=.06)
        box((a, 2.4, 0), (b, 2.8, 1.05), tones[4], at=f)
        box((a, 2.35, 1.02), (b, 2.9, 1.10), tones[0], at=f)
        for i in range(int((b - a) / 1.7)):
            box((a + .4 + i * 1.7, deep - .06, 1.9), (a + 1.5 + i * 1.7, deep - .02, 2.5), G((WHITE, GOLD, PINK)[i % 3], 2.0), at=f)
    else:
        for s in range(3):
            y = .7 + s * .95
            for i in range(int((b - a - .4) / 1.6)):
                q = a + .3 + i * 1.6
                for k in range(3 if s else 2):
                    z = .35 + k * .5
                    box((q, y, z - .04), (q + 1.3, y + .34, z), tones[4], at=f)
                    for j in range(7):
                        if r.random() < .85:
                            h = r.uniform(.18, .36)
                            box((q + .05 + j * .18, y + .04, z), (q + .05 + j * .18 + r.uniform(.08, .15), y + .28, z + h), tones[r.integers(8)], at=f)
        for i in range(int((b - a) / 1.4)):
            box((a + .3 + i * 1.4, deep - .05, 1.75), (a + 1.3 + i * 1.4, deep - .02, 2.45), tones[r.integers(8)], at=f)


def shopfront(f, u0, u1, v1, r, door=0.5):
    fr = m_("steel", 0x8A8A94, .3, .9)
    n = max(2, round((u1 - u0) / 1.7))
    for i in range(n + 1):
        q = u0 + (u1 - u0) * i / n
        B(f, q - .035, q + .035, 0, v1, -.10, -.02, fr)
    for v in (.02, .42, v1 - .55, v1 - .07):
        B(f, u0, u1, v, v + .06, -.10, -.02, fr)
    B(f, u0, u1, 0, .42, -.08, -.04, m_("skirt", 0x28202C, .5))


def awning(f, u0, u1, v, out, a, b, drop=.55):
    n = max(3, round((u1 - u0) / .42))
    for i in range(n):
        q0, q1 = u0 + (u1 - u0) * i / n, u0 + (u1 - u0) * (i + 1) / n
        m = a if i % 2 else b
        put([(q0, 0, v), (q1, 0, v), (q1, -out, v - drop), (q0, -out, v - drop), (q0, -out, v - drop - .2), (q1, -out, v - drop - .2)], [(0, 3, 2, 1), (3, 4, 5, 2)], m, at=f)


def clutter(f, u, r):
    """What is on a pavement before a house: a bin, plants."""
    pot, leaf = m_("pot", 0x7A4A38, .8), m_("leaf", 0x2A5A34, .7)
    lathe([(.22, 0), (.30, .5), (.32, .52), (.26, .5)], pot, f @ T((u, -.6, 0)), 18)
    for i in range(26):
        a, e = r.uniform(0, 6.28), r.uniform(.5, 1.4)
        d = Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e))) * r.uniform(.5, .95)
        s = Vector((-math.sin(a), math.cos(a), 0)) * .05
        o = Vector((u, -.6, .5))
        put([o - s * .4, o + s * .4, o + d * .6 + s, o + d + Vector((0, 0, -.08)), o + d * .6 - s], [(0, 1, 2, 3, 4)], leaf, at=f)


# ---- The houses ----

def plaster(name, colour):
    return m_(name, colour, .85, bump=.5, grain=14, wear=.35)


@model((2048, 1024))
def motel():
    r = np.random.default_rng(11)
    W, D, H = 27, 8, 6.3
    wl, trim, slab_ = plaster("peach", 0xD89A86), m_("trim", 0x3A8A98, .6), m_("concrete", 0x9A949A, .8, wear=.3)
    n = 7
    pitch = W / n
    for floor in (0, 1):
        z = .15 + floor * 3.0
        holes = []
        for i in range(n):
            u = -W / 2 + (i + .5) * pitch
            holes += [(u - 1.05, z, 1.0, 2.15), (u + .62, z + .85, 1.7, 1.3)]
        wall(FRONT, -W / 2, W / 2, z - .15, z + 2.85, holes, wl)
        for i in range(n):
            u = -W / 2 + (i + .5) * pitch
            door = m_(f"door{i % 3}", (0xC83A5A, 0x2A8AA0, 0xE0A040)[i % 3], .5)
            B(FRONT, u - 1.55, u - .55, z, z + 2.15, -.14, -.08, door)
            B(FRONT, u - .72, u - .66, z + 1.0, z + 1.08, -.08, -.02, m_("steel", 0x8A8A94, .3, .9))
            window(FRONT, u + .62, z + .85, 1.7, 1.3, r)
            B(FRONT, u - 1.82, u - 1.68, z + 1.85, z + 2.05, 0, .12, m_("wlamp", 0xFFFFFF, .5, glow=WARM, bright=26, group="still"), bevel=.03)
            if i % 2:
                B(FRONT, u + .15, u + 1.0, z + .15, z + .62, -.02, .28, slab_, bevel=.02)
        B(FRONT, -W / 2, W / 2, z + 2.80, z + 3.0, -.1, 1.7, slab_, bevel=.02)
    for i in range(n + 1):
        u = -W / 2 + .1 + i * (W - .2) / n
        B(FRONT, u - .05, u + .05, 0, 5.95, 1.52, 1.62, trim)
    for i in range(int(W / .16)):
        u = -W / 2 + .1 + i * .16
        B(FRONT, u - .01, u + .01, 3.15, 4.05, 1.55, 1.58, trim)
    B(FRONT, -W / 2, W / 2, 4.05, 4.11, 1.52, 1.62, trim)
    B(FRONT, -W / 2 - .3, W / 2 + .3, 5.95, 6.35, -.3, 1.95, wl, bevel=.03)
    neon(FRONT, [(-W / 2 - .3, 6.15), (W / 2 + .3, 6.15)], 1.99, G(PINK, 9)), neon(FRONT, [(-W / 2 - .3, 6.02), (W / 2 + .3, 6.02)], 1.99, G(CYAN, 7))
    tube([(-D, -W / 2 - .34, 6.15), (1.9, -W / 2 - .34, 6.15)], .022, G(PINK, 9))
    e = END(-W / 2)
    wall(e, -D, 0, 0, 5.95, [(-2.2, 1.0, 1.4, 1.3), (-2.2, 4.0, 1.4, 1.3), (-5.6, 4.0, 1.4, 1.3)], wl)
    for u, v in ((-2.2, 1.0), (-2.2, 4.0), (-5.6, 4.0)):
        window(e, u, v, 1.4, 1.3, r)
    text(e, "WAVES", SCRIPT, 1.5, m_("mural", 0x2A6A98, .8), -4.9, 1.3, .01, deep=.004)
    outline(27, 8, 5.9, VIOLET, 5)
    for u in (-9.5, 2.0, 9.0):
        clutter(FRONT @ T((0, -1.9, 0)), u, r)


@model((2048, 1024))
def diner():
    r = np.random.default_rng(5)
    W, D = 17, 6.5
    chrome, red = m_("chrome", 0xC0C0CC, .25, 1.0), m_("dred", 0xB02038, .3, coat=.6)
    wall(FRONT, -W / 2, W / 2, 0, 4.3, [(0, .95, W - 1.6, 1.75)], m_("cream", 0xD8CCC0, .5, coat=.2))
    e = END(-W / 2)
    wall(e, -D, 0, 0, 4.3, [(-D / 2, .95, D - 1.8, 1.75)], m_("cream", 0xD8CCC0, .5, coat=.2))
    shop(FRONT @ T((0, .1, 0)), -W / 2 + .15, W / 2 - .2, 3.0, "diner", r)
    for i in range(8):
        for f, a, b in ((FRONT, -W / 2 - .03, W / 2), (e, -D, .03)):
            B(f, a, b, .10 + i * .10, .165 + i * .10, 0, .035, chrome)
    for f, a, b in ((FRONT, -W / 2 - .1, W / 2 + .1), (e, -D, .1)):
        B(f, a, b, 2.72, 2.95, 0, .14, red, bevel=.03)
        B(f, a, b, 3.45, 3.62, 0, .30, chrome, bevel=.04)
        B(f, a, b, 4.2, 4.42, -.1, .45, chrome, bevel=.06)
        for v, c in ((3.08, PINK), (3.20, CYAN), (3.32, PINK)):
            neon(f, [(a, v), (b, v)], .20, G(c, 8), .020)
    n = 9
    for i in range(n + 1):
        u = -W / 2 + .8 + i * (W - 1.6) / n
        B(FRONT, u - .05, u + .05, .95, 2.7, -.08, .03, chrome)
    for i in range(4):
        u = -D + .9 + i * (D - 1.8) / 3
        B(e, u - .05, u + .05, .95, 2.7, -.08, .03, chrome)
    B(FRONT, -3.3, 3.3, 4.4, 6.1, -.35, -.10, m_("board", 0x1A1424, .5), bevel=.05)
    text(FRONT, "DINER", IMPACT, 1.75, m_("dface", 0xE8D8E0, .5), 0, 4.62, -.09, deep=.02)
    text(FRONT, "DINER", IMPACT, 1.75, G(RED, 9), 0, 4.62, -.03, line=.022)
    neon(FRONT, [(-3.2, 4.5), (3.2, 4.5), (3.2, 6.0), (-3.2, 6.0), (-3.2, 4.5)], -.05, G(CYAN, 7))
    outline(17, 6.5, 4.46, CYAN, 5, out=.48)
    # The same towards those who come: a sign on the roof across.
    f = T((-.6, -W / 2 + 1.0, 0))
    B(f, -3.4, .6, 4.4, 5.7, -.12, .12, m_("board", 0x1A1424, .5), bevel=.05)
    text(f, "OPEN 24 H", IMPACT, .92, G(GOLD, 8), -1.4, 4.72, .15, line=.018)
    neon(f, [(-3.3, 4.5), (.5, 4.5), (.5, 5.6), (-3.3, 5.6), (-3.3, 4.5)], .15, G(PINK, 7), .018)


def deco(seed, W, floors, colour, second, name, sign, line, slots=3):
    r = np.random.default_rng(seed)
    D, F0, FH = 11, 3.9, 3.15
    H = F0 + floors * FH
    wl, tr = plaster(f"deco{seed}", colour), m_(f"decot{seed}", second, .7)
    holes, wins = [], []
    n = int(W / 2.5)
    for k in range(floors):
        for i in range(n):
            u = -W / 2 + (i + .5) * W / n
            if abs(u) < .9:
                continue
            holes.append((u, F0 + k * FH + .75, 1.35, 1.55)); wins.append((u, F0 + k * FH + .75))
    wall(FRONT, -W / 2, W / 2, 0, H, holes + [(0, .02, W - 1.4, 3.0)], wl)
    for u, v in wins:
        window(FRONT, u, v, 1.35, 1.55, r)
    for k in range(floors):   # Ledges over the windows, that throw shade.
        for s in (-1, 1):
            B(FRONT, s * 1.05, s * (W / 2 - .1), F0 + k * FH + 2.42, F0 + k * FH + 2.54, 0, .62, tr, bevel=.02)
            if k % 2 == 0:
                neon(FRONT, [(s * 1.05, F0 + k * FH + 2.48), (s * (W / 2 - .1), F0 + k * FH + 2.48)], .65, G(line, 5), .016)
    shop(FRONT @ T((0, .15, 0)), -W / 2 + .7, W / 2 - .7, 3.0, "diner", r)
    shopfront(FRONT, -W / 2 + .7, W / 2 - .7, 3.0, r)
    B(FRONT, -W / 2 - .05, W / 2 + .05, 3.15, 3.55, -.05, 1.9, tr, bevel=.05)
    for v in (3.24, 3.46):
        neon(FRONT, [(-W / 2 - .05, v), (W / 2 + .05, v)], 1.93, G(line, 8))
    tube([(0, -W / 2 - .08, 3.35), (1.9, -W / 2 - .08, 3.35)], .022, G(line, 8))
    for u in (-W / 2 + .5, W / 2 - .5):
        lathe([(.11, 0), (.11, 3.15)], tr, FRONT @ T((u, -1.75, 0)), 16)
    # The fin in the middle, with the name from top to bottom, and its top in steps.
    B(FRONT, -.75, .75, 3.6, H + 2.2, -.3, .50, tr, bevel=.05)
    B(FRONT, -1.5, 1.5, H - .2, H + 1.0, -.4, .25, wl, bevel=.05), B(FRONT, -W / 2 - .06, W / 2 + .06, H - .2, H + .35, -.4, .12, tr, bevel=.03)
    for s in (-1, 1):
        neon(FRONT, [(s * .72, 3.8), (s * .72, H + 2.1)], .53, G(line, 8))
    f = T((0, -.0, 0))
    B(f, .55, 2.15, F0 + .4, H + .6, -.16, .16, m_("board", 0x1A1424, .5), bevel=.05)
    step = (H - F0 - .6) / len(name)
    for i, ch in enumerate(name):
        v = H + .25 - (i + 1) * step + step * .12
        text(f, ch, IMPACT, min(1.25, step * 1.02), G(sign, 9), 1.35, v, .20, line=.026)
    neon(f, [(.62, F0 + .5), (2.08, F0 + .5), (2.08, H + .5), (.62, H + .5), (.62, F0 + .5)], .19, G(line, 8), .02)
    e = END(-W / 2)
    ew = [(u, F0 + k * FH + .75, 1.2, 1.5) for k in range(floors) for u in (-2.2, -5.2, -8.4)]
    wall(e, -D, 0, 0, H, ew, wl)
    for u, v, w, h in ew:
        window(e, u, v, w, h, r)
    for k in range(floors):
        B(e, -3.1, 0, F0 + k * FH + 2.42, F0 + k * FH + 2.54, 0, .5, tr, bevel=.02)
    outline(W, D, H + .37, sign, 6, out=.16)
    for u in (-W / 2 + 1.6, W / 2 - 1.6):
        clutter(FRONT @ T((0, -1.2, 0)), u, r)


@model((2048, 1024))
def hotel0():
    deco(21, 14, 4, 0xE0B4A8, 0x4A9AA0, "PALMERA", PINK, CYAN)


@model((2048, 1024))
def hotel1():
    deco(22, 12, 5, 0x9AB8C8, 0xE8E0D8, "CORAL", CYAN, PINK)


@model((2048, 1024))
def shops():
    r = np.random.default_rng(31)
    W, D, H = 24, 9, 8.2
    brick = m_("brick", 0x8A4A40, .9, bump=.8, grain=30, wear=.4)
    wl = [brick, plaster("sand", 0xC8AE90), plaster("teal", 0x4A7A80)]
    parts = [(-W / 2, -4.2, "RECORDS", "goods", GOLD, 0), (-4.2, 4.0, "ARCADE", "arcade", PINK, 1), (4.0, W / 2, "VIDEO", "goods", CYAN, 2)]
    for a, b, name, kind, c, k in parts:
        mid, h = (a + b) / 2, H + (0, .9, -.4)[k]
        wins = [(a + (i + .5) * (b - a) / 3, 5.2, 1.3, 1.8) for i in range(3)]
        wall(FRONT, a, b, 0, h, wins + [(mid, .02, b - a - .7, 3.1)], wl[k])
        for u, v, w, hh in wins:
            window(FRONT, u, v, w, hh, r)
        shop(FRONT @ T((0, .15, 0)), a + .35, b - .35, 3.1, kind, r)
        shopfront(FRONT, a + .35, b - .35, 3.1, r)
        B(FRONT, a + .2, b - .2, 3.35, 4.45, 0, .16, m_("board", 0x1A1424, .5), bevel=.04)
        text(FRONT, name, (SCRIPT, BLACK, IMPACT)[k], .85, G(c, 9), mid, 3.62, .20, line=.024)
        neon(FRONT, [(a + .3, 3.45), (b - .3, 3.45), (b - .3, 4.36), (a + .3, 4.36), (a + .3, 3.45)], .19, G((CYAN, GOLD, PINK)[k], 6), .016)
        B(FRONT, a - .05, b + .05, h - .35, h + .1, -.1, .3, m_("concrete", 0x9A949A, .8, wear=.3), bevel=.03)
        if k != 1:
            awning(FRONT @ T((0, -.05, 0)), a + .3, b - .3, 3.32, 1.35, m_("aw0", 0xD8D0C8, .8), m_(f"aw{k + 1}", (0xA82840, 0, 0x2A6A9A)[k], .8))
        # A board on an arm, for those who come.
        f = T((0, a + 1.0, 0))
        B(f, .15, 1.55, 4.7, 5.7, -.10, .10, m_("board", 0x1A1424, .5), bevel=.05)
        text(f, ("LP", "PLAY", "VHS")[k], IMPACT, (.8, .58, .66)[k], G(c, 9), .85, 4.95, .13, line=.020)
        neon(f, [(.2, 4.75), (1.5, 4.75), (1.5, 5.65), (.2, 5.65), (.2, 4.75)], .13, G((CYAN, GOLD, PINK)[k], 6), .014)
    outline(24, 9, H + .1, PINK, 5, out=.32)
    wall(END(-W / 2), -D, 0, 0, H, [(-3, 5.2, 1.3, 1.8), (-6.5, 5.2, 1.3, 1.8)], brick)
    for u in (-3, -6.5):
        window(END(-W / 2), u, 5.2, 1.3, 1.8, r)
    for i in range(5):
        B(END(-W / 2), -7.5 + i * 1.25, -6.4 + i * 1.25, .6, 2.3, .0, .02, m_(f"poster{i}", (0xD03A5A, 0x2A8AB0, 0xE0A838, 0x6A3AA0, 0xD8D0D0)[i], .7))


@model((2048, 1024))
def gas():
    r = np.random.default_rng(41)
    white, red = m_("gwhite", 0xE0DCE0, .4, coat=.3), m_("gred", 0xC02838, .35, coat=.5)
    # The roof over the pumps, that shines down.
    B(FRONT, -7.5, 7.5, 5.0, 5.9, -7.0, 0, white, bevel=.05)
    for f, a, b in ((FRONT, -7.5, 7.5), (END(-7.5), -7.0, 0)):
        B(f, a - .02, b + .02, 5.12, 5.42, 0, .03, red)
        neon(f, [(a, 5.52), (b, 5.52)], .06, G(CYAN, 8)), neon(f, [(a, 5.03), (b, 5.03)], .06, G(RED, 7))
    for y in (-5, 0, 5):
        for x in (-5.2, -1.8):
            box((x - .55, y - .55, 4.95), (x + .55, y + .55, 4.99), m_("glight", 0xFFFFFF, .5, glow=(.92, .97, 1), bright=16, group="still"))
    text(FRONT, "SOLAR 85", BLACK, .52, G(WHITE, 5), -3.6, 5.50, .05, deep=.01), text(END(-7.5), "SOLAR 85", BLACK, .52, G(WHITE, 5), -3.5, 5.50, .05, deep=.01)
    for y in (-4.6, 4.6):
        lathe([(.17, 0), (.17, 5.0)], white, T((-3.5, y, 0)), 20)
        box((-4.4, y - 1.3, 0), (-2.6, y + 1.3, .16), m_("concrete", 0x9A949A, .8, wear=.3), bevel=.03)
        for k in (-.75, .75):
            box((-3.8, y + k - .28, .16), (-3.2, y + k + .28, 1.75), red, bevel=.05)
            box((-3.18, y + k - .20, 1.05), (-3.16, y + k + .20, 1.45), G(WHITE, 3)); box((-3.72, y + k - .30, 1.05), (-3.28, y + k - .29, 1.45), G(WHITE, 3))
            tube([(-3.25, y + k + .30, 1.3), (-3.1, y + k + .42, .7), (-3.2, y + k + .34, .35), (-3.3, y + k + .31, .9)], .02, m_("hose", 0x08080A, .6))
    # The house of the cashier behind.
    f = T((-9.5, 0, 0)) @ FRONT
    wall(f, -6, 6, 0, 4.0, [(0, .02, 10.6, 2.9)], white)
    shop(f @ T((0, .15, 0)), -5.3, 5.3, 2.92, "goods", r); shopfront(f, -5.3, 5.3, 2.9, r)
    B(f, -6.1, 6.1, 3.15, 3.95, 0, .3, red, bevel=.03); text(f, "FOOD MART", BLACK, .5, G(WHITE, 5), 0, 3.35, .32, deep=.01)
    wall(T((-9.5, -6, 0)), -5, 0, 0, 4.0, [], white)
    # A price sign at the kerb.
    f = T((-.2, -9.5, 0))
    for u in (-.75, .75):
        B(f, u - .07, u + .07, 0, 6.4, -.07, .07, white)
    B(f, -1.1, 1.1, 3.3, 6.5, -.15, .15, m_("board", 0x1A1424, .5), bevel=.06)
    text(f, "SOLAR", BLACK, .50, G(RED, 7), 0, 5.75, .17, deep=.01)
    for i, p in enumerate(("1.19", "1.24", "1.31")):
        text(f, p, BLACK, .56, G(GOLD, 6), .1, 5.0 - i * .68, .17, deep=.01)
    neon(f, [(-1.0, 3.4), (1.0, 3.4), (1.0, 6.4), (-1.0, 6.4), (-1.0, 3.4)], .18, G(CYAN, 7), .018)


def tower(seed, W, D, floors, colour):
    r = np.random.default_rng(seed)
    wl, H = plaster(f"tower{seed}", colour), floors * 3.3
    n, k_ = int(W / 1.9), int(D / 1.9)
    for f, a, b, many in ((FRONT, -W / 2, W / 2, n), (END(-W / 2), -D, 0, k_)):
        holes = [(a + (i + .5) * (b - a) / many, .9 + j * 3.3, 1.25, 1.7) for i in range(many) for j in range(floors)]
        wall(f, a, b, 0, H, holes, wl)
        for u, v, w, h in holes:
            lit = r.random() < .42
            c = r.integers(5)
            pane = m_(f"tl{c}", 0x201810, .5, glow=(WARM, (1, .84, .64), (.62, .78, 1), (1, .58, .66), WARM)[c], bright=(2.4, 3.0, 1.6, 1.8, 1.3)[c], group="still") if lit else m_("darkpane", 0x0A0A14, .1, coat=1)
            B(f, u - w / 2, u + w / 2, v + (r.uniform(0, .8) if lit and c > 2 else 0), v + h, -.35, -.17, pane)
            B(f, u - .02, u + .02, v, v + h, -.17, -.12, m_("frame", 0xB8B4BE, .5))
        for j in range(1, floors):
            B(f, a, b, j * 3.3 + .28, j * 3.3 + .42, 0, .08, wl)
        B(f, a - .1, b + .1, H - .1, H + .7, -.2, .2, wl, bevel=.03)
    outline(W, D, H + .72, (PINK, CYAN)[seed % 2], 6, .06, .24)
    if seed % 2:
        for i in range(6):
            tube([(-D / 2, -W / 4, H), (-D / 2, -W / 4, H + 7)], .06, m_("steel", 0x8A8A94, .3, .9))
        ball((-D / 2, -W / 4, H + 7.1), .16, G(RED, 20), n=1)


@model((1024, 1024))
def tower0():
    tower(51, 18, 14, 11, 0x6A5A78)


@model((1024, 1024))
def tower1():
    tower(52, 15, 15, 8, 0xA07A74)


# ---- By the sea ----

@model((1024, 1024))
def gallery():
    """Ten metres of a road through the cliff, open to the sea at the right, with x = 0 in the middle of the road."""
    rock = m_("gwall", 0x8A8088, .85, bump=1, grain=6, wear=.5)
    tile = m_("gtile", 0xB8B0B8, .35, coat=.4, wear=.25)
    box((-8.2, -5, 0), (-7.8, 5, 6.2), rock)
    box((-7.8, -5, .9), (-7.74, 5, 3.0), tile)
    for x0, x1, c in ((-7.6, 0, CYAN), (0, 9.0, PINK)):    # An arch of light.
        tube([(x0, 0, 5.5), (x1, 0, 5.5)], .035, G(c, 8))
    tube([(-7.68, 0, .3), (-7.68, 0, 5.5)], .035, G(CYAN, 8)); tube([(8.06, -.60, .86), (8.06, -.60, 5.5)], .035, G(PINK, 8))
    box((-7.75, -5, 0), (-6.6, 5, .28), rock, bevel=.04)
    box((-8.2, -5, 6.0), (9.4, 5, 6.8), rock)
    for y in (-3.33, 0, 3.33):
        box((-7.8, y - .22, 5.55), (9.2, y + .22, 6.02), rock, bevel=.04)
    box((8.1, -.55, 0), (9.1, .55, 6.1), rock, bevel=.08)
    box((7.9, -5, 0), (9.3, 5, .85), rock, bevel=.06)
    for x, c in ((-3.2, (.30, .84, 1)), (3.2, (1, .34, .68))):
        box((x - .14, -2.9, 5.42), (x + .14, 2.9, 5.52), G(c, 15))
    tube([(-7.70, -5, 3.12), (-7.70, 5, 3.12)], .025, G(CYAN, 7))
    lamp("still", "AREA", (30, 25, 6), (1.0, .42, .34), 9000, 14, to=(-6, 0, 2))


@model(None, "side", 128)
def cliff():
    """The hill that the gallery is cut into, with x = 0 in the middle of the road and y = 0 in the middle of the gallery, which is 180 metres long."""
    from mathutils import noise
    X = [-90, -80, -70, -61, -53, -46, -40, -35, -30.5, -26.5, -23, -20, -17.5, -15.2, -13.2, -11.6, -10.2, -9.2, -8.6, -8.55, -8.1, -7, -4.5, -1.5, 1.5, 3.5]
    Y = sorted({*np.arange(-124, 125, 1.6).round(2), -90.05, -89.95, 89.95, 90.05})
    V = []
    for y in Y:
        for x in X:
            q = Vector((x / 14, y / 14, 3)); rough = sum(abs(noise.noise(q * 2.1 ** k)) * .5 ** k for k in range(5))
            end = min(1, max(0, (122 - abs(y)) / 32)); end = end * end * (3 - 2 * end)
            if x > -8.5:
                z = 6.55 + (1.5 - (x + 8.1) * .12) * (.5 + rough) - (.3 if x > 3 else 0) if abs(y) < 90 else -1.5
            else:
                z = (7.6 + (-8.6 - x) * .34 * math.exp(-(-8.6 - x) / 60) + (rough - .5) * 11 * min(1, (-7.6 - x) / 6)) * end - 1.2 * (1 - end)
            if x == -8.55 and abs(y) > 90:
                z = -1.2    # Beside the road it goes down to the ground.
            V.append((x, y, z))
    n = len(X); F = [(j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i) for j in range(len(Y) - 1) for i in range(n - 1) if X[i + 1] < -8.5 or abs(Y[j]) < 90 and abs(Y[j + 1]) < 90]
    put(V, F, m_("cliff", 0x7A5A52, .95), smooth=False)
    X2, Y2 = [-90, -70, -53, -40, -30.5, -23, -17.5, -13.2, -10.2, -8.6], [i for i in range(0, len(Y), 5)]    # Its net of light.
    for a in Y2:
        L = [Vector(V[a * n + X.index(x)]) + Vector((.05, 0, .10)) for x in X if x <= -8.6]; tube([tuple(p) for p in L], .035, G(VIOLET, 5))
    for x in X2:
        tube([tuple(Vector(V[j * n + X.index(x)]) + Vector((.05, 0, .10))) for j in range(0, len(Y), 5)], .035, G(PINK if x > -20 else VIOLET, 5))
    lamp("still", "AREA", (40, 60, 40), (1.0, .42, .34), 26000, 20, to=(-10, 0, 5)); lamp("still", "AREA", (10, -150, 50), (.80, .40, .60), 16000, 20, to=(-20, -60, 5))


@model((512, 512))
def hut():
    """Where lifeguards sit."""
    a, b, wood = m_("ha", 0xE86A78, .6), m_("hb", 0x3AA0B0, .6), m_("wood", 0x8A7058, .8)
    for x in (-3.0, -.6):
        for y in (-1.1, 1.1):
            tube([(x, y * 1.25, 0), (x, y, 2.0)], .07, wood)
    box((-3.6, -1.7, 1.95), (0, 1.7, 2.07), wood); box((-3.0, -1.2, 2.07), (-.8, 1.2, 4.0), a, bevel=.02)
    for i in range(8):
        box((-3.02, -1.22, 2.07 + i * .24), (-.78, 1.22, 2.15 + i * .24), b)
    box((-2.4, -1.24, 2.7), (-1.4, -1.19, 3.5), m_("lit9", 0, .5, glow=WARM, bright=3, group="still"))
    put([(-3.4, -1.6, 4.0), (-.4, -1.6, 4.0), (-.4, 1.6, 4.0), (-3.4, 1.6, 4.0), (-1.9, 0, 5.0)], [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], b)
    put([(0, -.5, 2.0), (0, .5, 2.0), (2.6, .5, 0), (2.6, -.5, 0)], [(0, 1, 2, 3)], wood)
    tube([(-.2, -1.6, 2.0), (-.2, -1.6, 5.6)], .03, wood); put([(-.2, -1.6, 5.5), (.9, -1.55, 5.35), (.9, -1.55, 4.75), (-.2, -1.6, 4.9)], [(0, 1, 2, 3)], a)


@model((1024, 1024), samples=256)
def rail():
    """Twelve metres of a white balustrade."""
    st = m_("bal", 0xC8C0C4, .7, bump=.4, grain=20, wear=.3)
    box((-.16, -6, 0), (.16, 6, .16), st); box((-.18, -6, .88), (.18, 6, 1.04), st, bevel=.03)
    tube([(-.19, -6, .96), (-.19, 6, .96)], .022, G(PINK, 5))
    for i in range(30):
        y = -5.8 + i * .4
        lathe([(.06, .16), (.09, .22), (.05, .32), (.10, .52), (.05, .74), (.09, .82), (.06, .88)], st, T((0, y, 0)), 12)
    for y in (-6, 0):
        box((-.24, y - .02, 0), (.24, y + .5, 1.22), st, bevel=.03)


@model((512, 512))
def steelrail():
    """Twelve metres of guard rail."""
    m = m_("galv", 0x9A98A4, .4, .7, wear=.3)
    prof = [(.0, .45), (.055, .49), (.055, .54), (.0, .59), (.0, .63), (.055, .68), (.055, .73), (.0, .77)]
    V = [(-x, y, z) for y in (-6, 6) for x, z in prof]
    put(V, [(i, i + 1, i + 9, i + 8) for i in range(7)], m, smooth=False)
    tube([(-.03, -6, .80), (-.03, 6, .80)], .020, G(PINK, 5))
    for y in range(-6, 6, 3):
        box((.02, y + 1.42, 0), (.14, y + 1.58, .72), m)
        box((-.075, y + 1.45, .58), (-.05, y + 1.55, .64), G((1, .5, .12), 2.2))


@model((1024, 1024), sees="across")
def wheel():
    """The wheel of a fair, that turns. Its axle goes along x here is y: it looks at those who come."""
    w = m_("wsteel", 0xD0CCD8, .4, .3)
    R = 17
    for y in (-.8, .8):
        for q, rr in ((R, .12), (R * .9, .08), (R * .45, .07)):
            tube([(q * math.cos(a), y, q * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 97)], rr, w)
        for i in range(24):
            a = i * math.pi / 12
            tube([(0, y * .6, 0), (R * math.cos(a), y, R * math.sin(a))], .045, w)
            c = G((PINK, CYAN, VIOLET)[i % 3], 7)
            tube([(R * .12 * math.cos(a), y * 1.15, R * .12 * math.sin(a)), (R * .88 * math.cos(a), y * 1.15, R * .88 * math.sin(a))], .055, c)
        for i in range(72):
            a = i * math.pi / 36
            ball((R * math.cos(a), y * 1.25, R * math.sin(a)), .13, G(GOLD if i % 2 else WHITE, 9), n=1)
    lathe([(1.0, -1.2), (1.0, 1.2)], w, RX(math.pi / 2), 24)


@model((512, 512), sees="across")
def cabin():
    """One seat of that wheel: it hangs, and does not turn."""
    c = m_("cab", 0xE0506A, .4, coat=.4)
    lathe([(.3, -2.2), (1.0, -2.0), (1.05, -1.3)], c, None, 20); lathe([(1.1, -.5), (.8, -.2), (.1, .0)], c, None, 20)
    for i in range(6):
        a = i * math.pi / 3
        tube([(math.cos(a), math.sin(a), -1.4), (math.cos(a), math.sin(a), -.4)], .03, c)
    ball((0, 0, -.6), .16, G(WARM, 12), n=1)


@model((1024, 1024), sees="across")
def pier():
    """What the wheel stands on: a pier on posts with small houses and bulbs. x goes out to the sea."""
    r = np.random.default_rng(61)
    wood, w = m_("wood", 0x8A7058, .8), m_("wsteel", 0xD0CCD8, .4, .3)
    box((-60, -7, 3.6), (45, 7, 4.2), wood)
    for i in range(27):
        for y in (-6.5, 0, 6.5):
            tube([(-60 + i * 4, y, -1), (-60 + i * 4, y, 3.7)], .22, wood)
    for i in range(27):
        if i % 2 == 0:
            x = -60 + i * 4
            tube([(x, -6.9, 4.2), (x, -6.9, 7.2)], .05, w); ball((x, -6.9, 7.3), .24, G(WARM, 16), n=2)
            tube([(x + k * .8, -6.9, 7.1 - .9 * math.sin(math.pi * k / 10)) for k in range(11)], .03, G(GOLD, 3))
    box((-60, -7.0, 5.1), (45, -6.95, 5.2), w)
    for i in range(8):
        x, h, k = -54 + i * 9.5, r.uniform(3.2, 5.5), i % 4
        if 8 < x < 26:
            continue
        a = m_(f"stall{k}", (0xD04A60, 0x3A90A8, 0xE0B050, 0x8050A8)[k], .6)
        box((x, -4, 4.2), (x + 6.5, 3, 4.2 + h), a, bevel=.05)
        box((x + .5, -4.05, 5.1), (x + 6, -4.0, 6.7), m_("lit9", 0, .5, glow=WARM, bright=5, group="still"))
        put([(x - .4, -4.6, 4.2 + h), (x + 6.9, -4.6, 4.2 + h), (x + 6.9, 3.4, 4.2 + h), (x - .4, 3.4, 4.2 + h), (x + 3.2, -.5, 6.8 + h)], [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], a)
        tube([(x - .4, -4.65, 4.2 + h), (x + 6.9, -4.65, 4.2 + h)], .05, G((PINK, CYAN, GOLD, MINT)[k], 8))
    for s in (-1, 1):
        for y in (-1.6, 1.6):
            tube([(17 + s * 8, y * 1.6, 4.2), (17, y, 24)], .25, w)


@model((512, 512), sees="across")
def boat():
    h, d, m = m_("hull", 0xD8D4DC, .3, coat=.6), m_("deck", 0x9A7A58, .7), m_("mast", 0xC0BCC8, .3, .6)
    V, F = [], []
    for y, w, z in ((-4.5, 1.0, 1.0), (-2, 1.5, 1.0), (1, 1.45, 1.1), (4, .7, 1.3), (5.6, .03, 1.5)):
        V += [(-w, y, z), (-w * .75, y, .1), (0, y, -.4), (w * .75, y, .1), (w, y, z)]
    for i in range(4):
        F += [(i * 5 + j, i * 5 + j + 1, i * 5 + j + 6, i * 5 + j + 5) for j in range(4)]
    put(V, F + [(0, 1, 2, 3, 4)], h, smooth=False)
    box((-.9, -3, 1.0), (.9, 2.0, 1.7), h, bevel=.1); box((-.92, -2.6, 1.25), (.92, 1.6, 1.5), m_("lit9", 0, .5, glow=WARM, bright=3, group="still"))
    tube([(0, .8, 1), (0, .8, 13)], .07, m); tube([(0, .8, 2.6), (0, -4.0, 2.5)], .06, m); tube([(0, -3.9, 2.75), (0, .7, 2.85)], .14, m_("sail", 0x3A5A9A, .8))
    tube([(0, 5.5, 1.5), (0, .8, 12.8), (0, -4.5, 1.1)], .012, m); ball((0, .8, 13.1), .1, G(WHITE, 14), n=1)


# ---- What stands on the pavement ----

@model((512, 512), sees="across")
def lampost():
    head = G((1, .96, .92), 26); head["s"] = 2    # In the colour of its side of the road.
    m, base = m_("post", 0x5A5C68, .4, .6), m_("base", 0x4A4A52, .7)
    lathe([(.17, 0), (.17, .35), (.10, .45), (.075, .5), (.05, 6.6), (.045, 6.7)], m, None, 20); box((-.24, -.24, -.05), (.24, .24, .10), base, bevel=.02)
    tube([(0, 0, 6.4)] + [(1.5 - 1.5 * math.cos(a), 0, 6.6 + .95 * math.sin(a)) for a in np.linspace(0, 1.35, 16)] + [(2.35, 0, 7.60)], .040, m)
    box((2.05, -.14, 7.545), (3.10, .14, 7.66), m, bevel=.03); box((2.10, -.10, 7.515), (3.05, .10, 7.548), head)
    box((-.02, -.32, 4.3), (.02, .32, 5.9), m_("flag", 0xC83A6A, .8)); tube([(0, -.36, 5.92), (0, .36, 5.92)], .02, m)


@model((1024, 1024), sees="across")
def motelsign():
    r = np.random.default_rng(3)
    st, back = m_("steel_", 0x5A5868, .5, .6), m_("backb", 0x241C34, .5, coat=.3)
    f = END(0)
    for x in (-1.5, 1.5):
        B(f, x - .11, x + .11, 0, 7.6, -.10, .10, st, bevel=.02)
    B(f, -2.4, 2.4, 4.6, 6.1, -.16, .16, back, bevel=.05); B(f, -1.8, 1.8, 6.25, 7.15, -.16, .16, back, bevel=.05); B(f, -1.6, 1.6, 3.5, 4.4, -.14, .14, back, bevel=.04)
    text(f, "MOTEL", BLACK, 1.32, m_("sface", 0xE8D0E0, .5), 0, 4.88, .165, deep=.02); text(f, "MOTEL", BLACK, 1.32, G(PINK, 9), 0, 4.88, .22, line=.026)
    text(f, "OCEAN VIEW", BLACK, .44, G(CYAN, 8), 0, 6.56, .19, line=.016); text(f, "VACANCY", BLACK, .44, G(GOLD, 8), 0, 3.80, .17, line=.016)
    neon(f, [(-2.3, 4.7), (2.3, 4.7), (2.3, 6.0), (-2.3, 6.0), (-2.3, 4.7)], .19, G(CYAN, 8))
    for k in range(16):
        a = k / 15
        ball((2.75 + .55 * math.sin(a * 2.4), -.12, 7.6 - 4.1 * a), .075, G(GOLD, 9), n=1)
    q = 2.75 + .55 * math.sin(2.4)
    for k in (-1, 1):
        neon(f, [(q, 3.2), (q + k * .38, 3.75)], .12, G(GOLD, 9), .03)


@model((1024, 512), sees="across")
def billboard():
    st, back = m_("steel_", 0x5A5868, .5, .6), m_("backb", 0x241C34, .5, coat=.3)
    f = END(0)
    for x in (-3.4, 0, 3.4):
        B(f, x - .16, x + .16, 0, 4.2, -.5, -.18, st)
    B(f, -5.2, 5.2, 4.0, 8.4, -.25, 0, back, bevel=.04)
    n = 24     # A picture of a sunset, in bands of colour.
    for i in range(n):
        t = i / n
        c = tuple((np.array([1.0, .42, .30]) * (1 - t) + np.array([.22, .10, .42]) * t).tolist())
        B(f, -5.0, 5.0, 4.2 + 4.0 * i / n, 4.2 + 4.0 * (i + 1) / n, 0, .01, m_(f"band{i}", int(c[0] * 255) << 16 | int(c[1] * 255) << 8 | int(c[2] * 255), .7))
    lathe([(1.35, 0), (1.35, .012)], m_("bsun", 0xFFC050, .7, glow=(1, .7, .25), bright=.8, group="still"), f @ T((2.6, -.012, 6.2)) @ RX(math.pi / 2), 48)
    put([(-5, -.03, 4.2), (5, -.03, 4.2), (5, -.03, 4.9), (3, -.03, 5.3), (1, -.03, 4.8), (-1.5, -.03, 5.6), (-3.2, -.03, 5.0), (-5, -.03, 5.4)], [tuple(range(8))], m_("bhill", 0x1A1030, .8), at=f)
    text(f, "VIBE FM", IMPACT, 1.7, m_("bw", 0xFFF4F0, .6, glow=(1, .92, .9), bright=.7, group="still"), -1.8, 6.3, .035, deep=.01); text(f, "85.0  ALL NIGHT LONG", BLACK, .50, m_("bw", 0, .5), -1.75, 5.62, .035, deep=.01)
    for x in (-3.6, -1.2, 1.2, 3.6):
        tube([(x, 0, 4.0), (x, -1.3, 3.9)], .03, st); box((x - .22, -1.42, 3.86), (x + .22, -1.22, 3.98), st)
        lamp("still", "SPOT", (x, -1.32, 4.02), (1, .90, .8), 150, .1, to=(x, 0, 6.4), spread=2.0)


@model((1024, 1024), sees="across")
def gantry():
    """Signs over the road, x = 0 is the middle of it."""
    st, green = m_("galv", 0x9A98A4, .4, .7, wear=.3), m_("green", 0x0E5A48, .5, glow=(.05, .36, .28), bright=.30, group="still")
    wh = m_("sw", 0xF0F0F0, .5, glow=(1, 1, 1), bright=.9, group="still")
    f = END(0)
    for x in (-8.6, 8.6):
        tube([(x, 0, 0), (x, 0, 7.6)], .16, st)
        lathe([(.35, 0), (.35, .5)], st, T((x, 0, 0)), 16)
    for z in (6.6, 7.6):
        for y in (-.25, .25):
            tube([(-8.6, y, z), (8.6, y, z)], .06, st)
    for i in range(18):
        a = -8.6 + i * .956
        tube([(a, -.25, 6.6), (a + .956, -.25, 7.6)] if i % 2 else [(a, -.25, 7.6), (a + .956, -.25, 6.6)], .03, st)
    for a, b, s0, s1 in ((-6.4, -.6, "Marina Pier", "Old Town"), (.4, 6.2, "Sunset Beach", "2 miles")):
        B(f, a, b, 5.75, 8.1, .30, .36, green, bevel=.02)
        neon(f, [(a + .12, 5.87), (b - .12, 5.87), (b - .12, 7.98), (a + .12, 7.98), (a + .12, 5.87)], .365, wh, .022)
        text(f, s0, PLAIN, .82, wh, (a + b) / 2 - .3, 7.12, .37, deep=.004), text(f, s1, PLAIN, .72, wh, (a + b) / 2 - .3, 6.20, .37, deep=.004)
        q = b - .55
        neon(f, [(q, 6.2), (q, 7.5)], .37, wh, .05), neon(f, [(q - .25, 7.2), (q, 7.55), (q + .25, 7.2)], .37, wh, .05)


@model((512, 512))
def stop():
    """A bus stop with a poster that shines."""
    st, gl = m_("steel", 0x8A8A94, .3, .9), m_("tint", 0x283440, .1, coat=1)
    f = FRONT
    B(f, -2.2, 2.2, 2.45, 2.60, -1.3, .5, st, bevel=.03); B(f, -2.2, 2.2, .3, 2.4, -1.25, -1.22, gl)
    for u in (-2.15, 2.1):
        B(f, u, u + .06, 0, 2.5, -1.25, -1.17, st); B(f, u, u + .06, 0, 2.5, .3, .38, st)
    B(f, -1.4, 1.0, .45, .52, -1.1, -.65, m_("wood", 0x8A7058, .8))
    e = END(-2.25)
    B(e, -1.2, .3, .35, 2.35, -.06, .06, st, bevel=.02); B(e, -1.1, .2, .5, 2.2, .06, .07, m_("ad", 0xFFFFFF, .5, glow=(.95, .30, .55), bright=2.6, group="still"))
    text(e, "NEON", IMPACT, .52, m_("bw2", 0xFFFFFF, .5, glow=(1, 1, 1), bright=4, group="still"), -.45, 1.45, .075, deep=.003), text(e, "NIGHTS", IMPACT, .36, m_("bw2", 0, .5), -.45, 1.0, .075, deep=.003)
    B(f, -2.1, 2.0, 2.40, 2.44, -.6, -.4, m_("shoplight", 0xFFFFFF, .5, glow=(1, .86, .70), bright=7, group="still"))


@model((512, 512))
def phone():
    """A telephone booth, a bin and a bench."""
    m, wood = m_("booth", 0xB02840, .4, coat=.4), m_("wood", 0x8A7058, .8)
    for x in (-.9, -.02):
        for y in (-.45, .4):
            box((x, y, 0), (x + .06, y + .06, 2.3), m)
    box((-.95, -.5, 2.25), (.08, .5, 2.55), m, bevel=.03); box((-.93, -.46, .0), (.05, .46, .25), m)
    for z in (.9, 1.5):
        box((-.9, -.44, z), (.0, -.42, z + .03), m); box((.0, -.44, z), (.03, .44, z + .03), m)
    box((-.92, -.42, .2), (-.88, .42, 2.25), m_("bw3", 0xC8C0C8, .6)); box((-.86, -.15, 1.1), (-.72, .15, 1.6), m_("hose", 0x08080A, .6)); box((-.7, -.3, 2.20), (-.2, .3, 2.24), m_("shoplight", 0xFFFFFF, .5, glow=(1, .86, .70), bright=9, group="still"))
    text(END(-.51), "PHONE", BLACK, .20, G(WHITE, 4), -.43, 2.33, .01, deep=.004)
    lathe([(.24, 0), (.28, .85), (.30, .9), (.05, 1.05)], m_("bin", 0x2A5A60, .6), T((-.4, 3.0, 0)), 20)
    for y in (5.2, 6.8):
        box((-.75, y, 0), (-.2, y + .08, .42), m_("hose", 0x08080A, .6))
    for i in range(4):
        box((-.75 + i * .14, 4.9, .42), (-.64 + i * .14, 7.2, .46), wood)
    for i in range(3):
        box((-.80, 4.9, .58 + i * .13), (-.77, 7.2, .68 + i * .13), wood)


@model((512, 256))
def hedge():
    r = np.random.default_rng(71)
    leaf = [m_(f"hl{i}", c, .7) for i, c in enumerate((0x2A5A34, 0x3A6A30, 0x1E4A30))]
    box((-.9, -3.5, 0), (-.0, 3.5, .35), m_("concrete", 0x9A949A, .8, wear=.3), bevel=.03)
    for k in range(3):
        V, F = [], []
        for i in range(420):
            c = Vector((r.uniform(-.85, -.05), r.uniform(-3.4, 3.4), 0)); c.z = .35 + r.uniform(.0, .75) * (1 - ((c.x + .45) / .55) ** 2) ** .5
            a, b = Vector(r.normal(0, 1, 3)).normalized() * .13, Vector(r.normal(0, 1, 3)).normalized() * .10
            j = len(V); V += [c - a, c + b, c + a, c - b]; F.append((j, j + 1, j + 2, j + 3))
        put(V, F, leaf[k])


def palm(i):
    R = np.random.default_rng(30 + i); lean = (.9, -.6, 1.5)[i]; tall = (9.2, 7.6, 10.4)[i]
    trunk, green, old = m_("trunk", 0x6A5040, .9), m_("pgreen", 0x3E6A34, .5), m_("pold", 0x7A6038, .8)
    line = [(lean * (z / tall) ** 2.2 - .15 * math.sin(z * .5) * (z / tall), .1 * math.sin(z * .4), z) for z in np.linspace(0, tall, 60)]
    n_, V = 12, []
    for j, p in enumerate(line):
        t = j / 59; r = .19 * (1 - .42 * t) + .13 * math.exp(-t * 22) + .016 * (j % 2)
        V += [(p[0] + r * math.cos(6.283 * q / n_), p[1] + r * math.sin(6.283 * q / n_), p[2]) for q in range(n_)]
    put(V, [(j * n_ + q, j * n_ + (q + 1) % n_, (j + 1) * n_ + (q + 1) % n_, (j + 1) * n_ + q) for j in range(59) for q in range(n_)], trunk)
    top_ = np.array(line[-1]); G_, GF, O, OF = [], [], [], []
    many, parts = 34, 18
    for k in range(many):
        a = k * 2.39996 + R.uniform(-.2, .2); age = (k / many) ** .85; e_ = 1.12 - 1.75 * age + R.uniform(-.12, .12); L = R.uniform(3.1, 3.9) * (1 if age < .85 else .75)
        d = np.array([math.cos(a), math.sin(a), 0]); side = np.array([-d[1], d[0], 0]); pts = [top_ + (0, 0, .05)]
        for q in range(parts):
            e_ -= (.040 + .058 * (q / parts) + .012 * age) * 28 / parts; pts.append(pts[-1] + L / parts * (d * math.cos(e_) + np.array([0, 0, math.sin(e_)])))
        pts = np.array(pts); X, XF = (O, OF) if age > .88 else (G_, GF)
        for q in range(parts):
            w = .024 * (1 - q / (parts + 2)); j = len(X); X += [pts[q] - side * w, pts[q] + side * w, pts[q + 1] + side * w, pts[q + 1] - side * w]; XF.append((j, j + 1, j + 2, j + 3))
            if q < 2:
                continue
            for h in range(3):
                f_ = (q + h / 3) / parts; b = pts[q] + (pts[q + 1] - pts[q]) * h / 3; ax = pts[q + 1] - pts[q]; ax /= np.linalg.norm(ax); ll = .78 * math.sin(math.pi * min(1, .16 + f_ * .86)) ** .8 * R.uniform(.85, 1.1)
                for sg in (-1, 1):
                    dirn = side * sg * .80 + ax * .55 + np.array([0, 0, -.42 - .5 * age]) + R.normal(0, .07, 3); dirn /= np.linalg.norm(dirn); tip = b + dirn * ll + np.array([0, 0, -.16 * ll]); mid = b + dirn * ll * .5; wd = ax * .030
                    j = len(X); X += [b - wd * .6, b + wd * .6, mid + wd, tip, mid - wd]; XF.append((j, j + 1, j + 2, j + 3, j + 4))
    put(G_, GF, green); put(O, OF, old)
    for k in range(7):
        a = R.random() * 6.28; ball(top_ + (.20 * math.cos(a), .20 * math.sin(a), -.16 - .10 * R.random()), .105, trunk, n=1)
    lamp("still", "AREA", (0, -3, .4), (.9, .38, .62), 60, .6, to=(0, 0, 7))


@model(None, "across", 256)
def palm0():
    palm(0)


@model(None, "across", 256)
def palm1():
    palm(1)


@model(None, "across", 256)
def palm2():
    palm(2)


# ---- Cars ----

def body(rings, paint, arches, liner, shape=(.55, .90, .985, .985), levels=2):
    """A body from rings along its length: y, half its width, its lowest edge, the belt line, its top, and half its width there. Then room for the wheels is cut out."""
    V = []
    for y, w, lo, belt, tp, wt in rings:
        half = [(0, lo), (w * shape[0], lo), (w * shape[1], lo + .02), (w * shape[2], lo + .10), (w, (lo + belt) / 2), (w, belt - .02), (w * shape[3], belt + .03), (wt, tp - .012), (wt * .6, tp + .008), (0, tp + .018)]
        V += [(x, y, z) for x, z in half + [(-x, z) for x, z in half[-2:0:-1]]]
    m = 18
    F = [(i * m + j, i * m + (j + 1) % m, (i + 1) * m + (j + 1) % m, (i + 1) * m + j) for i in range(len(rings) - 1) for j in range(m)] + [tuple(range(m - 1, -1, -1)), tuple((len(rings) - 1) * m + j for j in range(m))]
    o = put(V, F, paint, smooth=True)
    z = o.modifiers.new("s", "SUBSURF"); z.levels = z.render_levels = levels
    for i, (y, r, deep) in enumerate(arches):
        for s in (-1, 1):
            c = lathe([(r, 0), (r, 1.0)], liner, T((s * (1.12 - deep), y, r - .055)) @ Matrix.Rotation(s * math.pi / 2, 4, "Y"), 48)
            c.modifiers.clear(); c.hide_render = True; c["cutter"] = 1
            k = o.modifiers.new(f"cut{i}{s}", "BOOLEAN"); k.operation, k.object, k.solver, k.material_mode = "DIFFERENCE", c, "EXACT", "TRANSFER"
    bpy.context.view_layer.update()
    return o


def lip(o, y, r, deep, m, thick=.014):
    """A rounded edge around the room of a wheel, exactly where the body ends."""
    tree = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get())
    for s in (-1, 1):
        pts = []
        for a in np.linspace(-.35, math.pi + .35, 64):
            q = r + .010
            hit = tree.ray_cast(Vector((s * 2, y + q * math.cos(a), r - .055 + q * math.sin(a))), Vector((-s, 0, 0)))
            if hit[0] is not None and abs(hit[0].x) > 1.12 - deep:
                pts.append((hit[0].x + s * .002, hit[0].y, hit[0].z))
        if len(pts) > 2:
            tube(pts, thick, m)


@model(None, "car", 200)
def car():
    """The one we follow. y = 0 is between its axles, and it goes to +y."""
    paint = P("paint", 0x16081E, .22, .55, 1); dark = P("dark", 0x101014, .38); black = P("black", 0x050506, .6); chrome = P("chromeP", 0xC8C8D0, .12, 1.0); glass = P("glass", 0x050508, .05, 0, 2); liner = P("liner", 0x020203, .95)
    rings = [(-2.12, .885, .39, .60, .745, .78), (-2.06, .935, .36, .62, .775, .82), (-1.80, .980, .33, .64, .812, .85), (-1.36, .995, .22, .655, .835, .84), (-.90, .985, .20, .64, .832, .83), (-.40, .965, .19, .61, .815, .82), (.20, .950, .19, .585, .775, .82), (.80, .950, .19, .565, .725, .82), (1.38, .950, .20, .545, .660, .82), (1.80, .915, .22, .48, .575, .78), (2.15, .82, .27, .40, .470, .68)]
    shell = body(rings, paint, ((-1.36, .395, .46), (1.38, .375, .40)), liner)
    lip(shell, -1.36, .395, .46, paint); lip(shell, 1.38, .375, .40, paint)
    Pn = [(-1.18, .80, .825), (-.38, .585, 1.115), (.22, .56, 1.125), (1.02, .78, .755)]
    V = [(sx * w, y, z) for y, w, z in Pn for sx in (-1, 1)]
    put(V, [(0, 1, 3, 2), (2, 3, 5, 4), (4, 5, 7, 6), (0, 2, 4, 6), (1, 7, 5, 3)], glass)
    put([(sx * w, y, z + .012) for y, w, z in ((-.42, .60, 1.105), (.26, .575, 1.118)) for sx in (-1, 1)] + [(sx * w, y, z - .03) for y, w, z in ((-.42, .60, 1.105), (.26, .575, 1.118)) for sx in (-1, 1)], [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)], paint, bevel=.018)
    for sx in (-1, 1):
        tube([(sx * .815, -1.20, .82), (sx * .60, -.40, 1.105), (sx * .575, .24, 1.12), (sx * .79, 1.04, .755)], .022, paint)
        tube([(sx * .592, -.22, 1.110), (sx * .812, -.30, .80)], .016, dark)                       # Between the windows.
        tube([(sx * .972, -.42, .60), (sx * .966, -.40, .26), (sx * .955, .66, .24), (sx * .952, .74, .56)], .0045, liner)   # The door.
        tube([(sx * .862, -.42, .80), (sx * .972, -.42, .60)], .0045, liner); box((sx * .966 - .012, -.30, .575), (sx * .966 + .012, -.12, .600), dark, bevel=.006)
    for i in range(7):
        t = (i + .5) / 7; y, w, zz = -1.16 + .72 * t, .765 - .185 * t, .846 + .262 * t
        box((-w, -.055, -.006), (w, .055, .006), dark, at=T((0, y, zz + .022)) @ RX(-.10), bevel=.004)
    for sx in (-1, 1):
        put([(sx * .60, -2.02, .797), (sx * .80, -2.02, .787), (sx * .80, -1.24, .852), (sx * .66, -1.24, .857)], [(0, 1, 2, 3)], dark)
        box((sx * .93 - .055, .78, .80), (sx * .93 + .055, .86, .885), paint, bevel=.02); tube([(sx * .80, .84, .775), (sx * .90, .82, .83)], .012, dark)
        for i in range(5):
            z = .36 + .050 * i; tube([(sx * .990, -.86, z), (sx * .968, .20 - .10 * i, z - .01)], .010, dark)
        box((sx * .955 - .02, -.88, .20), (sx * .955 + .02, .92, .275), dark, bevel=.012)          # Sill.
    box((-.845, -2.170, .455), (.845, -2.06, .668), black, bevel=.012)
    red, amber = G((1, .19, .16), 5.5), G((1, .52, .15), 2.0)
    red["s"] = 1
    for sx in (-1, 1):
        for a, b_, mm in ((.215, .405, red), (.420, .610, red), (.625, .815, red)):
            box((min(sx * a, sx * b_), -2.178, .490), (max(sx * a, sx * b_), -2.15, .634), mm, bevel=.010)
    for i in range(6):
        z = .474 + .0352 * i; box((-.835, -2.192, z - .0035), (.835, -2.150, z + .0035), black)
    pl = P("plate", 0xD8D0B8, .5); box((-.160, -2.190, .500), (.160, -2.150, .625), pl, bevel=.004)
    text(T((0, -2.191, 0)), "VIBE 85", BLACK, .072, P("ink", 0x1A2060, .5), 0, .536, .001, deep=.0005)
    box((-.93, -2.20, .362), (.93, -1.95, .440), paint, bevel=.028); box((-.60, -2.15, .215), (.60, -1.80, .350), black, bevel=.02)
    for x in np.linspace(-.36, .36, 5):
        box((x - .008, -2.17, .215), (x + .008, -1.8, .325), dark)
    for sx in (-1, 1):
        for x in (.46, .56):
            lathe([(.034, 0), (.036, .115), (.043, .120), (.043, .100), (.030, .09), (.028, .0)], chrome, T((sx * x, -2.10, .272)) @ RX(math.pi / 2), 24)
    prof = [(-.17, .004), (-.165, .022), (.0, .042), (.12, .022), (.13, .010), (.0, .004)]
    slab(prof, -.90, .90, paint, at=T((0, -1.93, 1.015)) @ RX(-.10), bevel=.004, uv=False)
    for sx in (-1, 1):
        box((sx * .905 - .012, -2.09, .95), (sx * .905 + .012, -1.78, 1.075), paint, bevel=.008); slab([(-1.99, .765), (-1.80, .80), (-1.84, 1.03), (-2.0, 1.03)], sx * .58 - .017, sx * .58 + .017, dark, bevel=.004, uv=False)
    for sx in (-1, 1):    # Strips of light: along the sills, the shoulders and around the tail.
        tube([(sx * .985, -.86, .285), (sx * .965, .20, .283), (sx * .962, .90, .283)], .009, G(CYAN, 7))
        tube([(sx * .862, -2.03, .800), (sx * .885, -1.80, .828), (sx * .888, -1.36, .846)], .006, G(PINK, 5))
    tube([(-.93, -2.207, .402), (.93, -2.207, .402)], .008, G(PINK, 6)); tube([(-.89, -2.105, 1.025), (.89, -2.105, 1.025)], .006, G(CYAN, 5))
    box((-.28, -2.012, 1.044), (.28, -2.002, 1.056), red)
    tube([(.52, -.52, 1.10), (.56, -.78, 1.52)], .004, dark)                                      # An aerial.
    for sx in (-1, 1):
        box((sx * .62 - .17, 2.10, .40), (sx * .62 + .17, 2.17, .455), G((1, .95, .85), 14), bevel=.01)


def ring(profile, m, at, n):
    """Like lathe, but open at both ends."""
    a, k = np.linspace(0, 2 * math.pi, n, endpoint=False), len(profile)
    o = put([(r * math.cos(x), r * math.sin(x), z) for r, z in profile for x in a], [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(k - 1) for i in range(n)], m, at=at, smooth=True)
    e = o.modifiers.new("e", "EDGE_SPLIT"); e.split_angle = 0.7
    return o


@model(None, "car", 160)
def tyre():
    """A tyre and the rim in it, that turn. The axle is x, and its outer side looks to -x. The spokes come from the graphics card."""
    rub, lip, inner = P("rubber", 0x26262A, .70), P("lip", 0xD0D0D8, .16, 1.0), P("inner", 0x2A2A30, .5, .7)
    at = Matrix.Rotation(-math.pi / 2, 4, "Y")
    r, w = .340, .265
    tread = [(.222, -.10), (.232, -.125), (.262, -.133), (.296, -.131), (.322, -.122), (.334, -.108)]
    grooves = []
    for a, b in ((-.108, -.074), (-.066, -.030), (-.022, .022), (.030, .066), (.074, .108)):
        grooves += [(.340, a + .002), (.340, b - .002), (.329, b), (.329, b + .008 if b < .1 else b)]
    ring(tread + grooves[:-2] + [(x, -z) for x, z in tread[::-1]], rub, at, 96)
    for q in (.252, .286):
        ring([(q - .002, .1325), (q, .1352), (q + .003, .1352), (q + .005, .1325)], rub, at, 96)    # Lines on its side.
    ring([(.224, .126), (.233, .130), (.229, .118), (.214, .112), (.206, .060), (.206, -.11)], lip, at, 96)
    ring([(.206, .10), (.198, .02), (.196, -.10)], inner, at, 64)


@model(None, "car", 160)
def rim():
    """The face of the wheel: one round plate, on which spokes, brake and hub are drawn as they blur."""
    m = P("rimface", 0xC8C8D0, .2, 1.0, 4)
    at = Matrix.Rotation(-math.pi / 2, 4, "Y")
    n, V, F = 64, [], []
    for q, z in ((.004, .070), (.045, .072), (.10, .064), (.16, .070), (.207, .096)):
        V += [(q * math.cos(2 * math.pi * i / n), q * math.sin(2 * math.pi * i / n), z) for i in range(n)]
    for j in range(4):
        F += [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for i in range(n)]
    put(V, F, m, smooth=True, at=at)


def other(rings, cabin_, paint, arches, high, front, back, wide):
    """A car of somebody else."""
    P_, dark, glass, liner = P("paintB", paint, .28, .3, 1), P("dark", 0x101014, .45), P("glass", 0x050508, .05, 0, 2), P("liner", 0x020203, .95)
    rub, hub, chrome = P("rubber", 0x121214, .82), P("hub", 0xB0B0B8, .3, 1), P("chromeP", 0xC8C8D0, .15, 1.0)
    body(rings, P_, arches, liner, (.6, .93, 1.0, .99), 1)
    V = [(s * w, y, z) for y, w, z in cabin_ for s in (-1, 1)]
    put(V, [(0, 1, 3, 2), (4, 5, 7, 6), (0, 2, 4, 6), (1, 7, 5, 3)], glass)
    (y0, w0, z0), (y1, w1, z1) = cabin_[1], cabin_[2]
    box((-w0 - .015, y0 - .02, z0 - .03), (w0 + .015, y1 + .02, z1 + .035), P_, bevel=.03)
    for s in (-1, 1):
        tube([(s * (w + .008), y, z) for y, w, z in cabin_], .030, P_)
        ym = (y0 + y1) / 2; tube([(s * (w0 + .01), ym, z0), (s * (cabin_[0][1] + .02), ym, cabin_[0][2])], .028, P_)
        box((s * (cabin_[3][1] + .10) - .08, cabin_[3][0] - .28, cabin_[3][2] + .02), (s * (cabin_[3][1] + .10) + .08, cabin_[3][0] - .20, cabin_[3][2] + .14), P_, bevel=.02)
        for y, r, d in arches:
            r -= .05; at = T((s * (wide - .20), y, r)) @ Matrix.Rotation(s * math.pi / 2, 4, "Y")
            lathe([(r * .6, 0), (r * .94, .0), (r, .03), (r, .17), (r * .94, .20), (r * .66, .20), (r * .62, .17)], rub, at, 32); lathe([(r * .62, .16), (r * .55, .18), (.05, .15), (.03, .17)], hub, at, 32)
    yf, zf, yb, zb = front[0], front[1], back[0], back[1]
    box((-wide + .03, yf - .12, zf - .26), (wide - .03, yf + .06, zf - .10), chrome, bevel=.03); box((-wide + .03, yb - .06, zb - .26), (wide - .03, yb + .12, zb - .10), chrome, bevel=.03)
    box((-.42, yf - .04, zf - .05), (.42, yf + .03, zf + .10), dark, bevel=.01)
    for s in (-1, 1):
        a, b_ = sorted((s * (wide - .12), s * (wide - .40))); box((a, yf - .06, zf - .05), (b_, yf + .04, zf + .10), G((1, .95, .86), 40), bevel=.015)
        a, b_ = sorted((s * (wide - .08), s * (wide - .42))); box((a, yb - .04, zb - .04), (b_, yb + .06, zb + .11), G((1, .19, .16), 7), bevel=.015)
    box((-.22, yb - .03, zb - .03), (.22, yb + .02, zb + .09), P("plate", 0xD8D0B8, .5))


@model(None, "car", 128)
def sedan():
    other([(-2.35, .82, .34, .66, .84, .74), (-2.25, .87, .28, .70, .92, .78), (-1.4, .89, .24, .72, .95, .80), (0, .89, .22, .72, .95, .80), (1.0, .89, .22, .70, .93, .80), (1.6, .88, .24, .68, .88, .80), (2.25, .86, .28, .62, .78, .78), (2.35, .82, .34, .58, .72, .74)],
          [(-1.65, .74, .95), (-.95, .62, 1.38), (.35, .62, 1.40), (1.05, .74, .95)], 0xB8C0C8, ((-1.42, .37, .30), (1.42, .37, .30)), 1.4, (2.33, .62), (-2.33, .72), .87)


@model(None, "car", 128)
def van():
    other([(-2.25, .84, .36, .80, 1.05, .80), (-2.15, .90, .30, .82, 1.10, .84), (-1.2, .91, .26, .82, 1.12, .84), (0, .91, .24, .82, 1.12, .84), (1.4, .91, .24, .80, 1.10, .84), (2.0, .90, .28, .72, .98, .80), (2.25, .85, .36, .62, .80, .76)],
          [(-2.12, .82, 1.10), (-1.95, .74, 1.92), (.95, .74, 1.94), (1.75, .80, 1.08)], 0x3A7A8A, ((-1.35, .38, .30), (1.38, .38, .30)), 1.9, (2.24, .68), (-2.24, .84), .89)


@model(None, "car", 128)
def coupe():
    other([(-2.2, .82, .32, .60, .80, .74), (-2.1, .88, .26, .64, .86, .78), (-1.2, .90, .22, .66, .88, .80), (0, .89, .20, .64, .86, .80), (1.2, .89, .20, .60, .80, .80), (1.9, .86, .24, .54, .68, .76), (2.2, .78, .30, .46, .56, .68)],
          [(-1.75, .74, .87), (-.62, .58, 1.20), (.12, .58, 1.21), (1.05, .76, .83)], 0xA82A34, ((-1.32, .375, .32), (1.36, .365, .32)), 1.2, (2.17, .52), (-2.17, .66), .87)


# ---- Its light, and out with it ----

def sky(strength):
    W, H = 512, 256
    v, u = np.mgrid[0:H, 0:W]; el = (0.5 - (v + .5) / H) * math.pi; az = ((u + .5) / W - .5) * 2 * math.pi
    ahead, up = np.exp(-(az / 1.15) ** 2), np.clip(np.sin(el), 0, 1)
    low, mid, top = np.array([1.05, .30, .30]), np.array([.32, .075, .34]), np.array([.045, .040, .13])
    k = np.clip(up / .30, 0, 1)[..., None]; q = np.clip((up - .2) / .6, 0, 1)[..., None]
    c = ((low * (1 - k) + mid * k) * (1 - q) + top * q) * (.16 + .84 * ahead[..., None])
    sun = np.hypot(az, el - .16); c = c + np.array([9, 4.2, 1.6]) * np.clip((.20 - sun) / .02, 0, 1)[..., None] + np.array([1.3, .42, .32]) * np.exp(-sun * 3.4)[..., None]
    c[el < 0] = (.03, .016, .045)
    im = bpy.data.images.new("sky", W, H, float_buffer=True, alpha=False); a = np.ones((H, W, 4), np.float32); a[..., :3] = c[::-1]; im.pixels.foreach_set(a.ravel()); im.pack()
    n, l = bpy.context.scene.world.node_tree.nodes, bpy.context.scene.world.node_tree.links
    e = n.new("ShaderNodeTexEnvironment"); e.image = im; tc = n.new("ShaderNodeTexCoord"); mp = n.new("ShaderNodeMapping"); mp.inputs["Rotation"].default_value = (0, 0, -math.pi / 2)
    l.new(tc.outputs["Generated"], mp.inputs[0]); l.new(mp.outputs[0], e.inputs[0]); l.new(e.outputs[0], n["Background"].inputs[0]); n["Background"].inputs[1].default_value = strength


def seen_faces(me, sees):
    """Which faces somebody on the road can see at all."""
    n = len(me.polygons)
    co = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
    polys = [tuple(p.vertices) for p in me.polygons]
    tree = BVHTree.FromPolygons([tuple(v) for v in co], polys)
    lo, hi = co.min(0), co.max(0)
    eyes = []
    if sees == "side":
        for x in (6.5, 10, 16):
            for y in (lo[1] - 90, lo[1] - 35, lo[1] - 14, lo[1] - 4, (lo[1] * 3 + hi[1]) / 4, (lo[1] + hi[1]) / 2, hi[1] - 2):
                eyes.append(Vector((x, y, 1.7)))
    else:
        for x in (-60, -20, -9, 0, 9, 20, 60):
            for y in (-150, -60, -20, -6, -2):
                eyes.append(Vector((x, y, 1.7)))
    keep_ = np.zeros(n, bool)
    for i, p in enumerate(polys):
        c = me.polygons[i].center; pts = [c] + [c + (Vector(co[v]) - c) * .85 for v in p[:8]]
        for e in eyes:
            for q in pts:
                d = q - e; far = d.length; hit = tree.ray_cast(e, d / far, far + .01)
                if hit[2] == i or hit[3] is None or hit[3] > far - .004:
                    keep_[i] = True; break
            if keep_[i]:
                break
    return keep_


def make(name):
    f, size, sees, samples, strength = MODELS[name]
    kit.GROUPS.clear()
    s = begin(); bpy.context.preferences.addons["cycles"].preferences.compute_device_type = "OPTIX"
    for d in bpy.context.preferences.addons["cycles"].preferences.get_devices_for_type("OPTIX"):
        d.use = d.type == "OPTIX"
    s.cycles.device = "GPU"; s.cycles.samples = samples; s.cycles.use_denoising = False
    sky(strength)
    f()
    # What is there is one thing in the end: what shines, and all else.
    ob = [o for o in bpy.context.scene.objects if o.type in ("MESH", "CURVE", "FONT") and "cutter" not in o]
    bpy.ops.object.select_all(action="DESELECT")
    for o in ob:
        if o.type != "MESH":
            o.data.resolution_u = min(o.data.resolution_u, 5)
            if o.type == "CURVE":
                o.data.bevel_resolution = 1 if o.data.bevel_depth < .06 else 2
        o.select_set(True)
    bpy.context.view_layer.objects.active = ob[0]; bpy.ops.object.convert(target="MESH")
    ob = [o for o in bpy.context.selected_objects if o.type == "MESH" and len(o.data.polygons)]
    shines = [o for o in ob if o.data.materials and o.data.materials[0].get("k") == 1]
    rest = [o for o in ob if o not in shines]
    for o in [o for o in bpy.context.scene.objects if "cutter" in o]:
        bpy.data.objects.remove(o)

    def join(what):
        bpy.ops.object.select_all(action="DESELECT")
        for o in what:
            for l in list(o.data.uv_layers):
                if l.name != "UVMap" or size:
                    o.data.uv_layers.remove(l) if size and not any(n.type == "TEX_IMAGE" for mt in o.data.materials for n in mt.node_tree.nodes) else None
            o.select_set(True)
        bpy.context.view_layer.objects.active = what[0]
        if len(what) > 1:
            bpy.ops.object.join()
        o = bpy.context.view_layer.objects.active
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        return o
    out = []
    if rest:
        o = join(rest); me = o.data
        if sees != "car" and size:
            k = seen_faces(me, sees); say(name, "faces", len(k), "seen", int(k.sum()))
            # The others stay while the light is followed, but on their own.
            hidden = o.copy(); hidden.data = me.copy(); bpy.context.collection.objects.link(hidden)
            for ob_, flip in ((o, k), (hidden, ~k)):
                import bmesh
                bm = bmesh.new(); bm.from_mesh(ob_.data); bm.faces.ensure_lookup_table()
                bmesh.ops.delete(bm, geom=[bm.faces[i] for i in np.nonzero(~flip)[0]], context="FACES"); bm.to_mesh(ob_.data); bm.free()
            me = o.data
        ground = quad([(-200, -200, -.01), (200, -200, -.01), (200, 200, -.01), (-200, 200, -.01)], mat("ground", 0x2A262C, .6))
        # The lamps of the street, on both sides of it.
        if sees != "car":
            for y in (-26, 0, 26):
                lamp("still", "AREA", (3.2, y + 6, 7.4), (1, .84, .74), 260, .8)
        on("still")
        bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
        if size:
            layer = me.uv_layers.new(name="light"); me.uv_layers.active = layer; layer.active_render = False
            bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
            bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=.0015, area_weight=0, correct_aspect=False)
            bpy.ops.object.mode_set(mode="OBJECT")
            im = bpy.data.images.new("baked", *size, float_buffer=True, alpha=True)
            for mt in {m for m in me.materials if m}:
                t = mt.node_tree.nodes.new("ShaderNodeTexImage"); t.image = im; mt.node_tree.nodes.active = t; t.select = True
            s.render.bake.margin = 6
            bpy.ops.object.bake(type="COMBINED", pass_filter={"DIRECT", "INDIRECT", "DIFFUSE", "EMIT"}, target="IMAGE_TEXTURES", uv_layer="light")
            a = np.empty(size[0] * size[1] * 4, np.float32); im.pixels.foreach_get(a); a = a.reshape(size[1], size[0], 4)[::-1]
            np.save(work / f"{name}-light.npy", a.astype(np.float32)); say(name, "light", round(float(a[..., :3].mean()), 3))
        else:
            c = me.color_attributes.new("ao", "FLOAT_COLOR", "CORNER"); me.color_attributes.active_color = c
            kind = "AO" if sees == "car" else "COMBINED"
            if kind == "AO":
                s.world.light_settings.distance = 1.2
                bpy.ops.object.bake(type="AO", target="VERTEX_COLORS")
            else:
                bpy.ops.object.bake(type="COMBINED", pass_filter={"DIRECT", "INDIRECT", "DIFFUSE", "EMIT"}, target="VERTEX_COLORS")
        bpy.data.objects.remove(ground)
        out.append(o)
    if shines:
        out.append(join(shines))
    parts = []
    for o in out:
        me = o.data; me.calc_loop_triangles(); n = len(me.loop_triangles)
        lo = np.empty(n * 3, np.int32); me.loop_triangles.foreach_get("loops", lo); ve = np.empty(n * 3, np.int32); me.loop_triangles.foreach_get("vertices", ve); mi = np.empty(n, np.int32); me.loop_triangles.foreach_get("material_index", mi)
        co = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
        nr = np.empty(len(me.loops) * 3, np.float32); me.corner_normals.foreach_get("vector", nr); nr = nr.reshape(-1, 3)
        A = np.zeros((n * 3, 16), np.float32)   # Place, normal, uv, colour, kind, roughness, metal, openness, special
        A[:, :3], A[:, 3:6] = co[ve], nr[lo]
        ms = me.materials; mm = np.repeat(mi, 3)
        table = np.array([[*(m.get("c") or [0, 0, 0]), m.get("k", 0 if size else 2), m.get("r", .8), m.get("m", 0), m.get("s", 0)] for m in ms], np.float32)
        q = table[mm]; A[:, 8:11], A[:, 11], A[:, 12], A[:, 13], A[:, 15], A[:, 14] = q[:, :3], q[:, 3], q[:, 4], q[:, 5], q[:, 6], 1
        if "light" in me.uv_layers:
            uv = np.empty(len(me.loops) * 2, np.float32); me.uv_layers["light"].data.foreach_get("uv", uv); A[:, 6:8] = uv.reshape(-1, 2)[lo] * (1, -1) + (0, 1)
        if "ao" in me.color_attributes:
            c = np.empty(len(me.loops) * 4, np.float32); me.color_attributes["ao"].data.foreach_get("color", c); c = c.reshape(-1, 4)[lo]
            if sees == "car":
                A[:, 14] = c[:, 0]
            else:
                A[:, 8:11] = c[:, :3]
        parts.append(A)
    a = np.concatenate(parts); np.save(work / f"{name}.npy", a); say(name, "triangles", len(a) // 3)


for n in (only or MODELS):
    make(n)
