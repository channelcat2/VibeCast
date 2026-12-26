"""What the rooms of the home themes have in common: shapes from numbers, materials, and light that is rendered one group at a time. Blender's Python, see README.md."""
import math
import time
from pathlib import Path

import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

began = time.time()
GROUPS = {}  # name: [(what sets it, how bright)]


def say(*a):
    print(f"[{time.time() - began:6.1f}]", *a, flush=True)


def begin():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene
    s.render.engine = "CYCLES"
    c = s.cycles
    c.device, c.use_denoising, c.denoiser = "CPU", True, "OPENIMAGEDENOISE"
    c.max_bounces, c.diffuse_bounces, c.glossy_bounces, c.transmission_bounces, c.transparent_max_bounces = 7, 4, 4, 4, 12
    c.sample_clamp_indirect, c.blur_glossy = 6, 0.6
    c.caustics_reflective = c.caustics_refractive = False
    s.world = bpy.data.worlds.new("w")
    s.world.use_nodes = True
    s.world.node_tree.nodes["Background"].inputs[1].default_value = 0
    s.render.image_settings.file_format = "OPEN_EXR"
    s.render.image_settings.color_depth = "32"
    return s


# ---- Materials ----

def light(c):
    c = np.asarray([(c >> 16 & 255), (c >> 8 & 255), c & 255]) / 255 if isinstance(c, int) else np.asarray(c, float)
    return tuple(np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4))


def image(path, plain=False):
    i = bpy.data.images.load(str(path), check_existing=True)
    if plain:
        i.colorspace_settings.name = "Non-Color"
    return i


def mat(name, colour=0x808080, rough=0.5, metal=0.0, coat=0.0, glow=None, bright=0.0, group=None, picture=None, bump=0.0, grain=60.0, sheen=0.0, wear=0.0, through=0.0, tile=None, stretch=(1, 1, 1), veins=None, ior=1.45, alpha=False, relief=None):
    """veins: a second colour that a stretched noise mixes in, as in wood. glow is a colour or a picture, in a group of lights."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    n, l = m.node_tree.nodes, m.node_tree.links
    b = n["Principled BSDF"]
    base = b.inputs["Base Color"]
    base.default_value = (*light(colour), 1)
    b.inputs["Roughness"].default_value, b.inputs["Metallic"].default_value, b.inputs["IOR"].default_value = rough, metal, ior
    b.inputs["Coat Weight"].default_value, b.inputs["Coat Roughness"].default_value = coat, 0.12
    b.inputs["Sheen Weight"].default_value, b.inputs["Transmission Weight"].default_value = sheen, through
    where = n.new("ShaderNodeTexCoord")
    spot = n.new("ShaderNodeMapping")
    spot.inputs["Scale"].default_value = stretch
    l.new(where.outputs["Object"], spot.inputs[0])
    out = None
    if picture:
        t = n.new("ShaderNodeTexImage")
        t.image = image(picture)
        if tile:
            k = n.new("ShaderNodeMapping")
            k.inputs["Scale"].default_value = (*tile, 1)
            l.new(where.outputs["UV"], k.inputs[0])
            l.new(k.outputs[0], t.inputs[0])
        out = t.outputs[0]
        if alpha:
            l.new(t.outputs[1], b.inputs["Alpha"])
    if veins is not None or wear:
        z = n.new("ShaderNodeTexNoise")
        z.inputs["Scale"].default_value, z.inputs["Detail"].default_value, z.inputs["Distortion"].default_value = (grain if veins is not None else 3), 8, (0.6 if veins is not None else 0)
        l.new(spot.outputs[0], z.inputs["Vector"])
        r = n.new("ShaderNodeMapRange")
        r.inputs[1].default_value, r.inputs[2].default_value = 0.30, 0.72
        l.new(z.outputs[0], r.inputs[0])
        k = n.new("ShaderNodeMix")
        k.data_type = "RGBA"
        l.new(r.outputs[0], k.inputs[0])
        k.inputs[6].default_value = (*light(colour), 1)
        if veins is not None:
            k.inputs[7].default_value = (*light(veins), 1)
        else:
            k.inputs[0].default_value = 1
            r.inputs[3].default_value, r.inputs[4].default_value = 1 - wear, 1
            k.blend_type, k.inputs[7].default_value = "MULTIPLY", (0, 0, 0, 1)
            l.remove(k.inputs[0].links[0])
            if out:
                l.new(out, k.inputs[6])
            v = n.new("ShaderNodeCombineColor")
            for i in range(3):
                l.new(r.outputs[0], v.inputs[i])
            l.new(v.outputs[0], k.inputs[7])
        out = k.outputs[2]
    if out:
        l.new(out, base)
    if bump:
        z = n.new("ShaderNodeTexNoise")
        z.inputs["Scale"].default_value, z.inputs["Detail"].default_value = grain, 5
        l.new(spot.outputs[0], z.inputs["Vector"])
        k = n.new("ShaderNodeBump")
        k.inputs["Strength"].default_value, k.inputs["Distance"].default_value = bump, 0.004
        l.new(z.outputs[0], k.inputs["Height"])
        l.new(k.outputs[0], b.inputs["Normal"])
        if relief:
            t = n.new("ShaderNodeTexImage")
            t.image = image(relief, True)
            q = n.new("ShaderNodeBump")
            q.inputs["Strength"].default_value, q.inputs["Distance"].default_value = 1, 0.02
            l.new(t.outputs[0], q.inputs["Height"])
            l.new(k.outputs[0], q.inputs["Normal"])
            l.new(q.outputs[0], b.inputs["Normal"])
    if glow is not None:
        e = b.inputs["Emission Color"]
        if isinstance(glow, (str, Path)):
            t = n.new("ShaderNodeTexImage")
            t.image = image(glow)
            l.new(t.outputs[0], e)
        else:
            e.default_value = (*light(glow), 1)
        GROUPS.setdefault(group, []).append((b.inputs["Emission Strength"], bright))
    return m


def lamp(group, kind, at, colour, watts, size=0.1, to=None, spread=None, high=None):
    d = bpy.data.lights.new("l", kind)
    d.color, d.energy = light(colour), watts
    if kind == "AREA":
        d.size = size
        if high:
            d.shape, d.size_y = "RECTANGLE", high
        if spread:
            d.spread = spread
    else:
        d.shadow_soft_size = size
    if kind == "SPOT":
        d.spot_size, d.spot_blend = spread or 1.2, 0.8
    o = bpy.data.objects.new("l", d)
    o.location = at
    if to is not None:
        o.rotation_euler = (Vector(to) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
    o.visible_camera = False
    bpy.context.collection.objects.link(o)
    GROUPS.setdefault(group, []).append((d, watts))
    return o


# ---- Shapes ----

def put(verts, faces, m, uv=None, smooth=False, at=None, bevel=0.0, name="o", cut=3):
    me = bpy.data.meshes.new(name)
    v = [tuple(map(float, x)) for x in verts]
    me.from_pydata(v, [], [tuple(int(i) for i in f) for f in faces])
    if uv is not None:
        layer = me.uv_layers.new()
        layer.data.foreach_set("uv", np.asarray(uv, np.float32).ravel())
    if smooth:
        me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), bool))
    me.materials.append(m)
    me.validate()
    o = bpy.data.objects.new(name, me)
    if at is not None:
        o.matrix_world = at
    bpy.context.collection.objects.link(o)
    if bevel:
        b = o.modifiers.new("b", "BEVEL")
        b.width, b.segments, b.limit_method = bevel, cut, "ANGLE"
        b.harden_normals = False
        me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), bool))
        w = o.modifiers.new("w", "WEIGHTED_NORMAL")
        w.keep_sharp = True
    return o


def box(lo, hi, m, at=None, bevel=0.0):
    (a, b, c), (x, y, z) = lo, hi
    v = [(a, b, c), (x, b, c), (x, y, c), (a, y, c), (a, b, z), (x, b, z), (x, y, z), (a, y, z)]
    f = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    return put(v, f, m, at=at, bevel=bevel)


def quad(p, m, at=None, flip=False):
    """Four corners from the lower left around. The picture stands upright on it."""
    return put(p, [(0, 1, 2, 3)], m, uv=[(1, 0), (0, 0), (0, 1), (1, 1)] if flip else [(0, 0), (1, 0), (1, 1), (0, 1)], at=at)


def slab(outline, x0, x1, m, at=None, bevel=0.0, uv=True):
    """An outline of (depth, height), drawn out along x."""
    n = len(outline)
    v = [(x0, d, z) for d, z in outline] + [(x1, d, z) for d, z in outline]
    f = [tuple(range(n)), tuple(range(2 * n - 1, n - 1, -1))] + [(i, i + n, (i + 1) % n + n, (i + 1) % n) for i in range(n)]
    lo, hi = np.min(outline, 0), np.max(outline, 0)
    t = [((d - lo[0]) / (hi[0] - lo[0]), (z - lo[1]) / (hi[1] - lo[1])) for d, z in outline]
    w = [t[i] for i in range(n)] + [(1 - t[i][0], t[i][1]) for i in range(n - 1, -1, -1)] + [(0, 0)] * (4 * n)
    return put(v, f, m, uv=w if uv else None, at=at, bevel=bevel)


def tube(points, r, m, at=None, closed=False, flat=None):
    c = bpy.data.curves.new("t", "CURVE")
    c.dimensions, c.bevel_depth, c.bevel_resolution, c.use_fill_caps = "3D", r, 4, True
    s = c.splines.new("POLY")
    s.points.add(len(points) - 1)
    for p, q in zip(s.points, points):
        p.co = (*q, 1)
    s.use_cyclic_u = closed
    s.use_smooth = True
    c.materials.append(m)
    o = bpy.data.objects.new("t", c)
    if at is not None:
        o.matrix_world = at
    bpy.context.collection.objects.link(o)
    return o


def lathe(profile, m, at=None, n=48, smooth=True):
    """(radius, height) from below, turned around z."""
    k = len(profile)
    a = np.linspace(0, 2 * math.pi, n, endpoint=False)
    v = [(r * math.cos(x), r * math.sin(x), z) for r, z in profile for x in a]
    f = [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(k - 1) for i in range(n)]
    f += [tuple(range(n - 1, -1, -1)), tuple((k - 1) * n + i for i in range(n))]
    o = put(v, f, m, at=at, smooth=smooth)
    e = o.modifiers.new("e", "EDGE_SPLIT")
    e.split_angle = 0.7
    return o


def ball(at, r, m, squash=(1, 1, 1), turned=(0, 0, 0), n=3):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=n, radius=1)
    o = bpy.context.object
    o.data.polygons.foreach_set("use_smooth", np.ones(len(o.data.polygons), bool))
    o.data.materials.append(m)
    o.matrix_world = Matrix.LocRotScale(Vector(at), Euler(turned), Vector([r * s for s in squash]))
    return o


def words(text, font, size, m, at, deep=0.0, bevel=0.0, centre=True, line=None):
    c = bpy.data.curves.new("w", "FONT")
    c.body, c.font, c.size, c.extrude, c.bevel_depth = text, bpy.data.fonts.load(font, check_existing=True), size, deep, bevel
    if centre:
        c.align_x = "CENTER"
    if line:
        c.fill_mode = "NONE"
        c.bevel_depth = line
        c.bevel_resolution = 4
    c.materials.append(m)
    o = bpy.data.objects.new("w", c)
    o.matrix_world = at
    bpy.context.collection.objects.link(o)
    return o


def place(x, y, z=0.0, turned=0.0, tip=0.0, lean=0.0):
    return Matrix.Translation((x, y, z)) @ Euler((tip, lean, turned)).to_matrix().to_4x4()


# ---- Pictures ----

def camera(at, to, view, size):
    """view is how high the picture is at a distance of one."""
    c = bpy.data.cameras.new("c")
    c.sensor_fit, c.angle_y, c.clip_start = "VERTICAL", 2 * math.atan(view / 2), 0.02
    o = bpy.data.objects.new("c", c)
    o.location = at
    o.rotation_euler = (Vector(to) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(o)
    s = bpy.context.scene
    s.camera = o
    s.render.resolution_x, s.render.resolution_y, s.render.resolution_percentage = *size, 100
    bpy.context.view_layer.update()
    return o


def read(path, want="Combined"):
    import OpenEXR
    with OpenEXR.File(str(path)) as f:
        for p in f.parts:
            for k, ch in p.channels.items():
                if k in ("RGBA", "RGB") or k.endswith(want + ".RGBA") or k.endswith(want):
                    return np.asarray(ch.pixels, np.float32)
        one = f.channels()
        keys = [k for k in one if want in k] or list(one)
        return np.stack([one[k].pixels for k in sorted(keys, key=lambda k: "RGBAXYZV".find(k[-1]))], -1)


def on(group):
    """Only this group of lights shines."""
    for g, all_ in GROUPS.items():
        for what, much in all_:
            if hasattr(what, "energy"):
                what.energy = much if g == group else 0
            else:
                what.default_value = much if g == group else 0


def render(work, name, samples):
    s = bpy.context.scene
    s.cycles.samples = samples
    s.cycles.adaptive_threshold = 0.02
    s.render.filepath = str(Path(work) / f"{name}.exr")
    bpy.ops.render.render(write_still=True)
    a = read(s.render.filepath)
    say(name, a.shape, "mean", round(float(a[..., :3].mean()), 4))
    np.save(Path(work) / f"{name}.npy", a.astype(np.float32))
    return a


def seen(point):
    """Where a point of the room is in the picture, from 0 to 1 with 0 at the upper left, and how far away."""
    from bpy_extras.object_utils import world_to_camera_view
    v = world_to_camera_view(bpy.context.scene, bpy.context.scene.camera, Vector(point))
    return v.x, 1 - v.y, v.z


def distances(work, size):
    """How far away everything is, by looking along rays. Half as large is enough."""
    s = bpy.context.scene
    d = bpy.context.evaluated_depsgraph_get()
    c = s.camera
    w, h = size
    o = c.matrix_world.translation
    r = c.matrix_world.to_3x3()
    f = [r @ v for v in c.data.view_frame(scene=s)]
    out = np.full((h, w), 1e3, np.float32)
    lo, hi = f[2], f[0]
    for y in range(h):
        for x in range(w):
            u, v = (x + 0.5) / w, 1 - (y + 0.5) / h
            p = f[2] + (f[1] - f[2]) * u + (f[3] - f[2]) * v
            hit, at, *_ = s.ray_cast(d, o, p.normalized())
            if hit:
                out[y, x] = (at - o).length
    return out


def packed(x):
    """Light as log2(1 + 64 x) / log2(1 + 64 * 8), which the shaders undo."""
    return np.log2(1 + 64 * np.clip(x, 0, 8)) / np.log2(1 + 64 * 8)


def keep(path, x, quality=90):
    from PIL import Image
    n = np.random.default_rng(1).random(x.shape[:2])[..., None] - 0.5
    a = (np.clip(x, 0, 1) * 255 + 0.5 + n * 0.8).clip(0, 255).astype(np.uint8)
    a = a[..., 0] if a.shape[-1] == 1 else a
    Image.fromarray(a).save(path, **({} if str(path).endswith("png") else dict(quality=quality, subsampling=0, optimize=True)))
    say(Path(path).name, Path(path).stat().st_size // 1024, "KB")
