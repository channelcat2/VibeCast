# Puts the trees of firs.py beside each other into the two pictures the theme reads: python pack.py <work> <folder of the themes>
# Each row below the first is the same half as large, for trees far away. Light is kept as its square root, and is black where no tree is.
import sys, numpy as np
from PIL import Image
work, to = sys.argv[1:3]; W, H, N, ROWS = 320, 640, 8, 5
half = lambda a: a.reshape(a.shape[0] // 2, 2, a.shape[1] // 2, 2, 4).mean((1, 3))
light = np.zeros((H * 2 - H // 2 ** (ROWS - 1), W * N, 4))
for k in range(N):
    a = np.asarray(Image.open(f'{work}/fir{k}.png').convert('RGBA')) / 255.0
    a[..., :3] = np.where(a[..., :3] < .04045, a[..., :3] / 12.92, ((a[..., :3] + .055) / 1.055) ** 2.4) * a[..., 3:]
    y = 0
    for r in range(ROWS):
        a = half(a); h, w = a.shape[:2]; light[y:y + h, k * w:k * w + w] = a; y += h
c = np.clip(light[..., :3] * 1.0, 0, 1) ** .5
print('light at 50, 90 and 99 of 100:', [np.percentile(light[:H, :, i][light[:H, :, 3] > .5], [50, 90, 99]).round(3) for i in range(3)], light.shape)
Image.fromarray((c * 255 + .5).astype(np.uint8)).save(f'{to}/lights-trees.jpg', quality=90, subsampling=0, optimize=True)
Image.fromarray((light[..., 3] * 255 + .5).astype(np.uint8)).convert('RGB').save(f'{to}/lights-cover.jpg', quality=90, subsampling=0, optimize=True)
