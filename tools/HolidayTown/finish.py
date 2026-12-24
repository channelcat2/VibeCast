"""Makes what the theme shows out of what town.py rendered: finish.py <holiday> <work folder> <folder for the pictures>
town-<holiday>-sky.jpg     the light of the sky and the moon, with the haze between here and there
             -warm.jpg    the light of windows and lanterns
             -bulbs.jpg   how much light comes from the red, green and blue bulbs, or the first three groups of them
             -about.jpg   the fourth group, how near something is, and where there is no sky
             -glow.jpg    small: what shines around lanterns, windows and the fourth group, and -shine.jpg around the bulbs
             -marks.jpg   half as large: snow, water, and what the wind moves
Light is written as log2(1 + 64 x) / log2(1 + 64 * 8), as in town.hlsl.
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, zoom

day, work, out = sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3])
HAZE = {"christmas": (0.060, 0.092, 0.170), "newyear": (0.028, 0.036, 0.090), "winter": (0.130, 0.125, 0.205)}[day]


def load(name):
    p = work / f"{day}-{name}.npy"
    return np.load(p) if p.exists() else None


def light(x):
    return np.log2(1 + 64 * np.clip(x, 0, 8)) / np.log2(1 + 64 * 8)


def save(name, x, quality=88, whole=True):
    n = np.random.default_rng(1).random(x.shape[:2])[..., None] - 0.5
    Image.fromarray((np.clip(x, 0, 1) * 255 + 0.5 + n * 0.8).clip(0, 255).astype(np.uint8)).save(out / f"town-{day}-{name}.jpg", quality=quality, subsampling=0 if whole else 2, optimize=True, progressive=False)


def half(x):
    h, w = x.shape[0] // 2 * 2, x.shape[1] // 2 * 2
    x = x[:h, :w]
    return (x[::2, ::2] + x[1::2, ::2] + x[::2, 1::2] + x[1::2, 1::2]) / 4


def glow(x):
    """What a lens spreads around bright places: some of it near, and a little far."""
    x = half(half(np.minimum(x, 40)))
    s = x.shape[0] / 360
    return sum(k * np.stack([gaussian_filter(x[..., i], r * s, mode="nearest") for i in range(x.shape[-1])], -1) for r, k in ((1.2, 0.42), (3.5, 0.26), (11, 0.12), (40, 0.07)))


sky, warm, bulbs, four, about = (load(n) for n in ("sky", "warm", "bulbs", "bulbs3", "about"))
bulbs = np.zeros_like(sky) if bulbs is None else bulbs
alpha = np.clip(sky[..., 3:], 0, 1)
metres = np.where(alpha > 0.02, about[..., :1], 1) * 5000
clear = 1 - 0.80 * (1 - np.exp(-np.maximum(metres - 45, 0) / 1500))
clear = np.where(metres < 700, 1 - 0.42 * (1 - np.exp(-np.maximum(metres - 45, 0) / 260)), np.minimum(clear, 0.62))
base = sky[..., :3] * clear + np.array(HAZE) * (1 - clear) * alpha
save("sky", light(base))
save("warm", light(warm[..., :3] * clear))
save("bulbs", light(bulbs[..., :3] * clear))
gold = four[..., :3].mean(-1, keepdims=True) * clear if four is not None else np.zeros_like(alpha)
near = np.clip(36 / np.maximum(metres, 1), 0, 1)
save("about", np.concatenate([light(gold), near, alpha], -1), 90)
save("marks", half(np.clip(about[..., 1:4], 0, 1)), 85)
save("glow", light(glow(warm[..., :3] * clear + gold * np.array([1, 0.52, 0.15]))), 92)
save("shine", light(glow(bulbs[..., :3] * clear)), 92)
print({p.name: p.stat().st_size // 1024 for p in sorted(out.glob(f"town-{day}-*.jpg"))})
