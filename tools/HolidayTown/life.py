"""Where windows, garlands and the ground are, for everything that lives in the town: life.py <work folder> <folder of the themes>
It needs the town with snow and without it: town.py with only=life for winter and for summer, and winter-about.npy from a whole run for winter.
town-rooms.png  a quarter as large as the pictures: red is the number of the nearest window, green how much of it one sees there, blue where garlands hang
The table of those windows, their middle, half their size and how much they lean, goes between the two marks in holidays.hlsl.
town-ground.bin how high the ground is, in centimetres as whole numbers of 16 bits: 81 by 74 metres from -40, 34 on, with snow and then without
"""
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import gaussian_filter, median_filter

work, out = Path(sys.argv[1]), Path(sys.argv[2])
told = json.loads((work / "winter-life.json").read_text())
about, leafy = np.load(work / "winter-about.npy"), np.load(work / "summer-about.npy")
H, W = about.shape[:2]
WIDE = 3440 / 1440
rooms = []
for kind, q in told["rooms"]:
    q = np.array(q)
    if kind not in ("window0", "window1", "window2", "dark") or q[1, 0] - q[0, 0] < 0.0035:
        continue  # Too small, or seen from its back.
    x, y = q[:, 0].mean(), q[:, 1].mean()
    i, j = int((x / WIDE + 0.5) * W), int(y * H)
    if not (4 <= i < W - 4 and 4 <= j < H - 4):
        continue
    # Something may stand before it.
    far = np.median(about[j - 3:j + 4, i - 3:i + 4, 0]) * 5000
    if far < q[:, 2].mean() - 2.5:
        continue
    a, b = (q[1:3, 0].mean() - q[[0, 3], 0].mean()) / 2, (q[:2, 1].mean() - q[2:, 1].mean()) / 2
    # The roof may come down over its top, and leaves of a tree may hang before it: it then stays as it is.
    col = about[int((y - abs(b)) * H):int((y + abs(b)) * H), int((x + a * 0.3) / WIDE * W + W / 2), 0] * 5000
    top = -1 + 2 * float(np.argmax(col > far - 0.3)) / len(col)
    leaves = np.mean(np.abs(leafy[int((y - abs(b)) * H):int((y + abs(b)) * H), int((x - a) / WIDE * W + W / 2):int((x + a) / WIDE * W + W / 2), 0] * 5000 - far) > 3.5) > 0.12
    rooms.append((x, y, (q[1:3, 0].mean() - q[[0, 3], 0].mean()) / 2, (q[:2, 1].mean() - q[2:, 1].mean()) / 2, (q[1, 1] + q[2, 1] - q[0, 1] - q[3, 1]) / 2 / (q[1, 0] - q[0, 0]), kind == "dark" and not leaves, far, top))
rooms.sort()
w, h = W // 4, H // 4
xx, yy = np.meshgrid(((np.arange(w) + 0.5) / w - 0.5) * WIDE, (np.arange(h) + 0.5) / h)
best, near = np.zeros((h, w), int), np.full((h, w), 1e9)
for n, (x, y, a, b, lean, *_) in enumerate(rooms):
    d = np.hypot(np.maximum(np.abs(xx - x) - a, 0), np.maximum(np.abs(yy - y - lean * (xx - x)) - b, 0)) / (a + b)
    best, near = np.where(d < near, n + 1, best), np.minimum(near, d)
best[near > 1.2] = 0
# What stands before a window does not get its shadows. Garlands do not count: they are too thin.
here = median_filter(about[2::4, 2::4, 0][:h, :w] * 5000, 7)
there = np.array([0] + [r[6] for r in rooms])[best]
same = gaussian_filter((np.abs(here - there) < 3.5).astype(float), 0.6) * 255
ropes = Image.new("L", (w, h))
d = ImageDraw.Draw(ropes)
for l in told["ropes"]:
    p = [((x / WIDE + 0.5) * w, y * h) for x, y, _ in l]
    d.line(p, 255, 9)
ropes = np.clip(gaussian_filter(np.asarray(ropes, float), 2.0) * 1.15, 0, 255)
Image.fromarray(np.stack([best, same, ropes], -1).astype(np.uint8)).save(out / "town-rooms.png", optimize=True)
text = ["// The windows of Holiday town, from tools/HolidayTown/life.py: the middle and half the size of each, then how much it leans and whether it was dark and can be lit, and where the roof ends that hangs over it.", f"static const int RoomCount = {len(rooms)};", "static const float4 Rooms[RoomCount + 1] = { float4(0, 0, 0, 0),"]
line = [f"float4({x:.5f}, {y:.5f}, {a:.5f}, {b:.5f})" for x, y, a, b, *_ in rooms]
text += ["    " + ", ".join(line[i:i + 5]) + "," for i in range(0, len(line), 5)] + ["};", "static const float3 Leans[RoomCount + 1] = { float3(0, 0, 0),"]
line = [f"float3({l:.3f}, {int(k)}, {top:.2f})" for _, _, _, _, l, k, _, top in rooms]
text += ["    " + ", ".join(line[i:i + 12]) + "," for i in range(0, len(line), 12)] + ["};", ""]
shader = out / "holidays.hlsl"
old = shader.read_text(encoding="utf8")
before, rest = old.split("// >>> life.py\n")
shader.write_text(before + "// >>> life.py\n" + "\n".join(text) + "// <<< life.py\n" + rest.split("// <<< life.py\n")[1], encoding="utf8", newline="\n")
land = [np.load(work / f"{d}-life.npz")["near"] for d in ("winter", "summer")]
(out / "town-ground.bin").write_bytes(np.round(np.stack(land) * 100).astype("<i2").tobytes())
print(len(rooms), "windows,", sum(r[5] for r in rooms), "dark;", land[0].shape)
