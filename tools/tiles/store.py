"""The card of the Video store in the Discover row of the home page.

store.py <picture of the entrance> <folder with posters> <where to>
The picture comes from a test copy with invented films: store:entrance.png a moment after the app opened. The posters are poster1.jpg and so on.
"""
import sys
from PIL import Image, ImageDraw, ImageFilter

W, H = 1200, 460
shop, posters, out = sys.argv[1:4]

m = Image.open(shop).convert("RGB")
w = m.width * 0.715
x, y = m.width - w, m.height * 0.235
back = m.crop((int(x), int(y), m.width, int(y + w * H / W))).resize((W, H), Image.LANCZOS).filter(ImageFilter.GaussianBlur(1.6))
plum = Image.new("RGB", (W, H), (38, 17, 58))
ramp = Image.new("L", (W, 1))
for i in range(W):
    k = min(1, max(0, (i / W - 0.22) / 0.42))
    ramp.putpixel((i, 0), int(255 * (0.10 + 0.75 * k * k * (3 - 2 * k))))
Image.composite(back, plum, ramp.resize((W, H))).save(f"{out}/store-door.jpg", quality=90)

# Three cassette boxes, as one holds them.
front = Image.new("RGBA", (W, H), (0, 0, 0, 0))
def box(number, high, cx, cy, turn, side):
    s, wide, deep = 3, int(high * 2 / 3) * 3, 34 * 3
    high *= 3
    b = Image.new("RGBA", (wide + deep, high), (0, 0, 0, 0))
    p = Image.open(f"{posters}/poster{number}.jpg").convert("RGB").resize((wide, high), Image.LANCZOS)
    b.paste(p, (0, 0))
    edge = Image.new("RGBA", (deep, high), side + (255,))
    d = ImageDraw.Draw(edge)
    d.rectangle([0, 0, 5, high], fill=tuple(min(255, c + 60) for c in side) + (255,))
    d.rectangle([deep // 3, high * 0.1, deep * 2 // 3, high * 0.6], fill=(240, 232, 214, 255))
    b.paste(edge.transform((deep, high), Image.QUAD, (0, 0, 0, high, deep, high * 1.0, deep, 0)), (wide, 0))
    b = b.rotate(turn, Image.BICUBIC, expand=True)
    b = b.resize((b.width // s, b.height // s), Image.LANCZOS)
    at = (int(cx - b.width / 2), int(cy - b.height / 2))
    dark = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    dark.paste((6, 2, 12, 190), (at[0] + 8, at[1] + 14), b.getchannel("A"))
    front.alpha_composite(dark.filter(ImageFilter.GaussianBlur(12)))
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    layer.paste(b, at)
    front.alpha_composite(layer)
box(153, 270, 735, 246, 9, (30, 44, 60))
box(47, 270, 1040, 246, -8, (64, 26, 34))
box(152, 330, 888, 236, 1, (52, 30, 78))
front.save(f"{out}/store-door.png", optimize=True)
