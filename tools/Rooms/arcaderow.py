"""Takes the old claw machine and the pinball tables out of the pictures of the arcade, and keeps the bare room for the crane machines. arcade.py was run twice for
it, see README.md. python arcaderow.py <new> <old> <art> <pictures from before> <Themes folder>"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as nd

new, old, art, before, to = map(Path, sys.argv[1:6])
Image.MAX_IMAGE_PIXELS = None
load = lambda d, n: np.load(d / f"{n}.npy")[..., :3].astype(np.float32)
full = 1 + 64 * 8
packed = lambda x: np.log2(1 + 64 * np.clip(x, 0, 8)) / np.log2(full)
light = lambda n: (np.exp2(np.asarray(Image.open(before / f"arcade-{n}.jpg").convert("RGB"), np.float32) / 255 * np.log2(full)) - 1) / 64
soft = lambda x, s: nd.gaussian_filter(x, (s, s, 0) if x.ndim == 3 else s)


def sized(x, size, how=Image.BILINEAR):
    one = lambda c: np.asarray(Image.fromarray(c.astype(np.float32)).resize(size, how))
    return one(x) if x.ndim == 2 else np.stack([one(x[..., i]) for i in range(x.shape[-1])], -1)


def lens(x, much, tall=None):
    """What a lens spreads around bright things, as in finish.py."""
    h = (tall or x.shape[0]) / 1440
    s = sized(np.minimum(x, 12), (x.shape[1] // 4, x.shape[0] // 4), Image.BOX)
    r = sum(soft(s, w * h / 4) * k for w, k in zip((9, 34, 120), (.5, .32, .18)))
    return x * (1 - much) + sized(r, (x.shape[1], x.shape[0]), Image.BICUBIC) * much


def keep(name, x, quality):
    n = np.random.default_rng(1).random(x.shape[:2])[..., None] - .5
    a = (np.clip(x, 0, 1) * 255 + .5 + n * .8).clip(0, 255).astype(np.uint8)
    Image.fromarray(a).save(to / name, quality=quality, subsampling=0, optimize=True)
    print(name, a.shape, (to / name).stat().st_size // 1024, "KB")


size = 2560, 1440
half = 1280, 720
far = np.load(new / "far.npy")
# Everything to the right of the old cabinets is new.
gone = np.clip((np.arange(size[0]) / size[0] - .7345) / .004, 0, 1)[None, :, None].astype(np.float32)

# What is left gets the light that it has without them.
less = {}
for n in ("still", "neon"):
    a, b = load(old, n), sized(load(new, n), half, Image.BOX)
    s = 3
    less[n] = np.clip(sized((soft(b, s) + .002) / (soft(a, s) + .002), size), 0, 1.6)
for n, much in (("still", .06), ("neon", .10)):
    x = light(n) * less[n] * (1 - gone) + lens(load(new, n), much) * gone
    keep(f"arcade-{n}.jpg", packed(x), 94 if n == "still" else 90)
glow = np.stack([load(new, f"glow{i}").mean(-1) for i in range(3)], -1)
keep("arcade-glow.jpg", packed(light("glow") * (1 - gone) + lens(glow, .02) * gone), 94)
# How far everything is, exactly: 65535 is 16 metres.
Image.fromarray((np.clip(sized(far, half, Image.NEAREST) / 16, 0, 1) * 65535).astype(np.uint16)).save(to / "room-far.png", optimize=True)
print("room-far.png", (to / "room-far.png").stat().st_size // 1024, "KB")
n = np.clip(2 / far, 0, 1).astype(np.float32)
n = sized(soft(nd.grey_dilation(n, size=(5, 5)), 1.2), size)
mask = np.clip(load(new, "mask").mean(-1), 0, 1)
keep("arcade-about.jpg", np.stack([n, mask, mask * 0], -1), 92)
# The bare room. As its light spreads in the picture, it does here: 295 dots are a metre, in the picture some 360.
keep("room-wall.jpg", packed(lens(load(new, "wall-still"), .06, 1180) + lens(load(new, "wall-neon"), .10, 1180)), 92)
keep("room-ceiling.jpg", packed(load(new, "ceiling-still") + load(new, "ceiling-neon")), 88)
grey = (0xBC / 255 + .055) / 1.055
keep("room-floor.jpg", packed((load(new, "floor-still") + load(new, "floor-neon")) / grey ** 2.4), 92)
Image.open(art / "carpet.png").convert("RGB").resize((1024, 1024), Image.LANCZOS).save(to / "room-carpet.jpg", quality=86, subsampling=0, optimize=True)
print("room-carpet.jpg", (to / "room-carpet.jpg").stat().st_size // 1024, "KB")
(to / "room-cabinets.bin").write_bytes((new / "cabinets.bin").read_bytes())
