# Makes pictures.mks beside it: a film without a film, whose fourth track has subtitles that are pictures, as on a Blu-ray. Needs Pillow and Arial.
import os, struct, zlib
from PIL import Image, ImageDraw, ImageFont
here = os.path.dirname(os.path.abspath(__file__))
SAID = ["What are you doing in my garden?", "I'm looking for the lantern.\nIt was here a moment ago.", "Not my gingerbread house!", "All right, nobody move.", "I'll go first, and you follow me."]
FONT = ImageFont.truetype("arial.ttf", 52)

def el(name, *inside): data = b"".join(inside); return bytes.fromhex(name) + b"\x08" + struct.pack(">I", len(data)) + data
def part(kind, data): return bytes([kind]) + struct.pack(">H", len(data)) + data
def shown(words):
    if not words: return part(0x16, bytes([7, 128, 4, 56, 16, 0, 2, 0, 0, 0, 0])) + part(0x80, b"")
    box = ImageDraw.Draw(Image.new("L", (1, 1))).multiline_textbbox((0, 0), words, font=FONT, stroke_width=3, align="center")
    w, h = int(box[2] - box[0]) + 8, int(box[3] - box[1]) + 8
    white, rim = Image.new("L", (w, h)), Image.new("L", (w, h))
    at = (4 - box[0], 4 - box[1])
    ImageDraw.Draw(white).multiline_text(at, words, 255, FONT, align="center")
    ImageDraw.Draw(rim).multiline_text(at, words, 255, FONT, align="center", stroke_width=3)
    rows = bytearray()
    for y in range(h):
        line = [1 if white.getpixel((x, y)) > 127 else 2 if rim.getpixel((x, y)) > 127 else 0 for x in range(w)]
        x = 0
        while x < w:
            c, n = line[x], 1
            while x + n < w and line[x + n] == c: n += 1
            if c == 0: rows += bytes([0, n]) if n < 64 else bytes([0, 0x40 | n >> 8, n & 255])
            elif n < 3: rows += bytes([c]) * n
            else: rows += bytes([0, 0x80 | n, c]) if n < 64 else bytes([0, 0xC0 | n >> 8, n & 255, c])
            x += n
        rows += b"\0\0"
    half = len(rows) // 2  # In two parts, as large ones come.
    return (part(0x16, bytes([7, 128, 4, 56, 16, 0, 1, 0x80, 0, 0, 1, 0, 0, 0, 0]) + struct.pack(">HH", 400, 900)) + part(0x14, bytes([0, 0, 0, 16, 128, 128, 0, 1, 235, 128, 128, 255, 2, 16, 128, 128, 255]))
        + part(0x15, b"\0\0\0\x80\0\0\0" + struct.pack(">HH", w, h) + rows[:half]) + part(0x15, b"\0\0\0\x40" + rows[half:]) + part(0x80, b""))

tracks = el("1654AE6B", *[el("AE", el("D7", bytes([n])), el("83", bytes([kind])), el("86", codec)) for n, kind, codec in ((1, 1, b"V_X"), (2, 2, b"A_X"), (3, 2, b"A_X"))],
    el("AE", el("D7", b"\4"), el("83", b"\x11"), el("86", b"S_HDMV/PGS"), el("6D80", el("6240", el("5034", el("4254", b"\0"))))))
info = el("1549A966", el("2AD7B1", struct.pack(">I", 1_000_000)))
seek = lambda at: el("114D9B74", el("4DBB", el("53AB", bytes.fromhex("1C53BB6B")), el("53AC", struct.pack(">I", at))))
clusters, points, at = [], [], len(seek(0) + info + tracks)
for i, words in enumerate(w for s in SAID for w in (s, "")):  # Every 6 seconds one, which goes again after 3.
    ms, begins, block = i * 3000 + 1000, el("E7", struct.pack(">I", i * 3000 + 1000)), el("A0", el("A1", b"\x84\0\0\0" + zlib.compress(shown(words), 9)))
    points.append(el("BB", el("B3", struct.pack(">I", ms)), el("B7", el("F7", b"\4"), el("F1", struct.pack(">I", at)), el("F0", struct.pack(">I", len(begins))))))
    clusters.append(el("1F43B675", begins, block)); at += len(clusters[-1])
with open(os.path.join(here, "pictures.mks"), "wb") as f:
    f.write(el("1A45DFA3", el("4282", b"matroska")) + el("18538067", seek(at), info, tracks, *clusters, el("1C53BB6B", *points)))
