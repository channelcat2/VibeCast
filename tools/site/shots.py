"""Takes the pictures of the site and the README again: shots.py <work folder> [name ...]. Everything runs on Desktop 1, and not while somebody is there.

First, once: art.py <work folder>/media, and Debug builds of src/VibeCast (with -p:Version=<the latest>, which the home page shows) and tools/DemoServer.
The games need three free test programs in <work folder>/roms: test.sfc, test.nes and test.gba, such as the 240p Test Suite.
"""
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from PIL import Image

root = Path(__file__).resolve().parents[2]
work = Path(sys.argv[1]).resolve()
pictures = root / "docs" / "pictures"
PORT = int(os.environ.get("PORT", 32611))  # Another one while a second copy of this runs.
# SIZE=1600x900 for a screen that has no room for 1920x1080, where Windows would make the window narrower.
GAMES = {"VIBECAST_RETRO_QUIET": "1", "VIBECAST_RETRO_PADS": "2"}  # No sound, and two controllers that are not there.
FILM = "wait:3500;Down;Select;playing;"

# Settings, plugins to add, more of the environment, and the script. shot:x.png becomes docs/pictures/x.webp.
JOBS = {
    "home": ({}, [], {}, "wait:4500;shot:home.png;Down;wait:1500;Down;wait:2500;shot:home-rows.png"),
    "menu": ({}, [], {}, FILM + "wait:1500;Escape;wait:1500;shot:menu.png"),
    "themes": ({"Previews": False, "Theme": "sea"}, [], {"VIBECAST_NOW": "2026-06-20T20:50"}, "wait:6000;theme:choose;wait:2500;shot:themes.png"),
    "flights": ({"Previews": False, "Theme": "planes", "Place": {"Name": "Harbour City", "Latitude": 45, "Longitude": -120}}, [], {"VIBECAST_NOW": "2026-06-20T16:30", "VIBECAST_OUTSIDE": str(Path(__file__).parent / "outside")}, "wait:10200;shot:flights.png"),  # Nobody flies there.
    "airplanes": ({"Previews": False, "Theme": "planes", "Place": {"Name": "Harbour City", "Latitude": 45, "Longitude": -120}}, [], {"VIBECAST_NOW": "2026-06-20T16:30", "VIBECAST_OUTSIDE": str(Path(__file__).parent / "outside")}, "wait:8000;plugin:open,planes;wait:3000;Right;wait:6000;shot:airplanes.png"),
    "arcade": ({"Previews": False, "Theme": "arcade", "CraneLast": "Bridge", "CraneToys": {"bear": 1}}, [], {}, "wait:3500;arcade:open;wait:4500;shot:arcade.png;Left;wait:900;Select;wait:1200;arcade:hold,right;wait:1100;arcade:free,right;wait:600;shot:arcade-claw.png"),
    "arrange": ({"Previews": False}, [], {}, "wait:3500;Right;Right;wait:600;Menu;wait:600;Select;wait:500;Right;wait:900;shot:arrange.png"),
    "profiles": ({"ViewerNow": "main", "Viewers": [{"Id": "main", "Name": "Alex", "Avatar": "robot", "Colour": 4}, {"Id": "a1", "Name": "Emma", "Avatar": "penguin", "Colour": 6},
        {"Id": "a2", "Name": "Noah", "Avatar": "fox", "Colour": 0}]}, [], {}, "wait:4500;Right;wait:900;shot:profiles.png"),
    "browse": ({"Previews": False}, [], {}, "wait:3500;Select;wait:2500;Up;wait:400;Right;wait:200;Select;wait:3000;Right;Right;Right;Right;wait:2000;shot:films.png;Left;wait:1500;Select;wait:3000;shot:title.png;Back;wait:900;Up;Up;Right;Select;wait:2000;Select;wait:3000;shot:series.png"),
    "play": ({}, [], {}, FILM + "wait:1500;Down;wait:900;shot:playing.png;about;wait:900;shot:description.png"),
    "providers": ({"Previews": False}, [], {"VIBECAST_WPFSHOT": "1"}, "wait:3500;plugin:open,cable;wait:6000;Right;Right;Right;wait:4500;shot:cable-providers.png"),  # As when it opens for the first time.
    "cable": ({"CableChannel": "films/adventure", "CableProvider": "mix"}, [], {}, "wait:3500;plugin:open,cable;wait:7000;shot:cable-guide.png;Select;wait:5000;shot:cable-channel.png"),
    "remotes": ({}, [], {}, "wait:3000;section:Remotes;wait:900;shot:remotes.png"),
    "welcome": (None, [], {"VIBECAST_WELCOME": "1"}, "wait:3800;shot:welcome.png"),  # No settings, as on a new PC.
    "plugins": ({}, ["filters"], {}, "wait:3000;section:Plugins;wait:4000;shot:plugins.png"),
    "filters": ({}, ["filters"], {}, FILM + "wait:6500;filter:crt,trinitron;wait:900;shot:f-crt.png;filter:vhs;wait:900;shot:f-vhs.png;filter:mono;wait:900;shot:f-mono.png;filter:grain;wait:900;shot:f-grain.png;filter:radiance,brilliant;wait:800;shot:f-radiance.png"),
    "games": ({}, ["filters", "retro"], GAMES, "wait:3000;plugin:open,retro;wait:9000;Down;wait:2500;Right;Right;wait:2500;shot:games.png;Play;wait:7000;shot:game.png;Escape;wait:1000;shot:game-menu.png"),
    "room": ({}, ["filters", "retro"], GAMES, "wait:3000;plugin:open,retro;wait:11500;Right;Right;wait:1500;Select;wait:2900;shot:room.png"),
}


def app(data, script, more):
    exe = next(root.glob("src/VibeCast/bin/Debug/*/win-x64/VibeCast.exe"))
    env = os.environ | more | {"VIBECAST_SERVER": f"http://127.0.0.1:{PORT}", "VIBECAST_WINDOW": os.environ.get("SIZE", "1920x1080"), "VIBECAST_DATA": str(data), "VIBECAST_MOTION": "1", "VIBECAST_DESKTOP": os.environ.get("VIBECAST_DESKTOP", "first"), "VIBECAST_SCRIPT": script + ";quit"}
    subprocess.run([exe], env=env, timeout=110, capture_output=True)
    said = (data / "dev.txt").read_text("utf-8", "replace")
    if "NOT MOVED" in said or "Exception" in said:
        raise RuntimeError(said)


def games(data, view):
    """Puts the invented games beside their boxes. The plugin would shrink the boxes itself, but slowly while its window is behind others."""
    folder, kept = work / "media" / "games", data / "plugin-data" / "retro"
    (kept / "boxes").mkdir(parents=True, exist_ok=True)
    (kept / "settings.json").write_text(json.dumps({"Folder": str(folder), "Covers": False, "View": view}))
    for i, g in enumerate(json.loads((root / "tools/site/games.json").read_text("utf-8"))):
        rom = (work / "roms" / f"test.{g['file']}").read_bytes()
        (folder / f"{g['title']}.{g['file']}").write_bytes(rom + bytes([i + 1]) * (4 if g["file"] == "gba" else 1024))  # Each needs a checksum of its own.
        box = folder / f"{g['title']}.jpg"
        ticks = box.stat().st_mtime_ns // 100 + 621355968000000000
        name = hashlib.sha256(f"{box}|{box.stat().st_size}|{ticks}".encode()).hexdigest()[:24].upper()
        Image.open(box).resize((584, 412), Image.LANCZOS).save(kept / "boxes" / f"{name}.jpg", quality=92)


def take(name):
    settings, plugins, more, script = JOBS[name]
    data = work / f"shots-{name}"
    shutil.rmtree(data, ignore_errors=True)
    data.mkdir(parents=True)
    version = re.search(r"^## (\d\S*)", (root / "CHANGES.md").read_text("utf-8"), re.M)[1]
    if settings is not None:
        (data / "settings.json").write_text(json.dumps({"Sounds": False, "AutoUpdate": False, "LastVersion": version} | settings))
    if plugins:
        app(data, "wait:2500;" + ";".join(f"plugin:add,{p}" for p in plugins) + ";wait:500", more)
    if "retro" in plugins:
        games(data, "room" if name == "room" else "list")
    app(data, script, more)
    for png in data.glob("*.png"):
        if not png.name.startswith("f-"):
            shot(png).save(pictures / f"{png.stem}.webp", quality=88, method=6)
    if name == "filters":
        strips(data)


def shot(png):
    """As large as the site shows it, whatever the scale of the screen was."""
    return Image.open(png).convert("RGB").resize((1920, 1080), Image.LANCZOS)


def strips(data):
    """One picture of the film, with a filter on each fifth of it."""
    names = ["crt", "vhs", "mono", "grain", "radiance"]
    whole = Image.new("RGB", (1920, 1080))
    for i, n in enumerate(names):
        left = 1920 * i // len(names)
        whole.paste(shot(data / f"f-{n}.png").crop((left, 0, left + 1920 // len(names), 1080)), (left, 0))
        if i:
            whole.paste((255, 255, 255), (left - 1, 0, left + 2, 1080))
    whole.save(pictures / "filters.webp", quality=90, method=6)
    tube = Image.open(data / "f-crt.png").convert("RGB")
    w, h = tube.width // 5, tube.height // 5
    tube.crop((left := int(tube.width * .62), top := int(tube.height * .12), left + w, top + h)).resize((1920, 1080), Image.LANCZOS).save(pictures / "tube.webp", quality=88, method=6)


def main():
    pictures.mkdir(parents=True, exist_ok=True)
    server = subprocess.Popen([next(root.glob("tools/DemoServer/bin/Debug/*/DemoServer.exe")), work / "media", str(PORT)], stdout=subprocess.DEVNULL,
                              env=os.environ | ({"FAKE_NETWORKS": "1"} if sys.argv[2:] == ["providers"] else {}))  # Alone, that one shows channels for every provider.
    try:
        with ThreadPoolExecutor(4) as pool:
            list(pool.map(take, sys.argv[2:] or JOBS))
    finally:
        server.kill()


if __name__ == "__main__":
    main()
