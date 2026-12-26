# The rooms of Fireside and Arcade, and the road of Neon drive

What these themes show was built and lit ahead of time, as Holiday town is. For the rooms, the graphics card at home only puts a few pictures together and moves what is alive: flames, games on the screens, lamps, weather and the road. Everything is made here, from numbers: there are no models or pictures from anybody else. The games and their names are invented.

It needs Python with Blender as a module (`pip install bpy`), and numpy, scipy, Pillow, opencv-python, OpenEXR and scikit-image. The words on signs use the fonts Archivo Black, Anton, Fira Sans, Montserrat, Caladea and DejaVu Sans, found by `fc-match`: only their pictures are kept. Give each step a `<work>` folder of its own. A small width, such as 960, is enough to look at something. `PART=0.5,1,0,0.5` in front of a step renders only that part of the picture.

**Fireside**

1. `gcc -O3 -march=native -ffast-math -fopenmp fire.c -o fire -lm`, then `./fire <work>/fire.raw 45 240`. This simulates the fire: gas that rises, burns away and swirls between three logs. It takes about five minutes.
2. `python finish.py fire <work>/fire.raw ../../src/VibeCast/Themes` puts 192 moments of it into one picture.
3. `python cabin.py <work> 2560 40` builds the room and renders its light, one group at a time: fire, lamps, small lamps, window. Then `python finish.py cabin <work> ../../src/VibeCast/Themes`.
4. `python outside.py <work> ../../src/VibeCast/Themes 1100 20` makes the forest behind the window.
5. `python cabin.py <work> 3840 300 cat`, then `python finish.py cat <work> ../../src/VibeCast/Themes`, after step 3. This renders the cat (`cat.py`) in 32 poses into one picture: all of it, then its ears and its tail as they move. `fireside.hlsl` lays them over the room and decides when something moves. `GPU=OPTIX` in front makes it a matter of minutes. `PICK=0,12` renders only some poses, by their number.

**Arcade**

1. `python art.py <art>` draws the signs, sides, posters and the carpet.
2. `arcade.py <work> <art> 2560 96` in Blender (`blender -b --factory-startup -P`) builds the room, renders its light, the bare wall, floor and ceiling as far as the crane machines go, how far away everything is, and the shapes of the old cabinets. `OLD=1` in front puts back the claw machine, the pinball tables and the change machine that stood where the crane machines are now.
3. `python finish.py arcade <work> ../../src/VibeCast/Themes` makes the pictures of the theme. The ones there now were made with `python arcaderow.py <work> <old work> <art> <pictures from before> ../../src/VibeCast/Themes`: it keeps the signs as they were, changes their light to what the new room has, and takes everything right of the old cabinets from the new room. It also makes the `room-*` files, from which `Crane/room.hlsl` shows the same room from anywhere.
4. `CraneShots src/VibeCast/Themes home` (`tools/CraneShots`, in Release) draws the crane machines into it: `arcade-cranes.jpg`, `-shape` and `-chase`. Do this again after each change of how the first two machines look, or they change as one goes to them. `CraneShots <folder> Classic:way=1 Classic:way=1:lid=1` draws both sides of that moment, which should be the same.

**Neon drive**

These three run in Blender 5.3 itself (`blender -b --factory-startup -P <file> -- <work>`), and use fonts of Windows for the signs.

1. `road.py -- <work> [names]` builds everything along the road, the cars and the wheels, each as a model with the light of the evening on it. Without names it makes all of them, which takes about three minutes.
2. `roadfar.py -- <work>` makes the city and the hills far away, with the net of light on them.
3. `python roadpack.py <work> ../../src/VibeCast/Themes` puts them into `neon-road.bin`, `neon-walls.jpg` and `neon-far.jpg`.

`RoadTrip.cs` says what stands where along the road and how the car moves, `ThemeRoad.cs` draws it, and `neon.hlsl` makes the sky, the sea, the net of light and the wet road. It also darkens the walls of the houses, so that only windows, signs and their outlines shine.

`finish.py` prints where things are in the pictures: copy that into `fireside.hlsl` or `arcade.hlsl` when something in the room or the camera moves. `ThemePictures.cs` lists the pictures of each theme. `tools/ThemeShots` draws the result.
