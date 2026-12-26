"""What is far away on Neon drive: a city at the shore and hills beside it, in the haze of the evening.
blender -b --factory-startup -P roadfar.py -- <work> [samples]      then: python roadpack.py <work> ../../src/VibeCast/Themes"""
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
import numpy as np
from mathutils import noise

from kit import *

args = sys.argv[sys.argv.index("--") + 1:]
work, samples = Path(args[0]), int(args[1]) if len(args) > 1 else 48
work.mkdir(parents=True, exist_ok=True)
s = begin(); s.render.film_transparent = True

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
nn, l = s.world.node_tree.nodes, s.world.node_tree.links
e = nn.new("ShaderNodeTexEnvironment"); e.image = im; tc = nn.new("ShaderNodeTexCoord"); mp = nn.new("ShaderNodeMapping"); mp.inputs["Rotation"].default_value = (0, 0, -math.pi / 2)
l.new(tc.outputs["Generated"], mp.inputs[0]); l.new(mp.outputs[0], e.inputs[0]); l.new(e.outputs[0], nn["Background"].inputs[0]); nn["Background"].inputs[1].default_value = 1.0



hill, steel = mat("hill", 0x2A1A30, .95), mat("steel", 0x1A0C2C, .8)


def ridge(y, x0, x1, high, seed, homes):
    """A chain of hills with valleys that rain has cut, and houses with their lights on at its foot."""
    n, m = int((x1 - x0) / 4), 90
    r = np.random.default_rng(seed)
    V, top = [], np.zeros((m, n))
    for j in range(m):
        t = j / (m - 1)
        for i in range(n):
            x, d = x0 + (x1 - x0) * i / (n - 1), (t - 1) * 420
            q = Vector((x / 330 + seed * 7.3, d / 330, seed))
            a, w, f = 0, 1, 1
            for _ in range(6):
                v = 1 - abs(noise.noise(q * f)) * 2; a += w * v * v; w *= .47; f *= 2.05
            edge = min(1, max(0, min(x - x0, x1 - x) / 420)); edge = edge * edge * (3 - 2 * edge)
            z = high * edge * (a / 1.88) ** 1.5 * min(1, t * 1.35) ** 1.15 * 1.25 - 3
            top[j, i] = z; V.append((x, y + d, z))
    put(V, [(j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i) for j in range(m - 1) for i in range(n - 1)], hill, smooth=True)
    glow = [mat(f"home{k}", 0, .5, glow=c, bright=b, group="windows") for k, (c, b) in enumerate((((1, .74, .42), 14), ((1, .86, .66), 11), ((.75, .88, 1), 9)))]
    for _ in range(homes):
        j, i = int(m * r.uniform(.05, 1) ** 1.6 * .8), int(r.integers(0, n))
        if top[j, i] > 4: x, y_, z = V[j * n + i]; ball((x, y_ - 3, z + 3), r.uniform(.5, 1.0), glow[r.integers(3)], n=1)


ridge(1500, -1750, -300, 120, 3, 170); ridge(2000, -2100, -420, 250, 7, 40); ridge(1500, 330, 1750, 105, 5, 190); ridge(2000, 470, 2100, 235, 9, 40)

S = 512; tex = np.zeros((S, S, 3), np.uint8); r = np.random.default_rng(1)
for a in range(32):
    for b in range(32):
        if r.random() < .34: k = r.choice(4, p=[.52, .26, .14, .08]); c_ = np.array([(255, 196, 120), (255, 120, 170), (120, 214, 255), (255, 240, 220)][k]) * r.uniform(.35, 1); tex[b * 16 + 5:b * 16 + 12, a * 16 + 4:a * 16 + 12] = c_
im = bpy.data.images.new("windows", S, S); im.pixels.foreach_set(np.concatenate([tex[::-1] / 255, np.ones((S, S, 1))], -1).astype(np.float32).ravel()); im.filepath_raw = str(work / "windows.png"); im.file_format = "PNG"; im.save()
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
        if h > 90: tube([(x, y, h), (x, y, h + r.uniform(12, 30))], .55, steel); ball((x, y, h + 30 * .4), 1.6, beacon, n=1)
        elif k > .75: put([(x - w * .7, y - d * .7, h), (x + w * .7, y - d * .7, h), (x + w * .7, y + d * .7, h), (x - w * .7, y + d * .7, h), (x, y, h + w * 1.5)], [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], steel)

c_ = camera((0, 0, 14), (0, 1000, 14), .30, (3072, 576)); c_.data.clip_end = 5000; c_.data.shift_y = .078
s.cycles.use_denoising = True
back = s.world.node_tree.nodes["Background"].inputs[1]
back.default_value = 1; on("sky"); render(work, "far-sky", samples)
s.cycles.use_denoising = False; back.default_value = 0; on("windows"); render(work, "far-windows", 64)
