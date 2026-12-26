"""The arcade: a room full of machines, built from numbers, and the light in it, one group of lights at a time.
python arcade.py <work> <art> [width] [samples] [group ...]
The crane machines at the right are not here: the app draws them itself, see CraneScene.cs and tools/CraneShots. OLD=1 puts in what stood there before."""
import json
import math
import os
import sys
from pathlib import Path

import numpy as np

from kit import *

work, art = Path(sys.argv[1]), Path(sys.argv[2]).resolve(); work.mkdir(parents=True, exist_ok=True)
wide = int(sys.argv[3]) if len(sys.argv) > 3 else 960
samples = int(sys.argv[4]) if len(sys.argv) > 4 else 32
only = sys.argv[5:]
old = bool(os.environ.get("OLD"))
R = np.random.default_rng(3)
begin()

black = mat("black", 0x0B0B0D, .42, bump=.35, grain=420)
gloss = mat("gloss", 0x08080A, .12, coat=.6)
panel = mat("panel", 0x141417, .32, bump=.25, grain=500)
steel = mat("steel", 0xA8A8AE, .28, 1.0, bump=.1, grain=300)
dull = mat("dull", 0x55565C, .42, 1.0)
rubber = mat("rubber", 0x0A0A0A, .8)
wallm = mat("wall", 0x3A2C66, .85, veins=0x2E2354, grain=3, bump=.3)
dado = mat("dado", 0x0E0B18, .55, veins=0x161022, grain=4, bump=.2)
tile = mat("tile", 0x0C0B12, .95, bump=.8, grain=120)
grid_ = mat("grid", 0x08080C, .6)
maroon = mat("maroon", 0x5A1420, .45, bump=.2, coat=.2)
knobs = {c: mat(f"knob{c:x}", c, .25, coat=.7) for c in (0xE0202C, 0x1E5AE0, 0xF0C020, 0x20A848, 0xF0F0F0, 0xF07818)}
glassy = mat("glassy", 0xFFFFFF, .03, through=1, ior=1.12)

PANES = []
def hidden(m):
    """The light of a screen falls on the room, but the eye sees only a mask, where the games will be."""
    n, l = m.node_tree.nodes, m.node_tree.links; b = n["Principled BSDF"]; s = b.inputs["Emission Strength"]; p = n.new("ShaderNodeLightPath"); v, k = n.new("ShaderNodeValue"), n.new("ShaderNodeValue"); a, c, d, e = (n.new("ShaderNodeMath") for _ in range(4))
    a.operation = "SUBTRACT"; a.inputs[0].default_value = 1; l.new(p.outputs[0], a.inputs[1]); c.operation = d.operation = "MULTIPLY"; l.new(a.outputs[0], c.inputs[0]); l.new(v.outputs[0], c.inputs[1]); l.new(p.outputs[0], d.inputs[0]); l.new(k.outputs[0], d.inputs[1]); l.new(c.outputs[0], e.inputs[0]); l.new(d.outputs[0], e.inputs[1]); l.new(e.outputs[0], s)
    for g in GROUPS.values():
        for i, (w, much) in enumerate(g):
            if w == s: g[i] = (v.outputs[0], much)
    GROUPS.setdefault("mask", []).append((k.outputs[0], 1.0))
SCREENS = []  # The four corners of each screen, which game it shows, and which group it lights.
def rounded(profile, x0, x1, m, at, trim, picture=None):
    """The side of a machine, with its artwork and the coloured strip around its edge."""
    o = slab(profile, x0, x1, picture or black, at=at)
    x = (x0 + x1) / 2
    tube([(x, d, z) for d, z in profile], .0095, trim, at=at, closed=True)
    return o
def stick(at, x, d, z, colour, tip):
    m = at @ Matrix.Translation((x, d, z)) @ Matrix.Rotation(tip, 4, "X")
    lathe([(.021, 0), (.020, .003)], rubber, m, 20); tube([(0, 0, 0), (0, 0, .055)], .0042, steel, at=m); ball(m @ Vector((0, 0, .066)), .0165, knobs[colour])
def button(at, x, d, z, colour, tip, r=.0135):
    m = at @ Matrix.Translation((x, d, z)) @ Matrix.Rotation(tip, 4, "X"); lathe([(r * 1.35, 0), (r * 1.35, .004), (r * 1.05, .006)], knobs[colour], m, 24); lathe([(r * .92, .004), (r * .92, .010), (r * .75, .0115)], knobs[colour], m, 24)
def door(at, x, d, z, double=False):
    """Where coins go in: a plate of steel, one narrow light, and the box below."""
    box((x - .125, d - .010, z), (x + .125, d + .004, z + .30), dull, at=at, bevel=.004)
    box((x - .108, d - .015, z + .155), (x + .108, d, z + .285), panel, at=at, bevel=.003); box((x - .108, d - .015, z + .015), (x + .108, d, z + .140), panel, at=at, bevel=.003)
    box((x - .080, d - .020, z + .185), (x - .035, d, z + .262), steel, at=at, bevel=.002); box((x - .062, d - .0215, z + .205), (x - .055, d, z + .245), coin, at=at)
    if double: box((x + .035, d - .020, z + .185), (x + .080, d, z + .262), steel, at=at, bevel=.002); box((x + .055, d - .0215, z + .205), (x + .062, d, z + .245), coin, at=at)
    lathe([(.010, 0), (.010, .006)], steel, at @ Matrix.Translation((x + .085, d - .014, z + .075)) @ Matrix.Rotation(math.pi / 2, 4, "X"), 18)
coin = mat("coin", 0x300404, .4, glow=0xFF2A18, bright=5, group="lamps")

def upright(x, y, turned, game, trim, w=.64, high=1.80, kind="stick", group=0, lit=True):
    """A machine to stand at. Its front looks to -y before it is turned."""
    at = place(x, y, 0, turned); h = high - 1.80; hw = w / 2
    t = mat("trim", trim, .35, coat=.3); side = mat("side", picture=art / f"side-{game}.png", rough=.35, coat=.35, wear=.35)
    P = [(.36, .0), (-.24, .0), (-.24, .10), (-.27, .12), (-.27, .80), (-.42, .90), (-.42, .985), (-.17, 1.075), (-.055, 1.50 + h), (-.27, 1.575 + h), (-.30, 1.76 + h), (-.25, 1.80 + h), (.22, 1.80 + h), (.36, 1.62 + h)]
    P = P[::-1]
    for s in (-1, 1): rounded(P, s * hw - .009, s * hw + .009, black, at, t, side)
    i = hw - .009
    box((-i, -.225, .0), (i, .34, .115), black, at=at)                            # the foot,
    box((-i, -.250, .115), (i, .34, .82), panel, at=at)                              # the front with the coin door,
    box((-i, .30, .1), (i, .345, 1.6 + h), black, at=at)
    if game in ("comet", "coast", "deep", "keep"): quad([(-i + .015, -.2515, .13), (i - .015, -.2515, .13), (i - .015, -.2515, .80), (-i + .015, -.2515, .80)], mat("front", picture=art / f"frame-{game}-front.png", rough=.35, coat=.3), at=at)
    door(at, 0, -.253, .30, w > .7)
    slab([(-.250, .80), (-.405, .895), (-.405, .965), (-.155, 1.055), (-.10, .80)], -i, i, panel, at=at)
    # The board: its artwork, sticks and buttons.
    tip = math.atan2(.09, .25); c = math.cos(tip); q = lambda d: .9685 + (d + .405) * .36
    quad([(-i, -.404, q(-.404)), (i, -.404, q(-.404)), (i, -.156, q(-.156)), (-i, -.156, q(-.156))], mat("board", picture=art / f"board-{game}.png", rough=.30, coat=.4), at=at)
    if kind == "stick":
        for s, col in (((-1, 0xE0202C), (1, 0x1E5AE0)) if w > .6 else ((0, 0xE0202C),)):
            cx = s * i * .50; stick(at, cx - .085, -.29, q(-.29), col, tip)
            for k in range(3): button(at, cx + .005 + .042 * k, -.285 + .012 * (k == 1), q(-.285 + .012 * (k == 1)), col if k < 2 else 0xF0F0F0, tip)
        for s in (-.03, .03): button(at, s, -.185, q(-.185), 0xF0F0F0, tip, .010)
    elif kind == "wheel":
        m = at @ Matrix.Translation((0, -.40, 1.07)) @ Matrix.Rotation(1.05, 4, "X"); tube([(.135 * math.cos(a), .135 * math.sin(a), 0) for a in np.linspace(0, 6.283, 48)], .0145, rubber, at=m, closed=True); lathe([(.035, -.03), (.035, .004), (.02, .012)], steel, m)
        for a in (.4, 2.74, 4.71): tube([(0, 0, 0), (.13 * math.cos(a), .13 * math.sin(a), 0)], .009, steel, at=m)
        tube([(0, -.33, .99), (0, -.40, 1.07)], .022, dull, at=at); stick(at, .22, -.28, q(-.28), 0x20A848, tip); [box((s - .035, -.37, .05), (s + .035, -.25, .10), steel, at=at, bevel=.006) for s in (-.02, .09)]
    else:
        ball(at @ Vector((0, -.285, q(-.285) + .012)), .040, knobs[0xF0F0F0]); [button(at, s * .16, -.28, q(-.28), 0xE0202C, tip) for s in (-1, -.72, .72, 1)]
    # The screen, set back behind smoked glass, with a frame of artwork around it.
    sl = lambda z: -.150 + (z - 1.075) / (.425 + h) * .115; z0, z1 = 1.085, 1.545 + h; off = .055
    fr = mat("frame", picture=art / f"frame-{game}.png", rough=.4)
    sw = min(i - .055, .285 if w > .7 else .25); sh = (z1 - z0) * .5 - .052; zc = (z0 + z1) / 2 + .008
    C = lambda x_, z_, o=0.0: (x_, sl(z_) + off + o, z_)
    V = [C(-i, z0), C(i, z0), C(i, z1), C(-i, z1), C(-sw, zc - sh), C(sw, zc - sh), C(sw, zc + sh), C(-sw, zc + sh)]
    uv = lambda p: ((p[0] + i) / (2 * i), (p[2] - z0) / (z1 - z0)); f = [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    put(V, f, fr, uv=[uv(V[k]) for g in f for k in g], at=at)
    B = [C(-sw, zc - sh, .028), C(sw, zc - sh, .028), C(sw, zc + sh, .028), C(-sw, zc + sh, .028)]
    put(V[4:] + B, [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], gloss, at=at)
    m = mat("crt", 0x050507, .10, glow=0xFFFFFF, bright=1.6, group=f"glow{group}"); hidden(m); quad(B, m, at=at); SCREENS.append(([tuple(at @ Vector(p)) for p in B], game, group))
    g = quad([C(-i, z0, -off * .9), C(i, z0, -off * .9), C(i, z1, -off * .9), C(-i, z1, -off * .9)], glassy, at=at); g.visible_shadow = False; PANES.append(g)
    # Where sound comes out, and the sign above.
    box((-i, -.10, 1.545 + h), (i, .30, 1.79 + h), black, at=at)
    quad([(-i, -.255, 1.578 + h), (i, -.255, 1.578 + h), (i, -.075, 1.535 + h), (-i, -.075, 1.535 + h)], panel, at=at)
    for s in (-1, 1):
        for a in range(4): box((s * i * .5 - .06, -.225 + a * .032, 1.545 + h), (s * i * .5 + .06, -.212 + a * .032, 1.582 + h), gloss, at=at)
    y0, y1 = 1.592 + h, 1.752 + h; d0, d1 = -.262, -.288
    quad([(-i, d0, y0), (i, d0, y0), (i, d1, y1), (-i, d1, y1)], mat("sign", 0x101010, .18, coat=.5, glow=art / f"sign-{game}.png", bright=2.3 if lit else .0, group="signs"), at=at)
    for z, d in ((y0 - .004, d0 - .004), (y1 + .004, d1 - .004)): tube([(-i, d, z), (i, d, z)], .0075, dull, at=at)
    if lit: lamp("signs", "AREA", at @ Vector((0, -.30, 1.66 + h)), {"comet": (.75, .45, 1), "coast": (1, .45, .55), "bricks": (.35, .55, 1), "jewels": (.35, 1, .85), "roofs": (.55, .55, 1), "keep": (1, .45, .18), "deep": (.35, .8, 1)}[game], 1.7, w * .9, to=at @ Vector((0, -1.2, 1.0)), high=.13)
    return at

def pinball(x, y, turned, k, group):
    at = place(x, y, 0, turned); w = .285; art_ = art / f"side-{('keep', 'deep', 'comet')[k]}.png"; sd = mat("ps", picture=art_, rough=.35, coat=.35)
    P = [(-.72, .60), (-.72, .90), (.62, 1.03), (.62, .56)]
    for s in (-1, 1): slab(P, s * w - .010, s * w + .010, sd, at=at); tube([(s * w, -.735, .905), (s * w, .62, 1.036)], .012, steel, at=at); [tube([(s * (w + .004), d, .62), (s * (w + .012), d + (-.02 if d < 0 else .02), .02)], .017, steel, at=at) for d in (-.68, .56)]; button(at, s * (w + .012), -.62, .80, 0xE0202C, 0)
    box((-w, -.73, .60), (w, -.70, .895), sd, at=at); tube([(-w, -.735, .905), (w, -.735, .905)], .014, steel, at=at); box((-w, -.72, .56), (w, .62, .60), black, at=at)
    door(at @ Matrix.Translation((0, 0, .0)), 0, -.728, .615); m = at @ Matrix.Translation((.235, -.735, .76)) @ Matrix.Rotation(math.pi / 2, 4, "X"); lathe([(.012, 0), (.010, .05), (.018, .055), (.016, .07)], steel, m, 20)
    F = [(-w + .012, -.70, .845), (w - .012, -.70, .845), (w - .012, .60, .965), (-w + .012, .60, .965)]
    quad(F, mat("field", picture=art / f"field-{k}.png", rough=.18, coat=.6, glow=art / f"field-{k}.png", bright=.55, group="signs"), at=at)
    fz = lambda d: .845 + (d + .70) / 1.30 * .12
    for u, v in ((0, .34), (-.10, .22), (.10, .21)): q = at @ Matrix.Translation((u, v, fz(v))); lathe([(.036, 0), (.030, .02), (.042, .036), (.040, .046)], knobs[0xF0F0F0], q, 28); lathe([(.030, .046), (.028, .052)], mat("cap", 0xE02030, .3, glow=0xFF5040, bright=6, group=("lampa", "lampb")[k % 2]), q, 28)
    for j in range(26): u, v = R.uniform(-.24, .24), R.uniform(-.45, .55); q = at @ Matrix.Translation((u, v, fz(v))); lathe([(.006, 0), (.008, .02), (.004, .026)], mat("post", 0xF8F0E0, .4, glow=[0xFFD070, 0xFF5030, 0x50C0FF][j % 3], bright=5, group=("lampa", "lampb", "signs")[j % 3]), q, 10)
    for s in (-1, 1): r = [(s * .20, -.10, 0), (s * .23, .15, .05), (s * .20, .40, .08), (s * .05, .52, .09)]; tube([(p[0], p[1], fz(p[1]) + p[2] + .01) for p in r], .005, steel, at=at); tube([(s * .13, -.42, fz(-.42) + .02), (s * .03, -.50, fz(-.5) + .02)], .012, knobs[0xF0C020], at=at)
    g = quad([(-w, -.71, .900), (w, -.71, .900), (w, .60, 1.026), (-w, .60, 1.026)], glassy, at=at); g.visible_shadow = False
    # The head, with its picture lit from behind.
    box((-.335, .34, 1.06), (.335, .66, 1.74), sd, at=at, bevel=.012); box((-.30, .42, .95), (.30, .60, 1.08), black, at=at)
    quad([(-.300, .338, 1.10), (.300, .338, 1.10), (.300, .338, 1.70), (-.300, .338, 1.70)], mat("glass_", 0x101010, .12, coat=.8, glow=art / f"glass-{k}.png", bright=1.9, group="signs"), at=at)
    for a, b in (((-.315, 1.085), (.315, 1.085)), ((-.315, 1.715), (.315, 1.715)), ((-.315, 1.085), (-.315, 1.715)), ((.315, 1.085), (.315, 1.715))): tube([(a[0], .334, a[1]), (b[0], .334, b[1])], .012, steel, at=at)
    lamp("signs", "AREA", at @ Vector((0, .30, 1.4)), [(1, .5, .22), (.35, .8, 1), (.8, .5, 1)][k], 2.2, .55, to=at @ Vector((0, -1, .9)), high=.5)

def claw(x, y, turned):
    """A crane over a heap of toys."""
    at = place(x, y, 0, turned); w = .42; red = mat("clawred", 0xC01E2E, .3, coat=.5); yel = mat("clawyel", 0xF0B820, .3, coat=.5)
    box((-w, -w, .06), (w, w, .80), red, at=at, bevel=.012); box((-w + .02, -w + .02, 0), (w - .02, w - .02, .07), black, at=at); box((-w, -w, 1.72), (w, w, 2.02), red, at=at, bevel=.012)
    for a in (-1, 1):
        for b in (-1, 1): box((a * (w - .022) - .022, b * (w - .022) - .022, .78), (a * (w - .022) + .022, b * (w - .022) + .022, 1.74), steel, at=at, bevel=.004)
    for s in (-1, 1): q = quad([(s * (w - .01), -w, .80), (s * (w - .01), w, .80), (s * (w - .01), w, 1.72), (s * (w - .01), -w, 1.72)], glassy, at=at); q.visible_shadow = False
    q = quad([(-w, -w + .01, .80), (w, -w + .01, .80), (w, -w + .01, 1.72), (-w, -w + .01, 1.72)], glassy, at=at); q.visible_shadow = False
    quad([(-w, w - .03, .80), (w, w - .03, .80), (w, w - .03, 1.72), (-w, w - .03, 1.72)], mat("clawback", 0x9A4AC8, .5), at=at)
    slab([(-w - .16, .86), (-w - .16, .91), (-w, .95), (-w, .74)], -.30, .30, panel, at=at, bevel=.006); stick(at, -.12, -w - .09, .932, 0xE0202C, .25); button(at, .12, -w - .09, .930, 0xF0C020, .25, .026); door(at, .16, -w - .004, .36); box((-.34, -w - .012, .18), (-.06, -w + .01, .46), gloss, at=at, bevel=.006); box((-.36, -w - .008, .16), (-.04, -w + .01, .48), steel, at=at, bevel=.006)
    toys = [mat(f"toy{i}", c, .95, sheen=.8, bump=.6, grain=160) for i, c in enumerate((0xF07AA8, 0x5AB0F0, 0xF8D048, 0x7AD08A, 0xF09048, 0xB88AE8, 0xF4F0E8, 0xA8784A))]; eye = mat("eye", 0x0A0A0A, .15)
    P = []
    for i in range(420):
        r = R.uniform(.062, .082); p = np.array([R.uniform(-w + .09, w - .09), R.uniform(-w + .10, w - .12), .84 + R.random() * .20 * (1 + .3 * math.sin(i))])
        if all(np.linalg.norm(p - q) > (r + s) * .80 for q, s in P): P.append((p, r))
    for i, (p, r) in enumerate(P):
        m = toys[R.integers(8)]; q = at @ Matrix.Translation(p) @ Matrix.Rotation(R.uniform(-.9, .9), 4, "Z") @ Matrix.Rotation(R.uniform(-.7, .5), 4, "X"); G = lambda v, s, mm=m, sq=(1, 1, 1): ball(q @ Vector([k * r for k in v]), r * s, mm, sq, n=2)
        G((0, 0, 0), .92); G((0, .1, -.9), .85); tall = R.random() < .35
        for s in (-1, 1): G((s * (.45 if tall else .62), 0, 1.25 if tall else .75), .30, sq=(.7, .6, 2.0) if tall else (1, .6, 1)); G((s * .34, -.84, .18), .11, eye); G((s * .75, -.35, -.75), .30)
        G((0, -.80, -.12), .28, toys[6], (1.2, .7, .85)); G((0, -1.0, -.02), .09, eye)
    tube([(-.0, .02, 1.72), (0, .02, 1.42)], .006, steel, at=at); lathe([(.04, 1.36), (.045, 1.40), (.02, 1.44)], steel, at @ Matrix.Translation((0, .02, 0))); box((-w + .03, .0, 1.69), (w - .03, .04, 1.71), steel, at=at); box((-.05, -.04, 1.64), (.05, .08, 1.70), red, at=at, bevel=.006)
    for k in range(3): a = 2.09 * k + .5; tube([(0, .02, 1.37), (.075 * math.cos(a), .02 + .075 * math.sin(a), 1.33), (.085 * math.cos(a), .02 + .085 * math.sin(a), 1.26), (.040 * math.cos(a), .02 + .040 * math.sin(a), 1.20)], .006, steel, at=at)
    tb = mat("clawtube", 0xFFFFFF, .4, glow=(1.0, .93, .86), bright=9, group="signs")
    for s in (-1, 1): tube([(s * (w - .05), -w + .05, .84), (s * (w - .05), -w + .05, 1.70)], .010, tb, at=at)
    for s in (-1, 1): lamp("signs", "AREA", at @ Vector((s * .2, -.05, 1.70)), (1, .92, .85), 9, .3, to=at @ Vector((0, 0, .8)))
    g = quad([(-w + .02, -w - .004, 1.745), (w - .02, -w - .004, 1.745), (w - .02, -w - .004, 1.995), (-w + .02, -w - .004, 1.995)], mat("clawsign", picture=work / "claw.png", rough=.3, glow=work / "claw.png", bright=1.8, group="signs"), at=at)
    for i in range(22): t = i / 22 * 4; s = int(t); f = t - s; u, v = [(-1 + 2 * f, 0), (1, f), (1 - 2 * f, 1), (-1, 1 - f)][s]; ball(at @ Vector((u * (w - .012), -w - .012, 1.738 + .264 * v)), .0095, mat("clawbulb", 0xFFE8C0, .4, glow=0xFFC860, bright=14, group=("lampa", "lampb")[i % 2]), n=1)

def stool(x, y): lathe([(.165, .0), (.17, .012), (.05, .03), (.024, .05), (.024, .56), (.05, .60)], steel, place(x, y)); lathe([(.150, .60), (.172, .615), (.176, .65), (.160, .672), (.0, .678)], maroon, place(x, y))

from PIL import Image, ImageDraw, ImageFont
import subprocess
def font(name, size): return ImageFont.truetype(subprocess.run(["fc-match", "-f", "%{file}", name], capture_output=True, text=True).stdout, size)
im = Image.new("RGB", (1000, 300), (190, 24, 40)); d = ImageDraw.Draw(im); [d.polygon([(500, 340), (500 + 900 * math.cos(a), 340 + 900 * math.sin(a)), (500 + 900 * math.cos(a + .09), 340 + 900 * math.sin(a + .09))], fill=(232, 52, 50)) for a in np.arange(-math.pi, 0, .18)]; d.text((500, 150), "GRAB A PAL", font=font("Archivo Black", 142), fill=(255, 226, 90), anchor="mm", stroke_width=9, stroke_fill=(70, 8, 30)); im.save(work / "claw.png")

for g in ("comet", "coast", "deep", "keep"): q = Image.open(art / f"side-{g}.png").crop((0, 560, 760, 1400)); Image.eval(q, lambda v: int(v * .8)).save(art / f"frame-{g}-front.png")
# ---- The room ----
X0, X1, Y0, Y1, H = -3.35, 3.75 if old else 15.0, -7.5, 0.0, 2.95  # The row of crane machines goes on to the right.
carpet = mat("carpet", picture=art / "carpet.png", rough=1, sheen=.08, bump=1.0, grain=420, tile=((X1 - X0) / 1.55, (Y1 - Y0) / 1.55), wear=.25)
FLOOR = quad([(X0, Y0, 0), (X1, Y0, 0), (X1, Y1, 0), (X0, Y1, 0)], carpet)
box((X0, Y1, 0), (X1, Y1 + .1, H), wallm); box((X0 - .1, Y0, 0), (X0, Y1, H), wallm); box((X1, Y0, 0), (X1 + .1, Y1, H), wallm); box((X0, Y0, H), (X1, Y1, H + .1), tile)
for a, b in (((X0, Y1 - .025, 0), (X1, Y1, .95)), ((X0, Y0, 0), (X0 + .025, Y1, .95)), ((X1 - .025, Y0, 0), (X1, Y1, .95))): box(a, b, dado)
for x in np.arange(X0, X1, .60): box((x - .012, Y0, H - .012), (x + .012, Y1, H + .001), grid_)
for y in np.arange(Y0, Y1, .60): box((X0, y - .012, H - .012), (X1, y + .012, H + .001), grid_)
# Tubes of light along the walls, where wall and ceiling meet and above the panels.
pinkt, cyant = mat("pinkt", 0xFFFFFF, .4, glow=(1.0, .16, .58), bright=7, group="tubes"), mat("cyant", 0xFFFFFF, .4, glow=(.12, .62, 1.0), bright=7, group="tubes")
def neon(p, m, r=.011): tube(p, r, m)
for z, m in ((H - .16, pinkt), (H - .23, cyant)):
    neon([(X0 + .06, -.06, z), (X1 - .06, -.06, z)], m); neon([(X0 + .06, Y0 + .1, z), (X0 + .06, -.06, z)], m); neon([(X1 - .06, Y0 + .1, z), (X1 - .06, -.06, z)], m)
lamp("tubes", "AREA", ((X0 + X1) / 2, -.12, H - .19), (.72, .26, 1.0), 2.5 * (X1 - X0 - .7), X1 - X0 - .7, to=((X0 + X1) / 2, -1.2, 0), high=.1)
for s, x in ((1, X0 + .12), (-1, X1 - .12)): lamp("tubes", "AREA", (x, -3.4, H - .19), (.72, .26, 1.0), 12, .1, to=(x + s * 1.3, -3.4, 0), high=6)
# Few lamps are left on in the ceiling.
for x, y, w in ((-1.0, -2.1, 26), (1.55, -1.7, 22), (.3, -4.6, 20), *(() if old else ((4.6, -2.0, 24), (7.6, -1.8, 22), (10.6, -2.0, 24), (13.4, -1.8, 22)))): lathe([(.07, H - .02), (.075, H - .004)], dull, place(x, y)); lathe([(.05, H - .022), (.05, H - .02)], mat("spotl", 0xFFFFFF, .5, glow=(1, .78, .5), bright=10, group="room"), place(x, y)); lamp("room", "SPOT", (x, y, H - .05), (1.0, .74, .48), w, .05, to=(x, y, 0), spread=1.75)
lamp("room", "AREA", (.2, -4.6, H - .1), (.42, .36, 1.0), 11, 4.5, to=(.2, -4.6, 0), high=4.5)
for x in () if old else (4.7, 9.2, 13.7): lamp("room", "AREA", (x, -4.6, H - .1), (.42, .36, 1.0), 11, 4.5, to=(x, -4.6, 0), high=4.5)
# The sign on the wall: glass tubes, bent and full of light.
import glob
script = [f for f in glob.glob("/usr/share/fonts/**/*", recursive=True) if "Montserrat" in f][:1]
nx, nz = .17, 2.36
face = subprocess.run(["fc-match", "-f", "%{file}", "Archivo Black"], capture_output=True, text=True).stdout
back = place(nx, -.035, nz - .13) @ Matrix.Rotation(math.pi / 2, 4, "X")
words("GAME PALACE", face, .34, mat("nback", 0x1A0A18, .5), place(nx, -.012, nz - .13) @ Matrix.Rotation(math.pi / 2, 4, "X"), deep=.008)
words("GAME PALACE", face, .34, mat("nsign", 0xFFFFFF, .4, glow=(1.0, .10, .36), bright=17, group="neon"), back, line=.0062)
star = lambda cx, cz, r: [(cx + (r if k % 2 == 0 else r * .42) * math.sin(k * math.pi / 5), -.04, cz + (r if k % 2 == 0 else r * .42) * math.cos(k * math.pi / 5)) for k in range(10)]
gold = mat("nstar", 0xFFFFFF, .4, glow=(1.0, .62, .12), bright=17, group="neon")
for s in (-1, 1): tube(star(nx + s * 1.52, nz, .125), .0062, gold, closed=True); tube(star(nx + s * 1.52, nz, .070), .005, gold, closed=True)
lamp("neon", "AREA", (nx, -.10, nz), (1.0, .16, .36), 15, 2.6, to=(nx, -1.4, nz - .8), high=.25)

ROOM = set(bpy.data.objects)
# ---- What stands in it ----
gap = .045; x = -2.10
row = [("keep", 0xD07A1C, .64, 1.80, "stick", 0), ("comet", 0x8A3CFF, .64, 1.84, "stick", 1), ("bricks", 0xE8303C, .60, 1.72, "ball", 2), ("coast", 0x18B8E8, .74, 1.86, "wheel", 0), ("jewels", 0x20B890, .62, 1.76, "stick", 1)]
for g, c, w, h, k, l in row: upright(x + w / 2, -.42 + R.uniform(-.015, .015), R.uniform(-.018, .018), g, c, w, h, k, l); x += w + gap
def gone(make):
    """What the picture had before is made and taken away again, so that chance goes on as it did and all the rest stands where it stood."""
    there = set(bpy.data.objects); lights = {g: list(a) for g, a in GROUPS.items()}; make(); new = [o for o in bpy.data.objects if o not in there]
    if old: return
    for o in new: bpy.data.objects.remove(o)
    GROUPS.clear(); GROUPS.update(lights)
gone(lambda: claw(x + .60, -.52, -.10))
def change():
    box((x + 1.17, -.42, 0), (X1 - .05, -.02, 1.55), mat("change", 0x203858, .35, coat=.3), bevel=.012)
    im = Image.new("RGB", (700, 380), (8, 40, 96)); d = ImageDraw.Draw(im); d.text((350, 130), "CHANGE", font=font("Archivo Black", 138), fill=(255, 220, 80), anchor="mm"); d.text((350, 285), "COINS & TOKENS", font=font("Archivo Black", 62), fill=(250, 250, 250), anchor="mm"); im.save(work / "change.png")
    cx0, cx1 = x + 1.17, X1 - .05
    quad([(cx0 + .03, -.424, 1.10), (cx1 - .03, -.424, 1.10), (cx1 - .03, -.424, 1.50), (cx0 + .03, -.424, 1.50)], mat("changes", glow=work / "change.png", bright=1.6, group="signs", rough=.3)); box((cx0 + .10, -.44, .62), (cx0 + .34, -.40, .92), steel, bevel=.006); box((cx0 + .16, -.446, .82), (cx0 + .28, -.43, .84), gloss); box((cx0 + .08, -.48, .40), (cx0 + .36, -.40, .52), steel, bevel=.01)
if old: change()
# Along the left wall, seen from the side.
for i, (g, c, y, k, l) in enumerate((("deep", 0x18A0D8, -1.42, "stick", 2), ("roofs", 0xE05AB0, -2.13, "stick", 0), ("comet", 0xF0A020, -2.83, "stick", 1), ("bricks", 0x3A7AF0, -3.52, "stick", 2))): upright(X0 + .42, y, math.pi / 2 + R.uniform(-.02, .02), g, c, .64, 1.80 + .05 * (i % 2), k, l)
# Pinball at the right.
for k, y in enumerate((-1.50, -2.32, -3.14) if old else ()): pinball(X1 - 1.10 - .10 * k, y, -math.pi / 2 - .16, k, 0)
stool(-1.38, -1.30); stool(-.02, -1.42); stool(-2.22, -2.24)
# Posters on the walls.
for i, (x, z) in enumerate(((2.80, 2.18),) if old else ()): quad([(x - .24, -.012, z - .34), (x + .24, -.012, z - .34), (x + .24, -.012, z + .34), (x - .24, -.012, z + .34)], mat("poster", picture=art / f"poster-{i}.png", rough=.35, coat=.3))
for i, y in ((1, -1.75), (2, -2.75)): quad([(X0 + .012, y - .26, 1.98), (X0 + .012, y + .26, 1.98), (X0 + .012, y + .26, 2.62), (X0 + .012, y - .26, 2.62)], mat("poster", picture=art / f"poster-{i}.png", rough=.35, coat=.3))
for i, y in ((0, -2.0), (1, -2.9)) if old else (): quad([(X1 - .012, y + .26, 1.98), (X1 - .012, y - .26, 1.98), (X1 - .012, y - .26, 2.62), (X1 - .012, y + .26, 2.62)], mat("poster", picture=art / f"poster-{i}.png", rough=.35, coat=.3))

# ---- What is seen ----
cam = camera((1.10, -5.60, 1.56), (-.27, 0, 1.06), .715, (wide, wide * 9 // 16))
S = [dict(corners=[[round(q, 5) for q in seen(p)[:2]] for p in c], game=g, group=l) for c, g, l in SCREENS]; (work / "screens.json").write_text(json.dumps(S, indent=1)); say([(s["game"], s["corners"][0]) for s in S])
if os.environ.get("PART"): q = [float(v) for v in os.environ["PART"].split(",")]; r = bpy.context.scene.render; r.use_border = r.use_crop_to_border = True; r.border_min_x, r.border_max_x, r.border_min_y, r.border_max_y = q
GROUPS["signs"] += GROUPS.pop("lamps")
GROUPS["still"] = [(w, m * (1.5 if g == "room" else 1)) for g in ("room", "tubes", "signs") for w, m in GROUPS.pop(g)]
if not only: only = ["mask", "still", "neon", "glow0", "glow1", "glow2", *(("lampa", "lampb") if old else ("wall", "floor", "ceiling"))]
STANDS = [o for o in bpy.data.objects if o.type != "LIGHT" and o not in ROOM]
for g in only:
    if g in ("wall", "floor", "ceiling"): continue
    for p in PANES: p.visible_camera = g in ("still", "neon")
    on(g); c = bpy.context.scene.cycles; c.max_bounces = 0 if g == "mask" else 7
    render(work, g, 24 if g == "mask" else samples if g == "still" else max(8, samples * 2 // 3))
if "mask" in only:
    for p in PANES: p.hide_viewport = True
    bpy.context.view_layer.update(); np.save(work / "far.npy", distances(work, (wide // 2, wide * 9 // 32)))
# The room by itself, straight from the front, from above and from below, for wherever one goes in it: x from X0 to 14, and what stands there only throws its shadow.
def flat(name, at, to, across, high, dots, up=None):
    for o in STANDS: o.visible_camera = False
    c = camera(at, to, 1, (round(across * dots), round(high * dots))); c.data.type, c.data.sensor_fit, c.data.ortho_scale = "ORTHO", "HORIZONTAL", across
    if up: c.rotation_euler = up
    for l in ("still", "neon"): on(l); bpy.context.scene.cycles.max_bounces = 7; render(work, f"{name}-{l}", samples)
XE = 14.0; mid = (X0 + XE) / 2
if "wall" in only: flat("wall", (mid, -.9, H / 2), (mid, 0, H / 2), XE - X0, H, 295 * wide / 2560)
if "ceiling" in only: flat("ceiling", (mid, -3.25, 1.6), (mid, -3.25, H), XE - X0, 6.5, 100 * wide / 2560, (math.pi, 0, 0))
if "floor" in only:
    # Only its light: the app lays the carpet itself, which stays sharp from near.
    FLOOR.data.materials[0] = mat("light", 0xBCBCBC, rough=1, wear=.25)
    flat("floor", (mid, -3.25, 1.6), (mid, -3.25, 0), XE - X0, 6.5, 100 * wide / 2560, (0, 0, 0))
# The old cabinets and stools as shapes, on which the app lays the picture. Where that shows nothing of them they have the colour of what they are made of.
if "wall" in only:
    from PIL import Image as I
    def tone(m):
        b = m.node_tree.nodes.get("Principled BSDF"); q = [n.image for n in m.node_tree.nodes if n.type == "TEX_IMAGE" and n.image]
        if q: a = np.empty(len(q[0].pixels), np.float32); q[0].pixels.foreach_get(a); return a.reshape(-1, 4)[:, :3].mean(0) ** 2.2
        return np.array(b.inputs["Base Color"].default_value[:3])
    P, C, F, n = [], [], [], 0; tones = {}
    for p in PANES: STANDS.remove(p); bpy.data.objects.remove(p)
    for o in STANDS:
        for m in list(o.modifiers): o.modifiers.remove(m)
        if o.type == "CURVE": o.data.bevel_resolution = 2
    bpy.context.view_layer.update(); d = bpy.context.evaluated_depsgraph_get()
    for o in bpy.context.scene.objects:
        if o in ROOM or o.type not in ("MESH", "CURVE"): continue
        e = o.evaluated_get(d); me = e.to_mesh(); me.calc_loop_triangles(); v = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", v); v = v.reshape(-1, 3)
        w = np.array(o.matrix_world); v = v @ w[:3, :3].T + w[:3, 3]
        if v[:, 1].mean() < -4: e.to_mesh_clear(); continue
        f = np.empty(len(me.loop_triangles) * 3, np.int32); me.loop_triangles.foreach_get("vertices", f)
        k = o.data.materials[0]; tones.setdefault(k.name, tone(k)); P.append(v); C.append(np.tile(tones[k.name], (len(v), 1))); F.append(f + n); n += len(v); e.to_mesh_clear()
    P, C, F = np.concatenate(P).astype("<f4"), (np.concatenate(C).clip(0, 1) ** .5 * 255).astype(np.uint8), np.concatenate(F).astype("<u4")
    say("cabinets", len(P), "points", len(F) // 3, "triangles")
    v = np.zeros(len(P), [("at", "<f4", 3), ("tone", "u1", 4)]); v["at"] = P; v["tone"][:, :3] = C
    (work / "cabinets.bin").write_bytes(np.array([len(P), len(F)], "<u4").tobytes() + v.tobytes() + F.tobytes())
