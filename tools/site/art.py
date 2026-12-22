"""Draws the pictures and the film of the stand-in Plex server's films: art.py <folder>. Needs Edge or Chrome, and Pillow.

The films are invented and drawn in art.html, so the screenshots of the site show nothing that belongs to somebody else.
"""
import json
import math
import subprocess
import sys
import tempfile
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from PIL import Image

here = Path(__file__).resolve().parent
sys.path.insert(0, str(here.parent))
import make_demo_media as media

BROWSERS = [r"C:\Program Files\Google\Chrome\Application\chrome.exe", r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"]
FILM = 3  # The one that the film shows
WORDS = "The lamp was lit when we got here."


def draw(page, png, w, h):
    browser = next(b for b in BROWSERS if Path(b).exists())
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
        subprocess.run([browser, "--headless=new", f"--user-data-dir={profile}", "--no-first-run", "--hide-scrollbars", "--default-background-color=00000000", "--force-device-scale-factor=1",
                        "--virtual-time-budget=20000", f"--window-size={w},{h}", f"--screenshot={png}", page], check=True, capture_output=True, timeout=180)
        for _ in range(300):  # Edge comes back before it is done.
            if png.exists() and png.stat().st_size and png.read_bytes()[-8:-4] == b"IEND":
                return
            time.sleep(.1)
        raise RuntimeError(f"{png} was not drawn")


def drift(picture):
    """The film: a slow move over a picture, there and back."""
    big = Image.open(picture).convert("RGB")

    def frame(i, count, w, h):
        t = .5 - .5 * math.cos(i / count * 2 * math.pi)
        cw, ch = int(big.width * .9), int(big.height * .9)
        x, y = int((big.width - cw) * t), int((big.height - ch) * .5)
        return big.crop((x, y, x + cw, y + ch)).resize((w, h), Image.LANCZOS)
    return frame


def main():
    out = Path(sys.argv[1]).resolve()
    out.mkdir(parents=True, exist_ok=True)
    films = json.loads((here / "films.json").read_text("utf-8"))
    games = json.loads((here / "games.json").read_text("utf-8"))
    page = out / "art.html"
    page.write_text((here / "art.html").read_text("utf-8"), "utf-8")
    (out / "films.js").write_text("const FILMS = " + json.dumps(films + games), "utf-8")
    (out / "films.json").write_text(json.dumps(films), "utf-8")

    def one(job):
        i, kind, w, h = job
        png = out / f"{kind}{i}.png"
        draw(f"{page.as_uri()}?film={i}&w={w}&h={h}" + ("&poster=1" if kind == "poster" else "&logo=1" if kind == "logo" else ""), png, w, h)
        if kind == "logo":
            im = Image.open(png).convert("RGBA").crop((0, 0, w, h))
            im.crop(im.getbbox()).save(png)
            return
        Image.open(png).convert("RGB").crop((0, 0, w, h)).save(out / f"{kind}{i}.jpg", quality=92)
        png.unlink()

    only = [int(a) for a in sys.argv[2:]] or range(len(films))  # Numbers after the folder draw only those again.
    with ThreadPoolExecutor(6) as pool:
        list(pool.map(one, [(i, *k) for i in only for k in (("poster", 840, 1260), ("wide", 2560, 1440), ("logo", 1200, 240))]))
    Image.open(out / f"wide{FILM}.jpg").resize((320, 180), Image.LANCZOS).save(out / "peek.jpg", quality=88)
    # Boxes of games, which the plugin for retro games finds beside a file with the same name.
    (out / "games").mkdir(exist_ok=True)
    with ThreadPoolExecutor(6) as pool:
        list(pool.map(one, [] if sys.argv[2:] else [(len(films) + i, "poster", 1168, 824) for i in range(len(games))]))
    for i, g in enumerate(games if not sys.argv[2:] else []):
        (out / f"poster{len(films) + i}.jpg").replace(out / "games" / f"{g['title']}.jpg")
    media.film(out / "film.mkv", w=1920, h=1080, pq=False, frame=drift(out / f"wide{FILM}.jpg"), words=WORDS)


if __name__ == "__main__":
    main()
