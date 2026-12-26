// The fire of Fireside: hot gas that burns between logs, simulated in space, and seen from the front.
// gcc -O3 -march=native -ffast-math -fopenmp fire.c -o fire -lm;  ./fire <out> <first moment> <moments>
// Gas rises because it is hot, burns away at its own pace, and swirls. Units: one cell is 3.75 mm, time in seconds.
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#define S (4 / 3.f) // How much finer than the numbers below, which are cells of 5 mm.
#define X 192
#define Y 80
#define Z 256
#define N (X * Y * Z)
#define at(x, y, z) ((size_t)(z) * X * Y + (size_t)(y) * X + (x))
typedef float *F;
static F u, v, w, u1, v1, w1, burn, hot, soot, a1, a2, p, dv, cx, cy, cz, cm;
static unsigned char *solid;
static F grid() { return calloc(N, sizeof(float)); }
static inline float clampf(float a, float lo, float hi) { return a < lo ? lo : a > hi ? hi : a; }
static inline float look(const F f, float x, float y, float z)
{
    x = clampf(x, 0, X - 1.001f), y = clampf(y, 0, Y - 1.001f), z = clampf(z, 0, Z - 1.001f);
    int i = x, j = y, k = z; float a = x - i, b = y - j, c = z - k; const float *q = f + at(i, j, k);
    return (1 - c) * ((1 - b) * ((1 - a) * q[0] + a * q[1]) + b * ((1 - a) * q[X] + a * q[X + 1])) + c * ((1 - b) * ((1 - a) * q[X * Y] + a * q[X * Y + 1]) + b * ((1 - a) * q[X * Y + X] + a * q[X * Y + X + 1]));
}
// Carries f along, there and back again, so that it stays sharp.
static void carry(F to, const F f, float dt)
{
#pragma omp parallel for
    for (int k = 0; k < Z; k++) for (int j = 0; j < Y; j++) for (int i = 0; i < X; i++) { size_t n = at(i, j, k); a1[n] = look(f, i - dt * u[n], j - dt * v[n], k - dt * w[n]); }
#pragma omp parallel for
    for (int k = 0; k < Z; k++) for (int j = 0; j < Y; j++) for (int i = 0; i < X; i++)
    {
        size_t n = at(i, j, k); float back = look(a1, i + dt * u[n], j + dt * v[n], k + dt * w[n]), r = a1[n] + 0.5f * (f[n] - back);
        float x = clampf(i - dt * u[n], 0, X - 1.001f), y = clampf(j - dt * v[n], 0, Y - 1.001f), z = clampf(k - dt * w[n], 0, Z - 1.001f); const float *q = f + at((int)x, (int)y, (int)z);
        float lo = 1e9f, hi = -1e9f; for (int m = 0; m < 8; m++) { float g = q[(m & 1) + (m & 2 ? X : 0) + (m & 4 ? X * Y : 0)]; lo = g < lo ? g : lo; hi = g > hi ? g : hi; }
        to[n] = clampf(r, lo, hi);
    }
}
static float wave(float x) { return sinf(x) * sinf(x * 0.61f + 1.3f); }
typedef struct { float ax, ay, az, bx, by, bz, r; } Log;
static const Log Logs[3] = { {12, 21, 12, 128, 17, 10, 8}, {16, 42, 11, 130, 45, 12, 9}, {24, 42, 27, 118, 22, 31, 7.5f} };
static float near_(const Log *l, float x, float y, float z)
{
    float dx = l->bx - l->ax, dy = l->by - l->ay, dz = l->bz - l->az, qx = x - l->ax, qy = y - l->ay, qz = z - l->az, t = clampf((qx * dx + qy * dy + qz * dz) / (dx * dx + dy * dy + dz * dz), 0, 1);
    qx -= t * dx; qy -= t * dy; qz -= t * dz; return sqrtf(qx * qx + qy * qy + qz * qz) - l->r;
}
int main(int c, char **a)
{
    int first = atoi(a[2]), many = atoi(a[3]);
    F *all[] = {&u, &v, &w, &u1, &v1, &w1, &burn, &hot, &soot, &a1, &a2, &p, &dv, &cx, &cy, &cz, &cm}; for (int i = 0; i < 17; i++) *all[i] = grid();
    solid = calloc(N, 1); F skin = grid();
    for (int k = 0; k < Z; k++) for (int j = 0; j < Y; j++) for (int i = 0; i < X; i++) { float d = 1e9; for (int m = 0; m < 3; m++) d = fminf(d, S * near_(Logs + m, i / S, j / S, k / S)); solid[at(i, j, k)] = d < 0 || k < 2; skin[at(i, j, k)] = d; }
    const float dt = 1 / 90.f; FILE *f = fopen(a[1], "wb"); float *pic = malloc(sizeof(float) * X * Z * 2);
    for (int step = 0; step < (first + many) * 3; step++)
    {
        const float t = step * dt;
        carry(u1, u, dt); carry(v1, v, dt); carry(w1, w, dt); carry(a2, burn, dt); { F q = burn; burn = a2; a2 = q; } carry(a2, hot, dt); { F q = hot; hot = a2; a2 = q; } carry(a2, soot, dt); { F q = soot; soot = a2; a2 = q; }
        { F q = u; u = u1; u1 = q; q = v; v = v1; v1 = q; q = w; w = w1; w1 = q; }
#pragma omp parallel for
        for (int k = 0; k < Z; k++) for (int j = 0; j < Y; j++) for (int i = 0; i < X; i++)
        {
            size_t n = at(i, j, k); float d = skin[n]; dv[n] = 0;
            // The logs give off gas where they lie against each other, in patches that wander, stronger and weaker.
            if (d > 0 && d < 3.2f * S && k > 6 * S && k < 46 * S)
            {
                const float x = i / S, y = j / S; float mid = 1 - powf(fabsf(x - 72) / 56.f, 2.6f); if (mid > 0)
                {
                    float s = 0.62f + 0.50f * sinf(x * 0.155f + 1.9f * sinf(t * 0.8f) + y * 0.09f) + 0.30f * wave(t * 4.1f + x * 0.05f) + 0.36f * wave(t * 2.3f - x * 0.05f + 2);
                    s *= mid * (0.25f + 0.75f * expf(-powf((y - 32) / 13.f, 2))) * clampf((y - 11) / 9, 0.12f, 1);
                    if (s > 0) { float g = clampf(s, 0, 1.25f); burn[n] += (g - burn[n]) * clampf(26 * dt * (g > burn[n] ? 1 : 0), 0, 1); hot[n] += (1.0f - hot[n]) * clampf(24 * dt * g, 0, 1); dv[n] = 9 * g; }
                }
            }
            float b = burn[n];
            burn[n] = fmaxf(0, b - dt * (1.15f + 1.5f * k / Z)); // It burns away at a steady pace. That gives tongues their points.
            if (b > 0.02f) { hot[n] += (fminf(1.05f, 0.55f + b) - hot[n]) * clampf(9 * dt, 0, 1); soot[n] += dt * 1.2f * b; }
            hot[n] *= 1 - 1.9f * dt; soot[n] *= 1 - 1.3f * dt;
            w[n] += dt * 860.0f * S * hot[n]; // In cells.
            float drag = 1 - 0.55f * dt; u[n] *= drag; v[n] *= drag; w[n] *= drag;
            // Air is drawn in from the front and to the chimney, never quite the same.
            u[n] += dt * 55 * S * wave(t * 1.3f + k / S * 0.02f) * (0.3f + hot[n]); v[n] += dt * 30 * S * wave(t * 1.7f + 4 + k / S * 0.03f);
        }
        // Hot air is thick and smooths what is too fine.
        F three[3] = {u, v, w};
        for (int m = 0; m < 3; m++)
        {
            F q = three[m];
#pragma omp parallel for
            for (int k = 1; k < Z - 1; k++) for (int j = 1; j < Y - 1; j++) for (int i = 1; i < X - 1; i++) { size_t n = at(i, j, k); a1[n] = (q[n - 1] + q[n + 1] + q[n - X] + q[n + X] + q[n - X * Y] + q[n + X * Y]) / 6 - q[n]; }
#pragma omp parallel for
            for (size_t n = 0; n < N; n++) q[n] += 0.16f * a1[n];
        }
        // Swirls that the grid would lose.
#pragma omp parallel for
        for (int k = 1; k < Z - 1; k++) for (int j = 1; j < Y - 1; j++) for (int i = 1; i < X - 1; i++) { size_t n = at(i, j, k); cx[n] = 0.5f * (w[n + X] - w[n - X] - v[n + X * Y] + v[n - X * Y]); cy[n] = 0.5f * (u[n + X * Y] - u[n - X * Y] - w[n + 1] + w[n - 1]); cz[n] = 0.5f * (v[n + 1] - v[n - 1] - u[n + X] + u[n - X]); cm[n] = sqrtf(cx[n] * cx[n] + cy[n] * cy[n] + cz[n] * cz[n]); }
#pragma omp parallel for
        for (int k = 2; k < Z - 2; k++) for (int j = 2; j < Y - 2; j++) for (int i = 2; i < X - 2; i++)
        {
            size_t n = at(i, j, k); float gx = cm[n + 1] - cm[n - 1], gy = cm[n + X] - cm[n - X], gz = cm[n + X * Y] - cm[n - X * Y], l = 1 / (sqrtf(gx * gx + gy * gy + gz * gz) + 1e-3f), e = 3.4f * S * dt * (0.25f + fminf(1, hot[n])); gx *= l; gy *= l; gz *= l;
            u1[n] = e * (gy * cz[n] - gz * cy[n]); v1[n] = e * (gz * cx[n] - gx * cz[n]); w1[n] = e * (gx * cy[n] - gy * cx[n]);
        }
#pragma omp parallel for
        for (int k = 2; k < Z - 2; k++) for (int j = 2; j < Y - 2; j++) for (int i = 2; i < X - 2; i++) { size_t n = at(i, j, k); u[n] += u1[n]; v[n] += v1[n]; w[n] += w1[n]; }
        // Nothing flows into logs, the hearth, or the back wall.
#pragma omp parallel for
        for (size_t n = 0; n < N; n++) if (solid[n]) u[n] = v[n] = w[n] = 0;
        for (int k = 0; k < Z; k++) for (int i = 0; i < X; i++) { size_t n = at(i, Y - 1, k); if (v[n] > 0) v[n] = 0; }
#pragma omp parallel for
        for (int k = 1; k < Z - 1; k++) for (int j = 1; j < Y - 1; j++) for (int i = 1; i < X - 1; i++) { size_t n = at(i, j, k); dv[n] = 0.5f * (u[n + 1] - u[n - 1] + v[n + X] - v[n - X] + w[n + X * Y] - w[n - X * Y]) - dv[n]; }
        for (int it = 0; it < 26; it++) for (int red = 0; red < 2; red++)
#pragma omp parallel for
            for (int k = 1; k < Z - 1; k++) for (int j = 1; j < Y - 1; j++) for (int i = 1 + ((j + k + red) & 1); i < X - 1; i += 2)
            {
                size_t n = at(i, j, k); if (solid[n]) continue; float o = p[n];
#define P(m) (solid[m] ? o : p[m])
                float s = P(n - 1) + P(n + 1) + P(n - X) + (j == Y - 2 ? o : p[n + X]) + P(n - X * Y) + p[n + X * Y];
                p[n] = o + 1.75f * ((s - dv[n]) / 6 - o);
            }
#pragma omp parallel for
        for (int k = 1; k < Z - 1; k++) for (int j = 1; j < Y - 1; j++) for (int i = 1; i < X - 1; i++) { size_t n = at(i, j, k); if (solid[n]) continue; float o = p[n]; u[n] -= 0.5f * (P(n + 1) - P(n - 1)); v[n] -= 0.5f * (P(n + X) - P(n - X)); w[n] -= 0.5f * (P(n + X * Y) - P(n - X * Y)); }
        if (step % 3 || step / 3 < first) continue;
        // Seen from the front: how much of the flame lies one behind the other, and how hot the hottest of it is. Logs in front hide what is behind them.
#pragma omp parallel for
        for (int k = 0; k < Z; k++) for (int i = 0; i < X; i++)
        {
            float light = 0, heat = 0, through = 1;
            for (int j = 0; j < Y; j++) { size_t n = at(i, j, k); if (solid[n] && k > 1) { break; } float b = burn[n], e = clampf(b / 0.16f, 0, 1); e = e * e * (3 - 2 * e) * (0.35f + 0.65f * clampf(1.15f - b * 0.55f, 0, 1)); light += through * e / S; heat += through * e / S * clampf(b, 0, 1.2f); through *= 1 - 0.022f * e; }
            size_t n = (size_t)(Z - 1 - k) * X + i; pic[2 * n] = light; pic[2 * n + 1] = heat;
        }
        fwrite(pic, sizeof(float), X * Z * 2, f); fflush(f);
    }
}
