"""Makes artwork and two short films, one of them tagged as HDR, for the stand-in Plex server. Needs Pillow.

The film is written by hand as Matroska (JPEG frames, two silent PCM tracks, one subtitle track), so no encoder is needed.
"""
import io
import math
import struct
import sys
from pathlib import Path

from PIL import Image, ImageDraw


def size(n, width=8):
    return ((1 << (7 * width)) | n).to_bytes(width, "big")


def el(ident, data):
    if isinstance(data, int):
        data = data.to_bytes(max(1, (data.bit_length() + 7) // 8), "big")
    elif isinstance(data, float):
        data = struct.pack(">d", data)
    elif isinstance(data, str):
        data = data.encode()
    elif isinstance(data, list):
        data = b"".join(data)
    return bytes.fromhex(ident) + size(len(data)) + data


def jpeg(im, quality=85):
    b = io.BytesIO()
    im.save(b, "JPEG", quality=quality)
    return b.getvalue()


def picture(w, h, seed):
    hue = seed * 47 % 360
    top, bottom = (Image.new("HSV", (1, 1), (int(x % 360 * 255 / 360), s, v)).convert("RGB").getpixel((0, 0))
                   for x, s, v in ((hue, 150, 190), (hue + 50, 190, 50)))
    column = Image.new("RGB", (1, h))
    for y in range(h):
        column.putpixel((0, y), tuple(int(a + (b - a) * y / h) for a, b in zip(top, bottom)))
    im = column.resize((w, h))
    d = ImageDraw.Draw(im)
    r = min(w, h) // 4
    cx, cy = w * (30 + seed * 13 % 40) // 100, h * (25 + seed * 7 % 25) // 100
    d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=tuple(min(255, c + 45) for c in top))
    d.polygon([(0, h), (0, h * 3 // 4), (w // 3, h * 11 // 20), (w * 2 // 3, h * 4 // 5), (w, h * 3 // 5), (w, h)], fill=tuple(c // 2 for c in bottom))
    return im


def film(path, seconds=60, w=1920, h=1080, fps=24000 / 1001, pq=True, frame=None, words=None):
    frames = []
    for i in range(48):  # two seconds, repeated
        if frame:
            frames.append(jpeg(frame(i, 48, w, h), 90))
            continue
        im = picture(w, h, 4)
        x = int(w * (0.5 + 0.4 * math.sin(i / 48 * 2 * math.pi)))
        ImageDraw.Draw(im).rectangle((x - 60, h // 2 - 60, x + 60, h // 2 + 60), fill=(250, 250, 250))
        frames.append(jpeg(im, 80))
    colour = [el("55B0", [el("55B1", 9), el("55BA", 16), el("55BB", 9), el("55B9", 2)])] if pq else []
    audio = lambda n, lang: el("AE", [
        el("D7", n), el("73C5", n), el("83", 2), el("86", "A_PCM/INT/LIT"), el("22B59C", lang),
        el("E1", [el("B5", 48000.0), el("9F", 2), el("6264", 16)])])
    tracks = el("1654AE6B", [
        el("AE", [el("D7", 1), el("73C5", 1), el("83", 1), el("86", "V_MJPEG"), el("23E383", int(1e9 / fps)),
                  el("E0", [el("B0", w), el("BA", h)] + colour)]),
        audio(2, "eng"), audio(3, "fre"),
        el("AE", [el("D7", 4), el("73C5", 4), el("83", 17), el("86", "S_TEXT/UTF8"), el("22B59C", "eng")])])
    info = el("1549A966", [el("2AD7B1", 1_000_000), el("4489", seconds * 1000.0), el("4D80", "demo"), el("5741", "demo")])
    silence = bytes(48000 * 4 // 10)  # 100 ms
    clusters, lines, offset = [], {}, len(info) + len(tracks)
    cue_len = None
    for s in range(seconds):
        blocks = []
        for i in range(math.ceil(s * fps), math.ceil((s + 1) * fps)):
            blocks.append((i * 1000 / fps, el("A3", b"\x81" + struct.pack(">hB", round(i * 1000 / fps) - s * 1000, 0x80) + frames[i % 48])))
        for k in range(10):
            for n in (2, 3):
                blocks.append((s * 1000 + k * 100, el("A3", size(n, 1) + struct.pack(">hB", k * 100, 0x80) + silence)))
        if s % 5 == 1:
            blocks.append((s * 1000 + 1, el("A0", [el("A1", b"\x84" + struct.pack(">hB", 1, 0) + (words or f"Subtitle at {s} s").encode()), el("9B", 3000)])))
        inside = [el("E7", s * 1000)] + [b for _, b in sorted(blocks, key=lambda b: b[0])]
        for k, b in enumerate(inside):
            if b[:1] == b"\xa0": lines[s] = sum(map(len, inside[:k]))
        clusters.append(el("1F43B675", inside))
    points = lambda base: el("1C53BB6B", [el("BB", [
        el("B3", (s * 1000).to_bytes(4, "big")), el("B7", [el("F7", 1), el("F1", (base + offset + sum(map(len, clusters[:s]))).to_bytes(8, "big"))])]
        # Where each line of the subtitles is, from the beginning of what is in its cluster.
        + ([el("B7", [el("F7", 4), el("F1", (base + offset + sum(map(len, clusters[:s]))).to_bytes(8, "big")), el("F0", lines[s].to_bytes(4, "big"))])] if s in lines else []))
        for s in range(seconds)])
    cue_len = len(points(0))
    with open(path, "wb") as f:
        f.write(el("1A45DFA3", [el("4286", 1), el("42F7", 1), el("42F2", 4), el("42F3", 8), el("4282", "matroska"), el("4287", 4), el("4285", 2)]))
        f.write(el("18538067", [info, tracks, points(cue_len)] + clusters))


if __name__ == "__main__":
    out = Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)
    for i in range(12):
        (out / f"poster{i}.jpg").write_bytes(jpeg(picture(420, 630, i)))
        (out / f"wide{i}.jpg").write_bytes(jpeg(picture(1920, 1080, i)))
    film(out / "film.mkv")
    film(out / "film-sdr.mkv", seconds=30, pq=False)
