"""The house's black front door, drawn anew at eight times the size: python door_art.py <out folder>

Own work. Only the layout is that of the old 97 x 256 picture (Door.jpg), because the door's UVs are: every measure below is in
its pixels. Not a tile: the door shows it once.
"""
import sys, os
import numpy as np
from PIL import Image

W, H = 1024, 2048
rng = np.random.default_rng(97256)
X, Y = np.meshgrid((np.arange(W) + 0.5) * 97 / W, (np.arange(H) + 0.5) * 256 / H)


def noise(sv, su, p=1.5):
    f = np.fft.fft2(rng.standard_normal((H, W)))
    f /= (1 + (np.fft.fftfreq(H)[:, None] * sv) ** 2 + (np.fft.fftfreq(W)[None, :] * su) ** 2) ** p
    n = np.real(np.fft.ifft2(f))
    return (n - n.mean()) / n.std()


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def box(x0, y0, x1, y1):
    """Signed distance to a rectangle: below 0 inside."""
    dx, dy = np.maximum(x0 - X, X - x1), np.maximum(y0 - Y, Y - y1)
    return np.where((dx < 0) & (dy < 0), np.maximum(dx, dy), np.hypot(np.maximum(dx, 0), np.maximum(dy, 0)))


def mix(a, b, t):
    return a + (np.asarray(b, float) - a) * t[..., None]


# ---- the shape, in the old picture's pixels (about 9 mm each) ----
h = np.zeros((H, W))
panels = [(11, 60, 41.5, 91), (55, 60, 85.5, 91), (11, 104, 41.5, 150), (55, 104, 85.5, 150), (11, 163, 41.5, 234), (55, 163, 85.5, 234)]
for p in panels:
    d = -box(*p)                                   # how deep inside
    h += -0.95 * step(0.0, 0.9, d)                 # the moulding goes down
    h += 0.22 * step(0.9, 1.35, d) * (1 - step(1.35, 1.9, d))   # a bead in it
    h += 0.75 * step(2.6, 5.6, d)                  # the raised field
# the fan over it: four panes between three bars, under an arch
cx, cy, R = 48.0, 47.5, 36.8
rad, ang = np.hypot(X - cx, Y - cy), np.degrees(np.arctan2(cy - Y, X - cx))
hub = 8.2
bars = np.full((H, W), 99.0)
for a in (43, 90, 137):
    r = np.radians(a)
    bars = np.minimum(bars, np.abs((X - cx) * np.sin(r) + (Y - cy) * np.cos(r)))
pane = np.minimum.reduce([R - rad, rad - hub, cy - 0.2 - Y, np.where(rad > 1, bars - 1.75, -9)])
pane = np.where(Y < cy, pane, -9)
h += -1.0 * step(-0.55, 0.25, pane)
h += 0.35 * step(-2.0, -1.1, np.where((rad > R) & (Y < cy + 1), R - rad, -9)) * (1 - step(-1.1, -0.4, np.where((rad > R) & (Y < cy + 1), R - rad, -9)))
# the stiles and rails meet: a hair of a joint
for x0, y0, x1, y1 in [(10, 97.4, 86, 97.4), (10, 156.6, 86, 156.6), (10, 240, 86, 240), (10, 54, 86, 54)]:
    pass
joint = np.zeros((H, W))
for x in (9.0, 87.6):
    joint += np.exp(-((X - x) / 0.10) ** 2)
for y in (55.0, 236.5):
    joint += np.exp(-((Y - y) / 0.10) ** 2) * ((X > 9) & (X < 87.6))
grain = noise(900, 5, 1.2)
brush = noise(300, 2.2, 1.0)
fine = noise(2.0, 2.0, 1.0)
wood = 0.012 * grain + 0.008 * brush + 0.004 * fine
glass = step(-0.15, 0.30, pane)
h = h - 0.10 * joint + wood * (1 - glass)
# ---- light: from above, a little from the left ----
gy, gx = np.gradient(h, 256 / H, 97 / W)
nz = 1.0
n = np.stack([-gx, -gy, np.full_like(h, nz)], -1)
n /= np.linalg.norm(n, axis=-1, keepdims=True)
L = np.array([-0.28, -0.52, 0.81]); L /= np.linalg.norm(L)
lam = np.clip(n @ L, 0, 1)
half = L + np.array([0, 0, 1.0]); half /= np.linalg.norm(half)
spec = np.clip(n @ half, 0, 1) ** 26


def blur(a, s):
    f = np.fft.rfft2(a)
    ky, kx = np.fft.fftfreq(H)[:, None], np.fft.rfftfreq(W)[None, :]
    return np.fft.irfft2(f * np.exp(-2 * (np.pi * s) ** 2 * ((ky * 1.0) ** 2 + (kx * 1.3) ** 2)), s=(H, W))


ao = np.clip(1 - 0.75 * np.clip(blur(h, 14) - h, 0, 1) - 0.35 * np.clip(blur(h, 4) - h, 0, 1), 0, 1)
paint = np.ones((H, W, 3)) * np.array([54.0, 54.5, 56.0])
paint *= (1 + 0.035 * noise(700, 300))[..., None]
col = paint * (0.30 + 0.88 * lam / L[2])[..., None] * ao[..., None]
col += (30 * (spec - (half[2] ** 26)) * (1 + 0.25 * brush)).clip(-6, 60)[..., None] * ao[..., None]
# dust and wear: paler at the kick rail, a worn place at the lock, chips
low = step(232, 256, Y) * (0.5 + 0.5 * step(-1, 1.5, noise(60, 120)))
col = mix(col, [84, 78, 70], 0.28 * low)
hand = np.exp(-(((X - 5.5) / 5) ** 2 + ((Y - 160) / 16) ** 2)) * step(-0.8, 1.4, noise(40, 30))
col = mix(col, [92, 90, 88], 0.30 * hand)
chip = noise(12, 7, 1.2) + 1.1 * np.exp(-np.minimum(np.minimum(X, 97 - X), 256 - Y) / 1.0)
bare = step(3.25, 3.45, chip) * (1 - glass)
col = mix(col, [128, 112, 92], 0.9 * bare)
# the old scratch in the lower left panel
sx = 32.6 + 1.1 * np.sin((Y - 196) / 7.0) + 0.035 * (Y - 196)
scratch = np.exp(-((X - sx) / (0.22 + 0.10 * noise(30, 30).clip(-1, 1))) ** 2) * step(192, 200, Y) * (1 - step(226, 233, Y)) * step(-0.6, 0.6, noise(18, 200))
col = mix(col, [150, 134, 112], 0.75 * scratch.clip(0, 1))
# ---- the panes: old obscure glass, the grey of a room behind ----
rip = noise(9, 9, 1.6) + 0.6 * noise(26, 22, 1.6)
g2, g1 = np.gradient(rip)
sheen = np.clip(0.5 + 2.6 * (-g1 * 0.5 - g2), 0, 1)
gl = np.array([86, 92, 94.0]) * (0.72 + 0.45 * sheen + 0.10 * np.clip((Y - 12) / 36, 0, 1))[..., None]
gl *= (0.55 + 0.45 * step(0.0, 1.6, pane))[..., None]
col = col * (1 - glass[..., None]) + gl * glass[..., None]


# ---- the letter plate and the lock: worn nickel ----
def metal(d, bevel, tint, under=0.55):
    """A plate where d (its signed distance) is below 0."""
    global col
    m = 1 - step(-0.12, 0.05, d)
    shade = np.exp(-np.clip(d, 0, 9) / 0.9) * (1 - m)
    dn = np.roll(shade, int(0.7 * H / 256), 0)
    col = col * (1 - under * dn * (1 - m))[..., None]
    hh = -step(-bevel, 0, d)
    ay, ax = np.gradient(hh, 256 / H, 97 / W)
    nn = np.stack([-ax, -ay, np.ones_like(hh)], -1)
    nn /= np.linalg.norm(nn, axis=-1, keepdims=True)
    lit = np.clip(nn @ L, 0, 1) / L[2]
    c = np.array(tint, float) * (0.42 + 0.60 * lit)[..., None] * (1 + 0.05 * noise(3, 220) + 0.05 * noise(60, 60))[..., None]
    c = mix(c, [74, 60, 42], 0.35 * step(0.5, 2.2, noise(20, 20)))
    col = col * (1 - m[..., None]) + c * m[..., None]


NICKEL = [152, 146, 130]
metal(box(32.6, 152.6, 64.0, 161.6) - 0.5, 0.9, NICKEL)
metal(box(37.2, 154.6, 59.6, 159.2) - 0.2, 0.6, [122, 117, 104], 0.8)
line = np.exp(-((Y - 154.6) / 0.22) ** 2) * ((X > 37.2) & (X < 59.6))
col = col * (1 - 0.8 * line)[..., None]
for sx0 in (34.6, 62.2):
    metal(np.hypot(X - sx0, Y - 157.1) - 0.75, 0.5, [140, 134, 118])
metal(box(1.8, 141.2, 7.8, 153.6) - 0.3, 0.7, NICKEL)
metal(np.hypot(X - 4.8, Y - 145.2) - 1.75, 0.9, [168, 160, 142])
key = np.minimum(np.hypot(X - 4.8, (Y - 145.0)) - 0.42, box(4.62, 145.0, 4.98, 146.2))
col = col * (1 - 0.92 * (1 - step(-0.05, 0.08, key)))[..., None]
metal(np.hypot(X - 4.8, Y - 150.6) - 1.05, 0.7, [150, 143, 126])
metal(np.hypot(X - 4.8, Y - 133.6) - 1.5, 0.8, NICKEL)
col = col * (1 - 0.92 * (1 - step(-0.05, 0.08, np.hypot(X - 4.8, Y - 133.6) - 0.36)))[..., None]
# the dark gap round the leaf
rim = np.minimum.reduce([X, 97 - X, 256 - Y, Y])
col *= (0.35 + 0.65 * step(0.0, 0.55, rim))[..., None]
# its brightness is the old picture's
col *= 55.2 / col.mean()
os.makedirs(sys.argv[1], exist_ok=True)
Image.fromarray(np.clip(col, 0, 255).astype(np.uint8)).save(os.path.join(sys.argv[1], "house_door.png"))
