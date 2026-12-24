"""The mountains behind the town: ridges worn down by many thousand drops of water. mountains.py <file.npy>. Needs numba, which Blender does not have."""
import sys

import numpy as np
from numba import njit

N, M = 900, 1500  # Deep and wide, of six metres each.


@njit(cache=True)
def wear(h, drops, seed):
    np.random.seed(seed)
    n, m = h.shape
    for _ in range(drops):
        x, y = np.random.random() * (m - 3) + 1, np.random.random() * (n - 3) + 1
        dx = dy = 0.0
        speed, water, load = 1.0, 1.0, 0.0
        for _ in range(70):
            i, j = int(y), int(x)
            u, v = x - j, y - i
            a, b, c, d = h[i, j], h[i, j + 1], h[i + 1, j], h[i + 1, j + 1]
            gx, gy = (b - a) * (1 - v) + (d - c) * v, (c - a) * (1 - u) + (d - b) * u
            dx, dy = dx * 0.1 - gx * 0.9, dy * 0.1 - gy * 0.9
            k = (dx * dx + dy * dy) ** 0.5
            if k < 1e-6:
                break
            dx, dy = dx / k, dy / k
            old = a * (1 - u) * (1 - v) + b * u * (1 - v) + c * (1 - u) * v + d * u * v
            x, y = x + dx, y + dy
            if x < 1 or y < 1 or x > m - 3 or y > n - 3:
                break
            p, q = int(y), int(x)
            r, s = x - q, y - p
            new = h[p, q] * (1 - r) * (1 - s) + h[p, q + 1] * r * (1 - s) + h[p + 1, q] * (1 - r) * s + h[p + 1, q + 1] * r * s
            fall = new - old
            most = max(-fall, 0.02) * speed * water * 5
            if load > most or fall > 0:
                t = min(fall, load) if fall > 0 else (load - most) * 0.3
                load -= t
            else:
                t = -min((most - load) * 0.3, -fall)
                load -= t
            h[i, j] += t * (1 - u) * (1 - v)
            h[i, j + 1] += t * u * (1 - v)
            h[i + 1, j] += t * (1 - u) * v
            h[i + 1, j + 1] += t * u * v
            speed = max(0.0, speed * speed - fall * 0.9) ** 0.5
            water *= 0.985


def main():
    P = np.random.default_rng(77).random((256, 256))

    def noise(x, y):
        i, j = np.floor(x).astype(int), np.floor(y).astype(int)
        f, g = x - i, y - j
        f, g = f * f * f * (f * (f * 6 - 15) + 10), g * g * g * (g * (g * 6 - 15) + 10)
        return (P[j & 255, i & 255] * (1 - f) + P[j & 255, (i + 1) & 255] * f) * (1 - g) + (P[(j + 1) & 255, i & 255] * (1 - f) + P[(j + 1) & 255, (i + 1) & 255] * f) * g
    y, x = np.mgrid[0:N, 0:M].astype(float)
    wx, wy = x + 90 * noise(x / 130, y / 130), y + 90 * noise(x / 130 + 40, y / 130)
    h, a, w, u, v = 0, 0.5, 1.0, wx / 330 + 3.3, wy / 330 + 8.2
    for _ in range(9):
        k = (1 - np.abs(2 * noise(u, v) - 1)) ** 2 * w
        w = np.clip(k * 2.0, 0, 1)
        h = h + a * k
        u, v, a = (u * 0.8 + v * 0.6) * 2.03 + 7.1, (-u * 0.6 + v * 0.8) * 2.03 + 3.7, a * 0.48
    h = (h * 118).astype(np.float64)  # In cells of six metres.
    wear(h, 900_000, 5)
    # Rough single cells go.
    k = (h[1:-1, 1:-1] * 4 + h[:-2, 1:-1] + h[2:, 1:-1] + h[1:-1, :-2] + h[1:-1, 2:]) / 8
    h[1:-1, 1:-1] = k
    np.save(sys.argv[1], (h * 6).astype(np.float32))
    print(h.min() * 6, h.max() * 6)


main()
