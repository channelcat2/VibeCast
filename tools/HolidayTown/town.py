"""Builds the town of the theme Holiday town and renders its light, one part at a time:
blender -b --factory-startup -P town.py -- <holiday> <work folder> [size=3440x1440] [samples=256] [only=sky,warm,bulbs]
See README.md beside this. Everything in it is made here, from numbers. y goes away from the camera, x to the right, in metres.
"""
import json
import math
import sys
import time
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).parent))
from shapes import ICO, Soup, fbm, noise, placed, smooth  # noqa: E402

args = sys.argv[sys.argv.index("--") + 1:]
day, work = args[0], Path(args[1])
more = dict(a.split("=") for a in args[2:])
W, H = map(int, more.get("size", "3440x1440").split("x"))
samples = int(more.get("samples", 256))
only = more.get("only", "sky,warm,bulbs").split(",")
rng = np.random.default_rng(12)
began = time.time()

SNOW = day in ("christmas", "newyear", "winter")
# What grows, and what is put up. leaf: of the great tree, wood: how many of the trees in the woods lose their leaves in winter and what those look like.
LOOK = {"spring": dict(leaf="blossom", wood=(0.45, "leafy", "leafy", "blossom"), flowers=1.0, put=("bunting", "boxes")),
        "summer": dict(leaf="leafy", wood=(0.55, "leafy", "leafy", "leafy"), flowers=0.7, put=("boxes", "strings", "treelights")),
        "autumn": dict(leaf="golden", wood=(0.62, "golden", "russet", "golden"), litter=1.0, put=("pumpkins", "strings", "hay")),
        "lunarnewyear": dict(leaf="blossom", wood=(0.30, "leafy", "leafy", "leafy"), put=("lanterns", "strings", "houselights", "treelights")),
        "valentines": dict(leaf="rosy", wood=(0.35, "leafy", "leafy", "rosy"), flowers=0.5, put=("hearts", "strings", "houselights", "treelights", "boxes")),
        "stpatricks": dict(leaf="leafy", wood=(0.50, "leafy", "leafy", "leafy"), flowers=0.35, put=("bunting", "gold", "boxes")),
        "easter": dict(leaf="blossom", wood=(0.45, "leafy", "leafy", "blossom"), flowers=0.9, put=("bunting", "eggs", "boxes")),
        "independence": dict(leaf="leafy", wood=(0.55, "leafy", "leafy", "leafy"), put=("bunting", "strings", "houselights", "treelights")),
        "halloween": dict(leaf=None, wood=(0.45, "russet", None, "golden"), litter=0.6, put=("lanternfaces", "strings", "houselights")),
        "thanksgiving": dict(leaf="russet", wood=(0.62, "russet", "golden", "russet"), litter=1.0, put=("pumpkins", "hay", "strings", "treelights"))}.get(day, dict(put=("strings", "houselights")))
MANY = day in ("christmas", "halloween", "valentines")  # Bulbs in several colours.


def has(what):
    return what in LOOK["put"]


EYE = (0.0, 0.0, 12.0)
DOWN = math.radians(5.0)
WIDE = math.radians(45.0)  # Of a picture of 16 to 9. Wider ones show more to both sides.
TREE = (13.6, 62.0)
POND = (13.0, 50.5, 12.5, 4.6)


def say(*a):
    print(f"[{time.time() - began:6.1f}]", *a, flush=True)


# ---- Where the ground is ----

def ground(x, y):
    x, y = np.asarray(x, float), np.asarray(y, float)
    d = np.maximum(y - 78, 0)
    z = 0.085 * d * smooth(0, 30, d) + 0.00035 * np.maximum(y - 150, 0) ** 1.45
    side = np.maximum(np.abs(x + 2) - 30 - 0.18 * np.maximum(y - 60, 0), 0)
    z = z + 0.045 * side ** 1.22
    far = smooth(170, 420, y)
    z = z + far * (26 * fbm(x / 150 + 3, y / 170, 4) - 16) + far * 0.095 * np.abs(x - 10) - 0.052 * np.maximum(y - 185, 0)
    calm = smooth(95, 60, y) * smooth(34, 20, np.abs(x))
    z = z + (0.9 * fbm(x / 17, y / 17 + 9, 4) - 0.42) * (1 - 0.72 * calm)
    if SNOW:
        z = z + 0.10 * fbm(x / 2.3 + 5, y / 2.3, 3) * (1 - 0.5 * calm)
    # Where people walk it is lower: up the street to the church, and around the square.
    z = z - 0.22 * trodden(x, y)
    px, py, rx, ry = POND
    e = np.hypot((x - px) / rx, (y - py) / ry) * (1 + 0.16 * (noise(x / 4 + 1, y / 4) - 0.5))
    z = np.where(e < 1.45, z * smooth(1.0, 1.45, e) - 0.75 * smooth(1.16, 0.86, e), z)
    return z


def street(y):
    return -1.5 + 3.4 * np.sin((np.asarray(y, float) - 60) / 15.0)


def trodden(x, y):
    a = smooth(2.9, 1.5, np.abs(x - street(y))) * smooth(36, 44, y) * smooth(104, 94, y)
    r = np.hypot(x - TREE[0], (y - TREE[1]) * 1.15)
    b = smooth(1.5, 0.4, np.abs(r - 8.0))
    c = smooth(1.6, 0.7, np.abs(y - 62 - 0.1 * x)) * smooth(-2, 0, x) * smooth(9, 6, x)
    return np.clip(np.maximum(np.maximum(a, b), c), 0, 1)


# ---- What things are made of ----

mats, lamps = {}, []


def tree_of(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    mats[name] = m
    t = m.node_tree
    t.nodes.clear()
    out = t.nodes.new("ShaderNodeOutputMaterial")
    return m, t, out


def node(t, kind, **inputs):
    n = t.nodes.new("ShaderNode" + kind)
    for k, v in inputs.items():
        if k in ("operation", "data_type", "blend_type", "noise_dimensions", "wave_type", "bands_direction", "feature", "distance"):
            setattr(n, k, v)
            continue
        s = n.inputs[int(k[1:])] if k[0] == "_" and k[1:].isdigit() else n.inputs[k.replace("_", " ")]
        if isinstance(v, bpy.types.NodeSocket):
            t.links.new(v, s)
        else:
            s.default_value = v
    return n


def math_(t, op, a, b=0.0, c=0.0):
    return node(t, "Math", operation=op, _0=a, _1=b, _2=c).outputs[0]


def ramp(t, x, a, b):
    n = node(t, "MapRange", Value=x, From_Min=a, From_Max=b)
    n.interpolation_type = "SMOOTHSTEP"
    return n.outputs[0]


def mixed(t, k, a, b):
    n = t.nodes.new("ShaderNodeMix")
    n.data_type = "RGBA"
    for i, v in ((0, k), (6, a), (7, b)):
        if isinstance(v, bpy.types.NodeSocket):
            t.links.new(v, n.inputs[i])
        else:
            n.inputs[i].default_value = v if i == 0 else (*v, 1)
    return n.outputs[2]


def where(t):
    return t.nodes.new("ShaderNodeNewGeometry")


def grain(t, at, scale, detail=4.0, rough=0.55):
    return node(t, "TexNoise", Vector=at, Scale=scale, Detail=detail, Roughness=rough).outputs[0]


def bumped(t, height, by, strength=1.0):
    return node(t, "Bump", Height=height, Distance=by, Strength=strength).outputs[0]


def told(t, out, name, value):
    """Something else about this surface that the moving parts want to know: what is snow, water, or sways in the wind."""
    a = t.nodes.new("ShaderNodeOutputAOV")
    a.aov_name = name
    if isinstance(value, bpy.types.NodeSocket):
        t.links.new(value, a.inputs["Value"])
    else:
        a.inputs["Value"].default_value = value


def snow_shader(t, at):
    big, fine = grain(t, at, 0.9, 6), grain(t, at, 26, 3)
    height = math_(t, "ADD", math_(t, "MULTIPLY", big, 0.16), math_(t, "MULTIPLY", fine, 0.012))
    return node(t, "BsdfPrincipled", Base_Color=mixed(t, big, (0.80, 0.85, 0.93), (0.90, 0.92, 0.96)), Roughness=0.62, Specular_IOR_Level=0.35, Sheen_Weight=0.25, Sheen_Roughness=0.5, Normal=bumped(t, height, 1.0, 0.7)).outputs[0]


def surface(name, a, b, scale=3.0, rough=0.7, bump=0.01, stretch=(1, 1, 1), snowy=0.0, metal=0.0, sway=0.0, coat=0.0, lines=0.0):
    """A colour that goes from a to b by chance. snowy: how flat a place has to be for snow to stay on it."""
    m, t, out = tree_of(name)
    g = where(t)
    at = node(t, "Mapping", Vector=g.outputs["Position"], Scale=stretch).outputs[0]
    n = grain(t, at, scale, 6)
    spots = grain(t, at, scale * 7, 3)
    k = math_(t, "ADD", math_(t, "MULTIPLY", ramp(t, n, 0.3, 0.7), 0.75), math_(t, "MULTIPLY", spots, 0.25))
    height = math_(t, "ADD", n, math_(t, "MULTIPLY", spots, 0.5))
    if lines:
        wave = node(t, "TexWave", Vector=g.outputs["Position"], Scale=lines, Distortion=0.4, Detail=1, bands_direction="Z")
        k = math_(t, "MULTIPLY", k, ramp(t, wave.outputs[1], 0.02, 0.3))
        height = math_(t, "ADD", height, ramp(t, wave.outputs[1], 0.0, 0.35))
    s = node(t, "BsdfPrincipled", Base_Color=mixed(t, k, a, b), Roughness=rough, Metallic=metal, Coat_Weight=coat, Normal=bumped(t, height, bump)).outputs[0]
    if snowy and SNOW:
        flat = node(t, "SeparateXYZ", Vector=g.outputs["Normal"]).outputs[2]
        flat = math_(t, "ADD", flat, math_(t, "MULTIPLY", math_(t, "SUBTRACT", grain(t, g.outputs["Position"], 2.2, 5), 0.5), 0.55))
        s = node(t, "MixShader", _0=ramp(t, flat, snowy - 0.12, snowy + 0.12), _1=s, _2=snow_shader(t, g.outputs["Position"])).outputs[0]
    t.links.new(s, out.inputs[0])
    if sway:
        told(t, out, "sway", sway)
    return m


def lamp(name, colour, strength, group, pattern=False):
    """Something that shines. group: warm, or 0 to 3 for the bulbs, which twinkle in four groups."""
    m, t, out = tree_of(name)
    if pattern:
        g = where(t)
        p = g.outputs["Position"]
        # A room behind it: brighter below where the lamp stands, with curtains and somebody's furniture.
        soft = grain(t, p, 1.1, 3)
        folds = node(t, "TexWave", Vector=p, Scale=2.6, Distortion=1.2, Detail=1, bands_direction="X").outputs[1]
        k = math_(t, "MULTIPLY", ramp(t, soft, 0.25, 0.75), math_(t, "ADD", 0.72, math_(t, "MULTIPLY", folds, 0.28)))
        k = math_(t, "ADD", 0.25, k)
        e = node(t, "Emission", Color=mixed(t, k, tuple(c * f for c, f in zip(colour, (0.9, 0.62, 0.42))), colour), Strength=1.0)
        power = math_(t, "MULTIPLY", k, 1.0).node
        t.links.new(power.outputs[0], e.inputs["Strength"])
        dial = power.inputs[1]
        glass = node(t, "BsdfGlossy", Roughness=0.03)
        s = node(t, "MixShader", _0=node(t, "Fresnel", IOR=1.45).outputs[0], _1=e.outputs[0], _2=glass.outputs[0]).outputs[0]
    else:
        e = node(t, "Emission", Color=(*colour, 1), Strength=1.0)
        dial, s = e.inputs["Strength"], e.outputs[0]
    t.links.new(s, out.inputs[0])
    lamps.append((dial, strength, group, e, colour))
    return m


PLANTS = {"leafy": ((0.045, 0.120, 0.018), (0.150, 0.260, 0.040)), "blossom": ((0.62, 0.26, 0.34), (0.90, 0.66, 0.70)), "rosy": ((0.55, 0.09, 0.17), (0.85, 0.36, 0.44)),
          "golden": ((0.62, 0.20, 0.018), (0.86, 0.50, 0.060)), "russet": ((0.36, 0.050, 0.016), (0.74, 0.22, 0.024))}


def plant(name, a, b, sway=0.8, through=0.45, rough=0.55):
    """Leaves, blades and petals: light comes through them, and each has a colour of its own between a and b."""
    m, t, out = tree_of(name)
    g = where(t)
    k = math_(t, "ADD", math_(t, "MULTIPLY", g.outputs["Random Per Island"], 0.62), math_(t, "MULTIPLY", ramp(t, grain(t, g.outputs["Position"], 0.35, 4), 0.35, 0.65), 0.38))
    c = mixed(t, k, a, b)
    one = node(t, "BsdfPrincipled", Base_Color=c, Roughness=rough, Specular_IOR_Level=0.3).outputs[0]
    two = node(t, "BsdfTranslucent", Color=c).outputs[0]
    t.links.new(node(t, "MixShader", _0=through, _1=one, _2=two).outputs[0], out.inputs[0])
    told(t, out, "sway", sway)


def green():
    """The town without snow."""
    for name, (a, b) in PLANTS.items():
        plant(name, a, b)
    late = day in ("autumn", "halloween", "thanksgiving")
    low, high = ((0.100, 0.110, 0.022), (0.300, 0.240, 0.060)) if late else ((0.055, 0.135, 0.018), (0.190, 0.310, 0.048))
    plant("grass", low, high, 0.5, 0.35)
    for i, c in enumerate([(0.75, 0.05, 0.05), (0.85, 0.30, 0.42), (0.90, 0.62, 0.08), (0.86, 0.84, 0.80), (0.34, 0.16, 0.62)]):
        plant(f"petal{i}", tuple(q * 0.8 for q in c), c, 0.6, 0.30)

    m, t, out = tree_of("ground")
    p = where(t).outputs["Position"]
    walked = node(t, "Attribute")
    walked.attribute_name = "trodden"
    n = math_(t, "ADD", math_(t, "MULTIPLY", grain(t, p, 0.22, 5), 0.6), math_(t, "MULTIPLY", grain(t, p, 3.5, 6), 0.4))
    turf = node(t, "BsdfPrincipled", Base_Color=mixed(t, ramp(t, n, 0.36, 0.62), tuple(q * 0.75 for q in low), tuple(q * 0.75 for q in high)), Roughness=0.9, Specular_IOR_Level=0.1, Normal=bumped(t, grain(t, p, 9, 5, 0.7), 0.20)).outputs[0]
    # Cobbles, with earth between them.
    cells = node(t, "TexVoronoi", Vector=p, Scale=3.6)
    edge = node(t, "TexVoronoi", Vector=p, Scale=3.6, feature="DISTANCE_TO_EDGE").outputs[0]
    one = node(t, "SeparateXYZ", Vector=cells.outputs[1]).outputs[0]
    top = ramp(t, edge, 0.02, 0.16)
    stones = mixed(t, top, (0.045, 0.040, 0.030), (0.30, 0.27, 0.235))
    stones = mixed(t, math_(t, "MULTIPLY", one, 0.6), stones, (0.13, 0.12, 0.115))
    way = node(t, "BsdfPrincipled", Base_Color=stones, Roughness=0.62, Normal=bumped(t, math_(t, "ADD", top, math_(t, "MULTIPLY", grain(t, p, 14, 4), 0.25)), 0.07)).outputs[0]
    k = ramp(t, math_(t, "ADD", walked.outputs[2], math_(t, "MULTIPLY", math_(t, "SUBTRACT", grain(t, p, 2.6, 5), 0.5), 0.8)), 0.36, 0.58)
    t.links.new(node(t, "MixShader", _0=k, _1=turf, _2=way).outputs[0], out.inputs[0])

    m, t, out = tree_of("water")
    p = where(t).outputs["Position"]
    waves = math_(t, "ADD", grain(t, node(t, "Mapping", Vector=p, Scale=(0.7, 1.9, 1)).outputs[0], 1.5, 3), math_(t, "MULTIPLY", grain(t, p, 6, 2), 0.18))
    t.links.new(node(t, "BsdfPrincipled", Base_Color=(0.010, 0.030, 0.030, 1), Roughness=0.03, Specular_IOR_Level=0.9, IOR=1.40, Normal=bumped(t, waves, 0.045)).outputs[0], out.inputs[0])
    told(t, out, "water", 1.0)

    m, t, out = tree_of("mountain")
    g = where(t)
    p = g.outputs["Position"]
    rough = math_(t, "SUBTRACT", grain(t, p, 0.012, 9, 0.62), 0.5)
    steep = math_(t, "ADD", node(t, "SeparateXYZ", Vector=g.outputs["Normal"]).outputs[2], math_(t, "MULTIPLY", rough, 0.55))
    tall = math_(t, "ADD", node(t, "SeparateXYZ", Vector=p).outputs[2], math_(t, "MULTIPLY", rough, 260))
    rock = mixed(t, grain(t, p, 0.03, 8), (0.13, 0.125, 0.125), (0.34, 0.32, 0.30))
    meadow = mixed(t, grain(t, p, 0.02, 7), (0.035, 0.070, 0.022), (0.12, 0.14, 0.045) if not late else (0.20, 0.13, 0.045))
    c = mixed(t, math_(t, "MULTIPLY", ramp(t, steep, 0.45, 0.62), ramp(t, tall, 330, 150)), rock, meadow)
    white = math_(t, "MULTIPLY", ramp(t, steep, 0.42, 0.58), ramp(t, tall, 300, 420))
    t.links.new(node(t, "BsdfDiffuse", Color=mixed(t, white, c, (0.84, 0.88, 0.95))).outputs[0], out.inputs[0])

    # Tiles of a roof: each was in the fire a little longer or shorter, and moss grows on some.
    m, t, out = tree_of("roof")
    g = where(t)
    p, one = g.outputs["Position"], g.outputs["Random Per Island"]
    c = mixed(t, one, (0.17, 0.055, 0.032), (0.42, 0.155, 0.080))
    c = mixed(t, math_(t, "MULTIPLY", ramp(t, grain(t, p, 0.8, 6), 0.46, 0.66), 0.55), c, (0.13, 0.10, 0.075))
    t.links.new(node(t, "BsdfPrincipled", Base_Color=c, Roughness=0.72, Specular_IOR_Level=0.3, Normal=bumped(t, grain(t, p, 22, 3), 0.01)).outputs[0], out.inputs[0])

    surface("pumpkin", (0.52, 0.13, 0.012), (0.80, 0.27, 0.025), 2.2, 0.42, 0.02, coat=0.2)
    surface("straw", (0.36, 0.25, 0.09), (0.66, 0.50, 0.22), 9, 0.9, 0.05, (1, 1, 3))
    surface("silk", (0.60, 0.012, 0.010), (0.78, 0.030, 0.018), 3, 0.45, 0.0)
    for i, c in enumerate({"stpatricks": [(0.02, 0.36, 0.08), (0.80, 0.80, 0.76), (0.90, 0.36, 0.03)], "independence": [(0.62, 0.02, 0.03), (0.82, 0.82, 0.80), (0.03, 0.07, 0.40)]}.get(day, [(0.80, 0.34, 0.42), (0.88, 0.68, 0.20), (0.32, 0.56, 0.74)])):
        plant(f"flag{i}", tuple(q * 0.85 for q in c), c, 1.0, 0.35, 0.8)
    for i, c in enumerate([(0.85, 0.30, 0.42), (0.90, 0.64, 0.12), (0.22, 0.52, 0.78), (0.42, 0.68, 0.28), (0.55, 0.32, 0.74)]):
        surface(f"egg{i}", tuple(q * 0.9 for q in c), c, 2, 0.25, 0.0, coat=0.6)


def materials():
    m, t, out = tree_of("snow")
    p = where(t).outputs["Position"]
    t.links.new(snow_shader(t, p), out.inputs[0])
    told(t, out, "snow", 1.0)

    if not SNOW:
        green()
    m, t, out = tree_of("ground" if SNOW else "white ground")
    g = where(t)
    p = g.outputs["Position"]
    s = snow_shader(t, p)
    walked = node(t, "Attribute")
    walked.attribute_name = "trodden"
    lumps = grain(t, p, 5.5, 5, 0.62)
    dirt = node(t, "BsdfPrincipled", Base_Color=mixed(t, ramp(t, lumps, 0.40, 0.62), (0.52, 0.55, 0.62), (0.80, 0.84, 0.92)), Roughness=0.5, Normal=bumped(t, lumps, 0.16)).outputs[0]
    s = node(t, "MixShader", _0=walked.outputs[2], _1=s, _2=dirt).outputs[0]
    t.links.new(s, out.inputs[0])
    told(t, out, "snow", 1.0)

    m, t, out = tree_of("water" if SNOW else "ice")
    p = where(t).outputs["Position"]
    crack = node(t, "TexVoronoi", Vector=p, Scale=0.35, feature="DISTANCE_TO_EDGE").outputs[0]
    dust = ramp(t, grain(t, p, 0.55, 6, 0.6), 0.50, 0.66)
    ice = node(t, "BsdfPrincipled", Base_Color=mixed(t, ramp(t, crack, 0.0, 0.03), (0.30, 0.38, 0.46), (0.03, 0.06, 0.09)), Roughness=0.07, Specular_IOR_Level=0.9, Normal=bumped(t, grain(t, p, 1.6, 3), 0.012)).outputs[0]
    s = node(t, "MixShader", _0=math_(t, "MULTIPLY", dust, 0.8), _1=ice, _2=snow_shader(t, p)).outputs[0]
    t.links.new(s, out.inputs[0])
    told(t, out, "water", 1.0)

    m, t, out = tree_of("mountain" if SNOW else "white mountain")
    g = where(t)
    p = g.outputs["Position"]
    steep = node(t, "SeparateXYZ", Vector=g.outputs["Normal"]).outputs[2]
    steep = math_(t, "ADD", steep, math_(t, "MULTIPLY", math_(t, "SUBTRACT", grain(t, p, 0.012, 9, 0.62), 0.5), 0.55))
    rock = node(t, "BsdfDiffuse", Color=mixed(t, grain(t, p, 0.03, 8), (0.10, 0.11, 0.13), (0.28, 0.28, 0.30))).outputs[0]
    white = node(t, "BsdfDiffuse", Color=(0.84, 0.88, 0.95, 1)).outputs[0]
    s = node(t, "MixShader", _0=ramp(t, steep, 0.38, 0.56), _1=rock, _2=white).outputs[0]
    t.links.new(s, out.inputs[0])

    for i, (a, b) in enumerate([((0.62, 0.52, 0.38), (0.80, 0.72, 0.56)), ((0.50, 0.20, 0.13), (0.66, 0.30, 0.20)), ((0.36, 0.45, 0.46), (0.52, 0.60, 0.58)), ((0.70, 0.52, 0.24), (0.82, 0.64, 0.36)), ((0.62, 0.62, 0.60), (0.80, 0.79, 0.74)), ((0.30, 0.36, 0.26), (0.44, 0.50, 0.38))]):
        surface(f"wall{i}", a, b, 1.4, 0.9, 0.02)
    surface("timber", (0.055, 0.030, 0.018), (0.16, 0.090, 0.050), 5, 0.75, 0.01, (1, 1, 0.25), 0.80)
    surface("planks", (0.10, 0.055, 0.030), (0.26, 0.15, 0.085), 5, 0.75, 0.02, (0.3, 1, 1), 0.80, lines=2.2)
    surface("stone", (0.14, 0.14, 0.15), (0.36, 0.34, 0.32), 2.4, 0.9, 0.05, (1, 1, 1.6), 0.72)
    surface("bricks", (0.20, 0.07, 0.045), (0.36, 0.15, 0.10), 4, 0.85, 0.02, (1, 1, 3), 0.80, lines=4.0)
    surface("tiles", (0.10, 0.055, 0.045), (0.24, 0.11, 0.08), 3, 0.7, 0.03, lines=2.8)
    surface("white", (0.62, 0.62, 0.60), (0.78, 0.77, 0.74), 6, 0.55, 0.004, snowy=0.85)
    surface("shutter0", (0.04, 0.12, 0.08), (0.07, 0.19, 0.12), 6, 0.6, 0.006)
    surface("shutter1", (0.22, 0.035, 0.03), (0.34, 0.06, 0.05), 6, 0.6, 0.006)
    surface("shutter2", (0.05, 0.09, 0.16), (0.09, 0.15, 0.25), 6, 0.6, 0.006)
    surface("iron", (0.012, 0.013, 0.016), (0.03, 0.03, 0.035), 5, 0.42, 0.003, metal=0.6, snowy=0.86)
    surface("copper", (0.06, 0.16, 0.14), (0.14, 0.28, 0.24), 2, 0.6, 0.02, snowy=0.95)
    surface("gold", (0.80, 0.52, 0.16), (0.95, 0.66, 0.24), 3, 0.22, 0.0, metal=1.0)
    surface("bark", (0.045, 0.030, 0.022), (0.13, 0.09, 0.065), 5, 0.9, 0.04, (1, 1, 0.3), 0.75)
    surface("needles", *(((0.010, 0.040, 0.020), (0.030, 0.085, 0.036)) if SNOW else ((0.022, 0.070, 0.026), (0.070, 0.150, 0.048))), 1.2, 0.55, 0.0, snowy=0.72, sway=1.0)
    surface("needles2", (0.012, 0.085, 0.028), (0.035, 0.170, 0.055), 1.2, 0.5, 0.0, snowy=1.10, sway=1.0)
    surface("clump", (0.82, 0.86, 0.94), (0.90, 0.93, 0.97), 5, 0.65, 0.02, sway=1.0)
    surface("ball0", (0.50, 0.012, 0.012), (0.55, 0.015, 0.014), 1, 0.12, 0.0, metal=0.7, coat=1)
    surface("ball1", (0.80, 0.48, 0.10), (0.85, 0.52, 0.12), 1, 0.14, 0.0, metal=1, coat=1)
    surface("ball2", (0.62, 0.66, 0.72), (0.66, 0.70, 0.76), 1, 0.12, 0.0, metal=1, coat=1)
    surface("cloth0", (0.45, 0.02, 0.02), (0.55, 0.03, 0.03), 8, 0.9, 0.01, snowy=0.80)
    surface("cloth1", (0.70, 0.68, 0.62), (0.80, 0.78, 0.72), 8, 0.9, 0.01, snowy=0.80)
    surface("carrot", (0.75, 0.22, 0.03), (0.85, 0.28, 0.05), 8, 0.7, 0.01)
    surface("coal", (0.01, 0.01, 0.01), (0.02, 0.02, 0.02), 8, 0.7, 0.01)
    m, t, out = tree_of("icicle")
    t.links.new(node(t, "BsdfPrincipled", Base_Color=(0.75, 0.86, 0.95, 1), Roughness=0.08, Transmission_Weight=0.75, IOR=1.31).outputs[0], out.inputs[0])
    m, t, out = tree_of("dark")
    t.links.new(node(t, "BsdfPrincipled", Base_Color=(0.012, 0.014, 0.02, 1), Roughness=0.06, Specular_IOR_Level=0.6).outputs[0], out.inputs[0])

    lamp("window0", (1.0, 0.47, 0.13), 2.6, "warm", True)
    lamp("window1", (1.0, 0.36, 0.075), 1.5, "warm", True)
    lamp("window2", (1.0, 0.56, 0.21), 3.6, "warm", True)
    lamp("lantern", (1.0, 0.50, 0.15), 70.0, "warm")
    lamp("inside", (1.0, 0.50, 0.16), 14.0, "warm")
    lamp("clock", (1.0, 0.70, 0.36), 1.5, "warm")
    lamp("star", (1.0, 0.60, 0.18), 9.0, "warm")
    lamp("face", (1.0, 0.40, 0.06), 16.0, "warm")
    lamp("paper", (1.0, 0.055, 0.018), 3.2, "warm", True)
    for i, c in enumerate([(1, 0, 0), (0, 1, 0), (0, 0, 1), (1, 1, 1)]):
        lamp(f"bulb{i}", c, 24.0, i)


# ---- Houses ----

chimneys, bulbs = [], [[], [], [], []]
rooms, ropes = [], []  # Where windows are, and what hangs across the street, for life.py.


def string(points, every=0.42, wire=None, at=None, drop=0.09, one=None):
    """Bulbs along a line, in turn."""
    p = np.asarray(points, float)
    if at is not None:
        p = at(p)
    d = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))])
    if wire is not None:
        wire.tube(p, 0.018, "iron", around=4)
    s = np.arange(every / 2, d[-1], every)
    for k, w in enumerate(s):
        q = [np.interp(w, d, p[:, i]) for i in range(3)]
        bulbs[(k % 4 if MANY else 3) if one is None else one].append((q[0], q[1], q[2] - drop))


def hang(a, b, sag, n=24):
    t = np.linspace(0, 1, n)[:, None]
    p = np.asarray(a, float) * (1 - t) + np.asarray(b, float) * t
    p[:, 2] -= sag * 4 * t[:, 0] * (1 - t[:, 0])
    return p


def roof_snow(s, half, deep, rise, eave, at, thick=0.42):
    """Snow over both sides of a roof: thick, round at its edges, and hanging over them a little. The roof goes from its ridge at (0, y, eave + rise) down to x = half."""
    n, m = 60, 72
    length = math.hypot(half, rise)
    for side in (-1, 1):
        u, v = np.meshgrid(np.linspace(0, 1, n) ** 0.85, np.linspace(-1, 1, m), indexing="ij")
        v = np.sign(v) * np.abs(v) ** 0.72
        down = u * length * 1.035
        y = v * (deep + 0.10)
        edge = np.minimum((1 - u) * length, (1 - np.abs(v)) * deep)
        o = rng.random() * 90
        t = thick * (1 - np.exp(-edge / 0.16)) * (0.72 + 0.55 * fbm(down / 1.7 + o, y / 1.7 + side * 9, 3)) + 0.03
        t = t * (1 + 0.18 * np.exp(-u * 9)) * (0.86 + 0.28 * fbm(down / 0.55 + o, y / 0.9 + side * 5, 3))
        nx, nz = rise / length, half / length
        x = down * half / length + t * nx * (u > 0)
        z = eave + rise - down * rise / length + t * np.where(u == 0, 1.15, nz) - 0.05 * smooth(0.9, 1, u)
        top = np.stack([side * x, y, z], -1)
        s.grid(top if side > 0 else top[:, ::-1], "snow", True, at)
        # Its lower side at the edges.
        low = np.stack([side * (down * half / length), y, eave + rise - down * rise / length + 0.02], -1)
        for a, b in ((top[-1], low[-1]), (top[:, 0], low[:, 0]), (top[:, -1], low[:, -1])):
            s.grid(np.stack([a, b]), "snow", True, at)


def roof_tiles(s, half, deep, rise, eave, at, tall=0.34, wide=0.25):
    """Tiles with round ends, row over row, each a little different."""
    own = np.random.default_rng(int(deep * 1000 + half * 77))
    length = math.hypot(half, rise)
    rows, many = int(length / tall) + 1, int(2 * deep / wide) + 2
    for side in (-1, 1):
        i, j = np.meshgrid(np.arange(rows), np.arange(many), indexing="ij")
        down, y = i.reshape(-1) * tall, -deep + (j.reshape(-1) + 0.5 * (i.reshape(-1) % 2)) * wide
        y = np.clip(y, -deep, deep)
        n = len(y)
        a = np.array([-0.49, 0.49, 0.49, 0.28, -0.28, -0.49]) * wide
        b = np.array([-0.12, -0.12, 0.86, 1.06, 1.06, 0.86]) * tall
        up = np.array([0.0, 0.0, 0.045, 0.052, 0.052, 0.045]) + 0.035
        dd = np.minimum(down[:, None] + b[None] + own.normal(0, 0.008, (n, 1)), length * 1.03)
        uu = up[None] + own.normal(0, 0.007, (n, 1))
        x = dd * half / length + uu * rise / length
        z = eave + rise - dd * rise / length + uu * half / length
        v = np.stack([side * x, np.broadcast_to(y[:, None], x.shape) + a[None], z], -1).reshape(-1, 3)
        f = np.array([[0, 1, 2], [0, 2, 5], [5, 2, 3], [5, 3, 4]])
        if side > 0:
            f = f[:, ::-1]
        s.add(v, (f[None] + np.arange(n)[:, None, None] * 6).reshape(-1, 3), "roof", False, at)
    y = np.arange(-deep, deep, 0.36)
    for q in y:  # Along the ridge.
        s.tube([[0, q, eave + rise + 0.03], [0, q + 0.40, eave + rise + 0.055]], [0.13, 0.15], "roof", at, 8)


def flower_box(s, x, z, w, y, at):
    own = np.random.default_rng(int(abs(x * 311 + z * 97)) + 5)
    s.box((x - w / 2, y - 0.42, z - 0.36), (x + w / 2, y - 0.16, z - 0.14), "timber", at)
    n = 90
    c = np.stack([own.uniform(-w / 2, w / 2, n) + x, y - 0.30 - 0.17 * own.random(n), z - 0.22 + 0.24 * own.random(n) - 0.12 * (own.random(n) < 0.3)], 1)
    leaves(s, c, 0.085, "leafy", own, at)
    m = 34
    for k, q in enumerate(np.stack([own.uniform(-w / 2, w / 2, m) + x, y - 0.38 - 0.10 * own.random(m), z - 0.12 + 0.20 * own.random(m)], 1)):
        s.ball(q, own.uniform(0.032, 0.055), f"petal{(k % 3 == 0) + int(x * 3 + z) % 3}", at, 0)


def leaves(s, c, size, mat, r, at=None):
    """Leaves around these points: small folded ones, that look anywhere."""
    n = len(c)
    d = r.normal(size=(n, 3))
    d /= np.linalg.norm(d, axis=1, keepdims=True)
    e = np.cross(d, r.normal(size=(n, 3)))
    e /= np.linalg.norm(e, axis=1, keepdims=True)
    f = np.cross(d, e)
    l = size * r.uniform(0.7, 1.3, (n, 1))
    v = np.stack([c - d * l * 0.6, c + e * l * 0.36 + f * l * 0.12, c + d * l * 0.6, c - e * l * 0.36 + f * l * 0.12], 1).reshape(-1, 3)
    s.add(v, np.arange(4 * n).reshape(-1, 4), mat, False, at)


def window(s, x, z, w, h, y, at, kind, shutter=None, arch=False):
    """In a wall that looks to -y."""
    rooms.append((str(kind), at(np.array([(x - w / 2, y, z), (x + w / 2, y, z), (x + w / 2, y, z + h), (x - w / 2, y, z + h)], float))))
    s.box((x - w / 2, y - 0.02, z), (x + w / 2, y + 0.02, z + h), kind, at)
    f = 0.075
    for a, b in (((x - w / 2 - f, z - f), (x - w / 2, z + h + f)), ((x + w / 2, z - f), (x + w / 2 + f, z + h + f)), ((x - w / 2, z + h), (x + w / 2, z + h + f)), ((x - w / 2, z - f), (x + w / 2, z))):
        s.box((a[0], y - 0.10, a[1]), (b[0], y + 0.05, b[1]), "white", at)
    s.box((x - 0.022, y - 0.06, z), (x + 0.022, y, z + h), "white", at)
    for k in ((0.62,) if h < 1.5 else (0.36, 0.70)):
        s.box((x - w / 2, y - 0.055, z + h * k - 0.02), (x + w / 2, y, z + h * k + 0.02), "white", at)
    s.box((x - w / 2 - 0.14, y - 0.24, z - 0.15), (x + w / 2 + 0.14, y, z - f), "timber", at)
    if has("boxes") and w > 0.8:
        flower_box(s, x, z, w + 0.1, y, at)
    if SNOW:
        s.ball((x, y - 0.13, z - 0.06), 1, "snow", lambda v, k=(w / 2 + 0.12, 0.12, 0.075), c=(x, y - 0.13, z - 0.07): at(np.stack([(v[:, 0] - x) * k[0] + x, (v[:, 1] - c[1]) * k[1] + c[1], (v[:, 2] - z + 0.06) * k[2] + z - 0.07], 1)), 2)
    if shutter:
        for side in (-1, 1):
            a = x + side * (w / 2 + f + 0.03)
            s.box((a, y - 0.07, z - 0.02), (a + side * w * 0.46, y - 0.02, z + h + 0.02), shutter, at)
            for k in np.linspace(0.1, 0.9, 7):
                s.box((a + side * 0.05, y - 0.085, z + h * k - 0.03), (a + side * (w * 0.46 - 0.05), y - 0.06, z + h * k + 0.02), shutter, at)
    if kind.startswith("window") and rng.random() < 0.30 and day in ("christmas", "newyear"):
        # An arch of candles stands in it.
        for k in np.linspace(-1, 1, 7):
            s.ball((x + k * w * 0.36, y - 0.035, z + 0.12 + 0.30 * (1 - abs(k))), 0.028, "lantern", at, 0)


def house(x, y, w, d, floors, turned, look, gable=True, lights=True, fine=True):
    """gable: the pointed side looks at the camera, else the long side with the roof."""
    global rng
    rng = np.random.default_rng(int(abs(x) * 971 + y * 7919))  # Each has its own chance, so that all is in the same place on every day.
    s = Soup()
    z0 = float(np.min(ground(np.array([x - w / 2, x + w / 2, x]), np.array([y - d / 2, y - d / 2, y - d / 2]))))
    turned += 0 if gable else math.pi / 2
    if not gable:
        w, d = d, w
    at = placed(x, y, z0, turned)
    high = 0.5 + floors * 2.75
    half, deep = w / 2 + 0.55, d / 2 + 0.60
    rise = half * rng.uniform(0.95, 1.22)
    wall, sh = f"wall{look % 6}", f"shutter{look % 3}"
    s.box((-w / 2 - 0.08, -d / 2 - 0.08, -2.5), (w / 2 + 0.08, d / 2 + 0.08, 0.55), "stone", at)
    s.box((-w / 2, -d / 2, 0.5), (w / 2, d / 2, high), wall, at)
    top = high + rise * (w / 2) / half
    for e in (-1, 1):  # The pointed walls.
        s.add([[-w / 2, e * d / 2, high], [w / 2, e * d / 2, high], [0, e * d / 2, top]], [[0, 1, 2] if e < 0 else [1, 0, 2]], wall, False, at)
    # The roof itself, with its boards.
    lift = high - rise * (half - w / 2) / half
    for e in (-1, 1):
        a = np.array([[0, -deep, lift + rise], [e * half, -deep, lift], [e * half, deep, lift], [0, deep, lift + rise]], float)
        b = a - [0, 0, 0.20]
        s.add(np.concatenate([a, b]), [[0, 1, 2, 3], [7, 6, 5, 4], [0, 4, 5, 1], [1, 5, 6, 2], [2, 6, 7, 3]], "tiles", False, at)
        for q in (-deep - 0.03, deep + 0.03):
            p = np.array([[0, lift + rise + 0.05], [e * half * 1.01, lift + 0.05]])
            c = np.array([[p[0, 0], q - 0.05, p[0, 1]], [p[1, 0], q - 0.05, p[1, 1]], [p[1, 0], q - 0.05, p[1, 1] - 0.30], [p[0, 0], q - 0.05, p[0, 1] - 0.34]])
            s.add(np.concatenate([c, c + [0, 0.10, 0]]), [[0, 1, 2, 3], [7, 6, 5, 4], [0, 4, 5, 1], [3, 2, 6, 7]], "timber", False, at)
    snowy = s if SNOW else Soup()  # Made in any case, so that the chances after it stay the same.
    if not SNOW:
        roof_tiles(s, half, deep, rise, lift, at)
    if True:
        roof_snow(snowy, half, deep, rise, lift, at, rng.uniform(0.28, 0.46))
        if fine:
            for e in (-1, 1):
                for q in np.arange(-deep, deep, 0.17):
                    if noise(q * 1.3 + x, e * 3.0 + y) > 0.42:
                        l = 0.12 + 0.55 * rng.random() ** 2.2
                        snowy.lathe([(0.0, -l), (0.020, -l * 0.45), (0.034, 0)], "icicle", at, 5, True, (e * (half + 0.02), q + rng.uniform(-0.05, 0.05), lift - 0.02))
    # Beams on the walls.
    half_timbered = look % 6 in (0, 3, 4) or floors > 2
    for e, ww, t2 in ((0, w, 0.0), (1, d, math.pi / 2), (2, d, -math.pi / 2)):
        if e and not fine:
            continue
        face = placed(0, 0, 0, t2)
        on = (lambda v, face=face: at(face(v)))
        y0 = -(d if e == 0 else w) / 2
        for k in range(floors + 1):
            zz = 0.5 + k * 2.75
            s.box((-ww / 2 - 0.03, y0 - 0.075, zz - 0.11), (ww / 2 + 0.03, y0 + 0.05, zz + 0.11), "timber", on)
        many = max(2, round(ww / 2.35))
        cell = ww / many
        for i in range(many + 1):
            xx = -ww / 2 + i * cell
            if half_timbered or i in (0, many):
                s.box((xx - 0.10, y0 - 0.065, 0.5), (xx + 0.10, y0 + 0.05, high), "timber", on)
        door = many // 2 if e == 0 else -1
        for k in range(floors):
            for i in range(many):
                xx, zz = -ww / 2 + (i + 0.5) * cell, 0.5 + k * 2.75
                if k == 0 and i == door:
                    s.box((xx - 0.55, y0 - 0.10, 0.45), (xx + 0.55, y0 + 0.02, 2.65), sh, on)
                    s.box((xx - 0.68, y0 - 0.14, 0.45), (xx - 0.55, y0 + 0.02, 2.78), "white", on)
                    s.box((xx + 0.55, y0 - 0.14, 0.45), (xx + 0.68, y0 + 0.02, 2.78), "white", on)
                    s.box((xx - 0.68, y0 - 0.14, 2.65), (xx + 0.68, y0 + 0.02, 2.78), "white", on)
                    s.box((xx - 0.36, y0 - 0.115, 1.75), (xx + 0.36, y0 - 0.09, 2.45), "window1", on)
                    s.box((xx - 0.95, y0 - 1.0, 2.86), (xx + 0.95, y0, 2.98), "timber", on)
                    if SNOW:
                        s.grid(np.stack(np.meshgrid(np.linspace(-1, 1, 14), np.linspace(-1.08, 0, 9)), -1)[..., [0, 1, 1]] * [1, 1, 0] + np.stack([np.full((9, 14), xx), np.full((9, 14), y0), 2.99 + 0.26 * (1 - np.abs(np.meshgrid(np.linspace(-1, 1, 14), np.linspace(-1, 0, 9))[0]) ** 6) * (1 - np.meshgrid(np.linspace(-1, 1, 14), np.linspace(-1, 0, 9))[1] ** 8)], -1), "snow", True, on)
                    s.box((xx - 0.85, y0 - 0.9, -0.6), (xx + 0.85, y0, 0.45), "stone", on)
                    s.box((xx - 0.95, y0 - 1.4, -0.6), (xx + 0.95, y0, 0.22), "stone", on)
                    s.ball((xx + 0.86, y0 - 0.28, 2.35), 0.10, "lantern", on, 1, 1.4)
                    s.box((xx + 0.84, y0 - 0.28, 2.50), (xx + 0.88, y0, 2.54), "iron", on)
                    if day in ("christmas", "newyear"):  # A wreath.
                        a = np.linspace(0, 2 * math.pi, 26)
                        s.tube(np.stack([xx + 0.27 * np.cos(a), np.full(26, y0 - 0.14), 2.10 + 0.27 * np.sin(a)], 1), 0.07 + 0.015 * np.sin(a * 9), "needles2", on)
                        s.ball((xx, y0 - 0.2, 1.80), 0.06, "ball0", on)
                    continue
                kind = rng.choice(["window0", "window1", "window2", "dark"], p=[0.36, 0.24, 0.14, 0.26])
                window(s, xx, zz + 0.85, min(1.05, cell * 0.44), 1.35, y0 - 0.01, on, kind, sh if cell > 1.9 else None)
                if half_timbered and (i + k) % 2 == 0 and cell > 2:
                    for q in (-1, 1):
                        s.box((xx + q * cell * 0.36 - 0.06, y0 - 0.055, zz + 0.05), (xx + q * cell * 0.36 + 0.06, y0 + 0.02, zz + 0.95), "timber", on, q * 0.55)
        if e == 0:
            window(s, 0, high + 0.55, 0.95, 1.15, y0 - 0.01, on, rng.choice(["window0", "window1", "dark"]), sh if w > 7 else None)
            if half_timbered:
                s.box((-0.09, y0 - 0.06, high + 1.85), (0.09, y0 + 0.02, top - 0.1), "timber", on)
                for q in (-1, 1):
                    s.box((q * w * 0.27 - 0.08, y0 - 0.06, high), (q * w * 0.27 + 0.08, y0 + 0.02, high + rise * 0.42), "timber", on)
    if not gable and w > 6 and fine:
        # Two windows of their own in the side of the roof that one sees.
        face = placed(0, 0, 0, -math.pi / 2)
        on = lambda v: at(face(v))
        for q in ((-d * 0.24, d * 0.24) if d > 7.5 else (0,)):
            y0, zb = -half * 0.66, lift + rise * 0.34
            back, r2 = -half * 0.05, 0.85
            s.box((q - 0.85, y0, zb - 0.6), (q + 0.85, back, zb + 1.5), wall, on)
            s.add([[q - 0.85, y0, zb + 1.5], [q + 0.85, y0, zb + 1.5], [q, y0, zb + 1.5 + r2]], [[0, 1, 2]], wall, False, on)
            for e in (-1, 1):
                s.add([[q, y0 - 0.3, zb + 1.62 + r2], [q + e * 1.2, y0 - 0.3, zb + 1.28], [q + e * 1.2, back + 0.5, zb + 1.28], [q, back + 0.5, zb + 1.62 + r2]], [[0, 1, 2, 3]], "tiles", False, on)
                s.box((q + e * 0.85 - 0.07, y0 - 0.05, zb - 0.3), (q + e * 0.85 + 0.07, y0 + 0.02, zb + 1.5), "timber", on)
            window(s, q, zb + 0.15, 0.95, 1.2, y0 - 0.01, on, rng.choice(["window0", "window1", "window2"]))
            if True:
                m = (y0 - 0.3 + back + 0.5) / 2
                if not SNOW:
                    roof_tiles(s, 1.2, (back + 0.5 - y0 + 0.3) / 2, r2 + 0.34, zb + 1.28, lambda v, q=q, m=m: on(v + [q, m, 0]))
                roof_snow(snowy, 1.2, (back + 0.5 - y0 + 0.3) / 2, r2 + 0.34, zb + 1.28, lambda v, q=q, m=m: on(v + [q, m, 0]), 0.30)
    # A chimney.
    cx, cy = rng.choice([-1, 1]) * w * 0.22, rng.uniform(-0.15, 0.25) * d
    ct = lift + rise + 0.75
    s.box((cx - 0.38, cy - 0.38, high), (cx + 0.38, cy + 0.38, ct), "bricks", at)
    s.box((cx - 0.46, cy - 0.46, ct - 0.14), (cx + 0.46, cy + 0.46, ct), "stone", at)
    if SNOW:
        s.ball((cx, cy, ct), 0.47, "snow", at, 2, 0.36)
    chimneys.append(at(np.array([[cx, cy, ct + 0.2]]))[0].tolist())
    if lights and has("houselights") and day != "winter":
        q = -deep - 0.10
        a = Soup()
        for line in ([[-half, q, lift - 0.12], [0, q, lift + rise - 0.10], [half, q, lift - 0.12]], [[half + 0.05, -deep, lift - 0.12], [half + 0.05, deep, lift - 0.12]], [[-half - 0.05, -deep, lift - 0.12], [-half - 0.05, deep, lift - 0.12]]):
            p = at(np.array(line, float))
            string(p, 0.44, a)
        a.object("wire", mats)
    return s.object("house", mats)


def church(x, y):
    s = Soup()
    z0 = float(ground(x, y)) - 0.2
    at = placed(x, y, z0, 0.10)
    # The nave behind, and the tower in front.
    w, d, h = 9.0, 17.0, 6.2
    s.box((-w / 2, 0, -2), (w / 2, d, h), "wall4", at)
    half, rise = w / 2 + 0.5, 6.0
    s.add([[-w / 2, 0, h], [w / 2, 0, h], [0, 0, h + rise * 0.9]], [[0, 1, 2]], "wall4", False, at)
    for e in (-1, 1):
        s.add([[0, -0.4, h + rise - 0.3], [e * half, -0.4, h - 0.4], [e * half, d + 0.4, h - 0.4], [0, d + 0.4, h + rise - 0.3]], [[0, 1, 2, 3]], "tiles", False, at)
    if SNOW:
        roof_snow(s, half, d / 2 + 0.4, rise, h - 0.35, lambda v: at(v + [0, d / 2, 0]))
    else:
        roof_tiles(s, half, d / 2 + 0.4, rise, h - 0.35, lambda v: at(v + [0, d / 2, 0]))
    for e in (-1, 1):
        for k in (0.35,):
            s.box((e * 3.35 - 0.42, -0.03, 1.6), (e * 3.35 + 0.42, 0.02, 4.4), "window0", at)
    t = 2.35  # Half as wide as the tower.
    top = 12.4
    s.box((-t, -t * 2, -2), (t, 0, top), "wall4", at)
    for q in (-1, 1):
        for r in (-2 * t, 0):
            s.box((q * t - 0.28, r - 0.28, -2), (q * t + 0.28, r + 0.28, top), "stone", at)
    for zz in (4.4, 8.2, top - 0.1):
        s.box((-t - 0.22, -2 * t - 0.22, zz - 0.14), (t + 0.22, 0.22, zz + 0.14), "stone", at)
    for zz, hh, ww in ((5.2, 2.2, 0.42), ):
        s.box((-ww, -2 * t - 0.03, zz), (ww, -2 * t + 0.02, zz + hh), "window0", at)
        s.box((-0.03, -2 * t - 0.07, zz), (0.03, -2 * t, zz + hh), "iron", at)
        s.box((-ww, -2 * t - 0.07, zz + hh * 0.5), (ww, -2 * t, zz + hh * 0.5 + 0.05), "iron", at)
    # The door, and the clock on three sides.
    s.box((-0.95, -2 * t - 0.12, -1), (0.95, -2 * t, 2.5), "timber", at)
    s.box((-0.60, -2 * t - 0.14, 2.65), (0.60, -2 * t, 3.4), "window2", at)
    for q in (-1, 1):
        s.ball((q * 1.35, -2 * t - 0.35, 2.4), 0.15, "lantern", at, 1, 1.4)
    for turn_ in (0, math.pi / 2, -math.pi / 2):
        face = placed(0, -t, 0, turn_)
        on = (lambda v, face=face: at(face(v)))
        a = np.arange(40) / 40 * 2 * math.pi
        for r0, r1, mat, yy in ((0, 1.18, "clock", -t - 0.05), (1.18, 1.36, "gold", -t - 0.12)):
            v = np.concatenate([np.stack([r * np.cos(a), np.full(40, yy), 9.95 + r * np.sin(a)], 1) for r in (r0, r1)])
            i = np.arange(40)
            s.add(v, np.stack([i, (i + 1) % 40, (i + 1) % 40 + 40, i + 40], 1), mat, False, on)
        for k in range(12):
            b = k / 12 * 2 * math.pi
            s.box((1.0 * math.sin(b) - 0.035, -t - 0.09, 9.95 + 1.0 * math.cos(b) - 0.09), (1.0 * math.sin(b) + 0.035, -t - 0.06, 9.95 + 1.0 * math.cos(b) + 0.09), "iron", on, b)
        # Its hands are drawn later: they show what time it is.
        if turn_ == 0:
            clock.append(on(np.array([[0, -t - 0.14, 9.95], [1.0, -t - 0.14, 9.95], [0, -t - 0.14, 10.95]])).tolist())
    for q in range(-1, 2, 2):
        s.box((q * 1.0 - 0.45, -2 * t - 0.03, 11.35 - 0.1), (q * 1.0 + 0.45, -2 * t + 0.02, 11.95), "dark", at)
    # The spire: eight sides, a little wider where it begins.
    prof = np.array([(3.45, top + 0.05), (2.70, top + 0.70), (2.10, top + 1.7), (1.22, top + 4.5), (0.42, top + 7.1), (0.06, top + 8.3)])
    turn8 = lambda v: at(placed(0, -t, 0, math.pi / 8)(v))
    s.lathe(prof, "copper", turn8, 8, False)
    if SNOW:
        # Snow on some of its sides.
        a = np.arange(8) / 8 * 2 * math.pi
        for k in range(8):
            b0, b1 = a[k], a[(k + 1) % 8]
            n, m = 40, 10
            zz = np.linspace(prof[0][1], top + 7.5 - 2.6 * rng.random(), n)
            rr = np.interp(zz, prof[:, 1], prof[:, 0])
            u = np.linspace(0, 1, m)
            px = (np.cos(b0) * (1 - u) + np.cos(b1) * u)[None] * rr[:, None]
            py = (np.sin(b0) * (1 - u) + np.sin(b1) * u)[None] * rr[:, None]
            mid = (b0 + (b1 - b0) % (2 * math.pi) / 2)
            keep = np.clip(4.2 * (fbm(np.broadcast_to(u * 1.2 + k * 5, (n, m)), zz[:, None] * 0.5 + k, 4) - 0.43 + 0.33 * smooth(top + 4.0, top, zz)[:, None]), 0, 1)
            th = 0.20 * keep * np.minimum(1, np.minimum(u, 1 - u) * 6)[None] - 0.03
            s.grid(np.stack([px + math.cos(mid) * th, py + math.sin(mid) * th, np.broadcast_to(zz[:, None], (n, m)) + th * 0.25], -1), "snow", True, turn8)
    s.ball((0, -t, top + 8.45), 0.17, "gold", at, 2)
    s.box((-0.035, -t - 0.035, top + 8.4), (0.035, -t + 0.035, top + 9.7), "gold", at)
    s.box((-0.38, -t - 0.035, top + 9.15), (0.38, -t + 0.035, top + 9.23), "gold", at)
    return s.object("church", mats)


# ---- Trees ----

def conifer(name, high, wide, whorls, arms, twigs, needles, seed, snowy=0.55, mat="needles", long=0.5):
    r = np.random.default_rng(seed)
    s = Soup()
    s.lathe([(high * 0.018, -0.6), (high * 0.014, high * 0.3), (0.012, high * 0.985)], "bark", None, 8)
    root, way, size = [], [], []
    for i in range(whorls):
        u = (i + r.uniform(-0.3, 0.3)) / whorls
        z = high * (0.055 + 0.93 * u)
        reach = wide * max(0.03, (1 - u)) ** 0.88 * (1 + 0.10 * math.sin(i * 2.1))
        n = max(4, round(arms * (0.55 + 0.45 * (1 - u))))
        for a in (np.arange(n) + r.uniform(0, 1)) / n * 2 * math.pi + r.normal(0, 0.12, n):
            l = reach * r.uniform(0.78, 1.10)
            m = 9
            t = np.linspace(0, 1, m)
            lift, sink = 0.10 + 0.55 * u, 0.55 * (1 - u) + 0.10
            out, zz = l * t, z + l * (lift * t - sink * t * t * 0.95 + 0.16 * t ** 5)
            p = np.stack([np.cos(a) * out, np.sin(a) * out, zz], 1)
            s.tube(p, np.linspace(0.012 + 0.010 * l, 0.006, m), "bark", None, 4)
            d = np.gradient(p, axis=0)
            d /= np.linalg.norm(d, axis=1, keepdims=True)
            k = max(4, round(twigs * l / wide + 2))
            for w in np.linspace(0.16, 1.0, k):
                q = np.array([np.interp(w, t, p[:, j]) for j in range(3)])
                e = d[min(m - 1, int(w * (m - 1)))]
                across = np.array([-math.sin(a), math.cos(a), 0])
                for hand in ((-1, 1) if w < 0.99 else (0,)):
                    v = e * (0.80 if hand else 1) + across * hand * r.uniform(0.6, 0.95) + [0, 0, r.uniform(-0.22, 0.06)]
                    root.append(q)
                    way.append(v / np.linalg.norm(v))
                    size.append(long * (0.55 + 0.75 * math.sin(math.pi * min(1, w * 0.8 + 0.1))) * r.uniform(0.75, 1.2) * (0.45 + 0.55 * (1 - u)))
    root.append(np.array([0, 0, high * 0.955]))
    way.append(np.array([0.01, 0, 1.0]))
    size.append(high * 0.045)
    root, way, size = np.array(root), np.array(way), np.array(size)
    n = len(root)
    # Needles, all around each twig and forward.
    t = (np.arange(needles) + 0.5) / needles
    turn_ = np.arange(needles) * 2.39996
    side = np.cross(way, [0, 0, 1.0])
    side /= np.linalg.norm(side, axis=1, keepdims=True) + 1e-9
    up = np.cross(side, way)
    around = side[:, None] * np.cos(turn_)[None, :, None] + up[:, None] * (np.sin(turn_) * 0.75)[None, :, None]
    base = root[:, None] + way[:, None] * (size[:, None] * t[None])[..., None]
    l = size[:, None] * (0.38 * (1 - 0.45 * t))[None] * r.uniform(0.8, 1.2, (n, needles))
    tip = base + (around * 0.80 + way[:, None] * 0.75) * l[..., None]
    thick = np.cross(around, way[:, None]) * (l * 0.085)[..., None]
    v = np.stack([base - thick, base + thick, tip], 2).reshape(-1, 3)
    s.add(v, np.arange(len(v)).reshape(-1, 3), mat, False)
    if SNOW and snowy > 0:
        # What lies on them. More on those that look out from below.
        iv, jf = ICO[1]
        lies = r.random(n) < snowy * smooth(1.1, 0.2, np.abs(way[:, 2]))
        c = root[lies] + way[lies] * size[lies, None] * 0.55 + [0, 0, 0.02]
        a, b = way[lies], side[lies]
        k = size[lies]
        shape = iv[None] * (1 + 0.35 * (r.random((len(c), len(iv), 1)) - 0.5))
        v = c[:, None] + a[:, None] * shape[..., :1] * (k * 0.56)[:, None, None] + b[:, None] * shape[..., 1:2] * (k * 0.27)[:, None, None] + np.array([0, 0, 1.0]) * shape[..., 2:] * (k * 0.13 + 0.012)[:, None, None]
        f = (jf[None] + np.arange(len(c))[:, None, None] * len(iv)).reshape(-1, 3)
        s.add(v.reshape(-1, 3), f, "clump", True)
    return s.object(name, mats, False)


def broadleaf(name, high, seed, mat, each, leaf, deep=4, spread=1.0):
    """A tree that forks again and again, with leaves at its last twigs. Gives it and where those are."""
    r = np.random.default_rng(seed)
    s = Soup()
    twigs = []

    def grow(p, d, l, thick, level):
        n = 7 if level < 3 else 4
        q, e = [p], d
        for _ in range(n - 1):
            e = e + r.normal(0, 0.13, 3) + [0, 0, 0.055 if level else 0.0]
            e = e / np.linalg.norm(e)
            q.append(q[-1] + e * l / (n - 1))
        q = np.array(q)
        s.tube(q, np.linspace(thick, thick * (0.62 if level < deep else 0.3), n), "bark", None, 12 if level == 0 else 7 if level < 3 else 4)
        if level == deep:
            twigs.append(q)
            return
        many = (6, 5, 5, 4)[level] if deep == 4 else (6, 5, 4)[level]
        turn_ = r.uniform(0, 6.28)
        for k in range(many):
            w = 1.0 if k == 0 else (0.72 + 0.28 * r.random() if level == 0 else r.uniform(0.35, 0.95))
            at = np.array([np.interp(w * (n - 1), np.arange(n), q[:, i]) for i in range(3)])
            a = turn_ + k * 2.4 + r.normal(0, 0.3)
            side = np.cross(e, [math.cos(a), math.sin(a), 0.3])
            side /= np.linalg.norm(side) + 1e-9
            bend = r.uniform(0.20, 0.35) if k == 0 else r.uniform(0.65, 1.10) * spread
            grow(at, e * math.cos(bend) + side * math.sin(bend), l * r.uniform(0.60, 0.80) * (1.25 if level == 0 else 1), thick * (0.62 if k == 0 else 0.48), level + 1)
    grow(np.array([0, 0, -0.4]), np.array([0.03, 0, 1.0]), high * 0.27, high * 0.030, 0)
    s.lathe([(high * 0.062, -0.5), (high * 0.043, 0.05), (high * 0.031, high * 0.05)], "bark", None, 12)
    twigs = np.array(twigs)
    if mat:
        n = len(twigs)
        i = np.repeat(np.arange(n), each)
        u = r.random(len(i)) * 3
        j = np.minimum(u.astype(int), 2)
        c = twigs[i, j] * (1 - u + j)[:, None] + twigs[i, j + 1] * (u - j)[:, None] + r.normal(0, leaf * 1.15 + high * 0.012, (len(i), 3))
        leaves(s, c, leaf, mat, r)
    return s.object(name, mats, False), twigs[:, 2]


def put(mesh, x, y, z, size=1.0, turned=0.0, tall=1.0):
    o = bpy.data.objects.new(mesh.name, mesh)
    o.location, o.scale, o.rotation_euler = (x, y, z), (size, size, size * tall), (0, 0, turned)
    bpy.context.scene.collection.objects.link(o)
    return o


taken = []


def free(x, y, r):
    return all(math.hypot(x - a, y - b) > r + c for a, b, c in taken)


def forest():
    global rng
    rng = np.random.default_rng(3)
    pines = [conifer(f"pine{i}", 9.0, w, 26, 8, 7, 15, 30 + i, 0.72, long=0.62).data for i, w in enumerate([2.1, 1.8, 2.5, 1.6])]
    few, *sorts = LOOK.get("wood", (0,))
    leafy = [broadleaf(f"tree{i}", 8.0, 50 + i, m, 26, 0.30, 3)[0].data for i, m in enumerate(sorts)]
    n = 0
    # In the town and at its edges, then the woods on the hills.
    for _ in range(60000):
        y = 74 + 420 * rng.random() ** 0.75
        x = rng.uniform(-1, 1) * (y * 0.60 + 12)
        wood = smooth(120, 190, y + 0.7 * abs(x + 2) - 20) * smooth(0.40, 0.56, fbm(x / 60 + 7, y / 60, 3) + 0.24 * smooth(180, 260, y))
        if rng.random() > max(wood, 0.02) or abs(x - float(street(y))) < 6 and y < 110:
            continue
        size = rng.uniform(0.75, 1.55) if y > 130 else rng.uniform(0.6, 1.15)
        r = 1.25 * size
        if y < 260 and not free(x, y, r + 0.7):
            continue
        if y < 260:
            taken.append((x, y, r))
        kinds = pines
        if leafy and noise(x / 26 + 3, y / 26) * 0.6 + 0.4 * rng.random() < few * 0.9:
            kinds, size = leafy + leafy[:1], size * 0.95
        put(kinds[rng.integers(4)], x, y, float(ground(x, y)) - 0.1, size, rng.uniform(0, 6.28), rng.uniform(0.9, 1.25))
        n += 1
        if n > 5200:
            break
    say("trees", n)
    near = conifer("near", 13.0, 3.4, 44, 11, 13, 26, 5, 0.70, long=0.60).data
    for x, y, z, k in ((-19.0, 41, 0, 1.0), (-25.0, 45, 0, 1.12), (-31, 43, 0, 0.9), (22.8, 42, 0, 0.62), (27.5, 45, 0, 0.86), (32, 47, 0, 1.0), (-14.8, 38.5, 0, 0.36)):
        put(near, x, y, float(ground(x, y)) - 0.15, k, x)


def great_tree():
    x, y = TREE
    z = float(ground(x, y))
    high, wide = 15.8, 5.1
    if not SNOW:
        o, tips = broadleaf("great", 15.0, 9, LOOK["leaf"], 120 if LOOK["leaf"] == "blossom" else 95, 0.165, 4, 0.95)
        bpy.context.scene.collection.objects.link(o)
        o.location = (x, y, z)
        r = np.random.default_rng(2)
        if has("treelights"):
            for i, k in enumerate(r.permutation(len(tips))[:900]):
                q = tips[k] + r.normal(0, 0.10, 3)
                bulbs[i % 4 if MANY else 3].append((x + q[0], y + q[1], z + q[2]))
        if has("lanterns"):
            low = Soup()
            for k in r.permutation(len(tips)):
                q = tips[k]
                if q[2] < 10 and q[1] < 0.5 and len(low.v) < 26 * 5:
                    lantern(low, x + q[0], y + q[1], z + q[2] - 0.7, 0.24)
            low.object("in the tree", mats)
        if has("eggs"):
            low = Soup()
            for i, k in enumerate(r.permutation(len(tips))[:80]):
                q = tips[k]
                egg(low, (x + q[0], y + q[1], z + q[2] - 0.45), 0.17, i)
            low.object("in the tree", mats)
        s = Soup()
        s.lathe([(2.1, -0.5), (2.1, 0.42), (1.75, 0.42), (1.75, 0.1)], "stone", placed(x, y, z), 28, False)
        s.object("around the tree", mats)
        return
    o = conifer("great", high, wide, 78, 16, 18, 34, 3, 0.40 if day == "winter" else 0.03, "needles" if day == "winter" else "needles2", 0.62)
    bpy.context.scene.collection.objects.link(o)
    o.location = (x, y, z)
    if day == "winter":
        return  # Only snow is on it then.
    s = Soup()
    # Lights wind around it, with balls in between.
    turns, n = 19, 1250
    t = (np.arange(n) + 0.5) / n
    t = 1 - np.sqrt(1 - t * 0.985)  # As many for each part of its surface.
    a = t * turns * 2 * math.pi
    r = wide * (1 - t) ** 0.88 * (0.93 + 0.10 * np.random.default_rng(4).random(n)) + 0.05
    zz = high * (0.055 + 0.93 * t) - 0.36 * r * (1 - t) + np.random.default_rng(5).normal(0, 0.10, n) + 0.10 * np.sin(a * 5.3)
    for i in range(n):
        bulbs[i % 4 if MANY else 3].append((x + r[i] * math.cos(a[i]), y + r[i] * math.sin(a[i]), z + zz[i]))
    r2 = np.random.default_rng(8)
    for i in range(230):
        u = 1 - math.sqrt(1 - 0.94 * (i + 0.5) / 230)
        b = i * 2.39996
        q = wide * (1 - u) ** 0.88 * r2.uniform(0.86, 0.99)
        s.ball((x + q * math.cos(b), y + q * math.sin(b), z + high * (0.055 + 0.93 * u) - 0.40 * q * (1 - u) - 0.14), r2.uniform(0.13, 0.21), f"ball{r2.integers(3) if day == 'christmas' else 1 + r2.integers(2)}", None, 2)
    # A star of ten faces on each side.
    p = []
    for k in range(10):
        b, q = k / 10 * 2 * math.pi, 0.95 if k % 2 == 0 else 0.40
        p.append((q * math.sin(b), 0, q * math.cos(b)))
    v = np.array(p + [(0, -0.22, 0), (0, 0.22, 0)]) + [x, y, z + high + 0.55]
    s.add(v, [[k, (k + 1) % 10, 10] for k in range(10)] + [[(k + 1) % 10, k, 11] for k in range(10)], "star")
    s.lathe([(1.5, -0.4), (1.5, 0.42), (1.28, 0.55), (0, 0.6)], "planks", placed(x, y, z), 24, False)
    s.object("dress", mats)


# ---- What stands around ----

def lamp_post(x, y, s):
    z = float(ground(x, y))
    at = placed(x, y, z)
    s.lathe([(0.20, -0.3), (0.20, 0.25), (0.11, 0.45), (0.07, 0.6), (0.055, 3.1), (0.09, 3.2), (0.05, 3.3), (0.16, 3.42)], "iron", at, 10)
    s.lathe([(0.10, 3.46), (0.155, 3.80), (0.10, 3.84)], "lantern", at, 6, False)
    for k in range(6):
        a = k / 6 * 2 * math.pi
        s.tube([[0.14 * math.cos(a), 0.14 * math.sin(a), 3.42], [0.215 * math.cos(a), 0.215 * math.sin(a), 3.95]], 0.014, "iron", at, 4)
    s.lathe([(0.27, 3.93), (0.20, 4.06), (0.05, 4.22), (0.0, 4.36)], "iron", at, 6, False)
    if SNOW:
        s.ball((0, 0, 4.06), 0.24, "snow", at, 2, 0.62)
        s.ball((0, 0, 0.02), 0.42, "snow", at, 2, 0.45)


def stall(x, y, turned, k, s):
    """A hut of the market, open to the front."""
    z = float(ground(x, y))
    at = placed(x, y, z, turned)
    w, d, h = 1.65, 1.15, 2.35
    s.box((-w, d - 0.06, 0), (w, d, h), "planks", at)
    for q in (-1, 1):
        s.box((q * w - 0.05, -d, 0), (q * w + 0.05, d, h), "planks", at)
        s.box((q * w - 0.09, -d - 0.05, 0), (q * w + 0.09, -d + 0.12, h), "timber", at)
    s.box((-w, -d - 0.02, 0), (w, -d + 0.05, 0.95), "planks", at)
    s.box((-w - 0.1, -d - 0.38, 0.95), (w + 0.1, -d + 0.20, 1.03), "timber", at)
    # The goods: small things in rows, and more on a shelf behind.
    for i in range(16):
        q = (i + 0.5) / 16 * 2 * w - w
        s.ball((q, -d - 0.10 + 0.14 * (i % 2), 1.10), 0.075, f"ball{i % 3}", at, 1)
        s.box((q - 0.07, d - 0.45, 1.45), (q + 0.07, d - 0.30, 1.45 + 0.12 + 0.16 * ((i * 7) % 5) / 5), ("cloth0", "cloth1", "shutter0", "gold")[(i * 3 + k) % 4], at)
    s.box((-w, d - 0.5, 1.38), (w, d - 0.05, 1.44), "timber", at)
    for q in (-0.8, 0.8):
        s.ball((q, -0.2, h - 0.25), 0.11, "inside", at, 1)
    # Its roof, and the striped cloth at its front.
    a, r = w + 0.35, 0.95
    for e in (-1, 1):
        s.add([[0, -d - 0.5, h + r], [e * a, -d - 0.5, h], [e * a, d + 0.2, h], [0, d + 0.2, h + r]], [[0, 1, 2, 3]], "planks", False, at)
    s.add([[-w, -d, h], [w, -d, h], [0, -d, h + r * 0.9]], [[0, 1, 2]], "planks", False, at)
    n = 14
    for i in range(n):
        x0, x1 = -a + 2 * a * i / n, -a + 2 * a * (i + 1) / n
        m = (x0 + x1) / 2
        s.add([[x0, -d - 0.52, h + 0.02], [x1, -d - 0.52, h + 0.02], [x1, -d - 0.60, h - 0.24], [m, -d - 0.62, h - 0.34], [x0, -d - 0.60, h - 0.24]], [[0, 1, 2, 4], [4, 2, 3, 3]][:1], f"cloth{(i + 0) % 2}", False, at)
        s.add([[x0, -d - 0.60, h - 0.24], [x1, -d - 0.60, h - 0.24], [m, -d - 0.62, h - 0.36]], [[0, 1, 2]], f"cloth{i % 2}", False, at)
    if SNOW:
        roof_snow(s, a, (2 * d + 0.7) / 2, r, h + 0.02, lambda v: at(v + [0, -0.15, 0]), 0.26)
    string(at(np.array([[-a, -d - 0.58, h], [0, -d - 0.58, h + r], [a, -d - 0.58, h]], float)), 0.30, s)


# ---- What only some days have ----

def egg(s, c, r, k, at=None):
    v, f = ICO[2]
    v = v * [1, 1, 1.32] * (1 - 0.13 * v[:, 2:3]) * r + np.asarray(c)
    s.add(v, f, f"egg{k % 5}", True, at)
    # A painted band, and dots.
    a = np.arange(14) / 14 * 6.283
    s.tube(np.stack([c[0] + r * 1.0 * np.cos(np.append(a, 0)), c[1] + r * 1.0 * np.sin(np.append(a, 0)), np.full(15, c[2])], 1), r * 0.10, "white", at, 5)
    for b in a[::2]:
        for h, w in ((0.62, 0.80), (-0.62, 0.90)):
            s.ball((c[0] + r * w * 0.98 * math.cos(b), c[1] + r * w * 0.98 * math.sin(b), c[2] + r * h), r * 0.11, f"egg{(k + 2) % 5}", at, 0)


def lantern(s, x, y, z, r):
    """Red paper over hoops, with gold at both ends and a tassel."""
    h = np.linspace(-0.82, 0.82, 11)
    s.lathe([(r * math.sqrt(1 - q * q) * (1.0 + 0.025 * (i % 2)), q * r * 0.92) for i, q in enumerate(h)], "paper", None, 16, True, (x, y, z))
    for e in (-1, 1):
        s.lathe([(0, e * r * 0.72), (r * 0.60, e * r * 0.74), (r * 0.60, e * r * 0.92), (0, e * r * 0.92)][::e], "gold", None, 14, False, (x, y, z))
    s.tube([[x, y, z - r * 0.9], [x, y, z - r * 1.2], [x, y, z - r * 2.3]], [0.012, r * 0.13, r * 0.10], "silk", None, 6)
    s.tube([[x, y, z + r * 0.9], [x, y, z + r * 1.7]], 0.008, "iron", None, 4)


def pumpkin(s, x, y, r, face=False, z=None, turned=0.0):
    z = float(ground(x, y)) if z is None else z
    at = placed(x, y, z + r * 0.70, turned)
    n, m = 60, 26
    a, b = np.meshgrid(np.linspace(0, 2 * math.pi, n), np.linspace(-math.pi / 2, math.pi / 2, m), indexing="ij")
    rib = 1 - 0.11 * np.abs(np.cos(a * 5)) ** 3.5 * np.cos(b) ** 0.5
    q = np.cos(b) ** 0.72 * rib * r
    top = np.sin(b) * 0.76 * r * (1 - 0.22 * np.exp(-(np.cos(b) / 0.33) ** 2))
    p = np.stack([q * np.cos(a), q * np.sin(a), top], -1)
    s.grid(p, "pumpkin", True, at)
    s.tube([[0, 0, r * 0.52], [r * 0.03, 0, r * 0.76], [r * 0.16, 0, r * 0.95]], [r * 0.15, r * 0.085, r * 0.10], "leafy" if False else "bark", at, 7)
    if face:
        # Eyes, nose and a mouth with teeth, a hand's breadth in front of its skin and bent like it.
        def bent(xy):
            xy = np.asarray(xy, float) * r
            return np.stack([xy[:, 0], -np.sqrt(np.maximum((r * 1.0) ** 2 - xy[:, 0] ** 2 - (xy[:, 1] * 1.05) ** 2, 0.02)), xy[:, 1]], 1)
        for q in (-1, 1):
            s.add(bent([[q * 0.16, 0.14], [q * 0.50, 0.14], [q * 0.33, 0.43]]), [[0, 1, 2] if q > 0 else [1, 0, 2]], "face", False, at)
        s.add(bent([[-0.08, 0.0], [0.08, 0.0], [0, 0.14]]), [[0, 1, 2]], "face", False, at)
        u = np.linspace(-0.60, 0.60, 13)
        up, low = -0.17 + 0.22 * (u / 0.6) ** 2, -0.42 + 0.44 * (u / 0.6) ** 2
        up = np.where(np.arange(13) % 4 == 2, up - 0.13, up)
        low = np.where(np.arange(13) % 4 == 0, low + 0.10, low)
        v = np.concatenate([bent(np.stack([u, low], 1)), bent(np.stack([u, np.maximum(up, low + 0.01)], 1))])
        i = np.arange(12)
        s.add(v, np.stack([i, i + 1, i + 14, i + 13], 1), "face", False, at)


def bale(s, x, y, turned, z=None, rolled=False):
    z = float(ground(x, y)) if z is None else z
    at = placed(x, y, z, turned)
    r = np.random.default_rng(int(abs(x * 100)))
    if rolled:
        n = 30
        s.lathe([(0, -0.62), (0.70, -0.62), (0.76, -0.55), (0.76, 0.55), (0.70, 0.62), (0, 0.62)], "straw", lambda v: at(np.stack([v[:, 0], v[:, 2], v[:, 1] + 0.74], 1)), n)
        c = np.stack([0.77 * np.cos(q := r.uniform(0, 6.28, 900)), r.uniform(-0.6, 0.6, 900), 0.74 + 0.77 * np.sin(q)], 1)
    else:
        s.box((-0.62, -0.36, 0), (0.62, 0.36, 0.66), "straw", at)
        c = np.stack([r.uniform(-0.63, 0.63, 700), np.where(r.random(700) < 0.5, -0.37, r.uniform(-0.36, 0.36, 700)), r.uniform(0.02, 0.68, 700)], 1)
        c[:, 2] = np.where(c[:, 1] > -0.365, 0.67, c[:, 2])
    leaves(s, c, 0.15, "straw", r, at)


def bunting(points, s, every=0.62):
    p = np.asarray(points, float)
    d = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))])
    s.tube(p, 0.014, "white", None, 4)
    r = np.random.default_rng(int(d[-1] * 100))
    for k, w in enumerate(np.arange(0.2, d[-1] - every, every)):
        a, b = (np.array([np.interp(q, d, p[:, i]) for i in range(3)]) for q in (w, w + every * 0.80))
        tip = (a + b) / 2 - [0, 0, 0.56] + [r.normal(0, 0.04), r.normal(-0.06, 0.09), 0]
        u, v = np.meshgrid(np.linspace(0, 1, 5), np.linspace(0, 1, 5), indexing="ij")
        q = (a * (1 - u[..., None]) + b * u[..., None]) * (1 - v[..., None]) + tip * v[..., None]
        q[..., 1] += 0.05 * np.sin(u * 5 + k) * v
        s.grid(q, f"flag{k % 3}", True)


def heart(s, x, y, z, r, mat, turned=0.0):
    t = np.linspace(0, 2 * math.pi, 40)[:-1]
    hx, hz = 16 * np.sin(t) ** 3 / 17, (13 * np.cos(t) - 5 * np.cos(2 * t) - 2 * np.cos(3 * t) - np.cos(4 * t)) / 17
    at = placed(x, y, z, turned)
    rows = [np.stack([hx * k * r, np.full(39, e * r * 0.34 * math.sqrt(max(0, 1 - k * k))), hz * k * r], 1) for e, k in ((-1, 0.0), (-1, 0.45), (-1, 0.8), (-1, 0.96), (0, 1.0), (1, 0.96), (1, 0.8), (1, 0.45), (1, 0.0))]
    s.grid(np.stack([np.concatenate([q, q[:1]]) for q in rows]), mat, True, at)


def meadow():
    """Blades of grass, flowers in patches, and what fell from the trees."""
    r = np.random.default_rng(21)
    n = 1_500_000
    y = 34 + 58 * r.random(n) ** 1.9
    x = r.uniform(-1, 1, n) * (y * 0.62 + 4)
    keep = r.random(n) > trodden(x, y) * 1.4 + 0.25 * noise(x / 3, y / 3)
    e = np.hypot((x - POND[0]) / POND[2], (y - POND[1]) / POND[3])
    keep &= (e > 1.04) & (np.hypot(x - TREE[0], y - TREE[1]) > 2.1)
    x, y = x[keep], y[keep]
    n = len(x)
    z = ground(x, y)
    tall = 0.13 + 0.17 * fbm(x / 2.2, y / 2.2 + 7, 3) * r.uniform(0.5, 1.6, n)
    near = np.hypot((x - POND[0]) / POND[2], (y - POND[1]) / POND[3])
    tall *= 1 + 1.6 * smooth(1.35, 1.10, near) * (r.random(n) < 0.35)  # Higher at the water.
    a, lean = r.uniform(0, 6.28, n), r.uniform(0.1, 0.8, n) * tall
    c, w = np.stack([np.cos(a), np.sin(a), np.zeros(n)], 1), np.stack([-np.sin(a), np.cos(a), np.zeros(n)], 1) * (0.012 + 0.00022 * y)[:, None]
    p = np.stack([x, y, z - 0.02], 1)
    mid = p + c * (lean * 0.35)[:, None] + [0, 0, 1] * (tall * 0.6)[:, None]
    tip = p + c * lean[:, None] + [0, 0, 1] * tall[:, None]
    s = Soup()
    v = np.stack([p - w, p + w, mid + w * 0.7, mid - w * 0.7, tip], 1).reshape(-1, 3)
    i = np.arange(n)[:, None] * 5
    s.add(v, np.concatenate([i + [0, 1, 2], i + [0, 2, 3], i + [3, 2, 4]]), "grass")
    s.object("grass", mats)
    s = Soup()

    def open_(x, y, more=0.0):
        e = np.hypot((x - POND[0]) / POND[2], (y - POND[1]) / POND[3])
        return (trodden(x, y) < 0.25 + more) & (e > 1.08) & (np.hypot(x - TREE[0], y - TREE[1]) > 2.3)
    if LOOK.get("flowers"):
        m = int(26000 * LOOK["flowers"])
        y = 35 + 45 * r.random(m) ** 1.7
        x = r.uniform(-1, 1, m) * (y * 0.62 + 3)
        patch = fbm(x / 5.5 + 11, y / 4.0, 3)
        ok = open_(x, y) & (patch + 0.22 * r.random(m) > 0.57)
        x, y = x[ok], y[ok]
        z, kind = ground(x, y), np.floor(noise(x / 7 + 31, y / 5) * 7 + r.random(len(x)) * 0.9).astype(int) % 5
        if day == "stpatricks":
            kind = np.where(r.random(len(x)) < 0.8, 3, 2)
        h, v0 = r.uniform(0.16, 0.36, len(x)), ICO[0]
        for k in range(5):
            o = np.flatnonzero(kind == k)
            if len(o):
                size = r.uniform(0.030, 0.062, len(o))
                c = np.stack([x[o], y[o], z[o] + h[o]], 1)
                s.add((c[:, None] + v0[0][None] * size[:, None, None] * [1, 1, 0.95]).reshape(-1, 3), (v0[1][None] + np.arange(len(o))[:, None, None] * len(v0[0])).reshape(-1, 3), f"petal{k}")
                w = np.array([0.012, 0, 0])
                s.add(np.stack([c - [0, 0, 0.36] - w, c - [0, 0, 0.36] + w, c], 1).reshape(-1, 3), np.arange(len(o) * 3).reshape(-1, 3), "leafy")
    fallen = {"golden": "golden", "russet": "russet", "blossom": "blossom", "rosy": "rosy"}.get(LOOK.get("leaf") or "golden")
    if fallen:
        m = int(150000 * LOOK.get("litter", 0.25))
        y = 34 + 55 * r.random(m) ** 1.6
        x = r.uniform(-1, 1, m) * (y * 0.62 + 3)
        q = m // 3  # Many lie under the great tree.
        b, d = r.uniform(0, 6.28, q), 8.5 * np.sqrt(r.random(q))
        x[:q], y[:q] = TREE[0] + d * np.cos(b), TREE[1] + d * np.sin(b)
        ok = (np.hypot((x - POND[0]) / POND[2], (y - POND[1]) / POND[3]) > 1.03) & (r.random(m) < (0.35 + fbm(x / 3, y / 3, 3)))
        x, y = x[ok], y[ok]
        c = np.stack([x, y, ground(x, y) + r.uniform(0.02, 0.10, len(x))], 1)
        o = r.random(len(x)) < 0.35
        size = 0.17 if LOOK.get("litter") else 0.10
        leaves(s, c[~o], size, fallen, r)
        leaves(s, c[o], size, "golden" if fallen == "russet" else "russet" if fallen == "golden" else fallen, r)
        # And some float on the pond.
        m = 260
        b, d = r.uniform(0, 6.28, m), np.sqrt(r.random(m)) * 0.95
        c = np.stack([POND[0] + d * np.cos(b) * POND[2], POND[1] + d * np.sin(b) * POND[3], np.full(m, -0.40)], 1)
        leaves(s, c, size, fallen, r)
    # Reeds stand in the water at its far side.
    for b in np.concatenate([r.normal(2.4, 0.16, 70), r.normal(0.5, 0.12, 45)]):
        x, y = POND[0] + 0.98 * math.cos(b) * POND[2] * r.uniform(0.93, 1.03), POND[1] + math.sin(b) * POND[3] * r.uniform(0.92, 1.04)
        h = r.uniform(0.8, 1.7)
        dx = r.normal(0, 0.12)
        s.tube([[x, y, -0.6], [x + dx * 0.4, y, h * 0.5 - 0.4], [x + dx, y, h - 0.4]], [0.018, 0.015, 0.006], "grass", None, 4)
        if r.random() < 0.3:
            s.tube([[x + dx, y, h - 0.55], [x + dx, y, h - 0.25]], 0.035, "timber", None, 6)
    s.object("meadow", mats)


def dressed(s):
    """Things of the day in the square."""
    r = np.random.default_rng(6)
    if has("pumpkins") or has("lanternfaces"):
        face = has("lanternfaces")
        spots = [(5.0, 57.0, 0.62), (6.2, 56.2, 0.44), (4.2, 56.0, 0.36), (-6.6, 60.6, 0.42), (-7.2, 59.8, 0.55), (-4.5, 51.2, 0.40), (3.9, 61.2, 0.46), (22.4, 60.0, 0.52), (23.4, 59.4, 0.38), (-9.3, 47.0, 0.62), (-10.6, 47.2, 0.44), (-8.2, 46.2, 0.38),
                 (1.0, 45.6, 0.66), (2.1, 45.0, 0.46), (0.1, 44.9, 0.36), (-12.0, 60.0, 0.45), (-15.0, 60.4, 0.40), (9.4, 57.6, 0.50), (17.8, 57.4, 0.46), (-4.6, 69.8, 0.50), (-10.4, 69.6, 0.46), (3.0, 79, 0.5), (26.0, 53.0, 0.55), (-21.5, 47.5, 0.50)]
        for k, (x, y, q) in enumerate(spots):
            pumpkin(s, x, y, q, face and k % 4 != 2, turned=-0.35 * x / 20 + r.normal(0, 0.2))
        for k in range(9):  # On the counters of the market.
            x, y, a = [(5.2, 63.4, 0.5), (20.0, 65.6, -0.35), (-9.5, 62.2, 0.35)][k // 3]
            c = placed(x, y, 0, a)(np.array([[-1.0 + (k % 3), -1.32, 0]]))[0]
            pumpkin(s, c[0], c[1], 0.21, False, float(ground(x, y)) + 1.03, a)
    if has("hay"):
        for x, y, a, rolled in ((-9.8, 48.3, 0.25, False), (-11.1, 48.6, 0.05, False), (3.9, 58.0, -0.4, False), (-16.5, 46.0, 0.9, True), (-19.5, 50.5, 0.5, True), (24.6, 56.6, 0.3, False)):
            bale(s, x, y, a, None, rolled)
        bale(s, -10.4, 48.45, 0.16, float(ground(-10.4, 48.4)) + 0.66)
        for k in range(26):  # Maize, bound together at the posts.
            x, y = ((-5.4, 52), (3.2, 57.2), (-5.8, 63))[k % 3]
            a, q = r.uniform(0, 6.28), float(ground(x, y))
            s.tube([[x + 0.42 * math.cos(a), y + 0.42 * math.sin(a), q], [x + 0.10 * math.cos(a), y + 0.10 * math.sin(a), q + 1.3], [x + 0.36 * math.cos(a), y + 0.36 * math.sin(a), q + 2.3]], [0.028, 0.02, 0.008], "straw", None, 5)
            leaves(s, np.stack([x + r.normal(0, 0.22, 26), y + r.normal(0, 0.22, 26), q + r.uniform(0.5, 2.3, 26)], 1), 0.42, "straw", r)
    if has("eggs"):
        k = 0
        while k < 46:
            y = r.uniform(40, 60)
            x = r.uniform(-15, 9)
            if trodden(x, y) > 0.2 or math.hypot((x - POND[0]) / POND[2], (y - POND[1]) / POND[3]) < 1.15:
                continue
            q = r.uniform(0.17, 0.30)
            egg(s, (x, y, float(ground(x, y)) + q * 1.15), q, k)
            k += 1
    if has("gold"):
        x, y = 5.4, 56.6
        z = float(ground(x, y))
        s.lathe([(0.0, 0.05), (0.55, 0.10), (0.92, 0.45), (0.98, 0.85), (0.78, 1.18), (0.74, 1.24), (0.90, 1.32), (0.90, 1.40), (0.70, 1.40), (0.66, 1.15), (0, 1.12)], "iron", None, 36, True, (x, y, z))
        for k in range(330):
            a, q = r.uniform(0, 6.28), 0.80 * math.sqrt(r.random())
            c = np.array([x + q * math.cos(a), y + q * math.sin(a), z + 1.22 + 0.50 * (1 - (q / 0.8) ** 2) + r.uniform(0, 0.05)])
            if k > 290:
                q = r.uniform(1.0, 1.9)
                c = np.array([x + q * math.cos(a), y + q * math.sin(a), float(ground(x + q * math.cos(a), y + q * math.sin(a))) + 0.10])
            m = placed(0, 0, 0, a)
            t = r.uniform(-0.6, 0.6)
            s.lathe([(0, -0.014), (0.105, -0.014), (0.105, 0.014), (0, 0.014)], "gold", lambda v, c=c, t=t, m=m: m(np.stack([v[:, 0], v[:, 1] * math.cos(t) - v[:, 2] * math.sin(t), v[:, 1] * math.sin(t) + v[:, 2] * math.cos(t)], 1)) + c, 14, False)
    if has("hearts"):
        for x, y, z, q, a in ((-8.4, 47.8, 2.3, 0.60, 0.1), (-7.4, 47.6, 3.0, 0.50, -0.2), (-9.3, 47.9, 3.1, 0.52, 0.3), (-8.3, 47.7, 3.9, 0.56, 0.0), (5.4, 57.0, 2.9, 0.50, 0.1), (6.2, 56.8, 3.6, 0.42, -0.2), (-6.3, 62.4, 3.0, 0.46, 0.2), (-7.1, 62.5, 3.7, 0.50, 0.0)):
            g = float(ground(x, y))
            heart(s, x, y, g + z, q, "egg0" if q in (0.50, 0.42) else "silk", a)
            s.tube(hang((x, y, g + z - q * 1.0), (5.6 if x > 0 else -8.3 if y < 50 else -6.6, 57.0 if x > 0 else 47.8 if y < 50 else 62.4, g + 0.1), -0.05, 8), 0.009, "white", None, 4)


def snowman(x, y, s):
    z = float(ground(x, y))
    at = placed(x, y, z, 0.25)
    for c, r in ((0.42, 0.62), (1.25, 0.45), (1.88, 0.31)):
        s.ball((0, 0, c), r, "snow", at, 3, 0.95)
    s.lathe([(0.40, 2.08), (0.40, 2.12), (0.245, 2.12), (0.225, 2.52), (0, 2.52)], "coal", at, 20, False)
    s.lathe([(0.25, 2.13), (0.25, 2.21)], "cloth0", at, 20)
    for q in (-0.10, 0.10):
        s.ball((q, -0.285, 1.95), 0.035, "coal", at, 1)
    for k in range(4):
        s.ball((0, -0.44 + 0.02 * k, 1.08 + 0.14 * k), 0.04, "coal", at, 1)
    v = np.array([[0.045 * math.cos(b), -0.29, 1.87 + 0.045 * math.sin(b)] for b in np.arange(8) / 8 * 6.283] + [[0.02, -0.66, 1.84]])
    s.add(v, [[(k + 1) % 8, k, 8] for k in range(8)], "carrot", True, at)
    a = np.linspace(0, 2 * math.pi, 30)
    s.tube(np.stack([0.33 * np.cos(a), 0.33 * np.sin(a), 1.62 + 0.03 * np.sin(a * 2)], 1), 0.085, "cloth0", at, 8)
    s.box((0.12, -0.50, 1.05), (0.30, -0.40, 1.62), "cloth0", at)
    for q in (-1, 1):
        s.tube([[q * 0.36, 0, 1.35], [q * 0.75, -0.05, 1.60], [q * 1.05, -0.05, 1.95]], [0.03, 0.022, 0.012], "bark", at, 5)
        s.tube([[q * 0.86, -0.05, 1.70], [q * 1.10, -0.10, 1.75]], [0.016, 0.009], "bark", at, 5)


def fence(points, s):
    p = np.asarray(points, float)
    d = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))])
    n = int(d[-1] / 1.7)
    at = [(np.interp(k * 1.7, d, p[:, 0]), np.interp(k * 1.7, d, p[:, 1])) for k in range(n + 1)]
    tops = []
    for x, y in at:
        z = float(ground(x, y))
        s.box((x - 0.07, y - 0.07, z - 0.4), (x + 0.07, y + 0.07, z + 1.05), "timber")
        if SNOW:
            s.ball((x, y, z + 1.07), 0.125, "snow", None, 2, 0.75)
        tops.append((x, y, z))
    for (x0, y0, z0), (x1, y1, z1) in zip(tops, tops[1:]):
        for h in (0.45, 0.85):
            s.tube([[x0, y0, z0 + h], [x1, y1, z1 + h]], 0.045, "timber", None, 6)
            if SNOW:
                t = np.linspace(0.05, 0.95, 9)[:, None]
                q = np.array([[x0, y0, z0 + h + 0.055]]) * (1 - t) + np.array([[x1, y1, z1 + h + 0.055]]) * t
                s.tube(q, 0.05 * np.sin(np.linspace(0.3, 2.84, 9)) ** 0.5 + 0.012, "snow", None, 6)


clock = []


def town():
    global rng
    own = np.random.default_rng(12)
    front = [  # x, y, wide, deep, floors, turned, look, pointed side to the front
        (-27.5, 60, 9.0, 9, 2, 0.34, 0, True), (-17.2, 66.5, 8.4, 9, 2, 0.22, 1, False), (-7.6, 75, 7.6, 9, 3, 0.10, 3, True),
        (25.4, 74, 8.6, 9, 2, -0.20, 4, True), (35.0, 67, 9.0, 9, 2, -0.36, 1, True), (16.0, 83.5, 8.0, 9, 3, -0.08, 2, True), (7.3, 86, 7.0, 8, 2, 0.0, 0, False),
        (-38, 66, 9.0, 9, 2, 0.4, 2, True), (45, 74, 9.0, 9, 2, -0.42, 3, False)]
    for h in front:
        house(*h)
        taken.append((h[0], h[1], 6.6))
    taken.extend([(0.5, 104, 9), (0.5, 116, 9), (*TREE, 7), (POND[0], POND[1], 12)])
    church(0.5, 106)
    n = 0
    for _ in range(4000):
        rng = own
        y = 80 + 105 * rng.random() ** 0.9
        x = rng.uniform(-1, 1) * (y * 0.60 + 4)
        if n > 46 or abs(x - float(street(y))) < 7 and y < 104 or not free(x, y, 5.6 + 0.012 * y):
            continue
        house(x, y, rng.uniform(6.6, 8.8), rng.uniform(7, 9), 1 + int(rng.random() < 0.62), -0.008 * x + rng.normal(0, 0.16), int(rng.integers(6)), rng.random() < 0.6, rng.random() < 0.65, y < 105)
        taken.append((x, y, 5.6))
        n += 1
    say("houses", n + len(front))
    s = Soup()
    posts = [(-5.4, 52), (-5.8, 63), (3.2, 57.2), (3.4, 69), (22.2, 58.4), (21.4, 68), (-1.0, 79), (5.2, 79.5), (-3.8, 91), (24.5, 49), (-11.5, 57)]
    for x, y in posts:
        lamp_post(x, y, s)
    for k, (x, y, a) in enumerate([(5.2, 63.4, 0.5), (7.6, 68.0, 0.25), (20.0, 65.6, -0.35), (23.2, 62.6, -0.6), (-9.5, 62.2, 0.35)]):
        stall(x, y, a, k, s)
    if SNOW:
        snowman(5.7, 56.6, s)
    dressed(s)
    fence([(-13, 47), (-7.5, 48.5), (-6.4, 45)], s)
    fence([(27, 55.5), (31, 53), (36, 52)], s)
    # Lights across the street and over the square, from house to house and to masts.
    up = lambda x, y, z: (x, y, float(ground(x, y)) + z)
    for a, b, sag in ((up(-13.4, 62.4, 5.6), up(3.4, 60.2, 6.0), 1.2), (up(-11, 70.5, 6.2), up(3.4, 69, 6.0), 1.0), (up(3.4, 60.2, 6.0), up(3.4, 69, 6.0), 0.6), (up(3.4, 69, 6.0), up(13.0, 78.8, 7.2), 1.1), (up(21.8, 57.0, 6.0), up(22.2, 69.4, 6.2), 0.9), (up(-4.4, 80, 7.0), up(5.0, 81.3, 5.2), 0.8)):
        line = hang(a, b, sag)
        ropes.append(line)
        if has("strings"):
            string(line, 0.42, s)
        if has("bunting"):
            bunting(line - [0, 0, 0.35 if has("strings") else 0], s)
        if has("lanterns"):
            for w in np.linspace(0.08, 0.92, max(3, round(math.dist(a, b) / 1.9))):
                lantern(s, *(line[round(w * (len(line) - 1))] - [0, 0, 0.62]), 0.36)
        if has("hearts"):
            for w in np.linspace(0.12, 0.88, 5):
                q = line[round(w * (len(line) - 1))]
                heart(s, q[0], q[1], q[2] - 0.55, 0.26, "silk")
    for x, y in ((3.4, 60.2), (3.4, 69), (21.8, 57.0)):
        z = float(ground(x, y))
        s.tube([[x, y, z - 0.3], [x, y, z + 6.2]], 0.065, "timber")
        if SNOW:
            s.ball((x, y, z + 6.2), 0.12, "snow", None, 2, 0.8)
    s.object("around", mats)


def land():
    s = Soup()
    # Finer near the camera: rows get further apart, and each is as wide as what can be seen there.
    n, m = 1050, 1300
    y = 30 * (560 / 30) ** np.linspace(0, 1, n)
    u = np.linspace(-1, 1, m)
    yy, uu = np.meshgrid(y, u, indexing="ij")
    xx = uu * (yy * 0.66 + 6)
    s.grid(np.stack([xx, yy, ground(xx, yy)], -1), "ground")
    o = s.object("ground", mats)
    a = o.data.attributes.new("trodden", "FLOAT", "POINT")
    a.data.foreach_set("value", trodden(xx, yy).reshape(-1).astype(np.float32))
    s = Soup()
    px, py, rx, ry = POND
    t = np.linspace(-1.35, 1.35, 60)
    a, b = np.meshgrid(t, t, indexing="ij")
    s.grid(np.stack([px + a * rx, py + b * ry, np.full_like(a, -0.42)], -1)[:, ::-1], "water")
    s.object("water", mats)
    # The mountains, some two kilometres away.
    h = np.load(work / "mountains.npy")
    n, m = h.shape
    j, i = np.meshgrid(np.arange(m), np.arange(n))
    x, y = (j - m / 2) * 3.4, 900 + i * 3.4
    away = (y - 900) / (n * 3.4)
    tall = 0.70 * (0.30 + 0.95 * smooth(0.0, 0.55, away)) * (0.72 + 0.30 * np.abs(x / 1400) ** 0.8)
    s = Soup()
    s.grid(np.stack([x, y, h * tall - 60], -1), "mountain")
    s.object("mountains", mats)


def lights_up():
    for g in range(4):
        s = Soup()
        v, f = ICO[1]
        p = np.array(bulbs[g])
        if len(p):
            s.add((p[:, None] + v[None] * [0.052, 0.052, 0.072]).reshape(-1, 3), (f[None] + np.arange(len(p))[:, None, None] * len(v)).reshape(-1, 3), f"bulb{g}", True)
            s.object(f"bulbs{g}", mats)
    say("bulbs", sum(map(len, bulbs)))


SKY = {"christmas": dict(top=(0.010, 0.026, 0.085), low=(0.085, 0.130, 0.235), moon=(0.62, 0.76, 1.0), power=0.55, high=30, side=52),
       "newyear": dict(top=(0.004, 0.008, 0.034), low=(0.040, 0.050, 0.125), moon=(0.62, 0.72, 1.0), power=0.30, high=34, side=52),
       "winter": dict(top=(0.022, 0.060, 0.185), low=(0.235, 0.215, 0.285), moon=(1.0, 0.52, 0.30), power=1.25, high=13, side=118),
       "spring": dict(top=(0.090, 0.200, 0.520), low=(0.420, 0.520, 0.640), moon=(1.0, 0.86, 0.66), power=3.2, high=34, side=122),
       "summer": dict(top=(0.062, 0.115, 0.330), low=(0.500, 0.310, 0.290), moon=(1.0, 0.50, 0.22), power=2.6, high=14, side=-116, fill=1.7),
       "autumn": dict(top=(0.080, 0.150, 0.340), low=(0.420, 0.350, 0.300), moon=(1.0, 0.66, 0.34), power=3.0, high=19, side=118),
       "lunarnewyear": dict(top=(0.014, 0.012, 0.055), low=(0.150, 0.050, 0.095), moon=(0.70, 0.62, 0.95), power=0.60, high=34, side=52, fill=1.8),
       "valentines": dict(top=(0.070, 0.065, 0.225), low=(0.400, 0.185, 0.260), moon=(1.0, 0.50, 0.42), power=1.6, high=15, side=-120, fill=1.7),
       "stpatricks": dict(top=(0.080, 0.170, 0.400), low=(0.370, 0.470, 0.520), moon=(1.0, 0.88, 0.66), power=3.0, high=30, side=140),
       "easter": dict(top=(0.090, 0.200, 0.520), low=(0.480, 0.500, 0.560), moon=(1.0, 0.80, 0.58), power=3.2, high=24, side=118),
       "independence": dict(top=(0.008, 0.015, 0.060), low=(0.060, 0.085, 0.195), moon=(0.62, 0.72, 1.0), power=0.50, high=34, side=52, fill=1.9),
       "halloween": dict(top=(0.030, 0.017, 0.080), low=(0.290, 0.105, 0.070), moon=(0.90, 0.70, 0.55), power=0.85, high=26, side=44, fill=1.5),
       "thanksgiving": dict(top=(0.062, 0.088, 0.250), low=(0.480, 0.275, 0.170), moon=(1.0, 0.50, 0.20), power=2.7, high=14, side=-116, fill=1.6)}
flashes = []


def sky():
    k = SKY[day]
    w = bpy.data.worlds.new("sky")
    bpy.context.scene.world = w
    w.use_nodes = True
    t = w.node_tree
    t.nodes.clear()
    out = t.nodes.new("ShaderNodeOutputWorld")
    z = node(t, "SeparateXYZ", Vector=t.nodes.new("ShaderNodeTexCoord").outputs["Generated"]).outputs[2]
    k0 = math_(t, "POWER", math_(t, "SUBTRACT", 1.0, node(t, "Clamp", Value=z).outputs[0]), 3.2)
    b = node(t, "Background", Color=mixed(t, k0, k["top"], k["low"]), Strength=1.0)
    t.links.new(b.outputs[0], out.inputs[0])
    l = bpy.data.lights.new("moon", "SUN")
    l.color, l.energy, l.angle = k["moon"], k["power"], math.radians(1.6)
    o = bpy.data.objects.new("moon", l)
    # side: 0 is behind the town, 90 to the right.
    a, h = math.radians(k["side"]), math.radians(k["high"])
    to = np.array([math.sin(a) * math.cos(h), math.cos(a) * math.cos(h), math.sin(h)])
    import mathutils
    o.rotation_euler = mathutils.Vector(to).to_track_quat("Z", "Y").to_euler()
    bpy.context.scene.collection.objects.link(o)
    if day in ("newyear", "lunarnewyear", "independence"):  # What fireworks throw on the town: from the left, the middle and the right, each in a colour of its own.
        for i, at in enumerate([(-75, 125, 115), (5, 150, 125), (80, 125, 115)]):
            f = bpy.data.lights.new("flash", "POINT")
            f.shadow_soft_size, f.color = 7, [1.0 if j == i else 0.0 for j in range(3)]
            p = bpy.data.objects.new("flash", f)
            p.location = at
            bpy.context.scene.collection.objects.link(p)
            flashes.append(f)
    return b.inputs["Strength"], l, k["power"]


def camera():
    s = bpy.context.scene
    c = bpy.data.cameras.new("eye")
    o = bpy.data.objects.new("eye", c)
    s.collection.objects.link(o)
    s.camera = o
    o.location, o.rotation_euler = EYE, (math.pi / 2 - DOWN, 0, 0)
    c.sensor_fit, c.sensor_height, c.clip_end = "VERTICAL", 24, 12000
    c.lens = 12 / (math.tan(WIDE / 2) * 9 / 16)
    return o


def seen(p):
    """Where a point is in the picture: x from its middle and y from its top, both as parts of its height, and how far away."""
    x, y, z = p[0] - EYE[0], p[1] - EYE[1], p[2] - EYE[2]
    ahead, up = y * math.cos(DOWN) - z * math.sin(DOWN), z * math.cos(DOWN) + y * math.sin(DOWN)
    k = 1 / (2 * math.tan(WIDE / 2) * 9 / 16)
    return [round(x / ahead * k, 5), round(0.5 - up / ahead * k, 5), round(ahead, 1)]


def render(name, sun, dial, power):
    s = bpy.context.scene
    dial.default_value = SKY[day].get("fill", 1.0) if name == "sky" else 0.0
    sun.energy = power if name == "sky" else 0.0
    for f in flashes:
        f.energy = 4e5 if name == "bulbs" else 0.0
    for d, strength, group, e, colour in lamps:
        on = name == "warm" and group == "warm" or name == "bulbs" and group in (0, 1, 2) or name == "bulbs3" and group == 3
        d.default_value = strength if on else 0.0
    s.render.filepath = str(work / f"{day}-{name}.exr")
    say("render", name)
    bpy.ops.render.render(write_still=True)
    import OpenImageIO as oiio
    f = oiio.ImageInput.open(s.render.filepath)
    names, data, part = [], [], 0
    while f.seek_subimage(part, 0):  # Each pass is a part of its own.
        names += list(f.spec().channelnames)
        d = f.read_image("float")
        data.append(d.reshape(H, W, -1))
        part += 1
    f.close()
    data = np.concatenate(data, -1)
    if "names" in more:
        say(names)

    def get(*ends):
        return np.stack([data[..., next(i for i, n in enumerate(names) if n.lower().endswith(e.lower()))] for e in ends], -1).astype(np.float32)
    np.save(work / f"{day}-{name}.npy", get("Combined.R", "Combined.G", "Combined.B", "Combined.A"))
    if name == "sky":
        np.save(work / f"{day}-about.npy", np.concatenate([get(next(n for n in names if "mist" in n.lower())), get("snow.X"), get("water.X"), get("sway.X")], -1))
    Path(s.render.filepath).unlink()


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene
    materials()
    town()
    great_tree()
    forest()
    land()
    if not SNOW:
        meadow()
    lights_up()
    dial, sun, power = sky()
    camera()
    (work / f"{day}.json").write_text(json.dumps({"chimneys": [seen(c) for c in chimneys], "clock": [seen(c) for c in clock[0]], "star": seen((TREE[0], TREE[1], float(ground(*TREE)) + 16.35))}))
    if "life" in only:  # What life.py needs, and nothing is rendered.
        gx, gy = np.meshgrid(np.arange(-40, 41), np.arange(34, 108))
        fx, fy = np.meshgrid(np.arange(-260, 261, 2), np.arange(150, 330, 2))
        np.savez(work / f"{day}-life.npz", near=ground(gx, gy), far=ground(fx, fy))
        (work / f"{day}-life.json").write_text(json.dumps({"rooms": [(k, [seen(c) for c in q]) for k, q in rooms], "ropes": [[seen(c) for c in l] for l in ropes]}))
        say("done")
        return
    s.render.engine = "CYCLES"
    p = bpy.context.preferences.addons["cycles"].preferences
    p.compute_device_type = "OPTIX"
    p.get_devices()
    for d in p.devices:
        d.use = d.type == "OPTIX"
    c = s.cycles
    c.device, c.samples, c.use_adaptive_sampling, c.adaptive_threshold = "GPU", samples, True, 0.01
    c.use_denoising, c.denoiser, c.denoising_input_passes, c.denoising_use_gpu = True, "OPENIMAGEDENOISE", "RGB_ALBEDO_NORMAL", True
    c.max_bounces, c.diffuse_bounces, c.glossy_bounces, c.transmission_bounces, c.transparent_max_bounces = 6, 3, 3, 4, 4
    c.sample_clamp_indirect, c.caustics_reflective, c.caustics_refractive = 6.0, False, False
    c.use_light_tree = True
    c.tile_size = 1024
    s.render.film_transparent = True
    s.render.use_persistent_data = True
    s.render.resolution_x, s.render.resolution_y, s.render.resolution_percentage = W, H, 100
    s.view_settings.view_transform = "Standard"
    l = s.view_layers[0]
    l.use_pass_mist = True
    for n in ("snow", "water", "sway"):
        a = l.aovs.add()
        a.name, a.type = n, "VALUE"
    s.world.mist_settings.start, s.world.mist_settings.depth, s.world.mist_settings.falloff = 0, 5000, "LINEAR"
    i = s.render.image_settings
    if hasattr(i, "media_type"):
        i.media_type = "MULTI_LAYER_IMAGE"
    i.file_format, i.color_depth = "OPEN_EXR_MULTILAYER", "32"
    say("built")
    if "save" in more:
        bpy.ops.wm.save_as_mainfile(filepath=str(work / f"{day}.blend"))
    for n in only:
        render(n, sun, dial, power)
        if n == "bulbs" and bulbs[3]:
            render("bulbs3", sun, dial, power)
    say("done")


main()
