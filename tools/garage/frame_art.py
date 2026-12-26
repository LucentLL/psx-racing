"""The black painted timber of the house's door and window frames, drawn anew: python frame_art.py <out folder>

Own work, in place of a 256-point tile that stood at one centimetre a point. house_frame.png repeats in both directions
(all of it is made of periodic noise and of strokes wrapped round both edges). hoist_steel.png is not a picture of a thing: across it
runs the light on bare metal, dark to bright (the mesh's u says how a face stands to the light), along it the wear, which repeats.
"""
import sys, os
import numpy as np
from PIL import Image, ImageDraw

rng = np.random.default_rng(606)
out = sys.argv[1]
os.makedirs(out, exist_ok=True)


def noise(h, w, sv, su, p=1.5):
    f = np.fft.fft2(rng.standard_normal((h, w)))
    f /= (1 + (np.fft.fftfreq(h)[:, None] * sv) ** 2 + (np.fft.fftfreq(w)[None, :] * su) ** 2) ** p
    n = np.real(np.fft.ifft2(f))
    return (n - n.mean()) / n.std()


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def mix(a, b, t):
    return a + (np.asarray(b, float) - a) * t[..., None]


N = 1024
# brushed paint over timber: soft strokes, orange peel, a dent here and there
# (no grain: the frames' u runs along some pieces and across others)
h = 0.55 * noise(N, N, 16, 16, 1.6) + 0.9 * noise(N, N, 70, 70, 1.8) + 0.16 * noise(N, N, 3, 3, 1.0)
dent = step(2.6, 3.4, noise(N, N, 26, 26, 1.8))
h -= 3.0 * dent
gx, gy = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) / 2, (np.roll(h, -1, 0) - np.roll(h, 1, 0)) / 2
light = 1 + 0.24 * np.tanh(1.1 * (-0.5 * gx - 0.8 * gy))
col = np.ones((N, N, 3)) * np.array([46.0, 46.5, 47.5]) * (light * (1 + 0.05 * noise(N, N, 320, 320)))[..., None]
dust = step(0.4, 2.4, noise(N, N, 120, 120) + 0.4 * noise(N, N, 6, 6))
col = mix(col, [72, 68, 62], 0.18 * dust)
lay = Image.new("L", (3 * N, 3 * N), 0)
d = ImageDraw.Draw(lay)
for _ in range(90):
    x, y, l, a, c = rng.uniform(0, N), rng.uniform(0, N), rng.uniform(10, 70), rng.uniform(0, np.pi), int(rng.uniform(50, 170))
    for i in range(3):
        for j in range(3):
            d.line([(x + i * N, y + j * N), (x + i * N + np.cos(a) * l, y + j * N + np.sin(a) * l)], fill=c, width=1)
col = mix(col, [104, 98, 90], 0.55 * np.asarray(lay, float)[N:2 * N, N:2 * N] / 255)
col = mix(col, [120, 102, 80], 0.85 * step(3.7, 3.95, noise(N, N, 9, 9, 1.2)))
col *= 47.5 / col.mean()
Image.fromarray(np.clip(col, 0, 255).astype(np.uint8)).save(os.path.join(out, "house_frame.png"))

W = 256
u = ((np.arange(W) + 0.5) / W)[None, :].repeat(W, 0)
ramp = 0.30 + 0.46 * u ** 1.2 + 0.34 * np.exp(-((u - 0.86) / 0.06) ** 2) + 0.10 * np.exp(-((u - 0.30) / 0.05) ** 2)
s = np.ones((W, W, 3)) * np.array([176, 174, 168.0]) * (ramp * (1 + 0.05 * noise(W, W, 2.5, 160) + 0.05 * noise(W, W, 40, 120)))[..., None]
s = mix(s, np.array([74, 54, 38]) * 0.9, 0.45 * step(0.5, 2.0, noise(W, W, 22, 60)))
Image.fromarray(np.clip(s, 0, 255).astype(np.uint8)).save(os.path.join(out, "hoist_steel.png"))
