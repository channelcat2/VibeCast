# The town of Holiday town

The theme shows a town that was built and lit ahead of time. That way its light is as good as in a film, and the graphics card at home only puts a few pictures together and moves snow, smoke, clouds and lamps over them. Everything is made here, from numbers: there are no models or pictures from anybody else.

1. `python mountains.py <work>/mountains.npy` makes the mountains and lets water wear them down. It needs numba.
2. `blender -b --factory-startup -P town.py -- christmas <work>` builds the town and renders its light with Cycles, one part at a time: the sky, windows and lanterns, and four groups of bulbs. It takes about a minute on an RTX 4090. `size=1720x720 samples=48` is enough to look at something.
3. `python finish.py christmas <work> ../../src/VibeCast/Themes` adds the haze and what shines around lamps, and writes `town-christmas-*.jpg`.
4. `tools/ThemeShots` draws the result: `ThemeShots <folder> holidays:holiday=9:free=1`.

Days are `christmas newyear lunarnewyear valentines stpatricks easter independence halloween thanksgiving` and `spring summer autumn winter`.

People, dogs, skaters, ducks and the cable car are not in the pictures. `src/VibeCast/Themes/TownLife.cs` says where each of them is, and `Place` and `Thing` in `holidays.hlsl` draw them, behind whatever stands nearer. When houses, stalls or the ground change, run `town.py` with `only=life` for `winter` and `summer`, and then `python life.py <work> ../../src/VibeCast/Themes`: it finds the windows, the garlands and how high the ground is.

After each change of `holidays.hlsl`, make its programs again, as for Airplanes: `ThemeShots src/VibeCast/Themes/made made`. Otherwise everybody waits some ten seconds for them after an update.

`src/VibeCast/Themes/holidays.hlsl` puts them together, and `ThemePictures.cs` lists the days. What a day looks like is in `LOOK` and `SKY` of `town.py`, `HAZE` of `finish.py` and `dress()` of `holidays.hlsl`: the colours of the sky have to be the same in all three. On the days with fireworks the first three groups are not bulbs but their light from the left, the middle and the right. Where chimneys and the clock are comes from `<work>/<day>.json`: copy it to `holidays.hlsl` when houses move. They are in the same place on every day.
