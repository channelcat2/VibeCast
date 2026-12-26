"""Makes the pictures that arcade.hlsl and fireside.hlsl read. python finish.py arcade|cabin|cat <work> <Themes folder>; python finish.py fire <fire.raw> <Themes folder>"""
import json
import sys
from pathlib import Path

import cv2
import numpy as np

from kit import keep, packed, say

what, work, to = sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3])


def lens(x, much=.045, wide=(9, 34, 120)):
    """What a lens spreads around bright things."""
    h = x.shape[0] / 1440
    b = np.minimum(x, 12)
    s = cv2.resize(b, None, fx=.25, fy=.25, interpolation=cv2.INTER_AREA)
    r = sum(cv2.GaussianBlur(s, (0, 0), w * h / 4) * k for w, k in zip(wide, (.5, .32, .18)))
    return x * (1 - much) + cv2.resize(r, (x.shape[1], x.shape[0]), interpolation=cv2.INTER_CUBIC) * much


def near(far, size, k):
    """How near things are, a bit wider than they are, so that their edges move along with them."""
    n = np.clip(k / far, 0, 1).astype(np.float32)
    n = cv2.GaussianBlur(cv2.dilate(n, np.ones((5, 5), np.uint8)), (0, 0), 1.2)
    return cv2.resize(n, size, interpolation=cv2.INTER_LINEAR)


def homography(c):
    """From the picture to a screen: u to the right and v down, from 0 to 1."""
    a, b = [], []
    for (x, y), (u, v) in zip(c, ((0, 1), (1, 1), (1, 0), (0, 0))):
        a += [[x, y, 1, 0, 0, 0, -u * x, -u * y], [0, 0, 0, x, y, 1, -v * x, -v * y]]
        b += [u, v]
    return [*np.linalg.solve(np.array(a), np.array(b)), 1.0]


L = lambda n: np.load(work / f"{n}.npy")[..., :3].astype(np.float32)
if what == "arcade":
    still, neon, a, b = L("still"), L("neon"), L("lampa"), L("lampb")
    glow = np.stack([L(f"glow{i}").mean(-1) for i in range(3)], -1)
    size = still.shape[1], still.shape[0]
    for n, x, m in (("still", still, .06), ("neon", neon, .10), ("lampa", a, .10), ("lampb", b, .10), ("glow", glow, .02)):
        keep(to / f"arcade-{n}.jpg", packed(lens(x, m)), 94 if n in ("still", "glow") else 90)
    mask = np.clip(L("mask").mean(-1), 0, 1)
    keep(to / "arcade-about.jpg", np.stack([near(np.load(work / "far.npy"), size, 2.0), mask, mask * 0], -1), 92)
    s = [x for x in json.loads((work / "screens.json").read_text()) if x["corners"][1][0] > .01]
    print(f"static const int Screens = {len(s)};\nstatic const float3x3 Screen[Screens] = {{ // From the picture to each screen, written by finish.py.")
    for x in s:
        h = homography(x["corners"])
        print("    { " + ", ".join(f"{v:.5g}" for v in h) + " }, // " + x["game"])
    print("};")
elif what == "cabin":
    fire, lamps, bulbs, day = L("fire"), L("lamps"), L("bulbs"), L("day")
    pane = np.clip(L("pane").mean(-1), 0, 1)
    size = fire.shape[1], fire.shape[0]
    for n, x, m in (("fire", fire, .05), ("lamps", lamps, .04), ("bulbs", bulbs, .12), ("day", day, .03)):
        keep(to / f"fireside-{n}.jpg", packed(lens(x, m)), 93)
    keep(to / "fireside-about.jpg", np.stack([near(np.load(work / "far.npy"), size, 2.0), pane, pane * 0], -1), 92)
    s = json.loads((work / "spots.json").read_text())
    two = lambda n: f"float2({s[n][0]:.5g}, {s[n][1]:.5g})"
    four = lambda a: "float4(" + ", ".join(f"{v:.5g}" for v in a) + ")"
    # The mouth of the fireplace, seen by the camera of cabin.py: the middle and half the size of its round top, and its foot.
    eye, to_, view = np.array((.02, -5.45, 1.50)), np.array((.02, 0, 1.13)), .635
    f = (to_ - eye) / np.linalg.norm(to_ - eye); r = np.cross(f, (0, 0, 1)); r /= np.linalg.norm(r); u = np.cross(r, f)
    def at(x, y, z): v = np.array((x, y, z)) - eye; k = v @ f; return .5 + v @ r / k / view * 9 / 16, .5 - v @ u / k / view
    m, e, o = at(-1.12, -.44, .56), at(-.62, -.44, .56), at(-1.12, -.44, .76)
    s["mouth"] = (m[0], m[1], e[0] - m[0], m[1] - o[1])
    a, b, c, d = s["fire"]
    print("// Where things are in the pictures, written by finish.py.")
    print(f"static const float4 FireBox = {four((a, d - (d - b) * 232 / 256 * .74, c, d))}, Pane = {four(s['pane'])}, Mouth = {four(s['mouth'])};")
    print(f"static const float2 Candle[4] = {{ {', '.join(two(f'candle{i}') for i in range(4))} }}, CupAt = {two('cup')}, CatAt = {two('cat')};")
elif what == "cat":
    from PIL import Image
    # Four fields, one for each group of lights. In each: the whole cat, its head in 32 poses and its tail in 24.
    boxes = json.loads((work / "cat.json").read_text())
    x, y, w, h = boxes["whole"]
    sheet = np.zeros((2368, 2048, 3), np.float32)
    for g, name in enumerate(("fire", "lamps", "bulbs", "day")):
        room = np.asarray(Image.open(to / f"fireside-{name}.jpg"), np.float32) / 255
        room = (np.exp2(room * np.log2(1 + 64 * 8)) - 1) / 64
        much = (.05, .04, .12, .03)[g]
        k = 3840 / room.shape[1]
        haze = cv2.resize(cv2.GaussianBlur(room, (0, 0), 30), (3840, 2160), interpolation=cv2.INTER_LINEAR)
        at = np.array((g % 2 * 1024, g // 2 * 1184))
        for i in range(57):
            part, u, v = ("whole", 0, 0) if i == 0 else ("head", (i - 1) % 8 * 128, 192 + (i - 1) // 8 * 128) if i < 33 else ("tail", (i - 33) % 5 * 192, 704 + (i - 33) // 5 * 96)
            a, b, w, h = boxes[part]
            one = L(f"cat{i}-{name}")
            sheet[at[1] + v:at[1] + v + h, at[0] + u:at[0] + u + w] = one * (1 - much) + haze[b:b + h, a:a + w] * much
    keep(to / "fireside-cat.jpg", packed(sheet), 93)
    x, y, w, h = boxes["whole"]
    print(f"static const float4 CatBox = float4({x / 3840:.6g}, {y / 2160:.6g}, {w / 3840:.6g}, {h / 2160:.6g}); // Its corner and size, written by finish.py.")
elif what == "drive":
    A = lambda n: np.load(work / f"{n}.npy").astype(np.float32)
    grey = lambda a: np.repeat(np.clip(a, 0, 1)[..., None], 3, -1)

    def both(name, x, a, q=90):
        keep(to / f"neon-{name}.jpg", packed(x), q)
        keep(to / f"neon-{name}-cover.jpg", grey(a), 90)

    car = A("car-still")
    both("car", car[..., :3] + A("car-tail")[..., :3], car[..., 3])
    rows = [np.concatenate([A(n) for n in r], 1) for r in (("palm0", "palm1", "palm2", "lamp"), ("sign0", "sign1", "sign2"))]
    side = np.concatenate(rows, 0)
    both("side", side[..., :3], side[..., 3], 86)
    # The same once more, a quarter as large, for what is far away.
    small = cv2.resize(side, None, fx=.25, fy=.25, interpolation=cv2.INTER_AREA)
    both("small", small[..., :3], small[..., 3], 92)
    far = A("far-sky")
    both("far", far[..., :3] + A("far-wire")[..., :3] + A("far-windows")[..., :3], far[..., 3], 88)
else:
    X, Z, blend, many = 192, 256, 44, 192
    a = np.memmap(work, np.float32, "r").reshape(-1, Z, X, 2)
    say(a.shape)
    n = a.shape[0]
    assert n >= many + blend
    f = np.stack([1 - np.exp(-cv2.GaussianBlur(np.asarray(q[..., 0]), (0, 0), .7) * .11) for q in a[:many + blend]])
    # The end passes over into the beginning.
    for i in range(blend):
        k = (i + .5) / blend
        k = k * k * (3 - 2 * k)
        f[i] = f[many + i] * (1 - k) + f[i] * k
    f = f[:many]
    top, low = 0, 232
    f = f[:, Z - low:Z]
    # A black edge, so that one moment does not show in the next.
    edge = np.minimum(1, np.minimum(np.minimum(np.arange(X), np.arange(X)[::-1])[None] / 5, np.arange(low)[:, None] / 14))
    f = f * edge
    out = np.zeros((8 * low, 8 * X, 3), np.float32)
    for i in range(many):
        t = i // 3
        out[t // 8 * low:(t // 8 + 1) * low, t % 8 * X:(t % 8 + 1) * X, i % 3] = f[i]
    keep(to / "fireside-flames.jpg", out ** .7, 86)
