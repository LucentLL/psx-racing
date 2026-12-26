"""The engine hoist's pictures (own work, made here): python hoist_art.py <out folder>

hoist_paint.png  a strip of worn red paint: u across a face of a tube (worn at both edges, not repeating), v along it,
                 0.5 m a tile, seamless in v.
hoist_plates.png the lifting plates: left the boom's, right the mast's. Not repeating.
"""
import sys, os
import numpy as np
from PIL import Image, ImageDraw, ImageFont

rng = np.random.default_rng(1999)
out = sys.argv[1]
os.makedirs(out, exist_ok=True)


def noise(h, w, scale_v, scale_u, power=1.6):
    """Periodic in both directions: filtered in the frequency domain."""
    f = np.fft.fft2(rng.standard_normal((h, w)))
    ky = np.fft.fftfreq(h)[:, None] * scale_v
    kx = np.fft.fftfreq(w)[None, :] * scale_u
    f *= 1.0 / (1.0 + (ky ** 2 + kx ** 2)) ** power
    n = np.real(np.fft.ifft2(f))
    n -= n.mean()
    return n / (n.std() + 1e-9)


def mix(a, b, t):
    return a + (b - a) * t[..., None]


def step(lo, hi, x):
    t = np.clip((x - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


H, W = 1024, 256
u = (np.arange(W) + 0.5) / W
edge = np.minimum(u, 1 - u)[None, :].repeat(H, 0)          # 0 at the tube's edges, 0.5 in the middle
red = np.array([146, 26, 20.0])
base = np.ones((H, W, 3)) * red
base *= (1 + 0.045 * noise(H, W, 260, 60) + 0.02 * noise(H, W, 40, 20))[..., None]      # sun, hands, dust
base *= (1 + 0.012 * noise(H, W, 5, 5))[..., None]                                      # orange peel
# grease and dirt, darker, more of it at the edges
dirt = step(0.7, 2.2, noise(H, W, 180, 40) + 0.9 * (0.18 - edge) / 0.18)
base = mix(base, np.array([60, 24, 18.0]), 0.42 * dirt)
# the paint is gone: at the edges first, a few chips on the face
chip = noise(H, W, 26, 14, 1.3) + 1.75 * np.exp(-edge / 0.030) - 0.60
bare = step(2.05, 2.25, chip)
rim = step(1.80, 2.05, chip) - bare
steel = np.ones((H, W, 3)) * np.array([112, 108, 103.0]) * (1 + 0.10 * noise(H, W, 60, 3))[..., None]
rust = step(0.2, 1.4, noise(H, W, 30, 20))
steel = mix(steel, np.array([98, 58, 34.0]), 0.75 * rust)
base = mix(base, np.array([176, 150, 138.0]), 0.55 * np.clip(rim, 0, 1))                # primer shows round a chip
base = mix(base, steel, bare)
# scratches along and across, wrapped in v
lay = Image.new("L", (W, H * 3), 0)
d = ImageDraw.Draw(lay)
for _ in range(70):
    x, y, l = rng.uniform(0, W), rng.uniform(0, H), rng.uniform(12, 90)
    a = rng.normal(np.pi / 2, 0.35) if rng.random() < 0.7 else rng.uniform(0, np.pi)
    c = int(rng.uniform(60, 190))
    for k in range(3):
        d.line([(x, y + k * H), (x + np.cos(a) * l, y + k * H + np.sin(a) * l)], fill=c, width=1)
sc = np.asarray(lay, float)[H:2 * H] / 255
base = mix(base, np.array([188, 146, 134.0]), 0.6 * sc)
Image.fromarray(np.clip(base, 0, 255).astype(np.uint8)).save(os.path.join(out, "hoist_paint.png"))


def font(size):
    return ImageFont.truetype(r"C:\Windows\Fonts\arialbd.ttf", size)


P = Image.new("RGB", (1024, 256), (24, 24, 24))
d = ImageDraw.Draw(P)
YEL, BLK = (226, 176, 28), (22, 21, 20)
# the boom's plate, 768 x 128 at the top left: 0.36 x 0.06 m
d.rectangle([0, 0, 767, 127], fill=YEL)
for x in range(-128, 200, 48):
    d.polygon([(x, 127), (x + 24, 127), (x + 24 + 64, 0), (x + 64, 0)], fill=BLK)
d.rectangle([150, 0, 767, 127], fill=YEL)
d.rectangle([4, 4, 763, 123], outline=BLK, width=4)
d.text((176, 4), "2 TON", font=font(72), fill=BLK)
d.text((424, 18), "SHOP CRANE", font=font(44), fill=BLK)
d.text((176, 84), "KEEP HANDS AND FEET CLEAR OF THE LOAD", font=font(24), fill=BLK)
# under it, the boom's holes: what it lifts at each length
d.rectangle([0, 132, 767, 255], fill=(196, 194, 188))
d.rectangle([4, 136, 763, 251], outline=BLK, width=3)
d.text((20, 140), "BOOM LENGTH AND LOAD", font=font(28), fill=BLK)
for i, (a, b) in enumerate([("SHORT", "2 TON"), ("2ND HOLE", "1 1/2 TON"), ("3RD HOLE", "1 TON"), ("LONG", "1/2 TON")]):
    d.text((20 + i * 184, 176), a, font=font(24), fill=BLK)
    d.text((20 + i * 184, 206), b, font=font(30), fill=(150, 24, 18))
# the mast's, 248 x 256 at the right: 0.075 x 0.077 m
d.rectangle([776, 0, 1023, 255], fill=(228, 226, 220))
d.rectangle([780, 4, 1019, 60], fill=(196, 92, 18))
d.text((800, 8), "WARNING", font=font(42), fill=(245, 243, 238))
y = 68
for s in ["LEVEL FLOOR ONLY.", "PIN THE LEGS OUT", "BEFORE LIFTING.", "LOWER THE LOAD", "BEFORE MOVING.", "NEVER STAND", "UNDER A LOAD."]:
    d.text((790, y), s, font=font(22), fill=BLK)
    y += 26
a = np.asarray(P, float)
g = noise(256, 1024, 60, 60)
a = mix(a, np.array([84, 70, 56.0]), 0.34 * step(0.6, 2.4, g))
a *= (1 + 0.03 * noise(256, 1024, 4, 4))[..., None]
Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).save(os.path.join(out, "hoist_plates.png"))
