"""Puts the models of road.py into one file and their light into one picture. python roadpack.py <work> <themes>"""
import gzip
import struct
import sys
from pathlib import Path

import numpy as np
from PIL import Image

work, to = Path(sys.argv[1]), Path(sys.argv[2])
Image.MAX_IMAGE_PIXELS = None
ACROSS = 4096
HALF = {"wheel": (512, 512), "rail": (512, 512), "motelsign": (512, 512), "pier": (512, 512), "gallery": (1024, 512), "gas": (1024, 1024), "diner": (2048, 1024), "boat": (256, 256), "cabin": (128, 128), "lampost": (256, 256), "steelrail": (256, 256), "hut": (256, 256)}


def smaller(a, size):
    w, h = size
    fy, fx = a.shape[0] // h, a.shape[1] // w
    return a[:h * fy, :w * fx].reshape(h, fy, w, fx, 3).mean((1, 3))


names = sorted(p.stem for p in work.glob("*.npy") if not p.stem.endswith("-light") and not p.stem.startswith("far"))
light = {}
for n in names:
    p = work / f"{n}-light.npy"
    if p.exists():
        a = np.load(p)[..., :3]
        light[n] = smaller(a, HALF.get(n, a.shape[1::-1]))
# The highest first, in rows from left to right.
at, x, y, row = {}, 0, 0, 0
for n in sorted(light, key=lambda n: (-light[n].shape[0], -light[n].shape[1], n)):
    h, w = light[n].shape[:2]
    if x + w > ACROSS:
        x, y, row = 0, y + row, 0
    at[n] = (x, y)
    x, row = x + w, max(row, h)
high = (y + row + 255) // 256 * 256
page = np.zeros((high, ACROSS, 3), np.float32)
for n, (x, y) in at.items():
    h, w = light[n].shape[:2]
    page[y:y + h, x:x + w] = light[n]
c = np.log2(1 + 64 * np.clip(page, 0, 8)) / np.log2(1 + 64 * 8)
c = (c * 255 + .5 + (np.random.default_rng(1).random(c.shape[:2])[..., None] - .5) * .8).clip(0, 255).astype(np.uint8)
Image.fromarray(c).save(to / "neon-walls.jpg", quality=88, subsampling=0, optimize=True)
print("walls", ACROSS, high, (to / "neon-walls.jpg").stat().st_size // 1024, "KB")

kind = np.dtype([("at", "<f4", 3), ("n", "i1", 4), ("uv", "<u2", 2), ("c", "u1", 4), ("m", "u1", 4)])
SCALE = np.array([1, 48, 2, 1], np.float32)
table, V, I, nv, ni = [], [], [], 0, 0
for n in names:
    a = np.load(work / f"{n}.npy")
    v = np.zeros(len(a), kind)
    v["at"] = np.round(a[:, :3], 4)
    v["n"][:, :3] = np.round(a[:, 3:6] * 127).clip(-127, 127); v["n"][:, 3] = a[:, 15]
    if n in at:
        (x, y), (h, w) = at[n], light[n].shape[:2]
        uv = (a[:, 6:8].clip(0, 1) * (w, h) + (x, y)) / (ACROSS, high)
        uv[a[:, 11] != 0] = 0
        v["uv"] = np.round(uv * 65535)
    k = a[:, 11].astype(int)
    v["c"][:, :3] = np.round(np.sqrt((a[:, 8:11] / SCALE[k][:, None]).clip(0, 1)) * 255)
    v["m"] = np.stack([a[:, 12] * 255, a[:, 13] * 255, a[:, 14].clip(0, 1) * 255, k], 1).round()
    raw = v.view(np.dtype((np.void, kind.itemsize)))
    one, back = np.unique(raw, return_inverse=True)
    one = one.view(kind)
    # In the order they come, which the graphics card and the file both like.
    first = np.full(len(one), len(back)); np.minimum.at(first, back, np.arange(len(back))); order = np.argsort(first); place = np.empty_like(order); place[order] = np.arange(len(order))
    one, tri = one[order], place[back].reshape(-1, 3)
    tri = tri[(tri[:, 0] != tri[:, 1]) & (tri[:, 1] != tri[:, 2]) & (tri[:, 0] != tri[:, 2])].astype("<u4")
    lo, hi = a[:, :3].min(0), a[:, :3].max(0)
    table.append(struct.pack("<16s4I6f", n.encode(), nv, len(one), ni, tri.size, *lo, *hi)); V.append(one.tobytes()); I.append(tri.tobytes())
    nv += len(one); ni += tri.size
raw = struct.pack("<4s3I", b"ROAD", len(names), nv, ni) + b"".join(table) + b"".join(V) + b"".join(I)
(to / "neon-road.bin").write_bytes(gzip.compress(raw, 9, mtime=0))
print(len(names), "models", nv, "corners", ni // 3, "triangles", (to / "neon-road.bin").stat().st_size // 1024, "KB")

# What is far away, and how solid it is.
far = np.load(work / "far-sky.npy"); c = far[..., :3] + np.load(work / "far-windows.npy")[..., :3] + np.load(work / "far-wire.npy")[..., :3]
c = np.log2(1 + 64 * np.clip(c, 0, 8)) / np.log2(1 + 64 * 8)
Image.fromarray((c * 255 + .5).clip(0, 255).astype(np.uint8)).save(to / "neon-far.jpg", quality=88, subsampling=0, optimize=True)
Image.fromarray((far[..., 3] * 255 + .5).clip(0, 255).astype(np.uint8)).save(to / "neon-far-cover.jpg", quality=90, optimize=True)
