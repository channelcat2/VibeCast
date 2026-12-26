"""What the window of Fireside looks out on: hills with firs, and a path. One picture: how light falls, how much snow would lie there (trees below a half, ground above it),
and how far away it is. fireside.hlsl gives it the colours of the season and the hour. python outside.py <work> <Themes folder> [width] [samples]"""
import math
import sys
from pathlib import Path

import cv2
import numpy as np

from kit import *

work, to = Path(sys.argv[1]), Path(sys.argv[2]); work.mkdir(parents=True, exist_ok=True)
wide, samples = int(sys.argv[3]) if len(sys.argv) > 3 else 700, int(sys.argv[4]) if len(sys.argv) > 4 else 24
R = np.random.default_rng(9)
begin()
clay = mat("clay", 0xD0D0D0, .9)


def ground(x, y):
    return 5.0 * np.exp(-((x + 26) / 20) ** 2 - ((y - 62) / 22) ** 2) + 8.5 * np.exp(-((x - 24) / 26) ** 2 - ((y - 84) / 24) ** 2) + 13 / (1 + np.exp(-(y - 118) / 9)) * (.6 + .4 * np.sin(x * .045 + 1)) + .5 * np.sin(x * .21 + y * .13) + .35 * np.sin(x * .43 - y * .29) - .9 * np.exp(-((x - 3.5 * np.sin(y * .075 + .8)) / 1.7) ** 2) * (y < 74)


def fir(seed, rows=23):
    """Branches in rings, each a fan of twigs that hangs."""
    r = np.random.default_rng(seed); V, F = [], []
    for k in range(rows):
        z = .10 + .88 * (k / rows) ** .92; far = .27 * (1 - z) ** .85 + .012; n = int(17 - 9 * k / rows); a0 = r.random() * 6
        for i in range(n):
            a = a0 + 6.283 * i / n + r.uniform(-.2, .2); l = far * r.uniform(.8, 1.12); d = np.array([math.cos(a), math.sin(a)]); s = np.array([-d[1], d[0]]); m = 7
            for q in range(m):
                t0, t1 = q / m, (q + 1.25) / m; w = l * .34 * (1 - t0 * .75); drop = lambda t: z - l * (.20 * t + .42 * t * t) + l * .06 * (t > .85)
                for g in (-1, 1): j = len(V); c0, c1 = d * l * t0, d * l * min(t1, 1.05); V += [(*c0, drop(t0) + .004), (*c1, drop(t1) + .002), (*(c1 + s * g * w * .75 + d * l * .10), drop(t1) - w * .30 - r.uniform(0, .01)), (*(c0 + s * g * w), drop(t0) - w * .32)]; F.append((j, j + 1, j + 2, j + 3) if g > 0 else (j + 3, j + 2, j + 1, j))
    j = len(V); V += [(.012, 0, .86), (-.012, 0, .86), (0, 0, 1.03)]; F.append((j, j + 1, j + 2))
    o = put(V, F, clay); o.hide_render = True; return o


kinds = [fir(i) for i in range(5)]
n, m = 240, 260
X, Y = np.meshgrid(np.linspace(-1, 1, n), np.linspace(3, 175, m)); X = X * (8 + Y * .62); Z = ground(X, Y)
floor = put(np.stack([X, Y, Z], -1).reshape(-1, 3), [(j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i) for j in range(m - 1) for i in range(n - 1)], clay, smooth=True)
trees, P = [], []
for _ in range(9000):
    y = 15 + 140 * R.random() ** .8; x = R.uniform(-1, 1) * (5 + y * .50)
    open_ = abs(x - 3.5 * math.sin(y * .075 + .8)) < 3.2 + y * .035 and y < 70
    if open_ or R.random() > .25 + .75 * (math.sin(x * .13 + y * .07) * .5 + .5): continue
    h = R.uniform(3.4, 7.2) * (1 + .15 * (y > 60))
    if any((x - a) ** 2 + (y - b) ** 2 < (h * .30) ** 2 for a, b in P): continue
    P.append((x, y)); o = kinds[R.integers(5)].copy(); o.hide_render = False; o.matrix_world = Matrix.Translation((x, y, float(ground(x, y)) - .1)) @ Matrix.Rotation(R.random() * 6, 4, "Z") @ Matrix.Diagonal((h * R.uniform(.9, 1.15),) * 2 + (h, 1)); bpy.context.collection.objects.link(o); trees.append(o)
    if len(P) >= 620: break
say(len(P), "firs")
camera((0, 0, 3.2), (0, 60, 5.6), .56, (wide, wide * 3 // 4))
bpy.context.scene.world.node_tree.nodes["Background"].inputs[1].default_value = .55; bpy.context.scene.world.node_tree.nodes["Background"].inputs[0].default_value = (1, 1, 1, 1)
sun = bpy.data.lights.new("s", "SUN"); sun.energy, sun.angle = 2.4, .1; o = bpy.data.objects.new("s", sun); o.rotation_euler = (1.05, 0, -.95); bpy.context.collection.objects.link(o)
bpy.context.scene.render.film_transparent = True
lit = render(work, "lit", samples)
nn, ll = clay.node_tree.nodes, clay.node_tree.links
e = nn.new("ShaderNodeEmission"); g = nn.new("ShaderNodeNewGeometry"); s = nn.new("ShaderNodeSeparateXYZ"); a = nn.new("ShaderNodeMath"); a.operation = "ABSOLUTE"; info = nn.new("ShaderNodeObjectInfo"); cam = nn.new("ShaderNodeCameraData"); far = nn.new("ShaderNodeMath"); far.operation = "DIVIDE"; far.inputs[1].default_value = 170
c = nn.new("ShaderNodeCombineColor"); ll.new(g.outputs["True Normal"], s.inputs[0]); ll.new(s.outputs[2], a.inputs[0]); ll.new(a.outputs[0], c.inputs[0]); ll.new(cam.outputs["View Z Depth"], far.inputs[0]); ll.new(far.outputs[0], c.inputs[1]); ll.new(info.outputs["Object Index"], c.inputs[2]); ll.new(c.outputs[0], e.inputs[0]); ll.new(e.outputs[0], nn["Material Output"].inputs[0])
floor.pass_index = 1; bpy.context.scene.cycles.use_denoising = False
d = render(work, "data", 48)
al = d[..., 3:4]; q = d[..., :3] / np.maximum(al, 1e-3)
shade = np.clip(lit[..., :3].mean(-1) / np.maximum(lit[..., 3], 1e-3) / 1.5, 0, 1); up = np.clip(q[..., 0], 0, 1); tree = q[..., 2] < .5
snow = np.where(tree, .45 * up, .55 + .45 * up); depth = q[..., 1] * .85 * al[..., 0] + (1 - al[..., 0])
keep(to / "fireside-view.jpg", np.stack([np.where(al[..., 0] > .02, shade, 0), np.where(al[..., 0] > .02, snow, .5), depth], -1), 92)
