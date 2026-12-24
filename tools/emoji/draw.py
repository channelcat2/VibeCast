"""Draws the things for which there is no emoji, in the style of the others: soft shapes, lit from above, with a violet shade below.

    python tools/emoji/draw.py <folder>      writes <name>.png, 256 by 256, for each of them

Each is a form that says how far away its surface is, and a ray for every point looks for it. Needs numpy and Pillow."""
import sys
import numpy as np
from PIL import Image

SIZE, MORE = 256, 2


def v(*a): return np.array(a, float)
def length(p): return np.sqrt((p * p).sum(-1))
def ball(p, at, r): r = np.broadcast_to(np.array(r, float), 3); q = (p - v(*at)) / r; k = length(q); return (k - 1) * r.min()
def bar(p, a, b, ra, rb=None):
    a, b = v(*a), v(*b)
    t = np.clip(((p - a) @ (b - a)) / ((b - a) @ (b - a)), 0, 1)
    return length(p - a - t[..., None] * (b - a)) - (ra + ((ra if rb is None else rb) - ra) * t)
def box(p, at, half, round):
    q = np.abs(p - v(*at)) - np.array(half) + round
    return length(np.maximum(q, 0)) + np.minimum(q.max(-1), 0) - round
def tube(p, at, axis, half, r, round=0.03):
    """Round around one of the axes."""
    p = p - v(*at); o = [i for i in range(3) if i != axis]
    q = np.stack([np.hypot(p[..., o[0]], p[..., o[1]]) - r + round, np.abs(p[..., axis]) - half + round], -1)
    return length(np.maximum(q, 0)) + np.minimum(q.max(-1), 0) - round
def ring(p, at, axis, r, thick):
    p = p - v(*at); o = [i for i in range(3) if i != axis]
    return np.hypot(np.hypot(p[..., o[0]], p[..., o[1]]) - r, p[..., axis]) - thick
def join(k, *d):
    a = d[0]
    for b in d[1:]:
        h = np.maximum(k - np.abs(a - b), 0) / k; a = np.minimum(a, b) - h * h * k / 4
    return a
def cut(a, b, k=0.03): return -join(k, -a, b)
def turn(p, x=0, y=0, z=0):
    for angle, (i, j) in ((z, (0, 1)), (y, (0, 2)), (x, (1, 2))):
        if angle:
            c, s = np.cos(np.radians(angle)), np.sin(np.radians(angle)); q = p.copy()
            q[..., i], q[..., j] = c * p[..., i] + s * p[..., j], -s * p[..., i] + c * p[..., j]; p = q
    return p


# Each gives a list of (distance, colour, gloss). A colour can be one for every point.
def rgb(h): return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)])
def mix(a, b, t): t = np.clip(t, 0, 1)[..., None]; return rgb(a) * (1 - t) + rgb(b) * t


def blaster(p):
    p = turn(p, x=6, y=-24, z=-8)
    q = turn(p - v(0.40, -0.36, 0), z=16)
    return [
        (join(0.06, tube(p, (-0.18, 0.26, 0), 0, 0.42, 0.155, 0.05), box(p, (0.34, 0.22, 0), (0.34, 0.21, 0.15), 0.08)), mix('8FA6FF', '5B78F0', (0.42 - p[..., 1]) * 2.2), 0.7),
        (tube(p, (-0.70, 0.26, 0), 0, 0.12, 0.21, 0.06), rgb('FF8A1F'), 0.7),
        (tube(p, (-0.84, 0.26, 0), 0, 0.03, 0.10, 0.02), rgb('5A2A12'), 0.1),
        (tube(p, (0.06, 0.21, 0), 0, 0.16, 0.245, 0.07), rgb('FFD23C'), 0.8),
        (box(q, (0, 0, 0), (0.155, 0.37, 0.12), 0.09), mix('FF9A2E', 'F2541B', (0.2 - q[..., 1]) * 1.6), 0.5),
        (cut(ring(p, (0.13, -0.08, 0), 2, 0.17, 0.042), box(p, (0.13, 0.22, 0), (0.4, 0.2, 0.4), 0.01)), rgb('FF9A2E'), 0.5),
        (bar(p, (0.13, 0.0, 0), (0.08, -0.12, 0), 0.04), rgb('4A3B8C'), 0.5),
        (bar(p, (0.60, 0.40, 0), (0.70, 0.56, 0), 0.06, 0.08), rgb('FF5A7A'), 0.6),
        (bar(p, (-0.52, 0.42, 0), (-0.52, 0.50, 0), 0.04), rgb('FF5A7A'), 0.6),
    ]


def laser(p):
    q = turn(p, z=38, y=0)
    q = q - v(0.22, 0, 0)
    return [
        (tube(q, (0.30, 0, 0), 0, 0.44, 0.215, 0.07), mix('8A7BFF', '5140D8', (0.15 - q[..., 1]) * 3), 0.9),
        (tube(q, (-0.18, 0, 0), 0, 0.10, 0.235, 0.05), rgb('FFC83C'), 0.9),
        (tube(q, (-0.33, 0, 0), 0, 0.09, 0.165, 0.05), rgb('DCE3F2'), 1),
        (join(0.03, ball(q, (0.14, 0.17, -0.10), (0.12, 0.07, 0.09))), rgb('FF4060'), 0.9),
    ]


def laser_light(img):
    """The beam with its dot, drawn into the finished picture."""
    n = img.shape[0]; y, x = np.mgrid[0:n, 0:n] / n
    a, b = np.array([0.46, 0.555]), np.array([0.155, 0.795])
    d = b - a; t = np.clip(((x - a[0]) * d[0] + (y - a[1]) * d[1]) / (d @ d), 0, 1)
    far = np.hypot(x - a[0] - t * d[0], y - a[1] - t * d[1]); dot = np.hypot(x - b[0], y - b[1])
    ray = lambda w: np.clip((w - far) * n / 3 + .5, 0, 1); spot = lambda w: np.clip((w - dot) * n / 3 + .5, 0, 1)
    for solid, colour in ((np.clip(1 - dot / 0.15, 0, 1) ** 1.6 * 0.9, 'FF2F55'), (ray(0.026), 'FF3B5C'), (ray(0.011), 'FFB3C0'), (spot(0.062), 'FF3B5C'), (spot(0.034), 'FFF2F4')):
        s = solid[..., None] * (1 - img[..., 3:] * (0 if colour != 'FF3B5C' else 0.0)); under = img[..., 3:]
        img = np.concatenate([rgb(colour) * s + img[..., :3] * (1 - s), s + under * (1 - s)], -1)
    return img


def can(p):
    p = turn(p, x=-20, z=-10)
    stripe = np.abs(p[..., 1] + 0.05 - p[..., 0] * 0.22) - 0.17
    red = mix('FF5A4F', 'D9203F', (0.3 - p[..., 1]) * 0.9)
    body = np.where((stripe < 0)[..., None], rgb('FFF3D8'), red)
    star = np.hypot(p[..., 0] - 0.02, p[..., 1] + 0.05) - 0.11
    body = np.where((star < 0)[..., None], rgb('FFB52E'), body)
    foam = join(0.08, *[ball(p, a, r) for a, r in (((-0.08, 0.76, 0.05), 0.15), ((0.12, 0.79, 0), 0.17), ((0.0, 0.90, -0.02), 0.13), ((0.24, 0.70, 0.12), 0.11), ((-0.2, 0.70, 0.12), 0.10), ((0.27, 0.56, 0.24), 0.08))])
    return [
        (tube(p, (0, -0.04, 0), 1, 0.60, 0.44, 0.07), body, 0.8),
        (join(0.03, tube(p, (0, -0.02, 0), 1, 0.69, 0.385, 0.05), ring(p, (0, 0.65, 0), 1, 0.375, 0.035)), rgb('CDD6E8'), 1),
        (foam, mix('FFFFFF', 'F5E3D0', (0.85 - p[..., 1]) * 2), 0.2),
    ]


def pillow(p):
    p = turn(p, x=10, y=-16, z=16)
    x, y = np.abs(p[..., 0]) / 0.80, np.abs(p[..., 1]) / 0.60
    thick = 0.05 + 0.33 * np.sqrt(np.clip((1 - np.clip(x, 0, 1) ** 2.6) * (1 - np.clip(y, 0, 1) ** 2.6), 0, 1))
    pull = 1 - 0.09 * (1 - np.clip(x, 0, 1) ** 2) * np.clip(y, 0, 1) ** 3 - 0.0
    q = np.abs(p) - np.stack([np.full_like(x, 0.80) * (1 - 0.09 * (1 - np.clip(y, 0, 1) ** 2)), np.full_like(x, 0.60) * pull, thick], -1) + 0.05
    d = (length(np.maximum(q, 0)) + np.minimum(q.max(-1), 0) - 0.05) * 0.55
    stripes = np.sin(p[..., 0] * 17) > 0.55
    colour = np.where(stripes[..., None], rgb('8FB4FF'), mix('FFFFFF', 'DCE4FA', (0.3 - p[..., 1])))
    ends = join(0.05, *[ball(p, (sx * 0.80, sy * 0.60, 0), 0.075) for sx in (-1, 1) for sy in (-1, 1)])
    return [(d, colour, 0.15), (ends, rgb('6F95F5'), 0.3)]


def duck(p):
    p = turn(p, x=8, y=24)
    yellow = mix('FFE04A', 'FFA91F', (0.25 - p[..., 1]) * 1.1)
    body = join(0.16, ball(p, (0.12, -0.36, 0), (0.62, 0.40, 0.44)), bar(p, (0.52, -0.22, 0), (0.80, 0.08, 0), 0.20, 0.07), ball(p, (-0.24, 0.30, 0), 0.39))
    wing = ball(turn(p - v(0.22, -0.28, -0.40), z=-14), (0, 0, 0), (0.30, 0.19, 0.12))
    bill = join(0.05, ball(p, (-0.66, 0.26, 0), (0.20, 0.075, 0.17)), ball(p, (-0.62, 0.17, 0), (0.15, 0.06, 0.13)))
    eyes = np.minimum(ball(p, (-0.44, 0.42, -0.27), 0.085), ball(p, (-0.44, 0.42, 0.27), 0.085))
    glint = np.minimum(ball(p, (-0.475, 0.455, -0.335), 0.028), ball(p, (-0.475, 0.455, 0.335), 0.028))
    return [(np.minimum(body, join(0.04, body, wing)), yellow, 0.8), (bill, mix('FF8A2A', 'F0501E', (0.25 - p[..., 1]) * 4), 0.7), (eyes, rgb('2B1D3F'), 1), (glint, rgb('FFFFFF'), 0)]


def feather(p):
    p = turn(p, x=10, y=-14, z=-40)
    x = p[..., 0] - 0.16 * (p[..., 1] - 0.1) ** 2 + 0.03  # Bent.
    q = np.stack([x, p[..., 1], p[..., 2]], -1)
    t = np.clip((p[..., 1] + 0.55) / 1.45, 0, 1)
    wide = 0.36 * np.sqrt(np.sin(np.pi * np.clip(t * 0.93 + 0.07, 0, 1)))
    barbs = 0.012 * np.sin((p[..., 1] - np.abs(x) * 0.9) * 46)
    d = np.stack([np.abs(x) - wide, np.abs(p[..., 1] - 0.17) - 0.74, np.abs(p[..., 2] + np.abs(x) * 0.25) - 0.045 - barbs], -1) + 0.03
    vane = (length(np.maximum(d, 0)) + np.minimum(d.max(-1), 0) - 0.03) * 0.5
    # Two gaps, as a used one has.
    for y, s in ((0.30, 1), (-0.16, -1)): vane = cut(vane, bar(q, (0.10 * s, y - 0.10, 0), (0.5 * s, y + 0.16, 0), 0.012, 0.07), 0.02)
    return [(vane, mix('FF9AD5', '8A6BFF', (0.75 - p[..., 1]) * 0.75), 0.3), (bar(q, (0, -0.96, -0.02), (0, 0.80, -0.03), 0.05, 0.018), rgb('FFF3E0'), 0.5)]


def snowball(p):
    rng = np.random.default_rng(4)
    bumps = []
    for _ in range(26):
        d = rng.normal(size=3); d /= np.linalg.norm(d); bumps.append(ball(p, d * 0.56, 0.17 + rng.random() * 0.07))
    body = join(0.10, ball(p, (0, 0, 0), 0.68), *bumps)
    bits = join(0.02, ball(p, (0.72, 0.62, 0), 0.10), ball(p, (0.86, 0.34, 0), 0.055), ball(p, (-0.80, -0.58, 0), 0.08), ball(p, (-0.72, 0.70, 0), 0.06))
    return [(np.minimum(body, bits), mix('FFFFFF', 'B9D2FF', (0.35 - p[..., 1]) * 0.9), 0.15)]


def balloon(p):
    p = turn(p, z=-24)
    body = join(0.22, ball(p, (0, -0.16, 0), (0.60, 0.60, 0.58)), bar(p, (0, 0.30, 0), (0, 0.56, 0), 0.22, 0.07))
    knot = join(0.04, ring(p, (0, 0.66, 0), 1, 0.10, 0.045), bar(p, (0, 0.62, 0), (0, 0.74, 0), 0.06, 0.11))
    return [(body, mix('4FC3FF', '2A6BF2', (0.35 - p[..., 1]) * 0.95), 1), (knot, rgb('2A7BF5'), 0.8)]


def pie(p):
    p = turn(p, x=-34, z=-8)
    a = np.arctan2(p[..., 0], p[..., 2]); r = np.hypot(p[..., 0], p[..., 2])
    y = np.clip((p[..., 1] + 0.42) / 0.42, 0, 1); q = np.stack([r - (0.55 + 0.25 * y) - 0.018 * np.cos(a * 20), np.abs(p[..., 1] + 0.21) - 0.21], -1) + 0.04
    crust = (length(np.maximum(q, 0)) + np.minimum(q.max(-1), 0) - 0.04) * 0.7
    rim = ring(p, (0, 0.02, 0), 1, 0.76, 0.075 + 0.012 * np.cos(a * 20)) * 0.8
    cream = join(0.09, ball(p, (0, 0.05, 0), (0.68, 0.22, 0.68)), *[ball(p, (np.sin(i * 0.785) * 0.47, 0.17, np.cos(i * 0.785) * 0.47), (0.19, 0.17, 0.19)) for i in range(8)], ball(p, (0, 0.30, 0), 0.24), ball(p, (0.02, 0.46, 0), 0.13))
    cherry = ball(p, (0.02, 0.63, -0.04), 0.135)
    return [(np.minimum(crust, rim), mix('FFC468', 'D9772B', (0.05 - p[..., 1]) * 2.2), 0.4), (cream, mix('FFFFFF', 'FFE3D6', (0.35 - p[..., 1]) * 2), 0.4), (cherry, rgb('F0203F'), 1), (bar(p, (0.02, 0.74, -0.04), (0.12, 0.88, 0), 0.022), rgb('4E8F3A'), 0.2)]


def hammer(p):
    p = turn(p, x=6, y=-26, z=-36)
    head = [(tube(p, (0, 0.44, 0), 0, 0.30, 0.25, 0.05), mix('FF6A5A', 'E0284A', (0.6 - p[..., 1]) * 2), 0.8)]
    for s in (-1, 1):
        head.append((np.minimum.reduce([ring(p, (s * x, 0.44, 0), 0, 0.235, 0.055) for x in (0.30, 0.40)]), rgb('FFD94A'), 0.7))
        head.append((tube(p, (s * 0.55, 0.44, 0), 0, 0.10, 0.34, 0.06), mix('FF6A5A', 'E0284A', (0.6 - p[..., 1]) * 1.6), 0.8))
    return head + [(bar(p, (0, 0.20, 0), (0, -0.62, 0), 0.085, 0.085), mix('FFE05A', 'FFB01F', -p[..., 1]), 0.7), (bar(p, (0, -0.52, 0), (0, -0.88, 0), 0.125, 0.125), rgb('4C6BF0'), 0.6)]


def render(what):
    n = SIZE * MORE
    y, x = np.mgrid[0:n, 0:n]
    at = np.stack([(x + .5) / n * 2 - 1, 1 - (y + .5) / n * 2, np.full((n, n), -2.0)], -1) * v(1.08, 1.08, 1)
    way = v(0, 0, 1.0)
    p, hit = at.reshape(-1, 3), np.zeros(n * n, bool)
    left = np.arange(n * n); far = np.zeros(n * n)
    near = lambda q: np.min([d for d, _, _ in what(q)], 0)
    for _ in range(110):
        d = near(p[left] + far[left, None] * way)
        on = d < 0.0012; hit[left[on]] = True
        far[left] += np.where(on, 0, d * 0.8)
        left = left[~on & (far[left] < 4)]
        if len(left) == 0: break
    q = p[hit] + far[hit, None] * way
    e = 0.004
    normal = np.stack([near(q + v(*(e if i == k else 0 for k in range(3)))) - near(q - v(*(e if i == k else 0 for k in range(3)))) for i in range(3)], -1)
    normal /= np.maximum(length(normal), 1e-9)[:, None]
    parts = what(q); which = np.argmin([d for d, _, _ in parts], 0)
    colour = np.zeros_like(q); gloss = np.zeros(len(q))
    for i, (_, c, g) in enumerate(parts): m = which == i; colour[m] = np.broadcast_to(c, q.shape)[m]; gloss[m] = g
    lamp = v(-0.45, 0.75, -0.60); lamp /= np.linalg.norm(lamp)
    # Dark where something else is close.
    shade = np.ones(len(q))
    for step in (0.05, 0.12, 0.22): shade -= np.clip(step - near(q + normal * step), 0, None) * 1.5
    shade = np.clip(shade, 0.45, 1)
    light = np.clip(normal @ lamp * 0.5 + 0.5, 0, 1)
    out = colour * (0.62 + 0.50 * light)[:, None] * shade[:, None]
    violet = np.clip(-normal[:, 1] * 0.75 + 0.05, 0, 1) * 0.42 * (1 - 0.3 * light)
    out = out * (1 - violet[:, None]) + (colour * rgb('B04FD0') * 0.9 + rgb('7A3CC0') * 0.12) * violet[:, None]
    half = lamp + v(0, 0, -1); half /= np.linalg.norm(half)
    out += (np.clip(normal @ half, 0, 1) ** 46 * gloss * 0.60)[:, None]
    out += (np.clip(1 - np.abs(normal[:, 2]), 0, 1) ** 3 * np.clip(normal[:, 1], 0, 1) * 0.22)[:, None]
    img = np.zeros((n * n, 4)); img[hit, :3] = np.clip(out, 0, 1); img[hit, 3] = 1
    img = img.reshape(n, n, 4)
    if what is laser: img = laser_light(img)
    img[..., :3] *= img[..., 3:]
    img = img.reshape(SIZE, MORE, SIZE, MORE, 4).mean((1, 3))
    img[..., :3] /= np.maximum(img[..., 3:], 1e-6)
    return Image.fromarray((np.clip(img, 0, 1) * 255 + .5).astype('uint8'), 'RGBA')


ALL = dict(blaster=blaster, laser=laser, can=can, pillow=pillow, duck=duck, snowball=snowball, balloon=balloon, pie=pie, bonk=hammer, tickle=feather)
if __name__ == '__main__':
    for name, what in ALL.items():
        if len(sys.argv) > 2 and name not in sys.argv[2:]: continue
        render(what).save(f'{sys.argv[1]}/{name}.png'); print(name)
