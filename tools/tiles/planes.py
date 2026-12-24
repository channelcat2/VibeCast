"""Makes the tile of Airplanes out of two pictures by tools/ThemeShots: planes.py <folder>. In that folder:

  SIZE=1200x800 ThemeShots <folder> tile "planes:hour=8:free=1:cloud=0.45:look=0.2:up=-0.05:ey=2.4"
"""
import sys
from pathlib import Path

from PIL import Image, ImageEnhance

folder, out = Path(sys.argv[1]), Path(__file__).resolve().parents[2] / "src/VibeCast/tiles"
sky = Image.open(next(p for p in sorted(folder.glob("*-planes.png")))).convert("RGB").resize((800, 530), Image.LANCZOS)
sky = ImageEnhance.Color(sky).enhance(1.25)
# Darker and bluer to the lower left, where the name stands.
shade = Image.new("L", sky.size)
shade.putdata([int(210 * min(1, max(0, 0.30 + 0.75 * y / 530 - 0.55 * x / 800))) for y in range(530) for x in range(800)])
sky.paste(Image.new("RGB", sky.size, (10, 38, 84)), mask=shade)
sky.save(out / "planes-back.jpg", quality=93, subsampling=0, optimize=True)

plane = Image.open(folder / "tile.png").convert("RGBA")
plane = plane.crop(plane.getbbox())
plane = plane.rotate(13, Image.BICUBIC, expand=True)
wide = 500
plane = plane.resize((wide, plane.height * wide // plane.width), Image.LANCZOS)
front = Image.new("RGBA", (800, 530))
front.alpha_composite(plane, (268, 52))
front.save(out / "planes-front.png", optimize=True)
