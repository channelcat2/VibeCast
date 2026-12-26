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
NECK = np.array((-.118, -.028, .066))              # What it turns around,
HEAD = np.array((-.158, -.098, .0640))             # and its middle, when the cat sleeps.
FACE = turn("Z", math.pi - .46) @ turn("X", -.20) @ turn("Y", -.13)


def head(p):
    s = np.stack([np.abs(p[..., 0]), p[..., 1], p[..., 2]], -1)
    d = ell(s, (0, -.006, .006), (.0385, .041, .0325))
    d = join(d, ell(s, (.021, .008, -.009), (.0195, .023, .0185)), .014)
    d = join(d, ell(s, (0, .029, .000), (.0100, .0185, .0105)), .012)
    d = join(d, ell(s, (0, .027, -.0205), (.0095, .0125, .0065)), .008)
    d = join(d, ell(s, (.0088, .0365, -.0110), (.0112, .0112, .0088)), .005)
    return join(d, ell(s, (.0188, .0255, .0050), (.0108, .0085, .0080)), .006)


# ---- The body. Each part: what it is like, which way its fur lies, how long that is, and how soft it joins the others ----
spine = np.array([(.150, .010, .070), (.105, .040, .078), (.045, .055, .080), (-.020, .048, .078), (-.080, .022, .072), (-.125, -.030, .066)])
PARTS = [
    (lambda p: ell(p, (.112, .028, .066), (.078, .070, .068)), (.75, -.25, -.55), .019, .03),      # rump
    (lambda p: ell(p, (.035, .045, .070), (.095, .072, .070)), (.95, -.05, -.42), .020, .04),      # belly and back
    (lambda p: ell(p, (-.050, .030, .068), (.075, .062, .067)), (.92, -.05, -.45), .019, .04),     # ribs and shoulders
    (lambda p: ell(p, (-.105, -.025, .060), (.050, .052, .050)), (.70, .35, -.45), .020, .04),     # neck
    (lambda p: ell(p, (.098, -.040, .052), (.064, .034, .052)), (.35, -.10, -.90), .015, .018),    # thigh
    (lambda p: ell(p, (-.062, -.030, .046), (.042, .030, .046)), (.30, -.05, -.90), .014, .020),   # shoulder on our side
    (lambda p: limb(p, (.110, -.068, .017), (.018, -.092, .015), .017, .0135), (-.9, -.1, .1), .008, .010),   # hind foot,
    (lambda p: ell(p, (.010, -.095, .0155), (.021, .0155, .0145)), (-.9, -.1, .1), .005, .006),               # and its toes
    (lambda p: limb(p, (-.050, -.052, .022), (-.140, -.126, .016), .021, .0145), (-.8, -.5, .0), .009, .014),  # foreleg on our side,
    (lambda p: ell(p, (-.158, -.142, .0155), (.0215, .0185, .0145)), (-.7, -.6, .1), .005, .007),              # and its paw
    (lambda p: limb(p, (-.110, -.020, .022), (-.200, -.112, .016), .021, .0140), (-.7, -.6, .0), .009, .014),  # the other one,
    (lambda p: ell(p, (-.213, -.126, .0150), (.0190, .0190, .0140)), (-.7, -.6, .1), .005, .007),              # and its paw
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
    lock = np.stack([waves(root, 60 + i, .011) for i in range(3)], -1) * .38 + np.stack([waves(root, 70 + i, .035) for i in range(3)], -1) * .22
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
    i = np.linspace(0, 1, 80); line = np.stack([np.interp(i, np.linspace(0, 1, 6), spine[:, k]) for k in range(3)], -1)
    d = np.linalg.norm(p[:, None, :2] - line[None, :, :2], axis=-1); at = i[d.argmin(1)] + .0; s = np.sin(at * 2 * math.pi * 6.6 + w * 1.7 + (.10 - p[:, 2]) * 16)
    c = mix(c, STRIPE, step(.10, .75, s) * (.80 + .3 * waves(p, 9, .03)) * step(.028, .062, p[:, 2]))
    c = mix(c, STRIPE, step(.020, .006, d.min(1)) * step(.10, .125, p[:, 2]) * .65)
    for a, b in (((.010, -.095, .015), .034), ((-.158, -.142, .015), .034), ((-.213, -.126, .015), .036)): c = mix(c, WHITE, step(b + .010, b - .004, np.linalg.norm(p - np.array(a), axis=1) + w * .006))
    return mix(c, WHITE, step(.052, .036, np.linalg.norm((p - np.array((-.135, -.070, .040))) * (1, 1, 1.0), axis=1) + w * .004))


def face(q):
    x, y, z = np.abs(q[:, 0]), q[:, 1], q[:, 2]; w = waves(q, 4, .02)
    c = mix(np.broadcast_to(GINGER, q.shape).copy(), PALE, .25 + .3 * w)
    c = mix(c, STRIPE, step(.2, .8, np.sin(x * 620 + 1.4 + w * .5)) * step(.010, .018, z) * step(.034, .018, y) * .85)            # The lines on its forehead,
    c = mix(c, STRIPE, step(.35, .9, np.sin((z + .35 * y) * 560 + 1.0)) * step(.026, .034, x) * step(-.026, -.016, z) * .75)       # on its cheeks,
    c = mix(c, PALE, np.exp(-((x - .0188) / .011) ** 2 - ((z - .0105) / .0045) ** 2) * step(.012, .02, y) * .9)                   # light above the eyes,
    muzzle = step(.0225, .0165, np.sqrt((x * .92) ** 2 + ((z + .0145) * 1.15) ** 2) + w * .001) * step(.012, .022, y); blaze = step(.0062, .0035, x + np.maximum(z - .004, 0) * .22) * step(.022, .010, z) * step(.012, .022, y)
    return mix(c, WHITE, np.maximum.reduce([muzzle, blaze * .85, step(-.014, -.024, z)]))


# ---- The tail lies around the hind foot. Its end can rise and curl ----
TAIL = np.array([(.172, .030, .040), (.205, .000, .026), (.212, -.048, .021), (.180, -.098, .0205), (.122, -.124, .0205), (.060, -.131, .0200), (.004, -.136, .0195), (-.044, -.147, .0190)])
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


def thick(s): return .0135 * (1 - .28 * s) * np.sqrt(np.clip((1.005 - s) / .06, 0, 1).clip(0, 1)) + .0004


# ---- Ears: a shell that opens to the front ----
EAR = np.array((.0245, -.0065, .0315))
def shell(side, inner=False, n=15, m=13):
    u, v = np.meshgrid(np.linspace(-1, 1, n), np.linspace(0, 1, m)); w = .0190 * (1 - v ** 1.55) * (1 + .22 * np.sin(v * math.pi)) + .0006
    x = u * w; y = -.0105 * (1 - u * u) * (1 - .75 * v) + (.0012 if inner else 0); z = .0385 * v * (1 - .04 * u * u) - .006
    p = np.stack([x + side * .0045 * v, y - .004 * v, z], -1).reshape(-1, 3); f = [(j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i) for j in range(m - 1) for i in range(n - 1)]
    return (p.astype(np.float32), f, u.ravel(), v.ravel())


def ear_turn(side, back=0.0, down=0.0):
    """How it stands on the head: outwards, and a twitch turns it back and down."""
    return turn("Z", -side * (.52 + back)) @ turn("Y", side * (.40 + down)) @ turn("X", .16 + .35 * back)


class Cat:
    def __init__(self, at, name="cat", many=1.0):
        r = np.random.default_rng(1); self.at, self.moves, self.all = at, [], bpy.data.collections.new(name)
        self.fur = self.hair_stuff(); under = mat("under", 0xB87848, .9); hide = mat("hide", 0xB87848, .9); n = hide.node_tree.nodes.new("ShaderNodeVertexColor"); n.layer_name = "coat"; hide.node_tree.links.new(n.outputs[0], hide.node_tree.nodes["Principled BSDF"].inputs["Base Color"]); pink = mat("pink", 0xD9958A, .55); dark = mat("lid", 0x20100A, .5); toe = mat("toe", 0x9A7A66, .9); nose = mat("nose", 0xC97F78, .38); wire = mat("whisker", 0xF4EEE4, .4)
        # The skin of the body, which goes with the head at the neck, and that of the head. They are apart, or the chin would stay stuck to the paws.
        on_head = lambda p: head(((p - HEAD) @ FACE).astype(np.float32)); parts = []
        for name_, f, share in (("skin", body, .72), ("skull", on_head, .28)):
            lo, hi = ((-.25, -.19, -.002), (.22, .15, .17)) if f is body else (HEAD - .075, HEAD + .075)
            v, t = skin(f, lo, hi, .0022); w = self.on_neck(v) if f is body else np.ones(len(v), np.float32); self.mesh(name_, v, t, hide, w)
            a = coat(v) if f is body else face((v - HEAD) @ FACE); bpy.data.objects[name_].data.color_attributes.new("coat", "FLOAT_COLOR", "POINT").data.foreach_set("color", np.concatenate([a * .8, np.ones((len(v), 1))], 1).astype(np.float32).ravel())
            p = scatter(v, t, int(900000 * many * share), r); p = p[(on_head if f is body else body)(p) > -.005]; parts.append((p, slope(f, p), np.full(len(p), float(f is not body), np.float32)))
        p, out, own = (np.concatenate(x) for x in zip(*parts)); q = (p - HEAD) @ FACE
        near = np.stack([f(p) for f, *_ in PARTS], -1); k = np.exp(-(near - near.min(-1, keepdims=True)) / .008); k /= k.sum(-1, keepdims=True)
        comb = k @ np.array([unit(np.array(a)) for _, a, *_ in PARTS]); long = k @ np.array([x for _, _, x, _ in PARTS])
        from_nose = unit(q - np.array((0, .047, -.004))) @ FACE.T; comb = comb * (1 - own[:, None]) + from_nose * own[:, None]
        reach = np.linalg.norm(q - np.array((0, .040, -.004)), axis=1); long = long * (1 - own) + own * np.interp(reach, (0, .015, .035, .07), (.0022, .0032, .0068, .0125))
        long *= np.where(own > .5, 1 + .9 * step(.028, .040, np.abs(q[:, 0])) * step(.012, -.010, q[:, 2]), 1)
        # Where it is short it is dense, or one would see the skin.
        few = r.random(len(p)) < np.clip(.0052 / np.maximum(long, .0035), .30, 1)
        # None grows on the nose, and little where the lids meet.
        lid = self.lids(); shut = np.min([np.linalg.norm(q[:, None] - l[None, ::3], axis=-1).min(1) for l in lid], 0); bare = np.linalg.norm((q - np.array((0, .0480, -.0045))) / (.0052, .006, .0040), axis=1)
        keep = few & (bare > 1) & (shut > .0011) & (p[:, 2] > .001); long = long * (.35 + .65 * step(.001, .006, shut))
        c = coat(p); c = c + (face(q) - c) * own[:, None]
        c = mix(c, C(0x5A2A12), step(.0034, .0012, shut) * .8)
        p, out, comb, long, c, own = (x[keep] for x in (p, out, comb, long, c, own)); self.hair("fur", hairs(p, out, comb, long, r), c, np.where(own > .5, 1, self.on_neck(p)), r)
        # Its face.
        m = lambda x: x @ FACE.T + HEAD; H = lambda x: np.ones(len(x), np.float32)
        for l in lid: self.line(m(l), .00105, dark, 1)
        nv = np.array([(-.0050, .0466, -.0022), (0, .0482, -.0016), (.0050, .0466, -.0022), (.0030, .0480, -.0050), (0, .0486, -.0072), (-.0030, .0480, -.0050), (0, .0500, -.0040)]); self.mesh("nose", m(nv), [(0, 6, 1), (1, 6, 2), (2, 6, 3), (3, 6, 4), (4, 6, 5), (5, 6, 0)], nose, H(nv))
        for s in (-1, 1): self.line(m(self.on_face([(s * x, z) for x, z in ((0, -.0085), (0, -.0115), (.0035, -.0148), (.0080, -.0150), (.0115, -.0125))], .0002)), .00055, dark, 1)
        for s in (-1, 1):
            for i in range(7):
                a = -.34 + .115 * i; b = np.array((s * (.0100 + .0015 * (i % 3)), .0445 - .0015 * (i % 2), -.0085 - .0022 * (i % 3))); d = np.array((s * math.cos(a) * .93, .30 - .06 * (i % 3), math.sin(a) - .12)); l = .034 + .006 * (i % 3)
                self.line(m(np.stack([b + d * l * t - np.array((0, .35, .25)) * l * t * t * .5 for t in np.linspace(0, 1, 8)])), .00016, wire, 1, taper=True)
        # Its toes.
        for mid, ahead in (((-.158, -.142, .0155), (-.62, -.78)), ((-.213, -.126, .0150), (-.72, -.70)), ((.010, -.095, .0155), (-.96, -.28))):
            mid = np.array(mid); a = np.array((*ahead, 0)); a /= np.linalg.norm(a); b = np.array((-a[1], a[0], 0))
            for k in (-1, 0, 1):
                p = np.stack([mid + (a * math.cos(w) + np.array((0, 0, 1)) * math.sin(w)) * .05 + b * k * .0078 * (1 - .15 * math.sin(w)) for w in np.linspace(-.20, .55, 14)]).astype(np.float32)
                for _ in range(60): p += unit(mid + b * k * .0070 - p) * np.maximum(whole(p) - .0016, -.002)[:, None] * .7
                self.line(p, .0006, toe, 0)
        # Its ears.
        for s in (-1, 1):
            for inner in (False, True):
                v, f, u, w = shell(s, inner); self.mesh(f"ear{s}{inner}", v, f, pink if inner else under, None, ear=s)
            v, f, u, w = shell(s); tri = np.array([x for a, b, c_, d in f for x in ((a, b, c_), (a, c_, d))]); p = scatter(v, tri, int(15000 * many), r)
            def nearest(p): i = np.linalg.norm(p[:, None] - v[None], axis=-1).argmin(1); return u[i], w[i]
            uu, vv = nearest(p); out = unit(np.stack([uu * .75, -np.ones_like(uu), np.full_like(uu, .1)], -1)); up = unit(np.stack([-uu * .35, 0 * uu, np.ones_like(uu)], -1)); c = mix(np.broadcast_to(GINGER, p.shape).copy(), STRIPE, .25 + .45 * vv)
            self.hair(f"earfur{s}", hairs(p, out, up, .0048 * (1 - .35 * vv), r, .22, .12), c, None, r, ear=s)
            e = p[np.abs(uu) > .72]; eu = np.sign(nearest(e)[0]); self.hair(f"rim{s}", hairs(e, unit(np.stack([eu, 0 * eu + .5, 0 * eu], -1)), np.tile((0., 0, 1), (len(e), 1)), .0036, r, .35), mix(np.broadcast_to(PALE, e.shape).copy(), GINGER, .3 + 0 * eu), None, r, ear=s)
            n = int(1500 * many); a = r.uniform(-1, 1, n); b = np.stack([a * .016, -.006 * (1 - a * a) + .002, r.uniform(-.004, .008, n)], -1).astype(np.float32); d = np.stack([-a * .55 + r.normal(0, .15, n) + s * .1, np.full(n, .35), np.ones(n)], -1)
            self.hair(f"tuft{s}", hairs(b, np.tile((0., 1, 0), (n, 1)), d, r.uniform(.010, .022, n), r, .25, .10), np.broadcast_to(WHITE, (n, 3)), None, r, ear=s)
        # Its tail.
        s = np.linspace(0, 1, RINGS); a = np.linspace(0, 2 * math.pi, 14, endpoint=False); ring = np.stack([np.zeros((RINGS, 14)), np.cos(a) * thick(s)[:, None], np.sin(a) * thick(s)[:, None]], -1).reshape(-1, 3); ids = np.repeat(np.arange(RINGS), 14)
        f = [(j * 14 + i, j * 14 + (i + 1) % 14, (j + 1) * 14 + (i + 1) % 14, (j + 1) * 14 + i) for j in range(RINGS - 1) for i in range(14)]; self.mesh("tail", ring.astype(np.float32), f, under, None, tail=ids)
        n = int(95000 * many); j = r.integers(0, RINGS, n); b = r.random(n) * 2 * math.pi; o = np.stack([0 * b, np.cos(b), np.sin(b)], -1); root = o * thick(s[j])[:, None] + np.stack([r.uniform(-.5, .5, n) * .30 / RINGS, 0 * b, 0 * b], -1)
        end = step(.93, 1, s[j]); c = mix(np.broadcast_to(GINGER, o.shape).copy(), PALE, .25 + .3 * np.sin(b * -1) * (np.sin(b) < 0)); c = mix(c, STRIPE, step(.15, .7, np.sin(s[j] * 62 + r.normal(0, .25, n))) * .85); c = mix(c, WHITE, step(.88, .93, s[j] + r.normal(0, .012, n)))
        self.hair("tailfur", hairs(root.astype(np.float32), o, np.tile((1., 0, 0), (n, 1)), .0175 * (1 - .15 * s[j]), r, .38, .15), c, None, r, tail=j)
        self.pose()

    # ---- Its parts ----
    def hair_stuff(self):
        m = bpy.data.materials.new("fur"); m.use_nodes = True; n, l = m.node_tree.nodes, m.node_tree.links; n.clear(); o = n.new("ShaderNodeOutputMaterial"); h = n.new("ShaderNodeBsdfHairPrincipled"); a = n.new("ShaderNodeAttribute"); a.attribute_name = "coat"
        h.inputs["Roughness"].default_value, h.inputs["Radial Roughness"].default_value = .42, .55; l.new(a.outputs["Color"], h.inputs["Color"]); l.new(h.outputs[0], o.inputs[0]); return m

    def on_neck(self, p):
        """How much of each point of the body goes with the head: the neck does, the forelegs do not."""
        q = (p - HEAD) @ FACE; d = head(q.astype(np.float32)); feet = np.minimum.reduce([PARTS[i][0](p.astype(np.float32)) for i in (8, 9, 10, 11)])
        return (step(.030, .002, d) * step(.003, .014, feet)).astype(np.float32)

    def lids(self):
        """Eyes that are shut: a line that hangs down."""
        return [self.on_face([(s * x, z) for x, z in zip(np.linspace(.0095, .0285, 25), .0050 - .0042 * np.sin(np.linspace(0, math.pi, 25)) + np.linspace(-.0012, .0026, 25))], .0006) for s in (-1, 1)]

    def on_face(self, xz, above=0.0):
        p = np.array([(x, .07, z) for x, z in xz], np.float32)
        for _ in range(60): p[:, 1] -= np.maximum(head(p) - above, -.002) * .8
        return p

    def link(self, o): bpy.context.collection.objects.link(o); self.all.objects.link(o); o.matrix_world = self.at; return o

    def mesh(self, name, v, f, m, with_head, ear=0, tail=None):
        me = bpy.data.meshes.new(name); me.from_pydata([tuple(map(float, x)) for x in v], [], [tuple(int(i) for i in x) for x in f]); me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), bool)); me.materials.append(m); self.link(bpy.data.objects.new(name, me))
        self.moves.append((lambda p: (me.vertices.foreach_set("co", p.astype(np.float32).ravel()), me.update()), np.asarray(v, np.float32)[:, None], with_head, ear, tail))

    def curves(self, name, p, m, radius, colour=None):
        c = bpy.data.hair_curves.new(name); n, k = p.shape[:2]; c.add_curves([k] * n); c.materials.append(m); a = c.attributes.get("radius") or c.attributes.new("radius", "FLOAT", "POINT"); a.data.foreach_set("value", np.tile(radius, n).astype(np.float32))
        if colour is not None: c.attributes.new("coat", "FLOAT_COLOR", "CURVE").data.foreach_set("color", np.concatenate([colour, np.ones((n, 1))], 1).astype(np.float32).ravel())
        self.link(bpy.data.objects.new(name, c)); return lambda q: (c.attributes["position"].data.foreach_set("vector", q.astype(np.float32).ravel()), c.update_tag())

    def hair(self, name, p, colour, with_head, r, ear=0, tail=None):
        c = np.clip(colour * r.uniform(.80, 1.18, (len(p), 1)), .003, .93); self.moves.append((self.curves(name, p, self.fur, np.array((1, .95, .8, .55, .12)) * .00013, c), p, with_head, ear, tail))

    def line(self, p, radius, m, with_head, taper=False):
        n = len(p); p = p[None].astype(np.float32); self.moves.append((self.curves("line", p, m, radius * (np.linspace(1, .25, n) if taper else np.interp(np.linspace(0, 1, n), (0, .25, .75, 1), (.35, 1, 1, .35)))), p, np.full(1, float(with_head), np.float32), 0, None))

    # ---- How it lies ----
    def pose(self, yaw=0.0, pitch=0.0, roll=0.0, rise=0.0, ears=((0, 0), (0, 0)), lift=0.0, curl=0.0):
        """Angles of the head from how it sleeps, how far it rises, how far each ear is turned back and down, and how the end of the tail lies."""
        side = FACE[:, 0]; R = turn("Z", yaw) @ np.array(Matrix.Rotation(pitch, 3, Vector(side))) @ np.array(Matrix.Rotation(roll, 3, Vector(FACE[:, 1]))); by = np.array((0, 0, rise)); line, frame = tail(lift, curl)
        for put, p, with_head, ear, on in self.moves:
            if on is not None: q = line[on][:, None] + np.einsum("nki,nij->nkj", p, frame[on])
            elif ear: q = (p @ ear_turn(ear, *ears[ear > 0]).T + EAR * (ear, 1, 1)) @ FACE.T + HEAD; q = (q - NECK) @ R.T + NECK + by
            else: w = with_head[:, None, None]; q = p + ((p - NECK) @ R.T + NECK + by - p) * w
            put(q)
        bpy.context.view_layer.update()


# ---- What moves, for the pictures that fireside.hlsl puts together ----
def turned(a, **more):
    """It lifts its head a bit and lays it down turned the other way: from 0 to 1."""
    return dict(yaw=.36 * a, pitch=.05 * a + .07 * math.sin(math.pi * a), roll=.16 * a, rise=.010 * math.sin(math.pi * a), **more)


HEADS = [turned(i / 11) for i in range(12)] + [turned(a, ears=((.55 * k, .30 * k), (0, 0)) if e == 0 else ((0, 0), (.55 * k, .30 * k))) for a in (0, 1) for e in (0, 1) for k in (.2, .4, .6, .8, 1)]
TAILS = [dict(lift=.62 * i / 23, curl=.42 * i / 23) for i in range(24)]
