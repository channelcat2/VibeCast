"""Writes short films for SoundSync: video at 23.976 and sound that only looks like Dolby TrueHD, Dolby Digital Plus or DTS-HD.

VLC does not decode what goes to a receiver, it only reads the headers. So these are right, and the rest is filling. Needs Pillow.
"""
import io
import struct
import sys
from pathlib import Path

from PIL import Image

sys.path.insert(0, str(Path(__file__).parent.parent))
from make_demo_media import el, size

FPS = 24000 / 1001


class Bits:
    def __init__(self): self.v, self.n = 0, 0
    def put(self, value, n): self.v, self.n = self.v << n | value, self.n + n; return self
    def bytes(self, length):
        pad = -self.n % 8
        return (self.v << pad).to_bytes((self.n + pad) // 8, "big").ljust(length, b"\x11")


def truehd():
    length = 400  # A piece of 40 samples. Every one has the big header, so none needs the parity of the others.
    b = Bits().put(0xF, 4).put(length // 2, 12).put(0, 16).put(0xF8726FBA, 32)
    b.put(0, 4).put(0, 8).put(0xF, 5).put(0, 2).put(0xF, 13).put(0, 48).put(1, 1).put(0x100, 15).put(3, 4).put(0, 4)
    return b.bytes(length), 40


def eac3():
    length = 1536
    b = Bits().put(0x0B77, 16).put(0, 2).put(0, 3).put(length // 2 - 1, 11).put(0, 2).put(3, 2).put(7, 3).put(1, 1).put(16, 5).put(31, 5).put(0, 1)
    return b.bytes(length), 1536


def dtshd():
    core, more = 1008, 1000
    b = Bits().put(0x7FFE8001, 32).put(1, 1).put(31, 5).put(0, 1).put(15, 7).put(core - 1, 14).put(9, 6).put(13, 4).put(24, 5).put(0, 10).put(1, 2)
    x = Bits().put(0x64582025, 32).put(0, 8).put(0, 2).put(0, 1).put(39, 8).put(more - 1, 16)
    return b.bytes(core) + x.bytes(more), 512


KINDS = {"truehd": ("A_TRUEHD", 8, truehd), "eac3": ("A_EAC3", 6, eac3), "dtshd": ("A_DTS", 6, dtshd), "pcm": ("A_PCM/INT/LIT", 2, lambda: (b"\x01\x10" * 2 * 480, 480))}


def film(path, kind, seconds=90, later=0, sounds=1):
    """later: how many ms after the picture the sound begins. sounds: how many sound tracks, all the same."""
    codec, channels, make = KINDS[kind]
    piece, samples = make()
    out = io.BytesIO()
    Image.new("RGB", (320, 136), (40, 60, 90)).save(out, "JPEG")
    tracks = el("1654AE6B", [
        el("AE", [el("D7", 1), el("73C5", 1), el("83", 1), el("86", "V_MJPEG"), el("23E383", int(1e9 / FPS)), el("E0", [el("B0", 320), el("BA", 136)])]),
        *(el("AE", [el("D7", n), el("73C5", n), el("83", 2), el("86", codec), el("E1", [el("B5", 48000.0), el("9F", channels)] + ([el("6264", 16)] if kind == "pcm" else []))]) for n in range(2, 2 + sounds))])
    info = el("1549A966", [el("2AD7B1", 1_000_000), el("4489", seconds * 1000.0), el("4D80", "sync"), el("5741", "sync")])
    blocks = [(i * 1000 / FPS, 1, out.getvalue()) for i in range(int(seconds * FPS))]
    blocks += [(later + i * samples / 48, 2 + n, piece) for n in range(sounds) for i in range((seconds * 1000 - later) * 48 // samples)]
    blocks.sort(key=lambda b: b[:2])
    clusters, starts = [], []
    for s in range(seconds):
        inside = [el("A3", size(n, 1) + struct.pack(">hB", int(at) - s * 1000, 0x80) + data) for at, n, data in blocks if s * 1000 <= at < (s + 1) * 1000]
        starts.append(sum(map(len, clusters)))
        clusters.append(el("1F43B675", [el("E7", s * 1000)] + inside))
    cues = lambda base: el("1C53BB6B", [el("BB", [el("B3", (s * 1000).to_bytes(4, "big")), el("B7", [el("F7", 1), el("F1", (base + at).to_bytes(8, "big"))])]) for s, at in enumerate(starts)])
    before = len(info) + len(tracks) + len(cues(0))
    with open(path, "wb") as f:
        f.write(el("1A45DFA3", [el("4286", 1), el("42F7", 1), el("42F2", 4), el("42F3", 8), el("4282", "matroska"), el("4287", 4), el("4285", 2)]))
        f.write(el("18538067", [info, tracks, cues(before)] + clusters))


if __name__ == "__main__":
    folder = Path(sys.argv[1])
    folder.mkdir(parents=True, exist_ok=True)
    for kind in KINDS: film(folder / f"{kind}.mkv", kind)
    for later in (20, 45, 100): film(folder / f"truehd-{later}.mkv", "truehd", later=later)
    film(folder / "app.mkv", "truehd", later=45, sounds=2)  # The films of DemoServer have two.
