"""Draws the card of Cable TV in the Discover row: cable.py. Needs Edge or Chrome, and Pillow. The two pictures go into src/VibeCast/tiles."""
import sys
import tempfile
from pathlib import Path

from PIL import Image

here = Path(__file__).resolve().parent
sys.path[:0] = [str(here.parent / "site"), str(here.parent)]
from art import draw

OUT = here.parents[1] / "src/VibeCast/tiles"
STARS = "".join(f'<circle cx="{(i * 97 + i * i * 13) % 600}" cy="{(i * 53 + i * i * 7) % 150}" r="{.4 + i % 4 * .22}" fill="#fff" opacity="{.25 + i % 5 * .12}"/>' for i in range(70))
WAVES = "".join(f'<path d="M{262 - r * .5} {76 - r * .86}A{r} {r} 0 0 1 {262 + r * .5} {76 - r * .86}" fill="none" stroke="#8fd0ff" stroke-width="2.4" stroke-linecap="round" opacity="{.62 - i * .13}"/>' for i, r in enumerate((26, 42, 58, 74)))
ROOFS = '<path d="M-5 235V196L40 172 84 196V204H128V186L176 160 224 186V206H270V190L318 164 366 190V206H420V188L470 158 522 188V204H605V235Z" fill="#050d19"/>'
WINDOWS = "".join(f'<rect x="{x}" y="{y}" width="9" height="11" rx="1.5" fill="#ffc766" opacity="{o}"/>' for x, y, o in ((34, 203, .8), (160, 196, .55), (182, 196, .85), (312, 200, .5), (462, 196, .8)))

BACK = f"""<defs><linearGradient id="a" x1="0" y1="0" x2=".25" y2="1"><stop offset="0" stop-color="#07162b"/><stop offset=".55" stop-color="#0f3a68"/><stop offset="1" stop-color="#2f6f9e"/></linearGradient>
<radialGradient id="b" cx=".74" cy=".62" r=".52"><stop offset="0" stop-color="#ffb84d" stop-opacity=".62"/><stop offset=".45" stop-color="#ff8a4d" stop-opacity=".2"/><stop offset="1" stop-color="#ff8a4d" stop-opacity="0"/></radialGradient></defs>
<rect width="600" height="230" fill="url(#a)"/>{STARS}<rect width="600" height="230" fill="url(#b)"/>{ROOFS}{WINDOWS}"""


def guide():
    """The guide on the picture tube."""
    rows, colours = [(0, (52, 38, 40)), (1, (26, 64, 40)), (2, (70, 60)), (3, (40, 30, 60))], ("#e5a00d", "#3b7fb8", "#2f8f83", "#7a5cc0", "#c45a5a")
    out = ""
    for r, cells in rows:
        x, y = 407, 134 + r * 14.5
        out += f'<rect x="381" y="{y}" width="24" height="12.5" rx="2" fill="#1a2c45"/><rect x="386" y="{y + 5}" width="13" height="2.6" rx="1.3" fill="#dfe9f5"/>'
        for i, w in enumerate(cells):
            w = min(w, 541 - x)
            colour = colours[(r * 2 + i) % 5]
            out += f'<rect x="{x}" y="{y}" width="{w}" height="12.5" rx="2" fill="{colour}"/><rect x="{x + 5}" y="{y + 5}" width="{w * .55}" height="2.6" rx="1.3" fill="#fff" opacity=".85"/>'
            x += w + 2
    return out


FRONT = f"""<defs><linearGradient id="w" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#a86a3c"/><stop offset=".5" stop-color="#80471f"/><stop offset="1" stop-color="#552b10"/></linearGradient>
<linearGradient id="s" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#20386e"/><stop offset=".6" stop-color="#e2764f"/><stop offset="1" stop-color="#ffc65c"/></linearGradient>
<linearGradient id="g" x1="0" y1="0" x2=".7" y2="1"><stop offset="0" stop-color="#fff" stop-opacity=".34"/><stop offset=".42" stop-color="#fff" stop-opacity="0"/></linearGradient>
<linearGradient id="d" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#f4f8fc"/><stop offset="1" stop-color="#8ea6bd"/></linearGradient>
<filter id="k" x="-30%" y="-30%" width="160%" height="170%"><feDropShadow dx="0" dy="7" stdDeviation="8" flood-color="#000" flood-opacity=".5"/></filter>
<clipPath id="c"><path d="M376 74Q460 66 546 74 553 134 546 194 460 201 376 194 369 134 376 74Z"/></clipPath></defs>
<g filter="url(#k)">{WAVES}<path d="M262 76L250 118" stroke="#c9d8e6" stroke-width="4" stroke-linecap="round"/><circle cx="262" cy="75" r="6" fill="#ffc04d"/>
<path d="M216 88C214 122 243 147 282 140L250 118Z" fill="url(#d)"/><path d="M216 88C232 90 270 118 282 140 262 134 226 108 216 88Z" fill="#dfe8f1"/><path d="M241 135L228 209H265L254 141Z" fill="#6f879e"/></g>
<g filter="url(#k)"><path d="M452 52L408 6M470 52L516 10" stroke="#d6dde6" stroke-width="3" stroke-linecap="round"/><circle cx="408" cy="6" r="4" fill="#eef3f8"/><circle cx="516" cy="10" r="4" fill="#eef3f8"/>
<path d="M438 57Q461 38 484 57Z" fill="#3a2414"/><path d="M382 206L374 222M566 206L574 222" stroke="#3a1d0a" stroke-width="8" stroke-linecap="round"/>
<rect x="356" y="54" width="236" height="156" rx="18" fill="url(#w)"/><rect x="359" y="57" width="230" height="150" rx="16" fill="none" stroke="#d99b66" stroke-opacity=".5" stroke-width="1.5"/>
<rect x="365" y="64" width="192" height="138" rx="17" fill="#17100b"/></g>
<g clip-path="url(#c)"><rect x="366" y="64" width="190" height="68" fill="url(#s)"/><circle cx="478" cy="112" r="17" fill="#fff0c2"/><path d="M366 132L408 98 440 122 470 104 510 128 556 100V134H366Z" fill="#1c1c3a"/>
<rect x="366" y="128" width="190" height="80" fill="#0c1728"/>{guide()}<rect x="366" y="64" width="190" height="140" fill="url(#g)"/></g>
<circle cx="573" cy="86" r="9" fill="#e9d9c2"/><path d="M573 86L573 79" stroke="#5a3214" stroke-width="2.6" stroke-linecap="round"/><circle cx="573" cy="112" r="9" fill="#e9d9c2"/><path d="M573 112L579 108" stroke="#5a3214" stroke-width="2.6" stroke-linecap="round"/>
{"".join(f'<rect x="565" y="{134 + i * 9}" width="16" height="3.4" rx="1.7" fill="#3a1d0a"/>' for i in range(7))}"""


def main():
    with tempfile.TemporaryDirectory() as work:
        for name, picture in (("back", BACK), ("front", FRONT)):
            page, png = Path(work) / f"{name}.html", Path(work) / f"{name}.png"
            page.write_text(f'<!doctype html><meta charset="utf-8"><style>html,body{{margin:0;background:transparent}}svg{{display:block}}</style><svg xmlns="http://www.w3.org/2000/svg" width="1200" height="460" viewBox="0 0 600 230">{picture}</svg>', "utf-8")
            draw(page.as_uri(), png, 1200, 460)
            if name == "back":
                Image.open(png).convert("RGB").save(OUT / "cable-door.jpg", quality=93, subsampling=0, optimize=True)
            else:
                Image.open(png).convert("RGBA").save(OUT / "cable-door.png", optimize=True)


if __name__ == "__main__":
    main()
