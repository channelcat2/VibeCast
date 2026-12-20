"""Draws src/VibeCast/VibeCast.ico: a V that sends out waves. Needs Pillow."""
import io
import math
import struct
import sys
from pathlib import Path

from PIL import Image, ImageDraw

SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
CORNERS = [(0x8B, 0x3D, 0xFF), (0xFF, 0x2E, 0x7E), (0xFF, 0x9A, 0x1F)]  # top left, middle, bottom right


def blend(a, b, t):
    return tuple(round(x + (y - x) * t) for x, y in zip(a, b))


def icon(size):
    n = size * 8
    back = Image.new("RGB", (64, 64))
    for y in range(64):
        for x in range(64):
            t = (x + y) / 126
            back.putpixel((x, y), blend(CORNERS[0], CORNERS[1], t * 2) if t < 0.5 else blend(CORNERS[1], CORNERS[2], t * 2 - 1))
    im = back.resize((n, n), Image.BICUBIC).convert("RGBA")
    d = ImageDraw.Draw(im)
    u = n / 24  # the mark is drawn on a 24 by 24 square, as in Ui.Logo
    small = size <= 24
    width = 3.4 if small else 2.9

    def line(points, w):
        r = w * u / 2
        d.line([(x * u, y * u) for x, y in points], fill="white", width=round(2 * r))
        for x, y in points:
            d.ellipse((x * u - r, y * u - r, x * u + r, y * u + r), fill="white")

    line([(6.9, 12.4), (12, 20), (17.1, 12.4)], width)
    # Waves around the foot of the V. Tiny icons only have room for one.
    for radius, w in ([(14.4, 2.5)] if small else [(12.7, 1.8), (16, 1.8)]):
        box = [(12 - radius) * u, (20 - radius) * u, (12 + radius) * u, (20 + radius) * u]
        d.arc([b + (-1 if i < 2 else 1) * w * u / 2 for i, b in enumerate(box)], 248, 292, fill="white", width=round(w * u))
        for a in (248, 292):
            x, y, r = 12 + radius * math.cos(math.radians(a)), 20 + radius * math.sin(math.radians(a)), w / 2
            d.ellipse(((x - r) * u, (y - r) * u, (x + r) * u, (y + r) * u), fill="white")
    mask = Image.new("L", (n, n), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, n - 1, n - 1), n * 0.23, fill=255)
    im.putalpha(mask)
    return im.resize((size, size), Image.LANCZOS)


if __name__ == "__main__":
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).parent.parent / "src/VibeCast/VibeCast.ico"
    pictures = []
    for s in SIZES:
        b = io.BytesIO()
        icon(s).save(b, "PNG")
        pictures.append(b.getvalue())
    at = 6 + 16 * len(SIZES)
    head = struct.pack("<HHH", 0, 1, len(SIZES))
    for s, p in zip(SIZES, pictures):
        head += struct.pack("<BBBBHHII", s % 256, s % 256, 0, 0, 1, 32, len(p), at)
        at += len(p)
    out.write_bytes(head + b"".join(pictures))
