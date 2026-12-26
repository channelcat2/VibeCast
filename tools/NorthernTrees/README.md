# The trees of Northern lights

Eight spruces, grown from numbers and lit ahead of time: no models or pictures from anybody else. The graphics card at home only plants them along the shore, bends them in the wind and gives them the light of the curtains (`spruce` and `wood` in `lights.hlsl`).

1. `blender -b -P firs.py -- <work>` renders them, with Blender 5 (tried with 5.3). Numbers after `<work>` render only those trees, so several can run beside each other. `TREES` at its top says how each one looks.
2. `python pack.py <work> ../../src/VibeCast/Themes` puts them into `lights-trees.jpg` (red is what comes back of light from the left, green from the right, blue from the whole sky) and `lights-cover.jpg` (where they are solid). It needs numpy and Pillow.

`tools/ThemeShots` draws the result, such as `ThemeShots <folder> lights:t=200`.
