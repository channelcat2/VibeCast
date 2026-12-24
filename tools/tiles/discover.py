"""Makes the picture of Discover's card on the home page from a picture of its map: discover.py <shot.png>

The shot comes from a Debug run with VIBECAST_WINDOW=1920x736 and "plugin:open,discover;wait:3500;discover:bare;wait:3000;shot:map.png".
"""
import sys
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter

out = Path(__file__).resolve().parents[2] / "src/VibeCast/tiles/discover-door.jpg"
W, H = 1200, 460
shot = Image.open(sys.argv[1]).convert("RGB").resize((1920, 736), Image.LANCZOS)
# Lies back a little: the top is further away.
big = shot.transform((W * 2, H * 2), Image.PERSPECTIVE, (0.58, 0.17, 150, 0, 0.72, 40, 0, 0.00022, 1), Image.BICUBIC).resize((W, H), Image.LANCZOS)
glow = big.filter(ImageFilter.GaussianBlur(18)).point(lambda v: int(v * 0.55))
picture = ImageChops.screen(big, glow)
shade = Image.new("L", (W, 1))
shade.putdata([int(255 * min(1, max(0.0, (x / W - 0.20) / 0.42)) ** 1.4) for x in range(W)])
night = Image.new("RGB", (W, H))
pen = ImageDraw.Draw(night)
for y in range(H):
    pen.line((0, y, W, y), fill=(22 - 12 * y // H, 14 - 6 * y // H, 58 - 26 * y // H))
Image.composite(picture, night, shade.resize((W, H))).save(out, quality=92, subsampling=0, optimize=True)
print(out, out.stat().st_size)
