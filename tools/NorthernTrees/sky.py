# The night sky of Northern lights: python sky.py <folder of the themes>
# The bright stars stand where they truly do, with their own brightness and colour, as seen towards the north on an evening in autumn at 54 degrees north:
# the Big Dipper low on the left, Polaris out of sight above, Capella on the right and the Milky Way beside it. Places are for the year 2000, to about a tenth of a degree.
# The faint ones, which nobody knows by name, are placed by chance, as many of each brightness as the true sky has, and more of them in the Milky Way.
import sys, numpy as np
from PIL import Image
from scipy.ndimage import map_coordinates, gaussian_filter
LINES, WIDE, HIGH = 1440, 4.0, .63 # lights.hlsl shows it by these.
LAT, SIDEREAL, FACING, NEAR, SHIFT = np.radians(54), np.radians(float(sys.argv[2]) * 15 if len(sys.argv) > 2 else 22 * 15.), np.radians(float(sys.argv[3]) if len(sys.argv) > 3 else 5.), .92, .075
# Right ascension in hours, declination, magnitude, and B-V, which is the colour: below 0 is blue, above 1 orange.
STARS = """
11.062 61.75 1.79 1.07  11.031 56.38 2.37 -.02  11.897 53.69 2.44 .00  12.257 57.03 3.31 .08  12.900 55.96 1.77 -.02  13.399 54.93 2.27 .02  13.792 49.31 1.86 -.19
13.420 54.99 3.99 .16  8.505 60.72 3.36 .84  9.525 63.06 3.67 .33  9.548 51.68 3.17 .46  8.987 48.04 3.14 .19  9.060 47.16 3.60 .00  10.285 42.91 3.45 .03  10.372 41.50 3.05 1.59
11.161 44.50 3.01 1.14  11.767 47.78 3.71 1.18  11.303 31.53 3.79 .59  11.308 33.09 3.48 1.40  9.850 59.04 3.80 .29  12.933 38.32 2.90 -.12  12.562 41.36 4.26 .59  9.351 34.39 3.13 1.55
2.530 89.26 1.98 .60  14.845 74.16 2.08 1.47  15.345 71.83 3.05 .05  17.537 86.59 4.36 .02  16.766 82.04 4.23 .89  15.734 77.79 4.32 .04  16.292 75.76 4.95 .37
14.073 64.38 3.65 -.05  12.558 69.79 3.87 -.13  11.523 69.33 3.84 1.62  15.415 58.97 3.29 1.16  16.031 58.57 4.01 .52  16.400 61.51 2.74 .91  17.146 65.71 3.17 -.12  17.507 52.30 2.79 .98  17.943 51.49 2.23 1.52
5.278 46.00 .08 .80  5.992 44.95 1.90 .08  5.995 37.21 2.62 -.08  4.950 33.17 2.69 1.53  5.033 43.82 2.99 .54  5.109 41.23 3.17 -.18  5.041 41.08 3.75 1.22  5.438 28.61 1.65 -.13  5.992 54.28 3.72 1.00
7.577 31.89 1.58 .03  7.755 28.03 1.14 1.00  6.629 16.40 1.93 .00  6.383 22.51 2.88 1.64  6.248 22.51 3.28 1.60  6.732 25.13 2.98 1.40  7.335 21.98 3.53 .34  7.068 20.57 3.79 .79  7.740 24.40 3.57 .93  6.755 12.90 3.36 .43  7.301 16.54 3.58 .11  7.185 30.25 4.41 1.26  7.429 27.80 3.79 1.03  7.599 26.90 4.06 1.54
4.599 16.51 .85 1.54  3.791 24.11 2.87 -.09  3.819 24.05 3.63 -.08  3.747 24.11 3.70 -.11  3.763 24.37 3.87 -.07  3.772 23.95 4.18 -.06  3.753 24.47 4.30 -.11  3.820 24.14 5.09 -.08  4.477 19.18 3.53 1.01  4.330 15.63 3.65 .99  4.382 17.54 3.76 .98  4.478 15.87 3.40 .18  5.627 21.14 3.00 -.19
3.405 49.86 1.79 .48  3.136 40.96 2.12 -.05  3.902 31.88 2.85 .12  3.964 40.01 2.89 -.18  3.080 53.51 2.93 .70  3.715 47.79 3.01 -.13  3.086 38.84 3.39 1.65  2.845 55.90 3.76 1.68  3.158 44.86 3.80 .98  3.753 42.58 3.77 .42  3.151 49.61 4.05 .59  4.249 48.41 4.14 .03  3.983 35.79 4.04 .01  4.110 50.35 4.29 -.02
.153 59.15 2.27 .34  .675 56.54 2.23 1.17  .945 60.72 2.47 -.15  1.430 60.24 2.68 .13  1.907 63.67 3.38 -.15  .818 57.82 3.44 .57  .617 53.90 3.66 -.20  2.484 67.40 4.52 .15
4.901 66.34 4.29 .03  5.057 60.44 4.03 .92  4.955 53.75 4.44 -.02  3.484 59.94 4.21 .41  3.839 65.53 4.47 1.88  6.314 69.32 4.80 1.33  7.000 76.98 4.55 1.36
9.351 34.39 3.13 1.55  9.314 36.80 3.82 .06  8.381 43.19 4.25 1.55  7.445 49.21 4.64 1.45  8.746 28.76 4.02 1.01  8.721 21.47 4.66 .02  8.745 18.15 3.94 1.08  8.275 9.19 3.52 1.48
10.139 11.97 1.35 -.11  10.333 19.84 2.01 1.13  10.122 16.76 3.52 -.03  9.764 23.77 2.98 .80  9.879 26.01 3.88 1.22  10.278 23.42 3.44 .31  11.235 20.52 2.56 .12  11.237 15.43 3.34 -.01  11.818 14.57 2.14 .09
5.919 7.41 .50 1.85  5.419 6.35 1.64 -.22  5.585 9.93 3.39 -.18  7.655 5.22 .34 .42  7.453 8.29 2.90 -.09  2.120 23.46 2.00 1.15  1.911 20.81 2.64 .13  2.065 42.33 2.26 1.37  1.162 35.62 2.06 1.58  2.159 34.99 3.00 .14
14.261 19.18 -.05 1.23  14.535 38.31 3.03 .19  15.032 40.39 3.50 .97  14.273 46.09 4.18 .08  14.225 51.79 4.54 .20  18.616 38.78 .03 .00  20.690 45.28 1.25 .09  20.371 40.26 2.20 .68  19.750 45.13 2.87 -.03  19.495 51.73 3.79 .14  19.285 53.37 3.77 .96
21.310 62.59 2.44 .22  21.478 70.56 3.23 -.22  23.656 77.63 3.21 1.03  22.828 66.20 3.52 1.05  22.181 58.20 3.35 1.57"""
a = np.array(STARS.split(), float).reshape(-1, 4); r = np.random.default_rng(3)
way = lambda ra, dec: np.stack([np.cos(dec) * np.cos(ra), np.cos(dec) * np.sin(ra), np.sin(dec)], -1)
pole = way(np.radians(192.859), np.radians(27.128)); middle = way(np.radians(266.405), np.radians(-28.936)) # Of the Milky Way.

def cloud(v, cell, octaves, seed, gain=.55):
    """Smooth chance on the sky, from about -1 to 1."""
    q = np.random.default_rng(seed); s = 0; f = 1
    for _ in range(octaves):
        s = s + f * map_coordinates(q.uniform(-1, 1, (32, 32, 32)), np.moveaxis(v, -1, 0) / cell + 7.3, order=1, mode='grid-wrap'); cell /= 2.1; f *= gain
    return s

def milky(v):
    """How bright the Milky Way is, with the dust that lies before it."""
    off = v @ pole; along = np.arctan2(v @ np.cross(pole, middle), v @ middle)
    off = off + .035 * cloud(v, .30, 3, 5); glow = np.exp(-(off / .115) ** 2) * .85 + np.exp(-(off / .24) ** 2) * .16
    glow *= (.72 + .28 * np.cos(along)) * np.clip(1 + .95 * cloud(v, .13, 6, 6, .62), .08, 2.2)
    dust = np.clip(cloud(v, .15, 6, 8, .6) * 1.7 + .22, 0, 1) * np.exp(-((off + .02) / .075) ** 2)
    return glow * (1 - .78 * dust)

def place(v):
    """Where on the screen a way into the sky is: across, with the middle at 0, and down from the top. Nothing behind us."""
    x, y, z = v[..., 0], v[..., 1], v[..., 2]; c, s = np.cos(SIDEREAL), np.sin(SIDEREAL)
    south, west = c * x + s * y, s * x - c * y                         # The sky turns around the pole.
    up = np.sin(LAT) * z + np.cos(LAT) * south; north = np.cos(LAT) * z - np.sin(LAT) * south; east = -west
    ahead = north * np.cos(FACING) + east * np.sin(FACING); right = east * np.cos(FACING) - north * np.sin(FACING)
    f = np.where(ahead > .05, NEAR / np.maximum(ahead, .05), np.nan); return right * f, HIGH - (up * f - SHIFT) / 1.05
def back(px, py):
    right, up, ahead = px, (HIGH - py) * 1.05 + SHIFT, np.full(np.shape(px), NEAR); l = np.sqrt(right ** 2 + up ** 2 + ahead ** 2); right, up, ahead = right / l, up / l, ahead / l
    north = ahead * np.cos(FACING) - right * np.sin(FACING); east = ahead * np.sin(FACING) + right * np.cos(FACING); z = np.sin(LAT) * up + np.cos(LAT) * north; south = np.cos(LAT) * up - np.sin(LAT) * north
    c, s = np.cos(SIDEREAL), np.sin(SIDEREAL); return np.stack([c * south - s * east, s * south + c * east, z], -1)

# Between magnitude 4.3 and 7.2 each step of one has some 2.9 times as many stars, 14000 up to 7 in the whole sky.
n = 17500; m = 7.2 + np.log(r.random(n)) / np.log(2.9); v = r.normal(size=(n, 3)); v /= np.linalg.norm(v, axis=1, keepdims=True); keep = (m > 4.3) & (r.random(n) < .42 + .75 * milky(v)); v, m = v[keep], m[keep]
colour = np.where(r.random(len(m)) < .45, r.normal(.05, .12, len(m)), r.normal(1.0, .3, len(m)))
v = np.concatenate([way(np.radians(a[:, 0] * 15), np.radians(a[:, 1])), v]); m = np.concatenate([a[:, 2], m]); colour = np.concatenate([a[:, 3], colour])
w, h = round(WIDE * LINES), round(HIGH * LINES); sky = np.zeros((h, w, 3)); x, y = place(v); x = (x + WIDE / 2) * LINES; y = y * LINES; seen = 0
for i in np.nonzero((x > -20) & (x < w + 20) & (y > -20) & (y < h + 20))[0]:
    # An eye sees a star of the second magnitude not forty times as bright as one of the sixth. Bright ones look larger.
    light = 2.3 * 10 ** (-.4 * .60 * (m[i] - .8)); core = .74 + .24 * max(0, 3.6 - m[i]) ** .9; t = np.clip(colour[i], -.2, 1.7)
    tint = np.array([np.interp(t, [-.2, .3, .7, 1.7], q) for q in ([.70, .95, 1.06, 1.18], [.83, .97, .98, .82], [1.22, 1.05, .84, .56])])
    ix, iy = int(x[i]), int(y[i]); gy, gx = np.mgrid[iy - 14:iy + 15, ix - 14:ix + 15]; d = (gx + .5 - x[i]) ** 2 + (gy + .5 - y[i]) ** 2
    dot = light * np.exp(-d / (2 * core ** 2)) + (light * .055 * np.exp(-np.sqrt(d) / 2.4) * (1 - np.clip(np.sqrt(d) / 14, 0, 1)) if m[i] < 3.4 else 0)
    ok = (gy >= 0) & (gy < h) & (gx >= 0) & (gx < w); np.add.at(sky, (gy[ok], gx[ok]), dot[ok][:, None] * tint); seen += abs(x[i] / LINES - WIDE / 2) < .889 and m[i] < 6.5
py, px = np.mgrid[0:h:3, 0:w:3] + 1.5; band = milky(back(px / LINES - WIDE / 2, py / LINES)); band = np.asarray(Image.fromarray(band.astype(np.float32)).resize((w, h), Image.BICUBIC))
print(seen, 'stars down to 6.5 on a screen of 16:9, the Milky Way at most', band.max().round(2))
for name, ra, dec in (('Dubhe', 11.062, 61.75), ('Alkaid', 13.792, 49.31), ('Capella', 5.278, 46), ('Castor', 7.577, 31.89), ('Mirfak', 3.405, 49.86)): print(name, *[q.round(2) for q in place(way(np.radians(ra * 15), np.radians(dec)))])
eight = lambda c: (np.clip(c, 0, 1) * 255 + .5).astype(np.uint8)
Image.fromarray(eight(np.sqrt(sky / 1.6))).save(f'{sys.argv[1]}/lights-stars.jpg', quality=93, subsampling=0, optimize=True)
Image.fromarray(eight(np.sqrt(np.clip(band, 0, 1)))).convert('RGB').save(f'{sys.argv[1]}/lights-milky.jpg', quality=88, optimize=True)
