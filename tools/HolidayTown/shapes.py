"""Shapes for the town as plain arrays of numpy, and how they become meshes in Blender."""
import math

import bpy
import numpy as np


class Soup:
    """Corners and faces that grow bit by bit. Each face knows its material by name, and whether it is smooth."""

    def __init__(self):
        self.v, self.f, self.m, self.s, self.n = [], [], [], [], 0

    def add(self, v, f, mat, smooth=False, at=None):
        v = np.asarray(v, float).reshape(-1, 3)
        if at is not None:
            v = at(v)
        f = np.asarray(f, int)
        if f.shape[1] == 3:
            f = np.concatenate([f, np.full((len(f), 1), -1 - self.n)], 1)
        self.v.append(v)
        self.f.append(f + self.n)
        self.m += [(mat, len(f))]
        self.s.append(np.full(len(f), smooth))
        self.n += len(v)

    def box(self, lo, hi, mat, at=None, turn=None):
        """turn: an angle about y through its middle, for slanted beams on a wall that looks to -y."""
        lo, hi = np.minimum(lo, hi).astype(float), np.maximum(lo, hi).astype(float)
        v = np.array([[x, y, z] for x in (0, 1) for y in (0, 1) for z in (0, 1)]) * (hi - lo) + lo
        if turn:
            c = (lo + hi) / 2
            s, k = math.sin(turn), math.cos(turn)
            d = v - c
            v = c + np.stack([d[:, 0] * k + d[:, 2] * s, d[:, 1], -d[:, 0] * s + d[:, 2] * k], 1)
        f = [[0, 1, 3, 2], [4, 6, 7, 5], [0, 4, 5, 1], [2, 3, 7, 6], [0, 2, 6, 4], [1, 5, 7, 3]]
        self.add(v, f, mat, False, at)

    def lathe(self, profile, mat, at=None, around=12, smooth=True, middle=(0, 0, 0)):
        """Turns points (radius, height) about z."""
        p = np.asarray(profile, float)
        a = np.arange(around) / around * 2 * math.pi
        v = np.stack([np.outer(p[:, 0], np.cos(a)), np.outer(p[:, 0], np.sin(a)), np.repeat(p[:, 1:2], around, 1)], -1).reshape(-1, 3) + middle
        i = np.arange(len(p) - 1)[:, None] * around + np.arange(around)[None]
        j = np.arange(len(p) - 1)[:, None] * around + (np.arange(around)[None] + 1) % around
        self.add(v, np.stack([i, j, j + around, i + around], -1).reshape(-1, 4), mat, smooth, at)

    def tube(self, points, radius, mat, at=None, around=6):
        p = np.asarray(points, float)
        r = np.broadcast_to(radius, len(p))
        d = np.gradient(p, axis=0)
        d /= np.linalg.norm(d, axis=1, keepdims=True) + 1e-9
        up = np.where(np.abs(d[:, 2:3]) > 0.9, [[1.0, 0, 0]], [[0, 0, 1.0]])
        a = np.cross(d, up)
        a /= np.linalg.norm(a, axis=1, keepdims=True) + 1e-9
        b = np.cross(d, a)
        t = np.arange(around) / around * 2 * math.pi
        v = (p[:, None] + (a[:, None] * np.cos(t)[None, :, None] + b[:, None] * np.sin(t)[None, :, None]) * r[:, None, None]).reshape(-1, 3)
        i = np.arange(len(p) - 1)[:, None] * around + np.arange(around)[None]
        j = np.arange(len(p) - 1)[:, None] * around + (np.arange(around)[None] + 1) % around
        self.add(v, np.stack([i, i + around, j + around, j], -1).reshape(-1, 4), mat, True, at)

    def ball(self, c, r, mat, at=None, fine=1, squash=1.0, rough=0.0, rng=None):
        v, f = ICO[fine]
        w = v * r
        if rough:
            w = w * (1 + rough * (rng.random((len(v), 1)) - 0.5))
        self.add(w * [1, 1, squash] + np.asarray(c, float), f, mat, True, at)

    def grid(self, p, mat, smooth=True, at=None):
        """p: rows of points, as an array of h by w by 3."""
        h, w = p.shape[:2]
        i = (np.arange(h - 1)[:, None] * w + np.arange(w - 1)[None]).reshape(-1)
        self.add(p.reshape(-1, 3), np.stack([i, i + 1, i + w + 1, i + w], 1), mat, smooth, at)

    def object(self, name, mats, link=True):
        me = bpy.data.meshes.new(name)
        if self.n:
            v, f = np.concatenate(self.v), np.concatenate(self.f)
            three = f[:, 3] < 0
            size = np.where(three, 3, 4)
            start = np.concatenate([[0], np.cumsum(size)[:-1]])
            loops = f.reshape(-1)[np.stack([np.ones_like(three)] * 3 + [~three], 1).reshape(-1)]
            me.vertices.add(len(v))
            me.vertices.foreach_set("co", v.astype(np.float32).reshape(-1))
            me.loops.add(len(loops))
            me.loops.foreach_set("vertex_index", loops.astype(np.int32))
            me.polygons.add(len(f))
            me.polygons.foreach_set("loop_start", start.astype(np.int32))
            names = list(dict.fromkeys(m for m, _ in self.m))
            for m in names:
                me.materials.append(mats[m])
            index = np.concatenate([np.full(k, names.index(m)) for m, k in self.m])
            me.polygons.foreach_set("material_index", index.astype(np.int32))
            me.polygons.foreach_set("use_smooth", np.concatenate(self.s))
            me.update(calc_edges=True)
        o = bpy.data.objects.new(name, me)
        if link:
            bpy.context.scene.collection.objects.link(o)
        return o


def _ico(fine):
    g = (1 + 5 ** 0.5) / 2
    v = [(-1, g, 0), (1, g, 0), (-1, -g, 0), (1, -g, 0), (0, -1, g), (0, 1, g), (0, -1, -g), (0, 1, -g), (g, 0, -1), (g, 0, 1), (-g, 0, -1), (-g, 0, 1)]
    f = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)]
    v = [np.array(p) / math.hypot(*p) for p in v]
    for _ in range(fine):
        had, out = {}, []

        def mid(a, b):
            k = (min(a, b), max(a, b))
            if k not in had:
                m = v[a] + v[b]
                v.append(m / np.linalg.norm(m))
                had[k] = len(v) - 1
            return had[k]
        for a, b, c in f:
            x, y, z = mid(a, b), mid(b, c), mid(c, a)
            out += [(a, x, z), (b, y, x), (c, z, y), (x, y, z)]
        f = out
    return np.array(v), np.array(f)


ICO = [_ico(i) for i in range(4)]


def placed(x, y, z, turned=0.0, size=1.0):
    """Puts points that are around 0 to this place, turned about z."""
    s, c = math.sin(turned), math.cos(turned)

    def at(v):
        v = v * size
        return np.stack([v[:, 0] * c - v[:, 1] * s + x, v[:, 0] * s + v[:, 1] * c + y, v[:, 2] + z], 1)
    return at


# ---- Noise ----

_P = np.random.default_rng(20261224).random((256, 256))


def noise(x, y):
    x, y = np.asarray(x, float), np.asarray(y, float)
    i, j = np.floor(x).astype(int), np.floor(y).astype(int)
    f, g = x - i, y - j
    f, g = f * f * f * (f * (f * 6 - 15) + 10), g * g * g * (g * (g * 6 - 15) + 10)
    a, b, c, d = _P[j & 255, i & 255], _P[j & 255, (i + 1) & 255], _P[(j + 1) & 255, i & 255], _P[(j + 1) & 255, (i + 1) & 255]
    return (a * (1 - f) + b * f) * (1 - g) + (c * (1 - f) + d * f) * g


def fbm(x, y, n=5, ridged=False):
    s, a, w = 0, 0.5, 1.0
    x, y = np.asarray(x, float), np.asarray(y, float)
    for _ in range(n):
        k = noise(x, y)
        if ridged:
            k = (1 - np.abs(2 * k - 1)) ** 2 * w
            w = np.clip(k * 1.8, 0, 1)
        s = s + a * k
        x, y = (x * 0.8 + y * 0.6) * 2.03 + 7.1, (-x * 0.6 + y * 0.8) * 2.03 + 3.7
        a *= 0.5
    return s


def smooth(a, b, x):
    t = np.clip((np.asarray(x, float) - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)
