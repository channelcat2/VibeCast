"""The cat that sleeps in the cabin of Fireside: a skin from smooth sums of ellipsoids, combed fur of single hairs, and a few joints, so that it can move.
Its own space, in metres: x to the right as one sees it, y away from us, z up from the cushion."""
import math

import bpy
import numpy as np
from mathutils import Matrix, Vector

from kit import light, mat, say

unit = lambda v: v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)
step = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))


def turn(axis, a):
    return np.array(Matrix.Rotation(a, 3, axis))


def ell(p, c, r):
    """About how far p is from an ellipsoid."""
    q = p - np.asarray(c, np.float32); r = np.asarray(r, np.float32)
    k = np.linalg.norm(q / r, axis=-1); g = np.linalg.norm(q / (r * r), axis=-1)
    return k * (k - 1) / np.maximum(g, 1e-6)


def limb(p, a, b, ra, rb):
    """A round limb that gets thinner."""
    a, b = np.asarray(a, np.float32), np.asarray(b, np.float32); d = b - a; h = np.clip((p - a) @ d / (d @ d), 0, 1)
    return np.linalg.norm(p - a - h[..., None] * d, axis=-1) - (ra + (rb - ra) * h)


def join(a, b, k):
    h = np.clip(.5 + .5 * (b - a) / k, 0, 1)
    return b + (a - b) * h - k * h * (1 - h)


# ---- The head, in a space of its own: x to the side, y to the nose, z up ----
def facing(nose, roll):
    """How the head lies when its nose points there."""
    f = unit(np.array(nose, float)); side = unit(np.cross(f, (0, 0, 1))); up = np.cross(side, f)
    return np.stack([side * math.cos(roll) + up * math.sin(roll), f, up * math.cos(roll) - side * math.sin(roll)], 1)


BIG = 1.20  # A bit larger than on a real cat, so that it reads as one from the couch.
HEAD = np.array((-.078, -.078, .060))
FACE = facing((.58, -.70, -.44), -.22)


def head(p):
    s = np.stack([np.abs(p[..., 0]), p[..., 1], p[..., 2]], -1)
    d = ell(s, (0, -.006, .006), (.0385, .041, .0325))
    d = join(d, ell(s, (.021, .008, -.009), (.0195, .023, .0185)), .014)
    d = join(d, ell(s, (0, .029, .000), (.0100, .0185, .0105)), .012)
    d = join(d, ell(s, (0, .027, -.0205), (.0095, .0125, .0065)), .008)
    d = join(d, ell(s, (.0088, .0365, -.0110), (.0112, .0112, .0088)), .005)
    return join(d, ell(s, (.0188, .0255, .0050), (.0108, .0085, .0080)), .006)


# ---- The body. Each part: what it is like, which way its fur lies, how long that is, and how soft it joins the others ----
spine = np.array([(.105, -.040, .055), (.135, .012, .064), (.098, .062, .071), (.020, .084, .076), (-.062, .068, .074), (-.114, .022, .067), (-.118, -.022, .058)])
PARTS = [
    (lambda p: ell(p, (.108, -.010, .050), (.058, .060, .052)), (.25, -.85, -.35), .013, .03),     # rump
    (lambda p: ell(p, (.082, .048, .056), (.068, .056, .058)), (.80, -.45, -.30), .013, .05),       # back
    (lambda p: ell(p, (.005, .060, .059), (.080, .055, .060)), (.95, .05, -.25), .013, .05),        # ribs
    (lambda p: ell(p, (-.068, .038, .056), (.060, .058, .057)), (.75, .55, -.25), .013, .05),       # shoulders
    (lambda p: ell(p, (-.094, -.008, .050), (.043, .052, .047)), (-.65, .50, -.45), .013, .045),     # neck
    (lambda p: ell(p, (.010, .000, .040), (.095, .070, .042)), (.8, -.3, -.2), .011, .04),          # what it curls around
    (lambda p: ell(p, (.082, -.050, .044), (.056, .036, .046)), (-.45, -.35, -.80), .011, .022),    # thigh
]


def body(p):
    d = None
    for f, _, _, k in PARTS: d = f(p) if d is None else join(d, f(p), k)
    return d


def whole(p):
    q = (p - HEAD.astype(np.float32)) @ FACE.astype(np.float32)
    return join(body(p), head(q), .010)


def skin(f, lo, hi, cell):
    from skimage.measure import marching_cubes
    ax = [np.arange(a, b, cell, dtype=np.float32) for a, b in zip(lo, hi)]
    v, t, _, _ = marching_cubes(f(np.stack(np.meshgrid(*ax, indexing="ij"), -1)), 0, spacing=(cell,) * 3)
    return v + np.asarray(lo, np.float32), t[:, ::-1]


def slope(f, p, e=.0008):
    return unit(np.stack([f(p + np.eye(3, dtype=np.float32)[i] * e) - f(p - np.eye(3, dtype=np.float32)[i] * e) for i in range(3)], -1))


def scatter(v, t, n, r):
    a, b, c = v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]; area = np.linalg.norm(np.cross(b - a, c - a), axis=1)
    i = r.choice(len(t), n, p=area / area.sum()); u, w = r.random((2, n, 1)); f = u + w > 1; u, w = np.where(f, 1 - u, u), np.where(f, 1 - w, w)
    return (a[i] + (b[i] - a[i]) * u + (c[i] - a[i]) * w).astype(np.float32)


def waves(p, seed, size):
    """Smooth chance around 0, from a few waves."""
    r = np.random.default_rng(seed); d = unit(r.normal(size=(9, 3))) * r.uniform(.6, 1.5, (9, 1)) * 2 * math.pi / size
    return np.sin(p @ d.T + r.random(9) * 6.28).mean(-1) * 1.6


T = 5  # Points of a hair.
def hairs(root, out, along, long, r, lift=.42, rough=.16):
    """Hairs that leave the skin and bend over to where they are combed. Neighbours lean together a little."""
    n = len(root); along = unit(along - out * (along * out).sum(-1, keepdims=True))
    lock = np.stack([waves(root, 60 + i, .011) for i in range(3)], -1) * .16 + np.stack([waves(root, 70 + i, .035) for i in range(3)], -1) * .14
    d = unit(along + lock + r.normal(0, rough, (n, 3))); d = unit(d - out * np.minimum((d * out).sum(-1, keepdims=True), 0)); long = np.asarray(long).reshape(-1, 1) * r.uniform(.65, 1.15, (n, 1))
    p = [root - out * .0006]
    for i in range(1, T):
        t = i / (T - 1); p.append(root + long * (d * t * (.55 + .45 * t) + out * lift * t * (1.55 - .95 * t)))
    return np.stack(p, 1).astype(np.float32)


# ---- Its coat: ginger with stripes, and white below, on the feet and around the mouth ----
C = lambda v: np.array(light(v), np.float32)
GINGER, PALE, STRIPE, WHITE = C(0xDA9048), C(0xF0C890), C(0x8A3E16), C(0xF8F1E6)


def mix(c, d, k): return c + (d - c) * np.clip(k, 0, 1)[..., None]


def coat(p):
    w = waves(p, 3, .05); c = mix(np.broadcast_to(GINGER, p.shape).copy(), PALE, .30 + .35 * waves(p, 5, .09) + step(.075, .02, p[:, 2]) * .5)
    # Stripes go down from the spine, and the spine has one along it.
    i = np.linspace(0, 1, 80); line = np.stack([np.interp(i, np.linspace(0, 1, len(spine)), spine[:, k]) for k in range(3)], -1)
    d = np.linalg.norm(p[:, None, :2] - line[None, :, :2], axis=-1); at = i[d.argmin(1)] + .0; s = np.sin(at * 2 * math.pi * 8 + w * 1.1 + (.10 - p[:, 2]) * 16)
    c = mix(c, STRIPE, step(.0, .7, s) * .80 * step(.030, .070, p[:, 2]))
    return c


def face(q):
    x, y, z = np.abs(q[:, 0]), q[:, 1], q[:, 2]; w = waves(q, 4, .02)
    c = mix(np.broadcast_to(GINGER, q.shape).copy(), PALE, .25 + .3 * w)
    c = mix(c, STRIPE, step(.2, .8, np.sin(x * 620 + 1.4 + w * .5)) * step(.010, .018, z) * step(.034, .018, y) * .65)            # The lines on its forehead,
    c = mix(c, STRIPE, step(.35, .9, np.sin((z + .35 * y) * 560 + 1.0)) * step(.026, .034, x) * step(-.026, -.016, z) * .35)       # on its cheeks,
    c = mix(c, PALE, np.exp(-((x - .0188) / .011) ** 2 - ((z - .0105) / .0045) ** 2) * step(.012, .02, y) * .3)                   # light above the eyes,
    muzzle = step(.0225, .0165, np.sqrt((x * .92) ** 2 + ((z + .0145) * 1.15) ** 2) + w * .001) * step(.012, .022, y); blaze = step(.0062, .0035, x + np.maximum(z - .004, 0) * .22) * step(.022, .010, z) * step(.012, .022, y)
    return mix(c, WHITE, np.maximum.reduce([muzzle, blaze * .85, step(-.014, -.024, z)]))


# ---- The tail lies around the hind foot. Its end can rise and curl ----
TAIL = np.array([(.150, .000, .036), (.166, -.040, .026), (.150, -.084, .0225), (.108, -.110, .0220), (.058, -.124, .0225), (.008, -.134, .0245), (-.040, -.142, .0245), (-.086, -.136, .0215)])
RINGS = 90


def tail(lift=0.0, curl=0.0):
    """Points along it, and at each what is ahead, to the side and up."""
    from scipy.interpolate import CubicSpline
    s = np.linspace(0, 1, RINGS); k = np.linspace(0, 1, len(TAIL)); p = CubicSpline(k, TAIL)(s)
    loose = np.clip((s - .52) / .48, 0, 1); a = unit(np.gradient(p, axis=0)); long = np.linalg.norm(np.diff(p, axis=0), axis=1)
    # Each piece turns a bit more than the one before.
    up, side = lift * loose ** 1.3 * (1 - .25 * loose), curl * loose ** 1.6
    flat = np.arctan2(a[:, 1], a[:, 0]) + side; tip = np.arcsin(np.clip(a[:, 2], -1, 1)) + up
    a = np.stack([np.cos(flat) * np.cos(tip), np.sin(flat) * np.cos(tip), np.sin(tip)], -1)
    p = np.concatenate([p[:1], p[0] + np.cumsum(a[:-1] * long[:, None], 0)])
    side = unit(np.cross(a, (0, 0, 1))); return p, np.stack([a, side, np.cross(side, a)], 1)


def thick(s): return .0150 * (1 - .28 * s) * np.sqrt(np.clip((1.005 - s) / .06, 0, 1).clip(0, 1)) + .0004


# ---- Ears: a shell that opens to the front ----
EAR = np.array((.0245, -.0065, .0315))
def shell(side, inner=False, n=15, m=13):
    u, v = np.meshgrid(np.linspace(-1, 1, n), np.linspace(0, 1, m)); w = .0190 * (1 - v ** 1.55) * (1 + .22 * np.sin(v * math.pi)) + .0006
    x = u * w; y = -.0105 * (1 - u * u) * (1 - .75 * v) + (.0012 if inner else 0); z = .0385 * v * (1 - .04 * u * u) - .006
    p = np.stack([x + side * .0045 * v, y - .004 * v, z], -1).reshape(-1, 3); f = [(j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i) for j in range(m - 1) for i in range(n - 1)]
    return (p.astype(np.float32), f, u.ravel(), v.ravel())


def ear_turn(side, back=0.0, down=0.0):
    """How it stands on the head: outwards, and a twitch turns it back and down."""
    return turn("Z", (-.36 if side > 0 else -.55) - side * back) @ turn("Y", side * (.40 + down)) @ turn("X", .16 + .35 * back)


class Cat:
    def __init__(self, at, name="cat", many=1.0):
        r = np.random.default_rng(1); self.at, self.moves, self.all = at, [], bpy.data.collections.new(name)
        self.fur = self.hair_stuff(); under = mat("under", 0xB87848, .9); hide = mat("hide", 0xB87848, .9); n = hide.node_tree.nodes.new("ShaderNodeVertexColor"); n.layer_name = "coat"; hide.node_tree.links.new(n.outputs[0], hide.node_tree.nodes["Principled BSDF"].inputs["Base Color"]); pink = mat("pink", 0xD9958A, .55); dark = mat("lid", 0x5A2E18, .8); nose = mat("nose", 0xC97F78, .38)
        # The skin of the body, which goes with the head at the neck, and that of the head. They are apart, or the chin would stay stuck to the paws.
        on_head = lambda p: head(((p - HEAD) @ FACE / BIG).astype(np.float32)) * BIG; parts = []
        for name_, f, share in (("skin", body, .72), ("skull", on_head, .28)):
            lo, hi = ((-.25, -.19, -.002), (.22, .15, .17)) if f is body else (HEAD - .085, HEAD + .085)
            v, t = skin(f, lo, hi, .0022); self.mesh(name_, v, t, hide)
            a = coat(v) if f is body else face((v - HEAD) @ FACE / BIG); bpy.data.objects[name_].data.color_attributes.new("coat", "FLOAT_COLOR", "POINT").data.foreach_set("color", np.concatenate([a * .8, np.ones((len(v), 1))], 1).astype(np.float32).ravel())
            p = scatter(v, t, int(900000 * many * share), r); p = p[(on_head if f is body else body)(p) > -.005]; parts.append((p, slope(f, p), np.full(len(p), float(f is not body), np.float32)))
        p, out, own = (np.concatenate(x) for x in zip(*parts)); q = (p - HEAD) @ FACE / BIG
        near = np.stack([f(p) for f, *_ in PARTS], -1); k = np.exp(-(near - near.min(-1, keepdims=True)) / .008); k /= k.sum(-1, keepdims=True)
        comb = k @ np.array([unit(np.array(a)) for _, a, *_ in PARTS]); long = k @ np.array([x for _, _, x, _ in PARTS])
        from_nose = unit(q - np.array((0, .047, -.004))) @ FACE.T; comb = comb * (1 - own[:, None]) + from_nose * own[:, None]
        reach = np.linalg.norm(q - np.array((0, .040, -.004)), axis=1); long = long * (1 - own) + own * np.interp(reach, (0, .015, .035, .07), (.0022, .0032, .0068, .0125))
        long *= np.where(own > .5, 1 + .9 * step(.028, .040, np.abs(q[:, 0])) * step(.012, -.010, q[:, 2]), 1)
        # Where it is short it is dense, or one would see the skin.
        few = r.random(len(p)) < np.clip(.0052 / np.maximum(long, .0035), .30, 1)
        # None grows on the nose, and little where the lids meet.
        lid = self.lids(); SIDE = 1; shut = np.linalg.norm(q[:, None] - lid[SIDE][None, ::3], axis=-1).min(1); bare = np.linalg.norm((q - np.array((0, .0480, -.0045))) / (.0052, .006, .0040), axis=1)
        keep = few & (bare > 1) & (shut > .0011) & (p[:, 2] > .001); long = long * (.35 + .65 * step(.001, .006, shut))
        c = coat(p); c = c + (face(q) - c) * own[:, None]
        c = mix(c, C(0x5A2A12), step(.0034, .0012, shut) * .8)
        p, out, comb, long, c, own = (x[keep] for x in (p, out, comb, long, c, own)); self.hair("fur", hairs(p, out, comb, long, r), c, r)
        # Its face.
        m = lambda x: x * BIG @ FACE.T + HEAD
        self.line(m(lid[SIDE]), .00085, dark)
        nv = np.array([(-.0050, .0466, -.0022), (0, .0482, -.0016), (.0050, .0466, -.0022), (.0030, .0480, -.0050), (0, .0486, -.0072), (-.0030, .0480, -.0050), (0, .0500, -.0040)]); self.mesh("nose", m(nv), [(0, 6, 1), (1, 6, 2), (2, 6, 3), (3, 6, 4), (4, 6, 5), (5, 6, 0)], nose)
        # Its ears.
        for s in (-1, 1):
            for inner in (False, True):
                v, f, u, w = shell(s, inner); self.mesh(f"ear{s}{inner}", v, f, pink if inner else under, ear=s)
            v, f, u, w = shell(s); tri = np.array([x for a, b, c_, d in f for x in ((a, b, c_), (a, c_, d))]); p = scatter(v, tri, int(15000 * many), r)
            def nearest(p): i = np.linalg.norm(p[:, None] - v[None], axis=-1).argmin(1); return u[i], w[i]
            uu, vv = nearest(p); out = unit(np.stack([uu * .75, -np.ones_like(uu), np.full_like(uu, .1)], -1)); up = unit(np.stack([-uu * .35, 0 * uu, np.ones_like(uu)], -1)); c = mix(np.broadcast_to(GINGER, p.shape).copy(), STRIPE, .25 + .45 * vv)
            self.hair(f"earfur{s}", hairs(p, out, up, .0048 * (1 - .35 * vv), r, .22, .12), c, r, ear=s)
            e = p[np.abs(uu) > .72]; eu = np.sign(nearest(e)[0]); self.hair(f"rim{s}", hairs(e, unit(np.stack([eu, 0 * eu + .5, 0 * eu], -1)), np.tile((0., 0, 1), (len(e), 1)), .0036, r, .35), mix(np.broadcast_to(PALE, e.shape).copy(), GINGER, .3 + 0 * eu), r, ear=s)
            n = int(1500 * many); a = r.uniform(-1, 1, n); b = np.stack([a * .016, -.006 * (1 - a * a) + .002, r.uniform(-.004, .008, n)], -1).astype(np.float32); d = np.stack([-a * .55 + r.normal(0, .15, n) + s * .1, np.full(n, .35), np.ones(n)], -1)
            self.hair(f"tuft{s}", hairs(b, np.tile((0., 1, 0), (n, 1)), d, r.uniform(.010, .022, n), r, .25, .10), np.broadcast_to(WHITE, (n, 3)), r, ear=s)
        # Its tail.
        s = np.linspace(0, 1, RINGS); a = np.linspace(0, 2 * math.pi, 14, endpoint=False); ring = np.stack([np.zeros((RINGS, 14)), np.cos(a) * thick(s)[:, None], np.sin(a) * thick(s)[:, None]], -1).reshape(-1, 3); ids = np.repeat(np.arange(RINGS), 14)
        f = [(j * 14 + i, j * 14 + (i + 1) % 14, (j + 1) * 14 + (i + 1) % 14, (j + 1) * 14 + i) for j in range(RINGS - 1) for i in range(14)]; self.mesh("tail", ring.astype(np.float32), f, under, tail=ids)
        n = int(95000 * many); j = r.integers(0, RINGS, n); b = r.random(n) * 2 * math.pi; o = np.stack([0 * b, np.cos(b), np.sin(b)], -1); root = o * thick(s[j])[:, None] + np.stack([r.uniform(-.5, .5, n) * .30 / RINGS, 0 * b, 0 * b], -1)
        end = step(.93, 1, s[j]); c = mix(np.broadcast_to(GINGER, o.shape).copy(), PALE, .25 + .3 * np.sin(b * -1) * (np.sin(b) < 0)); c = mix(c, STRIPE, step(.15, .7, np.sin(s[j] * 62 + r.normal(0, .25, n))) * .85); c = mix(c, WHITE, step(.88, .93, s[j] + r.normal(0, .012, n)))
        self.hair("tailfur", hairs(root.astype(np.float32), o, np.tile((1., 0, 0), (n, 1)), .0175 * (1 - .15 * s[j]), r, .38, .15), c, r, tail=j)
        self.pose()

    # ---- Its parts ----
    def hair_stuff(self):
        m = bpy.data.materials.new("fur"); m.use_nodes = True; n, l = m.node_tree.nodes, m.node_tree.links; n.clear(); o = n.new("ShaderNodeOutputMaterial"); h = n.new("ShaderNodeBsdfHairPrincipled"); a = n.new("ShaderNodeAttribute"); a.attribute_name = "coat"
        h.inputs["Roughness"].default_value, h.inputs["Radial Roughness"].default_value = .42, .55; l.new(a.outputs["Color"], h.inputs["Color"]); l.new(h.outputs[0], o.inputs[0]); return m

    def lids(self):
        """Eyes that are shut: a line that hangs down."""
        return [self.on_face([(s * x, z) for x, z in zip(np.linspace(.0095, .0285, 25), .0050 - .0042 * np.sin(np.linspace(0, math.pi, 25)) + np.linspace(-.0012, .0026, 25))], .0006) for s in (-1, 1)]

    def on_face(self, xz, above=0.0):
        p = np.array([(x, .07, z) for x, z in xz], np.float32)
        for _ in range(60): p[:, 1] -= np.maximum(head(p) - above, -.002) * .8
        return p

    def link(self, o): bpy.context.collection.objects.link(o); self.all.objects.link(o); o.matrix_world = self.at; return o

    def mesh(self, name, v, f, m, ear=0, tail=None):
        me = bpy.data.meshes.new(name); me.from_pydata([tuple(map(float, x)) for x in v], [], [tuple(int(i) for i in x) for x in f]); me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), bool)); me.materials.append(m); self.link(bpy.data.objects.new(name, me))
        self.moves.append((lambda p: (me.vertices.foreach_set("co", p.astype(np.float32).ravel()), me.update()), np.asarray(v, np.float32)[:, None], ear, tail))

    def curves(self, name, p, m, radius, colour=None):
        c = bpy.data.hair_curves.new(name); n, k = p.shape[:2]; c.add_curves([k] * n); c.materials.append(m); a = c.attributes.get("radius") or c.attributes.new("radius", "FLOAT", "POINT"); a.data.foreach_set("value", np.tile(radius, n).astype(np.float32))
        if colour is not None: c.attributes.new("coat", "FLOAT_COLOR", "CURVE").data.foreach_set("color", np.concatenate([colour, np.ones((n, 1))], 1).astype(np.float32).ravel())
        self.link(bpy.data.objects.new(name, c)); return lambda q: (c.attributes["position"].data.foreach_set("vector", q.astype(np.float32).ravel()), c.update_tag())

    def hair(self, name, p, colour, r, ear=0, tail=None):
        c = np.clip(colour * r.uniform(.80, 1.18, (len(p), 1)), .003, .93); self.moves.append((self.curves(name, p, self.fur, np.array((1, .95, .8, .55, .12)) * .00013, c), p, ear, tail))

    def line(self, p, radius, m):
        p = p[None].astype(np.float32); self.moves.append((self.curves("line", p, m, radius * np.interp(np.linspace(0, 1, p.shape[1]), (0, .25, .75, 1), (.35, 1, 1, .35))), p, 0, None))

    # ---- How it lies ----
    def pose(self, ears=((0, 0), (0, 0)), lift=0.0, curl=0.0):
        """How far each ear is turned back and down, and how the end of the tail lies."""
        line, frame = tail(lift, curl)
        for put, p, ear, on in self.moves:
            if on is not None: put(line[on][:, None] + np.einsum("nki,nij->nkj", p, frame[on]))
            elif ear: put((p @ ear_turn(ear, *ears[ear > 0]).T + EAR * (ear, 1, 1)) * BIG @ FACE.T + HEAD)
            else: put(p)
        bpy.context.view_layer.update()


# ---- What moves, for the pictures that fireside.hlsl puts together ----
EARS = [dict(ears=((.40 * k, .22 * k), (0, 0)) if e == 0 else ((0, 0), (.40 * k, .22 * k))) for e in (0, 1) for k in (.2, .4, .6, .8, 1)]
TAILS = [dict(lift=.20 * i / 21, curl=.30 * i / 21) for i in range(1, 22)]
