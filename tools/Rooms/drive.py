"""What stands along the road of Neon drive, and the car on it: built from numbers and lit by the sunset, each as a picture of its own with nothing around it.
python drive.py <work> <what> [samples]     what: car, palm0, palm1, palm2, lamp, sign0, sign1, sign2, far"""
import math
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image

from kit import *

work, what, samples = Path(sys.argv[1]), sys.argv[2], int(sys.argv[3]) if len(sys.argv) > 3 else 48
work.mkdir(parents=True, exist_ok=True)
s = begin(); s.render.film_transparent = True
R = np.random.default_rng(4)

# The sky, as all of it sees it: the sun is ahead, above it violet, and behind us night.
W, H = 1024, 512
v, u = np.mgrid[0:H, 0:W]; el = (0.5 - (v + .5) / H) * math.pi; az = ((u + .5) / W - .5) * 2 * math.pi   # the middle of the picture is where +y is, after turning
ahead = np.exp(-(az / 1.15) ** 2); up = np.clip(np.sin(el), 0, 1)
c = np.zeros((H, W, 3), np.float32)
low, mid, top = np.array([1.05, .20, .34]), np.array([.30, .040, .36]), np.array([.018, .012, .075])
k = np.clip(up / .30, 0, 1)[..., None]; q = np.clip((up - .2) / .6, 0, 1)[..., None]
c = (low * (1 - k) + mid * k) * (1 - q) + top * q; c = c * (.10 + .90 * ahead[..., None])
sun = np.hypot(az, (el - .16)); c += np.array([9, 3.6, 1.0]) * np.clip((.20 - sun) / .02, 0, 1)[..., None] + np.array([1.3, .34, .30]) * np.exp(-sun * 3.4)[..., None]
c[el < 0] = np.array([.022, .010, .040]) * 1.0
im = bpy.data.images.new("sky", W, H, float_buffer=True, alpha=False); a = np.ones((H, W, 4), np.float32); a[..., :3] = c[::-1]; im.pixels.foreach_set(a.ravel())
n, l = s.world.node_tree.nodes, s.world.node_tree.links
e = n.new("ShaderNodeTexEnvironment"); e.image = im; tc = n.new("ShaderNodeTexCoord"); mp = n.new("ShaderNodeMapping"); mp.inputs["Rotation"].default_value = (0, 0, -math.pi / 2)
l.new(tc.outputs["Generated"], mp.inputs[0]); l.new(mp.outputs[0], e.inputs[0]); l.new(e.outputs[0], n["Background"].inputs[0]); n["Background"].inputs[1].default_value = 1.0


def font(name): return subprocess.run(["fc-match", "-f", "%{file}", name], capture_output=True, text=True).stdout


def upright(high, wide, size, mid=0.0, away=26.0, low=0.0):
    """A camera far away, that sees so many metres."""
    c = camera((mid, -away, low + high / 2), (mid, 0, low + high / 2), high / away, size)
    c.data.clip_end = 5000
    return c


if what == "car":
    paint = mat("paint", 0x2A0A3C, .22, .55, coat=1.0); dark = mat("dark", 0x08080B, .35); black = mat("black", 0x030304, .5); chrome = mat("chrome", 0xC8C8D0, .12, 1.0); glass = mat("glass", 0x050508, .04, coat=1); tyre = mat("tyre", 0x060607, .75, bump=.4, grain=90)
    # The body: a wedge. Rings along its length, each with a rounded outline of its own; then smoothed.
    #            y     half   low   belt  top   half at the top
    rings = [(-2.12, .900, .34, .60, .745, .80), (-2.05, .945, .27, .62, .775, .84), (-1.75, .985, .22, .64, .810, .86), (-1.25, .995, .20, .64, .835, .84), (-.60, .975, .18, .62, .825, .82), (.25, .945, .18, .58, .770, .82), (1.1, .945, .18, .55, .690, .82), (1.75, .930, .20, .48, .590, .80), (2.15, .84, .24, .40, .470, .70)]
    V, F, m = [], [], 14
    for y, w, lo, belt, tp, wt in rings:
        half = [(0, lo), (w * .55, lo), (w * .90, lo + .02), (w * .985, lo + .10), (w, belt - .02), (w * .985, belt + .03), (wt, tp - .012), (0, tp + .018)]
        full = [(x, z) for x, z in half] + [(-x, z) for x, z in half[-2:0:-1]]; V += [(x, y, z) for x, z in full]
    m = len(full); F = [(i * m + j, i * m + (j + 1) % m, (i + 1) * m + (j + 1) % m, (i + 1) * m + j) for i in range(len(rings) - 1) for j in range(m)] + [tuple(range(m - 1, -1, -1)), tuple((len(rings) - 1) * m + j for j in range(m))]
    o = put(V, F, paint, smooth=True); b = o.modifiers.new("b", "BEVEL"); b.width, b.segments, b.angle_limit = .022, 3, .5; z = o.modifiers.new("s", "SUBSURF"); z.levels = z.render_levels = 2
    # Arches over the wheels.
    for sx in (-1, 1):
        for y, r, w in ((-1.36, .345, .29), (1.38, .32, .23)):
            q = Matrix.Translation((sx * (.985 - w), y, r)) @ Matrix.Rotation(math.pi / 2, 4, "Y") if sx > 0 else Matrix.Translation((-(.985 - w), y, r)) @ Matrix.Rotation(-math.pi / 2, 4, "Y")
            lathe([(r * .55, 0), (r * .93, .01), (r, .05), (r, w - .05), (r * .93, w - .005), (r * .66, w), (r * .62, w - .03)], tyre, q, 64); lathe([(r * .60, w - .04), (r * .58, w - .012), (r * .20, w - .06), (.03, w - .03)], chrome, q, 40)
    # The cabin: glass between thin pillars, a flat roof, and slats over the window at the back.
    P = [(-1.18, .80, .825), (-.38, .585, 1.115), (.22, .56, 1.125), (1.02, .78, .755)]
    V = [(sx * w, y, z) for y, w, z in P for sx in (-1, 1)]; put(V, [(0, 1, 3, 2), (2, 3, 5, 4), (4, 5, 7, 6), (0, 2, 4, 6), (1, 7, 5, 3)], glass)
    roof = put([(sx * w, y, z + .012) for y, w, z in ((-.42, .60, 1.105), (.26, .575, 1.118)) for sx in (-1, 1)] + [(sx * w, y, z - .03) for y, w, z in ((-.42, .60, 1.105), (.26, .575, 1.118)) for sx in (-1, 1)], [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)], paint, bevel=.018)
    for sx in (-1, 1): tube([(sx * .815, -1.20, .82), (sx * .60, -.40, 1.105), (sx * .575, .24, 1.12), (sx * .79, 1.04, .755)], .022, paint)
    for i in range(7): t = (i + .5) / 7; y, w, zz = -1.16 + .72 * t, .765 - .185 * t, .846 + .262 * t; box((-w, -.055, -.006), (w, .055, .006), dark, at=Matrix.Translation((0, y, zz + .022)) @ Matrix.Rotation(-.10, 4, "X"), bevel=.004)
    for sx in (-1, 1):
        put([(sx * .60, -2.02, .795), (sx * .80, -2.02, .785), (sx * .80, -1.24, .85), (sx * .66, -1.24, .855)], [(0, 1, 2, 3)], dark)
        box((sx * .93 - .055, .78, .80), (sx * .93 + .055, .86, .885), paint, bevel=.02); tube([(sx * .80, .84, .775), (sx * .90, .82, .83)], .012, dark)
        # Ribs along the side, where air goes in.
        for i in range(5): z = .36 + .058 * i; tube([(sx * (.965 + .012 * i / 5), -.95, z), (sx * .955, .55, z - .02)], .011, dark)
    # The back: a dark band with lamps behind ribs, a plate, pipes, and fins below.
    box((-.845, -2.165, .455), (.845, -2.08, .668), black, bevel=.012)
    red = mat("red", 0x300000, .25, coat=.6, glow=(1.0, .045, .035), bright=6.5, group="tail"); amber = mat("amber", 0x301000, .25, coat=.6, glow=(1.0, .28, .03), bright=2.2, group="tail")
    for sx in (-1, 1):
        for a, b_, mm in ((.215, .405, red), (.420, .610, red), (.625, .815, red)): box((min(sx * a, sx * b_), -2.176, .490), (max(sx * a, sx * b_), -2.15, .634), mm, bevel=.012)
    for i in range(6): z = .474 + .0352 * i; box((-.835, -2.190, z - .0042), (.835, -2.150, z + .0042), black)
    box((-.165, -2.182, .495), (.165, -2.150, .630), dark, bevel=.006); 
    from PIL import ImageDraw, ImageFont
    pl = Image.new("RGB", (520, 200), (236, 226, 196)); d = ImageDraw.Draw(pl); d.rectangle([6, 6, 513, 193], outline=(50, 60, 130), width=6); d.text((260, 108), "VIBE 85", font=ImageFont.truetype(font("DejaVu Sans Mono Bold"), 104), fill=(34, 42, 110), anchor="mm"); pl.save(work / "plate.png")
    quad([(-.150, -2.186, .505), (.150, -2.186, .505), (.150, -2.186, .620), (-.150, -2.186, .620)], mat("plate", picture=work / "plate.png", rough=.4, glow=work / "plate.png", bright=.16, group="tail"))
    box((-.93, -2.20, .345), (.93, -1.95, .435), paint, bevel=.028); box((-.88, -2.15, .205), (.88, -1.9, .350), black, bevel=.02)
    for x in np.linspace(-.56, .56, 7): box((x - .008, -2.19, .185), (x + .008, -1.9, .325), dark)
    for sx in (-1, 1):
        for x in (.655, .765): at = Matrix.Translation((sx * x, -2.10, .272)) @ Matrix.Rotation(math.pi / 2, 4, "X"); lathe([(.034, 0), (.036, .115), (.043, .120), (.043, .100), (.030, .09), (.028, .0)], chrome, at, 32)
    # A wing on two feet, bent down at its ends.
    prof = [(-.17, .004), (-.165, .022), (.0, .042), (.12, .022), (.13, .010), (.0, .004)]
    slab(prof, -.90, .90, paint, at=Matrix.Translation((0, -1.93, 1.015)) @ Matrix.Rotation(-.10, 4, "X"), bevel=.004, uv=False)
    for sx in (-1, 1): box((sx * .905 - .012, -2.09, .95), (sx * .905 + .012, -1.78, 1.075), paint, bevel=.008); slab([(-1.99, .765), (-1.80, .80), (-1.84, 1.03), (-2.0, 1.03)], sx * .58 - .017, sx * .58 + .017, dark, bevel=.004, uv=False)
    box((-.28, -2.012, 1.044), (.28, -2.002, 1.056), red)
    # The road under it, only for what it throws up; and lamps beside the road, that draw lines along it.
    lamp("still", "AREA", (-4.6, -1.5, 3.4), (.12, .72, 1.0), 95, .4, to=(0, -1, .7), high=7); lamp("still", "AREA", (4.6, -1.5, 3.4), (1.0, .10, .60), 120, .4, to=(0, -1, .7), high=7); lamp("still", "AREA", (0, -7.5, 4.4), (.52, .26, 1.0), 70, 5, to=(0, -2, .6), high=1.2)
    lamp("under", "AREA", (0, -.2, .17), (.08, .70, 1.0), 26, 1.4, to=(0, -.2, -1), high=3.6)
    g = quad([(-30, -30, 0), (30, -30, 0), (30, 40, 0), (-30, 40, 0)], mat("road", 0x18141C, .55)); g.visible_camera = False
    camera((-.75, -8.4, 1.15), (0, -2.1, .60), .30, (1200, 720))
    P = {}
    for g_ in ("still", "tail"): 
        s.world.node_tree.nodes["Background"].inputs[1].default_value = 1.0 if g_ == "still" else 0
        on(g_); a = render(work, f"car-{g_}", samples)
    f = [seen((x, -2.1, z)) for x, z in ((-1, 0), (1, 0), (1, 1), (-1, 1))]; say(f); (work / "car.txt").write_text(str([[round(v, 5) for v in q[:2]] for q in f]))
elif what.startswith("palm"):
    i = int(what[4]); R = np.random.default_rng(30 + i); lean = (.9, -.6, 1.5)[i]; tall = (8.2, 7.4, 8.8)[i]
    trunk = mat("trunk", 0x4A3628, .9, bump=1, grain=30); green = mat("green", 0x2C4A2A, .55); old = mat("old", 0x6A5030, .8)
    line = [(lean * (z / tall) ** 2.2 - .15 * math.sin(z * .5) * (z / tall), .1 * math.sin(z * .4), z) for z in np.linspace(0, tall, 90)]
    n_, V = 20, []
    for j, p in enumerate(line): t = j / 89; r = .19 * (1 - .42 * t) + .13 * math.exp(-t * 22) + .012 * (j % 2); V += [(p[0] + r * math.cos(6.283 * q / n_), p[1] + r * math.sin(6.283 * q / n_), p[2]) for q in range(n_)]
    put(V, [(j * n_ + q, j * n_ + (q + 1) % n_, (j + 1) * n_ + (q + 1) % n_, (j + 1) * n_ + q) for j in range(89) for q in range(n_)], trunk, smooth=False)
    top_ = np.array(line[-1]); G, GF, O, OF = [], [], [], []
    for k in range(40):
        a = k * 2.39996 + R.uniform(-.2, .2); age = (k / 40) ** .85; el0 = 1.12 - 1.75 * age + R.uniform(-.12, .12); L = R.uniform(3.1, 3.9) * (1 if age < .85 else .75); d = np.array([math.cos(a), math.sin(a), 0]); side = np.array([-d[1], d[0], 0]); pts = [top_ + (0, 0, .05)]; e_ = el0
        for q in range(28): e_ -= .040 + .058 * (q / 28) + .012 * age; pts.append(pts[-1] + L / 28 * (d * math.cos(e_) + np.array([0, 0, math.sin(e_)])))
        pts = np.array(pts); X, XF = (O, OF) if age > .88 else (G, GF)
        for q in range(28):
            w = .020 * (1 - q / 30); j = len(X); X += [pts[q] - side * w, pts[q] + side * w, pts[q + 1] + side * w, pts[q + 1] - side * w]; XF.append((j, j + 1, j + 2, j + 3))
            if q < 3: continue
            for h in range(3):
                f_ = (q + h / 3) / 28; b = pts[q] + (pts[q + 1] - pts[q]) * h / 3; ax = pts[q + 1] - pts[q]; ax /= np.linalg.norm(ax); ll = .72 * math.sin(math.pi * min(1, .16 + f_ * .86)) ** .8 * R.uniform(.85, 1.1)
                for sg in (-1, 1):
                    dirn = side * sg * .80 + ax * .55 + np.array([0, 0, -.42 - .5 * age]) + R.normal(0, .07, 3); dirn /= np.linalg.norm(dirn); tip = b + dirn * ll + np.array([0, 0, -.16 * ll]); mid_ = b + dirn * ll * .55; wd = ax * .020; j = len(X); X += [b - wd * .6, b + wd * .6, mid_ + wd, tip, mid_ - wd]; XF.append((j, j + 1, j + 2, j + 3, j + 4))
    put(G, GF, green); put(O, OF, old)
    for k in range(9): a = R.random() * 6.28; ball(top_ + (.20 * math.cos(a), .20 * math.sin(a), -.16 - .10 * R.random()), .105, trunk, n=2)
    lamp("still", "AREA", (0, 5, 5), (1.0, .30, .42), 1500, 10, to=(0, 0, 6), high=8); lamp("still", "AREA", (-3, -3, .3), (.75, .16, .85), 230, 1.0, to=(0, 0, 6)); lamp("still", "AREA", (4, -4, 5), (.20, .45, 1.0), 120, 2, to=(0, 0, 7))
    upright(12.0, 9.0, (768, 1024), .45 * lean / .9); on("still"); render(work, what, samples)
elif what == "lamp":
    m = mat("post", 0x2A2C38, .35, .9); w = mat("tubew", 0xFFFFFF, .4, glow=(.92, .94, 1.0), bright=14, group="still"); base = mat("base", 0x1C1C24, .7)
    lathe([(.17, 0), (.17, .35), (.10, .45), (.075, .5), (.05, 5.6), (.045, 5.7)], m); box((-.24, -.24, -.05), (.24, .24, .10), base, bevel=.02)
    arm = [(0, 0, 5.4)] + [(-1.5 + 1.5 * math.cos(a), 0, 5.6 + .95 * math.sin(a)) for a in np.linspace(0, 1.35, 24)] + [(-2.35, 0, 6.60)]
    tube(arm, .040, m); box((-3.05, -.12, 6.545), (-2.05, .12, 6.64), m, bevel=.03); box((-3.0, -.09, 6.520), (-2.10, .09, 6.548), w); box((-.02, -.05, 3.3), (.02, .05, 4.6), m)
    lamp("still", "AREA", (0, 5, 4), (1.0, .30, .42), 700, 8, to=(0, 0, 4)); lamp("still", "AREA", (-3, -4, 5), (.6, .4, 1), 160, 2, to=(0, 0, 4))
    upright(8.0, 6.0, (768, 1024), -1.3, low=-.2); on("still"); render(work, what, samples)
elif what.startswith("sign"):
    i = int(what[4]); steel_ = mat("steel_", 0x34323E, .45, .8); back = mat("back", 0x140E20, .45, coat=.3); edge = mat("edge", 0x4A4658, .35, .9)
    T = lambda name, c_, b=7: mat(name, 0xFFFFFF, .4, glow=c_, bright=b, group="still")
    pink, cyan, gold, mint, white = T("pink", (1, .09, .42)), T("cyan", (.08, .66, 1.0)), T("gold", (1, .50, .08)), T("mint", (.10, 1.0, .55)), T("white", (1, .85, .78), 9)
    face = lambda x, z, d=-.150: Matrix.Translation((x, d, z)) @ Matrix.Rotation(math.pi / 2, 4, "X")
    N = lambda p, m, r=.030: tube([(x, -.155, z) for x, z in p], r, m)
    if i == 0:   # A motel, on two posts, with an arrow that bends down to its door.
        for x in (-1.5, 1.5): box((x - .11, -.10, 0), (x + .11, .10, 6.6), steel_, bevel=.02)
        box((-2.3, -.125, 3.8), (2.3, .16, 5.2), back, bevel=.05); box((-1.75, -.125, 5.35), (1.75, .16, 6.25), back, bevel=.05); box((-1.55, -.125, 2.75), (1.55, .14, 3.6), back, bevel=.04)
        words("MOTEL", font("Archivo Black"), 1.32, mat("face", 0xE8E0F0, .5), face(0, 4.06, -.10), deep=.03); words("MOTEL", font("Archivo Black"), 1.32, pink, face(0, 4.06), line=.026)
        words("OCEAN VIEW", font("Archivo Black"), .46, cyan, face(0, 5.64), line=.018); words("VACANCY", font("Archivo Black"), .44, gold, face(0, 3.02), line=.017)
        N([(-2.2, 3.9), (2.2, 3.9), (2.2, 5.1), (-2.2, 5.1), (-2.2, 3.9)], cyan, .022)
        for k in range(16): a = k / 15; x, z = 2.55 + .55 * math.sin(a * 2.4), 6.7 - 4.1 * a; ball((x, -.12, z), .070, gold, n=1)
        for k in (-1, 1): N([(2.55 + .55 * math.sin(2.4), 2.35), (2.55 + .55 * math.sin(2.4) + k * .38, 2.85)], gold, .03)
        w_, h_, md = 7.0, 7.0, .2
    elif i == 1:  # Drinks: a glass with a straw over the name of the bar.
        box((-.14, -.12, 0), (.14, .12, 6.2), steel_, bevel=.02); lathe([(1.62, -.12), (1.66, -.08), (1.66, .10), (1.62, .14)], back, Matrix.Translation((0, 0, 4.7)) @ Matrix.Rotation(math.pi / 2, 4, "X"), 96); box((-1.75, -.12, 2.35), (1.75, .13, 3.25), back, bevel=.05)
        N([(1.55 * math.cos(a), 4.7 + 1.55 * math.sin(a)) for a in np.linspace(0, 6.283, 80)], pink, .026)
        N([(-.85, 5.35), (.85, 5.35), (0, 4.45), (-.85, 5.35)], cyan); N([(0, 4.45), (0, 3.70)], cyan); N([(-.45, 3.68), (.45, 3.68)], cyan); N([(-.10, 4.75), (.62, 5.95)], gold, .024); N([(.72 + .21 * math.cos(a), 5.40 + .21 * math.sin(a)) for a in np.linspace(0, 6.283, 30)], mint, .024); N([(-.60, 5.08), (.60, 5.08)], pink, .02)
        words("LAGOON BAR", font("Archivo Black"), .43, white, face(0, 2.65), line=.016); w_, h_, md = 7.0, 7.0, 0
    else:         # The sun over waves: a club by the sea.
        for x in (-1.2, 1.2): box((x - .10, -.10, 0), (x + .10, .10, 3.4), steel_, bevel=.02)
        box((-2.5, -.125, 3.2), (2.5, .16, 6.1), back, bevel=.06); N([(-2.4, 3.3), (2.4, 3.3), (2.4, 6.0), (-2.4, 6.0), (-2.4, 3.3)], pink, .022)
        N([(1.0 * math.cos(a), 4.72 + 1.0 * math.sin(a)) for a in np.linspace(0, math.pi, 40)] + [(1.0, 4.72)], gold); [N([(-math.sqrt(1 - q * q) + .06, 4.72 + q), (math.sqrt(1 - q * q) - .06, 4.72 + q)], gold, .020) for q in (.22, .42, .60)]
        for k, m_ in ((0, cyan), (1, cyan)): N([(x, 4.50 - .17 * k + .06 * math.sin(x * 7 + k)) for x in np.linspace(-1.7 + .25 * k, 1.7 - .25 * k, 60)], m_, .024)
        for a in np.linspace(.35, math.pi - .35, 7): N([(1.13 * math.cos(a), 4.72 + 1.13 * math.sin(a)), (1.32 * math.cos(a), 4.72 + 1.32 * math.sin(a))], gold, .024)
        words("CLUB SUNSET", font("Archivo Black"), .56, pink, face(0, 3.58), line=.021); w_, h_, md = 7.0, 7.0, 0
    lamp("still", "AREA", (0, 5, 4), (1.0, .30, .42), 700, 8, to=(0, 0, 4)); upright(h_, w_, (1024, 1024), md); on("still"); render(work, what, samples)
else:
    # Far away: ridges with a net of light on them, and a city at the shore, in its own haze.
    hill_, wire = mat("hill", 0x1A0C2C, .8), None
    def ridge(y, x0, x1, high, seed, colour, thick):
        r = np.random.default_rng(seed); n, m_ = int((x1 - x0) / 26), 9; X = np.linspace(x0, x1, n); V = []; pk = np.interp(np.arange(n), np.arange(0, n, 3), r.uniform(.25, 1, len(np.arange(0, n, 3)))) * (.8 + .35 * r.random(n))
        edge_ = np.clip(np.minimum(X - x0, x1 - X) / 260, 0, 1) ** .8
        for j in range(m_):
            t = j / (m_ - 1)
            for i in range(n): V.append((X[i] + r.uniform(-7, 7) * (0 < j < m_ - 1), y - 130 + 130 * t + r.uniform(-6, 6), high * pk[i] * edge_[i] * t ** 1.25 * (1 + r.uniform(-.16, .16) * (0 < j < m_ - 1)) - 2 * (j == 0)))
        F_ = []
        for j in range(m_ - 1):
            for i in range(n - 1): a, b = j * n + i, (j + 1) * n + i; F_ += [(a, a + 1, b + 1), (a, b + 1, b)]
        put(V, F_, hill_); o = put(V, F_, mat(f"wire{seed}", 0, .5, glow=colour, bright=2.6, group="wire")); k = o.modifiers.new("w", "WIREFRAME"); k.thickness = thick; k.use_even_offset = False
    ridge(1500, -1650, -330, 215, 3, (1.0, .10, .62), 1.1); ridge(1900, -1900, -520, 330, 7, (.30, .22, 1.0), 1.3); ridge(1500, 360, 1650, 190, 5, (.08, .62, 1.0), 1.1); ridge(1900, 560, 1900, 320, 9, (.55, .18, 1.0), 1.3)
    S = 512; tex = np.zeros((S, S, 3), np.uint8); r = np.random.default_rng(1)
    for a in range(32):
        for b in range(32):
            if r.random() < .40: k = r.choice(4, p=[.52, .26, .14, .08]); c_ = np.array([(255, 196, 120), (255, 120, 170), (120, 214, 255), (255, 240, 220)][k]) * r.uniform(.35, 1); tex[b * 16 + 5:b * 16 + 12, a * 16 + 4:a * 16 + 12] = c_
    Image.fromarray(tex).save(work / "windows.png")
    walls = [mat(f"wall{i}", c_, .35, coat=.3, glow=work / "windows.png", bright=b_, group="windows") for i, (c_, b_) in enumerate(((0x1A1230, 2.2), (0x24163A, 1.7), (0x120E26, 2.6)))]
    beacon = mat("beacon", 0, .5, glow=(1, .05, .06), bright=22, group="windows")
    for row, (y, many, big) in enumerate(((1180, 66, .62), (1080, 58, .85), (980, 40, .55))):
        for i in range(many):
            x = r.uniform(-1, 1) * 420 * (1.12 - .10 * row); mid_ = math.exp(-(x / 210) ** 2); h = (12 + 190 * r.random() ** 3.0 * mid_ * big + 16 * mid_); w = r.uniform(9, 21); d = w
            m_ = walls[r.integers(3)]; ox, oz = r.integers(0, 32, 2) / 32
            def tower(cx, cy, w, d, z0, z1):
                v_ = [(cx - w, cy - d, z0), (cx + w, cy - d, z0), (cx + w, cy + d, z0), (cx - w, cy + d, z0), (cx - w, cy - d, z1), (cx + w, cy - d, z1), (cx + w, cy + d, z1), (cx - w, cy + d, z1)]; f_ = [(4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (3, 0, 4, 7)]; uw, uh = round(w * 2 / 3.2) / 32, round((z1 - z0) / 3.4) / 32; q = [(ox, oz), (ox + uw, oz), (ox + uw, oz + uh), (ox, oz + uh)]; put(v_, f_, m_, uv=[(0.001, 0.001)] * 4 + q * 3)
            k = r.random(); tower(x, y, w, d, 0, h * (.78 if k > .4 else 1))
            if k > .4: tower(x, y, w * .70, d * .7, h * .78, h)
            if h > 90: tube([(x, y, h), (x, y, h + r.uniform(12, 30))], .55, hill_); ball((x, y, h + 30 * .4), 1.6, beacon, n=1)
            elif k > .75: put([(x - w * .7, y - d * .7, h), (x + w * .7, y - d * .7, h), (x + w * .7, y + d * .7, h), (x - w * .7, y + d * .7, h), (x, y, h + w * 1.5)], [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], hill_)
    c_ = camera((0, 0, 14), (0, 1000, 14), .30, (3072, 576)); c_.data.clip_end = 5000; c_.data.shift_y = .5 * 576 / 3072 * 0 + .078
    s.cycles.use_denoising = False
    for g in ("sky", "wire", "windows"): s.world.node_tree.nodes["Background"].inputs[1].default_value = 1.0 if g == "sky" else 0; on(g); render(work, f"far-{g}", samples)
    far = s.view_layers[0]; m_ = mat("depth", 0); nn, ll = m_.node_tree.nodes, m_.node_tree.links; e_ = nn.new("ShaderNodeEmission"); cd = nn.new("ShaderNodeCameraData"); dv = nn.new("ShaderNodeMath"); dv.operation = "DIVIDE"; dv.inputs[1].default_value = 2200; ll.new(cd.outputs["View Z Depth"], dv.inputs[0]); ll.new(dv.outputs[0], e_.inputs[0]); ll.new(e_.outputs[0], nn["Material Output"].inputs[0]); far.material_override = m_; s.world.node_tree.nodes["Background"].inputs[1].default_value = 0; render(work, "far-depth", 16); say(seen((0, 1000, 0)))
