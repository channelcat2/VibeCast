# The mountains of Northern lights: land that is lifted and worn down by water, as true ranges are, then seen from the lake.
#   python range.py <folder of the themes> [looks: 1 draws a quarter as fine]
# In lights-range.jpg red is what comes back of light from the upper left, green from the upper right, blue from the whole sky.
# In lights-air.jpg green is where the mountains are solid, and red how much air lies before them. Everything is 1 for the height of the screen.
import heapq, os, sys, tempfile, numpy as np
from numba import njit, prange, set_num_threads
from scipy.ndimage import zoom
from PIL import Image
set_num_threads(16)
to, coarse = sys.argv[1], int(sys.argv[2]) if len(sys.argv) > 2 else 0
WIDE, DEEP, HIGH, LINES = 4.0, 1.7, 0.3125, 1440
r = np.random.default_rng(12)

@njit(parallel=True)
def soft(a, wide):
    """Blurs it, on all threads. It closes at the sides."""
    nz, nx = a.shape; n = max(1, int(wide * 3 + .5)); w = np.exp(-.5 * (np.arange(-n, n + 1) / wide) ** 2).astype(np.float32); w /= w.sum()
    b = np.zeros((nz, nx), np.float32); c = np.zeros((nz, nx), np.float32)
    for z in prange(nz):
        for k in range(-n, n + 1):
            i = min(max(z + k, 0), nz - 1); f = w[k + n]
            for x in range(nx): b[z, x] += f * a[i, x]
    for z in prange(nz):
        line = np.empty(nx + 2 * n, np.float32)
        for x in range(nx + 2 * n): line[x] = b[z, (x - n) % nx]
        for k in range(2 * n + 1):
            f = w[k]
            for x in range(nx): c[z, x] += f * line[x + k]
    return c

@njit(parallel=True)
def pick(g, z, x):
    """What g has between its numbers, by the curve of Catmull and Rom. It closes at the sides."""
    nz, nx = g.shape; out = np.empty(z.shape, np.float32)
    for i in prange(z.shape[0]):
        w = np.empty(4, np.float32); v = np.empty(4, np.float32)
        for j in range(z.shape[1]):
            a = int(np.floor(z[i, j])); b = int(np.floor(x[i, j])); f = z[i, j] - a; t = x[i, j] - b; s = 0.
            w[0] = t * (-.5 + t * (1 - .5 * t)); w[1] = 1 + t * t * (1.5 * t - 2.5); w[2] = t * (.5 + t * (2 - 1.5 * t)); w[3] = t * t * (.5 * t - .5)
            v[0] = f * (-.5 + f * (1 - .5 * f)); v[1] = 1 + f * f * (1.5 * f - 2.5); v[2] = f * (.5 + f * (2 - 1.5 * f)); v[3] = f * f * (.5 * f - .5)
            for k in range(4):
                c = min(max(a + k - 1, 0), nz - 1)
                for m in range(4): s += v[k] * w[m] * g[c, (b + m - 1) % nx]
            out[i, j] = s
    return out

def cloud(nz, nx, cell, octaves, seed, gain=.5):
    """Smooth chance from about -1 to 1 that closes at the sides."""
    q = np.random.default_rng(seed); out = np.zeros((nz, nx), np.float32); a = 1; z, x = np.mgrid[0:nz, 0:nx].astype(np.float32)
    for k in range(octaves):
        gx = max(2, round(nx / cell)); out += a * pick(q.uniform(-1, 1, (int(nz / cell) + 4, gx)).astype(np.float32), z / np.float32(cell) + 1, x * np.float32(gx / nx)); a *= gain; cell /= 2.03
        if cell < 1.2: break
    return out

@njit
def flood(H, nz, nx):
    """Fills every hollow until water runs out of it (Barnes 2014). Otherwise it would be lifted for ever."""
    seen = np.zeros(nz * nx, np.bool_); q = [(H[0], 0)]; seen[0] = True
    for i in list(range(1, nx)) + list(range((nz - 1) * nx, nz * nx)): heapq.heappush(q, (H[i], i)); seen[i] = True
    while q:
        a, i = heapq.heappop(q); z = i // nx; x = i % nx
        for dz in (-1, 0, 1):
            for dx in (-1, 0, 1):
                if z + dz < 0 or z + dz >= nz: continue
                j = (z + dz) * nx + (x + dx) % nx
                if seen[j]: continue
                seen[j] = True
                if H[j] <= a: H[j] = a + 1e-6
                heapq.heappush(q, (H[j], j))

@njit
def wear(h, lift, hard, dx, dt, steps, steep):
    """Rivers cut down as fast as their water and their slope allow (Braun and Willett 2013), and slopes too steep to stand slide."""
    nz, nx = h.shape; n = nz * nx; H = h.ravel(); L = lift.ravel(); K = hard.ravel()
    to = np.zeros(n, np.int64); far = np.zeros(n); order = np.zeros(n, np.int64); water = np.zeros(n)
    count = np.zeros(n + 1, np.int64); fill = np.zeros(n, np.int64); child = np.zeros(n, np.int64); stack = np.zeros(n, np.int64)
    for s in range(steps):
        if s % 10 == 0: flood(H, nz, nx)
        count[:] = 0
        for z in range(nz):
            for x in range(nx):
                i = z * nx + x; to[i] = i; far[i] = dx; best = 0.
                if z == 0 or z == nz - 1: continue
                for a in (-1, 0, 1):
                    for b in (-1, 0, 1):
                        if a == 0 and b == 0: continue
                        j = (z + a) * nx + (x + b) % nx; d = dx * (1.41421356 if a and b else 1.); g = (H[i] - H[j]) / d
                        if g > best: best = g; to[i] = j; far[i] = d
        for i in range(n):
            if to[i] != i: count[to[i] + 1] += 1
        for i in range(n): count[i + 1] += count[i]
        fill[:] = count[:-1]
        for i in range(n):
            if to[i] != i: child[fill[to[i]]] = i; fill[to[i]] += 1
        m = 0; top = 0
        for i in range(n):
            if to[i] != i: continue
            stack[top] = i; top += 1
            while top:
                top -= 1; c = stack[top]; order[m] = c; m += 1
                for k in range(count[c], count[c + 1]): stack[top] = child[k]; top += 1
        water[:] = dx * dx
        for k in range(n - 1, -1, -1):
            i = order[k]
            if to[i] != i: water[to[i]] += water[i]
        for k in range(n):
            i = order[k]; z = i // nx
            if z == 0 or z == nz - 1: H[i] = 0; continue
            H[i] += L[i] * dt
            if to[i] != i:
                f = K[i] * dt * water[i] ** .45 / far[i]; low = H[to[i]]; H[i] = (H[i] + f * low) / (1 + f)
                if H[i] > low + steep * far[i]: H[i] = low + steep * far[i]
    return water.copy().reshape(nz, nx)

def grow():
    n = 90; h = None
    for level in range(3 if coarse else 4):
        nz, nx = round(DEEP * n), round(WIDE * n); z, x = np.mgrid[0:nz, 0:nx] / n; x = x - WIDE / 2
        # Three high mountains, where they were, more of them for wide screens, and lower hills between and before them.
        lift = .13 + .17 * np.clip(cloud(nz, nx, n * .55, 3, 5), -.6, 1)
        for px, pz, wide, much in [(-.84, .82, .23, 1.10), (-.03, 1.00, .26, .92), (.66, .86, .27, 1.30), (-1.52, .95, .28, 1.0), (1.42, .92, .25, 1.0), (.27, .55, .16, .28), (-.42, .60, .18, .32), (1.02, .5, .2, .4), (-1.2, .5, .2, .4)]:
            lift += much * 1.5 * np.exp(-np.hypot(x - px, (z - pz) * .85) / (wide * .62))
        lift *= np.clip((z - .06) / .50, 0, 1) ** 1.8 * np.clip((DEEP - z) / .3, 0, 1)
        hard = 1 + .55 * cloud(nz, nx, n * .16, 4, 9)
        if h is None: h = (.02 * r.random((nz, nx))).astype(np.float64)
        else: h = zoom(h, (nz / h.shape[0], nx / h.shape[1]), order=1, mode='grid-wrap', grid_mode=True) + .0016 * 90 / n * r.random((nz, nx))
        water = wear(h, lift.astype(np.float64), (7.0 * np.clip(hard, .3, 2)).astype(np.float64), 1 / n, .02, [260, 90, 45, 22][level], 1.45); n *= 2
    return h, water, n // 2

@njit(parallel=True)
def horizons(h, dx, dirs, reach):
    """For each way over the ground, the slope of the highest land seen in it."""
    nz, nx = h.shape; out = np.zeros((len(dirs), nz, nx), np.float32)
    for z in prange(nz):
        for x in range(nx):
            for k in range(len(dirs)):
                best = 0.; d = 1.5
                while d < reach:
                    a = z + dirs[k, 1] * d; b = x + dirs[k, 0] * d
                    if a < 0 or a > nz - 1: break
                    g = (h[int(a), int(b) % nx] - h[z, x]) / (d * dx)
                    if g > best: best = g
                    d *= 1.09; d += .4
                out[k, z, x] = best
    return out

@njit(parallel=True)
def runs(q, gz, gx, steps):
    """Chance drawn out the way that stones and snow fall."""
    nz, nx = q.shape; out = np.empty(q.shape, np.float32)
    for z in prange(nz):
        for x in range(nx):
            s = 0.; 
            for side in (-1., 1.):
                a = float(z); b = float(x)
                for k in range(steps):
                    i = min(max(int(a), 0), nz - 1); j = int(b) % nx; s += q[i, j]; u = gz[i, j]; v = gx[i, j]; l = side / (np.sqrt(u * u + v * v) + 1e-6); a += u * l; b += v * l
            out[z, x] = s
    return out / out.std()

@njit(parallel=True)
def see(y, c, px, lines):
    """Looks along the ground, from the front to the back: what stands higher than all before it is seen."""
    nz, nx = y.shape; out = np.zeros((lines, nx, c.shape[2] + 1), np.float32)
    for x in prange(nx):
        up = 0
        for z in range(nz):
            t = int(y[z, x] / px)
            if t > lines: t = lines
            if t <= up: continue
            low = y[z - 1, x] / px if z else 0.; high = y[z, x] / px
            for k in range(up, t):
                f = min(max((k + .5 - low) / max(high - low, 1e-6), 0.), 1.) if z else 1. # A steep place fills several lines.
                for i in range(c.shape[2]): out[lines - 1 - k, x, i] = c[max(z - 1, 0), x, i] * (1 - f) + c[z, x, i] * f
                out[lines - 1 - k, x, -1] = 1
            up = t
    return out

kept = os.path.join(tempfile.gettempdir(), f'range-worn-{coarse}.npz') # Wearing it down takes longest. Delete this after changing grow or wear.
if not os.path.exists(kept): h, water, n = grow(); np.savez(kept, h=h, water=water, n=n)
kept = np.load(kept); h, water, n = kept['h'], kept['water'], int(kept['n']); print('worn', h.shape, h.max().round(3), flush=True)
h *= np.clip((1.50 - np.arange(len(h))[:, None] / n) / .22, 0, 1); 
x = np.arange(h.shape[1]) / n - WIDE / 2 # High mountains stand apart, with passes between them.
h *= .42 + .58 * np.max([m * np.exp(-(np.abs(x - at) / wide) ** 1.5) for at, wide, m in ((-.80, .26, .86), (-.10, .24, .92), (.62, .25, 1.12), (-1.52, .28, 1), (1.40, .27, 1.05), (.27, .14, .55), (1.02, .16, .55), (-1.16, .15, .55))], 0)
h *= .290 / h.max() # Behind the range nothing is seen.
ways = [(np.cos(a), np.sin(a)) for a in np.arange(12) * np.pi / 6]
SIDE = np.array([-.80, .52, -.42]), np.array([.80, .52, -.42]) # Right, up and away from us.
flat = [s[[0, 2]] / np.hypot(s[0], s[2]) for s in SIDE]
q = horizons(soft(h, .7), 1 / n, np.array(ways + flat), n * .5)
open_ = (1 - q[:12] / np.sqrt(1 + q[:12] ** 2)).mean(0)
lit = [1 / (1 + np.exp((q[12 + k] - SIDE[k][1] / np.hypot(SIDE[k][0], SIDE[k][2])) * 14)) for k in (0, 1)]
fine = 720 if coarse else LINES * 2; f = fine / n
nz, nx = round(h.shape[0] * f), round(h.shape[1] * f)
# Water ran in eight directions only. Bending the land a little takes those straight lines away.
bent = [(i + .5) / f - .5 + n * (.030 * cloud(nz, nx, fine * .17, 2, 80 + k) + .0035 * cloud(nz, nx, fine * .035, 3, 90 + k)) for k, i in enumerate(np.mgrid[0:nz, 0:nx].astype(np.float32))]
big = lambda a: pick(a.astype(np.float32), bent[0].astype(np.float32), bent[1].astype(np.float32))
H = big(soft(h, .45)); rill = big(soft(np.log(water * n * n), .6))
gz, gx = np.gradient(soft(H, 1.0 * f / 2), 1 / fine); steep = np.hypot(gx, gz)
# Rock breaks in ledges and ribs, the more the steeper it is.
rough = cloud(nz, nx, fine * .030, 6, 31, .58)
wz, wx = [soft(g, fine * .004) for g in (gz, gx)]
ribs = .65 * runs(soft(r.standard_normal((nz, nx), np.float32), fine * .0011), wz, wx, round(fine * .016)) + .38 * runs(soft(r.standard_normal((nz, nx), np.float32), fine * .0004), wz, wx, round(fine * .008))
H += np.clip(steep - .35, 0, 1.2) * (.0036 * rough + .0010 * ribs) * np.clip(H * 12, 0, 1)
gz, gx = np.gradient(H, 1 / fine); l = 1 / np.sqrt(1 + gx * gx + gz * gz); N = np.stack([-gx * l, l, -gz * l], -1)
s2 = .70 * soft(np.hypot(gx, gz), fine * .004) + .30 * np.hypot(*[soft(g, 1.6 * fine / 2880) for g in (gx, gz)])
# Snow stays where it is not too steep, longer in hollows, and wind takes it from the ridges.
hollow = soft(H, fine * .010) - H
wide = soft(s2[::8, ::8].copy(), fine * .035 / 8); at = np.mgrid[0:nz, 0:nx].astype(np.float32) / 8; wide = pick(wide, at[0], at[1]) # Even the steepest mountain has some.
bare = 14 * (s2 - np.maximum(.97, wide * .96) - .8 * np.clip(H - .11, 0, .16) - np.where(hollow > 0, 55, 110) * np.clip(hollow, -.006, .006) - .10 * (rill - 1.6) - .07 * rough - .13 * ribs)
cover = 1 / (1 + np.exp(np.clip(bare, -30, 30)))
layers = np.sin((H + .020 * cloud(nz, nx, fine * .2, 3, 71)) * 260) * .5 + .5
rock = .045 + .060 * np.clip(rough * .5 + .5, 0, 1) + .016 * layers
white = .80 + .05 * rough; a = rock * (1 - cover) + white * cover
o = big(open_); c = np.zeros((nz, nx, 4), np.float32)
for k in (0, 1): c[..., k] = a * np.clip((N * SIDE[k]).sum(-1), 0, None) * np.clip(big(lit[k]), 0, 1) ** 1.3 * 1.15 + a * .04 * o
c[..., 2] = a * (.25 + .75 * N[..., 1]) * o * o
z = np.arange(nz)[:, None] / fine
c[..., 3] = np.clip(1 - np.exp(-np.clip(z - .10, 0, None) * .62), 0, 1) + .30 * np.exp(-H / .035) * np.clip(z * 2, 0, 1)
lines = round(HIGH * fine); p = see(H + .012 * z, c, 1 / fine, lines)
p[..., 0:4] *= p[..., 4:]; k = 1 if coarse else 2
p = p.reshape(lines // k, k, nx // k, k, 5).mean((1, 3))
print('light at 50, 90, 99:', [np.percentile(p[..., i][p[..., 4] > .5], [50, 90, 99]).round(3) for i in range(4)], p.shape, 'highest', round((p[..., 4].max(1) > .5).sum() / fine * k, 3))
eight = lambda a: (np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)
Image.fromarray(eight(np.sqrt(p[..., :3]))).save(f'{to}/lights-range.jpg', quality=88, subsampling=0, optimize=True)
Image.fromarray(eight(np.stack([p[..., 3], p[..., 4], p[..., 4]], -1))).save(f'{to}/lights-air.jpg', quality=88, subsampling=0, optimize=True)
