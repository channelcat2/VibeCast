# The trees, mountains and stars of Northern lights

Eight spruces, grown from numbers and lit ahead of time: no models or pictures from anybody else. The graphics card at home only plants them along the shore, bends them in the wind and gives them the light of the curtains (`spruce` and `wood` in `lights.hlsl`).

1. `blender -b -P firs.py -- <work>` renders them, with Blender 5 (tried with 5.3). Numbers after `<work>` render only those trees, so several can run beside each other. `TREES` at its top says how each one looks.
2. `python pack.py <work> ../../src/VibeCast/Themes` puts them into `lights-trees.jpg` (red is what comes back of light from the left, green from the right, blue from the whole sky) and `lights-cover.jpg` (where they are solid). It needs numpy and Pillow.

**Mountains:** `python range.py ../../src/VibeCast/Themes` lifts land and lets water wear it down, puts rock and snow on it, and makes `lights-range.jpg` and `lights-air.jpg` (how much air lies before them, and where they are solid). It needs numba too and takes about a minute, the first time some more. The worn land is kept in the temporary folder as `range-worn-*.npz`: delete that after changing `grow` or `wear`. A `1` after the folder makes a coarse one for a quick look.

**Stars:** `python sky.py ../../src/VibeCast/Themes` makes `lights-stars.jpg` and `lights-milky.jpg` in seconds. The bright stars are real ones, typed in with their places, brightness and colours. The faint ones and the clouds of the Milky Way are made by chance. The hour of the stars and the way one looks can follow the folder, such as `22 5`.

`tools/ThemeShots` draws the result, such as `ThemeShots <folder> lights:t=200`.
