"""Draws the pictures of the app tiles on the home page. Needs Edge or Chrome, and Pillow.

  tiles.py                              the apps of VibeCast, into src/VibeCast/tiles
  tiles.py my-scene.js <folder>         the scenes of another file, such as those of a plugin

Each scene becomes <name>-back.jpg and <name>-front.png, 800 by 530. scenes.js shows how one is written, and docs/make-a-plugin.md how a plugin uses them.
"""
import re
import shutil
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from PIL import Image

here = Path(__file__).resolve().parent
sys.path[:0] = [str(here.parent / "site"), str(here.parent)]
from art import draw


def main():
    scenes = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else here / "scenes.js"
    out = Path(sys.argv[2]).resolve() if len(sys.argv) > 2 else here.parents[1] / "src/VibeCast/tiles"
    out.mkdir(parents=True, exist_ok=True)
    names = re.findall(r"^SCENES\.(\w+)", scenes.read_text("utf-8"), re.M)
    with tempfile.TemporaryDirectory() as work:
        work = Path(work)
        shutil.copy(here / "tiles.html", work)
        shutil.copy(scenes, work / "scene.js")

        def one(job):
            name, layer = job
            png = work / f"{name}-{layer}.png"
            draw(f"{(work / 'tiles.html').as_uri()}?name={name}&layer={layer}", png, 800, 530)
            if layer == "back":
                Image.open(png).convert("RGB").save(out / f"{name}-back.jpg", quality=93, subsampling=0, optimize=True)
            else:
                Image.open(png).convert("RGBA").save(out / f"{name}-front.png", optimize=True)

        with ThreadPoolExecutor(6) as pool:
            list(pool.map(one, [(n, l) for n in names for l in ("back", "front")]))
    print(", ".join(names), "in", out)


if __name__ == "__main__":
    main()
