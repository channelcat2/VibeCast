# Spruces for Northern lights, grown from numbers and lit ahead of time. See README.md.
#   blender -b -P firs.py -- <work> [number of the tree ...]
# Red is what a tree gives back of light from the upper left, green from the upper right, and blue from the whole sky.
import bpy, numpy as np, os, sys
args = sys.argv[sys.argv.index('--') + 1:]
work = args[0]; os.makedirs(work, exist_ok=True)

# How wide it is, how full, where the lowest boughs are, how far they hang, how much snow, how crooked, and how it tapers.
TREES = [
    dict(wide=.150, full=1.00, foot=.05, hang=.55, snow=.55, bent=.006, taper=.85),
    dict(wide=.115, full=.90, foot=.09, hang=.75, snow=.70, bent=.010, taper=.62),
    dict(wide=.185, full=1.05, foot=.03, hang=.40, snow=.45, bent=.004, taper=.95),
    dict(wide=.100, full=.62, foot=.17, hang=.85, snow=.50, bent=.016, taper=.50),
    dict(wide=.165, full=.85, foot=.07, hang=.60, snow=.75, bent=.009, taper=.78),
    dict(wide=.130, full=.75, foot=.12, hang=.70, snow=.35, bent=.013, taper=.70),
    dict(wide=.215, full=1.10, foot=.02, hang=.25, snow=.60, bent=.003, taper=1.0),
    dict(wide=.140, full=.95, foot=.06, hang=.65, snow=.80, bent=.008, taper=.75),
]

def mesh(name, v, f, mat, smooth=False):
    m = bpy.data.meshes.new(name); n = f.shape[1]
    m.vertices.add(len(v)); m.vertices.foreach_set('co', v.astype(np.float32).ravel())
    m.loops.add(f.size); m.loops.foreach_set('vertex_index', f.astype(np.int32).ravel())
    m.polygons.add(len(f)); m.polygons.foreach_set('loop_start', np.arange(0, f.size, n, dtype=np.int32))
    m.update(calc_edges=True); m.materials.append(mat)
    if smooth: m.polygons.foreach_set('use_smooth', np.ones(len(f), bool))
    o = bpy.data.objects.new(name, m); bpy.context.scene.collection.objects.link(o)

def material(name, white, through=0):
    m = bpy.data.materials.new(name); m.use_nodes = True; t = m.node_tree; t.nodes.clear()
    out = t.nodes.new('ShaderNodeOutputMaterial'); d = t.nodes.new('ShaderNodeBsdfDiffuse'); d.inputs[0].default_value = (white,) * 3 + (1,)
    last = d
    if through:
        l = t.nodes.new('ShaderNodeBsdfTranslucent'); l.inputs[0].default_value = (white,) * 3 + (1,)
        last = t.nodes.new('ShaderNodeMixShader'); last.inputs[0].default_value = through
        t.links.new(d.outputs[0], last.inputs[1]); t.links.new(l.outputs[0], last.inputs[2])
    t.links.new(last.outputs[0], out.inputs[0]); return m

def tubes(a, b, ra, rb, sides=5):
    """Thin rods from each a to each b."""
    d = b - a; d /= np.linalg.norm(d, axis=1, keepdims=True) + 1e-9
    u = np.cross(d, np.where(np.abs(d[:, 2:3]) > .9, [[1., 0, 0]], [[0, 0, 1.]])); u /= np.linalg.norm(u, axis=1, keepdims=True); w = np.cross(d, u)
    k = np.arange(sides) * 2 * np.pi / sides; ring = u[:, None] * np.cos(k)[None, :, None] + w[:, None] * np.sin(k)[None, :, None]
    v = np.concatenate([a[:, None] + ring * np.reshape(ra, (-1, 1, 1)), b[:, None] + ring * np.reshape(rb, (-1, 1, 1))], 1)
    i = np.arange(sides); j = (i + 1) % sides
    return v.reshape(-1, 3), (np.arange(len(a))[:, None, None] * 2 * sides + np.stack([i, j, j + sides, i + sides], 1)[None]).reshape(-1, 4)

def grow(spec, seed):
    r = np.random.default_rng(seed)
    bend = r.normal(0, spec['bent'], (2, 3))
    def stem(z): z = np.asarray(z, float); return np.stack([sum(bend[0, k] * np.sin(z * (k + 1) * 2.4) for k in range(3)), sum(bend[1, k] * np.sin(z * (k + 1) * 2.4) for k in range(3)), z], -1)
    z = np.linspace(-.02, 1, 60); p = stem(z)
    parts = [tubes(p[:-1], p[1:], .0125 * (1.01 - z[:-1]) ** .8 + .0008, .0125 * (1.01 - z[1:]) ** .8 + .0008, 8)]
    ta, tb, tr, snow = [], [], [], []   # Twigs that bear needles, and lumps of snow.
    # Weather takes some boughs on one side, and others grow longer than the rest.
    gap = [(r.uniform(.15, .8), r.uniform(0, 6.3), r.uniform(.03, .08)) for _ in range(5)]
    at = spec['foot']
    while at < .985:
        up = (at - spec['foot']) / (1 - spec['foot'])
        reach = spec['wide'] * ((1 - up) ** spec['taper']) * min(1, .62 + up * 3.2) + .006
        n = max(3, int(round((7 - 3 * up) * spec['full'] + r.uniform(-.7, .7)))); first = r.uniform(0, 6.3)
        for k in range(n):
            way = first + k * 6.283 / n + r.normal(0, .25); L = reach * np.clip(r.normal(.90, .17), .45, 1.25); h = at + r.normal(0, .006)
            for gz, gw, gs in gap:
                if abs(h - gz) < gs and np.cos(way - gw) > .55: L *= .45
            out = np.array([np.cos(way), np.sin(way), 0]); side = np.array([-out[1], out[0], 0])
            # Young boughs near the top point up. Old ones hang, and turn up again at their ends.
            rise = .75 * up ** 2.2 - spec['hang'] * (1 - up) ** .7 + r.normal(0, .09)
            m = max(5, int(L / .006)); s = np.linspace(0, 1, m)
            line = stem([min(h, .999)])[0] + out * (L * s)[:, None] + side * (L * .12 * r.normal() * s ** 2)[:, None]
            line[:, 2] += L * (rise * s + (.34 * (1 - up)) * s ** 2.6)
            parts.append(tubes(line[:-1], line[1:], .0017 * (1.1 - s[:-1]) + .0003, .0017 * (1.1 - s[1:]) + .0003, 4))
            ta.append(line[:-1]); tb.append(line[1:])
            # Twigs to both sides, the longest a third of the way out, hanging like a curtain on old boughs.
            for q in (-1, 1):
                i = np.arange(1, m); f = s[i]; long = L * .44 * np.sin(np.pi * np.clip(f * .84 + .16, 0, 1)) ** .8 * r.uniform(.6, 1.2, len(i)) + .004
                d = out * .62 + side * q * r.uniform(.45, 1, len(i))[:, None]; d[:, 2] += r.normal(-.40 * (1 - up) * spec['hang'] - .05, .16, len(i))
                a = line[i]; mid = a + d * (long * .5)[:, None]; e = a + d * long[:, None]; e[:, 2] -= long * .22 * (1 - up)
                ta += [a, mid]; tb += [mid, e]
            # Snow lies in the middle of a bough, in lumps with bare places between them.
            if r.random() < spec['snow'] + .1:
                keep = np.sin(s * r.uniform(5, 13) + r.uniform(0, 6)) + r.normal(0, .3, m) > .35 - spec['snow']
                for i in np.nonzero(keep & (s > .22))[0]:
                    wide = L * .19 * np.sin(np.pi * min(1, s[i] * .80 + .18)) * r.uniform(.5, 1.1) + .0016
                    snow.append((*(line[i] + side * r.normal(0, wide * .5) + [0, 0, wide * .20 + .0012]), wide, wide * r.uniform(.30, .50)))
        at += (.0205 - .008 * up) * r.uniform(.7, 1.35) / spec['full'] ** .5
    # Needles, a little larger than true ones, all around each twig and leaning to its end.
    a, b = np.concatenate(ta), np.concatenate(tb); d = b - a; long = np.linalg.norm(d, axis=1); many = np.maximum(3, (long / .00075).astype(int))
    i = np.repeat(np.arange(len(a)), many); f = r.random(len(i))[:, None]; d = d[i] / (long[i][:, None] + 1e-9)
    o = r.normal(size=(len(i), 3)); o -= d * (o * d).sum(1, keepdims=True); o /= np.linalg.norm(o, axis=1, keepdims=True)
    at = a[i] + (b - a)[i] * f; tip = at + (d * .75 + o * .8) * r.uniform(.0035, .0072, (len(i), 1)); w = np.cross(d, o) * .00055
    v = np.stack([at - w, at + w, tip], 1).reshape(-1, 3)
    mesh('needles', v, np.arange(len(v)).reshape(-1, 3), material('needles', .20, .25))
    V, F, n = [], [], 0
    for v, f in parts: V.append(v); F.append(f + n); n += len(v)
    mesh('wood', np.concatenate(V), np.concatenate(F), material('wood', .10))
    if snow:
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2); o = bpy.context.object
        ball = np.array([x.co for x in o.data.vertices]); tri = np.array([p.vertices for p in o.data.polygons]); bpy.data.objects.remove(o)
        S = np.array(snow); lump = 1 + .22 * r.normal(size=(len(S), len(ball), 1))
        v = S[:, None, :3] + ball[None] * lump * np.stack([S[:, 3], S[:, 3], S[:, 4]], 1)[:, None]
        mesh('snow', v.reshape(-1, 3), (tri[None] + np.arange(len(S))[:, None, None] * len(ball)).reshape(-1, 3), material('snow', .80), True)
    return len(i), len(snow)

def light(x, y, z, colour, strength, size):
    l = bpy.data.lights.new('l', 'SUN'); l.color = colour; l.energy = strength; l.angle = size
    o = bpy.data.objects.new('l', l); bpy.context.scene.collection.objects.link(o)
    from mathutils import Vector
    o.rotation_euler = Vector((x, y, z)).to_track_quat('Z', 'Y').to_euler()

for k in [int(x) for x in args[1:]] or range(len(TREES)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene; print('tree', k, *grow(TREES[k], 40 + k))
    # The camera looks along y. The lights stand high, one on each side and a little behind, as the curtains do.
    light(-1.0, .15, .95, (1, 0, 0), 3.0, .9); light(1.0, .15, .95, (0, 1, 0), 3.0, .9)
    w = bpy.data.worlds.new('w'); s.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (0, 0, 1, 1)
    c = bpy.data.cameras.new('c'); c.type = 'ORTHO'; c.ortho_scale = 1.0667; o = bpy.data.objects.new('c', c); s.collection.objects.link(o)
    o.location = (0, -3, .5133); o.rotation_euler = (np.pi / 2, 0, 0); s.camera = o
    s.render.engine = 'CYCLES'; s.cycles.samples = 48; s.cycles.use_denoising = False; s.cycles.max_bounces = 3
    s.render.threads_mode = 'FIXED'; s.render.threads = 6 # Several run beside each other, and somebody uses the PC.
    s.render.film_transparent = True; s.render.resolution_x = 640; s.render.resolution_y = 1280; s.view_settings.view_transform = 'Standard'
    s.render.image_settings.file_format = 'PNG'; s.render.image_settings.color_mode = 'RGBA'; s.render.image_settings.color_depth = '8'
    s.render.filepath = os.path.join(work, f'fir{k}.png'); bpy.ops.render.render(write_still=True)
