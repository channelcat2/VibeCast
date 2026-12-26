"""Looks at waves of ArcadeSounds: loudness as people hear it (BS.1770), peaks, jumps, how high they sound, and a picture of the pitches over time.
   python listen.py <wave>... [--picture]"""
import sys, wave, numpy as np
from scipy import signal

def read(path):
    with wave.open(path) as w:
        return np.frombuffer(w.readframes(w.getnframes()), '<i2').reshape(-1, w.getnchannels()) / 32768.0

SOS = np.array([[1.53512485958697, -2.69169618940638, 1.19839281085285, 1, -1.69065929318241, 0.73248077421585], [1, -2, 1, 1, -1.99004745483398, 0.99007225036621]])

def loud(x, seconds):
    k = signal.sosfilt(SOS, x, axis=0) ** 2
    k = k.sum(axis=1)
    n, hop = int(48000 * seconds), 4800
    c = np.concatenate([[0], np.cumsum(k)])
    at = np.arange(0, max(1, len(k) - n), hop)
    return -0.691 + 10 * np.log10((c[np.minimum(at + n, len(k))] - c[at]) / n + 1e-12)

def main():
    for path in [a for a in sys.argv[1:] if not a.startswith('--')]:
        x = read(path)
        m = loud(x, 0.4)
        gate = m[m > -70]
        gate = gate[gate > 10 * np.log10(np.mean(10 ** (gate / 10))) - 10] if len(gate) else np.array([-99.0])
        whole = 10 * np.log10(np.mean(10 ** (gate / 10)))
        mono = x.mean(axis=1)
        f, p = signal.welch(mono, 48000, nperseg=4096)
        share = lambda a, b: 100 * p[(f >= a) & (f < b)].sum() / p.sum()
        print(f"{path.replace(chr(92), '/').split('/')[-1]:28} {whole:6.1f} LUFS, loudest 0.4 s {m.max():6.1f}, 3 s {loud(x, 3).max():6.1f}, peak {np.abs(x).max():.3f}, jump {np.abs(np.diff(x, axis=0)).max():.3f}, middle {(f * p).sum() / p.sum():5.0f} Hz, "
              f"<150 {share(0, 150):.0f}%, 150-600 {share(150, 600):.0f}%, -2.5k {share(600, 2500):.0f}%, -6k {share(2500, 6000):.0f}%, above {share(6000, 24000):.1f}%, channels {' '.join(f'{20 * np.log10(np.sqrt(np.mean(x[:, c] ** 2)) + 1e-9):.0f}' for c in range(x.shape[1]))}")
        if '--picture' in sys.argv:
            from PIL import Image
            f, t, s = signal.stft(mono, 48000, nperseg=2048, noverlap=2048 - max(256, len(mono) // 1800))
            d = np.clip((20 * np.log10(np.abs(s) + 1e-7) + 100) / 75, 0, 1)
            rows = np.geomspace(50, 16000, 420)
            d = np.stack([d[int(r / 48000 * 2048)] for r in rows[::-1]])
            Image.fromarray((np.stack([d ** 0.7, d ** 1.6, 0.35 * d + 0.65 * d ** 4], -1) * 255).astype('uint8')).save(path[:-4] + '.png')
main()
